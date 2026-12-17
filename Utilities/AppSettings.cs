using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Newtonsoft.Json;

namespace WinFinder.Utilities {
    public enum ThemePreference {
        Auto,
        Light,
        Dark
    }

    public enum PaneViewMode {
        List,
        Grid,
        Columns
    }

    public sealed class WorkspaceSession {
        public string Name { get; set; } = string.Empty;
        public List<string> Pane1Tabs { get; set; } = new List<string>();
        public List<string> Pane2Tabs { get; set; } = new List<string>();
        public bool IsDualPane { get; set; }
    }

    public sealed class AppSettings {
        public ThemePreference Theme { get; set; } = ThemePreference.Auto;
        public bool IsDualPaneEnabled { get; set; } = false;
        public bool IsPaneStacked { get; set; } = false;
        public bool ShowHiddenFiles { get; set; } = false;
        public bool IsPreviewOpen { get; set; } = false;
        public PaneViewMode ViewMode { get; set; } = PaneViewMode.List;
        public double GridTileWidth { get; set; } = 122;
        public double SidebarWidth { get; set; } = 212;
        public double WindowWidth { get; set; } = 1280;
        public double WindowHeight { get; set; } = 820;
        public double? WindowLeft { get; set; }
        public double? WindowTop { get; set; }
        public bool IsZoomed { get; set; } = false;
        public string Pane1Path { get; set; } = string.Empty;
        public string Pane2Path { get; set; } = string.Empty;
        public List<string> Pane1Tabs { get; set; } = new List<string>();
        public int Pane1ActiveTabIndex { get; set; } = 0;
        public List<string> Pane2Tabs { get; set; } = new List<string>();
        public int Pane2ActiveTabIndex { get; set; } = 0;
        public List<string> PinnedFolders { get; set; } = new List<string>();
        public List<string> RecentFolders { get; set; } = new List<string>();
        public bool AutoCalculateFolderSizeInPreview { get; set; } = true;
        public FolderVisualStyle FolderStyle { get; set; } = FolderVisualStyle.MacBlue;
        public string SortProperty { get; set; } = "X0";
        public bool SortDescending { get; set; } = false;
        public FileGroupMode GroupMode { get; set; } = FileGroupMode.None;
        public bool IsSidebarVisible { get; set; } = true;
        public List<WorkspaceSession> SavedWorkspaces { get; set; } = new List<WorkspaceSession>();

        public static string DefaultFilePath {
            get {
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(localAppData, "WinFinder", "settings.json");
            }
        }

        public static AppSettings Load(string filePath = null) {
            string path = string.IsNullOrWhiteSpace(filePath) ? DefaultFilePath : filePath;
            try {
                if (!File.Exists(path)) {
                    return new AppSettings();
                }

                string json = File.ReadAllText(path);
                var settings = JsonConvert.DeserializeObject<AppSettings>(json);
                return Sanitize(settings ?? new AppSettings());
            } catch (Exception ex) {
                Trace.WriteLine($"AppSettings.Load failed: {ex.Message}");
                return new AppSettings();
            }
        }

        public void Save(string filePath = null) {
            string path = string.IsNullOrWhiteSpace(filePath) ? DefaultFilePath : filePath;
            try {
                Sanitize(this);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir)) {
                    Directory.CreateDirectory(dir);
                }

                string json = JsonConvert.SerializeObject(this, Formatting.Indented);
                File.WriteAllText(path, json);
            } catch (Exception ex) {
                Trace.WriteLine($"AppSettings.Save failed: {ex.Message}");
            }
        }

        private static AppSettings Sanitize(AppSettings s) {
            if (s.WindowWidth < 760 || double.IsNaN(s.WindowWidth) || double.IsInfinity(s.WindowWidth)) s.WindowWidth = 1280;
            if (s.WindowHeight < 520 || double.IsNaN(s.WindowHeight) || double.IsInfinity(s.WindowHeight)) s.WindowHeight = 820;
            if (s.SidebarWidth < 168 || s.SidebarWidth > 340 || double.IsNaN(s.SidebarWidth)) s.SidebarWidth = 212;
            if (s.GridTileWidth < 88 || s.GridTileWidth > 180 || double.IsNaN(s.GridTileWidth)) s.GridTileWidth = 122;
            if (s.Pane1Tabs == null) s.Pane1Tabs = new List<string>();
            if (s.Pane2Tabs == null) s.Pane2Tabs = new List<string>();
            if (s.PinnedFolders == null) s.PinnedFolders = new List<string>();
            if (s.RecentFolders == null) s.RecentFolders = new List<string>();
            if (s.SavedWorkspaces == null) s.SavedWorkspaces = new List<WorkspaceSession>();
            if (s.SortProperty != "X0" && s.SortProperty != "X1" && s.SortProperty != "X2" && s.SortProperty != "X4") {
                s.SortProperty = "X0";
            }
            return s;
        }
    }
}
