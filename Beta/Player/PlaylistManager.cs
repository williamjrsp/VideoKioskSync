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

        private const int MaxFileReadyRetries = 20;
        private const int ScheduleEvaluationIntervalMs = 30000;

        private List<string> _allFiles = new List<string>();
        private List<string> _files = new List<string>();
        private int _currentIndex = -1;
        private string _folderPath = string.Empty;
        private string _lastDisplayedFile;
        private bool _isUsingScheduleFallback;

        private FileSystemWatcher _watcher;
        private Timer _debounceTimer;
        private Timer _watcherRecoveryTimer;
        private Timer _scheduleTimer;
        private readonly object _lock = new object();
        private string _lastDetectedFile;
        private int _fileReadyRetries;
        private int _folderGeneration;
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

        public List<string> AllFiles {
            get {
                lock (_lock) {
                    return new List<string>(_allFiles);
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

        public bool IsUsingScheduleFallback {
            get {
                lock (_lock) {
                    return _isUsingScheduleFallback;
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
                        _lastDisplayedFile = _files[_currentIndex];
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

        public bool SetCurrentByPath(string filePath) {
            if (string.IsNullOrEmpty(filePath)) return false;
            lock (_lock) {
                int allIdx = _allFiles.FindIndex(f => string.Equals(f, filePath, StringComparison.OrdinalIgnoreCase));
                if (allIdx >= 0) {
                    _lastDisplayedFile = _allFiles[allIdx];
                }
                int idx = _files.FindIndex(f => string.Equals(f, filePath, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0) {
                    _currentIndex = idx;
                    _lastDisplayedFile = _files[idx];
                    return true;
                }
                return false;
            }
        }

        public void LoadFolder(string folderPath, string selectedFile = null) {
            StopWatching();

            int gen;
            lock (_lock) {
                if (_disposed) return;
                _folderGeneration++;
                gen = _folderGeneration;
                _allFiles.Clear();
                _files.Clear();
                _currentIndex = -1;
                _isUsingScheduleFallback = false;
                _lastDisplayedFile = selectedFile;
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

                var orderedAll = PlaylistRulesStore.ApplyOrder(folderPath, found);
                DateTime localNow = DateTime.Now;

                lock (_lock) {
                    if (_disposed || _folderGeneration != gen) return;
                    _allFiles = orderedAll;
                    bool usedFallback;
                    _files = ComputePlayableFiles(_allFiles, _folderPath, localNow, selectedFile, _lastDisplayedFile, out usedFallback);
                    _isUsingScheduleFallback = usedFallback;

                    if (_files.Count > 0) {
                        if (!string.IsNullOrEmpty(selectedFile)) {
                            int index = _files.FindIndex(f => string.Equals(f, selectedFile, StringComparison.OrdinalIgnoreCase));
                            _currentIndex = (index >= 0) ? index : 0;
                        } else {
                            _currentIndex = 0;
                        }
                        _lastDisplayedFile = _files[_currentIndex];
                    } else {
                        _currentIndex = -1;
                    }
                }
            } catch { }

            StartWatching();
            EnsureScheduleTimerRunning();
        }

        public void ReloadRules() {
            ReloadRules(DateTime.Now);
        }

        public void ReloadRules(DateTime localNow) {
            bool raiseRefreshed = false;
            lock (_lock) {
                if (_disposed) return;
                string previousCurrent = (_currentIndex >= 0 && _currentIndex < _files.Count)
                    ? _files[_currentIndex]
                    : _lastDisplayedFile;

                var orderedAll = PlaylistRulesStore.ApplyOrder(_folderPath, _allFiles);
                _allFiles = orderedAll;

                bool usedFallback;
                var nextPlayable = ComputePlayableFiles(_allFiles, _folderPath, localNow, previousCurrent, _lastDisplayedFile, out usedFallback);
                _files = nextPlayable;
                _isUsingScheduleFallback = usedFallback;

                if (_files.Count > 0) {
                    int prevIdx = !string.IsNullOrEmpty(previousCurrent)
                        ? _files.FindIndex(f => string.Equals(f, previousCurrent, StringComparison.OrdinalIgnoreCase))
                        : -1;
                    _currentIndex = prevIdx >= 0 ? prevIdx : 0;
                    _lastDisplayedFile = _files[_currentIndex];
                } else {
                    _currentIndex = -1;
                }
                raiseRefreshed = true;
            }

            if (raiseRefreshed) {
                Action onRefreshed = PlaylistRefreshed;
                if (onRefreshed != null) {
                    onRefreshed();
                }
            }
        }

        private void EnsureScheduleTimerRunning() {
            lock (_lock) {
                if (_disposed) return;
                if (_scheduleTimer == null) {
                    _scheduleTimer = new Timer(OnScheduleTimerElapsed, null, ScheduleEvaluationIntervalMs, ScheduleEvaluationIntervalMs);
                }
            }
        }

        private void OnScheduleTimerElapsed(object state) {
            bool changed = false;
            DateTime localNow = DateTime.Now;

            lock (_lock) {
                if (_disposed || _allFiles.Count == 0) return;

                string previousCurrent = (_currentIndex >= 0 && _currentIndex < _files.Count)
                    ? _files[_currentIndex]
                    : _lastDisplayedFile;

                bool usedFallback;
                var nextPlayable = ComputePlayableFiles(_allFiles, _folderPath, localNow, previousCurrent, _lastDisplayedFile, out usedFallback);

                if (usedFallback != _isUsingScheduleFallback || !AreFileListsEqual(_files, nextPlayable)) {
                    _files = nextPlayable;
                    _isUsingScheduleFallback = usedFallback;

                    if (_files.Count > 0) {
                        int prevIdx = !string.IsNullOrEmpty(previousCurrent)
                            ? _files.FindIndex(f => string.Equals(f, previousCurrent, StringComparison.OrdinalIgnoreCase))
                            : -1;
                        _currentIndex = prevIdx >= 0 ? prevIdx : 0;
                        _lastDisplayedFile = _files[_currentIndex];
                    } else {
                        _currentIndex = -1;
                    }
                    changed = true;
                }
            }

            if (changed) {
                Action onRefreshed = PlaylistRefreshed;
                if (onRefreshed != null) {
                    onRefreshed();
                }
            }
        }

        private static List<string> ComputePlayableFiles(
            List<string> orderedAll,
            string folderPath,
            DateTime localNow,
            string preferredFallback,
            string lastDisplayedFallback,
            out bool usedFallback)
        {
            usedFallback = false;
            var active = new List<string>();
            if (orderedAll == null || orderedAll.Count == 0) return active;

            for (int i = 0; i < orderedAll.Count; i++) {
                string fullPath = orderedAll[i];
                string fileName = Path.GetFileName(fullPath);
                if (PlaylistRulesStore.IsMediaActiveAt(folderPath, fileName, localNow)) {
                    active.Add(fullPath);
                }
            }

            if (active.Count > 0) {
                return active;
            }

            // CRITICAL FALLBACK RULE: Keep repeating the last displayed media (if still present in AllFiles)
            // or AllFiles[0] as the single playable fallback entry until another media enters its active window.
            usedFallback = true;
            string fallback = FindInList(orderedAll, preferredFallback);
            if (string.IsNullOrEmpty(fallback)) {
                fallback = FindInList(orderedAll, lastDisplayedFallback);
            }
            if (string.IsNullOrEmpty(fallback)) {
                fallback = orderedAll[0];
            }
            active.Add(fallback);
            return active;
        }

        private static string FindInList(List<string> list, string target) {
            if (list == null || string.IsNullOrEmpty(target)) return null;
            for (int i = 0; i < list.Count; i++) {
                if (string.Equals(list[i], target, StringComparison.OrdinalIgnoreCase)) {
                    return list[i];
                }
            }
            return null;
        }

        private static bool AreFileListsEqual(List<string> a, List<string> b) {
            if (a == null && b == null) return true;
            if (a == null || b == null) return false;
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) {
                if (!string.Equals(a[i], b[i], StringComparison.OrdinalIgnoreCase)) return false;
            }
            return true;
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
                    _watcher.Error += OnWatcherError;

                    _watcher.EnableRaisingEvents = true;
                } catch { }
            }
        }

        private void OnWatcherError(object sender, ErrorEventArgs e) {
            lock (_lock) {
                if (_disposed) return;
                if (_watcherRecoveryTimer == null) {
                    _watcherRecoveryTimer = new Timer(OnWatcherRecoveryElapsed, null, 2000, Timeout.Infinite);
                } else {
                    _watcherRecoveryTimer.Change(2000, Timeout.Infinite);
                }
            }
        }

        private void OnWatcherRecoveryElapsed(object state) {
            int gen;
            string folder;
            lock (_lock) {
                if (_disposed) return;
                gen = _folderGeneration;
                folder = _folderPath;
            }
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) {
                return;
            }
            try {
                StartWatching();
                ReloadFolderContentInternal(null, gen);
            } catch { }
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
                        _watcher.Error -= OnWatcherError;
                        _watcher.Dispose();
                    } catch { }
                    _watcher = null;
                }
            }
        }

        private void HandleFileSystemEvent(string path) {
            if (string.IsNullOrEmpty(path)) return;
            try {
                string ext = Path.GetExtension(path);
                if (SupportedExtensions.Contains(ext)) {
                    ScheduleReload(path);
                }
            } catch { }
        }

        private void HandleRenamedEvent(string oldPath, string newPath) {
            try {
                string oldExt = string.IsNullOrEmpty(oldPath) ? string.Empty : Path.GetExtension(oldPath);
                string newExt = string.IsNullOrEmpty(newPath) ? string.Empty : Path.GetExtension(newPath);
                if (SupportedExtensions.Contains(oldExt) || SupportedExtensions.Contains(newExt)) {
                    ScheduleReload(newPath);
                }
            } catch { }
        }

        private void ScheduleReload(string filePath) {
            lock (_lock) {
                if (_disposed) return;
                _lastDetectedFile = filePath;
                _fileReadyRetries = 0;
                if (_debounceTimer == null) {
                    _debounceTimer = new Timer(OnDebounceElapsed, null, 750, Timeout.Infinite);
                } else {
                    _debounceTimer.Change(750, Timeout.Infinite);
                }
            }
        }

        private void OnDebounceElapsed(object state) {
            string candidateFile;
            int gen;
            lock (_lock) {
                if (_disposed) return;
                candidateFile = _lastDetectedFile;
                gen = _folderGeneration;
            }

            if (!string.IsNullOrEmpty(candidateFile) && File.Exists(candidateFile)) {
                if (!IsFileReady(candidateFile)) {
                    bool shouldRetry = false;
                    lock (_lock) {
                        if (_disposed || _folderGeneration != gen) return;
                        _fileReadyRetries++;
                        if (_fileReadyRetries <= MaxFileReadyRetries && _debounceTimer != null) {
                            _debounceTimer.Change(500, Timeout.Infinite);
                            shouldRetry = true;
                        }
                    }
                    if (shouldRetry) return;
                    candidateFile = null;
                }
            }

            ReloadFolderContentInternal(candidateFile, gen);
        }

        public void ReloadFolderContent(string candidateFile = null) {
            ReloadFolderContentInternal(candidateFile, null);
        }

        private void ReloadFolderContentInternal(string candidateFile, int? expectedGeneration) {
            string folder;
            int gen;
            lock (_lock) {
                if (_disposed) return;
                if (expectedGeneration.HasValue && _folderGeneration != expectedGeneration.Value) return;
                folder = _folderPath;
                gen = _folderGeneration;
            }

            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) {
                lock (_lock) {
                    if (_disposed || _folderGeneration != gen) return;
                    _allFiles.Clear();
                    _files.Clear();
                    _currentIndex = -1;
                    _isUsingScheduleFallback = false;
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
            } catch { }

            var orderedAll = PlaylistRulesStore.ApplyOrder(folder, found);
            DateTime localNow = DateTime.Now;

            bool shouldNotifyDetected = false;
            string mediaToNotify = null;

            lock (_lock) {
                if (_disposed || _folderGeneration != gen) return;

                string previousCurrent = (_currentIndex >= 0 && _currentIndex < _files.Count)
                    ? _files[_currentIndex]
                    : _lastDisplayedFile;

                _allFiles = orderedAll;
                bool usedFallback;
                _files = ComputePlayableFiles(_allFiles, _folderPath, localNow, previousCurrent, _lastDisplayedFile, out usedFallback);
                _isUsingScheduleFallback = usedFallback;

                if (_files.Count > 0) {
                    int prevIdx = !string.IsNullOrEmpty(previousCurrent)
                        ? _files.FindIndex(f => string.Equals(f, previousCurrent, StringComparison.OrdinalIgnoreCase))
                        : -1;
                    int candidateIdx = !string.IsNullOrEmpty(candidateFile)
                        ? _files.FindIndex(f => string.Equals(f, candidateFile, StringComparison.OrdinalIgnoreCase))
                        : -1;

                    if (prevIdx >= 0) {
                        _currentIndex = prevIdx;
                    } else if (candidateIdx >= 0) {
                        _currentIndex = candidateIdx;
                        shouldNotifyDetected = true;
                        mediaToNotify = _files[candidateIdx];
                    } else {
                        _currentIndex = 0;
                        shouldNotifyDetected = true;
                        mediaToNotify = _files[0];
                    }
                    _lastDisplayedFile = _files[_currentIndex];
                } else {
                    _currentIndex = -1;
                }
            }

            Action onRefreshed = PlaylistRefreshed;
            if (onRefreshed != null) {
                onRefreshed();
            }

            if (shouldNotifyDetected && !string.IsNullOrEmpty(mediaToNotify)) {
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
                _lastDisplayedFile = _files[_currentIndex];
                return Current;
            }
        }

        public string Previous() {
            lock (_lock) {
                if (_files.Count == 0) return null;
                _currentIndex = (_currentIndex - 1 + _files.Count) % _files.Count;
                _lastDisplayedFile = _files[_currentIndex];
                return Current;
            }
        }

        public void Dispose() {
            lock (_lock) {
                _disposed = true;
                _folderGeneration++;
                if (_watcherRecoveryTimer != null) {
                    try { _watcherRecoveryTimer.Dispose(); } catch { }
                    _watcherRecoveryTimer = null;
                }
                if (_scheduleTimer != null) {
                    try { _scheduleTimer.Dispose(); } catch { }
                    _scheduleTimer = null;
                }
            }
            StopWatching();
        }
    }
}
