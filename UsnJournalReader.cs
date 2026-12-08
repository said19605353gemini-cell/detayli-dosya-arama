using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace WizFileUltra
{
    public class UsnJournalReader
    {
        private const uint GENERIC_READ = 0x80000000;
        private const uint FILE_SHARE_READ = 0x00000001;
        private const uint FILE_SHARE_WRITE = 0x00000002;
        private const uint OPEN_EXISTING = 3;
        private const uint FSCTL_QUERY_USN_JOURNAL = 0x000900f4;
        private const uint FSCTL_ENUM_USN_DATA = 0x000900b3;

        private const uint FILE_ATTRIBUTE_DIRECTORY = 0x00000010;
        private const uint FILE_ATTRIBUTE_REPARSE_POINT = 0x00000400;

        private const int FIND_FIRST_EX_LARGE_FETCH = 0x00000002;
        private const int FindExInfoBasic = 1;
        private const int FindExSearchNameMatch = 0;

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateFile(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool DeviceIoControl(
            SafeFileHandle hDevice,
            uint dwIoControlCode,
            IntPtr lpInBuffer,
            int nInBufferSize,
            IntPtr lpOutBuffer,
            int nOutBufferSize,
            out uint lpBytesReturned,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFindHandle FindFirstFileEx(
            string lpFileName,
            int fInfoLevelId,
            out WIN32_FIND_DATAW lpFindFileData,
            int fSearchOp,
            IntPtr lpSearchFilter,
            int dwAdditionalFlags);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool FindNextFile(SafeFindHandle hFindFile, out WIN32_FIND_DATAW lpFindFileData);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FindClose(IntPtr hFindFile);

        private sealed class SafeFindHandle : SafeHandleZeroOrMinusOneIsInvalid
        {
            private SafeFindHandle() : base(true) { }

            protected override bool ReleaseHandle()
            {
                return FindClose(handle);
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WIN32_FIND_DATAW
        {
            public uint dwFileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftCreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftLastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftLastWriteTime;
            public uint nFileSizeHigh;
            public uint nFileSizeLow;
            public uint dwReserved0;
            public uint dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)]
            public string cAlternateFileName;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct USN_JOURNAL_DATA
        {
            public ulong UsnJournalID;
            public long FirstUsn;
            public long NextUsn;
            public long LowestValidUsn;
            public long MaxUsn;
            public ulong MaximumSize;
            public ulong AllocationDelta;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct MFT_ENUM_DATA_V0
        {
            public ulong StartFileReferenceNumber;
            public long LowUsn;
            public long HighUsn;
        }

        public static List<FileRecord> ScanDriveMFT(
            DriveInfo drive,
            Action<int> progressCallback,
            CancellationToken ct,
            Action<List<FileRecord>> batchCallback = null)
        {
            var filesOnly = new List<FileRecord>(200000);
            var allRecords = new List<FileRecord>(250000);
            string driveLetter = drive.Name.TrimEnd('\\');
            string volumePath = @"\\.\" + driveLetter;

            using (SafeFileHandle handle = CreateFile(
                volumePath,
                GENERIC_READ,
                FILE_SHARE_READ | FILE_SHARE_WRITE,
                IntPtr.Zero,
                OPEN_EXISTING,
                0,
                IntPtr.Zero))
            {
                if (handle.IsInvalid)
                {
                    return FastEnumerateDirectory(drive.RootDirectory.FullName, progressCallback, ct, batchCallback);
                }

                USN_JOURNAL_DATA ujd = new USN_JOURNAL_DATA();
                int ujdSize = Marshal.SizeOf(ujd);
                IntPtr ujdBuffer = Marshal.AllocHGlobal(ujdSize);

                try
                {
                    uint bytesReturned = 0;
                    bool success = DeviceIoControl(
                        handle,
                        FSCTL_QUERY_USN_JOURNAL,
                        IntPtr.Zero,
                        0,
                        ujdBuffer,
                        ujdSize,
                        out bytesReturned,
                        IntPtr.Zero);

                    if (!success)
                    {
                        return FastEnumerateDirectory(drive.RootDirectory.FullName, progressCallback, ct, batchCallback);
                    }

                    ujd = (USN_JOURNAL_DATA)Marshal.PtrToStructure(ujdBuffer, typeof(USN_JOURNAL_DATA));

                    MFT_ENUM_DATA_V0 med = new MFT_ENUM_DATA_V0
                    {
                        StartFileReferenceNumber = 0,
                        LowUsn = 0,
                        HighUsn = ujd.NextUsn
                    };

                    int medSize = Marshal.SizeOf(med);
                    IntPtr medBuffer = Marshal.AllocHGlobal(medSize);
                    Marshal.StructureToPtr(med, medBuffer, false);

                    int bufferSize = 64 * 1024;
                    IntPtr outputBuffer = Marshal.AllocHGlobal(bufferSize);
                    var dirMap = new Dictionary<ulong, FileRecord>(50000);

                    try
                    {
                        int count = 0;
                        while (!ct.IsCancellationRequested && DeviceIoControl(
                            handle,
                            FSCTL_ENUM_USN_DATA,
                            medBuffer,
                            medSize,
                            outputBuffer,
                            bufferSize,
                            out bytesReturned,
                            IntPtr.Zero))
                        {
                            if (bytesReturned <= 8) break;

                            IntPtr currentPtr = new IntPtr(outputBuffer.ToInt64() + 8);
                            int remainingBytes = (int)bytesReturned - 8;

                            while (remainingBytes >= 8)
                            {
                                int recordLength = Marshal.ReadInt32(currentPtr, 0);
                                if (recordLength <= 0 || recordLength > remainingBytes) break;

                                int majorVersion = Marshal.ReadInt16(currentPtr, 4);
                                ulong fileRef = 0;
                                ulong parentRef = 0;
                                long timestamp = 0;
                                uint fileAttrs = 0;
                                short fileNameLen = 0;
                                short fileNameOffset = 0;
                                bool supported = false;

                                if (majorVersion == 2 && recordLength >= 60)
                                {
                                    fileRef = (ulong)Marshal.ReadInt64(currentPtr, 8);
                                    parentRef = (ulong)Marshal.ReadInt64(currentPtr, 16);
                                    timestamp = Marshal.ReadInt64(currentPtr, 32);
                                    fileAttrs = (uint)Marshal.ReadInt32(currentPtr, 52);
                                    fileNameLen = Marshal.ReadInt16(currentPtr, 56);
                                    fileNameOffset = Marshal.ReadInt16(currentPtr, 58);
                                    supported = fileNameOffset >= 60 && fileNameLen > 0 && (fileNameOffset + fileNameLen) <= recordLength;
                                }
                                else if (majorVersion == 3 && recordLength >= 76)
                                {
                                    fileRef = (ulong)Marshal.ReadInt64(currentPtr, 8);
                                    parentRef = (ulong)Marshal.ReadInt64(currentPtr, 24);
                                    timestamp = Marshal.ReadInt64(currentPtr, 48);
                                    fileAttrs = (uint)Marshal.ReadInt32(currentPtr, 68);
                                    fileNameLen = Marshal.ReadInt16(currentPtr, 72);
                                    fileNameOffset = Marshal.ReadInt16(currentPtr, 74);
                                    supported = fileNameOffset >= 76 && fileNameLen > 0 && (fileNameOffset + fileNameLen) <= recordLength;
                                }

                                if (supported)
                                {
                                    ulong cleanRef = fileRef & 0x0000FFFFFFFFFFFFUL;
                                    // MFT kayitlari 0-15 NTFS sistem metadata kayitlaridir ($MFT, $LogFile, kok vb.)
                                    if (cleanRef >= 16)
                                    {
                                        string fileName = Marshal.PtrToStringUni(new IntPtr(currentPtr.ToInt64() + fileNameOffset), fileNameLen / 2);
                                        if (!string.IsNullOrEmpty(fileName))
                                        {
                                            bool isDir = (fileAttrs & FILE_ATTRIBUTE_DIRECTORY) != 0;
                                            DateTime dt = DateTime.MinValue;
                                            if (timestamp > 0)
                                            {
                                                try { dt = DateTime.FromFileTimeUtc(timestamp).ToLocalTime(); }
                                                catch { }
                                            }

                                            var rec = new FileRecord
                                            {
                                                FileReferenceNumber = fileRef,
                                                ParentFileReferenceNumber = parentRef,
                                                Name = fileName,
                                                IsDirectory = isDir,
                                                ModifiedDate = dt,
                                                Size = -1 // MFT USN kayitlarinda boyut yer almaz; sonuc gosteriminde canli okunur
                                            };

                                            if (isDir)
                                            {
                                                dirMap[cleanRef] = rec;
                                                allRecords.Add(rec);
                                            }
                                            else
                                            {
                                                filesOnly.Add(rec);
                                                allRecords.Add(rec);
                                                count++;
                                                if (count % 25000 == 0)
                                                {
                                                    progressCallback?.Invoke(count);
                                                }
                                            }
                                        }
                                    }
                                }

                                currentPtr = new IntPtr(currentPtr.ToInt64() + recordLength);
                                remainingBytes -= recordLength;
                            }

                            ulong nextStart = (ulong)Marshal.ReadInt64(outputBuffer, 0);
                            if (nextStart == 0) break;
                            Marshal.WriteInt64(medBuffer, 0, (long)nextStart);
                        }

                        string rootPrefix = drive.Name.TrimEnd('\\');
                        var dirPathCache = new Dictionary<ulong, string>(dirMap.Count + 1);
                        dirPathCache[5] = rootPrefix; // NTFS root her zaman FRN = 5

                        foreach (var kv in dirMap)
                        {
                            kv.Value.FullPath = ResolveDirPath(kv.Key, dirMap, dirPathCache, rootPrefix);
                        }

                        foreach (var fileRec in filesOnly)
                        {
                            ulong pRef = fileRec.ParentFileReferenceNumber & 0x0000FFFFFFFFFFFFUL;
                            if (!dirPathCache.TryGetValue(pRef, out string parentPath))
                            {
                                parentPath = rootPrefix;
                            }
                            fileRec.FullPath = parentPath + "\\" + fileRec.Name;
                        }

                        progressCallback?.Invoke(allRecords.Count);
                        return allRecords;
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(medBuffer);
                        Marshal.FreeHGlobal(outputBuffer);
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(ujdBuffer);
                }
            }
        }

        private static string ResolveDirPath(
            ulong dirRef,
            Dictionary<ulong, FileRecord> dirMap,
            Dictionary<ulong, string> cache,
            string rootPrefix)
        {
            if (cache.TryGetValue(dirRef, out string cached))
            {
                return cached;
            }

            var chain = new Stack<KeyValuePair<ulong, string>>();
            ulong currentRef = dirRef;
            string basePath = rootPrefix;
            int guard = 0;

            while (guard++ < 120)
            {
                if (cache.TryGetValue(currentRef, out string knownPath))
                {
                    basePath = knownPath;
                    break;
                }

                if (!dirMap.TryGetValue(currentRef, out FileRecord rec))
                {
                    basePath = rootPrefix;
                    break;
                }

                chain.Push(new KeyValuePair<ulong, string>(currentRef, rec.Name));
                ulong parentRef = rec.ParentFileReferenceNumber & 0x0000FFFFFFFFFFFFUL;
                if (parentRef == currentRef || parentRef == 0)
                {
                    basePath = rootPrefix;
                    break;
                }
                currentRef = parentRef;
            }

            string built = basePath;
            while (chain.Count > 0)
            {
                var node = chain.Pop();
                built = built + "\\" + node.Value;
                cache[node.Key] = built;
            }

            return built;
        }

        public static List<FileRecord> FastEnumerateDirectory(
            string rootPath,
            Action<int> progressCallback,
            CancellationToken ct,
            Action<List<FileRecord>> batchCallback = null)
        {
            var results = new List<FileRecord>(32768);
            if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath))
                return results;

            string normalizedRoot = rootPath.TrimEnd('\\');
            if (normalizedRoot.Length == 2 && normalizedRoot[1] == ':')
                normalizedRoot += "\\";

            var sync = new object();
            var queue = new Queue<string>();
            queue.Enqueue(normalizedRoot);
            int activeWorkers = 0;
            int totalFiles = 0;
            int workerCount = Math.Min(Math.Max(2, Environment.ProcessorCount), 6);

            var threads = new List<Thread>(workerCount);
            for (int t = 0; t < workerCount; t++)
            {
                var thread = new Thread(() =>
                {
                    var localFiles = new List<FileRecord>(2048);
                    var localDirs = new List<string>(256);

                    while (!ct.IsCancellationRequested)
                    {
                        string currentDir = null;
                        lock (sync)
                        {
                            while (queue.Count == 0 && activeWorkers > 0 && !ct.IsCancellationRequested)
                            {
                                Monitor.Wait(sync, 50);
                            }

                            if (ct.IsCancellationRequested || (queue.Count == 0 && activeWorkers == 0))
                                break;

                            currentDir = queue.Dequeue();
                            activeWorkers++;
                        }

                        localDirs.Clear();
                        try
                        {
                            EnumerateSingleDirectory(currentDir, localFiles, localDirs, ct);
                        }
                        catch { }
                        finally
                        {
                            int newTotal = 0;
                            List<FileRecord> flushBatch = null;

                            lock (sync)
                            {
                                for (int i = 0; i < localDirs.Count; i++)
                                    queue.Enqueue(localDirs[i]);

                                if (localFiles.Count >= 1000 || (queue.Count == 0 && activeWorkers == 1 && localFiles.Count > 0))
                                {
                                    results.AddRange(localFiles);
                                    totalFiles += localFiles.Count;
                                    newTotal = totalFiles;
                                    if (batchCallback != null)
                                    {
                                        flushBatch = new List<FileRecord>(localFiles);
                                    }
                                    localFiles.Clear();
                                }

                                activeWorkers--;
                                Monitor.PulseAll(sync);
                            }

                            if (flushBatch != null)
                            {
                                batchCallback(flushBatch);
                            }
                            if (newTotal > 0)
                            {
                                progressCallback?.Invoke(newTotal);
                            }
                        }
                    }

                    if (localFiles.Count > 0)
                    {
                        List<FileRecord> flushRemaining = null;
                        int newTotal;
                        lock (sync)
                        {
                            results.AddRange(localFiles);
                            totalFiles += localFiles.Count;
                            newTotal = totalFiles;
                            if (batchCallback != null)
                            {
                                flushRemaining = new List<FileRecord>(localFiles);
                            }
                            localFiles.Clear();
                        }
                        if (flushRemaining != null)
                        {
                            batchCallback(flushRemaining);
                        }
                        progressCallback?.Invoke(newTotal);
                    }
                })
                {
                    IsBackground = true
                };
                threads.Add(thread);
                thread.Start();
            }

            foreach (var th in threads)
            {
                th.Join();
            }

            progressCallback?.Invoke(results.Count);
            return results;
        }

        private static string ToExtendedPattern(string dir)
        {
            string clean = dir.TrimEnd('\\');
            if (clean.Length == 2 && clean[1] == ':')
                return @"\\?\" + clean + @"\*";
            if (dir.StartsWith(@"\\?\"))
                return clean + @"\*";
            if (dir.StartsWith(@"\\"))
                return @"\\?\UNC\" + clean.Substring(2) + @"\*";
            return @"\\?\" + clean + @"\*";
        }

        private static string JoinDisplayPath(string dir, string name)
        {
            if (dir.EndsWith(@"\")) return dir + name;
            return dir + @"\" + name;
        }

        private static DateTime FileTimeToLocalDateTime(System.Runtime.InteropServices.ComTypes.FILETIME ft)
        {
            long ticks = ((long)(uint)ft.dwHighDateTime << 32) | (uint)ft.dwLowDateTime;
            if (ticks <= 0) return DateTime.MinValue;
            try
            {
                return DateTime.FromFileTimeUtc(ticks).ToLocalTime();
            }
            catch
            {
                return DateTime.MinValue;
            }
        }

        private static void EnumerateSingleDirectory(
            string dir,
            List<FileRecord> filesOut,
            List<string> dirsOut,
            CancellationToken ct)
        {
            string searchPattern = ToExtendedPattern(dir);
            using (SafeFindHandle hFind = FindFirstFileEx(
                searchPattern,
                FindExInfoBasic,
                out WIN32_FIND_DATAW data,
                FindExSearchNameMatch,
                IntPtr.Zero,
                FIND_FIRST_EX_LARGE_FETCH))
            {
                if (hFind.IsInvalid) return;

                do
                {
                    if (ct.IsCancellationRequested) break;

                    string name = data.cFileName;
                    if (string.IsNullOrEmpty(name) || name == "." || name == "..")
                        continue;

                    uint attrs = data.dwFileAttributes;
                    bool isDir = (attrs & FILE_ATTRIBUTE_DIRECTORY) != 0;

                    if (isDir)
                    {
                        string fullDirPath = JoinDisplayPath(dir, name);
                        DateTime dt = FileTimeToLocalDateTime(data.ftLastWriteTime);
                        filesOut.Add(new FileRecord
                        {
                            Name = name,
                            FullPath = fullDirPath,
                            IsDirectory = true,
                            Size = -1,
                            ModifiedDate = dt
                        });

                        // Sembolik baglantilari ve junction noktalarini atla (sonsuz dongu / cift kayit onlenir)
                        if ((attrs & FILE_ATTRIBUTE_REPARSE_POINT) == 0)
                        {
                            dirsOut.Add(fullDirPath);
                        }
                    }
                    else
                    {
                        long size = ((long)data.nFileSizeHigh << 32) | data.nFileSizeLow;
                        DateTime dt = FileTimeToLocalDateTime(data.ftLastWriteTime);

                        filesOut.Add(new FileRecord
                        {
                            Name = name,
                            FullPath = JoinDisplayPath(dir, name),
                            IsDirectory = false,
                            Size = size,
                            ModifiedDate = dt
                        });
                    }
                }
                while (FindNextFile(hFind, out data));
            }
        }
    }
}
