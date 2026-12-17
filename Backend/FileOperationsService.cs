using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media.Imaging;
using WinFinder.Utilities;

namespace WinFinder.Backend {
    public enum FileConflictAction {
        KeepBoth,
        Replace,
        Skip,
        Cancel
    }

    public sealed class FileConflictInfo {
        public string ItemName { get; set; } = string.Empty;
        public string SourcePath { get; set; } = string.Empty;
        public string ExistingTargetPath { get; set; } = string.Empty;
        public bool IsDirectory { get; set; }
        public long SourceSize { get; set; }
        public long ExistingSize { get; set; }
        public DateTime? SourceModified { get; set; }
        public DateTime? ExistingModified { get; set; }
        public bool IsMove { get; set; }
    }

    public sealed class FileConflictResolution {
        public FileConflictResolution(FileConflictAction action, bool applyToAll = false) {
            Action = action;
            ApplyToAll = applyToAll;
        }

        public FileConflictAction Action { get; }
        public bool ApplyToAll { get; }
    }

    public sealed class FileTransferProgress {
        public string CurrentItemName { get; set; } = string.Empty;
        public int CompletedFiles { get; set; }
        public int TotalFiles { get; set; }
        public long CompletedBytes { get; set; }
        public long TotalBytes { get; set; }
        public double BytesPerSecond { get; set; }
        public bool IsMove { get; set; }
        public double Percent => TotalBytes > 0
            ? Math.Max(0, Math.Min(100, (double)CompletedBytes * 100.0 / TotalBytes))
            : (TotalFiles > 0 ? Math.Max(0, Math.Min(100, (double)CompletedFiles * 100.0 / TotalFiles)) : 0);
    }

    public sealed class FileOperationOutcome {
        private FileOperationOutcome(bool success, string message, IReadOnlyList<string> affectedPaths, IReadOnlyList<Tuple<string, string>> movedPairs = null) {
            Success = success;
            Message = message ?? string.Empty;
            AffectedPaths = affectedPaths ?? Array.Empty<string>();
            MovedPairs = movedPairs ?? Array.Empty<Tuple<string, string>>();
        }

        public bool Success { get; }
        public string Message { get; }
        public IReadOnlyList<string> AffectedPaths { get; }
        public IReadOnlyList<Tuple<string, string>> MovedPairs { get; }

        public static FileOperationOutcome Ok(string message = null, IReadOnlyList<string> affectedPaths = null, IReadOnlyList<Tuple<string, string>> movedPairs = null) {
            return new FileOperationOutcome(true, message, affectedPaths, movedPairs);
        }

        public static FileOperationOutcome Fail(string message) {
            return new FileOperationOutcome(false, message, Array.Empty<string>(), Array.Empty<Tuple<string, string>>());
        }
    }

    public static class FileOperationsService {
        private const string PreferredDropEffectFormat = "Preferred DropEffect";
        private const int DropEffectCopy = 1;
        private const int DropEffectMove = 2;

        private const uint FO_DELETE = 0x0003;
        private const ushort FOF_SILENT = 0x0004;
        private const ushort FOF_NOCONFIRMATION = 0x0010;
        private const ushort FOF_ALLOWUNDO = 0x0040;
        private const ushort FOF_NOERRORUI = 0x0400;

        public static string FormatByteSize(long bytes) {
            if (bytes < 0) {
                return "—";
            }

            string[] suffixes = { "B", "KB", "MB", "GB", "TB", "PB" };
            double value = bytes;
            int order = 0;
            while (value >= 1024 && order < suffixes.Length - 1) {
                order++;
                value /= 1024.0;
            }

            return order == 0
                ? $"{bytes} B"
                : $"{value:0.##} {suffixes[order]}";
        }

        public static void SetClipboardFiles(IEnumerable<string> paths, bool isCut) {
            var validPaths = (paths ?? Enumerable.Empty<string>())
                .Where(p => !string.IsNullOrWhiteSpace(p) && (File.Exists(p) || Directory.Exists(p)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (validPaths.Length == 0) {
                return;
            }

            var fileDropList = new StringCollection();
            fileDropList.AddRange(validPaths);

            var dataObject = new DataObject();
            dataObject.SetFileDropList(fileDropList);

            byte[] effectBytes = BitConverter.GetBytes(isCut ? DropEffectMove : DropEffectCopy);
            dataObject.SetData(PreferredDropEffectFormat, new MemoryStream(effectBytes));
            Clipboard.SetDataObject(dataObject, true);
        }

        public static bool HasClipboardFiles() {
            try {
                return Clipboard.ContainsFileDropList();
            } catch {
                return false;
            }
        }

        public static bool HasClipboardImage() {
            try {
                return !Clipboard.ContainsFileDropList() && Clipboard.ContainsImage();
            } catch {
                return false;
            }
        }

        public static bool HasClipboardText() {
            try {
                return !Clipboard.ContainsFileDropList() && Clipboard.ContainsText() && !string.IsNullOrWhiteSpace(Clipboard.GetText());
            } catch {
                return false;
            }
        }

        public static FileOperationOutcome SaveClipboardImageAsPng(string directory) {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) {
                return FileOperationOutcome.Fail("Target directory does not exist.");
            }

            try {
                if (!Clipboard.ContainsImage()) {
                    return FileOperationOutcome.Fail("Clipboard does not contain an image.");
                }

                BitmapSource image = Clipboard.GetImage();
                if (image == null) {
                    return FileOperationOutcome.Fail("Could not read clipboard image.");
                }

                string fileName = $"Screenshot_{DateTime.Now:yyyyMMdd_HHmmss}.png";
                string targetPath = BuildUniqueTargetPath(directory, fileName);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                using (var fs = new FileStream(targetPath, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                    encoder.Save(fs);
                }

                return FileOperationOutcome.Ok(Path.GetFileName(targetPath), new[] { targetPath });
            } catch (Exception ex) {
                return FileOperationOutcome.Fail(ex.Message);
            }
        }

        public static FileOperationOutcome SaveClipboardTextAsFile(string directory, string textOverride = null) {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) {
                return FileOperationOutcome.Fail("Target directory does not exist.");
            }

            try {
                string text = textOverride;
                if (text == null) {
                    if (!Clipboard.ContainsText()) {
                        return FileOperationOutcome.Fail("Clipboard does not contain text.");
                    }
                    text = Clipboard.GetText();
                }
                if (string.IsNullOrEmpty(text)) {
                    return FileOperationOutcome.Fail("Clipboard text is empty.");
                }

                string fileName = $"Clipboard_{DateTime.Now:yyyyMMdd_HHmmss}.txt";
                string targetPath = BuildUniqueTargetPath(directory, fileName);
                File.WriteAllText(targetPath, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                return FileOperationOutcome.Ok(Path.GetFileName(targetPath), new[] { targetPath });
            } catch (Exception ex) {
                return FileOperationOutcome.Fail(ex.Message);
            }
        }

        public static FileOperationOutcome CreateNewFile(string directory, string fileName, string initialContent = null) {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) {
                return FileOperationOutcome.Fail("Target directory does not exist.");
            }
            if (!IsValidFileName(fileName, out string err)) {
                return FileOperationOutcome.Fail(err);
            }

            try {
                string targetPath = BuildUniqueTargetPath(directory, fileName.Trim());
                if (!string.IsNullOrEmpty(initialContent)) {
                    File.WriteAllText(targetPath, initialContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                } else {
                    using (File.Create(targetPath)) {
                    }
                }
                return FileOperationOutcome.Ok(Path.GetFileName(targetPath), new[] { targetPath });
            } catch (Exception ex) {
                return FileOperationOutcome.Fail(ex.Message);
            }
        }

        public static string ResolveSmartDirectoryInput(string rawInput) {
            if (string.IsNullOrWhiteSpace(rawInput)) {
                return string.Empty;
            }

            string trimmed = rawInput.Trim();
            if (trimmed.Length >= 2 && ((trimmed[0] == '"' && trimmed[trimmed.Length - 1] == '"')
                || (trimmed[0] == '\'' && trimmed[trimmed.Length - 1] == '\''))) {
                trimmed = trimmed.Substring(1, trimmed.Length - 2).Trim();
            }

            if (string.IsNullOrEmpty(trimmed)) {
                return string.Empty;
            }

            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (trimmed == "~") {
                return userProfile;
            }
            if (trimmed.StartsWith("~\\", StringComparison.Ordinal) || trimmed.StartsWith("~/", StringComparison.Ordinal)) {
                trimmed = Path.Combine(userProfile, trimmed.Substring(2));
            } else {
                switch (trimmed.ToLowerInvariant()) {
                    case "desktop":
                    case "桌面":
                        return Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                    case "downloads":
                    case "下载":
                        return Path.Combine(userProfile, "Downloads");
                    case "documents":
                    case "文档":
                    case "文稿":
                        return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                    case "pictures":
                    case "图片":
                        return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                    case "music":
                    case "音乐":
                        return Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
                    case "videos":
                    case "视频":
                        return Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                    case "temp":
                        return Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar);
                }
            }

            string expanded = Environment.ExpandEnvironmentVariables(trimmed).Replace('/', '\\');
            if (expanded.Length == 2 && expanded[1] == ':') {
                expanded += @"\";
            }
            return expanded;
        }

        public static IReadOnlyList<string> GetDirectoryAutocompleteMatches(string partialInput, int maxResults = 25) {
            string resolved = ResolveSmartDirectoryInput(partialInput);
            if (string.IsNullOrWhiteSpace(resolved)) {
                return Array.Empty<string>();
            }

            try {
                string searchParent;
                string prefix;
                if (resolved.EndsWith("\\", StringComparison.Ordinal) && Directory.Exists(resolved)) {
                    searchParent = resolved;
                    prefix = string.Empty;
                } else {
                    searchParent = Path.GetDirectoryName(resolved);
                    prefix = Path.GetFileName(resolved) ?? string.Empty;
                }

                if (string.IsNullOrWhiteSpace(searchParent) || !Directory.Exists(searchParent)) {
                    return Array.Empty<string>();
                }

                return Directory.EnumerateDirectories(searchParent)
                    .Where(d => string.IsNullOrEmpty(prefix)
                        || Path.GetFileName(d).StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(d => Path.GetFileName(d), NaturalStringComparer.Instance)
                    .Take(Math.Max(1, maxResults))
                    .ToList();
            } catch {
                return Array.Empty<string>();
            }
        }

        public static Tuple<int, int> ComputeRenameSelectionRange(string name, bool isDirectory, int stage) {
            if (string.IsNullOrEmpty(name)) {
                return Tuple.Create(0, 0);
            }

            if (isDirectory) {
                return Tuple.Create(0, name.Length);
            }

            int dotIndex = name.LastIndexOf('.');
            if (dotIndex <= 0 || dotIndex >= name.Length - 1) {
                return Tuple.Create(0, name.Length);
            }

            int mode = ((stage % 3) + 3) % 3;
            switch (mode) {
                case 0:
                    return Tuple.Create(0, dotIndex); // stem without extension
                case 1:
                    return Tuple.Create(0, name.Length); // full name
                default:
                    return Tuple.Create(dotIndex + 1, name.Length - dotIndex - 1); // extension only
            }
        }

        public static bool TryGetClipboardFiles(out string[] paths, out bool isCut) {
            paths = Array.Empty<string>();
            isCut = false;

            try {
                if (!Clipboard.ContainsFileDropList()) {
                    return false;
                }

                StringCollection dropList = Clipboard.GetFileDropList();
                if (dropList == null || dropList.Count == 0) {
                    return false;
                }

                var list = new List<string>(dropList.Count);
                foreach (string p in dropList) {
                    if (!string.IsNullOrWhiteSpace(p)) {
                        list.Add(p);
                    }
                }

                if (list.Count == 0) {
                    return false;
                }

                IDataObject data = Clipboard.GetDataObject();
                if (data != null && data.GetDataPresent(PreferredDropEffectFormat)) {
                    object effectObj = data.GetData(PreferredDropEffectFormat);
                    if (effectObj is MemoryStream ms && ms.Length >= 4) {
                        byte[] bytes = ms.ToArray();
                        int effect = BitConverter.ToInt32(bytes, 0);
                        isCut = (effect & DropEffectMove) != 0;
                    }
                }

                paths = list.ToArray();
                return true;
            } catch {
                return false;
            }
        }

        public static string BuildUniqueTargetPath(string directory, string fileName) {
            string candidate = Path.Combine(directory, fileName);
            if (!File.Exists(candidate) && !Directory.Exists(candidate)) {
                return candidate;
            }

            string ext = Path.GetExtension(fileName);
            string stem = Path.GetFileNameWithoutExtension(fileName);
            if (string.IsNullOrEmpty(stem)) {
                stem = fileName;
                ext = string.Empty;
            }

            for (int index = 2; index < 10000; index++) {
                string numbered = $"{stem} ({index}){ext}";
                string next = Path.Combine(directory, numbered);
                if (!File.Exists(next) && !Directory.Exists(next)) {
                    return next;
                }
            }

            return Path.Combine(directory, $"{stem}_{Guid.NewGuid().ToString("N").Substring(0, 6)}{ext}");
        }

        public static FileOperationOutcome CreateNewFolder(string directory, string defaultBaseName) {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) {
                return FileOperationOutcome.Fail("Target directory does not exist.");
            }

            try {
                string baseName = string.IsNullOrWhiteSpace(defaultBaseName) ? "New Folder" : defaultBaseName.Trim();
                string targetPath = BuildUniqueTargetPath(directory, baseName);
                Directory.CreateDirectory(targetPath);
                return FileOperationOutcome.Ok(Path.GetFileName(targetPath), new[] { targetPath });
            } catch (Exception ex) {
                return FileOperationOutcome.Fail(ex.Message);
            }
        }

        public static FileOperationOutcome CreateNewTextFile(string directory, string defaultFileName) {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) {
                return FileOperationOutcome.Fail("Target directory does not exist.");
            }

            try {
                string fileName = string.IsNullOrWhiteSpace(defaultFileName) ? "New Document.txt" : defaultFileName.Trim();
                string targetPath = BuildUniqueTargetPath(directory, fileName);
                using (File.Create(targetPath)) {
                }
                return FileOperationOutcome.Ok(Path.GetFileName(targetPath), new[] { targetPath });
            } catch (Exception ex) {
                return FileOperationOutcome.Fail(ex.Message);
            }
        }

        public static bool IsValidFileName(string name, out string error) {
            if (string.IsNullOrWhiteSpace(name)) {
                error = "Name cannot be empty.";
                return false;
            }

            string trimmed = name.Trim();
            if (trimmed == "." || trimmed == "..") {
                error = "Invalid file name.";
                return false;
            }

            char[] invalid = Path.GetInvalidFileNameChars();
            if (trimmed.IndexOfAny(invalid) >= 0) {
                error = "Name contains invalid characters.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        public static FileOperationOutcome RenameItem(string fullPath, string newName) {
            if (string.IsNullOrWhiteSpace(fullPath)) {
                return FileOperationOutcome.Fail("Invalid source path.");
            }

            if (!IsValidFileName(newName, out string validationError)) {
                return FileOperationOutcome.Fail(validationError);
            }

            string trimmedNewName = newName.Trim();
            string parentDir = Path.GetDirectoryName(fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrWhiteSpace(parentDir)) {
                return FileOperationOutcome.Fail("Cannot rename root directory.");
            }

            string targetPath = Path.Combine(parentDir, trimmedNewName);
            if (string.Equals(fullPath, targetPath, StringComparison.Ordinal)) {
                return FileOperationOutcome.Ok(trimmedNewName, new[] { targetPath });
            }

            bool isCaseOnlyRename = string.Equals(fullPath, targetPath, StringComparison.OrdinalIgnoreCase);

            try {
                if (Directory.Exists(fullPath)) {
                    if (!isCaseOnlyRename && (Directory.Exists(targetPath) || File.Exists(targetPath))) {
                        return FileOperationOutcome.Fail($"\"{trimmedNewName}\" already exists.");
                    }

                    if (isCaseOnlyRename) {
                        string tempPath = Path.Combine(parentDir, ".winfinder_rename_" + Guid.NewGuid().ToString("N"));
                        Directory.Move(fullPath, tempPath);
                        Directory.Move(tempPath, targetPath);
                    } else {
                        Directory.Move(fullPath, targetPath);
                    }

                    FileMetadataStore.Default.NotifyPathRenamed(fullPath, targetPath);
                    return FileOperationOutcome.Ok(trimmedNewName, new[] { targetPath });
                }

                if (File.Exists(fullPath)) {
                    if (!isCaseOnlyRename && (File.Exists(targetPath) || Directory.Exists(targetPath))) {
                        return FileOperationOutcome.Fail($"\"{trimmedNewName}\" already exists.");
                    }

                    if (isCaseOnlyRename) {
                        string tempPath = Path.Combine(parentDir, ".winfinder_rename_" + Guid.NewGuid().ToString("N"));
                        File.Move(fullPath, tempPath);
                        File.Move(tempPath, targetPath);
                    } else {
                        File.Move(fullPath, targetPath);
                    }

                    FileMetadataStore.Default.NotifyPathRenamed(fullPath, targetPath);
                    return FileOperationOutcome.Ok(trimmedNewName, new[] { targetPath });
                }

                return FileOperationOutcome.Fail("Source item no longer exists.");
            } catch (Exception ex) {
                return FileOperationOutcome.Fail(ex.Message);
            }
        }

        public static FileOperationOutcome DeleteItems(IEnumerable<string> paths, bool permanent) {
            var targets = (paths ?? Enumerable.Empty<string>())
                .Where(p => !string.IsNullOrWhiteSpace(p) && (File.Exists(p) || Directory.Exists(p)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (targets.Length == 0) {
                return FileOperationOutcome.Fail("No items to delete.");
            }

            if (!permanent) {
                try {
                    string doubleNullPaths = string.Join("\0", targets) + "\0\0";
                    ushort flags = (ushort)(FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI);
                    int result;
                    bool aborted;

                    if (IntPtr.Size == 8) {
                        var op64 = new SHFILEOPSTRUCT64 {
                            wFunc = FO_DELETE,
                            pFrom = doubleNullPaths,
                            fFlags = flags
                        };
                        result = SHFileOperation64(ref op64);
                        aborted = op64.fAnyOperationsAborted;
                    } else {
                        var op32 = new SHFILEOPSTRUCT32 {
                            wFunc = FO_DELETE,
                            pFrom = doubleNullPaths,
                            fFlags = flags
                        };
                        result = SHFileOperation32(ref op32);
                        aborted = op32.fAnyOperationsAborted;
                    }

                    if (result == 0 && !aborted) {
                        return FileOperationOutcome.Ok(affectedPaths: targets);
                    }

                    return FileOperationOutcome.Fail($"Recycle Bin operation failed (code {result}).");
                } catch (Exception ex) {
                    return FileOperationOutcome.Fail(ex.Message);
                }
            }

            var deleted = new List<string>();
            string firstError = null;
            foreach (string path in targets) {
                try {
                    if (Directory.Exists(path)) {
                        Directory.Delete(path, true);
                        deleted.Add(path);
                    } else if (File.Exists(path)) {
                        File.SetAttributes(path, FileAttributes.Normal);
                        File.Delete(path);
                        deleted.Add(path);
                    }
                } catch (Exception ex) {
                    if (firstError == null) {
                        firstError = ex.Message;
                    }
                }
            }

            return deleted.Count == targets.Length
                ? FileOperationOutcome.Ok(affectedPaths: deleted)
                : FileOperationOutcome.Fail(firstError ?? "Some items could not be deleted.");
        }

        public static FileOperationOutcome CopyOrMoveItems(
            IEnumerable<string> sourcePaths,
            string destinationDirectory,
            bool move,
            Func<FileConflictInfo, FileConflictResolution> conflictResolver = null) {
            return CopyOrMoveItemsWithProgress(sourcePaths, destinationDirectory, move, progress: null, cancellationToken: CancellationToken.None, conflictResolver: conflictResolver);
        }

        public static FileOperationOutcome CopyOrMoveItemsWithProgress(
            IEnumerable<string> sourcePaths,
            string destinationDirectory,
            bool move,
            IProgress<FileTransferProgress> progress,
            CancellationToken cancellationToken,
            Func<FileConflictInfo, FileConflictResolution> conflictResolver = null) {
            if (string.IsNullOrWhiteSpace(destinationDirectory) || !Directory.Exists(destinationDirectory)) {
                return FileOperationOutcome.Fail("Destination directory does not exist.");
            }

            var sources = (sourcePaths ?? Enumerable.Empty<string>())
                .Where(p => !string.IsNullOrWhiteSpace(p) && (File.Exists(p) || Directory.Exists(p)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (sources.Length == 0) {
                return FileOperationOutcome.Fail("No valid source items.");
            }

            string normalizedDest = Path.GetFullPath(destinationDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            // Pre-scan total file count and byte count when progress reporting is requested.
            int totalFiles = 0;
            long totalBytes = 0;
            if (progress != null) {
                foreach (string src in sources) {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (Directory.Exists(src)) {
                        totalBytes += CalculateFolderSize(src, cancellationToken, out int fCount, out _);
                        totalFiles += Math.Max(1, fCount);
                    } else if (File.Exists(src)) {
                        totalFiles++;
                        try { totalBytes += new FileInfo(src).Length; } catch { }
                    }
                }
            }

            var stopwatch = Stopwatch.StartNew();
            int completedFiles = 0;
            long completedBytes = 0;
            int skippedCount = 0;
            var createdPaths = new List<string>();
            var movedPairs = new List<Tuple<string, string>>();
            string firstError = null;
            FileConflictAction? stickyConflictAction = null;

            Action<string> emitProgress = currentName => {
                if (progress == null) return;
                double secs = Math.Max(0.05, stopwatch.Elapsed.TotalSeconds);
                progress.Report(new FileTransferProgress {
                    CurrentItemName = currentName ?? string.Empty,
                    CompletedFiles = completedFiles,
                    TotalFiles = Math.Max(totalFiles, completedFiles),
                    CompletedBytes = completedBytes,
                    TotalBytes = Math.Max(totalBytes, completedBytes),
                    BytesPerSecond = completedBytes / secs,
                    IsMove = move
                });
            };

            foreach (string source in sources) {
                cancellationToken.ThrowIfCancellationRequested();

                try {
                    string normalizedSource = Path.GetFullPath(source)
                        .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    string itemName = Path.GetFileName(normalizedSource);
                    if (string.IsNullOrWhiteSpace(itemName)) {
                        continue;
                    }

                    bool isDir = Directory.Exists(normalizedSource);
                    if (isDir) {
                        if (string.Equals(normalizedSource, normalizedDest, StringComparison.OrdinalIgnoreCase)
                            || normalizedDest.StartsWith(normalizedSource + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) {
                            firstError = firstError ?? "Cannot copy or move a folder into itself.";
                            continue;
                        }
                    }

                    string sourceParent = (Path.GetDirectoryName(normalizedSource) ?? string.Empty)
                        .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    bool isSameFolder = string.Equals(sourceParent, normalizedDest, StringComparison.OrdinalIgnoreCase);
                    if (move && isSameFolder) {
                        skippedCount++;
                        continue;
                    }

                    string directTarget = Path.Combine(destinationDirectory, itemName);
                    bool targetExists = File.Exists(directTarget) || Directory.Exists(directTarget);
                    bool overwriteTarget = false;
                    string targetPath;

                    if (isSameFolder) {
                        targetPath = BuildUniqueTargetPath(destinationDirectory, itemName);
                    } else if (!targetExists) {
                        targetPath = directTarget;
                    } else if (conflictResolver == null) {
                        targetPath = BuildUniqueTargetPath(destinationDirectory, itemName);
                    } else {
                        FileConflictAction decision;
                        if (stickyConflictAction.HasValue) {
                            decision = stickyConflictAction.Value;
                        } else {
                            FileConflictInfo info = BuildConflictInfo(normalizedSource, directTarget, isDir, move);
                            FileConflictResolution resolution = conflictResolver(info) ?? new FileConflictResolution(FileConflictAction.KeepBoth);
                            decision = resolution.Action;
                            if (resolution.ApplyToAll && decision != FileConflictAction.Cancel) {
                                stickyConflictAction = decision;
                            }
                        }

                        if (decision == FileConflictAction.Cancel) {
                            throw new OperationCanceledException(cancellationToken);
                        }
                        if (decision == FileConflictAction.Skip) {
                            skippedCount++;
                            continue;
                        }
                        if (decision == FileConflictAction.Replace) {
                            targetPath = directTarget;
                            overwriteTarget = true;
                        } else {
                            targetPath = BuildUniqueTargetPath(destinationDirectory, itemName);
                        }
                    }

                    if (isDir) {
                        if (overwriteTarget && File.Exists(targetPath)) {
                            File.SetAttributes(targetPath, FileAttributes.Normal);
                            File.Delete(targetPath);
                        }

                        if (move && IsSameVolume(normalizedSource, targetPath) && !Directory.Exists(targetPath)) {
                            emitProgress(itemName);
                            Directory.Move(normalizedSource, targetPath);
                            completedFiles++;
                        } else {
                            CopyDirectoryStreaming(normalizedSource, targetPath, overwriteTarget, cancellationToken, ref completedFiles, ref completedBytes, emitProgress);
                            if (move) {
                                Directory.Delete(normalizedSource, true);
                            }
                        }
                    } else {
                        if (overwriteTarget && Directory.Exists(targetPath)) {
                            Directory.Delete(targetPath, true);
                        }

                        if (move && IsSameVolume(normalizedSource, targetPath)) {
                            emitProgress(itemName);
                            long len = 0;
                            try { len = new FileInfo(normalizedSource).Length; } catch { }
                            if (overwriteTarget && File.Exists(targetPath)) {
                                File.SetAttributes(targetPath, FileAttributes.Normal);
                                File.Delete(targetPath);
                            }
                            File.Move(normalizedSource, targetPath);
                            completedFiles++;
                            completedBytes += len;
                            emitProgress(itemName);
                        } else {
                            CopyFileStreaming(normalizedSource, targetPath, overwriteTarget, cancellationToken, ref completedBytes, emitProgress);
                            completedFiles++;
                            emitProgress(itemName);
                            if (move) {
                                File.Delete(normalizedSource);
                            }
                        }
                    }

                    if (move) {
                        FileMetadataStore.Default.NotifyPathRenamed(normalizedSource, targetPath);
                        movedPairs.Add(Tuple.Create(normalizedSource, targetPath));
                    }
                    createdPaths.Add(targetPath);
                } catch (OperationCanceledException) {
                    throw;
                } catch (Exception ex) {
                    if (firstError == null) {
                        firstError = ex.Message;
                    }
                }
            }

            if (createdPaths.Count > 0 && firstError == null) {
                return FileOperationOutcome.Ok(affectedPaths: createdPaths, movedPairs: movedPairs);
            }

            if (createdPaths.Count == 0 && skippedCount > 0 && firstError == null) {
                return FileOperationOutcome.Ok(LocalizationStrings.ToastSkippedAllConflicts, Array.Empty<string>(), Array.Empty<Tuple<string, string>>());
            }

            if (createdPaths.Count > 0) {
                return FileOperationOutcome.Fail(firstError);
            }

            return FileOperationOutcome.Fail(firstError ?? "Operation could not be completed.");
        }

        private static FileConflictInfo BuildConflictInfo(string sourcePath, string existingTargetPath, bool isDir, bool isMove) {
            var info = new FileConflictInfo {
                ItemName = Path.GetFileName(sourcePath),
                SourcePath = sourcePath,
                ExistingTargetPath = existingTargetPath,
                IsDirectory = isDir,
                IsMove = isMove
            };
            try {
                if (isDir) {
                    if (Directory.Exists(sourcePath)) info.SourceModified = Directory.GetLastWriteTime(sourcePath);
                    if (Directory.Exists(existingTargetPath)) info.ExistingModified = Directory.GetLastWriteTime(existingTargetPath);
                } else {
                    if (File.Exists(sourcePath)) {
                        var fi = new FileInfo(sourcePath);
                        info.SourceSize = fi.Length;
                        info.SourceModified = fi.LastWriteTime;
                    }
                    if (File.Exists(existingTargetPath)) {
                        var ei = new FileInfo(existingTargetPath);
                        info.ExistingSize = ei.Length;
                        info.ExistingModified = ei.LastWriteTime;
                    }
                }
            } catch {
            }
            return info;
        }

        public static FileOperationOutcome DuplicateItems(IEnumerable<string> sourcePaths, IProgress<FileTransferProgress> progress = null, CancellationToken cancellationToken = default(CancellationToken)) {
            var list = (sourcePaths ?? Enumerable.Empty<string>())
                .Where(p => !string.IsNullOrWhiteSpace(p) && (File.Exists(p) || Directory.Exists(p)))
                .ToList();
            if (list.Count == 0) {
                return FileOperationOutcome.Fail("No items selected to duplicate.");
            }

            string parent = Path.GetDirectoryName(list[0].TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrWhiteSpace(parent) || !Directory.Exists(parent)) {
                return FileOperationOutcome.Fail("Parent directory not found.");
            }

            return CopyOrMoveItemsWithProgress(list, parent, move: false, progress: progress, cancellationToken: cancellationToken);
        }

        public static long CalculateFolderSize(string folderPath, CancellationToken cancellationToken, out int fileCount, out int folderCount) {
            fileCount = 0;
            folderCount = 0;
            if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath)) {
                return 0;
            }

            long totalBytes = 0;
            var stack = new Stack<string>();
            stack.Push(folderPath);
            int visitedDirs = 0;
            const int maxDirs = 20000;

            while (stack.Count > 0 && visitedDirs < maxDirs) {
                cancellationToken.ThrowIfCancellationRequested();
                string current = stack.Pop();
                visitedDirs++;

                try {
                    foreach (string file in Directory.EnumerateFiles(current)) {
                        cancellationToken.ThrowIfCancellationRequested();
                        fileCount++;
                        try {
                            totalBytes += new FileInfo(file).Length;
                        } catch {
                        }
                    }

                    foreach (string subDir in Directory.EnumerateDirectories(current)) {
                        cancellationToken.ThrowIfCancellationRequested();
                        try {
                            FileAttributes attrs = File.GetAttributes(subDir);
                            if ((attrs & FileAttributes.ReparsePoint) != 0) {
                                continue;
                            }
                        } catch {
                            continue;
                        }
                        folderCount++;
                        stack.Push(subDir);
                    }
                } catch {
                }
            }

            return totalBytes;
        }

        public static ExplorerActionResult OpenWithDialog(string filePath) {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) {
                return ExplorerActionResult.Fail("File does not exist.");
            }

            try {
                Process.Start(new ProcessStartInfo {
                    FileName = "rundll32.exe",
                    Arguments = $"shell32.dll,OpenAs_RunDLL {filePath}",
                    UseShellExecute = true
                });
                return ExplorerActionResult.Ok();
            } catch (Exception ex) {
                return ExplorerActionResult.Fail(ex.Message);
            }
        }

        private static void CopyFileStreaming(
            string sourceFile,
            string destFile,
            bool overwrite,
            CancellationToken cancellationToken,
            ref long completedBytes,
            Action<string> emitProgress) {
            const int bufferSize = 128 * 1024;
            byte[] buffer = new byte[bufferSize];
            string fileName = Path.GetFileName(sourceFile);
            long lastReportBytes = completedBytes;

            if (overwrite && File.Exists(destFile)) {
                try { File.SetAttributes(destFile, FileAttributes.Normal); } catch { }
            }

            try {
                using (var src = new FileStream(sourceFile, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize, FileOptions.SequentialScan))
                using (var dst = new FileStream(destFile, overwrite ? FileMode.Create : FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize)) {
                    int read;
                    while ((read = src.Read(buffer, 0, buffer.Length)) > 0) {
                        cancellationToken.ThrowIfCancellationRequested();
                        dst.Write(buffer, 0, read);
                        completedBytes += read;
                        if (completedBytes - lastReportBytes >= 256 * 1024) {
                            lastReportBytes = completedBytes;
                            emitProgress(fileName);
                        }
                    }
                }
            } catch (OperationCanceledException) {
                if (!overwrite) {
                    try { if (File.Exists(destFile)) File.Delete(destFile); } catch { }
                }
                throw;
            }
        }

        private static void CopyDirectoryStreaming(
            string sourceDir,
            string destDir,
            bool overwrite,
            CancellationToken cancellationToken,
            ref int completedFiles,
            ref long completedBytes,
            Action<string> emitProgress) {
            Directory.CreateDirectory(destDir);

            foreach (string file in Directory.GetFiles(sourceDir)) {
                cancellationToken.ThrowIfCancellationRequested();
                string destFile = Path.Combine(destDir, Path.GetFileName(file));
                CopyFileStreaming(file, destFile, overwrite, cancellationToken, ref completedBytes, emitProgress);
                completedFiles++;
                emitProgress(Path.GetFileName(file));
            }

            foreach (string subDir in Directory.GetDirectories(sourceDir)) {
                cancellationToken.ThrowIfCancellationRequested();
                string destSubDir = Path.Combine(destDir, Path.GetFileName(subDir));
                CopyDirectoryStreaming(subDir, destSubDir, overwrite, cancellationToken, ref completedFiles, ref completedBytes, emitProgress);
            }
        }

        private static bool IsSameVolume(string pathA, string pathB) {
            string rootA = Path.GetPathRoot(pathA) ?? string.Empty;
            string rootB = Path.GetPathRoot(pathB) ?? string.Empty;
            return string.Equals(rootA, rootB, StringComparison.OrdinalIgnoreCase);
        }

        public static FileOperationOutcome CompressToZip(IEnumerable<string> sourcePaths, string destinationDirectory, string preferredName = null) {
            if (string.IsNullOrWhiteSpace(destinationDirectory) || !Directory.Exists(destinationDirectory)) {
                return FileOperationOutcome.Fail("Destination directory does not exist.");
            }

            var sources = (sourcePaths ?? Enumerable.Empty<string>())
                .Where(p => !string.IsNullOrWhiteSpace(p) && (File.Exists(p) || Directory.Exists(p)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (sources.Length == 0) {
                return FileOperationOutcome.Fail("No items selected to compress.");
            }

            try {
                string baseName = preferredName;
                if (string.IsNullOrWhiteSpace(baseName)) {
                    baseName = sources.Length == 1
                        ? Path.GetFileNameWithoutExtension(sources[0].TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
                        : Path.GetFileName(destinationDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                }
                if (string.IsNullOrWhiteSpace(baseName)) {
                    baseName = "Archive";
                }

                string zipPath = BuildUniqueTargetPath(destinationDirectory, baseName + ".zip");
                using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create, Encoding.UTF8)) {
                    foreach (string src in sources) {
                        string normalized = src.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                        if (Directory.Exists(normalized)) {
                            string rootFolderName = Path.GetFileName(normalized);
                            AddDirectoryToZip(archive, normalized, rootFolderName);
                        } else if (File.Exists(normalized)) {
                            archive.CreateEntryFromFile(normalized, Path.GetFileName(normalized), CompressionLevel.Optimal);
                        }
                    }
                }

                return FileOperationOutcome.Ok(Path.GetFileName(zipPath), new[] { zipPath });
            } catch (Exception ex) {
                return FileOperationOutcome.Fail(ex.Message);
            }
        }

        private static void AddDirectoryToZip(ZipArchive archive, string directoryPath, string entryPrefix) {
            bool hasEntries = false;
            foreach (string file in Directory.GetFiles(directoryPath)) {
                hasEntries = true;
                string entryName = entryPrefix + "/" + Path.GetFileName(file);
                archive.CreateEntryFromFile(file, entryName, CompressionLevel.Optimal);
            }

            foreach (string subDir in Directory.GetDirectories(directoryPath)) {
                hasEntries = true;
                string subPrefix = entryPrefix + "/" + Path.GetFileName(subDir);
                AddDirectoryToZip(archive, subDir, subPrefix);
            }

            if (!hasEntries) {
                archive.CreateEntry(entryPrefix.TrimEnd('/') + "/");
            }
        }

        public static FileOperationOutcome ExtractZip(string zipPath, string destinationDirectory, bool createSubfolder) {
            if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath)) {
                return FileOperationOutcome.Fail("ZIP archive not found.");
            }
            if (string.IsNullOrWhiteSpace(destinationDirectory) || !Directory.Exists(destinationDirectory)) {
                return FileOperationOutcome.Fail("Destination directory does not exist.");
            }

            try {
                string targetRoot = destinationDirectory;
                if (createSubfolder) {
                    string folderName = Path.GetFileNameWithoutExtension(zipPath);
                    if (string.IsNullOrWhiteSpace(folderName)) folderName = "Extracted";
                    targetRoot = BuildUniqueTargetPath(destinationDirectory, folderName);
                    Directory.CreateDirectory(targetRoot);
                }

                string fullTargetRoot = Path.GetFullPath(targetRoot);
                if (!fullTargetRoot.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)) {
                    fullTargetRoot += Path.DirectorySeparatorChar;
                }

                using (ZipArchive archive = ZipFile.OpenRead(zipPath)) {
                    foreach (ZipArchiveEntry entry in archive.Entries) {
                        // Guard against Zip Slip path traversal.
                        string combined = Path.GetFullPath(Path.Combine(targetRoot, entry.FullName));
                        if (!combined.StartsWith(fullTargetRoot, StringComparison.OrdinalIgnoreCase)) {
                            continue;
                        }

                        if (string.IsNullOrEmpty(entry.Name)) {
                            Directory.CreateDirectory(combined);
                        } else {
                            string parent = Path.GetDirectoryName(combined);
                            if (!string.IsNullOrEmpty(parent)) {
                                Directory.CreateDirectory(parent);
                            }
                            entry.ExtractToFile(combined, overwrite: true);
                        }
                    }
                }

                return FileOperationOutcome.Ok(Path.GetFileName(targetRoot), new[] { targetRoot });
            } catch (Exception ex) {
                return FileOperationOutcome.Fail(ex.Message);
            }
        }

        public static FileOperationOutcome CreateHardLink(string existingFilePath, string destinationDirectory) {
            if (string.IsNullOrWhiteSpace(existingFilePath) || !File.Exists(existingFilePath)) {
                return FileOperationOutcome.Fail("Hard links can only be created for existing files.");
            }
            if (string.IsNullOrWhiteSpace(destinationDirectory) || !Directory.Exists(destinationDirectory)) {
                return FileOperationOutcome.Fail("Destination directory does not exist.");
            }
            if (!IsSameVolume(existingFilePath, destinationDirectory)) {
                return FileOperationOutcome.Fail("Hard links must reside on the same NTFS volume.");
            }

            try {
                string name = Path.GetFileName(existingFilePath);
                string linkPath = BuildUniqueTargetPath(destinationDirectory, name);
                if (CreateHardLinkW(linkPath, existingFilePath, IntPtr.Zero)) {
                    return FileOperationOutcome.Ok(Path.GetFileName(linkPath), new[] { linkPath });
                }

                int err = Marshal.GetLastWin32Error();
                return FileOperationOutcome.Fail($"CreateHardLink failed (Win32 error {err}).");
            } catch (Exception ex) {
                return FileOperationOutcome.Fail(ex.Message);
            }
        }

        public static string ComputeFileHash(string filePath, string algorithmName = "SHA256") {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) {
                return string.Empty;
            }

            using (HashAlgorithm algo = string.Equals(algorithmName, "MD5", StringComparison.OrdinalIgnoreCase)
                ? (HashAlgorithm)MD5.Create()
                : SHA256.Create())
            using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
                byte[] hash = algo.ComputeHash(stream);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) {
                    sb.Append(hash[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }

        [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateHardLinkW(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEOPSTRUCT64 {
            public IntPtr hwnd;
            public uint wFunc;
            [MarshalAs(UnmanagedType.LPWStr)] public string pFrom;
            [MarshalAs(UnmanagedType.LPWStr)] public string pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpszProgressTitle;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
        private struct SHFILEOPSTRUCT32 {
            public IntPtr hwnd;
            public uint wFunc;
            [MarshalAs(UnmanagedType.LPWStr)] public string pFrom;
            [MarshalAs(UnmanagedType.LPWStr)] public string pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpszProgressTitle;
        }

        [DllImport("shell32.dll", EntryPoint = "SHFileOperationW", CharSet = CharSet.Unicode)]
        private static extern int SHFileOperation64(ref SHFILEOPSTRUCT64 FileOp);

        [DllImport("shell32.dll", EntryPoint = "SHFileOperationW", CharSet = CharSet.Unicode)]
        private static extern int SHFileOperation32(ref SHFILEOPSTRUCT32 FileOp);
    }
}
