using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WinFinder.Controls {
    public sealed class QuickJumpEntry {
        public string Category { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Subtitle { get; set; } = string.Empty;
        public string TargetPath { get; set; } = string.Empty;
        public Action Action { get; set; }
    }

    public partial class QuickJumpDialog : Window {
        private readonly ThemePalette palette;
        private readonly List<QuickJumpEntry> allEntries;
        private readonly List<QuickJumpEntry> filteredEntries = new List<QuickJumpEntry>();
        private readonly List<SquircleBorder> rowContainers = new List<SquircleBorder>();
        private readonly List<TextBlock> rowTitleBlocks = new List<TextBlock>();
        private readonly List<TextBlock> rowSubtitleBlocks = new List<TextBlock>();
        private readonly List<SquircleBorder> rowBadgeBorders = new List<SquircleBorder>();
        private readonly List<TextBlock> rowBadgeBlocks = new List<TextBlock>();
        private int selectedIndex = -1;
        private bool isClosing;

        public QuickJumpEntry SelectedEntry { get; private set; }

        public QuickJumpDialog(Window owner, ThemePalette themePalette, IEnumerable<QuickJumpEntry> entries) {
            InitializeComponent();
            Owner = owner;
            palette = themePalette ?? ThemePalettes.CreateLight();
            allEntries = (entries ?? Enumerable.Empty<QuickJumpEntry>()).ToList();

            Loaded += (_, __) => {
                QueryBox.Focus();
                RefreshList(string.Empty);
            };
        }

        private void QueryBox_TextChanged(object sender, TextChangedEventArgs e) {
            string text = QueryBox.Text ?? string.Empty;
            PlaceholderText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Visible : Visibility.Collapsed;
            RefreshList(text);
        }

        private void RefreshList(string rawQuery) {
            string query = (rawQuery ?? string.Empty).Trim();
            filteredEntries.Clear();

            if (!string.IsNullOrWhiteSpace(query) && Directory.Exists(query)) {
                filteredEntries.Add(new QuickJumpEntry {
                    Category = "Path",
                    Title = query,
                    Subtitle = query,
                    TargetPath = query
                });
            }

            if (string.IsNullOrEmpty(query)) {
                filteredEntries.AddRange(allEntries);
            } else {
                string[] tokens = query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (QuickJumpEntry entry in allEntries) {
                    if (MatchesAllTokens(entry, tokens)) {
                        filteredEntries.Add(entry);
                    }
                }
            }

            RenderEntries();
            selectedIndex = filteredEntries.Count > 0 ? 0 : -1;
            UpdateSelectionVisuals();
        }

        private static bool MatchesAllTokens(QuickJumpEntry entry, string[] tokens) {
            string title = entry.Title ?? string.Empty;
            string sub = entry.Subtitle ?? string.Empty;
            string cat = entry.Category ?? string.Empty;

            foreach (string token in tokens) {
                bool hit = title.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0
                    || sub.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0
                    || cat.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
                if (!hit) return false;
            }
            return true;
        }

        private void RenderEntries() {
            ResultsPanel.Children.Clear();
            rowContainers.Clear();
            rowTitleBlocks.Clear();
            rowSubtitleBlocks.Clear();
            rowBadgeBorders.Clear();
            rowBadgeBlocks.Clear();

            int limit = Math.Min(filteredEntries.Count, 40);
            for (int i = 0; i < limit; i++) {
                int idx = i;
                QuickJumpEntry item = filteredEntries[i];

                var container = new SquircleBorder {
                    CornerRadius = 12,
                    Padding = new Thickness(12, 8, 12, 8),
                    Margin = new Thickness(0, 1.5, 0, 1.5),
                    Background = Brushes.Transparent,
                    Cursor = Cursors.Hand
                };

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var badgeBorder = new SquircleBorder {
                    CornerRadius = 8,
                    Padding = new Thickness(8, 3, 8, 3),
                    Margin = new Thickness(0, 0, 10, 0),
                    Background = palette.SubtleSurface,
                    VerticalAlignment = VerticalAlignment.Center
                };
                var badgeText = new TextBlock {
                    Text = item.Category,
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = palette.SecondaryText
                };
                badgeBorder.Child = badgeText;
                Grid.SetColumn(badgeBorder, 0);

                var titleText = new TextBlock {
                    Text = item.Title,
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 14.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = palette.PrimaryText,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                Grid.SetColumn(titleText, 1);

                var subtitleText = new TextBlock {
                    Text = item.Subtitle,
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 12.5,
                    Foreground = palette.MutedText,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(12, 0, 0, 0),
                    MaxWidth = 220,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                Grid.SetColumn(subtitleText, 2);

                grid.Children.Add(badgeBorder);
                grid.Children.Add(titleText);
                grid.Children.Add(subtitleText);
                container.Child = grid;

                container.MouseEnter += (_, __) => {
                    selectedIndex = idx;
                    UpdateSelectionVisuals();
                };
                container.MouseLeftButtonUp += (_, e) => {
                    e.Handled = true;
                    AcceptIndex(idx);
                };

                ResultsPanel.Children.Add(container);
                rowContainers.Add(container);
                rowTitleBlocks.Add(titleText);
                rowSubtitleBlocks.Add(subtitleText);
                rowBadgeBorders.Add(badgeBorder);
                rowBadgeBlocks.Add(badgeText);
            }
        }

        private void UpdateSelectionVisuals() {
            for (int i = 0; i < rowContainers.Count; i++) {
                bool isSel = i == selectedIndex;
                rowContainers[i].Background = isSel ? palette.SidebarSelected : Brushes.Transparent;
                rowTitleBlocks[i].Foreground = isSel ? palette.SidebarSelectedText : palette.PrimaryText;
                rowTitleBlocks[i].FontWeight = isSel ? FontWeights.SemiBold : FontWeights.Medium;
                rowSubtitleBlocks[i].Foreground = isSel ? palette.SidebarSelectedText : palette.MutedText;
                rowBadgeBorders[i].Background = isSel ? palette.ControlActiveBackground : palette.SubtleSurface;
                rowBadgeBlocks[i].Foreground = isSel ? palette.SidebarSelectedText : palette.SecondaryText;
            }

            if (selectedIndex >= 0 && selectedIndex < rowContainers.Count) {
                rowContainers[selectedIndex].BringIntoView();
            }
        }

        private void AcceptIndex(int idx) {
            if (isClosing || idx < 0 || idx >= filteredEntries.Count) return;
            isClosing = true;
            SelectedEntry = filteredEntries[idx];
            DialogResult = true;
            Close();
        }

        private void Dialog_PreviewKeyDown(object sender, KeyEventArgs e) {
            if (e.Key == Key.Escape) {
                e.Handled = true;
                if (!isClosing) {
                    isClosing = true;
                    DialogResult = false;
                    Close();
                }
                return;
            }

            if (e.Key == Key.Down) {
                e.Handled = true;
                if (rowContainers.Count > 0) {
                    selectedIndex = (selectedIndex + 1) % rowContainers.Count;
                    UpdateSelectionVisuals();
                }
                return;
            }

            if (e.Key == Key.Up) {
                e.Handled = true;
                if (rowContainers.Count > 0) {
                    selectedIndex = selectedIndex <= 0 ? rowContainers.Count - 1 : selectedIndex - 1;
                    UpdateSelectionVisuals();
                }
                return;
            }

            if (e.Key == Key.Enter) {
                e.Handled = true;
                if (selectedIndex >= 0 && selectedIndex < filteredEntries.Count) {
                    AcceptIndex(selectedIndex);
                } else if (filteredEntries.Count > 0) {
                    AcceptIndex(0);
                }
            }
        }

        private void Dialog_Deactivated(object sender, EventArgs e) {
            if (!isClosing && IsLoaded) {
                isClosing = true;
                try {
                    DialogResult = false;
                } catch {
                }
                Close();
            }
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
            if (e.OriginalSource is TextBox) return;
            if (e.LeftButton == MouseButtonState.Pressed) {
                try { DragMove(); } catch { }
            }
        }
    }
}
