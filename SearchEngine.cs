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
        private readonly object _saveLock = new object();
        private volatile bool _cacheDirty = false;
        private const int CacheMagicHeaderV2 = 0x57465532; // "WFU2"
        private const int CacheMagicHeader = 0x57465533;   // "WFU3"

        private static readonly string CacheFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WizFileUltra",
            "file_cache.dat");

        public bool IsCacheDirty => _cacheDirty;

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
                if (_allFiles.Count > 0)
                {
                    _allFiles.Clear();
                    _cacheDirty = true;
                }
            }
        }

        public int RemoveDriveEntries(string driveRoot)
        {
            string prefix = NormalizeFolderPrefix(driveRoot);
            if (prefix == null) return 0;

            lock (_lock)
            {
                int removed = _allFiles.RemoveAll(r =>
                    r.FullPath != null &&
                    r.FullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
                if (removed > 0) _cacheDirty = true;
                return removed;
            }
        }

        public int RemoveFolderEntries(string folderPath)
        {
            string prefix = NormalizeFolderPrefix(folderPath);
            if (prefix == null) return 0;
            string exact = prefix.TrimEnd('\\');

            lock (_lock)
            {
                int removed = _allFiles.RemoveAll(r =>
                    r.FullPath != null &&
                    (r.FullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                     (exact.Length > 2 && string.Equals(r.FullPath, exact, StringComparison.OrdinalIgnoreCase))));
                if (removed > 0) _cacheDirty = true;
                return removed;
            }
        }

        public Dictionary<string, int> GetDriveFileCounts()
        {
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            lock (_lock)
            {
                for (int i = 0; i < _allFiles.Count; i++)
                {
                    string p = _allFiles[i].FullPath;
                    if (p != null && p.Length >= 3 && p[1] == ':' && p[2] == '\\')
                    {
                        string root = char.ToUpperInvariant(p[0]) + ":\\";
                        counts[root] = counts.TryGetValue(root, out int c) ? c + 1 : 1;
                    }
                }
            }
            return counts;
        }

        public bool HasEntriesForFolder(string folderPath)
        {
            string prefix = NormalizeFolderPrefix(folderPath);
            if (prefix == null) return false;
            string exact = prefix.TrimEnd('\\');

            lock (_lock)
            {
                for (int i = 0; i < _allFiles.Count; i++)
                {
                    string p = _allFiles[i].FullPath;
                    if (p == null) continue;
                    if (p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                        (exact.Length > 2 && string.Equals(p, exact, StringComparison.OrdinalIgnoreCase)))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        public void DeleteCache()
        {
            try
            {
                lock (_saveLock)
                {
                    if (File.Exists(CacheFilePath)) File.Delete(CacheFilePath);
                    string tempPath = CacheFilePath + ".tmp";
                    if (File.Exists(tempPath)) File.Delete(tempPath);
                    _cacheDirty = false;
                }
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
                    if (magic != CacheMagicHeader && magic != CacheMagicHeaderV2) return false;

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
                        _cacheDirty = false;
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
                lock (_saveLock)
                {
                    List<FileRecord> snapshot;
                    lock (_lock)
                    {
                        snapshot = new List<FileRecord>(_allFiles);
                    }

                    if (snapshot.Count == 0)
                    {
                        if (File.Exists(CacheFilePath)) File.Delete(CacheFilePath);
                        string emptyTmp = CacheFilePath + ".tmp";
                        if (File.Exists(emptyTmp)) File.Delete(emptyTmp);
                        _cacheDirty = false;
                        return;
                    }

                    string dir = Path.GetDirectoryName(CacheFilePath);
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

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
                    _cacheDirty = false;
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error("SaveToCache failed", ex);
            }
        }

        public async Task IndexDrivesAsync(
            List<DriveInfo> drivesToScan,
            bool replaceAll,
            IProgress<string> statusProgress,
            IProgress<int> countProgress,
            Action onPartialAvailable,
            CancellationToken ct)
        {
            if (replaceAll)
            {
                Clear();
            }

            try
            {
                int completedCount = 0;
                foreach (var drive in drivesToScan)
                {
                    if (ct.IsCancellationRequested) break;

                    if (!replaceAll)
                    {
                        RemoveDriveEntries(drive.Name);
                    }

                    statusProgress?.Report($"{Loc.Get("Scanning")} {drive.Name}");
                    int driveBaseCount = completedCount;
                    var sw = Stopwatch.StartNew();
                    long lastUiNotifyMs = 0;
                    bool usedBatch = false;
                    int batchCount = 0;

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
                                    _cacheDirty = true;
                                    batchCount += batch.Count;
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
                                _cacheDirty = true;
                                completedCount += records.Count;
                            }
                            else
                            {
                                completedCount += batchCount;
                            }
                        }
                    }, CancellationToken.None);

                    countProgress?.Report(completedCount);
                    onPartialAvailable?.Invoke();
                }
            }
            catch (OperationCanceledException) { }

            await Task.Run(() => SaveToCache());
        }

        public async Task IndexFolderAsync(
            string folderPath,
            IProgress<string> statusProgress,
            IProgress<int> countProgress,
            Action onPartialAvailable,
            CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
                return;

            RemoveFolderEntries(folderPath);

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
                            _cacheDirty = true;
                        }
                        long now = sw.ElapsedMilliseconds;
                        if (now - lastUiNotifyMs > 600)
                        {
                            lastUiNotifyMs = now;
                            onPartialAvailable?.Invoke();
                        }
                    });
            }, CancellationToken.None);

            await Task.Run(() => SaveToCache());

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

            bool hasQueryFilters = andNameTokens.Count > 0 || andPathTokens.Count > 0 || andWildcards.Count > 0 || orTokens.Count > 0;
            bool useRelevanceOrder = hasQueryFilters && sortCol == SortColumn.Name && sortAscending;

            var tier0Folders = new List<FileRecord>();
            var tier1Files = new List<FileRecord>();
            var tier2Inside = new List<FileRecord>(Math.Min(maxResults, 10000));

            for (int i = 0; i < snapshot.Length; i++)
            {
                if ((i & 4095) == 0 && ct.IsCancellationRequested)
                    return new List<FileRecord>();

                var file = snapshot[i];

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

                // Uzanti filtresi varsa yalnizca o uzantidaki dosyalari goster
                if (extSet.Count > 0 && (file.IsDirectory || !extSet.Contains(file.Extension)))
                    continue;

                // Yol arama tokenlari (\ veya / iceren sorgular)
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

                // Surucu harfi (C:\) disindaki yol: klasor isimleri + dosya adi
                string pathNoDrive = (fullPath.Length > 3 && fullPath[1] == ':' && fullPath[2] == '\\')
                    ? fullPath.Substring(3)
                    : fullPath;

                bool nameMatchedAll = true;
                bool pathMatchedAll = true;

                // Kelime (AND) tokenlari: hem ada hem klasor yoluna bak
                if (andNameTokens.Count > 0)
                {
                    for (int t = 0; t < andNameTokens.Count; t++)
                    {
                        string tok = andNameTokens[t];
                        if (name.IndexOf(tok, StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            nameMatchedAll = false;
                        }
                        if (pathNoDrive.IndexOf(tok, StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            pathMatchedAll = false;
                            break;
                        }
                    }
                    if (!pathMatchedAll) continue;
                }

                // Joker (* / ?) eslesmeleri: ad veya herhangi bir ust klasor adi eslesebilir
                if (andWildcards.Count > 0)
                {
                    for (int w = 0; w < andWildcards.Count; w++)
                    {
                        string pat = andWildcards[w];
                        if (!WildcardMatch(name, pat))
                        {
                            nameMatchedAll = false;
                            if (!PathContainsWildcardSegment(pathNoDrive, pat))
                            {
                                pathMatchedAll = false;
                                break;
                            }
                        }
                    }
                    if (!pathMatchedAll) continue;
                }

                // OR (|) tokenlari
                if (orTokens.Count > 0)
                {
                    for (int o = 0; o < orTokens.Count; o++)
                    {
                        string[] group = orTokens[o];
                        bool nameGroupMatched = false;
                        bool pathGroupMatched = false;
                        for (int g = 0; g < group.Length; g++)
                        {
                            if (name.IndexOf(group[g], StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                nameGroupMatched = true;
                                pathGroupMatched = true;
                                break;
                            }
                            if (pathNoDrive.IndexOf(group[g], StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                pathGroupMatched = true;
                            }
                        }
                        if (!nameGroupMatched) nameMatchedAll = false;
                        if (!pathGroupMatched)
                        {
                            pathMatchedAll = false;
                            break;
                        }
                    }
                    if (!pathMatchedAll) continue;
                }

                if (!hasQueryFilters)
                {
                    if (file.IsDirectory)
                    {
                        if (tier0Folders.Count < maxResults) tier0Folders.Add(file);
                    }
                    else if (tier1Files.Count < maxResults)
                    {
                        tier1Files.Add(file);
                    }
                    if (tier0Folders.Count + tier1Files.Count >= maxResults)
                        break;
                }
                else if (nameMatchedAll)
                {
                    if (file.IsDirectory)
                    {
                        if (tier0Folders.Count < maxResults) tier0Folders.Add(file);
                    }
                    else if (tier1Files.Count < maxResults)
                    {
                        tier1Files.Add(file);
                    }
                }
                else if (tier2Inside.Count < maxResults)
                {
                    tier2Inside.Add(file);
                }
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

            if (useRelevanceOrder)
            {
                tier0Folders.Sort(comp);
                tier1Files.Sort(comp);
                tier2Inside.Sort((a, b) =>
                {
                    int dirCmp = b.IsDirectory.CompareTo(a.IsDirectory);
                    return dirCmp != 0 ? dirCmp : comp(a, b);
                });

                var merged = new List<FileRecord>(Math.Min(maxResults, tier0Folders.Count + tier1Files.Count + tier2Inside.Count));
                AddUpToLimit(merged, tier0Folders, maxResults);
                AddUpToLimit(merged, tier1Files, maxResults);
                AddUpToLimit(merged, tier2Inside, maxResults);
                return merged;
            }

            var results = new List<FileRecord>(Math.Min(maxResults, tier0Folders.Count + tier1Files.Count + tier2Inside.Count));
            AddUpToLimit(results, tier0Folders, maxResults);
            AddUpToLimit(results, tier1Files, maxResults);
            AddUpToLimit(results, tier2Inside, maxResults);

            if (sortAscending)
                results.Sort(comp);
            else
                results.Sort((a, b) => comp(b, a));

            return results;
        }

        private static void AddUpToLimit(List<FileRecord> dest, List<FileRecord> source, int limit)
        {
            for (int i = 0; i < source.Count && dest.Count < limit; i++)
            {
                dest.Add(source[i]);
            }
        }

        private static bool PathContainsWildcardSegment(string pathNoDrive, string pattern)
        {
            int start = 0;
            while (start < pathNoDrive.Length)
            {
                int slash = pathNoDrive.IndexOf('\\', start);
                int len = (slash < 0 ? pathNoDrive.Length : slash) - start;
                if (len > 0 && WildcardMatch(pathNoDrive.Substring(start, len), pattern))
                    return true;
                if (slash < 0) break;
                start = slash + 1;
            }
            return false;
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
