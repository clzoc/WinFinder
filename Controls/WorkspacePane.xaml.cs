using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinFinder;
using WinFinder.Backend;
using WinFinder.Utilities;

namespace WinFinder.Controls {
    public sealed class ToastEventArgs : EventArgs {
        public ToastEventArgs(string message, bool isError) {
            Message = message ?? string.Empty;
            IsError = isError;
        }

        public string Message { get; }
        public bool IsError { get; }
    }

    public sealed class TransferToPaneEventArgs : EventArgs {
        public TransferToPaneEventArgs(IReadOnlyList<string> sourcePaths, bool move) {
            SourcePaths = sourcePaths ?? Array.Empty<string>();
            Move = move;
        }

        public IReadOnlyList<string> SourcePaths { get; }
        public bool Move { get; }
    }

    public sealed class TransferRequestEventArgs : EventArgs {
        public TransferRequestEventArgs(IReadOnlyList<string> sourcePaths, string destinationDirectory, bool move, bool isDuplicate = false, bool fromCutClipboard = false) {
            SourcePaths = sourcePaths ?? Array.Empty<string>();
            DestinationDirectory = destinationDirectory ?? string.Empty;
            Move = move;
            IsDuplicate = isDuplicate;
            FromCutClipboard = fromCutClipboard;
        }

        public IReadOnlyList<string> SourcePaths { get; }
        public string DestinationDirectory { get; }
        public bool Move { get; }
        public bool IsDuplicate { get; }
        public bool FromCutClipboard { get; }
    }

    public sealed class PaneNavigationStepEventArgs : EventArgs {
        public string OldPath { get; set; }
        public string NewPath { get; set; }
        public string EnteredChildName { get; set; }
        public bool MovedUp { get; set; }
    }

    public partial class WorkspacePane : UserControl, INotifyPropertyChanged {
        public event PropertyChangedEventHandler PropertyChanged;
        public event EventHandler PaneActivated;
        public event EventHandler<IReadOnlyList<MyStruct>> SelectionSnapshotChanged;
        public event EventHandler<ToastEventArgs> StatusToastRequested;
        public event EventHandler<string> OpenInOtherPaneRequested;
        public event EventHandler<string> PinFolderRequested;
        public event EventHandler<TransferToPaneEventArgs> TransferToOtherPaneRequested;
        public event EventHandler<TransferRequestEventArgs> FileTransferRequested;
        public event EventHandler<IReadOnlyList<string>> AddToBasketRequested;
        public event EventHandler CompareFoldersRequested;
        public event EventHandler<string> FindDuplicatesRequested;
        public event EventHandler SaveWorkspaceRequested;
        public event EventHandler<string> DirectoryVisited;
        public event EventHandler<PaneNavigationStepEventArgs> RelativeNavigationOccurred;
        public event EventHandler<string> AnalyzeDiskSpaceRequested;
        public event EventHandler<IReadOnlyList<string>> ConvertImagesRequested;
        public event EventHandler QuickLookRequested;
        public event EventHandler SearchStateChanged;

        public ObservableCollection<MyStruct> ListInfo = new ObservableCollection<MyStruct>();

        private ThemePalette palette = ThemePalettes.CreateLight();
        private NavigationHistory history = new NavigationHistory();

        private readonly DispatcherTimer timer = new DispatcherTimer {
            Interval = TimeSpan.FromMilliseconds(45)
        };

        private readonly DispatcherTimer directoryRefreshTimer = new DispatcherTimer {
            Interval = TimeSpan.FromMilliseconds(400)
        };

        private readonly DispatcherTimer directoryCompensationRefreshTimer = new DispatcherTimer {
            Interval = TimeSpan.FromSeconds(2)
        };

        private FileSystemWatcher directoryWatcher;
        private string watchedDirectory = string.Empty;

        private const double squircle_radius = 15;
        private const double fileHeight = 33;
        private Grid isSublistExist = null;

        private sealed class DirectoryViewState {
            public double VerticalOffset { get; set; }
            public string SelectedPath { get; set; }
        }

        private readonly Dictionary<string, DirectoryViewState> directoryViewMemory =
            new Dictionary<string, DirectoryViewState>(StringComparer.OrdinalIgnoreCase);

        private string cachedDriveRoot = string.Empty;
        private string cachedDriveUsageText = string.Empty;
        private string initialPath = string.Empty;
        private string initialSelectPath = string.Empty;
        private bool isPathEditing;
        private int selectionBatchDepth;
        private string pendingRevealPath;
        private bool pendingRevealStartRename;
        private List<string> pendingRevealPaths;
        private string pathAutocompleteSeed;
        private IReadOnlyList<string> pathAutocompleteMatches;
        private int pathAutocompleteIndex;

        public string InitialPath {
            get => initialPath;
            set => initialPath = value ?? string.Empty;
        }

        public string InitialSelectPath {
            get => initialSelectPath;
            set => initialSelectPath = value ?? string.Empty;
        }

        private double gridTileWidth = 116;
        public double GridTileWidth {
            get => gridTileWidth;
            set {
                double clamped = Math.Max(88, Math.Min(180, Math.Round(value)));
                if (Math.Abs(gridTileWidth - clamped) > 0.1) {
                    gridTileWidth = clamped;
                    OnPropertyChanged(nameof(GridTileWidth));
                    OnPropertyChanged(nameof(GridTileHeight));
                    UpdateGridZoomLabel();
                    if (IsLoaded && ViewMode == PaneViewMode.Grid) {
                        ScheduleVisibleThumbnailLoad(ListInfo.Count, preserveScrollOffset: true);
                    }
                }
            }
        }

        public double GridTileHeight => Math.Round(gridTileWidth * 1.24);

        private bool showHiddenFiles;
        public bool ShowHiddenFiles {
            get => showHiddenFiles;
            set {
                if (showHiddenFiles != value) {
                    showHiddenFiles = value;
                    OnPropertyChanged(nameof(ShowHiddenFiles));
                    if (IsLoaded) {
                        if (IsSearchMode && !string.IsNullOrWhiteSpace(SearchQuery)) {
                            Search(SearchQuery, useGlobalIndex: lastSearchGlobal);
                        } else {
                            RefreshDirectory();
                        }
                    }
                }
            }
        }

        private bool isActivePane = true;
        public bool IsActivePane {
            get => isActivePane;
            set {
                if (isActivePane != value) {
                    isActivePane = value;
                    OnPropertyChanged(nameof(IsActivePane));
                    UpdatePaneHeaderVisuals();
                }
            }
        }

        private bool showPaneHeader;
        public bool ShowPaneHeader {
            get => showPaneHeader;
            set {
                if (showPaneHeader != value) {
                    showPaneHeader = value;
                    OnPropertyChanged(nameof(ShowPaneHeader));
                    UpdatePaneHeaderVisuals();
                }
            }
        }

        private string currentFolder = "";
        public string CurrentFolder {
            get => currentFolder;
            set {
                if (currentFolder != value) {
                    currentFolder = value;
                    OnPropertyChanged(nameof(CurrentFolder));
                }
            }
        }

        private string searchQuery = string.Empty;
        public string SearchQuery {
            get => searchQuery;
            private set {
                if (searchQuery != value) {
                    searchQuery = value ?? string.Empty;
                    OnPropertyChanged(nameof(SearchQuery));
                }
            }
        }

        private bool isSearchMode;
        public bool IsSearchMode {
            get => isSearchMode;
            private set {
                if (isSearchMode != value) {
                    isSearchMode = value;
                    OnPropertyChanged(nameof(IsSearchMode));
                    NotifyNavigationStateChanged();
                }
            }
        }

        private string pwd = GetDefaultStartPath();
        public string CurrentPath => pwd;
        public bool CanGoBack => IsSearchMode || IsTagCollectionMode || IsFlatViewMode || history.CanGoBack;
        public bool CanGoForward => !IsSearchMode && !IsTagCollectionMode && !IsFlatViewMode && history.CanGoForward;
        public bool CanGoUp => !IsSearchMode && !IsTagCollectionMode && !string.IsNullOrWhiteSpace(GetParentPath(pwd)) && !PathsEqual(pwd, GetParentPath(pwd));

        private int _selectedCount = 0;
        public int SelectedCount {
            get => _selectedCount;
            set {
                if (_selectedCount != value) {
                    _selectedCount = value;
                    OnPropertyChanged(nameof(SelectedCount));
                }
                UpdateExtraInfo();
            }
        }

        public WorkspacePane() {
            InitializeComponent();

            timer.Tick += Timer_Tick;
            directoryRefreshTimer.Tick += DirectoryRefreshTimer_Tick;
            directoryCompensationRefreshTimer.Tick += DirectoryCompensationRefreshTimer_Tick;

            ListInfo.CollectionChanged += ListInfo_CollectionChanged;
            FILEINFOMATION.ItemsSource = ListInfo;
            GridViewContainer.ItemsSource = ListInfo;

            ApplyNaturalSort(currentSortProperty, currentSortDirection);

            _autoScrollTimer = new DispatcherTimer {
                Interval = TimeSpan.FromMilliseconds(20)
            };
            _autoScrollTimer.Tick += AutoScrollTimer_Tick;

            Loaded += WorkspacePane_Loaded;
            Unloaded += WorkspacePane_Unloaded;
            SizeChanged += WorkspacePane_SizeChanged;
            AddHandler(MouseDownEvent, new MouseButtonEventHandler(OnPaneMouseDown), true);
            AddHandler(PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OnGlobalPreviewMouseLeftButtonDown), true);
            FileMetadataStore.Default.TagsChanged += FileMetadataStore_TagsChanged;

            if (MillerColumnsHost != null) {
                MillerColumnsHost.DirectorySelected += MillerColumnsHost_DirectorySelected;
                MillerColumnsHost.FileActivated += (_, item) => ActivateItem(item);
                MillerColumnsHost.SelectionChanged += (_, selected) => SelectionSnapshotChanged?.Invoke(this, selected);
                MillerColumnsHost.ItemRightClicked += MillerColumnsHost_ItemRightClicked;
                MillerColumnsHost.DirectoryRightClicked += MillerColumnsHost_DirectoryRightClicked;
                MillerColumnsHost.OpenInNewTabRequested += (_, folderPath) => OpenNewTab(folderPath, activate: true);
                MillerColumnsHost.FilesDroppedRequested += (_, args) => DispatchFileTransfer(args.SourcePaths.ToArray(), args.DestinationDirectory, move: args.Move);
            }
        }

        private void FileMetadataStore_TagsChanged(object sender, EventArgs e) {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            Dispatcher.BeginInvoke(new Action(() => {
                RefreshVisibleItemTags();
                MillerColumnsHost?.RefreshTags();
            }));
        }

        private void MillerColumnsHost_DirectorySelected(object sender, string folderPath) {
            if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath)) return;
            ChangeDirectory(folderPath, recordHistory: true, skipMillerReload: true);
        }

        private void MillerColumnsHost_ItemRightClicked(object sender, MyStruct item) {
            if (item == null) return;
            PaneActivated?.Invoke(this, EventArgs.Empty);
            ContextMenu menu = BuildItemContextMenu(new[] { item });
            if (menu != null) {
                menu.PlacementTarget = ContentArea;
                menu.IsOpen = true;
            }
        }

        private void MillerColumnsHost_DirectoryRightClicked(object sender, string folderPath) {
            PaneActivated?.Invoke(this, EventArgs.Empty);
            if (!string.IsNullOrWhiteSpace(folderPath) && Directory.Exists(folderPath) && !PathsEqual(folderPath, pwd)) {
                ChangeDirectory(folderPath, recordHistory: true, skipMillerReload: true);
            }
            ContextMenu menu = BuildDirectoryContextMenu();
            if (menu != null) {
                menu.PlacementTarget = ContentArea;
                menu.IsOpen = true;
            }
        }

        private static string GetDefaultStartPath() {
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrWhiteSpace(userProfile) && Directory.Exists(userProfile)) {
                return userProfile;
            }

            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (!string.IsNullOrWhiteSpace(documents) && Directory.Exists(documents)) {
                return documents;
            }

            var drive = DriveInfo.GetDrives().FirstOrDefault(d => d.IsReady && d.DriveType == DriveType.Fixed);
            if (drive != null) {
                return drive.RootDirectory.FullName;
            }

            string systemRoot = Path.GetPathRoot(Environment.SystemDirectory);
            return string.IsNullOrWhiteSpace(systemRoot) ? @"C:\" : systemRoot;
        }

        private static string NormalizeDirectoryPath(string path) {
            if (string.IsNullOrWhiteSpace(path)) {
                return GetDefaultStartPath();
            }

            string normalized = Environment.ExpandEnvironmentVariables(path.Trim()).Replace('/', '\\');
            if (normalized.Length == 2 && normalized[1] == ':') {
                normalized += @"\";
            }
            return normalized;
        }

        private static bool PathsEqual(string a, string b) {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) {
                return false;
            }
            string na = a.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string nb = b.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return string.Equals(na, nb, StringComparison.OrdinalIgnoreCase);
        }

        private ListView GetActiveListView() {
            return ViewMode == PaneViewMode.Grid ? GridViewContainer : FILEINFOMATION;
        }

        public IReadOnlyList<MyStruct> GetSelectedItems() {
            if (ViewMode == PaneViewMode.Columns
                && MillerColumnsHost != null
                && MillerColumnsHost.Visibility == Visibility.Visible) {
                MyStruct millerItem = MillerColumnsHost.GetSelectedItem();
                return millerItem != null ? new[] { millerItem } : Array.Empty<MyStruct>();
            }
            return ListInfo.Where(item => item.IsSelected).ToList();
        }

        public void SelectFirstVisibleItem() {
            SelectFirstVisibleItemAndFocus();
        }

        public void FocusFileList() {
            if (ViewMode == PaneViewMode.Columns) {
                MillerColumnsHost?.FocusActiveColumn();
            } else {
                GetActiveListView()?.Focus();
            }
        }

        private void RaiseToast(string message, bool isError) {
            StatusToastRequested?.Invoke(this, new ToastEventArgs(message, isError));
        }

        private void OnPaneMouseDown(object sender, MouseButtonEventArgs e) {
            PaneActivated?.Invoke(this, EventArgs.Empty);
        }

        private void WorkspacePane_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
            if (e.ChangedButton == MouseButton.XButton1) {
                e.Handled = true;
                NavigateBack();
            } else if (e.ChangedButton == MouseButton.XButton2) {
                e.Handled = true;
                NavigateForward();
            } else if (e.ChangedButton == MouseButton.Middle) {
                ListViewItem hitItem = FindAncestor<ListViewItem>(e.OriginalSource as DependencyObject);
                if (hitItem != null && hitItem.DataContext is MyStruct item && item.IsDirectory) {
                    string folderPath = GetItemFullPath(item);
                    if (!string.IsNullOrWhiteSpace(folderPath) && Directory.Exists(folderPath)) {
                        e.Handled = true;
                        PaneActivated?.Invoke(this, EventArgs.Empty);
                        OpenNewTab(folderPath, activate: true);
                    }
                }
            }
        }

        private void CloseInlineBreadcrumbPopup() {
            if (isSublistExist != null && WorkSpace.Children.Contains(isSublistExist)) {
                WorkSpace.Children.Remove(isSublistExist);
            }
            isSublistExist = null;
        }

        private void OnGlobalPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
            if (isSublistExist != null && !isSublistExist.IsMouseOver) {
                CloseInlineBreadcrumbPopup();
            }
        }

        public void ShowListView() {
            SetViewMode(PaneViewMode.List);
        }

        public void ShowGridView() {
            SetViewMode(PaneViewMode.Grid);
        }

        public void ZoomGrid(double delta) {
            GridTileWidth += delta;
        }

        private void GridZoomOut_Click(object sender, RoutedEventArgs e) {
            ZoomGrid(-14);
        }

        private void GridZoomIn_Click(object sender, RoutedEventArgs e) {
            ZoomGrid(14);
        }

        private void UpdateGridZoomLabel() {
            if (GridZoomLabel != null) {
                int pct = (int)Math.Round(gridTileWidth / 116.0 * 100.0);
                GridZoomLabel.Text = $"{pct}%";
            }
        }

        private void WorkspacePane_Loaded(object sender, RoutedEventArgs e) {
            ApplyThemeToView();
            ApplyViewModeVisuals();
            UpdateSortHeaderIndicators();
            UpdateGridZoomLabel();
            UpdatePaneHeaderVisuals();
            InitializeTabsOnLoad();
        }

        private void WorkspacePane_Unloaded(object sender, RoutedEventArgs e) {
            FileMetadataStore.Default.TagsChanged -= FileMetadataStore_TagsChanged;
            CancelContentLoad();
            StopDirectoryWatcher();
            directoryRefreshTimer.Stop();
            directoryCompensationRefreshTimer.Stop();
        }

        private void WorkspacePane_SizeChanged(object sender, SizeChangedEventArgs e) {
            if (ViewMode == PaneViewMode.Grid && ListInfo.Count > 0) {
                ScheduleVisibleThumbnailLoad(ListInfo.Count, preserveScrollOffset: true);
            }
        }

        public void ApplyTheme(ThemePalette themePalette) {
            if (themePalette == null) return;
            palette = themePalette;
            if (IsLoaded) {
                ApplyThemeToView();
            }
        }

        private void ApplyThemeToView() {
            WorkSpace.Background = palette.PaneBackground;
            ContentArea.Background = palette.PaneBackground;
            GridViewContainer.Background = Brushes.Transparent;
            FILEINFOMATION.Background = Brushes.Transparent;
            FILEINFOMATION.Foreground = palette.PrimaryText;
            GridViewContainer.Foreground = palette.PrimaryText;

            headerline.Stroke = palette.DividerBrush;
            InfoDivider.Stroke = palette.DividerBrush;
            PathDivider.Stroke = palette.DividerBrush;
            ExtraInfo.Foreground = palette.SecondaryText;
            if (DropOverlay != null) {
                DropOverlay.Background = palette.DropTargetBackground;
                DropOverlay.BorderBrush = palette.AccentBrush;
            }

            BuildListStyles();
            UpdateBreadcrumbColors();
            UpdateSortHeaderIndicators();
            UpdatePaneHeaderVisuals();
            RebuildTabStrip();
            MillerColumnsHost?.ApplyTheme(palette);
        }

        private void UpdatePaneHeaderVisuals() {
            if (PaneHeaderBar == null) return;

            PaneHeaderBar.Visibility = Visibility.Visible;
            PaneHeaderBar.Background = palette.PaneHeaderBackground;
            PaneHeaderBar.BorderBrush = palette.DividerBrush;

            if (ActiveIndicatorBar != null) {
                ActiveIndicatorBar.Background = (showPaneHeader && isActivePane) ? palette.PaneActiveBorder : Brushes.Transparent;
            }
            if (ActiveDot != null) {
                ActiveDot.Visibility = showPaneHeader ? Visibility.Visible : Visibility.Collapsed;
                ActiveDot.Fill = isActivePane ? palette.AccentBrush : palette.MutedText;
                ActiveDot.Opacity = isActivePane ? 1.0 : 0.45;
            }
        }

        private void BuildListStyles() {
            FILEINFOMATION.ItemContainerStyle = BuildListItemStyle();
            GridViewContainer.ItemContainerStyle = BuildGridItemStyle();
        }

        private Style BuildListItemStyle() {
            var style = new Style(typeof(ListViewItem));
            var template = new ControlTemplate(typeof(ListViewItem));
            var borderFactory = new FrameworkElementFactory(typeof(SquircleBorder));
            var templatedParent = new RelativeSource(RelativeSourceMode.TemplatedParent);
            borderFactory.SetBinding(SquircleBorder.PaddingProperty, new Binding { RelativeSource = templatedParent, Path = new PropertyPath("Padding") });
            borderFactory.SetBinding(SquircleBorder.BackgroundProperty, new Binding { RelativeSource = templatedParent, Path = new PropertyPath("Background") });
            borderFactory.SetBinding(SquircleBorder.BorderBrushProperty, new Binding { RelativeSource = templatedParent, Path = new PropertyPath("BorderBrush") });
            borderFactory.SetBinding(SquircleBorder.BorderThicknessProperty, new Binding { RelativeSource = templatedParent, Path = new PropertyPath("BorderThickness") });
            borderFactory.SetValue(SquircleBorder.CornerRadiusProperty, 12.5);
            borderFactory.SetValue(UIElement.SnapsToDevicePixelsProperty, true);

            var presenter = new FrameworkElementFactory(typeof(GridViewRowPresenter));
            presenter.SetBinding(FrameworkElement.HorizontalAlignmentProperty, new Binding { RelativeSource = templatedParent, Path = new PropertyPath("HorizontalContentAlignment") });
            presenter.SetBinding(FrameworkElement.VerticalAlignmentProperty, new Binding { RelativeSource = templatedParent, Path = new PropertyPath("VerticalContentAlignment") });
            presenter.SetBinding(UIElement.SnapsToDevicePixelsProperty, new Binding { RelativeSource = templatedParent, Path = new PropertyPath("SnapsToDevicePixels") });

            borderFactory.AppendChild(presenter);
            template.VisualTree = borderFactory;

            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            style.Setters.Add(new Setter(Control.MarginProperty, new Thickness(0, 0.5, 0, 0.5)));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            style.Setters.Add(new Setter(Control.HeightProperty, fileHeight));
            style.Setters.Add(new Setter(Control.ForegroundProperty, palette.PrimaryText));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            style.Setters.Add(new Setter(ListViewItem.IsSelectedProperty, new Binding("IsSelected") { Mode = BindingMode.TwoWay }));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(4, 0, 4, 0)));

            var alternationTrigger = new Trigger { Property = ItemsControl.AlternationIndexProperty, Value = 1 };
            alternationTrigger.Setters.Add(new Setter(Control.BackgroundProperty, palette.ListAlternateBackground));
            style.Triggers.Add(alternationTrigger);

            var hoverTrigger = new Trigger { Property = Control.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Control.BackgroundProperty, palette.ListHoverBackground));
            style.Triggers.Add(hoverTrigger);

            var selectedTrigger = new Trigger { Property = ListViewItem.IsSelectedProperty, Value = true };
            selectedTrigger.Setters.Add(new Setter(Control.BackgroundProperty, palette.ListSelectedBackground));
            selectedTrigger.Setters.Add(new Setter(Control.ForegroundProperty, palette.ListSelectedText));
            style.Triggers.Add(selectedTrigger);

            var dropTargetTrigger = new DataTrigger { Binding = new Binding("IsDropTarget"), Value = true };
            dropTargetTrigger.Setters.Add(new Setter(Control.BackgroundProperty, palette.DropTargetBackground));
            dropTargetTrigger.Setters.Add(new Setter(Control.BorderBrushProperty, palette.AccentBrush));
            dropTargetTrigger.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1.5)));
            style.Triggers.Add(dropTargetTrigger);

            style.Setters.Add(new EventSetter(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(Item_MouseDoubleClickForListView)));
            return style;
        }

        private Style BuildGridItemStyle() {
            var style = new Style(typeof(ListViewItem));
            var template = new ControlTemplate(typeof(ListViewItem));
            var borderFactory = new FrameworkElementFactory(typeof(SquircleBorder));
            var templatedParent = new RelativeSource(RelativeSourceMode.TemplatedParent);
            borderFactory.SetBinding(SquircleBorder.PaddingProperty, new Binding { RelativeSource = templatedParent, Path = new PropertyPath("Padding") });
            borderFactory.SetBinding(SquircleBorder.BackgroundProperty, new Binding { RelativeSource = templatedParent, Path = new PropertyPath("Background") });
            borderFactory.SetBinding(SquircleBorder.BorderBrushProperty, new Binding { RelativeSource = templatedParent, Path = new PropertyPath("BorderBrush") });
            borderFactory.SetBinding(SquircleBorder.BorderThicknessProperty, new Binding { RelativeSource = templatedParent, Path = new PropertyPath("BorderThickness") });
            borderFactory.SetValue(SquircleBorder.CornerRadiusProperty, 15.0);
            borderFactory.SetValue(UIElement.SnapsToDevicePixelsProperty, true);

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetBinding(FrameworkElement.HorizontalAlignmentProperty, new Binding { RelativeSource = templatedParent, Path = new PropertyPath("HorizontalContentAlignment") });
            presenter.SetBinding(FrameworkElement.VerticalAlignmentProperty, new Binding { RelativeSource = templatedParent, Path = new PropertyPath("VerticalContentAlignment") });
            borderFactory.AppendChild(presenter);
            template.VisualTree = borderFactory;

            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            style.Setters.Add(new Setter(Control.MarginProperty, new Thickness(3, 3, 3, 6)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.ForegroundProperty, palette.PrimaryText));
            style.Setters.Add(new Setter(ListViewItem.IsSelectedProperty, new Binding("IsSelected") { Mode = BindingMode.TwoWay }));
            style.Setters.Add(new EventSetter(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(Item_MouseDoubleClickForListView)));

            var hoverTrigger = new Trigger { Property = Control.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Control.BackgroundProperty, palette.ListHoverBackground));
            style.Triggers.Add(hoverTrigger);

            var selectedTrigger = new Trigger { Property = ListViewItem.IsSelectedProperty, Value = true };
            selectedTrigger.Setters.Add(new Setter(Control.BackgroundProperty, palette.ListSelectedBackground));
            selectedTrigger.Setters.Add(new Setter(Control.ForegroundProperty, palette.ListSelectedText));
            style.Triggers.Add(selectedTrigger);

            var dropTargetTrigger = new DataTrigger { Binding = new Binding("IsDropTarget"), Value = true };
            dropTargetTrigger.Setters.Add(new Setter(Control.BackgroundProperty, palette.DropTargetBackground));
            dropTargetTrigger.Setters.Add(new Setter(Control.BorderBrushProperty, palette.AccentBrush));
            dropTargetTrigger.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1.5)));
            style.Triggers.Add(dropTargetTrigger);

            return style;
        }

        private void UpdateBreadcrumbColors() {
            foreach (var element in pwdInfo.Children.OfType<FrameworkElement>()) {
                if (element is SquircleBorder border) {
                    ApplyBreadcrumbHoverStyle(border);
                    if (border.Child is Panel panel) {
                        foreach (var text in panel.Children.OfType<TextBlock>()) {
                            text.Foreground = palette.PrimaryText;
                        }
                        foreach (var icon in panel.Children.OfType<ThemedSvgIcon>()) {
                            icon.IconBrush = palette.MutedText;
                        }
                    } else if (border.Child is ThemedSvgIcon singleIcon) {
                        singleIcon.IconBrush = palette.MutedText;
                    }
                } else if (element is TextBlock tb) {
                    tb.Foreground = palette.SecondaryText;
                }
            }
            ExtraInfo.Foreground = palette.SecondaryText;
        }

        private void ApplyBreadcrumbHoverStyle(SquircleBorder element, Brush hoverBrush = null, Brush hoverBorderBrush = null) {
            var style = new Style(typeof(SquircleBorder));
            style.Setters.Add(new Setter(SquircleBorder.BackgroundProperty, Brushes.Transparent));
            if (hoverBorderBrush != null) {
                style.Setters.Add(new Setter(SquircleBorder.BorderBrushProperty, Brushes.Transparent));
            }
            var trigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            trigger.Setters.Add(new Setter(SquircleBorder.BackgroundProperty, hoverBrush ?? palette.BreadcrumbHoverBackground));
            if (hoverBorderBrush != null) {
                trigger.Setters.Add(new Setter(SquircleBorder.BorderBrushProperty, hoverBorderBrush));
            }
            style.Triggers.Add(trigger);

            element.ClearValue(SquircleBorder.BackgroundProperty);
            if (hoverBorderBrush != null) {
                element.ClearValue(SquircleBorder.BorderBrushProperty);
                element.BorderThickness = new Thickness(1);
            }
            element.Style = style;
            element.Cursor = Cursors.Hand;
        }

        private void PwdInfoScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e) {
            var scrollViewer = (ScrollViewer)sender;
            scrollViewer.ScrollToHorizontalOffset(scrollViewer.HorizontalOffset - e.Delta);
            e.Handled = true;
        }

        // Inline Path Editor
        public void BeginPathEdit() {
            if (PathEditContainer == null || PathEditBox == null) return;

            CloseInlineBreadcrumbPopup();
            isPathEditing = true;
            pathAutocompleteSeed = null;
            pathAutocompleteMatches = null;
            pathAutocompleteIndex = 0;
            BreadcrumbScroll.Visibility = Visibility.Collapsed;
            if (CopyPathQuickButton != null) {
                CopyPathQuickButton.Visibility = Visibility.Collapsed;
            }
            PathEditContainer.Visibility = Visibility.Visible;
            PathEditBox.Text = pwd;
            PathEditBox.Focus();
            PathEditBox.SelectAll();
        }

        private void EndPathEdit() {
            if (!isPathEditing) return;

            isPathEditing = false;
            pathAutocompleteSeed = null;
            pathAutocompleteMatches = null;
            if (PathEditContainer != null) {
                PathEditContainer.Visibility = Visibility.Collapsed;
            }
            if (BreadcrumbScroll != null) {
                BreadcrumbScroll.Visibility = Visibility.Visible;
            }
            if (CopyPathQuickButton != null) {
                CopyPathQuickButton.Visibility = Visibility.Visible;
            }
        }

        private void CopyPathQuickButton_Click(object sender, RoutedEventArgs e) {
            e.Handled = true;
            if (string.IsNullOrWhiteSpace(pwd)) return;
            try {
                Clipboard.SetText(pwd);
                RaiseToast(LocalizationStrings.ToastPathCopied, isError: false);
            } catch (Exception ex) {
                RaiseToast(ex.Message, isError: true);
            }
        }

        private void PwdRegion_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
            if (isPathEditing) return;

            // Only open path editor when clicking empty space (not a breadcrumb node, chevron, or button).
            DependencyObject source = e.OriginalSource as DependencyObject;
            while (source != null && source != pwdRegion) {
                if (source is System.Windows.Controls.Primitives.ButtonBase) {
                    return;
                }
                if (source is SquircleBorder b && b.Tag is string) {
                    return;
                }
                source = VisualTreeHelper.GetParent(source);
            }

            e.Handled = true;
            BeginPathEdit();
        }

        private void PathEditBox_KeyDown(object sender, KeyEventArgs e) {
            if (e.Key == Key.Tab) {
                e.Handled = true;
                string currentText = PathEditBox.Text ?? string.Empty;
                if (pathAutocompleteMatches == null
                    || pathAutocompleteMatches.Count == 0
                    || !string.Equals(currentText, pathAutocompleteSeed, StringComparison.OrdinalIgnoreCase)) {
                    pathAutocompleteMatches = FileOperationsService.GetDirectoryAutocompleteMatches(currentText, maxResults: 30);
                    pathAutocompleteIndex = 0;
                } else {
                    int step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1;
                    pathAutocompleteIndex = (pathAutocompleteIndex + step + pathAutocompleteMatches.Count) % pathAutocompleteMatches.Count;
                }

                if (pathAutocompleteMatches.Count > 0) {
                    string match = pathAutocompleteMatches[pathAutocompleteIndex];
                    pathAutocompleteSeed = match;
                    PathEditBox.Text = match;
                    PathEditBox.CaretIndex = match.Length;
                }
                return;
            }

            if (e.Key == Key.Enter) {
                e.Handled = true;
                string raw = PathEditBox.Text ?? string.Empty;
                string target = FileOperationsService.ResolveSmartDirectoryInput(raw);
                EndPathEdit();

                if (!string.IsNullOrWhiteSpace(target) && Directory.Exists(target)) {
                    ChangeDirectory(target);
                    FocusFileList();
                } else if (!string.IsNullOrWhiteSpace(target) && File.Exists(target)) {
                    NavigateToAndSelectFile(target);
                } else {
                    RaiseToast(LocalizationStrings.ToastPathNotFound(raw.Trim()), isError: true);
                }
            } else if (e.Key == Key.Escape) {
                e.Handled = true;
                EndPathEdit();
                FocusFileList();
            } else {
                pathAutocompleteMatches = null;
                pathAutocompleteSeed = null;
            }
        }

        private void PathEditBox_LostFocus(object sender, RoutedEventArgs e) {
            EndPathEdit();
        }

        private void BeginSelectionBatch() {
            selectionBatchDepth++;
        }

        private void EndSelectionBatch(bool notifyIfChanged = true) {
            if (selectionBatchDepth > 0) {
                selectionBatchDepth--;
            }
            if (selectionBatchDepth == 0 && notifyIfChanged) {
                UpdateSelectionCount();
            }
        }

        public void ClearSelection() {
            BeginSelectionBatch();
            bool any = false;
            try {
                foreach (MyStruct item in ListInfo) {
                    if (item.IsSelected) {
                        item.IsSelected = false;
                        any = true;
                    }
                }
            } finally {
                EndSelectionBatch(any);
            }
        }

        private void ClearListInfoItems() {
            BeginSelectionBatch();
            try {
                foreach (var item in ListInfo) {
                    item.PropertyChanged -= Item_PropertyChanged;
                }
                ListInfo.Clear();
            } finally {
                EndSelectionBatch(notifyIfChanged: false);
            }
        }

        private void ListInfo_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e) {
            if (e.NewItems != null) {
                foreach (MyStruct item in e.NewItems) {
                    item.PropertyChanged += Item_PropertyChanged;
                }
            }

            if (e.OldItems != null) {
                foreach (MyStruct item in e.OldItems) {
                    item.PropertyChanged -= Item_PropertyChanged;
                }
            }

            if (selectionBatchDepth == 0) {
                UpdateSelectionCount();
            }
        }

        private void Item_PropertyChanged(object sender, PropertyChangedEventArgs e) {
            if (e.PropertyName == nameof(MyStruct.IsSelected) && selectionBatchDepth == 0) {
                UpdateSelectionCount();
            }
        }

        private void UpdateSelectionCount() {
            var selected = ListInfo.Where(item => item.IsSelected).ToList();
            SelectedCount = selected.Count;
            SelectionSnapshotChanged?.Invoke(this, selected);
        }

        private void UpdateExtraInfo() {
            if (ExtraInfo == null) return;

            try {
                var selectedSized = ListInfo.Where(i => i.IsSelected && i.X4 >= 0).ToList();
                string selectedSizeText = selectedSized.Count > 0
                    ? FileOperationsService.FormatByteSize(selectedSized.Sum(i => i.X4))
                    : null;

                string summary = LocalizationStrings.ItemsSummary(ListInfo.Count, SelectedCount, selectedSizeText);
                if (!string.IsNullOrWhiteSpace(quickFilterText) && CollectionViewSource.GetDefaultView(ListInfo) is ListCollectionView lcv) {
                    summary = $"{LocalizationStrings.FilteredSummary(lcv.Count, ListInfo.Count)}  ·  {summary}";
                }
                if (IsFlatViewMode) {
                    summary = $"[{LocalizationStrings.FlatViewBadge}]  {summary}";
                }
                if (!IsSearchMode && !IsTagCollectionMode && !string.IsNullOrWhiteSpace(cachedDriveUsageText)) {
                    ExtraInfo.Text = $"{summary}   ·   {cachedDriveUsageText}";
                } else {
                    ExtraInfo.Text = summary;
                }
            } catch (Exception ex) {
                Debug.WriteLine($"UpdateExtraInfo failed: {ex.Message}");
                ExtraInfo.Text = string.Empty;
            }
        }

        private void RefreshDriveUsageCacheAsync(string path) {
            string root;
            try {
                root = Path.GetPathRoot(path) ?? string.Empty;
            } catch {
                root = string.Empty;
            }

            if (string.IsNullOrWhiteSpace(root)) {
                cachedDriveRoot = string.Empty;
                cachedDriveUsageText = string.Empty;
                UpdateExtraInfo();
                return;
            }

            Task.Run(() => {
                try {
                    var drive = new DriveInfo(root);
                    if (!drive.IsReady) {
                        return string.Empty;
                    }
                    string totalText = FileOperationsService.FormatByteSize(drive.TotalSize);
                    string freeText = FileOperationsService.FormatByteSize(drive.TotalFreeSpace);
                    return LocalizationStrings.DriveUsage(totalText, freeText);
                } catch {
                    return string.Empty;
                }
            }).ContinueWith(t => {
                if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
                Dispatcher.BeginInvoke(new Action(() => {
                    cachedDriveRoot = root;
                    cachedDriveUsageText = t.IsFaulted ? string.Empty : (t.Result ?? string.Empty);
                    UpdateExtraInfo();
                }));
            });
        }

        private void ShowEmptyState(string title, string subtitle) {
            if (EmptyStateOverlay == null) return;
            EmptyStateTitle.Text = title ?? string.Empty;
            EmptyStateSubtitle.Text = subtitle ?? string.Empty;
            EmptyStateOverlay.Visibility = Visibility.Visible;
        }

        private void HideEmptyState() {
            if (EmptyStateOverlay != null) {
                EmptyStateOverlay.Visibility = Visibility.Collapsed;
            }
        }

        // Navigation API
        public void ChangeDirectory(string path, bool recordHistory = true, bool skipMillerReload = false) {
            _ = Change_ItemSourceAsync(path, recordHistory, skipMillerReload);
        }

        public void NavigateToAndSelectFile(string filePath) {
            if (string.IsNullOrWhiteSpace(filePath)) return;
            string parent = Path.GetDirectoryName(filePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrWhiteSpace(parent) || !Directory.Exists(parent)) return;

            pendingRevealPath = filePath;
            pendingRevealStartRename = false;
            pendingRevealPaths = null;
            if (PathsEqual(pwd, parent) && !IsSearchMode && !IsFlatViewMode && !IsTagCollectionMode) {
                ApplyPendingRevealOrMemory(parent, preserveState: true);
            } else {
                ChangeDirectory(parent);
            }
        }

        public void SelectAndRevealPaths(IReadOnlyList<string> paths, bool startRenameFirst = false) {
            if (paths == null || paths.Count == 0) return;
            pendingRevealPaths = paths.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
            pendingRevealPath = pendingRevealPaths.FirstOrDefault();
            pendingRevealStartRename = startRenameFirst;
        }

        private void SaveCurrentDirectoryViewState() {
            if (IsSearchMode || IsTagCollectionMode || IsFlatViewMode || string.IsNullOrWhiteSpace(pwd)) {
                return;
            }

            ListView activeLv = GetActiveListView();
            ScrollViewer sv = activeLv != null ? FindVisualChild<ScrollViewer>(activeLv) : null;
            MyStruct firstSelected = ListInfo.FirstOrDefault(i => i.IsSelected);

            directoryViewMemory[pwd] = new DirectoryViewState {
                VerticalOffset = sv != null ? sv.VerticalOffset : 0,
                SelectedPath = firstSelected != null ? GetItemFullPath(firstSelected) : string.Empty
            };

            if (directoryViewMemory.Count > 120) {
                string oldestKey = directoryViewMemory.Keys.FirstOrDefault();
                if (!string.IsNullOrEmpty(oldestKey)) {
                    directoryViewMemory.Remove(oldestKey);
                }
            }
        }

        private void FocusListItemContainer(ListView listView, MyStruct item) {
            if (listView == null || item == null) return;
            Dispatcher.BeginInvoke(new Action(() => {
                listView.ScrollIntoView(item);
                if (listView.ItemContainerGenerator.ContainerFromItem(item) is ListViewItem container) {
                    container.Focus();
                } else {
                    listView.Focus();
                }
            }), DispatcherPriority.Input);
        }

        public bool NavigateBack() {
            if (IsSearchMode) {
                ExitSearch();
                return true;
            }
            if (IsTagCollectionMode) {
                ExitTagCollection();
                return true;
            }
            if (IsFlatViewMode) {
                ExitFlatView();
                return true;
            }

            if (!history.TryGoBack(out string target)) {
                return false;
            }

            NotifyNavigationStateChanged();
            ChangeDirectory(target, recordHistory: false);
            return true;
        }

        public bool NavigateForward() {
            if (IsSearchMode || IsTagCollectionMode || IsFlatViewMode) {
                return false;
            }

            if (!history.TryGoForward(out string target)) {
                return false;
            }

            NotifyNavigationStateChanged();
            ChangeDirectory(target, recordHistory: false);
            return true;
        }

        public bool NavigateUp() {
            if (IsSearchMode) {
                ExitSearch();
                return true;
            }
            if (IsTagCollectionMode) {
                ExitTagCollection();
                return true;
            }
            if (IsFlatViewMode) {
                ExitFlatView();
                return true;
            }

            string parent = GetParentPath(pwd);
            if (string.IsNullOrWhiteSpace(parent) || PathsEqual(parent, pwd)) {
                return false;
            }

            // Remember the folder we are stepping out of so parent automatically highlights it.
            pendingRevealPath = pwd;
            pendingRevealStartRename = false;
            pendingRevealPaths = null;
            ChangeDirectory(parent, recordHistory: true);
            return true;
        }

        public IReadOnlyList<string> GetBackHistoryEntries(int maxCount = 15) => history.GetBackEntries(maxCount);
        public IReadOnlyList<string> GetForwardHistoryEntries(int maxCount = 15) => history.GetForwardEntries(maxCount);

        public void JumpBackSteps(int steps) {
            if (history.TryJumpBack(steps, out string target)) {
                NotifyNavigationStateChanged();
                ChangeDirectory(target, recordHistory: false);
            }
        }

        public void JumpForwardSteps(int steps) {
            if (history.TryJumpForward(steps, out string target)) {
                NotifyNavigationStateChanged();
                ChangeDirectory(target, recordHistory: false);
            }
        }

        public void RefreshDirectory() {
            if (IsSearchMode) {
                if (!string.IsNullOrWhiteSpace(SearchQuery)) {
                    Search(SearchQuery, useGlobalIndex: lastSearchGlobal);
                }
                return;
            }
            if (IsTagCollectionMode) {
                ShowTagCollection(ActiveTagCollection);
                return;
            }
            if (IsFlatViewMode) {
                EnterFlatViewInternal(pwd);
                return;
            }
            RefreshCurrentDirectoryFromBackend();
            if (ViewMode == PaneViewMode.Columns) {
                MillerColumnsHost?.LoadPath(pwd, forceRebuild: true);
            }
        }

        private void NotifyNavigationStateChanged() {
            OnPropertyChanged(nameof(CanGoBack));
            OnPropertyChanged(nameof(CanGoForward));
            OnPropertyChanged(nameof(CanGoUp));
            OnPropertyChanged(nameof(CurrentPath));
        }

        private async Task Change_ItemSourceAsync(string str, bool recordHistory, bool skipMillerReload = false) {
            str = NormalizeDirectoryPath(str);
            if (string.IsNullOrWhiteSpace(str)) return;

            CancelInlineRename();
            SaveCurrentDirectoryViewState();
            if (!string.IsNullOrWhiteSpace(initialSelectPath) && PathsEqual(Path.GetDirectoryName(initialSelectPath), str)) {
                pendingRevealPath = initialSelectPath;
                initialSelectPath = string.Empty;
            }

            long generation;
            CancellationToken cancellationToken = BeginContentLoad(out generation);
            ResetThumbnailScheduling();

            bool wasSearchMode = IsSearchMode;
            IsSearchMode = false;
            SearchQuery = string.Empty;
            IsFlatViewMode = false;
            ActiveTagCollection = FileTagColor.None;
            CloseQuickFilter(clearFilter: true);
            UpdateModeChipsVisibility();
            if (wasSearchMode) {
                SearchStateChanged?.Invoke(this, EventArgs.Empty);
            }

            StopDirectoryWatcher();
            EndPathEdit();
            CloseInlineBreadcrumbPopup();

            string previousPwd = pwd;
            if (recordHistory) {
                history.NavigateTo(str);
            }

            pwd = str;
            NotifyNavigationStateChanged();
            UpdateCurrentFolderName(str);
            UpdateActiveTabLabel();
            BuildBreadcrumbs(str);
            RefreshDriveUsageCacheAsync(str);
            if (Directory.Exists(str)) {
                DirectoryVisited?.Invoke(this, str);
                EmitRelativeNavigationIfApplicable(previousPwd, str);
            }

            if (ViewMode == PaneViewMode.Columns) {
                ApplyViewModeVisuals();
                if (!skipMillerReload && MillerColumnsHost != null) {
                    MillerColumnsHost.ShowHiddenFiles = ShowHiddenFiles;
                    MillerColumnsHost.LoadPath(str, preselectFilePath: pendingRevealPath);
                }
            }

            try {
                if (!Directory.Exists(str)) {
                    ApplyDirectoryEntries(str, Array.Empty<ExplorerItem>(), preserveState: false);
                    ShowEmptyState(LocalizationStrings.AccessDeniedTitle, str);
                    return;
                }

                var entries = await ExplorerBackend.Default.BrowseAsync(
                    str,
                    cancellationToken: cancellationToken,
                    includeHidden: ShowHiddenFiles);

                if (!IsCurrentContentLoad(generation, cancellationToken)) {
                    return;
                }

                ApplyDirectoryEntries(str, entries.ToList(), preserveState: false);
                StartDirectoryWatcher(str);
            } catch (OperationCanceledException) {
            } catch (Exception ex) {
                Debug.WriteLine($"Change_ItemSourceAsync failed: {ex.Message}");
                if (IsCurrentContentLoad(generation, cancellationToken)) {
                    ApplyDirectoryEntries(str, Array.Empty<ExplorerItem>(), preserveState: false);
                    ShowEmptyState(LocalizationStrings.AccessDeniedTitle, ex.Message);
                    StartDirectoryWatcher(str);
                }
            }
        }

        private void BuildBreadcrumbs(string str) {
            BitmapImage driveBmp = LoadBitmapFromPackUri("ico/Macintosh_HD.png", 64);

            List<string> labels = BuildBreadcrumbLabels(str);
            List<string> paths = BuildBreadcrumbPaths(str);
            int count = Math.Min(labels.Count, paths.Count);

            pwdInfo.Children.Clear();
            for (int i = 0; i < count; i++) {
                if (i != 0) {
                    var chevronIcon = new ThemedSvgIcon {
                        Width = 12,
                        Height = 12,
                        VerticalAlignment = VerticalAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Source = new Uri("/icon/right.svg", UriKind.Relative),
                        IconBrush = palette.MutedText
                    };
                    var chevronHost = new SquircleBorder {
                        Height = 32,
                        Width = 24,
                        CornerRadius = 9.0,
                        Margin = new Thickness(1, 0, 1, 0),
                        Tag = paths[i - 1],
                        Child = chevronIcon
                    };
                    ApplyBreadcrumbHoverStyle(chevronHost);
                    chevronHost.PreviewMouseLeftButtonDown += PathUnfold;
                    pwdInfo.Children.Add(chevronHost);
                }

                var itemPanel = new StackPanel {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center
                };

                BitmapSource nodeIcon = i == 0
                    ? (BitmapSource)driveBmp
                    : FolderIconFactory.GetFolderIcon(paths[i], FileMetadataStore.Default.GetTag(paths[i]), 64);

                var iconImg = new Image {
                    VerticalAlignment = VerticalAlignment.Center,
                    Height = 22,
                    Width = 22,
                    Margin = new Thickness(0, 0, 6, 0),
                    Source = nodeIcon
                };
                RenderOptions.SetBitmapScalingMode(iconImg, BitmapScalingMode.HighQuality);

                var labelText = new TextBlock {
                    Text = labels[i],
                    FontSize = 15,
                    FontWeight = i == count - 1 ? FontWeights.SemiBold : FontWeights.Normal,
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = palette.PrimaryText
                };

                itemPanel.Children.Add(iconImg);
                itemPanel.Children.Add(labelText);

                var pill = new SquircleBorder {
                    Height = 32,
                    CornerRadius = 12.5,
                    Padding = new Thickness(8, 0, 10, 0),
                    Tag = paths[i],
                    Child = itemPanel,
                    AllowDrop = true
                };
                ApplyBreadcrumbHoverStyle(pill);
                pill.PreviewMouseLeftButtonDown += PwdBarClick;
                string capturedBreadcrumbPath = paths[i];
                pill.PreviewMouseDown += (_, ev) => {
                    if (ev.ChangedButton == MouseButton.Middle && Directory.Exists(capturedBreadcrumbPath)) {
                        ev.Handled = true;
                        PaneActivated?.Invoke(this, EventArgs.Empty);
                        OpenNewTab(capturedBreadcrumbPath, activate: true);
                    }
                };
                pill.ContextMenu = BuildBreadcrumbContextMenu(capturedBreadcrumbPath);
                pill.DragOver += (_, ev) => {
                    if (ev.Data.GetDataPresent(DataFormats.FileDrop) && Directory.Exists(capturedBreadcrumbPath)) {
                        string[] dropped = ev.Data.GetData(DataFormats.FileDrop) as string[];
                        if (CanDropPathsOntoDirectory(dropped, capturedBreadcrumbPath, ev.KeyStates, out bool isCopy)) {
                            ev.Effects = isCopy ? DragDropEffects.Copy : DragDropEffects.Move;
                            pill.Background = palette.DropTargetBackground;
                            pill.BorderBrush = palette.AccentBrush;
                            pill.BorderThickness = new Thickness(1.25);
                            ev.Handled = true;
                            return;
                        }
                    }
                    ev.Effects = DragDropEffects.None;
                    ev.Handled = true;
                };
                pill.DragLeave += (_, __) => {
                    pill.ClearValue(SquircleBorder.BackgroundProperty);
                    pill.ClearValue(SquircleBorder.BorderBrushProperty);
                    pill.BorderThickness = new Thickness(0);
                };
                pill.Drop += (_, ev) => {
                    pill.ClearValue(SquircleBorder.BackgroundProperty);
                    pill.ClearValue(SquircleBorder.BorderBrushProperty);
                    pill.BorderThickness = new Thickness(0);
                    if (ev.Data.GetDataPresent(DataFormats.FileDrop) && Directory.Exists(capturedBreadcrumbPath)) {
                        string[] dropped = ev.Data.GetData(DataFormats.FileDrop) as string[];
                        if (CanDropPathsOntoDirectory(dropped, capturedBreadcrumbPath, ev.KeyStates, out bool isCopy)) {
                            ev.Handled = true;
                            DispatchFileTransfer(dropped, capturedBreadcrumbPath, move: !isCopy);
                        }
                    }
                };
                pwdInfo.Children.Add(pill);
            }

            BreadcrumbScroll?.ScrollToRightEnd();
        }

        private ContextMenu BuildBreadcrumbContextMenu(string folderPath) {
            var menu = new ContextMenu();
            menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuOpenInNewTab, null, () => OpenNewTab(folderPath)));
            menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuOpenInOtherPane, null, () => OpenInOtherPaneRequested?.Invoke(this, folderPath)));
            menu.Items.Add(new Separator());
            menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuCopyPath, null, () => {
                try {
                    Clipboard.SetText(folderPath);
                    RaiseToast(LocalizationStrings.ToastPathCopied, isError: false);
                } catch { }
            }));
            menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuOpenInTerminal, null, () => {
                var res = ExplorerBackend.Default.ExecuteAction(new ExplorerActionRequest(ExplorerActionKind.OpenInTerminal, folderPath));
                if (!res.Success) RaiseToast(res.Error, isError: true);
            }));
            menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuRevealInExplorer, null, () => {
                var res = ExplorerBackend.Default.ExecuteAction(new ExplorerActionRequest(ExplorerActionKind.Open, folderPath));
                if (!res.Success) RaiseToast(res.Error, isError: true);
            }));
            return menu;
        }

        private void ApplyDirectoryEntries(string path, IReadOnlyList<ExplorerItem> entries, bool preserveState, string flatBaseRoot = null, bool showParentSubpath = false) {
            entries = entries ?? Array.Empty<ExplorerItem>();
            ResetThumbnailScheduling();

            Dictionary<string, MyStruct> existingItems = preserveState
                ? ListInfo.Where(item => !string.IsNullOrWhiteSpace(item.FullPath))
                    .GroupBy(item => item.FullPath, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, MyStruct>(StringComparer.OrdinalIgnoreCase);

            var nextItems = new List<MyStruct>(entries.Count);
            foreach (var entry in entries) {
                MyStruct item;
                if (preserveState && existingItems.TryGetValue(entry.FullPath, out MyStruct existing)) {
                    UpdateItemFromEntry(existing, entry);
                    item = existing;
                } else {
                    item = CreateItemFromEntry(entry);
                }

                item.RelativeSubpath = ComputeRelativeSubpath(entry.FullPath, flatBaseRoot, showParentSubpath);
                nextItems.Add(item);
            }

            ClearListInfoItems();
            itemsNum = 0;
            BeginSelectionBatch();
            try {
                foreach (var item in nextItems) {
                    ListInfo.Add(item);
                }
            } finally {
                EndSelectionBatch(notifyIfChanged: false);
            }

            FileGroupingHelper.UpdateRelativeSizeBars(ListInfo);
            ApplyGrouping();
            ApplyNaturalSort(currentSortProperty, currentSortDirection);
            ApplyQuickFilter();
            itemsNum = nextItems.Count;
            UpdateSelectionCount();
            if (!IsTagCollectionMode && !IsSearchMode) {
                UpdateCurrentFolderName(path);
            }

            if (nextItems.Count == 0) {
                ShowEmptyState(LocalizationStrings.EmptyFolderTitle, LocalizationStrings.EmptyFolderSubtitle);
            } else {
                HideEmptyState();
            }

            if (!preserveState) {
                if (!ApplyPendingRevealOrMemory(path, preserveState: false)) {
                    ScrollViewer sv = FindVisualChild<ScrollViewer>(GetActiveListView());
                    sv?.ScrollToTop();
                    ScheduleVisibleThumbnailLoad(nextItems.Count, preserveScrollOffset: false);
                }
            } else {
                ApplyPendingRevealOrMemory(path, preserveState: true);
                ScheduleVisibleThumbnailLoad(nextItems.Count, preserveScrollOffset: true);
            }
        }

        private bool ApplyPendingRevealOrMemory(string path, bool preserveState) {
            ListView activeLv = GetActiveListView();

            // 1) Explicit pending selection (e.g., Up navigation child folder, Paste, New Folder/File, Reveal file)
            if (pendingRevealPaths != null && pendingRevealPaths.Count > 0) {
                var targetSet = new HashSet<string>(pendingRevealPaths.Select(p => p.TrimEnd('\\')), StringComparer.OrdinalIgnoreCase);
                bool startRename = pendingRevealStartRename;
                pendingRevealPaths = null;
                pendingRevealPath = null;
                pendingRevealStartRename = false;

                var matches = ListInfo.Where(i => targetSet.Contains(GetItemFullPath(i).TrimEnd('\\'))).ToList();
                if (matches.Count > 0) {
                    BeginSelectionBatch();
                    try {
                        foreach (MyStruct item in ListInfo) {
                            item.IsSelected = matches.Contains(item);
                        }
                    } finally {
                        EndSelectionBatch(notifyIfChanged: true);
                    }
                    MyStruct first = matches[0];
                    activeLv?.ScrollIntoView(first);
                    ScheduleVisibleThumbnailLoad(ListInfo.Count, preserveScrollOffset: true);
                    if (startRename && matches.Count == 1) {
                        Dispatcher.BeginInvoke(new Action(() => BeginInlineRename(first)), DispatcherPriority.Loaded);
                    } else {
                        FocusListItemContainer(activeLv, first);
                    }
                    return true;
                }
            } else if (!string.IsNullOrWhiteSpace(pendingRevealPath)) {
                string target = pendingRevealPath.TrimEnd('\\');
                bool startRename = pendingRevealStartRename;
                pendingRevealPath = null;
                pendingRevealStartRename = false;

                MyStruct match = ListInfo.FirstOrDefault(i =>
                    string.Equals(GetItemFullPath(i).TrimEnd('\\'), target, StringComparison.OrdinalIgnoreCase));
                if (match != null) {
                    BeginSelectionBatch();
                    try {
                        foreach (MyStruct item in ListInfo) {
                            item.IsSelected = item == match;
                        }
                    } finally {
                        EndSelectionBatch(notifyIfChanged: true);
                    }
                    activeLv?.ScrollIntoView(match);
                    ScheduleVisibleThumbnailLoad(ListInfo.Count, preserveScrollOffset: true);
                    if (startRename) {
                        Dispatcher.BeginInvoke(new Action(() => BeginInlineRename(match)), DispatcherPriority.Loaded);
                    } else {
                        FocusListItemContainer(activeLv, match);
                    }
                    return true;
                }
            }

            // 2) Restoring prior directory scroll offset & selection (on Back / Forward / revisit)
            if (!preserveState && !string.IsNullOrWhiteSpace(path) && directoryViewMemory.TryGetValue(path, out DirectoryViewState saved)) {
                MyStruct rememberedItem = !string.IsNullOrWhiteSpace(saved.SelectedPath)
                    ? ListInfo.FirstOrDefault(i => string.Equals(GetItemFullPath(i).TrimEnd('\\'), saved.SelectedPath.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    : null;

                if (rememberedItem != null) {
                    BeginSelectionBatch();
                    try {
                        foreach (MyStruct item in ListInfo) {
                            item.IsSelected = item == rememberedItem;
                        }
                    } finally {
                        EndSelectionBatch(notifyIfChanged: true);
                    }
                }

                double targetOffset = saved.VerticalOffset;
                Dispatcher.BeginInvoke(new Action(() => {
                    ScrollViewer sv = activeLv != null ? FindVisualChild<ScrollViewer>(activeLv) : null;
                    if (sv != null && targetOffset > 0) {
                        sv.ScrollToVerticalOffset(Math.Min(targetOffset, sv.ScrollableHeight));
                    } else if (rememberedItem != null) {
                        activeLv?.ScrollIntoView(rememberedItem);
                    }
                    ScheduleVisibleThumbnailLoad(ListInfo.Count, preserveScrollOffset: true);
                }), DispatcherPriority.Loaded);
                return true;
            }

            return false;
        }

        private static string ComputeRelativeSubpath(string fullPath, string flatBaseRoot, bool showParentSubpath) {
            if (string.IsNullOrWhiteSpace(fullPath)) return string.Empty;
            string parent = Path.GetDirectoryName(fullPath) ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(flatBaseRoot)) {
                string normRoot = flatBaseRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (parent.Length > normRoot.Length && parent.StartsWith(normRoot, StringComparison.OrdinalIgnoreCase)) {
                    return parent.Substring(normRoot.Length).TrimStart(Path.DirectorySeparatorChar);
                }
                return string.Empty;
            }
            return showParentSubpath ? parent : string.Empty;
        }

        public void RefreshFolderIcons() {
            foreach (MyStruct item in ListInfo) {
                if (item.IsDirectory) {
                    item.S0 = FolderIconFactory.GetFolderIcon(GetItemFullPath(item), item.TagColor);
                }
            }
            if (!string.IsNullOrWhiteSpace(pwd)) {
                BuildBreadcrumbs(pwd);
            }
            RebuildTabStrip();
            if (ViewMode == PaneViewMode.Columns && !string.IsNullOrWhiteSpace(pwd)) {
                MillerColumnsHost?.LoadPath(pwd, forceRebuild: true);
            }
        }

        private MyStruct CreateItemFromEntry(ExplorerItem entry) {
            long sizeVal = entry.IsDirectory ? -1 : (entry.SizeBytes ?? 0);
            FileTagColor tag = FileMetadataStore.Default.GetTag(entry.FullPath);
            string typeText = entry.IsDirectory
                ? LocalizationStrings.FolderType
                : (string.IsNullOrEmpty(entry.Extension) ? LocalizationStrings.FileType : entry.Extension);
            return new MyStruct {
                ThumbLoaded = entry.IsDirectory,
                ThumbLoading = false,
                IsDirectory = entry.IsDirectory,
                IsHidden = entry.IsHidden,
                ModifiedTime = entry.Modified,
                FullPath = entry.FullPath,
                TagColor = tag,
                S0 = entry.IsDirectory
                    ? FolderIconFactory.GetFolderIcon(entry.FullPath, tag)
                    : PlaceholderIconFactory.GetPlaceholder(typeText, false),
                X0 = entry.Name,
                X1 = entry.Modified?.ToString("yyyy-MM-dd HH:mm") ?? string.Empty,
                X2 = typeText,
                X3 = entry.IsDirectory ? new string[2] { string.Empty, string.Empty } : ByteToValue(entry.SizeBytes ?? 0),
                X4 = sizeVal,
                SizeDisplay = entry.IsDirectory ? "—" : FileOperationsService.FormatByteSize(sizeVal)
            };
        }

        private void UpdateItemFromEntry(MyStruct item, ExplorerItem entry) {
            string modifiedText = entry.Modified?.ToString("yyyy-MM-dd HH:mm") ?? string.Empty;
            string typeText = entry.IsDirectory
                ? LocalizationStrings.FolderType
                : (string.IsNullOrEmpty(entry.Extension) ? LocalizationStrings.FileType : entry.Extension);
            long sizeValue = entry.IsDirectory ? -1 : (entry.SizeBytes ?? 0);
            string[] sizeText = entry.IsDirectory ? new string[2] { string.Empty, string.Empty } : ByteToValue(entry.SizeBytes ?? 0);
            FileTagColor tag = FileMetadataStore.Default.GetTag(entry.FullPath);

            bool thumbnailStale = !string.Equals(item.FullPath, entry.FullPath, StringComparison.OrdinalIgnoreCase)
                || item.ModifiedTime != entry.Modified
                || !string.Equals(item.X2, typeText, StringComparison.Ordinal)
                || item.X4 != sizeValue
                || item.TagColor != tag;

            item.IsDirectory = entry.IsDirectory;
            item.IsHidden = entry.IsHidden;
            item.ModifiedTime = entry.Modified;
            item.FullPath = entry.FullPath;
            item.TagColor = tag;
            item.X0 = entry.Name;
            item.X1 = modifiedText;
            item.X2 = typeText;
            item.X3 = sizeText;
            item.X4 = sizeValue;
            item.SizeDisplay = entry.IsDirectory ? "—" : FileOperationsService.FormatByteSize(sizeValue);

            if (entry.IsDirectory) {
                item.S0 = FolderIconFactory.GetFolderIcon(entry.FullPath, tag);
                item.ThumbLoaded = true;
                item.ThumbLoading = false;
            } else if (thumbnailStale) {
                ResetThumbnailState(item);
            } else if (item.ThumbLoading) {
                item.ThumbLoading = false;
                item.ThumbRequestId = 0;
            }
        }

        private void EmitRelativeNavigationIfApplicable(string oldPath, string newPath) {
            if (string.IsNullOrWhiteSpace(oldPath) || string.IsNullOrWhiteSpace(newPath) || PathsEqual(oldPath, newPath)) {
                return;
            }
            string oldNorm = oldPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string newNorm = newPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            string newParent = GetParentPath(newNorm);
            if (!string.IsNullOrWhiteSpace(newParent) && PathsEqual(newParent, oldNorm)) {
                string childName = Path.GetFileName(newNorm);
                if (!string.IsNullOrWhiteSpace(childName)) {
                    RelativeNavigationOccurred?.Invoke(this, new PaneNavigationStepEventArgs {
                        OldPath = oldPath,
                        NewPath = newPath,
                        EnteredChildName = childName
                    });
                }
                return;
            }

            string oldParent = GetParentPath(oldNorm);
            if (!string.IsNullOrWhiteSpace(oldParent) && PathsEqual(oldParent, newNorm)) {
                RelativeNavigationOccurred?.Invoke(this, new PaneNavigationStepEventArgs {
                    OldPath = oldPath,
                    NewPath = newPath,
                    MovedUp = true
                });
            }
        }

        private void UpdateCurrentFolderName(string path) {
            string normalized = NormalizeDirectoryPath(path);
            string folder = Path.GetFileName(normalized.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            CurrentFolder = string.IsNullOrWhiteSpace(folder) ? normalized : folder;
        }

        private void ScheduleVisibleThumbnailLoad(int itemCount, bool preserveScrollOffset = false) {
            if (itemCount <= 0) {
                return;
            }

            if (!preserveScrollOffset) {
                offsetScroll = 0;
            }
            if (timer.IsEnabled) {
                timer.Stop();
            }
            timer.Start();
        }

        // FileSystemWatcher
        private void StartDirectoryWatcher(string path) {
            StopDirectoryWatcher();

            if (IsSearchMode) {
                return;
            }

            string normalized = NormalizeDirectoryPath(path);
            if (string.IsNullOrWhiteSpace(normalized) || !Directory.Exists(normalized)) {
                return;
            }

            try {
                directoryWatcher = new FileSystemWatcher(normalized) {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.FileName |
                                   NotifyFilters.DirectoryName |
                                   NotifyFilters.LastWrite |
                                   NotifyFilters.Size |
                                   NotifyFilters.Attributes |
                                   NotifyFilters.CreationTime,
                    InternalBufferSize = 64 * 1024
                };
                directoryWatcher.Created += DirectoryWatcher_Changed;
                directoryWatcher.Deleted += DirectoryWatcher_Changed;
                directoryWatcher.Changed += DirectoryWatcher_Changed;
                directoryWatcher.Renamed += DirectoryWatcher_Changed;
                directoryWatcher.Error += DirectoryWatcher_Error;
                watchedDirectory = normalized;
                directoryWatcher.EnableRaisingEvents = true;
            } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException) {
                Debug.WriteLine($"StartDirectoryWatcher failed: {ex.Message}");
                StopDirectoryWatcher();
            }
        }

        private void StopDirectoryWatcher() {
            directoryRefreshTimer.Stop();
            directoryCompensationRefreshTimer.Stop();
            watchedDirectory = string.Empty;

            if (directoryWatcher == null) {
                return;
            }

            try {
                directoryWatcher.EnableRaisingEvents = false;
                directoryWatcher.Created -= DirectoryWatcher_Changed;
                directoryWatcher.Deleted -= DirectoryWatcher_Changed;
                directoryWatcher.Changed -= DirectoryWatcher_Changed;
                directoryWatcher.Renamed -= DirectoryWatcher_Changed;
                directoryWatcher.Error -= DirectoryWatcher_Error;
                directoryWatcher.Dispose();
            } catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException) {
                Debug.WriteLine($"StopDirectoryWatcher failed: {ex.Message}");
            } finally {
                directoryWatcher = null;
            }
        }

        private void DirectoryWatcher_Changed(object sender, FileSystemEventArgs e) {
            ScheduleDirectoryRefresh();
        }

        private void DirectoryWatcher_Error(object sender, ErrorEventArgs e) {
            Debug.WriteLine($"Directory watcher error: {e.GetException()?.Message}");
            ScheduleDirectoryRefresh();
        }

        private void ScheduleDirectoryRefresh() {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) {
                return;
            }

            Dispatcher.BeginInvoke(new Action(() => {
                if (IsSearchMode || string.IsNullOrWhiteSpace(watchedDirectory)) {
                    return;
                }

                directoryRefreshTimer.Stop();
                directoryRefreshTimer.Start();

                directoryCompensationRefreshTimer.Stop();
                directoryCompensationRefreshTimer.Start();
            }), DispatcherPriority.Background);
        }

        private void DirectoryRefreshTimer_Tick(object sender, EventArgs e) {
            directoryRefreshTimer.Stop();
            RefreshCurrentDirectoryFromBackend();
        }

        private void DirectoryCompensationRefreshTimer_Tick(object sender, EventArgs e) {
            directoryCompensationRefreshTimer.Stop();
            RefreshCurrentDirectoryFromBackend();
        }

        private async void RefreshCurrentDirectoryFromBackend() {
            if (IsSearchMode) {
                return;
            }

            // Never tear down item containers while user is actively typing an inline rename.
            if (renamingItem != null) {
                directoryRefreshTimer.Stop();
                directoryRefreshTimer.Start();
                return;
            }

            string path = string.IsNullOrWhiteSpace(watchedDirectory) ? pwd : watchedDirectory;
            path = NormalizeDirectoryPath(path);
            if (string.IsNullOrWhiteSpace(path)) {
                return;
            }

            if (!Directory.Exists(path)) {
                CancelContentLoad();
                StopDirectoryWatcher();
                ResetThumbnailScheduling();
                ClearListInfoItems();
                itemsNum = 0;
                UpdateSelectionCount();
                ShowEmptyState(LocalizationStrings.AccessDeniedTitle, path);
                return;
            }

            long generation;
            CancellationToken cancellationToken = BeginContentLoad(out generation);
            try {
                var entries = await ExplorerBackend.Default.BrowseAsync(
                    path,
                    cancellationToken: cancellationToken,
                    includeHidden: ShowHiddenFiles);

                if (!IsCurrentContentLoad(generation, cancellationToken) || IsSearchMode) {
                    return;
                }

                ApplyDirectoryEntries(path, entries.ToList(), preserveState: true);
                RefreshDriveUsageCacheAsync(path);
            } catch (OperationCanceledException) {
            } catch (Exception ex) {
                Debug.WriteLine($"RefreshCurrentDirectoryFromBackend failed: {ex.Message}");
            }
        }

        private BitmapImage LoadBitmapFromPackUri(string relativePath, int decodeWidth) {
            try {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.DecodePixelWidth = decodeWidth;
                bitmap.UriSource = new Uri($"pack://application:,,,/{relativePath}", UriKind.Absolute);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            } catch {
                return null;
            }
        }

        private static string GetParentPath(string path) {
            if (string.IsNullOrWhiteSpace(path)) {
                return string.Empty;
            }

            string normalized = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (normalized.Length == 2 && normalized[1] == ':') {
                return string.Empty;
            }

            string parent = Path.GetDirectoryName(normalized);
            return string.IsNullOrWhiteSpace(parent) ? string.Empty : parent;
        }

        private static List<string> BuildBreadcrumbPaths(string path) {
            var paths = new List<string>();
            if (string.IsNullOrWhiteSpace(path)) {
                return paths;
            }

            string normalized = NormalizeDirectoryPath(path);
            string root = Path.GetPathRoot(normalized);
            if (string.IsNullOrWhiteSpace(root)) {
                paths.Add(normalized);
                return paths;
            }

            paths.Add(root);
            string remaining = normalized.Substring(root.Length)
                .Trim(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.IsNullOrEmpty(remaining)) {
                return paths;
            }

            string current = root;
            foreach (string part in remaining.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries)) {
                current = Path.Combine(current, part);
                paths.Add(current);
            }

            return paths;
        }

        private static List<string> BuildBreadcrumbLabels(string path) {
            List<string> paths = BuildBreadcrumbPaths(path);
            var labels = new List<string>(paths.Count);
            for (int i = 0; i < paths.Count; i++) {
                if (i == 0) {
                    labels.Add(paths[i].TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                } else {
                    string name = Path.GetFileName(paths[i].TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    labels.Add(string.IsNullOrWhiteSpace(name) ? paths[i] : name);
                }
            }
            return labels;
        }

        private string GetItemFullPath(MyStruct item) {
            if (item == null) {
                return string.Empty;
            }
            if (!string.IsNullOrWhiteSpace(item.FullPath)) {
                return item.FullPath;
            }
            if (Path.IsPathRooted(item.X0)) {
                return item.X0;
            }
            if (string.IsNullOrWhiteSpace(pwd)) {
                return item.X0;
            }
            return Path.Combine(pwd, item.X0);
        }

        private static string[] ByteToValue(long number) {
            string[] sizeSeg = new string[2];
            double last = 1;
            string[] suffixes = { " B", " KB", " MB", " GB", " TB", " PB" };
            for (int i = 0; i < suffixes.Length; i++) {
                double current = Math.Pow(1024, i + 1);
                double temp = number / current;
                if (temp < 1) {
                    sizeSeg[0] = (number / last).ToString("n2");
                    sizeSeg[1] = suffixes[i];
                    return sizeSeg;
                }
                last = current;
            }
            return sizeSeg;
        }

        private void PwdBarClick(object sender, MouseButtonEventArgs e) {
            e.Handled = true;
            CloseInlineBreadcrumbPopup();
            if (sender is FrameworkElement fe && fe.Tag is string targetPath) {
                if (PathsEqual(pwd, targetPath)) {
                    return;
                }
                ChangeDirectory(targetPath);
            }
        }

        private void PathUnfold(object sender, MouseButtonEventArgs e) {
            e.Handled = true;
            CloseInlineBreadcrumbPopup();
            if (!(sender is FrameworkElement clickObject) || !(clickObject.Tag is string parentPath)) {
                return;
            }

            Point point = clickObject.TranslatePoint(new Point(0, 0), WorkSpace);
            var subDirs = ExplorerBackend.Default.Browse(parentPath, includeHidden: ShowHiddenFiles)
                .Where(dir => dir.IsDirectory)
                .OrderBy(dir => dir.Name, NaturalStringComparer.Instance)
                .ToArray();

            if (subDirs.Length == 0) {
                return;
            }

            var popupContainer = new Grid {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top
            };

            var popupBorder = new SquircleBorder {
                Background = palette.MenuBackground,
                BorderBrush = palette.MenuBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = 15.0,
                Padding = new Thickness(5),
                MinWidth = 190,
                MaxWidth = 250,
                Effect = new DropShadowEffect {
                    Color = Colors.Black,
                    Opacity = 0.22,
                    BlurRadius = 14,
                    ShadowDepth = 4,
                    Direction = 270
                }
            };

            var scrollViewer = new ScrollViewer {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                MaxHeight = 240
            };

            var sublistPanel = new StackPanel { Orientation = Orientation.Vertical };

            SquircleBorder currentBranchItem = null;
            foreach (var dir in subDirs) {
                string dirNorm = dir.FullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                bool isCurrentBranch = PathsEqual(pwd, dir.FullPath)
                    || pwd.StartsWith(dirNorm + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

                var rowContent = new StackPanel {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center
                };

                var iconImg = new Image {
                    VerticalAlignment = VerticalAlignment.Center,
                    Height = 22,
                    Width = 22,
                    Margin = new Thickness(3, 0, 7, 0),
                    Source = FolderIconFactory.GetFolderIcon(dir.FullPath, FileMetadataStore.Default.GetTag(dir.FullPath), 64)
                };
                RenderOptions.SetBitmapScalingMode(iconImg, BitmapScalingMode.HighQuality);

                var labelText = new TextBlock {
                    Text = dir.Name,
                    FontSize = 15,
                    FontWeight = isCurrentBranch ? FontWeights.SemiBold : FontWeights.Normal,
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = 185,
                    Foreground = isCurrentBranch ? palette.ListSelectedText : palette.PrimaryText
                };

                rowContent.Children.Add(iconImg);
                rowContent.Children.Add(labelText);

                var itemBorder = new SquircleBorder {
                    Height = 33,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    CornerRadius = 12.5,
                    Padding = new Thickness(7, 0, 10, 0),
                    Margin = new Thickness(0, 1, 0, 1),
                    Tag = dir.FullPath,
                    Child = rowContent,
                    Cursor = Cursors.Hand
                };

                if (isCurrentBranch) {
                    itemBorder.Background = palette.ListSelectedBackground;
                    currentBranchItem = itemBorder;
                } else {
                    ApplyBreadcrumbHoverStyle(itemBorder, palette.ControlHoverBackground, palette.MenuBorder);
                }

                itemBorder.PreviewMouseLeftButtonDown += PwdBarClick;
                sublistPanel.Children.Add(itemBorder);
            }

            if (currentBranchItem != null) {
                currentBranchItem.Loaded += (_, __) => currentBranchItem.BringIntoView();
            }

            scrollViewer.Content = sublistPanel;
            popupBorder.Child = scrollViewer;
            popupContainer.Children.Add(popupBorder);

            popupContainer.SizeChanged += (_, __) => {
                if (popupContainer.ActualWidth <= 0 || popupContainer.ActualHeight <= 0) return;
                double left = Math.Max(6, Math.Min(WorkSpace.ActualWidth - popupContainer.ActualWidth - 6, point.X - 12));
                double top = Math.Max(6, point.Y - popupContainer.ActualHeight - 4);
                popupContainer.Margin = new Thickness(left, top, 0, 0);
            };

            Panel.SetZIndex(popupContainer, 50);
            WorkSpace.Children.Add(popupContainer);
            isSublistExist = popupContainer;
        }

        private void Item_MouseDoubleClickForListView(object sender, MouseButtonEventArgs e) {
            if (e.ClickCount != 2) {
                return;
            }

            MyStruct item = null;
            if (sender is ListViewItem temp) {
                item = temp.DataContext as MyStruct;
            } else if (sender is Grid grid) {
                item = grid.DataContext as MyStruct;
            }

            if (item != null) {
                e.Handled = true;
                ActivateItem(item);
            }
        }

        public string Window_Corner(double height, double width, double radius, double bias) {
            return SquircleGeometry.BuildPathData(height, width, radius, bias);
        }

        private void OnPropertyChanged(string propertyName) {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
