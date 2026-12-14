using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace WinFinder.Utilities {
    public enum FileTagColor {
        None = 0,
        Red = 1,
        Orange = 2,
        Yellow = 3,
        Green = 4,
        Blue = 5,
        Purple = 6,
        Gray = 7
    }

    public static class FileTagPalette {
        public static readonly FileTagColor[] AllColors = {
            FileTagColor.Red,
            FileTagColor.Orange,
            FileTagColor.Yellow,
            FileTagColor.Green,
            FileTagColor.Blue,
            FileTagColor.Purple,
            FileTagColor.Gray
        };

        public static string GetHex(FileTagColor color) {
            switch (color) {
                case FileTagColor.Red: return "#EF4444";
                case FileTagColor.Orange: return "#F97316";
                case FileTagColor.Yellow: return "#EAB308";
                case FileTagColor.Green: return "#22C55E";
                case FileTagColor.Blue: return "#3B82F6";
                case FileTagColor.Purple: return "#A855F7";
                case FileTagColor.Gray: return "#71717A";
                default: return "#00000000";
            }
        }

        public static string GetDisplayName(FileTagColor color) {
            switch (color) {
                case FileTagColor.Red: return LocalizationStrings.TagRed;
                case FileTagColor.Orange: return LocalizationStrings.TagOrange;
                case FileTagColor.Yellow: return LocalizationStrings.TagYellow;
                case FileTagColor.Green: return LocalizationStrings.TagGreen;
                case FileTagColor.Blue: return LocalizationStrings.TagBlue;
                case FileTagColor.Purple: return LocalizationStrings.TagPurple;
                case FileTagColor.Gray: return LocalizationStrings.TagGray;
                default: return LocalizationStrings.TagNone;
            }
        }
    }

    /// <summary>
    /// Persistent per-user color tag store for files and folders (inspired by Finder &amp; OneCommander).
    /// </summary>
    public sealed class FileMetadataStore {
        private static readonly object DefaultSync = new object();
        private static FileMetadataStore defaultInstance;

        public static FileMetadataStore Default {
            get {
                if (defaultInstance == null) {
                    lock (DefaultSync) {
                        if (defaultInstance == null) {
                            defaultInstance = new FileMetadataStore(DefaultFilePath);
                        }
                    }
                }
                return defaultInstance;
            }
        }

        public static string DefaultFilePath {
            get {
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(localAppData, "WinFinder", "tags.json");
            }
        }

        public event EventHandler TagsChanged;

        private readonly object sync = new object();
        private readonly string filePath;
        private Dictionary<string, FileTagColor> pathTags = new Dictionary<string, FileTagColor>(StringComparer.OrdinalIgnoreCase);

        public FileMetadataStore(string storagePath) {
            filePath = string.IsNullOrWhiteSpace(storagePath) ? DefaultFilePath : storagePath;
            Load();
        }

        public FileTagColor GetTag(string path) {
            string key = NormalizeKey(path);
            if (string.IsNullOrEmpty(key)) {
                return FileTagColor.None;
            }

            lock (sync) {
                return pathTags.TryGetValue(key, out FileTagColor tag) ? tag : FileTagColor.None;
            }
        }

        public void SetTag(string path, FileTagColor tag) {
            SetTags(new[] { path }, tag);
        }

        public void SetTags(IEnumerable<string> paths, FileTagColor tag) {
            if (paths == null) return;

            bool changed = false;
            lock (sync) {
                foreach (string rawPath in paths) {
                    string key = NormalizeKey(rawPath);
                    if (string.IsNullOrEmpty(key)) continue;

                    if (tag == FileTagColor.None) {
                        if (pathTags.Remove(key)) {
                            changed = true;
                        }
                    } else {
                        if (!pathTags.TryGetValue(key, out FileTagColor existing) || existing != tag) {
                            pathTags[key] = tag;
                            changed = true;
                        }
                    }
                }

                if (changed) {
                    SaveUnsafe();
                }
            }

            if (changed) {
                TagsChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public void NotifyPathRenamed(string oldPath, string newPath) {
            string oldKey = NormalizeKey(oldPath);
            string newKey = NormalizeKey(newPath);
            if (string.IsNullOrEmpty(oldKey) || string.IsNullOrEmpty(newKey)
                || string.Equals(oldKey, newKey, StringComparison.OrdinalIgnoreCase)) {
                return;
            }

            bool changed = false;
            lock (sync) {
                if (pathTags.TryGetValue(oldKey, out FileTagColor tag)) {
                    pathTags.Remove(oldKey);
                    pathTags[newKey] = tag;
                    changed = true;
                }

                // Also migrate tags of nested children when a directory is renamed/moved.
                string oldPrefix = oldKey + Path.DirectorySeparatorChar;
                var nestedKeys = pathTags.Keys
                    .Where(k => k.StartsWith(oldPrefix, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                foreach (string childKey in nestedKeys) {
                    FileTagColor childTag = pathTags[childKey];
                    pathTags.Remove(childKey);
                    string migrated = newKey + childKey.Substring(oldKey.Length);
                    pathTags[migrated] = childTag;
                    changed = true;
                }

                if (changed) {
                    SaveUnsafe();
                }
            }

            if (changed) {
                TagsChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public IReadOnlyList<string> GetPathsByTag(FileTagColor tag, bool existingOnly = true) {
            if (tag == FileTagColor.None) {
                return Array.Empty<string>();
            }

            List<string> matched;
            lock (sync) {
                matched = pathTags
                    .Where(kv => kv.Value == tag)
                    .Select(kv => kv.Key)
                    .ToList();
            }

            if (!existingOnly) {
                return matched;
            }

            return matched.Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
        }

        public int GetTagCount(FileTagColor tag) {
            if (tag == FileTagColor.None) return 0;
            lock (sync) {
                return pathTags.Count(kv => kv.Value == tag);
            }
        }

        private void Load() {
            try {
                if (!File.Exists(filePath)) return;
                string json = File.ReadAllText(filePath);
                var loaded = JsonConvert.DeserializeObject<Dictionary<string, FileTagColor>>(json);
                if (loaded != null) {
                    var normalized = new Dictionary<string, FileTagColor>(StringComparer.OrdinalIgnoreCase);
                    foreach (var kv in loaded) {
                        string key = NormalizeKey(kv.Key);
                        if (!string.IsNullOrEmpty(key) && kv.Value != FileTagColor.None) {
                            normalized[key] = kv.Value;
                        }
                    }
                    pathTags = normalized;
                }
            } catch (Exception ex) {
                Trace.WriteLine($"FileMetadataStore.Load failed: {ex.Message}");
            }
        }

        private void SaveUnsafe() {
            try {
                string dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir)) {
                    Directory.CreateDirectory(dir);
                }
                string json = JsonConvert.SerializeObject(pathTags, Formatting.Indented);
                File.WriteAllText(filePath, json);
            } catch (Exception ex) {
                Trace.WriteLine($"FileMetadataStore.Save failed: {ex.Message}");
            }
        }

        private static string NormalizeKey(string path) {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            try {
                string full = Path.GetFullPath(path.Trim());
                return full.Length > 3
                    ? full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    : full;
            } catch {
                return path.Trim();
            }
        }
    }
}
