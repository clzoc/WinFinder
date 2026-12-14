using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinFinder.Utilities {
    public enum ImageTargetFormat {
        Png = 0,
        Jpeg = 1,
        Bmp = 2,
        Tiff = 3,
        Gif = 4
    }

    public enum ImageResizeMode {
        KeepOriginal = 0,
        MaxDimension = 1,
        ScalePercent = 2
    }

    public sealed class ImageConvertOptions {
        public ImageTargetFormat TargetFormat { get; set; } = ImageTargetFormat.Png;
        public int JpegQuality { get; set; } = 90;
        public ImageResizeMode ResizeMode { get; set; } = ImageResizeMode.KeepOriginal;
        public int MaxDimensionPixels { get; set; } = 1920;
        public int ScalePercent { get; set; } = 50;
        public bool OutputToSubfolder { get; set; } = false;
    }

    public sealed class ImageConvertResult {
        public List<string> CreatedPaths { get; } = new List<string>();
        public List<string> Errors { get; } = new List<string>();
        public bool Success => CreatedPaths.Count > 0 && Errors.Count == 0;
    }

    /// <summary>
    /// Built-in WPF batch image format converter and aspect-preserving resizer
    /// (OneCommander Pro style, zero external dependencies).
    /// </summary>
    public static class ImageBatchConverter {
        private static readonly HashSet<string> SupportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".png", ".jpg", ".jpeg", ".bmp", ".tif", ".tiff", ".gif", ".wdp", ".ico"
        };

        public static bool IsSupportedImage(string path) {
            if (string.IsNullOrWhiteSpace(path)) return false;
            string ext = Path.GetExtension(path);
            return !string.IsNullOrEmpty(ext) && SupportedExtensions.Contains(ext);
        }

        public static ImageConvertResult ConvertBatch(
            IEnumerable<string> sourcePaths,
            ImageConvertOptions options,
            CancellationToken cancellationToken = default(CancellationToken)) {
            options = options ?? new ImageConvertOptions();
            var result = new ImageConvertResult();
            string ext = GetExtension(options.TargetFormat);

            foreach (string src in (sourcePaths ?? Enumerable.Empty<string>())) {
                cancellationToken.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(src) || !File.Exists(src) || !IsSupportedImage(src)) {
                    continue;
                }

                try {
                    BitmapSource sourceFrame = LoadSourceBitmap(src);
                    if (sourceFrame == null) {
                        result.Errors.Add($"{Path.GetFileName(src)}: Unable to decode image.");
                        continue;
                    }

                    BitmapSource outputFrame = ApplyResize(sourceFrame, options);
                    string outPath = ResolveOutputPath(src, ext, options);

                    string outDir = Path.GetDirectoryName(outPath);
                    if (!string.IsNullOrWhiteSpace(outDir) && !Directory.Exists(outDir)) {
                        Directory.CreateDirectory(outDir);
                    }

                    BitmapEncoder encoder = CreateEncoder(options.TargetFormat, options.JpegQuality);
                    encoder.Frames.Add(BitmapFrame.Create(outputFrame));
                    using (var fs = new FileStream(outPath, FileMode.Create, FileAccess.Write, FileShare.None)) {
                        encoder.Save(fs);
                    }

                    result.CreatedPaths.Add(outPath);
                } catch (OperationCanceledException) {
                    throw;
                } catch (Exception ex) {
                    result.Errors.Add($"{Path.GetFileName(src)}: {ex.Message}");
                }
            }

            return result;
        }

        private static BitmapSource LoadSourceBitmap(string path) {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
                var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                if (decoder.Frames.Count == 0) return null;
                BitmapSource frame = decoder.Frames[0];
                if (frame.CanFreeze) frame.Freeze();
                return frame;
            }
        }

        private static BitmapSource ApplyResize(BitmapSource source, ImageConvertOptions options) {
            double scale = 1.0;
            if (options.ResizeMode == ImageResizeMode.ScalePercent) {
                int pct = Math.Max(5, Math.Min(400, options.ScalePercent));
                scale = pct / 100.0;
            } else if (options.ResizeMode == ImageResizeMode.MaxDimension) {
                int maxSide = Math.Max(16, options.MaxDimensionPixels);
                int currentMax = Math.Max(source.PixelWidth, source.PixelHeight);
                if (currentMax > maxSide) {
                    scale = (double)maxSide / currentMax;
                }
            }

            if (Math.Abs(scale - 1.0) < 0.001) {
                return source;
            }

            var scaled = new TransformedBitmap(source, new ScaleTransform(scale, scale));
            if (scaled.CanFreeze) scaled.Freeze();
            return scaled;
        }

        private static BitmapEncoder CreateEncoder(ImageTargetFormat format, int jpegQuality) {
            switch (format) {
                case ImageTargetFormat.Jpeg:
                    return new JpegBitmapEncoder { QualityLevel = Math.Max(10, Math.Min(100, jpegQuality)) };
                case ImageTargetFormat.Bmp:
                    return new BmpBitmapEncoder();
                case ImageTargetFormat.Tiff:
                    return new TiffBitmapEncoder();
                case ImageTargetFormat.Gif:
                    return new GifBitmapEncoder();
                default:
                    return new PngBitmapEncoder();
            }
        }

        private static string GetExtension(ImageTargetFormat format) {
            switch (format) {
                case ImageTargetFormat.Jpeg: return ".jpg";
                case ImageTargetFormat.Bmp: return ".bmp";
                case ImageTargetFormat.Tiff: return ".tiff";
                case ImageTargetFormat.Gif: return ".gif";
                default: return ".png";
            }
        }

        private static string ResolveOutputPath(string srcPath, string targetExt, ImageConvertOptions options) {
            string parent = Path.GetDirectoryName(srcPath) ?? string.Empty;
            string stem = Path.GetFileNameWithoutExtension(srcPath);
            string destDir = options.OutputToSubfolder ? Path.Combine(parent, "converted") : parent;

            string suffix = options.OutputToSubfolder
                ? string.Empty
                : (options.ResizeMode == ImageResizeMode.KeepOriginal ? "_converted" : "_resized");

            string candidate = Path.Combine(destDir, stem + suffix + targetExt);
            if (string.Equals(candidate, srcPath, StringComparison.OrdinalIgnoreCase) || File.Exists(candidate)) {
                int idx = 2;
                while (true) {
                    string numbered = Path.Combine(destDir, $"{stem}{suffix} ({idx}){targetExt}");
                    if (!File.Exists(numbered)) return numbered;
                    idx++;
                }
            }
            return candidate;
        }
    }
}
