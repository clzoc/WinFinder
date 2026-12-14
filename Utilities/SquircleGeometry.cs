using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace WinFinder.Utilities {
    /// <summary>
    /// Generates Apple-style continuous-curvature (G2) squircle geometries matching
    /// WinFinder's original Window_Corner proportions, including plump pill-squircles
    /// (radius up to ~0.46 * height) with exact G1/G2 tangent continuity and zero stroke overlap.
    /// </summary>
    public static class SquircleGeometry {
        private const double RefRadius = 35.0;
        private const double C5 = 63.0000 / RefRadius;   // 1.800000
        private const double C4 = 36.7519 / RefRadius;   // 1.050054
        private const double C3 = 23.6278 / RefRadius;   // 0.675080
        private const double C2 = 14.4275 / RefRadius;   // 0.412214
        private const double C1 = 6.6844 / RefRadius;    // 0.190983
        private const double MaxSmoothAngleRad = 36.0 * Math.PI / 180.0;
        private const double C1Factor = (C4 - C3) / (C5 - C3); // ~0.33333

        /// <summary>
        /// Clamps radius cleanly inside the box while preserving plump pill-squircle radii
        /// up to nearly half the shortest dimension (matching original 0.40 * height pills).
        /// </summary>
        public static double ClampRadius(double width, double height, double radius) {
            if (width <= 0 || height <= 0 || radius <= 0) {
                return 0;
            }

            double maxRadius = Math.Min(width, height) * 0.495;
            return Math.Min(radius, maxRadius);
        }

        private struct AxisCorner {
            public double P;      // Edge tangent start distance from corner (<= halfSide)
            public double C1Pos;  // First cubic Bezier control distance along edge
            public double C2Pos;  // Second cubic Bezier control distance along edge
            public double ArcU;   // Arc contact distance perpendicular to this edge
            public double ArcV;   // Arc contact distance parallel to this edge
        }

        private static AxisCorner ComputeAxisCorner(double r, double halfSide) {
            double p = Math.Min(C5 * r, halfSide);
            double s = Math.Max(0.0, Math.Min(1.0, (p - r) / ((C5 - 1.0) * r)));

            if (s >= 0.9999) {
                return new AxisCorner {
                    P = C5 * r,
                    C1Pos = C4 * r,
                    C2Pos = C3 * r,
                    ArcU = C1 * r,
                    ArcV = C2 * r
                };
            }

            if (s <= 0.0001) {
                return new AxisCorner {
                    P = r,
                    C1Pos = r,
                    C2Pos = r,
                    ArcU = 0.0,
                    ArcV = r
                };
            }

            // Angle from the perpendicular edge axis; 90 deg at s=0 (pure circular arc), 54 deg at s=1 (original Window_Corner).
            double beta = (Math.PI * 0.5) - (MaxSmoothAngleRad * s);
            double sinB = Math.Sin(beta);
            double cosB = Math.Cos(beta);

            double arcU = r * (1.0 - sinB);
            double arcV = r * (1.0 - cosB);

            // Intersection of circle tangent at (arcU, arcV) with the straight edge u = 0:
            double c2Pos = arcV + arcU * (sinB / cosB);
            double c1Pos = c2Pos + (p - c2Pos) * C1Factor;

            return new AxisCorner {
                P = p,
                C1Pos = c1Pos,
                C2Pos = c2Pos,
                ArcU = arcU,
                ArcV = arcV
            };
        }

        /// <summary>
        /// Creates a frozen WPF StreamGeometry for a continuous-curvature squircle.
        /// </summary>
        public static StreamGeometry Create(double width, double height, double radius, double inset = 0.0) {
            var geometry = new StreamGeometry { FillRule = FillRule.Nonzero };

            double innerWidth = width - inset * 2.0;
            double innerHeight = height - inset * 2.0;
            if (innerWidth <= 0.5 || innerHeight <= 0.5) {
                geometry.Freeze();
                return geometry;
            }

            double r = ClampRadius(innerWidth, innerHeight, radius);
            if (r < 0.35) {
                using (StreamGeometryContext ctx = geometry.Open()) {
                    ctx.BeginFigure(new Point(inset, inset), isFilled: true, isClosed: true);
                    ctx.LineTo(new Point(inset + innerWidth, inset), isStroked: true, isSmoothJoin: false);
                    ctx.LineTo(new Point(inset + innerWidth, inset + innerHeight), isStroked: true, isSmoothJoin: false);
                    ctx.LineTo(new Point(inset, inset + innerHeight), isStroked: true, isSmoothJoin: false);
                }
                geometry.Freeze();
                return geometry;
            }

            AxisCorner ax = ComputeAxisCorner(r, innerWidth * 0.5);
            AxisCorner ay = ComputeAxisCorner(r, innerHeight * 0.5);

            double x0 = inset;
            double x1 = inset + innerWidth;
            double y0 = inset;
            double y1 = inset + innerHeight;
            var arcSize = new Size(r, r);

            using (StreamGeometryContext ctx = geometry.Open()) {
                // Top-left corner: left edge (x0, y0+ay.P) -> arc -> top edge (x0+ax.P, y0)
                ctx.BeginFigure(new Point(x0, y0 + ay.P), isFilled: true, isClosed: true);
                if (ay.P > ay.ArcV + 0.001) {
                    ctx.BezierTo(new Point(x0, y0 + ay.C1Pos), new Point(x0, y0 + ay.C2Pos), new Point(x0 + ay.ArcU, y0 + ay.ArcV), true, true);
                }
                ctx.ArcTo(new Point(x0 + ax.ArcV, y0 + ax.ArcU), arcSize, 0.0, false, SweepDirection.Clockwise, true, true);
                if (ax.P > ax.ArcV + 0.001) {
                    ctx.BezierTo(new Point(x0 + ax.C2Pos, y0), new Point(x0 + ax.C1Pos, y0), new Point(x0 + ax.P, y0), true, true);
                }

                // Top-right corner
                ctx.LineTo(new Point(x1 - ax.P, y0), true, true);
                if (ax.P > ax.ArcV + 0.001) {
                    ctx.BezierTo(new Point(x1 - ax.C1Pos, y0), new Point(x1 - ax.C2Pos, y0), new Point(x1 - ax.ArcV, y0 + ax.ArcU), true, true);
                }
                ctx.ArcTo(new Point(x1 - ay.ArcU, y0 + ay.ArcV), arcSize, 0.0, false, SweepDirection.Clockwise, true, true);
                if (ay.P > ay.ArcV + 0.001) {
                    ctx.BezierTo(new Point(x1, y0 + ay.C2Pos), new Point(x1, y0 + ay.C1Pos), new Point(x1, y0 + ay.P), true, true);
                }

                // Bottom-right corner
                ctx.LineTo(new Point(x1, y1 - ay.P), true, true);
                if (ay.P > ay.ArcV + 0.001) {
                    ctx.BezierTo(new Point(x1, y1 - ay.C1Pos), new Point(x1, y1 - ay.C2Pos), new Point(x1 - ay.ArcU, y1 - ay.ArcV), true, true);
                }
                ctx.ArcTo(new Point(x1 - ax.ArcV, y1 - ax.ArcU), arcSize, 0.0, false, SweepDirection.Clockwise, true, true);
                if (ax.P > ax.ArcV + 0.001) {
                    ctx.BezierTo(new Point(x1 - ax.C2Pos, y1), new Point(x1 - ax.C1Pos, y1), new Point(x1 - ax.P, y1), true, true);
                }

                // Bottom-left corner
                ctx.LineTo(new Point(x0 + ax.P, y1), true, true);
                if (ax.P > ax.ArcV + 0.001) {
                    ctx.BezierTo(new Point(x0 + ax.C1Pos, y1), new Point(x0 + ax.C2Pos, y1), new Point(x0 + ax.ArcV, y1 - ax.ArcU), true, true);
                }
                ctx.ArcTo(new Point(x0 + ay.ArcU, y1 - ay.ArcV), arcSize, 0.0, false, SweepDirection.Clockwise, true, true);
                if (ay.P > ay.ArcV + 0.001) {
                    ctx.BezierTo(new Point(x0, y1 - ay.C2Pos), new Point(x0, y1 - ay.C1Pos), new Point(x0, y1 - ay.P), true, true);
                }
            }

            geometry.Freeze();
            return geometry;
        }

        /// <summary>
        /// Builds the SVG path data string for callers binding to Path.Data (e.g. MainWindow.Info).
        /// </summary>
        public static string BuildPathData(double height, double width, double radius, double bias) {
            double innerHeight = height - bias * 2.0;
            double innerWidth = width - bias * 2.0;
            if (innerHeight <= 1.0 || innerWidth <= 1.0) {
                return "M0,0 Z";
            }

            var inv = CultureInfo.InvariantCulture;
            double r = ClampRadius(innerWidth, innerHeight, radius);
            if (r < 0.35) {
                return string.Format(
                    inv,
                    "M{0},{0} L{1},{0} L{1},{2} L{0},{2} Z",
                    bias,
                    innerWidth + bias,
                    innerHeight + bias);
            }

            AxisCorner ax = ComputeAxisCorner(r, innerWidth * 0.5);
            AxisCorner ay = ComputeAxisCorner(r, innerHeight * 0.5);

            double x0 = bias;
            double x1 = bias + innerWidth;
            double y0 = bias;
            double y1 = bias + innerHeight;

            string lt = string.Format(inv,
                "M{0},{1} C{0},{2} {0},{3} {4},{5} A{6},{6} 0 0 1 {7},{8} C{9},{10} {11},{10} {12},{10}",
                x0, y0 + ay.P, y0 + ay.C1Pos, y0 + ay.C2Pos, x0 + ay.ArcU, y0 + ay.ArcV,
                r, x0 + ax.ArcV, y0 + ax.ArcU, x0 + ax.C2Pos, y0, x0 + ax.C1Pos, x0 + ax.P);

            string rt = string.Format(inv,
                " L{0},{1} C{2},{1} {3},{1} {4},{5} A{6},{6} 0 0 1 {7},{8} C{9},{10} {9},{11} {9},{12}",
                x1 - ax.P, y0, x1 - ax.C1Pos, x1 - ax.C2Pos, x1 - ax.ArcV, y0 + ax.ArcU,
                r, x1 - ay.ArcU, y0 + ay.ArcV, x1, y0 + ay.C2Pos, y0 + ay.C1Pos, y0 + ay.P);

            string rb = string.Format(inv,
                " L{0},{1} C{0},{2} {0},{3} {4},{5} A{6},{6} 0 0 1 {7},{8} C{9},{10} {11},{10} {12},{10}",
                x1, y1 - ay.P, y1 - ay.C1Pos, y1 - ay.C2Pos, x1 - ay.ArcU, y1 - ay.ArcV,
                r, x1 - ax.ArcV, y1 - ax.ArcU, x1 - ax.C2Pos, y1, x1 - ax.C1Pos, x1 - ax.P);

            string lb = string.Format(inv,
                " L{0},{1} C{2},{1} {3},{1} {4},{5} A{6},{6} 0 0 1 {7},{8} C{9},{10} {9},{11} {9},{12} L{9},{13} Z",
                x0 + ax.P, y1, x0 + ax.C1Pos, x0 + ax.C2Pos, x0 + ax.ArcV, y1 - ax.ArcU,
                r, x0 + ay.ArcU, y1 - ay.ArcV, x0, y1 - ay.C2Pos, y1 - ay.C1Pos, y1 - ay.P, y0 + ay.P);

            return lt + rt + rb + lb;
        }
    }
}
