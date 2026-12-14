using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WinFinder.Backend;

namespace WinFinder.Utilities {
    public enum FileUndoKind {
        RenameOrMove,
        CreatedItems
    }

    public sealed class FileUndoRecord {
        public FileUndoKind Kind { get; set; }
        public string Description { get; set; } = string.Empty;
        public List<Tuple<string, string>> PathPairs { get; set; } = new List<Tuple<string, string>>();
        public List<string> CreatedPaths { get; set; } = new List<string>();
    }

    /// <summary>
    /// Tracks reversible file manager operations (Rename, Batch Rename, Move, Copy, Duplicate,
    /// New Folder/File) to support Ctrl+Z Undo and Ctrl+Y Redo cleanly.
    /// </summary>
    public sealed class FileOperationUndoManager {
        public static FileOperationUndoManager Default { get; } = new FileOperationUndoManager();

        public event EventHandler HistoryChanged;

        private readonly object sync = new object();
        private readonly List<FileUndoRecord> undoStack = new List<FileUndoRecord>();
        private readonly Stack<FileUndoRecord> redoStack = new Stack<FileUndoRecord>();
        private readonly int maxEntries;

        public FileOperationUndoManager(int maxEntries = 50) {
            this.maxEntries = Math.Max(1, maxEntries);
        }

        public bool CanUndo {
            get { lock (sync) return undoStack.Count > 0; }
        }

        public bool CanRedo {
            get { lock (sync) return redoStack.Count > 0; }
        }

        public string PeekUndoDescription {
            get { lock (sync) return undoStack.Count > 0 ? undoStack[undoStack.Count - 1].Description : string.Empty; }
        }

        public string PeekRedoDescription {
            get { lock (sync) return redoStack.Count > 0 ? redoStack.Peek().Description : string.Empty; }
        }

        public void RecordRenameOrMove(IEnumerable<Tuple<string, string>> oldToNewPairs, string description) {
            var pairs = (oldToNewPairs ?? Enumerable.Empty<Tuple<string, string>>())
                .Where(p => p != null && !string.IsNullOrWhiteSpace(p.Item1) && !string.IsNullOrWhiteSpace(p.Item2))
                .ToList();
            if (pairs.Count == 0) return;

            Push(new FileUndoRecord {
                Kind = FileUndoKind.RenameOrMove,
                Description = description ?? string.Empty,
                PathPairs = pairs
            });
        }

        public void RecordCreatedItems(IEnumerable<string> createdPaths, string description) {
            var paths = (createdPaths ?? Enumerable.Empty<string>())
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .ToList();
            if (paths.Count == 0) return;

            Push(new FileUndoRecord {
                Kind = FileUndoKind.CreatedItems,
                Description = description ?? string.Empty,
                CreatedPaths = paths
            });
        }

        public void Clear() {
            lock (sync) {
                undoStack.Clear();
                redoStack.Clear();
            }
            HistoryChanged?.Invoke(this, EventArgs.Empty);
        }

        public FileOperationOutcome Undo(FileMetadataStore metadataStore = null) {
            FileUndoRecord record;
            lock (sync) {
                if (undoStack.Count == 0) {
                    return FileOperationOutcome.Fail(LocalizationStrings.ToastNothingToUndo);
                }
                int last = undoStack.Count - 1;
                record = undoStack[last];
                undoStack.RemoveAt(last);
            }

            FileOperationOutcome outcome;
            if (record.Kind == FileUndoKind.RenameOrMove) {
                var reversePairs = record.PathPairs
                    .Select(p => Tuple.Create(p.Item2, p.Item1))
                    .ToList();
                outcome = ExecuteTwoPhaseRelocate(reversePairs, metadataStore ?? FileMetadataStore.Default);
                if (outcome.Success) {
                    lock (sync) {
                        redoStack.Push(record);
                    }
                }
            } else {
                // Undo copy/duplicate/new by moving the created items safely to the Recycle Bin.
                outcome = FileOperationsService.DeleteItems(record.CreatedPaths, permanent: false);
            }

            HistoryChanged?.Invoke(this, EventArgs.Empty);
            return outcome.Success
                ? FileOperationOutcome.Ok(record.Description, outcome.AffectedPaths)
                : outcome;
        }

        public FileOperationOutcome Redo(FileMetadataStore metadataStore = null) {
            FileUndoRecord record;
            lock (sync) {
                if (redoStack.Count == 0) {
                    return FileOperationOutcome.Fail(LocalizationStrings.ToastNothingToRedo);
                }
                record = redoStack.Pop();
            }

            if (record.Kind != FileUndoKind.RenameOrMove) {
                HistoryChanged?.Invoke(this, EventArgs.Empty);
                return FileOperationOutcome.Fail(LocalizationStrings.ToastNothingToRedo);
            }

            FileOperationOutcome outcome = ExecuteTwoPhaseRelocate(record.PathPairs, metadataStore ?? FileMetadataStore.Default);
            if (outcome.Success) {
                lock (sync) {
                    undoStack.Add(record);
                }
            }

            HistoryChanged?.Invoke(this, EventArgs.Empty);
            return outcome.Success
                ? FileOperationOutcome.Ok(record.Description, outcome.AffectedPaths)
                : outcome;
        }

        private void Push(FileUndoRecord record) {
            lock (sync) {
                undoStack.Add(record);
                if (undoStack.Count > maxEntries) {
                    undoStack.RemoveAt(0);
                }
                redoStack.Clear();
            }
            HistoryChanged?.Invoke(this, EventArgs.Empty);
        }

        private static FileOperationOutcome ExecuteTwoPhaseRelocate(
            IReadOnlyList<Tuple<string, string>> fromToPairs,
            FileMetadataStore metadataStore) {
            var staged = new List<Tuple<string, string, string, bool>>();
            string firstError = null;

            foreach (var pair in fromToPairs) {
                string src = pair.Item1;
                string dst = pair.Item2;
                bool isDir = Directory.Exists(src);
                bool isFile = !isDir && File.Exists(src);
                if (!isDir && !isFile) {
                    firstError = firstError ?? $"Missing source: {Path.GetFileName(src)}";
                    continue;
                }

                try {
                    string srcParent = Path.GetDirectoryName(src.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    string dstParent = Path.GetDirectoryName(dst.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    if (!string.IsNullOrWhiteSpace(dstParent) && !Directory.Exists(dstParent)) {
                        Directory.CreateDirectory(dstParent);
                    }

                    bool sameRoot = string.Equals(Path.GetPathRoot(src), Path.GetPathRoot(dst), StringComparison.OrdinalIgnoreCase);
                    if (sameRoot) {
                        string tempPath = Path.Combine(srcParent, ".wf_undo_" + Guid.NewGuid().ToString("N"));
                        if (isDir) Directory.Move(src, tempPath);
                        else File.Move(src, tempPath);
                        staged.Add(Tuple.Create(src, tempPath, dst, isDir));
                    } else {
                        // Cross-volume move falls back directly to FileOperationsService.
                        var cross = FileOperationsService.CopyOrMoveItems(new[] { src }, dstParent, move: true);
                        if (!cross.Success && firstError == null) {
                            firstError = cross.Message;
                        }
                    }
                } catch (Exception ex) {
                    firstError = firstError ?? ex.Message;
                }
            }

            var movedTargets = new List<string>();
            foreach (var s in staged) {
                string originalSrc = s.Item1;
                string tempPath = s.Item2;
                string finalDst = s.Item3;
                bool isDir = s.Item4;
                try {
                    if (isDir) Directory.Move(tempPath, finalDst);
                    else File.Move(tempPath, finalDst);
                    movedTargets.Add(finalDst);
                    metadataStore?.NotifyPathRenamed(originalSrc, finalDst);
                } catch (Exception ex) {
                    firstError = firstError ?? ex.Message;
                    try {
                        if (isDir) Directory.Move(tempPath, originalSrc);
                        else File.Move(tempPath, originalSrc);
                    } catch {
                    }
                }
            }

            return firstError == null
                ? FileOperationOutcome.Ok(affectedPaths: movedTargets)
                : FileOperationOutcome.Fail(firstError);
        }
    }
}
