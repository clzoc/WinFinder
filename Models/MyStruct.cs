using System;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinFinder.Utilities;

namespace WinFinder {
    public class MyStruct : INotifyPropertyChanged {
        public event PropertyChangedEventHandler PropertyChanged;

        private bool _isSelected;
        public bool IsSelected {
            get => _isSelected;
            set {
                if (_isSelected != value) {
                    _isSelected = value;
                    OnPropertyChanged(nameof(IsSelected));
                }
            }
        }

        private bool _isDirectory;
        public bool IsDirectory {
            get => _isDirectory;
            set {
                if (_isDirectory != value) {
                    _isDirectory = value;
                    OnPropertyChanged(nameof(IsDirectory));
                    OnPropertyChanged(nameof(ShouldClipGridThumbnail));
                    OnPropertyChanged(nameof(GridThumbCornerRadius));
                    OnPropertyChanged(nameof(GridThumbBorderThickness));
                }
            }
        }

        private bool _isHidden;
        public bool IsHidden {
            get => _isHidden;
            set {
                if (_isHidden != value) {
                    _isHidden = value;
                    OnPropertyChanged(nameof(IsHidden));
                    OnPropertyChanged(nameof(ItemOpacity));
                }
            }
        }

        private bool _isCut;
        public bool IsCut {
            get => _isCut;
            set {
                if (_isCut != value) {
                    _isCut = value;
                    OnPropertyChanged(nameof(IsCut));
                    OnPropertyChanged(nameof(ItemOpacity));
                }
            }
        }

        public double ItemOpacity => (_isHidden || _isCut) ? 0.52 : 1.0;

        private FileTagColor _tagColor = FileTagColor.None;
        public FileTagColor TagColor {
            get => _tagColor;
            set {
                if (_tagColor != value) {
                    _tagColor = value;
                    OnPropertyChanged(nameof(TagColor));
                    OnPropertyChanged(nameof(TagBrush));
                    OnPropertyChanged(nameof(TagVisibility));
                }
            }
        }

        public Brush TagBrush {
            get {
                if (_tagColor == FileTagColor.None) return Brushes.Transparent;
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(FileTagPalette.GetHex(_tagColor)));
                if (brush.CanFreeze) brush.Freeze();
                return brush;
            }
        }

        public Visibility TagVisibility => _tagColor == FileTagColor.None ? Visibility.Collapsed : Visibility.Visible;

        private string _relativeSubpath = string.Empty;
        public string RelativeSubpath {
            get => _relativeSubpath;
            set {
                if (_relativeSubpath != value) {
                    _relativeSubpath = value ?? string.Empty;
                    OnPropertyChanged(nameof(RelativeSubpath));
                    OnPropertyChanged(nameof(RelativeSubpathVisibility));
                }
            }
        }

        public Visibility RelativeSubpathVisibility => string.IsNullOrWhiteSpace(_relativeSubpath) ? Visibility.Collapsed : Visibility.Visible;

        private static readonly SolidColorBrush AgeTodayBrush = CreateFrozenBrush("#22C55E");
        private static readonly SolidColorBrush AgeWeekBrush = CreateFrozenBrush("#38BDF8");
        private static readonly SolidColorBrush AgeMonthBrush = CreateFrozenBrush("#F59E0B");
        private static readonly SolidColorBrush AgeYearBrush = CreateFrozenBrush("#818CF8");
        private static readonly SolidColorBrush AgeOldBrush = CreateFrozenBrush("#64748B");

        private static SolidColorBrush CreateFrozenBrush(string hex) {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        private DateTime? _modifiedTime;
        public DateTime? ModifiedTime {
            get => _modifiedTime;
            set {
                if (_modifiedTime != value) {
                    _modifiedTime = value;
                    OnPropertyChanged(nameof(ModifiedTime));
                    OnPropertyChanged(nameof(AgeBrush));
                    OnPropertyChanged(nameof(AgeDotVisibility));
                }
            }
        }

        public Brush AgeBrush {
            get {
                if (!_modifiedTime.HasValue) return Brushes.Transparent;
                TimeSpan age = DateTime.Now - _modifiedTime.Value;
                if (age.TotalHours < 24) return AgeTodayBrush;
                if (age.TotalDays < 7) return AgeWeekBrush;
                if (age.TotalDays < 30) return AgeMonthBrush;
                if (age.TotalDays < 365) return AgeYearBrush;
                return AgeOldBrush;
            }
        }

        public Visibility AgeDotVisibility => _modifiedTime.HasValue ? Visibility.Visible : Visibility.Collapsed;

        private double _relativeSizeRatio;
        public double RelativeSizeRatio {
            get => _relativeSizeRatio;
            set {
                double clamped = Math.Max(0.0, Math.Min(1.0, value));
                if (Math.Abs(_relativeSizeRatio - clamped) > 0.001) {
                    _relativeSizeRatio = clamped;
                    OnPropertyChanged(nameof(RelativeSizeRatio));
                    OnPropertyChanged(nameof(SizeBarWidth));
                    OnPropertyChanged(nameof(SizeBarVisibility));
                }
            }
        }

        public double SizeBarWidth => _relativeSizeRatio <= 0.005 ? 0 : Math.Max(4.0, Math.Round(_relativeSizeRatio * 84.0));
        public Visibility SizeBarVisibility => _relativeSizeRatio > 0.005 ? Visibility.Visible : Visibility.Collapsed;

        private string _groupKey = string.Empty;
        public string GroupKey {
            get => _groupKey;
            set {
                string val = value ?? string.Empty;
                if (!string.Equals(_groupKey, val, StringComparison.Ordinal)) {
                    _groupKey = val;
                    OnPropertyChanged(nameof(GroupKey));
                }
            }
        }

        private bool _thumbLoaded;
        public bool ThumbLoaded {
            get => _thumbLoaded;
            set {
                if (_thumbLoaded != value) {
                    _thumbLoaded = value;
                    OnPropertyChanged(nameof(ThumbLoaded));
                }
            }
        }

        private bool _thumbLoading;
        public bool ThumbLoading {
            get => _thumbLoading;
            set {
                if (_thumbLoading != value) {
                    _thumbLoading = value;
                    OnPropertyChanged(nameof(ThumbLoading));
                }
            }
        }

        public long ThumbRequestId { get; set; }

        private string _fullPath;
        public string FullPath {
            get => _fullPath;
            set {
                if (_fullPath != value) {
                    _fullPath = value;
                    OnPropertyChanged(nameof(FullPath));
                    OnPropertyChanged(nameof(ParentDirectory));
                }
            }
        }

        public string ParentDirectory {
            get {
                if (string.IsNullOrWhiteSpace(_fullPath)) {
                    return string.Empty;
                }
                try {
                    return Path.GetDirectoryName(_fullPath) ?? string.Empty;
                } catch {
                    return string.Empty;
                }
            }
        }

        private string _x0;
        private string _x1;
        private string _x2;
        private string[] _x3;
        private long _x4;
        private string _sizeDisplay;

        public string X0 {
            get => _x0;
            set {
                _x0 = value;
                OnPropertyChanged(nameof(X0));
            }
        }

        public string X1 {
            get => _x1;
            set {
                _x1 = value;
                OnPropertyChanged(nameof(X1));
            }
        }

        private static readonly System.Collections.Generic.HashSet<string> UnclippedTransparentExts =
            new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase) {
                "ICO", "PNG", "SVG", "WEBP", "GIF", "CUR"
            };

        public bool ShouldClipGridThumbnail {
            get {
                if (_isDirectory) return false;
                string ext = (_x2 ?? string.Empty).Trim().TrimStart('.');
                return !UnclippedTransparentExts.Contains(ext);
            }
        }

        public double GridThumbCornerRadius => ShouldClipGridThumbnail ? 10.5 : 0.0;
        public Thickness GridThumbBorderThickness => ShouldClipGridThumbnail ? new Thickness(0.75) : new Thickness(0);

        public string X2 {
            get => _x2;
            set {
                _x2 = value;
                OnPropertyChanged(nameof(X2));
                OnPropertyChanged(nameof(ShouldClipGridThumbnail));
                OnPropertyChanged(nameof(GridThumbCornerRadius));
                OnPropertyChanged(nameof(GridThumbBorderThickness));
            }
        }

        public string[] X3 {
            get => _x3;
            set {
                _x3 = value;
                OnPropertyChanged(nameof(X3));
            }
        }

        public long X4 {
            get => _x4;
            set {
                _x4 = value;
                OnPropertyChanged(nameof(X4));
            }
        }

        public string SizeDisplay {
            get => _sizeDisplay;
            set {
                if (_sizeDisplay != value) {
                    _sizeDisplay = value;
                    OnPropertyChanged(nameof(SizeDisplay));
                }
            }
        }

        private BitmapSource _s0;
        public BitmapSource S0 {
            get => _s0;
            set {
                _s0 = value;
                OnPropertyChanged(nameof(S0));
            }
        }

        private void OnPropertyChanged(string propertyName) {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
