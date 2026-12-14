using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using WinFinder;
using WinFinder.Utilities;

namespace WinFinder.Backend {
    public interface IExplorerProvider {
        bool CanHandle(ExplorerQuery query);
        IReadOnlyList<ExplorerItem> Query(ExplorerQuery query);
    }

    public sealed class FileSystemExplorerProvider : IExplorerProvider {
        public bool CanHandle(ExplorerQuery query) {
            return query != null && query.Kind == ExplorerQueryKind.Browse;
        }

        public IReadOnlyList<ExplorerItem> Query(ExplorerQuery query) {
            if (query == null || query.Kind != ExplorerQueryKind.Browse) {
                return Array.Empty<ExplorerItem>();
            }

            string path = query.Path;
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) {
                return Array.Empty<ExplorerItem>();
            }

            try {
                var entries = Directory.EnumerateFileSystemEntries(path)
                    .Select(fullPath => CreateExplorerItem(fullPath))
                    .Where(item => item != null && (query.IncludeHidden ? !item.IsSystem : item.IsVisible))
                    .OrderBy(item => item.IsDirectory ? 0 : 1)
                    .ThenBy(item => item.Name, NaturalStringComparer.Instance)
                    .Skip(Math.Max(0, query.Offset))
                    .Take(Math.Max(0, query.MaxResults))
                    .ToList();

                return entries;
            } catch (Exception ex) {
                Trace.WriteLine($"FileSystemExplorerProvider.Query failed: {ex.Message}");
                return Array.Empty<ExplorerItem>();
            }
        }

        public static IReadOnlyList<ExplorerItem> BrowseFlat(string rootPath, bool includeHidden, int maxResults, CancellationToken cancellationToken) {
            if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath) || maxResults <= 0) {
                return Array.Empty<ExplorerItem>();
            }

            var items = new List<ExplorerItem>();
            var queue = new Queue<string>();
            queue.Enqueue(rootPath);
            int visitedDirs = 0;
            const int maxDirs = 5000;

            while (queue.Count > 0 && items.Count < maxResults && visitedDirs < maxDirs) {
                cancellationToken.ThrowIfCancellationRequested();
                string dir = queue.Dequeue();
                visitedDirs++;

                IEnumerable<string> entries;
                try {
                    entries = Directory.EnumerateFileSystemEntries(dir);
                } catch {
                    continue;
                }

                foreach (string entryPath in entries) {
                    cancellationToken.ThrowIfCancellationRequested();

                    FileAttributes attrs;
                    try {
                        attrs = File.GetAttributes(entryPath);
                    } catch {
                        continue;
                    }

                    bool isSystem = (attrs & FileAttributes.System) != 0;
                    bool isHidden = (attrs & FileAttributes.Hidden) != 0;
                    if (isSystem || (!includeHidden && isHidden)) {
                        continue;
                    }

                    bool isDirectory = (attrs & FileAttributes.Directory) != 0;
                    bool isReparse = (attrs & FileAttributes.ReparsePoint) != 0;

                    if (isDirectory) {
                        if (!isReparse && visitedDirs + queue.Count < maxDirs) {
                            queue.Enqueue(entryPath);
                        }
                    } else {
                        ExplorerItem item = CreateExplorerItem(entryPath);
                        if (item != null) {
                            items.Add(item);
                            if (items.Count >= maxResults) {
                                break;
                            }
                        }
                    }
                }
            }

            items.Sort((a, b) => NaturalStringComparer.Instance.Compare(a.Name, b.Name));
            return items;
        }

        public static IReadOnlyList<ExplorerItem> LoadItemsByPaths(IEnumerable<string> paths, CancellationToken cancellationToken) {
            var results = new List<ExplorerItem>();
            if (paths == null) return results;

            foreach (string path in paths) {
                cancellationToken.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(path)) continue;
                if (!File.Exists(path) && !Directory.Exists(path)) continue;

                ExplorerItem item = CreateExplorerItem(path);
                if (item != null) {
                    results.Add(item);
                }
            }

            results.Sort((left, right) => {
                if (left.IsDirectory != right.IsDirectory) {
                    return left.IsDirectory ? -1 : 1;
                }
                return NaturalStringComparer.Instance.Compare(left.Name, right.Name);
            });
            return results;
        }

        internal static ExplorerItem CreateExplorerItem(string fullPath) {
            try {
                FileAttributes attributes = File.GetAttributes(fullPath);
                bool isDirectory = attributes.HasFlag(FileAttributes.Directory);
                long? size = null;
                DateTime? modified = null;

                if (!isDirectory) {
                    var info = new FileInfo(fullPath);
                    size = info.Exists ? (long?)info.Length : null;
                    if (info.Exists) {
                        modified = info.LastWriteTime;
                    }
                } else {
                    var info = new DirectoryInfo(fullPath);
                    if (info.Exists) {
                        modified = info.LastWriteTime;
                    }
                }

                return new ExplorerItem(fullPath, isDirectory, size, modified, attributes);
            } catch {
                return null;
            }
        }
    }

    public sealed class EverythingExplorerProvider : IExplorerProvider {
        public bool CanHandle(ExplorerQuery query) {
            return query != null && query.Kind == ExplorerQueryKind.Search && EverythingApi.IsAvailable;
        }

        public IReadOnlyList<ExplorerItem> Query(ExplorerQuery query) {
            if (query == null || query.Kind != ExplorerQueryKind.Search) {
                return Array.Empty<ExplorerItem>();
            }

            if (!EverythingApi.IsAvailable) {
                return Array.Empty<ExplorerItem>();
            }

            string searchExpression = query.Text ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(query.Path)) {
                string scope = query.Path.Trim();
                if (scope.Length == 2 && scope[1] == ':') {
                    scope += @"\";
                }
                string quotedScope = scope.Contains(" ") ? $"\"{scope}\"" : scope;
                searchExpression = $"{quotedScope} {searchExpression}".Trim();
            }

            var rawResults = EverythingApi.Query(searchExpression, query.Offset, query.MaxResults);

            var results = rawResults
                .Select(result => new ExplorerItem(
                    result.FullPath,
                    result.IsDirectory,
                    result.Size,
                    result.DateModified,
                    result.Attributes))
                .Where(item => query.IncludeHidden ? !item.IsSystem : item.IsVisible)
                .ToList();

            results.Sort((left, right) => {
                if (left.IsDirectory != right.IsDirectory) {
                    return left.IsDirectory ? -1 : 1;
                }

                return NaturalStringComparer.Instance.Compare(left.Name, right.Name);
            });
            return results;
        }
    }

    public sealed class FileSystemSearchProvider : IExplorerProvider {
        private const int MaxVisitedDirectories = 4000;

        public bool CanHandle(ExplorerQuery query) {
            return query != null
                && query.Kind == ExplorerQueryKind.Search
                && !string.IsNullOrWhiteSpace(query.Path)
                && Directory.Exists(query.Path);
        }

        public IReadOnlyList<ExplorerItem> Query(ExplorerQuery query) {
            return Query(query, CancellationToken.None);
        }

        public IReadOnlyList<ExplorerItem> Query(ExplorerQuery query, CancellationToken cancellationToken) {
            if (!CanHandle(query)) {
                return Array.Empty<ExplorerItem>();
            }

            string rawText = (query.Text ?? string.Empty).Trim();
            if (rawText.Length == 0 || query.MaxResults <= 0) {
                return Array.Empty<ExplorerItem>();
            }

            string[] tokens = rawText.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var matches = new List<ExplorerItem>();
            var queue = new Queue<string>();
            queue.Enqueue(query.Path);
            int visitedDirectories = 0;

            while (queue.Count > 0 && matches.Count < query.MaxResults && visitedDirectories < MaxVisitedDirectories) {
                cancellationToken.ThrowIfCancellationRequested();
                string currentDir = queue.Dequeue();
                visitedDirectories++;

                IEnumerable<string> entries;
                try {
                    entries = Directory.EnumerateFileSystemEntries(currentDir);
                } catch {
                    continue;
                }

                foreach (string entryPath in entries) {
                    cancellationToken.ThrowIfCancellationRequested();

                    string name = Path.GetFileName(entryPath);
                    if (string.IsNullOrEmpty(name)) {
                        continue;
                    }

                    FileAttributes attributes;
                    try {
                        attributes = File.GetAttributes(entryPath);
                    } catch {
                        continue;
                    }

                    bool isSystem = (attributes & FileAttributes.System) != 0;
                    bool isHidden = (attributes & FileAttributes.Hidden) != 0;
                    if (isSystem || (!query.IncludeHidden && isHidden)) {
                        continue;
                    }

                    bool isDirectory = (attributes & FileAttributes.Directory) != 0;
                    bool isReparsePoint = (attributes & FileAttributes.ReparsePoint) != 0;

                    if (MatchesAllTokens(name, tokens)) {
                        ExplorerItem item = FileSystemExplorerProvider.CreateExplorerItem(entryPath);
                        if (item != null) {
                            matches.Add(item);
                            if (matches.Count >= query.MaxResults) {
                                break;
                            }
                        }
                    }

                    if (isDirectory && !isReparsePoint && visitedDirectories + queue.Count < MaxVisitedDirectories) {
                        queue.Enqueue(entryPath);
                    }
                }
            }

            matches.Sort((left, right) => {
                if (left.IsDirectory != right.IsDirectory) {
                    return left.IsDirectory ? -1 : 1;
                }
                return NaturalStringComparer.Instance.Compare(left.Name, right.Name);
            });

            return matches;
        }

        private static bool MatchesAllTokens(string name, string[] tokens) {
            for (int i = 0; i < tokens.Length; i++) {
                if (name.IndexOf(tokens[i], StringComparison.OrdinalIgnoreCase) < 0) {
                    return false;
                }
            }
            return true;
        }
    }
}
