using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using WinFinder.Utilities;

namespace WinFinder.Controls {
    public partial class WorkspacePane {
        private string currentSortProperty = nameof(MyStruct.X0);
        private ListSortDirection currentSortDirection = ListSortDirection.Ascending;
        private PaneViewMode viewMode = PaneViewMode.List;
        private FileGroupMode currentGroupMode = FileGroupMode.None;

        public string CurrentSortProperty => currentSortProperty;
        public ListSortDirection CurrentSortDirection => currentSortDirection;
        public FileGroupMode CurrentGroupMode => currentGroupMode;

        public void SetGroupMode(FileGroupMode mode) {
            if (currentGroupMode == mode) return;
            currentGroupMode = mode;
            OnPropertyChanged(nameof(CurrentGroupMode));
            ApplyGrouping();
            ScheduleVisibleThumbnailLoad(ListInfo.Count, preserveScrollOffset: true);
        }

        private void ApplyGrouping() {
            FileGroupingHelper.ApplyGroupKeys(ListInfo, currentGroupMode);
            if (CollectionViewSource.GetDefaultView(ListInfo) is ListCollectionView lcv) {
                using (lcv.DeferRefresh()) {
                    lcv.GroupDescriptions.Clear();
                    if (currentGroupMode != FileGroupMode.None) {
                        lcv.GroupDescriptions.Add(new PropertyGroupDescription(nameof(MyStruct.GroupKey)));
                    }
                }
            }
        }

        public PaneViewMode ViewMode {
            get => viewMode;
            private set {
                if (viewMode != value) {
                    viewMode = value;
                    OnPropertyChanged(nameof(ViewMode));
                }
            }
        }

        public void SetInitialViewMode(PaneViewMode mode) {
            viewMode = mode;
            if (IsLoaded) {
                ApplyViewModeVisuals();
            }
        }

        public void SetInitialSortAndGroup(string sortProperty, ListSortDirection direction, FileGroupMode groupMode) {
            if (!string.IsNullOrWhiteSpace(sortProperty)) {
                currentSortProperty = sortProperty;
            }
            currentSortDirection = direction;
            currentGroupMode = groupMode;
            ApplyGrouping();
            ApplyNaturalSort(currentSortProperty, currentSortDirection);
            if (IsLoaded) {
                UpdateSortHeaderIndicators();
            }
        }

        public void SetViewMode(PaneViewMode mode) {
            ViewMode = mode;
            ApplyViewModeVisuals();
        }

        public void SortBy(string propertyName, ListSortDirection direction) {
            if (string.IsNullOrWhiteSpace(propertyName)) {
                return;
            }

            currentSortProperty = propertyName;
            currentSortDirection = direction;
            ApplyNaturalSort(currentSortProperty, currentSortDirection);
            UpdateSortHeaderIndicators();
            ScheduleVisibleThumbnailLoad(ListInfo.Count, preserveScrollOffset: true);
        }

        private void GridViewColumnHeader_Click(object sender, RoutedEventArgs e) {
            if (!(e.OriginalSource is GridViewColumnHeader header) || header.Column == null) {
                return;
            }

            string bindingProperty = header.Tag as string;
            if (string.IsNullOrWhiteSpace(bindingProperty)) {
                return;
            }

            ListSortDirection nextDirection;
            if (string.Equals(currentSortProperty, bindingProperty, StringComparison.Ordinal)) {
                nextDirection = currentSortDirection == ListSortDirection.Ascending
                    ? ListSortDirection.Descending
                    : ListSortDirection.Ascending;
            } else {
                // Date & Size default to descending on first click (newest / largest first), like Finder.
                nextDirection = (bindingProperty == nameof(MyStruct.X1) || bindingProperty == nameof(MyStruct.X4))
                    ? ListSortDirection.Descending
                    : ListSortDirection.Ascending;
            }

            SortBy(bindingProperty, nextDirection);
        }

        private void ApplyNaturalSort(string property, ListSortDirection direction) {
            if (CollectionViewSource.GetDefaultView(ListInfo) is ListCollectionView lcv) {
                lcv.SortDescriptions.Clear();
                lcv.CustomSort = NaturalStringComparer.CreateComparerForProperty(property, direction);
            }
        }

        private void UpdateSortHeaderIndicators() {
            string arrow = currentSortDirection == ListSortDirection.Ascending ? " ▲" : " ▼";

            if (NameHeaderText != null) {
                NameHeaderText.Text = LocalizationStrings.ColumnNameHeader + (currentSortProperty == nameof(MyStruct.X0) ? arrow : string.Empty);
                NameHeaderText.Foreground = currentSortProperty == nameof(MyStruct.X0) ? palette.PrimaryText : palette.SecondaryText;
            }
            if (DateHeaderText != null) {
                DateHeaderText.Text = LocalizationStrings.ColumnDateHeader + (currentSortProperty == nameof(MyStruct.X1) ? arrow : string.Empty);
                DateHeaderText.Foreground = currentSortProperty == nameof(MyStruct.X1) ? palette.PrimaryText : palette.SecondaryText;
            }
            if (TypeHeaderText != null) {
                TypeHeaderText.Text = LocalizationStrings.ColumnTypeHeader + (currentSortProperty == nameof(MyStruct.X2) ? arrow : string.Empty);
                TypeHeaderText.Foreground = currentSortProperty == nameof(MyStruct.X2) ? palette.PrimaryText : palette.SecondaryText;
            }
            if (SizeHeaderText != null) {
                SizeHeaderText.Text = LocalizationStrings.ColumnSizeHeader + (currentSortProperty == nameof(MyStruct.X4) ? arrow : string.Empty);
                SizeHeaderText.Foreground = currentSortProperty == nameof(MyStruct.X4) ? palette.PrimaryText : palette.SecondaryText;
            }
        }

        public void ShowColumnView() {
            SetViewMode(PaneViewMode.Columns);
        }

        private void ViewListView_Click(object sender, RoutedEventArgs e) {
            SetViewMode(PaneViewMode.List);
        }

        private void ViewGridView_Click(object sender, RoutedEventArgs e) {
            SetViewMode(PaneViewMode.Grid);
        }

        private void ApplyViewModeVisuals() {
            bool isList = viewMode == PaneViewMode.List;
            bool isGrid = viewMode == PaneViewMode.Grid;
            bool isColumns = viewMode == PaneViewMode.Columns;

            // Columns view displays real folder hierarchies; when in Search/Flat/Tag view, show List view cleanly.
            bool showColumnsNow = isColumns && !IsSearchMode && !IsFlatViewMode && !IsTagCollectionMode;

            if (FILEINFOMATION != null) {
                FILEINFOMATION.Visibility = (isList || (isColumns && !showColumnsNow)) ? Visibility.Visible : Visibility.Collapsed;
            }
            if (GridViewContainer != null) {
                GridViewContainer.Visibility = isGrid ? Visibility.Visible : Visibility.Collapsed;
            }
            if (MillerColumnsHost != null) {
                MillerColumnsHost.Visibility = showColumnsNow ? Visibility.Visible : Visibility.Collapsed;
                if (showColumnsNow && !string.IsNullOrWhiteSpace(pwd)) {
                    MillerColumnsHost.ShowHiddenFiles = ShowHiddenFiles;
                    MillerColumnsHost.LoadPath(pwd);
                }
            }
            if (headerline != null) {
                headerline.Visibility = (FILEINFOMATION != null && FILEINFOMATION.Visibility == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;
            }
            if (GridZoomControls != null) {
                GridZoomControls.Visibility = isGrid ? Visibility.Visible : Visibility.Collapsed;
            }

            if (!showColumnsNow) {
                ListView activeView = isGrid ? GridViewContainer : FILEINFOMATION;
                if (activeView != null) {
                    EnsureSelectedItemsVisible(activeView);
                    ScrollViewer sv = FindVisualChild<ScrollViewer>(activeView);
                    offsetScroll = sv?.VerticalOffset ?? 0;
                    ScheduleVisibleThumbnailLoad(ListInfo.Count, preserveScrollOffset: true);
                }
            }
        }

        private void EnsureSelectedItemsVisible(ListView listView) {
            if (listView == null || listView.Items.Count == 0) return;

            var selectedItem = ListInfo.FirstOrDefault(item => item.IsSelected);

            if (selectedItem != null) {
                try {
                    listView.ScrollIntoView(selectedItem);
                    if (listView.ItemContainerGenerator.ContainerFromItem(selectedItem) is ListViewItem item) {
                        item.BringIntoView();
                    }
                } catch (Exception ex) {
                    Debug.WriteLine($"{LocalizationStrings.ScrollSelectionError}: {ex.Message}");
                }
            } else {
                ScrollViewer scrollViewer = FindVisualChild<ScrollViewer>(listView);
                scrollViewer?.ScrollToTop();
            }
        }

        private static T FindVisualChild<T>(DependencyObject depObj) where T : DependencyObject {
            if (depObj == null) return null;

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(depObj); i++) {
                DependencyObject child = VisualTreeHelper.GetChild(depObj, i);
                if (child is T result) {
                    return result;
                }

                T childItem = FindVisualChild<T>(child);
                if (childItem != null) return childItem;
            }
            return null;
        }
    }
}
