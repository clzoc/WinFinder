using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using WinFinder.Utilities;

namespace WinFinder.Backend {
    public sealed class ExplorerBackend {
        private readonly IExplorerProvider browseProvider = new FileSystemExplorerProvider();
        private readonly IExplorerProvider searchProvider = new EverythingExplorerProvider();
        private readonly FileSystemSearchProvider localSearchProvider = new FileSystemSearchProvider();
        private readonly ThumbnailClientService thumbnailService = new ThumbnailClientService();

        public static ExplorerBackend Default { get; } = new ExplorerBackend();

        private ExplorerBackend() {
        }

        public bool IsEverythingAvailable => EverythingApi.IsSdkAvailable;
        public ThumbnailClientHealth ThumbnailServiceHealth => thumbnailService.GetHealth();
        public ThumbnailClientHealth RefreshThumbnailServiceHealth() => thumbnailService.GetHealth(forceRefresh: true);

        public BitmapSource GetThumbnail(ThumbnailRequest request) {
            try {
                return thumbnailService.GetThumbnail(request);
            } catch (Exception ex) {
                Trace.WriteLine($"ExplorerBackend.GetThumbnail failed: {ex.Message}");
                return null;
            }
        }

        public ThumbnailResult GetThumbnailResult(ThumbnailRequest request) {
            try {
                return thumbnailService.GetThumbnailResult(request);
            } catch (Exception ex) {
                Trace.WriteLine($"ExplorerBackend.GetThumbnailResult failed: {ex.Message}");
                return ThumbnailResult.Error(diagnostic: ex.Message);
            }
        }

        public IReadOnlyList<ExplorerItem> Browse(string path, int offset = 0, int maxResults = 10000, bool includeHidden = false) {
            try {
                return browseProvider.Query(ExplorerQuery.Browse(path, offset, maxResults, includeHidden));
            } catch (Exception ex) {
                Trace.WriteLine($"ExplorerBackend.Browse failed: {ex.Message}");
                return Array.Empty<ExplorerItem>();
            }
        }

        public Task<IReadOnlyList<ExplorerItem>> BrowseAsync(
            string path,
            int offset = 0,
            int maxResults = 10000,
            CancellationToken cancellationToken = default(CancellationToken),
            bool includeHidden = false) {
            return Task.Run(() => {
                cancellationToken.ThrowIfCancellationRequested();
                IReadOnlyList<ExplorerItem> items = Browse(path, offset, maxResults, includeHidden);
                cancellationToken.ThrowIfCancellationRequested();
                return items;
            }, cancellationToken);
        }

        public Task<IReadOnlyList<ExplorerItem>> BrowseFlatAsync(
            string path,
            int maxResults = 4000,
            CancellationToken cancellationToken = default(CancellationToken),
            bool includeHidden = false) {
            return Task.Run(() => {
                cancellationToken.ThrowIfCancellationRequested();
                return FileSystemExplorerProvider.BrowseFlat(path, includeHidden, maxResults, cancellationToken);
            }, cancellationToken);
        }

        public Task<IReadOnlyList<ExplorerItem>> LoadItemsByPathsAsync(
            IEnumerable<string> paths,
            CancellationToken cancellationToken = default(CancellationToken)) {
            return Task.Run(() => {
                cancellationToken.ThrowIfCancellationRequested();
                return FileSystemExplorerProvider.LoadItemsByPaths(paths, cancellationToken);
            }, cancellationToken);
        }

        public IReadOnlyList<ExplorerItem> Search(
            string text,
            int offset = 0,
            int maxResults = 200,
            string scopePath = null,
            bool includeHidden = false,
            bool useGlobalIndex = true,
            CancellationToken cancellationToken = default(CancellationToken)) {
            try {
                ExplorerQuery query = ExplorerQuery.Search(text, offset, maxResults, scopePath, includeHidden);

                if (useGlobalIndex && string.IsNullOrWhiteSpace(scopePath) && searchProvider.CanHandle(query)) {
                    return searchProvider.Query(query);
                }

                if (useGlobalIndex && !string.IsNullOrWhiteSpace(scopePath) && searchProvider.CanHandle(query)) {
                    var fastScoped = searchProvider.Query(query);
                    if (fastScoped.Count > 0) {
                        return fastScoped;
                    }
                }

                if (!string.IsNullOrWhiteSpace(scopePath) && Directory.Exists(scopePath)) {
                    return localSearchProvider.Query(query, cancellationToken);
                }

                if (searchProvider.CanHandle(query)) {
                    return searchProvider.Query(query);
                }

                return Array.Empty<ExplorerItem>();
            } catch (OperationCanceledException) {
                throw;
            } catch (Exception ex) {
                Trace.WriteLine($"ExplorerBackend.Search failed: {ex.Message}");
                return Array.Empty<ExplorerItem>();
            }
        }

        public Task<IReadOnlyList<ExplorerItem>> SearchAsync(
            string text,
            int offset = 0,
            int maxResults = 200,
            CancellationToken cancellationToken = default(CancellationToken),
            string scopePath = null,
            bool includeHidden = false,
            bool useGlobalIndex = true) {
            return Task.Run(() => {
                cancellationToken.ThrowIfCancellationRequested();
                IReadOnlyList<ExplorerItem> items = Search(text, offset, maxResults, scopePath, includeHidden, useGlobalIndex, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                return items;
            }, cancellationToken);
        }

        public ExplorerActionResult ExecuteAction(ExplorerActionRequest request) {
            if (request == null || string.IsNullOrWhiteSpace(request.Path)) {
                return ExplorerActionResult.Fail("Empty path.");
            }

            try {
                switch (request.Kind) {
                    case ExplorerActionKind.Open:
                        Process.Start(new ProcessStartInfo {
                            FileName = request.Path,
                            UseShellExecute = true
                        });
                        return ExplorerActionResult.Ok();
                    case ExplorerActionKind.OpenContainingFolder:
                        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{request.Path}\"") {
                            UseShellExecute = true
                        });
                        return ExplorerActionResult.Ok();
                    case ExplorerActionKind.CopyPath:
                        Clipboard.SetText(request.Path);
                        return ExplorerActionResult.Ok();
                    case ExplorerActionKind.OpenInTerminal:
                        return OpenInTerminal(request.Path);
                    case ExplorerActionKind.ShowProperties:
                        return ShowNativeProperties(request.Path);
                    default:
                        return ExplorerActionResult.Fail("Unsupported action.");
                }
            } catch (Exception ex) {
                Trace.WriteLine($"ExplorerBackend.ExecuteAction failed: {ex.Message}");
                return ExplorerActionResult.Fail(ex.Message);
            }
        }

        private static ExplorerActionResult OpenInTerminal(string path) {
            string targetDir = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
            if (string.IsNullOrWhiteSpace(targetDir) || !Directory.Exists(targetDir)) {
                return ExplorerActionResult.Fail("Directory not found.");
            }

            try {
                Process.Start(new ProcessStartInfo {
                    FileName = "wt.exe",
                    Arguments = $"-d \"{targetDir}\"",
                    UseShellExecute = true
                });
                return ExplorerActionResult.Ok();
            } catch {
                // Fall back to PowerShell if Windows Terminal is not installed.
                Process.Start(new ProcessStartInfo {
                    FileName = "powershell.exe",
                    WorkingDirectory = targetDir,
                    UseShellExecute = true
                });
                return ExplorerActionResult.Ok();
            }
        }

        private static ExplorerActionResult ShowNativeProperties(string path) {
            var info = new SHELLEXECUTEINFO {
                cbSize = Marshal.SizeOf(typeof(SHELLEXECUTEINFO)),
                lpVerb = "properties",
                lpFile = path,
                nShow = 5, // SW_SHOW
                fMask = 0x0000000C // SEE_MASK_INVOKEIDLIST
            };

            return ShellExecuteEx(ref info)
                ? ExplorerActionResult.Ok()
                : ExplorerActionResult.Fail("Unable to open Properties dialog.");
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHELLEXECUTEINFO {
            public int cbSize;
            public uint fMask;
            public IntPtr hwnd;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpVerb;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpFile;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpParameters;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpDirectory;
            public int nShow;
            public IntPtr hInstApp;
            public IntPtr lpIDList;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpClass;
            public IntPtr hkeyClass;
            public uint dwHotKey;
            public IntPtr hIcon;
            public IntPtr hProcess;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO lpExecInfo);
    }
}
