using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace WizFileUltra
{
    public partial class MainWindow : Window
    {
        private readonly SearchEngine _engine = new SearchEngine();
        private List<FileRecord> _currentResults = new List<FileRecord>();
        private CancellationTokenSource _scanCts;
        private CancellationTokenSource _searchCts;
        private CancellationTokenSource _metaCts;

        private readonly DispatcherTimer _debounceTimer;
        private readonly DispatcherTimer _historySaveTimer;
        private readonly Dictionary<string, string> _driveBaseLabels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private AppSettings _settings = new AppSettings();
        private SortColumn _currentSortCol = SortColumn.Name;
        private bool _sortAscending = true;
        private bool _isScanning = false;
        private bool _isClosing = false;
        private bool _isInitializing = true;
        private bool _rightClickedOnRow = false;
        private string _selectedFolderPath = "";

        public MainWindow()
        {
            InitializeComponent();
            _engine.Clear();

            _debounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _debounceTimer.Tick += (s, e) =>
            {
                _debounceTimer.Stop();
                if (!_isInitializing) SaveUserSettings();
                TriggerSearchAsync();
            };

            _historySaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            _historySaveTimer.Tick += (s, e) =>
            {
                _historySaveTimer.Stop();
                if (!_isInitializing) RecordCurrentSearchToHistory(saveNow: true);
            };

            Loaded += async (s, e) =>
            {
                _isInitializing = true;
                _settings = AppSettings.Load();
                string lang = string.IsNullOrEmpty(_settings.Language) ? "tr" : _settings.Language;
                SelectLanguageCombo(lang);
                ApplyLanguage(lang, triggerSearch: false);

                PopulateDrives();

                // En son kullanilan arama, uzanti, surucu ve klasor ayarlarini geri yukle
                TxtSearch.Text = _settings.SearchText ?? "";
                TxtCustomExt.Text = _settings.CustomExtensions ?? "";
                SelectDriveCombo(_settings.SelectedDrive ?? "");

                if (!string.IsNullOrEmpty(_settings.SelectedFolder) && Directory.Exists(_settings.SelectedFolder))
                {
                    _selectedFolderPath = _settings.SelectedFolder;
                    TxtSelectedFolder.Text = _selectedFolderPath;
                    BorderSelectedFolder.Visibility = Visibility.Visible;
                }
                else
                {
                    ClearSelectedFolderUiOnly();
                }

                UpdateHistoryButtonState();
                CmbLanguage.SelectionChanged += CmbLanguage_SelectionChanged;
                CmbDrives.SelectionChanged += CmbDrives_SelectionChanged;
                _isInitializing = false;
                TxtSearch.Focus();

                // Tekrar tara demeden disk taramasi yapmaz; C:\, D:\ vb. tum taranmis verileri yukler
                bool hasCache = await _engine.LoadFromCacheAsync();
                if (!_isClosing)
                {
                    UpdateDriveComboLabels();
                    UpdateStatusBarSummary();
                    if (hasCache && _engine.TotalFilesCount > 0)
                    {
                        TriggerSearchAsync();
                    }
                    else
                    {
                        UpdateStatusBarCountOnly();
                    }
                }
            };

            Closing += (s, e) =>
            {
                _isClosing = true;
                _debounceTimer.Stop();
                _historySaveTimer.Stop();
                _scanCts?.Cancel();
                _searchCts?.Cancel();
                _metaCts?.Cancel();
                RecordCurrentSearchToHistory(saveNow: false);
                SaveUserSettings();
                if (_engine.IsCacheDirty)
                {
                    _engine.SaveToCache();
                }
            };
        }

        private void SelectLanguageCombo(string lang)
        {
            for (int i = 0; i < CmbLanguage.Items.Count; i++)
            {
                if ((CmbLanguage.Items[i] as ComboBoxItem)?.Tag?.ToString() == lang)
                {
                    CmbLanguage.SelectedIndex = i;
                    return;
                }
            }
        }

        private void PopulateDrives()
        {
            CmbDrives.Items.Clear();
            _driveBaseLabels.Clear();
            CmbDrives.Items.Add(new ComboBoxItem { Content = Loc.Get("AllDrives"), Tag = "" });

            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable))
                    {
                        string baseLabel = $"{d.Name} ({d.DriveFormat})";
                        _driveBaseLabels[d.Name] = baseLabel;
                        CmbDrives.Items.Add(new ComboBoxItem
                        {
                            Content = baseLabel,
                            Tag = d.Name
                        });
                    }
                }
                catch { }
            }

            CmbDrives.SelectedIndex = 0;
            UpdateDriveComboLabels();
        }

        private void UpdateDriveComboLabels()
        {
            var counts = _engine.GetDriveFileCounts();
            int total = _engine.TotalFilesCount;

            for (int i = 0; i < CmbDrives.Items.Count; i++)
            {
                if (CmbDrives.Items[i] is ComboBoxItem item)
                {
                    string tag = item.Tag as string ?? "";
                    if (string.IsNullOrEmpty(tag))
                    {
                        item.Content = total > 0 ? $"{Loc.Get("AllDrives")}  ({total:N0})" : Loc.Get("AllDrives");
                    }
                    else
                    {
                        string baseLabel = _driveBaseLabels.TryGetValue(tag, out string b) ? b : tag;
                        if (counts.TryGetValue(tag, out int cnt) && cnt > 0)
                        {
                            item.Content = $"{baseLabel}  ✓ {cnt:N0}";
                        }
                        else
                        {
                            item.Content = baseLabel;
                        }
                    }
                }
            }
        }

        private void SelectDriveCombo(string driveTag)
        {
            if (string.IsNullOrEmpty(driveTag))
            {
                CmbDrives.SelectedIndex = 0;
                return;
            }
            for (int i = 0; i < CmbDrives.Items.Count; i++)
            {
                if (CmbDrives.Items[i] is ComboBoxItem item &&
                    string.Equals(item.Tag as string, driveTag, StringComparison.OrdinalIgnoreCase))
                {
                    CmbDrives.SelectedIndex = i;
                    return;
                }
            }
            CmbDrives.SelectedIndex = 0;
        }

        private void SaveUserSettings()
        {
            string selectedDriveTag = (CmbDrives.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            _settings.Language = Loc.CurrentLanguage;
            _settings.SearchText = TxtSearch?.Text ?? "";
            _settings.CustomExtensions = TxtCustomExt?.Text ?? "";
            _settings.SelectedDrive = selectedDriveTag;
            _settings.SelectedFolder = _selectedFolderPath ?? "";
            _settings.Save();
        }

        private void RecordCurrentSearchToHistory(bool saveNow)
        {
            string query = TxtSearch?.Text?.Trim();
            if (string.IsNullOrEmpty(query)) return;
            _settings.AddSearchHistory(query);
            UpdateHistoryButtonState();
            if (saveNow) SaveUserSettings();
        }

        private void UpdateHistoryButtonState()
        {
            if (BtnHistory == null) return;
            bool hasItems = _settings?.SearchHistory != null && _settings.SearchHistory.Count > 0;
            BtnHistory.Visibility = hasItems ? Visibility.Visible : Visibility.Collapsed;
            BtnHistory.ToolTip = Loc.Get("SearchHistoryTip");
        }

        private void UpdateStatusBarSummary(string statusPrefix = null)
        {
            if (_isScanning || TxtStatus == null) return;

            if (_engine.TotalFilesCount == 0)
            {
                TxtStatus.Text = statusPrefix ?? Loc.Get("FirstScanHint");
                return;
            }

            string prefix = statusPrefix ?? Loc.Get("Ready");
            var counts = _engine.GetDriveFileCounts();
            string selectedDriveTag = (CmbDrives.SelectedItem as ComboBoxItem)?.Tag as string ?? "";

            if (!string.IsNullOrEmpty(_selectedFolderPath))
            {
                if (!_engine.HasEntriesForFolder(_selectedFolderPath))
                {
                    TxtStatus.Text = $"⚠ {_selectedFolderPath}: {Loc.Get("DriveNotScannedHint")}";
                }
                else
                {
                    TxtStatus.Text = $"{prefix} — {_selectedFolderPath} • {Loc.Get("TotalFiles")}: {_engine.TotalFilesCount:N0} ({Loc.Get("CachedHint")})";
                }
                return;
            }

            if (!string.IsNullOrEmpty(selectedDriveTag))
            {
                if (!counts.TryGetValue(selectedDriveTag, out int driveCount) || driveCount == 0)
                {
                    TxtStatus.Text = $"⚠ {selectedDriveTag.TrimEnd('\\')}: {Loc.Get("DriveNotScannedHint")}";
                }
                else
                {
                    TxtStatus.Text = $"{prefix} — {selectedDriveTag.TrimEnd('\\')} ({driveCount:N0} {Loc.Get("SavedLabel")}) • {Loc.Get("TotalFiles")}: {_engine.TotalFilesCount:N0} ({Loc.Get("CachedHint")})";
                }
                return;
            }

            var driveParts = counts
                .OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
                .Select(kv => $"{kv.Key.TrimEnd('\\')} ({kv.Value:N0})")
                .ToList();

            string summary = driveParts.Count > 0
                ? string.Join(", ", driveParts)
                : $"{_engine.TotalFilesCount:N0} {Loc.Get("FilesCount")}";

            TxtStatus.Text = $"{prefix} — {summary} • {Loc.Get("TotalFiles")}: {_engine.TotalFilesCount:N0} ({Loc.Get("CachedHint")})";
        }

        private void CmbDrives_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CmbDrives.SelectedItem == null || _isInitializing) return;

            if (!string.IsNullOrEmpty(_selectedFolderPath))
            {
                ClearSelectedFolderUiOnly();
            }
            SaveUserSettings();
            UpdateStatusBarSummary();
            TriggerSearchAsync();
        }

        private void CmbLanguage_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CmbLanguage?.SelectedItem == null || _isInitializing) return;
            string lang = (CmbLanguage.SelectedItem as ComboBoxItem)?.Tag?.ToString()?.ToLowerInvariant();
            if (string.IsNullOrEmpty(lang)) lang = "tr";
            ApplyLanguage(lang, triggerSearch: false);
            UpdateDriveComboLabels();
            UpdateStatusBarSummary();
            UpdateStatusBarCountOnly();
            SaveUserSettings();
        }

        private void ApplyLanguage(string lang, bool triggerSearch)
        {
            Loc.CurrentLanguage = lang;
            FlowDirection = lang == "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

            Title = Loc.Get("Title");
            TxtSearchHint.Text = Loc.Get("SearchHint");
            BtnClearSearch.ToolTip = Loc.Get("ClearSearch");
            if (BtnHistory != null) BtnHistory.ToolTip = Loc.Get("SearchHistoryTip");
            BtnScanToggle.Content = _isScanning ? Loc.Get("Stop") : Loc.Get("Rescan");

            LblLocation.Text = Loc.Get("Location");
            BtnChooseFolder.Content = Loc.Get("ChooseFolder");
            BtnResetFolder.ToolTip = Loc.Get("ResetFolder");
            LblExtensions.Text = Loc.Get("Extensions");
            TxtExtHint.Text = Loc.Get("ExtHint");

            ColName.Header = Loc.Get("ColName");
            ColPath.Header = Loc.Get("ColPath");
            ColExt.Header = Loc.Get("ColExt");
            ColSize.Header = Loc.Get("ColSize");
            ColDate.Header = Loc.Get("ColDate");

            MenuOpen.Header = Loc.Get("MenuOpen");
            MenuOpenFolder.Header = Loc.Get("MenuOpenFolder");
            MenuCopyPath.Header = Loc.Get("MenuCopyPath");
            MenuCopyDir.Header = Loc.Get("MenuCopyDir");

            if (!_isScanning)
            {
                UpdateStatusBarSummary();
            }

            if (triggerSearch)
            {
                TriggerSearchAsync();
            }
        }

        private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (DgResults == null || _isInitializing) return;
            _debounceTimer.Stop();
            _debounceTimer.Start();
            _historySaveTimer.Stop();
            if (!string.IsNullOrWhiteSpace(TxtSearch.Text))
            {
                _historySaveTimer.Start();
            }
        }

        private void BtnClearSearch_Click(object sender, RoutedEventArgs e)
        {
            TxtSearch.Clear();
            TxtSearch.Focus();
            SaveUserSettings();
        }

        private void BtnHistory_Click(object sender, RoutedEventArgs e)
        {
            if (_settings?.SearchHistory == null || _settings.SearchHistory.Count == 0)
                return;

            var menu = new ContextMenu();
            foreach (string query in _settings.SearchHistory)
            {
                string captured = query;
                var item = new MenuItem
                {
                    Header = new TextBlock { Text = $"🔍 {captured}" }
                };
                item.Click += (s, args) =>
                {
                    TxtSearch.Text = captured;
                    TxtSearch.CaretIndex = captured.Length;
                    TxtSearch.Focus();
                    TriggerSearchAsync();
                    SaveUserSettings();
                };
                menu.Items.Add(item);
            }

            menu.Items.Add(new Separator());
            var clearItem = new MenuItem
            {
                Header = new TextBlock { Text = $"🗑 {Loc.Get("ClearHistory")}" }
            };
            clearItem.Click += (s, args) =>
            {
                _settings.SearchHistory.Clear();
                UpdateHistoryButtonState();
                SaveUserSettings();
            };
            menu.Items.Add(clearItem);

            menu.PlacementTarget = BtnHistory;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        private async void BtnScanToggle_Click(object sender, RoutedEventArgs e)
        {
            if (_isScanning)
            {
                _scanCts?.Cancel();
                TxtStatus.Text = Loc.Get("Stopping");
            }
            else
            {
                await StartScanAsync();
            }
        }

        private void BtnChooseFolder_Click(object sender, RoutedEventArgs e)
        {
            using (var fbd = new System.Windows.Forms.FolderBrowserDialog())
            {
                if (!string.IsNullOrEmpty(_selectedFolderPath) && Directory.Exists(_selectedFolderPath))
                {
                    fbd.SelectedPath = _selectedFolderPath;
                }

                if (fbd.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrEmpty(fbd.SelectedPath))
                {
                    _selectedFolderPath = fbd.SelectedPath;
                    TxtSelectedFolder.Text = _selectedFolderPath;
                    BorderSelectedFolder.Visibility = Visibility.Visible;
                    SaveUserSettings();
                    UpdateStatusBarSummary();
                    TriggerSearchAsync();
                }
            }
        }

        private void BtnResetFolder_Click(object sender, RoutedEventArgs e)
        {
            ClearSelectedFolderUiOnly();
            SaveUserSettings();
            UpdateStatusBarSummary();
            TriggerSearchAsync();
        }

        private void ClearSelectedFolderUiOnly()
        {
            _selectedFolderPath = "";
            TxtSelectedFolder.Text = "";
            BorderSelectedFolder.Visibility = Visibility.Collapsed;
        }

        private void SetScanState(bool scanning)
        {
            _isScanning = scanning;
            BtnScanToggle.Content = scanning ? Loc.Get("Stop") : Loc.Get("Rescan");
            BtnScanToggle.Style = (Style)FindResource(scanning ? "DangerBtn" : "PrimaryBtn");
            BtnChooseFolder.IsEnabled = !scanning;
            BtnResetFolder.IsEnabled = !scanning;
            CmbDrives.IsEnabled = !scanning;
            PbStatus.Visibility = scanning ? Visibility.Visible : Visibility.Collapsed;
        }

        private async Task StartScanAsync()
        {
            _scanCts?.Cancel();
            _searchCts?.Cancel();
            _metaCts?.Cancel();
            _scanCts = new CancellationTokenSource();
            CancellationToken ct = _scanCts.Token;

            SetScanState(true);

            bool isFolderScan = !string.IsNullOrEmpty(_selectedFolderPath) && Directory.Exists(_selectedFolderPath);
            string selectedDriveTag = (CmbDrives.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            bool replaceAll = !isFolderScan && string.IsNullOrEmpty(selectedDriveTag);

            // Yalnizca yeniden taranan hedefin (or. C:\, D:\ veya secilen klasor) eski verilerini temizle; diger suruculeri koru
            if (isFolderScan)
            {
                _engine.RemoveFolderEntries(_selectedFolderPath);
            }
            else if (replaceAll)
            {
                _engine.Clear();
            }
            else
            {
                _engine.RemoveDriveEntries(selectedDriveTag);
            }

            UpdateDriveComboLabels();
            _currentResults = new List<FileRecord>();
            DgResults.ItemsSource = null;
            UpdateStatusBarCountOnly();

            var statusProg = new Progress<string>(s =>
            {
                if (!_isClosing) TxtStatus.Text = s;
            });

            var countProg = new Progress<int>(c =>
            {
                if (!_isClosing) TxtCount.Text = $"{c:N0} {Loc.Get("FilesCount")}";
            });

            Action onPartialAvailable = () =>
            {
                if (_isClosing) return;
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                {
                    if (_isClosing) return;
                    bool hasActiveFilter = !string.IsNullOrWhiteSpace(TxtSearch.Text) || !string.IsNullOrWhiteSpace(TxtCustomExt.Text);
                    if (hasActiveFilter || _currentResults.Count < 1000)
                    {
                        TriggerSearchAsync();
                    }
                }));
            };

            try
            {
                if (isFolderScan)
                {
                    await _engine.IndexFolderAsync(_selectedFolderPath, statusProg, countProg, onPartialAvailable, ct);
                }
                else
                {
                    var drives = GetDrivesToScan();
                    await _engine.IndexDrivesAsync(drives, replaceAll, statusProg, countProg, onPartialAvailable, ct);
                }

                if (!_isClosing)
                {
                    UpdateDriveComboLabels();
                    SaveUserSettings();
                    string prefix = ct.IsCancellationRequested ? Loc.Get("ScanStopped") : Loc.Get("Ready");
                    TxtStatus.Text = $"{prefix} — {_engine.TotalFilesCount:N0} {Loc.Get("FilesCount")}";
                    TriggerSearchAsync();
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error("StartScanAsync failed", ex);
                if (!_isClosing) TxtStatus.Text = ex.Message;
            }
            finally
            {
                if (!_isClosing)
                {
                    SetScanState(false);
                    UpdateDriveComboLabels();
                    UpdateStatusBarSummary(ct.IsCancellationRequested ? Loc.Get("ScanStopped") : null);
                }
            }
        }

        private List<DriveInfo> GetDrivesToScan()
        {
            var drives = new List<DriveInfo>();
            string selectedDriveTag = (CmbDrives.SelectedItem as ComboBoxItem)?.Tag as string;

            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady) continue;
                    if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) continue;
                    if (!string.IsNullOrEmpty(selectedDriveTag) &&
                        !string.Equals(d.Name, selectedDriveTag, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    drives.Add(d);
                }
                catch { }
            }

            return drives;
        }

        private async void TriggerSearchAsync()
        {
            if (_isClosing) return;

            _searchCts?.Cancel();
            _searchCts = new CancellationTokenSource();
            CancellationToken ct = _searchCts.Token;

            _metaCts?.Cancel();
            _metaCts = new CancellationTokenSource();
            CancellationToken metaCt = _metaCts.Token;

            var options = BuildSearchOptions();
            try
            {
                var matches = await _engine.SearchAsync(options, _currentSortCol, _sortAscending, 10000, ct);
                if (ct.IsCancellationRequested || _isClosing) return;

                _currentResults = matches;
                DgResults.ItemsSource = _currentResults;
                UpdateStatusBarCountOnly();

                // MFT uzerinden okunan ve boyutu henuz bilinmeyen gorunur sonuclar icin gercek boyut/tarih yukle
                SearchEngine.EnrichVisibleMetadataAsync(matches, metaCt, action =>
                {
                    if (!_isClosing && !metaCt.IsCancellationRequested)
                    {
                        Dispatcher.BeginInvoke(DispatcherPriority.Background, action);
                    }
                });
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                AppLogger.Error("TriggerSearchAsync failed", ex);
            }
        }

        private void UpdateStatusBarCountOnly()
        {
            TxtCount.Text = $"{Loc.Get("ShowingCount")}: {_currentResults.Count:N0} / {Loc.Get("TotalFiles")}: {_engine.TotalFilesCount:N0}";
        }

        private SearchFilterOptions BuildSearchOptions()
        {
            string selectedDriveTag = (CmbDrives.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            return new SearchFilterOptions
            {
                Query = TxtSearch?.Text?.Trim() ?? "",
                TargetDrive = string.IsNullOrEmpty(_selectedFolderPath) ? selectedDriveTag : "",
                TargetFolder = _selectedFolderPath,
                CustomExtensions = TxtCustomExt?.Text?.Trim() ?? ""
            };
        }

        private void DgResults_Sorting(object sender, DataGridSortingEventArgs e)
        {
            e.Handled = true;

            SortColumn clickedCol = SortColumn.Name;
            if (e.Column == ColPath) clickedCol = SortColumn.Path;
            else if (e.Column == ColExt) clickedCol = SortColumn.Extension;
            else if (e.Column == ColSize) clickedCol = SortColumn.Size;
            else if (e.Column == ColDate) clickedCol = SortColumn.Date;

            if (_currentSortCol == clickedCol)
            {
                _sortAscending = !_sortAscending;
            }
            else
            {
                _currentSortCol = clickedCol;
                _sortAscending = true;
            }

            e.Column.SortDirection = _sortAscending ? ListSortDirection.Ascending : ListSortDirection.Descending;
            TriggerSearchAsync();
        }

        private static T FindVisualParent<T>(DependencyObject dep) where T : DependencyObject
        {
            while (dep != null)
            {
                if (dep is T match) return match;
                dep = VisualTreeHelper.GetParent(dep);
            }
            return null;
        }

        private void DgResults_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            var row = FindVisualParent<DataGridRow>(e.OriginalSource as DependencyObject);
            _rightClickedOnRow = row != null;
            if (row != null)
            {
                row.IsSelected = true;
                DgResults.SelectedItem = row.Item;
            }
        }

        private void DgResults_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            bool triggeredByKeyboard = e.CursorLeft < 0 && e.CursorTop < 0;
            bool allowRowMenu = triggeredByKeyboard || _rightClickedOnRow;
            _rightClickedOnRow = false;

            if (!allowRowMenu || !(DgResults.SelectedItem is FileRecord item) || string.IsNullOrEmpty(item.FullPath))
            {
                e.Handled = true;
                return;
            }

            if (!File.Exists(item.FullPath) && !Directory.Exists(item.FullPath))
            {
                // Oge artik yoksa basit menu acilsin
                return;
            }

            var interop = new WindowInteropHelper(this);
            var mousePos = System.Windows.Forms.Cursor.Position;
            var customActions = new ShellContextMenuHelper.CustomMenuActions
            {
                OpenFolderLabel = Loc.Get("MenuOpenFolder"),
                CopyPathLabel = Loc.Get("MenuCopyPath"),
                CopyDirLabel = Loc.Get("MenuCopyDir"),
                OnOpenFolder = OpenSelectedFolder,
                OnCopyPath = CopySelectedPath,
                OnCopyDir = CopySelectedDirectory
            };

            if (ShellContextMenuHelper.ShowShellContextMenu(item.FullPath, mousePos.X, mousePos.Y, interop.Handle, customActions))
            {
                e.Handled = true;
            }
        }

        private void OpenSelectedFile()
        {
            if (!(DgResults.SelectedItem is FileRecord item) || string.IsNullOrEmpty(item.FullPath))
                return;

            RecordCurrentSearchToHistory(saveNow: true);
            try
            {
                if (File.Exists(item.FullPath) || Directory.Exists(item.FullPath))
                {
                    Process.Start(new ProcessStartInfo(item.FullPath) { UseShellExecute = true });
                }
                else
                {
                    MessageBox.Show($"{Loc.Get("FileMissing")}\n{item.FullPath}", Loc.Get("Title"), MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, Loc.Get("Title"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OpenSelectedFolder()
        {
            if (!(DgResults.SelectedItem is FileRecord item) || string.IsNullOrEmpty(item.FullPath))
                return;

            RecordCurrentSearchToHistory(saveNow: true);
            try
            {
                if (File.Exists(item.FullPath) || Directory.Exists(item.FullPath))
                {
                    Process.Start("explorer.exe", $"/select,\"{item.FullPath}\"");
                }
                else if (Directory.Exists(item.DirectoryPath))
                {
                    Process.Start("explorer.exe", $"\"{item.DirectoryPath}\"");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, Loc.Get("Title"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void CopySelectedPath()
        {
            if (DgResults.SelectedItem is FileRecord item && !string.IsNullOrEmpty(item.FullPath))
            {
                Clipboard.SetText(item.FullPath);
            }
        }

        private void CopySelectedDirectory()
        {
            if (DgResults.SelectedItem is FileRecord item)
            {
                string folderPath = item.IsDirectory ? item.FullPath : item.DirectoryPath;
                if (!string.IsNullOrEmpty(folderPath))
                {
                    Clipboard.SetText(folderPath);
                }
            }
        }

        private void DgResults_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            if (FindVisualParent<DataGridRow>(e.OriginalSource as DependencyObject) == null) return;
            OpenSelectedFile();
        }

        private void MenuOpen_Click(object sender, RoutedEventArgs e) => OpenSelectedFile();
        private void MenuOpenFolder_Click(object sender, RoutedEventArgs e) => OpenSelectedFolder();
        private void MenuCopyPath_Click(object sender, RoutedEventArgs e) => CopySelectedPath();
        private void MenuCopyDir_Click(object sender, RoutedEventArgs e) => CopySelectedDirectory();

        private async void DgResults_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                OpenSelectedFile();
                e.Handled = true;
            }
            else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.C)
            {
                CopySelectedPath();
                e.Handled = true;
            }
            else if (e.Key == Key.F5)
            {
                if (!_isScanning) await StartScanAsync();
                e.Handled = true;
            }
        }

        protected override async void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F)
            {
                TxtSearch.Focus();
                TxtSearch.SelectAll();
                e.Handled = true;
            }
            else if (e.Key == Key.F5 && !_isScanning)
            {
                e.Handled = true;
                await StartScanAsync();
            }
            else if (e.Key == Key.Escape)
            {
                if (_isScanning)
                {
                    _scanCts?.Cancel();
                    e.Handled = true;
                }
                else if (!string.IsNullOrEmpty(TxtSearch.Text))
                {
                    TxtSearch.Clear();
                    e.Handled = true;
                }
            }
            base.OnPreviewKeyDown(e);
        }
    }
}
