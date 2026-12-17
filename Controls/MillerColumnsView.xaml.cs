using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.IO.Path;
using WinFinder.Backend;
using WinFinder.Utilities;

namespace WinFinder.Controls {
    public partial class MillerColumnsView : UserControl {
        public event EventHandler<string> DirectorySelected;
        public event EventHandler<MyStruct> FileActivated;
        public event EventHandler<IReadOnlyList<MyStruct>> SelectionChanged;
        public event EventHandler<MyStruct> ItemRightClicked;
        public event EventHandler<string> DirectoryRightClicked;
        public event EventHandler<string> OpenInNewTabRequested;
        public event EventHandler<TransferRequestEventArgs> FilesDroppedRequested;

        private sealed class ColumnSlice {
            public string DirectoryPath { get; set; }
            public Border Container { get; set; }
            public Border HeaderBar { get; set; }
            public TextBlock HeaderTitle { get; set; }
            public TextBlock HeaderCount { get; set; }
            public TextBlock EmptyLabel { get; set; }
            public ListBox ListBox { get; set; }
            public ObservableCollection<MyStruct> Items { get; } = new ObservableCollection<MyStruct>();
            public CancellationTokenSource LoadCts { get; set; }
        }

        private const double ColumnWidth = 258;
        private const int MaxDisplayedColumns = 6;

        private readonly List<ColumnSlice> columns = new List<ColumnSlice>();
        private ThemePalette palette = ThemePalettes.CreateLight();
        private bool showHiddenFiles;
        private bool suppressSelectionSync;
        private int activeColumnIndex = -1;
        private string currentSyncedPath = string.Empty;
        private string columnTypeAhead = string.Empty;
        private DateTime columnTypeAheadLastUtc;

        public MillerColumnsView() {
            InitializeComponent();
            PreviewTextInput += MillerColumnsView_PreviewTextInput;
        }

        public MyStruct GetSelectedItem() {
            if (activeColumnIndex >= 0 && activeColumnIndex < columns.Count) {
                if (columns[activeColumnIndex].ListBox.SelectedItem is MyStruct activeSel) {
                    return activeSel;
                }
            }
            for (int i = columns.Count - 1; i >= 0; i--) {
                if (columns[i].ListBox.SelectedItem is MyStruct sel) {
                    return sel;
                }
            }
            return null;
        }

        public bool ShowHiddenFiles {
            get => showHiddenFiles;
            set {
                if (showHiddenFiles != value) {
                    showHiddenFiles = value;
                    if (!string.IsNullOrWhiteSpace(currentSyncedPath)) {
                        LoadPath(currentSyncedPath, forceRebuild: true);
                    }
                }
            }
        }

        public void ApplyTheme(ThemePalette themePalette) {
            if (themePalette == null) return;
            palette = themePalette;
            RootGrid.Background = palette.PaneBackground;

            Style itemStyle = BuildColumnItemStyle();
            foreach (ColumnSlice col in columns) {
                col.Container.BorderBrush = palette.DividerBrush;
                if (col.HeaderBar != null) {
                    col.HeaderBar.Background = palette.PaneHeaderBackground;
                    col.HeaderBar.BorderBrush = palette.DividerBrush;
                }
                if (col.HeaderTitle != null) col.HeaderTitle.Foreground = palette.SecondaryText;
                if (col.HeaderCount != null) col.HeaderCount.Foreground = palette.MutedText;
                if (col.EmptyLabel != null) col.EmptyLabel.Foreground = palette.MutedText;
                col.ListBox.Background = Brushes.Transparent;
                col.ListBox.Foreground = palette.PrimaryText;
                col.ListBox.ItemContainerStyle = itemStyle;
            }
        }

        public void LoadPath(string path, bool forceRebuild = false, string preselectFilePath = null) {
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) {
                return;
            }

            string normalized = NormalizePath(path);
            if (!forceRebuild && string.IsNullOrWhiteSpace(preselectFilePath) && string.Equals(currentSyncedPath, normalized, StringComparison.OrdinalIgnoreCase) && columns.Count > 0) {
                return;
            }

            currentSyncedPath = normalized;

            // Build ancestor chain from drive root (capped to last MaxDisplayedColumns levels).
            List<string> chain = BuildDirectoryChain(normalized);
            if (chain.Count > MaxDisplayedColumns) {
                chain = chain.Skip(chain.Count - MaxDisplayedColumns).ToList();
            }

            ClearColumns();

            for (int i = 0; i < chain.Count; i++) {
                string dirPath = chain[i];
                string preselectChild = (i + 1 < chain.Count) ? chain[i + 1] : preselectFilePath;
                AppendColumn(dirPath, preselectChild);
            }

            activeColumnIndex = columns.Count - 1;
            ScrollToEndDeferred();
        }

        public void RefreshTags() {
            foreach (ColumnSlice col in columns) {
                foreach (MyStruct item in col.Items) {
                    item.TagColor = FileMetadataStore.Default.GetTag(item.FullPath);
                }
            }
        }

        public void FocusActiveColumn() {
            if (activeColumnIndex >= 0 && activeColumnIndex < columns.Count) {
                columns[activeColumnIndex].ListBox.Focus();
            } else if (columns.Count > 0) {
                columns[columns.Count - 1].ListBox.Focus();
            }
        }

        private void ClearColumns() {
            foreach (ColumnSlice col in columns) {
                CancelColumnLoad(col);
            }
            columns.Clear();
            ColumnsPanel.Children.Clear();
        }

        private void TruncateColumnsAfter(int index) {
            while (columns.Count > index + 1) {
                int last = columns.Count - 1;
                CancelColumnLoad(columns[last]);
                ColumnsPanel.Children.Remove(columns[last].Container);
                columns.RemoveAt(last);
            }
        }

        private static void CancelColumnLoad(ColumnSlice col) {
            if (col.LoadCts != null) {
                try {
                    col.LoadCts.Cancel();
                    col.LoadCts.Dispose();
                } catch {
                }
                col.LoadCts = null;
            }
        }

        private void AppendColumn(string directoryPath, string preselectChildPath) {
            int colIndex = columns.Count;
            var slice = new ColumnSlice {
                DirectoryPath = directoryPath
            };

            var listBox = new ListBox {
                ItemsSource = slice.Items,
                Background = Brushes.Transparent,
                Foreground = palette.PrimaryText,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(5, 6, 5, 6),
                FocusVisualStyle = null,
                SelectionMode = SelectionMode.Single,
                ItemContainerStyle = BuildColumnItemStyle(),
                ItemTemplate = BuildColumnItemTemplate()
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(listBox, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(listBox, ScrollBarVisibility.Auto);
            VirtualizingPanel.SetIsVirtualizing(listBox, true);
            VirtualizingPanel.SetVirtualizationMode(listBox, VirtualizationMode.Recycling);

            listBox.SelectionChanged += (s, e) => OnColumnSelectionChanged(slice, listBox);
            listBox.PreviewMouseRightButtonUp += (s, e) => OnColumnRightClick(slice, listBox, e);
            listBox.PreviewMouseDown += (s, e) => {
                if (e.ChangedButton == MouseButton.Middle) {
                    DependencyObject src = e.OriginalSource as DependencyObject;
                    while (src != null && !(src is ListBoxItem)) src = VisualTreeHelper.GetParent(src);
                    if (src is ListBoxItem lbi && lbi.DataContext is MyStruct midItem && midItem.IsDirectory) {
                        e.Handled = true;
                        OpenInNewTabRequested?.Invoke(this, midItem.FullPath);
                    }
                }
            };
            listBox.GotFocus += (_, __) => {
                int idx = columns.IndexOf(slice);
                if (idx >= 0) activeColumnIndex = idx;
            };

            string folderTitle = Path.GetFileName(directoryPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrWhiteSpace(folderTitle)) folderTitle = directoryPath;

            var headerGrid = new Grid { Margin = new Thickness(10, 0, 10, 0) };
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var headerTitle = new TextBlock {
                Text = folderTitle,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = palette.SecondaryText,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = directoryPath
            };
            Grid.SetColumn(headerTitle, 0);

            var headerCount = new TextBlock {
                Text = string.Empty,
                FontFamily = new FontFamily("Consolas, Segoe UI"),
                FontSize = 11.5,
                Foreground = palette.MutedText,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0)
            };
            Grid.SetColumn(headerCount, 1);
            headerGrid.Children.Add(headerTitle);
            headerGrid.Children.Add(headerCount);

            var headerBar = new Border {
                Height = 28,
                Background = palette.PaneHeaderBackground,
                BorderBrush = palette.DividerBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Child = headerGrid
            };

            var emptyLabel = new TextBlock {
                Text = LocalizationStrings.MillerEmptyFolder,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 12.5,
                Foreground = palette.MutedText,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };

            var listHost = new Grid();
            listHost.Children.Add(listBox);
            listHost.Children.Add(emptyLabel);

            var colLayout = new Grid();
            colLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            colLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(headerBar, 0);
            Grid.SetRow(listHost, 1);
            colLayout.Children.Add(headerBar);
            colLayout.Children.Add(listHost);

            var border = new Border {
                Width = ColumnWidth,
                BorderBrush = palette.DividerBrush,
                BorderThickness = new Thickness(0, 0, 1, 0),
                Background = Brushes.Transparent,
                AllowDrop = true,
                Child = colLayout
            };

            border.DragOver += (_, ev) => {
                if (ev.Data.GetDataPresent(DataFormats.FileDrop)) {
                    string targetDir = ResolveColumnDropTarget(slice, ev.OriginalSource as DependencyObject);
                    string[] dropped = ev.Data.GetData(DataFormats.FileDrop) as string[];
                    if (!string.IsNullOrWhiteSpace(targetDir) && Directory.Exists(targetDir)
                        && WorkspacePane.CanDropPathsOntoDirectory(dropped, targetDir, ev.KeyStates, out bool isCopy)) {
                        ev.Effects = isCopy ? DragDropEffects.Copy : DragDropEffects.Move;
                        border.Background = palette.DropTargetBackground;
                        ev.Handled = true;
                        return;
                    }
                }
                ev.Effects = DragDropEffects.None;
                ev.Handled = true;
            };
            border.DragLeave += (_, __) => border.Background = Brushes.Transparent;
            border.Drop += (_, ev) => {
                border.Background = Brushes.Transparent;
                if (!ev.Data.GetDataPresent(DataFormats.FileDrop)) return;
                string targetDir = ResolveColumnDropTarget(slice, ev.OriginalSource as DependencyObject);
                string[] dropped = ev.Data.GetData(DataFormats.FileDrop) as string[];
                if (!string.IsNullOrWhiteSpace(targetDir) && Directory.Exists(targetDir)
                    && WorkspacePane.CanDropPathsOntoDirectory(dropped, targetDir, ev.KeyStates, out bool isCopy)) {
                    ev.Handled = true;
                    FilesDroppedRequested?.Invoke(this, new TransferRequestEventArgs(dropped, targetDir, move: !isCopy));
                }
            };

            slice.Container = border;
            slice.HeaderBar = headerBar;
            slice.HeaderTitle = headerTitle;
            slice.HeaderCount = headerCount;
            slice.EmptyLabel = emptyLabel;
            slice.ListBox = listBox;
            columns.Add(slice);
            ColumnsPanel.Children.Add(border);

            _ = LoadColumnEntriesAsync(slice, preselectChildPath, colIndex);
        }

        private static string ResolveColumnDropTarget(ColumnSlice slice, DependencyObject source) {
            DependencyObject cur = source;
            while (cur != null && !(cur is ListBoxItem)) {
                cur = VisualTreeHelper.GetParent(cur);
            }
            if (cur is ListBoxItem lbi && lbi.DataContext is MyStruct item && item.IsDirectory && Directory.Exists(item.FullPath)) {
                return item.FullPath;
            }
            return slice?.DirectoryPath;
        }

        private async Task LoadColumnEntriesAsync(ColumnSlice slice, string preselectChildPath, int colIndex) {
            CancelColumnLoad(slice);
            slice.LoadCts = new CancellationTokenSource();
            CancellationToken ct = slice.LoadCts.Token;

            try {
                var entries = await ExplorerBackend.Default.BrowseAsync(
                    slice.DirectoryPath,
                    cancellationToken: ct,
                    includeHidden: showHiddenFiles);

                if (ct.IsCancellationRequested || !columns.Contains(slice)) {
                    return;
                }

                slice.Items.Clear();
                MyStruct itemToSelect = null;

                foreach (ExplorerItem entry in entries) {
                    long sizeVal = entry.IsDirectory ? -1 : (entry.SizeBytes ?? 0);
                    string typeText = entry.IsDirectory
                        ? LocalizationStrings.FolderType
                        : (string.IsNullOrEmpty(entry.Extension) ? LocalizationStrings.FileType : entry.Extension);

                    FileTagColor tag = FileMetadataStore.Default.GetTag(entry.FullPath);
                    var item = new MyStruct {
                        FullPath = entry.FullPath,
                        IsDirectory = entry.IsDirectory,
                        IsHidden = entry.IsHidden,
                        ModifiedTime = entry.Modified,
                        X0 = entry.Name,
                        X1 = entry.Modified?.ToString("yyyy-MM-dd HH:mm") ?? string.Empty,
                        X2 = typeText,
                        X4 = sizeVal,
                        SizeDisplay = entry.IsDirectory ? "—" : FileOperationsService.FormatByteSize(sizeVal),
                        S0 = entry.IsDirectory
                            ? FolderIconFactory.GetFolderIcon(entry.FullPath, tag, 64)
                            : PlaceholderIconFactory.GetPlaceholder(typeText, false),
                        TagColor = tag
                    };
                    slice.Items.Add(item);

                    if (!string.IsNullOrWhiteSpace(preselectChildPath)
                        && PathsEqual(entry.FullPath, preselectChildPath)) {
                        itemToSelect = item;
                    }
                }

                if (slice.HeaderCount != null) {
                    slice.HeaderCount.Text = slice.Items.Count > 0 ? slice.Items.Count.ToString() : string.Empty;
                }
                if (slice.EmptyLabel != null) {
                    slice.EmptyLabel.Visibility = slice.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                }

                if (itemToSelect != null) {
                    suppressSelectionSync = true;
                    try {
                        slice.ListBox.SelectedItem = itemToSelect;
                        slice.ListBox.ScrollIntoView(itemToSelect);
                    } finally {
                        suppressSelectionSync = false;
                    }
                }
            } catch (OperationCanceledException) {
            } catch {
            }
        }

        private void OnColumnSelectionChanged(ColumnSlice slice, ListBox listBox) {
            if (suppressSelectionSync) return;

            int colIndex = columns.IndexOf(slice);
            if (colIndex < 0) return;

            activeColumnIndex = colIndex;
            if (!(listBox.SelectedItem is MyStruct selected)) {
                return;
            }

            if (selected.IsDirectory) {
                TruncateColumnsAfter(colIndex);
                string nextDir = NormalizePath(selected.FullPath);
                currentSyncedPath = nextDir;
                AppendColumn(nextDir, preselectChildPath: null);
                ScrollToEndDeferred();
                DirectorySelected?.Invoke(this, nextDir);
                SelectionChanged?.Invoke(this, new[] { selected });
            } else {
                TruncateColumnsAfter(colIndex);
                currentSyncedPath = NormalizePath(slice.DirectoryPath);
                SelectionChanged?.Invoke(this, new[] { selected });
            }
        }

        private void OnColumnRightClick(ColumnSlice slice, ListBox listBox, MouseButtonEventArgs e) {
            DependencyObject src = e.OriginalSource as DependencyObject;
            while (src != null && !(src is ListBoxItem)) {
                src = VisualTreeHelper.GetParent(src);
            }

            if (src is ListBoxItem lbi && lbi.DataContext is MyStruct item) {
                suppressSelectionSync = true;
                try {
                    listBox.SelectedItem = item;
                } finally {
                    suppressSelectionSync = false;
                }
                ItemRightClicked?.Invoke(this, item);
                e.Handled = true;
            } else if (!string.IsNullOrWhiteSpace(slice.DirectoryPath)) {
                DirectoryRightClicked?.Invoke(this, slice.DirectoryPath);
                e.Handled = true;
            }
        }

        private void ColumnItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
            if (e.ClickCount == 2 && sender is ListBoxItem lbi && lbi.DataContext is MyStruct item) {
                if (!item.IsDirectory) {
                    e.Handled = true;
                    FileActivated?.Invoke(this, item);
                }
            }
        }

        private void MillerColumnsView_PreviewKeyDown(object sender, KeyEventArgs e) {
            if (columns.Count == 0) return;
            if (activeColumnIndex < 0 || activeColumnIndex >= columns.Count) {
                activeColumnIndex = columns.Count - 1;
            }

            if (e.Key == Key.Right) {
                if (activeColumnIndex + 1 < columns.Count) {
                    e.Handled = true;
                    activeColumnIndex++;
                    ColumnSlice next = columns[activeColumnIndex];
                    if (next.Items.Count > 0 && next.ListBox.SelectedIndex < 0) {
                        next.ListBox.SelectedIndex = 0;
                    }
                    next.ListBox.Focus();
                    ScrollToEndDeferred();
                }
            } else if (e.Key == Key.Left || e.Key == Key.Back) {
                if (activeColumnIndex > 0) {
                    e.Handled = true;
                    activeColumnIndex--;
                    columns[activeColumnIndex].ListBox.Focus();
                }
            } else if (e.Key == Key.Enter) {
                ColumnSlice cur = columns[activeColumnIndex];
                if (cur.ListBox.SelectedItem is MyStruct item) {
                    e.Handled = true;
                    if (item.IsDirectory) {
                        if (activeColumnIndex + 1 < columns.Count) {
                            activeColumnIndex++;
                            ColumnSlice next = columns[activeColumnIndex];
                            if (next.Items.Count > 0 && next.ListBox.SelectedIndex < 0) {
                                next.ListBox.SelectedIndex = 0;
                            }
                            next.ListBox.Focus();
                            ScrollToEndDeferred();
                        }
                    } else {
                        FileActivated?.Invoke(this, item);
                    }
                }
            }
        }

        private void MillerColumnsView_PreviewTextInput(object sender, TextCompositionEventArgs e) {
            if (columns.Count == 0 || Keyboard.FocusedElement is TextBox) return;
            string ch = e.Text;
            if (string.IsNullOrEmpty(ch) || ch.Length != 1 || char.IsControl(ch[0]) || ch[0] == '/' || ch[0] == ' ') {
                return;
            }

            if ((DateTime.UtcNow - columnTypeAheadLastUtc).TotalMilliseconds > 1000) {
                columnTypeAhead = string.Empty;
            }
            columnTypeAhead += ch;
            columnTypeAheadLastUtc = DateTime.UtcNow;

            int idx = (activeColumnIndex >= 0 && activeColumnIndex < columns.Count) ? activeColumnIndex : columns.Count - 1;
            ColumnSlice slice = columns[idx];
            MyStruct match = FileGroupingHelper.FindTypeAheadMatch(slice.Items, columnTypeAhead);
            if (match != null) {
                slice.ListBox.SelectedItem = match;
                slice.ListBox.ScrollIntoView(match);
            }
        }

        private void HorizontalScroller_PreviewMouseWheel(object sender, MouseWheelEventArgs e) {
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) {
                HorizontalScroller.ScrollToHorizontalOffset(HorizontalScroller.HorizontalOffset - e.Delta);
                e.Handled = true;
            }
        }

        private void ScrollToEndDeferred() {
            Dispatcher.BeginInvoke(new Action(() => {
                HorizontalScroller?.ScrollToRightEnd();
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        private Style BuildColumnItemStyle() {
            var style = new Style(typeof(ListBoxItem));
            var template = new ControlTemplate(typeof(ListBoxItem));
            var borderFactory = new FrameworkElementFactory(typeof(SquircleBorder));
            var tp = new RelativeSource(RelativeSourceMode.TemplatedParent);
            borderFactory.SetBinding(SquircleBorder.BackgroundProperty, new Binding("Background") { RelativeSource = tp });
            borderFactory.SetBinding(SquircleBorder.PaddingProperty, new Binding("Padding") { RelativeSource = tp });
            borderFactory.SetValue(SquircleBorder.CornerRadiusProperty, 12.5);
            borderFactory.SetValue(UIElement.SnapsToDevicePixelsProperty, true);

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            borderFactory.AppendChild(presenter);
            template.VisualTree = borderFactory;

            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            style.Setters.Add(new Setter(Control.HeightProperty, 32.0));
            style.Setters.Add(new Setter(Control.MarginProperty, new Thickness(0, 1, 0, 1)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(9, 0, 8, 0)));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.ForegroundProperty, palette.PrimaryText));
            style.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));
            style.Setters.Add(new EventSetter(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(ColumnItem_PreviewMouseLeftButtonDown)));

            var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Control.BackgroundProperty, palette.ListHoverBackground));
            style.Triggers.Add(hoverTrigger);

            var selectedTrigger = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
            selectedTrigger.Setters.Add(new Setter(Control.BackgroundProperty, palette.ListSelectedBackground));
            selectedTrigger.Setters.Add(new Setter(Control.ForegroundProperty, palette.ListSelectedText));
            style.Triggers.Add(selectedTrigger);

            return style;
        }

        private DataTemplate BuildColumnItemTemplate() {
            var template = new DataTemplate(typeof(MyStruct));
            var grid = new FrameworkElementFactory(typeof(Grid));
            grid.SetBinding(UIElement.OpacityProperty, new Binding(nameof(MyStruct.ItemOpacity)));
            grid.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(MyStruct.FullPath)));

            var c0 = new FrameworkElementFactory(typeof(ColumnDefinition));
            c0.SetValue(ColumnDefinition.WidthProperty, new GridLength(25));
            var c1 = new FrameworkElementFactory(typeof(ColumnDefinition));
            c1.SetValue(ColumnDefinition.WidthProperty, new GridLength(1, GridUnitType.Star));
            var c2 = new FrameworkElementFactory(typeof(ColumnDefinition));
            c2.SetValue(ColumnDefinition.WidthProperty, GridLength.Auto);
            var c3 = new FrameworkElementFactory(typeof(ColumnDefinition));
            c3.SetValue(ColumnDefinition.WidthProperty, GridLength.Auto);

            grid.AppendChild(c0);
            grid.AppendChild(c1);
            grid.AppendChild(c2);
            grid.AppendChild(c3);

            var icon = new FrameworkElementFactory(typeof(Image));
            icon.SetValue(Grid.ColumnProperty, 0);
            icon.SetValue(FrameworkElement.WidthProperty, 20.0);
            icon.SetValue(FrameworkElement.HeightProperty, 20.0);
            icon.SetValue(Image.StretchProperty, Stretch.Uniform);
            icon.SetValue(RenderOptions.BitmapScalingModeProperty, BitmapScalingMode.HighQuality);
            icon.SetBinding(Image.SourceProperty, new Binding(nameof(MyStruct.S0)));
            grid.AppendChild(icon);

            var name = new FrameworkElementFactory(typeof(TextBlock));
            name.SetValue(Grid.ColumnProperty, 1);
            name.SetValue(FrameworkElement.MarginProperty, new Thickness(5, 0, 4, 0));
            name.SetValue(TextBlock.FontFamilyProperty, new FontFamily("Microsoft YaHei UI"));
            name.SetValue(TextBlock.FontSizeProperty, 14.5);
            name.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            name.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            name.SetBinding(TextBlock.TextProperty, new Binding(nameof(MyStruct.X0)));
            grid.AppendChild(name);

            var tagDot = new FrameworkElementFactory(typeof(Ellipse));
            tagDot.SetValue(Grid.ColumnProperty, 2);
            tagDot.SetValue(FrameworkElement.WidthProperty, 7.0);
            tagDot.SetValue(FrameworkElement.HeightProperty, 7.0);
            tagDot.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 5, 0));
            tagDot.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            tagDot.SetBinding(Shape.FillProperty, new Binding(nameof(MyStruct.TagBrush)));
            tagDot.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(MyStruct.TagVisibility)));
            grid.AppendChild(tagDot);

            var chevron = new FrameworkElementFactory(typeof(TextBlock));
            chevron.SetValue(Grid.ColumnProperty, 3);
            chevron.SetValue(TextBlock.TextProperty, "›");
            chevron.SetValue(TextBlock.FontSizeProperty, 14.0);
            chevron.SetValue(UIElement.OpacityProperty, 0.55);
            chevron.SetValue(FrameworkElement.MarginProperty, new Thickness(2, -2, 2, 0));
            chevron.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            var chevronStyle = new Style(typeof(TextBlock));
            chevronStyle.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed));
            var dirTrigger = new DataTrigger { Binding = new Binding(nameof(MyStruct.IsDirectory)), Value = true };
            dirTrigger.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible));
            chevronStyle.Triggers.Add(dirTrigger);
            chevron.SetValue(FrameworkElement.StyleProperty, chevronStyle);
            grid.AppendChild(chevron);

            template.VisualTree = grid;
            return template;
        }

        private static List<string> BuildDirectoryChain(string path) {
            var list = new List<string>();
            string root = Path.GetPathRoot(path);
            if (string.IsNullOrWhiteSpace(root)) {
                list.Add(path);
                return list;
            }

            list.Add(root);
            string rem = path.Substring(root.Length).Trim(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.IsNullOrEmpty(rem)) {
                return list;
            }

            string current = root;
            foreach (string part in rem.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries)) {
                current = Path.Combine(current, part);
                list.Add(current);
            }
            return list;
        }

        private static string NormalizePath(string path) {
            string p = (path ?? string.Empty).Trim();
            if (p.Length == 2 && p[1] == ':') return p + @"\";
            if (p.Length > 3) p = p.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return p;
        }

        private static bool PathsEqual(string a, string b) {
            return string.Equals(NormalizePath(a), NormalizePath(b), StringComparison.OrdinalIgnoreCase);
        }
    }
}
