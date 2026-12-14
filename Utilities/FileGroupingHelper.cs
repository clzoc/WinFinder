using System;
using System.Collections.Generic;
using System.Linq;

namespace WinFinder.Utilities {
    public enum FileGroupMode {
        None = 0,
        Kind = 1,
        ModifiedDate = 2,
        SizeBucket = 3,
        TagColor = 4
    }

    /// <summary>
    /// Computes localized group labels for ListView grouping (Directory Opus / OneCommander style)
    /// and normalized relative size bar widths for instant visual disk-usage scanning.
    /// </summary>
    public static class FileGroupingHelper {
        private static readonly HashSet<string> ImageExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "JPG", "JPEG", "PNG", "GIF", "BMP", "WEBP", "HEIC", "HEIF", "AVIF", "SVG", "ICO", "TIF", "TIFF", "PSD", "RAW", "CR2", "NEF", "DNG"
        };
        private static readonly HashSet<string> DocExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "PDF", "DOC", "DOCX", "XLS", "XLSX", "PPT", "PPTX", "TXT", "MD", "MARKDOWN", "RTF", "CSV", "TSV", "ODT", "ODS", "ODP", "EPUB", "TEX", "LOG"
        };
        private static readonly HashSet<string> CodeExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "CS", "XAML", "XML", "JSON", "YAML", "YML", "TOML", "INI", "CONFIG", "CPP", "CC", "C", "H", "HPP",
            "PY", "JS", "JSX", "TS", "TSX", "HTML", "HTM", "CSS", "SCSS", "SQL", "SH", "PS1", "BAT", "CMD",
            "JAVA", "GO", "RS", "RB", "PHP", "LUA", "KT", "SWIFT", "SLN", "CSPROJ", "IPYNB"
        };
        private static readonly HashSet<string> VideoExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "MP4", "MKV", "AVI", "MOV", "WMV", "WEBM", "M4V", "FLV", "MPEG", "MPG", "TS", "M2TS", "3GP"
        };
        private static readonly HashSet<string> AudioExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "MP3", "WAV", "FLAC", "AAC", "OGG", "M4A", "WMA", "OPUS", "APE", "AIFF", "MID", "MIDI"
        };
        private static readonly HashSet<string> ArchiveExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "ZIP", "7Z", "RAR", "TAR", "GZ", "BZ2", "XZ", "TGZ", "ZST", "ISO", "CAB"
        };

        public static string ComputeGroupKey(MyStruct item, FileGroupMode mode, DateTime? nowOverride = null) {
            if (item == null || mode == FileGroupMode.None) {
                return string.Empty;
            }

            switch (mode) {
                case FileGroupMode.Kind:
                    return ComputeKindGroup(item);
                case FileGroupMode.ModifiedDate:
                    return ComputeDateGroup(item.ModifiedTime, nowOverride ?? DateTime.Now);
                case FileGroupMode.SizeBucket:
                    return ComputeSizeGroup(item);
                case FileGroupMode.TagColor:
                    return item.TagColor == FileTagColor.None
                        ? LocalizationStrings.GroupTagUntagged
                        : FileTagPalette.GetDisplayName(item.TagColor);
                default:
                    return string.Empty;
            }
        }

        private static string ComputeKindGroup(MyStruct item) {
            if (item.IsDirectory) return LocalizationStrings.GroupKindFolders;
            string ext = (item.X2 ?? string.Empty).Trim().TrimStart('.');
            if (ImageExts.Contains(ext)) return LocalizationStrings.GroupKindImages;
            if (DocExts.Contains(ext)) return LocalizationStrings.GroupKindDocuments;
            if (CodeExts.Contains(ext)) return LocalizationStrings.GroupKindCode;
            if (VideoExts.Contains(ext)) return LocalizationStrings.GroupKindVideos;
            if (AudioExts.Contains(ext)) return LocalizationStrings.GroupKindAudio;
            if (ArchiveExts.Contains(ext)) return LocalizationStrings.GroupKindArchives;
            return LocalizationStrings.GroupKindOther;
        }

        private static string ComputeDateGroup(DateTime? modified, DateTime now) {
            if (!modified.HasValue) return LocalizationStrings.GroupDateEarlier;
            DateTime m = modified.Value;
            DateTime today = now.Date;
            if (m.Date >= today) return LocalizationStrings.GroupDateToday;
            if (m.Date == today.AddDays(-1)) return LocalizationStrings.GroupDateYesterday;
            if ((today - m.Date).TotalDays < 7) return LocalizationStrings.GroupDateThisWeek;
            if (m.Year == today.Year && m.Month == today.Month) return LocalizationStrings.GroupDateThisMonth;
            if (m.Year == today.Year) return LocalizationStrings.GroupDateThisYear;
            return LocalizationStrings.GroupDateEarlier;
        }

        private static string ComputeSizeGroup(MyStruct item) {
            if (item.IsDirectory && item.X4 < 0) return LocalizationStrings.GroupKindFolders;
            long bytes = item.X4;
            if (bytes <= 0) return LocalizationStrings.GroupSizeEmpty;
            if (bytes >= 100L * 1024 * 1024) return LocalizationStrings.GroupSizeHuge;
            if (bytes >= 10L * 1024 * 1024) return LocalizationStrings.GroupSizeLarge;
            if (bytes >= 1024L * 1024) return LocalizationStrings.GroupSizeMedium;
            return LocalizationStrings.GroupSizeSmall;
        }

        public static void ApplyGroupKeys(IEnumerable<MyStruct> items, FileGroupMode mode) {
            if (items == null) return;
            DateTime now = DateTime.Now;
            foreach (MyStruct item in items) {
                item.GroupKey = ComputeGroupKey(item, mode, now);
            }
        }

        public static void UpdateRelativeSizeBars(IEnumerable<MyStruct> items) {
            if (items == null) return;
            var list = items.ToList();
            long maxBytes = 0;
            foreach (MyStruct item in list) {
                if (item.X4 > maxBytes) {
                    maxBytes = item.X4;
                }
            }

            if (maxBytes <= 0) {
                foreach (MyStruct item in list) {
                    item.RelativeSizeRatio = 0;
                }
                return;
            }

            foreach (MyStruct item in list) {
                if (item.X4 <= 0) {
                    item.RelativeSizeRatio = 0;
                } else {
                    double ratio = (double)item.X4 / maxBytes;
                    item.RelativeSizeRatio = Math.Max(0, Math.Min(1.0, ratio));
                }
            }
        }

        public static MyStruct FindTypeAheadMatch(IEnumerable<MyStruct> items, string prefix) {
            if (items == null || string.IsNullOrWhiteSpace(prefix)) return null;
            MyStruct containsMatch = null;
            foreach (MyStruct item in items) {
                if (item == null || string.IsNullOrEmpty(item.X0)) continue;
                if (item.X0.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) {
                    return item;
                }
                if (containsMatch == null && item.X0.IndexOf(prefix, StringComparison.OrdinalIgnoreCase) >= 0) {
                    containsMatch = item;
                }
            }
            return containsMatch;
        }
    }
}
