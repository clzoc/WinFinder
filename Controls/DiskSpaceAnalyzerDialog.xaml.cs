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
    public partial class DiskSpaceAnalyzerDialog : Window {
        public event EventHandler<string> NavigateToFolderRequested;

        private readonly ThemePalette palette;
        private readonly string initialPath;
        private DiskSpaceNode rootNode;
        private DiskSpaceNode currentNode;
        private CancellationTokenSource scanCts;

        public DiskSpaceAnalyzerDialog(Window owner, ThemePalette themePalette, string targetDirectory) {
            InitializeComponent();
            Owner = owner;
            palette = themePalette ?? ThemePalettes.CreateLight();
            initialPath = targetDirectory ?? string.Empty;
            CurrentPathText.Text = initialPath;

            Closed += (_, __) => { try { scanCts?.Cancel(); scanCts?.Dispose(); } catch { } };
            Loaded += (_, __) => _ = RunAnalysisAsync(initialPath);
        }

        private void RescanBtn_Click(object sender, RoutedEventArgs e) {
            string path = currentNode?.FullPath ?? initialPath;
            _ = RunAnalysisAsync(path);
        }

        private void UpBtn_Click(object sender, RoutedEventArgs e) {
            if (currentNode?.Parent != null) {
                ShowNode(currentNode.Parent);
            }
        }

        private void OpenInFinderBtn_Click(object sender, RoutedEventArgs e) {
            string path = currentNode?.FullPath ?? initialPath;
            if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path)) {
                NavigateToFolderRequested?.Invoke(this, path);
                Close();
            }
        }

        private async Task RunAnalysisAsync(string path) {
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;

            scanCts?.Cancel();
            scanCts?.Dispose();
            scanCts = new CancellationTokenSource();
            CancellationToken ct = scanCts.Token;

            RescanBtn.IsEnabled = false;
            UpBtn.IsEnabled = false;
            TreemapCanvas.Children.Clear();
            TopItemsPanel.Children.Clear();
            TreemapStatusText.Text = LocalizationStrings.LoadingTitle;
            TreemapStatusText.Visibility = Visibility.Visible;
            SummaryText.Text = LocalizationStrings.LoadingTitle;

            var progress = new Progress<string>(msg => {
                TreemapStatusText.Text = msg;
                SummaryText.Text = msg;
            });

            try {
                rootNode = await Task.Run(() => DiskSpaceAnalyzer.Analyze(path, ct, progress), ct);
                if (!ct.IsCancellationRequested && rootNode != null) {
                    ShowNode(rootNode);
                }
            } catch (OperationCanceledException) {
            } catch (Exception ex) {
                TreemapStatusText.Text = ex.Message;
            } finally {
                RescanBtn.IsEnabled = true;
            }
        }

        private void ShowNode(DiskSpaceNode node) {
            currentNode = node;
            if (node == null) return;

            CurrentPathText.Text = node.FullPath;
            CurrentPathText.ToolTip = node.FullPath;
            UpBtn.IsEnabled = node.Parent != null;
            SummaryText.Text = LocalizationStrings.AnalyzerSummary(
                FileOperationsService.FormatByteSize(node.SizeBytes),
                node.FileCount,
                node.DirectoryCount);

            RenderTreemap();
            RenderTopItemsList();
        }

        private void TreemapCanvas_SizeChanged(object sender, SizeChangedEventArgs e) {
            if (currentNode != null) {
                RenderTreemap();
            }
        }

        private void RenderTreemap() {
            TreemapCanvas.Children.Clear();
            if (currentNode == null) return;

            double w = TreemapCanvas.ActualWidth;
            double h = TreemapCanvas.ActualHeight;
            if (w < 20 || h < 20) return;

            List<TreemapTile> tiles = DiskSpaceAnalyzer.ComputeTreemapLayout(currentNode, w, h, gap: 4.5, maxTiles: 26);
            if (tiles.Count == 0) {
                TreemapStatusText.Text = LocalizationStrings.EmptyFolderTitle;
                TreemapStatusText.Visibility = Visibility.Visible;
                return;
            }

            TreemapStatusText.Visibility = Visibility.Collapsed;
            bool isDark = palette.Mode == ThemeMode.Dark;

            foreach (TreemapTile tile in tiles) {
                TreemapTile captured = tile;
                Color baseColor = (Color)ColorConverter.ConvertFromString(tile.ColorHex);
                var normalFill = new SolidColorBrush(Color.FromArgb(isDark ? (byte)165 : (byte)205, baseColor.R, baseColor.G, baseColor.B));
                var hoverFill = new SolidColorBrush(Color.FromArgb(isDark ? (byte)215 : (byte)238, baseColor.R, baseColor.G, baseColor.B));
                var borderStroke = new SolidColorBrush(Color.FromArgb(145, 255, 255, 255));
                normalFill.Freeze();
                hoverFill.Freeze();
                borderStroke.Freeze();

                double radius = Math.Min(12.0, Math.Min(tile.Width, tile.Height) * 0.36);
                var box = new SquircleBorder {
                    Width = tile.Width,
                    Height = tile.Height,
                    CornerRadius = Math.Max(3.0, radius),
                    Background = normalFill,
                    BorderBrush = borderStroke,
                    BorderThickness = new Thickness(0.8),
                    Padding = new Thickness(8, 6, 8, 6),
                    ClipChild = true,
                    Cursor = tile.Node.IsDirectory ? Cursors.Hand : Cursors.Arrow,
                    ToolTip = $"{tile.Node.Name}\n{FileOperationsService.FormatByteSize(tile.Node.SizeBytes)} ({tile.ShareRatio * 100.0:0.1}%)"
                };

                if (tile.Width >= 56 && tile.Height >= 34) {
                    var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
                    stack.Children.Add(new TextBlock {
                        Text = tile.Node.Name,
                        Foreground = Brushes.White,
                        FontFamily = new FontFamily("Microsoft YaHei UI"),
                        FontSize = tile.Width > 140 ? 13.5 : 12,
                        FontWeight = FontWeights.SemiBold,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                    if (tile.Height >= 52) {
                        stack.Children.Add(new TextBlock {
                            Text = $"{FileOperationsService.FormatByteSize(tile.Node.SizeBytes)} · {tile.ShareRatio * 100.0:0.#}%",
                            Foreground = new SolidColorBrush(Color.FromArgb(225, 255, 255, 255)),
                            FontFamily = new FontFamily("Consolas, Segoe UI"),
                            FontSize = 11.5,
                            Margin = new Thickness(0, 2, 0, 0),
                            TextTrimming = TextTrimming.CharacterEllipsis
                        });
                    }
                    box.Child = stack;
                }

                box.MouseEnter += (_, __) => box.Background = hoverFill;
                box.MouseLeave += (_, __) => box.Background = normalFill;
                if (tile.Node.IsDirectory) {
                    box.MouseLeftButtonUp += (_, e) => {
                        e.Handled = true;
                        ShowNode(captured.Node);
                    };
                }

                Canvas.SetLeft(box, tile.X);
                Canvas.SetTop(box, tile.Y);
                TreemapCanvas.Children.Add(box);
            }
        }

        private void RenderTopItemsList() {
            TopItemsPanel.Children.Clear();
            if (currentNode == null) return;

            long total = Math.Max(1, currentNode.SizeBytes);
            var top = currentNode.Children.Take(50).ToList();

            foreach (DiskSpaceNode child in top) {
                DiskSpaceNode captured = child;
                double pct = (double)child.SizeBytes / total;

                var rowCard = new SquircleBorder {
                    CornerRadius = 10,
                    Padding = new Thickness(9, 6, 9, 6),
                    Margin = new Thickness(0, 1.5, 0, 1.5),
                    Background = Brushes.Transparent,
                    Cursor = child.IsDirectory ? Cursors.Hand : Cursors.Arrow,
                    ToolTip = child.FullPath
                };

                var stack = new StackPanel();
                var topLine = new Grid();
                topLine.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
                topLine.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                topLine.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var icon = new Image {
                    Width = 17,
                    Height = 17,
                    VerticalAlignment = VerticalAlignment.Center,
                    Source = child.IsDirectory
                        ? FolderIconFactory.GetFolderIcon(child.FullPath, FileMetadataStore.Default.GetTag(child.FullPath), 48)
                        : PlaceholderIconFactory.GetPlaceholder(Path.GetExtension(child.Name), false)
                };
                RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
                Grid.SetColumn(icon, 0);

                var nameText = new TextBlock {
                    Text = child.Name,
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 13,
                    FontWeight = child.IsDirectory ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = palette.PrimaryText,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(5, 0, 6, 0)
                };
                Grid.SetColumn(nameText, 1);

                var sizeText = new TextBlock {
                    Text = $"{FileOperationsService.FormatByteSize(child.SizeBytes)} ({pct * 100.0:0.#}%)",
                    FontFamily = new FontFamily("Consolas, Segoe UI"),
                    FontSize = 11.5,
                    Foreground = palette.SecondaryText,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(sizeText, 2);

                topLine.Children.Add(icon);
                topLine.Children.Add(nameText);
                topLine.Children.Add(sizeText);
                stack.Children.Add(topLine);

                // Proportional smooth squircle bar
                var track = new SquircleBorder {
                    Height = 4,
                    CornerRadius = 1.8,
                    Margin = new Thickness(27, 4, 0, 0),
                    Background = palette.DividerBrush,
                    ClipChild = true
                };
                var barGrid = new Grid();
                barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.01, pct), GridUnitType.Star) });
                barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, 1.0 - pct), GridUnitType.Star) });
                var barFill = new SquircleBorder { CornerRadius = 1.8, Background = palette.AccentBrush };
                Grid.SetColumn(barFill, 0);
                barGrid.Children.Add(barFill);
                track.Child = barGrid;
                stack.Children.Add(track);

                rowCard.Child = stack;
                rowCard.MouseEnter += (_, __) => rowCard.Background = palette.ListHoverBackground;
                rowCard.MouseLeave += (_, __) => rowCard.Background = Brushes.Transparent;
                if (child.IsDirectory) {
                    rowCard.MouseLeftButtonUp += (_, e) => {
                        e.Handled = true;
                        ShowNode(captured);
                    };
                }

                TopItemsPanel.Children.Add(rowCard);
            }
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

        private void Dialog_PreviewKeyDown(object sender, KeyEventArgs e) {
            if (e.Key == Key.Escape) {
                e.Handled = true;
                Close();
            } else if (e.Key == Key.Back && currentNode?.Parent != null) {
                e.Handled = true;
                ShowNode(currentNode.Parent);
            }
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
            if (e.LeftButton == MouseButtonState.Pressed) {
                try { DragMove(); } catch { }
            }
        }
    }
}
