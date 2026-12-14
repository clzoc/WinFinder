using System;
using System.Collections.Generic;
using System.IO;

namespace WinFinder.Utilities {
    public sealed class NavigationHistory {
        private readonly List<string> _backStack = new List<string>();
        private readonly Stack<string> _forwardStack = new Stack<string>();
        private readonly int _maxEntries;

        public NavigationHistory(int maxEntries = 100) {
            _maxEntries = Math.Max(1, maxEntries);
        }

        public string Current { get; private set; } = string.Empty;
        public bool CanGoBack => _backStack.Count > 0;
        public bool CanGoForward => _forwardStack.Count > 0;
        public int BackCount => _backStack.Count;
        public int ForwardCount => _forwardStack.Count;

        public void NavigateTo(string path) {
            string normalized = NormalizeKey(path);
            if (string.IsNullOrWhiteSpace(normalized)) {
                return;
            }

            if (string.Equals(NormalizeKey(Current), normalized, StringComparison.OrdinalIgnoreCase)) {
                Current = path;
                return;
            }

            if (!string.IsNullOrWhiteSpace(Current)) {
                _backStack.Add(Current);
                if (_backStack.Count > _maxEntries) {
                    _backStack.RemoveAt(0);
                }
            }

            Current = path;
            _forwardStack.Clear();
        }

        public bool TryGoBack(out string targetPath) {
            if (_backStack.Count == 0) {
                targetPath = string.Empty;
                return false;
            }

            if (!string.IsNullOrWhiteSpace(Current)) {
                _forwardStack.Push(Current);
            }

            int lastIndex = _backStack.Count - 1;
            targetPath = _backStack[lastIndex];
            _backStack.RemoveAt(lastIndex);
            Current = targetPath;
            return true;
        }

        public bool TryGoForward(out string targetPath) {
            if (_forwardStack.Count == 0) {
                targetPath = string.Empty;
                return false;
            }

            if (!string.IsNullOrWhiteSpace(Current)) {
                _backStack.Add(Current);
                if (_backStack.Count > _maxEntries) {
                    _backStack.RemoveAt(0);
                }
            }

            targetPath = _forwardStack.Pop();
            Current = targetPath;
            return true;
        }

        /// <summary>
        /// Returns recent back-history paths ordered from most-recent (step 1) to oldest.
        /// </summary>
        public IReadOnlyList<string> GetBackEntries(int maxCount = 15) {
            var list = new List<string>();
            for (int i = _backStack.Count - 1; i >= 0 && list.Count < maxCount; i--) {
                list.Add(_backStack[i]);
            }
            return list;
        }

        /// <summary>
        /// Returns forward-history paths ordered from next (step 1) onward.
        /// </summary>
        public IReadOnlyList<string> GetForwardEntries(int maxCount = 15) {
            var list = new List<string>();
            foreach (string path in _forwardStack) {
                list.Add(path);
                if (list.Count >= maxCount) break;
            }
            return list;
        }

        public bool TryJumpBack(int steps, out string targetPath) {
            targetPath = string.Empty;
            if (steps <= 0 || steps > _backStack.Count) return false;
            for (int i = 0; i < steps; i++) {
                if (!TryGoBack(out targetPath)) return false;
            }
            return true;
        }

        public bool TryJumpForward(int steps, out string targetPath) {
            targetPath = string.Empty;
            if (steps <= 0 || steps > _forwardStack.Count) return false;
            for (int i = 0; i < steps; i++) {
                if (!TryGoForward(out targetPath)) return false;
            }
            return true;
        }

        private static string NormalizeKey(string path) {
            if (string.IsNullOrWhiteSpace(path)) {
                return string.Empty;
            }

            string trimmed = path.Trim();
            if (trimmed.Length == 2 && trimmed[1] == ':') {
                return trimmed + @"\";
            }

            if (trimmed.Length > 3) {
                trimmed = trimmed.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            return trimmed;
        }
    }
}
