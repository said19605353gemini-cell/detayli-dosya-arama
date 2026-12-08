using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace WizFileUltra
{
    public class SearchFilterOptions
    {
        public string Query { get; set; } = "";
        public string TargetDrive { get; set; } = "";
        public string TargetFolder { get; set; } = "";
        public string CustomExtensions { get; set; } = "";
    }

    public enum SortColumn
    {
        Name,
        Path,
        Extension,
        Size,
        Date
    }

    public class SearchEngine
    {
        private List<FileRecord> _allFiles = new List<FileRecord>();
        private readonly object _lock = new object();
        private const int CacheMagicHeader = 0x57465532; // "WFU2"

        private static readonly string CacheFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WizFileUltra",
            "file_cache.dat");

        public int TotalFilesCount
        {
            get
            {
                lock (_lock) return _allFiles.Count;
            }
        }

        public void Clear()
        {
            lock (_lock)
            {
                _allFiles.Clear();
            }
        }

        public void DeleteCache()
        {
            try
            {
                if (File.Exists(CacheFilePath)) File.Delete(CacheFilePath);
                string tempPath = CacheFilePath + ".tmp";
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
            catch (Exception ex)
            {
                AppLogger.Error("DeleteCache failed", ex);
            }
        }

        public Task<bool> LoadFromCacheAsync()
        {
            return Task.Run(() => LoadFromCache());
        }

        public bool LoadFromCache()
        {
            try
            {
                if (!File.Exists(CacheFilePath)) return false;

                using (var fs = new FileStream(CacheFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024))
                using (var br = new BinaryReader(fs))
                {
                    if (fs.Length < 8) return false;
                    int magic = br.ReadInt32();
                    if (magic != CacheMagicHeader) return false;

                    int count = br.ReadInt32();
                    if (count < 0 || count > 20_000_000) return false;

                    var list = new List<FileRecord>(count);
                    for (int i = 0; i < count; i++)
                    {
                        var rec = new FileRecord
                        {
                            Name = br.ReadString(),
                            FullPath = br.ReadString(),
                            IsDirectory = br.ReadBoolean(),
                            Size = br.ReadInt64(),
                            ModifiedDate = DateTime.FromBinary(br.ReadInt64())
                        };
                        list.Add(rec);
                    }

                    lock (_lock)
                    {
                        _allFiles = list;
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error("LoadFromCache failed", ex);
                return false;
            }
        }

        public void SaveToCache()
        {
            try
            {
                string dir = Path.GetDirectoryName(CacheFilePath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                List<FileRecord> snapshot;
                lock (_lock)
                {
                    snapshot = new List<FileRecord>(_allFiles);
                }

                string tempPath = CacheFilePath + ".tmp";
                using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024))
                using (var bw = new BinaryWriter(fs))
                {
                    bw.Write(CacheMagicHeader);
                    bw.Write(snapshot.Count);
                    for (int i = 0; i < snapshot.Count; i++)
                    {
                        var rec = snapshot[i];
                        bw.Write(rec.Name ?? "");
                        bw.Write(rec.FullPath ?? "");
                        bw.Write(rec.IsDirectory);
                        bw.Write(rec.Size);
                        bw.Write(rec.ModifiedDate.ToBinary());
                    }
                }

                if (File.Exists(CacheFilePath)) File.Delete(CacheFilePath);
                File.Move(tempPath, CacheFilePath);
            }
            catch (Exception ex)
            {
                AppLogger.Error("SaveToCache failed", ex);
            }
        }

        public async Task IndexDrivesAsync(
            List<DriveInfo> drivesToScan,
            IProgress<string> statusProgress,
            IProgress<int> countProgress,
            Action onPartialAvailable,
            CancellationToken ct)
        {
            Clear();

            try
            {
                int completedCount = 0;
                foreach (var drive in drivesToScan)
                {
                    if (ct.IsCancellationRequested) break;

                    statusProgress?.Report($"{Loc.Get("Scanning")} {drive.Name}");
                    int driveBaseCount = completedCount;
                    var sw = Stopwatch.StartNew();
                    long lastUiNotifyMs = 0;
                    bool usedBatch = false;

                    await Task.Run(() =>
                    {
                        var records = UsnJournalReader.ScanDriveMFT(
                            drive,
                            count => countProgress?.Report(driveBaseCount + count),
                            ct,
                            batch =>
                            {
                                usedBatch = true;
                                lock (_lock)
                                {
                                    _allFiles.AddRange(batch);
                                }
                                long now = sw.ElapsedMilliseconds;
                                if (now - lastUiNotifyMs > 800)
                                {
                                    lastUiNotifyMs = now;
                                    onPartialAvailable?.Invoke();
                                }
                            });

                        lock (_lock)
                        {
                            if (!usedBatch && records.Count > 0)
                            {
                                _allFiles.AddRange(records);
                            }
                            completedCount = _allFiles.Count;
                        }
                    }, CancellationToken.None);

                    countProgress?.Report(completedCount);
                    onPartialAvailable?.Invoke();
                }
            }
            catch (OperationCanceledException) { }

            if (TotalFilesCount > 0)
            {
                await Task.Run(() => SaveToCache());
            }
        }

        public async Task IndexFolderAsync(
            string folderPath,
            IProgress<string> statusProgress,
            IProgress<int> countProgress,
            Action onPartialAvailable,
            CancellationToken ct)
        {
            Clear();
            if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
                return;

            statusProgress?.Report($"{Loc.Get("Scanning")} {folderPath}");
            var sw = Stopwatch.StartNew();
            long lastUiNotifyMs = 0;

            await Task.Run(() =>
            {
                UsnJournalReader.FastEnumerateDirectory(
                    folderPath,
                    count => countProgress?.Report(count),
                    ct,
                    batch =>
                    {
                        lock (_lock)
                        {
                            _allFiles.AddRange(batch);
                        }
                        long now = sw.ElapsedMilliseconds;
                        if (now - lastUiNotifyMs > 600)
                        {
                            lastUiNotifyMs = now;
                            onPartialAvailable?.Invoke();
                        }
                    });
            }, CancellationToken.None);

            if (TotalFilesCount > 0)
            {
                await Task.Run(() => SaveToCache());
            }

            countProgress?.Report(TotalFilesCount);
            onPartialAvailable?.Invoke();
        }

        public Task<List<FileRecord>> SearchAsync(
            SearchFilterOptions options,
            SortColumn sortCol,
            bool sortAscending,
            int maxResults,
            CancellationToken ct)
        {
            FileRecord[] snapshot;
            lock (_lock)
            {
                snapshot = _allFiles.ToArray();
            }

            return Task.Run(() => SearchInternal(snapshot, options, sortCol, sortAscending, maxResults, ct), ct);
        }

        private static List<FileRecord> SearchInternal(
            FileRecord[] snapshot,
            SearchFilterOptions options,
            SortColumn sortCol,
            bool sortAscending,
            int maxResults,
            CancellationToken ct)
        {
            var rawTokens = string.IsNullOrWhiteSpace(options.Query)
                ? new string[0]
                : options.Query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

            var andNameTokens = new List<string>();
            var andPathTokens = new List<string>();
            var andWildcards = new List<string>();
            var orTokens = new List<string[]>();
            var queryExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var rawTok in rawTokens)
            {
                string tok = rawTok.Trim();
                if (string.IsNullOrEmpty(tok)) continue;

                // *.ext (ornek: *.pdf) destegi
                if (tok.StartsWith("*.") && tok.Length > 2 && tok.IndexOf('*', 1) < 0 && tok.IndexOf('?') < 0)
                {
                    queryExtensions.Add(tok.Substring(1).ToLowerInvariant());
                }
                else if (tok.StartsWith(".") && tok.Length > 1 && !tok.Contains("\\") && !tok.Contains("/"))
                {
                    queryExtensions.Add(tok.ToLowerInvariant());
                }
                else if (tok.Contains("|"))
                {
                    var parts = tok.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length > 0) orTokens.Add(parts);
                }
                else if (tok.Contains("\\") || tok.Contains("/"))
                {
                    andPathTokens.Add(tok.Replace('/', '\\'));
                }
                else if (tok.Contains("*") || tok.Contains("?"))
                {
                    andWildcards.Add(tok);
                }
                else
                {
                    andNameTokens.Add(tok);
                }
            }

            var extSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(options.CustomExtensions))
            {
                var parts = options.CustomExtensions.Split(new[] { ' ', ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var p in parts)
                {
                    string clean = p.Trim();
                    if (clean.StartsWith("*.")) clean = clean.Substring(1);
                    if (!clean.StartsWith(".")) clean = "." + clean;
                    if (clean.Length > 1) extSet.Add(clean.ToLowerInvariant());
                }
            }
            if (queryExtensions.Count > 0)
            {
                extSet.UnionWith(queryExtensions);
            }

            string drivePrefix = NormalizeFolderPrefix(options.TargetDrive);
            string folderPrefix = NormalizeFolderPrefix(options.TargetFolder);

            var results = new List<FileRecord>(Math.Min(maxResults, 10000));

            for (int i = 0; i < snapshot.Length; i++)
            {
                if ((i & 4095) == 0 && ct.IsCancellationRequested)
                    return new List<FileRecord>();

                var file = snapshot[i];
                if (file.IsDirectory) continue;

                string name = file.Name;
                if (string.IsNullOrEmpty(name)) continue;

                string fullPath = file.FullPath;
                if (string.IsNullOrEmpty(fullPath)) continue;

                // Surucu siniri
                if (drivePrefix != null && !fullPath.StartsWith(drivePrefix, StringComparison.OrdinalIgnoreCase))
                    continue;

                // Hedef klasor siniri
                if (folderPrefix != null && !fullPath.StartsWith(folderPrefix, StringComparison.OrdinalIgnoreCase))
                    continue;

                // Uzanti filtresi
                if (extSet.Count > 0 && !extSet.Contains(file.Extension))
                    continue;

                // Yol arama tokenlari
                if (andPathTokens.Count > 0)
                {
                    bool matched = true;
                    for (int p = 0; p < andPathTokens.Count; p++)
                    {
                        if (fullPath.IndexOf(andPathTokens[p], StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            matched = false;
                            break;
                        }
                    }
                    if (!matched) continue;
                }

                // Dosya adi AND tokenlari
                if (andNameTokens.Count > 0)
                {
                    bool matched = true;
                    for (int t = 0; t < andNameTokens.Count; t++)
                    {
                        if (name.IndexOf(andNameTokens[t], StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            matched = false;
                            break;
                        }
                    }
                    if (!matched) continue;
                }

                // Joker (* / ?) eslesmeleri
                if (andWildcards.Count > 0)
                {
                    bool matched = true;
                    for (int w = 0; w < andWildcards.Count; w++)
                    {
                        if (!WildcardMatch(name, andWildcards[w]))
                        {
                            matched = false;
                            break;
                        }
                    }
                    if (!matched) continue;
                }

                // OR (|) tokenlari
                if (orTokens.Count > 0)
                {
                    bool anyGroupFailed = false;
                    foreach (var group in orTokens)
                    {
                        bool groupMatched = false;
                        for (int g = 0; g < group.Length; g++)
                        {
                            if (name.IndexOf(group[g], StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                groupMatched = true;
                                break;
                            }
                        }
                        if (!groupMatched)
                        {
                            anyGroupFailed = true;
                            break;
                        }
                    }
                    if (anyGroupFailed) continue;
                }

                results.Add(file);
                if (results.Count >= maxResults)
                    break;
            }

            if (ct.IsCancellationRequested)
                return new List<FileRecord>();

            Comparison<FileRecord> comp;
            switch (sortCol)
            {
                case SortColumn.Path:
                    comp = (a, b) => string.Compare(a.DirectoryPath, b.DirectoryPath, StringComparison.OrdinalIgnoreCase);
                    break;
                case SortColumn.Extension:
                    comp = (a, b) => string.Compare(a.Extension, b.Extension, StringComparison.OrdinalIgnoreCase);
                    break;
                case SortColumn.Size:
                    comp = (a, b) => a.Size.CompareTo(b.Size);
                    break;
                case SortColumn.Date:
                    comp = (a, b) => a.ModifiedDate.CompareTo(b.ModifiedDate);
                    break;
                case SortColumn.Name:
                default:
                    comp = (a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                    break;
            }

            if (sortAscending)
                results.Sort(comp);
            else
                results.Sort((a, b) => comp(b, a));

            return results;
        }

        private static string NormalizeFolderPrefix(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder)) return null;
            string clean = folder.Trim();
            if (!clean.EndsWith("\\")) clean += "\\";
            return clean;
        }

        private static bool WildcardMatch(string text, string pattern)
        {
            int ti = 0, pi = 0, starIdx = -1, matchIdx = 0;
            while (ti < text.Length)
            {
                if (pi < pattern.Length && (pattern[pi] == '?' || char.ToUpperInvariant(pattern[pi]) == char.ToUpperInvariant(text[ti])))
                {
                    ti++;
                    pi++;
                }
                else if (pi < pattern.Length && pattern[pi] == '*')
                {
                    starIdx = pi;
                    matchIdx = ti;
                    pi++;
                }
                else if (starIdx != -1)
                {
                    pi = starIdx + 1;
                    matchIdx++;
                    ti = matchIdx;
                }
                else
                {
                    return false;
                }
            }

            while (pi < pattern.Length && pattern[pi] == '*')
                pi++;

            return pi == pattern.Length;
        }

        public static void EnrichVisibleMetadataAsync(
            List<FileRecord> records,
            CancellationToken ct,
            Action<Action> runOnUiThread)
        {
            if (records == null || records.Count == 0) return;

            int limit = Math.Min(records.Count, 400);
            Task.Run(() =>
            {
                for (int i = 0; i < limit; i++)
                {
                    if (ct.IsCancellationRequested) return;
                    var rec = records[i];
                    if (rec.Size >= 0 || rec.IsDirectory || string.IsNullOrEmpty(rec.FullPath))
                        continue;

                    try
                    {
                        var fi = new FileInfo(rec.FullPath);
                        if (fi.Exists)
                        {
                            long size = fi.Length;
                            DateTime dt = fi.LastWriteTime;
                            runOnUiThread(() =>
                            {
                                rec.Size = size;
                                rec.ModifiedDate = dt;
                            });
                        }
                    }
                    catch { }
                }
            }, ct);
        }
    }
}
