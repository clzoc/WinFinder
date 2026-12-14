using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;

namespace WinFinder {
    public class NaturalStringComparer : IComparer<string>, IComparer {
        public static readonly NaturalStringComparer Instance = new NaturalStringComparer();

        public int Compare(string x, string y) {
            if (ReferenceEquals(x, y)) return 0;
            if (x == null) return -1;
            if (y == null) return 1;

            int ix = 0;
            int iy = 0;
            int lx = x.Length;
            int ly = y.Length;

            while (ix < lx && iy < ly) {
                bool xIsDigit = char.IsDigit(x[ix]);
                bool yIsDigit = char.IsDigit(y[iy]);

                if (xIsDigit && yIsDigit) {
                    int xStart = ix;
                    while (ix < lx && char.IsDigit(x[ix])) ix++;
                    int yStart = iy;
                    while (iy < ly && char.IsDigit(y[iy])) iy++;

                    int cmp = CompareNumericSlices(x, xStart, ix - xStart, y, yStart, iy - yStart);
                    if (cmp != 0) return cmp;
                } else {
                    char cx = char.ToUpperInvariant(x[ix]);
                    char cy = char.ToUpperInvariant(y[iy]);
                    if (cx != cy) {
                        return cx.CompareTo(cy);
                    }
                    ix++;
                    iy++;
                }
            }

            if (ix < lx) return 1;
            if (iy < ly) return -1;
            return 0;
        }

        private static int CompareNumericSlices(string x, int xStart, int xLen, string y, int yStart, int yLen) {
            int xTrim = xStart;
            int xEnd = xStart + xLen;
            while (xTrim < xEnd && x[xTrim] == '0') xTrim++;

            int yTrim = yStart;
            int yEnd = yStart + yLen;
            while (yTrim < yEnd && y[yTrim] == '0') yTrim++;

            int xSigLen = xEnd - xTrim;
            int ySigLen = yEnd - yTrim;

            if (xSigLen != ySigLen) {
                return xSigLen.CompareTo(ySigLen);
            }

            for (int i = 0; i < xSigLen; i++) {
                char cx = x[xTrim + i];
                char cy = y[yTrim + i];
                if (cx != cy) {
                    return cx.CompareTo(cy);
                }
            }

            // Tie-break equal numeric values by shorter leading zeros first for determinism.
            return xLen.CompareTo(yLen);
        }

        public int Compare(object x, object y) {
            if (ReferenceEquals(x, y)) return 0;
            if (x == null) return -1;
            if (y == null) return 1;

            return Compare(x.ToString(), y.ToString());
        }

        public static IComparer CreateComparerForProperty(string propertyName, ListSortDirection sortDirection) {
            return new NaturalStringComparerForProperty(propertyName, sortDirection);
        }

        private sealed class NaturalStringComparerForProperty : IComparer {
            private readonly string _propertyName;
            private readonly ListSortDirection _sortDirection;

            public NaturalStringComparerForProperty(string propertyName, ListSortDirection sortDirection) {
                _propertyName = propertyName ?? string.Empty;
                _sortDirection = sortDirection;
            }

            public int Compare(object x, object y) {
                if (ReferenceEquals(x, y)) return 0;
                if (x == null) return -1;
                if (y == null) return 1;

                if (x is MyStruct mx && y is MyStruct my) {
                    return CompareItems(mx, my);
                }

                object xVal = GetRawPropertyValue(x, _propertyName);
                object yVal = GetRawPropertyValue(y, _propertyName);
                int result = CompareRawValues(xVal, yVal);
                return _sortDirection == ListSortDirection.Ascending ? result : -result;
            }

            private int CompareItems(MyStruct x, MyStruct y) {
                // Keep folders grouped ahead of files, matching Finder/Explorer behavior.
                if (x.IsDirectory != y.IsDirectory) {
                    return x.IsDirectory ? -1 : 1;
                }

                int comparison;
                switch (_propertyName) {
                    case nameof(MyStruct.X4):
                    case nameof(MyStruct.SizeDisplay):
                        comparison = x.X4.CompareTo(y.X4);
                        break;
                    case nameof(MyStruct.X1):
                    case nameof(MyStruct.ModifiedTime):
                        if (x.ModifiedTime.HasValue || y.ModifiedTime.HasValue) {
                            DateTime dx = x.ModifiedTime ?? DateTime.MinValue;
                            DateTime dy = y.ModifiedTime ?? DateTime.MinValue;
                            comparison = dx.CompareTo(dy);
                        } else {
                            comparison = string.Compare(x.X1, y.X1, StringComparison.Ordinal);
                        }
                        break;
                    case nameof(MyStruct.X2):
                        comparison = Instance.Compare(x.X2, y.X2);
                        break;
                    case nameof(MyStruct.X0):
                        comparison = Instance.Compare(x.X0, y.X0);
                        break;
                    default:
                        comparison = CompareRawValues(GetRawPropertyValue(x, _propertyName), GetRawPropertyValue(y, _propertyName));
                        break;
                }

                if (comparison == 0 && !string.Equals(_propertyName, nameof(MyStruct.X0), StringComparison.Ordinal)) {
                    comparison = Instance.Compare(x.X0, y.X0);
                    return comparison;
                }

                return _sortDirection == ListSortDirection.Ascending ? comparison : -comparison;
            }

            private static int CompareRawValues(object xVal, object yVal) {
                if (ReferenceEquals(xVal, yVal)) return 0;
                if (xVal == null) return -1;
                if (yVal == null) return 1;

                if (xVal is long xl && yVal is long yl) return xl.CompareTo(yl);
                if (xVal is int xi && yVal is int yi) return xi.CompareTo(yi);
                if (xVal is double xd && yVal is double yd) return xd.CompareTo(yd);
                if (xVal is DateTime xdt && yVal is DateTime ydt) return xdt.CompareTo(ydt);

                return Instance.Compare(xVal.ToString(), yVal.ToString());
            }

            private static object GetRawPropertyValue(object obj, string propertyName) {
                if (string.IsNullOrEmpty(propertyName)) return null;
                var property = obj.GetType().GetProperty(propertyName);
                return property?.GetValue(obj);
            }
        }
    }
}
