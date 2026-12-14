using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinFinder.Utilities {
    public enum FolderVisualStyle {
        MacBlue = 0,
        ClassicAmber = 1
    }

    public enum FolderGlyphKind {
        None = 0,
        Home,
        Desktop,
        Downloads,
        Documents,
        Pictures,
        Music,
        Videos,
        Code,
        Archive,
        Cloud,
        Settings
    }

    /// <summary>
    /// High-DPI vector-rendered, continuous-curvature squircle folder icon engine inspired by
    /// macOS Sequoia Finder and OneCommander Pro. Supports color-tagged folders, selectable
    /// default folder themes (MacBlue / ClassicAmber), and subtle embossed semantic glyphs.
    /// </summary>
    public static class FolderIconFactory {
        private const int DefaultRenderPixels = 224;
        private static readonly object CacheSync = new object();
        private static readonly Dictionary<string, BitmapSource> Cache = new Dictionary<string, BitmapSource>(StringComparer.Ordinal);

        private static FolderVisualStyle currentDefaultStyle = FolderVisualStyle.MacBlue;

        public static FolderVisualStyle DefaultStyle {
            get {
                lock (CacheSync) {
                    return currentDefaultStyle;
                }
            }
            set {
                lock (CacheSync) {
                    currentDefaultStyle = value;
                }
            }
        }

        public static BitmapSource GetFolderIcon(
            string folderNameOrPath,
            FileTagColor tagColor = FileTagColor.None,
            int pixelSize = DefaultRenderPixels) {
            FolderVisualStyle style = DefaultStyle;
            FolderGlyphKind glyph = DetectGlyph(folderNameOrPath);
            return GetFolderIcon(style, tagColor, glyph, pixelSize);
        }

        public static BitmapSource GetFolderIcon(
            FolderVisualStyle style,
            FileTagColor tagColor,
            FolderGlyphKind glyph,
            int pixelSize = DefaultRenderPixels) {
            int size = Math.Max(32, Math.Min(512, pixelSize));
            string key = $"{(int)style}|{(int)tagColor}|{(int)glyph}|{size}";

            lock (CacheSync) {
                if (Cache.TryGetValue(key, out BitmapSource cached)) {
                    return cached;
                }
            }

            BitmapSource rendered = RenderFolderBitmap(style, tagColor, glyph, size);

            lock (CacheSync) {
                if (Cache.TryGetValue(key, out BitmapSource raced)) {
                    return raced;
                }
                if (Cache.Count > 256) {
                    Cache.Clear();
                }
                Cache[key] = rendered;
            }

            return rendered;
        }

        public static FolderGlyphKind DetectGlyph(string folderNameOrPath) {
            if (string.IsNullOrWhiteSpace(folderNameOrPath)) {
                return FolderGlyphKind.None;
            }

            string trimmed = folderNameOrPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string name = Path.GetFileName(trimmed);
            if (string.IsNullOrWhiteSpace(name)) {
                return FolderGlyphKind.None;
            }

            if (string.Equals(name, Environment.UserName, StringComparison.OrdinalIgnoreCase)) {
                return FolderGlyphKind.Home;
            }

            string lower = name.ToLowerInvariant();
            if (lower == "downloads" || lower == "download" || lower == "下载") return FolderGlyphKind.Downloads;
            if (lower == "desktop" || lower == "桌面") return FolderGlyphKind.Desktop;
            if (lower == "documents" || lower == "my documents" || lower == "docs" || lower == "doc" || lower == "文稿" || lower == "文档") return FolderGlyphKind.Documents;
            if (lower == "pictures" || lower == "photos" || lower == "images" || lower == "img" || lower == "wallpapers" || lower == "assets" || lower == "ico" || lower == "icon" || lower == "icons" || lower == "图片" || lower == "照片") return FolderGlyphKind.Pictures;
            if (lower == "music" || lower == "audio" || lower == "songs" || lower == "音乐") return FolderGlyphKind.Music;
            if (lower == "videos" || lower == "movies" || lower == "films" || lower == "clips" || lower == "视频") return FolderGlyphKind.Videos;
            if (lower == "onedrive" || lower == "icloud" || lower == "icloud drive" || lower == "dropbox" || lower == "google drive" || lower == "cloud") return FolderGlyphKind.Cloud;
            if (lower == "src" || lower == "source" || lower == "code" || lower == "scripts" || lower == "backend" || lower == "controls" || lower == "models" || lower == "utilities" || lower == "tools" || lower == "native" || lower == "projects" || lower == "repos" || lower == "git" || lower == "github" || lower == ".git" || lower == ".github" || lower == ".vscode" || lower.Contains("code") || lower.Contains("git")) return FolderGlyphKind.Code;
            if (lower == "dist" || lower == "publish" || lower == "release" || lower == "releases" || lower == "build" || lower == "builds" || lower == "bin" || lower == "packages" || lower == "archive" || lower == "archives" || lower == "backup" || lower == "backups") return FolderGlyphKind.Archive;
            if (lower == "properties" || lower == "config" || lower == "settings" || lower.StartsWith(".", StringComparison.Ordinal)) return FolderGlyphKind.Settings;

            return FolderGlyphKind.None;
        }

        private struct FolderPalette {
            public Color BackTop;
            public Color BackBottom;
            public Color FrontTop;
            public Color FrontMid;
            public Color FrontBottom;
            public Color RimStroke;
            public Color EmbossDark;
            public Color EmbossLight;
        }

        private static FolderPalette ResolvePalette(FolderVisualStyle style, FileTagColor tagColor) {
            switch (tagColor) {
                case FileTagColor.Red:
                    return MakePalette("#D93D42", "#B7232A", "#FF8688", "#F2565B", "#D9383E", "#44FFFFFF", "#446D0D12", "#42FFD4D6");
                case FileTagColor.Orange:
                    return MakePalette("#D9721A", "#B5550B", "#FFB96E", "#F79234", "#DE7416", "#44FFFFFF", "#446E3004", "#44FFE4C2");
                case FileTagColor.Yellow:
                    return MakePalette("#CFA012", "#A87E06", "#FFE47A", "#F4C531", "#DAA514", "#48FFFFFF", "#42634800", "#4AFFF5C4");
                case FileTagColor.Green:
                    return MakePalette("#1FA156", "#147D40", "#6FE59E", "#3AC974", "#21A859", "#44FFFFFF", "#440B4D25", "#44D3FFE4");
                case FileTagColor.Blue:
                    return MakePalette("#2878E0", "#1C5DB8", "#74C2FF", "#429CF8", "#237AE8", "#44FFFFFF", "#440B346E", "#48D8F0FF");
                case FileTagColor.Purple:
                    return MakePalette("#7E4AD9", "#6030B8", "#C89BFF", "#9E6BF7", "#7D49DF", "#44FFFFFF", "#44361270", "#46EFE2FF");
                case FileTagColor.Gray:
                    return MakePalette("#646C78", "#4B525C", "#B0B8C4", "#8D96A4", "#6D7684", "#40FFFFFF", "#4421262E", "#42E8ECF2");
                default:
                    if (style == FolderVisualStyle.ClassicAmber) {
                        return MakePalette("#D9901A", "#BA740D", "#FFD978", "#F7BA3E", "#E39B1D", "#4AFFFFFF", "#406E4104", "#4CFFF3C8");
                    }
                    // Default: Modern macOS Sequoia Sky-Azure Folder
                    return MakePalette("#298BE8", "#1B6CC4", "#7CD1FF", "#49ACFB", "#2484EA", "#46FFFFFF", "#400A3A73", "#4CE0F4FF");
            }
        }

        private static FolderPalette MakePalette(
            string backTop, string backBottom,
            string frontTop, string frontMid, string frontBottom,
            string rimStroke, string embossDark, string embossLight) {
            return new FolderPalette {
                BackTop = ParseColor(backTop),
                BackBottom = ParseColor(backBottom),
                FrontTop = ParseColor(frontTop),
                FrontMid = ParseColor(frontMid),
                FrontBottom = ParseColor(frontBottom),
                RimStroke = ParseColor(rimStroke),
                EmbossDark = ParseColor(embossDark),
                EmbossLight = ParseColor(embossLight)
            };
        }

        private static Color ParseColor(string hex) {
            return (Color)ColorConverter.ConvertFromString(hex);
        }

        private static BitmapSource RenderFolderBitmap(FolderVisualStyle style, FileTagColor tagColor, FolderGlyphKind glyph, int pixelSize) {
            double s = pixelSize;
            FolderPalette pal = ResolvePalette(style, tagColor);

            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen()) {
                double left = s * 0.07;
                double width = s * 0.86;
                double right = left + width;

                double backTop = s * 0.14;
                double shoulderY = s * 0.235;
                double frontTop = s * 0.285;
                double bottom = s * 0.875;
                double frontHeight = bottom - frontTop;
                double r = s * 0.092;

                // 1. Soft Ambient Ground Shadow
                var shadowRect = new Rect(left + s * 0.025, bottom - s * 0.04, width - s * 0.05, s * 0.072);
                var shadowBrush = new RadialGradientBrush(
                    Color.FromArgb(62, 0, 0, 0),
                    Color.FromArgb(0, 0, 0, 0));
                shadowBrush.Freeze();
                dc.DrawEllipse(
                    shadowBrush,
                    null,
                    new Point(shadowRect.Left + shadowRect.Width * 0.5, shadowRect.Top + shadowRect.Height * 0.52),
                    shadowRect.Width * 0.52,
                    shadowRect.Height * 0.55);

                // 2. Back Folder Shell with Smooth Ergonomic Tab
                StreamGeometry backGeom = BuildBackFolderGeometry(left, right, backTop, shoulderY, bottom, r);
                var backBrush = new LinearGradientBrush(pal.BackTop, pal.BackBottom, new Point(0.5, 0), new Point(0.5, 1));
                backBrush.Freeze();
                dc.DrawGeometry(backBrush, null, backGeom);

                // 3. Subtle Crisp Paper Sheet Peeking Behind Front Lip
                double paperLeft = left + s * 0.055;
                double paperWidth = width - s * 0.11;
                double paperTop = frontTop - s * 0.032;
                double paperHeight = s * 0.12;
                StreamGeometry paperGeom = SquircleGeometry.Create(paperWidth, paperHeight, s * 0.036, inset: 0);
                var paperBrush = new LinearGradientBrush(
                    Color.FromArgb(230, 255, 255, 255),
                    Color.FromArgb(145, 236, 244, 255),
                    new Point(0.5, 0),
                    new Point(0.5, 1));
                paperBrush.Freeze();
                dc.PushTransform(new TranslateTransform(paperLeft, paperTop));
                dc.DrawGeometry(paperBrush, null, paperGeom);
                dc.Pop();

                // 4. Front Folder Cover (Continuous-Curvature Squircle)
                StreamGeometry frontGeom = SquircleGeometry.Create(width, frontHeight, r, inset: 0);
                var frontBrush = new LinearGradientBrush {
                    StartPoint = new Point(0.5, 0),
                    EndPoint = new Point(0.5, 1)
                };
                frontBrush.GradientStops.Add(new GradientStop(pal.FrontTop, 0.0));
                frontBrush.GradientStops.Add(new GradientStop(pal.FrontMid, 0.48));
                frontBrush.GradientStops.Add(new GradientStop(pal.FrontBottom, 1.0));
                frontBrush.Freeze();

                // Subtle top specular inner bevel + bottom shadow band inside clipped front cover
                dc.PushTransform(new TranslateTransform(left, frontTop));
                dc.DrawGeometry(frontBrush, null, frontGeom);

                dc.PushClip(frontGeom);

                // Top luminous lip highlight
                var topShineBrush = new LinearGradientBrush(
                    Color.FromArgb(95, 255, 255, 255),
                    Color.FromArgb(0, 255, 255, 255),
                    new Point(0.5, 0),
                    new Point(0.5, 1));
                topShineBrush.Freeze();
                dc.DrawRectangle(topShineBrush, null, new Rect(0, 0, width, frontHeight * 0.16));

                // Bottom soft depth band (Apple Finder subtle crease near bottom edge)
                var bottomDepthBrush = new LinearGradientBrush(
                    Color.FromArgb(0, 0, 0, 0),
                    Color.FromArgb(36, 0, 0, 0),
                    new Point(0.5, 0),
                    new Point(0.5, 1));
                bottomDepthBrush.Freeze();
                dc.DrawRectangle(bottomDepthBrush, null, new Rect(0, frontHeight * 0.84, width, frontHeight * 0.16));

                // 5. Optional Embossed Smart Glyph
                if (glyph != FolderGlyphKind.None) {
                    DrawEmbossedGlyph(dc, glyph, width, frontHeight, pal);
                }

                dc.Pop(); // clip

                // Crisp subtle hairline border on front squircle
                var rimPen = new Pen(new SolidColorBrush(pal.RimStroke), Math.Max(1.0, s * 0.0065));
                rimPen.Freeze();
                StreamGeometry insetFront = SquircleGeometry.Create(width, frontHeight, r, inset: Math.Max(0.5, s * 0.0035));
                dc.DrawGeometry(null, rimPen, insetFront);

                dc.Pop(); // translate
            }

            var bitmap = new RenderTargetBitmap(pixelSize, pixelSize, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }

        private static StreamGeometry BuildBackFolderGeometry(double left, double right, double top, double shoulderY, double bottom, double r) {
            double width = right - left;
            double tabEndX = left + width * 0.37;
            double slopeEndX = left + width * 0.49;
            double tabR = r * 0.82;
            double cornerR = r * 0.88;

            var geom = new StreamGeometry();
            using (StreamGeometryContext ctx = geom.Open()) {
                ctx.BeginFigure(new Point(left + tabR, top), isFilled: true, isClosed: true);

                // Top of tab -> smooth S-curve down to shoulder
                ctx.LineTo(new Point(tabEndX - tabR * 0.5, top), true, false);
                ctx.BezierTo(
                    new Point(tabEndX + width * 0.045, top),
                    new Point(slopeEndX - width * 0.045, shoulderY),
                    new Point(slopeEndX, shoulderY),
                    true, false);

                // Shoulder -> top-right rounded corner
                ctx.LineTo(new Point(right - cornerR, shoulderY), true, false);
                ctx.QuadraticBezierTo(new Point(right, shoulderY), new Point(right, shoulderY + cornerR), true, false);

                // Right side -> bottom-right corner
                ctx.LineTo(new Point(right, bottom - r), true, false);
                ctx.QuadraticBezierTo(new Point(right, bottom), new Point(right - r, bottom), true, false);

                // Bottom -> bottom-left corner
                ctx.LineTo(new Point(left + r, bottom), true, false);
                ctx.QuadraticBezierTo(new Point(left, bottom), new Point(left, bottom - r), true, false);

                // Left side -> top-left tab corner
                ctx.LineTo(new Point(left, top + tabR), true, false);
                ctx.QuadraticBezierTo(new Point(left, top), new Point(left + tabR, top), true, false);
            }
            geom.Freeze();
            return geom;
        }

        private static void DrawEmbossedGlyph(DrawingContext dc, FolderGlyphKind glyph, double width, double height, FolderPalette pal) {
            string pathData = GetGlyphPathData(glyph);
            if (string.IsNullOrEmpty(pathData)) return;

            Geometry raw = Geometry.Parse(pathData);
            double glyphBox = Math.Min(width, height) * 0.44;
            double scale = glyphBox / 24.0;
            double offsetX = (width - glyphBox) * 0.5;
            double offsetY = (height - glyphBox) * 0.52;
            double strokeWidth = 2.05;

            var lightPen = new Pen(new SolidColorBrush(pal.EmbossLight), strokeWidth) {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            lightPen.Freeze();

            var darkPen = new Pen(new SolidColorBrush(pal.EmbossDark), strokeWidth) {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            darkPen.Freeze();

            // Highlight pass shifted slightly downward for authentic recessed macOS emboss
            dc.PushTransform(new TranslateTransform(offsetX, offsetY + Math.Max(1.0, height * 0.012)));
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.DrawGeometry(null, lightPen, raw);
            dc.Pop();
            dc.Pop();

            // Main recessed pass
            dc.PushTransform(new TranslateTransform(offsetX, offsetY));
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.DrawGeometry(null, darkPen, raw);
            dc.Pop();
            dc.Pop();
        }

        private static string GetGlyphPathData(FolderGlyphKind glyph) {
            switch (glyph) {
                case FolderGlyphKind.Home:
                    return "M 3,11.5 L 12,4 L 21,11.5 M 5.5,10 V 19.5 H 18.5 V 10 M 10,19.5 V 14.5 H 14 V 19.5";
                case FolderGlyphKind.Desktop:
                    return "M 3.5,5.5 H 20.5 V 16 H 3.5 Z M 9,19.5 H 15 M 12,16 V 19.5";
                case FolderGlyphKind.Downloads:
                    return "M 12,4 V 15.5 M 7.5,11.5 L 12,16 L 16.5,11.5 M 4.5,18.5 H 19.5";
                case FolderGlyphKind.Documents:
                    return "M 6,3.5 H 14.5 L 18.5,7.5 V 20.5 H 6 Z M 14,3.5 V 8 H 18.5 M 9,12 H 15.5 M 9,15.8 H 14";
                case FolderGlyphKind.Pictures:
                    return "M 3.5,6 H 20.5 V 18.5 H 3.5 Z M 8.5,10.2 A 1.3,1.3 0 1 1 8.49,10.2 Z M 4.5,17 L 9.5,12.5 L 13,15.5 L 16,13 L 19.5,17";
                case FolderGlyphKind.Music:
                    return "M 9.5,17.5 V 6.5 L 18.5,4.5 V 15.5 M 7.5,17.5 A 2,1.6 0 1 1 7.49,17.5 Z M 16.5,15.5 A 2,1.6 0 1 1 16.49,15.5 Z";
                case FolderGlyphKind.Videos:
                    return "M 3.5,6.5 H 20.5 V 17.5 H 3.5 Z M 10,9.5 L 15.5,12 L 10,14.5 Z";
                case FolderGlyphKind.Code:
                    return "M 8.5,7.5 L 3.8,12 L 8.5,16.5 M 15.5,7.5 L 20.2,12 L 15.5,16.5 M 13.5,5.5 L 10.5,18.5";
                case FolderGlyphKind.Archive:
                    return "M 4,7.5 H 20 V 19 H 4 Z M 3,5 H 21 V 8 H 3 Z M 9.5,12 H 14.5";
                case FolderGlyphKind.Cloud:
                    return "M 6.5,17.5 H 17.5 C 19.7,17.5 21,16 21,14 C 21,12.2 19.7,10.8 18,10.6 C 17.4,7.7 14.9,5.8 12,5.8 C 9.3,5.8 7.1,7.6 6.4,10.1 C 4.4,10.4 3,12 3,14 C 3,16 4.5,17.5 6.5,17.5 Z";
                case FolderGlyphKind.Settings:
                    return "M 12,8.8 A 3.2,3.2 0 1 1 11.99,8.8 Z M 12,4 V 6 M 12,18 V 20 M 4,12 H 6 M 18,12 H 20 M 6.4,6.4 L 7.8,7.8 M 16.2,16.2 L 17.6,17.6 M 17.6,6.4 L 16.2,7.8 M 7.8,16.2 L 6.4,17.6";
                default:
                    return string.Empty;
            }
        }
    }
}
