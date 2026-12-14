using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WinFinder.Utilities;

namespace WinFinder.Controls {
    public partial class WorkspacePane {
        private Point selectionStart;
        private Point _selectionEndPoint;
        private bool isPendingMarquee;
        private bool isSelecting;
        private bool isDraggingItems;
        private Point itemDragStartPoint;
        private SquircleBorder selectionArea;
        private HashSet<MyStruct> marqueeInitialSelection = new HashSet<MyStruct>();

        private DispatcherTimer _autoScrollTimer;
        private double _autoScrollSpeed;
        private Point _lastMousePosition;
        private const double ScrollEdgeThreshold = 28;
        private const double ScrollSpeedFactor = 6.0;
        private const double MarqueeDragThreshold = 4.0;

        private void ContentGrid_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
            if (e.ChangedButton != MouseButton.Left) return;
            if (MillerColumnsHost != null && MillerColumnsHost.Visibility == Visibility.Visible) return;

            DependencyObject source = e.OriginalSource as DependencyObject;
            if (IsChromeOrHeaderHit(source)) {
                return;
            }

            ListViewItem hitItem = FindAncestor<ListViewItem>(source);
            if (hitItem != null) {
                // Record potential drag-out start for selected item(s); let WPF handle normal click/Ctrl+Click/Shift+Click.
                itemDragStartPoint = e.GetPosition(ContentArea);
                isDraggingItems = true;
                isPendingMarquee = false;
                return;
            }

            // Clicking empty background space prepares marquee selection (and clears selection unless Ctrl is held).
            isDraggingItems = false;
            selectionStart = e.GetPosition(ContentArea);
            _selectionEndPoint = selectionStart;
            isPendingMarquee = true;
            isSelecting = false;

            bool ctrlHeld = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (ctrlHeld) {
                marqueeInitialSelection = new HashSet<MyStruct>(ListInfo.Where(i => i.IsSelected));
            } else {
                marqueeInitialSelection.Clear();
                ClearSelection();
            }
        }

        private void ContentGrid_MouseMove(object sender, MouseEventArgs e) {
            if (e.LeftButton != MouseButtonState.Pressed) {
                if (isSelecting || isPendingMarquee) {
                    EndMarqueeSelection();
                }
                isDraggingItems = false;
                return;
            }

            Point pos = e.GetPosition(ContentArea);

            // Handle initiating native FileDrop drag-and-drop from selected items.
            if (isDraggingItems && !isSelecting && !isPendingMarquee) {
                if (Math.Abs(pos.X - itemDragStartPoint.X) > SystemParameters.MinimumHorizontalDragDistance
                    || Math.Abs(pos.Y - itemDragStartPoint.Y) > SystemParameters.MinimumVerticalDragDistance) {
                    isDraggingItems = false;
                    StartDragSelectedItems();
                }
                return;
            }

            if (isPendingMarquee && !isSelecting) {
                if (Math.Abs(pos.X - selectionStart.X) < MarqueeDragThreshold
                    && Math.Abs(pos.Y - selectionStart.Y) < MarqueeDragThreshold) {
                    return;
                }

                isPendingMarquee = false;
                isSelecting = true;

                selectionArea = new SquircleBorder {
                    Background = palette.SelectionBoxBackground,
                    BorderBrush = palette.SelectionBoxBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = 14.0,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    IsHitTestVisible = false
                };

                ContentArea.CaptureMouse();
                ContentArea.Children.Add(selectionArea);
            }

            if (!isSelecting) return;

            _lastMousePosition = pos;
            _selectionEndPoint = ClampToContentArea(pos);

            UpdateSelectionBox();

            double scrollRef = 0;
            bool shouldScroll = false;
            if (_lastMousePosition.Y > ContentArea.ActualHeight - ScrollEdgeThreshold) {
                scrollRef = _lastMousePosition.Y - (ContentArea.ActualHeight - ScrollEdgeThreshold);
                shouldScroll = true;
            } else if (_lastMousePosition.Y < ScrollEdgeThreshold) {
                scrollRef = _lastMousePosition.Y - ScrollEdgeThreshold;
                shouldScroll = true;
            }

            _autoScrollSpeed = scrollRef * ScrollSpeedFactor;

            if (shouldScroll) {
                if (!_autoScrollTimer.IsEnabled) _autoScrollTimer.Start();
            } else {
                if (_autoScrollTimer.IsEnabled) _autoScrollTimer.Stop();
            }

            UpdateSelectedItems();
        }

        private Point ClampToContentArea(Point pt) {
            double x = Math.Max(0, Math.Min(ContentArea.ActualWidth, pt.X));
            double y = Math.Max(0, Math.Min(ContentArea.ActualHeight, pt.Y));
            return new Point(x, y);
        }

        private void UpdateSelectionBox() {
            if (selectionArea == null) return;

            double clampedStartX = Math.Max(0, Math.Min(ContentArea.ActualWidth, selectionStart.X));
            double clampedStartY = Math.Max(0, Math.Min(ContentArea.ActualHeight, selectionStart.Y));

            double left = Math.Min(clampedStartX, _selectionEndPoint.X);
            double top = Math.Min(clampedStartY, _selectionEndPoint.Y);
            double width = Math.Abs(clampedStartX - _selectionEndPoint.X);
            double height = Math.Abs(clampedStartY - _selectionEndPoint.Y);

            selectionArea.Margin = new Thickness(left, top, 0, 0);
            selectionArea.Width = width;
            selectionArea.Height = height;
        }

        private void UpdateSelectedItems() {
            if (selectionArea == null) return;

            ListView activeListView = GetActiveListView();
            Rect selectionRect = new Rect(selectionArea.Margin.Left, selectionArea.Margin.Top, selectionArea.Width, selectionArea.Height);
            bool ctrlHeld = (Keyboard.Modifiers & ModifierKeys.Control) != 0;

            bool changed = false;
            BeginSelectionBatch();
            try {
                foreach (MyStruct item in activeListView.Items) {
                    var container = activeListView.ItemContainerGenerator.ContainerFromItem(item) as ListViewItem;
                    if (container == null) {
                        continue;
                    }

                    Point itemTopLeft = container.TranslatePoint(new Point(0, 0), ContentArea);
                    Rect itemRect = new Rect(itemTopLeft, new Size(container.ActualWidth, container.ActualHeight));

                    bool intersects = selectionRect.IntersectsWith(itemRect);
                    bool shouldBeSelected = ctrlHeld
                        ? (marqueeInitialSelection.Contains(item) ? !intersects : intersects)
                        : intersects;

                    if (item.IsSelected != shouldBeSelected) {
                        item.IsSelected = shouldBeSelected;
                        changed = true;
                    }
                }
            } finally {
                EndSelectionBatch(changed);
            }
        }

        private void AutoScrollTimer_Tick(object sender, EventArgs e) {
            if (!isSelecting) {
                _autoScrollTimer.Stop();
                return;
            }

            ListView activeListView = GetActiveListView();
            ScrollViewer scrollViewer = FindVisualChild<ScrollViewer>(activeListView);
            if (scrollViewer == null) return;

            double scrollAmount = _autoScrollSpeed * _autoScrollTimer.Interval.TotalSeconds;
            double newOffset = Math.Max(0, Math.Min(scrollViewer.ScrollableHeight, scrollViewer.VerticalOffset + scrollAmount));
            double actualScrolledDistance = newOffset - scrollViewer.VerticalOffset;
            if (Math.Abs(actualScrolledDistance) < 0.5) return;

            scrollViewer.ScrollToVerticalOffset(newOffset);
            selectionStart.Y -= actualScrolledDistance;

            UpdateSelectionBox();
            UpdateSelectedItems();
        }

        private void ContentGrid_MouseUp(object sender, MouseButtonEventArgs e) {
            isDraggingItems = false;
            if (isSelecting || isPendingMarquee) {
                EndMarqueeSelection();
            }
        }

        private void ContentArea_LostMouseCapture(object sender, MouseEventArgs e) {
            if (isSelecting || isPendingMarquee) {
                EndMarqueeSelection();
            }
        }

        private void EndMarqueeSelection() {
            isPendingMarquee = false;
            isSelecting = false;
            marqueeInitialSelection.Clear();

            if (_autoScrollTimer != null && _autoScrollTimer.IsEnabled) {
                _autoScrollTimer.Stop();
            }

            if (ContentArea.IsMouseCaptured) {
                ContentArea.ReleaseMouseCapture();
            }

            if (selectionArea != null) {
                ContentArea.Children.Remove(selectionArea);
                selectionArea = null;
            }
        }

        private void ContentArea_MouseWheel(object sender, MouseWheelEventArgs e) {
            // Ctrl + MouseWheel zooms Grid View tile size smoothly.
            if (ViewMode == PaneViewMode.Grid && (Keyboard.Modifiers & ModifierKeys.Control) != 0) {
                ZoomGrid(e.Delta > 0 ? 12 : -12);
                e.Handled = true;
                return;
            }

            if (!isSelecting) {
                return;
            }

            ListView activeListView = GetActiveListView();
            ScrollViewer scrollViewer = FindVisualChild<ScrollViewer>(activeListView);
            if (scrollViewer == null) return;

            double newOffset = Math.Max(0, Math.Min(scrollViewer.ScrollableHeight, scrollViewer.VerticalOffset - e.Delta));
            double actualScrolledDistance = newOffset - scrollViewer.VerticalOffset;
            if (Math.Abs(actualScrolledDistance) < 0.5) return;

            scrollViewer.ScrollToVerticalOffset(newOffset);
            selectionStart.Y -= actualScrolledDistance;
            UpdateSelectionBox();
            UpdateSelectedItems();

            e.Handled = true;
        }

        private static bool IsChromeOrHeaderHit(DependencyObject source) {
            DependencyObject current = source;
            while (current != null) {
                if (current is GridViewColumnHeader
                    || current is ScrollBar
                    || current is Thumb
                    || current is ButtonBase
                    || current is TextBox) {
                    return true;
                }
                current = VisualTreeHelper.GetParent(current);
            }
            return false;
        }

        private static T FindAncestor<T>(DependencyObject source) where T : DependencyObject {
            DependencyObject current = source;
            while (current != null) {
                if (current is T match) {
                    return match;
                }
                current = VisualTreeHelper.GetParent(current);
            }
            return null;
        }
    }
}
