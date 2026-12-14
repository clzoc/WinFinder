using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace WinFinder.Utilities {
    public sealed class DiskSpaceNode {
        public string Name { get; set; } = string.Empty;
        public string FullPath { get; set; } = string.Empty;
        public bool IsDirectory { get; set; }
        public long SizeBytes { get; set; }
        public int FileCount { get; set; }
        public int DirectoryCount { get; set; }
        public DiskSpaceNode Parent { get; set; }
        public List<DiskSpaceNode> Children { get; } = new List<DiskSpaceNode>();
    }

    public sealed class TreemapTile {
        public DiskSpaceNode Node { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public double ShareRatio { get; set; }
        public string ColorHex { get; set; } = "#3B82F6";
    }

    /// <summary>
    /// Fast recursive folder size tree builder and Squarified Treemap layout engine
    /// for interactive disk space visualization.
    /// </summary>
    public static class DiskSpaceAnalyzer {
        private static readonly string[] TilePalette = {
            "#3B82F6", "#6366F1", "#14B8A6", "#8B5CF6", "#F59E0B",
            "#10B981", "#EC4899", "#0EA5E9", "#F97316", "#84CC16"
        };

        public static DiskSpaceNode Analyze(
            string rootPath,
            CancellationToken cancellationToken = default(CancellationToken),
            IProgress<string> progress = null,
            int maxDirectories = 25000) {
            if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath)) {
                return null;
            }

            string normalized = Path.GetFullPath(rootPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (normalized.Length == 2 && normalized[1] == ':') normalized += @"\";

            string rootName = Path.GetFileName(normalized.TrimEnd(Path.DirectorySeparatorChar));
            if (string.IsNullOrWhiteSpace(rootName)) rootName = normalized;

            var root = new DiskSpaceNode {
                Name = rootName,
                FullPath = normalized,
                IsDirectory = true
            };

            int visitedDirs = 0;
            int scannedFiles = 0;

            var postOrder = new List<DiskSpaceNode>();
            var stack = new Stack<DiskSpaceNode>();
            stack.Push(root);

            while (stack.Count > 0 && visitedDirs < maxDirectories) {
                cancellationToken.ThrowIfCancellationRequested();
                DiskSpaceNode current = stack.Pop();
                visitedDirs++;
                postOrder.Add(current);

                try {
                    foreach (string file in Directory.EnumerateFiles(current.FullPath)) {
                        cancellationToken.ThrowIfCancellationRequested();
                        try {
                            var fi = new FileInfo(file);
                            var fileNode = new DiskSpaceNode {
                                Name = fi.Name,
                                FullPath = file,
                                IsDirectory = false,
                                SizeBytes = fi.Length,
                                FileCount = 1,
                                Parent = current
                            };
                            current.Children.Add(fileNode);
                            current.SizeBytes += fi.Length;
                            current.FileCount++;
                            scannedFiles++;
                            if ((scannedFiles & 511) == 0) {
                                progress?.Report($"Scanned {scannedFiles:N0} files in {visitedDirs:N0} folders...");
                            }
                        } catch {
                        }
                    }

                    foreach (string sub in Directory.EnumerateDirectories(current.FullPath)) {
                        cancellationToken.ThrowIfCancellationRequested();
                        try {
                            FileAttributes attrs = File.GetAttributes(sub);
                            if ((attrs & FileAttributes.ReparsePoint) != 0) continue;
                            string subName = Path.GetFileName(sub);
                            var dirNode = new DiskSpaceNode {
                                Name = string.IsNullOrWhiteSpace(subName) ? sub : subName,
                                FullPath = sub,
                                IsDirectory = true,
                                Parent = current
                            };
                            current.Children.Add(dirNode);
                            stack.Push(dirNode);
                        } catch {
                        }
                    }
                } catch {
                }
            }

            // Aggregate sizes bottom-up and sort children largest-first
            for (int i = postOrder.Count - 1; i >= 0; i--) {
                DiskSpaceNode node = postOrder[i];
                if (node.Parent != null) {
                    node.Parent.SizeBytes += node.SizeBytes;
                    node.Parent.FileCount += node.FileCount;
                    node.Parent.DirectoryCount += node.DirectoryCount + 1;
                }
                node.Children.Sort((a, b) => b.SizeBytes.CompareTo(a.SizeBytes));
            }

            return root;
        }

        public static List<TreemapTile> ComputeTreemapLayout(
            DiskSpaceNode containerNode,
            double canvasWidth,
            double canvasHeight,
            double gap = 4.0,
            int maxTiles = 26) {
            var tiles = new List<TreemapTile>();
            if (containerNode == null || canvasWidth <= 4 || canvasHeight <= 4) {
                return tiles;
            }

            var positive = containerNode.Children.Where(c => c.SizeBytes > 0).OrderByDescending(c => c.SizeBytes).ToList();
            if (positive.Count == 0) {
                return tiles;
            }

            long totalBytes = positive.Sum(c => c.SizeBytes);
            if (totalBytes <= 0) return tiles;

            var layoutNodes = new List<DiskSpaceNode>();
            long otherBytes = 0;
            int otherCount = 0;
            int otherFiles = 0;
            for (int i = 0; i < positive.Count; i++) {
                double share = (double)positive[i].SizeBytes / totalBytes;
                if (i < maxTiles - 1 && (i < 6 || share >= 0.008)) {
                    layoutNodes.Add(positive[i]);
                } else {
                    otherBytes += positive[i].SizeBytes;
                    otherCount++;
                    otherFiles += Math.Max(1, positive[i].FileCount);
                }
            }
            if (otherCount > 0 && otherBytes > 0) {
                layoutNodes.Add(new DiskSpaceNode {
                    Name = $"+ {otherCount} others",
                    FullPath = string.Empty,
                    IsDirectory = false,
                    SizeBytes = otherBytes,
                    FileCount = otherFiles
                });
            }

            Squarify(layoutNodes, 0, 0, canvasWidth, canvasHeight, totalBytes, tiles);

            for (int i = 0; i < tiles.Count; i++) {
                TreemapTile t = tiles[i];
                double gx = Math.Min(gap, t.Width * 0.30);
                double gy = Math.Min(gap, t.Height * 0.30);
                double nx = t.X + gx * 0.5;
                double ny = t.Y + gy * 0.5;
                double nw = Math.Max(1.0, t.Width - gx);
                double nh = Math.Max(1.0, t.Height - gy);
                if (nx + nw > canvasWidth) nw = Math.Max(1.0, canvasWidth - nx);
                if (ny + nh > canvasHeight) nh = Math.Max(1.0, canvasHeight - ny);

                t.X = nx;
                t.Y = ny;
                t.Width = nw;
                t.Height = nh;
                t.ColorHex = t.Node.IsDirectory
                    ? TilePalette[i % TilePalette.Length]
                    : "#64748B";
            }

            return tiles;
        }

        private static void Squarify(
            List<DiskSpaceNode> items,
            double x,
            double y,
            double w,
            double h,
            long totalAreaBytes,
            List<TreemapTile> output) {
            int idx = 0;
            double rx = x, ry = y, rw = w, rh = h;
            double remainingBytes = totalAreaBytes;

            while (idx < items.Count && rw > 1 && rh > 1 && remainingBytes > 0) {
                bool verticalStrip = rw >= rh;
                double shortSide = verticalStrip ? rh : rw;
                double totalArea = rw * rh;

                var row = new List<DiskSpaceNode>();
                double rowBytes = 0;
                double bestWorst = double.MaxValue;

                while (idx < items.Count) {
                    DiskSpaceNode candidate = items[idx];
                    double nextBytes = rowBytes + candidate.SizeBytes;
                    double worst = WorstAspectRatio(row, candidate, nextBytes, remainingBytes, totalArea, shortSide);
                    if (row.Count == 0 || worst <= bestWorst) {
                        row.Add(candidate);
                        rowBytes = nextBytes;
                        bestWorst = worst;
                        idx++;
                    } else {
                        break;
                    }
                }

                double stripFraction = rowBytes / remainingBytes;
                if (verticalStrip) {
                    double stripW = rw * stripFraction;
                    double cursorY = ry;
                    foreach (DiskSpaceNode node in row) {
                        double nodeH = rowBytes > 0 ? rh * (node.SizeBytes / rowBytes) : 0;
                        output.Add(new TreemapTile {
                            Node = node,
                            X = rx,
                            Y = cursorY,
                            Width = stripW,
                            Height = nodeH,
                            ShareRatio = (double)node.SizeBytes / totalAreaBytes
                        });
                        cursorY += nodeH;
                    }
                    rx += stripW;
                    rw -= stripW;
                } else {
                    double stripH = rh * stripFraction;
                    double cursorX = rx;
                    foreach (DiskSpaceNode node in row) {
                        double nodeW = rowBytes > 0 ? rw * (node.SizeBytes / rowBytes) : 0;
                        output.Add(new TreemapTile {
                            Node = node,
                            X = cursorX,
                            Y = ry,
                            Width = nodeW,
                            Height = stripH,
                            ShareRatio = (double)node.SizeBytes / totalAreaBytes
                        });
                        cursorX += nodeW;
                    }
                    ry += stripH;
                    rh -= stripH;
                }

                remainingBytes -= rowBytes;
            }
        }

        private static double WorstAspectRatio(
            List<DiskSpaceNode> currentRow,
            DiskSpaceNode candidate,
            double nextRowBytes,
            double remainingBytes,
            double totalArea,
            double shortSide) {
            if (nextRowBytes <= 0 || remainingBytes <= 0 || shortSide <= 0) return double.MaxValue;
            double rowArea = totalArea * (nextRowBytes / remainingBytes);
            double stripThickness = rowArea / shortSide;
            if (stripThickness <= 0) return double.MaxValue;

            double worst = 0;
            for (int i = 0; i <= currentRow.Count; i++) {
                DiskSpaceNode n = i < currentRow.Count ? currentRow[i] : candidate;
                double itemArea = totalArea * (n.SizeBytes / remainingBytes);
                double itemLen = itemArea / stripThickness;
                if (itemLen <= 0) continue;
                double ratio = Math.Max(stripThickness / itemLen, itemLen / stripThickness);
                if (ratio > worst) worst = ratio;
            }
            return worst;
        }
    }
}
