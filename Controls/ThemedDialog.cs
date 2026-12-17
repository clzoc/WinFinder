using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using WinFinder.Backend;
using WinFinder.Utilities;

namespace WinFinder.Controls {
    public static class ThemedDialog {
        public static string ShowTextPrompt(Window owner, ThemePalette palette, string title, string prompt, string defaultText = "") {
            palette = palette ?? ThemePalettes.CreateLight();
            string result = null;

            var dialog = CreateBaseDialog(owner, palette, 400, 174);
            var root = new StackPanel { Margin = new Thickness(20, 18, 20, 18) };
            root.Children.Add(new TextBlock {
                Text = title ?? string.Empty,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 15.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = palette.PrimaryText,
                Margin = new Thickness(0, 0, 0, 6)
            });
            root.Children.Add(new TextBlock {
                Text = prompt ?? string.Empty,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 13,
                Foreground = palette.SecondaryText,
                Margin = new Thickness(0, 0, 0, 10)
            });

            var textBox = new TextBox {
                Text = defaultText ?? string.Empty,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 14,
                Foreground = palette.PrimaryText,
                CaretBrush = palette.AccentBrush,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(8, 6, 8, 6),
                VerticalContentAlignment = VerticalAlignment.Center
            };

            var inputFrame = new SquircleBorder {
                CornerRadius = 11.5,
                Background = palette.InputBackground,
                BorderBrush = palette.InputFocusBorder,
                BorderThickness = new Thickness(1.5),
                Child = textBox
            };

            var buttonRow = new StackPanel {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 14, 0, 0)
            };

            Button cancelBtn = CreateActionButton(LocalizationStrings.Cancel, palette, isPrimary: false, isDanger: false);
            cancelBtn.Margin = new Thickness(0, 0, 8, 0);
            cancelBtn.Click += (_, __) => dialog.DialogResult = false;

            Button confirmBtn = CreateActionButton(LocalizationStrings.Confirm, palette, isPrimary: true, isDanger: false);
            Action tryAccept = () => {
                string candidate = (textBox.Text ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(candidate)) return;
                result = candidate;
                dialog.DialogResult = true;
            };
            confirmBtn.Click += (_, __) => tryAccept();
            textBox.KeyDown += (_, e) => {
                if (e.Key == Key.Enter) { e.Handled = true; tryAccept(); }
                else if (e.Key == Key.Escape) { e.Handled = true; dialog.DialogResult = false; }
            };

            buttonRow.Children.Add(cancelBtn);
            buttonRow.Children.Add(confirmBtn);
            root.Children.Add(inputFrame);
            root.Children.Add(buttonRow);

            SetDialogBody(dialog, palette, root);
            dialog.Loaded += (_, __) => { textBox.Focus(); textBox.SelectAll(); };
            return dialog.ShowDialog() == true ? result : null;
        }

        public static string ShowRenameDialog(Window owner, ThemePalette palette, string currentName, bool isDirectory) {
            palette = palette ?? ThemePalettes.CreateLight();
            string result = null;

            var dialog = CreateBaseDialog(owner, palette, 400, 178);

            var root = new StackPanel { Margin = new Thickness(20, 18, 20, 18) };
            root.Children.Add(new TextBlock {
                Text = LocalizationStrings.RenameTitle,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = palette.PrimaryText,
                Margin = new Thickness(0, 0, 0, 6)
            });

            root.Children.Add(new TextBlock {
                Text = LocalizationStrings.RenamePrompt,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 12.5,
                Foreground = palette.SecondaryText,
                Margin = new Thickness(0, 0, 0, 10)
            });

            var textBox = new TextBox {
                Text = currentName ?? string.Empty,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 13.5,
                Foreground = palette.PrimaryText,
                CaretBrush = palette.AccentBrush,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(8, 6, 8, 6),
                VerticalContentAlignment = VerticalAlignment.Center
            };

            var inputFrame = new SquircleBorder {
                CornerRadius = 11.5,
                Background = palette.InputBackground,
                BorderBrush = palette.InputFocusBorder,
                BorderThickness = new Thickness(1.5),
                Child = textBox
            };

            var errorText = new TextBlock {
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 11.5,
                Foreground = palette.DangerText,
                Margin = new Thickness(0, 5, 0, 0),
                Visibility = Visibility.Collapsed
            };

            var buttonRow = new StackPanel {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 14, 0, 0)
            };

            Button cancelBtn = CreateActionButton(LocalizationStrings.Cancel, palette, isPrimary: false, isDanger: false);
            cancelBtn.Margin = new Thickness(0, 0, 8, 0);
            cancelBtn.Click += (_, __) => dialog.DialogResult = false;

            Button confirmBtn = CreateActionButton(LocalizationStrings.Confirm, palette, isPrimary: true, isDanger: false);
            Action tryAccept = () => {
                string candidate = textBox.Text ?? string.Empty;
                if (!FileOperationsService.IsValidFileName(candidate, out string err)) {
                    errorText.Text = err;
                    errorText.Visibility = Visibility.Visible;
                    return;
                }
                result = candidate.Trim();
                dialog.DialogResult = true;
            };

            confirmBtn.Click += (_, __) => tryAccept();
            textBox.KeyDown += (_, e) => {
                if (e.Key == Key.Enter) {
                    e.Handled = true;
                    tryAccept();
                } else if (e.Key == Key.Escape) {
                    e.Handled = true;
                    dialog.DialogResult = false;
                }
            };
            textBox.TextChanged += (_, __) => {
                if (errorText.Visibility == Visibility.Visible) {
                    errorText.Visibility = Visibility.Collapsed;
                }
            };

            buttonRow.Children.Add(cancelBtn);
            buttonRow.Children.Add(confirmBtn);

            root.Children.Add(inputFrame);
            root.Children.Add(errorText);
            root.Children.Add(buttonRow);

            SetDialogBody(dialog, palette, root);
            dialog.Loaded += (_, __) => {
                textBox.Focus();
                if (!isDirectory && !string.IsNullOrEmpty(currentName)) {
                    int dotIndex = currentName.LastIndexOf('.');
                    if (dotIndex > 0) {
                        textBox.Select(0, dotIndex);
                        return;
                    }
                }
                textBox.SelectAll();
            };

            bool? accepted = dialog.ShowDialog();
            return accepted == true ? result : null;
        }

        public static bool ShowConfirmDialog(
            Window owner,
            ThemePalette palette,
            string title,
            string message,
            string confirmLabel,
            bool isDanger) {
            palette = palette ?? ThemePalettes.CreateLight();
            var dialog = CreateBaseDialog(owner, palette, 400, 166);

            var root = new StackPanel { Margin = new Thickness(20, 18, 20, 18) };
            root.Children.Add(new TextBlock {
                Text = title ?? string.Empty,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = palette.PrimaryText,
                Margin = new Thickness(0, 0, 0, 8)
            });

            root.Children.Add(new TextBlock {
                Text = message ?? string.Empty,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 13,
                Foreground = palette.SecondaryText,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 16)
            });

            var buttonRow = new StackPanel {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            Button cancelBtn = CreateActionButton(LocalizationStrings.Cancel, palette, isPrimary: false, isDanger: false);
            cancelBtn.Margin = new Thickness(0, 0, 8, 0);
            cancelBtn.Click += (_, __) => dialog.DialogResult = false;

            Button confirmBtn = CreateActionButton(confirmLabel ?? LocalizationStrings.Confirm, palette, isPrimary: !isDanger, isDanger: isDanger);
            confirmBtn.Click += (_, __) => dialog.DialogResult = true;

            buttonRow.Children.Add(cancelBtn);
            buttonRow.Children.Add(confirmBtn);
            root.Children.Add(buttonRow);

            dialog.PreviewKeyDown += (_, e) => {
                if (e.Key == Key.Escape) {
                    e.Handled = true;
                    dialog.DialogResult = false;
                } else if (e.Key == Key.Enter) {
                    e.Handled = true;
                    dialog.DialogResult = true;
                }
            };

            SetDialogBody(dialog, palette, root);
            return dialog.ShowDialog() == true;
        }

        public static FileConflictResolution ShowFileConflictDialog(
            Window owner,
            ThemePalette palette,
            FileConflictInfo conflict) {
            palette = palette ?? ThemePalettes.CreateLight();
            conflict = conflict ?? new FileConflictInfo();
            FileConflictAction chosen = FileConflictAction.Cancel;

            var dialog = CreateBaseDialog(owner, palette, 468, 250);
            var root = new StackPanel { Margin = new Thickness(20, 18, 20, 18) };

            root.Children.Add(new TextBlock {
                Text = LocalizationStrings.ConflictDialogTitle,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 15.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = palette.PrimaryText,
                Margin = new Thickness(0, 0, 0, 4)
            });

            root.Children.Add(new TextBlock {
                Text = conflict.ItemName,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 13.5,
                FontWeight = FontWeights.Medium,
                Foreground = palette.AccentBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 0, 12)
            });

            var compareCard = new SquircleBorder {
                CornerRadius = 12.0,
                Background = palette.SubtleSurface,
                BorderBrush = palette.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 12)
            };

            var compareStack = new StackPanel();
            string srcMeta = conflict.IsDirectory
                ? (conflict.SourceModified?.ToString("yyyy-MM-dd HH:mm") ?? LocalizationStrings.FolderType)
                : $"{FileOperationsService.FormatByteSize(conflict.SourceSize)}  ·  {conflict.SourceModified?.ToString("yyyy-MM-dd HH:mm") ?? ""}";
            string dstMeta = conflict.IsDirectory
                ? (conflict.ExistingModified?.ToString("yyyy-MM-dd HH:mm") ?? LocalizationStrings.FolderType)
                : $"{FileOperationsService.FormatByteSize(conflict.ExistingSize)}  ·  {conflict.ExistingModified?.ToString("yyyy-MM-dd HH:mm") ?? ""}";

            compareStack.Children.Add(BuildConflictMetaRow(LocalizationStrings.ConflictSourceLabel, srcMeta, palette));
            compareStack.Children.Add(BuildConflictMetaRow(LocalizationStrings.ConflictExistingLabel, dstMeta, palette, topMargin: 6));
            compareCard.Child = compareStack;
            root.Children.Add(compareCard);

            var applyAllCheck = new CheckBox {
                Content = LocalizationStrings.ConflictApplyToAll,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 12.5,
                Foreground = palette.SecondaryText,
                Margin = new Thickness(2, 0, 0, 14),
                Cursor = Cursors.Hand
            };
            root.Children.Add(applyAllCheck);

            var buttonRow = new StackPanel {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            Button cancelBtn = CreateActionButton(LocalizationStrings.Cancel, palette, isPrimary: false, isDanger: false);
            cancelBtn.MinWidth = 70;
            cancelBtn.Margin = new Thickness(0, 0, 8, 0);
            cancelBtn.Click += (_, __) => { chosen = FileConflictAction.Cancel; dialog.DialogResult = false; };

            Button skipBtn = CreateActionButton(LocalizationStrings.ConflictSkipBtn, palette, isPrimary: false, isDanger: false);
            skipBtn.MinWidth = 70;
            skipBtn.Margin = new Thickness(0, 0, 8, 0);
            skipBtn.Click += (_, __) => { chosen = FileConflictAction.Skip; dialog.DialogResult = true; };

            Button keepBothBtn = CreateActionButton(LocalizationStrings.ConflictKeepBothBtn, palette, isPrimary: false, isDanger: false);
            keepBothBtn.Margin = new Thickness(0, 0, 8, 0);
            keepBothBtn.Click += (_, __) => { chosen = FileConflictAction.KeepBoth; dialog.DialogResult = true; };

            Button replaceBtn = CreateActionButton(LocalizationStrings.ConflictReplaceBtn, palette, isPrimary: true, isDanger: false);
            replaceBtn.Click += (_, __) => { chosen = FileConflictAction.Replace; dialog.DialogResult = true; };

            buttonRow.Children.Add(cancelBtn);
            buttonRow.Children.Add(skipBtn);
            buttonRow.Children.Add(keepBothBtn);
            buttonRow.Children.Add(replaceBtn);
            root.Children.Add(buttonRow);

            dialog.PreviewKeyDown += (_, e) => {
                if (e.Key == Key.Escape) {
                    e.Handled = true;
                    chosen = FileConflictAction.Cancel;
                    dialog.DialogResult = false;
                }
            };

            SetDialogBody(dialog, palette, root);
            dialog.ShowDialog();
            return new FileConflictResolution(chosen, applyAllCheck.IsChecked == true);
        }

        private static Grid BuildConflictMetaRow(string label, string meta, ThemePalette palette, double topMargin = 0) {
            var g = new Grid { Margin = new Thickness(0, topMargin, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var lbl = new TextBlock {
                Text = label,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = palette.MutedText,
                VerticalAlignment = VerticalAlignment.Center
            };
            var val = new TextBlock {
                Text = meta,
                FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
                FontSize = 12.5,
                Foreground = palette.PrimaryText,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(lbl, 0);
            Grid.SetColumn(val, 1);
            g.Children.Add(lbl);
            g.Children.Add(val);
            return g;
        }

        private static Window CreateBaseDialog(Window owner, ThemePalette palette, double width, double minHeight) {
            return new Window {
                Owner = owner,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                Width = width + 24,
                SizeToContent = SizeToContent.Height,
                MinHeight = minHeight
            };
        }

        private static void SetDialogBody(Window dialog, ThemePalette palette, UIElement content) {
            var shell = new SquircleBorder {
                Margin = new Thickness(12),
                CornerRadius = 16.0,
                Background = palette.MenuBackground,
                BorderBrush = palette.MenuBorder,
                BorderThickness = new Thickness(1),
                Child = content,
                Effect = new DropShadowEffect {
                    Color = Colors.Black,
                    Opacity = 0.28,
                    BlurRadius = 18,
                    ShadowDepth = 4,
                    Direction = 270
                }
            };

            shell.MouseLeftButtonDown += (s, e) => {
                if (e.OriginalSource == shell && e.LeftButton == MouseButtonState.Pressed) {
                    try { dialog.DragMove(); } catch { }
                }
            };

            dialog.Content = shell;
        }

        private static Button CreateActionButton(string text, ThemePalette palette, bool isPrimary, bool isDanger) {
            Brush bg;
            Brush fg;
            Brush borderBrush;

            if (isDanger) {
                bg = palette.DangerText;
                fg = Brushes.White;
                borderBrush = Brushes.Transparent;
            } else if (isPrimary) {
                bg = palette.AccentBrush;
                fg = Brushes.White;
                borderBrush = Brushes.Transparent;
            } else {
                bg = palette.ControlBackground;
                fg = palette.PrimaryText;
                borderBrush = palette.ControlBorder;
            }

            var btn = new Button {
                Content = text,
                MinWidth = 84,
                Height = 34,
                Padding = new Thickness(16, 0, 16, 0),
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 14,
                FontWeight = (isPrimary || isDanger) ? FontWeights.SemiBold : FontWeights.Normal,
                Background = bg,
                Foreground = fg,
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                FocusVisualStyle = null
            };

            var template = new ControlTemplate(typeof(Button));
            var borderFactory = new FrameworkElementFactory(typeof(SquircleBorder));
            borderFactory.SetValue(SquircleBorder.CornerRadiusProperty, 12.0);
            borderFactory.SetBinding(SquircleBorder.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            borderFactory.SetBinding(SquircleBorder.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            borderFactory.SetBinding(SquircleBorder.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            borderFactory.SetBinding(SquircleBorder.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            borderFactory.AppendChild(presenter);
            template.VisualTree = borderFactory;

            btn.Template = template;
            return btn;
        }
    }
}
