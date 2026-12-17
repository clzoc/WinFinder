using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinFinder.Backend;
using WinFinder.Utilities;

namespace WinFinder.Controls {
    public partial class PreviewPanel : UserControl {
        public event EventHandler CloseRequested;
        public event EventHandler<string> OpenPathRequested;
        public event EventHandler<string> RevealPathRequested;
        public event EventHandler<string> CopyPathRequested;
        public event EventHandler<string> HashCopied;
        public event EventHandler<string> InfoToastRequested;

        private static readonly HashSet<string> NativeImageExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".ico", ".tif", ".tiff", ".wdp"
        };

        private static readonly HashSet<string> TextExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".txt", ".md", ".markdown", ".json", ".xml", ".xaml", ".yaml", ".yml", ".toml", ".ini", ".cfg", ".conf",
            ".config", ".log", ".csv", ".tsv", ".cs", ".cpp", ".cc", ".c", ".h", ".hpp", ".py", ".js", ".jsx", ".ts",
            ".tsx", ".html", ".htm", ".css", ".scss", ".less", ".sql", ".sh", ".ps1", ".bat", ".cmd", ".java", ".go",
            ".rs", ".rb", ".php", ".lua", ".kt", ".swift", ".csproj", ".sln", ".gitignore", ".env", ".editorconfig",
            ".props", ".targets", ".ahk", ".tex", ".bib", ".r", ".ipynb"
        };

        private static readonly PdfiumThumbnailRenderer PdfRenderer = new PdfiumThumbnailRenderer();

        private ThemePalette palette = ThemePalettes.CreateLight();
        private CancellationTokenSource inspectCts;
        private string currentInspectedPath = string.Empty;
        private string lastComputedHash = string.Empty;
        private string lastComputedAlgo = string.Empty;
        private string currentCodeText;
        private string currentCodeExt;
        private int currentPdfPageIndex;
        private int currentPdfPageCount;

        public bool AutoCalculateFolderSize { get; set; } = true;

        public PreviewPanel() {
            InitializeComponent();
        }

        public void ApplyTheme(ThemePalette themePalette) {
            if (themePalette == null) return;
            palette = themePalette;
            RootGrid.Background = palette.TopBarBackground;
            PreviewStageBorder.Background = palette.PaneBackground;
            PreviewStageBorder.BorderBrush = palette.PaneBorder;
            CodePreviewBox.Foreground = palette.PrimaryText;
            ItemNameText.Foreground = palette.PrimaryText;
            ItemSubtitleText.Foreground = palette.SecondaryText;
            if (currentCodeText != null && TextPreviewScroller.Visibility == Visibility.Visible) {
                CodePreviewBox.Document = CodeSyntaxHighlighter.BuildFlowDocument(currentCodeText, currentCodeExt, palette);
            }
        }

        public void Clear() {
            CancelPendingInspection();
            currentInspectedPath = string.Empty;
            currentCodeText = null;
            currentCodeExt = null;
            currentPdfPageIndex = 0;
            currentPdfPageCount = 0;
            EmptyHintPanel.Visibility = Visibility.Visible;
            ContentPanel.Visibility = Visibility.Collapsed;
            ActionBar.Visibility = Visibility.Collapsed;
            ChecksumSection.Visibility = Visibility.Collapsed;
            HashResultCard.Visibility = Visibility.Collapsed;
            PdfPagerBar.Visibility = Visibility.Collapsed;
            CopyTextPreviewBtn.Visibility = Visibility.Collapsed;
            ArchivePreviewScroller.Visibility = Visibility.Collapsed;
            ArchiveEntriesPanel.Children.Clear();
            lastComputedHash = string.Empty;
            PreviewImage.Source = null;
            CodePreviewBox.Document = new FlowDocument();
            MetadataPanel.Children.Clear();
        }

        public void InspectItems(IReadOnlyList<MyStruct> items) {
            if (items == null || items.Count == 0) {
                Clear();
                return;
            }

            if (items.Count > 1) {
                ShowMultiSelectionSummary(items);
                return;
            }

            InspectSingleItem(items[0]);
        }

        private void ShowMultiSelectionSummary(IReadOnlyList<MyStruct> items) {
            CancelPendingInspection();
            currentInspectedPath = string.Empty;

            EmptyHintPanel.Visibility = Visibility.Collapsed;
            ContentPanel.Visibility = Visibility.Visible;
            ActionBar.Visibility = Visibility.Collapsed;
            ChecksumSection.Visibility = Visibility.Collapsed;
            HashResultCard.Visibility = Visibility.Collapsed;

            TextPreviewScroller.Visibility = Visibility.Collapsed;
            ArchivePreviewScroller.Visibility = Visibility.Collapsed;
            PdfPagerBar.Visibility = Visibility.Collapsed;
            CopyTextPreviewBtn.Visibility = Visibility.Collapsed;
            currentCodeText = null;
            PreviewImage.Visibility = Visibility.Visible;
            PreviewImage.Source = items[0].S0 ?? PlaceholderIconFactory.GetPlaceholder(items[0].X2, items[0].IsDirectory, items[0].FullPath ?? items[0].X0, items[0].TagColor);

            int folderCount = items.Count(i => i.IsDirectory);
            int fileCount = items.Count - folderCount;
            long totalBytes = items.Where(i => !i.IsDirectory && i.X4 >= 0).Sum(i => i.X4);

            ItemNameText.Text = LocalizationStrings.MultiSelectionTitle(items.Count);
            ItemSubtitleText.Text = LocalizationStrings.FolderContentsSummary(folderCount, fileCount);

            MetadataPanel.Children.Clear();
            AddMetadataRow(LocalizationStrings.PreviewContentsLabel, LocalizationStrings.FolderContentsSummary(folderCount, fileCount));
            if (fileCount > 0) {
                AddMetadataRow(LocalizationStrings.PreviewSizeLabel, $"{FileOperationsService.FormatByteSize(totalBytes)} ({totalBytes:N0} B)");
            }
        }

        private void InspectSingleItem(MyStruct item) {
            CancelPendingInspection();
            inspectCts = new CancellationTokenSource();
            CancellationToken token = inspectCts.Token;

            string fullPath = item.FullPath ?? string.Empty;
            currentInspectedPath = fullPath;

            EmptyHintPanel.Visibility = Visibility.Collapsed;
            ContentPanel.Visibility = Visibility.Visible;
            ActionBar.Visibility = string.IsNullOrWhiteSpace(fullPath) ? Visibility.Collapsed : Visibility.Visible;
            ChecksumSection.Visibility = (!item.IsDirectory && !string.IsNullOrWhiteSpace(fullPath)) ? Visibility.Visible : Visibility.Collapsed;
            HashResultCard.Visibility = Visibility.Collapsed;
            lastComputedHash = string.Empty;
            lastComputedAlgo = string.Empty;

            ItemNameText.Text = item.X0 ?? string.Empty;
            ItemSubtitleText.Text = item.IsDirectory
                ? LocalizationStrings.FolderType
                : $"{item.X2}  ·  {item.SizeDisplay}";

            TextPreviewScroller.Visibility = Visibility.Collapsed;
            ArchivePreviewScroller.Visibility = Visibility.Collapsed;
            PdfPagerBar.Visibility = Visibility.Collapsed;
            CopyTextPreviewBtn.Visibility = Visibility.Collapsed;
            currentCodeText = null;
            currentPdfPageIndex = 0;
            currentPdfPageCount = 0;
            PreviewImage.Visibility = Visibility.Visible;
            PreviewImage.Source = item.S0 ?? PlaceholderIconFactory.GetPlaceholder(item.X2, item.IsDirectory, item.FullPath ?? item.X0, item.TagColor);

            MetadataPanel.Children.Clear();
            AddMetadataRow(LocalizationStrings.PreviewKindLabel, item.X2);
            if (!item.IsDirectory && item.X4 >= 0) {
                AddMetadataRow(LocalizationStrings.PreviewSizeLabel, $"{FileOperationsService.FormatByteSize(item.X4)} ({item.X4:N0} B)");
            } else if (item.IsDirectory && AutoCalculateFolderSize) {
                AddMetadataRow(LocalizationStrings.PreviewSizeLabel, LocalizationStrings.PreviewComputing);
            }
            if (!string.IsNullOrWhiteSpace(item.X1)) {
                AddMetadataRow(LocalizationStrings.PreviewModifiedLabel, item.X1);
            }
            if (!string.IsNullOrWhiteSpace(item.ParentDirectory)) {
                AddMetadataRow(LocalizationStrings.PreviewLocationLabel, item.ParentDirectory);
            }

            if (string.IsNullOrWhiteSpace(fullPath)) {
                return;
            }

            _ = LoadInspectionDetailsAsync(item, fullPath, token);
        }

        private async Task LoadInspectionDetailsAsync(MyStruct item, string fullPath, CancellationToken token) {
            bool calcFolderSize = AutoCalculateFolderSize;
            try {
                InspectionPayload payload = await Task.Run(() => BuildInspectionPayload(item, fullPath, calcFolderSize, token), token);
                if (token.IsCancellationRequested || !string.Equals(currentInspectedPath, fullPath, StringComparison.OrdinalIgnoreCase)) {
                    return;
                }

                if (payload.ArchiveEntries != null) {
                    PreviewImage.Visibility = Visibility.Collapsed;
                    TextPreviewScroller.Visibility = Visibility.Collapsed;
                    PdfPagerBar.Visibility = Visibility.Collapsed;
                    CopyTextPreviewBtn.Visibility = Visibility.Collapsed;
                    RenderArchiveEntries(payload.ArchiveEntries);
                    ArchivePreviewScroller.Visibility = Visibility.Visible;
                    ArchivePreviewScroller.ScrollToTop();
                } else if (payload.TextPreview != null) {
                    PreviewImage.Visibility = Visibility.Collapsed;
                    ArchivePreviewScroller.Visibility = Visibility.Collapsed;
                    PdfPagerBar.Visibility = Visibility.Collapsed;
                    currentCodeText = payload.TextPreview;
                    currentCodeExt = Path.GetExtension(fullPath);
                    CodePreviewBox.Document = CodeSyntaxHighlighter.BuildFlowDocument(currentCodeText, currentCodeExt, palette);
                    TextPreviewScroller.Visibility = Visibility.Visible;
                    CopyTextPreviewBtn.Visibility = string.IsNullOrEmpty(currentCodeText) ? Visibility.Collapsed : Visibility.Visible;
                    TextPreviewScroller.ScrollToTop();
                } else if (payload.PreviewBitmap != null) {
                    TextPreviewScroller.Visibility = Visibility.Collapsed;
                    CopyTextPreviewBtn.Visibility = Visibility.Collapsed;
                    ArchivePreviewScroller.Visibility = Visibility.Collapsed;
                    PreviewImage.Source = payload.PreviewBitmap;
                    PreviewImage.Visibility = Visibility.Visible;
                    if (payload.PdfPageCount > 1) {
                        currentPdfPageIndex = 0;
                        currentPdfPageCount = payload.PdfPageCount;
                        UpdatePdfPagerUi();
                        PdfPagerBar.Visibility = Visibility.Visible;
                    }
                }

                if (item.IsDirectory && payload.SizeBytes.HasValue) {
                    ItemSubtitleText.Text = $"{LocalizationStrings.FolderType}  ·  {FileOperationsService.FormatByteSize(payload.SizeBytes.Value)}";
                }

                MetadataPanel.Children.Clear();
                AddMetadataRow(LocalizationStrings.PreviewKindLabel, item.X2);

                if (item.IsDirectory && payload.FolderSummary != null) {
                    AddMetadataRow(LocalizationStrings.PreviewContentsLabel, payload.FolderSummary);
                }

                if (payload.SizeBytes.HasValue) {
                    AddMetadataRow(
                        LocalizationStrings.PreviewSizeLabel,
                        $"{FileOperationsService.FormatByteSize(payload.SizeBytes.Value)} ({payload.SizeBytes.Value:N0} B)");
                }

                if (!string.IsNullOrWhiteSpace(payload.ImageDimensions)) {
                    AddMetadataRow(LocalizationStrings.PreviewDimensionsLabel, payload.ImageDimensions);
                }
                if (!string.IsNullOrWhiteSpace(payload.ImageResolution)) {
                    AddMetadataRow(LocalizationStrings.PreviewColorDepthLabel, payload.ImageResolution);
                }
                if (!string.IsNullOrWhiteSpace(payload.CameraInfo)) {
                    AddMetadataRow(LocalizationStrings.PreviewCameraLabel, payload.CameraInfo);
                }
                if (!string.IsNullOrWhiteSpace(payload.DateTaken)) {
                    AddMetadataRow(LocalizationStrings.PreviewDateTakenLabel, payload.DateTaken);
                }
                if (payload.PdfPageCount > 0) {
                    AddMetadataRow(LocalizationStrings.PreviewPdfPagesLabel, payload.PdfPageCount.ToString());
                }
                if (!string.IsNullOrWhiteSpace(payload.ArchiveEntriesSummary)) {
                    AddMetadataRow(LocalizationStrings.PreviewArchiveEntriesLabel, payload.ArchiveEntriesSummary);
                }
                if (!string.IsNullOrWhiteSpace(payload.ArchiveRatioSummary)) {
                    AddMetadataRow(LocalizationStrings.PreviewArchiveRatioLabel, payload.ArchiveRatioSummary);
                }

                if (payload.Modified.HasValue) {
                    AddMetadataRow(LocalizationStrings.PreviewModifiedLabel, payload.Modified.Value.ToString("yyyy-MM-dd HH:mm:ss"));
                }

                if (payload.Created.HasValue) {
                    AddMetadataRow(LocalizationStrings.PreviewCreatedLabel, payload.Created.Value.ToString("yyyy-MM-dd HH:mm:ss"));
                }

                if (!string.IsNullOrWhiteSpace(item.ParentDirectory)) {
                    AddMetadataRow(LocalizationStrings.PreviewLocationLabel, item.ParentDirectory);
                }
            } catch (OperationCanceledException) {
            } catch {
                // Keep baseline info visible if deep inspection fails.
            }
        }

        private sealed class ArchivePeekEntry {
            public string RelativePath;
            public long UncompressedBytes;
            public bool IsFolder;
        }

        private sealed class InspectionPayload {
            public BitmapSource PreviewBitmap { get; set; }
            public string TextPreview { get; set; }
            public string ImageDimensions { get; set; }
            public string ImageResolution { get; set; }
            public string CameraInfo { get; set; }
            public string DateTaken { get; set; }
            public int PdfPageCount { get; set; }
            public List<ArchivePeekEntry> ArchiveEntries { get; set; }
            public string ArchiveEntriesSummary { get; set; }
            public string ArchiveRatioSummary { get; set; }
            public string FolderSummary { get; set; }
            public long? SizeBytes { get; set; }
            public DateTime? Created { get; set; }
            public DateTime? Modified { get; set; }
        }

        private static InspectionPayload BuildInspectionPayload(MyStruct item, string fullPath, bool autoCalculateFolderSize, CancellationToken token) {
            var payload = new InspectionPayload();
            token.ThrowIfCancellationRequested();

            if (item.IsDirectory) {
                var dirInfo = new DirectoryInfo(fullPath);
                if (dirInfo.Exists) {
                    payload.Created = dirInfo.CreationTime;
                    payload.Modified = dirInfo.LastWriteTime;
                    try {
                        if (autoCalculateFolderSize) {
                            long totalBytes = FileOperationsService.CalculateFolderSize(fullPath, token, out int totalFiles, out int totalDirs);
                            payload.SizeBytes = totalBytes;
                            payload.FolderSummary = LocalizationStrings.FolderContentsSummary(totalDirs, totalFiles);
                        } else {
                            int dirs = 0;
                            int files = 0;
                            foreach (string entry in Directory.EnumerateFileSystemEntries(fullPath)) {
                                token.ThrowIfCancellationRequested();
                                if (Directory.Exists(entry)) dirs++;
                                else files++;
                                if (dirs + files >= 10000) break;
                            }
                            payload.FolderSummary = LocalizationStrings.FolderContentsSummary(dirs, files);
                        }
                    } catch (OperationCanceledException) {
                        throw;
                    } catch {
                    }
                }
                return payload;
            }

            var fileInfo = new FileInfo(fullPath);
            if (!fileInfo.Exists) {
                return payload;
            }

            payload.SizeBytes = fileInfo.Length;
            payload.Created = fileInfo.CreationTime;
            payload.Modified = fileInfo.LastWriteTime;

            string ext = Path.GetExtension(fullPath) ?? string.Empty;
            string fileName = Path.GetFileName(fullPath) ?? string.Empty;

            if (NativeImageExtensions.Contains(ext)) {
                LoadNativeImagePreview(fullPath, payload);
                return payload;
            }

            if (string.Equals(ext, ".svg", StringComparison.OrdinalIgnoreCase)) {
                BitmapSource svgBmp = SvgThumbnailHelper.RenderSvg(fullPath, 480);
                if (svgBmp != null) {
                    payload.PreviewBitmap = svgBmp;
                    return payload;
                }
            }

            if (string.Equals(ext, ".pdf", StringComparison.OrdinalIgnoreCase)) {
                BitmapSource pdfBmp = PdfRenderer.RenderPage(fullPath, 0, 520, out int pageCount);
                if (pdfBmp != null) {
                    payload.PreviewBitmap = pdfBmp;
                    payload.PdfPageCount = pageCount;
                    return payload;
                }
            }

            if (string.Equals(ext, ".zip", StringComparison.OrdinalIgnoreCase)) {
                if (TryInspectZipArchive(fullPath, payload, token)) {
                    return payload;
                }
            }

            if (IsTextCandidate(fileName, ext)) {
                string text = TryReadSafeTextPreview(fullPath, 32 * 1024);
                if (text != null) {
                    payload.TextPreview = text;
                    return payload;
                }
            }

            // Use WinFinder's thumbnailer pipeline for rich high-res previews (HEIC, AVIF, WebP, SVG, PDF, Video, Office).
            ThumbnailResult richThumb = ExplorerBackend.Default.GetThumbnailResult(new ThumbnailRequest(
                fullPath,
                item.X0,
                item.X2,
                isDirectory: false,
                targetPixels: 480,
                priority: ThumbnailPriority.Immediate,
                deadlineMs: 5000,
                cancellationToken: token));

            if (richThumb != null && richThumb.HasImage) {
                payload.PreviewBitmap = richThumb.Image;
            }

            return payload;
        }

        private static void LoadNativeImagePreview(string fullPath, InspectionPayload payload) {
            try {
                using (var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
                    BitmapDecoder decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                    if (decoder.Frames.Count > 0) {
                        BitmapFrame frame = decoder.Frames[0];
                        payload.ImageDimensions = $"{frame.PixelWidth} × {frame.PixelHeight}";
                        int bpp = frame.Format.BitsPerPixel;
                        if (frame.DpiX > 0 && bpp > 0) {
                            payload.ImageResolution = $"{Math.Round(frame.DpiX)} DPI · {bpp}-bit";
                        }
                        if (frame.Metadata is BitmapMetadata meta) {
                            try {
                                string maker = meta.CameraManufacturer?.Trim();
                                string model = meta.CameraModel?.Trim();
                                string cam = !string.IsNullOrEmpty(model)
                                    ? (string.IsNullOrEmpty(maker) || model.StartsWith(maker, StringComparison.OrdinalIgnoreCase) ? model : $"{maker} {model}")
                                    : maker;
                                if (!string.IsNullOrWhiteSpace(cam)) payload.CameraInfo = cam;
                            } catch { }
                            try {
                                if (!string.IsNullOrWhiteSpace(meta.DateTaken)) payload.DateTaken = meta.DateTaken.Trim();
                            } catch { }
                        }
                    }
                }

                using (var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = 600;
                    bmp.StreamSource = stream;
                    bmp.EndInit();
                    bmp.Freeze();
                    payload.PreviewBitmap = bmp;
                }
            } catch {
                // Fall back to existing icon if WIC cannot decode.
            }
        }

        private static bool TryInspectZipArchive(string fullPath, InspectionPayload payload, CancellationToken token) {
            try {
                using (ZipArchive archive = ZipFile.OpenRead(fullPath)) {
                    var entries = new List<ArchivePeekEntry>();
                    long totalUncompressed = 0;
                    long totalCompressed = 0;
                    int fileCount = 0;

                    foreach (ZipArchiveEntry entry in archive.Entries) {
                        token.ThrowIfCancellationRequested();
                        bool isFolder = entry.FullName.EndsWith("/", StringComparison.Ordinal) || entry.FullName.EndsWith("\\", StringComparison.Ordinal);
                        if (!isFolder) {
                            fileCount++;
                            totalUncompressed += entry.Length;
                            totalCompressed += entry.CompressedLength;
                        }
                        if (entries.Count < 100) {
                            entries.Add(new ArchivePeekEntry {
                                RelativePath = entry.FullName,
                                UncompressedBytes = entry.Length,
                                IsFolder = isFolder
                            });
                        }
                    }

                    payload.ArchiveEntries = entries;
                    payload.ArchiveEntriesSummary = $"{fileCount:N0} ({FileOperationsService.FormatByteSize(totalUncompressed)})";
                    if (totalUncompressed > 0) {
                        double savedPct = Math.Max(0, (1.0 - (double)totalCompressed / totalUncompressed) * 100.0);
                        payload.ArchiveRatioSummary = $"{savedPct:0.#}% saved";
                    }
                    return true;
                }
            } catch (OperationCanceledException) {
                throw;
            } catch {
                return false;
            }
        }

        private void RenderArchiveEntries(List<ArchivePeekEntry> entries) {
            ArchiveEntriesPanel.Children.Clear();
            foreach (ArchivePeekEntry entry in entries) {
                var row = new Grid { Margin = new Thickness(2, 2.5, 2, 2.5) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var name = new TextBlock {
                    Text = (entry.IsFolder ? "📁 " : "📄 ") + entry.RelativePath,
                    FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
                    FontSize = 11.5,
                    Foreground = entry.IsFolder ? palette.AccentBrush : palette.PrimaryText,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    ToolTip = entry.RelativePath
                };
                Grid.SetColumn(name, 0);

                var size = new TextBlock {
                    Text = entry.IsFolder ? string.Empty : FileOperationsService.FormatByteSize(entry.UncompressedBytes),
                    FontFamily = new FontFamily("Consolas, Segoe UI"),
                    FontSize = 11,
                    Foreground = palette.MutedText,
                    Margin = new Thickness(8, 0, 0, 0)
                };
                Grid.SetColumn(size, 1);

                row.Children.Add(name);
                row.Children.Add(size);
                ArchiveEntriesPanel.Children.Add(row);
            }
        }

        private void UpdatePdfPagerUi() {
            PdfPageText.Text = $"{currentPdfPageIndex + 1} / {currentPdfPageCount}";
            PdfPrevBtn.IsEnabled = currentPdfPageIndex > 0;
            PdfNextBtn.IsEnabled = currentPdfPageIndex < currentPdfPageCount - 1;
        }

        private void PdfPrevBtn_Click(object sender, RoutedEventArgs e) {
            if (currentPdfPageIndex > 0) {
                _ = LoadPdfPageAsync(currentPdfPageIndex - 1);
            }
        }

        private void PdfNextBtn_Click(object sender, RoutedEventArgs e) {
            if (currentPdfPageIndex < currentPdfPageCount - 1) {
                _ = LoadPdfPageAsync(currentPdfPageIndex + 1);
            }
        }

        private async Task LoadPdfPageAsync(int pageIndex) {
            string path = currentInspectedPath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
            currentPdfPageIndex = pageIndex;
            UpdatePdfPagerUi();

            BitmapSource bmp = await Task.Run(() => PdfRenderer.RenderPage(path, pageIndex, 520, out _));
            if (bmp != null && string.Equals(currentInspectedPath, path, StringComparison.OrdinalIgnoreCase)) {
                PreviewImage.Source = bmp;
            }
        }

        private static bool IsTextCandidate(string fileName, string ext) {
            if (TextExtensions.Contains(ext)) {
                return true;
            }
            if (string.IsNullOrEmpty(ext)) {
                string upper = (fileName ?? string.Empty).ToUpperInvariant();
                return upper == "README" || upper == "LICENSE" || upper == "MAKEFILE" || upper == "DOCKERFILE";
            }
            return false;
        }

        private static string TryReadSafeTextPreview(string path, int maxBytes) {
            try {
                byte[] buffer;
                int read;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
                    int toRead = (int)Math.Min(maxBytes, fs.Length);
                    buffer = new byte[toRead];
                    read = fs.Read(buffer, 0, toRead);
                }

                if (read == 0) {
                    return string.Empty;
                }

                // Reject binary files containing null bytes.
                int probeLen = Math.Min(read, 4096);
                for (int i = 0; i < probeLen; i++) {
                    if (buffer[i] == 0) {
                        return null;
                    }
                }

                using (var ms = new MemoryStream(buffer, 0, read))
                using (var reader = new StreamReader(ms, Encoding.UTF8, detectEncodingFromByteOrderMarks: true)) {
                    return reader.ReadToEnd();
                }
            } catch {
                return null;
            }
        }

        private void AddMetadataRow(string label, string value) {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 9) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var labelText = new TextBlock {
                Text = label,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 1, 6, 0)
            };
            labelText.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");

            var valueText = new TextBlock {
                Text = value ?? string.Empty,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 13.5,
                TextWrapping = TextWrapping.Wrap,
                ToolTip = value,
                VerticalAlignment = VerticalAlignment.Top
            };
            valueText.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryTextBrush");

            var valueHost = new SquircleBorder {
                CornerRadius = 7.0,
                Padding = new Thickness(4, 1, 4, 1),
                Margin = new Thickness(-4, -1, 0, -1),
                Background = Brushes.Transparent,
                Cursor = System.Windows.Input.Cursors.Hand,
                Child = valueText
            };
            string capturedLabel = label;
            string capturedValue = value ?? string.Empty;
            valueHost.MouseEnter += (_, __) => valueHost.Background = palette.ControlHoverBackground;
            valueHost.MouseLeave += (_, __) => valueHost.Background = Brushes.Transparent;
            valueHost.MouseLeftButtonUp += (_, ev) => {
                if (string.IsNullOrWhiteSpace(capturedValue)) return;
                try {
                    Clipboard.SetText(capturedValue);
                    InfoToastRequested?.Invoke(this, LocalizationStrings.ToastMetadataCopied(capturedLabel));
                    ev.Handled = true;
                } catch {
                }
            };

            Grid.SetColumn(labelText, 0);
            Grid.SetColumn(valueHost, 1);
            row.Children.Add(labelText);
            row.Children.Add(valueHost);
            MetadataPanel.Children.Add(row);
        }

        private void CopyTextPreviewBtn_Click(object sender, RoutedEventArgs e) {
            if (string.IsNullOrEmpty(currentCodeText)) return;
            try {
                Clipboard.SetText(currentCodeText);
                InfoToastRequested?.Invoke(this, LocalizationStrings.ToastTextCopied);
            } catch {
            }
        }

        private void PreviewStageBorder_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) {
            if (currentPdfPageCount > 1 && PdfPagerBar.Visibility == Visibility.Visible) {
                if (e.Delta < 0 && currentPdfPageIndex < currentPdfPageCount - 1) {
                    _ = LoadPdfPageAsync(currentPdfPageIndex + 1);
                    e.Handled = true;
                } else if (e.Delta > 0 && currentPdfPageIndex > 0) {
                    _ = LoadPdfPageAsync(currentPdfPageIndex - 1);
                    e.Handled = true;
                }
            }
        }

        private void PreviewImage_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e) {
            if (string.IsNullOrWhiteSpace(currentInspectedPath) || !File.Exists(currentInspectedPath)) return;
            BitmapSource source = PreviewImage.Source as BitmapSource;
            if (source == null) return;

            e.Handled = true;
            ShowImageLightbox(currentInspectedPath, source);
        }

        private void ShowImageLightbox(string filePath, BitmapSource fallbackBitmap) {
            Window owner = Window.GetWindow(this);
            BitmapSource hiRes = fallbackBitmap;

            try {
                string ext = Path.GetExtension(filePath) ?? string.Empty;
                if (NativeImageExtensions.Contains(ext)) {
                    using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.StreamSource = fs;
                        bmp.EndInit();
                        bmp.Freeze();
                        hiRes = bmp;
                    }
                } else if (string.Equals(ext, ".svg", StringComparison.OrdinalIgnoreCase)) {
                    BitmapSource svg = SvgThumbnailHelper.RenderSvg(filePath, 1600);
                    if (svg != null) hiRes = svg;
                } else if (string.Equals(ext, ".pdf", StringComparison.OrdinalIgnoreCase)) {
                    BitmapSource pdf = PdfRenderer.RenderPage(filePath, currentPdfPageIndex, 1600, out _);
                    if (pdf != null) hiRes = pdf;
                }
            } catch {
            }

            double workW = SystemParameters.WorkArea.Width;
            double workH = SystemParameters.WorkArea.Height;

            var lightbox = new Window {
                Owner = owner,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                Width = Math.Min(workW * 0.88, Math.Max(720, hiRes.PixelWidth + 80)),
                Height = Math.Min(workH * 0.88, Math.Max(520, hiRes.PixelHeight + 120)),
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };

            double zoom = 1.0;
            bool isFitMode = true;
            var img = new Image {
                Source = hiRes,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

            var scroll = new ScrollViewer {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = img,
                Background = Brushes.Transparent,
                Padding = new Thickness(12)
            };

            var zoomLabel = new TextBlock {
                Text = $"{hiRes.PixelWidth} × {hiRes.PixelHeight}  ·  {LocalizationStrings.LightboxFitBtn}",
                FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
                FontSize = 12.5,
                Foreground = Brushes.White,
                Opacity = 0.85,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 10, 0)
            };

            Action applyZoom = () => {
                if (isFitMode) {
                    img.Stretch = Stretch.Uniform;
                    img.ClearValue(FrameworkElement.WidthProperty);
                    img.ClearValue(FrameworkElement.HeightProperty);
                    zoomLabel.Text = $"{hiRes.PixelWidth} × {hiRes.PixelHeight}  ·  {LocalizationStrings.LightboxFitBtn}";
                } else {
                    img.Stretch = Stretch.Fill;
                    img.Width = Math.Max(40, hiRes.PixelWidth * zoom);
                    img.Height = Math.Max(40, hiRes.PixelHeight * zoom);
                    zoomLabel.Text = $"{hiRes.PixelWidth} × {hiRes.PixelHeight}  ·  {Math.Round(zoom * 100)}%";
                }
            };

            scroll.PreviewMouseWheel += (_, ev) => {
                ev.Handled = true;
                if (isFitMode) {
                    double fitScale = Math.Min(
                        Math.Max(100, scroll.ViewportWidth - 24) / Math.Max(1, hiRes.PixelWidth),
                        Math.Max(100, scroll.ViewportHeight - 24) / Math.Max(1, hiRes.PixelHeight));
                    zoom = Math.Max(0.15, Math.Min(5.0, fitScale));
                    isFitMode = false;
                }
                zoom = Math.Max(0.15, Math.Min(5.0, zoom * (ev.Delta > 0 ? 1.15 : 1.0 / 1.15)));
                applyZoom();
            };

            bool isPanning = false;
            Point panOrigin = default(Point);
            double panStartH = 0;
            double panStartV = 0;
            scroll.PreviewMouseLeftButtonDown += (_, ev) => {
                if (!isFitMode && (scroll.ScrollableWidth > 0 || scroll.ScrollableHeight > 0)) {
                    isPanning = true;
                    panOrigin = ev.GetPosition(scroll);
                    panStartH = scroll.HorizontalOffset;
                    panStartV = scroll.VerticalOffset;
                    scroll.Cursor = System.Windows.Input.Cursors.SizeAll;
                    scroll.CaptureMouse();
                    ev.Handled = true;
                }
            };
            scroll.PreviewMouseMove += (_, ev) => {
                if (!isPanning) return;
                Point cur = ev.GetPosition(scroll);
                scroll.ScrollToHorizontalOffset(panStartH - (cur.X - panOrigin.X));
                scroll.ScrollToVerticalOffset(panStartV - (cur.Y - panOrigin.Y));
            };
            scroll.PreviewMouseLeftButtonUp += (_, __) => {
                if (!isPanning) return;
                isPanning = false;
                scroll.ReleaseMouseCapture();
                scroll.Cursor = System.Windows.Input.Cursors.Arrow;
            };

            var headerBar = new Grid { Margin = new Thickness(16, 10, 12, 6) };
            headerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleText = new TextBlock {
                Text = Path.GetFileName(filePath),
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 14.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(titleText, 0);

            var controlsStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            controlsStack.Children.Add(zoomLabel);

            Func<string, Action, Button> makePillBtn = (label, onClick) => {
                var b = new Button {
                    Content = label,
                    Height = 28,
                    Padding = new Thickness(10, 0, 10, 0),
                    Margin = new Thickness(4, 0, 0, 0),
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 12,
                    Foreground = Brushes.White,
                    Background = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
                    BorderThickness = new Thickness(0),
                    FocusVisualStyle = null,
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                var tpl = new ControlTemplate(typeof(Button));
                var sb = new FrameworkElementFactory(typeof(SquircleBorder));
                sb.SetValue(SquircleBorder.CornerRadiusProperty, 9.0);
                sb.SetBinding(SquircleBorder.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
                sb.SetBinding(SquircleBorder.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
                var cp = new FrameworkElementFactory(typeof(ContentPresenter));
                cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
                cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
                sb.AppendChild(cp);
                tpl.VisualTree = sb;
                b.Template = tpl;
                b.Click += (_, __) => onClick();
                return b;
            };

            controlsStack.Children.Add(makePillBtn(LocalizationStrings.LightboxFitBtn, () => { isFitMode = true; applyZoom(); }));
            controlsStack.Children.Add(makePillBtn(LocalizationStrings.LightboxActualBtn, () => { isFitMode = false; zoom = 1.0; applyZoom(); }));
            controlsStack.Children.Add(makePillBtn("×", () => lightbox.Close()));
            Grid.SetColumn(controlsStack, 1);

            headerBar.Children.Add(titleText);
            headerBar.Children.Add(controlsStack);
            headerBar.MouseLeftButtonDown += (_, ev) => {
                if (ev.LeftButton == System.Windows.Input.MouseButtonState.Pressed) {
                    try { lightbox.DragMove(); } catch { }
                }
            };

            var footerHint = new TextBlock {
                Text = LocalizationStrings.LightboxHint,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 11.5,
                Foreground = Brushes.White,
                Opacity = 0.55,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 10)
            };

            var body = new Grid();
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(headerBar, 0);
            Grid.SetRow(scroll, 1);
            Grid.SetRow(footerHint, 2);
            body.Children.Add(headerBar);
            body.Children.Add(scroll);
            body.Children.Add(footerHint);

            var shell = new SquircleBorder {
                Margin = new Thickness(12),
                CornerRadius = 18.0,
                Background = new SolidColorBrush(Color.FromArgb(242, 20, 20, 24)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Child = body,
                Effect = new System.Windows.Media.Effects.DropShadowEffect {
                    Color = Colors.Black,
                    Opacity = 0.45,
                    BlurRadius = 24,
                    ShadowDepth = 6,
                    Direction = 270
                }
            };

            lightbox.Content = shell;
            lightbox.PreviewKeyDown += (_, ev) => {
                if (ev.Key == System.Windows.Input.Key.Escape || ev.Key == System.Windows.Input.Key.Space) {
                    ev.Handled = true;
                    lightbox.Close();
                } else if (ev.Key == System.Windows.Input.Key.D0 || ev.Key == System.Windows.Input.Key.NumPad0) {
                    ev.Handled = true;
                    isFitMode = true;
                    applyZoom();
                } else if (ev.Key == System.Windows.Input.Key.D1 || ev.Key == System.Windows.Input.Key.NumPad1) {
                    ev.Handled = true;
                    isFitMode = false;
                    zoom = 1.0;
                    applyZoom();
                }
            };
            lightbox.ShowDialog();
        }

        private void CancelPendingInspection() {
            if (inspectCts != null) {
                try {
                    inspectCts.Cancel();
                    inspectCts.Dispose();
                } catch {
                }
                inspectCts = null;
            }
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) {
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }

        private void OpenActionButton_Click(object sender, RoutedEventArgs e) {
            if (!string.IsNullOrWhiteSpace(currentInspectedPath)) {
                OpenPathRequested?.Invoke(this, currentInspectedPath);
            }
        }

        private void RevealActionButton_Click(object sender, RoutedEventArgs e) {
            if (!string.IsNullOrWhiteSpace(currentInspectedPath)) {
                RevealPathRequested?.Invoke(this, currentInspectedPath);
            }
        }

        private void CopyPathActionButton_Click(object sender, RoutedEventArgs e) {
            if (!string.IsNullOrWhiteSpace(currentInspectedPath)) {
                CopyPathRequested?.Invoke(this, currentInspectedPath);
            }
        }

        private void ComputeSha256Button_Click(object sender, RoutedEventArgs e) {
            ComputeHashAsync("SHA256");
        }

        private void ComputeMd5Button_Click(object sender, RoutedEventArgs e) {
            ComputeHashAsync("MD5");
        }

        private async void ComputeHashAsync(string algorithm) {
            string path = currentInspectedPath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;

            HashResultCard.Visibility = Visibility.Visible;
            HashAlgoLabel.Text = algorithm;
            HashValueText.Text = LocalizationStrings.PreviewComputing;
            lastComputedHash = string.Empty;
            lastComputedAlgo = algorithm;

            try {
                string hash = await Task.Run(() => FileOperationsService.ComputeFileHash(path, algorithm));
                if (!string.Equals(currentInspectedPath, path, StringComparison.OrdinalIgnoreCase)) {
                    return;
                }
                lastComputedHash = hash;
                HashValueText.Text = hash;
            } catch (Exception ex) {
                HashValueText.Text = ex.Message;
            }
        }

        private void HashResultCard_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) {
            if (string.IsNullOrWhiteSpace(lastComputedHash)) return;
            try {
                Clipboard.SetText(lastComputedHash);
                HashCopied?.Invoke(this, lastComputedAlgo);
            } catch {
            }
        }
    }
}
