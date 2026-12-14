using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinFinder.Backend;

namespace WinFinder.Utilities {
    internal static class PlaceholderIconFactory {
        private const int PixelSize = 210;
        private const int MaxCachedBadges = 64;
        private const int PrewarmBatchSize = 4;
        private static readonly Dictionary<string, BitmapSource> BadgeCache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        private static readonly Queue<string> BadgeInsertionOrder = new Queue<string>();
        private static readonly object BadgeSync = new object();
        private static bool prewarmScheduled;

        private static readonly string[] PrewarmExtensions = {
            "JPG", "JPEG", "PNG", "GIF", "BMP", "WEBP", "HEIC",
            "MP4", "MKV", "AVI", "MOV",
            "MP3", "WAV", "FLAC",
            "PDF", "DOC", "DOCX", "XLS", "XLSX", "PPT", "PPTX", "TXT", "MD", "CSV", "LOG",
            "JSON", "XML", "HTML", "CSS", "JS", "TS", "CS", "PY", "C", "CPP", "H"
        };

        public static BitmapSource GetPlaceholder(string format, bool isDirectory, string folderNameOrPath = null, FileTagColor tagColor = FileTagColor.None) {
            if (isDirectory) {
                return FolderIconFactory.GetFolderIcon(folderNameOrPath, tagColor);
            }

            ThumbnailResult known = StaticIconCatalog.TryGetStaticIcon(format, isDirectory, string.Empty);
            if (known != null && known.HasImage) {
                return known.Image;
            }

            string extension = NormalizeExtension(format);
            if (extension.Length == 0) {
                return StaticIconCatalog.GenericFileIcon;
            }

            SchedulePrewarm();
            return GetOrCreateBadgeIcon(extension);
        }

        private static string NormalizeExtension(string format) {
            string extension = (format ?? string.Empty).Trim().TrimStart('.');
            return extension.Length > 8 ? extension.Substring(0, 8) : extension;
        }

        private static BitmapSource GetOrCreateBadgeIcon(string extension) {
            lock (BadgeSync) {
                if (BadgeCache.TryGetValue(extension, out BitmapSource cached)) {
                    return cached;
                }
            }

            BitmapSource created = CreateBadgeIcon(extension);

            lock (BadgeSync) {
                if (BadgeCache.TryGetValue(extension, out BitmapSource raced)) {
                    return raced;
                }

                EvictOldestBadges();
                BadgeCache[extension] = created;
                BadgeInsertionOrder.Enqueue(extension);
            }

            return created;
        }

        private static void EvictOldestBadges() {
            if (BadgeCache.Count < MaxCachedBadges) {
                return;
            }

            int evictCount = Math.Max(1, MaxCachedBadges / 2);
            for (int i = 0; i < evictCount && BadgeInsertionOrder.Count > 0; i++) {
                BadgeCache.Remove(BadgeInsertionOrder.Dequeue());
            }
        }

        private static void SchedulePrewarm() {
            if (prewarmScheduled) {
                return;
            }

            prewarmScheduled = true;
            Dispatcher dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished) {
                return;
            }

            var remaining = new Queue<string>(PrewarmExtensions);
            Action step = null;
            step = () => {
                for (int i = 0; i < PrewarmBatchSize && remaining.Count > 0; i++) {
                    GetOrCreateBadgeIcon(remaining.Dequeue());
                }

                Dispatcher current = Application.Current?.Dispatcher;
                if (remaining.Count > 0 && current != null && !current.HasShutdownStarted && !current.HasShutdownFinished) {
                    current.BeginInvoke(DispatcherPriority.Background, step);
                }
            };

            dispatcher.BeginInvoke(DispatcherPriority.Background, step);
        }

        private static BitmapSource CreateBadgeIcon(string extension) {
            const double size = PixelSize;
            Color accent = GetCategoryColor(extension);
            var visual = new DrawingVisual();
            using (DrawingContext context = visual.RenderOpen()) {
                double pageLeft = size * 0.14;
                double pageTop = size * 0.06;
                double pageWidth = size * 0.72;
                double pageHeight = size * 0.88;
                double radius = size * 0.085;
                double fold = size * 0.17;
                double bandHeight = pageHeight * 0.255;

                // Soft contact shadow
                var shadowBrush = new RadialGradientBrush(Color.FromArgb(42, 0, 0, 0), Color.FromArgb(0, 0, 0, 0));
                shadowBrush.Freeze();
                context.DrawEllipse(shadowBrush, null, new Point(size * 0.5, pageTop + pageHeight + size * 0.01), pageWidth * 0.46, size * 0.032);

                StreamGeometry pageGeom = SquircleGeometry.Create(pageWidth, pageHeight, radius, inset: 0);
                var paperBrush = new LinearGradientBrush(
                    Color.FromRgb(0xFF, 0xFF, 0xFF),
                    Color.FromRgb(0xEC, 0xEE, 0xF3),
                    new Point(0.5, 0.0),
                    new Point(0.5, 1.0));
                paperBrush.Freeze();

                var accentDark = Color.FromRgb(
                    (byte)Math.Max(0, accent.R - 22),
                    (byte)Math.Max(0, accent.G - 22),
                    (byte)Math.Max(0, accent.B - 22));
                var accentBrush = new LinearGradientBrush(accent, accentDark, new Point(0.5, 0), new Point(0.5, 1));
                accentBrush.Freeze();

                var outlinePen = new Pen(new SolidColorBrush(Color.FromArgb(90, 0x90, 0x98, 0xA8)), Math.Max(1.0, size * 0.008));
                outlinePen.Freeze();

                context.PushTransform(new TranslateTransform(pageLeft, pageTop));
                context.DrawGeometry(paperBrush, null, pageGeom);

                context.PushClip(pageGeom);

                // Subtle decorative content lines on upper paper body
                var lineBrush = new SolidColorBrush(Color.FromArgb(34, 0x52, 0x5A, 0x6A));
                lineBrush.Freeze();
                double lineH = size * 0.028;
                for (int i = 0; i < 3; i++) {
                    double lw = pageWidth * (i == 2 ? 0.44 : 0.64);
                    StreamGeometry linePill = SquircleGeometry.Create(lw, lineH, lineH * 0.45);
                    context.PushTransform(new TranslateTransform(pageWidth * 0.14, pageHeight * (0.25 + i * 0.11)));
                    context.DrawGeometry(lineBrush, null, linePill);
                    context.Pop();
                }

                // Smooth corner accent ear
                var foldGeometry = new StreamGeometry();
                using (StreamGeometryContext g = foldGeometry.Open()) {
                    g.BeginFigure(new Point(pageWidth - fold, 0), true, true);
                    g.LineTo(new Point(pageWidth, 0), true, false);
                    g.LineTo(new Point(pageWidth, fold), true, false);
                    g.QuadraticBezierTo(new Point(pageWidth - fold, fold), new Point(pageWidth - fold, 0), true, false);
                }
                foldGeometry.Freeze();
                context.DrawGeometry(accentBrush, null, foldGeometry);

                // Bottom colored extension pill band
                double bandTop = pageHeight - bandHeight;
                context.DrawRectangle(accentBrush, null, new Rect(0, bandTop, pageWidth, bandHeight));

                string text = extension.ToUpperInvariant();
                var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
                double fontSize = bandHeight * 0.54;
                double maxWidth = pageWidth * 0.86;
                FormattedText formatted = CreateBadgeText(text, typeface, fontSize);
                while (formatted.Width > maxWidth && fontSize > bandHeight * 0.28) {
                    fontSize *= 0.88;
                    formatted = CreateBadgeText(text, typeface, fontSize);
                }

                if (formatted.Width > maxWidth) {
                    formatted.MaxTextWidth = maxWidth;
                    formatted.Trimming = TextTrimming.CharacterEllipsis;
                }

                double textWidth = Math.Min(formatted.Width, maxWidth);
                double textX = (pageWidth - textWidth) / 2.0;
                double textY = bandTop + (bandHeight - formatted.Height) / 2.0;
                context.DrawText(formatted, new Point(textX, textY));

                context.Pop(); // clip

                StreamGeometry outlineGeom = SquircleGeometry.Create(pageWidth, pageHeight, radius, inset: Math.Max(0.5, size * 0.004));
                context.DrawGeometry(null, outlinePen, outlineGeom);
                context.Pop(); // translate
            }

            var bitmap = new RenderTargetBitmap(PixelSize, PixelSize, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }

        private static FormattedText CreateBadgeText(string text, Typeface typeface, double fontSize) {
            return new FormattedText(
                text,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                typeface,
                fontSize,
                Brushes.White,
                1.0);
        }

        private static Color GetCategoryColor(string extension) {
            return ExtensionCategoryColors.TryGetValue(extension, out Color color)
                ? color
                : Color.FromRgb(0x6B, 0x72, 0x80);
        }

        private static readonly Dictionary<string, Color> ExtensionCategoryColors = BuildCategoryColorMap();

        private static Dictionary<string, Color> BuildCategoryColorMap() {
            var map = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase);
            AddCategory(map, Color.FromRgb(0x33, 0xA0, 0x6F),
                "JPG", "JPEG", "JPE", "JFIF", "PNG", "GIF", "BMP", "WEBP", "TIF", "TIFF",
                "HEIC", "HEIF", "AVIF", "JXL", "ICO", "SVG", "RAW", "CR2", "NEF", "ARW", "DNG", "PSD", "PSB", "XCF");
            AddCategory(map, Color.FromRgb(0x7A, 0x5A, 0xF8),
                "MP4", "M4V", "MOV", "MKV", "AVI", "WEBM", "WMV", "MPEG", "MPG", "TS", "M2TS", "3GP", "FLV", "RM", "RMVB", "VOB");
            AddCategory(map, Color.FromRgb(0xD6, 0x40, 0x7F),
                "MP3", "WAV", "FLAC", "AAC", "OGG", "M4A", "WMA", "APE", "OPUS", "MID", "MIDI", "AIFF", "AMR");
            AddCategory(map, Color.FromRgb(0xE0, 0x8A, 0x00),
                "ZIP", "7Z", "RAR", "TAR", "GZ", "BZ2", "XZ", "TGZ", "ZST", "LZ", "LZMA", "ISO", "CAB");
            AddCategory(map, Color.FromRgb(0xD9, 0x53, 0x4F),
                "PDF", "DOC", "DOCX", "XLS", "XLSX", "PPT", "PPTX", "RTF", "ODT", "ODS", "ODP", "TXT", "MD", "CSV", "LOG", "WPS", "ET");
            AddCategory(map, Color.FromRgb(0x4F, 0x7E, 0xEA),
                "JSON", "XML", "HTML", "HTM", "XHTML", "CSS", "JS", "MJS", "TSX", "JSX", "CS", "PY", "C", "CPP", "CC", "H", "HPP",
                "JAVA", "GO", "RS", "RB", "PHP", "SQL", "SH", "BAT", "CMD", "PS1", "YAML", "YML", "TOML", "INI", "CONFIG", "SLN",
                "CSPROJ", "VB", "LUA", "KT", "SWIFT");
            AddCategory(map, Color.FromRgb(0x5B, 0x64, 0x72),
                "EXE", "MSI", "DLL", "SYS", "BIN", "DAT", "COM", "SCR", "OCX", "LIB", "OBJ", "PDB");
            return map;
        }

        private static void AddCategory(Dictionary<string, Color> map, Color color, params string[] extensions) {
            foreach (string extension in extensions) {
                map[extension] = color;
            }
        }
    }
}
