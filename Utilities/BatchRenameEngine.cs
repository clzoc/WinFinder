using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WinFinder.Backend;

namespace WinFinder.Utilities {
    public enum BatchRenameCaseMode {
        Unchanged = 0,
        Lowercase = 1,
        Uppercase = 2,
        TitleCase = 3
    }

    public enum BatchRenameNumberPlacement {
        None = 0,
        Prefix = 1,
        Suffix = 2
    }

    public sealed class BatchRenameOptions {
        public string FindText { get; set; } = string.Empty;
        public string ReplaceText { get; set; } = string.Empty;
        public bool UseRegex { get; set; }
        public bool CaseSensitive { get; set; }
        public string Prefix { get; set; } = string.Empty;
        public string Suffix { get; set; } = string.Empty;
        public bool IncludeExtension { get; set; }
        public BatchRenameCaseMode CaseMode { get; set; } = BatchRenameCaseMode.Unchanged;
        public BatchRenameNumberPlacement NumberPlacement { get; set; } = BatchRenameNumberPlacement.None;
        public int NumberStart { get; set; } = 1;
        public int NumberStep { get; set; } = 1;
        public int NumberPadDigits { get; set; } = 2;
        public string NumberSeparator { get; set; } = "_";
    }

    public sealed class BatchRenamePreviewItem {
        public string OriginalPath { get; set; }
        public string OriginalName { get; set; }
        public string NewName { get; set; }
        public string TargetPath { get; set; }
        public bool IsDirectory { get; set; }
        public bool IsChanged => !string.Equals(OriginalName, NewName, StringComparison.Ordinal);
        public bool HasConflict { get; set; }
        public string StatusMessage { get; set; } = string.Empty;
    }

    public sealed class BatchRenameExecutionResult {
        public int RenamedCount { get; set; }
        public int SkippedCount { get; set; }
        public string FirstError { get; set; } = string.Empty;
        public bool Success => string.IsNullOrEmpty(FirstError);
    }

    /// <summary>
    /// Power batch-renaming engine supporting Regex find/replace, prefix/suffix, sequential
    /// zero-padded numbering, case transforms, conflict detection, and safe two-phase execution.
    /// </summary>
    public static class BatchRenameEngine {
        public static IReadOnlyList<BatchRenamePreviewItem> BuildPreview(
            IEnumerable<string> sourcePaths,
            BatchRenameOptions options,
            out string regexError) {
            regexError = string.Empty;
            options = options ?? new BatchRenameOptions();

            var paths = (sourcePaths ?? Enumerable.Empty<string>())
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .ToList();

            Regex compiledRegex = null;
            if (options.UseRegex && !string.IsNullOrEmpty(options.FindText)) {
                try {
                    RegexOptions rxOpts = options.CaseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase;
                    compiledRegex = new Regex(options.FindText, rxOpts, TimeSpan.FromMilliseconds(250));
                } catch (ArgumentException ex) {
                    regexError = ex.Message;
                }
            }

            var results = new List<BatchRenamePreviewItem>(paths.Count);
            int seqNumber = options.NumberStart;
            int step = options.NumberStep == 0 ? 1 : options.NumberStep;
            int padDigits = Math.Max(1, Math.Min(8, options.NumberPadDigits));

            for (int i = 0; i < paths.Count; i++) {
                string fullPath = paths[i];
                bool isDir = Directory.Exists(fullPath);
                string parent = Path.GetDirectoryName(fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? string.Empty;
                string originalName = Path.GetFileName(fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

                string newName = ComputeNewName(originalName, isDir, options, compiledRegex, seqNumber, padDigits);
                seqNumber += step;

                var item = new BatchRenamePreviewItem {
                    OriginalPath = fullPath,
                    OriginalName = originalName,
                    NewName = newName,
                    TargetPath = string.IsNullOrEmpty(parent) ? newName : Path.Combine(parent, newName),
                    IsDirectory = isDir
                };

                if (!FileOperationsService.IsValidFileName(newName, out string validationErr)) {
                    item.HasConflict = true;
                    item.StatusMessage = validationErr;
                }

                results.Add(item);
            }

            // Detect duplicate targets within the batch and collisions with non-participating files on disk.
            var sourceSet = new HashSet<string>(
                results.Select(r => NormalizePath(r.OriginalPath)),
                StringComparer.OrdinalIgnoreCase);

            var targetCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in results) {
                string key = NormalizePath(item.TargetPath);
                targetCounts[key] = targetCounts.TryGetValue(key, out int c) ? c + 1 : 1;
            }

            foreach (var item in results) {
                if (item.HasConflict) continue;

                string targetKey = NormalizePath(item.TargetPath);
                if (targetCounts.TryGetValue(targetKey, out int count) && count > 1) {
                    item.HasConflict = true;
                    item.StatusMessage = LocalizationStrings.BatchRenameConflictDuplicate;
                    continue;
                }

                if (item.IsChanged
                    && !sourceSet.Contains(targetKey)
                    && (File.Exists(item.TargetPath) || Directory.Exists(item.TargetPath))) {
                    item.HasConflict = true;
                    item.StatusMessage = LocalizationStrings.BatchRenameConflictExists;
                }
            }

            return results;
        }

        public static BatchRenameExecutionResult Execute(
            IReadOnlyList<BatchRenamePreviewItem> plan,
            FileMetadataStore metadataStore = null) {
            var result = new BatchRenameExecutionResult();
            if (plan == null || plan.Count == 0) {
                return result;
            }

            var toRename = plan.Where(p => p.IsChanged && !p.HasConflict).ToList();
            result.SkippedCount = plan.Count - toRename.Count;
            if (toRename.Count == 0) {
                return result;
            }

            // Phase 1: move every changing item to a unique temporary sibling path so swaps (A->B, B->A) never collide.
            var staged = new List<Tuple<BatchRenamePreviewItem, string>>(toRename.Count);
            foreach (var item in toRename) {
                try {
                    string parent = Path.GetDirectoryName(item.OriginalPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    string tempPath = Path.Combine(parent, ".wf_br_" + Guid.NewGuid().ToString("N"));
                    if (item.IsDirectory) {
                        Directory.Move(item.OriginalPath, tempPath);
                    } else {
                        File.Move(item.OriginalPath, tempPath);
                    }
                    staged.Add(Tuple.Create(item, tempPath));
                } catch (Exception ex) {
                    if (string.IsNullOrEmpty(result.FirstError)) {
                        result.FirstError = $"{item.OriginalName}: {ex.Message}";
                    }
                }
            }

            // Phase 2: move each staged item to its final target path.
            foreach (var entry in staged) {
                BatchRenamePreviewItem item = entry.Item1;
                string tempPath = entry.Item2;
                try {
                    if (item.IsDirectory) {
                        Directory.Move(tempPath, item.TargetPath);
                    } else {
                        File.Move(tempPath, item.TargetPath);
                    }
                    result.RenamedCount++;
                    metadataStore?.NotifyPathRenamed(item.OriginalPath, item.TargetPath);
                } catch (Exception ex) {
                    if (string.IsNullOrEmpty(result.FirstError)) {
                        result.FirstError = $"{item.OriginalName}: {ex.Message}";
                    }
                    // Attempt rollback to original name.
                    try {
                        if (item.IsDirectory) Directory.Move(tempPath, item.OriginalPath);
                        else File.Move(tempPath, item.OriginalPath);
                    } catch {
                    }
                }
            }

            return result;
        }

        private static string ComputeNewName(
            string originalName,
            bool isDirectory,
            BatchRenameOptions options,
            Regex compiledRegex,
            int seqNumber,
            int padDigits) {
            string ext = (!isDirectory && !options.IncludeExtension) ? Path.GetExtension(originalName) : string.Empty;
            string stem = (!isDirectory && !options.IncludeExtension)
                ? Path.GetFileNameWithoutExtension(originalName)
                : originalName;

            // Preserve dotfile names like ".gitignore" where GetFileNameWithoutExtension returns empty.
            if (!isDirectory && !options.IncludeExtension && string.IsNullOrEmpty(stem) && !string.IsNullOrEmpty(ext)) {
                stem = originalName;
                ext = string.Empty;
            }

            string working = stem;

            // 1. Find & Replace
            if (!string.IsNullOrEmpty(options.FindText)) {
                string replacement = options.ReplaceText ?? string.Empty;
                if (options.UseRegex) {
                    if (compiledRegex != null) {
                        try {
                            working = compiledRegex.Replace(working, replacement);
                        } catch {
                        }
                    }
                } else {
                    working = ReplaceLiteral(working, options.FindText, replacement, options.CaseSensitive);
                }
            }

            // 2. Case Transform
            switch (options.CaseMode) {
                case BatchRenameCaseMode.Lowercase:
                    working = working.ToLowerInvariant();
                    break;
                case BatchRenameCaseMode.Uppercase:
                    working = working.ToUpperInvariant();
                    break;
                case BatchRenameCaseMode.TitleCase:
                    working = CultureInfo.CurrentCulture.TextInfo.ToTitleCase(working.ToLower(CultureInfo.CurrentCulture));
                    break;
            }

            // 3. Prefix & Suffix
            if (!string.IsNullOrEmpty(options.Prefix)) {
                working = options.Prefix + working;
            }
            if (!string.IsNullOrEmpty(options.Suffix)) {
                working = working + options.Suffix;
            }

            // 4. Sequential Numbering
            if (options.NumberPlacement != BatchRenameNumberPlacement.None) {
                string formattedNum = seqNumber.ToString("D" + padDigits, CultureInfo.InvariantCulture);
                string sep = options.NumberSeparator ?? string.Empty;
                if (options.NumberPlacement == BatchRenameNumberPlacement.Prefix) {
                    working = formattedNum + sep + working;
                } else {
                    working = working + sep + formattedNum;
                }
            }

            return working + ext;
        }

        private static string ReplaceLiteral(string input, string find, string replace, bool caseSensitive) {
            if (string.IsNullOrEmpty(input) || string.IsNullOrEmpty(find)) {
                return input;
            }

            StringComparison comparison = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            int idx = input.IndexOf(find, comparison);
            if (idx < 0) return input;

            var sb = new System.Text.StringBuilder(input.Length);
            int start = 0;
            while (idx >= 0) {
                sb.Append(input, start, idx - start);
                sb.Append(replace);
                start = idx + find.Length;
                idx = input.IndexOf(find, start, comparison);
            }
            sb.Append(input, start, input.Length - start);
            return sb.ToString();
        }

        private static string NormalizePath(string path) {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            try {
                return Path.GetFullPath(path.Trim()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            } catch {
                return path.Trim();
            }
        }
    }
}
