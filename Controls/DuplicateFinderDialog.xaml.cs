using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinFinder.Backend;
using WinFinder.Utilities;

namespace WinFinder.Controls {
    public partial class DuplicateFinderDialog : Window {
        public event EventHandler<int> DuplicatesRecycled;

        private readonly ThemePalette palette;
        private List<DuplicateGroup> groups = new List<DuplicateGroup>();
        private CancellationTokenSource scanCts;
        private bool isScanning;

        public DuplicateFinderDialog(Window owner, ThemePalette themePalette, string initialDirectory) {
            InitializeComponent();
            Owner = owner;
            palette = themePalette ?? ThemePalettes.CreateLight();
            TargetPathBox.Text = initialDirectory ?? string.Empty;

            Closed += (_, __) => { try { scanCts?.Cancel(); scanCts?.Dispose(); } catch { } };
            Loaded += (_, __) => {
                if (!string.IsNullOrWhiteSpace(TargetPathBox.Text) && Directory.Exists(TargetPathBox.Text)) {
                    _ = StartScanAsync();
                }
            };
        }

        private void ScanBtn_Click(object sender, RoutedEventArgs e) {
            if (isScanning) {
                try { scanCts?.Cancel(); } catch { }
                return;
            }
            _ = StartScanAsync();
        }

        private async Task StartScanAsync() {
            string target = (TargetPathBox.Text ?? string.Empty).Trim();
            if (!Directory.Exists(target)) {
                SummaryText.Text = LocalizationStrings.ToastPathNotFound(target);
                SummaryText.Foreground = palette.DangerText;
                return;
            }

            isScanning = true;
            scanCts?.Dispose();
            scanCts = new CancellationTokenSource();
            CancellationToken ct = scanCts.Token;

            ScanBtn.Content = LocalizationStrings.DuplicateCancelButton;
            SetActionButtonsEnabled(false);
            SummaryText.Foreground = palette.SecondaryText;
            SummaryText.Text = LocalizationStrings.LoadingTitle;

            var progress = new Progress<string>(status => {
                if (isScanning) SummaryText.Text = status;
            });

            try {
                groups = await Task.Run(() =>
                    DuplicateFinderEngine.FindDuplicates(target, includeHidden: false, minFileSizeBytes: 1, cancellationToken: ct, statusProgress: progress), ct);
                RenderGroups();
            } catch (OperationCanceledException) {
                SummaryText.Text = LocalizationStrings.Cancel;
            } catch (Exception ex) {
                SummaryText.Text = ex.Message;
                SummaryText.Foreground = palette.DangerText;
            } finally {
                isScanning = false;
                ScanBtn.Content = LocalizationStrings.DuplicateScanButton;
            }
        }

        private void RenderGroups() {
            GroupsPanel.Children.Clear();
            bool hasGroups = groups.Count > 0;
            SetActionButtonsEnabled(hasGroups);

            if (!hasGroups) {
                SummaryText.Foreground = palette.SecondaryText;
                SummaryText.Text = LocalizationStrings.DuplicateEmpty;
                return;
            }

            UpdateSummary();

            int limit = Math.Min(groups.Count, 120);
            for (int gIdx = 0; gIdx < limit; gIdx++) {
                DuplicateGroup grp = groups[gIdx];
                var card = new SquircleBorder {
                    CornerRadius = 12,
                    Padding = new Thickness(12, 9, 12, 9),
                    Margin = new Thickness(0, 0, 0, 8),
                    Background = palette.SubtleSurface,
                    BorderBrush = palette.DividerBrush,
                    BorderThickness = new Thickness(1)
                };

                var stack = new StackPanel();
                var headerRow = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var titleText = new TextBlock {
                    Text = $"{grp.Files[0].FileName}  ({grp.Files.Count}×)",
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = palette.PrimaryText,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                Grid.SetColumn(titleText, 0);

                var sizePill = new SquircleBorder {
                    CornerRadius = 7.5,
                    Padding = new Thickness(8, 2, 8, 2),
                    Background = palette.ControlBackground
                };
                sizePill.Child = new TextBlock {
                    Text = $"{FileOperationsService.FormatByteSize(grp.FileSizeBytes)} each",
                    FontFamily = new FontFamily("Consolas, Segoe UI"),
                    FontSize = 11.5,
                    Foreground = palette.SecondaryText
                };
                Grid.SetColumn(sizePill, 1);
                headerRow.Children.Add(titleText);
                headerRow.Children.Add(sizePill);
                stack.Children.Add(headerRow);

                string scanRootNorm = (TargetPathBox.Text ?? string.Empty).Trim().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                foreach (DuplicateFileEntry file in grp.Files) {
                    DuplicateFileEntry captured = file;
                    string displayPath = captured.FullPath;
                    if (!string.IsNullOrEmpty(scanRootNorm)
                        && displayPath.StartsWith(scanRootNorm + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) {
                        displayPath = displayPath.Substring(scanRootNorm.Length + 1);
                    }
                    var fileRow = new Grid { Margin = new Thickness(2, 3, 2, 3) };
                    fileRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
                    fileRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    fileRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    var cb = new CheckBox {
                        IsChecked = captured.IsCheckedForRemoval,
                        Style = (Style)Resources["DupCheckStyle"],
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    cb.Checked += (_, __) => { captured.IsCheckedForRemoval = true; UpdateSummary(); };
                    cb.Unchecked += (_, __) => { captured.IsCheckedForRemoval = false; UpdateSummary(); };
                    Grid.SetColumn(cb, 0);

                    var pathText = new TextBlock {
                        Text = displayPath,
                        FontFamily = new FontFamily("Microsoft YaHei UI"),
                        FontSize = 13,
                        Foreground = palette.PrimaryText,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        VerticalAlignment = VerticalAlignment.Center,
                        ToolTip = captured.FullPath
                    };
                    Grid.SetColumn(pathText, 1);

                    var dateText = new TextBlock {
                        Text = captured.ModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                        FontFamily = new FontFamily("Consolas, Segoe UI"),
                        FontSize = 12,
                        Foreground = palette.MutedText,
                        Margin = new Thickness(10, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Grid.SetColumn(dateText, 2);

                    fileRow.Children.Add(cb);
                    fileRow.Children.Add(pathText);
                    fileRow.Children.Add(dateText);
                    stack.Children.Add(fileRow);
                }

                card.Child = stack;
                GroupsPanel.Children.Add(card);
            }
        }

        private void UpdateSummary() {
            int checkedCount = groups.Sum(g => g.Files.Count(f => f.IsCheckedForRemoval));
            long checkedBytes = groups.Sum(g => g.Files.Where(f => f.IsCheckedForRemoval).Sum(f => f.SizeBytes));
            SummaryText.Foreground = palette.SecondaryText;
            SummaryText.Text = LocalizationStrings.DuplicateSummary(
                groups.Count,
                checkedCount,
                FileOperationsService.FormatByteSize(checkedBytes));
            RecycleCheckedBtn.IsEnabled = checkedCount > 0;
        }

        private void KeepNewestBtn_Click(object sender, RoutedEventArgs e) {
            DuplicateFinderEngine.ApplyKeepStrategy(groups, DuplicateKeepStrategy.KeepNewest);
            RenderGroups();
        }

        private void KeepOldestBtn_Click(object sender, RoutedEventArgs e) {
            DuplicateFinderEngine.ApplyKeepStrategy(groups, DuplicateKeepStrategy.KeepOldest);
            RenderGroups();
        }

        private void KeepShortestBtn_Click(object sender, RoutedEventArgs e) {
            DuplicateFinderEngine.ApplyKeepStrategy(groups, DuplicateKeepStrategy.KeepShortestPath);
            RenderGroups();
        }

        private async void RecycleCheckedBtn_Click(object sender, RoutedEventArgs e) {
            var toDelete = groups
                .SelectMany(g => g.Files)
                .Where(f => f.IsCheckedForRemoval && File.Exists(f.FullPath))
                .Select(f => f.FullPath)
                .ToList();
            if (toDelete.Count == 0) return;

            bool confirmed = ThemedDialog.ShowConfirmDialog(
                this,
                palette,
                LocalizationStrings.DeleteConfirmTitle,
                LocalizationStrings.DeleteConfirmMessage(toDelete.Count, Path.GetFileName(toDelete[0]), permanent: false),
                LocalizationStrings.MenuDelete,
                isDanger: true);
            if (!confirmed) return;

            RecycleCheckedBtn.IsEnabled = false;
            FileOperationOutcome outcome = await Task.Run(() => FileOperationsService.DeleteItems(toDelete, permanent: false));
            if (outcome.Success) {
                DuplicatesRecycled?.Invoke(this, outcome.AffectedPaths.Count);
            }
            await StartScanAsync();
        }

        private void SetActionButtonsEnabled(bool enabled) {
            KeepNewestBtn.IsEnabled = enabled;
            KeepOldestBtn.IsEnabled = enabled;
            KeepShortestBtn.IsEnabled = enabled;
            RecycleCheckedBtn.IsEnabled = enabled;
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

        private void Dialog_PreviewKeyDown(object sender, KeyEventArgs e) {
            if (e.Key == Key.Escape) {
                e.Handled = true;
                Close();
            }
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
            if (e.LeftButton == MouseButtonState.Pressed) {
                try { DragMove(); } catch { }
            }
        }
    }
}
