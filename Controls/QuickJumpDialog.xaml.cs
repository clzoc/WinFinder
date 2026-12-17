using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

using WinFinder.Backend;
using WinFinder.Utilities;

namespace WinFinder.Controls {
    public sealed class QuickJumpEntry {
        public string Category { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Subtitle { get; set; } = string.Empty;
        public string TargetPath { get; set; } = string.Empty;
        public Action Action { get; set; }
        public bool IsCommand { get; set; }
        public bool RevealFile { get; set; }

        public static int Score(QuickJumpEntry entry, string query) {
            if (entry == null) return 0;
            string q = (query ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(q)) return 1;

            string title = entry.Title ?? string.Empty;
            string sub = entry.Subtitle ?? string.Empty;
            string cat = entry.Category ?? string.Empty;

            string[] tokens = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            int totalScore = 0;
            foreach (string token in tokens) {
                int tokenScore = ScoreToken(title, sub, cat, token);
                if (tokenScore <= 0) {
                    return 0;
                }
                totalScore += tokenScore;
            }
            return totalScore;
        }

        private static int ScoreToken(string title, string sub, string cat, string token) {
            if (string.Equals(title, token, StringComparison.OrdinalIgnoreCase)) {
                return 1000;
            }
            if (title.StartsWith(token, StringComparison.OrdinalIgnoreCase)) {
                return 650;
            }
            int titleIdx = title.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            if (titleIdx > 0) {
                char prev = title[titleIdx - 1];
                bool wordBoundary = prev == ' ' || prev == '-' || prev == '_' || prev == '.' || prev == '\\' || prev == '/';
                return wordBoundary ? 420 : 280;
            }
            if (sub.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0) {
                return 170;
            }
            if (cat.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0) {
                return 130;
            }
            if (IsSubsequenceMatch(title, token)) {
                return 80;
            }
            return 0;
        }

        private static bool IsSubsequenceMatch(string text, string pattern) {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(pattern) || pattern.Length > text.Length) {
                return false;
            }
            int pi = 0;
            for (int ti = 0; ti < text.Length && pi < pattern.Length; ti++) {
                if (char.ToLowerInvariant(text[ti]) == char.ToLowerInvariant(pattern[pi])) {
                    pi++;
                }
            }
            return pi == pattern.Length;
        }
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

            bool commandsOnly = query.StartsWith(">", StringComparison.Ordinal);
            string effectiveQuery = commandsOnly ? query.Substring(1).Trim() : query;

            if (!commandsOnly && !string.IsNullOrWhiteSpace(effectiveQuery)) {
                string resolvedPath = FileOperationsService.ResolveSmartDirectoryInput(effectiveQuery);
                if (!string.IsNullOrWhiteSpace(resolvedPath)) {
                    if (Directory.Exists(resolvedPath)) {
                        filteredEntries.Add(new QuickJumpEntry {
                            Category = "Path",
                            Title = Path.GetFileName(resolvedPath.TrimEnd('\\')) is string n && !string.IsNullOrWhiteSpace(n) ? n : resolvedPath,
                            Subtitle = resolvedPath,
                            TargetPath = resolvedPath
                        });
                    } else if (File.Exists(resolvedPath)) {
                        filteredEntries.Add(new QuickJumpEntry {
                            Category = LocalizationStrings.QuickJumpCategoryFile,
                            Title = Path.GetFileName(resolvedPath),
                            Subtitle = resolvedPath,
                            TargetPath = resolvedPath,
                            RevealFile = true
                        });
                    }
                }
            }

            IEnumerable<QuickJumpEntry> pool = commandsOnly
                ? allEntries.Where(e => e.IsCommand || e.Action != null)
                : allEntries;

            if (string.IsNullOrEmpty(effectiveQuery)) {
                filteredEntries.AddRange(pool);
            } else {
                var scored = new List<Tuple<int, int, QuickJumpEntry>>();
                int order = 0;
                foreach (QuickJumpEntry entry in pool) {
                    int score = QuickJumpEntry.Score(entry, effectiveQuery);
                    if (score > 0) {
                        scored.Add(Tuple.Create(score, order, entry));
                    }
                    order++;
                }
                scored.Sort((a, b) => {
                    int cmp = b.Item1.CompareTo(a.Item1);
                    return cmp != 0 ? cmp : a.Item2.CompareTo(b.Item2);
                });
                foreach (var item in scored) {
                    filteredEntries.Add(item.Item3);
                }
            }

            RenderEntries();
            selectedIndex = filteredEntries.Count > 0 ? 0 : -1;
            UpdateSelectionVisuals();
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
