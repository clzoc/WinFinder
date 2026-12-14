using System.Windows.Media;

namespace WinFinder {
    public enum ThemeMode {
        Light,
        Dark
    }

    public class ThemePalette {
        public ThemeMode Mode { get; set; }
        public SolidColorBrush WindowBackground { get; set; }
        public SolidColorBrush WindowBorder { get; set; }
        public SolidColorBrush TopBarBackground { get; set; }
        public SolidColorBrush DividerBrush { get; set; }
        public SolidColorBrush SidebarBackground { get; set; }
        public SolidColorBrush SidebarHover { get; set; }
        public SolidColorBrush SidebarSelected { get; set; }
        public SolidColorBrush SidebarText { get; set; }
        public SolidColorBrush SidebarSelectedText { get; set; }
        public SolidColorBrush PrimaryText { get; set; }
        public SolidColorBrush SecondaryText { get; set; }
        public SolidColorBrush MutedText { get; set; }
        public SolidColorBrush ControlBackground { get; set; }
        public SolidColorBrush ControlBorder { get; set; }
        public SolidColorBrush ControlHoverBackground { get; set; }
        public SolidColorBrush ControlActiveBackground { get; set; }
        public SolidColorBrush SegmentTrackBackground { get; set; }
        public SolidColorBrush SegmentActiveBackground { get; set; }
        public SolidColorBrush InputBackground { get; set; }
        public SolidColorBrush InputBorder { get; set; }
        public SolidColorBrush InputFocusBorder { get; set; }
        public SolidColorBrush MenuBackground { get; set; }
        public SolidColorBrush MenuBorder { get; set; }
        public SolidColorBrush SubtleSurface { get; set; }
        public SolidColorBrush PaneBackground { get; set; }
        public SolidColorBrush PaneInactiveBackground { get; set; }
        public SolidColorBrush PaneActiveBackground { get; set; }
        public SolidColorBrush PaneHeaderBackground { get; set; }
        public SolidColorBrush PaneBorder { get; set; }
        public SolidColorBrush PaneActiveBorder { get; set; }
        public SolidColorBrush ListAlternateBackground { get; set; }
        public SolidColorBrush ListHoverBackground { get; set; }
        public SolidColorBrush ListSelectedBackground { get; set; }
        public SolidColorBrush ListSelectedText { get; set; }
        public SolidColorBrush BreadcrumbHoverBackground { get; set; }
        public SolidColorBrush SelectionBoxBackground { get; set; }
        public SolidColorBrush SelectionBoxBorder { get; set; }
        public SolidColorBrush DropTargetBackground { get; set; }
        public SolidColorBrush ScrollBarThumb { get; set; }
        public SolidColorBrush ScrollBarThumbHover { get; set; }
        public SolidColorBrush AccentBrush { get; set; }
        public SolidColorBrush AccentShadow { get; set; }
        public SolidColorBrush DangerText { get; set; }
        public SolidColorBrush DangerHoverBackground { get; set; }
        public SolidColorBrush ToastBackground { get; set; }
        public SolidColorBrush ToastBorder { get; set; }
        public SolidColorBrush ToastText { get; set; }
        public Color AccentColor { get; set; }
    }

    public static class ThemePalettes {
        private static SolidColorBrush Brush(string hex) {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            if (brush.CanFreeze) {
                brush.Freeze();
            }
            return brush;
        }

        public static ThemePalette CreateLight() {
            return new ThemePalette {
                Mode = ThemeMode.Light,
                WindowBackground = Brush("#F4F4F5"),
                WindowBorder = Brush("#D4D4D8"),
                TopBarBackground = Brush("#F8F8FA"),
                DividerBrush = Brush("#1818181B"),
                SidebarBackground = Brush("#ECECEF"),
                SidebarHover = Brush("#E2E2E7"),
                SidebarSelected = Brush("#DBEAFE"),
                SidebarText = Brush("#3F3F46"),
                SidebarSelectedText = Brush("#1D4ED8"),
                PrimaryText = Brush("#18181B"),
                SecondaryText = Brush("#52525B"),
                MutedText = Brush("#71717A"),
                ControlBackground = Brush("#FFFFFF"),
                ControlBorder = Brush("#E4E4E7"),
                ControlHoverBackground = Brush("#EAEAEE"),
                ControlActiveBackground = Brush("#DBEAFE"),
                SegmentTrackBackground = Brush("#E4E4E8"),
                SegmentActiveBackground = Brush("#FFFFFF"),
                InputBackground = Brush("#FFFFFF"),
                InputBorder = Brush("#D4D4D8"),
                InputFocusBorder = Brush("#3B82F6"),
                MenuBackground = Brush("#FCFCFD"),
                MenuBorder = Brush("#D4D4D8"),
                SubtleSurface = Brush("#F4F4F6"),
                PaneBackground = Brush("#FFFFFF"),
                PaneInactiveBackground = Brush("#FFFFFF"),
                PaneActiveBackground = Brush("#FFFFFF"),
                PaneHeaderBackground = Brush("#F8F8FA"),
                PaneBorder = Brush("#E4E4E7"),
                PaneActiveBorder = Brush("#3B82F6"),
                ListAlternateBackground = Brush("#FAFAFB"),
                ListHoverBackground = Brush("#F4F4F6"),
                ListSelectedBackground = Brush("#DBEAFE"),
                ListSelectedText = Brush("#1E40AF"),
                BreadcrumbHoverBackground = Brush("#ECECF0"),
                SelectionBoxBackground = Brush("#2E3B82F6"),
                SelectionBoxBorder = Brush("#3B82F6"),
                DropTargetBackground = Brush("#1E3B82F6"),
                ScrollBarThumb = Brush("#3A18181B"),
                ScrollBarThumbHover = Brush("#6618181B"),
                AccentBrush = Brush("#3B82F6"),
                AccentShadow = Brush("#3B82F6"),
                DangerText = Brush("#DC2626"),
                DangerHoverBackground = Brush("#FEE2E2"),
                ToastBackground = Brush("#F018181B"),
                ToastBorder = Brush("#33FFFFFF"),
                ToastText = Brush("#FAFAFA"),
                AccentColor = (Color)ColorConverter.ConvertFromString("#3B82F6")
            };
        }

        public static ThemePalette CreateDark() {
            return new ThemePalette {
                Mode = ThemeMode.Dark,
                WindowBackground = Brush("#121214"),
                WindowBorder = Brush("#303036"),
                TopBarBackground = Brush("#18181C"),
                DividerBrush = Brush("#22FFFFFF"),
                SidebarBackground = Brush("#1A1A1E"),
                SidebarHover = Brush("#26262C"),
                SidebarSelected = Brush("#23385A"),
                SidebarText = Brush("#D4D4D8"),
                SidebarSelectedText = Brush("#93C5FD"),
                PrimaryText = Brush("#F4F4F5"),
                SecondaryText = Brush("#A1A1AA"),
                MutedText = Brush("#71717A"),
                ControlBackground = Brush("#202025"),
                ControlBorder = Brush("#2E2E35"),
                ControlHoverBackground = Brush("#2B2B32"),
                ControlActiveBackground = Brush("#23385A"),
                SegmentTrackBackground = Brush("#121215"),
                SegmentActiveBackground = Brush("#292930"),
                InputBackground = Brush("#131316"),
                InputBorder = Brush("#32323A"),
                InputFocusBorder = Brush("#60A5FA"),
                MenuBackground = Brush("#1E1E23"),
                MenuBorder = Brush("#35353E"),
                SubtleSurface = Brush("#1C1C21"),
                PaneBackground = Brush("#151518"),
                PaneInactiveBackground = Brush("#151518"),
                PaneActiveBackground = Brush("#18181C"),
                PaneHeaderBackground = Brush("#1A1A1F"),
                PaneBorder = Brush("#2A2A30"),
                PaneActiveBorder = Brush("#60A5FA"),
                ListAlternateBackground = Brush("#19191D"),
                ListHoverBackground = Brush("#232329"),
                ListSelectedBackground = Brush("#23385A"),
                ListSelectedText = Brush("#DBEAFE"),
                BreadcrumbHoverBackground = Brush("#27272E"),
                SelectionBoxBackground = Brush("#3D3B82F6"),
                SelectionBoxBorder = Brush("#60A5FA"),
                DropTargetBackground = Brush("#2A60A5FA"),
                ScrollBarThumb = Brush("#3AFFFFFF"),
                ScrollBarThumbHover = Brush("#66FFFFFF"),
                AccentBrush = Brush("#60A5FA"),
                AccentShadow = Brush("#60A5FA"),
                DangerText = Brush("#F87171"),
                DangerHoverBackground = Brush("#3D7F1D1D"),
                ToastBackground = Brush("#F227272E"),
                ToastBorder = Brush("#38FFFFFF"),
                ToastText = Brush("#F4F4F5"),
                AccentColor = (Color)ColorConverter.ConvertFromString("#60A5FA")
            };
        }
    }
}
