using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using WinFinder;
using WinFinder.Backend;
using WinFinder.Utilities;

namespace WinFinder.Tests {
    internal static class Program {
        private static readonly List<string> Failures = new List<string>();

        private static int Main() {
            Run("NaturalStringComparer sorts numeric file names naturally", NaturalStringComparerSortsNumericNames);
            Run("NaturalStringComparer handles null, large numbers, and property sorting", NaturalStringComparerHandlesNullAndPropertySorting);
            Run("NaturalStringComparer sorts MyStruct with folders first and numeric sizes", NaturalStringComparerSortsMyStructProperly);
            Run("NavigationHistory tracks back/forward stacks accurately", NavigationHistoryTracksStacks);
            Run("ExplorerQuery normalizes nulls, negative paging, and hidden flag", ExplorerQueryNormalizesInputs);
            Run("ExplorerItem maps files, directories, roots, and hidden visibility", ExplorerItemMapsPathsAndVisibility);
            Run("FileSystemExplorerProvider respects IncludeHidden toggle", FileSystemExplorerProviderRespectsHiddenFlag);
            Run("FileSystemSearchProvider finds matching nested items and respects cancellation", FileSystemSearchProviderFindsNestedMatches);
            Run("FileOperationsService handles folder/file creation, unique names, rename, copy, and move", FileOperationsServiceEndToEnd);
            Run("AppSettings round-trips JSON and sanitizes invalid values", AppSettingsRoundTripsAndSanitizes);
            Run("SquircleGeometry builds continuous-curvature bounds safely at all sizes", SquircleGeometryBuildsSafely);
            Run("FileMetadataStore persists color tags and tracks renames", FileMetadataStorePersistsTagsAndTracksRenames);
            Run("BatchRenameEngine handles regex, numbering, conflicts, and cyclic swaps", BatchRenameEngineEndToEnd);
            Run("FileOperationsService compresses/extracts ZIP and computes SHA-256/MD5 hashes", FileOperationsZipAndChecksumEndToEnd);
            Run("FileSystemExplorerProvider BrowseFlat flattens nested files cleanly", FileSystemBrowseFlatEndToEnd);
            Run("ThumbnailPathTools normalizes paths and formats", ThumbnailPathToolsNormalizesInputs);
            Run("ThumbnailPathTools cache key tracks file identity", ThumbnailPathToolsCacheKeyTracksFileIdentity);
            Run("ThumbnailPathTools returns normalized path for missing file", ThumbnailPathToolsUsesPathForMissingFile);
            Run("NavigationHistory supports multi-step history listing and jumps", NavigationHistoryMultiStepJumpWorks);
            Run("FileOperationUndoManager undoes and redoes rename, move, and cyclic swap", FileOperationUndoManagerEndToEnd);
            Run("FileOperationsService streaming copy reports progress, cancels cleanly, duplicates, and computes folder size", FileOperationsStreamingAndFolderSizeEndToEnd);
            Run("FolderIconFactory detects smart glyphs and renders color-tinted squircle folders", FolderIconFactoryEndToEnd);
            Run("FileGroupingHelper classifies kind/date/size/tag groups and relative size bars", FileGroupingHelperEndToEnd);
            Run("FolderCompareEngine detects differences and executes bidirectional sync", FolderCompareEngineEndToEnd);
            Run("DuplicateFinderEngine finds exact duplicates with zero false positives and applies keep strategies", DuplicateFinderEngineEndToEnd);
            Run("CodeSyntaxHighlighter tokenizes C#, JSON, and XML spans cleanly", CodeSyntaxHighlighterEndToEnd);
            Run("DiskSpaceAnalyzer aggregates trees and computes bounded squarified treemap tiles", DiskSpaceAnalyzerEndToEnd);
            Run("ImageBatchConverter converts formats and resizes images accurately", ImageBatchConverterEndToEnd);
            Run("WorkspacePane Type-Ahead matching prioritizes prefix matches cleanly", TypeAheadMatchWorks);
            Run("FileOperationsService conflict resolver handles Replace, KeepBoth, Skip, and ApplyToAll", FileOperationsConflictResolutionEndToEnd);
            Run("FileOperationsService resolves smart paths, quotes, aliases, and directory autocomplete", SmartPathInputAndAutocompleteEndToEnd);
            Run("FileOperationsService computes F2 inline rename selection ranges cleanly", InlineRenameSelectionRangeCyclesCleanly);
            Run("FileOperationsService saves clipboard text and custom file templates safely", ClipboardTextSaveAndCustomFileCreationWorks);
            Run("QuickJumpDialog scores exact, prefix, word-boundary, and fuzzy subsequence matches", QuickJumpScoringRanksMatchesIntelligently);
            Run("AppSettings persists sort, group, and sidebar preferences and sanitizes invalid sort columns", AppSettingsPersistsSortGroupAndSidebar);
            Run("MyStruct formats rich ItemTooltip with metadata and full path", MyStructBuildsRichItemTooltip);

            if (Failures.Count == 0) {
                Console.WriteLine("All WinFinder.Tests passed.");
                return 0;
            }

            Console.Error.WriteLine($"{Failures.Count} WinFinder.Tests failed:");
            foreach (string failure in Failures) {
                Console.Error.WriteLine(failure);
            }
            return 1;
        }

        private static void Run(string name, Action test) {
            try {
                test();
                Console.WriteLine($"PASS {name}");
            } catch (Exception ex) {
                Failures.Add($"FAIL {name}: {ex.Message}");
            }
        }

        private static void NaturalStringComparerSortsNumericNames() {
            var values = new[] { "file10.txt", "file2.txt", "file1.txt", "file12.txt" };
            Array.Sort(values, new NaturalStringComparer());
            AssertSequence(new[] { "file1.txt", "file2.txt", "file10.txt", "file12.txt" }, values);
        }

        private static void NaturalStringComparerHandlesNullAndPropertySorting() {
            var comparer = new NaturalStringComparer();
            AssertTrue(comparer.Compare(null, null) == 0, "null should equal null.");
            AssertTrue(comparer.Compare(null, "a") < 0, "null should sort before non-null.");
            AssertTrue(comparer.Compare("a", null) > 0, "non-null should sort after null.");
            AssertTrue(comparer.Compare("File2", "file10") < 0, "comparison should ignore case and sort numbers naturally.");

            // Numbers exceeding Int32.MaxValue should still sort numerically without overflow.
            AssertTrue(comparer.Compare("log_9000000000.txt", "log_10000000000.txt") < 0, "Large 64-bit numbers should sort naturally.");

            var items = new ArrayList {
                new SortProbe { Name = "item10" },
                new SortProbe { Name = "item2" },
                new SortProbe { Name = "item1" }
            };
            items.Sort(NaturalStringComparer.CreateComparerForProperty(nameof(SortProbe.Name), ListSortDirection.Ascending));
            AssertSequence(new[] { "item1", "item2", "item10" }, items.Cast<SortProbe>().Select(item => item.Name).ToArray());

            items.Sort(NaturalStringComparer.CreateComparerForProperty(nameof(SortProbe.Name), ListSortDirection.Descending));
            AssertSequence(new[] { "item10", "item2", "item1" }, items.Cast<SortProbe>().Select(item => item.Name).ToArray());
        }

        private static void NaturalStringComparerSortsMyStructProperly() {
            var items = new ArrayList {
                new MyStruct { X0 = "big.bin", IsDirectory = false, X4 = 5000000000L },
                new MyStruct { X0 = "alpha", IsDirectory = true, X4 = -1 },
                new MyStruct { X0 = "small.txt", IsDirectory = false, X4 = 128L },
                new MyStruct { X0 = "beta", IsDirectory = true, X4 = -1 }
            };

            items.Sort(NaturalStringComparer.CreateComparerForProperty(nameof(MyStruct.X4), ListSortDirection.Descending));
            AssertSequence(
                new[] { "alpha", "beta", "big.bin", "small.txt" },
                items.Cast<MyStruct>().Select(i => i.X0).ToArray());

            items.Sort(NaturalStringComparer.CreateComparerForProperty(nameof(MyStruct.X4), ListSortDirection.Ascending));
            AssertSequence(
                new[] { "alpha", "beta", "small.txt", "big.bin" },
                items.Cast<MyStruct>().Select(i => i.X0).ToArray());
        }

        private static void NavigationHistoryTracksStacks() {
            var nav = new NavigationHistory(maxEntries: 5);
            AssertTrue(!nav.CanGoBack && !nav.CanGoForward, "Fresh history should be empty.");

            nav.NavigateTo(@"C:\A");
            AssertTrue(!nav.CanGoBack, "First path should not allow back.");

            nav.NavigateTo(@"C:\A\");
            AssertTrue(!nav.CanGoBack, "Duplicate path with trailing slash should not push history.");

            nav.NavigateTo(@"C:\B");
            nav.NavigateTo(@"C:\C");
            AssertTrue(nav.CanGoBack && !nav.CanGoForward, "Should have back stack only.");

            AssertTrue(nav.TryGoBack(out string back1), "First back should succeed.");
            AssertEqual(@"C:\B", back1, "First back target mismatch.");
            AssertTrue(nav.CanGoBack && nav.CanGoForward, "Should allow both back and forward.");

            AssertTrue(nav.TryGoForward(out string fwd1), "Forward should succeed.");
            AssertEqual(@"C:\C", fwd1, "Forward target mismatch.");
            AssertTrue(!nav.CanGoForward, "Forward stack should now be empty.");

            AssertTrue(nav.TryGoBack(out string back2), "Second back should succeed.");
            AssertEqual(@"C:\B", back2, "Second back mismatch.");

            nav.NavigateTo(@"C:\D");
            AssertTrue(!nav.CanGoForward, "Navigating to new path should clear forward stack.");
            AssertEqual(@"C:\D", nav.Current, "Current path mismatch.");
        }

        private static void ExplorerQueryNormalizesInputs() {
            ExplorerQuery browse = ExplorerQuery.Browse(null, -10, -20, includeHidden: true);
            AssertEqual(ExplorerQueryKind.Browse, browse.Kind, "Browse kind mismatch.");
            AssertEqual(string.Empty, browse.Path, "Browse path should default to empty.");
            AssertEqual(0, browse.Offset, "Browse offset should be clamped.");
            AssertEqual(0, browse.MaxResults, "Browse max results should be clamped.");
            AssertTrue(browse.IncludeHidden, "IncludeHidden should be preserved.");

            ExplorerQuery search = ExplorerQuery.Search(null, -1, 25, scopePath: @"C:\Temp");
            AssertEqual(ExplorerQueryKind.Search, search.Kind, "Search kind mismatch.");
            AssertEqual(string.Empty, search.Text, "Search text should default to empty.");
            AssertEqual(@"C:\Temp", search.Path, "Search scope path should be preserved.");
            AssertEqual(0, search.Offset, "Search offset should be clamped.");
            AssertEqual(25, search.MaxResults, "Search max results should be preserved.");
        }

        private static void ExplorerItemMapsPathsAndVisibility() {
            string root = Path.GetPathRoot(Environment.SystemDirectory);
            var rootItem = new ExplorerItem(root, true, null, null, FileAttributes.Directory);
            AssertEqual(root, rootItem.Name, "Root item should use full path as display name.");
            AssertEqual(string.Empty, rootItem.Extension, "Directories should not have extensions.");
            AssertTrue(rootItem.IsVisible, "Plain directory should be visible.");

            string filePath = Path.Combine(root, "Folder", "Example.Report.PDF");
            var fileItem = new ExplorerItem(filePath, false, 123, new DateTime(2024, 1, 2), FileAttributes.Archive);
            AssertEqual("Example.Report.PDF", fileItem.Name, "File name mapping mismatch.");
            AssertEqual("PDF", fileItem.Extension, "File extension should be uppercase without dot.");
            AssertEqual(123L, fileItem.SizeBytes.Value, "File size mismatch.");
            AssertTrue(fileItem.IsVisible, "Archive file should be visible.");

            var hiddenItem = new ExplorerItem(filePath, false, 123, null, FileAttributes.Hidden);
            AssertTrue(!hiddenItem.IsVisible, "Hidden file should not be visible.");
            AssertTrue(hiddenItem.IsHidden, "Hidden file should set IsHidden.");

            var systemItem = new ExplorerItem(filePath, false, 123, null, FileAttributes.System);
            AssertTrue(!systemItem.IsVisible, "System file should not be visible.");
            AssertTrue(systemItem.IsSystem, "System file should set IsSystem.");
        }

        private static void FileSystemExplorerProviderRespectsHiddenFlag() {
            string tempDir = CreateTempDirectory();
            try {
                string visibleFile = Path.Combine(tempDir, "visible.txt");
                string hiddenFile = Path.Combine(tempDir, "secret.txt");
                File.WriteAllText(visibleFile, "ok");
                File.WriteAllText(hiddenFile, "hidden");
                File.SetAttributes(hiddenFile, FileAttributes.Hidden);

                var provider = new FileSystemExplorerProvider();
                var withoutHidden = provider.Query(ExplorerQuery.Browse(tempDir, includeHidden: false));
                AssertSequence(new[] { "visible.txt" }, withoutHidden.Select(i => i.Name).ToArray());

                var withHidden = provider.Query(ExplorerQuery.Browse(tempDir, includeHidden: true));
                AssertSequence(new[] { "secret.txt", "visible.txt" }, withHidden.Select(i => i.Name).ToArray());
            } finally {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void FileSystemSearchProviderFindsNestedMatches() {
            string tempDir = CreateTempDirectory();
            try {
                string nestedDir = Path.Combine(tempDir, "SubFolder", "Deep");
                Directory.CreateDirectory(nestedDir);
                File.WriteAllText(Path.Combine(tempDir, "alpha_report.md"), "1");
                File.WriteAllText(Path.Combine(nestedDir, "final_report_2026.txt"), "2");
                File.WriteAllText(Path.Combine(nestedDir, "unrelated.log"), "3");

                var searchProvider = new FileSystemSearchProvider();
                var query = ExplorerQuery.Search("report", maxResults: 50, scopePath: tempDir);
                var results = searchProvider.Query(query, CancellationToken.None);
                AssertSequence(
                    new[] { "alpha_report.md", "final_report_2026.txt" },
                    results.Select(r => r.Name).ToArray());

                var multiToken = searchProvider.Query(ExplorerQuery.Search("report 2026", maxResults: 50, scopePath: tempDir), CancellationToken.None);
                AssertSequence(new[] { "final_report_2026.txt" }, multiToken.Select(r => r.Name).ToArray());
            } finally {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void FileOperationsServiceEndToEnd() {
            string tempDir = CreateTempDirectory();
            try {
                var folder1 = FileOperationsService.CreateNewFolder(tempDir, "Folder");
                AssertTrue(folder1.Success, "First folder creation should succeed.");
                AssertEqual("Folder", folder1.Message, "First folder name mismatch.");

                var folder2 = FileOperationsService.CreateNewFolder(tempDir, "Folder");
                AssertTrue(folder2.Success, "Second folder creation should auto-deduplicate.");
                AssertEqual("Folder (2)", folder2.Message, "Second folder unique name mismatch.");

                var file1 = FileOperationsService.CreateNewTextFile(tempDir, "note.txt");
                AssertTrue(file1.Success, "Text file creation should succeed.");

                var invalidRename = FileOperationsService.RenameItem(file1.AffectedPaths[0], "bad/name.txt");
                AssertTrue(!invalidRename.Success, "Invalid filename should be rejected.");

                var renamed = FileOperationsService.RenameItem(file1.AffectedPaths[0], "renamed.txt");
                AssertTrue(renamed.Success, "Valid rename should succeed.");
                AssertTrue(File.Exists(Path.Combine(tempDir, "renamed.txt")), "Renamed file should exist.");

                string destDir = folder1.AffectedPaths[0];
                var copied = FileOperationsService.CopyOrMoveItems(new[] { Path.Combine(tempDir, "renamed.txt") }, destDir, move: false);
                AssertTrue(copied.Success, "Copy should succeed.");
                AssertTrue(File.Exists(Path.Combine(destDir, "renamed.txt")), "Copied file should exist in dest.");
                AssertTrue(File.Exists(Path.Combine(tempDir, "renamed.txt")), "Original file should remain after copy.");

                var moved = FileOperationsService.CopyOrMoveItems(new[] { Path.Combine(tempDir, "renamed.txt") }, destDir, move: true);
                AssertTrue(moved.Success, "Move with name collision should deduplicate safely.");
                AssertTrue(File.Exists(Path.Combine(destDir, "renamed (2).txt")), "Collision-renamed moved file should exist.");
                AssertTrue(!File.Exists(Path.Combine(tempDir, "renamed.txt")), "Original file should be gone after move.");

                // Prevent moving/copying a directory into itself.
                var selfCopy = FileOperationsService.CopyOrMoveItems(new[] { destDir }, destDir, move: false);
                AssertTrue(!selfCopy.Success, "Copying a folder into itself must fail.");

                AssertEqual("0 B", FileOperationsService.FormatByteSize(0), "0 bytes format mismatch.");
                AssertEqual("1.5 KB", FileOperationsService.FormatByteSize(1536), "1.5 KB format mismatch.");
            } finally {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void AppSettingsRoundTripsAndSanitizes() {
            string tempDir = CreateTempDirectory();
            try {
                string file = Path.Combine(tempDir, "settings.json");
                var original = new AppSettings {
                    Theme = ThemePreference.Dark,
                    IsDualPaneEnabled = true,
                    IsPaneStacked = true,
                    ShowHiddenFiles = true,
                    IsPreviewOpen = true,
                    ViewMode = PaneViewMode.Grid,
                    GridTileWidth = 140,
                    SidebarWidth = 220,
                    WindowWidth = 1440,
                    WindowHeight = 900,
                    Pane1Path = @"C:\Users"
                };
                original.Save(file);

                var loaded = AppSettings.Load(file);
                AssertEqual(ThemePreference.Dark, loaded.Theme, "Theme round-trip mismatch.");
                AssertTrue(loaded.IsDualPaneEnabled && loaded.IsPaneStacked && loaded.ShowHiddenFiles && loaded.IsPreviewOpen, "Bool flags mismatch.");
                AssertEqual(PaneViewMode.Grid, loaded.ViewMode, "ViewMode round-trip mismatch.");
                AssertEqual(140.0, loaded.GridTileWidth, "GridTileWidth mismatch.");
                AssertEqual(220.0, loaded.SidebarWidth, "SidebarWidth mismatch.");

                // Corrupt JSON should gracefully fall back to sane defaults.
                File.WriteAllText(file, "{ not valid json");
                var fallback = AppSettings.Load(file);
                AssertEqual(ThemePreference.Auto, fallback.Theme, "Corrupt settings should fall back to defaults.");
                AssertTrue(fallback.WindowWidth >= 760, "Fallback window width should be valid.");
            } finally {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void SquircleGeometryBuildsSafely() {
            var geom = SquircleGeometry.Create(200, 100, 12, inset: 0.5);
            AssertTrue(geom.IsFrozen, "Squircle StreamGeometry should be frozen for performance.");
            AssertTrue(geom.Bounds.Width > 195 && geom.Bounds.Height > 95, "Squircle bounds should fill target rect.");

            // Tiny box should clamp radius cleanly without negative coordinates or exceptions.
            var tiny = SquircleGeometry.Create(6, 6, 20, inset: 0.5);
            AssertTrue(tiny.Bounds.Left >= 0 && tiny.Bounds.Top >= 0, "Tiny squircle should stay inside positive bounds.");

            // Zero-size box should produce empty geometry safely.
            var zero = SquircleGeometry.Create(0, 0, 10);
            AssertTrue(zero.IsEmpty(), "Zero-size squircle should be empty.");

            // Path data string should parse cleanly with WPF Geometry.Parse (InvariantCulture).
            string pathData = SquircleGeometry.BuildPathData(820, 1280, 15, 0.75);
            AssertTrue(pathData.StartsWith("M", StringComparison.Ordinal) && pathData.EndsWith("Z", StringComparison.Ordinal), "Path data should be closed.");
            var parsed = System.Windows.Media.Geometry.Parse(pathData);
            AssertTrue(parsed.Bounds.Width > 1270 && parsed.Bounds.Height > 810, "Parsed path data bounds mismatch.");

            // Plump pill-squircles (radius ~ 0.40 * height, matching original WinFinder sidebar pill)
            var pill = SquircleGeometry.Create(180, 35, 14, inset: 0.5);
            AssertTrue(!pill.IsEmpty() && pill.Bounds.Width > 177 && pill.Bounds.Height > 33, "Plump pill squircle should preserve full width & height.");
            AssertTrue(pill.Bounds.Left >= 0 && pill.Bounds.Top >= 0 && pill.Bounds.Right <= 180.5 && pill.Bounds.Bottom <= 35.5, "Plump pill squircle must stay within rect bounds.");

            // Square plump pill (e.g. 34x34 toolbar button r=11, 36x36 r=14.5)
            var sqPill = SquircleGeometry.Create(36, 36, 14.5, inset: 0.5);
            AssertTrue(!sqPill.IsEmpty() && sqPill.Bounds.Width > 34 && sqPill.Bounds.Height > 34, "Square plump squircle bounds mismatch.");
            AssertTrue(sqPill.Bounds.Left >= 0 && sqPill.Bounds.Top >= 0 && sqPill.Bounds.Right <= 36.5 && sqPill.Bounds.Bottom <= 36.5, "Square plump squircle must stay inside bounds.");
        }

        private static void FileMetadataStorePersistsTagsAndTracksRenames() {
            string tempDir = CreateTempDirectory();
            try {
                string storeFile = Path.Combine(tempDir, "tags.json");
                string folder = Path.Combine(tempDir, "ProjectA");
                string childFile = Path.Combine(folder, "doc.txt");
                Directory.CreateDirectory(folder);
                File.WriteAllText(childFile, "hello");

                var store = new FileMetadataStore(storeFile);
                store.SetTag(childFile, FileTagColor.Blue);
                AssertEqual(FileTagColor.Blue, store.GetTag(childFile), "Tag should be stored.");
                AssertEqual(1, store.GetTagCount(FileTagColor.Blue), "Tag count mismatch.");

                // Reload from disk.
                var reloaded = new FileMetadataStore(storeFile);
                AssertEqual(FileTagColor.Blue, reloaded.GetTag(childFile), "Tag should persist across loads.");
                AssertSequence(new[] { Path.GetFullPath(childFile) }, reloaded.GetPathsByTag(FileTagColor.Blue, existingOnly: true));

                // Directory rename should migrate child tags automatically.
                string renamedFolder = Path.Combine(tempDir, "ProjectB");
                Directory.Move(folder, renamedFolder);
                reloaded.NotifyPathRenamed(folder, renamedFolder);
                string migratedChild = Path.Combine(renamedFolder, "doc.txt");
                AssertEqual(FileTagColor.None, reloaded.GetTag(childFile), "Old path tag should be removed.");
                AssertEqual(FileTagColor.Blue, reloaded.GetTag(migratedChild), "Migrated child path should keep tag.");

                reloaded.SetTag(migratedChild, FileTagColor.None);
                AssertEqual(0, reloaded.GetTagCount(FileTagColor.Blue), "Clearing tag should reduce count to 0.");
            } finally {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void BatchRenameEngineEndToEnd() {
            string tempDir = CreateTempDirectory();
            try {
                string f1 = Path.Combine(tempDir, "img_a.txt");
                string f2 = Path.Combine(tempDir, "img_b.txt");
                File.WriteAllText(f1, "1");
                File.WriteAllText(f2, "2");

                // Regex + Prefix + Zero-padded numbering.
                var opts = new BatchRenameOptions {
                    FindText = @"^img_",
                    ReplaceText = "shot_",
                    UseRegex = true,
                    Prefix = "2026_",
                    NumberPlacement = BatchRenameNumberPlacement.Suffix,
                    NumberStart = 1,
                    NumberPadDigits = 3,
                    NumberSeparator = "_"
                };
                var plan = BatchRenameEngine.BuildPreview(new[] { f1, f2 }, opts, out string rxErr);
                AssertEqual(string.Empty, rxErr, "Valid regex should not error.");
                AssertSequence(new[] { "2026_shot_a_001.txt", "2026_shot_b_002.txt" }, plan.Select(p => p.NewName).ToArray());

                var exec = BatchRenameEngine.Execute(plan);
                AssertTrue(exec.Success && exec.RenamedCount == 2, "Batch rename execution should rename 2 files.");
                AssertTrue(File.Exists(Path.Combine(tempDir, "2026_shot_a_001.txt")), "First renamed file missing.");
                AssertTrue(File.Exists(Path.Combine(tempDir, "2026_shot_b_002.txt")), "Second renamed file missing.");

                // Conflict detection when two files map to the same name.
                var conflictPlan = BatchRenameEngine.BuildPreview(
                    new[] { Path.Combine(tempDir, "2026_shot_a_001.txt"), Path.Combine(tempDir, "2026_shot_b_002.txt") },
                    new BatchRenameOptions { FindText = @".*", ReplaceText = "same", UseRegex = true },
                    out _);
                AssertTrue(conflictPlan.All(p => p.HasConflict), "Duplicate targets must be flagged as conflicts.");

                // Cyclic swap (A->B, B->A) should succeed safely via two-phase execution.
                string a = Path.Combine(tempDir, "swapA.txt");
                string b = Path.Combine(tempDir, "swapB.txt");
                File.WriteAllText(a, "contentA");
                File.WriteAllText(b, "contentB");
                var cyclicPlan = new[] {
                    new BatchRenamePreviewItem { OriginalPath = a, OriginalName = "swapA.txt", NewName = "swapB.txt", TargetPath = b },
                    new BatchRenamePreviewItem { OriginalPath = b, OriginalName = "swapB.txt", NewName = "swapA.txt", TargetPath = a }
                };
                var swapRes = BatchRenameEngine.Execute(cyclicPlan);
                AssertTrue(swapRes.Success && swapRes.RenamedCount == 2, "Cyclic swap should succeed.");
                AssertEqual("contentB", File.ReadAllText(a), "swapA should now hold contentB.");
                AssertEqual("contentA", File.ReadAllText(b), "swapB should now hold contentA.");
            } finally {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void FileOperationsZipAndChecksumEndToEnd() {
            string tempDir = CreateTempDirectory();
            try {
                string srcFile = Path.Combine(tempDir, "hello.txt");
                string subDir = Path.Combine(tempDir, "sub");
                Directory.CreateDirectory(subDir);
                File.WriteAllText(srcFile, "abc");
                File.WriteAllText(Path.Combine(subDir, "nested.txt"), "nested");

                // Known SHA-256 of UTF-8 "abc" (without BOM) = ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad
                string sha = FileOperationsService.ComputeFileHash(srcFile, "SHA256");
                AssertEqual("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", sha, "SHA-256 mismatch.");
                string md5 = FileOperationsService.ComputeFileHash(srcFile, "MD5");
                AssertEqual("900150983cd24fb0d6963f7d28e17f72", md5, "MD5 mismatch.");

                var zipRes = FileOperationsService.CompressToZip(new[] { srcFile, subDir }, tempDir, "bundle");
                AssertTrue(zipRes.Success, "ZIP compression should succeed.");
                string zipPath = zipRes.AffectedPaths[0];
                AssertTrue(File.Exists(zipPath), "ZIP archive should exist.");

                string extractDir = Path.Combine(tempDir, "out");
                Directory.CreateDirectory(extractDir);
                var extRes = FileOperationsService.ExtractZip(zipPath, extractDir, createSubfolder: true);
                AssertTrue(extRes.Success, "ZIP extraction should succeed.");
                string extractedRoot = extRes.AffectedPaths[0];
                AssertTrue(File.Exists(Path.Combine(extractedRoot, "hello.txt")), "Extracted root file missing.");
                AssertTrue(File.Exists(Path.Combine(extractedRoot, "sub", "nested.txt")), "Extracted nested file missing.");
            } finally {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void FileSystemBrowseFlatEndToEnd() {
            string tempDir = CreateTempDirectory();
            try {
                string sub1 = Path.Combine(tempDir, "DirA");
                string sub2 = Path.Combine(sub1, "DirB");
                Directory.CreateDirectory(sub2);
                File.WriteAllText(Path.Combine(tempDir, "root.txt"), "1");
                File.WriteAllText(Path.Combine(sub1, "mid.txt"), "2");
                File.WriteAllText(Path.Combine(sub2, "deep.txt"), "3");

                var flat = FileSystemExplorerProvider.BrowseFlat(tempDir, includeHidden: false, maxResults: 100, cancellationToken: CancellationToken.None);
                AssertSequence(new[] { "deep.txt", "mid.txt", "root.txt" }, flat.Select(i => i.Name).ToArray());
            } finally {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void ThumbnailPathToolsNormalizesInputs() {
            AssertEqual(string.Empty, ThumbnailPathTools.NormalizeFilePath(null), "Null path should normalize to empty.");
            AssertEqual(string.Empty, ThumbnailPathTools.NormalizeFilePath("   "), "Whitespace path should normalize to empty.");
            AssertEqual("PDF", ThumbnailPathTools.NormalizeFormat(".pdf"), "Format should trim dot and uppercase.");
            AssertEqual("TXT", ThumbnailPathTools.NormalizeFormat(" txt "), "Format should trim whitespace and uppercase.");

            string expected = Path.GetFullPath(".").TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string actual = ThumbnailPathTools.NormalizeFilePath(".");
            AssertEqual(expected, actual.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), "Relative path should be made absolute.");
        }

        private static void ThumbnailPathToolsCacheKeyTracksFileIdentity() {
            string path = Path.Combine(Path.GetTempPath(), "WinFinder.Tests." + Guid.NewGuid().ToString("N") + ".txt");
            try {
                File.WriteAllText(path, "one");
                string normalized = ThumbnailPathTools.NormalizeFilePath(path);
                string first = ThumbnailPathTools.BuildCacheKey(path);
                AssertTrue(first.StartsWith(normalized + "|", StringComparison.OrdinalIgnoreCase), "Existing file key should include normalized path and metadata.");

                File.WriteAllText(path, "one plus more text");
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(2));
                string second = ThumbnailPathTools.BuildCacheKey(path);
                AssertTrue(!string.Equals(first, second, StringComparison.Ordinal), "Cache key should change when file identity changes.");

                ThumbnailPathIdentity identity = ThumbnailPathTools.CreateIdentity(path);
                AssertEqual(normalized, identity.FullPath, "Identity full path mismatch.");
                AssertEqual(second, identity.CacheKey, "Identity cache key mismatch.");
            } finally {
                TryDelete(path);
            }
        }

        private static void ThumbnailPathToolsUsesPathForMissingFile() {
            string path = Path.Combine(Path.GetTempPath(), "WinFinder.Tests.Missing." + Guid.NewGuid().ToString("N") + ".txt");
            string normalized = ThumbnailPathTools.NormalizeFilePath(path);
            AssertEqual(normalized, ThumbnailPathTools.BuildCacheKey(path), "Missing file key should be the normalized path.");
        }

        private static void NavigationHistoryMultiStepJumpWorks() {
            var nav = new NavigationHistory(maxEntries: 20);
            nav.NavigateTo(@"C:\A");
            nav.NavigateTo(@"C:\B");
            nav.NavigateTo(@"C:\C");
            nav.NavigateTo(@"C:\D");

            var backList = nav.GetBackEntries(10);
            AssertSequence(new[] { @"C:\C", @"C:\B", @"C:\A" }, backList);

            AssertTrue(nav.TryJumpBack(2, out string jumpedBack), "Jump back 2 steps should succeed.");
            AssertEqual(@"C:\B", jumpedBack, "Jump back 2 target mismatch.");

            var fwdList = nav.GetForwardEntries(10);
            AssertSequence(new[] { @"C:\C", @"C:\D" }, fwdList);

            AssertTrue(nav.TryJumpForward(2, out string jumpedFwd), "Jump forward 2 steps should succeed.");
            AssertEqual(@"C:\D", jumpedFwd, "Jump forward 2 target mismatch.");
            AssertTrue(!nav.CanGoForward, "Forward stack should be empty after jumping to latest.");
        }

        private static void FileOperationUndoManagerEndToEnd() {
            string tempDir = CreateTempDirectory();
            try {
                var store = new FileMetadataStore(Path.Combine(tempDir, "tags.json"));
                var undo = new FileOperationUndoManager(maxEntries: 10);

                // 1. Single rename undo & redo
                string f1 = Path.Combine(tempDir, "alpha.txt");
                string f2 = Path.Combine(tempDir, "beta.txt");
                File.WriteAllText(f1, "hello");
                store.SetTag(f1, FileTagColor.Green);

                File.Move(f1, f2);
                store.NotifyPathRenamed(f1, f2);
                undo.RecordRenameOrMove(new[] { Tuple.Create(f1, f2) }, "Rename");
                AssertTrue(undo.CanUndo, "Undo stack should contain rename.");

                var undoRes = undo.Undo(store);
                AssertTrue(undoRes.Success, "Rename undo should succeed: " + undoRes.Message);
                AssertTrue(File.Exists(f1) && !File.Exists(f2), "File should be restored to original name after undo.");
                AssertEqual(FileTagColor.Green, store.GetTag(f1), "Tag should migrate back on undo.");
                AssertTrue(undo.CanRedo, "Redo stack should be populated after undo.");

                var redoRes = undo.Redo(store);
                AssertTrue(redoRes.Success, "Rename redo should succeed: " + redoRes.Message);
                AssertTrue(File.Exists(f2) && !File.Exists(f1), "File should move back to renamed target after redo.");
                AssertEqual(FileTagColor.Green, store.GetTag(f2), "Tag should migrate forward on redo.");

                // 2. Cyclic two-phase batch swap undo & redo (a <-> b)
                string a = Path.Combine(tempDir, "a.txt");
                string b = Path.Combine(tempDir, "b.txt");
                File.WriteAllText(a, "content-A");
                File.WriteAllText(b, "content-B");
                string tmpSwap = Path.Combine(tempDir, "swap.tmp");
                File.Move(a, tmpSwap);
                File.Move(b, a);
                File.Move(tmpSwap, b);
                undo.RecordRenameOrMove(new[] { Tuple.Create(a, b), Tuple.Create(b, a) }, "Cyclic swap");

                var swapUndo = undo.Undo(store);
                AssertTrue(swapUndo.Success, "Cyclic swap undo should succeed: " + swapUndo.Message);
                AssertEqual("content-A", File.ReadAllText(a), "Cyclic swap undo should restore a.txt content.");
                AssertEqual("content-B", File.ReadAllText(b), "Cyclic swap undo should restore b.txt content.");

                var swapRedo = undo.Redo(store);
                AssertTrue(swapRedo.Success, "Cyclic swap redo should succeed: " + swapRedo.Message);
                AssertEqual("content-B", File.ReadAllText(a), "Cyclic swap redo should re-apply swap on a.txt.");
                AssertEqual("content-A", File.ReadAllText(b), "Cyclic swap redo should re-apply swap on b.txt.");
            } finally {
                TryDeleteDirectory(tempDir);
            }
        }

        private sealed class SynchronousProgress<T> : IProgress<T> {
            private readonly Action<T> handler;
            public SynchronousProgress(Action<T> handler) { this.handler = handler; }
            public void Report(T value) => handler(value);
        }

        private static void FileOperationsStreamingAndFolderSizeEndToEnd() {
            string tempDir = CreateTempDirectory();
            try {
                string srcDir = Path.Combine(tempDir, "src");
                string dstDir = Path.Combine(tempDir, "dst");
                string nestedDir = Path.Combine(srcDir, "sub");
                Directory.CreateDirectory(nestedDir);
                Directory.CreateDirectory(dstDir);

                string bigFile = Path.Combine(srcDir, "payload.bin");
                byte[] payload = new byte[600 * 1024]; // 600 KB -> triggers multi-chunk streaming progress
                for (int i = 0; i < payload.Length; i++) payload[i] = (byte)(i & 0xFF);
                File.WriteAllBytes(bigFile, payload);

                string nestedFile = Path.Combine(nestedDir, "note.txt");
                File.WriteAllText(nestedFile, "1234567890");

                // 1. Folder size calculation
                long size = FileOperationsService.CalculateFolderSize(srcDir, CancellationToken.None, out int files, out int dirs);
                AssertEqual(2, files, "Folder size file count mismatch.");
                AssertEqual(1, dirs, "Folder size dir count mismatch.");
                AssertEqual(payload.Length + 10L, size, "Folder size total bytes mismatch.");

                // 2. Streaming copy with progress reports
                var reports = new List<FileTransferProgress>();
                var progress = new SynchronousProgress<FileTransferProgress>(p => reports.Add(p));
                var copyOutcome = FileOperationsService.CopyOrMoveItemsWithProgress(
                    new[] { bigFile }, dstDir, move: false, progress: progress, cancellationToken: CancellationToken.None);
                AssertTrue(copyOutcome.Success, "Streaming copy should succeed: " + copyOutcome.Message);
                AssertTrue(reports.Count >= 2, "Streaming copy should emit multiple progress updates.");
                AssertTrue(reports[reports.Count - 1].Percent >= 99.9, "Final progress should reach 100%.");
                AssertTrue(File.Exists(Path.Combine(dstDir, "payload.bin")), "Copied payload should exist.");

                // 3. Cancellation mid-copy cleans up partial destination file
                using (var cts = new CancellationTokenSource()) {
                    bool threwCancel = false;
                    var cancelProgress = new SynchronousProgress<FileTransferProgress>(_ => cts.Cancel());
                    string cancelDir = Path.Combine(tempDir, "cancelDst");
                    Directory.CreateDirectory(cancelDir);
                    try {
                        FileOperationsService.CopyOrMoveItemsWithProgress(
                            new[] { bigFile }, cancelDir, move: false, progress: cancelProgress, cancellationToken: cts.Token);
                    } catch (OperationCanceledException) {
                        threwCancel = true;
                    }
                    AssertTrue(threwCancel, "Cancelled streaming transfer should throw OperationCanceledException.");
                    AssertTrue(!File.Exists(Path.Combine(cancelDir, "payload.bin")), "Partial destination file must be removed on cancellation.");
                }

                // 4. Duplicate item in place
                var dupOutcome = FileOperationsService.DuplicateItems(new[] { nestedFile });
                AssertTrue(dupOutcome.Success && dupOutcome.AffectedPaths.Count == 1, "Duplicate should succeed.");
                AssertTrue(File.Exists(dupOutcome.AffectedPaths[0]), "Duplicated file should exist on disk.");
            } finally {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void FolderIconFactoryEndToEnd() {
            AssertEqual(FolderGlyphKind.Downloads, FolderIconFactory.DetectGlyph(@"C:\Users\Demo\Downloads"), "Downloads glyph mismatch.");
            AssertEqual(FolderGlyphKind.Code, FolderIconFactory.DetectGlyph(@"C:\Repo\src"), "Code glyph mismatch.");
            AssertEqual(FolderGlyphKind.Pictures, FolderIconFactory.DetectGlyph(@"D:\Photos"), "Pictures glyph mismatch.");
            AssertEqual(FolderGlyphKind.Archive, FolderIconFactory.DetectGlyph(@"C:\App\dist"), "Archive glyph mismatch.");
            AssertEqual(FolderGlyphKind.Code, FolderIconFactory.DetectGlyph(@"C:\App\.vscode"), "VSCode glyph mismatch.");
            AssertEqual(FolderGlyphKind.Settings, FolderIconFactory.DetectGlyph(@"C:\App\.config"), "Settings glyph mismatch.");

            var blueBmp = FolderIconFactory.GetFolderIcon(FolderVisualStyle.MacBlue, FileTagColor.None, FolderGlyphKind.Code, 96);
            AssertTrue(blueBmp != null && blueBmp.IsFrozen && blueBmp.PixelWidth == 96 && blueBmp.PixelHeight == 96, "MacBlue folder icon failed.");

            var amberBmp = FolderIconFactory.GetFolderIcon(FolderVisualStyle.ClassicAmber, FileTagColor.None, FolderGlyphKind.None, 96);
            AssertTrue(amberBmp != null && amberBmp.IsFrozen && amberBmp.PixelWidth == 96, "ClassicAmber folder icon failed.");

            foreach (FileTagColor color in FileTagPalette.AllColors) {
                var tinted = FolderIconFactory.GetFolderIcon(FolderVisualStyle.MacBlue, color, FolderGlyphKind.Documents, 64);
                AssertTrue(tinted != null && tinted.IsFrozen && tinted.PixelWidth == 64, $"Tinted folder {color} failed.");
            }
        }

        private static void FileGroupingHelperEndToEnd() {
            DateTime now = new DateTime(2026, 6, 15, 12, 0, 0);
            var folder = new MyStruct { IsDirectory = true, X0 = "src", X4 = -1, ModifiedTime = now };
            var img = new MyStruct { IsDirectory = false, X0 = "a.png", X2 = "PNG", X4 = 5000, ModifiedTime = now.AddDays(-1), TagColor = FileTagColor.Red };
            var bigZip = new MyStruct { IsDirectory = false, X0 = "big.zip", X2 = "ZIP", X4 = 150L * 1024 * 1024, ModifiedTime = now.AddMonths(-2) };

            AssertEqual(LocalizationStrings.GroupKindFolders, FileGroupingHelper.ComputeGroupKey(folder, FileGroupMode.Kind, now), "Folder kind group mismatch.");
            AssertEqual(LocalizationStrings.GroupKindImages, FileGroupingHelper.ComputeGroupKey(img, FileGroupMode.Kind, now), "Image kind group mismatch.");
            AssertEqual(LocalizationStrings.GroupKindArchives, FileGroupingHelper.ComputeGroupKey(bigZip, FileGroupMode.Kind, now), "Archive kind group mismatch.");

            AssertEqual(LocalizationStrings.GroupDateToday, FileGroupingHelper.ComputeGroupKey(folder, FileGroupMode.ModifiedDate, now), "Today date group mismatch.");
            AssertEqual(LocalizationStrings.GroupDateYesterday, FileGroupingHelper.ComputeGroupKey(img, FileGroupMode.ModifiedDate, now), "Yesterday date group mismatch.");
            AssertEqual(LocalizationStrings.GroupSizeHuge, FileGroupingHelper.ComputeGroupKey(bigZip, FileGroupMode.SizeBucket, now), "Huge size group mismatch.");
            AssertEqual(FileTagPalette.GetDisplayName(FileTagColor.Red), FileGroupingHelper.ComputeGroupKey(img, FileGroupMode.TagColor, now), "Tag group mismatch.");

            FileGroupingHelper.UpdateRelativeSizeBars(new[] { folder, img, bigZip });
            AssertTrue(bigZip.RelativeSizeRatio > 0.99, "Largest item should have ~1.0 relative size ratio.");
            AssertTrue(folder.RelativeSizeRatio == 0, "Uncalculated folder should have 0 size bar ratio.");
        }

        private static void FolderCompareEngineEndToEnd() {
            string tempDir = CreateTempDirectory();
            try {
                string left = Path.Combine(tempDir, "left");
                string right = Path.Combine(tempDir, "right");
                Directory.CreateDirectory(Path.Combine(left, "sub"));
                Directory.CreateDirectory(Path.Combine(right, "sub"));

                DateTime tOld = new DateTime(2025, 1, 1, 10, 0, 0, DateTimeKind.Utc);
                DateTime tNew = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);

                // Identical
                File.WriteAllText(Path.Combine(left, "same.txt"), "same-data");
                File.WriteAllText(Path.Combine(right, "same.txt"), "same-data");
                File.SetLastWriteTimeUtc(Path.Combine(left, "same.txt"), tOld);
                File.SetLastWriteTimeUtc(Path.Combine(right, "same.txt"), tOld);

                // LeftOnly
                File.WriteAllText(Path.Combine(left, "sub", "only_left.txt"), "L");

                // RightOnly
                File.WriteAllText(Path.Combine(right, "only_right.txt"), "R");

                // LeftNewer
                File.WriteAllText(Path.Combine(left, "doc.txt"), "newer-left");
                File.WriteAllText(Path.Combine(right, "doc.txt"), "older-right");
                File.SetLastWriteTimeUtc(Path.Combine(left, "doc.txt"), tNew);
                File.SetLastWriteTimeUtc(Path.Combine(right, "doc.txt"), tOld);

                // Same size & timestamp, different content (detected by SHA-256)
                File.WriteAllText(Path.Combine(left, "hash.txt"), "AAAA");
                File.WriteAllText(Path.Combine(right, "hash.txt"), "BBBB");
                File.SetLastWriteTimeUtc(Path.Combine(left, "hash.txt"), tOld);
                File.SetLastWriteTimeUtc(Path.Combine(right, "hash.txt"), tOld);

                var diffs = FolderCompareEngine.Compare(left, right, new FolderCompareOptions { Recursive = true, UseContentHash = true });
                AssertEqual(FolderDiffKind.Identical, diffs.Single(d => d.RelativePath == "same.txt").DiffKind, "same.txt should be identical.");
                AssertEqual(FolderDiffKind.LeftOnly, diffs.Single(d => d.RelativePath.EndsWith("only_left.txt")).DiffKind, "only_left.txt mismatch.");
                AssertEqual(FolderDiffKind.RightOnly, diffs.Single(d => d.RelativePath == "only_right.txt").DiffKind, "only_right.txt mismatch.");
                AssertEqual(FolderDiffKind.LeftNewer, diffs.Single(d => d.RelativePath == "doc.txt").DiffKind, "doc.txt should be LeftNewer.");
                AssertEqual(FolderDiffKind.Different, diffs.Single(d => d.RelativePath == "hash.txt").DiffKind, "hash.txt should be Different via SHA-256.");

                // Execute bidirectional keep-newer sync
                var syncRes = FolderCompareEngine.ExecuteSync(diffs, left, right, FolderSyncDirection.BidirectionalKeepNewer);
                AssertTrue(syncRes.Success && syncRes.UpdatedFiles >= 3, "Bidirectional sync should update missing and newer files.");
                AssertTrue(File.Exists(Path.Combine(right, "sub", "only_left.txt")), "LeftOnly file should be copied to right.");
                AssertTrue(File.Exists(Path.Combine(left, "only_right.txt")), "RightOnly file should be copied to left.");
                AssertEqual("newer-left", File.ReadAllText(Path.Combine(right, "doc.txt")), "LeftNewer should overwrite older right copy.");
            } finally {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void DuplicateFinderEngineEndToEnd() {
            string tempDir = CreateTempDirectory();
            try {
                string sub = Path.Combine(tempDir, "nested");
                Directory.CreateDirectory(sub);

                // Build a 32 KB file so head (8KB) and tail (8KB) match, but middle differs (tests Stage 3 zero-false-positive!)
                byte[] baseBuf = new byte[32 * 1024];
                for (int i = 0; i < baseBuf.Length; i++) baseBuf[i] = (byte)(i % 251);
                byte[] diffMidBuf = (byte[])baseBuf.Clone();
                diffMidBuf[16 * 1024] ^= 0xFF;

                string orig = Path.Combine(tempDir, "photo.bin");
                string dupCopy = Path.Combine(sub, "photo_copy.bin");
                string falsePositiveTrap = Path.Combine(tempDir, "photo_same_edges.bin");

                File.WriteAllBytes(orig, baseBuf);
                File.WriteAllBytes(dupCopy, baseBuf);
                File.WriteAllBytes(falsePositiveTrap, diffMidBuf);

                File.SetLastWriteTimeUtc(orig, new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc));
                File.SetLastWriteTimeUtc(dupCopy, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

                var groups = DuplicateFinderEngine.FindDuplicates(tempDir);
                AssertEqual(1, groups.Count, "Should find exactly 1 true duplicate group (trap must be rejected by Stage 3).");
                AssertEqual(2, groups[0].Files.Count, "Duplicate group should contain exactly the 2 identical files.");
                AssertEqual(baseBuf.Length, groups[0].ReclaimableBytes, "Reclaimable bytes mismatch.");

                // KeepNewest keeps dupCopy (2026) and checks orig (2025) for removal
                DuplicateFinderEngine.ApplyKeepStrategy(groups, DuplicateKeepStrategy.KeepNewest);
                AssertTrue(groups[0].Files.Single(f => f.FullPath == orig).IsCheckedForRemoval, "KeepNewest should mark older file for removal.");
                AssertTrue(!groups[0].Files.Single(f => f.FullPath == dupCopy).IsCheckedForRemoval, "KeepNewest should keep newer file.");

                // KeepShortestPath keeps orig (shorter path) and checks nested dupCopy
                DuplicateFinderEngine.ApplyKeepStrategy(groups, DuplicateKeepStrategy.KeepShortestPath);
                AssertTrue(!groups[0].Files.Single(f => f.FullPath == orig).IsCheckedForRemoval, "KeepShortestPath should keep root file.");
                AssertTrue(groups[0].Files.Single(f => f.FullPath == dupCopy).IsCheckedForRemoval, "KeepShortestPath should mark nested copy for removal.");
            } finally {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void CodeSyntaxHighlighterEndToEnd() {
            var csSpans = CodeSyntaxHighlighter.Tokenize("public class Foo { // comment\n int x = 42; string s = \"hi\"; }", ".cs");
            AssertTrue(csSpans.Any(s => s.Kind == SyntaxTokenKind.Keyword && s.Text == "public"), "C# keyword should be highlighted.");
            AssertTrue(csSpans.Any(s => s.Kind == SyntaxTokenKind.Comment && s.Text.StartsWith("//")), "C# comment should be highlighted.");
            AssertTrue(csSpans.Any(s => s.Kind == SyntaxTokenKind.String && s.Text == "\"hi\""), "C# string should be highlighted.");
            AssertTrue(csSpans.Any(s => s.Kind == SyntaxTokenKind.Number && s.Text == "42"), "C# number should be highlighted.");

            var jsonSpans = CodeSyntaxHighlighter.Tokenize("{\"theme\": \"dark\", \"width\": 1280}", ".json");
            AssertTrue(jsonSpans.Any(s => s.Kind == SyntaxTokenKind.TagOrKey && s.Text == "\"theme\""), "JSON key should be highlighted.");
            AssertTrue(jsonSpans.Any(s => s.Kind == SyntaxTokenKind.String && s.Text == "\"dark\""), "JSON string value should be highlighted.");
        }

        private static void DiskSpaceAnalyzerEndToEnd() {
            string tempDir = CreateTempDirectory();
            try {
                string d1 = Path.Combine(tempDir, "BigDir");
                string d2 = Path.Combine(tempDir, "SmallDir");
                Directory.CreateDirectory(d1);
                Directory.CreateDirectory(d2);
                File.WriteAllBytes(Path.Combine(d1, "a.bin"), new byte[10000]);
                File.WriteAllBytes(Path.Combine(d2, "b.bin"), new byte[3000]);
                File.WriteAllBytes(Path.Combine(tempDir, "root.bin"), new byte[2000]);

                DiskSpaceNode tree = DiskSpaceAnalyzer.Analyze(tempDir);
                AssertTrue(tree != null, "DiskSpaceAnalyzer root should not be null.");
                AssertEqual(15000L, tree.SizeBytes, "Total tree bytes mismatch.");
                AssertEqual(3, tree.FileCount, "Total file count mismatch.");
                AssertEqual(2, tree.DirectoryCount, "Total dir count mismatch.");
                AssertEqual("BigDir", tree.Children[0].Name, "Largest child should sort first.");

                var tiles = DiskSpaceAnalyzer.ComputeTreemapLayout(tree, 600, 400, gap: 4.0);
                AssertEqual(3, tiles.Count, "Should produce 3 treemap tiles.");
                double shareSum = tiles.Sum(t => t.ShareRatio);
                AssertTrue(Math.Abs(shareSum - 1.0) < 0.01, "Treemap tile shares should sum to 1.0.");
                foreach (var t in tiles) {
                    AssertTrue(t.X >= 0 && t.Y >= 0 && t.X + t.Width <= 600.5 && t.Y + t.Height <= 400.5, "Treemap tile out of canvas bounds.");
                    AssertTrue(t.Width > 0 && t.Height > 0, "Treemap tile must have positive dimensions.");
                }
            } finally {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void ImageBatchConverterEndToEnd() {
            string tempDir = CreateTempDirectory();
            try {
                // Create a 100x50 PNG programmatically
                string srcPng = Path.Combine(tempDir, "sample.png");
                byte[] pixels = new byte[100 * 50 * 4];
                for (int i = 0; i < pixels.Length; i += 4) {
                    pixels[i] = 240; pixels[i + 1] = 130; pixels[i + 2] = 60; pixels[i + 3] = 255;
                }
                var bmp = System.Windows.Media.Imaging.BitmapSource.Create(
                    100, 50, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, 100 * 4);
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                using (var fs = new FileStream(srcPng, FileMode.Create, FileAccess.Write)) {
                    enc.Save(fs);
                }

                // Convert to JPEG scaled 50% -> 50x25 into subfolder
                var res = ImageBatchConverter.ConvertBatch(new[] { srcPng }, new ImageConvertOptions {
                    TargetFormat = ImageTargetFormat.Jpeg,
                    JpegQuality = 85,
                    ResizeMode = ImageResizeMode.ScalePercent,
                    ScalePercent = 50,
                    OutputToSubfolder = true
                });

                AssertTrue(res.Success && res.CreatedPaths.Count == 1, "Image conversion should succeed.");
                string outJpg = res.CreatedPaths[0];
                AssertTrue(outJpg.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) && File.Exists(outJpg), "Output JPEG should exist.");

                using (var fs = new FileStream(outJpg, FileMode.Open, FileAccess.Read)) {
                    var dec = System.Windows.Media.Imaging.BitmapDecoder.Create(fs, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                    AssertEqual(50, dec.Frames[0].PixelWidth, "Resized width mismatch.");
                    AssertEqual(25, dec.Frames[0].PixelHeight, "Resized height mismatch.");
                }
            } finally {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TypeAheadMatchWorks() {
            var items = new[] {
                new MyStruct { X0 = "assets" },
                new MyStruct { X0 = "MyControls" },
                new MyStruct { X0 = "Controls" }
            };
            var match = FileGroupingHelper.FindTypeAheadMatch(items, "con");
            AssertTrue(match != null && match.X0 == "Controls", "Type-Ahead should prioritize prefix match 'Controls' over substring 'MyControls'.");
        }

        private static void FileOperationsConflictResolutionEndToEnd() {
            string tempDir = CreateTempDirectory();
            try {
                string srcDir = Path.Combine(tempDir, "src");
                string dstDir = Path.Combine(tempDir, "dst");
                Directory.CreateDirectory(srcDir);
                Directory.CreateDirectory(dstDir);

                string srcA = Path.Combine(srcDir, "a.txt");
                string srcB = Path.Combine(srcDir, "b.txt");
                string dstA = Path.Combine(dstDir, "a.txt");
                string dstB = Path.Combine(dstDir, "b.txt");

                File.WriteAllText(srcA, "NEW_A");
                File.WriteAllText(srcB, "NEW_B");
                File.WriteAllText(dstA, "OLD_A");
                File.WriteAllText(dstB, "OLD_B");

                // 1) Skip all
                int prompts = 0;
                var skipRes = FileOperationsService.CopyOrMoveItems(
                    new[] { srcA, srcB },
                    dstDir,
                    move: false,
                    conflictResolver: info => {
                        prompts++;
                        return new FileConflictResolution(FileConflictAction.Skip, applyToAll: true);
                    });
                AssertTrue(skipRes.Success, "Skip-all transfer should succeed cleanly.");
                AssertEqual(1, prompts, "ApplyToAll should only prompt once.");
                AssertEqual("OLD_A", File.ReadAllText(dstA), "Skipped file A should remain untouched.");
                AssertEqual("OLD_B", File.ReadAllText(dstB), "Skipped file B should remain untouched.");

                // 2) Replace
                var replaceRes = FileOperationsService.CopyOrMoveItems(
                    new[] { srcA },
                    dstDir,
                    move: false,
                    conflictResolver: _ => new FileConflictResolution(FileConflictAction.Replace));
                AssertTrue(replaceRes.Success, "Replace transfer should succeed.");
                AssertEqual("NEW_A", File.ReadAllText(dstA), "Replaced file A should contain new contents.");

                // 3) KeepBoth
                var keepBothRes = FileOperationsService.CopyOrMoveItems(
                    new[] { srcB },
                    dstDir,
                    move: false,
                    conflictResolver: _ => new FileConflictResolution(FileConflictAction.KeepBoth));
                AssertTrue(keepBothRes.Success && keepBothRes.AffectedPaths.Count == 1, "KeepBoth should create a renamed copy.");
                AssertEqual("OLD_B", File.ReadAllText(dstB), "Original dstB must stay intact.");
                AssertEqual("NEW_B", File.ReadAllText(keepBothRes.AffectedPaths[0]), "Renamed copy should have new contents.");

                // 4) Same-folder copy should auto-KeepBoth WITHOUT invoking conflictResolver
                int sameFolderPrompts = 0;
                var sameRes = FileOperationsService.CopyOrMoveItems(
                    new[] { srcA },
                    srcDir,
                    move: false,
                    conflictResolver: _ => {
                        sameFolderPrompts++;
                        return new FileConflictResolution(FileConflictAction.Skip);
                    });
                AssertTrue(sameRes.Success && sameRes.AffectedPaths.Count == 1, "Same-folder copy should auto-create unique duplicate.");
                AssertEqual(0, sameFolderPrompts, "Same-folder copy should not trigger conflict dialog.");
            } finally {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void SmartPathInputAndAutocompleteEndToEnd() {
            string tempDir = CreateTempDirectory();
            try {
                string d1 = Path.Combine(tempDir, "AlphaDocs");
                string d2 = Path.Combine(tempDir, "AlphaImages");
                string d3 = Path.Combine(tempDir, "Beta");
                Directory.CreateDirectory(d1);
                Directory.CreateDirectory(d2);
                Directory.CreateDirectory(d3);

                // Quoted path stripping
                string quoted = $"  \"{d1}\"  ";
                AssertEqual(d1, FileOperationsService.ResolveSmartDirectoryInput(quoted), "Quotes should be stripped cleanly.");

                // Home alias
                string userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                AssertEqual(userHome, FileOperationsService.ResolveSmartDirectoryInput("~"), "Tilde should resolve to UserProfile.");

                // Autocomplete prefix matching
                var matches = FileOperationsService.GetDirectoryAutocompleteMatches(Path.Combine(tempDir, "alp"));
                AssertEqual(2, matches.Count, "Autocomplete should find 2 Alpha* folders.");
                AssertEqual(d1, matches[0], "First autocomplete match should be AlphaDocs.");
                AssertEqual(d2, matches[1], "Second autocomplete match should be AlphaImages.");
            } finally {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void InlineRenameSelectionRangeCyclesCleanly() {
            var s0 = FileOperationsService.ComputeRenameSelectionRange("report.final.pdf", isDirectory: false, stage: 0);
            AssertEqual(0, s0.Item1, "Stage 0 start");
            AssertEqual(12, s0.Item2, "Stage 0 should select 'report.final'");

            var s1 = FileOperationsService.ComputeRenameSelectionRange("report.final.pdf", isDirectory: false, stage: 1);
            AssertEqual(0, s1.Item1, "Stage 1 start");
            AssertEqual(16, s1.Item2, "Stage 1 should select full filename");

            var s2 = FileOperationsService.ComputeRenameSelectionRange("report.final.pdf", isDirectory: false, stage: 2);
            AssertEqual(13, s2.Item1, "Stage 2 start");
            AssertEqual(3, s2.Item2, "Stage 2 should select extension 'pdf'");

            var dirRange = FileOperationsService.ComputeRenameSelectionRange("v0.2.0", isDirectory: true, stage: 0);
            AssertEqual(0, dirRange.Item1, "Dir start");
            AssertEqual(6, dirRange.Item2, "Directory should always select full name even with dots");
        }

        private static void ClipboardTextSaveAndCustomFileCreationWorks() {
            string tempDir = CreateTempDirectory();
            try {
                var textOut = FileOperationsService.SaveClipboardTextAsFile(tempDir, "Hello WinFinder!");
                AssertTrue(textOut.Success && textOut.AffectedPaths.Count == 1, "Saving clipboard text should succeed.");
                AssertEqual("Hello WinFinder!", File.ReadAllText(textOut.AffectedPaths[0]), "Saved text content mismatch.");

                var mdOut = FileOperationsService.CreateNewFile(tempDir, "notes.md");
                AssertTrue(mdOut.Success && File.Exists(mdOut.AffectedPaths[0]), "Creating markdown file should succeed.");
                AssertEqual("notes.md", mdOut.Message, "Created filename mismatch.");
            } finally {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void QuickJumpScoringRanksMatchesIntelligently() {
            var exact = new WinFinder.Controls.QuickJumpEntry { Category = "Folder", Title = "docs", Subtitle = @"C:\docs" };
            var prefix = new WinFinder.Controls.QuickJumpEntry { Category = "Folder", Title = "docs_archive", Subtitle = @"C:\docs_archive" };
            var boundary = new WinFinder.Controls.QuickJumpEntry { Category = "Folder", Title = "my-docs", Subtitle = @"C:\my-docs" };
            var fuzzy = new WinFinder.Controls.QuickJumpEntry { Category = "Command", Title = "Duplicate Finder", Subtitle = "Ctrl+Shift+D" };

            int sExact = WinFinder.Controls.QuickJumpEntry.Score(exact, "docs");
            int sPrefix = WinFinder.Controls.QuickJumpEntry.Score(prefix, "docs");
            int sBoundary = WinFinder.Controls.QuickJumpEntry.Score(boundary, "docs");
            AssertTrue(sExact > sPrefix && sPrefix > sBoundary && sBoundary > 0, "Scoring must rank exact > prefix > word boundary.");

            int sFuzzy = WinFinder.Controls.QuickJumpEntry.Score(fuzzy, "dupf");
            AssertTrue(sFuzzy > 0, "Subsequence fuzzy query 'dupf' should match 'Duplicate Finder'.");
            AssertEqual(0, WinFinder.Controls.QuickJumpEntry.Score(fuzzy, "zzzzz"), "Unrelated query should score 0.");
        }

        private static void AppSettingsPersistsSortGroupAndSidebar() {
            string tempDir = CreateTempDirectory();
            try {
                string file = Path.Combine(tempDir, "settings_r2.json");
                var s = new AppSettings {
                    SortProperty = "X1",
                    SortDescending = true,
                    GroupMode = FileGroupMode.Kind,
                    IsSidebarVisible = false
                };
                s.Save(file);

                var loaded = AppSettings.Load(file);
                AssertEqual("X1", loaded.SortProperty, "SortProperty should persist.");
                AssertTrue(loaded.SortDescending, "SortDescending should persist.");
                AssertEqual(FileGroupMode.Kind, loaded.GroupMode, "GroupMode should persist.");
                AssertTrue(!loaded.IsSidebarVisible, "IsSidebarVisible should persist.");

                // Corrupt sort column must sanitize back to X0
                loaded.SortProperty = "INVALID_COL";
                loaded.Save(file);
                var sanitized = AppSettings.Load(file);
                AssertEqual("X0", sanitized.SortProperty, "Invalid SortProperty should sanitize to X0.");
            } finally {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void MyStructBuildsRichItemTooltip() {
            var item = new MyStruct {
                X0 = "spec.pdf",
                X2 = "PDF",
                SizeDisplay = "1.5 MB",
                X1 = "2026-12-17 10:00",
                FullPath = @"C:\Work\spec.pdf"
            };
            string tip = item.ItemTooltip;
            AssertTrue(tip.Contains("spec.pdf") && tip.Contains("PDF") && tip.Contains("1.5 MB") && tip.Contains(@"C:\Work\spec.pdf"),
                "ItemTooltip should include filename, kind, size, and full path.");
        }

        private static string CreateTempDirectory() {
            string path = Path.Combine(Path.GetTempPath(), "WinFinder.Tests." + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private static void TryDelete(string path) {
            try {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path)) {
                    File.Delete(path);
                }
            } catch {
            }
        }

        private static void TryDeleteDirectory(string path) {
            try {
                if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path)) {
                    Directory.Delete(path, true);
                }
            } catch {
            }
        }

        private static void AssertEqual<T>(T expected, T actual, string message) {
            if (!EqualityComparer<T>.Default.Equals(expected, actual)) {
                throw new InvalidOperationException($"{message} Expected '{expected}', actual '{actual}'.");
            }
        }

        private static void AssertSequence<T>(IReadOnlyList<T> expected, IReadOnlyList<T> actual) {
            if (expected.Count != actual.Count) {
                throw new InvalidOperationException($"Sequence length mismatch. Expected {expected.Count}, actual {actual.Count}.");
            }

            for (int i = 0; i < expected.Count; i++) {
                if (!EqualityComparer<T>.Default.Equals(expected[i], actual[i])) {
                    throw new InvalidOperationException($"Sequence mismatch at {i}. Expected '{expected[i]}', actual '{actual[i]}'.");
                }
            }
        }

        private static void AssertTrue(bool condition, string message) {
            if (!condition) {
                throw new InvalidOperationException(message);
            }
        }

        private sealed class SortProbe {
            public string Name { get; set; }
        }
    }
}
