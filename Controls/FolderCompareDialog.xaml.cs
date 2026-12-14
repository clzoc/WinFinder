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
    public partial class FolderCompareDialog : Window {
        public event EventHandler<int> SyncCompleted;

        private readonly ThemePalette palette;
        private List<FolderCompareItem> allItems = new List<FolderCompareItem>();
        private CancellationTokenSource workCts;

        public FolderCompareDialog(Window owner, ThemePalette themePalette, string initialLeftPath, string initialRightPath) {
            InitializeComponent();
            Owner = owner;
            palette = themePalette ?? ThemePalettes.CreateLight();
            LeftPathBox.Text = initialLeftPath ?? string.Empty;
            RightPathBox.Text = initialRightPath ?? string.Empty;

            Closed += (_, __) => { try { workCts?.Cancel(); workCts?.Dispose(); } catch { } };
            Loaded += (_, __) => {
                if (!string.IsNullOrWhiteSpace(LeftPathBox.Text)
                    && !string.IsNullOrWhiteSpace(RightPathBox.Text)
                    && Directory.Exists(LeftPathBox.Text)
                    && Directory.Exists(RightPathBox.Text)) {
                    _ = RunCompareAsync();
                }
            };
        }

        private void SwapPathsBtn_Click(object sender, RoutedEventArgs e) {
            string tmp = LeftPathBox.Text;
            LeftPathBox.Text = RightPathBox.Text;
            RightPathBox.Text = tmp;
        }

        private void FilterChanged(object sender, RoutedEventArgs e) {
            if (IsLoaded) {
                RenderResults();
            }
        }

        private void RunCompareBtn_Click(object sender, RoutedEventArgs e) {
            _ = RunCompareAsync();
        }

        private async Task RunCompareAsync() {
            string left = (LeftPathBox.Text ?? string.Empty).Trim();
            string right = (RightPathBox.Text ?? string.Empty).Trim();
            if (!Directory.Exists(left) || !Directory.Exists(right)) {
                SummaryText.Text = LocalizationStrings.ToastPathNotFound(!Directory.Exists(left) ? left : right);
                SummaryText.Foreground = palette.DangerText;
                return;
            }

            workCts?.Cancel();
            workCts?.Dispose();
            workCts = new CancellationTokenSource();
            CancellationToken ct = workCts.Token;

            SetBusy(true);
            SummaryText.Foreground = palette.SecondaryText;
            SummaryText.Text = LocalizationStrings.LoadingTitle;

            var opts = new FolderCompareOptions {
                Recursive = RecursiveCheck.IsChecked == true,
                UseContentHash = HashCheck.IsChecked == true,
                IncludeHidden = false
            };

            try {
                allItems = await Task.Run(() => FolderCompareEngine.Compare(left, right, opts, ct), ct);
                RenderResults();
            } catch (OperationCanceledException) {
            } catch (Exception ex) {
                SummaryText.Text = ex.Message;
                SummaryText.Foreground = palette.DangerText;
            } finally {
                SetBusy(false);
            }
        }

        private void RenderResults() {
            ResultsPanel.Children.Clear();
            bool hideIdentical = HideIdenticalCheck.IsChecked == true;
            var visible = hideIdentical
                ? allItems.Where(i => i.DiffKind != FolderDiffKind.Identical).ToList()
                : allItems;

            int diffs = allItems.Count(i => i.DiffKind != FolderDiffKind.Identical);
            SummaryText.Foreground = palette.SecondaryText;
            SummaryText.Text = LocalizationStrings.CompareSummary(diffs, allItems.Count);
            bool canSync = diffs > 0;
            SyncL2RBtn.IsEnabled = canSync;
            SyncR2LBtn.IsEnabled = canSync;
            SyncBiBtn.IsEnabled = canSync;

            int limit = Math.Min(visible.Count, 300);
            for (int i = 0; i < limit; i++) {
                FolderCompareItem item = visible[i];
                var rowBg = new SquircleBorder {
                    CornerRadius = 10,
                    Padding = new Thickness(10, 6, 10, 6),
                    Margin = new Thickness(0, 1.5, 0, 1.5),
                    Background = i % 2 == 1 ? palette.ListAlternateBackground : Brushes.Transparent
                };

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(108) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(108) });

                if (item.DiffKind != FolderDiffKind.Identical) {
                    var cb = new CheckBox {
                        IsChecked = item.IsChecked,
                        Style = (Style)Resources["CompareCheckStyle"],
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    cb.Checked += (_, __) => item.IsChecked = true;
                    cb.Unchecked += (_, __) => item.IsChecked = false;
                    Grid.SetColumn(cb, 0);
                    grid.Children.Add(cb);
                }

                string badgeLabel;
                string badgeHex;
                GetDiffStyle(item.DiffKind, out badgeLabel, out badgeHex);

                var badge = new SquircleBorder {
                    CornerRadius = 7.5,
                    Padding = new Thickness(7, 2.5, 7, 2.5),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center,
                    Background = CreateTranslucentBrush(badgeHex, 42)
                };
                badge.Child = new TextBlock {
                    Text = badgeLabel,
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(badgeHex))
                };
                Grid.SetColumn(badge, 1);

                var pathText = new TextBlock {
                    Text = item.RelativePath,
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 13.5,
                    Foreground = item.DiffKind == FolderDiffKind.Identical ? palette.MutedText : palette.PrimaryText,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = item.RelativePath
                };
                Grid.SetColumn(pathText, 2);

                var leftInfo = new TextBlock {
                    Text = item.LeftSize.HasValue ? FileOperationsService.FormatByteSize(item.LeftSize.Value) : "—",
                    FontFamily = new FontFamily("Consolas, Segoe UI"),
                    FontSize = 12.5,
                    Foreground = palette.SecondaryText,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(6, 0, 6, 0)
                };
                Grid.SetColumn(leftInfo, 3);

                var rightInfo = new TextBlock {
                    Text = item.RightSize.HasValue ? FileOperationsService.FormatByteSize(item.RightSize.Value) : "—",
                    FontFamily = new FontFamily("Consolas, Segoe UI"),
                    FontSize = 12.5,
                    Foreground = palette.SecondaryText,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(rightInfo, 4);

                grid.Children.Add(badge);
                grid.Children.Add(pathText);
                grid.Children.Add(leftInfo);
                grid.Children.Add(rightInfo);
                rowBg.Child = grid;
                ResultsPanel.Children.Add(rowBg);
            }
        }

        private static void GetDiffStyle(FolderDiffKind kind, out string label, out string hex) {
            switch (kind) {
                case FolderDiffKind.LeftOnly: label = LocalizationStrings.CompareStatusLeftOnly; hex = "#22C55E"; break;
                case FolderDiffKind.RightOnly: label = LocalizationStrings.CompareStatusRightOnly; hex = "#38BDF8"; break;
                case FolderDiffKind.LeftNewer: label = LocalizationStrings.CompareStatusLeftNewer; hex = "#F59E0B"; break;
                case FolderDiffKind.RightNewer: label = LocalizationStrings.CompareStatusRightNewer; hex = "#A855F7"; break;
                case FolderDiffKind.Different: label = LocalizationStrings.CompareStatusDifferent; hex = "#EF4444"; break;
                default: label = LocalizationStrings.CompareStatusIdentical; hex = "#71717A"; break;
            }
        }

        private static SolidColorBrush CreateTranslucentBrush(string hex, byte alpha) {
            Color c = (Color)ColorConverter.ConvertFromString(hex);
            var b = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
            b.Freeze();
            return b;
        }

        private void SyncL2RBtn_Click(object sender, RoutedEventArgs e) => _ = RunSyncAsync(FolderSyncDirection.LeftToRight);
        private void SyncR2LBtn_Click(object sender, RoutedEventArgs e) => _ = RunSyncAsync(FolderSyncDirection.RightToLeft);
        private void SyncBiBtn_Click(object sender, RoutedEventArgs e) => _ = RunSyncAsync(FolderSyncDirection.BidirectionalKeepNewer);

        private async Task RunSyncAsync(FolderSyncDirection direction) {
            string left = (LeftPathBox.Text ?? string.Empty).Trim();
            string right = (RightPathBox.Text ?? string.Empty).Trim();
            if (!Directory.Exists(left) || !Directory.Exists(right)) return;

            SetBusy(true);
            try {
                FolderSyncResult res = await Task.Run(() =>
                    FolderCompareEngine.ExecuteSync(allItems, left, right, direction, CancellationToken.None));
                SyncCompleted?.Invoke(this, res.UpdatedFiles);
                await RunCompareAsync();
            } finally {
                SetBusy(false);
            }
        }

        private void SetBusy(bool busy) {
            RunCompareBtn.IsEnabled = !busy;
            if (busy) {
                SyncL2RBtn.IsEnabled = false;
                SyncR2LBtn.IsEnabled = false;
                SyncBiBtn.IsEnabled = false;
            }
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
