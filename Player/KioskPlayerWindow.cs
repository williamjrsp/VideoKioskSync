using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace VideoKioskSync {
    public class KioskPlayerWindow : Window, IPlayerController {
        private const int ImageDisplaySeconds = 8;
        private const int TransitionLabelSeconds = 3;
        private const double TransitionLabelOpacity = 0.35;
        private const int PinDisplaySeconds = 30;

        private readonly PlaylistManager _playlist;
        private readonly SyncConfig _config;
        private readonly PairingService _pairingService;
        private readonly SessionManager _sessionManager;

        private Viewbox _mediaViewbox;
        private MediaElement _media;
        private Image _image;
        private DispatcherTimer _imageTimer;
        private DispatcherTimer _statusCacheTimer;
        private bool _currentIsImage;
        private Border _osdBar;
        private TextBlock _lblTitle;
        private TextBlock _lblTransition;
        private DispatcherTimer _transitionTimer;
        private bool _transitionActive;
        private Button _btnPlayPause;
        private DispatcherTimer _mouseTimer;
        private bool _isPlaying = false;
        private string _currentVideoPath = string.Empty;
        private string _lastPlayRequestPath = string.Empty;
        private DateTime _lastPlayRequestUtc = DateTime.MinValue;
        private readonly object _statusCacheLock = new object();
        private StatusResponse _cachedStatus = new StatusResponse { PositionText = "00:00", DurationText = "00:00" };

        private Border _missingMediaPanel;
        private TextBlock _missingMediaTitle;
        private TextBlock _missingMediaDetail;

        private Border _pinOverlay;
        private TextBlock _lblPinCode;
        private TextBlock _lblPinSub;
        private DispatcherTimer _pinTimer;
        private bool _initialPinShown = false;
        private bool _isWindowed = false;
        private Button _btnWindowToggle;
        private int _currentRotationDegrees = 0;
        private volatile bool _isWindowReady = false;
        private volatile bool _isClosingOrClosed = false;
        private string _pendingPlayPath;
        private uint _pendingTkhdWidth = 0;
        private uint _pendingTkhdHeight = 0;
        private bool _manualRotationOverride = false;
        private DispatcherTimer _mediaSizeRetryTimer;
        private int _mediaSizeRetryCount = 0;

        public event Action<string, bool> PlaybackStateChanged;
        public event Action<bool> MuteStateChanged;

        public string CurrentVideoPath {
            get { return _currentVideoPath; }
        }

        public bool IsPlaying {
            get { return _isPlaying; }
        }

        public bool IsReadyForRemote {
            get { return _isWindowReady && !_isClosingOrClosed; }
        }

        public int CurrentRotationDegrees {
            get { return _currentRotationDegrees; }
        }

        public KioskPlayerWindow(
            PlaylistManager playlist,
            SyncConfig config,
            PairingService pairingService,
            SessionManager sessionManager = null,
            string initialVideoPath = null)
        {
            if (playlist == null) throw new ArgumentNullException("playlist");
            if (config == null) throw new ArgumentNullException("config");

            _playlist = playlist;
            _config = config;
            _pairingService = pairingService;
            _sessionManager = sessionManager;
            _pendingPlayPath = initialVideoPath;

            InitializeKioskWindow();

            _playlist.MediaFileDetected += OnPlaylistMediaDetected;
            _playlist.PlaylistRefreshed += OnPlaylistRefreshed;

            if (_sessionManager != null) {
                _sessionManager.SessionStateChanged += OnKioskSessionStateChanged;
            }

            Loaded += OnKioskWindowLoaded;
        }

        private void OnKioskWindowLoaded(object sender, RoutedEventArgs e) {
            if (_isClosingOrClosed) return;
            _isWindowReady = true;
            if (!string.IsNullOrEmpty(_pendingPlayPath)) {
                string pathToPlay = _pendingPlayPath;
                _pendingPlayPath = null;
                PlayVideo(pathToPlay);
            }
        }

        private void InitializeKioskWindow() {
            Title = AppInfo.PlayerTitle;
            ResizeMode = ResizeMode.NoResize;
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Maximized;
            Topmost = true;
            Background = Brushes.Black;
            Cursor = Cursors.Arrow;
            Icon = UiStyles.GetAppIcon();

            var rootGrid = new Grid { Background = Brushes.Black };

            _mediaViewbox = new Viewbox {
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.Both,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            RenderOptions.SetBitmapScalingMode(_mediaViewbox, BitmapScalingMode.HighQuality);

            _media = new MediaElement {
                LoadedBehavior = MediaState.Manual,
                UnloadedBehavior = MediaState.Stop,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                ScrubbingEnabled = true,
                IsMuted = _config.Muted
            };
            _media.MediaOpened += OnMediaOpened;
            _media.MediaEnded += OnMediaEnded;
            _media.MediaFailed += OnMediaFailed;
            _mediaViewbox.Child = _media;
            rootGrid.Children.Add(_mediaViewbox);

            _image = new Image {
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
            rootGrid.Children.Add(_image);

            _imageTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(ImageDisplaySeconds) };
            _imageTimer.Tick += (s, e) => OnImageDisplayElapsed();

            _statusCacheTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _statusCacheTimer.Tick += (s, e) => RefreshCachedStatus();
            _statusCacheTimer.Start();

            _mediaSizeRetryTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            _mediaSizeRetryTimer.Tick += OnMediaSizeRetryTick;

            // OSD Bar
            _osdBar = new Border {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 40),
                Padding = new Thickness(20, 10, 20, 10),
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromArgb(210, 25, 25, 25)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(100, 255, 255, 255)),
                BorderThickness = new Thickness(1)
            };

            var osdStack = new StackPanel { Orientation = Orientation.Horizontal };
            _lblTitle = new TextBlock {
                Foreground = Brushes.White,
                FontWeight = FontWeights.SemiBold,
                FontSize = 14,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5, 0, 25, 0),
                Text = "Carregando..."
            };
            osdStack.Children.Add(_lblTitle);

            Button btnPrev = CreateOsdButton("⏮ Anterior", (s, e) => PlayPrevious());
            osdStack.Children.Add(btnPrev);

            _btnPlayPause = CreateOsdButton("⏸ Pausar", (s, e) => TogglePlayPause());
            _btnPlayPause.Width = 110;
            osdStack.Children.Add(_btnPlayPause);

            Button btnStop = CreateOsdButton("⏹ Parar", (s, e) => Stop());
            osdStack.Children.Add(btnStop);

            Button btnNext = CreateOsdButton("⏭ Próximo", (s, e) => PlayNext());
            osdStack.Children.Add(btnNext);

            Button btnPin = CreateOsdButton("🔑 PIN", (s, e) => TogglePinOverlay());
            osdStack.Children.Add(btnPin);

            Button btnRotate = CreateOsdButton("🔄 Girar (R)", (s, e) => RotateMediaClockwise());
            osdStack.Children.Add(btnRotate);

            _btnWindowToggle = CreateOsdButton("🗗 Janela (F11)", (s, e) => ToggleWindowedMode());
            osdStack.Children.Add(_btnWindowToggle);

            Button btnExit = CreateOsdButton("❌ Sair (Esc)", (s, e) => Close(), true);
            osdStack.Children.Add(btnExit);

            _osdBar.Child = osdStack;
            rootGrid.Children.Add(_osdBar);

            // Transição discreta
            _lblTransition = new TextBlock {
                Text = string.Empty,
                FontSize = 18,
                Foreground = Brushes.White,
                Opacity = TransitionLabelOpacity,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(60, 0, 60, 44),
                Visibility = Visibility.Collapsed
            };
            rootGrid.Children.Add(_lblTransition);

            _transitionTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(TransitionLabelSeconds) };
            _transitionTimer.Tick += (s, e) => HideTransitionLabel();

            // Painel de Mídia Não Encontrada
            _missingMediaPanel = new Border {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 780,
                Padding = new Thickness(38, 30, 38, 30),
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.FromArgb(235, 20, 20, 24)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(255, 239, 68, 68)),
                BorderThickness = new Thickness(2),
                Visibility = Visibility.Collapsed
            };

            var missingStack = new StackPanel { Orientation = Orientation.Vertical };
            _missingMediaTitle = new TextBlock {
                Text = "MÍDIA NÃO ENCONTRADA",
                FontSize = 28,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(239, 68, 68)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 14)
            };
            missingStack.Children.Add(_missingMediaTitle);

            _missingMediaDetail = new TextBlock {
                Text = "",
                FontSize = 15,
                Foreground = new SolidColorBrush(Color.FromRgb(220, 220, 230)),
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            missingStack.Children.Add(_missingMediaDetail);
            _missingMediaPanel.Child = missingStack;
            rootGrid.Children.Add(_missingMediaPanel);

            // Overlay do PIN de Pareamento (compacto e translúcido)
            _pinOverlay = new Border {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 20, 20, 0),
                Padding = new Thickness(16, 10, 16, 10),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(185, 15, 23, 42)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(180, 59, 130, 246)),
                BorderThickness = new Thickness(1),
                Opacity = 0.72,
                Visibility = Visibility.Collapsed,
                Cursor = Cursors.Hand
            };
            _pinOverlay.MouseDown += (s, e) => {
                _pinOverlay.Visibility = Visibility.Collapsed;
                if (_pinTimer != null) _pinTimer.Stop();
            };

            var pinStack = new StackPanel();
            var lblPinTitle = new TextBlock {
                Text = "PAREAMENTO VIDEOKIOSK SYNC",
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 2)
            };
            _lblPinCode = new TextBlock {
                Text = "PIN: ------",
                FontSize = 21,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _lblPinSub = new TextBlock {
                Text = "Digite no VideoKiosk Client | Clique para fechar",
                FontSize = 9,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0)
            };
            pinStack.Children.Add(lblPinTitle);
            pinStack.Children.Add(_lblPinCode);
            pinStack.Children.Add(_lblPinSub);
            _pinOverlay.Child = pinStack;
            rootGrid.Children.Add(_pinOverlay);

            _pinTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(PinDisplaySeconds) };
            _pinTimer.Tick += (s, e) => {
                _pinTimer.Stop();
                _pinOverlay.Visibility = Visibility.Collapsed;
            };

            Content = rootGrid;

            // Inatividade do mouse
            _mouseTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            _mouseTimer.Tick += (s, e) => {
                if (_osdBar != null && _osdBar.IsMouseOver) return;
                Cursor = Cursors.None;
                _osdBar.Visibility = Visibility.Collapsed;
            };

            PreviewMouseMove += (s, e) => {
                Cursor = Cursors.Arrow;
                if (!_transitionActive) {
                    _osdBar.Visibility = Visibility.Visible;
                }
                _mouseTimer.Stop();
                _mouseTimer.Start();
            };

            KeyDown += OnWindowKeyDown;

            Closing += (s, e) => {
                _isWindowReady = false;
                _isClosingOrClosed = true;
            };

            Closed += (s, e) => {
                _isWindowReady = false;
                _isClosingOrClosed = true;
                _playlist.MediaFileDetected -= OnPlaylistMediaDetected;
                _playlist.PlaylistRefreshed -= OnPlaylistRefreshed;
                if (_sessionManager != null) {
                    _sessionManager.SessionStateChanged -= OnKioskSessionStateChanged;
                }
                _mouseTimer.Stop();
                if (_transitionTimer != null) _transitionTimer.Stop();
                if (_imageTimer != null) _imageTimer.Stop();
                if (_statusCacheTimer != null) _statusCacheTimer.Stop();
                if (_mediaSizeRetryTimer != null) _mediaSizeRetryTimer.Stop();
                if (_pinTimer != null) _pinTimer.Stop();
                Cursor = Cursors.Arrow;
                StopMediaSafely();
            };
        }

        private Button CreateOsdButton(string text, RoutedEventHandler onClick, bool isDestructive = false) {
            Color normalBg = isDestructive ? Color.FromArgb(190, 70, 30, 30) : Color.FromArgb(190, 45, 45, 52);
            Color hoverBg = isDestructive ? Color.FromArgb(240, 185, 28, 28) : Color.FromArgb(240, 75, 75, 88);
            Color pressedBg = isDestructive ? Color.FromArgb(255, 127, 29, 29) : Color.FromArgb(255, 30, 30, 36);

            var btn = new Button {
                Content = text,
                FontSize = 13,
                Margin = new Thickness(4, 0, 4, 0),
                Style = UiStyles.CreateModernButtonStyle(normalBg, hoverBg, pressedBg, Colors.White, 6, new Thickness(12, 6, 12, 6))
            };
            btn.Click += onClick;
            return btn;
        }

        public void ShowPinOverlay(int seconds = PinDisplaySeconds) {
            if (_pairingService == null) return;
            if (_sessionManager != null && _sessionManager.IsSessionActive) return;
            string pin = _pairingService.CurrentPin;
            _lblPinCode.Text = "PIN: " + (pin.Length == 6 ? pin.Substring(0, 3) + " " + pin.Substring(3) : pin);
            _pinOverlay.Visibility = Visibility.Visible;
            if (_pinTimer != null) {
                _pinTimer.Stop();
                _pinTimer.Interval = TimeSpan.FromSeconds(seconds);
                _pinTimer.Start();
            }
        }

        public void TogglePinOverlay() {
            if (_pinOverlay != null && _pinOverlay.Visibility == Visibility.Visible) {
                _pinOverlay.Visibility = Visibility.Collapsed;
                if (_pinTimer != null) _pinTimer.Stop();
            } else {
                ShowPinOverlay(PinDisplaySeconds);
            }
        }

        private void CheckAndShowInitialPin() {
            if (!_initialPinShown && (_sessionManager == null || !_sessionManager.IsSessionActive)) {
                _initialPinShown = true;
                ShowPinOverlay(PinDisplaySeconds);
            }
        }

        private void OnKioskSessionStateChanged(bool active, string clientName) {
            if (Dispatcher.HasShutdownStarted) return;
            Dispatcher.BeginInvoke(new Action(() => {
                if (Dispatcher.HasShutdownStarted) return;
                if (active) {
                    // Cliente remoto conectado com sucesso: ocultar o PIN imediatamente
                    if (_pinTimer != null) _pinTimer.Stop();
                    if (_pinOverlay != null) _pinOverlay.Visibility = Visibility.Collapsed;
                }
            }));
        }

        public void ToggleWindowedMode() {
            _isWindowed = !_isWindowed;
            if (_isWindowed) {
                Topmost = false;
                WindowStyle = WindowStyle.SingleBorderWindow;
                WindowState = WindowState.Normal;
                Width = 840;
                Height = 520;
                ResizeMode = ResizeMode.CanResize;
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
                if (_btnWindowToggle != null) _btnWindowToggle.Content = "🗖 Tela Cheia (F11)";
            } else {
                ResizeMode = ResizeMode.NoResize;
                WindowStyle = WindowStyle.None;
                WindowState = WindowState.Maximized;
                Topmost = true;
                if (_btnWindowToggle != null) _btnWindowToggle.Content = "🗗 Janela (F11)";
            }
        }

        public void PlayVideo(string filePath) {
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(() => PlayVideo(filePath)));
                return;
            }

            if (_isClosingOrClosed) return;

            if (!IsLoaded) {
                _pendingPlayPath = filePath;
                if (!string.IsNullOrEmpty(filePath)) {
                    _currentVideoPath = filePath;
                }
                return;
            }

            _pendingPlayPath = null;

            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) {
                ShowMissingMediaMessage(filePath, _playlist.FolderPath);
                return;
            }

            // Evita reiniciar o mesmo vídeo imediatamente se o FileSystemWatcher disparar logo após o upload
            if (_isPlaying && string.Equals(_lastPlayRequestPath, filePath, StringComparison.OrdinalIgnoreCase) &&
                (DateTime.UtcNow - _lastPlayRequestUtc).TotalSeconds < 2.0) {
                return;
            }
            _lastPlayRequestPath = filePath;
            _lastPlayRequestUtc = DateTime.UtcNow;

            HideMissingMediaMessage();
            if (PlaylistManager.IsImageFile(filePath)) {
                PlayImage(filePath);
                return;
            }

            try {
                _currentIsImage = false;
                _imageTimer.Stop();
                if (_mediaSizeRetryTimer != null) _mediaSizeRetryTimer.Stop();
                _mediaSizeRetryCount = 0;
                _manualRotationOverride = false;
                _image.Source = null;
                _image.Visibility = Visibility.Collapsed;

                _media.Stop();
                _media.Close();

                int detectedDeg;
                uint tkhdW, tkhdH;
                MediaOrientationHelper.TryGetVideoInfo(filePath, out detectedDeg, out tkhdW, out tkhdH);
                _pendingTkhdWidth = tkhdW;
                _pendingTkhdHeight = tkhdH;

                _media.Width = tkhdW > 0 && tkhdH > 0 ? (double)tkhdW : double.NaN;
                _media.Height = tkhdW > 0 && tkhdH > 0 ? (double)tkhdH : double.NaN;
                if (_mediaViewbox != null) _mediaViewbox.Visibility = Visibility.Visible;
                _media.Visibility = Visibility.Visible;

                _currentVideoPath = filePath;
                _lblTitle.Text = Path.GetFileName(filePath);
                ApplyMediaRotation(detectedDeg);
                _media.Source = new Uri(filePath, UriKind.Absolute);
                _media.Play();
                _isPlaying = true;
                _btnPlayPause.Content = "⏸ Pausar";

                RefreshCachedStatus();
                ShowTransitionLabel(filePath);
                RaisePlaybackState(true);
                CheckAndShowInitialPin();
            } catch {
                _isPlaying = false;
                _btnPlayPause.Content = "▶ Reproduzir";
                RaisePlaybackState(false);
                ShowMissingMediaMessage(filePath, _playlist.FolderPath);
            }
        }

        private void PlayImage(string filePath) {
            try {
                _currentIsImage = true;
                _imageTimer.Stop();
                _media.Stop();
                _media.Close();
                _media.Source = null;
                _media.Width = double.NaN;
                _media.Height = double.NaN;
                _media.Visibility = Visibility.Collapsed;
                if (_mediaViewbox != null) _mediaViewbox.Visibility = Visibility.Collapsed;

                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(filePath, UriKind.Absolute);
                bitmap.EndInit();

                _image.Source = bitmap;
                ApplyMediaRotation(MediaOrientationHelper.GetImageRotationDegrees(filePath));
                _image.Visibility = Visibility.Visible;

                _currentVideoPath = filePath;
                _lblTitle.Text = Path.GetFileName(filePath);
                _isPlaying = true;
                _btnPlayPause.Content = "⏸ Pausar";

                RefreshCachedStatus();
                ShowTransitionLabel(filePath);
                RaisePlaybackState(true);
                CheckAndShowInitialPin();
                _imageTimer.Start();
            } catch {
                _isPlaying = false;
                RaisePlaybackState(false);
            }
        }

        public void LoadCurrentVideo() {
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(LoadCurrentVideo));
                return;
            }
            string current = _playlist.Current;
            if (!string.IsNullOrEmpty(current) && File.Exists(current)) {
                PlayVideo(current);
            } else {
                ShowMissingMediaMessage(current, _playlist.FolderPath);
            }
        }

        public void TogglePlayPause() {
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(TogglePlayPause));
                return;
            }

            if (_currentIsImage) {
                if (_isPlaying) {
                    _imageTimer.Stop();
                    _isPlaying = false;
                    _btnPlayPause.Content = "▶ Reproduzir";
                } else {
                    _imageTimer.Start();
                    _isPlaying = true;
                    _btnPlayPause.Content = "⏸ Pausar";
                }
                RaisePlaybackState(_isPlaying);
                return;
            }

            if (_isPlaying) {
                _media.Pause();
                _isPlaying = false;
                _btnPlayPause.Content = "▶ Reproduzir";
            } else {
                _media.Play();
                _isPlaying = true;
                _btnPlayPause.Content = "⏸ Pausar";
            }
            RefreshCachedStatus();
            RaisePlaybackState(_isPlaying);
        }

        public void PlayNext() {
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(PlayNext));
                return;
            }
            string next = _playlist.Next();
            if (!string.IsNullOrEmpty(next)) PlayVideo(next);
        }

        public void PlayPrevious() {
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(PlayPrevious));
                return;
            }
            string prev = _playlist.Previous();
            if (!string.IsNullOrEmpty(prev)) PlayVideo(prev);
        }

        private void OnMediaEnded(object sender, RoutedEventArgs e) {
            if (_config.PlaylistMode && _playlist.Files.Count > 1) {
                PlayNext();
            } else {
                if (_media.Source == null) return;
                _media.Position = TimeSpan.Zero;
                _media.Play();
            }
        }

        private void OnMediaFailed(object sender, ExceptionRoutedEventArgs e) {
            _isPlaying = false;
            RaisePlaybackState(false);
            if (_config.PlaylistMode && _playlist.Files.Count > 1) {
                PlayNext();
            }
        }

        private void OnImageDisplayElapsed() {
            _imageTimer.Stop();
            if (_config.PlaylistMode && _playlist.Files.Count > 1) {
                PlayNext();
            } else {
                _imageTimer.Start();
            }
        }

        private void ShowTransitionLabel(string filePath) {
            _transitionActive = true;
            if (_osdBar != null) _osdBar.Visibility = Visibility.Collapsed;
            _lblTransition.Text = Path.GetFileName(filePath);
            _lblTransition.Visibility = Visibility.Visible;
            if (_transitionTimer != null) {
                _transitionTimer.Stop();
                _transitionTimer.Start();
            }
        }

        private void HideTransitionLabel() {
            if (_transitionTimer != null) _transitionTimer.Stop();
            if (_lblTransition != null) _lblTransition.Visibility = Visibility.Collapsed;
            _transitionActive = false;
        }

        public void ShowMissingMediaMessage(string missingPath, string folderPath) {
            var sb = new StringBuilder();
            sb.AppendLine("O arquivo de mídia não foi encontrado na pasta do totem.");
            if (!string.IsNullOrEmpty(missingPath)) sb.AppendLine("Arquivo: " + Path.GetFileName(missingPath));
            if (!string.IsNullOrEmpty(folderPath)) sb.AppendLine("Pasta: " + StartupEngine.MaskUserProfile(folderPath));
            sb.AppendLine("Aguardando envio remoto de mídia pelo VideoKioskSync Client.");

            _missingMediaDetail.Text = sb.ToString();
            _missingMediaPanel.Visibility = Visibility.Visible;
            StopMediaSafely();
        }

        public void HideMissingMediaMessage() {
            if (_missingMediaPanel != null) {
                _missingMediaPanel.Visibility = Visibility.Collapsed;
            }
        }

        private void StopMediaSafely() {
            try {
                if (_media != null) {
                    _media.Stop();
                    _media.Close();
                    _media.Source = null;
                    _media.Width = double.NaN;
                    _media.Height = double.NaN;
                    _media.Visibility = Visibility.Collapsed;
                }
                if (_mediaViewbox != null) _mediaViewbox.Visibility = Visibility.Collapsed;
                if (_image != null) {
                    _image.Source = null;
                    _image.Visibility = Visibility.Collapsed;
                }
                if (_imageTimer != null) _imageTimer.Stop();
            } catch { }
            _isPlaying = false;
            RefreshCachedStatus();
            HideTransitionLabel();
        }

        private void OnPlaylistMediaDetected(string newOrChangedFile) {
            if (Dispatcher.HasShutdownStarted) return;
            Dispatcher.BeginInvoke(new Action(() => {
                if (Dispatcher.HasShutdownStarted) return;
                HideMissingMediaMessage();
                PlayVideo(newOrChangedFile);
            }));
        }

        private void OnPlaylistRefreshed() {
            if (Dispatcher.HasShutdownStarted) return;
            Dispatcher.BeginInvoke(new Action(() => {
                if (Dispatcher.HasShutdownStarted) return;
                if (_playlist.Files.Count == 0) {
                    ShowMissingMediaMessage(null, _playlist.FolderPath);
                } else if (!string.IsNullOrEmpty(_currentVideoPath) && !File.Exists(_currentVideoPath)) {
                    string next = _playlist.Current;
                    if (!string.IsNullOrEmpty(next) && File.Exists(next)) PlayVideo(next);
                    else ShowMissingMediaMessage(null, _playlist.FolderPath);
                }
            }));
        }

        private void OnWindowKeyDown(object sender, KeyEventArgs e) {
            if (e.Key == Key.Escape) {
                Close();
            } else if (e.Key == Key.F11 || (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt)) {
                ToggleWindowedMode();
            } else if (e.Key == Key.P && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control) {
                TogglePinOverlay();
            } else if (e.Key == Key.Space) {
                TogglePlayPause();
            } else if (e.Key == Key.N || e.Key == Key.Right) {
                PlayNext();
            } else if (e.Key == Key.P || e.Key == Key.Left) {
                PlayPrevious();
            } else if (e.Key == Key.M) {
                SetMuted(!_config.Muted);
            } else if (e.Key == Key.R) {
                RotateMediaClockwise();
            }
        }

        private void OnMediaOpened(object sender, RoutedEventArgs e) {
            if (_media == null) return;
            _mediaSizeRetryCount = 0;
            if (!ApplyOpenedMediaSize() && _mediaSizeRetryTimer != null) {
                _mediaSizeRetryTimer.Start();
            }
        }

        private void OnMediaSizeRetryTick(object sender, EventArgs e) {
            _mediaSizeRetryCount++;
            if (ApplyOpenedMediaSize() || _mediaSizeRetryCount >= 10) {
                if (_mediaSizeRetryTimer != null) _mediaSizeRetryTimer.Stop();
            }
        }

        private bool ApplyOpenedMediaSize() {
            if (_media == null) return true;
            int nw = _media.NaturalVideoWidth;
            int nh = _media.NaturalVideoHeight;
            if (nw > 0 && nh > 0) {
                if (_mediaSizeRetryTimer != null) _mediaSizeRetryTimer.Stop();

                // Evita dupla rotação caso o decodificador do Windows já tenha rotacionado pelo 'tkhd'
                if (!_manualRotationOverride &&
                    (_currentRotationDegrees == 90 || _currentRotationDegrees == 270) &&
                    _pendingTkhdWidth > 0 && _pendingTkhdHeight > 0)
                {
                    bool tkhdLandscape = _pendingTkhdWidth > _pendingTkhdHeight;
                    bool tkhdPortrait = _pendingTkhdHeight > _pendingTkhdWidth;
                    bool naturalLandscape = nw > nh;
                    bool naturalPortrait = nh > nw;
                    if ((tkhdLandscape && naturalPortrait) || (tkhdPortrait && naturalLandscape)) {
                        ApplyMediaRotation(0);
                    }
                }

                _media.Width = nw;
                _media.Height = nh;
                _media.InvalidateMeasure();
                if (_mediaViewbox != null) _mediaViewbox.InvalidateMeasure();
                RefreshCachedStatus();
                return true;
            }

            // Fallback não-zero para que o Viewbox não colapse o MediaElement para 0x0 antes do decodificador informar dimensões
            if (_pendingTkhdWidth > 0 && _pendingTkhdHeight > 0) {
                _media.Width = _pendingTkhdWidth;
                _media.Height = _pendingTkhdHeight;
            } else {
                double fw = ActualWidth > 0 ? ActualWidth : SystemParameters.PrimaryScreenWidth;
                double fh = ActualHeight > 0 ? ActualHeight : SystemParameters.PrimaryScreenHeight;
                _media.Width = fw > 0 ? fw : 1920;
                _media.Height = fh > 0 ? fh : 1080;
            }
            _media.InvalidateMeasure();
            if (_mediaViewbox != null) _mediaViewbox.InvalidateMeasure();
            RefreshCachedStatus();
            return false;
        }

        private void ApplyMediaRotation(int degrees) {
            _currentRotationDegrees = ((degrees % 360) + 360) % 360;
            Transform t = _currentRotationDegrees == 0
                ? Transform.Identity
                : (Transform)new RotateTransform(_currentRotationDegrees);
            if (_media != null) {
                _media.LayoutTransform = t;
                _media.InvalidateMeasure();
            }
            if (_mediaViewbox != null) _mediaViewbox.InvalidateMeasure();
            if (_image != null) {
                _image.LayoutTransform = t;
                _image.InvalidateMeasure();
            }
        }

        private void RotateMediaClockwise() {
            _manualRotationOverride = true;
            ApplyMediaRotation((_currentRotationDegrees + 90) % 360);
        }

        private void RaisePlaybackState(bool isPlaying) {
            Action<string, bool> handler = PlaybackStateChanged;
            if (handler != null) handler(_currentVideoPath, isPlaying);
        }

        // ==========================================
        // IMPLEMENTAÇÃO DE IPlayerController
        // ==========================================

        private void RefreshCachedStatus() {
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) return;

            double posSec = 0;
            double durSec = 0;
            string posText = "00:00";
            string durText = "00:00";

            try {
                if (!_currentIsImage && _media != null && _media.NaturalDuration.HasTimeSpan) {
                    posSec = _media.Position.TotalSeconds;
                    durSec = _media.NaturalDuration.TimeSpan.TotalSeconds;
                    posText = string.Format("{0:D2}:{1:D2}", (int)_media.Position.TotalMinutes, _media.Position.Seconds);
                    var dur = _media.NaturalDuration.TimeSpan;
                    durText = string.Format("{0:D2}:{1:D2}", (int)dur.TotalMinutes, dur.Seconds);
                }
            } catch { }

            var snapshot = new StatusResponse {
                IsPlaying = _isPlaying,
                CurrentFile = _currentVideoPath,
                CurrentFileName = string.IsNullOrEmpty(_currentVideoPath) ? string.Empty : Path.GetFileName(_currentVideoPath),
                PositionSeconds = posSec,
                DurationSeconds = durSec,
                PositionText = posText,
                DurationText = durText,
                IsMuted = _config.Muted,
                MediaCount = _playlist.Files.Count,
                LoopMode = _config.PlaylistMode ? "Playlist" : "Single",
                FolderPath = _playlist.FolderPath
            };

            lock (_statusCacheLock) {
                _cachedStatus = snapshot;
            }
        }

        public StatusResponse GetStatus() {
            if (Dispatcher.Thread == System.Threading.Thread.CurrentThread) {
                RefreshCachedStatus();
            }

            // Retorna o snapshot em memória sem bloquear o thread HTTP caso o player esteja decodificando mídia
            lock (_statusCacheLock) {
                return new StatusResponse {
                    IsPlaying = _cachedStatus.IsPlaying,
                    CurrentFile = _cachedStatus.CurrentFile,
                    CurrentFileName = _cachedStatus.CurrentFileName,
                    PositionSeconds = _cachedStatus.PositionSeconds,
                    DurationSeconds = _cachedStatus.DurationSeconds,
                    PositionText = _cachedStatus.PositionText,
                    DurationText = _cachedStatus.DurationText,
                    IsMuted = _cachedStatus.IsMuted,
                    MediaCount = _cachedStatus.MediaCount,
                    LoopMode = _cachedStatus.LoopMode,
                    FolderPath = _cachedStatus.FolderPath
                };
            }
        }

        public void Play() {
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(Play));
                return;
            }
            if (!_isPlaying) TogglePlayPause();
        }

        public void Pause() {
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(Pause));
                return;
            }
            if (_isPlaying) TogglePlayPause();
        }

        public void Stop() {
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(Stop));
                return;
            }
            try {
                if (_imageTimer != null) _imageTimer.Stop();
                if (_media != null) {
                    _media.Stop();
                    _media.Position = TimeSpan.Zero;
                }
            } catch { }
            _isPlaying = false;
            if (_btnPlayPause != null) _btnPlayPause.Content = "▶ Reproduzir";
            RefreshCachedStatus();
            RaisePlaybackState(false);
        }

        public void PlayFile(string filePath) {
            PlayVideo(filePath);
        }

        public void SetMuted(bool muted) {
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(() => SetMuted(muted)));
                return;
            }
            _config.Muted = muted;
            if (_media != null) _media.IsMuted = muted;
            _config.Save();

            Action<bool> handler = MuteStateChanged;
            if (handler != null) handler(muted);
        }

        public bool ChangeFolder(string folderPath) {
            if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath)) return false;
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                return (bool)Dispatcher.Invoke(new Func<bool>(() => ChangeFolder(folderPath)));
            }

            _playlist.LoadFolder(folderPath);
            _config.FolderPath = folderPath;
            _config.Save();
            LoadCurrentVideo();
            return true;
        }

        public string GetCurrentFolder() {
            return _playlist.FolderPath;
        }

        public List<string> GetPlaylistFiles() {
            return _playlist.Files;
        }
    }
}
