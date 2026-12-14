using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinFinder.Utilities;

namespace WinFinder.Controls {
    public partial class BatchRenameDialog : Window {
        private readonly IReadOnlyList<string> sourcePaths;
        private readonly ThemePalette palette;
        private IReadOnlyList<BatchRenamePreviewItem> currentPlan = Array.Empty<BatchRenamePreviewItem>();
        private bool isInitialized;

        public IReadOnlyList<BatchRenamePreviewItem> AcceptedPlan { get; private set; }

        public BatchRenameDialog(Window owner, ThemePalette themePalette, IEnumerable<string> paths) {
            InitializeComponent();
            Owner = owner;
            palette = themePalette ?? ThemePalettes.CreateLight();
            sourcePaths = (paths ?? Enumerable.Empty<string>()).ToList();

            CaseCombo.Items.Add(LocalizationStrings.BatchRenameCaseUnchanged);
            CaseCombo.Items.Add(LocalizationStrings.BatchRenameCaseLower);
            CaseCombo.Items.Add(LocalizationStrings.BatchRenameCaseUpper);
            CaseCombo.Items.Add(LocalizationStrings.BatchRenameCaseTitle);
            CaseCombo.SelectedIndex = 0;

            NumberModeCombo.Items.Add(LocalizationStrings.BatchRenameNumberNone);
            NumberModeCombo.Items.Add(LocalizationStrings.BatchRenameNumberPrefix);
            NumberModeCombo.Items.Add(LocalizationStrings.BatchRenameNumberSuffix);
            NumberModeCombo.SelectedIndex = 0;

            isInitialized = true;
            RefreshPreview();
            Loaded += (_, __) => FindBox.Focus();
        }

        private void RuleInput_Changed(object sender, EventArgs e) {
            if (!isInitialized) return;
            RefreshPreview();
        }

        private void RefreshPreview() {
            int.TryParse(StartNumBox.Text, out int startNum);
            int.TryParse(PadDigitsBox.Text, out int padDigits);
            if (padDigits < 1) padDigits = 1;

            var options = new BatchRenameOptions {
                FindText = FindBox.Text ?? string.Empty,
                ReplaceText = ReplaceBox.Text ?? string.Empty,
                UseRegex = RegexCheck.IsChecked == true,
                CaseSensitive = CaseSensitiveCheck.IsChecked == true,
                IncludeExtension = IncludeExtCheck.IsChecked == true,
                Prefix = PrefixBox.Text ?? string.Empty,
                Suffix = SuffixBox.Text ?? string.Empty,
                CaseMode = (BatchRenameCaseMode)Math.Max(0, CaseCombo.SelectedIndex),
                NumberPlacement = (BatchRenameNumberPlacement)Math.Max(0, NumberModeCombo.SelectedIndex),
                NumberStart = startNum,
                NumberStep = 1,
                NumberPadDigits = padDigits,
                NumberSeparator = "_"
            };

            currentPlan = BatchRenameEngine.BuildPreview(sourcePaths, options, out string regexErr);

            if (!string.IsNullOrEmpty(regexErr)) {
                RegexErrorText.Text = regexErr;
                RegexErrorText.Visibility = Visibility.Visible;
            } else {
                RegexErrorText.Visibility = Visibility.Collapsed;
            }

            RenderPreviewRows(currentPlan);

            int changed = currentPlan.Count(p => p.IsChanged);
            int conflicts = currentPlan.Count(p => p.HasConflict);
            SummaryText.Text = LocalizationStrings.BatchRenameSummary(changed, conflicts);
            SummaryText.Foreground = conflicts > 0 ? palette.DangerText : palette.SecondaryText;
            ApplyButton.IsEnabled = changed > 0 && conflicts == 0 && string.IsNullOrEmpty(regexErr);
        }

        private void RenderPreviewRows(IReadOnlyList<BatchRenamePreviewItem> plan) {
            PreviewRowsPanel.Children.Clear();
            int limit = Math.Min(plan.Count, 200);

            for (int i = 0; i < limit; i++) {
                BatchRenamePreviewItem item = plan[i];
                var rowBorder = new SquircleBorder {
                    CornerRadius = 9.5,
                    Padding = new Thickness(9, 6, 9, 6),
                    Margin = new Thickness(0, 1, 0, 1),
                    Background = item.HasConflict
                        ? palette.DangerHoverBackground
                        : (i % 2 == 1 ? palette.ListAlternateBackground : Brushes.Transparent)
                };

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var oldText = new TextBlock {
                    Text = item.OriginalName,
                    Foreground = palette.SecondaryText,
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 12,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                };

                var arrow = new TextBlock {
                    Text = "→",
                    Foreground = item.IsChanged ? palette.AccentBrush : palette.MutedText,
                    FontSize = 12,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };

                var newText = new TextBlock {
                    Text = item.HasConflict ? $"{item.NewName}  ({item.StatusMessage})" : item.NewName,
                    Foreground = item.HasConflict
                        ? palette.DangerText
                        : (item.IsChanged ? palette.AccentBrush : palette.MutedText),
                    FontWeight = item.IsChanged ? FontWeights.SemiBold : FontWeights.Normal,
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 12,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                };

                Grid.SetColumn(oldText, 0);
                Grid.SetColumn(arrow, 1);
                Grid.SetColumn(newText, 2);
                grid.Children.Add(oldText);
                grid.Children.Add(arrow);
                grid.Children.Add(newText);

                rowBorder.Child = grid;
                PreviewRowsPanel.Children.Add(rowBorder);
            }
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
            if (e.LeftButton == MouseButtonState.Pressed) {
                try { DragMove(); } catch { }
            }
        }

        private void Dialog_PreviewKeyDown(object sender, KeyEventArgs e) {
            if (e.Key == Key.Escape) {
                e.Handled = true;
                DialogResult = false;
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e) {
            DialogResult = false;
        }

        private void ApplyButton_Click(object sender, RoutedEventArgs e) {
            AcceptedPlan = currentPlan;
            DialogResult = true;
        }
    }
}
