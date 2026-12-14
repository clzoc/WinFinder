using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinFinder.Utilities;

namespace WinFinder.Controls {
    /// <summary>
    /// Drop-in replacement for WPF Border that renders continuous-curvature (G2) squircle
    /// backgrounds, borders, and child layout clips automatically at any size.
    /// </summary>
    public class SquircleBorder : Decorator {
        public static readonly DependencyProperty BackgroundProperty = DependencyProperty.Register(
            nameof(Background),
            typeof(Brush),
            typeof(SquircleBorder),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty BorderBrushProperty = DependencyProperty.Register(
            nameof(BorderBrush),
            typeof(Brush),
            typeof(SquircleBorder),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty BorderThicknessProperty = DependencyProperty.Register(
            nameof(BorderThickness),
            typeof(Thickness),
            typeof(SquircleBorder),
            new FrameworkPropertyMetadata(new Thickness(0), FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty PaddingProperty = DependencyProperty.Register(
            nameof(Padding),
            typeof(Thickness),
            typeof(SquircleBorder),
            new FrameworkPropertyMetadata(new Thickness(0), FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(
            nameof(CornerRadius),
            typeof(double),
            typeof(SquircleBorder),
            new FrameworkPropertyMetadata(8.0, FrameworkPropertyMetadataOptions.AffectsArrange | FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty ClipChildProperty = DependencyProperty.Register(
            nameof(ClipChild),
            typeof(bool),
            typeof(SquircleBorder),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsArrange | FrameworkPropertyMetadataOptions.AffectsRender));

        private Size cachedSize;
        private double cachedRadius = -1;
        private double cachedStroke = -1;
        private StreamGeometry cachedFillGeometry;
        private StreamGeometry cachedStrokeGeometry;
        private StreamGeometry cachedClipGeometry;

        public Brush Background {
            get => (Brush)GetValue(BackgroundProperty);
            set => SetValue(BackgroundProperty, value);
        }

        public Brush BorderBrush {
            get => (Brush)GetValue(BorderBrushProperty);
            set => SetValue(BorderBrushProperty, value);
        }

        public Thickness BorderThickness {
            get => (Thickness)GetValue(BorderThicknessProperty);
            set => SetValue(BorderThicknessProperty, value);
        }

        public Thickness Padding {
            get => (Thickness)GetValue(PaddingProperty);
            set => SetValue(PaddingProperty, value);
        }

        public double CornerRadius {
            get => (double)GetValue(CornerRadiusProperty);
            set => SetValue(CornerRadiusProperty, value);
        }

        public bool ClipChild {
            get => (bool)GetValue(ClipChildProperty);
            set => SetValue(ClipChildProperty, value);
        }

        protected override Size MeasureOverride(Size constraint) {
            Thickness bt = BorderThickness;
            Thickness pad = Padding;
            double horizontalChrome = Math.Max(0, bt.Left + bt.Right + pad.Left + pad.Right);
            double verticalChrome = Math.Max(0, bt.Top + bt.Bottom + pad.Top + pad.Bottom);

            UIElement child = Child;
            if (child == null) {
                return new Size(horizontalChrome, verticalChrome);
            }

            var childConstraint = new Size(
                Math.Max(0, constraint.Width - horizontalChrome),
                Math.Max(0, constraint.Height - verticalChrome));
            child.Measure(childConstraint);
            Size desired = child.DesiredSize;

            return new Size(desired.Width + horizontalChrome, desired.Height + verticalChrome);
        }

        protected override Size ArrangeOverride(Size arrangeSize) {
            Thickness bt = BorderThickness;
            Thickness pad = Padding;

            EnsureGeometries(arrangeSize);

            UIElement child = Child;
            if (child != null) {
                double left = Math.Max(0, bt.Left + pad.Left);
                double top = Math.Max(0, bt.Top + pad.Top);
                double width = Math.Max(0, arrangeSize.Width - left - Math.Max(0, bt.Right + pad.Right));
                double height = Math.Max(0, arrangeSize.Height - top - Math.Max(0, bt.Bottom + pad.Bottom));
                child.Arrange(new Rect(left, top, width, height));
            }

            return arrangeSize;
        }

        protected override Geometry GetLayoutClip(Size layoutSlotSize) {
            if (!ClipChild || Effect != null) {
                return base.GetLayoutClip(layoutSlotSize);
            }

            Size size = RenderSize.Width > 0 && RenderSize.Height > 0 ? RenderSize : layoutSlotSize;
            if (size.Width <= 0.5 || size.Height <= 0.5) {
                return base.GetLayoutClip(layoutSlotSize);
            }

            EnsureGeometries(size);
            return cachedClipGeometry ?? base.GetLayoutClip(layoutSlotSize);
        }

        protected override void OnRender(DrawingContext drawingContext) {
            Size size = RenderSize;
            if (size.Width <= 0.5 || size.Height <= 0.5) {
                return;
            }

            EnsureGeometries(size);

            Brush bg = Background;
            if (bg != null && cachedFillGeometry != null) {
                drawingContext.DrawGeometry(bg, null, cachedFillGeometry);
            }

            Brush borderBrush = BorderBrush;
            double stroke = GetUniformStrokeWidth(BorderThickness);
            if (borderBrush != null && stroke > 0 && cachedStrokeGeometry != null) {
                var pen = new Pen(borderBrush, stroke) {
                    LineJoin = PenLineJoin.Round
                };
                if (pen.CanFreeze) {
                    pen.Freeze();
                }
                drawingContext.DrawGeometry(null, pen, cachedStrokeGeometry);
            }
        }

        private void EnsureGeometries(Size size) {
            double radius = Math.Max(0, CornerRadius);
            double stroke = GetUniformStrokeWidth(BorderThickness);

            if (cachedFillGeometry != null
                && Math.Abs(cachedSize.Width - size.Width) < 0.01
                && Math.Abs(cachedSize.Height - size.Height) < 0.01
                && Math.Abs(cachedRadius - radius) < 0.01
                && Math.Abs(cachedStroke - stroke) < 0.01) {
                return;
            }

            cachedSize = size;
            cachedRadius = radius;
            cachedStroke = stroke;

            cachedFillGeometry = SquircleGeometry.Create(size.Width, size.Height, radius, inset: 0.0);
            cachedStrokeGeometry = stroke > 0
                ? SquircleGeometry.Create(size.Width, size.Height, Math.Max(0, radius - stroke * 0.5), inset: stroke * 0.5)
                : null;
            cachedClipGeometry = stroke > 0
                ? SquircleGeometry.Create(size.Width, size.Height, Math.Max(0, radius - stroke * 0.5), inset: stroke * 0.5)
                : cachedFillGeometry;
        }

        private static double GetUniformStrokeWidth(Thickness bt) {
            return Math.Max(Math.Max(bt.Left, bt.Top), Math.Max(bt.Right, bt.Bottom));
        }
    }
}
