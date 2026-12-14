using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace WinFinder.Utilities {
    public enum DuplicateKeepStrategy {
        KeepNewest = 0,
        KeepOldest = 1,
        KeepShortestPath = 2
    }

    public sealed class DuplicateFileEntry {
        public string FullPath { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public long SizeBytes { get; set; }
        public DateTime ModifiedUtc { get; set; }
        public bool IsCheckedForRemoval { get; set; }
    }

    public sealed class DuplicateGroup {
        public string ContentHash { get; set; } = string.Empty;
        public long FileSizeBytes { get; set; }
        public List<DuplicateFileEntry> Files { get; } = new List<DuplicateFileEntry>();
        public long ReclaimableBytes => Files.Count > 1 ? FileSizeBytes * (Files.Count - 1) : 0;
    }

    /// <summary>
    /// High-performance 3-stage duplicate file finder inspired by Directory Opus Pro:
    /// Stage 1: Exact file size bucketing (zero file reads for unique sizes)
    /// Stage 2: Fast head+tail 8 KB sampling SHA-256
    /// Stage 3: Full streaming SHA-256 verification (zero false positives)
    /// </summary>
    public static class DuplicateFinderEngine {
        private const int SampleChunkBytes = 8 * 1024;

        public static List<DuplicateGroup> FindDuplicates(
            string rootDirectory,
            bool includeHidden = false,
            long minFileSizeBytes = 1,
            CancellationToken cancellationToken = default(CancellationToken),
            IProgress<string> statusProgress = null) {
            if (string.IsNullOrWhiteSpace(rootDirectory) || !Directory.Exists(rootDirectory)) {
                return new List<DuplicateGroup>();
            }

            // Stage 1: Size bucketing
            statusProgress?.Report("Scanning file sizes...");
            var bySize = new Dictionary<long, List<DuplicateFileEntry>>();
            var stack = new Stack<string>();
            stack.Push(rootDirectory);
            int scanned = 0;

            while (stack.Count > 0) {
                cancellationToken.ThrowIfCancellationRequested();
                string dir = stack.Pop();
                try {
                    foreach (string file in Directory.EnumerateFiles(dir)) {
                        cancellationToken.ThrowIfCancellationRequested();
                        try {
                            var fi = new FileInfo(file);
                            if (!includeHidden && (fi.Attributes & FileAttributes.Hidden) != 0) continue;
                            if (fi.Length < minFileSizeBytes) continue;

                            if (!bySize.TryGetValue(fi.Length, out List<DuplicateFileEntry> bucket)) {
                                bucket = new List<DuplicateFileEntry>();
                                bySize[fi.Length] = bucket;
                            }
                            bucket.Add(new DuplicateFileEntry {
                                FullPath = file,
                                FileName = fi.Name,
                                SizeBytes = fi.Length,
                                ModifiedUtc = fi.LastWriteTimeUtc
                            });
                            scanned++;
                            if ((scanned & 255) == 0) {
                                statusProgress?.Report($"Scanned {scanned:N0} files...");
                            }
                        } catch {
                        }
                    }

                    foreach (string sub in Directory.EnumerateDirectories(dir)) {
                        cancellationToken.ThrowIfCancellationRequested();
                        try {
                            FileAttributes attrs = File.GetAttributes(sub);
                            if ((attrs & FileAttributes.ReparsePoint) != 0) continue;
                            if (!includeHidden && (attrs & FileAttributes.Hidden) != 0) continue;
                            stack.Push(sub);
                        } catch {
                        }
                    }
                } catch {
                }
            }

            var sizeCandidates = bySize.Values.Where(list => list.Count > 1).ToList();
            if (sizeCandidates.Count == 0) {
                return new List<DuplicateGroup>();
            }

            // Stage 2: Head + Tail partial hash
            statusProgress?.Report($"Sampling {sizeCandidates.Count:N0} size groups...");
            var byPartialHash = new Dictionary<string, List<DuplicateFileEntry>>(StringComparer.Ordinal);
            foreach (List<DuplicateFileEntry> bucket in sizeCandidates) {
                foreach (DuplicateFileEntry entry in bucket) {
                    cancellationToken.ThrowIfCancellationRequested();
                    string partial = ComputePartialHash(entry.FullPath, entry.SizeBytes);
                    if (partial == null) continue;
                    string key = entry.SizeBytes + "|" + partial;
                    if (!byPartialHash.TryGetValue(key, out List<DuplicateFileEntry> pBucket)) {
                        pBucket = new List<DuplicateFileEntry>();
                        byPartialHash[key] = pBucket;
                    }
                    pBucket.Add(entry);
                }
            }

            var partialCandidates = byPartialHash.Values.Where(list => list.Count > 1).ToList();
            if (partialCandidates.Count == 0) {
                return new List<DuplicateGroup>();
            }

            // Stage 3: Full streaming SHA-256 verification
            statusProgress?.Report($"Verifying {partialCandidates.Count:N0} candidate groups...");
            var byFullHash = new Dictionary<string, DuplicateGroup>(StringComparer.Ordinal);
            foreach (List<DuplicateFileEntry> bucket in partialCandidates) {
                foreach (DuplicateFileEntry entry in bucket) {
                    cancellationToken.ThrowIfCancellationRequested();
                    string fullHash = ComputeFullSha256(entry.FullPath, cancellationToken);
                    if (fullHash == null) continue;

                    if (!byFullHash.TryGetValue(fullHash, out DuplicateGroup group)) {
                        group = new DuplicateGroup {
                            ContentHash = fullHash,
                            FileSizeBytes = entry.SizeBytes
                        };
                        byFullHash[fullHash] = group;
                    }
                    group.Files.Add(entry);
                }
            }

            var groups = byFullHash.Values
                .Where(g => g.Files.Count > 1)
                .OrderByDescending(g => g.ReclaimableBytes)
                .ThenByDescending(g => g.Files.Count)
                .ToList();

            ApplyKeepStrategy(groups, DuplicateKeepStrategy.KeepNewest);
            return groups;
        }

        public static void ApplyKeepStrategy(IReadOnlyList<DuplicateGroup> groups, DuplicateKeepStrategy strategy) {
            if (groups == null) return;
            foreach (DuplicateGroup group in groups) {
                if (group.Files.Count == 0) continue;

                DuplicateFileEntry keeper;
                switch (strategy) {
                    case DuplicateKeepStrategy.KeepOldest:
                        keeper = group.Files.OrderBy(f => f.ModifiedUtc).ThenBy(f => f.FullPath.Length).First();
                        break;
                    case DuplicateKeepStrategy.KeepShortestPath:
                        keeper = group.Files.OrderBy(f => f.FullPath.Length).ThenByDescending(f => f.ModifiedUtc).First();
                        break;
                    default:
                        keeper = group.Files.OrderByDescending(f => f.ModifiedUtc).ThenBy(f => f.FullPath.Length).First();
                        break;
                }

                foreach (DuplicateFileEntry file in group.Files) {
                    file.IsCheckedForRemoval = file != keeper;
                }
            }
        }

        private static string ComputePartialHash(string path, long fileSize) {
            try {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, SampleChunkBytes))
                using (var sha = SHA256.Create()) {
                    if (fileSize <= SampleChunkBytes * 2) {
                        byte[] all = new byte[fileSize];
                        int read = ReadExactOrAvailable(fs, all, all.Length);
                        byte[] hash = sha.ComputeHash(all, 0, read);
                        return BitConverter.ToString(hash).Replace("-", string.Empty);
                    }

                    byte[] head = new byte[SampleChunkBytes];
                    byte[] tail = new byte[SampleChunkBytes];
                    int headRead = ReadExactOrAvailable(fs, head, SampleChunkBytes);
                    fs.Seek(-SampleChunkBytes, SeekOrigin.End);
                    int tailRead = ReadExactOrAvailable(fs, tail, SampleChunkBytes);

                    sha.TransformBlock(head, 0, headRead, null, 0);
                    sha.TransformFinalBlock(tail, 0, tailRead);
                    return BitConverter.ToString(sha.Hash).Replace("-", string.Empty);
                }
            } catch {
                return null;
            }
        }

        private static string ComputeFullSha256(string path, CancellationToken ct) {
            try {
                byte[] buffer = new byte[64 * 1024];
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, buffer.Length, FileOptions.SequentialScan))
                using (var sha = SHA256.Create()) {
                    int read;
                    while ((read = fs.Read(buffer, 0, buffer.Length)) > 0) {
                        ct.ThrowIfCancellationRequested();
                        sha.TransformBlock(buffer, 0, read, null, 0);
                    }
                    sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                    return BitConverter.ToString(sha.Hash).Replace("-", string.Empty);
                }
            } catch (OperationCanceledException) {
                throw;
            } catch {
                return null;
            }
        }

        private static int ReadExactOrAvailable(Stream stream, byte[] buffer, int count) {
            int total = 0;
            while (total < count) {
                int r = stream.Read(buffer, total, count - total);
                if (r <= 0) break;
                total += r;
            }
            return total;
        }
    }
}
