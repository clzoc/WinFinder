using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Newtonsoft.Json.Linq;
using WinFinder.Backend;
using WinFinder.Utilities;

namespace WinFinder.Controls {
    public sealed class PreferencesChangedEventArgs : EventArgs {
        public bool ShowHiddenFiles { get; set; }
        public bool AutoCalculateFolderSize { get; set; }
        public bool IsDualPaneEnabled { get; set; }
        public ThemePreference ThemePreference { get; set; }
        public FolderVisualStyle FolderStyle { get; set; }
    }

    public partial class PreferencesDialog : Window {
        public event EventHandler<PreferencesChangedEventArgs> SettingsChanged;
        public event EventHandler<string> CacheCleared;

        private ThemePalette palette;
        private ThemePreference themePreference;
        private FolderVisualStyle folderStyle;
        private bool isInitialized;
        private readonly string cacheRootPath;

        public PreferencesDialog(
            Window owner,
            ThemePalette themePalette,
            bool showHiddenFiles,
            bool autoCalculateFolderSize,
            bool isDualPaneEnabled,
            ThemePreference currentThemePreference,
            FolderVisualStyle currentFolderStyle = FolderVisualStyle.MacBlue) {
            InitializeComponent();
            Owner = owner;
            palette = themePalette ?? ThemePalettes.CreateLight();
            themePreference = currentThemePreference;
            folderStyle = currentFolderStyle;

            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            cacheRootPath = Path.Combine(localAppData, "WinFinder", "ThumbnailCache", "v1");

            ShowHiddenCheck.IsChecked = showHiddenFiles;
            AutoFolderSizeCheck.IsChecked = autoCalculateFolderSize;
            DualPaneCheck.IsChecked = isDualPaneEnabled;
            CachePathText.Text = cacheRootPath;
            CachePathText.ToolTip = cacheRootPath;
            CacheSizeText.Text = LocalizationStrings.PreviewComputing;
            ServiceStatusText.Text = LocalizationStrings.PreviewComputing;

            isInitialized = true;
            UpdateThemeButtons();
            Loaded += (_, __) => _ = LoadDiagnosticsAsync();
        }

        private void SettingOption_Changed(object sender, RoutedEventArgs e) {
            if (!isInitialized) return;
            EmitSettingsChanged();
        }

        private void ThemeAutoBtn_Click(object sender, RoutedEventArgs e) {
            themePreference = ThemePreference.Auto;
            UpdateThemeButtons();
            EmitSettingsChanged();
        }

        private void ThemeLightBtn_Click(object sender, RoutedEventArgs e) {
            themePreference = ThemePreference.Light;
            palette = ThemePalettes.CreateLight();
            UpdateThemeButtons();
            EmitSettingsChanged();
        }

        private void ThemeDarkBtn_Click(object sender, RoutedEventArgs e) {
            themePreference = ThemePreference.Dark;
            palette = ThemePalettes.CreateDark();
            UpdateThemeButtons();
            EmitSettingsChanged();
        }

        private void FolderBlueBtn_Click(object sender, RoutedEventArgs e) {
            folderStyle = FolderVisualStyle.MacBlue;
            UpdateThemeButtons();
            EmitSettingsChanged();
        }

        private void FolderAmberBtn_Click(object sender, RoutedEventArgs e) {
            folderStyle = FolderVisualStyle.ClassicAmber;
            UpdateThemeButtons();
            EmitSettingsChanged();
        }

        private void UpdateThemeButtons() {
            Brush activeBg = palette.SegmentActiveBackground;
            Brush activeFg = palette.AccentBrush;
            Brush inactiveFg = palette.SecondaryText;

            ThemeAutoBtn.Background = themePreference == ThemePreference.Auto ? activeBg : Brushes.Transparent;
            ThemeAutoBtn.Foreground = themePreference == ThemePreference.Auto ? activeFg : inactiveFg;
            ThemeLightBtn.Background = themePreference == ThemePreference.Light ? activeBg : Brushes.Transparent;
            ThemeLightBtn.Foreground = themePreference == ThemePreference.Light ? activeFg : inactiveFg;
            ThemeDarkBtn.Background = themePreference == ThemePreference.Dark ? activeBg : Brushes.Transparent;
            ThemeDarkBtn.Foreground = themePreference == ThemePreference.Dark ? activeFg : inactiveFg;

            FolderBlueBtn.Background = folderStyle == FolderVisualStyle.MacBlue ? activeBg : Brushes.Transparent;
            FolderBlueBtn.Foreground = folderStyle == FolderVisualStyle.MacBlue ? activeFg : inactiveFg;
            FolderAmberBtn.Background = folderStyle == FolderVisualStyle.ClassicAmber ? activeBg : Brushes.Transparent;
            FolderAmberBtn.Foreground = folderStyle == FolderVisualStyle.ClassicAmber ? activeFg : inactiveFg;
        }

        private void EmitSettingsChanged() {
            SettingsChanged?.Invoke(this, new PreferencesChangedEventArgs {
                ShowHiddenFiles = ShowHiddenCheck.IsChecked == true,
                AutoCalculateFolderSize = AutoFolderSizeCheck.IsChecked == true,
                IsDualPaneEnabled = DualPaneCheck.IsChecked == true,
                ThemePreference = themePreference,
                FolderStyle = folderStyle
            });
        }

        private async Task LoadDiagnosticsAsync() {
            try {
                var diagTask = Task.Run(() => CollectDiagnostics());
                DiagnosticsSnapshot snap = await diagTask;
                if (!IsLoaded) return;

                ServiceStatusDot.Fill = new SolidColorBrush(
                    (Color)ColorConverter.ConvertFromString(snap.IsServiceOnline ? "#22C55E" : "#F59E0B"));
                ServiceStatusText.Text = snap.IsServiceOnline
                    ? LocalizationStrings.PreferencesServiceOnline
                    : LocalizationStrings.PreferencesServiceOffline;

                CacheSizeText.Text = $"{FileOperationsService.FormatByteSize(snap.CacheBytes)} ({snap.CacheFileCount:N0})";

                DecoderChipsPanel.Children.Clear();
                foreach (var chip in snap.Capabilities) {
                    AddCapabilityChip(chip.Item1, chip.Item2);
                }
            } catch {
            }
        }

        private void AddCapabilityChip(string label, bool available) {
            var chip = new SquircleBorder {
                CornerRadius = 9,
                Padding = new Thickness(9, 4, 9, 4),
                Margin = new Thickness(0, 0, 6, 6),
                Background = palette.SubtleSurface
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var dot = new System.Windows.Shapes.Ellipse {
                Width = 7,
                Height = 7,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
                Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(available ? "#22C55E" : "#9CA3AF"))
            };
            var text = new TextBlock {
                Text = label,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                Foreground = available ? palette.PrimaryText : palette.MutedText
            };
            row.Children.Add(dot);
            row.Children.Add(text);
            chip.Child = row;
            DecoderChipsPanel.Children.Add(chip);
        }

        private sealed class DiagnosticsSnapshot {
            public bool IsServiceOnline { get; set; }
            public long CacheBytes { get; set; }
            public int CacheFileCount { get; set; }
            public List<Tuple<string, bool>> Capabilities { get; set; } = new List<Tuple<string, bool>>();
        }

        private DiagnosticsSnapshot CollectDiagnostics() {
            var snap = new DiagnosticsSnapshot();
            ThumbnailClientHealth health = ExplorerBackend.Default.RefreshThumbnailServiceHealth();
            snap.IsServiceOnline = health != null && health.IsAvailable;

            if (Directory.Exists(cacheRootPath)) {
                snap.CacheBytes = FileOperationsService.CalculateFolderSize(cacheRootPath, CancellationToken.None, out int files, out _);
                snap.CacheFileCount = files;
            }

            bool pdfOk = false;
            bool svgOk = true;
            bool ffmpegOk = false;
            bool shellOk = true;

            string appDir = Path.GetDirectoryName(typeof(PreferencesDialog).Assembly.Location) ?? AppDomain.CurrentDomain.BaseDirectory;
            try {
                string svcExe = Path.Combine(appDir, "Thumbnailer", "WinFinder.Thumbnailer.Service.exe");
                if (File.Exists(svcExe)) {
                    var psi = new ProcessStartInfo {
                        FileName = svcExe,
                        Arguments = "--diagnose",
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        CreateNoWindow = true
                    };
                    using (Process p = Process.Start(psi)) {
                        if (p != null && p.WaitForExit(3000)) {
                            string json = p.StandardOutput.ReadToEnd();
                            if (!string.IsNullOrWhiteSpace(json)) {
                                JObject root = JObject.Parse(json);
                                JToken deps = root["dependencies"] ?? root["Dependencies"];
                                if (deps != null) {
                                    pdfOk = ReadBool(deps, "pdfium", "isAvailable") || ReadBool(deps, "Pdfium", "IsAvailable");
                                    svgOk = ReadBool(deps, "svg", "isAvailable") || ReadBool(deps, "Svg", "IsAvailable");
                                    ffmpegOk = ReadBool(deps, "ffmpeg", "isAvailable") || ReadBool(deps, "Ffmpeg", "IsAvailable");
                                    shellOk = ReadBool(deps, "shellFallback", "isAvailable") || ReadBool(deps, "ShellFallback", "IsAvailable");
                                }
                            }
                        }
                    }
                }
            } catch {
                pdfOk = File.Exists(Path.Combine(appDir, "pdfium.dll"));
            }

            snap.Capabilities.Add(Tuple.Create("PDFium", pdfOk));
            snap.Capabilities.Add(Tuple.Create("SVG", svgOk));
            snap.Capabilities.Add(Tuple.Create("FFmpeg / HEIC / Video", ffmpegOk));
            snap.Capabilities.Add(Tuple.Create("Windows Shell", shellOk));
            snap.Capabilities.Add(Tuple.Create("Everything SDK", ExplorerBackend.Default.IsEverythingAvailable));
            return snap;
        }

        private static bool ReadBool(JToken parent, string section, string key) {
            JToken sec = parent[section];
            if (sec == null) return false;
            JToken val = sec[key];
            return val != null && val.Type == JTokenType.Boolean && val.Value<bool>();
        }

        private void OpenCacheBtn_Click(object sender, RoutedEventArgs e) {
            try {
                if (!Directory.Exists(cacheRootPath)) {
                    Directory.CreateDirectory(cacheRootPath);
                }
                Process.Start(new ProcessStartInfo {
                    FileName = cacheRootPath,
                    UseShellExecute = true
                });
            } catch {
            }
        }

        private async void ClearCacheBtn_Click(object sender, RoutedEventArgs e) {
            ClearCacheBtn.IsEnabled = false;
            try {
                long freedBytes = await Task.Run(() => ClearDiskCache(cacheRootPath));
                string freedText = FileOperationsService.FormatByteSize(freedBytes);
                CacheCleared?.Invoke(this, freedText);
                await LoadDiagnosticsAsync();
            } finally {
                ClearCacheBtn.IsEnabled = true;
            }
        }

        private static long ClearDiskCache(string rootPath) {
            if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath)) {
                return 0;
            }

            long freed = 0;
            foreach (string sub in new[] { "objects", "failures" }) {
                string dir = Path.Combine(rootPath, sub);
                if (!Directory.Exists(dir)) continue;

                foreach (string file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)) {
                    try {
                        long len = new FileInfo(file).Length;
                        File.Delete(file);
                        freed += len;
                    } catch {
                    }
                }
            }
            return freed;
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) {
            Close();
        }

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
