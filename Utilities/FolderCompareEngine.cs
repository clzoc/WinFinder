using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using WinFinder.Backend;

namespace WinFinder.Utilities {
    public enum FolderDiffKind {
        Identical = 0,
        LeftOnly = 1,
        RightOnly = 2,
        LeftNewer = 3,
        RightNewer = 4,
        Different = 5
    }

    public enum FolderSyncDirection {
        LeftToRight = 0,
        RightToLeft = 1,
        BidirectionalKeepNewer = 2
    }

    public sealed class FolderCompareOptions {
        public bool Recursive { get; set; } = true;
        public bool UseContentHash { get; set; } = false;
        public bool IncludeHidden { get; set; } = false;
        public int MaxFilesPerSide { get; set; } = 15000;
    }

    public sealed class FolderCompareItem {
        public string RelativePath { get; set; } = string.Empty;
        public string LeftPath { get; set; }
        public string RightPath { get; set; }
        public long? LeftSize { get; set; }
        public long? RightSize { get; set; }
        public DateTime? LeftModifiedUtc { get; set; }
        public DateTime? RightModifiedUtc { get; set; }
        public FolderDiffKind DiffKind { get; set; }
        public bool IsChecked { get; set; }
    }

    public sealed class FolderSyncResult {
        public int UpdatedFiles { get; set; }
        public List<string> Errors { get; } = new List<string>();
        public bool Success => Errors.Count == 0;
    }

    /// <summary>
    /// High-speed directory comparison and synchronization engine inspired by
    /// Directory Opus Pro and OneCommander Pro.
    /// </summary>
    public static class FolderCompareEngine {
        private static readonly TimeSpan TimestampTolerance = TimeSpan.FromSeconds(2);

        public static List<FolderCompareItem> Compare(
            string leftRoot,
            string rightRoot,
            FolderCompareOptions options,
            CancellationToken cancellationToken = default(CancellationToken)) {
            options = options ?? new FolderCompareOptions();
            if (string.IsNullOrWhiteSpace(leftRoot) || !Directory.Exists(leftRoot)) {
                throw new DirectoryNotFoundException("Left directory does not exist.");
            }
            if (string.IsNullOrWhiteSpace(rightRoot) || !Directory.Exists(rightRoot)) {
                throw new DirectoryNotFoundException("Right directory does not exist.");
            }

            var leftMap = ScanFiles(leftRoot, options, cancellationToken);
            var rightMap = ScanFiles(rightRoot, options, cancellationToken);

            var allKeys = new HashSet<string>(leftMap.Keys, StringComparer.OrdinalIgnoreCase);
            foreach (string k in rightMap.Keys) {
                allKeys.Add(k);
            }

            var results = new List<FolderCompareItem>(allKeys.Count);
            foreach (string rel in allKeys.OrderBy(k => k, NaturalStringComparer.Instance)) {
                cancellationToken.ThrowIfCancellationRequested();

                bool hasLeft = leftMap.TryGetValue(rel, out FileSnapshot left);
                bool hasRight = rightMap.TryGetValue(rel, out FileSnapshot right);

                FolderDiffKind kind;
                if (hasLeft && !hasRight) {
                    kind = FolderDiffKind.LeftOnly;
                } else if (!hasLeft && hasRight) {
                    kind = FolderDiffKind.RightOnly;
                } else {
                    kind = ClassifyPair(left, right, options.UseContentHash);
                }

                results.Add(new FolderCompareItem {
                    RelativePath = rel,
                    LeftPath = hasLeft ? left.FullPath : null,
                    RightPath = hasRight ? right.FullPath : null,
                    LeftSize = hasLeft ? (long?)left.Size : null,
                    RightSize = hasRight ? (long?)right.Size : null,
                    LeftModifiedUtc = hasLeft ? (DateTime?)left.ModifiedUtc : null,
                    RightModifiedUtc = hasRight ? (DateTime?)right.ModifiedUtc : null,
                    DiffKind = kind,
                    IsChecked = kind != FolderDiffKind.Identical
                });
            }

            return results
                .OrderBy(r => r.DiffKind == FolderDiffKind.Identical ? 1 : 0)
                .ThenBy(r => r.RelativePath, NaturalStringComparer.Instance)
                .ToList();
        }

        public static FolderSyncResult ExecuteSync(
            IReadOnlyList<FolderCompareItem> items,
            string leftRoot,
            string rightRoot,
            FolderSyncDirection direction,
            CancellationToken cancellationToken = default(CancellationToken)) {
            var result = new FolderSyncResult();
            if (items == null || items.Count == 0) return result;

            foreach (FolderCompareItem item in items) {
                cancellationToken.ThrowIfCancellationRequested();
                if (!item.IsChecked || item.DiffKind == FolderDiffKind.Identical) continue;

                string src = null;
                string dst = null;

                if (direction == FolderSyncDirection.LeftToRight) {
                    if (!string.IsNullOrWhiteSpace(item.LeftPath) && File.Exists(item.LeftPath)) {
                        src = item.LeftPath;
                        dst = Path.Combine(rightRoot, item.RelativePath);
                    }
                } else if (direction == FolderSyncDirection.RightToLeft) {
                    if (!string.IsNullOrWhiteSpace(item.RightPath) && File.Exists(item.RightPath)) {
                        src = item.RightPath;
                        dst = Path.Combine(leftRoot, item.RelativePath);
                    }
                } else {
                    // Bidirectional: copy missing files either way and keep newer timestamp on conflicts.
                    if (item.DiffKind == FolderDiffKind.LeftOnly || item.DiffKind == FolderDiffKind.LeftNewer) {
                        src = item.LeftPath;
                        dst = Path.Combine(rightRoot, item.RelativePath);
                    } else if (item.DiffKind == FolderDiffKind.RightOnly || item.DiffKind == FolderDiffKind.RightNewer) {
                        src = item.RightPath;
                        dst = Path.Combine(leftRoot, item.RelativePath);
                    } else if (item.DiffKind == FolderDiffKind.Different) {
                        bool leftWins = (item.LeftModifiedUtc ?? DateTime.MinValue) >= (item.RightModifiedUtc ?? DateTime.MinValue);
                        src = leftWins ? item.LeftPath : item.RightPath;
                        dst = leftWins ? Path.Combine(rightRoot, item.RelativePath) : Path.Combine(leftRoot, item.RelativePath);
                    }
                }

                if (string.IsNullOrWhiteSpace(src) || string.IsNullOrWhiteSpace(dst) || !File.Exists(src)) {
                    continue;
                }

                try {
                    string parent = Path.GetDirectoryName(dst);
                    if (!string.IsNullOrWhiteSpace(parent) && !Directory.Exists(parent)) {
                        Directory.CreateDirectory(parent);
                    }
                    File.Copy(src, dst, overwrite: true);
                    result.UpdatedFiles++;
                } catch (Exception ex) {
                    result.Errors.Add($"{item.RelativePath}: {ex.Message}");
                }
            }

            return result;
        }

        private sealed class FileSnapshot {
            public string FullPath;
            public long Size;
            public DateTime ModifiedUtc;
        }

        private static Dictionary<string, FileSnapshot> ScanFiles(string root, FolderCompareOptions options, CancellationToken ct) {
            var map = new Dictionary<string, FileSnapshot>(StringComparer.OrdinalIgnoreCase);
            string normRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var stack = new Stack<string>();
            stack.Push(normRoot);

            while (stack.Count > 0 && map.Count < options.MaxFilesPerSide) {
                ct.ThrowIfCancellationRequested();
                string dir = stack.Pop();
                try {
                    foreach (string file in Directory.EnumerateFiles(dir)) {
                        ct.ThrowIfCancellationRequested();
                        if (map.Count >= options.MaxFilesPerSide) break;
                        try {
                            var fi = new FileInfo(file);
                            if (!options.IncludeHidden && (fi.Attributes & FileAttributes.Hidden) != 0) continue;
                            string rel = file.Substring(normRoot.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                            map[rel] = new FileSnapshot {
                                FullPath = file,
                                Size = fi.Length,
                                ModifiedUtc = fi.LastWriteTimeUtc
                            };
                        } catch {
                        }
                    }

                    if (options.Recursive) {
                        foreach (string sub in Directory.EnumerateDirectories(dir)) {
                            ct.ThrowIfCancellationRequested();
                            try {
                                FileAttributes attr = File.GetAttributes(sub);
                                if ((attr & FileAttributes.ReparsePoint) != 0) continue;
                                if (!options.IncludeHidden && (attr & FileAttributes.Hidden) != 0) continue;
                                stack.Push(sub);
                            } catch {
                            }
                        }
                    }
                } catch {
                }
            }

            return map;
        }

        private static FolderDiffKind ClassifyPair(FileSnapshot left, FileSnapshot right, bool useHash) {
            bool sameSize = left.Size == right.Size;
            TimeSpan delta = left.ModifiedUtc - right.ModifiedUtc;
            bool sameTime = Math.Abs(delta.TotalSeconds) <= TimestampTolerance.TotalSeconds;

            if (useHash) {
                if (!sameSize) {
                    if (delta > TimestampTolerance) return FolderDiffKind.LeftNewer;
                    if (delta < -TimestampTolerance) return FolderDiffKind.RightNewer;
                    return FolderDiffKind.Different;
                }
                string hL = FileOperationsService.ComputeFileHash(left.FullPath, "SHA256");
                string hR = FileOperationsService.ComputeFileHash(right.FullPath, "SHA256");
                if (string.Equals(hL, hR, StringComparison.OrdinalIgnoreCase)) {
                    return FolderDiffKind.Identical;
                }
                if (delta > TimestampTolerance) return FolderDiffKind.LeftNewer;
                if (delta < -TimestampTolerance) return FolderDiffKind.RightNewer;
                return FolderDiffKind.Different;
            }

            if (sameSize && sameTime) {
                return FolderDiffKind.Identical;
            }
            if (delta > TimestampTolerance) return FolderDiffKind.LeftNewer;
            if (delta < -TimestampTolerance) return FolderDiffKind.RightNewer;
            return FolderDiffKind.Different;
        }
    }
}
