using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;
using WinFinder.Backend;
using WinFinder.Controls;
using WinFinder.Utilities;

namespace WinFinder {
    public partial class MainWindow : Window, INotifyPropertyChanged {
        public event PropertyChangedEventHandler PropertyChanged;

        private readonly AppSettings settings;
        private bool paneStacked;
        private bool isDualPaneEnabled;
        private bool syncNavigationLocked;
        private bool isSyncingNavigation;
        private bool isPreviewOpen;
        private bool showHiddenFiles;
        private bool searchGlobalScope = false;
        private bool suppressSearchTextChanged;
        private WorkspacePane activePane;
        private int isZoom;
        private Rect? restoreWindowBounds;
        private readonly string[] zoomIcons = { "/icon/Maximize_Button_Hover_M.svg", "/icon/Maximize_Button_Hover_Zoom_M.svg" };
        private bool useSystemTheme = true;
        private ThemeMode currentTheme = ThemeMode.Light;
        private ThemePalette palette = ThemePalettes.CreateLight();
        private readonly List<SidebarVisual> sidebarVisuals = new List<SidebarVisual>();
        private readonly List<SidebarTagVisual> sidebarTagVisuals = new List<SidebarTagVisual>();
        private readonly List<TextBlock> sidebarSectionHeaders = new List<TextBlock>();
        private readonly List<string> pinnedFolders = new List<string>();
        private readonly List<string> recentFolders = new List<string>();
        private readonly List<string> dropBasketPaths = new List<string>();
        private readonly List<WorkspaceSession> savedWorkspaces = new List<WorkspaceSession>();
        private FolderVisualStyle folderStyle = FolderVisualStyle.MacBlue;
        private bool isSidebarVisible = true;
        private double savedSidebarWidth = 212;
        private bool isBasketCollapsed;
        private bool autoCalculateFolderSizeInPreview = true;
        private CancellationTokenSource activeTransferCts;
        private bool isTransferRunning;
        private string selectedSidebarPath = string.Empty;
        private FileTagColor selectedSidebarTag = FileTagColor.None;
        private const string PersonalizeRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        private const string AppsUseLightThemeValue = "AppsUseLightTheme";

        private readonly DispatcherTimer searchDebounceTimer = new DispatcherTimer {
            Interval = TimeSpan.FromMilliseconds(260)
        };
        private readonly DispatcherTimer toastTimer = new DispatcherTimer {
            Interval = TimeSpan.FromMilliseconds(2400)
        };

        private PreviewPanel previewPanel;

        private class SidebarEntry {
            public string Path { get; set; }
            public string Label { get; set; }
            public string Icon { get; set; }
            public string Tooltip { get; set; }
            public double? UsageRatio { get; set; }
            public bool IsPinned { get; set; }
        }

        private class SidebarVisual {
            public string Path { get; set; }
            public SquircleBorder Container { get; set; }
            public ThemedSvgIcon Icon { get; set; }
            public TextBlock Label { get; set; }
            public SquircleBorder UsageTrack { get; set; }
        }

        private class SidebarTagVisual {
            public FileTagColor Color { get; set; }
            public SquircleBorder Container { get; set; }
            public TextBlock Label { get; set; }
            public TextBlock CountText { get; set; }
        }

        private string info = "";
        public string Info {
            get => info;
            set {
                info = value;
                OnPropertyChanged(nameof(Info));
            }
        }

        private string currentFolder = "";
        public string CurrentFolder {
            get => currentFolder;
            set {
                currentFolder = value;
                OnPropertyChanged(nameof(CurrentFolder));
                Title = string.IsNullOrWhiteSpace(value)
                    ? LocalizationStrings.AppTitle
                    : $"{value} — {LocalizationStrings.AppTitle}";
            }
        }

        private string zoomButton = "/icon/Maximize_Button_Hover_M.svg";
        public string ZoomButton {
            get => zoomButton;
            set {
                zoomButton = value;
                OnPropertyChanged(nameof(ZoomButton));
            }
        }

        public MainWindow() {
            settings = AppSettings.Load();
            InitializeComponent();

            ApplyInitialSettings();

            SizeChanged += MainWindow_Resize;
            Closed += MainWindow_Closed;
            SystemEvents.UserPreferenceChanged += SystemEvents_UserPreferenceChanged;
            FileMetadataStore.Default.TagsChanged += FileMetadataStore_TagsChanged;
            FileOperationUndoManager.Default.HistoryChanged += FileOperationUndoManager_HistoryChanged;
            searchDebounceTimer.Tick += SearchDebounceTimer_Tick;
            toastTimer.Tick += ToastTimer_Tick;

            WirePaneEvents(Pane1);
            WirePaneEvents(Pane2);

            ApplyThemePreference(settings.Theme);
            ApplyPaneLayout();
            SetActivePane(Pane1);
            ApplyPreviewVisibility();
            UpdateSearchScopeAppearance();
        }

        private void ApplyInitialSettings() {
            Width = settings.WindowWidth;
            Height = settings.WindowHeight;
            if (settings.WindowLeft.HasValue && settings.WindowTop.HasValue) {
                double left = settings.WindowLeft.Value;
                double top = settings.WindowTop.Value;
                if (left > SystemParameters.VirtualScreenLeft - Width + 80
                    && left < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 80
                    && top > SystemParameters.VirtualScreenTop - 40
                    && top < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 80) {
                    WindowStartupLocation = WindowStartupLocation.Manual;
                    Left = left;
                    Top = top;
                }
            }

            SidebarColumn.Width = new GridLength(settings.SidebarWidth);
            savedSidebarWidth = settings.SidebarWidth;
            isSidebarVisible = settings.IsSidebarVisible;
            isDualPaneEnabled = settings.IsDualPaneEnabled;
            paneStacked = settings.IsPaneStacked;
            showHiddenFiles = settings.ShowHiddenFiles;
            isPreviewOpen = settings.IsPreviewOpen;
            searchGlobalScope = ExplorerBackend.Default.IsEverythingAvailable;

            Pane1.ShowHiddenFiles = showHiddenFiles;
            Pane2.ShowHiddenFiles = showHiddenFiles;
            Pane1.GridTileWidth = settings.GridTileWidth;
            Pane2.GridTileWidth = settings.GridTileWidth;
            Pane1.SetInitialViewMode(settings.ViewMode);
            Pane2.SetInitialViewMode(settings.ViewMode);
            ListSortDirection savedSortDir = settings.SortDescending ? ListSortDirection.Descending : ListSortDirection.Ascending;
            Pane1.SetInitialSortAndGroup(settings.SortProperty, savedSortDir, settings.GroupMode);
            Pane2.SetInitialSortAndGroup(settings.SortProperty, savedSortDir, settings.GroupMode);

            if (!string.IsNullOrWhiteSpace(settings.Pane1Path) && Directory.Exists(settings.Pane1Path)) {
                Pane1.InitialPath = settings.Pane1Path;
            }
            if (!string.IsNullOrWhiteSpace(settings.Pane2Path) && Directory.Exists(settings.Pane2Path)) {
                Pane2.InitialPath = settings.Pane2Path;
            }
            if (settings.Pane1Tabs != null && settings.Pane1Tabs.Count > 0) {
                Pane1.SetInitialTabs(settings.Pane1Tabs, settings.Pane1ActiveTabIndex);
            }
            if (settings.Pane2Tabs != null && settings.Pane2Tabs.Count > 0) {
                Pane2.SetInitialTabs(settings.Pane2Tabs, settings.Pane2ActiveTabIndex);
            }
            if (settings.PinnedFolders != null) {
                pinnedFolders.Clear();
                foreach (string folder in settings.PinnedFolders) {
                    if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder)
                        && !pinnedFolders.Any(p => string.Equals(p, folder, StringComparison.OrdinalIgnoreCase))) {
                        pinnedFolders.Add(folder);
                    }
                }
            }
            if (settings.RecentFolders != null) {
                recentFolders.Clear();
                foreach (string folder in settings.RecentFolders) {
                    if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder)
                        && !recentFolders.Any(p => string.Equals(p, folder, StringComparison.OrdinalIgnoreCase))) {
                        recentFolders.Add(folder);
                        if (recentFolders.Count >= 15) break;
                    }
                }
            }
            autoCalculateFolderSizeInPreview = settings.AutoCalculateFolderSizeInPreview;
            folderStyle = settings.FolderStyle;
            FolderIconFactory.DefaultStyle = folderStyle;
            if (settings.SavedWorkspaces != null) {
                savedWorkspaces.Clear();
                savedWorkspaces.AddRange(settings.SavedWorkspaces.Where(w => w != null && !string.IsNullOrWhiteSpace(w.Name)));
            }

            ApplyCommandLineStartupPaths();
        }

        private void ApplyCommandLineStartupPaths() {
            string[] cliArgs;
            try {
                cliArgs = Environment.GetCommandLineArgs().Skip(1).ToArray();
            } catch {
                return;
            }

            if (cliArgs.Length == 0) return;

            var cliFolders = new List<string>();
            string firstFileToSelect = null;

            foreach (string rawArg in cliArgs) {
                if (string.IsNullOrWhiteSpace(rawArg) || rawArg.StartsWith("-", StringComparison.Ordinal)) {
                    continue;
                }

                string resolved = FileOperationsService.ResolveSmartDirectoryInput(rawArg);
                if (string.IsNullOrWhiteSpace(resolved)) continue;

                if (Directory.Exists(resolved)) {
                    if (!cliFolders.Any(p => string.Equals(p.TrimEnd('\\'), resolved.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) {
                        cliFolders.Add(resolved);
                    }
                } else if (File.Exists(resolved)) {
                    string parent = Path.GetDirectoryName(resolved);
                    if (!string.IsNullOrWhiteSpace(parent) && Directory.Exists(parent)) {
                        if (!cliFolders.Any(p => string.Equals(p.TrimEnd('\\'), parent.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) {
                            cliFolders.Add(parent);
                        }
                        if (firstFileToSelect == null) {
                            firstFileToSelect = resolved;
                        }
                    }
                }
            }

            if (cliFolders.Count > 0) {
                Pane1.InitialPath = cliFolders[0];
                Pane1.SetInitialTabs(cliFolders, 0);
                if (!string.IsNullOrWhiteSpace(firstFileToSelect)) {
                    Pane1.InitialSelectPath = firstFileToSelect;
                }
            }
        }

        private void WirePaneEvents(WorkspacePane pane) {
            pane.PaneActivated += (_, __) => SetActivePane(pane);
            pane.SelectionSnapshotChanged += (_, items) => {
                if (pane == activePane) {
                    UpdatePreviewForSelection(items);
                }
            };
            pane.StatusToastRequested += (_, args) => ShowToast(args.Message, args.IsError);
            pane.QuickLookRequested += (_, __) => TogglePreviewPanel();
            pane.OpenInOtherPaneRequested += (_, folderPath) => OpenFolderInOtherPane(pane, folderPath);
            pane.PinFolderRequested += (_, folderPath) => PinFolderToSidebar(folderPath);
            pane.TransferToOtherPaneRequested += (_, args) => TransferItemsToOtherPane(pane, args);
            pane.FileTransferRequested += (_, args) => _ = RunTrackedTransferAsync(args.SourcePaths, args.DestinationDirectory, args.Move, args.IsDuplicate, pane, null, args.FromCutClipboard);
            pane.AddToBasketRequested += (_, paths) => AddItemsToBasket(paths);
            pane.CompareFoldersRequested += (_, __) => OpenFolderCompareDialog();
            pane.FindDuplicatesRequested += (_, folder) => OpenDuplicateFinderDialog(folder);
            pane.AnalyzeDiskSpaceRequested += (_, folder) => OpenDiskSpaceAnalyzerDialog(folder);
            pane.ConvertImagesRequested += (_, imgPaths) => _ = OpenBatchImageConvertAsync(imgPaths);
            pane.SaveWorkspaceRequested += (_, __) => SaveCurrentWorkspacePrompt();
            pane.DirectoryVisited += (_, visitedPath) => RecordRecentFolder(visitedPath);
            pane.RelativeNavigationOccurred += (_, step) => OnPaneRelativeNavigation(pane, step);
            pane.SearchStateChanged += (_, __) => {
                if (pane == activePane) {
                    SyncSearchBoxWithActivePane();
                }
            };
        }

        // Cross-Folder Drop Basket (OneCommander Pro style)
        private void AddItemsToBasket(IReadOnlyList<string> paths) {
            if (paths == null || paths.Count == 0) return;
            int added = 0;
            foreach (string raw in paths) {
                if (string.IsNullOrWhiteSpace(raw) || (!File.Exists(raw) && !Directory.Exists(raw))) continue;
                if (!dropBasketPaths.Any(p => string.Equals(p, raw, StringComparison.OrdinalIgnoreCase))) {
                    dropBasketPaths.Add(raw);
                    added++;
                }
            }
            if (added > 0) {
                isBasketCollapsed = false;
                RebuildDropBasketUI();
                ShowToast(LocalizationStrings.ToastAddedToBasket(added, dropBasketPaths.Count), isError: false);
            }
        }

        private void RebuildDropBasketUI() {
            if (DropBasketCard == null || DropBasketItemsPanel == null) return;
            dropBasketPaths.RemoveAll(p => !File.Exists(p) && !Directory.Exists(p));

            if (dropBasketPaths.Count == 0) {
                DropBasketCard.Visibility = Visibility.Collapsed;
                DropBasketItemsPanel.Children.Clear();
                return;
            }

            long knownBytes = 0;
            DropBasketItemsPanel.Children.Clear();
            foreach (string path in dropBasketPaths) {
                string captured = path;
                bool isDir = Directory.Exists(path);
                if (!isDir) {
                    try { knownBytes += new FileInfo(path).Length; } catch { }
                }
                string name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (string.IsNullOrWhiteSpace(name)) name = path;

                var row = new SquircleBorder {
                    CornerRadius = 9.5,
                    Padding = new Thickness(8, 4.5, 6, 4.5),
                    Margin = new Thickness(0, 1.5, 0, 1.5),
                    Background = palette.SubtleSurface,
                    ToolTip = path
                };
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var icon = new Image {
                    Width = 17,
                    Height = 17,
                    VerticalAlignment = VerticalAlignment.Center,
                    Source = isDir
                        ? FolderIconFactory.GetFolderIcon(path, FileMetadataStore.Default.GetTag(path), 48)
                        : PlaceholderIconFactory.GetPlaceholder(Path.GetExtension(path), false)
                };
                RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
                Grid.SetColumn(icon, 0);

                var label = new TextBlock {
                    Text = name,
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 13,
                    Foreground = palette.PrimaryText,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(5, 0, 6, 0)
                };
                Grid.SetColumn(label, 1);

                var rmBtn = new Button {
                    Width = 20,
                    Height = 20,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    FocusVisualStyle = null,
                    Cursor = Cursors.Hand,
                    Content = new TextBlock { Text = "×", FontSize = 13, Foreground = palette.MutedText, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }
                };
                rmBtn.Click += (_, __) => {
                    dropBasketPaths.RemoveAll(p => string.Equals(p, captured, StringComparison.OrdinalIgnoreCase));
                    RebuildDropBasketUI();
                };
                Grid.SetColumn(rmBtn, 2);

                grid.Children.Add(icon);
                grid.Children.Add(label);
                grid.Children.Add(rmBtn);
                row.Child = grid;
                DropBasketItemsPanel.Children.Add(row);
            }

            DropBasketSummaryText.Text = LocalizationStrings.BasketSummary(
                dropBasketPaths.Count,
                FileOperationsService.FormatByteSize(knownBytes));
            DropBasketBody.Visibility = isBasketCollapsed ? Visibility.Collapsed : Visibility.Visible;
            DropBasketCard.Visibility = Visibility.Visible;
        }

        private void DropBasketCard_DragOver(object sender, DragEventArgs e) {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) {
                e.Effects = DragDropEffects.Copy;
                if (DropBasketCard != null) {
                    DropBasketCard.BorderBrush = palette.AccentBrush;
                    DropBasketCard.BorderThickness = new Thickness(1.6);
                }
            } else {
                e.Effects = DragDropEffects.None;
            }
            e.Handled = true;
        }

        private void DropBasketCard_DragLeave(object sender, DragEventArgs e) {
            if (DropBasketCard != null) {
                DropBasketCard.BorderBrush = palette.MenuBorder;
                DropBasketCard.BorderThickness = new Thickness(1);
            }
        }

        private void DropBasketCard_Drop(object sender, DragEventArgs e) {
            if (DropBasketCard != null) {
                DropBasketCard.BorderBrush = palette.MenuBorder;
                DropBasketCard.BorderThickness = new Thickness(1);
            }
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) {
                string[] dropped = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (dropped != null && dropped.Length > 0) {
                    e.Handled = true;
                    AddItemsToBasket(dropped);
                }
            }
        }

        private void SidebarArea_DragOver(object sender, DragEventArgs e) {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) {
                string[] dropped = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (dropped != null && dropped.Any(Directory.Exists)) {
                    e.Effects = DragDropEffects.Link;
                    e.Handled = true;
                    return;
                }
            }
            e.Effects = DragDropEffects.None;
            e.Handled = true;
        }

        private void SidebarArea_DragLeave(object sender, DragEventArgs e) {
        }

        private void SidebarArea_Drop(object sender, DragEventArgs e) {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            string[] dropped = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (dropped == null) return;
            foreach (string path in dropped.Where(Directory.Exists)) {
                PinFolderToSidebar(path);
            }
            e.Handled = true;
        }

        private void ToggleBasketCollapseBtn_Click(object sender, RoutedEventArgs e) {
            isBasketCollapsed = !isBasketCollapsed;
            if (DropBasketBody != null) {
                DropBasketBody.Visibility = isBasketCollapsed ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        private void ClearBasketBtn_Click(object sender, RoutedEventArgs e) {
            dropBasketPaths.Clear();
            RebuildDropBasketUI();
        }

        private void BasketCopyHereBtn_Click(object sender, RoutedEventArgs e) {
            string dest = activePane?.CurrentPath;
            if (dropBasketPaths.Count == 0 || string.IsNullOrWhiteSpace(dest) || !Directory.Exists(dest)) return;
            _ = RunTrackedTransferAsync(dropBasketPaths.ToList(), dest, move: false, isDuplicate: false, sourcePane: activePane, targetPane: activePane);
        }

        private async void BasketMoveHereBtn_Click(object sender, RoutedEventArgs e) {
            string dest = activePane?.CurrentPath;
            if (dropBasketPaths.Count == 0 || string.IsNullOrWhiteSpace(dest) || !Directory.Exists(dest)) return;
            var batch = dropBasketPaths.ToList();
            await RunTrackedTransferAsync(batch, dest, move: true, isDuplicate: false, sourcePane: activePane, targetPane: activePane);
            dropBasketPaths.Clear();
            RebuildDropBasketUI();
        }

        private async void BasketZipHereBtn_Click(object sender, RoutedEventArgs e) {
            string dest = activePane?.CurrentPath;
            if (dropBasketPaths.Count == 0 || string.IsNullOrWhiteSpace(dest) || !Directory.Exists(dest)) return;
            var batch = dropBasketPaths.ToList();
            FileOperationOutcome outcome = await Task.Run(() => FileOperationsService.CompressToZip(batch, dest));
            if (outcome.Success) {
                ShowToast(LocalizationStrings.ToastCompressed(outcome.Message), isError: false);
                activePane?.RefreshDirectory();
            } else {
                ShowToast(outcome.Message, isError: true);
            }
        }

        // Workspace Tab Sessions (OneCommander Pro style)
        private void SaveCurrentWorkspacePrompt() {
            string name = ThemedDialog.ShowTextPrompt(
                this,
                palette,
                LocalizationStrings.MenuSaveWorkspace,
                LocalizationStrings.WorkspaceNamePrompt,
                CurrentFolder);
            if (string.IsNullOrWhiteSpace(name)) return;

            var session = new WorkspaceSession {
                Name = name,
                IsDualPane = isDualPaneEnabled,
                Pane1Tabs = Pane1?.GetTabPaths(out _) ?? new List<string>(),
                Pane2Tabs = Pane2?.GetTabPaths(out _) ?? new List<string>()
            };

            savedWorkspaces.RemoveAll(w => string.Equals(w.Name, name, StringComparison.OrdinalIgnoreCase));
            savedWorkspaces.Insert(0, session);
            ShowToast(LocalizationStrings.ToastWorkspaceSaved(name), isError: false);
        }

        private void LoadWorkspaceSession(WorkspaceSession session) {
            if (session == null) return;
            if (isDualPaneEnabled != session.IsDualPane) {
                isDualPaneEnabled = session.IsDualPane;
                ApplyPaneLayout();
            }
            if (session.Pane1Tabs != null && session.Pane1Tabs.Count > 0) {
                Pane1?.RestoreTabPaths(session.Pane1Tabs);
            }
            if (session.IsDualPane && session.Pane2Tabs != null && session.Pane2Tabs.Count > 0) {
                Pane2?.RestoreTabPaths(session.Pane2Tabs);
            }
            ShowToast(LocalizationStrings.ToastWorkspaceLoaded(session.Name), isError: false);
        }

        // Folder Compare & Sync + Duplicate Finder Launchers
        private void OpenFolderCompareDialog() {
            string left = Pane1?.CurrentPath ?? activePane?.CurrentPath ?? string.Empty;
            string right = (isDualPaneEnabled && Pane2 != null && !string.IsNullOrWhiteSpace(Pane2.CurrentPath))
                ? Pane2.CurrentPath
                : left;
            var dialog = new FolderCompareDialog(this, palette, left, right);
            dialog.SyncCompleted += (_, updated) => {
                ShowToast(LocalizationStrings.ToastSyncComplete(updated), isError: false);
                RefreshVisiblePanes();
            };
            dialog.ShowDialog();
        }

        private void OpenDuplicateFinderDialog(string targetFolder = null) {
            string folder = !string.IsNullOrWhiteSpace(targetFolder)
                ? targetFolder
                : (activePane?.CurrentPath ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            var dialog = new DuplicateFinderDialog(this, palette, folder);
            dialog.DuplicatesRecycled += (_, count) => {
                ShowToast(LocalizationStrings.ToastDeleted(count, permanent: false), isError: false);
                RefreshVisiblePanes();
            };
            dialog.ShowDialog();
        }

        private void OpenDiskSpaceAnalyzerDialog(string targetFolder = null) {
            string folder = !string.IsNullOrWhiteSpace(targetFolder)
                ? targetFolder
                : (activePane?.CurrentPath ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return;

            var dialog = new DiskSpaceAnalyzerDialog(this, palette, folder);
            dialog.NavigateToFolderRequested += (_, chosenPath) => {
                if (!string.IsNullOrWhiteSpace(chosenPath) && Directory.Exists(chosenPath)) {
                    activePane?.ChangeDirectory(chosenPath);
                }
            };
            dialog.ShowDialog();
        }

        private async Task OpenBatchImageConvertAsync(IReadOnlyList<string> imagePaths) {
            if (imagePaths == null || imagePaths.Count == 0) return;
            var dialog = new ImageConvertDialog(this, palette, imagePaths);
            if (dialog.ShowDialog() != true || dialog.AcceptedOptions == null) {
                return;
            }

            ImageConvertOptions opts = dialog.AcceptedOptions;
            ImageConvertResult res = await Task.Run(() => ImageBatchConverter.ConvertBatch(imagePaths, opts));
            if (res.CreatedPaths.Count > 0) {
                FileOperationUndoManager.Default.RecordCreatedItems(res.CreatedPaths, LocalizationStrings.ImageConvertTitle);
                ShowToast(LocalizationStrings.ToastImagesConverted(res.CreatedPaths.Count), isError: false);
                RefreshVisiblePanes();
            } else if (res.Errors.Count > 0) {
                ShowToast(res.Errors[0], isError: true);
            }
        }

        // Dual-Pane Synchronized Navigation Lock, Swap & Match (Directory Opus Pro style)
        private void OnPaneRelativeNavigation(WorkspacePane sourcePane, PaneNavigationStepEventArgs step) {
            if (!isDualPaneEnabled || !syncNavigationLocked || isSyncingNavigation || step == null) return;
            WorkspacePane otherPane = sourcePane == Pane1 ? Pane2 : Pane1;
            if (otherPane == null || string.IsNullOrWhiteSpace(otherPane.CurrentPath)) return;

            isSyncingNavigation = true;
            try {
                if (step.MovedUp) {
                    otherPane.NavigateUp();
                } else if (!string.IsNullOrWhiteSpace(step.EnteredChildName)) {
                    string mirrorChild = Path.Combine(otherPane.CurrentPath, step.EnteredChildName);
                    if (Directory.Exists(mirrorChild)) {
                        otherPane.ChangeDirectory(mirrorChild);
                    }
                }
            } finally {
                isSyncingNavigation = false;
            }
        }

        private void SyncNavLockBtn_Click(object sender, RoutedEventArgs e) {
            syncNavigationLocked = !syncNavigationLocked;
            UpdatePaneLayoutButtonStates();
            ShowToast(LocalizationStrings.ToastSyncLockToggled(syncNavigationLocked), isError: false);
        }

        private void SwapPanesBtn_Click(object sender, RoutedEventArgs e) {
            SwapDualPanes();
        }

        private void SwapDualPanes() {
            if (!isDualPaneEnabled || Pane1 == null || Pane2 == null) return;
            string p1 = Pane1.CurrentPath;
            string p2 = Pane2.CurrentPath;
            if (string.IsNullOrWhiteSpace(p1) || string.IsNullOrWhiteSpace(p2)) return;

            isSyncingNavigation = true;
            try {
                Pane1.ChangeDirectory(p2);
                Pane2.ChangeDirectory(p1);
            } finally {
                isSyncingNavigation = false;
            }
            ShowToast(LocalizationStrings.ToastPanesSwapped, isError: false);
        }

        private void MatchOtherPaneBtn_Click(object sender, RoutedEventArgs e) {
            MatchOtherPaneToActive();
        }

        private void MatchOtherPaneToActive() {
            if (activePane == null || string.IsNullOrWhiteSpace(activePane.CurrentPath)) return;
            if (!isDualPaneEnabled) {
                isDualPaneEnabled = true;
                ApplyPaneLayout();
            }
            WorkspacePane other = activePane == Pane1 ? Pane2 : Pane1;
            isSyncingNavigation = true;
            try {
                other?.ChangeDirectory(activePane.CurrentPath);
            } finally {
                isSyncingNavigation = false;
            }
            ShowToast(LocalizationStrings.ToastPaneMatched, isError: false);
        }

        private void DualCompareBtn_Click(object sender, RoutedEventArgs e) {
            OpenFolderCompareDialog();
        }

        private void ProToolsButton_Click(object sender, RoutedEventArgs e) {
            var menu = new ContextMenu {
                PlacementTarget = ProToolsButton,
                Placement = PlacementMode.Bottom
            };

            // Group By Submenu
            FileGroupMode grp = activePane?.CurrentGroupMode ?? FileGroupMode.None;
            var groupMenu = new MenuItem { Header = LocalizationStrings.MenuGroupBy };
            Action<string, FileGroupMode> addGrp = (lbl, mode) => {
                var mi = new MenuItem { Header = lbl, IsChecked = grp == mode };
                mi.Click += (_, __) => activePane?.SetGroupMode(mode);
                groupMenu.Items.Add(mi);
            };
            addGrp(LocalizationStrings.GroupNone, FileGroupMode.None);
            addGrp(LocalizationStrings.GroupByKind, FileGroupMode.Kind);
            addGrp(LocalizationStrings.GroupByDate, FileGroupMode.ModifiedDate);
            addGrp(LocalizationStrings.GroupBySize, FileGroupMode.SizeBucket);
            addGrp(LocalizationStrings.GroupByTag, FileGroupMode.TagColor);
            menu.Items.Add(groupMenu);

            menu.Items.Add(new Separator());

            var cmpItem = new MenuItem { Header = LocalizationStrings.CompareTitle, InputGestureText = "Ctrl+Alt+C" };
            cmpItem.Click += (_, __) => OpenFolderCompareDialog();
            menu.Items.Add(cmpItem);

            var dupItem = new MenuItem { Header = LocalizationStrings.DuplicateTitle, InputGestureText = "Ctrl+Shift+D" };
            dupItem.Click += (_, __) => OpenDuplicateFinderDialog();
            menu.Items.Add(dupItem);

            var spaceItem = new MenuItem { Header = LocalizationStrings.AnalyzerTitle, InputGestureText = "Ctrl+Shift+A" };
            spaceItem.Click += (_, __) => OpenDiskSpaceAnalyzerDialog();
            menu.Items.Add(spaceItem);

            var batchRen = new MenuItem { Header = LocalizationStrings.MenuBatchRename, InputGestureText = "Ctrl+M" };
            batchRen.Click += (_, __) => activePane?.BatchRenameSelected();
            menu.Items.Add(batchRen);

            menu.Items.Add(new Separator());

            var saveWs = new MenuItem { Header = LocalizationStrings.MenuSaveWorkspace };
            saveWs.Click += (_, __) => SaveCurrentWorkspacePrompt();
            menu.Items.Add(saveWs);

            if (savedWorkspaces.Count > 0) {
                foreach (WorkspaceSession ws in savedWorkspaces.Take(8)) {
                    WorkspaceSession captured = ws;
                    var wsItem = new MenuItem { Header = $"{LocalizationStrings.QuickJumpCategoryWorkspace}: {ws.Name}" };
                    wsItem.Click += (_, __) => LoadWorkspaceSession(captured);
                    menu.Items.Add(wsItem);
                }
            }

            menu.IsOpen = true;
        }

        private void RecordRecentFolder(string folderPath) {
            if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath)) return;
            string normalized = folderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (normalized.Length == 2 && normalized[1] == ':') normalized += @"\";

            recentFolders.RemoveAll(p => string.Equals(p.TrimEnd('\\'), normalized.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
            recentFolders.Insert(0, normalized);
            if (recentFolders.Count > 15) {
                recentFolders.RemoveRange(15, recentFolders.Count - 15);
            }
        }

        private void FileOperationUndoManager_HistoryChanged(object sender, EventArgs e) {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            Dispatcher.BeginInvoke(new Action(UpdateUndoButtonState));
        }

        private void UpdateUndoButtonState() {
            if (UndoButton == null) return;
            bool canUndo = FileOperationUndoManager.Default.CanUndo;
            UndoButton.IsEnabled = canUndo;
            string desc = FileOperationUndoManager.Default.PeekUndoDescription;
            UndoButton.ToolTip = canUndo && !string.IsNullOrWhiteSpace(desc)
                ? $"{LocalizationStrings.TooltipUndo}: {desc}"
                : LocalizationStrings.TooltipUndo;
        }

        private void UndoButton_Click(object sender, RoutedEventArgs e) {
            _ = PerformUndoAsync();
        }

        private async Task PerformUndoAsync() {
            if (!FileOperationUndoManager.Default.CanUndo) {
                ShowToast(LocalizationStrings.ToastNothingToUndo, isError: false);
                return;
            }

            FileOperationOutcome outcome = await Task.Run(() => FileOperationUndoManager.Default.Undo());
            if (outcome.Success) {
                ShowToast(LocalizationStrings.ToastUndone(outcome.Message), isError: false);
                RefreshVisiblePanes();
            } else {
                ShowToast(outcome.Message, isError: true);
            }
            UpdateUndoButtonState();
        }

        private async Task PerformRedoAsync() {
            if (!FileOperationUndoManager.Default.CanRedo) {
                ShowToast(LocalizationStrings.ToastNothingToRedo, isError: false);
                return;
            }

            FileOperationOutcome outcome = await Task.Run(() => FileOperationUndoManager.Default.Redo());
            if (outcome.Success) {
                ShowToast(LocalizationStrings.ToastRedone(outcome.Message), isError: false);
                RefreshVisiblePanes();
            } else {
                ShowToast(outcome.Message, isError: true);
            }
            UpdateUndoButtonState();
        }

        private void RefreshVisiblePanes() {
            Pane1?.RefreshDirectory();
            if (isDualPaneEnabled) {
                Pane2?.RefreshDirectory();
            }
        }

        private void CancelTransferButton_Click(object sender, RoutedEventArgs e) {
            try {
                activeTransferCts?.Cancel();
            } catch {
            }
        }

        private async Task RunTrackedTransferAsync(
            IReadOnlyList<string> sourcePaths,
            string destinationDirectory,
            bool move,
            bool isDuplicate,
            WorkspacePane sourcePane,
            WorkspacePane targetPane,
            bool clearCutClipboardOnSuccess = false) {
            if (sourcePaths == null || sourcePaths.Count == 0) return;
            if (!isDuplicate && (string.IsNullOrWhiteSpace(destinationDirectory) || !Directory.Exists(destinationDirectory))) {
                ShowToast("Destination directory is not available.", isError: true);
                return;
            }

            Func<FileConflictInfo, FileConflictResolution> conflictResolver = isDuplicate
                ? (Func<FileConflictInfo, FileConflictResolution>)null
                : conflict => Dispatcher.Invoke(() => ThemedDialog.ShowFileConflictDialog(this, palette, conflict));

            if (isTransferRunning) {
                // Allow concurrent lightweight call without stomping the visible progress bar.
                FileOperationOutcome fallback = await Task.Run(() =>
                    isDuplicate
                        ? FileOperationsService.DuplicateItems(sourcePaths)
                        : FileOperationsService.CopyOrMoveItems(sourcePaths, destinationDirectory, move, conflictResolver));
                HandleTransferCompletion(fallback, move, isDuplicate, destinationDirectory, sourcePane, targetPane, clearCutClipboardOnSuccess);
                return;
            }

            isTransferRunning = true;
            activeTransferCts?.Dispose();
            activeTransferCts = new CancellationTokenSource();
            CancellationToken token = activeTransferCts.Token;

            string verb = move ? LocalizationStrings.TransferMoving : LocalizationStrings.TransferCopying;
            string firstName = Path.GetFileName(sourcePaths[0].TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (TransferProgressCard != null) {
                TransferTitleText.Text = $"{verb} · {firstName}";
                TransferDetailText.Text = $"0%  ·  0/{sourcePaths.Count}";
                TransferFillCol.Width = new GridLength(0.01, GridUnitType.Star);
                TransferEmptyCol.Width = new GridLength(0.99, GridUnitType.Star);
                TransferProgressCard.Visibility = Visibility.Visible;
            }

            var progress = new Progress<FileTransferProgress>(p => {
                if (TransferProgressCard == null) return;
                string opVerb = p.IsMove ? LocalizationStrings.TransferMoving : LocalizationStrings.TransferCopying;
                TransferTitleText.Text = string.IsNullOrWhiteSpace(p.CurrentItemName)
                    ? opVerb
                    : $"{opVerb} · {p.CurrentItemName}";

                double ratio = Math.Max(0.01, Math.Min(1.0, p.Percent / 100.0));
                TransferFillCol.Width = new GridLength(ratio, GridUnitType.Star);
                TransferEmptyCol.Width = new GridLength(Math.Max(0.001, 1.0 - ratio), GridUnitType.Star);

                string speed = p.BytesPerSecond > 1024
                    ? $"{FileOperationsService.FormatByteSize((long)p.BytesPerSecond)}/s"
                    : string.Empty;
                string countPart = p.TotalFiles > 0 ? $"{p.CompletedFiles}/{p.TotalFiles}" : string.Empty;
                string details = $"{p.Percent:0}%";
                if (!string.IsNullOrEmpty(speed)) details += $"  ·  {speed}";
                if (!string.IsNullOrEmpty(countPart)) details += $"  ·  {countPart}";
                TransferDetailText.Text = details;
            });

            try {
                FileOperationOutcome outcome = await Task.Run(() =>
                    isDuplicate
                        ? FileOperationsService.DuplicateItems(sourcePaths, progress, token)
                        : FileOperationsService.CopyOrMoveItemsWithProgress(sourcePaths, destinationDirectory, move, progress, token, conflictResolver),
                    token);

                HandleTransferCompletion(outcome, move, isDuplicate, destinationDirectory, sourcePane, targetPane, clearCutClipboardOnSuccess);
            } catch (OperationCanceledException) {
                ShowToast(LocalizationStrings.ToastTransferCancelled, isError: false);
                sourcePane?.RefreshDirectory();
                if (targetPane != null && targetPane != sourcePane) {
                    targetPane.RefreshDirectory();
                }
            } finally {
                isTransferRunning = false;
                if (TransferProgressCard != null) {
                    TransferProgressCard.Visibility = Visibility.Collapsed;
                }
                activeTransferCts?.Dispose();
                activeTransferCts = null;
            }
        }

        private void HandleTransferCompletion(
            FileOperationOutcome outcome,
            bool move,
            bool isDuplicate,
            string destinationDirectory,
            WorkspacePane sourcePane,
            WorkspacePane targetPane,
            bool clearCutClipboardOnSuccess) {
            if (outcome == null) return;
            if (outcome.Success) {
                if (clearCutClipboardOnSuccess && move && outcome.MovedPairs.Count > 0) {
                    try { Clipboard.Clear(); } catch { }
                }

                if (outcome.AffectedPaths.Count == 0 && !string.IsNullOrWhiteSpace(outcome.Message)) {
                    ShowToast(outcome.Message, isError: false);
                } else {
                    if (move && outcome.MovedPairs.Count > 0) {
                        FileOperationUndoManager.Default.RecordRenameOrMove(
                            outcome.MovedPairs,
                            $"{LocalizationStrings.TransferMoving} ({outcome.MovedPairs.Count})");
                    } else if (outcome.AffectedPaths.Count > 0) {
                        FileOperationUndoManager.Default.RecordCreatedItems(
                            outcome.AffectedPaths,
                            isDuplicate ? LocalizationStrings.MenuDuplicate : LocalizationStrings.TransferCopying);
                    }

                    ShowToast(
                        isDuplicate
                            ? LocalizationStrings.ToastDuplicated(outcome.AffectedPaths.Count)
                            : LocalizationStrings.ToastPasted(outcome.AffectedPaths.Count, move),
                        isError: false);

                    // Auto-select & reveal newly created/moved items in the destination pane.
                    if (outcome.AffectedPaths.Count > 0 && !string.IsNullOrWhiteSpace(destinationDirectory)) {
                        string normDest = destinationDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                        if (Pane1 != null && string.Equals((Pane1.CurrentPath ?? string.Empty).TrimEnd('\\'), normDest, StringComparison.OrdinalIgnoreCase)) {
                            Pane1.SelectAndRevealPaths(outcome.AffectedPaths);
                        }
                        if (isDualPaneEnabled && Pane2 != null && string.Equals((Pane2.CurrentPath ?? string.Empty).TrimEnd('\\'), normDest, StringComparison.OrdinalIgnoreCase)) {
                            Pane2.SelectAndRevealPaths(outcome.AffectedPaths);
                        }
                    }
                }

                sourcePane?.RefreshDirectory();
                if (targetPane != null && targetPane != sourcePane) {
                    targetPane.RefreshDirectory();
                } else if (isDualPaneEnabled) {
                    WorkspacePane other = sourcePane == Pane1 ? Pane2 : Pane1;
                    other?.RefreshDirectory();
                }
                BuildSideBar();
            } else {
                ShowToast(outcome.Message, isError: true);
            }
            UpdateUndoButtonState();
        }

        private void FileMetadataStore_TagsChanged(object sender, EventArgs e) {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            Dispatcher.BeginInvoke(new Action(UpdateSidebarTagCounts));
        }

        private void PinFolderToSidebar(string folderPath) {
            if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath)) return;
            string normalized = folderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (normalized.Length == 2 && normalized[1] == ':') normalized += @"\";

            if (pinnedFolders.Any(p => string.Equals(p.TrimEnd('\\'), normalized.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) {
                return;
            }

            pinnedFolders.Add(normalized);
            BuildSideBar();
            string name = Path.GetFileName(normalized.TrimEnd('\\'));
            ShowToast(LocalizationStrings.ToastPinned(string.IsNullOrWhiteSpace(name) ? normalized : name), isError: false);
        }

        private void UnpinFolderFromSidebar(string folderPath) {
            int removed = pinnedFolders.RemoveAll(p => string.Equals(p.TrimEnd('\\'), (folderPath ?? string.Empty).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
            if (removed > 0) {
                BuildSideBar();
                string name = Path.GetFileName((folderPath ?? string.Empty).TrimEnd('\\'));
                ShowToast(LocalizationStrings.ToastUnpinned(string.IsNullOrWhiteSpace(name) ? folderPath : name), isError: false);
            }
        }

        private void TransferItemsToOtherPane(WorkspacePane sourcePane, TransferToPaneEventArgs args) {
            if (args == null || args.SourcePaths.Count == 0) return;

            if (!isDualPaneEnabled) {
                isDualPaneEnabled = true;
                ApplyPaneLayout();
            }

            WorkspacePane targetPane = sourcePane == Pane1 ? Pane2 : Pane1;
            string destDir = targetPane?.CurrentPath;
            if (string.IsNullOrWhiteSpace(destDir) || !Directory.Exists(destDir)) {
                ShowToast("Target pane directory is not available.", isError: true);
                return;
            }

            _ = RunTrackedTransferAsync(args.SourcePaths, destDir, args.Move, isDuplicate: false, sourcePane: sourcePane, targetPane: targetPane);
        }

        private void ContentView(object sender, RoutedEventArgs e) {
            UpdateWindowClips();
            BuildSideBar();
            ApplySidebarVisibility();
            EnsurePreviewPanelCreated();
            ApplyPreviewVisibility();
            if (settings.IsZoomed && isZoom == 0) {
                ToggleWindowZoom();
            }
            UpdateToolbarStates();
        }

        private void ToggleSidebarVisibility() {
            if (isSidebarVisible && SidebarColumn != null && SidebarColumn.Width.IsAbsolute && SidebarColumn.Width.Value >= 168) {
                savedSidebarWidth = SidebarColumn.Width.Value;
            }
            isSidebarVisible = !isSidebarVisible;
            ApplySidebarVisibility();
            ShowToast(LocalizationStrings.ToastSidebarToggled(isSidebarVisible), isError: false);
        }

        private void ApplySidebarVisibility() {
            if (SidebarColumn == null || LeftSideOutside == null || MainBodyGrid == null) return;
            if (isSidebarVisible) {
                LeftSideOutside.Visibility = Visibility.Visible;
                SidebarColumn.MinWidth = 168;
                SidebarColumn.MaxWidth = 320;
                SidebarColumn.Width = new GridLength(Math.Max(168, Math.Min(320, savedSidebarWidth)));
                if (MainBodyGrid.ColumnDefinitions.Count > 1) {
                    MainBodyGrid.ColumnDefinitions[1].Width = new GridLength(4);
                }
            } else {
                LeftSideOutside.Visibility = Visibility.Collapsed;
                SidebarColumn.MinWidth = 0;
                SidebarColumn.MaxWidth = 0;
                SidebarColumn.Width = new GridLength(0);
                if (MainBodyGrid.ColumnDefinitions.Count > 1) {
                    MainBodyGrid.ColumnDefinitions[1].Width = new GridLength(0);
                }
            }
        }

        private void EnsurePreviewPanelCreated() {
            if (previewPanel != null || InspectorHost == null) {
                return;
            }

            previewPanel = new PreviewPanel();
            previewPanel.AutoCalculateFolderSize = autoCalculateFolderSizeInPreview;
            previewPanel.ApplyTheme(palette);
            previewPanel.CloseRequested += (_, __) => {
                isPreviewOpen = false;
                ApplyPreviewVisibility();
                UpdateToolbarStates();
            };
            previewPanel.OpenPathRequested += (_, path) => {
                if (string.IsNullOrWhiteSpace(path)) return;
                if (Directory.Exists(path)) {
                    activePane?.ChangeDirectory(path);
                } else {
                    ExplorerBackend.Default.ExecuteAction(new ExplorerActionRequest(ExplorerActionKind.Open, path));
                }
            };
            previewPanel.RevealPathRequested += (_, path) => {
                if (!string.IsNullOrWhiteSpace(path)) {
                    ExplorerBackend.Default.ExecuteAction(new ExplorerActionRequest(ExplorerActionKind.OpenContainingFolder, path));
                }
            };
            previewPanel.CopyPathRequested += (_, path) => {
                if (!string.IsNullOrWhiteSpace(path)) {
                    ExplorerBackend.Default.ExecuteAction(new ExplorerActionRequest(ExplorerActionKind.CopyPath, path));
                    ShowToast(LocalizationStrings.ToastPathCopied, isError: false);
                }
            };
            previewPanel.HashCopied += (_, algo) => ShowToast(LocalizationStrings.ToastHashCopied(algo), isError: false);
            previewPanel.InfoToastRequested += (_, msg) => ShowToast(msg, isError: false);
            InspectorHost.Child = previewPanel;
            if (activePane != null) {
                previewPanel.InspectItems(activePane.GetSelectedItems());
            }
        }

        private void SetActivePane(WorkspacePane pane) {
            if (pane == null || pane == activePane) {
                UpdatePaneActiveVisuals();
                return;
            }

            if (activePane != null) {
                activePane.PropertyChanged -= ActivePane_PropertyChanged;
                activePane.IsActivePane = false;
            }

            activePane = pane;
            activePane.IsActivePane = true;
            activePane.PropertyChanged += ActivePane_PropertyChanged;

            UpdatePaneActiveVisuals();
            UpdateCurrentFolder();
            SyncSearchBoxWithActivePane();
            UpdateToolbarStates();
            UpdatePreviewForSelection(activePane.GetSelectedItems());
        }

        private void UpdatePaneActiveVisuals() {
            if (Pane1 != null) {
                Pane1.IsActivePane = activePane == Pane1;
                Pane1.ShowPaneHeader = isDualPaneEnabled;
            }
            if (Pane2 != null) {
                Pane2.IsActivePane = activePane == Pane2;
                Pane2.ShowPaneHeader = isDualPaneEnabled;
            }
        }

        private void ActivePane_PropertyChanged(object sender, PropertyChangedEventArgs e) {
            if (e.PropertyName == nameof(WorkspacePane.CurrentFolder)
                || e.PropertyName == nameof(WorkspacePane.CurrentPath)) {
                UpdateCurrentFolder();
            }

            if (e.PropertyName == nameof(WorkspacePane.CanGoBack)
                || e.PropertyName == nameof(WorkspacePane.CanGoForward)
                || e.PropertyName == nameof(WorkspacePane.CanGoUp)
                || e.PropertyName == nameof(WorkspacePane.ViewMode)
                || e.PropertyName == nameof(WorkspacePane.ShowHiddenFiles)
                || e.PropertyName == nameof(WorkspacePane.IsFlatViewMode)
                || e.PropertyName == nameof(WorkspacePane.ActiveTagCollection)) {
                UpdateToolbarStates();
                HighlightSidebarSelection(activePane.IsTagCollectionMode ? string.Empty : activePane.CurrentPath);
            }
        }

        private void UpdateCurrentFolder() {
            if (activePane == null) {
                return;
            }

            if (activePane.IsSearchMode || activePane.IsTagCollectionMode) {
                CurrentFolder = activePane.CurrentFolder;
                HighlightSidebarSelection(string.Empty);
                return;
            }

            string path = activePane.CurrentPath;
            if (string.IsNullOrWhiteSpace(path)) {
                CurrentFolder = string.Empty;
                HighlightSidebarSelection(string.Empty);
                return;
            }

            string name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrWhiteSpace(name)) {
                name = path;
            }
            CurrentFolder = name;
            HighlightSidebarSelection(path);
        }

        private void UpdateToolbarStates() {
            if (palette == null) return;

            if (PathBack != null) {
                PathBack.IsEnabled = activePane?.CanGoBack ?? false;
            }
            if (PathMove != null) {
                PathMove.IsEnabled = activePane?.CanGoForward ?? false;
            }
            if (PathUp != null) {
                PathUp.IsEnabled = activePane?.CanGoUp ?? false;
            }

            PaneViewMode mode = activePane?.ViewMode ?? PaneViewMode.List;
            if (ViewListView != null && ViewGridView != null && ViewColumnView != null) {
                ViewListView.Background = mode == PaneViewMode.List ? palette.SegmentActiveBackground : Brushes.Transparent;
                ViewListView.Foreground = mode == PaneViewMode.List ? palette.AccentBrush : palette.SecondaryText;
                ViewGridView.Background = mode == PaneViewMode.Grid ? palette.SegmentActiveBackground : Brushes.Transparent;
                ViewGridView.Foreground = mode == PaneViewMode.Grid ? palette.AccentBrush : palette.SecondaryText;
                ViewColumnView.Background = mode == PaneViewMode.Columns ? palette.SegmentActiveBackground : Brushes.Transparent;
                ViewColumnView.Foreground = mode == PaneViewMode.Columns ? palette.AccentBrush : palette.SecondaryText;
            }

            bool flatOn = activePane?.IsFlatViewMode ?? false;
            if (ToggleFlatViewButton != null) {
                ToggleFlatViewButton.Background = flatOn ? palette.ControlActiveBackground : Brushes.Transparent;
                ToggleFlatViewButton.Foreground = flatOn ? palette.SidebarSelectedText : palette.PrimaryText;
            }

            bool hiddenOn = activePane?.ShowHiddenFiles ?? showHiddenFiles;
            if (ToggleHiddenButton != null) {
                ToggleHiddenButton.Background = hiddenOn ? palette.ControlActiveBackground : Brushes.Transparent;
                ToggleHiddenButton.Foreground = hiddenOn ? palette.SidebarSelectedText : palette.PrimaryText;
            }

            if (TogglePreviewButton != null) {
                TogglePreviewButton.Background = isPreviewOpen ? palette.ControlActiveBackground : Brushes.Transparent;
                TogglePreviewButton.Foreground = isPreviewOpen ? palette.SidebarSelectedText : palette.PrimaryText;
            }

            UpdateUndoButtonState();
            UpdatePaneLayoutButtonStates();
        }

        private void BuildSideBar() {
            SideBar.Children.Clear();
            sidebarVisuals.Clear();
            sidebarTagVisuals.Clear();
            sidebarSectionHeaders.Clear();

            AddSidebarSectionHeader(LocalizationStrings.CommonPlacesTitle, isFirst: true);
            foreach (SidebarEntry entry in BuildFavoriteEntries()) {
                AddSidebarItem(entry);
            }

            if (pinnedFolders.Count > 0) {
                AddSidebarSectionHeader(LocalizationStrings.PinnedSectionTitle, isFirst: false);
                foreach (string pinned in pinnedFolders.ToList()) {
                    if (!Directory.Exists(pinned)) continue;
                    string label = Path.GetFileName(pinned.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    AddSidebarItem(new SidebarEntry {
                        Path = pinned,
                        Label = string.IsNullOrWhiteSpace(label) ? pinned : label,
                        Icon = "/icon/folder.svg",
                        Tooltip = pinned,
                        IsPinned = true
                    });
                }
            }

            AddSidebarSectionHeader(LocalizationStrings.LocationsTitle, isFirst: false);
            foreach (SidebarEntry entry in BuildDriveEntries()) {
                AddSidebarItem(entry);
            }

            AddSidebarSectionHeader(LocalizationStrings.TagsSectionTitle, isFirst: false);
            foreach (FileTagColor tagColor in FileTagPalette.AllColors) {
                AddSidebarTagItem(tagColor);
            }

            HighlightSidebarSelection(activePane?.CurrentPath);
        }

        private void AddSidebarTagItem(FileTagColor tagColor) {
            var container = new SquircleBorder {
                MinHeight = 35,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Background = Brushes.Transparent,
                CornerRadius = 14.0,
                Padding = new Thickness(12, 4, 10, 4),
                Margin = new Thickness(0, 2, 0, 2),
                Cursor = Cursors.Hand,
                Tag = tagColor
            };

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var dot = new Ellipse {
                Width = 11,
                Height = 11,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(FileTagPalette.GetHex(tagColor)))
            };
            Grid.SetColumn(dot, 0);

            var label = new TextBlock {
                Text = FileTagPalette.GetDisplayName(tagColor),
                FontSize = 15.5,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = palette.SidebarText,
                Margin = new Thickness(6, 0, 0, 0)
            };
            Grid.SetColumn(label, 1);

            int count = FileMetadataStore.Default.GetTagCount(tagColor);
            var countText = new TextBlock {
                Text = count > 0 ? count.ToString() : string.Empty,
                FontSize = 12.5,
                FontFamily = new FontFamily("Consolas, Segoe UI"),
                Foreground = palette.MutedText,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 4, 0)
            };
            Grid.SetColumn(countText, 2);

            row.Children.Add(dot);
            row.Children.Add(label);
            row.Children.Add(countText);
            container.Child = row;

            container.MouseEnter += (_, __) => {
                if (selectedSidebarTag != tagColor) {
                    container.Background = palette.SidebarHover;
                }
            };
            container.MouseLeave += (_, __) => {
                if (selectedSidebarTag != tagColor) {
                    container.Background = Brushes.Transparent;
                }
            };
            container.PreviewMouseLeftButtonDown += (_, __) => {
                selectedSidebarTag = tagColor;
                activePane?.ShowTagCollection(tagColor);
                HighlightSidebarSelection(string.Empty);
            };

            SideBar.Children.Add(container);
            sidebarTagVisuals.Add(new SidebarTagVisual {
                Color = tagColor,
                Container = container,
                Label = label,
                CountText = countText
            });
        }

        private void UpdateSidebarTagCounts() {
            foreach (var tv in sidebarTagVisuals) {
                int count = FileMetadataStore.Default.GetTagCount(tv.Color);
                tv.CountText.Text = count > 0 ? count.ToString() : string.Empty;
            }
        }

        private void AddSidebarSectionHeader(string text, bool isFirst) {
            var header = new TextBlock {
                Text = text,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                Foreground = palette.MutedText,
                Margin = new Thickness(12, isFirst ? 2 : 14, 10, 5)
            };
            sidebarSectionHeaders.Add(header);
            SideBar.Children.Add(header);
        }

        private void AddSidebarItem(SidebarEntry entry) {
            bool hasUsageBar = entry.UsageRatio.HasValue;
            var container = new SquircleBorder {
                MinHeight = hasUsageBar ? 44 : 36,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Background = Brushes.Transparent,
                CornerRadius = hasUsageBar ? 16.0 : 14.5,
                Padding = new Thickness(12, hasUsageBar ? 6 : 5, 10, hasUsageBar ? 6 : 5),
                Margin = new Thickness(0, 2, 0, 2),
                Cursor = Cursors.Hand,
                Tag = entry.Path,
                ToolTip = string.IsNullOrWhiteSpace(entry.Tooltip) ? entry.Path : entry.Tooltip
            };

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var icon = new ThemedSvgIcon {
                Width = 22,
                Height = 22,
                Source = new Uri(entry.Icon, UriKind.Relative),
                IconBrush = palette.SidebarText,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Grid.SetColumn(icon, 0);

            var textBlock = new TextBlock {
                Text = entry.Label,
                FontSize = hasUsageBar ? 15.5 : 17,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left,
                Foreground = palette.SidebarText,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(7, 0, 0, 0)
            };

            SquircleBorder usageTrack = null;
            if (hasUsageBar) {
                var contentStack = new StackPanel {
                    Orientation = Orientation.Vertical,
                    VerticalAlignment = VerticalAlignment.Center
                };
                contentStack.Children.Add(textBlock);

                double ratio = Math.Max(0, Math.Min(1, entry.UsageRatio.Value));
                usageTrack = new SquircleBorder {
                    Height = 3.5,
                    CornerRadius = 1.0,
                    Background = palette.DividerBrush,
                    Margin = new Thickness(6, 4, 2, 0),
                    ClipChild = true
                };

                var fillGrid = new Grid();
                fillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.01, ratio), GridUnitType.Star) });
                fillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, 1.0 - ratio), GridUnitType.Star) });

                Color barColor = ratio > 0.90
                    ? (Color)ColorConverter.ConvertFromString("#EF4444")
                    : ratio > 0.78
                        ? (Color)ColorConverter.ConvertFromString("#F59E0B")
                        : palette.AccentColor;
                var fillBrush = new SolidColorBrush(barColor);
                fillBrush.Freeze();

                var barFill = new SquircleBorder {
                    Background = fillBrush,
                    CornerRadius = 1.0
                };
                Grid.SetColumn(barFill, 0);
                fillGrid.Children.Add(barFill);
                usageTrack.Child = fillGrid;
                contentStack.Children.Add(usageTrack);

                Grid.SetColumn(contentStack, 1);
                row.Children.Add(contentStack);
            } else {
                Grid.SetColumn(textBlock, 1);
                row.Children.Add(textBlock);
            }

            row.Children.Add(icon);
            container.Child = row;

            container.MouseEnter += SidebarItem_MouseEnter;
            container.MouseLeave += SidebarItem_MouseLeave;
            container.PreviewMouseLeftButtonDown += SidebarItem_Click;
            string dropTargetPath = entry.Path;
            container.PreviewMouseDown += (_, ev) => {
                if (ev.ChangedButton == MouseButton.Middle && Directory.Exists(dropTargetPath)) {
                    ev.Handled = true;
                    activePane?.OpenNewTab(dropTargetPath, activate: true);
                }
            };
            container.AllowDrop = true;
            container.DragOver += (_, ev) => {
                if (ev.Data.GetDataPresent(DataFormats.FileDrop) && Directory.Exists(dropTargetPath)) {
                    string[] dropped = ev.Data.GetData(DataFormats.FileDrop) as string[];
                    if (WorkspacePane.CanDropPathsOntoDirectory(dropped, dropTargetPath, ev.KeyStates, out bool isCopy)) {
                        ev.Effects = isCopy ? DragDropEffects.Copy : DragDropEffects.Move;
                        container.Background = palette.DropTargetBackground;
                        container.BorderBrush = palette.AccentBrush;
                        container.BorderThickness = new Thickness(1.25);
                        ev.Handled = true;
                        return;
                    }
                }
                ev.Effects = DragDropEffects.None;
                ev.Handled = true;
            };
            container.DragLeave += (_, __) => {
                container.BorderBrush = Brushes.Transparent;
                container.BorderThickness = new Thickness(0);
                container.Background = IsSidebarSelected(dropTargetPath) ? palette.SidebarSelected : Brushes.Transparent;
            };
            container.Drop += (_, ev) => {
                container.BorderBrush = Brushes.Transparent;
                container.BorderThickness = new Thickness(0);
                container.Background = IsSidebarSelected(dropTargetPath) ? palette.SidebarSelected : Brushes.Transparent;
                if (ev.Data.GetDataPresent(DataFormats.FileDrop) && Directory.Exists(dropTargetPath)) {
                    string[] dropped = ev.Data.GetData(DataFormats.FileDrop) as string[];
                    if (WorkspacePane.CanDropPathsOntoDirectory(dropped, dropTargetPath, ev.KeyStates, out bool isCopy)) {
                        ev.Handled = true;
                        _ = RunTrackedTransferAsync(dropped, dropTargetPath, move: !isCopy, isDuplicate: false, sourcePane: activePane, targetPane: activePane);
                    }
                }
            };
            if (entry.IsPinned) {
                string pinnedPath = entry.Path;
                var ctx = new ContextMenu();
                var openNewTab = new MenuItem { Header = LocalizationStrings.MenuOpenInNewTab };
                openNewTab.Click += (_, __) => activePane?.OpenNewTab(pinnedPath);
                var unpinItem = new MenuItem { Header = LocalizationStrings.MenuUnpinFromSidebar };
                unpinItem.Click += (_, __) => UnpinFolderFromSidebar(pinnedPath);
                ctx.Items.Add(openNewTab);
                ctx.Items.Add(unpinItem);
                container.ContextMenu = ctx;
            } else {
                string entryPath = entry.Path;
                var ctx = new ContextMenu();
                var openNewTab = new MenuItem { Header = LocalizationStrings.MenuOpenInNewTab };
                openNewTab.Click += (_, __) => activePane?.OpenNewTab(entryPath);
                ctx.Items.Add(openNewTab);
                container.ContextMenu = ctx;
            }

            SideBar.Children.Add(container);
            sidebarVisuals.Add(new SidebarVisual {
                Path = entry.Path,
                Container = container,
                Icon = icon,
                Label = textBlock,
                UsageTrack = usageTrack
            });
        }

        private IEnumerable<SidebarEntry> BuildFavoriteEntries() {
            var items = new List<SidebarEntry>();
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            if (Directory.Exists(userProfile)) {
                items.Add(new SidebarEntry { Path = userProfile, Label = Environment.UserName, Icon = "/icon/house.svg" });
            }

            AddIfExists(items, Environment.GetFolderPath(Environment.SpecialFolder.Desktop), LocalizationStrings.Desktop, "/icon/pc.svg");
            AddIfExists(items, Path.Combine(userProfile, "Downloads"), LocalizationStrings.Downloads, "/icon/icloud.and.arrow.down.svg");
            AddIfExists(items, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), LocalizationStrings.Documents, "/icon/doc.text.svg");
            AddIfExists(items, Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), LocalizationStrings.Pictures, "/icon/camera.svg");
            AddIfExists(items, Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), LocalizationStrings.Music, "/icon/headphones.svg");
            AddIfExists(items, Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), LocalizationStrings.Videos, "/icon/film.svg");

            return items;
        }

        private IEnumerable<SidebarEntry> BuildDriveEntries() {
            var items = new List<SidebarEntry>();
            var drives = DriveInfo.GetDrives()
                .Where(d => d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable || d.DriveType == DriveType.Network)
                .OrderBy(d => d.DriveType == DriveType.Fixed ? 0 : (d.DriveType == DriveType.Removable ? 1 : 2))
                .ThenBy(d => d.Name);

            foreach (DriveInfo drive in drives) {
                try {
                    if (!drive.IsReady) continue;

                    string letter = drive.Name.TrimEnd(Path.DirectorySeparatorChar);
                    string label = LocalizationStrings.DriveLabel(letter, drive.VolumeLabel);
                    double? usageRatio = null;
                    string tooltip = drive.RootDirectory.FullName;

                    if (drive.TotalSize > 0) {
                        usageRatio = 1.0 - ((double)drive.TotalFreeSpace / drive.TotalSize);
                        string totalText = FileOperationsService.FormatByteSize(drive.TotalSize);
                        string freeText = FileOperationsService.FormatByteSize(drive.TotalFreeSpace);
                        tooltip = $"{label} — {LocalizationStrings.DriveUsage(totalText, freeText)}";
                    }

                    items.Add(new SidebarEntry {
                        Path = drive.RootDirectory.FullName,
                        Label = label,
                        Icon = "/icon/internaldrive.svg",
                        Tooltip = tooltip,
                        UsageRatio = usageRatio
                    });
                } catch {
                    // Skip inaccessible drives.
                }
            }

            return items;
        }

        private void AddIfExists(ICollection<SidebarEntry> items, string path, string label, string icon) {
            if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path)) {
                items.Add(new SidebarEntry { Path = path, Label = label, Icon = icon });
            }
        }

        private void SidebarItem_MouseEnter(object sender, MouseEventArgs e) {
            if (sender is SquircleBorder border) {
                string path = border.Tag as string;
                if (!IsSidebarSelected(path)) {
                    border.Background = palette.SidebarHover;
                    SetSidebarForeground(border, palette.SidebarText);
                }
            }
        }

        private void SidebarItem_MouseLeave(object sender, MouseEventArgs e) {
            if (sender is SquircleBorder border) {
                string path = border.Tag as string;
                if (!IsSidebarSelected(path)) {
                    border.Background = Brushes.Transparent;
                    SetSidebarForeground(border, palette.SidebarText);
                }
            }
        }

        private void SidebarItem_Click(object sender, MouseButtonEventArgs e) {
            if (sender is FrameworkElement fe && fe.Tag is string path && activePane != null) {
                activePane.ChangeDirectory(path);
                HighlightSidebarSelection(path);
            }
        }

        private void HighlightSidebarSelection(string path) {
            selectedSidebarPath = path ?? string.Empty;
            selectedSidebarTag = activePane?.ActiveTagCollection ?? FileTagColor.None;
            if (palette == null) return;

            foreach (var visual in sidebarVisuals) {
                bool isMatch = selectedSidebarTag == FileTagColor.None && IsSidebarSelected(visual.Path);
                Brush foreground = isMatch ? palette.SidebarSelectedText : palette.SidebarText;
                visual.Container.Background = isMatch ? palette.SidebarSelected : Brushes.Transparent;
                visual.Label.Foreground = foreground;
                visual.Label.FontWeight = isMatch ? FontWeights.SemiBold : FontWeights.Normal;
                visual.Icon.IconBrush = foreground;
            }

            foreach (var tv in sidebarTagVisuals) {
                bool isMatch = selectedSidebarTag != FileTagColor.None && tv.Color == selectedSidebarTag;
                tv.Container.Background = isMatch ? palette.SidebarSelected : Brushes.Transparent;
                tv.Label.Foreground = isMatch ? palette.SidebarSelectedText : palette.SidebarText;
                tv.Label.FontWeight = isMatch ? FontWeights.SemiBold : FontWeights.Normal;
                tv.CountText.Foreground = isMatch ? palette.SidebarSelectedText : palette.MutedText;
            }
        }

        private bool IsSidebarSelected(string path) {
            if (string.IsNullOrWhiteSpace(selectedSidebarPath) || string.IsNullOrWhiteSpace(path)) return false;
            return string.Equals(
                selectedSidebarPath.TrimEnd(Path.DirectorySeparatorChar),
                path.TrimEnd(Path.DirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase);
        }

        private void SetSidebarForeground(SquircleBorder container, Brush brush) {
            var visual = sidebarVisuals.FirstOrDefault(v => v.Container == container);
            if (visual != null) {
                visual.Label.Foreground = brush;
                visual.Icon.IconBrush = brush;
            }
        }

        private void MainWindow_Resize(object sender, EventArgs e) {
            UpdateWindowClips();
        }

        private void UpdateWindowClips() {
            if (ActualWidth <= 2 || ActualHeight <= 2) {
                return;
            }

            if (isZoom == 1) {
                Info = $"M0,0 L{ActualWidth},0 L{ActualWidth},{ActualHeight} L0,{ActualHeight} Z";
            } else {
                Info = Window_Corner(ActualHeight, ActualWidth, 16, 0.75);
            }
        }

        private void ApplyThemePreference(ThemePreference preference) {
            switch (preference) {
                case ThemePreference.Light:
                    useSystemTheme = false;
                    ApplyTheme(ThemeMode.Light);
                    break;
                case ThemePreference.Dark:
                    useSystemTheme = false;
                    ApplyTheme(ThemeMode.Dark);
                    break;
                default:
                    useSystemTheme = true;
                    ApplySystemTheme();
                    break;
            }
        }

        private void ApplySystemTheme() {
            ThemeMode mode = DetectSystemTheme();
            ApplyTheme(mode);
        }

        private ThemeMode DetectSystemTheme() {
            try {
                using (var key = Registry.CurrentUser.OpenSubKey(PersonalizeRegistryPath)) {
                    object value = key?.GetValue(AppsUseLightThemeValue);
                    if (value is int intValue) {
                        return intValue == 0 ? ThemeMode.Dark : ThemeMode.Light;
                    }
                }
            } catch {
                // Fall back to light if detection fails.
            }
            return ThemeMode.Light;
        }

        private void ApplyTheme(ThemeMode mode) {
            currentTheme = mode;
            palette = mode == ThemeMode.Dark ? ThemePalettes.CreateDark() : ThemePalettes.CreateLight();
            ApplyPalette();
        }

        private void SetResourceBrush(string key, Brush brush) {
            Resources[key] = brush;
            if (Application.Current != null) {
                Application.Current.Resources[key] = brush;
            }
        }

        private void ApplyPalette() {
            if (palette == null) return;

            SetResourceBrush("WindowBackgroundBrush", palette.WindowBackground);
            SetResourceBrush("WindowBorderBrush", palette.WindowBorder);
            SetResourceBrush("TopBarBackgroundBrush", palette.TopBarBackground);
            SetResourceBrush("DividerBrush", palette.DividerBrush);
            SetResourceBrush("SidebarBackgroundBrush", palette.SidebarBackground);
            SetResourceBrush("SidebarHoverBrush", palette.SidebarHover);
            SetResourceBrush("SidebarSelectedBrush", palette.SidebarSelected);
            SetResourceBrush("SidebarTextBrush", palette.SidebarText);
            SetResourceBrush("SidebarSelectedTextBrush", palette.SidebarSelectedText);
            SetResourceBrush("PrimaryTextBrush", palette.PrimaryText);
            SetResourceBrush("SecondaryTextBrush", palette.SecondaryText);
            SetResourceBrush("MutedTextBrush", palette.MutedText);
            SetResourceBrush("ControlBackgroundBrush", palette.ControlBackground);
            SetResourceBrush("ControlBorderBrush", palette.ControlBorder);
            SetResourceBrush("ControlHoverBrush", palette.ControlHoverBackground);
            SetResourceBrush("ControlActiveBrush", palette.ControlActiveBackground);
            SetResourceBrush("SegmentTrackBrush", palette.SegmentTrackBackground);
            SetResourceBrush("SegmentActiveBrush", palette.SegmentActiveBackground);
            SetResourceBrush("InputBackgroundBrush", palette.InputBackground);
            SetResourceBrush("InputBorderBrush", palette.InputBorder);
            SetResourceBrush("InputFocusBorderBrush", palette.InputFocusBorder);
            SetResourceBrush("MenuBackgroundBrush", palette.MenuBackground);
            SetResourceBrush("MenuBorderBrush", palette.MenuBorder);
            SetResourceBrush("SubtleSurfaceBrush", palette.SubtleSurface);
            SetResourceBrush("PaneBackgroundBrush", palette.PaneBackground);
            SetResourceBrush("PaneHeaderBackgroundBrush", palette.PaneHeaderBackground);
            SetResourceBrush("PaneBorderBrush", palette.PaneBorder);
            SetResourceBrush("PaneActiveBorderBrush", palette.PaneActiveBorder);
            SetResourceBrush("ListHoverBrush", palette.ListHoverBackground);
            SetResourceBrush("ListSelectedBrush", palette.ListSelectedBackground);
            SetResourceBrush("ListSelectedTextBrush", palette.ListSelectedText);
            SetResourceBrush("ScrollBarThumbBrush", palette.ScrollBarThumb);
            SetResourceBrush("ScrollBarThumbHoverBrush", palette.ScrollBarThumbHover);
            SetResourceBrush("AccentBrush", palette.AccentBrush);
            SetResourceBrush("IconBrush", palette.PrimaryText);
            SetResourceBrush("DangerTextBrush", palette.DangerText);
            SetResourceBrush("DangerHoverBrush", palette.DangerHoverBackground);
            SetResourceBrush("ToastBackgroundBrush", palette.ToastBackground);
            SetResourceBrush("ToastBorderBrush", palette.ToastBorder);
            SetResourceBrush("ToastTextBrush", palette.ToastText);

            if (currentFolderRegion != null) {
                currentFolderRegion.Foreground = palette.PrimaryText;
            }

            ApplySidebarPalette();
            ApplyPanePalette();
            previewPanel?.ApplyTheme(palette);
            RebuildDropBasketUI();
            UpdateModeButtonsAppearance();
            UpdateToolbarStates();
            UpdateSearchScopeAppearance();
        }

        private void ApplySidebarPalette() {
            foreach (TextBlock header in sidebarSectionHeaders) {
                header.Foreground = palette.MutedText;
            }

            foreach (var visual in sidebarVisuals) {
                Brush foreground = IsSidebarSelected(visual.Path) ? palette.SidebarSelectedText : palette.SidebarText;
                visual.Label.Foreground = foreground;
                visual.Icon.IconBrush = foreground;
                if (visual.UsageTrack != null) {
                    visual.UsageTrack.Background = palette.DividerBrush;
                }
            }
            HighlightSidebarSelection(selectedSidebarPath);
        }

        private void ApplyPanePalette() {
            Pane1?.ApplyTheme(palette);
            Pane2?.ApplyTheme(palette);
            if (Pane1Host != null) {
                Pane1Host.Background = palette.PaneBackground;
            }
            if (Pane2Host != null) {
                Pane2Host.Background = palette.PaneBackground;
            }
        }

        private void TogglePaneLayout_Click(object sender, RoutedEventArgs e) {
            paneStacked = !paneStacked;
            ApplyPaneLayout();
        }

        private void ToggleDualPane_Click(object sender, RoutedEventArgs e) {
            isDualPaneEnabled = !isDualPaneEnabled;
            if (isDualPaneEnabled && Pane2 != null && !Pane2.IsLoaded && string.IsNullOrWhiteSpace(Pane2.InitialPath) && activePane != null) {
                Pane2.InitialPath = activePane.CurrentPath;
            }
            ApplyPaneLayout();
        }

        private void OpenFolderInOtherPane(WorkspacePane sourcePane, string folderPath) {
            if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath)) {
                return;
            }

            if (!isDualPaneEnabled) {
                isDualPaneEnabled = true;
                ApplyPaneLayout();
            }

            WorkspacePane targetPane = sourcePane == Pane1 ? Pane2 : Pane1;
            targetPane.ChangeDirectory(folderPath);
            SetActivePane(targetPane);
        }

        private void ApplyPaneLayout() {
            if (PaneContainer == null || Pane1Host == null || Pane2Host == null || PaneSplitter == null) return;

            Pane1Host.Visibility = Visibility.Visible;

            if (!isDualPaneEnabled) {
                PaneRow0.Height = new GridLength(1, GridUnitType.Star);
                PaneSplitterRow.Height = new GridLength(0);
                PaneRow1.Height = new GridLength(0);
                PaneCol0.Width = new GridLength(1, GridUnitType.Star);
                PaneSplitterCol.Width = new GridLength(0);
                PaneCol1.Width = new GridLength(0);

                Grid.SetRow(Pane1Host, 0);
                Grid.SetColumn(Pane1Host, 0);
                Grid.SetRowSpan(Pane1Host, 3);
                Grid.SetColumnSpan(Pane1Host, 3);

                PaneSplitter.Visibility = Visibility.Collapsed;
                Pane2Host.Visibility = Visibility.Collapsed;

                if (activePane == Pane2) {
                    SetActivePane(Pane1);
                }
            } else if (paneStacked) {
                PaneRow0.Height = new GridLength(1, GridUnitType.Star);
                PaneSplitterRow.Height = new GridLength(5);
                PaneRow1.Height = new GridLength(1, GridUnitType.Star);
                PaneCol0.Width = new GridLength(1, GridUnitType.Star);
                PaneSplitterCol.Width = new GridLength(0);
                PaneCol1.Width = new GridLength(0);

                Grid.SetRow(Pane1Host, 0);
                Grid.SetColumn(Pane1Host, 0);
                Grid.SetRowSpan(Pane1Host, 1);
                Grid.SetColumnSpan(Pane1Host, 3);

                Grid.SetRow(PaneSplitter, 1);
                Grid.SetColumn(PaneSplitter, 0);
                Grid.SetRowSpan(PaneSplitter, 1);
                Grid.SetColumnSpan(PaneSplitter, 3);
                PaneSplitter.ResizeDirection = GridResizeDirection.Rows;
                PaneSplitter.Style = (Style)Resources["HorizontalGridSplitterStyle"];
                PaneSplitter.Visibility = Visibility.Visible;

                Grid.SetRow(Pane2Host, 2);
                Grid.SetColumn(Pane2Host, 0);
                Grid.SetRowSpan(Pane2Host, 1);
                Grid.SetColumnSpan(Pane2Host, 3);
                Pane2Host.Visibility = Visibility.Visible;
            } else {
                PaneRow0.Height = new GridLength(1, GridUnitType.Star);
                PaneSplitterRow.Height = new GridLength(0);
                PaneRow1.Height = new GridLength(0);
                PaneCol0.Width = new GridLength(1, GridUnitType.Star);
                PaneSplitterCol.Width = new GridLength(5);
                PaneCol1.Width = new GridLength(1, GridUnitType.Star);

                Grid.SetRow(Pane1Host, 0);
                Grid.SetColumn(Pane1Host, 0);
                Grid.SetRowSpan(Pane1Host, 3);
                Grid.SetColumnSpan(Pane1Host, 1);

                Grid.SetRow(PaneSplitter, 0);
                Grid.SetColumn(PaneSplitter, 1);
                Grid.SetRowSpan(PaneSplitter, 3);
                Grid.SetColumnSpan(PaneSplitter, 1);
                PaneSplitter.ResizeDirection = GridResizeDirection.Columns;
                PaneSplitter.Style = (Style)Resources["SubtleGridSplitterStyle"];
                PaneSplitter.Visibility = Visibility.Visible;

                Grid.SetRow(Pane2Host, 0);
                Grid.SetColumn(Pane2Host, 2);
                Grid.SetRowSpan(Pane2Host, 3);
                Grid.SetColumnSpan(Pane2Host, 1);
                Pane2Host.Visibility = Visibility.Visible;
            }

            UpdatePaneActiveVisuals();
            UpdatePaneLayoutButtonStates();
            PaneContainer.InvalidateMeasure();
            PaneContainer.UpdateLayout();
        }

        private void UpdatePaneLayoutButtonStates() {
            if (TogglePaneLayout != null) {
                TogglePaneLayout.IsEnabled = isDualPaneEnabled;
                TogglePaneLayout.Visibility = isDualPaneEnabled ? Visibility.Visible : Visibility.Collapsed;
                TogglePaneLayout.Background = Brushes.Transparent;
                TogglePaneLayout.Foreground = palette.PrimaryText;
                if (SplitOrientationPath != null) {
                    SplitOrientationPath.Data = Geometry.Parse(paneStacked
                        ? "M 2,3.5 C 2,2.7 2.7,2 3.5,2 H 13.5 C 14.3,2 15,2.7 15,3.5 V 12.5 C 15,13.3 14.3,14 13.5,14 H 3.5 C 2.7,14 2,13.3 2,12.5 Z M 8.5,2.2 V 13.8"
                        : "M 2,3.5 C 2,2.7 2.7,2 3.5,2 H 13.5 C 14.3,2 15,2.7 15,3.5 V 12.5 C 15,13.3 14.3,14 13.5,14 H 3.5 C 2.7,14 2,13.3 2,12.5 Z M 2.2,8 H 14.8");
                }
            }

            if (ToggleDualPane != null) {
                ToggleDualPane.Background = isDualPaneEnabled ? palette.ControlActiveBackground : Brushes.Transparent;
                ToggleDualPane.Foreground = isDualPaneEnabled ? palette.SidebarSelectedText : palette.PrimaryText;
            }

            if (DualPaneActionBar != null) {
                DualPaneActionBar.Visibility = isDualPaneEnabled ? Visibility.Visible : Visibility.Collapsed;
            }

            if (SyncNavLockBtn != null) {
                SyncNavLockBtn.Background = syncNavigationLocked ? palette.ControlActiveBackground : Brushes.Transparent;
                SyncNavLockBtn.Foreground = syncNavigationLocked ? palette.SidebarSelectedText : palette.SecondaryText;
            }
        }

        private void TogglePreviewButton_Click(object sender, RoutedEventArgs e) {
            TogglePreviewPanel();
        }

        private void TogglePreviewPanel() {
            isPreviewOpen = !isPreviewOpen;
            EnsurePreviewPanelCreated();
            ApplyPreviewVisibility();
            UpdateToolbarStates();
            if (isPreviewOpen && activePane != null) {
                UpdatePreviewForSelection(activePane.GetSelectedItems());
            }
        }

        private void ApplyPreviewVisibility() {
            if (InspectorHost == null || InspectorSplitter == null) {
                return;
            }

            if (isPreviewOpen) {
                InspectorSplitterColumn.Width = new GridLength(4);
                InspectorColumn.Width = new GridLength(296);
                InspectorColumn.MinWidth = 220;
                InspectorSplitter.Visibility = Visibility.Visible;
                InspectorHost.Visibility = Visibility.Visible;
            } else {
                InspectorSplitter.Visibility = Visibility.Collapsed;
                InspectorHost.Visibility = Visibility.Collapsed;
                InspectorColumn.MinWidth = 0;
                InspectorSplitterColumn.Width = new GridLength(0);
                InspectorColumn.Width = new GridLength(0);
            }
        }

        private void UpdatePreviewForSelection(IReadOnlyList<MyStruct> items) {
            if (!isPreviewOpen || previewPanel == null) {
                return;
            }
            previewPanel.InspectItems(items);
        }

        // Top Bar Drag & Double-Click Zoom
        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
            if (e.LeftButton != MouseButtonState.Pressed) {
                return;
            }

            if (IsInteractiveToolbarSource(e.OriginalSource as DependencyObject)) {
                return;
            }

            if (e.ClickCount == 2) {
                ToggleWindowZoom();
                return;
            }

            if (isZoom == 1) {
                // Dragging from maximized restores window under cursor smoothly.
                Point screenPos = PointToScreen(e.GetPosition(this));
                Matrix fromDevice = GetFromDeviceMatrix();
                Point dipPos = fromDevice.Transform(screenPos);
                double ratioX = ActualWidth > 0 ? e.GetPosition(this).X / ActualWidth : 0.5;
                ToggleWindowZoom();
                Left = dipPos.X - Width * ratioX;
                Top = Math.Max(0, dipPos.Y - 22);
            }

            try {
                DragMove();
            } catch (InvalidOperationException) {
                // DragMove can throw if mouse button was already released.
            }
        }

        private static bool IsInteractiveToolbarSource(DependencyObject source) {
            DependencyObject current = source;
            while (current != null) {
                if (current is ButtonBase || current is TextBox || current is ScrollBar) {
                    return true;
                }
                if (current is FrameworkElement fe && fe.Name == "TitlePill") {
                    return true;
                }
                current = VisualTreeHelper.GetParent(current);
            }
            return false;
        }

        private void TitlePill_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
            e.Handled = true;
            activePane?.BeginPathEdit();
        }

        private void TitlePill_MouseEnter(object sender, MouseEventArgs e) {
            TitlePill.Background = palette.ControlHoverBackground;
        }

        private void TitlePill_MouseLeave(object sender, MouseEventArgs e) {
            TitlePill.Background = Brushes.Transparent;
        }

        private void Window_Close(object sender, RoutedEventArgs e) {
            Close();
        }

        private void Window_Minim(object sender, RoutedEventArgs e) {
            WindowState = WindowState.Minimized;
        }

        private void Window_Zoom(object sender, RoutedEventArgs e) {
            ToggleWindowZoom();
        }

        private void ToggleWindowZoom() {
            if (isZoom == 0) {
                restoreWindowBounds = new Rect(Left, Top, Width, Height);
                Rect workArea = GetCurrentMonitorWorkArea();
                Left = workArea.Left;
                Top = workArea.Top;
                Width = workArea.Width;
                Height = workArea.Height;
                isZoom = 1;
            } else {
                if (restoreWindowBounds.HasValue) {
                    Rect b = restoreWindowBounds.Value;
                    Width = Math.Max(MinWidth, b.Width);
                    Height = Math.Max(MinHeight, b.Height);
                    Left = b.Left;
                    Top = b.Top;
                } else {
                    Rect workArea = GetCurrentMonitorWorkArea();
                    Width = 1280;
                    Height = 820;
                    Left = workArea.Left + (workArea.Width - Width) * 0.5;
                    Top = workArea.Top + (workArea.Height - Height) * 0.5;
                }
                isZoom = 0;
            }

            if (ResizeGrips != null) {
                ResizeGrips.Visibility = isZoom == 1 ? Visibility.Collapsed : Visibility.Visible;
            }

            ZoomButton = zoomIcons[isZoom];
            UpdateWindowClips();
        }

        private Rect GetCurrentMonitorWorkArea() {
            try {
                Matrix toDevice = GetToDeviceMatrix();
                Matrix fromDevice = GetFromDeviceMatrix();

                Point topLeftPx = toDevice.Transform(new Point(Left, Top));
                Point sizePx = toDevice.Transform(new Point(Width, Height));
                var rect = new System.Drawing.Rectangle(
                    (int)Math.Round(topLeftPx.X),
                    (int)Math.Round(topLeftPx.Y),
                    Math.Max(1, (int)Math.Round(sizePx.X)),
                    Math.Max(1, (int)Math.Round(sizePx.Y)));

                var screen = System.Windows.Forms.Screen.FromRectangle(rect);
                var wa = screen.WorkingArea;
                Point waTopLeft = fromDevice.Transform(new Point(wa.Left, wa.Top));
                Point waBottomRight = fromDevice.Transform(new Point(wa.Right, wa.Bottom));
                return new Rect(waTopLeft, waBottomRight);
            } catch {
                return SystemParameters.WorkArea;
            }
        }

        private Matrix GetToDeviceMatrix() {
            PresentationSource source = PresentationSource.FromVisual(this);
            return source?.CompositionTarget != null
                ? source.CompositionTarget.TransformToDevice
                : Matrix.Identity;
        }

        private Matrix GetFromDeviceMatrix() {
            PresentationSource source = PresentationSource.FromVisual(this);
            return source?.CompositionTarget != null
                ? source.CompositionTarget.TransformFromDevice
                : Matrix.Identity;
        }

        // Custom Window Edge/Corner Resize Grips
        private void ResizeRight_DragDelta(object sender, DragDeltaEventArgs e) {
            Width = Math.Max(MinWidth, Width + e.HorizontalChange);
        }

        private void ResizeBottom_DragDelta(object sender, DragDeltaEventArgs e) {
            Height = Math.Max(MinHeight, Height + e.VerticalChange);
        }

        private void ResizeLeft_DragDelta(object sender, DragDeltaEventArgs e) {
            double proposedWidth = Width - e.HorizontalChange;
            if (proposedWidth >= MinWidth) {
                Left += e.HorizontalChange;
                Width = proposedWidth;
            }
        }

        private void ResizeTop_DragDelta(object sender, DragDeltaEventArgs e) {
            double proposedHeight = Height - e.VerticalChange;
            if (proposedHeight >= MinHeight) {
                Top += e.VerticalChange;
                Height = proposedHeight;
            }
        }

        private void ResizeTopLeft_DragDelta(object sender, DragDeltaEventArgs e) {
            ResizeLeft_DragDelta(sender, e);
            ResizeTop_DragDelta(sender, e);
        }

        private void ResizeTopRight_DragDelta(object sender, DragDeltaEventArgs e) {
            ResizeRight_DragDelta(sender, e);
            ResizeTop_DragDelta(sender, e);
        }

        private void ResizeBottomLeft_DragDelta(object sender, DragDeltaEventArgs e) {
            ResizeLeft_DragDelta(sender, e);
            ResizeBottom_DragDelta(sender, e);
        }

        private void ResizeBottomRight_DragDelta(object sender, DragDeltaEventArgs e) {
            ResizeRight_DragDelta(sender, e);
            ResizeBottom_DragDelta(sender, e);
        }

        // Toolbar Actions
        private void Window_Back(object sender, RoutedEventArgs e) {
            activePane?.NavigateBack();
        }

        private void Window_Retu(object sender, RoutedEventArgs e) {
            activePane?.NavigateForward();
        }

        private void PathBack_MouseRightButtonUp(object sender, MouseButtonEventArgs e) {
            e.Handled = true;
            ShowHistoryDropdown(PathBack, isBack: true);
        }

        private void PathMove_MouseRightButtonUp(object sender, MouseButtonEventArgs e) {
            e.Handled = true;
            ShowHistoryDropdown(PathMove, isBack: false);
        }

        private void ShowHistoryDropdown(UIElement anchor, bool isBack) {
            if (activePane == null) return;
            IReadOnlyList<string> entries = isBack
                ? activePane.GetBackHistoryEntries(15)
                : activePane.GetForwardHistoryEntries(15);
            if (entries.Count == 0) return;

            var menu = new ContextMenu {
                PlacementTarget = anchor,
                Placement = PlacementMode.Bottom
            };

            for (int i = 0; i < entries.Count; i++) {
                int steps = i + 1;
                string entryPath = entries[i];
                string trimmed = entryPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string label = Path.GetFileName(trimmed);
                if (string.IsNullOrWhiteSpace(label)) label = entryPath;

                var item = new MenuItem {
                    Header = label,
                    ToolTip = entryPath
                };
                item.Click += (_, __) => {
                    if (isBack) activePane.JumpBackSteps(steps);
                    else activePane.JumpForwardSteps(steps);
                };
                menu.Items.Add(item);
            }

            menu.IsOpen = true;
        }

        private void QuickJumpButton_Click(object sender, RoutedEventArgs e) {
            OpenQuickJumpDialog();
        }

        private void OpenQuickJumpDialog() {
            var entries = BuildQuickJumpItems();
            var dialog = new QuickJumpDialog(this, palette, entries);
            if (dialog.ShowDialog() == true && dialog.SelectedEntry != null) {
                QuickJumpEntry chosen = dialog.SelectedEntry;
                if (chosen.Action != null) {
                    chosen.Action();
                } else if (chosen.RevealFile && !string.IsNullOrWhiteSpace(chosen.TargetPath) && File.Exists(chosen.TargetPath)) {
                    activePane?.NavigateToAndSelectFile(chosen.TargetPath);
                } else if (!string.IsNullOrWhiteSpace(chosen.TargetPath) && Directory.Exists(chosen.TargetPath)) {
                    activePane?.ChangeDirectory(chosen.TargetPath);
                }
            }
        }

        private List<QuickJumpEntry> BuildQuickJumpItems() {
            var list = new List<QuickJumpEntry>();
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Open tabs first for instant switching
            AddOpenTabsToQuickJump(Pane1, list);
            if (isDualPaneEnabled && Pane2 != null) {
                AddOpenTabsToQuickJump(Pane2, list);
            }

            foreach (string recent in recentFolders) {
                if (!Directory.Exists(recent)) continue;
                if (!seenPaths.Add(recent.TrimEnd('\\'))) continue;
                string name = Path.GetFileName(recent.TrimEnd('\\'));
                list.Add(new QuickJumpEntry {
                    Category = LocalizationStrings.QuickJumpCategoryRecent,
                    Title = string.IsNullOrWhiteSpace(name) ? recent : name,
                    Subtitle = recent,
                    TargetPath = recent
                });
            }

            foreach (string pinned in pinnedFolders) {
                if (!Directory.Exists(pinned)) continue;
                if (!seenPaths.Add(pinned.TrimEnd('\\'))) continue;
                string name = Path.GetFileName(pinned.TrimEnd('\\'));
                list.Add(new QuickJumpEntry {
                    Category = LocalizationStrings.PinnedSectionTitle,
                    Title = string.IsNullOrWhiteSpace(name) ? pinned : name,
                    Subtitle = pinned,
                    TargetPath = pinned
                });
            }

            foreach (SidebarEntry fav in BuildFavoriteEntries()) {
                if (!seenPaths.Add((fav.Path ?? string.Empty).TrimEnd('\\'))) continue;
                list.Add(new QuickJumpEntry {
                    Category = LocalizationStrings.QuickJumpCategoryFavorite,
                    Title = fav.Label,
                    Subtitle = fav.Path,
                    TargetPath = fav.Path
                });
            }

            foreach (SidebarEntry drv in BuildDriveEntries()) {
                if (!seenPaths.Add((drv.Path ?? string.Empty).TrimEnd('\\'))) continue;
                list.Add(new QuickJumpEntry {
                    Category = LocalizationStrings.QuickJumpCategoryDrive,
                    Title = drv.Label,
                    Subtitle = drv.Tooltip,
                    TargetPath = drv.Path
                });
            }

            foreach (WorkspaceSession ws in savedWorkspaces) {
                WorkspaceSession capturedWs = ws;
                list.Add(new QuickJumpEntry {
                    Category = LocalizationStrings.QuickJumpCategoryWorkspace,
                    Title = ws.Name,
                    Subtitle = $"{ws.Pane1Tabs?.Count ?? 0} tabs" + (ws.IsDualPane ? " · Dual" : string.Empty),
                    Action = () => LoadWorkspaceSession(capturedWs)
                });
            }

            string cmdCat = LocalizationStrings.QuickJumpCategoryCommand;
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = LocalizationStrings.CompareTitle,
                Subtitle = "Ctrl+Alt+C",
                Action = OpenFolderCompareDialog
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = LocalizationStrings.DuplicateTitle,
                Subtitle = "Ctrl+Shift+D",
                Action = () => OpenDuplicateFinderDialog()
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = LocalizationStrings.AnalyzerTitle,
                Subtitle = "Ctrl+Shift+A",
                Action = () => OpenDiskSpaceAnalyzerDialog()
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = LocalizationStrings.TooltipSwapPanes,
                Subtitle = "Ctrl+Shift+S",
                Action = SwapDualPanes
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = LocalizationStrings.TooltipMatchOtherPane,
                Subtitle = "Ctrl+=",
                Action = MatchOtherPaneToActive
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = $"{LocalizationStrings.MenuGroupBy}: {LocalizationStrings.GroupByKind}",
                Subtitle = LocalizationStrings.MenuGroupBy,
                Action = () => activePane?.SetGroupMode(FileGroupMode.Kind)
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = $"{LocalizationStrings.MenuGroupBy}: {LocalizationStrings.GroupByDate}",
                Subtitle = LocalizationStrings.MenuGroupBy,
                Action = () => activePane?.SetGroupMode(FileGroupMode.ModifiedDate)
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = $"{LocalizationStrings.MenuGroupBy}: {LocalizationStrings.GroupNone}",
                Subtitle = LocalizationStrings.MenuGroupBy,
                Action = () => activePane?.SetGroupMode(FileGroupMode.None)
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = LocalizationStrings.MenuSaveWorkspace,
                Subtitle = LocalizationStrings.QuickJumpCategoryWorkspace,
                Action = SaveCurrentWorkspacePrompt
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = LocalizationStrings.TooltipDualPane,
                Subtitle = "Ctrl+\\",
                Action = () => ToggleDualPane_Click(this, new RoutedEventArgs())
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = LocalizationStrings.MenuFlatView,
                Subtitle = "Ctrl+Shift+F",
                Action = () => { activePane?.ToggleFlatView(); UpdateToolbarStates(); }
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = LocalizationStrings.MenuViewColumns,
                Subtitle = "Ctrl+3",
                Action = () => { activePane?.ShowColumnView(); UpdateToolbarStates(); }
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = LocalizationStrings.TooltipListView,
                Subtitle = "Ctrl+1",
                Action = () => { activePane?.ShowListView(); UpdateToolbarStates(); }
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = LocalizationStrings.TooltipGridView,
                Subtitle = "Ctrl+2",
                Action = () => { activePane?.ShowGridView(); UpdateToolbarStates(); }
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = LocalizationStrings.MenuCalculateFolderSizes,
                Subtitle = LocalizationStrings.FolderType,
                Action = () => activePane?.CalculateFolderSizesAsync()
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = LocalizationStrings.MenuBatchRename,
                Subtitle = "Ctrl+M",
                Action = () => activePane?.BatchRenameSelected()
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = LocalizationStrings.TooltipHiddenFiles,
                Subtitle = "Ctrl+Shift+.",
                Action = ToggleHiddenFiles
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = LocalizationStrings.TooltipNewFolder,
                Subtitle = "Ctrl+Shift+N",
                Action = () => activePane?.CreateNewFolder()
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = LocalizationStrings.ThemeLightTooltip,
                Subtitle = LocalizationStrings.ThemeAutoLabel,
                Action = () => {
                    if (currentTheme == ThemeMode.Dark) ModeLight_Click(this, new RoutedEventArgs());
                    else ModeDark_Click(this, new RoutedEventArgs());
                }
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = LocalizationStrings.TooltipUndo,
                Subtitle = "Ctrl+Z",
                Action = () => _ = PerformUndoAsync()
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = LocalizationStrings.TabMenuReopenClosed,
                Subtitle = "Ctrl+Shift+T",
                IsCommand = true,
                Action = () => activePane?.ReopenLastClosedTab()
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = LocalizationStrings.MenuToggleSidebar,
                Subtitle = "F9",
                IsCommand = true,
                Action = ToggleSidebarVisibility
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = LocalizationStrings.MenuPasteClipboardText,
                Subtitle = "Ctrl+Shift+V",
                IsCommand = true,
                Action = () => activePane?.PasteClipboardTextAsFile()
            });
            list.Add(new QuickJumpEntry {
                Category = cmdCat,
                Title = LocalizationStrings.PreferencesTitle,
                Subtitle = "Ctrl+,",
                IsCommand = true,
                Action = OpenPreferencesDialog
            });

            foreach (QuickJumpEntry item in list) {
                if (item.Category == cmdCat) {
                    item.IsCommand = true;
                }
            }

            return list;
        }

        private void AddOpenTabsToQuickJump(WorkspacePane pane, List<QuickJumpEntry> list) {
            if (pane == null) return;
            List<string> tabPaths = pane.GetTabPaths(out _);
            for (int i = 0; i < tabPaths.Count; i++) {
                int capturedIdx = i + 1;
                string tabPath = tabPaths[i];
                string name = Path.GetFileName(tabPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (string.IsNullOrWhiteSpace(name)) name = tabPath;
                list.Add(new QuickJumpEntry {
                    Category = LocalizationStrings.QuickJumpCategoryTab,
                    Title = name,
                    Subtitle = tabPath,
                    TargetPath = tabPath,
                    Action = () => {
                        SetActivePane(pane);
                        pane.SwitchToTabIndex(capturedIdx);
                    }
                });
            }
        }

        private void PreferencesButton_Click(object sender, RoutedEventArgs e) {
            OpenPreferencesDialog();
        }

        private void OpenPreferencesDialog() {
            ThemePreference currentPref = useSystemTheme
                ? ThemePreference.Auto
                : (currentTheme == ThemeMode.Dark ? ThemePreference.Dark : ThemePreference.Light);

            var dialog = new PreferencesDialog(
                this,
                palette,
                showHiddenFiles,
                autoCalculateFolderSizeInPreview,
                isDualPaneEnabled,
                currentPref,
                folderStyle);

            dialog.SettingsChanged += (_, args) => {
                if (showHiddenFiles != args.ShowHiddenFiles) {
                    showHiddenFiles = args.ShowHiddenFiles;
                    Pane1.ShowHiddenFiles = showHiddenFiles;
                    Pane2.ShowHiddenFiles = showHiddenFiles;
                }
                autoCalculateFolderSizeInPreview = args.AutoCalculateFolderSize;
                if (previewPanel != null) {
                    previewPanel.AutoCalculateFolderSize = autoCalculateFolderSizeInPreview;
                }
                if (isDualPaneEnabled != args.IsDualPaneEnabled) {
                    isDualPaneEnabled = args.IsDualPaneEnabled;
                    ApplyPaneLayout();
                }
                if (folderStyle != args.FolderStyle) {
                    folderStyle = args.FolderStyle;
                    FolderIconFactory.DefaultStyle = folderStyle;
                    Pane1?.RefreshFolderIcons();
                    Pane2?.RefreshFolderIcons();
                    RebuildDropBasketUI();
                }
                ApplyThemePreference(args.ThemePreference);
                UpdateModeButtonsAppearance();
                UpdateToolbarStates();
            };

            dialog.CacheCleared += (_, freedText) => {
                ShowToast(LocalizationStrings.ToastCacheCleared(freedText), isError: false);
            };

            dialog.ShowDialog();
        }

        private void Window_Up(object sender, RoutedEventArgs e) {
            activePane?.NavigateUp();
        }

        private void ViewListView_Click(object sender, RoutedEventArgs e) {
            activePane?.ShowListView();
            UpdateToolbarStates();
        }

        private void ViewGridView_Click(object sender, RoutedEventArgs e) {
            activePane?.ShowGridView();
            UpdateToolbarStates();
        }

        private void ViewColumnView_Click(object sender, RoutedEventArgs e) {
            activePane?.ShowColumnView();
            UpdateToolbarStates();
        }

        private void ToggleFlatViewButton_Click(object sender, RoutedEventArgs e) {
            activePane?.ToggleFlatView();
            UpdateToolbarStates();
        }

        private void QuickFilterButton_Click(object sender, RoutedEventArgs e) {
            activePane?.OpenQuickFilter();
        }

        private void NewFolderButton_Click(object sender, RoutedEventArgs e) {
            activePane?.CreateNewFolder();
        }

        private void ToggleHiddenButton_Click(object sender, RoutedEventArgs e) {
            ToggleHiddenFiles();
        }

        private void ToggleHiddenFiles() {
            showHiddenFiles = !showHiddenFiles;
            Pane1.ShowHiddenFiles = showHiddenFiles;
            Pane2.ShowHiddenFiles = showHiddenFiles;
            UpdateToolbarStates();
            ShowToast(LocalizationStrings.ToastHiddenToggled(showHiddenFiles), isError: false);
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e) {
            activePane?.RefreshDirectory();
            BuildSideBar();
        }

        // Search Box Logic
        private void SyncSearchBoxWithActivePane() {
            if (SearchBox == null || activePane == null) return;

            suppressSearchTextChanged = true;
            try {
                string query = activePane.IsSearchMode ? activePane.SearchQuery : string.Empty;
                if (!string.Equals(SearchBox.Text, query, StringComparison.Ordinal)) {
                    SearchBox.Text = query;
                }
                UpdateSearchChrome();
            } finally {
                suppressSearchTextChanged = false;
            }
        }

        private void UpdateSearchChrome() {
            bool hasText = !string.IsNullOrEmpty(SearchBox.Text);
            SearchPlaceholder.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
            ClearSearchButton.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateSearchScopeAppearance() {
            if (SearchScopeButton == null || palette == null) return;

            if (searchGlobalScope) {
                SearchScopeButton.Content = LocalizationStrings.SearchScopeGlobalShort;
                SearchScopeButton.ToolTip = LocalizationStrings.TooltipSearchScopeGlobal;
                SearchScopeButton.Background = palette.ControlActiveBackground;
                SearchScopeButton.Foreground = palette.SidebarSelectedText;
            } else {
                SearchScopeButton.Content = LocalizationStrings.SearchScopeFolderShort;
                SearchScopeButton.ToolTip = LocalizationStrings.TooltipSearchScopeFolder;
                SearchScopeButton.Background = palette.SubtleSurface;
                SearchScopeButton.Foreground = palette.SecondaryText;
            }
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) {
            UpdateSearchChrome();
            if (suppressSearchTextChanged) return;

            searchDebounceTimer.Stop();
            if (string.IsNullOrWhiteSpace(SearchBox.Text)) {
                activePane?.ExitSearch();
                return;
            }

            searchDebounceTimer.Start();
        }

        private void SearchDebounceTimer_Tick(object sender, EventArgs e) {
            searchDebounceTimer.Stop();
            ExecuteSearchFromBox();
        }

        private void ExecuteSearchFromBox() {
            string query = (SearchBox.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(query)) {
                activePane?.ExitSearch();
            } else {
                activePane?.Search(query, searchGlobalScope);
            }
        }

        private void SearchBox_KeyDown(object sender, KeyEventArgs e) {
            if (e.Key == Key.Enter) {
                e.Handled = true;
                searchDebounceTimer.Stop();
                ExecuteSearchFromBox();
            } else if (e.Key == Key.Down) {
                e.Handled = true;
                activePane?.SelectFirstVisibleItem();
            } else if (e.Key == Key.Escape) {
                e.Handled = true;
                searchDebounceTimer.Stop();
                SearchBox.Clear();
                activePane?.ExitSearch();
                activePane?.FocusFileList();
            }
        }

        private void SearchBox_GotFocus(object sender, RoutedEventArgs e) {
            SearchContainer.BorderBrush = palette.InputFocusBorder;
            SearchBox.SelectAll();
        }

        private void SearchBox_LostFocus(object sender, RoutedEventArgs e) {
            SearchContainer.BorderBrush = palette.InputBorder;
        }

        private void ClearSearchButton_Click(object sender, RoutedEventArgs e) {
            searchDebounceTimer.Stop();
            SearchBox.Clear();
            activePane?.ExitSearch();
            activePane?.FocusFileList();
        }

        private void SearchScopeButton_Click(object sender, RoutedEventArgs e) {
            searchGlobalScope = !searchGlobalScope;
            UpdateSearchScopeAppearance();
            if (!string.IsNullOrWhiteSpace(SearchBox.Text)) {
                searchDebounceTimer.Stop();
                ExecuteSearchFromBox();
            }
        }

        // Global Keyboard Shortcuts
        private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e) {
            bool isTypingInTextBox = Keyboard.FocusedElement is TextBox;
            ModifierKeys mods = Keyboard.Modifiers;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;

            if (mods == (ModifierKeys.Control | ModifierKeys.Alt) && key == Key.C) {
                e.Handled = true;
                OpenFolderCompareDialog();
                return;
            }

            if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.D) {
                e.Handled = true;
                OpenDuplicateFinderDialog();
                return;
            }

            if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.A) {
                e.Handled = true;
                OpenDiskSpaceAnalyzerDialog();
                return;
            }

            if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.S) {
                e.Handled = true;
                SwapDualPanes();
                return;
            }

            if (mods == ModifierKeys.Control && key == Key.OemPlus) {
                e.Handled = true;
                MatchOtherPaneToActive();
                return;
            }

            if (mods == ModifierKeys.Control && (key == Key.P || key == Key.K)) {
                e.Handled = true;
                OpenQuickJumpDialog();
                return;
            }

            if (mods == ModifierKeys.Control && key == Key.OemComma) {
                e.Handled = true;
                OpenPreferencesDialog();
                return;
            }

            if (mods == ModifierKeys.Control && key == Key.F) {
                e.Handled = true;
                SearchBox.Focus();
                SearchBox.SelectAll();
                return;
            }

            if ((mods == ModifierKeys.Control && key == Key.L) || (mods == ModifierKeys.Alt && key == Key.D)) {
                e.Handled = true;
                activePane?.BeginPathEdit();
                return;
            }

            if (key == Key.F5 || (mods == ModifierKeys.Control && key == Key.R)) {
                e.Handled = true;
                activePane?.RefreshDirectory();
                return;
            }

            if (mods == ModifierKeys.Alt && key == Key.Left) {
                e.Handled = true;
                activePane?.NavigateBack();
                return;
            }

            if (mods == ModifierKeys.Alt && key == Key.Right) {
                e.Handled = true;
                activePane?.NavigateForward();
                return;
            }

            if (mods == ModifierKeys.Alt && key == Key.Up) {
                e.Handled = true;
                activePane?.NavigateUp();
                return;
            }

            if (mods == ModifierKeys.Control && key == Key.D1) {
                e.Handled = true;
                activePane?.ShowListView();
                UpdateToolbarStates();
                return;
            }

            if (mods == ModifierKeys.Control && key == Key.D2) {
                e.Handled = true;
                activePane?.ShowGridView();
                UpdateToolbarStates();
                return;
            }

            if (mods == ModifierKeys.Control && key == Key.D3) {
                e.Handled = true;
                activePane?.ShowColumnView();
                UpdateToolbarStates();
                return;
            }

            if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.F) {
                e.Handled = true;
                activePane?.ToggleFlatView();
                UpdateToolbarStates();
                return;
            }

            if (mods == ModifierKeys.Control && key == Key.Oem5) { // Ctrl+\
                e.Handled = true;
                ToggleDualPane_Click(this, new RoutedEventArgs());
                return;
            }

            if ((mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.OemPeriod)
                || (mods == ModifierKeys.Control && key == Key.H)) {
                e.Handled = true;
                ToggleHiddenFiles();
                return;
            }

            if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.N) {
                e.Handled = true;
                activePane?.CreateNewFolder();
                return;
            }

            if (key == Key.F9 || (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.E)) {
                e.Handled = true;
                ToggleSidebarVisibility();
                return;
            }

            if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.T) {
                e.Handled = true;
                activePane?.ReopenLastClosedTab();
                return;
            }

            if (mods == ModifierKeys.Alt && key >= Key.D1 && key <= Key.D9) {
                e.Handled = true;
                activePane?.SwitchToTabIndex((key - Key.D1) + 1);
                return;
            }

            if (!isTypingInTextBox) {
                if (mods == ModifierKeys.Control && key == Key.Z) {
                    e.Handled = true;
                    _ = PerformUndoAsync();
                    return;
                }

                if ((mods == ModifierKeys.Control && key == Key.Y)
                    || (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.Z)) {
                    e.Handled = true;
                    _ = PerformRedoAsync();
                    return;
                }

                if (key == Key.Space && mods == ModifierKeys.None) {
                    e.Handled = true;
                    TogglePreviewPanel();
                    return;
                }

                if (key == Key.Tab && mods == ModifierKeys.None && isDualPaneEnabled) {
                    e.Handled = true;
                    WorkspacePane other = activePane == Pane1 ? Pane2 : Pane1;
                    SetActivePane(other);
                    other.FocusFileList();
                    return;
                }

                if (key == Key.Escape && mods == ModifierKeys.None) {
                    if (isPreviewOpen) {
                        e.Handled = true;
                        TogglePreviewPanel();
                        return;
                    }
                    if (activePane != null && activePane.IsSearchMode) {
                        e.Handled = true;
                        SearchBox.Clear();
                        activePane.ExitSearch();
                        return;
                    }
                }
            }
        }

        // Toast Feedback
        public void ShowToast(string message, bool isError) {
            if (string.IsNullOrWhiteSpace(message) || ToastBorder == null || ToastText == null) {
                return;
            }

            ToastText.Text = message;
            ToastBorder.BorderBrush = isError ? palette.DangerText : palette.ToastBorder;
            ToastBorder.Visibility = Visibility.Visible;
            toastTimer.Stop();
            toastTimer.Start();
        }

        private void ToastTimer_Tick(object sender, EventArgs e) {
            toastTimer.Stop();
            if (ToastBorder != null) {
                ToastBorder.Visibility = Visibility.Collapsed;
            }
        }

        // Theme Mode Buttons
        private void SystemEvents_UserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) {
            if (!useSystemTheme) return;
            if (e.Category == UserPreferenceCategory.General || e.Category == UserPreferenceCategory.Color || e.Category == UserPreferenceCategory.VisualStyle) {
                if (!Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished) {
                    Dispatcher.BeginInvoke(new Action(ApplySystemTheme));
                }
            }
        }

        private void MainWindow_Closed(object sender, EventArgs e) {
            SystemEvents.UserPreferenceChanged -= SystemEvents_UserPreferenceChanged;
            FileMetadataStore.Default.TagsChanged -= FileMetadataStore_TagsChanged;
            FileOperationUndoManager.Default.HistoryChanged -= FileOperationUndoManager_HistoryChanged;
            try { activeTransferCts?.Cancel(); } catch { }
            searchDebounceTimer.Stop();
            toastTimer.Stop();
            SaveCurrentSettings();
        }

        private void SaveCurrentSettings() {
            settings.Theme = useSystemTheme
                ? ThemePreference.Auto
                : (currentTheme == ThemeMode.Dark ? ThemePreference.Dark : ThemePreference.Light);
            settings.IsDualPaneEnabled = isDualPaneEnabled;
            settings.IsPaneStacked = paneStacked;
            settings.ShowHiddenFiles = showHiddenFiles;
            settings.IsPreviewOpen = isPreviewOpen;
            settings.ViewMode = activePane?.ViewMode ?? PaneViewMode.List;
            settings.GridTileWidth = activePane?.GridTileWidth ?? 122;
            settings.SidebarWidth = (isSidebarVisible && SidebarColumn.Width.IsAbsolute && SidebarColumn.Width.Value >= 168)
                ? SidebarColumn.Width.Value
                : savedSidebarWidth;
            settings.IsSidebarVisible = isSidebarVisible;
            settings.SortProperty = activePane?.CurrentSortProperty ?? "X0";
            settings.SortDescending = (activePane?.CurrentSortDirection ?? ListSortDirection.Ascending) == ListSortDirection.Descending;
            settings.GroupMode = activePane?.CurrentGroupMode ?? FileGroupMode.None;
            settings.IsZoomed = isZoom == 1;
            settings.AutoCalculateFolderSizeInPreview = autoCalculateFolderSizeInPreview;

            if (isZoom == 1 && restoreWindowBounds.HasValue) {
                settings.WindowWidth = restoreWindowBounds.Value.Width;
                settings.WindowHeight = restoreWindowBounds.Value.Height;
                settings.WindowLeft = restoreWindowBounds.Value.Left;
                settings.WindowTop = restoreWindowBounds.Value.Top;
            } else {
                settings.WindowWidth = ActualWidth > 0 ? ActualWidth : Width;
                settings.WindowHeight = ActualHeight > 0 ? ActualHeight : Height;
                settings.WindowLeft = Left;
                settings.WindowTop = Top;
            }

            settings.Pane1Path = Pane1?.CurrentPath ?? string.Empty;
            settings.Pane2Path = Pane2?.CurrentPath ?? string.Empty;
            if (Pane1 != null) {
                settings.Pane1Tabs = Pane1.GetTabPaths(out int idx1);
                settings.Pane1ActiveTabIndex = idx1;
            }
            if (Pane2 != null) {
                settings.Pane2Tabs = Pane2.GetTabPaths(out int idx2);
                settings.Pane2ActiveTabIndex = idx2;
            }
            settings.PinnedFolders = pinnedFolders.ToList();
            settings.RecentFolders = recentFolders.ToList();
            settings.FolderStyle = folderStyle;
            settings.SavedWorkspaces = savedWorkspaces.ToList();
            settings.Save();
        }

        private void UpdateModeButtonsAppearance() {
            if (ModeAutoButton == null || ModeLightButton == null || ModeDarkButton == null || palette == null) return;

            Brush activeBg = palette.SegmentActiveBackground;
            Brush inactiveBg = Brushes.Transparent;
            Brush activeFg = palette.AccentBrush;
            Brush inactiveFg = palette.SecondaryText;

            bool isLight = currentTheme == ThemeMode.Light;
            bool isDark = currentTheme == ThemeMode.Dark;

            ModeAutoButton.Background = useSystemTheme ? activeBg : inactiveBg;
            ModeLightButton.Background = (!useSystemTheme && isLight) ? activeBg : inactiveBg;
            ModeDarkButton.Background = (!useSystemTheme && isDark) ? activeBg : inactiveBg;

            ModeAutoButton.Foreground = useSystemTheme ? activeFg : inactiveFg;
            ModeLightButton.Foreground = (!useSystemTheme && isLight) ? activeFg : inactiveFg;
            ModeDarkButton.Foreground = (!useSystemTheme && isDark) ? activeFg : inactiveFg;
        }

        private void ModeAuto_Click(object sender, RoutedEventArgs e) {
            useSystemTheme = true;
            ApplySystemTheme();
            UpdateModeButtonsAppearance();
        }

        private void ModeLight_Click(object sender, RoutedEventArgs e) {
            useSystemTheme = false;
            ApplyTheme(ThemeMode.Light);
            UpdateModeButtonsAppearance();
        }

        private void ModeDark_Click(object sender, RoutedEventArgs e) {
            useSystemTheme = false;
            ApplyTheme(ThemeMode.Dark);
            UpdateModeButtonsAppearance();
        }

        public string Window_Corner(double height, double width, double radius, double bias) {
            return SquircleGeometry.BuildPathData(height, width, radius, bias);
        }

        private void OnPropertyChanged(string propertyName) {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
