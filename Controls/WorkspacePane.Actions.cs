using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.IO.Path;
using WinFinder.Backend;
using WinFinder.Utilities;

namespace WinFinder.Controls {
    public partial class WorkspacePane {
        private MyStruct renamingItem;
        private int inlineRenameF2Stage;
        private bool isCommittingInlineRename;
        private MyStruct currentDropHoverItem;

        // Public File Operation Commands
        public void SelectAllItems() {
            BeginSelectionBatch();
            bool any = false;
            try {
                foreach (MyStruct item in ListInfo) {
                    if (!item.IsSelected) {
                        item.IsSelected = true;
                        any = true;
                    }
                }
            } finally {
                EndSelectionBatch(any);
            }
        }

        public void InvertSelection() {
            BeginSelectionBatch();
            try {
                foreach (MyStruct item in ListInfo) {
                    item.IsSelected = !item.IsSelected;
                }
            } finally {
                EndSelectionBatch(notifyIfChanged: true);
            }
        }

        public void SelectSameExtension(MyStruct referenceItem) {
            if (referenceItem == null) return;
            bool matchDir = referenceItem.IsDirectory;
            string ext = matchDir ? string.Empty : (referenceItem.X2 ?? string.Empty);

            BeginSelectionBatch();
            try {
                foreach (MyStruct item in ListInfo) {
                    item.IsSelected = matchDir
                        ? item.IsDirectory
                        : (!item.IsDirectory && string.Equals(item.X2, ext, StringComparison.OrdinalIgnoreCase));
                }
            } finally {
                EndSelectionBatch(notifyIfChanged: true);
            }
        }

        public void CopySelectedFileNames() {
            var selected = GetSelectedItems();
            if (selected.Count == 0) return;

            string text = string.Join(Environment.NewLine, selected.Select(i => i.X0).Where(n => !string.IsNullOrWhiteSpace(n)));
            if (string.IsNullOrWhiteSpace(text)) return;

            try {
                Clipboard.SetText(text);
                RaiseToast(LocalizationStrings.ToastFileNameCopied, isError: false);
            } catch (Exception ex) {
                RaiseToast(ex.Message, isError: true);
            }
        }

        public void DuplicateSelected() {
            var selected = GetSelectedItems();
            if (selected.Count == 0) return;

            string[] paths = selected.Select(GetItemFullPath).Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
            if (paths.Length == 0) return;

            string destDir = Path.GetDirectoryName(paths[0].TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? pwd;
            if (FileTransferRequested != null) {
                FileTransferRequested.Invoke(this, new TransferRequestEventArgs(paths, destDir, move: false, isDuplicate: true));
            } else {
                _ = ExecuteLocalTransferAsync(paths, destDir, move: false, isDuplicate: true);
            }
        }

        public async void CalculateFolderSizesAsync(IReadOnlyList<MyStruct> targetFolders = null) {
            var folders = (targetFolders ?? ListInfo.Where(i => i.IsDirectory).ToList())
                .Where(i => i != null && i.IsDirectory)
                .ToList();
            if (folders.Count == 0) return;

            long gen = System.Threading.Interlocked.Read(ref contentLoadGeneration);
            int calculated = 0;

            await Task.Run(() => {
                foreach (MyStruct folder in folders) {
                    if (gen != System.Threading.Interlocked.Read(ref contentLoadGeneration)) {
                        return;
                    }
                    string fullPath = GetItemFullPath(folder);
                    if (string.IsNullOrWhiteSpace(fullPath) || !Directory.Exists(fullPath)) continue;

                    long bytes = FileOperationsService.CalculateFolderSize(fullPath, System.Threading.CancellationToken.None, out _, out _);
                    calculated++;
                    Dispatcher.BeginInvoke(new Action(() => {
                        if (gen != System.Threading.Interlocked.Read(ref contentLoadGeneration)) return;
                        folder.X4 = bytes;
                        folder.SizeDisplay = FileOperationsService.FormatByteSize(bytes);
                        FileGroupingHelper.UpdateRelativeSizeBars(ListInfo);
                    }));
                }
            });

            if (gen == System.Threading.Interlocked.Read(ref contentLoadGeneration) && calculated > 0) {
                FileGroupingHelper.UpdateRelativeSizeBars(ListInfo);
                if (currentGroupMode == FileGroupMode.SizeBucket) {
                    ApplyGrouping();
                }
                if (currentSortProperty == nameof(MyStruct.X4)) {
                    ApplyNaturalSort(currentSortProperty, currentSortDirection);
                }
                RaiseToast(LocalizationStrings.ToastFolderSizesDone(calculated), isError: false);
            }
        }

        private async Task ExecuteLocalTransferAsync(string[] paths, string destination, bool move, bool isDuplicate = false) {
            FileOperationOutcome outcome = await Task.Run(() => FileOperationsService.CopyOrMoveItems(paths, destination, move));
            ClearCutMarks();
            if (outcome.Success) {
                if (move) {
                    FileOperationUndoManager.Default.RecordRenameOrMove(outcome.MovedPairs, LocalizationStrings.TransferMoving);
                } else {
                    FileOperationUndoManager.Default.RecordCreatedItems(outcome.AffectedPaths, isDuplicate ? LocalizationStrings.MenuDuplicate : LocalizationStrings.MenuCopy);
                }
                RaiseToast(isDuplicate ? LocalizationStrings.ToastDuplicated(outcome.AffectedPaths.Count) : LocalizationStrings.ToastPasted(outcome.AffectedPaths.Count, move), isError: false);
                RefreshDirectory();
            } else {
                RaiseToast(outcome.Message, isError: true);
                RefreshDirectory();
            }
        }

        public void CopySelected() {
            var selected = GetSelectedItems();
            if (selected.Count == 0) return;

            ClearCutMarks();
            string[] paths = selected.Select(GetItemFullPath).Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
            if (paths.Length == 0) return;

            FileOperationsService.SetClipboardFiles(paths, isCut: false);
            RaiseToast(LocalizationStrings.ToastCopied(paths.Length), isError: false);
        }

        public void CutSelected() {
            var selected = GetSelectedItems();
            if (selected.Count == 0) return;

            ClearCutMarks();
            string[] paths = selected.Select(GetItemFullPath).Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
            if (paths.Length == 0) return;

            FileOperationsService.SetClipboardFiles(paths, isCut: true);
            foreach (MyStruct item in selected) {
                item.IsCut = true;
            }
            RaiseToast(LocalizationStrings.ToastCut(paths.Length), isError: false);
        }

        public void PasteClipboard(string overrideDestination = null) {
            if ((IsSearchMode || IsTagCollectionMode) && string.IsNullOrWhiteSpace(overrideDestination)) {
                return;
            }

            string destination = string.IsNullOrWhiteSpace(overrideDestination) ? pwd : overrideDestination;
            if (string.IsNullOrWhiteSpace(destination) || !Directory.Exists(destination)) {
                return;
            }

            if (FileOperationsService.TryGetClipboardFiles(out string[] paths, out bool isCut) && paths.Length > 0) {
                ClearCutMarks();
                DispatchFileTransfer(paths, destination, move: isCut, fromCutClipboard: isCut);
                return;
            }

            // OneCommander Pro-style instant screenshot/image paste directly into current folder.
            if (FileOperationsService.HasClipboardImage()) {
                FileOperationOutcome imgOutcome = FileOperationsService.SaveClipboardImageAsPng(destination);
                if (imgOutcome.Success) {
                    string savedPath = imgOutcome.AffectedPaths.FirstOrDefault();
                    if (!string.IsNullOrWhiteSpace(savedPath)) {
                        FileOperationUndoManager.Default.RecordCreatedItems(new[] { savedPath }, LocalizationStrings.MenuPasteClipboardImage);
                        if (PathsEqual(destination, pwd)) {
                            SelectAndRevealPaths(new[] { savedPath }, startRenameFirst: false);
                        }
                    }
                    RaiseToast(LocalizationStrings.ToastClipboardImageSaved(imgOutcome.Message), isError: false);
                    RefreshDirectory();
                } else {
                    RaiseToast(imgOutcome.Message, isError: true);
                }
            }
        }

        public void PasteClipboardTextAsFile(string overrideDestination = null) {
            if ((IsSearchMode || IsTagCollectionMode) && string.IsNullOrWhiteSpace(overrideDestination)) {
                return;
            }

            string destination = string.IsNullOrWhiteSpace(overrideDestination) ? pwd : overrideDestination;
            if (string.IsNullOrWhiteSpace(destination) || !Directory.Exists(destination)) {
                return;
            }

            if (!FileOperationsService.HasClipboardText()) {
                return;
            }

            FileOperationOutcome outcome = FileOperationsService.SaveClipboardTextAsFile(destination);
            if (outcome.Success) {
                string savedPath = outcome.AffectedPaths.FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(savedPath)) {
                    FileOperationUndoManager.Default.RecordCreatedItems(new[] { savedPath }, LocalizationStrings.MenuPasteClipboardText);
                    if (PathsEqual(destination, pwd)) {
                        SelectAndRevealPaths(new[] { savedPath }, startRenameFirst: true);
                    }
                }
                RaiseToast(LocalizationStrings.ToastClipboardTextSaved(outcome.Message), isError: false);
                RefreshDirectory();
            } else {
                RaiseToast(outcome.Message, isError: true);
            }
        }

        private void DispatchFileTransfer(string[] paths, string destination, bool move, bool isDuplicate = false, bool fromCutClipboard = false) {
            if (paths == null || paths.Length == 0) return;
            if (FileTransferRequested != null) {
                FileTransferRequested.Invoke(this, new TransferRequestEventArgs(paths, destination, move: move, isDuplicate: isDuplicate, fromCutClipboard: fromCutClipboard));
            } else {
                _ = ExecuteLocalTransferAsync(paths, destination, move: move, isDuplicate: isDuplicate);
            }
        }

        public void CopySelectedPaths() {
            var selected = GetSelectedItems();
            string text = selected.Count > 0
                ? string.Join(Environment.NewLine, selected.Select(GetItemFullPath).Where(p => !string.IsNullOrWhiteSpace(p)))
                : pwd;

            if (string.IsNullOrWhiteSpace(text)) return;

            try {
                Clipboard.SetText(text);
                RaiseToast(LocalizationStrings.ToastPathCopied, isError: false);
            } catch (Exception ex) {
                RaiseToast(ex.Message, isError: true);
            }
        }

        public void CreateNewFolder() {
            if (IsSearchMode || IsTagCollectionMode || string.IsNullOrWhiteSpace(pwd) || !Directory.Exists(pwd)) {
                return;
            }

            FileOperationOutcome outcome = FileOperationsService.CreateNewFolder(pwd, LocalizationStrings.DefaultNewFolderName);
            if (!outcome.Success) {
                RaiseToast(outcome.Message, isError: true);
                return;
            }

            string createdPath = outcome.AffectedPaths.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(createdPath)) {
                FileOperationUndoManager.Default.RecordCreatedItems(new[] { createdPath }, LocalizationStrings.MenuNewFolder);
                SelectAndRevealPaths(new[] { createdPath }, startRenameFirst: true);
            }
            RaiseToast(LocalizationStrings.ToastCreated(outcome.Message), isError: false);
            RefreshDirectory();
        }

        public void CreateNewTextFile() {
            CreateNewFileWithTemplate(LocalizationStrings.DefaultNewFileName, LocalizationStrings.MenuNewTextFile);
        }

        public void CreateNewMarkdownFile() {
            CreateNewFileWithTemplate(LocalizationStrings.DefaultNewMarkdownName, LocalizationStrings.MenuNewMarkdownFile);
        }

        public void CreateNewCustomFile() {
            if (IsSearchMode || IsTagCollectionMode || string.IsNullOrWhiteSpace(pwd) || !Directory.Exists(pwd)) {
                return;
            }

            Window owner = Window.GetWindow(this);
            string name = ThemedDialog.ShowTextPrompt(owner, palette, LocalizationStrings.MenuNewCustomFile, LocalizationStrings.NewCustomFilePrompt, "untitled.txt");
            if (string.IsNullOrWhiteSpace(name)) return;

            CreateNewFileWithTemplate(name, LocalizationStrings.MenuNewCustomFile, startInlineRename: false);
        }

        private void CreateNewFileWithTemplate(string defaultFileName, string undoLabel, bool startInlineRename = true) {
            if (IsSearchMode || IsTagCollectionMode || string.IsNullOrWhiteSpace(pwd) || !Directory.Exists(pwd)) {
                return;
            }

            FileOperationOutcome outcome = FileOperationsService.CreateNewFile(pwd, defaultFileName);
            if (!outcome.Success) {
                RaiseToast(outcome.Message, isError: true);
                return;
            }

            string createdPath = outcome.AffectedPaths.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(createdPath)) {
                FileOperationUndoManager.Default.RecordCreatedItems(new[] { createdPath }, undoLabel);
                SelectAndRevealPaths(new[] { createdPath }, startRenameFirst: startInlineRename);
            }
            RaiseToast(LocalizationStrings.ToastCreated(outcome.Message), isError: false);
            RefreshDirectory();
        }

        public void RenameSelected() {
            var selected = GetSelectedItems();
            if (selected.Count == 0) return;

            if (selected.Count > 1) {
                BatchRenameSelected();
                return;
            }

            BeginInlineRename(selected[0]);
        }

        // Inline Rename Engine (F2 cycles stem -> full -> ext; Tab / Shift+Tab jumps to next/prev item)
        public void BeginInlineRename(MyStruct item) {
            if (item == null || !ListInfo.Contains(item)) return;

            if (ViewMode == PaneViewMode.Columns) {
                RenameItemWithModalDialog(item);
                return;
            }

            if (renamingItem != null && renamingItem != item) {
                CommitInlineRename(selectNextDelta: 0);
            }

            BeginSelectionBatch();
            try {
                foreach (MyStruct other in ListInfo) {
                    other.IsSelected = other == item;
                }
            } finally {
                EndSelectionBatch(notifyIfChanged: true);
            }

            ListView activeLv = GetActiveListView();
            activeLv?.ScrollIntoView(item);

            renamingItem = item;
            inlineRenameF2Stage = 0;
            item.RenameText = item.X0 ?? string.Empty;
            item.IsRenaming = true;
        }

        private void RenameItemWithModalDialog(MyStruct item) {
            string fullPath = GetItemFullPath(item);
            if (string.IsNullOrWhiteSpace(fullPath)) return;

            Window owner = Window.GetWindow(this);
            string newName = ThemedDialog.ShowRenameDialog(owner, palette, item.X0, item.IsDirectory);
            if (string.IsNullOrWhiteSpace(newName) || string.Equals(newName, item.X0, StringComparison.Ordinal)) {
                return;
            }

            FileOperationOutcome outcome = FileOperationsService.RenameItem(fullPath, newName);
            if (outcome.Success) {
                string targetPath = outcome.AffectedPaths.FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(targetPath)) {
                    FileOperationUndoManager.Default.RecordRenameOrMove(
                        new[] { Tuple.Create(fullPath, targetPath) },
                        $"{LocalizationStrings.MenuRename} ({item.X0} → {outcome.Message})");
                    SelectAndRevealPaths(new[] { targetPath });
                }
                RaiseToast(LocalizationStrings.ToastRenamed(outcome.Message), isError: false);
                RefreshDirectory();
            } else {
                RaiseToast(outcome.Message, isError: true);
            }
        }

        public void CancelInlineRename() {
            if (renamingItem == null) return;
            MyStruct item = renamingItem;
            isCommittingInlineRename = true;
            try {
                renamingItem = null;
                item.IsRenaming = false;
                item.RenameText = item.X0 ?? string.Empty;
            } finally {
                isCommittingInlineRename = false;
            }
            FocusListItemContainer(GetActiveListView(), item);
        }

        private void CommitInlineRename(int selectNextDelta) {
            if (renamingItem == null || isCommittingInlineRename) return;

            MyStruct item = renamingItem;
            string originalName = item.X0 ?? string.Empty;
            string draftName = (item.RenameText ?? string.Empty).Trim();
            string oldPath = GetItemFullPath(item);

            MyStruct nextItemToRename = null;
            if (selectNextDelta != 0) {
                ListView activeLv = GetActiveListView();
                if (activeLv != null && activeLv.Items.Count > 1) {
                    int idx = activeLv.Items.IndexOf(item);
                    if (idx >= 0) {
                        int nextIdx = (idx + selectNextDelta + activeLv.Items.Count) % activeLv.Items.Count;
                        nextItemToRename = activeLv.Items[nextIdx] as MyStruct;
                    }
                }
            }

            isCommittingInlineRename = true;
            try {
                renamingItem = null;
                item.IsRenaming = false;
            } finally {
                isCommittingInlineRename = false;
            }

            if (!string.IsNullOrEmpty(draftName) && !string.Equals(draftName, originalName, StringComparison.Ordinal)) {
                FileOperationOutcome outcome = FileOperationsService.RenameItem(oldPath, draftName);
                if (outcome.Success) {
                    string targetPath = outcome.AffectedPaths.FirstOrDefault() ?? oldPath;
                    item.X0 = outcome.Message;
                    item.FullPath = targetPath;
                    if (!item.IsDirectory) {
                        string ext = Path.GetExtension(outcome.Message).TrimStart('.');
                        item.X2 = string.IsNullOrEmpty(ext) ? LocalizationStrings.FileType : ext.ToUpperInvariant();
                    } else {
                        item.S0 = FolderIconFactory.GetFolderIcon(targetPath, item.TagColor);
                    }

                    FileOperationUndoManager.Default.RecordRenameOrMove(
                        new[] { Tuple.Create(oldPath, targetPath) },
                        $"{LocalizationStrings.MenuRename} ({originalName} → {outcome.Message})");
                    RaiseToast(LocalizationStrings.ToastRenamed(outcome.Message), isError: false);

                    if (nextItemToRename == null) {
                        SelectAndRevealPaths(new[] { targetPath });
                        RefreshDirectory();
                    }
                } else {
                    item.RenameText = originalName;
                    RaiseToast(outcome.Message, isError: true);
                }
            }

            if (nextItemToRename != null && nextItemToRename != item) {
                BeginInlineRename(nextItemToRename);
            } else {
                FocusListItemContainer(GetActiveListView(), item);
            }
        }

        private void InlineRenameBox_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) {
            if (!(sender is TextBox tb) || !tb.IsVisible) return;
            if (!(tb.DataContext is MyStruct item) || item != renamingItem) return;

            Dispatcher.BeginInvoke(new Action(() => {
                if (renamingItem != item || !tb.IsVisible) return;
                tb.Focus();
                Keyboard.Focus(tb);
                Tuple<int, int> range = FileOperationsService.ComputeRenameSelectionRange(tb.Text ?? string.Empty, item.IsDirectory, 0);
                tb.Select(range.Item1, range.Item2);
            }), System.Windows.Threading.DispatcherPriority.Input);
        }

        private void InlineRenameBox_PreviewKeyDown(object sender, KeyEventArgs e) {
            if (!(sender is TextBox tb) || renamingItem == null) return;

            if (e.Key == Key.Enter) {
                e.Handled = true;
                CommitInlineRename(selectNextDelta: 0);
            } else if (e.Key == Key.Escape) {
                e.Handled = true;
                CancelInlineRename();
            } else if (e.Key == Key.F2) {
                e.Handled = true;
                inlineRenameF2Stage = (inlineRenameF2Stage + 1) % 3;
                Tuple<int, int> range = FileOperationsService.ComputeRenameSelectionRange(tb.Text ?? string.Empty, renamingItem.IsDirectory, inlineRenameF2Stage);
                tb.Select(range.Item1, range.Item2);
            } else if (e.Key == Key.Tab) {
                e.Handled = true;
                int delta = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1;
                CommitInlineRename(selectNextDelta: delta);
            }
        }

        private void InlineRenameBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) {
            if (isCommittingInlineRename || renamingItem == null) return;
            if (sender is TextBox tb && tb.DataContext == renamingItem) {
                CommitInlineRename(selectNextDelta: 0);
            }
        }

        public async void BatchRenameSelected(IReadOnlyList<MyStruct> explicitItems = null) {
            var items = explicitItems ?? GetSelectedItems();
            if (items.Count == 0) {
                items = ListInfo.ToList();
            }
            if (items.Count == 0) return;

            string[] paths = items.Select(GetItemFullPath).Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
            if (paths.Length == 0) return;

            Window owner = Window.GetWindow(this);
            var dialog = new BatchRenameDialog(owner, palette, paths);
            if (dialog.ShowDialog() != true || dialog.AcceptedPlan == null) {
                return;
            }

            var plan = dialog.AcceptedPlan;
            BatchRenameExecutionResult result = await Task.Run(() =>
                BatchRenameEngine.Execute(plan, FileMetadataStore.Default));

            if (result.Success) {
                var pairs = plan
                    .Where(p => p.IsChanged && !p.HasConflict)
                    .Select(p => Tuple.Create(p.OriginalPath, p.TargetPath))
                    .ToList();
                FileOperationUndoManager.Default.RecordRenameOrMove(pairs, $"{LocalizationStrings.BatchRenameTitle} ({result.RenamedCount})");
                RaiseToast(LocalizationStrings.ToastBatchRenamed(result.RenamedCount), isError: false);
            } else {
                RaiseToast(result.FirstError, isError: true);
            }
            RefreshDirectory();
        }

        public async void CompressItemsToZip(IReadOnlyList<MyStruct> items) {
            if (items == null || items.Count == 0) return;
            string[] paths = items.Select(GetItemFullPath).Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
            if (paths.Length == 0) return;

            string destDir = Path.GetDirectoryName(paths[0]) ?? pwd;
            FileOperationOutcome outcome = await Task.Run(() => FileOperationsService.CompressToZip(paths, destDir));
            if (outcome.Success) {
                RaiseToast(LocalizationStrings.ToastCompressed(outcome.Message), isError: false);
                RefreshDirectory();
            } else {
                RaiseToast(outcome.Message, isError: true);
            }
        }

        public async void ExtractZipItem(string zipPath, bool createSubfolder) {
            if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath)) return;
            string destDir = Path.GetDirectoryName(zipPath) ?? pwd;
            FileOperationOutcome outcome = await Task.Run(() => FileOperationsService.ExtractZip(zipPath, destDir, createSubfolder));
            if (outcome.Success) {
                RaiseToast(LocalizationStrings.ToastExtracted(outcome.Message), isError: false);
                RefreshDirectory();
            } else {
                RaiseToast(outcome.Message, isError: true);
            }
        }

        public void CreateHardLinkForItem(string filePath) {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return;
            string destDir = Path.GetDirectoryName(filePath) ?? pwd;
            FileOperationOutcome outcome = FileOperationsService.CreateHardLink(filePath, destDir);
            if (outcome.Success) {
                RaiseToast(LocalizationStrings.ToastHardLinkCreated(outcome.Message), isError: false);
                RefreshDirectory();
            } else {
                RaiseToast(outcome.Message, isError: true);
            }
        }

        public async void DeleteSelected(bool permanent) {
            var selected = GetSelectedItems();
            if (selected.Count == 0) return;

            string[] paths = selected.Select(GetItemFullPath).Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
            if (paths.Length == 0) return;

            Window owner = Window.GetWindow(this);
            string title = permanent ? LocalizationStrings.PermanentDeleteConfirmTitle : LocalizationStrings.DeleteConfirmTitle;
            string message = LocalizationStrings.DeleteConfirmMessage(paths.Length, selected[0].X0, permanent);
            string confirmBtn = permanent ? LocalizationStrings.MenuPermanentDelete : LocalizationStrings.MenuDelete;

            if (!ThemedDialog.ShowConfirmDialog(owner, palette, title, message, confirmBtn, isDanger: true)) {
                return;
            }

            FileOperationOutcome outcome = await Task.Run(() => FileOperationsService.DeleteItems(paths, permanent));
            if (outcome.Success) {
                RaiseToast(LocalizationStrings.ToastDeleted(outcome.AffectedPaths.Count, permanent), isError: false);
                RefreshDirectory();
            } else {
                RaiseToast(outcome.Message, isError: true);
                RefreshDirectory();
            }
        }

        public void ApplyColorTag(IReadOnlyList<MyStruct> items, FileTagColor tag) {
            if (items == null || items.Count == 0) return;
            string[] paths = items.Select(GetItemFullPath).Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
            if (paths.Length == 0) return;

            FileMetadataStore.Default.SetTags(paths, tag);
            foreach (MyStruct item in items) {
                item.TagColor = tag;
                if (item.IsDirectory) {
                    item.S0 = FolderIconFactory.GetFolderIcon(GetItemFullPath(item), tag);
                }
            }
            if (currentGroupMode == FileGroupMode.TagColor) {
                ApplyGrouping();
            }
            RaiseToast(LocalizationStrings.ToastTagged(FileTagPalette.GetDisplayName(tag), paths.Length), isError: false);
        }

        public void AddSelectedToBasket() {
            var selected = GetSelectedItems();
            if (selected.Count == 0) return;
            string[] paths = selected.Select(GetItemFullPath).Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
            if (paths.Length > 0) {
                AddToBasketRequested?.Invoke(this, paths);
            }
        }

        private void ClearCutMarks() {
            foreach (MyStruct item in ListInfo) {
                if (item.IsCut) {
                    item.IsCut = false;
                }
            }
        }

        private string typeAheadBuffer = string.Empty;
        private System.Windows.Threading.DispatcherTimer typeAheadResetTimer;

        // Type-Ahead Quick Jump (Finder / Directory Opus style: type letters directly in file list)
        private void WorkspacePane_PreviewTextInput(object sender, TextCompositionEventArgs e) {
            if (isPathEditing || Keyboard.FocusedElement is TextBox || Keyboard.Modifiers != ModifierKeys.None && Keyboard.Modifiers != ModifierKeys.Shift) {
                return;
            }
            if (MillerColumnsHost != null && MillerColumnsHost.Visibility == Visibility.Visible) {
                return;
            }
            string ch = e.Text;
            if (string.IsNullOrEmpty(ch) || ch.Length != 1 || char.IsControl(ch[0]) || ch[0] == '/' || ch[0] == ' ') {
                return;
            }

            if (typeAheadResetTimer == null) {
                typeAheadResetTimer = new System.Windows.Threading.DispatcherTimer {
                    Interval = TimeSpan.FromMilliseconds(1100)
                };
                typeAheadResetTimer.Tick += (_, __) => {
                    typeAheadResetTimer.Stop();
                    typeAheadBuffer = string.Empty;
                    if (TypeAheadPill != null) TypeAheadPill.Visibility = Visibility.Collapsed;
                };
            }

            typeAheadBuffer += ch;
            typeAheadResetTimer.Stop();
            typeAheadResetTimer.Start();

            if (TypeAheadText != null && TypeAheadPill != null) {
                TypeAheadText.Text = "↳ " + typeAheadBuffer;
                TypeAheadPill.Visibility = Visibility.Visible;
            }

            MyStruct match = FileGroupingHelper.FindTypeAheadMatch(ListInfo, typeAheadBuffer);
            if (match != null) {
                BeginSelectionBatch();
                try {
                    foreach (MyStruct item in ListInfo) {
                        item.IsSelected = item == match;
                    }
                } finally {
                    EndSelectionBatch(notifyIfChanged: true);
                }
                EnsureSelectedItemsVisible(GetActiveListView());
            }
        }

        // Keyboard Shortcuts within WorkspacePane
        private void WorkspacePane_PreviewKeyDown(object sender, KeyEventArgs e) {
            if (isPathEditing || Keyboard.FocusedElement is TextBox) {
                return;
            }

            ModifierKeys mods = Keyboard.Modifiers;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;

            // Tabs
            if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.T) {
                e.Handled = true;
                ReopenLastClosedTab();
                return;
            }

            if (mods == ModifierKeys.Control && key == Key.T) {
                e.Handled = true;
                OpenNewTab();
                return;
            }

            if (mods == ModifierKeys.Control && key == Key.W) {
                e.Handled = true;
                CloseActiveTab();
                return;
            }

            if (mods == ModifierKeys.Alt && key >= Key.D1 && key <= Key.D9) {
                e.Handled = true;
                SwitchToTabIndex((key - Key.D1) + 1);
                return;
            }

            if ((mods == ModifierKeys.Control || mods == (ModifierKeys.Control | ModifierKeys.Shift)) && key == Key.Tab) {
                e.Handled = true;
                SwitchTabRelative((mods & ModifierKeys.Shift) != 0 ? -1 : 1);
                return;
            }

            if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.V) {
                e.Handled = true;
                PasteClipboardTextAsFile();
                return;
            }

            // Flat View
            if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.F) {
                e.Handled = true;
                ToggleFlatView();
                return;
            }

            // Batch Rename
            if (mods == ModifierKeys.Control && key == Key.M) {
                e.Handled = true;
                BatchRenameSelected();
                return;
            }

            // Duplicate (Ctrl+D, macOS Finder style)
            if (mods == ModifierKeys.Control && key == Key.D) {
                e.Handled = true;
                DuplicateSelected();
                return;
            }

            // Add selected items to Drop Basket (Ctrl+B, OneCommander Pro style)
            if (mods == ModifierKeys.Control && key == Key.B) {
                e.Handled = true;
                AddSelectedToBasket();
                return;
            }

            // Invert Selection (Ctrl+Shift+I)
            if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.I) {
                e.Handled = true;
                InvertSelection();
                return;
            }

            // Instant Quick Filter (/)
            if (mods == ModifierKeys.None && (key == Key.OemQuestion || key == Key.Divide)) {
                e.Handled = true;
                OpenQuickFilter();
                return;
            }

            if (key == Key.Enter && mods == ModifierKeys.Alt) {
                e.Handled = true;
                var selected = GetSelectedItems();
                string target = selected.Count == 1 ? GetItemFullPath(selected[0]) : pwd;
                if (!string.IsNullOrWhiteSpace(target)) {
                    ExplorerBackend.Default.ExecuteAction(new ExplorerActionRequest(ExplorerActionKind.ShowProperties, target));
                }
                return;
            }

            if (key == Key.Enter && mods == ModifierKeys.Control) {
                var selected = GetSelectedItems();
                if (selected.Count == 1) {
                    e.Handled = true;
                    MyStruct item = selected[0];
                    string itemPath = GetItemFullPath(item);
                    if (IsSearchMode || IsFlatViewMode || IsTagCollectionMode) {
                        NavigateToAndSelectFile(itemPath);
                    } else if (item.IsDirectory && Directory.Exists(itemPath)) {
                        OpenNewTab(itemPath, activate: true);
                    }
                }
                return;
            }

            if (key == Key.Enter && mods == ModifierKeys.None) {
                var selected = GetSelectedItems();
                if (selected.Count > 0) {
                    e.Handled = true;
                    if (selected.Count == 1) {
                        ActivateItem(selected[0]);
                    } else {
                        foreach (MyStruct item in selected.Where(i => !i.IsDirectory)) {
                            ActivateItem(item);
                        }
                    }
                }
                return;
            }

            if (key == Key.Back && mods == ModifierKeys.None) {
                e.Handled = true;
                NavigateUp();
                return;
            }

            if (key == Key.F2 && mods == ModifierKeys.None) {
                e.Handled = true;
                RenameSelected();
                return;
            }

            if (key == Key.Delete && (mods == ModifierKeys.None || mods == ModifierKeys.Shift)) {
                e.Handled = true;
                DeleteSelected(permanent: mods == ModifierKeys.Shift);
                return;
            }

            if (mods == ModifierKeys.Control && key == Key.C) {
                e.Handled = true;
                CopySelected();
                return;
            }

            if (mods == ModifierKeys.Control && key == Key.X) {
                e.Handled = true;
                CutSelected();
                return;
            }

            if (mods == ModifierKeys.Control && key == Key.V) {
                e.Handled = true;
                PasteClipboard();
                return;
            }

            if (mods == ModifierKeys.Control && key == Key.A) {
                e.Handled = true;
                SelectAllItems();
                return;
            }

            if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.C) {
                e.Handled = true;
                CopySelectedPaths();
                return;
            }

            if (key == Key.Escape && mods == ModifierKeys.None) {
                if (QuickFilterContainer != null && QuickFilterContainer.Visibility == Visibility.Visible) {
                    CloseQuickFilter(clearFilter: true);
                    e.Handled = true;
                    return;
                }
                if (isSublistExist != null) {
                    CloseInlineBreadcrumbPopup();
                    e.Handled = true;
                    return;
                }
                if (IsFlatViewMode) {
                    ExitFlatView();
                    e.Handled = true;
                    return;
                }
                if (IsTagCollectionMode) {
                    ExitTagCollection();
                    e.Handled = true;
                    return;
                }
                if (SelectedCount > 0) {
                    ClearSelection();
                    e.Handled = true;
                }
            }
        }

        // Right-Click Context Menus
        private void ContentArea_MouseRightButtonUp(object sender, MouseButtonEventArgs e) {
            PaneActivated?.Invoke(this, EventArgs.Empty);
            CloseInlineBreadcrumbPopup();

            if (MillerColumnsHost != null && MillerColumnsHost.Visibility == Visibility.Visible) {
                return;
            }

            DependencyObject source = e.OriginalSource as DependencyObject;
            if (IsChromeOrHeaderHit(source)) {
                return;
            }

            ListViewItem hitItem = FindAncestor<ListViewItem>(source);
            ContextMenu menu;

            if (hitItem != null && hitItem.DataContext is MyStruct clickedItem) {
                if (!clickedItem.IsSelected) {
                    BeginSelectionBatch();
                    try {
                        foreach (MyStruct other in ListInfo) {
                            if (other != clickedItem && other.IsSelected) {
                                other.IsSelected = false;
                            }
                        }
                        clickedItem.IsSelected = true;
                    } finally {
                        EndSelectionBatch(notifyIfChanged: true);
                    }
                }
                menu = BuildItemContextMenu(GetSelectedItems());
            } else {
                menu = BuildDirectoryContextMenu();
            }

            if (menu != null) {
                menu.PlacementTarget = ContentArea;
                menu.IsOpen = true;
                e.Handled = true;
            }
        }

        private ContextMenu BuildItemContextMenu(IReadOnlyList<MyStruct> selected) {
            if (selected == null || selected.Count == 0) {
                return BuildDirectoryContextMenu();
            }

            bool isSingle = selected.Count == 1;
            MyStruct primary = selected[0];
            string primaryPath = GetItemFullPath(primary);
            string[] allPaths = selected.Select(GetItemFullPath).Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();

            var menu = new ContextMenu();

            // 1. Primary navigation / opening actions
            menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuOpen, "Enter", () => {
                if (isSingle) {
                    ActivateItem(primary);
                } else {
                    foreach (MyStruct item in selected.Where(i => !i.IsDirectory)) {
                        ActivateItem(item);
                    }
                }
            }));

            if (isSingle && !primary.IsDirectory) {
                menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuOpenWith, null, () => {
                    var res = FileOperationsService.OpenWithDialog(primaryPath);
                    if (!res.Success) RaiseToast(res.Error, isError: true);
                }));
            }

            if (isSingle && primary.IsDirectory) {
                menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuOpenInNewTab, null, () => OpenNewTab(primaryPath)));
                menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuOpenInOtherPane, null, () => OpenInOtherPaneRequested?.Invoke(this, primaryPath)));
            }

            if (isSingle && (IsSearchMode || IsFlatViewMode || IsTagCollectionMode) && !string.IsNullOrWhiteSpace(primaryPath)) {
                menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuOpenContainingFolder, null, () => NavigateToAndSelectFile(primaryPath)));
            }

            menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuQuickLook, "Space", () => QuickLookRequested?.Invoke(this, EventArgs.Empty)));

            menu.Items.Add(new Separator());

            // 2. Core daily file operations
            menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuCut, "Ctrl+X", CutSelected));
            menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuCopy, "Ctrl+C", CopySelected));
            if (isSingle && primary.IsDirectory && (FileOperationsService.HasClipboardFiles() || FileOperationsService.HasClipboardImage())) {
                menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuPaste, "Ctrl+V", () => PasteClipboard(primaryPath)));
            }
            menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuDuplicate, "Ctrl+D", DuplicateSelected));
            menu.Items.Add(CreateMenuItem(
                isSingle ? LocalizationStrings.MenuRename : LocalizationStrings.MenuBatchRename,
                isSingle ? "F2" : "Ctrl+M",
                RenameSelected));
            menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuCopyPath, "Ctrl+Shift+C", CopySelectedPaths));

            menu.Items.Add(new Separator());

            // 3. Color Tags & Organize/Transfer submenu (keeps top-level concise & scannable)
            var tagsMenu = new MenuItem { Header = LocalizationStrings.MenuColorTags };
            foreach (FileTagColor color in FileTagPalette.AllColors) {
                FileTagColor captured = color;
                var dot = new Ellipse {
                    Width = 9,
                    Height = 9,
                    Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(FileTagPalette.GetHex(color)))
                };
                var tagItem = new MenuItem {
                    Header = FileTagPalette.GetDisplayName(color),
                    Icon = dot,
                    IsChecked = isSingle && primary.TagColor == color
                };
                tagItem.Click += (_, __) => ApplyColorTag(selected, captured);
                tagsMenu.Items.Add(tagItem);
            }
            tagsMenu.Items.Add(new Separator());
            tagsMenu.Items.Add(CreateMenuItem(LocalizationStrings.TagNone, null, () => ApplyColorTag(selected, FileTagColor.None)));
            menu.Items.Add(tagsMenu);

            var moreMenu = new MenuItem { Header = LocalizationStrings.MenuMoreActions };
            moreMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuCopyToOtherPane, null, () =>
                TransferToOtherPaneRequested?.Invoke(this, new TransferToPaneEventArgs(allPaths, move: false))));
            moreMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuMoveToOtherPane, null, () =>
                TransferToOtherPaneRequested?.Invoke(this, new TransferToPaneEventArgs(allPaths, move: true))));
            moreMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuAddToBasket, "Ctrl+B", () =>
                AddToBasketRequested?.Invoke(this, allPaths)));
            moreMenu.Items.Add(new Separator());

            if (isSingle && primary.IsDirectory) {
                moreMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuPinToSidebar, null, () => PinFolderRequested?.Invoke(this, primaryPath)));
                moreMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuCalculateFolderSizes, null, () => CalculateFolderSizesAsync(new[] { primary })));
            }
            if (isSingle) {
                moreMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuBatchRename, "Ctrl+M", () => BatchRenameSelected(selected)));
                moreMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuSelectSameExt, null, () => SelectSameExtension(primary)));
            }
            moreMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuCopyFileName, null, CopySelectedFileNames));

            string[] supportedImages = allPaths.Where(ImageBatchConverter.IsSupportedImage).ToArray();
            if (supportedImages.Length > 0) {
                moreMenu.Items.Add(new Separator());
                moreMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuConvertImages, null, () =>
                    ConvertImagesRequested?.Invoke(this, supportedImages)));
            }

            moreMenu.Items.Add(new Separator());
            moreMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuCompressZip, null, () => CompressItemsToZip(selected)));
            if (isSingle && !primary.IsDirectory && string.Equals(Path.GetExtension(primaryPath), ".zip", StringComparison.OrdinalIgnoreCase)) {
                moreMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuExtractHere, null, () => ExtractZipItem(primaryPath, createSubfolder: false)));
                moreMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuExtractToFolder, null, () => ExtractZipItem(primaryPath, createSubfolder: true)));
            }
            if (isSingle && !primary.IsDirectory) {
                moreMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuCreateHardLink, null, () => CreateHardLinkForItem(primaryPath)));
            }
            if (isSingle) {
                moreMenu.Items.Add(new Separator());
                moreMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuRevealInExplorer, null, () => {
                    var res = ExplorerBackend.Default.ExecuteAction(new ExplorerActionRequest(ExplorerActionKind.OpenContainingFolder, primaryPath));
                    if (!res.Success) RaiseToast(res.Error, isError: true);
                }));
            }
            menu.Items.Add(moreMenu);

            // Surface instant ZIP extract at top-level for .zip files since it's high-frequency
            if (isSingle && !primary.IsDirectory && string.Equals(Path.GetExtension(primaryPath), ".zip", StringComparison.OrdinalIgnoreCase)) {
                menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuExtractToFolder, null, () => ExtractZipItem(primaryPath, createSubfolder: true)));
            }

            menu.Items.Add(new Separator());

            // 4. Delete
            menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuDelete, "Del", () => DeleteSelected(permanent: false)));
            var permDeleteItem = CreateMenuItem(LocalizationStrings.MenuPermanentDelete, "Shift+Del", () => DeleteSelected(permanent: true));
            permDeleteItem.Foreground = palette.DangerText;
            menu.Items.Add(permDeleteItem);

            if (isSingle) {
                menu.Items.Add(new Separator());
                menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuOpenInTerminal, null, () => {
                    var res = ExplorerBackend.Default.ExecuteAction(new ExplorerActionRequest(ExplorerActionKind.OpenInTerminal, primaryPath));
                    if (!res.Success) RaiseToast(res.Error, isError: true);
                }));
                menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuProperties, "Alt+Enter", () => {
                    var res = ExplorerBackend.Default.ExecuteAction(new ExplorerActionRequest(ExplorerActionKind.ShowProperties, primaryPath));
                    if (!res.Success) RaiseToast(res.Error, isError: true);
                }));
            }

            return menu;
        }

        private ContextMenu BuildDirectoryContextMenu() {
            var menu = new ContextMenu();

            if (!IsSearchMode && !IsTagCollectionMode) {
                var newMenu = new MenuItem { Header = LocalizationStrings.MenuNewSubmenu };
                newMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuNewFolder, "Ctrl+Shift+N", CreateNewFolder));
                newMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuNewTextFile, null, CreateNewTextFile));
                newMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuNewMarkdownFile, null, CreateNewMarkdownFile));
                newMenu.Items.Add(new Separator());
                newMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuNewCustomFile, null, CreateNewCustomFile));
                menu.Items.Add(newMenu);

                bool hasFiles = FileOperationsService.HasClipboardFiles();
                bool hasImage = !hasFiles && FileOperationsService.HasClipboardImage();
                MenuItem pasteItem = CreateMenuItem(
                    hasImage ? LocalizationStrings.MenuPasteClipboardImage : LocalizationStrings.MenuPaste,
                    "Ctrl+V",
                    () => PasteClipboard());
                pasteItem.IsEnabled = hasFiles || hasImage;
                menu.Items.Add(pasteItem);

                if (FileOperationsService.HasClipboardText()) {
                    menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuPasteClipboardText, "Ctrl+Shift+V", () => PasteClipboardTextAsFile()));
                }

                menu.Items.Add(new Separator());
            }

            // Sort / Group / View Submenus
            var sortMenu = new MenuItem { Header = LocalizationStrings.MenuSortBy };
            sortMenu.Items.Add(CreateCheckableMenuItem(LocalizationStrings.ColumnNameHeader, currentSortProperty == nameof(MyStruct.X0), () => SortBy(nameof(MyStruct.X0), currentSortDirection)));
            sortMenu.Items.Add(CreateCheckableMenuItem(LocalizationStrings.ColumnDateHeader, currentSortProperty == nameof(MyStruct.X1), () => SortBy(nameof(MyStruct.X1), currentSortDirection)));
            sortMenu.Items.Add(CreateCheckableMenuItem(LocalizationStrings.ColumnTypeHeader, currentSortProperty == nameof(MyStruct.X2), () => SortBy(nameof(MyStruct.X2), currentSortDirection)));
            sortMenu.Items.Add(CreateCheckableMenuItem(LocalizationStrings.ColumnSizeHeader, currentSortProperty == nameof(MyStruct.X4), () => SortBy(nameof(MyStruct.X4), currentSortDirection)));
            sortMenu.Items.Add(new Separator());
            sortMenu.Items.Add(CreateCheckableMenuItem(LocalizationStrings.MenuAscending, currentSortDirection == ListSortDirection.Ascending, () => SortBy(currentSortProperty, ListSortDirection.Ascending)));
            sortMenu.Items.Add(CreateCheckableMenuItem(LocalizationStrings.MenuDescending, currentSortDirection == ListSortDirection.Descending, () => SortBy(currentSortProperty, ListSortDirection.Descending)));
            menu.Items.Add(sortMenu);

            var groupMenu = new MenuItem { Header = LocalizationStrings.MenuGroupBy };
            groupMenu.Items.Add(CreateCheckableMenuItem(LocalizationStrings.GroupNone, currentGroupMode == FileGroupMode.None, () => SetGroupMode(FileGroupMode.None)));
            groupMenu.Items.Add(CreateCheckableMenuItem(LocalizationStrings.GroupByKind, currentGroupMode == FileGroupMode.Kind, () => SetGroupMode(FileGroupMode.Kind)));
            groupMenu.Items.Add(CreateCheckableMenuItem(LocalizationStrings.GroupByDate, currentGroupMode == FileGroupMode.ModifiedDate, () => SetGroupMode(FileGroupMode.ModifiedDate)));
            groupMenu.Items.Add(CreateCheckableMenuItem(LocalizationStrings.GroupBySize, currentGroupMode == FileGroupMode.SizeBucket, () => SetGroupMode(FileGroupMode.SizeBucket)));
            groupMenu.Items.Add(CreateCheckableMenuItem(LocalizationStrings.GroupByTag, currentGroupMode == FileGroupMode.TagColor, () => SetGroupMode(FileGroupMode.TagColor)));
            menu.Items.Add(groupMenu);

            var viewMenu = new MenuItem { Header = LocalizationStrings.MenuView };
            viewMenu.Items.Add(CreateCheckableMenuItem(LocalizationStrings.MenuViewList, ViewMode == PaneViewMode.List, ShowListView));
            viewMenu.Items.Add(CreateCheckableMenuItem(LocalizationStrings.MenuViewGrid, ViewMode == PaneViewMode.Grid, ShowGridView));
            viewMenu.Items.Add(CreateCheckableMenuItem(LocalizationStrings.MenuViewColumns, ViewMode == PaneViewMode.Columns, ShowColumnView));
            viewMenu.Items.Add(new Separator());
            viewMenu.Items.Add(CreateCheckableMenuItem(LocalizationStrings.MenuShowHidden, ShowHiddenFiles, () => {
                ShowHiddenFiles = !ShowHiddenFiles;
                RaiseToast(LocalizationStrings.ToastHiddenToggled(ShowHiddenFiles), isError: false);
            }));
            viewMenu.Items.Add(CreateCheckableMenuItem(LocalizationStrings.MenuFlatView, IsFlatViewMode, ToggleFlatView));
            menu.Items.Add(viewMenu);

            menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuQuickFilter, "/", () => OpenQuickFilter()));
            menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuRefresh, "F5", RefreshDirectory));

            menu.Items.Add(new Separator());

            var toolsMenu = new MenuItem { Header = LocalizationStrings.MenuToolsSubmenu };
            toolsMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuCalculateFolderSizes, null, () => CalculateFolderSizesAsync()));
            if (!IsSearchMode && !IsTagCollectionMode && !string.IsNullOrWhiteSpace(pwd)) {
                toolsMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuDiskSpaceAnalyzer, "Ctrl+Shift+A", () => AnalyzeDiskSpaceRequested?.Invoke(this, pwd)));
            }
            toolsMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuCompareWithOtherPane, "Ctrl+Alt+C", () => CompareFoldersRequested?.Invoke(this, EventArgs.Empty)));
            if (!IsSearchMode && !IsTagCollectionMode && !string.IsNullOrWhiteSpace(pwd)) {
                toolsMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuFindDuplicatesHere, "Ctrl+Shift+D", () => FindDuplicatesRequested?.Invoke(this, pwd)));
            }
            toolsMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuBatchRename, "Ctrl+M", () => BatchRenameSelected()));
            toolsMenu.Items.Add(new Separator());
            toolsMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuSelectAll, "Ctrl+A", SelectAllItems));
            toolsMenu.Items.Add(CreateMenuItem(LocalizationStrings.MenuSelectInvert, "Ctrl+Shift+I", InvertSelection));
            menu.Items.Add(toolsMenu);

            if (!IsSearchMode && !IsTagCollectionMode && !string.IsNullOrWhiteSpace(pwd)) {
                menu.Items.Add(new Separator());
                menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuPinToSidebar, null, () => PinFolderRequested?.Invoke(this, pwd)));
                menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuCopyPath, "Ctrl+Shift+C", CopySelectedPaths));
                menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuOpenInTerminal, null, () => {
                    var res = ExplorerBackend.Default.ExecuteAction(new ExplorerActionRequest(ExplorerActionKind.OpenInTerminal, pwd));
                    if (!res.Success) RaiseToast(res.Error, isError: true);
                }));
                menu.Items.Add(CreateMenuItem(LocalizationStrings.MenuRevealInExplorer, null, () => {
                    var res = ExplorerBackend.Default.ExecuteAction(new ExplorerActionRequest(ExplorerActionKind.Open, pwd));
                    if (!res.Success) RaiseToast(res.Error, isError: true);
                }));
            }

            return menu;
        }

        private static MenuItem CreateMenuItem(string header, string shortcut, Action onClick) {
            var item = new MenuItem {
                Header = header,
                InputGestureText = shortcut ?? string.Empty
            };
            item.Click += (_, __) => onClick?.Invoke();
            return item;
        }

        private static MenuItem CreateCheckableMenuItem(string header, bool isChecked, Action onClick) {
            var item = new MenuItem {
                Header = header,
                IsChecked = isChecked
            };
            item.Click += (_, __) => onClick?.Invoke();
            return item;
        }

        // Drag & Drop Support
        private void StartDragSelectedItems() {
            var selected = GetSelectedItems();
            if (selected.Count == 0) return;

            string[] paths = selected
                .Select(GetItemFullPath)
                .Where(p => !string.IsNullOrWhiteSpace(p) && (File.Exists(p) || Directory.Exists(p)))
                .ToArray();

            if (paths.Length == 0) return;

            try {
                var dropList = new StringCollection();
                dropList.AddRange(paths);
                var data = new DataObject();
                data.SetFileDropList(dropList);
                DragDrop.DoDragDrop(ContentArea, data, DragDropEffects.Copy | DragDropEffects.Move);
            } catch {
            }
        }

        private void ContentArea_DragOver(object sender, DragEventArgs e) {
            if (IsSearchMode || IsTagCollectionMode || !e.Data.GetDataPresent(DataFormats.FileDrop)) {
                e.Effects = DragDropEffects.None;
                HideDropOverlay();
                e.Handled = true;
                return;
            }

            string targetDir = ResolveDropTargetDirectory(e.OriginalSource as DependencyObject, out MyStruct hoveredFolderItem);
            string[] droppedPaths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (string.IsNullOrWhiteSpace(targetDir) || !Directory.Exists(targetDir)
                || !CanDropPathsOntoDirectory(droppedPaths, targetDir, e.KeyStates, out bool isCopy)) {
                e.Effects = DragDropEffects.None;
                HideDropOverlay();
                e.Handled = true;
                return;
            }

            e.Effects = isCopy ? DragDropEffects.Copy : DragDropEffects.Move;
            SetHoveredDropItem(hoveredFolderItem);
            if (DropOverlay != null) {
                DropOverlay.Visibility = hoveredFolderItem == null ? Visibility.Visible : Visibility.Collapsed;
            }
            if (DropActionBadge != null && DropActionText != null) {
                string targetLabel = hoveredFolderItem != null ? hoveredFolderItem.X0 : GetDisplayFolderTitle(targetDir);
                DropActionText.Text = isCopy
                    ? LocalizationStrings.DropBadgeCopyTo(targetLabel)
                    : LocalizationStrings.DropBadgeMoveTo(targetLabel);
                DropActionBadge.Visibility = Visibility.Visible;
            }
            e.Handled = true;
        }

        private void ContentArea_DragLeave(object sender, DragEventArgs e) {
            HideDropOverlay();
        }

        private async void ContentArea_Drop(object sender, DragEventArgs e) {
            HideDropOverlay();

            if (IsSearchMode || IsTagCollectionMode || !e.Data.GetDataPresent(DataFormats.FileDrop)) {
                return;
            }

            string[] droppedPaths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (droppedPaths == null || droppedPaths.Length == 0) {
                return;
            }

            string targetDir = ResolveDropTargetDirectory(e.OriginalSource as DependencyObject, out _);
            if (string.IsNullOrWhiteSpace(targetDir) || !Directory.Exists(targetDir)
                || !CanDropPathsOntoDirectory(droppedPaths, targetDir, e.KeyStates, out bool isCopy)) {
                return;
            }

            e.Handled = true;

            if (FileTransferRequested != null) {
                FileTransferRequested.Invoke(this, new TransferRequestEventArgs(droppedPaths, targetDir, move: !isCopy));
            } else {
                await ExecuteLocalTransferAsync(droppedPaths, targetDir, move: !isCopy);
            }
        }

        private string ResolveDropTargetDirectory(DependencyObject source, out MyStruct hoveredFolderItem) {
            hoveredFolderItem = null;
            ListViewItem hitItem = FindAncestor<ListViewItem>(source);
            if (hitItem != null && hitItem.DataContext is MyStruct item && item.IsDirectory) {
                string folderPath = GetItemFullPath(item);
                if (!string.IsNullOrWhiteSpace(folderPath) && Directory.Exists(folderPath)) {
                    hoveredFolderItem = item;
                    return folderPath;
                }
            }
            return pwd;
        }

        internal static bool CanDropPathsOntoDirectory(string[] sourcePaths, string destinationDir, DragDropKeyStates keyStates, out bool isCopy) {
            isCopy = ShouldCopyOnDrop(sourcePaths, destinationDir, keyStates);
            if (sourcePaths == null || sourcePaths.Length == 0 || string.IsNullOrWhiteSpace(destinationDir)) {
                return false;
            }

            string normDest = destinationDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            bool anyValid = false;
            foreach (string raw in sourcePaths) {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string normSrc = raw.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                // Reject dropping folder into itself or its own descendant.
                if (string.Equals(normSrc, normDest, StringComparison.OrdinalIgnoreCase)
                    || normDest.StartsWith(normSrc + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) {
                    return false;
                }
                string parent = (Path.GetDirectoryName(normSrc) ?? string.Empty).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (!isCopy && string.Equals(parent, normDest, StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }
                anyValid = true;
            }
            return anyValid;
        }

        private void SetHoveredDropItem(MyStruct item) {
            if (currentDropHoverItem == item) return;
            if (currentDropHoverItem != null) {
                currentDropHoverItem.IsDropTarget = false;
            }
            currentDropHoverItem = item;
            if (currentDropHoverItem != null) {
                currentDropHoverItem.IsDropTarget = true;
            }
        }

        private static bool ShouldCopyOnDrop(string[] sourcePaths, string destinationDir, DragDropKeyStates keyStates) {
            if ((keyStates & DragDropKeyStates.ControlKey) != 0) {
                return true;
            }
            if ((keyStates & DragDropKeyStates.ShiftKey) != 0) {
                return false;
            }

            if (sourcePaths != null && sourcePaths.Length > 0 && !string.IsNullOrWhiteSpace(destinationDir)) {
                string srcRoot = Path.GetPathRoot(sourcePaths[0]) ?? string.Empty;
                string dstRoot = Path.GetPathRoot(destinationDir) ?? string.Empty;
                if (!string.Equals(srcRoot, dstRoot, StringComparison.OrdinalIgnoreCase)) {
                    return true;
                }
            }

            return false;
        }

        private void HideDropOverlay() {
            SetHoveredDropItem(null);
            if (DropOverlay != null) {
                DropOverlay.Visibility = Visibility.Collapsed;
            }
            if (DropActionBadge != null) {
                DropActionBadge.Visibility = Visibility.Collapsed;
            }
        }
    }
}
