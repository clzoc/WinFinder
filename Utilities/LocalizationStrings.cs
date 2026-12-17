using System;
using System.Globalization;

namespace WinFinder.Utilities {
    public static class LocalizationStrings {
        private static bool IsChinese => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase);

        public static string AppTitle => "WinFinder";
        public static string CommonPlacesTitle => IsChinese ? "个人收藏" : "Favorites";
        public static string LocationsTitle => IsChinese ? "位置" : "Locations";
        public static string ColumnNameHeader => IsChinese ? "名称" : "Name";
        public static string ColumnDateHeader => IsChinese ? "修改日期" : "Date Modified";
        public static string ColumnTypeHeader => IsChinese ? "种类" : "Kind";
        public static string ColumnSizeHeader => IsChinese ? "大小" : "Size";

        public static string Desktop => IsChinese ? "桌面" : "Desktop";
        public static string Downloads => IsChinese ? "下载" : "Downloads";
        public static string Music => IsChinese ? "音乐" : "Music";
        public static string Pictures => IsChinese ? "图片" : "Pictures";
        public static string Videos => IsChinese ? "视频" : "Videos";
        public static string Documents => IsChinese ? "文稿" : "Documents";

        public static string FolderType => IsChinese ? "文件夹" : "Folder";
        public static string FileType => IsChinese ? "文件" : "File";

        public static string TooltipBack => IsChinese ? "后退 (Alt+←)" : "Back (Alt+Left)";
        public static string TooltipForward => IsChinese ? "前进 (Alt+→)" : "Forward (Alt+Right)";
        public static string TooltipUp => IsChinese ? "上一级目录 (Alt+↑)" : "Up One Level (Alt+Up)";
        public static string TooltipRefresh => IsChinese ? "刷新 (F5)" : "Refresh (F5)";
        public static string TooltipListView => IsChinese ? "列表视图 (Ctrl+1)" : "List View (Ctrl+1)";
        public static string TooltipGridView => IsChinese ? "图标网格视图 (Ctrl+2)" : "Grid View (Ctrl+2)";
        public static string TooltipNewFolder => IsChinese ? "新建文件夹 (Ctrl+Shift+N)" : "New Folder (Ctrl+Shift+N)";
        public static string TooltipHiddenFiles => IsChinese ? "显示/隐藏隐藏文件 (Ctrl+Shift+.)" : "Show/Hide Hidden Files (Ctrl+Shift+.)";
        public static string TooltipPreview => IsChinese ? "快速查看 / 信息检查器 (Space)" : "Quick Look / Inspector (Space)";
        public static string TooltipDualPane => IsChinese ? "切换双窗格 (Ctrl+\\)" : "Toggle Dual Pane (Ctrl+\\)";
        public static string TooltipSplitOrientation => IsChinese ? "切换左右/上下分屏" : "Switch Horizontal/Vertical Split";
        public static string TooltipSearchPlaceholder => IsChinese ? "搜索文件... (Ctrl+F)" : "Search files... (Ctrl+F)";
        public static string TooltipSearchScopeGlobal => IsChinese ? "全局搜索 (Everything) — 点击切换为当前目录" : "Global Search (Everything) — Click for Current Folder";
        public static string TooltipSearchScopeFolder => IsChinese ? "当前目录搜索 — 点击切换为全局搜索" : "Current Folder Search — Click for Global Search";
        public static string SearchScopeGlobalShort => IsChinese ? "全局" : "All";
        public static string SearchScopeFolderShort => IsChinese ? "当前" : "Here";
        public static string TooltipEditPath => IsChinese ? "点击编辑路径 (Ctrl+L)" : "Click to edit path (Ctrl+L)";
        public static string TooltipGridSmaller => IsChinese ? "缩小图标" : "Smaller Icons";
        public static string TooltipGridLarger => IsChinese ? "放大图标" : "Larger Icons";
        public static string ThemeAutoLabel => IsChinese ? "自动" : "Auto";
        public static string ThemeLightTooltip => IsChinese ? "浅色模式" : "Light Mode";
        public static string ThemeDarkTooltip => IsChinese ? "深色模式" : "Dark Mode";

        public static string MenuOpen => IsChinese ? "打开" : "Open";
        public static string MenuQuickLook => IsChinese ? "快速查看 (Space)" : "Quick Look (Space)";
        public static string MenuOpenContainingFolder => IsChinese ? "定位到所在文件夹" : "Go to Enclosing Folder";
        public static string MenuRevealInExplorer => IsChinese ? "在文件资源管理器中显示" : "Reveal in Explorer";
        public static string MenuOpenInTerminal => IsChinese ? "在终端中打开" : "Open in Terminal";
        public static string MenuCopy => IsChinese ? "复制" : "Copy";
        public static string MenuCut => IsChinese ? "剪切" : "Cut";
        public static string MenuPaste => IsChinese ? "粘贴" : "Paste";
        public static string MenuCopyPath => IsChinese ? "复制路径" : "Copy Path";
        public static string MenuRename => IsChinese ? "重命名" : "Rename";
        public static string MenuDelete => IsChinese ? "移到回收站" : "Move to Recycle Bin";
        public static string MenuPermanentDelete => IsChinese ? "永久删除" : "Delete Permanently";
        public static string MenuProperties => IsChinese ? "属性" : "Properties";
        public static string MenuNewFolder => IsChinese ? "新建文件夹" : "New Folder";
        public static string MenuNewTextFile => IsChinese ? "新建文本文档" : "New Text Document";
        public static string MenuSortBy => IsChinese ? "排序方式" : "Sort By";
        public static string MenuAscending => IsChinese ? "升序" : "Ascending";
        public static string MenuDescending => IsChinese ? "降序" : "Descending";
        public static string MenuView => IsChinese ? "视图" : "View";
        public static string MenuViewList => IsChinese ? "列表" : "List";
        public static string MenuViewGrid => IsChinese ? "图标网格" : "Grid";
        public static string MenuShowHidden => IsChinese ? "显示隐藏文件" : "Show Hidden Files";
        public static string MenuRefresh => IsChinese ? "刷新" : "Refresh";
        public static string MenuSelectAll => IsChinese ? "全选" : "Select All";
        public static string MenuOpenInOtherPane => IsChinese ? "在另一窗格中打开" : "Open in Other Pane";

        public static string DefaultNewFolderName => IsChinese ? "新建文件夹" : "New Folder";
        public static string DefaultNewFileName => IsChinese ? "新建文本文档.txt" : "New Document.txt";
        public static string RenameTitle => IsChinese ? "重命名" : "Rename";
        public static string RenamePrompt => IsChinese ? "请输入新名称：" : "Enter a new name:";
        public static string Confirm => IsChinese ? "确定" : "OK";
        public static string Cancel => IsChinese ? "取消" : "Cancel";
        public static string DeleteConfirmTitle => IsChinese ? "确认删除" : "Confirm Delete";
        public static string PermanentDeleteConfirmTitle => IsChinese ? "确认永久删除" : "Confirm Permanent Delete";

        public static string DeleteConfirmMessage(int count, string singleName, bool permanent) {
            if (IsChinese) {
                string target = count == 1 ? $"“{singleName}”" : $"选中的 {count} 个项目";
                return permanent
                    ? $"确定要永久删除 {target} 吗？此操作无法撤销。"
                    : $"确定要将 {target} 移到回收站吗？";
            } else {
                string target = count == 1 ? $"\"{singleName}\"" : $"{count} selected items";
                return permanent
                    ? $"Permanently delete {target}? This action cannot be undone."
                    : $"Move {target} to the Recycle Bin?";
            }
        }

        public static string EmptyFolderTitle => IsChinese ? "此文件夹为空" : "This folder is empty";
        public static string EmptyFolderSubtitle => IsChinese ? "右键新建文件夹，或拖拽文件到此处" : "Right-click to create a folder, or drop files here";
        public static string EmptySearchTitle => IsChinese ? "未找到匹配项" : "No matching items";
        public static string EmptySearchSubtitle => IsChinese ? "尝试更换关键词，或切换搜索范围" : "Try a different keyword or switch search scope";
        public static string SearchingTitle => IsChinese ? "正在搜索..." : "Searching...";
        public static string LoadingTitle => IsChinese ? "正在加载..." : "Loading...";
        public static string AccessDeniedTitle => IsChinese ? "无法访问此目录" : "Unable to access this folder";
        public static string ExitSearchLabel => IsChinese ? "退出搜索" : "Exit Search";

        public static string PreviewTitle => IsChinese ? "快速查看" : "Quick Look";
        public static string PreviewEmptyHint => IsChinese ? "选中文件或文件夹以查看预览与详细信息" : "Select a file or folder to inspect";
        public static string PreviewKindLabel => IsChinese ? "种类" : "Kind";
        public static string PreviewSizeLabel => IsChinese ? "大小" : "Size";
        public static string PreviewDimensionsLabel => IsChinese ? "尺寸" : "Dimensions";
        public static string PreviewModifiedLabel => IsChinese ? "修改时间" : "Modified";
        public static string PreviewCreatedLabel => IsChinese ? "创建时间" : "Created";
        public static string PreviewLocationLabel => IsChinese ? "位置" : "Location";
        public static string PreviewContentsLabel => IsChinese ? "包含" : "Contents";
        public static string PreviewBinaryHint => IsChinese ? "此文件格式暂无文本预览" : "No text preview available for this file";

        public static string FolderContentsSummary(int folders, int files) {
            return IsChinese ? $"{folders} 个文件夹，{files} 个文件" : $"{folders} folders, {files} files";
        }

        public static string MultiSelectionTitle(int count) {
            return IsChinese ? $"已选择 {count} 个项目" : $"{count} Items Selected";
        }

        public static string ToastCopied(int count) => IsChinese ? $"已复制 {count} 个项目" : $"Copied {count} item(s)";
        public static string ToastCut(int count) => IsChinese ? $"已剪切 {count} 个项目" : $"Cut {count} item(s)";
        public static string ToastPasted(int count, bool moved) => IsChinese
            ? (moved ? $"已移动 {count} 个项目" : $"已粘贴 {count} 个项目")
            : (moved ? $"Moved {count} item(s)" : $"Pasted {count} item(s)");
        public static string ToastPathCopied => IsChinese ? "已复制路径到剪贴板" : "Path copied to clipboard";
        public static string ToastDeleted(int count, bool permanent) => IsChinese
            ? (permanent ? $"已永久删除 {count} 个项目" : $"已将 {count} 个项目移到回收站")
            : (permanent ? $"Permanently deleted {count} item(s)" : $"Moved {count} item(s) to Recycle Bin");
        public static string ToastRenamed(string newName) => IsChinese ? $"已重命名为 {newName}" : $"Renamed to {newName}";
        public static string ToastCreated(string name) => IsChinese ? $"已创建 {name}" : $"Created {name}";
        public static string ToastPathNotFound(string path) => IsChinese ? $"路径不存在：{path}" : $"Path not found: {path}";
        public static string ToastHiddenToggled(bool visible) => IsChinese
            ? (visible ? "已显示隐藏文件" : "已隐藏隐藏文件")
            : (visible ? "Showing hidden files" : "Hiding hidden files");

        public static string DriveLabel(string name, string volumeLabel = null) {
            if (!string.IsNullOrWhiteSpace(volumeLabel)) {
                return $"{volumeLabel} ({name})";
            }
            return IsChinese ? $"本地磁盘 ({name})" : $"Local Disk ({name})";
        }

        public static string DriveUsage(string total, string free) {
            return IsChinese ? $"可用 {free} / 共 {total}" : $"{free} free of {total}";
        }

        public static string SearchResults(string query) {
            return IsChinese ? $"搜索：{query}" : $"Search: {query}";
        }

        public static string ItemsSummary(int total, int selected, string selectedSizeText = null) {
            if (IsChinese) {
                if (selected <= 0) {
                    return $"共 {total} 项";
                }
                return string.IsNullOrWhiteSpace(selectedSizeText)
                    ? $"共 {total} 项 · 已选 {selected} 项"
                    : $"共 {total} 项 · 已选 {selected} 项 ({selectedSizeText})";
            } else {
                if (selected <= 0) {
                    return $"{total} items";
                }
                return string.IsNullOrWhiteSpace(selectedSizeText)
                    ? $"{total} items · {selected} selected"
                    : $"{total} items · {selected} selected ({selectedSizeText})";
            }
        }

        public static string ScrollSelectionError => IsChinese ? "滚动到选中项错误" : "Failed to scroll to selection";

        // Pro Features: Tabs, Columns View, Flat View, Quick Filter, Tags, Batch Rename, Archive, Hash
        public static string TooltipColumnView => IsChinese ? "分栏视图 / Miller Columns (Ctrl+3)" : "Column View / Miller Columns (Ctrl+3)";
        public static string TooltipFlatView => IsChinese ? "扁平视图：平铺所有子目录文件 (Ctrl+Shift+F)" : "Flat View: Flatten all subfolders (Ctrl+Shift+F)";
        public static string TooltipQuickFilter => IsChinese ? "当前目录即时过滤 (/)" : "Quick Filter current view (/)";
        public static string TooltipNewTab => IsChinese ? "新建标签页 (Ctrl+T)" : "New Tab (Ctrl+T)";
        public static string TooltipCloseTab => IsChinese ? "关闭标签页 (Ctrl+W)" : "Close Tab (Ctrl+W)";

        public static string QuickFilterPlaceholder => IsChinese ? "过滤当前列表（如 .png 或 关键词）... Esc 关闭" : "Filter current list (e.g. .png or keywords)... Esc to close";
        public static string FlatViewBadge => IsChinese ? "扁平视图" : "Flat View";
        public static string ExitFlatView => IsChinese ? "退出扁平" : "Exit Flat";
        public static string FlatViewLoading => IsChinese ? "正在平铺子目录文件..." : "Flattening subdirectories...";

        public static string TagsSectionTitle => IsChinese ? "标签" : "Tags";
        public static string PinnedSectionTitle => IsChinese ? "已固定" : "Pinned";
        public static string TagRed => IsChinese ? "红色" : "Red";
        public static string TagOrange => IsChinese ? "橙色" : "Orange";
        public static string TagYellow => IsChinese ? "黄色" : "Yellow";
        public static string TagGreen => IsChinese ? "绿色" : "Green";
        public static string TagBlue => IsChinese ? "蓝色" : "Blue";
        public static string TagPurple => IsChinese ? "紫色" : "Purple";
        public static string TagGray => IsChinese ? "灰色" : "Gray";
        public static string TagNone => IsChinese ? "清除标签" : "Clear Tag";
        public static string TagCollectionTitle(string tagName) => IsChinese ? $"标签：{tagName}" : $"Tag: {tagName}";
        public static string EmptyTagTitle => IsChinese ? "暂无此标签的项目" : "No items with this tag";
        public static string EmptyTagSubtitle => IsChinese ? "右键任意文件或文件夹可添加彩色标签" : "Right-click any file or folder to assign a color tag";

        public static string MenuOpenInNewTab => IsChinese ? "在新标签页中打开" : "Open in New Tab";
        public static string MenuPinToSidebar => IsChinese ? "固定到侧边栏" : "Pin to Sidebar";
        public static string MenuUnpinFromSidebar => IsChinese ? "从侧边栏取消固定" : "Unpin from Sidebar";
        public static string MenuColorTags => IsChinese ? "彩色标签" : "Color Tags";
        public static string MenuBatchRename => IsChinese ? "批量重命名..." : "Batch Rename...";
        public static string MenuCopyToOtherPane => IsChinese ? "复制到另一窗格" : "Copy to Other Pane";
        public static string MenuMoveToOtherPane => IsChinese ? "移动到另一窗格" : "Move to Other Pane";
        public static string MenuCompressZip => IsChinese ? "压缩为 ZIP" : "Compress to ZIP";
        public static string MenuExtractHere => IsChinese ? "解压到当前文件夹" : "Extract Here";
        public static string MenuExtractToFolder => IsChinese ? "解压到同名文件夹" : "Extract to Subfolder";
        public static string MenuCreateHardLink => IsChinese ? "创建硬链接 (NTFS)" : "Create Hard Link";
        public static string MenuViewColumns => IsChinese ? "分栏 (Miller Columns)" : "Columns (Miller)";
        public static string MenuFlatView => IsChinese ? "扁平视图 (展开子目录)" : "Flat View (Subfolders)";
        public static string MenuQuickFilter => IsChinese ? "快速过滤..." : "Quick Filter...";

        public static string BatchRenameTitle => IsChinese ? "批量重命名" : "Batch Rename";
        public static string BatchRenameFindLabel => IsChinese ? "查找" : "Find";
        public static string BatchRenameReplaceLabel => IsChinese ? "替换为" : "Replace";
        public static string BatchRenameRegex => IsChinese ? "正则表达式" : "Regex";
        public static string BatchRenameCaseSensitive => IsChinese ? "区分大小写" : "Match Case";
        public static string BatchRenameIncludeExt => IsChinese ? "包含扩展名" : "Include Extension";
        public static string BatchRenamePrefixLabel => IsChinese ? "前缀" : "Prefix";
        public static string BatchRenameSuffixLabel => IsChinese ? "后缀" : "Suffix";
        public static string BatchRenameCaseLabel => IsChinese ? "大小写" : "Case";
        public static string BatchRenameCaseUnchanged => IsChinese ? "保持不变" : "Unchanged";
        public static string BatchRenameCaseLower => IsChinese ? "全部小写" : "lowercase";
        public static string BatchRenameCaseUpper => IsChinese ? "全部大写" : "UPPERCASE";
        public static string BatchRenameCaseTitle => IsChinese ? "首字母大写" : "Title Case";
        public static string BatchRenameNumberLabel => IsChinese ? "编号" : "Numbering";
        public static string BatchRenameNumberNone => IsChinese ? "无" : "None";
        public static string BatchRenameNumberPrefix => IsChinese ? "前缀编号" : "Prefix";
        public static string BatchRenameNumberSuffix => IsChinese ? "后缀编号" : "Suffix";
        public static string BatchRenameStartLabel => IsChinese ? "起始" : "Start";
        public static string BatchRenameDigitsLabel => IsChinese ? "位数" : "Digits";
        public static string BatchRenameBeforeCol => IsChinese ? "原名称" : "Original Name";
        public static string BatchRenameAfterCol => IsChinese ? "新名称预览" : "New Name Preview";
        public static string BatchRenameApply => IsChinese ? "应用重命名" : "Apply Rename";
        public static string BatchRenameConflictDuplicate => IsChinese ? "批量目标重名冲突" : "Duplicate target name";
        public static string BatchRenameConflictExists => IsChinese ? "磁盘上已存在同名文件" : "Target already exists";
        public static string BatchRenameSummary(int changed, int conflicts) => IsChinese
            ? $"将修改 {changed} 项" + (conflicts > 0 ? $" · {conflicts} 处冲突" : "")
            : $"{changed} item(s) will change" + (conflicts > 0 ? $" · {conflicts} conflict(s)" : "");

        public static string PreviewChecksumLabel => IsChinese ? "校验哈希" : "Checksum";
        public static string PreviewComputeSha256 => IsChinese ? "计算 SHA-256" : "Compute SHA-256";
        public static string PreviewComputeMd5 => IsChinese ? "计算 MD5" : "Compute MD5";
        public static string PreviewComputing => IsChinese ? "正在计算..." : "Computing...";
        public static string ToastHashCopied(string algo) => IsChinese ? $"已复制 {algo} 哈希值" : $"Copied {algo} hash";
        public static string ToastTagged(string tagName, int count) => IsChinese ? $"已标记 {count} 项为「{tagName}」" : $"Tagged {count} item(s) as {tagName}";
        public static string ToastPinned(string name) => IsChinese ? $"已固定「{name}」到侧边栏" : $"Pinned \"{name}\" to sidebar";
        public static string ToastUnpinned(string name) => IsChinese ? $"已取消固定「{name}」" : $"Unpinned \"{name}\"";
        public static string ToastCompressed(string zipName) => IsChinese ? $"已压缩为 {zipName}" : $"Compressed to {zipName}";
        public static string ToastExtracted(string target) => IsChinese ? $"已解压到 {target}" : $"Extracted to {target}";
        public static string ToastHardLinkCreated(string name) => IsChinese ? $"已创建硬链接 {name}" : $"Created hard link {name}";
        public static string ToastBatchRenamed(int count) => IsChinese ? $"已批量重命名 {count} 个项目" : $"Batch renamed {count} item(s)";
        public static string FilteredSummary(int shown, int total) => IsChinese ? $"筛选 {shown}/{total} 项" : $"Showing {shown} of {total}";

        // High-Frequency File Manager Features: Undo/Redo, Progress, Folder Sizes, Quick Jump, Preferences
        public static string TooltipQuickJump => IsChinese ? "快速跳转与命令面板 (Ctrl+P)" : "Quick Jump & Command Palette (Ctrl+P)";
        public static string TooltipPreferences => IsChinese ? "设置与缩略图诊断 (Ctrl+,)" : "Preferences & Diagnostics (Ctrl+,)";
        public static string TooltipUndo => IsChinese ? "撤销上一步文件操作 (Ctrl+Z)" : "Undo last file operation (Ctrl+Z)";

        public static string MenuOpenWith => IsChinese ? "打开方式..." : "Open With...";
        public static string MenuDuplicate => IsChinese ? "创建副本" : "Duplicate";
        public static string MenuCopyFileName => IsChinese ? "复制文件名" : "Copy File Name";
        public static string MenuCalculateFolderSizes => IsChinese ? "计算文件夹大小" : "Calculate Folder Sizes";
        public static string MenuSelectInvert => IsChinese ? "反选" : "Invert Selection";
        public static string MenuSelectSameExt => IsChinese ? "选中同后缀文件" : "Select Same Extension";
        public static string MenuUndo => IsChinese ? "撤销" : "Undo";
        public static string MenuRedo => IsChinese ? "重做" : "Redo";

        public static string ToastNothingToUndo => IsChinese ? "没有可撤销的文件操作" : "Nothing to undo";
        public static string ToastNothingToRedo => IsChinese ? "没有可重做的文件操作" : "Nothing to redo";
        public static string ToastUndone(string desc) => IsChinese ? $"已撤销：{desc}" : $"Undone: {desc}";
        public static string ToastRedone(string desc) => IsChinese ? $"已重做：{desc}" : $"Redone: {desc}";
        public static string ToastDuplicated(int count) => IsChinese ? $"已创建 {count} 个副本" : $"Duplicated {count} item(s)";
        public static string ToastFileNameCopied => IsChinese ? "已复制文件名到剪贴板" : "File name copied to clipboard";
        public static string ToastTransferCancelled => IsChinese ? "文件传输已取消" : "File transfer cancelled";
        public static string ToastFolderSizesDone(int count) => IsChinese ? $"已计算 {count} 个文件夹大小" : $"Calculated size for {count} folder(s)";
        public static string ToastCacheCleared(string freed) => IsChinese ? $"已清理缩略图缓存（释放 {freed}）" : $"Cleared thumbnail cache ({freed} freed)";

        public static string TransferCopying => IsChinese ? "正在复制" : "Copying";
        public static string TransferMoving => IsChinese ? "正在移动" : "Moving";

        public static string QuickJumpPlaceholder => IsChinese ? "输入目录、最近访问、收藏或命令... (Enter 跳转)" : "Jump to folder, recent, favorite, or command... (Enter)";
        public static string QuickJumpCategoryRecent => IsChinese ? "最近访问" : "Recent";
        public static string QuickJumpCategoryFavorite => IsChinese ? "收藏" : "Favorite";
        public static string QuickJumpCategoryDrive => IsChinese ? "磁盘" : "Drive";
        public static string QuickJumpCategoryCommand => IsChinese ? "命令" : "Command";

        public static string PreferencesTitle => IsChinese ? "偏好设置与缩略图服务诊断" : "Preferences & Thumbnail Diagnostics";
        public static string PreferencesGeneralSection => IsChinese ? "浏览与外观" : "Browsing & Appearance";
        public static string PreferencesShowHidden => IsChinese ? "显示隐藏文件 (Ctrl+Shift+.)" : "Show Hidden Files (Ctrl+Shift+.)";
        public static string PreferencesAutoFolderSize => IsChinese ? "快速查看自动统计文件夹大小" : "Auto-calculate folder size in Quick Look";
        public static string PreferencesDualPane => IsChinese ? "启用双窗格模式 (Ctrl+\\)" : "Enable Dual-Pane Mode (Ctrl+\\)";
        public static string PreferencesThumbnailSection => IsChinese ? "独立缩略图服务状态" : "Thumbnailer Service Diagnostics";
        public static string PreferencesCacheLocation => IsChinese ? "磁盘缓存目录" : "Disk Cache Directory";
        public static string PreferencesCacheSize => IsChinese ? "当前缓存占用" : "Current Cache Size";
        public static string PreferencesOpenCache => IsChinese ? "打开缓存目录" : "Open Cache Folder";
        public static string PreferencesClearCache => IsChinese ? "清理缩略图缓存" : "Clear Cache";
        public static string PreferencesServiceOnline => IsChinese ? "运行中 (Named Pipe)" : "Online (Named Pipe)";
        public static string PreferencesServiceOffline => IsChinese ? "未启动 / 使用进程内回退" : "Offline / In-Process Fallback";
        public static string CloseLabel => IsChinese ? "关闭" : "Close";

        // OneCommander Pro / Directory Opus Pro Suite: Folder Styles, Grouping, Drop Basket, Workspaces, Compare & Sync, Duplicate Finder
        public static string PreferencesFolderStyleLabel => IsChinese ? "默认文件夹图标风格" : "Default Folder Icon Style";
        public static string FolderStyleMacBlue => IsChinese ? "现代蓝 (macOS)" : "Modern Blue";
        public static string FolderStyleClassicAmber => IsChinese ? "经典琥珀金" : "Classic Amber";

        public static string MenuGroupBy => IsChinese ? "分组方式" : "Group By";
        public static string GroupNone => IsChinese ? "无分组" : "None";
        public static string GroupByKind => IsChinese ? "按文件种类" : "Kind";
        public static string GroupByDate => IsChinese ? "按修改日期" : "Date Modified";
        public static string GroupBySize => IsChinese ? "按文件大小" : "Size";
        public static string GroupByTag => IsChinese ? "按彩色标签" : "Color Tag";

        public static string GroupKindFolders => IsChinese ? "文件夹" : "Folders";
        public static string GroupKindImages => IsChinese ? "图片" : "Images";
        public static string GroupKindDocuments => IsChinese ? "文档" : "Documents";
        public static string GroupKindCode => IsChinese ? "代码与配置" : "Code & Config";
        public static string GroupKindVideos => IsChinese ? "视频" : "Videos";
        public static string GroupKindAudio => IsChinese ? "音频" : "Audio";
        public static string GroupKindArchives => IsChinese ? "压缩包" : "Archives";
        public static string GroupKindOther => IsChinese ? "其他文件" : "Other Files";

        public static string GroupDateToday => IsChinese ? "今天" : "Today";
        public static string GroupDateYesterday => IsChinese ? "昨天" : "Yesterday";
        public static string GroupDateThisWeek => IsChinese ? "本周" : "This Week";
        public static string GroupDateThisMonth => IsChinese ? "本月" : "This Month";
        public static string GroupDateThisYear => IsChinese ? "今年" : "This Year";
        public static string GroupDateEarlier => IsChinese ? "更早" : "Earlier";

        public static string GroupSizeHuge => IsChinese ? "超大 (> 100 MB)" : "Huge (> 100 MB)";
        public static string GroupSizeLarge => IsChinese ? "大 (10 – 100 MB)" : "Large (10 – 100 MB)";
        public static string GroupSizeMedium => IsChinese ? "中 (1 – 10 MB)" : "Medium (1 – 10 MB)";
        public static string GroupSizeSmall => IsChinese ? "小 (< 1 MB)" : "Small (< 1 MB)";
        public static string GroupSizeEmpty => IsChinese ? "空文件 (0 B)" : "Empty (0 B)";
        public static string GroupTagUntagged => IsChinese ? "未标记" : "Untagged";

        public static string MenuAddToBasket => IsChinese ? "加入暂存篮 (Ctrl+B)" : "Add to Drop Basket (Ctrl+B)";
        public static string BasketTitle => IsChinese ? "暂存篮" : "Drop Basket";
        public static string BasketCopyHere => IsChinese ? "复制到此处" : "Copy Here";
        public static string BasketMoveHere => IsChinese ? "移动到此处" : "Move Here";
        public static string BasketZipHere => IsChinese ? "打包 ZIP" : "Zip Here";
        public static string BasketClear => IsChinese ? "清空" : "Clear";
        public static string BasketSummary(int count, string sizeText) => IsChinese
            ? $"{count} 项 · {sizeText}"
            : $"{count} item(s) · {sizeText}";
        public static string ToastAddedToBasket(int added, int total) => IsChinese
            ? $"已加入暂存篮（+{added}，共 {total} 项）"
            : $"Added {added} to Drop Basket ({total} total)";

        public static string TabMenuDuplicate => IsChinese ? "复制标签页" : "Duplicate Tab";
        public static string TabMenuLock => IsChinese ? "锁定标签页" : "Lock Tab";
        public static string TabMenuUnlock => IsChinese ? "解锁标签页" : "Unlock Tab";
        public static string TabMenuCloseOthers => IsChinese ? "关闭其他标签页" : "Close Other Tabs";
        public static string TabMenuCloseRight => IsChinese ? "关闭右侧标签页" : "Close Tabs to the Right";
        public static string MenuSaveWorkspace => IsChinese ? "保存当前标签为工作区..." : "Save Tabs as Workspace...";
        public static string WorkspaceNamePrompt => IsChinese ? "请输入工作区名称：" : "Enter a workspace name:";
        public static string QuickJumpCategoryWorkspace => IsChinese ? "工作区" : "Workspace";
        public static string ToastWorkspaceSaved(string name) => IsChinese ? $"已保存工作区「{name}」" : $"Saved workspace \"{name}\"";
        public static string ToastWorkspaceLoaded(string name) => IsChinese ? $"已切换至工作区「{name}」" : $"Loaded workspace \"{name}\"";

        public static string TooltipCompareFolders => IsChinese ? "文件夹对比与同步 (Ctrl+Alt+C)" : "Compare & Sync Folders (Ctrl+Alt+C)";
        public static string TooltipFindDuplicates => IsChinese ? "查找重复文件 (Ctrl+Shift+D)" : "Find Duplicate Files (Ctrl+Shift+D)";
        public static string CompareTitle => IsChinese ? "文件夹对比与双向同步" : "Folder Compare & Sync";
        public static string CompareLeftLabel => IsChinese ? "左侧目录" : "Left Folder";
        public static string CompareRightLabel => IsChinese ? "右侧目录" : "Right Folder";
        public static string CompareRecursive => IsChinese ? "包含子目录" : "Subfolders";
        public static string CompareUseHash => IsChinese ? "内容哈希 (SHA-256)" : "SHA-256 Content";
        public static string CompareHideIdentical => IsChinese ? "隐藏相同项" : "Hide Identical";
        public static string CompareRunButton => IsChinese ? "开始对比" : "Compare";
        public static string CompareSyncLeftToRight => IsChinese ? "同步 左 → 右" : "Sync Left → Right";
        public static string CompareSyncRightToLeft => IsChinese ? "同步 右 → 左" : "Sync Right → Left";
        public static string CompareSyncBidirectional => IsChinese ? "双向合并 (留新)" : "Merge Newer";
        public static string CompareStatusLeftOnly => IsChinese ? "仅左侧" : "Left Only";
        public static string CompareStatusRightOnly => IsChinese ? "仅右侧" : "Right Only";
        public static string CompareStatusLeftNewer => IsChinese ? "左侧较新" : "Left Newer";
        public static string CompareStatusRightNewer => IsChinese ? "右侧较新" : "Right Newer";
        public static string CompareStatusDifferent => IsChinese ? "内容不同" : "Different";
        public static string CompareStatusIdentical => IsChinese ? "完全一致" : "Identical";
        public static string CompareSummary(int diffs, int total) => IsChinese
            ? $"发现 {diffs} 处差异（共扫描 {total} 项）"
            : $"{diffs} difference(s) found across {total} item(s)";
        public static string ToastSyncComplete(int copied) => IsChinese ? $"目录同步完成，已更新 {copied} 个文件" : $"Sync complete: {copied} file(s) updated";

        public static string DuplicateTitle => IsChinese ? "重复文件智能查重与清理" : "Duplicate File Finder";
        public static string DuplicateScanFolderLabel => IsChinese ? "扫描目录" : "Target Folder";
        public static string DuplicateScanButton => IsChinese ? "开始扫描" : "Scan";
        public static string DuplicateCancelButton => IsChinese ? "停止" : "Stop";
        public static string DuplicateKeepNewest => IsChinese ? "保留最新" : "Keep Newest";
        public static string DuplicateKeepOldest => IsChinese ? "保留最旧" : "Keep Oldest";
        public static string DuplicateKeepShortest => IsChinese ? "保留最短路径" : "Keep Shortest Path";
        public static string DuplicateDeleteSelected => IsChinese ? "将勾选副本移入回收站" : "Recycle Checked Copies";
        public static string DuplicateSummary(int groups, int dupFiles, string reclaimable) => IsChinese
            ? $"找到 {groups} 组重复（{dupFiles} 个冗余副本 · 可释放 {reclaimable}）"
            : $"{groups} duplicate group(s) ({dupFiles} extra files · {reclaimable} reclaimable)";
        public static string DuplicateEmpty => IsChinese ? "未发现任何重复文件" : "No duplicate files found";
        public static string MenuCompareWithOtherPane => IsChinese ? "与另一窗格对比同步..." : "Compare & Sync with Other Pane...";
        public static string MenuFindDuplicatesHere => IsChinese ? "在当前目录查找重复文件..." : "Find Duplicate Files Here...";

        // Round 6 Pro Features: Quick Look Pro, Dual-Pane Sync Lock, Disk Space Treemap, Batch Image Converter, Pro Tools Menu
        public static string PreviewCameraLabel => IsChinese ? "设备" : "Camera";
        public static string PreviewDateTakenLabel => IsChinese ? "拍摄时间" : "Date Taken";
        public static string PreviewColorDepthLabel => IsChinese ? "分辨率" : "Resolution";
        public static string PreviewArchiveEntriesLabel => IsChinese ? "压缩条目" : "Entries";
        public static string PreviewArchiveRatioLabel => IsChinese ? "压缩率" : "Compression";
        public static string PreviewPdfPagesLabel => IsChinese ? "页数" : "Pages";

        public static string TooltipProTools => IsChinese ? "专业工具箱（对比同步 / 查重 / 空间分析 / 工作区）" : "Pro Tools (Compare / Duplicates / Disk Space / Workspaces)";
        public static string TooltipGroupBy => IsChinese ? "分组方式" : "Group By";
        public static string TooltipSyncNavLock => IsChinese ? "双窗格同步浏览锁：同进同退子目录" : "Sync Navigation Lock: Navigate matching folders in both panes";
        public static string TooltipSwapPanes => IsChinese ? "互换左右窗格 (Ctrl+Shift+S)" : "Swap Panes (Ctrl+Shift+S)";
        public static string TooltipMatchOtherPane => IsChinese ? "同步另一窗格至当前目录 (Ctrl+=)" : "Match Other Pane to Current Folder (Ctrl+=)";
        public static string ToastSyncLockToggled(bool on) => IsChinese
            ? (on ? "已开启双窗格同步浏览锁" : "已关闭双窗格同步浏览锁")
            : (on ? "Dual-pane sync navigation lock ON" : "Dual-pane sync navigation lock OFF");
        public static string ToastPanesSwapped => IsChinese ? "已互换左右窗格" : "Swapped panes";
        public static string ToastPaneMatched => IsChinese ? "已将另一窗格同步至当前目录" : "Matched other pane to current folder";

        public static string MenuDiskSpaceAnalyzer => IsChinese ? "空间占用可视化分析 (Ctrl+Shift+A)" : "Disk Space Analyzer (Ctrl+Shift+A)";
        public static string AnalyzerTitle => IsChinese ? "交互式空间占用树图分析" : "Interactive Disk Space Analyzer";
        public static string AnalyzerScanBtn => IsChinese ? "重新扫描" : "Rescan";
        public static string AnalyzerUpBtn => IsChinese ? "返回上级" : "Up";
        public static string AnalyzerOpenInFinder => IsChinese ? "在 WinFinder 中打开" : "Open in WinFinder";
        public static string AnalyzerRecycleItem => IsChinese ? "移至回收站" : "Recycle";
        public static string AnalyzerTopItemsTitle => IsChinese ? "占用排行（点击目录可下钻）" : "Top Space Consumers (click folder to drill down)";
        public static string AnalyzerSummary(string sizeText, int files, int dirs) => IsChinese
            ? $"总计 {sizeText} · {dirs:N0} 个文件夹 · {files:N0} 个文件"
            : $"Total {sizeText} · {dirs:N0} folders · {files:N0} files";

        public static string MenuConvertImages => IsChinese ? "批量图片转换与缩放..." : "Batch Convert / Resize Images...";
        public static string ImageConvertTitle => IsChinese ? "批量图片格式转换与缩放" : "Batch Image Converter & Resizer";
        public static string ImageConvertFormatLabel => IsChinese ? "输出格式" : "Target Format";
        public static string ImageConvertQualityLabel => IsChinese ? "JPEG 质量" : "JPEG Quality";
        public static string ImageConvertResizeModeLabel => IsChinese ? "尺寸模式" : "Resize Mode";
        public static string ImageConvertResizeKeep => IsChinese ? "保持原尺寸" : "Original Size";
        public static string ImageConvertResizeMaxSide => IsChinese ? "限制最大边长 (px)" : "Max Side (px)";
        public static string ImageConvertResizePercent => IsChinese ? "按百分比缩放 (%)" : "Scale (%)";
        public static string ImageConvertOutputLabel => IsChinese ? "输出位置" : "Output Location";
        public static string ImageConvertOutputSameDir => IsChinese ? "输出至同目录（附加后缀）" : "Same Folder (with suffix)";
        public static string ImageConvertOutputSubfolder => IsChinese ? "输出至 converted 子目录" : "Create 'converted' Subfolder";
        public static string ImageConvertRunBtn => IsChinese ? "开始批量转换" : "Convert Images";
        public static string ToastImagesConverted(int count) => IsChinese ? $"已完成 {count} 张图片转换" : $"Converted {count} image(s)";

        // High-frequency UX polish: inline rename, new templates, clipboard paste, conflict resolution, drag-drop & tabs
        public static string MenuNewSubmenu => IsChinese ? "新建" : "New";
        public static string MenuNewMarkdownFile => IsChinese ? "Markdown 文档 (.md)" : "Markdown Document (.md)";
        public static string MenuNewCustomFile => IsChinese ? "空白文件..." : "Blank File...";
        public static string DefaultNewMarkdownName => IsChinese ? "新建文档.md" : "New Note.md";
        public static string NewCustomFilePrompt => IsChinese ? "输入文件名（含扩展名，如 notes.json）：" : "Enter file name (including extension, e.g. notes.json):";
        public static string MenuMoreActions => IsChinese ? "整理与传输" : "Organize & Transfer";
        public static string MenuToolsSubmenu => IsChinese ? "工具" : "Tools";
        public static string MenuPasteClipboardImage => IsChinese ? "粘贴剪贴板图片 (.png)" : "Paste Clipboard Image (.png)";
        public static string MenuPasteClipboardText => IsChinese ? "粘贴剪贴板文本 (.txt)" : "Paste Clipboard Text (.txt)";
        public static string ToastClipboardImageSaved(string fileName) => IsChinese ? $"已将剪贴板图片保存为 {fileName}" : $"Saved clipboard image as {fileName}";
        public static string ToastClipboardTextSaved(string fileName) => IsChinese ? $"已将剪贴板文本保存为 {fileName}" : $"Saved clipboard text as {fileName}";
        public static string ToastSkippedAllConflicts => IsChinese ? "目标已存在，已跳过全部冲突项" : "Skipped all conflicting items";
        public static string ToastTabReopened(string name) => IsChinese ? $"已恢复关闭的标签页「{name}」" : $"Reopened tab \"{name}\"";
        public static string TabMenuReopenClosed => IsChinese ? "恢复刚关闭的标签页" : "Reopen Closed Tab";
        public static string TooltipCopyCurrentPath => IsChinese ? "复制当前目录路径 (Ctrl+Shift+C)" : "Copy Current Folder Path (Ctrl+Shift+C)";
        public static string DropBadgeMoveTo(string targetName) => IsChinese ? $"移动到「{targetName}」  (按住 Ctrl 复制)" : $"Move to \"{targetName}\"  (Hold Ctrl to Copy)";
        public static string DropBadgeCopyTo(string targetName) => IsChinese ? $"复制到「{targetName}」  (按住 Shift 移动)" : $"Copy to \"{targetName}\"  (Hold Shift to Move)";
        public static string DropBadgeAddToBasket => IsChinese ? "松开以加入跨目录暂存篮" : "Drop to add to Drop Basket";
        public static string DropBadgePinToSidebar => IsChinese ? "松开以固定文件夹到侧边栏" : "Drop to pin folder to Sidebar";

        public static string ConflictDialogTitle => IsChinese ? "目标位置已存在同名项目" : "Item Already Exists in Destination";
        public static string ConflictSourceLabel => IsChinese ? "来源文件" : "Source";
        public static string ConflictExistingLabel => IsChinese ? "现有文件" : "Existing";
        public static string ConflictReplaceBtn => IsChinese ? "替换覆盖" : "Replace";
        public static string ConflictKeepBothBtn => IsChinese ? "保留两者" : "Keep Both";
        public static string ConflictSkipBtn => IsChinese ? "跳过" : "Skip";
        public static string ConflictApplyToAll => IsChinese ? "对后续所有同名冲突应用相同操作" : "Apply to all remaining conflicts";

        // Round 2 polish: Quick Look lightbox/copy, Miller Columns headers, Quick Jump tabs/commands, Sidebar toggle
        public static string PreviewCopyTextBtn => IsChinese ? "复制文本" : "Copy Text";
        public static string PreviewZoomTooltip => IsChinese ? "点击放大查看高清预览" : "Click for high-res lightbox view";
        public static string ToastTextCopied => IsChinese ? "已复制文本内容到剪贴板" : "Copied text content to clipboard";
        public static string ToastMetadataCopied(string label) => IsChinese ? $"已复制「{label}」到剪贴板" : $"Copied {label} to clipboard";
        public static string LightboxFitBtn => IsChinese ? "适应窗口" : "Fit";
        public static string LightboxActualBtn => IsChinese ? "1:1 原图" : "1:1";
        public static string LightboxHint => IsChinese ? "滚轮缩放 · 拖拽平移 · Esc / 空格关闭" : "Wheel to zoom · Drag to pan · Esc / Space to close";
        public static string QuickJumpCategoryTab => IsChinese ? "标签页" : "Open Tab";
        public static string QuickJumpCategoryFile => IsChinese ? "定位文件" : "Reveal File";
        public static string QuickJumpPlaceholderHint => IsChinese ? "输入目录、标签、路径，或输入 > 筛选命令..." : "Jump to folder, tab, path, or type > for commands...";
        public static string MenuToggleSidebar => IsChinese ? "显示/隐藏侧边栏" : "Toggle Sidebar";
        public static string ToastSidebarToggled(bool visible) => IsChinese
            ? (visible ? "已显示侧边栏" : "已隐藏侧边栏")
            : (visible ? "Sidebar shown" : "Sidebar hidden");
        public static string MillerEmptyFolder => IsChinese ? "空文件夹" : "Empty folder";
    }
}

