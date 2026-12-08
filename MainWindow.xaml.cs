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
        private SortColumn _currentSortCol = SortColumn.Name;
        private bool _sortAscending = true;
        private bool _isScanning = false;
        private bool _isClosing = false;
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
                TriggerSearchAsync();
            };

            Loaded += async (s, e) =>
            {
                var settings = AppSettings.Load();
                string lang = string.IsNullOrEmpty(settings.Language) ? "tr" : settings.Language;
                SelectLanguageCombo(lang);
                ApplyLanguage(lang, triggerSearch: false);

                PopulateDrives();

                // En son kullanilan arama, uzanti, surucu ve klasor ayarlarini geri yukle
                TxtSearch.Text = settings.SearchText ?? "";
                TxtCustomExt.Text = settings.CustomExtensions ?? "";
                SelectDriveCombo(settings.SelectedDrive ?? "");

                if (!string.IsNullOrEmpty(settings.SelectedFolder) && Directory.Exists(settings.SelectedFolder))
                {
                    _selectedFolderPath = settings.SelectedFolder;
                    TxtSelectedFolder.Text = _selectedFolderPath;
                    BorderSelectedFolder.Visibility = Visibility.Visible;
                }
                else
                {
                    ClearSelectedFolderUiOnly();
                }

                CmbLanguage.SelectionChanged += CmbLanguage_SelectionChanged;
                CmbDrives.SelectionChanged += CmbDrives_SelectionChanged;
                TxtSearch.Focus();

                // Tekrar tara demeden disk taramasi yapmaz; en son taranan verileri onbellekten yukler
                bool hasCache = await _engine.LoadFromCacheAsync();
                if (!_isClosing)
                {
                    if (hasCache && _engine.TotalFilesCount > 0)
                    {
                        TxtStatus.Text = $"{Loc.Get("Ready")} — {_engine.TotalFilesCount:N0} {Loc.Get("FilesCount")} ({Loc.Get("CachedHint")})";
                        TriggerSearchAsync();
                    }
                    else
                    {
                        TxtStatus.Text = Loc.Get("FirstScanHint");
                        UpdateStatusBarCountOnly();
                    }
                }
            };

            Closing += (s, e) =>
            {
                _isClosing = true;
                _scanCts?.Cancel();
                _searchCts?.Cancel();
                _metaCts?.Cancel();
                SaveUserSettings();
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
            CmbDrives.Items.Add(new ComboBoxItem { Content = Loc.Get("AllDrives"), Tag = "" });

            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable))
                    {
                        CmbDrives.Items.Add(new ComboBoxItem
                        {
                            Content = $"{d.Name} ({d.DriveFormat})",
                            Tag = d.Name
                        });
                    }
                }
                catch { }
            }

            CmbDrives.SelectedIndex = 0;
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
            new AppSettings
            {
                Language = Loc.CurrentLanguage,
                SearchText = TxtSearch?.Text ?? "",
                CustomExtensions = TxtCustomExt?.Text ?? "",
                SelectedDrive = selectedDriveTag,
                SelectedFolder = _selectedFolderPath ?? ""
            }.Save();
        }

        private void CmbDrives_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CmbDrives.SelectedItem == null) return;

            if (!string.IsNullOrEmpty(_selectedFolderPath))
            {
                ClearSelectedFolderUiOnly();
            }
            TriggerSearchAsync();
        }

        private void CmbLanguage_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CmbLanguage?.SelectedItem == null) return;
            string lang = (CmbLanguage.SelectedItem as ComboBoxItem)?.Tag?.ToString()?.ToLowerInvariant();
            if (string.IsNullOrEmpty(lang)) lang = "tr";
            ApplyLanguage(lang, triggerSearch: false);
            UpdateDriveComboFirstItemText();
            UpdateStatusBarCountOnly();
        }

        private void UpdateDriveComboFirstItemText()
        {
            if (CmbDrives.Items.Count > 0 && CmbDrives.Items[0] is ComboBoxItem first)
            {
                first.Content = Loc.Get("AllDrives");
            }
        }

        private void ApplyLanguage(string lang, bool triggerSearch)
        {
            Loc.CurrentLanguage = lang;
            FlowDirection = lang == "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

            Title = Loc.Get("Title");
            TxtSearchHint.Text = Loc.Get("SearchHint");
            BtnClearSearch.ToolTip = Loc.Get("ClearSearch");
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
                TxtStatus.Text = _engine.TotalFilesCount > 0
                    ? $"{Loc.Get("Ready")} — {_engine.TotalFilesCount:N0} {Loc.Get("FilesCount")} ({Loc.Get("CachedHint")})"
                    : Loc.Get("FirstScanHint");
            }

            if (triggerSearch)
            {
                TriggerSearchAsync();
            }
        }

        private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (DgResults == null) return;
            _debounceTimer.Stop();
            _debounceTimer.Start();
        }

        private void BtnClearSearch_Click(object sender, RoutedEventArgs e)
        {
            TxtSearch.Clear();
            TxtSearch.Focus();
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
                    TriggerSearchAsync();
                }
            }
        }

        private void BtnResetFolder_Click(object sender, RoutedEventArgs e)
        {
            ClearSelectedFolderUiOnly();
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

            // Yeniden tara denildiginde eski taranmis tum verileri ve onbellegi hemen sil
            _engine.DeleteCache();
            _engine.Clear();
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
                if (!string.IsNullOrEmpty(_selectedFolderPath) && Directory.Exists(_selectedFolderPath))
                {
                    await _engine.IndexFolderAsync(_selectedFolderPath, statusProg, countProg, onPartialAvailable, ct);
                }
                else
                {
                    var drives = GetDrivesToScan();
                    await _engine.IndexDrivesAsync(drives, statusProg, countProg, onPartialAvailable, ct);
                }

                if (!_isClosing)
                {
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
                if (!_isClosing) SetScanState(false);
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
