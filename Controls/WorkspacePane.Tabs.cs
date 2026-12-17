using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using WinFinder.Backend;
using WinFinder.Utilities;

namespace WinFinder.Controls {
    public partial class WorkspacePane {
        private sealed class PaneTabState {
            public string Id { get; } = Guid.NewGuid().ToString("N");
            public string Path { get; set; } = string.Empty;
            public string Title { get; set; } = string.Empty;
            public NavigationHistory History { get; } = new NavigationHistory();
            public bool IsFlatView { get; set; }
            public bool IsLocked { get; set; }
            public FileTagColor ActiveTagCollection { get; set; } = FileTagColor.None;
        }

        private readonly List<PaneTabState> tabs = new List<PaneTabState>();
        private readonly Stack<string> closedTabHistory = new Stack<string>();
        private int activeTabIndex = -1;
        private bool isFlatViewMode;
        private FileTagColor activeTagCollection = FileTagColor.None;
        private string quickFilterText = string.Empty;
        private List<string> pendingRestoreTabs;
        private int pendingRestoreActiveIndex;

        public bool CanReopenClosedTab => closedTabHistory.Count > 0;

        public bool IsFlatViewMode {
            get => isFlatViewMode;
            private set {
                if (isFlatViewMode != value) {
                    isFlatViewMode = value;
                    OnPropertyChanged(nameof(IsFlatViewMode));
                    UpdateModeChipsVisibility();
                }
            }
        }

        public FileTagColor ActiveTagCollection {
            get => activeTagCollection;
            private set {
                if (activeTagCollection != value) {
                    activeTagCollection = value;
                    OnPropertyChanged(nameof(ActiveTagCollection));
                    UpdateModeChipsVisibility();
                }
            }
        }

        public bool IsTagCollectionMode => activeTagCollection != FileTagColor.None;
        public int TabCount => tabs.Count;

        private PaneTabState ActiveTab => (activeTabIndex >= 0 && activeTabIndex < tabs.Count) ? tabs[activeTabIndex] : null;

        public void SetInitialTabs(IReadOnlyList<string> tabPaths, int savedActiveIndex) {
            if (tabPaths == null || tabPaths.Count == 0) {
                return;
            }
            pendingRestoreTabs = tabPaths.Where(p => !string.IsNullOrWhiteSpace(p) && Directory.Exists(p)).ToList();
            pendingRestoreActiveIndex = savedActiveIndex;
        }

        public List<string> GetTabPaths(out int currentActiveIndex) {
            SyncCurrentStateToActiveTab();
            currentActiveIndex = Math.Max(0, activeTabIndex);
            return tabs
                .Select(t => t.Path)
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .ToList();
        }

        private void InitializeTabsOnLoad() {
            tabs.Clear();
            activeTabIndex = -1;

            if (pendingRestoreTabs != null && pendingRestoreTabs.Count > 0) {
                foreach (string p in pendingRestoreTabs) {
                    tabs.Add(CreateTabState(p));
                }
                pendingRestoreTabs = null;
                int targetIndex = Math.Max(0, Math.Min(tabs.Count - 1, pendingRestoreActiveIndex));
                SwitchToTab(targetIndex);
                return;
            }

            string startPath = (!string.IsNullOrWhiteSpace(initialPath) && Directory.Exists(initialPath))
                ? initialPath
                : pwd;
            tabs.Add(CreateTabState(startPath));
            SwitchToTab(0);
        }

        private PaneTabState CreateTabState(string path) {
            string normalized = NormalizeDirectoryPath(path);
            return new PaneTabState {
                Path = normalized,
                Title = GetDisplayFolderTitle(normalized)
            };
        }

        private static string GetDisplayFolderTitle(string path) {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            string name = System.IO.Path.GetFileName(path.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar));
            return string.IsNullOrWhiteSpace(name) ? path : name;
        }

        public void OpenNewTab(string path = null, bool activate = true) {
            string targetPath = !string.IsNullOrWhiteSpace(path) && Directory.Exists(path)
                ? path
                : (string.IsNullOrWhiteSpace(pwd) ? GetDefaultStartPath() : pwd);

            SyncCurrentStateToActiveTab();
            var tab = CreateTabState(targetPath);
            int insertIndex = activeTabIndex >= 0 ? activeTabIndex + 1 : tabs.Count;
            tabs.Insert(insertIndex, tab);

            if (activate) {
                SwitchToTab(insertIndex);
            } else {
                RebuildTabStrip();
            }
        }

        public void RestoreTabPaths(IReadOnlyList<string> tabPaths) {
            if (tabPaths == null || tabPaths.Count == 0) return;
            var valid = tabPaths.Where(p => !string.IsNullOrWhiteSpace(p) && Directory.Exists(p)).ToList();
            if (valid.Count == 0) return;

            tabs.Clear();
            activeTabIndex = -1;
            foreach (string p in valid) {
                tabs.Add(CreateTabState(p));
            }
            SwitchToTab(0);
        }

        private void PushClosedTab(string path) {
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;
            closedTabHistory.Push(path);
            if (closedTabHistory.Count > 20) {
                var trimmed = closedTabHistory.Take(20).Reverse().ToList();
                closedTabHistory.Clear();
                foreach (string p in trimmed) closedTabHistory.Push(p);
            }
        }

        public bool ReopenLastClosedTab() {
            while (closedTabHistory.Count > 0) {
                string path = closedTabHistory.Pop();
                if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path)) {
                    OpenNewTab(path, activate: true);
                    RaiseToast(LocalizationStrings.ToastTabReopened(GetDisplayFolderTitle(path)), isError: false);
                    return true;
                }
            }
            return false;
        }

        public void SwitchToTabIndex(int oneBasedIndex) {
            if (tabs.Count == 0 || oneBasedIndex < 1) return;
            int idx = oneBasedIndex == 9 ? tabs.Count - 1 : Math.Min(tabs.Count - 1, oneBasedIndex - 1);
            if (idx != activeTabIndex) {
                SwitchToTab(idx);
            }
        }

        public void CloseTab(int index, bool forceLocked = false) {
            if (tabs.Count <= 1 || index < 0 || index >= tabs.Count) {
                return;
            }
            if (!forceLocked && tabs[index].IsLocked) {
                return;
            }

            if (index == activeTabIndex) {
                SyncCurrentStateToActiveTab();
            }
            PushClosedTab(tabs[index].Path);
            tabs.RemoveAt(index);
            int nextIndex = activeTabIndex;
            if (index < activeTabIndex) {
                nextIndex = activeTabIndex - 1;
            } else if (index == activeTabIndex) {
                nextIndex = Math.Min(index, tabs.Count - 1);
                activeTabIndex = -1;
            }

            SwitchToTab(Math.Max(0, Math.Min(tabs.Count - 1, nextIndex)));
        }

        public void CloseActiveTab() {
            if (tabs.Count > 1) {
                CloseTab(activeTabIndex);
            }
        }

        public void DuplicateTab(int index) {
            if (index < 0 || index >= tabs.Count) return;
            SyncCurrentStateToActiveTab();
            PaneTabState source = tabs[index];
            var clone = CreateTabState(source.Path);
            int insertIdx = index + 1;
            tabs.Insert(insertIdx, clone);
            SwitchToTab(insertIdx);
        }

        public void ToggleTabLock(int index) {
            if (index < 0 || index >= tabs.Count) return;
            tabs[index].IsLocked = !tabs[index].IsLocked;
            RebuildTabStrip();
        }

        public void CloseOtherTabs(int keepIndex) {
            if (keepIndex < 0 || keepIndex >= tabs.Count) return;
            SyncCurrentStateToActiveTab();
            PaneTabState kept = tabs[keepIndex];
            for (int i = tabs.Count - 1; i >= 0; i--) {
                if (i != keepIndex && !tabs[i].IsLocked) {
                    PushClosedTab(tabs[i].Path);
                    tabs.RemoveAt(i);
                }
            }
            int newIdx = tabs.IndexOf(kept);
            activeTabIndex = -1;
            SwitchToTab(Math.Max(0, newIdx));
        }

        public void CloseTabsToRight(int pivotIndex) {
            if (pivotIndex < 0 || pivotIndex >= tabs.Count - 1) return;
            SyncCurrentStateToActiveTab();
            for (int i = tabs.Count - 1; i > pivotIndex; i--) {
                if (!tabs[i].IsLocked) {
                    PushClosedTab(tabs[i].Path);
                    tabs.RemoveAt(i);
                }
            }
            int targetIdx = Math.Min(activeTabIndex, tabs.Count - 1);
            activeTabIndex = -1;
            SwitchToTab(Math.Max(0, targetIdx));
        }

        public void SwitchTabRelative(int delta) {
            if (tabs.Count <= 1) return;
            int next = (activeTabIndex + delta) % tabs.Count;
            if (next < 0) next += tabs.Count;
            SwitchToTab(next);
        }

        private void SwitchToTab(int index) {
            if (index < 0 || index >= tabs.Count) return;

            if (activeTabIndex >= 0 && activeTabIndex < tabs.Count && activeTabIndex != index) {
                SyncCurrentStateToActiveTab();
            }

            activeTabIndex = index;
            PaneTabState tab = tabs[activeTabIndex];
            history = tab.History;
            RebuildTabStrip();

            if (tab.ActiveTagCollection != FileTagColor.None) {
                ShowTagCollection(tab.ActiveTagCollection);
            } else if (tab.IsFlatView) {
                pwd = tab.Path;
                EnterFlatViewInternal(tab.Path);
            } else {
                ChangeDirectory(tab.Path, recordHistory: string.IsNullOrWhiteSpace(tab.History.Current));
            }
        }

        private void SyncCurrentStateToActiveTab() {
            PaneTabState tab = ActiveTab;
            if (tab == null) return;

            tab.Path = pwd;
            tab.IsFlatView = isFlatViewMode;
            tab.ActiveTagCollection = activeTagCollection;
            tab.Title = IsTagCollectionMode
                ? LocalizationStrings.TagCollectionTitle(FileTagPalette.GetDisplayName(activeTagCollection))
                : (IsSearchMode ? CurrentFolder : GetDisplayFolderTitle(pwd));
        }

        private void UpdateActiveTabLabel() {
            SyncCurrentStateToActiveTab();
            RebuildTabStrip();
        }

        private void RebuildTabStrip() {
            if (TabsPanel == null) return;

            TabsPanel.Children.Clear();
            bool showCloseButtons = tabs.Count > 1;

            for (int i = 0; i < tabs.Count; i++) {
                int tabIndex = i;
                PaneTabState tab = tabs[i];
                bool isCurrent = i == activeTabIndex;

                var tabPill = new SquircleBorder {
                    Height = 30,
                    MinWidth = 88,
                    MaxWidth = 195,
                    CornerRadius = 11.5,
                    Margin = new Thickness(0, 0, 5, 0),
                    Padding = new Thickness(11, 0, showCloseButtons ? 6 : 11, 0),
                    Background = isCurrent ? palette.ControlBackground : Brushes.Transparent,
                    BorderBrush = isCurrent ? palette.ControlBorder : Brushes.Transparent,
                    BorderThickness = new Thickness(isCurrent ? 1 : 0),
                    Cursor = Cursors.Hand,
                    ToolTip = tab.Path
                };

                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                // Leading indicator: Lock badge / Tag dot / Flat icon / Miniature squircle folder icon
                if (tab.IsLocked) {
                    var lockGlyph = new System.Windows.Shapes.Path {
                        Data = Geometry.Parse("M 3,6.5 H 11 V 12.5 H 3 Z M 4.5,6.5 V 4.8 C 4.5,3.2 5.6,2.2 7,2.2 C 8.4,2.2 9.5,3.2 9.5,4.8 V 6.5"),
                        Stroke = palette.AccentBrush,
                        StrokeThickness = 1.3,
                        StrokeLineJoin = PenLineJoin.Round,
                        Width = 14,
                        Height = 14,
                        Margin = new Thickness(0, 0, 5, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Grid.SetColumn(lockGlyph, 0);
                    row.Children.Add(lockGlyph);
                } else if (tab.ActiveTagCollection != FileTagColor.None) {
                    var tagDot = new Ellipse {
                        Width = 8,
                        Height = 8,
                        Margin = new Thickness(0, 0, 6, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(FileTagPalette.GetHex(tab.ActiveTagCollection)))
                    };
                    Grid.SetColumn(tagDot, 0);
                    row.Children.Add(tagDot);
                } else if (tab.IsFlatView) {
                    var flatDot = new TextBlock {
                        Text = "≡",
                        FontSize = 12,
                        FontWeight = FontWeights.Bold,
                        Foreground = palette.AccentBrush,
                        Margin = new Thickness(0, 0, 5, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Grid.SetColumn(flatDot, 0);
                    row.Children.Add(flatDot);
                } else if (!string.IsNullOrWhiteSpace(tab.Path)) {
                    var tabFolderIcon = new Image {
                        Width = 16,
                        Height = 16,
                        Margin = new Thickness(0, 0, 6, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Source = FolderIconFactory.GetFolderIcon(tab.Path, FileMetadataStore.Default.GetTag(tab.Path), 48)
                    };
                    RenderOptions.SetBitmapScalingMode(tabFolderIcon, BitmapScalingMode.HighQuality);
                    Grid.SetColumn(tabFolderIcon, 0);
                    row.Children.Add(tabFolderIcon);
                }

                var label = new TextBlock {
                    Text = string.IsNullOrWhiteSpace(tab.Title) ? GetDisplayFolderTitle(tab.Path) : tab.Title,
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 14,
                    FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = isCurrent ? palette.PrimaryText : palette.SecondaryText,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(label, 1);
                row.Children.Add(label);

                if (showCloseButtons && !tab.IsLocked) {
                    var closeBtn = new Button {
                        Width = 18,
                        Height = 18,
                        Margin = new Thickness(6, 0, 0, 0),
                        Background = Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        FocusVisualStyle = null,
                        Cursor = Cursors.Hand,
                        ToolTip = LocalizationStrings.TooltipCloseTab,
                        Content = new TextBlock {
                            Text = "×",
                            FontSize = 13.5,
                            Foreground = palette.MutedText,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(0, -1, 0, 0)
                        }
                    };
                    var btnTpl = new ControlTemplate(typeof(Button));
                    var bgFactory = new FrameworkElementFactory(typeof(SquircleBorder));
                    bgFactory.Name = "CloseTabBg";
                    bgFactory.SetValue(SquircleBorder.CornerRadiusProperty, 7.0);
                    bgFactory.SetValue(SquircleBorder.BackgroundProperty, Brushes.Transparent);
                    var cp = new FrameworkElementFactory(typeof(ContentPresenter));
                    cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
                    cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
                    bgFactory.AppendChild(cp);
                    btnTpl.VisualTree = bgFactory;
                    var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
                    hover.Setters.Add(new Setter(SquircleBorder.BackgroundProperty, palette.ControlHoverBackground, "CloseTabBg"));
                    btnTpl.Triggers.Add(hover);
                    closeBtn.Template = btnTpl;
                    closeBtn.Click += (s, ev) => {
                        ev.Handled = true;
                        CloseTab(tabIndex);
                    };
                    Grid.SetColumn(closeBtn, 2);
                    row.Children.Add(closeBtn);
                }

                tabPill.Child = row;
                tabPill.AllowDrop = true;
                string tabTargetPath = tab.Path;
                tabPill.DragOver += (_, ev) => {
                    if (ev.Data.GetDataPresent(DataFormats.FileDrop) && !string.IsNullOrWhiteSpace(tabTargetPath) && Directory.Exists(tabTargetPath)) {
                        string[] dropped = ev.Data.GetData(DataFormats.FileDrop) as string[];
                        if (CanDropPathsOntoDirectory(dropped, tabTargetPath, ev.KeyStates, out bool isCopy)) {
                            ev.Effects = isCopy ? DragDropEffects.Copy : DragDropEffects.Move;
                            tabPill.Background = palette.DropTargetBackground;
                            tabPill.BorderBrush = palette.AccentBrush;
                            tabPill.BorderThickness = new Thickness(1.25);
                            ev.Handled = true;
                            return;
                        }
                    }
                    ev.Effects = DragDropEffects.None;
                    ev.Handled = true;
                };
                tabPill.DragLeave += (_, __) => {
                    tabPill.Background = tabIndex == activeTabIndex ? palette.ControlBackground : Brushes.Transparent;
                    tabPill.BorderBrush = tabIndex == activeTabIndex ? palette.ControlBorder : Brushes.Transparent;
                    tabPill.BorderThickness = new Thickness(tabIndex == activeTabIndex ? 1 : 0);
                };
                tabPill.Drop += (_, ev) => {
                    tabPill.Background = tabIndex == activeTabIndex ? palette.ControlBackground : Brushes.Transparent;
                    tabPill.BorderBrush = tabIndex == activeTabIndex ? palette.ControlBorder : Brushes.Transparent;
                    tabPill.BorderThickness = new Thickness(tabIndex == activeTabIndex ? 1 : 0);
                    if (ev.Data.GetDataPresent(DataFormats.FileDrop) && !string.IsNullOrWhiteSpace(tabTargetPath) && Directory.Exists(tabTargetPath)) {
                        string[] dropped = ev.Data.GetData(DataFormats.FileDrop) as string[];
                        if (CanDropPathsOntoDirectory(dropped, tabTargetPath, ev.KeyStates, out bool isCopy)) {
                            ev.Handled = true;
                            DispatchFileTransfer(dropped, tabTargetPath, move: !isCopy);
                        }
                    }
                };
                tabPill.MouseEnter += (_, __) => {
                    if (tabIndex != activeTabIndex) {
                        tabPill.Background = palette.ControlHoverBackground;
                    }
                };
                tabPill.MouseLeave += (_, __) => {
                    if (tabIndex != activeTabIndex) {
                        tabPill.Background = Brushes.Transparent;
                    }
                };
                tabPill.MouseDown += (_, ev) => {
                    PaneActivated?.Invoke(this, EventArgs.Empty);
                    if (ev.ChangedButton == MouseButton.Middle && tabs.Count > 1 && !tab.IsLocked) {
                        ev.Handled = true;
                        CloseTab(tabIndex);
                    } else if (ev.ChangedButton == MouseButton.Left && tabIndex != activeTabIndex) {
                        ev.Handled = true;
                        SwitchToTab(tabIndex);
                    }
                };

                var tabCtx = new ContextMenu();
                var dupItem = new MenuItem { Header = LocalizationStrings.TabMenuDuplicate };
                dupItem.Click += (_, __) => DuplicateTab(tabIndex);
                tabCtx.Items.Add(dupItem);

                var lockItem = new MenuItem { Header = tab.IsLocked ? LocalizationStrings.TabMenuUnlock : LocalizationStrings.TabMenuLock };
                lockItem.Click += (_, __) => ToggleTabLock(tabIndex);
                tabCtx.Items.Add(lockItem);

                if (CanReopenClosedTab) {
                    var reopenItem = new MenuItem { Header = LocalizationStrings.TabMenuReopenClosed, InputGestureText = "Ctrl+Shift+T" };
                    reopenItem.Click += (_, __) => ReopenLastClosedTab();
                    tabCtx.Items.Add(reopenItem);
                }

                if (tabs.Count > 1) {
                    tabCtx.Items.Add(new Separator());
                    var closeOthers = new MenuItem { Header = LocalizationStrings.TabMenuCloseOthers };
                    closeOthers.Click += (_, __) => CloseOtherTabs(tabIndex);
                    tabCtx.Items.Add(closeOthers);

                    if (tabIndex < tabs.Count - 1) {
                        var closeRight = new MenuItem { Header = LocalizationStrings.TabMenuCloseRight };
                        closeRight.Click += (_, __) => CloseTabsToRight(tabIndex);
                        tabCtx.Items.Add(closeRight);
                    }
                }

                tabCtx.Items.Add(new Separator());
                var saveWsItem = new MenuItem { Header = LocalizationStrings.MenuSaveWorkspace };
                saveWsItem.Click += (_, __) => SaveWorkspaceRequested?.Invoke(this, EventArgs.Empty);
                tabCtx.Items.Add(saveWsItem);
                tabPill.ContextMenu = tabCtx;

                TabsPanel.Children.Add(tabPill);
            }
        }

        private void AddTabButton_Click(object sender, RoutedEventArgs e) {
            PaneActivated?.Invoke(this, EventArgs.Empty);
            OpenNewTab();
        }

        private void TabBarBackground_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
            if (e.ClickCount != 2) return;
            DependencyObject src = e.OriginalSource as DependencyObject;
            // Only open a new tab if double-clicking empty space outside existing tab pills.
            if (FindAncestor<SquircleBorder>(src) == null) {
                PaneActivated?.Invoke(this, EventArgs.Empty);
                OpenNewTab();
                e.Handled = true;
            }
        }

        // Flat View (Directory Opus Pro-inspired recursive flatten)
        public void ToggleFlatView() {
            if (IsFlatViewMode) {
                ExitFlatView();
            } else {
                EnterFlatViewInternal(pwd);
            }
        }

        public void ExitFlatView() {
            if (!IsFlatViewMode) return;
            IsFlatViewMode = false;
            ChangeDirectory(pwd, recordHistory: false);
        }

        private async void EnterFlatViewInternal(string rootPath) {
            rootPath = NormalizeDirectoryPath(rootPath);
            if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath)) {
                return;
            }

            long generation;
            var ct = BeginContentLoad(out generation);
            ResetThumbnailScheduling();

            IsSearchMode = false;
            SearchQuery = string.Empty;
            ActiveTagCollection = FileTagColor.None;
            IsFlatViewMode = true;
            ApplyViewModeVisuals();
            StopDirectoryWatcher();
            CloseInlineBreadcrumbPopup();

            pwd = rootPath;
            UpdateCurrentFolderName(rootPath);
            BuildBreadcrumbs(rootPath);
            UpdateActiveTabLabel();
            ShowEmptyState(LocalizationStrings.FlatViewLoading, rootPath);

            try {
                var entries = await ExplorerBackend.Default.BrowseFlatAsync(
                    rootPath,
                    maxResults: 4000,
                    cancellationToken: ct,
                    includeHidden: ShowHiddenFiles);

                if (!IsCurrentContentLoad(generation, ct) || !IsFlatViewMode) {
                    return;
                }

                ApplyDirectoryEntries(rootPath, entries, preserveState: false, flatBaseRoot: rootPath);
                UpdateModeChipsVisibility();
            } catch (OperationCanceledException) {
            } catch (Exception ex) {
                if (IsCurrentContentLoad(generation, ct)) {
                    ShowEmptyState(LocalizationStrings.AccessDeniedTitle, ex.Message);
                }
            }
        }

        private void ExitFlatViewButton_Click(object sender, RoutedEventArgs e) {
            ExitFlatView();
        }

        // Color Tag Collection View (Finder Tags / DOpus File Collections)
        public async void ShowTagCollection(FileTagColor tag) {
            if (tag == FileTagColor.None) {
                ExitTagCollection();
                return;
            }

            long generation;
            var ct = BeginContentLoad(out generation);
            ResetThumbnailScheduling();

            IsSearchMode = false;
            SearchQuery = string.Empty;
            IsFlatViewMode = false;
            ActiveTagCollection = tag;
            ApplyViewModeVisuals();
            StopDirectoryWatcher();
            EndPathEdit();
            CloseInlineBreadcrumbPopup();

            string tagTitle = LocalizationStrings.TagCollectionTitle(FileTagPalette.GetDisplayName(tag));
            CurrentFolder = tagTitle;
            UpdateActiveTabLabel();
            UpdateTagBreadcrumbChip(tagTitle);

            try {
                var paths = FileMetadataStore.Default.GetPathsByTag(tag, existingOnly: true);
                var entries = await ExplorerBackend.Default.LoadItemsByPathsAsync(paths, ct);
                if (!IsCurrentContentLoad(generation, ct) || ActiveTagCollection != tag) {
                    return;
                }

                ApplyDirectoryEntries(pwd, entries, preserveState: false, showParentSubpath: true);
                if (entries.Count == 0) {
                    ShowEmptyState(LocalizationStrings.EmptyTagTitle, LocalizationStrings.EmptyTagSubtitle);
                }
            } catch (OperationCanceledException) {
            }
        }

        public void ExitTagCollection() {
            if (!IsTagCollectionMode) return;
            ActiveTagCollection = FileTagColor.None;
            ChangeDirectory(string.IsNullOrWhiteSpace(pwd) ? GetDefaultStartPath() : pwd, recordHistory: false);
        }

        private void UpdateTagBreadcrumbChip(string tagTitle) {
            if (pwdInfo == null) return;
            pwdInfo.Children.Clear();
            pwdInfo.Children.Add(new TextBlock {
                Text = tagTitle,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = palette.PrimaryText,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 6, 0)
            });
        }

        private void UpdateModeChipsVisibility() {
            if (ExitFlatViewButton != null) {
                ExitFlatViewButton.Visibility = IsFlatViewMode ? Visibility.Visible : Visibility.Collapsed;
            }
            if (ExitSearchButton != null) {
                ExitSearchButton.Visibility = (IsSearchMode || IsTagCollectionMode) ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        // Instant Quick Filter Bar (Zero-rescan in-memory filtering)
        public void OpenQuickFilter(string initialText = null) {
            if (QuickFilterContainer == null || QuickFilterBox == null) return;
            QuickFilterContainer.Visibility = Visibility.Visible;
            if (!string.IsNullOrEmpty(initialText)) {
                QuickFilterBox.Text = initialText;
                QuickFilterBox.CaretIndex = QuickFilterBox.Text.Length;
            }
            QuickFilterBox.Focus();
            if (string.IsNullOrEmpty(initialText)) {
                QuickFilterBox.SelectAll();
            }
        }

        public void CloseQuickFilter(bool clearFilter = true) {
            if (QuickFilterContainer == null) return;
            if (clearFilter && QuickFilterBox != null && !string.IsNullOrEmpty(QuickFilterBox.Text)) {
                QuickFilterBox.Clear();
            }
            QuickFilterContainer.Visibility = Visibility.Collapsed;
        }

        private void QuickFilterBox_TextChanged(object sender, TextChangedEventArgs e) {
            quickFilterText = (QuickFilterBox?.Text ?? string.Empty).Trim();
            if (QuickFilterPlaceholder != null) {
                QuickFilterPlaceholder.Visibility = string.IsNullOrEmpty(QuickFilterBox?.Text)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
            ApplyQuickFilter();
        }

        private void QuickFilterBox_KeyDown(object sender, KeyEventArgs e) {
            if (e.Key == Key.Escape) {
                e.Handled = true;
                CloseQuickFilter(clearFilter: true);
                FocusFileList();
            } else if (e.Key == Key.Enter || e.Key == Key.Down) {
                e.Handled = true;
                SelectFirstVisibleItemAndFocus();
            }
        }

        private void SelectFirstVisibleItemAndFocus() {
            ListView activeLv = GetActiveListView();
            if (activeLv != null && activeLv.Items.Count > 0 && activeLv.Items[0] is MyStruct first) {
                BeginSelectionBatch();
                try {
                    foreach (MyStruct item in ListInfo) {
                        item.IsSelected = item == first;
                    }
                } finally {
                    EndSelectionBatch(notifyIfChanged: true);
                }
                activeLv.ScrollIntoView(first);
                FocusListItemContainer(activeLv, first);
            } else {
                FocusFileList();
            }
        }

        private void CloseQuickFilterButton_Click(object sender, RoutedEventArgs e) {
            CloseQuickFilter(clearFilter: true);
            FocusFileList();
        }

        private void ApplyQuickFilter() {
            if (!(CollectionViewSource.GetDefaultView(ListInfo) is ListCollectionView lcv)) {
                return;
            }

            if (string.IsNullOrWhiteSpace(quickFilterText)) {
                lcv.Filter = null;
            } else {
                string[] tokens = quickFilterText.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                lcv.Filter = obj => {
                    if (!(obj is MyStruct item)) return false;
                    for (int i = 0; i < tokens.Length; i++) {
                        if (!MatchesQuickFilterToken(item, tokens[i])) {
                            return false;
                        }
                    }
                    return true;
                };
            }

            UpdateExtraInfo();
            ScheduleVisibleThumbnailLoad(lcv.Count, preserveScrollOffset: false);
        }

        private static bool MatchesQuickFilterToken(MyStruct item, string token) {
            if (string.IsNullOrEmpty(token)) return true;

            string cleaned = token.Replace("*", string.Empty);
            if (cleaned.Length == 0) return true;

            if (!string.IsNullOrEmpty(item.X0) && item.X0.IndexOf(cleaned, StringComparison.OrdinalIgnoreCase) >= 0) {
                return true;
            }
            if (!string.IsNullOrEmpty(item.X2) && item.X2.IndexOf(cleaned, StringComparison.OrdinalIgnoreCase) >= 0) {
                return true;
            }
            if (!string.IsNullOrEmpty(item.RelativeSubpath) && item.RelativeSubpath.IndexOf(cleaned, StringComparison.OrdinalIgnoreCase) >= 0) {
                return true;
            }
            if (item.TagColor != FileTagColor.None) {
                string tagName = FileTagPalette.GetDisplayName(item.TagColor);
                if (tagName.IndexOf(cleaned, StringComparison.OrdinalIgnoreCase) >= 0) {
                    return true;
                }
            }

            return false;
        }

        public void RefreshVisibleItemTags() {
            foreach (MyStruct item in ListInfo) {
                string path = GetItemFullPath(item);
                item.TagColor = FileMetadataStore.Default.GetTag(path);
            }
            if (IsTagCollectionMode) {
                ShowTagCollection(ActiveTagCollection);
            }
        }
    }
}
