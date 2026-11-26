using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace VideoKioskSync {
    public class PlaylistManager : IDisposable {
        public static readonly HashSet<string> VideoExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".mp4", ".mkv", ".avi", ".webm", ".mov", ".wmv", ".m4v"
        };

        public static readonly HashSet<string> ImageExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff"
        };

        private static readonly HashSet<string> SupportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".mp4", ".mkv", ".avi", ".webm", ".mov", ".wmv", ".m4v",
            ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff"
        };

        public static bool IsImageFile(string filePath) {
            if (string.IsNullOrEmpty(filePath)) return false;
            try {
                return ImageExtensions.Contains(Path.GetExtension(filePath));
            } catch {
                return false;
            }
        }

        public static bool IsVideoFile(string filePath) {
            if (string.IsNullOrEmpty(filePath)) return false;
            try {
                return VideoExtensions.Contains(Path.GetExtension(filePath));
            } catch {
                return false;
            }
        }

        public static bool IsFileReady(string filePath) {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return false;
            try {
                using (FileStream stream = File.Open(filePath, FileMode.Open, FileAccess.Read, FileShare.Read)) {
                    return stream.Length > 0;
                }
            } catch (IOException) {
                return false;
            } catch {
                return false;
            }
        }

        private List<string> _files = new List<string>();
        private int _currentIndex = -1;
        private string _folderPath = string.Empty;

        private FileSystemWatcher _watcher;
        private Timer _debounceTimer;
        private readonly object _lock = new object();
        private string _lastDetectedFile;
        private bool _disposed;

        public event Action<string> MediaFileDetected;
        public event Action PlaylistRefreshed;

        public string FolderPath {
            get {
                lock (_lock) {
                    return _folderPath;
                }
            }
        }

        public List<string> Files {
            get {
                lock (_lock) {
                    return new List<string>(_files);
                }
            }
        }

        public int CurrentIndex {
            get {
                lock (_lock) {
                    return _currentIndex;
                }
            }
            set {
                lock (_lock) {
                    if (_files.Count > 0 && value >= 0 && value < _files.Count) {
                        _currentIndex = value;
                    }
                }
            }
        }

        public string Current {
            get {
                lock (_lock) {
                    if (_currentIndex >= 0 && _currentIndex < _files.Count) {
                        return _files[_currentIndex];
                    }
                    return null;
                }
            }
        }

        public bool HasMultiple {
            get {
                lock (_lock) {
                    return _files.Count > 1;
                }
            }
        }

        public void LoadFolder(string folderPath, string selectedFile = null) {
            StopWatching();

            lock (_lock) {
                _files.Clear();
                _currentIndex = -1;
                _folderPath = string.IsNullOrEmpty(folderPath) ? string.Empty : folderPath;
            }

            if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath)) {
                return;
            }

            try {
                var dir = new DirectoryInfo(folderPath);
                var found = new List<string>();

                foreach (var file in dir.GetFiles("*.*", SearchOption.TopDirectoryOnly)) {
                    if (SupportedExtensions.Contains(file.Extension)) {
                        found.Add(file.FullName);
                    }
                }

                found.Sort(StringComparer.OrdinalIgnoreCase);

                lock (_lock) {
                    _files = found;
                    if (_files.Count > 0) {
                        if (!string.IsNullOrEmpty(selectedFile)) {
                            int index = _files.FindIndex(f => string.Equals(f, selectedFile, StringComparison.OrdinalIgnoreCase));
                            _currentIndex = (index >= 0) ? index : 0;
                        } else {
                            _currentIndex = 0;
                        }
                    }
                }
            } catch { }

            StartWatching();
        }

        public void StartWatching() {
            lock (_lock) {
                if (_disposed) return;
                StopWatching();

                if (string.IsNullOrEmpty(_folderPath) || !Directory.Exists(_folderPath)) {
                    return;
                }

                try {
                    _watcher = new FileSystemWatcher(_folderPath);
                    _watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime;
                    _watcher.IncludeSubdirectories = false;

                    _watcher.Created += (s, e) => HandleFileSystemEvent(e.FullPath);
                    _watcher.Changed += (s, e) => HandleFileSystemEvent(e.FullPath);
                    _watcher.Deleted += (s, e) => HandleFileSystemEvent(e.FullPath);
                    _watcher.Renamed += (s, e) => HandleRenamedEvent(e.OldFullPath, e.FullPath);

                    _watcher.EnableRaisingEvents = true;
                } catch { }
            }
        }

        public void StopWatching() {
            lock (_lock) {
                if (_debounceTimer != null) {
                    try { _debounceTimer.Dispose(); } catch { }
                    _debounceTimer = null;
                }

                if (_watcher != null) {
                    try {
                        _watcher.EnableRaisingEvents = false;
                        _watcher.Dispose();
                    } catch { }
                    _watcher = null;
                }
            }
        }

        private void HandleFileSystemEvent(string path) {
            if (string.IsNullOrEmpty(path)) return;
            string ext = Path.GetExtension(path);
            if (SupportedExtensions.Contains(ext)) {
                ScheduleReload(path);
            }
        }

        private void HandleRenamedEvent(string oldPath, string newPath) {
            string oldExt = Path.GetExtension(oldPath);
            string newExt = Path.GetExtension(newPath);
            if (SupportedExtensions.Contains(oldExt) || SupportedExtensions.Contains(newExt)) {
                ScheduleReload(newPath);
            }
        }

        private void ScheduleReload(string filePath) {
            lock (_lock) {
                if (_disposed) return;
                _lastDetectedFile = filePath;
                if (_debounceTimer == null) {
                    _debounceTimer = new Timer(OnDebounceElapsed, null, 750, Timeout.Infinite);
                } else {
                    _debounceTimer.Change(750, Timeout.Infinite);
                }
            }
        }

        private void OnDebounceElapsed(object state) {
            string candidateFile;
            lock (_lock) {
                if (_disposed) return;
                candidateFile = _lastDetectedFile;
            }

            if (!string.IsNullOrEmpty(candidateFile) && File.Exists(candidateFile)) {
                if (!IsFileReady(candidateFile)) {
                    lock (_lock) {
                        if (!_disposed && _debounceTimer != null) {
                            _debounceTimer.Change(500, Timeout.Infinite);
                        }
                    }
                    return;
                }
            }

            ReloadFolderContent(candidateFile);
        }

        public void ReloadFolderContent(string candidateFile = null) {
            string folder;
            lock (_lock) {
                folder = _folderPath;
            }

            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) {
                lock (_lock) {
                    _files.Clear();
                    _currentIndex = -1;
                }
                Action refreshedHandler = PlaylistRefreshed;
                if (refreshedHandler != null) {
                    refreshedHandler();
                }
                return;
            }

            var found = new List<string>();
            try {
                var dir = new DirectoryInfo(folder);
                foreach (var file in dir.GetFiles("*.*", SearchOption.TopDirectoryOnly)) {
                    if (SupportedExtensions.Contains(file.Extension)) {
                        found.Add(file.FullName);
                    }
                }
                found.Sort(StringComparer.OrdinalIgnoreCase);
            } catch { }

            bool fileAddedOrReplaced = false;
            string mediaToNotify = null;

            lock (_lock) {
                string previousCurrent = (_currentIndex >= 0 && _currentIndex < _files.Count)
                    ? _files[_currentIndex]
                    : null;

                _files = found;

                if (_files.Count > 0) {
                    if (!string.IsNullOrEmpty(candidateFile) && _files.Contains(candidateFile)) {
                        _currentIndex = _files.IndexOf(candidateFile);
                        fileAddedOrReplaced = true;
                        mediaToNotify = candidateFile;
                    } else if (!string.IsNullOrEmpty(previousCurrent) && _files.Contains(previousCurrent)) {
                        _currentIndex = _files.IndexOf(previousCurrent);
                    } else {
                        _currentIndex = 0;
                        fileAddedOrReplaced = true;
                        mediaToNotify = _files[0];
                    }
                } else {
                    _currentIndex = -1;
                }
            }

            Action onRefreshed = PlaylistRefreshed;
            if (onRefreshed != null) {
                onRefreshed();
            }

            if (fileAddedOrReplaced && !string.IsNullOrEmpty(mediaToNotify)) {
                Action<string> onMediaDetected = MediaFileDetected;
                if (onMediaDetected != null) {
                    onMediaDetected(mediaToNotify);
                }
            }
        }

        public string Next() {
            lock (_lock) {
                if (_files.Count == 0) return null;
                _currentIndex = (_currentIndex + 1) % _files.Count;
                return Current;
            }
        }

        public string Previous() {
            lock (_lock) {
                if (_files.Count == 0) return null;
                _currentIndex = (_currentIndex - 1 + _files.Count) % _files.Count;
                return Current;
            }
        }

        public void Dispose() {
            _disposed = true;
            StopWatching();
        }
    }
}
