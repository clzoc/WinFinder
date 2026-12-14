using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinFinder.Backend;
using WinFinder.Utilities;

namespace WinFinder.Controls {
    public partial class WorkspacePane {
        private bool lastSearchGlobal = true;

        public void Search(string query, bool useGlobalIndex = true) {
            lastSearchGlobal = useGlobalIndex;
            _ = SearchAsync(query, useGlobalIndex);
        }

        private async Task SearchAsync(string query, bool useGlobalIndex) {
            query = (query ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(query)) {
                ExitSearch();
                return;
            }

            long generation;
            CancellationToken cancellationToken = BeginContentLoad(out generation);
            ResetThumbnailScheduling();

            IsSearchMode = true;
            SearchQuery = query;
            IsFlatViewMode = false;
            ActiveTagCollection = FileTagColor.None;
            ApplyViewModeVisuals();
            StopDirectoryWatcher();
            EndPathEdit();
            CloseInlineBreadcrumbPopup();

            UpdateSearchStatusChrome(query, useGlobalIndex);
            CurrentFolder = LocalizationStrings.SearchResults(query);
            UpdateActiveTabLabel();
            ShowEmptyState(LocalizationStrings.SearchingTitle, useGlobalIndex ? LocalizationStrings.TooltipSearchScopeGlobal : pwd);

            try {
                string scopePath = useGlobalIndex ? null : pwd;
                var entries = await ExplorerBackend.Default.SearchAsync(
                    query,
                    maxResults: 300,
                    cancellationToken: cancellationToken,
                    scopePath: scopePath,
                    includeHidden: ShowHiddenFiles,
                    useGlobalIndex: useGlobalIndex);

                if (!IsCurrentContentLoad(generation, cancellationToken)
                    || !IsSearchMode
                    || !string.Equals(SearchQuery, query, StringComparison.Ordinal)) {
                    return;
                }

                ResetThumbnailScheduling();
                ClearListInfoItems();
                itemsNum = 0;

                var visibleEntries = entries.ToList();
                BeginSelectionBatch();
                try {
                    foreach (var entry in visibleEntries) {
                        MyStruct item = CreateItemFromEntry(entry);
                        item.RelativeSubpath = item.ParentDirectory;
                        ListInfo.Add(item);
                    }
                } finally {
                    EndSelectionBatch(notifyIfChanged: false);
                }

                FileGroupingHelper.UpdateRelativeSizeBars(ListInfo);
                ApplyGrouping();
                ApplyNaturalSort(currentSortProperty, currentSortDirection);
                itemsNum = visibleEntries.Count;
                UpdateSelectionCount();
                UpdateExtraInfo();

                if (visibleEntries.Count == 0) {
                    ShowEmptyState(LocalizationStrings.EmptySearchTitle, LocalizationStrings.EmptySearchSubtitle);
                } else {
                    HideEmptyState();
                }

                ScheduleVisibleThumbnailLoad(visibleEntries.Count);
            } catch (OperationCanceledException) {
            } catch (Exception ex) {
                Debug.WriteLine($"SearchAsync failed: {ex.Message}");
                if (IsCurrentContentLoad(generation, cancellationToken) && IsSearchMode) {
                    ClearListInfoItems();
                    itemsNum = 0;
                    UpdateSelectionCount();
                    UpdateExtraInfo();
                    ShowEmptyState(LocalizationStrings.EmptySearchTitle, ex.Message);
                }
            }
        }

        private void UpdateSearchStatusChrome(string query, bool useGlobalIndex) {
            if (ExitSearchButton != null) {
                ExitSearchButton.Visibility = Visibility.Visible;
            }

            if (pwdInfo != null) {
                pwdInfo.Children.Clear();
                var chip = new TextBlock {
                    Text = useGlobalIndex
                        ? $"{LocalizationStrings.SearchResults(query)}  ({LocalizationStrings.SearchScopeGlobalShort})"
                        : $"{LocalizationStrings.SearchResults(query)}  ({pwd})",
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 12.5,
                    Foreground = palette.SecondaryText,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(6, 0, 6, 0)
                };
                pwdInfo.Children.Add(chip);
            }
        }

        public void ExitSearch() {
            if (!IsSearchMode && string.IsNullOrWhiteSpace(SearchQuery)) {
                return;
            }

            IsSearchMode = false;
            SearchQuery = string.Empty;
            if (ExitSearchButton != null) {
                ExitSearchButton.Visibility = Visibility.Collapsed;
            }
            SearchStateChanged?.Invoke(this, EventArgs.Empty);
            ChangeDirectory(string.IsNullOrWhiteSpace(pwd) ? GetDefaultStartPath() : pwd, recordHistory: false);
        }

        private void ExitSearchButton_Click(object sender, RoutedEventArgs e) {
            if (IsTagCollectionMode) {
                ExitTagCollection();
            } else {
                ExitSearch();
            }
        }

        private void ActivateItem(MyStruct item) {
            if (item == null) {
                return;
            }

            string fullPath = GetItemFullPath(item);
            if (string.IsNullOrWhiteSpace(fullPath)) {
                return;
            }

            if (item.IsDirectory || string.Equals(item.X2, LocalizationStrings.FolderType, StringComparison.OrdinalIgnoreCase)) {
                ChangeDirectory(fullPath);
                return;
            }

            var result = ExplorerBackend.Default.ExecuteAction(new ExplorerActionRequest(ExplorerActionKind.Open, fullPath));
            if (!result.Success) {
                RaiseToast(result.Error, isError: true);
            }
        }
    }
}
