using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinFinder.Utilities;

namespace WinFinder.Controls {
    public partial class ImageConvertDialog : Window {
        private readonly ThemePalette palette;
        private readonly List<string> imagePaths;
        private ImageTargetFormat selectedFormat = ImageTargetFormat.Png;
        private ImageResizeMode selectedResize = ImageResizeMode.KeepOriginal;
        private bool outputToSubfolder;

        public ImageConvertOptions AcceptedOptions { get; private set; }

        public ImageConvertDialog(Window owner, ThemePalette themePalette, IEnumerable<string> paths) {
            InitializeComponent();
            Owner = owner;
            palette = themePalette ?? ThemePalettes.CreateLight();
            imagePaths = (paths ?? Enumerable.Empty<string>()).Where(ImageBatchConverter.IsSupportedImage).ToList();

            CountSummaryText.Text = LocalizationStrings.MultiSelectionTitle(imagePaths.Count);
            UpdateVisuals();
        }

        private void FmtBtn_Click(object sender, RoutedEventArgs e) {
            if (sender is Button btn && int.TryParse(btn.Tag as string, out int idx)) {
                selectedFormat = (ImageTargetFormat)idx;
                UpdateVisuals();
            }
        }

        private void ResizeBtn_Click(object sender, RoutedEventArgs e) {
            if (sender is Button btn && int.TryParse(btn.Tag as string, out int idx)) {
                selectedResize = (ImageResizeMode)idx;
                ResizeValueBox.Text = selectedResize == ImageResizeMode.ScalePercent ? "50" : "1920";
                UpdateVisuals();
            }
        }

        private void OutputBtn_Click(object sender, RoutedEventArgs e) {
            if (sender is Button btn) {
                outputToSubfolder = (btn.Tag as string) == "1";
                UpdateVisuals();
            }
        }

        private void QualitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) {
            if (QualityValueText != null) {
                QualityValueText.Text = $"{(int)Math.Round(QualitySlider.Value)}%";
            }
        }

        private void UpdateVisuals() {
            Brush activeBg = palette.SegmentActiveBackground;
            Brush activeFg = palette.AccentBrush;
            Brush inactiveFg = palette.SecondaryText;

            Button[] fmtButtons = { FmtPngBtn, FmtJpgBtn, FmtBmpBtn, FmtTiffBtn, FmtGifBtn };
            for (int i = 0; i < fmtButtons.Length; i++) {
                bool on = (int)selectedFormat == i;
                fmtButtons[i].Background = on ? activeBg : Brushes.Transparent;
                fmtButtons[i].Foreground = on ? activeFg : inactiveFg;
            }

            QualityRow.Visibility = selectedFormat == ImageTargetFormat.Jpeg ? Visibility.Visible : Visibility.Collapsed;

            Button[] resButtons = { ResizeKeepBtn, ResizeMaxBtn, ResizePctBtn };
            for (int i = 0; i < resButtons.Length; i++) {
                bool on = (int)selectedResize == i;
                resButtons[i].Background = on ? activeBg : Brushes.Transparent;
                resButtons[i].Foreground = on ? activeFg : inactiveFg;
            }

            ResizeValueRow.Visibility = selectedResize == ImageResizeMode.KeepOriginal ? Visibility.Collapsed : Visibility.Visible;
            ResizeValueLabel.Text = selectedResize == ImageResizeMode.ScalePercent
                ? LocalizationStrings.ImageConvertResizePercent
                : LocalizationStrings.ImageConvertResizeMaxSide;

            OutSameBtn.Background = !outputToSubfolder ? activeBg : Brushes.Transparent;
            OutSameBtn.Foreground = !outputToSubfolder ? activeFg : inactiveFg;
            OutSubBtn.Background = outputToSubfolder ? activeBg : Brushes.Transparent;
            OutSubBtn.Foreground = outputToSubfolder ? activeFg : inactiveFg;

            RunBtn.IsEnabled = imagePaths.Count > 0;
        }

        private void RunBtn_Click(object sender, RoutedEventArgs e) {
            int.TryParse(ResizeValueBox.Text, out int val);
            AcceptedOptions = new ImageConvertOptions {
                TargetFormat = selectedFormat,
                JpegQuality = (int)Math.Round(QualitySlider.Value),
                ResizeMode = selectedResize,
                MaxDimensionPixels = selectedResize == ImageResizeMode.MaxDimension ? Math.Max(16, val) : 1920,
                ScalePercent = selectedResize == ImageResizeMode.ScalePercent ? Math.Max(5, Math.Min(400, val)) : 100,
                OutputToSubfolder = outputToSubfolder
            };
            DialogResult = true;
            Close();
        }

        private void CancelBtn_Click(object sender, RoutedEventArgs e) {
            DialogResult = false;
            Close();
        }

        private void Dialog_PreviewKeyDown(object sender, KeyEventArgs e) {
            if (e.Key == Key.Escape) {
                e.Handled = true;
                CancelBtn_Click(sender, e);
            }
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
            if (e.LeftButton == MouseButtonState.Pressed) {
                try { DragMove(); } catch { }
            }
        }
    }
}
