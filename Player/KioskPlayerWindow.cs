using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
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
        private Image _imageOutgoing;
        private Image _image;
        private long _cachedDiskFreeBytes;
        private long _cachedDiskTotalBytes;
        private DateTime _lastDiskCheckUtc = DateTime.MinValue;
        private int _cachedDisplayCount;
        private string _cachedDisplayResolution = string.Empty;
        private int _activeDisplayIndex = -1;
        private bool _displayFallbackActive;
        private readonly object _alertLock = new object();
        private EmergencyAlertRequest _activeAlert;
        private readonly List<EmergencyAlertRequest> _alertQueue = new List<EmergencyAlertRequest>();
        private DateTime _alertExpiresUtc = DateTime.MinValue;
        private bool _mutedBeforeAlert;
        private bool _hasAlertMuteOverride;
        private Grid _fullscreenAlertOverlay;
        private Border _alertSeverityPill;
        private TextBlock _lblAlertSeverity;
        private TextBlock _lblAlertTitle;
        private TextBlock _lblAlertMessage;
        private Border _fullscreenQrCard;
        private Image _imgFullscreenQr;
        private TextBlock _lblAlertCountdown;
        private Border _tickerAlertOverlay;
        private Canvas _tickerCanvas;
        private TextBlock _lblTickerText;
        private Border _tickerQrCard;
        private Image _imgTickerQr;
        private TranslateTransform _tickerTransform;
        private DispatcherTimer _alertExpiryTimer;
        private DispatcherTimer _scheduledAlertPollTimer;
        private DispatcherTimer _imageTimer;
        private System.Diagnostics.Stopwatch _imageStopwatch = new System.Diagnostics.Stopwatch();
        private int _imageDurationSeconds = ImageDisplaySeconds;
        private DispatcherTimer _statusCacheTimer;
        private bool _currentIsImage;
        private Border _osdBar;
        private TextBlock _lblTitle;
        private TextBlock _lblTransition;
        private DispatcherTimer _transitionTimer;
        private bool _transitionActive;
        private Button _btnPrev;
        private Button _btnPlayPause;
        private Button _btnStop;
        private Button _btnNext;
        private Button _btnMute;
        private Button _btnPin;
        private Button _btnRotate;
        private Button _btnExit;
        private int _osdCompactTier = -1;
        private DispatcherTimer _mouseTimer;
        private bool _isPlaying = false;
        private string _currentVideoPath = string.Empty;
        private string _lastPlayRequestPath = string.Empty;
        private DateTime _lastPlayRequestUtc = DateTime.MinValue;
        private DateTime _lastPlayFileWriteUtc = DateTime.MinValue;
        private int _consecutiveFailures = 0;
        private bool _currentImageFlipHorizontal = false;
        private readonly object _statusCacheLock = new object();
        private StatusResponse _cachedStatus = new StatusResponse { PositionText = "00:00", DurationText = "00:00" };

        private Border _missingMediaPanel;
        private TextBlock _missingMediaTitle;
        private TextBlock _missingMediaDetail;

        private Border _pinOverlay;
        private TextBlock _lblPinCode;
        private TextBlock _lblPinSub;
        private DispatcherTimer _pinTimer;
        private DateTime _lastPinEnterUtc = DateTime.MinValue;
        private const int PinDoubleEnterWindowMs = 450;
        private const int PinDownSeconds = 10;
        private const int PinEnterOnceSeconds = 15;
        private const int PinEnterTwiceSeconds = 30;
        private Grid _standbyOverlay;
        private TextBlock _lblStandbyName;
        private TextBlock _lblStandbyStatus;
        private TextBlock _lblStandbySubHint;
        private TextBlock _lblStandbyDots;
        private RotateTransform _standbySpinnerRotate;
        private DispatcherTimer _standbyAnimTimer;
        private int _standbyDotStep = 1;
        private TextBlock _lblStandbyPin;
        private TextBlock _lblStandbyHostInfo;
        private TextBlock _lblStandbyMachineName;
        private bool _pendingStandbyMode = false;
        private bool _isUpdatingOverlay = false;
        private double _pendingResumePositionSeconds = 0;
        private bool _pendingResumePaused = false;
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
        private Border _tickerTopAccentBar;
        private System.Windows.Shapes.Polygon _tickerBadgePoly;
        private System.Windows.Shapes.Ellipse _tickerLiveDot;
        private TextBlock _lblTickerBadgeText;
        private TextBlock _lblTickerClock;
        private TextBlock _lblTickerDate;
        private StackPanel _weatherChipPanel;
        private Grid _weatherIconHost;
        private WeatherIconKind? _lastRenderedWeatherKind;
        private TextBlock _lblWeatherTemp;
        private TextBlock _lblWeatherCity;
        private Border _weatherDivider;
        private WeatherData _cachedWeather;
        private DateTime _lastWeatherFetchUtc = DateTime.MinValue;
        private int _weatherFetchInFlight;
        private List<RssHeadline> _rssHeadlines = new List<RssHeadline>();
        private int _rssHeadlineIndex = 0;
        private int _rssInterleaveCount = 0;
        private int _alertPassCount = 0;
        private bool _tickerShowingRss = false;
        private DateTime _lastRssFetchUtc = DateTime.MinValue;
        private int _rssFetchInFlight;

        // Multi-layout panels (zero sobreposição ao vídeo)
        private Border _topInfoBar;
        private Border _topExtraPill;
        private TextBlock _lblTopExtraText;
        private StackPanel _topWeatherNowPanel;
        private Grid _topWeatherIconHost;
        private TextBlock _lblTopWeatherTemp;
        private TextBlock _lblTopWeatherCity;
        private StackPanel _topForecastPanel;
        private TextBlock _lblTopClock;
        private TextBlock _lblTopDate;

        private Border _sideInfoBar;
        private TextBlock _lblSideClock;
        private TextBlock _lblSideDate;
        private Border _sideWeatherCard;
        private TextBlock _lblSideCity;
        private Grid _sideWeatherIconHost;
        private TextBlock _lblSideWeatherTemp;
        private TextBlock _lblSideWeatherCond;
        private Grid _sideForecastGrid;
        private Border _sideQrCard;
        private TextBlock _lblSideQrTitle;
        private Image _imgSideQr;
        private TextBlock _lblSideQrCaption;
        private Border _sideExtraCard;
        private TextBlock _lblSideExtraText;

        private Border _expandedBottomBar;
        private Border _expandedTopAccentBar;
        private Border _expandedBadgeBox;
        private TextBlock _lblExpandedBadgeText;
        private TextBlock _lblExpandedMeta;
        private TextBlock _lblExpandedTitle;
        private TextBlock _lblExpandedDesc;
        private StackPanel _expandedWeatherPanel;
        private Grid _expandedWeatherIconHost;
        private TextBlock _lblExpandedWeatherTemp;
        private TextBlock _lblExpandedWeatherCity;
        private StackPanel _expandedForecastPanel;
        private Border _expandedQrPanel;
        private Image _imgExpandedQr;
        private TextBlock _lblExpandedQrCaption;

        private Grid _tickerClockHost;
        private StackPanel _tickerQrInlineWrap;
        private TextBlock _lblTickerQrCaption;
        private Grid _tickerBarGrid;
        private DispatcherTimer _expandedCycleTimer;
        private DispatcherTimer _layoutClockTimer;
        private Color _lastLayoutAccent = Color.FromRgb(15, 118, 110);
        private Color _lastLayoutClockColor = Color.FromRgb(153, 246, 228);

        public event Action<string, bool> PlaybackStateChanged;
        public event Action<bool> MuteStateChanged;
        public event Action FirstFrameReady;
        private int _firstFrameSignaled;

        private void RaiseFirstFrameReadyOnce() {
            if (System.Threading.Interlocked.Exchange(ref _firstFrameSignaled, 1) != 0) return;
            var handler = FirstFrameReady;
            if (handler != null) {
                try { handler(); } catch { }
            }
        }

        public string CurrentVideoPath {
            get { return _currentVideoPath; }
        }

        public bool IsPlaying {
            get { return _isPlaying; }
        }

        public bool IsReadyForRemote {
            get { return _isWindowReady && !_isClosingOrClosed; }
        }

        public bool IsClosingOrClosed {
            get { return _isClosingOrClosed; }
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
            if (_pairingService != null) {
                _pairingService.PinChanged += OnKioskPinChanged;
            }

            Loaded += OnKioskWindowLoaded;
        }

        private void OnKioskWindowLoaded(object sender, RoutedEventArgs e) {
            if (_isClosingOrClosed) return;
            _isWindowReady = true;
            if (_pendingStandbyMode) {
                _pendingStandbyMode = false;
                ShowStandbyScreen();
            } else if (!string.IsNullOrEmpty(_pendingPlayPath)) {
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

            _imageOutgoing = new Image {
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            RenderOptions.SetBitmapScalingMode(_imageOutgoing, BitmapScalingMode.HighQuality);
            rootGrid.Children.Add(_imageOutgoing);

            _image = new Image {
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
            rootGrid.Children.Add(_image);

            _imageTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(GetConfiguredImageDisplaySeconds()) };
            _imageTimer.Tick += (s, e) => OnImageDisplayElapsed();

            _statusCacheTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000) };
            _statusCacheTimer.Tick += (s, e) => OnStatusCacheTimerTick();
            _statusCacheTimer.Start();

            _mediaSizeRetryTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            _mediaSizeRetryTimer.Tick += OnMediaSizeRetryTick;

            // OSD Bar (oculto por padrão e ao mover o mouse; exibido apenas ao clicar ou atalho)
            _osdBar = new Border {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(16, 0, 16, 36),
                Padding = new Thickness(14, 10, 14, 10),
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.FromArgb(216, 18, 22, 30)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Visibility = Visibility.Collapsed
            };

            var osdContainer = new StackPanel {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            _lblTitle = new TextBlock {
                Foreground = Brushes.White,
                FontWeight = FontWeights.SemiBold,
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(4, 0, 4, 8),
                Text = "Carregando..."
            };
            osdContainer.Children.Add(_lblTitle);

            var osdButtonsWrap = new WrapPanel {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            _btnPrev = CreateOsdIconButton(UiStyles.IconPrev, "Anterior (←)", 36, 20, false, (s, e) => { PlayPrevious(); ShowOsdTemporarily(3); });
            osdButtonsWrap.Children.Add(_btnPrev);

            _btnPlayPause = CreateOsdIconButton(UiStyles.IconPause, "Pausar (Espaço)", 46, 26, true, (s, e) => { TogglePlayPause(); ShowOsdTemporarily(3); });
            osdButtonsWrap.Children.Add(_btnPlayPause);

            _btnNext = CreateOsdIconButton(UiStyles.IconNext, "Próximo (→)", 36, 20, false, (s, e) => { PlayNext(); ShowOsdTemporarily(3); });
            osdButtonsWrap.Children.Add(_btnNext);

            _btnMute = CreateOsdIconButton(_config.Muted ? UiStyles.IconVolumeOff : UiStyles.IconVolumeOn, _config.Muted ? "Ativar Som (M)" : "Mudo (M)", 36, 20, false, (s, e) => { SetMuted(!_config.Muted); ShowOsdTemporarily(3); });
            osdButtonsWrap.Children.Add(_btnMute);

            _btnStop = CreateOsdButton("⏹ Parar", (s, e) => { Stop(); ShowOsdTemporarily(3); });
            osdButtonsWrap.Children.Add(_btnStop);

            _btnPin = CreateOsdButton("🔑 PIN (↓ / Enter)", (s, e) => { TogglePinOverlay(); ShowOsdTemporarily(3); });
            osdButtonsWrap.Children.Add(_btnPin);

            _btnRotate = CreateOsdButton("🔄 Girar (R)", (s, e) => { RotateMediaClockwise(); ShowOsdTemporarily(3); });
            osdButtonsWrap.Children.Add(_btnRotate);

            _btnWindowToggle = CreateOsdButton("🗗 Janela (F11)", (s, e) => { ToggleWindowedMode(); ShowOsdTemporarily(3); });
            osdButtonsWrap.Children.Add(_btnWindowToggle);

            _btnExit = CreateOsdButton("❌ Sair (Esc)", (s, e) => Close(), true);
            osdButtonsWrap.Children.Add(_btnExit);

            osdContainer.Children.Add(osdButtonsWrap);
            _osdBar.Child = osdContainer;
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
                Text = "PIN: ----",
                FontSize = 21,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _lblPinSub = new TextBlock {
                Text = "Digite no VKS Remote | Clique para fechar",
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

            // Tela Cheia de Espera (Standby) — fundo preto, nome em azul moderno e PIN/IP/Hostname no canto superior direito
            _standbyOverlay = new Grid {
                Background = Brushes.Black,
                Visibility = Visibility.Collapsed
            };

            var standbyCenter = new StackPanel {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 820,
                Margin = new Thickness(32)
            };

            _lblStandbyName = new TextBlock {
                Text = !string.IsNullOrEmpty(_config.TotemName) ? _config.TotemName : AppInfo.PlayerTitle,
                FontSize = 42,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new FontFamily("Segoe UI, Inter, sans-serif"),
                Foreground = new SolidColorBrush(Color.FromRgb(56, 189, 248)),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            standbyCenter.Children.Add(_lblStandbyName);

            var standbyWaitingRow = new StackPanel {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 14, 0, 8)
            };

            var spinnerHost = new Grid {
                Width = 16,
                Height = 16,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 1, 10, 0)
            };
            spinnerHost.Children.Add(new System.Windows.Shapes.Ellipse {
                Width = 16,
                Height = 16,
                Stroke = new SolidColorBrush(Color.FromArgb(64, 56, 189, 248)),
                StrokeThickness = 2
            });
            _standbySpinnerRotate = new RotateTransform(0);
            var spinnerArc = new System.Windows.Shapes.Path {
                Width = 16,
                Height = 16,
                Data = Geometry.Parse("M 8,1 A 7,7 0 0 1 15,8"),
                Stroke = new SolidColorBrush(Color.FromRgb(56, 189, 248)),
                StrokeThickness = 2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _standbySpinnerRotate
            };
            spinnerHost.Children.Add(spinnerArc);
            standbyWaitingRow.Children.Add(spinnerHost);

            _lblStandbyStatus = new TextBlock {
                Text = "Aguardando Conexão",
                FontSize = 18,
                FontWeight = FontWeights.Medium,
                Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                VerticalAlignment = VerticalAlignment.Center
            };
            standbyWaitingRow.Children.Add(_lblStandbyStatus);

            _lblStandbyDots = new TextBlock {
                Text = "...",
                Width = 22,
                TextAlignment = TextAlignment.Left,
                FontSize = 18,
                FontWeight = FontWeights.Medium,
                Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                VerticalAlignment = VerticalAlignment.Center
            };
            standbyWaitingRow.Children.Add(_lblStandbyDots);

            standbyCenter.Children.Add(standbyWaitingRow);

            _standbyAnimTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(750) };
            _standbyAnimTimer.Tick += (s, e) => {
                _standbyDotStep = (_standbyDotStep % 3) + 1;
                if (_lblStandbyDots != null) {
                    _lblStandbyDots.Text = new string('.', _standbyDotStep);
                }
            };

            _lblStandbySubHint = new TextBlock {
                Text = "Envie uma mídia pelo VKS Remote para iniciar a exibição ou pressione Esc para voltar ao Player.",
                FontSize = 13.5,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            standbyCenter.Children.Add(_lblStandbySubHint);

            _standbyOverlay.Children.Add(standbyCenter);

            var standbyTopRight = new Border {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 26, 30, 0),
                Padding = new Thickness(18, 12, 18, 12),
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(204, 15, 23, 42)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                BorderThickness = new Thickness(1)
            };
            var standbyPinStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
            standbyPinStack.Children.Add(new TextBlock {
                Text = "PIN DE PAREAMENTO",
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 0, 0, 2)
            });
            _lblStandbyPin = new TextBlock {
                Text = "----",
                FontSize = 36,
                FontWeight = FontWeights.Bold,
                FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
                Foreground = new SolidColorBrush(Color.FromRgb(56, 189, 248)),
                HorizontalAlignment = HorizontalAlignment.Right
            };
            standbyPinStack.Children.Add(_lblStandbyPin);

            _lblStandbyHostInfo = new TextBlock {
                Text = string.Format("{0}:{1}", AppInfo.GetLocalLanIpAddress(), _config.EffectiveHttpPort),
                FontSize = 12,
                FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
                Foreground = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 4, 0, 0)
            };
            standbyPinStack.Children.Add(_lblStandbyHostInfo);

            _lblStandbyMachineName = new TextBlock {
                Text = Environment.MachineName,
                FontSize = 10,
                FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
                Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 2, 0, 0)
            };
            standbyPinStack.Children.Add(_lblStandbyMachineName);

            standbyTopRight.Child = standbyPinStack;
            _standbyOverlay.Children.Add(standbyTopRight);
            rootGrid.Children.Add(_standbyOverlay);

            // Overlay de Aviso em Tela Cheia (Fullscreen Alert)
            _fullscreenAlertOverlay = new Grid {
                Background = new SolidColorBrush(Color.FromRgb(11, 59, 102)),
                Visibility = Visibility.Collapsed
            };
            var alertCenter = new StackPanel {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 1040,
                Margin = new Thickness(48)
            };
            _alertSeverityPill = new Border {
                HorizontalAlignment = HorizontalAlignment.Center,
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(16, 5, 16, 5),
                Margin = new Thickness(0, 0, 0, 18),
                Background = new SolidColorBrush(Color.FromArgb(64, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(140, 255, 255, 255)),
                BorderThickness = new Thickness(1)
            };
            _lblAlertSeverity = new TextBlock {
                Text = "AVISO",
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White
            };
            _alertSeverityPill.Child = _lblAlertSeverity;
            alertCenter.Children.Add(_alertSeverityPill);

            _lblAlertTitle = new TextBlock {
                Text = string.Empty,
                FontSize = 48,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            alertCenter.Children.Add(_lblAlertTitle);

            _lblAlertMessage = new TextBlock {
                Text = string.Empty,
                FontSize = 28,
                Foreground = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 18, 0, 0)
            };
            alertCenter.Children.Add(_lblAlertMessage);

            _fullscreenQrCard = new Border {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 22, 0, 0),
                Visibility = Visibility.Collapsed
            };
            _imgFullscreenQr = new Image {
                Width = 168,
                Height = 168,
                Stretch = Stretch.Uniform
            };
            RenderOptions.SetBitmapScalingMode(_imgFullscreenQr, BitmapScalingMode.NearestNeighbor);
            _fullscreenQrCard.Child = _imgFullscreenQr;
            alertCenter.Children.Add(_fullscreenQrCard);

            _lblAlertCountdown = new TextBlock {
                Text = string.Empty,
                FontSize = 18,
                FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
                Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 26, 0, 0),
                Visibility = Visibility.Collapsed
            };
            alertCenter.Children.Add(_lblAlertCountdown);

            var alertScroll = new ScrollViewer {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            alertScroll.Content = alertCenter;
            _fullscreenAlertOverlay.Children.Add(alertScroll);
            rootGrid.Children.Add(_fullscreenAlertOverlay);

            // Layout principal 3x3 sem sobreposição ao palco da mídia/OSD/overlays (Row 1, Col 1)
            var outerLayout = new Grid { Background = Brushes.Black };
            outerLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Row 0: Topo
            outerLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Row 1: Lateral + Vídeo + Lateral
            outerLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Row 2: Faixa / Rodapé Expandido

            var middleGrid = new Grid { Background = Brushes.Black };
            middleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Col 0: L-Bar Esquerda
            middleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Col 1: Vídeo
            middleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Col 2: L-Bar Direita
            Grid.SetColumn(rootGrid, 1);
            middleGrid.Children.Add(rootGrid);
            Grid.SetRow(middleGrid, 1);
            outerLayout.Children.Add(middleGrid);

            BuildTopInfoBar();
            Grid.SetRow(_topInfoBar, 0);
            outerLayout.Children.Add(_topInfoBar);

            BuildSideInfoBar();
            Grid.SetColumn(_sideInfoBar, 2);
            middleGrid.Children.Add(_sideInfoBar);

            var bottomHost = new StackPanel { Orientation = Orientation.Vertical };
            Grid.SetRow(bottomHost, 2);
            outerLayout.Children.Add(bottomHost);

            // Overlay de Aviso em Faixa Inferior — Estilo Broadcast Slim (linha 36px + selo elevado 44px)
            _tickerAlertOverlay = new Border {
                Background = Brushes.Transparent,
                ClipToBounds = false,
                Margin = new Thickness(0, -8, 0, 0),
                Visibility = Visibility.Collapsed
            };
            Panel.SetZIndex(_tickerAlertOverlay, 10);
            var tickerRoot = new Grid { VerticalAlignment = VerticalAlignment.Bottom };

            var slimBarBorder = new Border {
                Background = new SolidColorBrush(Color.FromRgb(11, 17, 30)), // #0B111E
                VerticalAlignment = VerticalAlignment.Bottom,
                ClipToBounds = true
            };
            var slimBarStack = new StackPanel { Orientation = Orientation.Vertical };

            _tickerTopAccentBar = new Border {
                Height = 2,
                Background = new SolidColorBrush(Color.FromRgb(2, 132, 199))
            };
            slimBarStack.Children.Add(_tickerTopAccentBar);

            _tickerBarGrid = new Grid { Height = 36 };
            var tickerBarGrid = _tickerBarGrid;
            tickerBarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            tickerBarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tickerBarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            tickerBarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Espaçador esquerdo reservado para o selo elevado (evita texto passar atrás do badge)
            var badgeSpacer = new Border { Width = 148 };
            Grid.SetColumn(badgeSpacer, 0);
            tickerBarGrid.Children.Add(badgeSpacer);

            // Coluna 1: Trilha central de texto rolante
            _tickerCanvas = new Canvas {
                Height = 36,
                ClipToBounds = true,
                VerticalAlignment = VerticalAlignment.Center
            };
            _tickerTransform = new TranslateTransform(0, 0);
            _lblTickerText = new TextBlock {
                Text = string.Empty,
                FontSize = 15.5,
                FontWeight = FontWeights.Medium,
                Foreground = Brushes.White,
                RenderTransform = _tickerTransform
            };
            Canvas.SetTop(_lblTickerText, 7);
            _tickerCanvas.Children.Add(_lblTickerText);
            Grid.SetColumn(_tickerCanvas, 1);
            tickerBarGrid.Children.Add(_tickerCanvas);

            // Selo elevado esquerdo (44px, 8px acima da linha de 36px)
            var badgeHost = new Grid {
                Height = 44,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom
            };
            Panel.SetZIndex(badgeHost, 5);
            _tickerBadgePoly = new System.Windows.Shapes.Polygon {
                Points = new PointCollection { new Point(0, 0), new Point(1, 0), new Point(0.89, 1), new Point(0, 1) },
                Stretch = Stretch.Fill,
                Fill = new SolidColorBrush(Color.FromRgb(2, 132, 199))
            };
            badgeHost.Children.Add(_tickerBadgePoly);

            var badgeContent = new StackPanel {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(14, 0, 24, 0)
            };
            _tickerLiveDot = new System.Windows.Shapes.Ellipse {
                Width = 7.5,
                Height = 7.5,
                Fill = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 0)
            };
            badgeContent.Children.Add(_tickerLiveDot);

            _lblTickerBadgeText = new TextBlock {
                Text = "INFORMATIVO",
                FontSize = 12,
                FontWeight = FontWeights.ExtraBold,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            };
            badgeContent.Children.Add(_lblTickerBadgeText);
            badgeHost.Children.Add(badgeContent);

            _tickerQrInlineWrap = new StackPanel {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 10, 0),
                Visibility = Visibility.Collapsed
            };
            _tickerQrCard = new Border {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(2.5),
                VerticalAlignment = VerticalAlignment.Center
            };
            _imgTickerQr = new Image {
                Width = 38,
                Height = 38,
                Stretch = Stretch.Uniform
            };
            RenderOptions.SetBitmapScalingMode(_imgTickerQr, BitmapScalingMode.NearestNeighbor);
            _tickerQrCard.Child = _imgTickerQr;
            _tickerQrInlineWrap.Children.Add(_tickerQrCard);

            _lblTickerQrCaption = new TextBlock {
                Text = "LEIA A\nMATÉRIA",
                FontSize = 8.5,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(153, 246, 228)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0),
                LineHeight = 10,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                Visibility = Visibility.Collapsed
            };
            _tickerQrInlineWrap.Children.Add(_lblTickerQrCaption);
            Grid.SetColumn(_tickerQrInlineWrap, 2);
            tickerBarGrid.Children.Add(_tickerQrInlineWrap);

            // Coluna 3: Bloco diagonal direito com Hora | Data
            _tickerClockHost = new Grid { VerticalAlignment = VerticalAlignment.Stretch };
            var clockHost = _tickerClockHost;
            var clockPoly = new System.Windows.Shapes.Polygon {
                Points = new PointCollection { new Point(0.10, 0), new Point(1, 0), new Point(1, 1), new Point(0, 1) },
                Stretch = Stretch.Fill,
                Fill = new SolidColorBrush(Color.FromRgb(17, 26, 46)) // #111A2E
            };
            clockHost.Children.Add(clockPoly);

            var clockStack = new StackPanel {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(22, 0, 14, 0)
            };

            _weatherChipPanel = new StackPanel {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            _weatherIconHost = new Grid {
                Width = 26,
                Height = 26,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 0)
            };
            _weatherChipPanel.Children.Add(_weatherIconHost);
            var weatherTextStack = new StackPanel {
                VerticalAlignment = VerticalAlignment.Center
            };
            _lblWeatherTemp = new TextBlock {
                Text = "",
                FontSize = 14.5,
                FontWeight = FontWeights.ExtraBold,
                FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
                Foreground = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                LineHeight = 15,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight
            };
            weatherTextStack.Children.Add(_lblWeatherTemp);
            _lblWeatherCity = new TextBlock {
                Text = "",
                FontSize = 9.5,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                MaxWidth = 86,
                TextTrimming = TextTrimming.CharacterEllipsis,
                LineHeight = 11,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                Margin = new Thickness(0, 1, 0, 0),
                Visibility = Visibility.Collapsed
            };
            weatherTextStack.Children.Add(_lblWeatherCity);
            _weatherChipPanel.Children.Add(weatherTextStack);
            clockStack.Children.Add(_weatherChipPanel);

            _weatherDivider = new Border {
                Width = 1,
                Height = 24,
                Background = new SolidColorBrush(Color.FromArgb(44, 255, 255, 255)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(9, 0, 9, 0),
                Visibility = Visibility.Collapsed
            };
            clockStack.Children.Add(_weatherDivider);

            var timeDateStack = new StackPanel {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            _lblTickerClock = new TextBlock {
                Text = DateTime.Now.ToString("HH:mm"),
                FontSize = 15.5,
                FontWeight = FontWeights.ExtraBold,
                FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
                Foreground = new SolidColorBrush(Color.FromRgb(125, 211, 252)),
                HorizontalAlignment = HorizontalAlignment.Right,
                LineHeight = 16,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight
            };
            timeDateStack.Children.Add(_lblTickerClock);

            _lblTickerDate = new TextBlock {
                Text = DateTime.Now.ToString("dd/MM"),
                FontSize = 9.5,
                FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                HorizontalAlignment = HorizontalAlignment.Right,
                LineHeight = 11,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                Margin = new Thickness(0, 1, 0, 0)
            };
            timeDateStack.Children.Add(_lblTickerDate);
            clockStack.Children.Add(timeDateStack);
            clockHost.Children.Add(clockStack);
            Grid.SetColumn(clockHost, 3);
            tickerBarGrid.Children.Add(clockHost);

            slimBarStack.Children.Add(tickerBarGrid);
            slimBarBorder.Child = slimBarStack;
            tickerRoot.Children.Add(slimBarBorder);
            tickerRoot.Children.Add(badgeHost);
            _tickerAlertOverlay.Child = tickerRoot;
            bottomHost.Children.Add(_tickerAlertOverlay);

            BuildExpandedBottomBar();
            bottomHost.Children.Add(_expandedBottomBar);

            _expandedCycleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            _expandedCycleTimer.Tick += (s, e) => OnTickerCycleCompleted();

            _layoutClockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            _layoutClockTimer.Tick += (s, e) => UpdateAllLayoutClocks();
            _layoutClockTimer.Start();

            _alertExpiryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _alertExpiryTimer.Tick += (s, e) => OnAlertExpiryTick();

            _scheduledAlertPollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _scheduledAlertPollTimer.Tick += (s, e) => PollScheduledAlerts();
            _scheduledAlertPollTimer.Start();

            _pinTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(PinDisplaySeconds) };
            _pinTimer.Tick += (s, e) => {
                _pinTimer.Stop();
                _pinOverlay.Visibility = Visibility.Collapsed;
            };

            Content = outerLayout;

            // Inatividade do mouse
            _mouseTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            _mouseTimer.Tick += (s, e) => {
                if (_osdBar != null && _osdBar.IsMouseOver) return;
                _mouseTimer.Stop();
                _mouseTimer.Interval = TimeSpan.FromSeconds(2.5);
                Cursor = Cursors.None;
                _osdBar.Visibility = Visibility.Collapsed;
            };

            PreviewMouseMove += (s, e) => {
                Cursor = Cursors.Arrow;
                _mouseTimer.Stop();
                _mouseTimer.Interval = TimeSpan.FromSeconds(2.5);
                _mouseTimer.Start();
            };

            PreviewMouseLeftButtonDown += (s, e) => {
                Cursor = Cursors.Arrow;
                if (_osdBar != null && _osdBar.Visibility == Visibility.Visible && _osdBar.IsMouseOver) {
                    _mouseTimer.Stop();
                    _mouseTimer.Interval = TimeSpan.FromSeconds(3);
                    _mouseTimer.Start();
                    return;
                }
                if (_pinOverlay != null && _pinOverlay.Visibility == Visibility.Visible && _pinOverlay.IsMouseOver) {
                    return;
                }
                if (_standbyOverlay != null && _standbyOverlay.Visibility == Visibility.Visible) {
                    return;
                }
                if (_transitionActive || _osdBar == null) return;
                if (_osdBar.Visibility == Visibility.Visible) {
                    _osdBar.Visibility = Visibility.Collapsed;
                } else {
                    ShowOsdTemporarily(3);
                }
            };

            Focusable = true;
            Loaded += (s, e) => {
                ApplyTargetDisplay(_config != null ? _config.TargetDisplayIndex : -1);
                UpdateOsdResponsiveLayout();
                if (_mouseTimer != null) {
                    _mouseTimer.Stop();
                    _mouseTimer.Start();
                }
                Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => {
                    if (_isClosingOrClosed) return;
                    Activate();
                    Focus();
                    Keyboard.Focus(this);
                }));
            };
            SizeChanged += (s, e) => {
                UpdateOsdResponsiveLayout();
                if (_osdBar != null && _osdBar.Visibility == Visibility.Visible) {
                    _osdBar.InvalidateMeasure();
                    ShowOsdTemporarily(3);
                }
                if (_tickerAlertOverlay != null && _tickerAlertOverlay.Visibility == Visibility.Visible) {
                    StartTickerMarqueeAnimation();
                }
            };
            PreviewKeyDown += OnWindowKeyDown;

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
                if (_pairingService != null) {
                    _pairingService.PinChanged -= OnKioskPinChanged;
                }
                _mouseTimer.Stop();
                if (_transitionTimer != null) _transitionTimer.Stop();
                if (_imageTimer != null) _imageTimer.Stop();
                if (_statusCacheTimer != null) _statusCacheTimer.Stop();
                if (_mediaSizeRetryTimer != null) _mediaSizeRetryTimer.Stop();
                if (_pinTimer != null) _pinTimer.Stop();
                if (_alertExpiryTimer != null) _alertExpiryTimer.Stop();
                if (_scheduledAlertPollTimer != null) _scheduledAlertPollTimer.Stop();
                if (_tickerTransform != null) _tickerTransform.BeginAnimation(TranslateTransform.XProperty, null);
                StopStandbyAnimations();
                Cursor = Cursors.Arrow;
                StopMediaSafely();
            };
        }

        private Button CreateOsdIconButton(string iconData, string toolTip, double size, int cornerRadius, bool isPrimary, RoutedEventHandler onClick) {
            Color normalBg = isPrimary ? Theme.Accent : Color.FromArgb(190, 42, 46, 56);
            Color hoverBg = isPrimary ? Theme.AccentHover : Color.FromArgb(240, 70, 76, 92);
            Color pressedBg = isPrimary ? Theme.AccentPressed : Color.FromArgb(255, 28, 32, 40);

            var btn = new Button {
                Width = size,
                Height = size,
                Margin = new Thickness(3),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = toolTip,
                Focusable = false,
                Cursor = Cursors.Hand,
                Style = UiStyles.CreateModernButtonStyle(normalBg, hoverBg, pressedBg, Colors.White, cornerRadius, new Thickness(0)),
                Content = UiStyles.CreateVectorIcon(iconData, Brushes.White, isPrimary ? 18 : 14, 1.9, false)
            };
            System.Windows.Automation.AutomationProperties.SetName(btn, toolTip ?? string.Empty);
            btn.Click += onClick;
            return btn;
        }

        private Button CreateOsdButton(string text, RoutedEventHandler onClick, bool isDestructive = false) {
            Color normalBg = isDestructive ? Color.FromArgb(190, 70, 30, 30) : Color.FromArgb(190, 45, 45, 52);
            Color hoverBg = isDestructive ? Color.FromArgb(240, 185, 28, 28) : Color.FromArgb(240, 75, 75, 88);
            Color pressedBg = isDestructive ? Color.FromArgb(255, 127, 29, 29) : Color.FromArgb(255, 30, 30, 36);

            var btn = new Button {
                Content = text,
                FontSize = 12,
                Margin = new Thickness(3),
                VerticalAlignment = VerticalAlignment.Center,
                Focusable = false,
                Cursor = Cursors.Hand,
                Style = UiStyles.CreateModernButtonStyle(normalBg, hoverBg, pressedBg, Colors.White, 6, new Thickness(10, 5, 10, 5))
            };
            btn.Click += onClick;
            return btn;
        }

        public void ShowPinOverlay(int seconds = PinDisplaySeconds, bool forceWhenSessionActive = false) {
            if (_pairingService == null) return;
            if (!forceWhenSessionActive && _sessionManager != null && _sessionManager.IsSessionActive) return;
            string pin = _pairingService.CurrentPin ?? "----";
            _lblPinCode.Text = "PIN: " + (pin.Length == 6 ? pin.Substring(0, 3) + " " + pin.Substring(3) : pin);
            _pinOverlay.Visibility = Visibility.Visible;
            if (_pinTimer != null) {
                _pinTimer.Stop();
                _pinTimer.Interval = TimeSpan.FromSeconds(seconds);
                _pinTimer.Start();
            }
        }

        public void HidePinOverlay() {
            if (_pinTimer != null) _pinTimer.Stop();
            if (_pinOverlay != null) _pinOverlay.Visibility = Visibility.Collapsed;
        }

        public void TogglePinOverlay() {
            if (_pinOverlay != null && _pinOverlay.Visibility == Visibility.Visible) {
                HidePinOverlay();
            } else {
                ShowPinOverlay(PinDisplaySeconds, true);
            }
        }

        private void HandlePinEnterKey() {
            DateTime now = DateTime.UtcNow;
            double elapsedMs = (now - _lastPinEnterUtc).TotalMilliseconds;
            _lastPinEnterUtc = now;

            bool isVisible = _pinOverlay != null && _pinOverlay.Visibility == Visibility.Visible;
            if (isVisible) {
                if (elapsedMs <= PinDoubleEnterWindowMs) {
                    ShowPinOverlay(PinEnterTwiceSeconds, true);
                } else {
                    HidePinOverlay();
                }
            } else {
                ShowPinOverlay(PinEnterOnceSeconds, true);
            }
        }

        private void ShowOsdTemporarily(int seconds) {
            if (_osdBar == null || _transitionActive) return;
            _osdBar.Visibility = Visibility.Visible;
            if (_mouseTimer != null) {
                _mouseTimer.Stop();
                _mouseTimer.Interval = TimeSpan.FromSeconds(seconds);
                _mouseTimer.Start();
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

        private void UpdateOsdResponsiveLayout() {
            if (_osdBar == null) return;
            double availWidth = ActualWidth > 0 ? ActualWidth : Width;
            if (double.IsNaN(availWidth) || availWidth <= 0) availWidth = SystemParameters.PrimaryScreenWidth;
            // Tier 0: >= 1100 (grande/tela cheia), Tier 1: 780..1099 (médio completo), Tier 2: 600..779 (compacto completo), Tier 3: 420..599 (básico), Tier 4: < 420 (mini)
            int tier = availWidth >= 1100 ? 0 : (availWidth >= 780 ? 1 : (availWidth >= 600 ? 2 : (availWidth >= 420 ? 3 : 4)));
            _osdCompactTier = tier;

            double sideMargin = tier >= 3 ? 10 : 16;
            double bottomMargin = _isWindowed ? (tier >= 3 ? 12 : 16) : 36;
            double maxBarW = tier >= 3 ? Math.Min(320, availWidth - (sideMargin * 2)) : (availWidth - (sideMargin * 2));
            _osdBar.MaxWidth = Math.Max(180, maxBarW);
            _osdBar.Margin = new Thickness(sideMargin, 0, sideMargin, bottomMargin);
            _osdBar.Padding = tier >= 4
                ? new Thickness(10, 7, 10, 7)
                : (tier == 3 ? new Thickness(12, 8, 12, 8) : (tier == 0 ? new Thickness(18, 12, 18, 12) : new Thickness(14, 10, 14, 10)));
            if (_lblTitle != null) {
                _lblTitle.MaxWidth = Math.Max(140, _osdBar.MaxWidth - 28);
                _lblTitle.FontSize = tier >= 4 ? 11 : (tier == 0 ? 13 : 12);
                _lblTitle.Margin = new Thickness(4, 0, 4, tier >= 3 ? 6 : 8);
                _lblTitle.ToolTip = _lblTitle.Text;
            }
            UpdateOsdButtonsVisuals();
        }

        private void UpdateOsdButtonsVisuals() {
            int tier = _osdCompactTier < 0 ? 0 : _osdCompactTier;
            bool iconOnlySecondary = tier >= 2;
            bool onlyBasicControls = tier >= 3; // < 600px: apenas Anterior | Play/Pause redondo | Próximo | Som

            double sideSize = tier >= 4 ? 26 : (tier == 3 ? 30 : (tier == 2 ? 34 : (tier == 1 ? 36 : 40)));
            double playSize = tier >= 4 ? 34 : (tier == 3 ? 38 : (tier == 2 ? 44 : (tier == 1 ? 48 : 52)));
            double sideIcon = tier >= 4 ? 11 : (tier == 3 ? 13 : (tier == 2 ? 14 : (tier == 1 ? 15 : 17)));
            double playIcon = tier >= 4 ? 14 : (tier == 3 ? 16 : (tier == 2 ? 18 : (tier == 1 ? 20 : 22)));

            if (_btnPrev != null) {
                _btnPrev.Width = sideSize;
                _btnPrev.Height = sideSize;
                _btnPrev.Visibility = Visibility.Visible;
                _btnPrev.Content = UiStyles.CreateVectorIcon(UiStyles.IconPrev, Brushes.White, sideIcon, 1.9, false);
            }
            if (_btnPlayPause != null) {
                _btnPlayPause.Width = playSize;
                _btnPlayPause.Height = playSize;
                _btnPlayPause.Margin = new Thickness(tier >= 4 ? 5 : (tier == 0 ? 9 : 7), 0, tier >= 4 ? 5 : (tier == 0 ? 9 : 7), 0);
                _btnPlayPause.Visibility = Visibility.Visible;
                _btnPlayPause.ToolTip = _isPlaying ? "Pausar (Espaço)" : "Reproduzir (Espaço)";
                _btnPlayPause.Content = UiStyles.CreateVectorIcon(
                    _isPlaying ? UiStyles.IconPause : UiStyles.IconPlay,
                    Brushes.White,
                    playIcon,
                    1.9,
                    false);
            }
            if (_btnNext != null) {
                _btnNext.Width = sideSize;
                _btnNext.Height = sideSize;
                _btnNext.Visibility = Visibility.Visible;
                _btnNext.Content = UiStyles.CreateVectorIcon(UiStyles.IconNext, Brushes.White, sideIcon, 1.9, false);
            }
            if (_btnMute != null) {
                _btnMute.Width = sideSize;
                _btnMute.Height = sideSize;
                _btnMute.Visibility = Visibility.Visible;
                _btnMute.ToolTip = _config.Muted ? "Ativar Som (M)" : "Mudo (M)";
                _btnMute.Content = UiStyles.CreateVectorIcon(
                    _config.Muted ? UiStyles.IconVolumeOff : UiStyles.IconVolumeOn,
                    _config.Muted ? Theme.DangerBrush : Brushes.White,
                    sideIcon,
                    1.9,
                    false);
            }

            Visibility secondaryVis = onlyBasicControls ? Visibility.Collapsed : Visibility.Visible;
            Thickness pad = iconOnlySecondary ? new Thickness(10, 6, 10, 6) : (tier == 0 ? new Thickness(14, 7, 14, 7) : new Thickness(11, 6, 11, 6));
            double minW = iconOnlySecondary ? 34 : 0;
            double secFont = tier == 0 ? 12.5 : 11.5;
            ApplyOsdButtonState(_btnStop, iconOnlySecondary ? "⏹" : "⏹ Parar", "Parar", secondaryVis, pad, minW, double.NaN, secFont);
            ApplyOsdButtonState(_btnPin, iconOnlySecondary ? "🔑" : "🔑 PIN (↓ / Enter)", "Mostrar PIN (↓ / Enter)", secondaryVis, pad, minW, double.NaN, secFont);
            ApplyOsdButtonState(_btnRotate, iconOnlySecondary ? "🔄" : "🔄 Girar (R)", "Girar (R)", secondaryVis, pad, minW, double.NaN, secFont);
            ApplyOsdButtonState(
                _btnWindowToggle,
                iconOnlySecondary ? (_isWindowed ? "🗖" : "🗗") : (_isWindowed ? "🗖 Tela Cheia (F11)" : "🗗 Janela (F11)"),
                _isWindowed ? "Tela Cheia (F11)" : "Modo Janela (F11)",
                secondaryVis,
                pad,
                minW,
                double.NaN,
                secFont);
            ApplyOsdButtonState(_btnExit, iconOnlySecondary ? "❌" : "❌ Sair (Esc)", "Sair (Esc)", secondaryVis, pad, minW, double.NaN, secFont);
        }

        private static void ApplyOsdButtonState(Button btn, string content, string toolTip, Visibility visibility, Thickness padding, double minWidth, double width, double fontSize) {
            if (btn == null) return;
            btn.Content = content;
            btn.ToolTip = toolTip;
            btn.Visibility = visibility;
            btn.Padding = padding;
            btn.MinWidth = minWidth;
            btn.Width = width;
            btn.FontSize = fontSize;
        }

        public void ApplyTargetDisplay(int targetIndex) {
            if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(() => ApplyTargetDisplay(targetIndex)));
                return;
            }
            if (_isClosingOrClosed) return;
            bool fallback;
            _activeDisplayIndex = DisplayHelper.ResolveEffectiveDisplayIndex(targetIndex, out fallback);
            _displayFallbackActive = fallback;
            RefreshDisplayMetadata(targetIndex);
            if (!_isWindowed) {
                DisplayHelper.PositionWindowOnDisplay(this, targetIndex, out fallback);
                _displayFallbackActive = fallback;
            } else {
                DisplayHelper.CenterWindowedOnDisplay(this, targetIndex, Width > 0 ? Width : 840, Height > 0 ? Height : 520);
            }
            UpdateOsdResponsiveLayout();
        }

        private void RefreshDisplayMetadata(int targetIndex) {
            var displays = DisplayHelper.GetDisplays();
            _cachedDisplayCount = displays.Count;
            bool fb;
            int effIdx = DisplayHelper.ResolveEffectiveDisplayIndex(targetIndex, out fb);
            _activeDisplayIndex = effIdx;
            _displayFallbackActive = fb;
            _cachedDisplayResolution = string.Empty;
            for (int i = 0; i < displays.Count; i++) {
                if (displays[i].Index == effIdx) {
                    _cachedDisplayResolution = string.Format("{0}x{1}", displays[i].Width, displays[i].Height);
                    break;
                }
            }
        }

        public void ToggleWindowedMode() {
            _isWindowed = !_isWindowed;
            int targetIdx = _config != null ? _config.TargetDisplayIndex : -1;
            if (_isWindowed) {
                Topmost = false;
                WindowStyle = WindowStyle.SingleBorderWindow;
                WindowState = WindowState.Normal;
                MinWidth = 320;
                MinHeight = 200;
                Width = 840;
                Height = 520;
                ResizeMode = ResizeMode.CanResize;
                DisplayHelper.CenterWindowedOnDisplay(this, targetIdx, Width, Height);
            } else {
                MinWidth = 0;
                MinHeight = 0;
                WindowState = WindowState.Normal;
                ResizeMode = ResizeMode.NoResize;
                WindowStyle = WindowStyle.None;
                bool fallback;
                _activeDisplayIndex = DisplayHelper.ResolveEffectiveDisplayIndex(targetIdx, out fallback);
                DisplayHelper.PositionWindowOnDisplay(this, targetIdx, out fallback);
                _displayFallbackActive = fallback;
                Topmost = true;
            }
            UpdateOsdResponsiveLayout();
        }

        public void PlayVideo(string filePath) {
            if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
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

            DateTime fileWriteUtc = DateTime.MinValue;
            try { fileWriteUtc = File.GetLastWriteTimeUtc(filePath); } catch { }

            // Evita reiniciar o mesmo vídeo inalterado imediatamente em disparos duplicados,
            // mas sempre recarrega se o arquivo foi sobrescrito (LastWriteTimeUtc alterado).
            if (_isPlaying &&
                string.Equals(_lastPlayRequestPath, filePath, StringComparison.OrdinalIgnoreCase) &&
                fileWriteUtc == _lastPlayFileWriteUtc &&
                (DateTime.UtcNow - _lastPlayRequestUtc).TotalSeconds < 2.0) {
                return;
            }
            _lastPlayRequestPath = filePath;
            _lastPlayRequestUtc = DateTime.UtcNow;
            _lastPlayFileWriteUtc = fileWriteUtc;

            _playlist.SetCurrentByPath(filePath);

            HideMissingMediaMessage();
            HideStandbyScreen();
            if (PlaylistManager.IsImageFile(filePath)) {
                PlayImage(filePath);
                return;
            }

            try {
                lock (_statusCacheLock) {
                    _currentIsImage = false;
                    _imageStopwatch.Reset();
                }
                _imageTimer.Stop();
                if (_mediaSizeRetryTimer != null) _mediaSizeRetryTimer.Stop();
                _mediaSizeRetryCount = 0;
                _manualRotationOverride = false;
                _currentImageFlipHorizontal = false;
                _image.BeginAnimation(UIElement.OpacityProperty, null);
                _image.Opacity = 1.0;
                _image.Source = null;
                _image.Visibility = Visibility.Collapsed;
                if (_imageOutgoing != null) {
                    _imageOutgoing.BeginAnimation(UIElement.OpacityProperty, null);
                    _imageOutgoing.Source = null;
                    _imageOutgoing.Visibility = Visibility.Collapsed;
                }

                _media.Stop();
                _media.Close();
                _media.Source = null;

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
                ApplyMediaRotation(detectedDeg, false);
                _media.Source = new Uri(filePath, UriKind.Absolute);
                _media.IsMuted = _hasAlertMuteOverride ? true : _config.Muted;
                _media.Play();
                _isPlaying = true;
                UpdateOsdButtonsVisuals();

                RefreshCachedStatus();
                ShowTransitionLabel(filePath);
                RaisePlaybackState(true);
                CheckAndShowInitialPin();
            } catch {
                _isPlaying = false;
                UpdateOsdButtonsVisuals();
                RefreshCachedStatus();
                RaisePlaybackState(false);
                ShowMissingMediaMessage(filePath, _playlist.FolderPath);
            }
        }

        private void PlayImage(string filePath) {
            try {
                if (_mediaSizeRetryTimer != null) _mediaSizeRetryTimer.Stop();
                _mediaSizeRetryCount = 0;
                _manualRotationOverride = false;
                _imageTimer.Stop();
                lock (_statusCacheLock) {
                    _currentIsImage = true;
                    _imageStopwatch.Reset();
                }
                _media.Stop();
                _media.Close();
                _media.Source = null;
                _media.Width = double.NaN;
                _media.Height = double.NaN;
                _media.Visibility = Visibility.Collapsed;
                if (_mediaViewbox != null) _mediaViewbox.Visibility = Visibility.Collapsed;

                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(filePath, UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();

                int imgDeg;
                bool imgFlip;
                MediaOrientationHelper.GetImageTransform(filePath, out imgDeg, out imgFlip);

                ImageSource prevSource = _image.Visibility == Visibility.Visible ? _image.Source : null;
                Transform prevTransform = _image.LayoutTransform;

                _image.BeginAnimation(UIElement.OpacityProperty, null);
                _image.Source = bitmap;
                ApplyMediaRotation(imgDeg, imgFlip);
                _image.Visibility = Visibility.Visible;

                if (prevSource != null && _imageOutgoing != null) {
                    _imageOutgoing.BeginAnimation(UIElement.OpacityProperty, null);
                    _imageOutgoing.Source = prevSource;
                    _imageOutgoing.LayoutTransform = prevTransform;
                    _imageOutgoing.Opacity = 1.0;
                    _imageOutgoing.Visibility = Visibility.Visible;
                    _image.Opacity = 0.0;

                    var dur = TimeSpan.FromMilliseconds(300);
                    var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
                    var fadeIn = new DoubleAnimation(0.0, 1.0, dur) { EasingFunction = ease };
                    var fadeOut = new DoubleAnimation(1.0, 0.0, dur) { EasingFunction = ease };
                    fadeOut.Completed += (fs, fe) => {
                        if (_imageOutgoing != null) {
                            _imageOutgoing.Visibility = Visibility.Collapsed;
                            _imageOutgoing.Source = null;
                        }
                    };
                    _image.BeginAnimation(UIElement.OpacityProperty, fadeIn);
                    _imageOutgoing.BeginAnimation(UIElement.OpacityProperty, fadeOut);
                } else {
                    _image.Opacity = 1.0;
                    if (_imageOutgoing != null) {
                        _imageOutgoing.Visibility = Visibility.Collapsed;
                        _imageOutgoing.Source = null;
                    }
                }

                _consecutiveFailures = 0;
                _currentVideoPath = filePath;
                _lblTitle.Text = Path.GetFileName(filePath);
                _isPlaying = true;
                UpdateOsdButtonsVisuals();

                _imageDurationSeconds = GetConfiguredImageDisplaySeconds(filePath);
                lock (_statusCacheLock) {
                    _imageStopwatch.Restart();
                }
                RefreshCachedStatus();
                ShowTransitionLabel(filePath);
                RaisePlaybackState(true);
                CheckAndShowInitialPin();
                _imageTimer.Interval = TimeSpan.FromSeconds(_imageDurationSeconds);
                _imageTimer.Start();
            } catch {
                _consecutiveFailures++;
                _isPlaying = false;
                UpdateOsdButtonsVisuals();
                lock (_statusCacheLock) {
                    _imageStopwatch.Reset();
                }
                RefreshCachedStatus();
                RaisePlaybackState(false);
                var files = _playlist.Files;
                if (_config.PlaylistMode && files.Count > 1 && _consecutiveFailures < files.Count) {
                    PlayNext();
                } else {
                    ShowMissingMediaMessage(filePath, _playlist.FolderPath);
                }
            }
        }

        public void LoadCurrentVideo() {
            if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(LoadCurrentVideo));
                return;
            }
            if (_isClosingOrClosed) return;
            _consecutiveFailures = 0;
            string current = _playlist.Current;
            if (!string.IsNullOrEmpty(current) && File.Exists(current)) {
                PlayVideo(current);
            } else {
                ShowMissingMediaMessage(current, _playlist.FolderPath);
            }
        }

        public void TogglePlayPause() {
            if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(TogglePlayPause));
                return;
            }
            if (_isClosingOrClosed) return;

            bool inStandby = _standbyOverlay != null && _standbyOverlay.Visibility == Visibility.Visible;
            bool isImage;
            lock (_statusCacheLock) {
                isImage = _currentIsImage;
            }
            bool noLoadedMedia = isImage
                ? (_image == null || _image.Source == null)
                : (_media == null || _media.Source == null);
            if (inStandby || noLoadedMedia) {
                LoadCurrentVideo();
                return;
            }

            if (isImage) {
                if (_isPlaying) {
                    _imageTimer.Stop();
                    lock (_statusCacheLock) {
                        _imageStopwatch.Stop();
                    }
                    _isPlaying = false;
                    UpdateOsdButtonsVisuals();
                } else {
                    double elapsed;
                    lock (_statusCacheLock) {
                        elapsed = _imageStopwatch.Elapsed.TotalSeconds;
                        _imageStopwatch.Start();
                    }
                    double rem = Math.Max(0.2, _imageDurationSeconds - elapsed);
                    _imageTimer.Interval = TimeSpan.FromSeconds(rem);
                    _imageTimer.Start();
                    _isPlaying = true;
                    UpdateOsdButtonsVisuals();
                }
                RefreshCachedStatus();
                RaisePlaybackState(_isPlaying);
                return;
            }

            if (_isPlaying) {
                _media.Pause();
                _isPlaying = false;
                UpdateOsdButtonsVisuals();
            } else {
                _media.Play();
                _isPlaying = true;
                UpdateOsdButtonsVisuals();
            }
            RefreshCachedStatus();
            RaisePlaybackState(_isPlaying);
        }

        public void PlayNext() {
            if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(PlayNext));
                return;
            }
            if (_isClosingOrClosed) return;
            string next = _playlist.Next();
            if (!string.IsNullOrEmpty(next)) PlayVideo(next);
        }

        public void PlayPrevious() {
            if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(PlayPrevious));
                return;
            }
            if (_isClosingOrClosed) return;
            string prev = _playlist.Previous();
            if (!string.IsNullOrEmpty(prev)) PlayVideo(prev);
        }

        private void OnMediaEnded(object sender, RoutedEventArgs e) {
            var files = _playlist.Files;
            if (_config.PlaylistMode && files.Count > 1) {
                _consecutiveFailures = 0;
                PlayNext();
            } else {
                if (_media.Source == null) return;
                _media.Position = TimeSpan.Zero;
                _media.Play();
            }
        }

        private void OnMediaFailed(object sender, ExceptionRoutedEventArgs e) {
            _consecutiveFailures++;
            _isPlaying = false;
            UpdateOsdButtonsVisuals();
            RefreshCachedStatus();
            RaisePlaybackState(false);

            var files = _playlist.Files;
            if (_config.PlaylistMode && files.Count > 1 && _consecutiveFailures < files.Count) {
                PlayNext();
            } else {
                ShowMissingMediaMessage(_currentVideoPath, _playlist.FolderPath);
            }
        }

        private int GetConfiguredImageDisplaySeconds(string filePath = null) {
            if (_config != null) {
                return _config.GetImageDurationSeconds(filePath);
            }
            return ImageDisplaySeconds;
        }

        private void OnImageDisplayElapsed() {
            _imageTimer.Stop();
            _imageDurationSeconds = GetConfiguredImageDisplaySeconds(_currentVideoPath);
            _imageTimer.Interval = TimeSpan.FromSeconds(_imageDurationSeconds);
            var files = _playlist.Files;
            if (_config.PlaylistMode && files.Count > 1) {
                lock (_statusCacheLock) {
                    _imageStopwatch.Reset();
                }
                _consecutiveFailures = 0;
                PlayNext();
            } else {
                lock (_statusCacheLock) {
                    _imageStopwatch.Restart();
                }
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

        public bool IsInStandbyMode {
            get { return _standbyOverlay != null && _standbyOverlay.Visibility == Visibility.Visible && !_isUpdatingOverlay; }
        }

        public bool IsWindowedMode {
            get { return _isWindowed; }
        }

        public void SetPendingResumeState(double positionSeconds, bool paused) {
            _pendingResumePositionSeconds = positionSeconds > 0 ? positionSeconds : 0;
            _pendingResumePaused = paused;
        }

        public void ShowUpdatingScreen() {
            if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(ShowUpdatingScreen));
                return;
            }
            if (_isClosingOrClosed) return;
            _isUpdatingOverlay = true;
            HideMissingMediaMessage();
            StopMediaSafely();
            _isPlaying = false;
            UpdateOsdButtonsVisuals();
            RaisePlaybackState(false);

            if (_pinOverlay != null) _pinOverlay.Visibility = Visibility.Collapsed;
            if (_osdBar != null) _osdBar.Visibility = Visibility.Collapsed;
            RefreshStandbyOverlayText();
            if (_lblStandbyStatus != null) _lblStandbyStatus.Text = "Recebendo atualização";
            if (_lblStandbySubHint != null) _lblStandbySubHint.Text = "O VKS Player está sendo atualizado e será reiniciado automaticamente.";
            StartStandbyAnimations();
            if (_standbyOverlay != null) _standbyOverlay.Visibility = Visibility.Visible;
            RaiseFirstFrameReadyOnce();
        }

        public void ShowStandbyScreen() {
            if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(ShowStandbyScreen));
                return;
            }
            if (_isClosingOrClosed) return;
            if (!IsLoaded) {
                _pendingStandbyMode = true;
                return;
            }

            _isUpdatingOverlay = false;
            HideMissingMediaMessage();
            StopMediaSafely();
            _isPlaying = false;
            UpdateOsdButtonsVisuals();
            RaisePlaybackState(false);

            if (_pinOverlay != null) _pinOverlay.Visibility = Visibility.Collapsed;
            if (_osdBar != null) _osdBar.Visibility = Visibility.Collapsed;
            RefreshStandbyOverlayText();
            if (_lblStandbyStatus != null) _lblStandbyStatus.Text = "Aguardando Conexão";
            if (_lblStandbySubHint != null) _lblStandbySubHint.Text = "Envie uma mídia pelo VKS Remote para iniciar a exibição ou pressione Esc para voltar ao Player.";
            StartStandbyAnimations();
            if (_standbyOverlay != null) _standbyOverlay.Visibility = Visibility.Visible;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => {
                if (_isClosingOrClosed) return;
                Activate();
                Focus();
                Keyboard.Focus(this);
            }));
        }

        private void HideStandbyScreen() {
            StopStandbyAnimations();
            if (_standbyOverlay != null) _standbyOverlay.Visibility = Visibility.Collapsed;
        }

        private void StartStandbyAnimations() {
            _standbyDotStep = 1;
            if (_lblStandbyDots != null) {
                _lblStandbyDots.Text = ".";
            }
            if (_standbyAnimTimer != null && !_standbyAnimTimer.IsEnabled) {
                _standbyAnimTimer.Start();
            }
            if (_standbySpinnerRotate != null) {
                var spin = new DoubleAnimation(0, 360, new Duration(TimeSpan.FromSeconds(1.1))) {
                    RepeatBehavior = RepeatBehavior.Forever
                };
                _standbySpinnerRotate.BeginAnimation(RotateTransform.AngleProperty, spin);
            }
        }

        private void StopStandbyAnimations() {
            if (_standbyAnimTimer != null && _standbyAnimTimer.IsEnabled) {
                _standbyAnimTimer.Stop();
            }
            if (_standbySpinnerRotate != null) {
                _standbySpinnerRotate.BeginAnimation(RotateTransform.AngleProperty, null);
            }
        }

        private void OnKioskPinChanged(string newPin) {
            if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
            Dispatcher.BeginInvoke(new Action(() => {
                if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
                RefreshStandbyOverlayText();
                if (_pinOverlay != null && _pinOverlay.Visibility == Visibility.Visible && _lblPinCode != null) {
                    string pin = newPin ?? "----";
                    _lblPinCode.Text = "PIN: " + (pin.Length == 6 ? pin.Substring(0, 3) + " " + pin.Substring(3) : pin);
                }
            }));
        }

        public void RefreshStandbyInfo() {
            if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(RefreshStandbyInfo));
                return;
            }
            RefreshStandbyOverlayText();
        }

        private void RefreshStandbyOverlayText() {
            if (_lblStandbyName != null) {
                _lblStandbyName.Text = !string.IsNullOrEmpty(_config.TotemName) ? _config.TotemName : AppInfo.PlayerTitle;
            }
            if (_lblStandbyPin != null && _pairingService != null) {
                string pin = _pairingService.CurrentPin ?? "----";
                _lblStandbyPin.Text = pin;
            }
            if (_lblStandbyHostInfo != null) {
                _lblStandbyHostInfo.Text = string.Format(
                    "{0}:{1}",
                    AppInfo.GetLocalLanIpAddress(),
                    _config.EffectiveHttpPort);
            }
            if (_lblStandbyMachineName != null) {
                _lblStandbyMachineName.Text = Environment.MachineName;
            }
        }

        public void ShowMissingMediaMessage(string missingPath, string folderPath) {
            var sb = new StringBuilder();
            sb.AppendLine("O arquivo de mídia não foi encontrado na pasta do totem.");
            if (!string.IsNullOrEmpty(missingPath)) sb.AppendLine("Arquivo: " + Path.GetFileName(missingPath));
            if (!string.IsNullOrEmpty(folderPath)) sb.AppendLine("Pasta: " + StartupEngine.MaskUserProfile(folderPath));
            sb.AppendLine("Aguardando envio remoto de mídia pelo VideoKioskSync Remote.");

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
                if (_mediaSizeRetryTimer != null) _mediaSizeRetryTimer.Stop();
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
                    _image.BeginAnimation(UIElement.OpacityProperty, null);
                    _image.Opacity = 1.0;
                    _image.Source = null;
                    _image.Visibility = Visibility.Collapsed;
                }
                if (_imageOutgoing != null) {
                    _imageOutgoing.BeginAnimation(UIElement.OpacityProperty, null);
                    _imageOutgoing.Source = null;
                    _imageOutgoing.Visibility = Visibility.Collapsed;
                }
                if (_imageTimer != null) _imageTimer.Stop();
            } catch { }
            lock (_statusCacheLock) {
                _currentIsImage = false;
                _imageStopwatch.Reset();
            }
            _isPlaying = false;
            RefreshCachedStatus();
            HideTransitionLabel();
        }

        private void OnPlaylistMediaDetected(string newOrChangedFile) {
            if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
            Dispatcher.BeginInvoke(new Action(() => {
                if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
                bool inStandby = _standbyOverlay != null && _standbyOverlay.Visibility == Visibility.Visible;
                if (inStandby) return;

                // Só inicia automaticamente quando o totem estava exibindo painel de mídia ausente
                // (evita sequestrar reprodução ativa, pausada ou upload com playImmediately=false).
                bool wasMissing = _missingMediaPanel != null && _missingMediaPanel.Visibility == Visibility.Visible;
                if (wasMissing) {
                    HideMissingMediaMessage();
                    PlayVideo(newOrChangedFile);
                }
            }));
        }

        private void OnPlaylistRefreshed() {
            if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
            Dispatcher.BeginInvoke(new Action(() => {
                if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
                bool inStandby = _standbyOverlay != null && _standbyOverlay.Visibility == Visibility.Visible;
                if (inStandby) return;

                var files = _playlist.Files;
                bool currentStillPlayable = false;
                if (!string.IsNullOrEmpty(_currentVideoPath)) {
                    for (int i = 0; i < files.Count; i++) {
                        if (string.Equals(files[i], _currentVideoPath, StringComparison.OrdinalIgnoreCase)) {
                            currentStillPlayable = true;
                            break;
                        }
                    }
                }
                if (files.Count == 0) {
                    ShowMissingMediaMessage(null, _playlist.FolderPath);
                } else if (!string.IsNullOrEmpty(_currentVideoPath) && (!File.Exists(_currentVideoPath) || !currentStillPlayable)) {
                    string next = _playlist.Current;
                    if (!string.IsNullOrEmpty(next) && File.Exists(next)) PlayVideo(next);
                    else ShowMissingMediaMessage(null, _playlist.FolderPath);
                }
            }));
        }

        private void OnWindowKeyDown(object sender, KeyEventArgs e) {
            bool altHeld = (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt;
            bool ctrlHeld = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
            if (e.Key == Key.Escape) {
                e.Handled = true;
                Close();
            } else if (e.Key == Key.F11 || (altHeld && ((e.Key == Key.System && e.SystemKey == Key.Enter) || e.Key == Key.Enter))) {
                e.Handled = true;
                ToggleWindowedMode();
            } else if (e.Key == Key.Enter && !altHeld && !ctrlHeld) {
                e.Handled = true;
                HandlePinEnterKey();
            } else if (e.Key == Key.Down) {
                e.Handled = true;
                ShowPinOverlay(PinDownSeconds, true);
            } else if (e.Key == Key.Up) {
                e.Handled = true;
                ShowOsdTemporarily(3);
            } else if (e.Key == Key.P && ctrlHeld) {
                e.Handled = true;
                TogglePinOverlay();
            } else if (e.Key == Key.Space) {
                e.Handled = true;
                TogglePlayPause();
            } else if (e.Key == Key.N || e.Key == Key.Right) {
                e.Handled = true;
                PlayNext();
            } else if (e.Key == Key.P || e.Key == Key.Left) {
                e.Handled = true;
                PlayPrevious();
            } else if (e.Key == Key.M) {
                e.Handled = true;
                SetMuted(!_config.Muted);
            } else if (e.Key == Key.R) {
                e.Handled = true;
                RotateMediaClockwise();
            }
        }

        private void OnMediaOpened(object sender, RoutedEventArgs e) {
            if (_media == null) return;
            _consecutiveFailures = 0;
            _mediaSizeRetryCount = 0;
            if (!ApplyOpenedMediaSize() && _mediaSizeRetryTimer != null) {
                _mediaSizeRetryTimer.Start();
            }
            if (_pendingResumePositionSeconds > 0.2) {
                double seekSec = _pendingResumePositionSeconds;
                _pendingResumePositionSeconds = 0;
                try { _media.Position = TimeSpan.FromSeconds(seekSec); } catch { }
            }
            if (_pendingResumePaused) {
                _pendingResumePaused = false;
                try { _media.Pause(); } catch { }
                _isPlaying = false;
                UpdateOsdButtonsVisuals();
                RefreshCachedStatus();
                RaisePlaybackState(false);
            }
            RaiseFirstFrameReadyOnce();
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

        private void ApplyMediaRotation(int degrees, bool flipHorizontal = false) {
            _currentRotationDegrees = ((degrees % 360) + 360) % 360;
            _currentImageFlipHorizontal = flipHorizontal;
            Transform mediaTransform = _currentRotationDegrees == 0
                ? Transform.Identity
                : (Transform)new RotateTransform(_currentRotationDegrees);
            Transform imageTransform = mediaTransform;
            if (flipHorizontal) {
                var group = new TransformGroup();
                if (_currentRotationDegrees != 0) {
                    group.Children.Add(new RotateTransform(_currentRotationDegrees));
                }
                group.Children.Add(new ScaleTransform(-1, 1));
                imageTransform = group;
            }
            if (_media != null) {
                _media.LayoutTransform = mediaTransform;
                _media.InvalidateMeasure();
            }
            if (_mediaViewbox != null) _mediaViewbox.InvalidateMeasure();
            if (_image != null) {
                _image.LayoutTransform = imageTransform;
                _image.InvalidateMeasure();
            }
        }

        private void RotateMediaClockwise() {
            _manualRotationOverride = true;
            ApplyMediaRotation((_currentRotationDegrees + 90) % 360, _currentImageFlipHorizontal);
        }

        private void RaisePlaybackState(bool isPlaying) {
            Action<string, bool> handler = PlaybackStateChanged;
            if (handler != null) handler(_currentVideoPath, isPlaying);
        }

        // ==========================================
        // IMPLEMENTAÇÃO DE IPlayerController
        // ==========================================

        private void OnStatusCacheTimerTick() {
            if (_statusCacheTimer != null) {
                bool hasActiveSession = _sessionManager != null && _sessionManager.IsSessionActive;
                TimeSpan desiredInterval = TimeSpan.FromMilliseconds(hasActiveSession ? 250 : 1000);
                if (_statusCacheTimer.Interval != desiredInterval) {
                    _statusCacheTimer.Interval = desiredInterval;
                }
            }
            RefreshCachedStatus();
        }

        private void RefreshCachedStatus() {
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) return;

            double posSec = 0;
            double durSec = 0;
            string posText = "00:00";
            string durText = "00:00";

            bool isImage;
            double imgElapsed;
            lock (_statusCacheLock) {
                isImage = _currentIsImage;
                imgElapsed = _imageStopwatch.Elapsed.TotalSeconds;
            }

            try {
                if (isImage) {
                    durSec = _imageDurationSeconds > 0 ? _imageDurationSeconds : GetConfiguredImageDisplaySeconds(_currentVideoPath);
                    posSec = Math.Min(durSec, imgElapsed);
                    var posTs = TimeSpan.FromSeconds(posSec);
                    var durTs = TimeSpan.FromSeconds(durSec);
                    posText = string.Format("{0:D2}:{1:D2}", (int)posTs.TotalMinutes, posTs.Seconds);
                    durText = string.Format("{0:D2}:{1:D2}", (int)durTs.TotalMinutes, durTs.Seconds);
                } else if (_media != null && _media.NaturalDuration.HasTimeSpan) {
                    posSec = _media.Position.TotalSeconds;
                    durSec = _media.NaturalDuration.TimeSpan.TotalSeconds;
                    posText = string.Format("{0:D2}:{1:D2}", (int)_media.Position.TotalMinutes, _media.Position.Seconds);
                    var dur = _media.NaturalDuration.TimeSpan;
                    durText = string.Format("{0:D2}:{1:D2}", (int)dur.TotalMinutes, dur.Seconds);
                }
            } catch { }

            if ((DateTime.UtcNow - _lastDiskCheckUtc).TotalSeconds >= 10.0) {
                long df, dt;
                DisplayHelper.GetDiskFreeBytes(_playlist.FolderPath, out df, out dt);
                _cachedDiskFreeBytes = df;
                _cachedDiskTotalBytes = dt;
                int targetIdx = _config != null ? _config.TargetDisplayIndex : -1;
                RefreshDisplayMetadata(targetIdx);
                _lastDiskCheckUtc = DateTime.UtcNow;
            }

            var activeFiles = _playlist.Files;
            string folderPath = _playlist.FolderPath;
            string activeAlertTitle = string.Empty;
            string activeAlertMode = string.Empty;
            lock (_alertLock) {
                if (_activeAlert != null) {
                    activeAlertTitle = !string.IsNullOrEmpty(_activeAlert.Title) ? _activeAlert.Title : (_activeAlert.Message ?? string.Empty);
                    activeAlertMode = _activeAlert.Mode ?? string.Empty;
                }
            }

            var snapshot = new StatusResponse {
                IsPlaying = _isPlaying,
                CurrentFile = _currentVideoPath,
                CurrentFileName = string.IsNullOrEmpty(_currentVideoPath) ? string.Empty : Path.GetFileName(_currentVideoPath),
                PositionSeconds = posSec,
                DurationSeconds = durSec,
                PositionText = posText,
                DurationText = durText,
                IsMuted = _config.Muted,
                MediaCount = activeFiles.Count,
                LoopMode = _config.PlaylistMode ? "Playlist" : "Single",
                FolderPath = folderPath,
                DiskFreeBytes = _cachedDiskFreeBytes,
                DiskTotalBytes = _cachedDiskTotalBytes,
                UptimeSeconds = AppInfo.ProcessUptimeSeconds,
                DisplayCount = _cachedDisplayCount,
                SelectedDisplayIndex = _config != null ? _config.TargetDisplayIndex : -1,
                DisplayResolution = _cachedDisplayResolution,
                FolderEmptyWarning = activeFiles.Count == 0 && !string.IsNullOrEmpty(folderPath),
                ActiveAlertTitle = activeAlertTitle,
                ActiveAlertMode = activeAlertMode,
                ScheduledAlertCount = ScheduledAlertStore.ListAll().Count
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
                double livePos = _cachedStatus.PositionSeconds;
                string livePosText = _cachedStatus.PositionText;
                if (_currentIsImage && _cachedStatus.IsPlaying && _cachedStatus.DurationSeconds > 0) {
                    livePos = Math.Min(_cachedStatus.DurationSeconds, _imageStopwatch.Elapsed.TotalSeconds);
                    var posTs = TimeSpan.FromSeconds(livePos);
                    livePosText = string.Format("{0:D2}:{1:D2}", (int)posTs.TotalMinutes, posTs.Seconds);
                }
                return new StatusResponse {
                    IsPlaying = _cachedStatus.IsPlaying,
                    CurrentFile = _cachedStatus.CurrentFile,
                    CurrentFileName = _cachedStatus.CurrentFileName,
                    PositionSeconds = livePos,
                    DurationSeconds = _cachedStatus.DurationSeconds,
                    PositionText = livePosText,
                    DurationText = _cachedStatus.DurationText,
                    IsMuted = _cachedStatus.IsMuted,
                    MediaCount = _cachedStatus.MediaCount,
                    LoopMode = _cachedStatus.LoopMode,
                    FolderPath = _cachedStatus.FolderPath,
                    DiskFreeBytes = _cachedStatus.DiskFreeBytes,
                    DiskTotalBytes = _cachedStatus.DiskTotalBytes,
                    UptimeSeconds = _cachedStatus.UptimeSeconds > 0 ? _cachedStatus.UptimeSeconds : AppInfo.ProcessUptimeSeconds,
                    DisplayCount = _cachedStatus.DisplayCount,
                    SelectedDisplayIndex = _cachedStatus.SelectedDisplayIndex,
                    DisplayResolution = _cachedStatus.DisplayResolution,
                    FolderEmptyWarning = _cachedStatus.FolderEmptyWarning,
                    ActiveAlertTitle = _cachedStatus.ActiveAlertTitle,
                    ActiveAlertMode = _cachedStatus.ActiveAlertMode,
                    ScheduledAlertCount = _cachedStatus.ScheduledAlertCount
                };
            }
        }

        public void Play() {
            if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(Play));
                return;
            }
            if (_isClosingOrClosed) return;
            if (!_isPlaying) TogglePlayPause();
        }

        public void OpenStandby() {
            if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(OpenStandby));
                return;
            }
            if (_isClosingOrClosed) return;
            ShowStandbyScreen();
        }

        public void Pause() {
            if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(Pause));
                return;
            }
            if (_isClosingOrClosed) return;
            if (_isPlaying) TogglePlayPause();
        }

        public void Stop() {
            if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(Stop));
                return;
            }
            if (_isClosingOrClosed) return;
            try {
                if (_mediaSizeRetryTimer != null) _mediaSizeRetryTimer.Stop();
                if (_imageTimer != null) _imageTimer.Stop();
                lock (_statusCacheLock) {
                    _imageStopwatch.Reset();
                }
                if (_media != null) {
                    _media.Stop();
                    _media.Close();
                    _media.Source = null;
                    _media.Width = double.NaN;
                    _media.Height = double.NaN;
                }
                if (_image != null) {
                    _image.BeginAnimation(UIElement.OpacityProperty, null);
                    _image.Opacity = 1.0;
                }
                if (_imageOutgoing != null) {
                    _imageOutgoing.BeginAnimation(UIElement.OpacityProperty, null);
                    _imageOutgoing.Source = null;
                    _imageOutgoing.Visibility = Visibility.Collapsed;
                }
            } catch { }
            _isPlaying = false;
            UpdateOsdButtonsVisuals();
            RefreshCachedStatus();
            RaisePlaybackState(false);
        }

        public void PlayFile(string filePath) {
            PlayVideo(filePath);
        }

        public void SetMuted(bool muted) {
            if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(() => SetMuted(muted)));
                return;
            }
            if (_isClosingOrClosed) return;
            _config.Muted = muted;
            if (_hasAlertMuteOverride) {
                _mutedBeforeAlert = muted;
                if (_media != null) _media.IsMuted = true;
            } else {
                if (_media != null) _media.IsMuted = muted;
            }
            UpdateOsdButtonsVisuals();
            _config.Save();

            Action<bool> handler = MuteStateChanged;
            if (handler != null) handler(muted);
        }

        public bool ChangeFolder(string folderPath) {
            if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath)) return false;
            if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return false;

            // Carrega a pasta fora da UI thread para evitar travar o Dispatcher em pastas grandes/rede
            _playlist.LoadFolder(folderPath);

            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return false;
                try {
                    return (bool)Dispatcher.Invoke(new Func<bool>(() => {
                        if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return false;
                        _config.FolderPath = folderPath;
                        _config.Save();
                        LoadCurrentVideo();
                        return true;
                    }));
                } catch {
                    return false;
                }
            }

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

        public void SetTargetDisplay(int displayIndex) {
            if (_config != null) {
                _config.TargetDisplayIndex = displayIndex;
                _config.Save();
            }
            ApplyTargetDisplay(displayIndex);
        }

        public byte[] CaptureScreenshot() {
            int idx = _config != null ? _config.TargetDisplayIndex : -1;
            return DisplayHelper.CaptureDisplayJpeg(idx, 1280, 75);
        }

        public void ReloadPlaylistRules() {
            _playlist.ReloadRules();
        }

        public EmergencyAlertRequest GetActiveAlert() {
            lock (_alertLock) {
                return CloneAlertForApi(_activeAlert);
            }
        }

        public List<EmergencyAlertRequest> GetQueuedAlerts() {
            lock (_alertLock) {
                var list = new List<EmergencyAlertRequest>(_alertQueue.Count);
                for (int i = 0; i < _alertQueue.Count; i++) {
                    list.Add(CloneAlertForApi(_alertQueue[i]));
                }
                return list;
            }
        }

        private static EmergencyAlertRequest CloneAlertForApi(EmergencyAlertRequest src) {
            if (src == null) return null;
            return new EmergencyAlertRequest {
                AlertId = src.AlertId,
                Title = src.Title,
                Message = src.Message,
                Mode = src.Mode,
                Severity = src.Severity,
                DurationSeconds = src.DurationSeconds,
                ScheduledStartUtc = src.ScheduledStartUtc,
                Tags = ScheduledAlertStore.NormalizeTags(src.Tags),
                QrUrl = src.QrUrl ?? string.Empty,
                Priority = src.Priority
            };
        }

        public void ShowEmergencyAlert(EmergencyAlertRequest alert) {
            if (alert == null || string.Equals(alert.Mode, "clear", StringComparison.OrdinalIgnoreCase)) {
                ClearEmergencyAlert();
                return;
            }

            string mode = string.IsNullOrWhiteSpace(alert.Mode) ? "ticker" : alert.Mode.Trim().ToLowerInvariant();
            if (mode != "fullscreen" && mode != "ticker") mode = "ticker";
            string severity = string.IsNullOrWhiteSpace(alert.Severity) ? "info" : alert.Severity.Trim().ToLowerInvariant();
            if (severity != "info" && severity != "warning" && severity != "critical") severity = "info";
            int priority = alert.Priority > 0
                ? alert.Priority
                : (string.Equals(severity, "critical", StringComparison.OrdinalIgnoreCase) ? 1 : 0);

            var normalized = new EmergencyAlertRequest {
                AlertId = alert.AlertId ?? string.Empty,
                Title = alert.Title != null ? alert.Title.Trim() : string.Empty,
                Message = alert.Message != null ? alert.Message.Trim() : string.Empty,
                Mode = mode,
                Severity = severity,
                DurationSeconds = Math.Max(0, alert.DurationSeconds),
                ScheduledStartUtc = alert.ScheduledStartUtc ?? string.Empty,
                Tags = ScheduledAlertStore.NormalizeTags(alert.Tags),
                QrUrl = alert.QrUrl != null ? alert.QrUrl.Trim() : string.Empty,
                Priority = priority
            };

            bool shouldRenderNow = false;
            lock (_alertLock) {
                if (_activeAlert == null) {
                    _activeAlert = normalized;
                    _alertExpiresUtc = normalized.DurationSeconds > 0
                        ? DateTime.UtcNow.AddSeconds(normalized.DurationSeconds)
                        : DateTime.MinValue;
                    shouldRenderNow = true;
                } else if (normalized.Priority >= 1) {
                    // Prioridade alta (Crítico/Emergência) fura a fila imediatamente
                    if (_activeAlert.Priority < 1) {
                        var interrupted = CloneAlertForApi(_activeAlert);
                        if (_alertExpiresUtc != DateTime.MinValue) {
                            int rem = (int)Math.Ceiling((_alertExpiresUtc - DateTime.UtcNow).TotalSeconds);
                            if (rem > 2) {
                                interrupted.DurationSeconds = rem;
                                _alertQueue.Insert(0, interrupted);
                            }
                        } else {
                            _alertQueue.Insert(0, interrupted);
                        }
                    }
                    _activeAlert = normalized;
                    _alertExpiresUtc = normalized.DurationSeconds > 0
                        ? DateTime.UtcNow.AddSeconds(normalized.DurationSeconds)
                        : DateTime.MinValue;
                    shouldRenderNow = true;
                } else {
                    // Informativo/Aviso entra na fila quando já há um alerta ativo
                    _alertQueue.Add(normalized);
                }
            }

            if (!shouldRenderNow) {
                RefreshCachedStatus();
                return;
            }

            if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(() => RenderActiveAlertOnUi(normalized)));
                return;
            }
            RenderActiveAlertOnUi(normalized);
        }

        public void ClearEmergencyAlert() {
            EmergencyAlertRequest nextAlert = null;
            lock (_alertLock) {
                if (_alertQueue.Count > 0) {
                    nextAlert = _alertQueue[0];
                    _alertQueue.RemoveAt(0);
                    _activeAlert = nextAlert;
                    _alertExpiresUtc = nextAlert.DurationSeconds > 0
                        ? DateTime.UtcNow.AddSeconds(nextAlert.DurationSeconds)
                        : DateTime.MinValue;
                } else {
                    _activeAlert = null;
                    _alertExpiresUtc = DateTime.MinValue;
                }
            }

            if (_isClosingOrClosed || Dispatcher.HasShutdownStarted) return;
            if (nextAlert != null) {
                if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                    Dispatcher.BeginInvoke(new Action(() => RenderActiveAlertOnUi(nextAlert)));
                    return;
                }
                RenderActiveAlertOnUi(nextAlert);
                return;
            }

            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(ClearAlertVisualsOnUi));
                return;
            }
            ClearAlertVisualsOnUi();
        }

        private void RenderActiveAlertOnUi(EmergencyAlertRequest alert) {
            if (_isClosingOrClosed || alert == null) return;

            Color bgColor = GetAlertBackgroundColor(alert.Severity);
            string severityLabel = GetAlertSeverityLabel(alert.Severity);

            if (string.Equals(alert.Mode, "fullscreen", StringComparison.OrdinalIgnoreCase)) {
                // Todos os painéis de layout off para alerta tela cheia ocupar 100%
                HideAllLayoutPanels();

                // Keep media playing in background, MUTED during fullscreen alert
                if (!_hasAlertMuteOverride) {
                    _mutedBeforeAlert = _config != null && _config.Muted;
                    _hasAlertMuteOverride = true;
                }
                if (_media != null) {
                    _media.IsMuted = true;
                }

                if (_fullscreenAlertOverlay != null) {
                    _fullscreenAlertOverlay.Background = new SolidColorBrush(bgColor);
                    if (_lblAlertSeverity != null) _lblAlertSeverity.Text = severityLabel;
                    if (_lblAlertTitle != null) {
                        _lblAlertTitle.Text = !string.IsNullOrEmpty(alert.Title) ? alert.Title : severityLabel;
                        _lblAlertTitle.Visibility = Visibility.Visible;
                    }
                    if (_lblAlertMessage != null) {
                        _lblAlertMessage.Text = alert.Message ?? string.Empty;
                        _lblAlertMessage.Visibility = string.IsNullOrEmpty(alert.Message) ? Visibility.Collapsed : Visibility.Visible;
                    }
                    UpdateQrVisual(_fullscreenQrCard, _imgFullscreenQr, alert.QrUrl, 168);
                    UpdateAlertCountdownLabel();
                    _fullscreenAlertOverlay.Visibility = Visibility.Visible;
                }
            } else {
                // Fullscreen off + restore audio mute state if previously muted by fullscreen alert
                if (_fullscreenAlertOverlay != null) _fullscreenAlertOverlay.Visibility = Visibility.Collapsed;
                RestoreAudioAfterFullscreenAlert();

                if (_tickerAlertOverlay != null && _lblTickerText != null) {
                    bool isCritical = string.Equals(alert.Severity, "critical", StringComparison.OrdinalIgnoreCase);
                    _tickerShowingRss = false;
                    _rssInterleaveCount = 0;
                    _alertPassCount = 0;
                    ShowTickerAlertVisual(alert);
                    if (!isCritical) {
                        RefreshRssIfDue(false);
                    }
                }
            }

            if (alert.DurationSeconds > 0 && _alertExpiryTimer != null) {
                _alertExpiryTimer.Stop();
                _alertExpiryTimer.Start();
            } else if (_alertExpiryTimer != null) {
                _alertExpiryTimer.Stop();
            }

            RefreshCachedStatus();
        }

        private void ShowTickerAlertVisual(EmergencyAlertRequest alert) {
            if (_tickerAlertOverlay == null || _lblTickerText == null || alert == null) return;
            _tickerShowingRss = false;
            Color accentColor = GetTickerAccentColor(alert.Severity);
            Color clockColor = GetTickerClockColor(alert.Severity);
            string shortBadge = GetTickerBadgeLabel(alert.Severity);

            _lastLayoutAccent = accentColor;
            _lastLayoutClockColor = clockColor;

            if (_tickerTopAccentBar != null) _tickerTopAccentBar.Background = new SolidColorBrush(accentColor);
            if (_tickerBadgePoly != null) _tickerBadgePoly.Fill = new SolidColorBrush(accentColor);
            if (_lblTickerBadgeText != null) _lblTickerBadgeText.Text = shortBadge;
            UpdateAllLayoutClocks();
            RefreshWeatherIfDue(false);
            ApplyWeatherToTickerUi();
            StartTickerLiveDotPulse();

            _lblTickerText.Inlines.Clear();
            if (!string.IsNullOrEmpty(alert.Title)) {
                _lblTickerText.Inlines.Add(new System.Windows.Documents.Run(alert.Title) {
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White
                });
            }
            if (!string.IsNullOrEmpty(alert.Title) && !string.IsNullOrEmpty(alert.Message)) {
                _lblTickerText.Inlines.Add(new System.Windows.Documents.Run("   |   ") {
                    Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139))
                });
            }
            if (!string.IsNullOrEmpty(alert.Message)) {
                _lblTickerText.Inlines.Add(new System.Windows.Documents.Run(alert.Message) {
                    Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240))
                });
            }

            string qrUrl = QrCodeGenerator.NormalizeUrlForQr(alert.QrUrl, alert.Title);
            string primaryTitle = !string.IsNullOrEmpty(alert.Title) ? alert.Title : shortBadge;
            string secondaryDesc = !string.IsNullOrEmpty(alert.Message) ? alert.Message : string.Empty;

            ApplyScreenLayoutVisuals(accentColor, clockColor, shortBadge, primaryTitle, secondaryDesc, qrUrl, "QR DO AVISO", "ACESSE\nO LINK", true, false);
        }

        private void ShowTickerRssVisual(RssHeadline headline) {
            if (_tickerAlertOverlay == null || _lblTickerText == null || headline == null) return;
            _tickerShowingRss = true;
            Color accentColor = Color.FromRgb(15, 118, 110); // #0F766E teal/slate
            Color clockColor = Color.FromRgb(153, 246, 228); // #99F6E4
            string feedBadge = "NOTÍCIAS";

            _lastLayoutAccent = accentColor;
            _lastLayoutClockColor = clockColor;

            if (_tickerTopAccentBar != null) _tickerTopAccentBar.Background = new SolidColorBrush(accentColor);
            if (_tickerBadgePoly != null) _tickerBadgePoly.Fill = new SolidColorBrush(accentColor);
            if (_lblTickerBadgeText != null) _lblTickerBadgeText.Text = feedBadge;
            UpdateAllLayoutClocks();
            RefreshWeatherIfDue(false);
            ApplyWeatherToTickerUi();
            StartTickerLiveDotPulse();

            _lblTickerText.Inlines.Clear();
            _lblTickerText.Inlines.Add(new System.Windows.Documents.Run(headline.Title ?? string.Empty) {
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White
            });
            if (!string.IsNullOrWhiteSpace(headline.Description)) {
                _lblTickerText.Inlines.Add(new System.Windows.Documents.Run("   —   ") {
                    Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139))
                });
                _lblTickerText.Inlines.Add(new System.Windows.Documents.Run(headline.Description) {
                    FontWeight = FontWeights.Normal,
                    Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240))
                });
            }

            bool showRssQr = _config == null || _config.RssShowQrCode;
            string qrUrl = showRssQr ? QrCodeGenerator.NormalizeUrlForQr(headline.Link, headline.Title) : string.Empty;

            ApplyScreenLayoutVisuals(accentColor, clockColor, feedBadge, headline.Title ?? string.Empty, headline.Description ?? string.Empty, qrUrl, "QR DA NOTÍCIA", "LEIA A\nMATÉRIA", true, false);
        }

        private void StartTickerLiveDotPulse() {
            if (_tickerLiveDot == null) return;
            _tickerLiveDot.BeginAnimation(UIElement.OpacityProperty, null);
            var pulse = new DoubleAnimation(1.0, 0.35, new Duration(TimeSpan.FromMilliseconds(800))) {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            };
            _tickerLiveDot.BeginAnimation(UIElement.OpacityProperty, pulse);
        }

        private bool HasFreshRssHeadlines() {
            if (_config == null || !_config.RssEnabled) return false;
            var list = _rssHeadlines;
            if (list == null || list.Count == 0) return false;
            return (DateTime.UtcNow - list[0].FetchedAtUtc) <= RssFeedService.MaxStaleDuration;
        }

        private void ClearAlertVisualsOnUi() {
            if (_alertExpiryTimer != null) _alertExpiryTimer.Stop();
            if (_fullscreenAlertOverlay != null) _fullscreenAlertOverlay.Visibility = Visibility.Collapsed;
            if (_fullscreenQrCard != null) _fullscreenQrCard.Visibility = Visibility.Collapsed;
            if (_tickerQrCard != null) _tickerQrCard.Visibility = Visibility.Collapsed;
            if (_lblAlertCountdown != null) _lblAlertCountdown.Visibility = Visibility.Collapsed;
            RestoreAudioAfterFullscreenAlert();

            if (HasFreshRssHeadlines()) {
                _tickerShowingRss = true;
                _rssInterleaveCount = 0;
                _alertPassCount = 0;
                var list = _rssHeadlines;
                if (_rssHeadlineIndex >= list.Count) _rssHeadlineIndex = 0;
                ShowTickerRssVisual(list[_rssHeadlineIndex]);
            } else {
                _tickerShowingRss = false;
                if (_config != null && _config.LayoutAlwaysShowWeather) {
                    ShowIdleLayoutVisual();
                } else {
                    HideAllLayoutPanels();
                }
            }
            RefreshCachedStatus();
        }

        private static void UpdateQrVisual(Border card, Image img, string qrUrl, int targetPx) {
            if (card == null || img == null) return;
            string err;
            if (!string.IsNullOrWhiteSpace(qrUrl) && QrCodeGenerator.IsSupportedUrl(qrUrl, out err)) {
                var bmp = QrCodeGenerator.CreateBitmapSource(qrUrl.Trim(), targetPx);
                if (bmp != null) {
                    img.Source = bmp;
                    card.Visibility = Visibility.Visible;
                    return;
                }
            }
            img.Source = null;
            card.Visibility = Visibility.Collapsed;
        }

        private void RestoreAudioAfterFullscreenAlert() {
            if (_hasAlertMuteOverride) {
                _hasAlertMuteOverride = false;
                if (_media != null) {
                    _media.IsMuted = _config != null ? _config.Muted : _mutedBeforeAlert;
                }
            }
        }

        private void StartTickerMarqueeAnimation() {
            if (_tickerTransform == null || _lblTickerText == null || _tickerAlertOverlay == null) return;
            _lblTickerText.Measure(new Size(double.PositiveInfinity, 50));
            double textWidth = Math.Max(200.0, _lblTickerText.DesiredSize.Width);
            double hostWidth = (_tickerCanvas != null && _tickerCanvas.ActualWidth > 0)
                ? _tickerCanvas.ActualWidth
                : ((ActualWidth > 0 ? ActualWidth : SystemParameters.PrimaryScreenWidth) - 240.0);
            if (double.IsNaN(hostWidth) || hostWidth <= 100) hostWidth = 960.0;

            string spdCfg = (_config != null && !string.IsNullOrWhiteSpace(_config.TickerSpeed))
                ? _config.TickerSpeed.Trim().ToLowerInvariant()
                : "normal";
            double pxPerSec = spdCfg == "slow" ? 75.0 : (spdCfg == "fast" ? 170.0 : 115.0);
            double distance = hostWidth + textWidth;
            double durationSec = Math.Max(4.0, distance / pxPerSec);

            bool shouldCycle;
            EmergencyAlertRequest curAlert;
            lock (_alertLock) { curAlert = _activeAlert; }
            bool isCritical = curAlert != null && string.Equals(curAlert.Severity, "critical", StringComparison.OrdinalIgnoreCase);
            shouldCycle = !isCritical && HasFreshRssHeadlines();

            _tickerTransform.BeginAnimation(TranslateTransform.XProperty, null);
            var anim = new DoubleAnimation(hostWidth, -textWidth, new Duration(TimeSpan.FromSeconds(durationSec)));
            if (shouldCycle) {
                anim.Completed += (s, ev) => OnTickerCycleCompleted();
            } else {
                anim.RepeatBehavior = RepeatBehavior.Forever;
            }
            _tickerTransform.BeginAnimation(TranslateTransform.XProperty, anim);
        }

        private void OnTickerCycleCompleted() {
            if (_isClosingOrClosed) return;
            bool tickerVis = _tickerAlertOverlay != null && _tickerAlertOverlay.Visibility == Visibility.Visible;
            bool expandedVis = _expandedBottomBar != null && _expandedBottomBar.Visibility == Visibility.Visible;
            if (!tickerVis && !expandedVis) return;
            EmergencyAlertRequest curAlert;
            lock (_alertLock) { curAlert = _activeAlert; }
            if (curAlert != null && string.Equals(curAlert.Mode, "fullscreen", StringComparison.OrdinalIgnoreCase)) return;
            if (curAlert != null && string.Equals(curAlert.Severity, "critical", StringComparison.OrdinalIgnoreCase)) {
                ShowTickerAlertVisual(curAlert);
                return;
            }

            if (!HasFreshRssHeadlines()) {
                if (curAlert != null) {
                    ShowTickerAlertVisual(curAlert);
                } else {
                    ClearAlertVisualsOnUi();
                }
                return;
            }

            var list = _rssHeadlines;
            if (curAlert == null) {
                _rssHeadlineIndex = (_rssHeadlineIndex + 1) % list.Count;
                ShowTickerRssVisual(list[_rssHeadlineIndex]);
                return;
            }

            int alertPassesTarget = _config != null ? Math.Max(1, Math.Min(10, _config.RssAlertPasses > 0 ? _config.RssAlertPasses : 1)) : 1;
            int rssPerCycleTarget = _config != null ? Math.Max(1, Math.Min(10, _config.RssHeadlinesPerCycle > 0 ? _config.RssHeadlinesPerCycle : 3)) : 3;

            // Intercalação configurável: N passagens do aviso -> M manchetes RSS
            if (!_tickerShowingRss) {
                _alertPassCount++;
                if (_alertPassCount < alertPassesTarget) {
                    ShowTickerAlertVisual(curAlert);
                } else {
                    _alertPassCount = 0;
                    _rssInterleaveCount = 1;
                    if (_rssHeadlineIndex >= list.Count) _rssHeadlineIndex = 0;
                    ShowTickerRssVisual(list[_rssHeadlineIndex]);
                }
            } else if (_rssInterleaveCount < rssPerCycleTarget) {
                _rssInterleaveCount++;
                _rssHeadlineIndex = (_rssHeadlineIndex + 1) % list.Count;
                ShowTickerRssVisual(list[_rssHeadlineIndex]);
            } else {
                _rssInterleaveCount = 0;
                _alertPassCount = 0;
                _rssHeadlineIndex = (_rssHeadlineIndex + 1) % list.Count;
                ShowTickerAlertVisual(curAlert);
            }
        }

        private void OnAlertExpiryTick() {
            DateTime expiresUtc;
            bool hasAlert;
            lock (_alertLock) {
                hasAlert = _activeAlert != null;
                expiresUtc = _alertExpiresUtc;
            }
            if (!hasAlert || expiresUtc == DateTime.MinValue) {
                if (_alertExpiryTimer != null) _alertExpiryTimer.Stop();
                return;
            }
            if (DateTime.UtcNow >= expiresUtc) {
                ClearEmergencyAlert();
                return;
            }
            if (_lblTickerClock != null && _tickerAlertOverlay != null && _tickerAlertOverlay.Visibility == Visibility.Visible) {
                _lblTickerClock.Text = DateTime.Now.ToString("HH:mm");
                if (_lblTickerDate != null) _lblTickerDate.Text = DateTime.Now.ToString("dd/MM");
                RefreshWeatherIfDue(false);
                ApplyWeatherToTickerUi();
            }
            UpdateAlertCountdownLabel();
        }

        private void UpdateAlertCountdownLabel() {
            if (_lblAlertCountdown == null) return;
            DateTime expiresUtc;
            lock (_alertLock) {
                expiresUtc = _alertExpiresUtc;
            }
            if (expiresUtc == DateTime.MinValue) {
                _lblAlertCountdown.Visibility = Visibility.Collapsed;
                return;
            }
            TimeSpan rem = expiresUtc - DateTime.UtcNow;
            if (rem.TotalSeconds <= 0) {
                _lblAlertCountdown.Visibility = Visibility.Collapsed;
                return;
            }
            int totalSec = (int)Math.Ceiling(rem.TotalSeconds);
            _lblAlertCountdown.Text = totalSec >= 60
                ? string.Format("Encerrando automaticamente em {0:D2}:{1:D2}", totalSec / 60, totalSec % 60)
                : string.Format("Encerrando automaticamente em {0}s", totalSec);
            _lblAlertCountdown.Visibility = Visibility.Visible;
        }

        private void PollScheduledAlerts() {
            if (_isClosingOrClosed) return;
            try {
                var due = ScheduledAlertStore.PopDueAlerts(DateTime.UtcNow);
                if (due != null && due.Count > 0) {
                    for (int i = 0; i < due.Count; i++) {
                        ShowEmergencyAlert(due[i]);
                    }
                }
            } catch { }
            try {
                RefreshRssIfDue(false);
                if (_tickerShowingRss && _tickerAlertOverlay != null && _tickerAlertOverlay.Visibility == Visibility.Visible) {
                    if (_lblTickerClock != null) _lblTickerClock.Text = DateTime.Now.ToString("HH:mm");
                    if (_lblTickerDate != null) _lblTickerDate.Text = DateTime.Now.ToString("dd/MM");
                    RefreshWeatherIfDue(false);
                    ApplyWeatherToTickerUi();
                }
            } catch { }
        }

        private static Color GetAlertBackgroundColor(string severity) {
            if (string.Equals(severity, "critical", StringComparison.OrdinalIgnoreCase)) {
                return Color.FromRgb(127, 29, 29); // #7F1D1D
            }
            if (string.Equals(severity, "warning", StringComparison.OrdinalIgnoreCase)) {
                return Color.FromRgb(120, 53, 15); // #78350F
            }
            return Color.FromRgb(11, 59, 102); // #0B3B66
        }

        private static string GetAlertSeverityLabel(string severity) {
            if (string.Equals(severity, "critical", StringComparison.OrdinalIgnoreCase)) return "EMERGÊNCIA";
            if (string.Equals(severity, "warning", StringComparison.OrdinalIgnoreCase)) return "ATENÇÃO";
            return "AVISO INFORMATIVO";
        }

        private static Color GetTickerAccentColor(string severity) {
            if (string.Equals(severity, "critical", StringComparison.OrdinalIgnoreCase)) return Color.FromRgb(220, 38, 38);
            if (string.Equals(severity, "warning", StringComparison.OrdinalIgnoreCase)) return Color.FromRgb(217, 119, 6);
            return Color.FromRgb(2, 132, 199);
        }

        public void RefreshWeatherAndTickerFromRemote() {
            Dispatcher.BeginInvoke(new Action(() => {
                RefreshWeatherIfDue(true);
                RefreshRssIfDue(true);
                ApplyWeatherToTickerUi();
                EmergencyAlertRequest curAlert;
                lock (_alertLock) { curAlert = _activeAlert; }
                if (curAlert == null) {
                    if (HasFreshRssHeadlines()) {
                        if (_rssHeadlineIndex >= _rssHeadlines.Count) _rssHeadlineIndex = 0;
                        ShowTickerRssVisual(_rssHeadlines[_rssHeadlineIndex]);
                    } else if (_config != null && _config.LayoutAlwaysShowWeather) {
                        ShowIdleLayoutVisual();
                    } else {
                        HideAllLayoutPanels();
                    }
                } else if (!string.Equals(curAlert.Mode, "fullscreen", StringComparison.OrdinalIgnoreCase)) {
                    RenderActiveAlertOnUi(curAlert);
                }
            }));
        }

        private void RefreshRssIfDue(bool force) {
            if (_config == null || !_config.RssEnabled || _config.RssFeeds == null || _config.RssFeeds.Count == 0) {
                if (_rssHeadlines.Count > 0) {
                    _rssHeadlines = new List<RssHeadline>();
                    if (_tickerShowingRss) {
                        Dispatcher.BeginInvoke(new Action(ClearAlertVisualsOnUi));
                    }
                }
                return;
            }
            int intervalMin = _config.RssRefreshMinutes >= 15 ? _config.RssRefreshMinutes : 30;
            if (!force && _lastRssFetchUtc != DateTime.MinValue && (DateTime.UtcNow - _lastRssFetchUtc).TotalMinutes < intervalMin) {
                return;
            }
            if (System.Threading.Interlocked.Exchange(ref _rssFetchInFlight, 1) != 0) return;
            _lastRssFetchUtc = DateTime.UtcNow;

            var feedsCopy = new List<RssFeedItem>(_config.RssFeeds);
            int maxItems = _config.RssMaxItemsPerFeed > 0 ? _config.RssMaxItemsPerFeed : 8;
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                try {
                    var fetched = RssFeedService.FetchAll(feedsCopy, maxItems);
                    if (fetched != null && fetched.Count > 0) {
                        _rssHeadlines = fetched;
                        Dispatcher.BeginInvoke(new Action(() => {
                            if (_isClosingOrClosed) return;
                            EmergencyAlertRequest curAlert;
                            lock (_alertLock) { curAlert = _activeAlert; }
                            bool anyRssPanelVisible = _tickerShowingRss && (
                                (_tickerAlertOverlay != null && _tickerAlertOverlay.Visibility == Visibility.Visible) ||
                                (_expandedBottomBar != null && _expandedBottomBar.Visibility == Visibility.Visible));
                            if (curAlert == null && (force || !anyRssPanelVisible)) {
                                _rssHeadlineIndex = 0;
                                ShowTickerRssVisual(_rssHeadlines[0]);
                            }
                        }));
                    }
                } catch {
                } finally {
                    System.Threading.Interlocked.Exchange(ref _rssFetchInFlight, 0);
                }
            });
        }

        private void ApplyWeatherToTickerUi() {
            if (_weatherChipPanel == null || _weatherDivider == null) return;
            bool enabled = _config != null && _config.WeatherEnabled != false;
            var w = enabled ? _cachedWeather : null;
            if (w == null || (DateTime.UtcNow - w.UpdatedAtUtc) > WeatherService.MaxStaleDuration) {
                _weatherChipPanel.Visibility = Visibility.Collapsed;
                _weatherDivider.Visibility = Visibility.Collapsed;
                ApplyWeatherToExtraLayouts(null);
                return;
            }
            if (!_lastRenderedWeatherKind.HasValue || _lastRenderedWeatherKind.Value != w.IconKind) {
                _lastRenderedWeatherKind = w.IconKind;
                BuildAnimatedMeteocon(_weatherIconHost, w.IconKind);
            }
            _lblWeatherTemp.Text = w.TemperatureC.ToString() + "°";
            if (_config != null && _config.WeatherShowCity && !string.IsNullOrWhiteSpace(w.CityName)) {
                _lblWeatherCity.Text = w.CityName;
                _lblWeatherCity.Visibility = Visibility.Visible;
            } else {
                _lblWeatherCity.Visibility = Visibility.Collapsed;
            }
            _weatherChipPanel.Visibility = Visibility.Visible;
            _weatherDivider.Visibility = Visibility.Visible;
            ApplyWeatherToExtraLayouts(w);
        }

        private string GetNormalizedScreenLayout() {
            return ScreenLayoutHelper.Normalize(_config != null ? _config.ScreenLayout : ScreenLayoutHelper.Compact);
        }

        private static string GetWeekdayShortPtBr(DateTime dt) {
            switch (dt.DayOfWeek) {
                case DayOfWeek.Sunday: return "DOM";
                case DayOfWeek.Monday: return "SEG";
                case DayOfWeek.Tuesday: return "TER";
                case DayOfWeek.Wednesday: return "QUA";
                case DayOfWeek.Thursday: return "QUI";
                case DayOfWeek.Friday: return "SEX";
                case DayOfWeek.Saturday: return "SÁB";
                default: return string.Empty;
            }
        }

        private void UpdateAllLayoutClocks() {
            DateTime now = DateTime.Now;
            string timeText = now.ToString("HH:mm");
            string dateShort = now.ToString("dd/MM");
            string dateFull = GetWeekdayShortPtBr(now) + " · " + dateShort;
            var clockBrush = new SolidColorBrush(_lastLayoutClockColor);

            if (_lblTickerClock != null) { _lblTickerClock.Text = timeText; _lblTickerClock.Foreground = clockBrush; }
            if (_lblTickerDate != null) { _lblTickerDate.Text = dateShort; }
            if (_lblSideClock != null) { _lblSideClock.Text = timeText; _lblSideClock.Foreground = clockBrush; }
            if (_lblSideDate != null) { _lblSideDate.Text = dateFull; }
            if (_lblTopClock != null) { _lblTopClock.Text = timeText; _lblTopClock.Foreground = clockBrush; }
            if (_lblTopDate != null) { _lblTopDate.Text = dateFull; }
        }

        private void HideAllLayoutPanels() {
            if (_mediaViewbox != null) _mediaViewbox.Stretch = Stretch.Uniform;
            if (_media != null) _media.Stretch = Stretch.Uniform;
            if (_expandedCycleTimer != null) _expandedCycleTimer.Stop();
            if (_tickerTransform != null) _tickerTransform.BeginAnimation(TranslateTransform.XProperty, null);
            if (_tickerLiveDot != null) _tickerLiveDot.BeginAnimation(UIElement.OpacityProperty, null);
            if (_topInfoBar != null) _topInfoBar.Visibility = Visibility.Collapsed;
            if (_sideInfoBar != null) _sideInfoBar.Visibility = Visibility.Collapsed;
            if (_tickerAlertOverlay != null) _tickerAlertOverlay.Visibility = Visibility.Collapsed;
            if (_expandedBottomBar != null) _expandedBottomBar.Visibility = Visibility.Collapsed;
            if (_sideQrCard != null) _sideQrCard.Visibility = Visibility.Collapsed;
            if (_expandedQrPanel != null) _expandedQrPanel.Visibility = Visibility.Collapsed;
            if (_tickerQrInlineWrap != null) _tickerQrInlineWrap.Visibility = Visibility.Collapsed;
        }

        private void ShowIdleLayoutVisual() {
            Color accent = Color.FromRgb(15, 118, 110);
            Color clockColor = Color.FromRgb(153, 246, 228);
            _lastLayoutAccent = accent;
            _lastLayoutClockColor = clockColor;
            string extra = (_config != null && !string.IsNullOrWhiteSpace(_config.LayoutExtraText)) ? _config.LayoutExtraText.Trim() : string.Empty;
            string city = (_cachedWeather != null && !string.IsNullOrWhiteSpace(_cachedWeather.CityName)) ? _cachedWeather.CityName : string.Empty;
            string title = extra.Length > 0 ? extra : (city.Length > 0 ? city : "INFORMAÇÕES");
            string desc = extra.Length > 0 && city.Length > 0 ? city : DateTime.Now.ToString("dd/MM/yyyy");

            UpdateAllLayoutClocks();
            RefreshWeatherIfDue(false);
            ApplyWeatherToTickerUi();

            if (_lblTickerText != null) {
                _lblTickerText.Inlines.Clear();
                _lblTickerText.Inlines.Add(new System.Windows.Documents.Run(title) {
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brushes.White
                });
            }
            if (_tickerTopAccentBar != null) _tickerTopAccentBar.Background = new SolidColorBrush(accent);
            if (_tickerBadgePoly != null) _tickerBadgePoly.Fill = new SolidColorBrush(accent);
            if (_lblTickerBadgeText != null) _lblTickerBadgeText.Text = "INFORMAÇÕES";

            ApplyScreenLayoutVisuals(accent, clockColor, "INFORMAÇÕES", title, desc, string.Empty, string.Empty, string.Empty, true, true);
        }

        private void ApplyScreenLayoutVisuals(
            Color accentColor,
            Color clockColor,
            string badgeLabel,
            string primaryTitle,
            string secondaryDesc,
            string qrUrl,
            string qrTitle,
            string qrCaption,
            bool hasAnyPanel,
            bool isIdleMode)
        {
            if (_isClosingOrClosed) return;
            if (!hasAnyPanel) {
                HideAllLayoutPanels();
                return;
            }

            string layout = GetNormalizedScreenLayout();
            string extra = (_config != null && !string.IsNullOrWhiteSpace(_config.LayoutExtraText)) ? _config.LayoutExtraText.Trim() : string.Empty;
            bool hasExtra = extra.Length > 0;
            bool hasQr = !string.IsNullOrWhiteSpace(qrUrl) && !isIdleMode;
            var accentBrush = new SolidColorBrush(accentColor);

            // Atualiza textos de Card Extra
            if (_lblSideExtraText != null) _lblSideExtraText.Text = extra;
            if (_sideExtraCard != null) _sideExtraCard.Visibility = hasExtra ? Visibility.Visible : Visibility.Collapsed;
            if (_lblTopExtraText != null) _lblTopExtraText.Text = extra;
            if (_topExtraPill != null) _topExtraPill.Visibility = hasExtra ? Visibility.Visible : Visibility.Collapsed;

            // Reset
            if (_expandedCycleTimer != null) _expandedCycleTimer.Stop();
            if (_topInfoBar != null) _topInfoBar.Visibility = Visibility.Collapsed;
            if (_sideInfoBar != null) _sideInfoBar.Visibility = Visibility.Collapsed;
            if (_tickerAlertOverlay != null) _tickerAlertOverlay.Visibility = Visibility.Collapsed;
            if (_expandedBottomBar != null) _expandedBottomBar.Visibility = Visibility.Collapsed;
            if (_sideQrCard != null) _sideQrCard.Visibility = Visibility.Collapsed;
            if (_expandedQrPanel != null) _expandedQrPanel.Visibility = Visibility.Collapsed;
            if (_tickerQrInlineWrap != null) _tickerQrInlineWrap.Visibility = Visibility.Collapsed;

            if (layout == ScreenLayoutHelper.LBarRight || layout == ScreenLayoutHelper.LBarLeft) {
                bool isLeft = layout == ScreenLayoutHelper.LBarLeft;
                if (_sideInfoBar != null) {
                    Grid.SetColumn(_sideInfoBar, isLeft ? 0 : 2);
                    _sideInfoBar.BorderThickness = isLeft ? new Thickness(0, 0, 2, 0) : new Thickness(2, 0, 0, 0);
                    _sideInfoBar.BorderBrush = accentBrush;
                    _sideInfoBar.Visibility = Visibility.Visible;
                }
                if (hasQr && _sideQrCard != null && _imgSideQr != null) {
                    if (_lblSideQrTitle != null) _lblSideQrTitle.Text = string.IsNullOrEmpty(qrTitle) ? "QR DA NOTÍCIA" : qrTitle;
                    if (_lblSideQrCaption != null) _lblSideQrCaption.Text = string.IsNullOrEmpty(qrCaption) ? "LEIA A MATÉRIA" : qrCaption.Replace("\n", " ");
                    UpdateQrVisual(_sideQrCard, _imgSideQr, qrUrl, 160);
                }
                if (!isIdleMode && _tickerAlertOverlay != null) {
                    if (_tickerBarGrid != null) _tickerBarGrid.Height = 50;
                    if (_tickerClockHost != null) _tickerClockHost.Visibility = Visibility.Collapsed;
                    if (_tickerCanvas != null) _tickerCanvas.Height = 50;
                    _tickerAlertOverlay.Visibility = Visibility.Visible;
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => {
                        if (!_isClosingOrClosed && _tickerAlertOverlay != null && _tickerAlertOverlay.Visibility == Visibility.Visible) {
                            StartTickerMarqueeAnimation();
                        }
                    }));
                }
            } else if (layout == ScreenLayoutHelper.TopBottom) {
                if (_topInfoBar != null) {
                    _topInfoBar.BorderBrush = accentBrush;
                    _topInfoBar.Visibility = Visibility.Visible;
                }
                if (!isIdleMode && _tickerAlertOverlay != null) {
                    if (_tickerBarGrid != null) _tickerBarGrid.Height = 56;
                    if (_tickerClockHost != null) _tickerClockHost.Visibility = Visibility.Collapsed;
                    if (_tickerCanvas != null) _tickerCanvas.Height = 56;
                    if (hasQr && _tickerQrInlineWrap != null && _tickerQrCard != null && _imgTickerQr != null) {
                        _imgTickerQr.Width = 44;
                        _imgTickerQr.Height = 44;
                        if (_lblTickerQrCaption != null) {
                            _lblTickerQrCaption.Text = string.IsNullOrEmpty(qrCaption) ? "LEIA A\nMATÉRIA" : qrCaption;
                            _lblTickerQrCaption.Visibility = Visibility.Visible;
                        }
                        UpdateQrVisual(_tickerQrCard, _imgTickerQr, qrUrl, 96);
                        _tickerQrInlineWrap.Visibility = _tickerQrCard.Visibility;
                    }
                    _tickerAlertOverlay.Visibility = Visibility.Visible;
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => {
                        if (!_isClosingOrClosed && _tickerAlertOverlay != null && _tickerAlertOverlay.Visibility == Visibility.Visible) {
                            StartTickerMarqueeAnimation();
                        }
                    }));
                }
            } else if (layout == ScreenLayoutHelper.BottomExpanded) {
                if (_expandedBottomBar != null) {
                    if (_expandedTopAccentBar != null) _expandedTopAccentBar.Background = accentBrush;
                    if (_expandedBadgeBox != null) _expandedBadgeBox.Background = accentBrush;
                    if (_lblExpandedBadgeText != null) _lblExpandedBadgeText.Text = badgeLabel;
                    if (_lblExpandedMeta != null) _lblExpandedMeta.Text = string.Format("Atualizado · {0} · {1}", DateTime.Now.ToString("HH:mm"), GetWeekdayShortPtBr(DateTime.Now) + " " + DateTime.Now.ToString("dd/MM"));
                    if (_lblExpandedTitle != null) _lblExpandedTitle.Text = primaryTitle ?? string.Empty;
                    if (_lblExpandedDesc != null) {
                        _lblExpandedDesc.Text = secondaryDesc ?? string.Empty;
                        _lblExpandedDesc.Visibility = string.IsNullOrWhiteSpace(secondaryDesc) ? Visibility.Collapsed : Visibility.Visible;
                    }
                    if (hasQr && _expandedQrPanel != null && _imgExpandedQr != null) {
                        if (_lblExpandedQrCaption != null) _lblExpandedQrCaption.Text = string.IsNullOrEmpty(qrCaption) ? "LEIA A\nMATÉRIA" : qrCaption;
                        UpdateQrVisual(_expandedQrPanel, _imgExpandedQr, qrUrl, 128);
                    }
                    _expandedBottomBar.Visibility = Visibility.Visible;

                    if (!isIdleMode && _expandedCycleTimer != null) {
                        EmergencyAlertRequest curAlert;
                        lock (_alertLock) { curAlert = _activeAlert; }
                        bool isCritical = curAlert != null && string.Equals(curAlert.Severity, "critical", StringComparison.OrdinalIgnoreCase);
                        if (!isCritical && HasFreshRssHeadlines()) {
                            string spdCfg = (_config != null && !string.IsNullOrWhiteSpace(_config.TickerSpeed)) ? _config.TickerSpeed.Trim().ToLowerInvariant() : "normal";
                            int sec = spdCfg == "slow" ? 14 : (spdCfg == "fast" ? 7 : 10);
                            _expandedCycleTimer.Interval = TimeSpan.FromSeconds(sec);
                            _expandedCycleTimer.Start();
                        }
                    }
                }
            } else {
                // Faixa Compacta (Broadcast Slim 36px + selo elevado 44px + UniformToFill sem bordas pretas)
                if (_mediaViewbox != null) _mediaViewbox.Stretch = Stretch.UniformToFill;
                if (_media != null) _media.Stretch = Stretch.UniformToFill;
                if (_tickerAlertOverlay != null) {
                    if (_tickerBarGrid != null) _tickerBarGrid.Height = 36;
                    if (_tickerClockHost != null) _tickerClockHost.Visibility = Visibility.Visible;
                    if (_tickerCanvas != null) _tickerCanvas.Height = 36;
                    if (hasQr && _tickerQrInlineWrap != null && _tickerQrCard != null && _imgTickerQr != null) {
                        _imgTickerQr.Width = 28;
                        _imgTickerQr.Height = 28;
                        if (_lblTickerQrCaption != null) _lblTickerQrCaption.Visibility = Visibility.Collapsed;
                        UpdateQrVisual(_tickerQrCard, _imgTickerQr, qrUrl, 88);
                        _tickerQrInlineWrap.Visibility = _tickerQrCard.Visibility;
                    }
                    _tickerAlertOverlay.Visibility = Visibility.Visible;
                    if (!isIdleMode) {
                        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => {
                            if (!_isClosingOrClosed && _tickerAlertOverlay != null && _tickerAlertOverlay.Visibility == Visibility.Visible) {
                                StartTickerMarqueeAnimation();
                            }
                        }));
                    }
                }
            }
        }

        private void ApplyWeatherToExtraLayouts(WeatherData w) {
            bool enabled = _config != null && _config.WeatherEnabled != false && w != null && (DateTime.UtcNow - w.UpdatedAtUtc) <= WeatherService.MaxStaleDuration;
            if (!enabled) {
                if (_sideWeatherCard != null) _sideWeatherCard.Visibility = Visibility.Collapsed;
                if (_topWeatherNowPanel != null) _topWeatherNowPanel.Visibility = Visibility.Collapsed;
                if (_topForecastPanel != null) _topForecastPanel.Visibility = Visibility.Collapsed;
                if (_expandedWeatherPanel != null) _expandedWeatherPanel.Visibility = Visibility.Collapsed;
                return;
            }

            // Sidebar
            if (_sideWeatherCard != null) {
                _sideWeatherCard.Visibility = Visibility.Visible;
                if (_lblSideCity != null) _lblSideCity.Text = w.CityName ?? string.Empty;
                if (_lblSideWeatherTemp != null) _lblSideWeatherTemp.Text = w.TemperatureC.ToString() + "°C";
                if (_lblSideWeatherCond != null) _lblSideWeatherCond.Text = w.ConditionLabel;
                if (_sideWeatherIconHost != null) BuildAnimatedMeteocon(_sideWeatherIconHost, w.IconKind);
                if (_sideForecastGrid != null) {
                    _sideForecastGrid.Children.Clear();
                    _sideForecastGrid.ColumnDefinitions.Clear();
                    var days = w.ForecastDays ?? new List<WeatherForecastDay>();
                    int count = Math.Min(3, days.Count);
                    for (int i = 0; i < count; i++) {
                        _sideForecastGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        var d = days[i];
                        var cell = new Border {
                            Background = new SolidColorBrush(Color.FromArgb(165, 30, 41, 59)),
                            BorderBrush = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(6),
                            Padding = new Thickness(2, 5, 2, 5),
                            Margin = new Thickness(i == 0 ? 0 : 3, 0, 0, 0)
                        };
                        var cs = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                        cs.Children.Add(new TextBlock { Text = d.DayLabel, FontSize = 9, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)), HorizontalAlignment = HorizontalAlignment.Center });
                        var iHost = new Grid { Width = 18, Height = 18, Margin = new Thickness(0, 2, 0, 2), HorizontalAlignment = HorizontalAlignment.Center };
                        BuildAnimatedMeteocon(iHost, d.IconKind);
                        cs.Children.Add(iHost);
                        var tBlock = new TextBlock { FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(248, 250, 252)), HorizontalAlignment = HorizontalAlignment.Center };
                        tBlock.Inlines.Add(new System.Windows.Documents.Run(d.MaxTempC + "° "));
                        tBlock.Inlines.Add(new System.Windows.Documents.Run(d.MinTempC + "°") { Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)), FontWeight = FontWeights.Medium });
                        cs.Children.Add(tBlock);
                        cell.Child = cs;
                        Grid.SetColumn(cell, i);
                        _sideForecastGrid.Children.Add(cell);
                    }
                }
            }

            // Top bar
            if (_topWeatherNowPanel != null) {
                _topWeatherNowPanel.Visibility = Visibility.Visible;
                if (_topWeatherIconHost != null) BuildAnimatedMeteocon(_topWeatherIconHost, w.IconKind);
                if (_lblTopWeatherTemp != null) _lblTopWeatherTemp.Text = w.TemperatureC + "°C";
                if (_lblTopWeatherCity != null) _lblTopWeatherCity.Text = w.CityName ?? string.Empty;
            }
            if (_topForecastPanel != null) {
                _topForecastPanel.Children.Clear();
                var days = w.ForecastDays ?? new List<WeatherForecastDay>();
                for (int i = 0; i < Math.Min(3, days.Count); i++) {
                    var d = days[i];
                    var pill = new Border {
                        Background = new SolidColorBrush(Color.FromArgb(165, 30, 41, 59)),
                        BorderBrush = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(5),
                        Padding = new Thickness(6, 2, 6, 2),
                        Margin = new Thickness(i == 0 ? 0 : 5, 0, 0, 0)
                    };
                    var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    sp.Children.Add(new TextBlock { Text = d.DayLabel, FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)), Margin = new Thickness(0, 0, 4, 0) });
                    var ih = new Grid { Width = 14, Height = 14, Margin = new Thickness(0, 0, 4, 0) };
                    BuildAnimatedMeteocon(ih, d.IconKind);
                    sp.Children.Add(ih);
                    var tb = new TextBlock { FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(248, 250, 252)) };
                    tb.Inlines.Add(new System.Windows.Documents.Run(d.MaxTempC + "°"));
                    tb.Inlines.Add(new System.Windows.Documents.Run("/" + d.MinTempC + "°") { Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)), FontWeight = FontWeights.Normal });
                    sp.Children.Add(tb);
                    pill.Child = sp;
                    _topForecastPanel.Children.Add(pill);
                }
                _topForecastPanel.Visibility = days.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            }

            // Expanded bottom bar
            if (_expandedWeatherPanel != null) {
                _expandedWeatherPanel.Visibility = Visibility.Visible;
                if (_expandedWeatherIconHost != null) BuildAnimatedMeteocon(_expandedWeatherIconHost, w.IconKind);
                if (_lblExpandedWeatherTemp != null) _lblExpandedWeatherTemp.Text = w.TemperatureC + "°C";
                if (_lblExpandedWeatherCity != null) _lblExpandedWeatherCity.Text = w.CityName ?? string.Empty;
                if (_expandedForecastPanel != null) {
                    _expandedForecastPanel.Children.Clear();
                    var days = w.ForecastDays ?? new List<WeatherForecastDay>();
                    for (int i = 0; i < Math.Min(3, days.Count); i++) {
                        var d = days[i];
                        var dayCard = new Border {
                            Background = new SolidColorBrush(Color.FromArgb(180, 30, 41, 59)),
                            BorderBrush = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(6),
                            Padding = new Thickness(6, 4, 6, 4),
                            MinWidth = 46,
                            Margin = new Thickness(i == 0 ? 0 : 5, 0, 0, 0)
                        };
                        var ds = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                        ds.Children.Add(new TextBlock { Text = d.DayLabel, FontSize = 8.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)), HorizontalAlignment = HorizontalAlignment.Center });
                        var ih = new Grid { Width = 16, Height = 16, Margin = new Thickness(0, 1, 0, 1), HorizontalAlignment = HorizontalAlignment.Center };
                        BuildAnimatedMeteocon(ih, d.IconKind);
                        ds.Children.Add(ih);
                        var tb = new TextBlock { FontSize = 8.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(248, 250, 252)), HorizontalAlignment = HorizontalAlignment.Center };
                        tb.Inlines.Add(new System.Windows.Documents.Run(d.MaxTempC + "°/" + d.MinTempC + "°"));
                        ds.Children.Add(tb);
                        dayCard.Child = ds;
                        _expandedForecastPanel.Children.Add(dayCard);
                    }
                }
            }
        }

        private void BuildTopInfoBar() {
            _topInfoBar = new Border {
                Height = 42,
                Background = new SolidColorBrush(Color.FromRgb(11, 17, 30)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(15, 118, 110)),
                BorderThickness = new Thickness(0, 0, 0, 2),
                Padding = new Thickness(14, 0, 14, 0),
                Visibility = Visibility.Collapsed
            };
            var dock = new DockPanel { LastChildFill = false };

            _topExtraPill = new Border {
                Background = new SolidColorBrush(Color.FromArgb(36, 20, 184, 166)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(115, 20, 184, 166)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 3, 10, 3),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            _lblTopExtraText = new TextBlock {
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(153, 246, 228)),
                MaxWidth = 360,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _topExtraPill.Child = _lblTopExtraText;
            DockPanel.SetDock(_topExtraPill, Dock.Left);
            dock.Children.Add(_topExtraPill);

            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(right, Dock.Right);

            _topWeatherNowPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            _topWeatherIconHost = new Grid { Width = 20, Height = 20, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            _topWeatherNowPanel.Children.Add(_topWeatherIconHost);
            _lblTopWeatherTemp = new TextBlock { FontSize = 13, FontWeight = FontWeights.ExtraBold, Foreground = new SolidColorBrush(Color.FromRgb(248, 250, 252)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0) };
            _topWeatherNowPanel.Children.Add(_lblTopWeatherTemp);
            _lblTopWeatherCity = new TextBlock { FontSize = 10, Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)), VerticalAlignment = VerticalAlignment.Center, MaxWidth = 110, TextTrimming = TextTrimming.CharacterEllipsis };
            _topWeatherNowPanel.Children.Add(_lblTopWeatherCity);
            right.Children.Add(_topWeatherNowPanel);

            _topForecastPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), Visibility = Visibility.Collapsed };
            right.Children.Add(_topForecastPanel);

            var clkDiv = new Border { Width = 1, Height = 20, Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)), Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            right.Children.Add(clkDiv);

            _lblTopClock = new TextBlock { Text = DateTime.Now.ToString("HH:mm"), FontSize = 15, FontWeight = FontWeights.ExtraBold, FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"), Foreground = new SolidColorBrush(Color.FromRgb(153, 246, 228)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            right.Children.Add(_lblTopClock);
            _lblTopDate = new TextBlock { Text = GetWeekdayShortPtBr(DateTime.Now) + " · " + DateTime.Now.ToString("dd/MM"), FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)), VerticalAlignment = VerticalAlignment.Center };
            right.Children.Add(_lblTopDate);

            dock.Children.Add(right);
            _topInfoBar.Child = dock;
        }

        private void BuildSideInfoBar() {
            _sideInfoBar = new Border {
                Width = 224,
                Background = new SolidColorBrush(Color.FromRgb(11, 17, 30)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(15, 118, 110)),
                BorderThickness = new Thickness(2, 0, 0, 0),
                Padding = new Thickness(10),
                Visibility = Visibility.Collapsed
            };
            var dock = new DockPanel();

            // Card Extra fixado na base
            _sideExtraCard = new Border {
                Background = new SolidColorBrush(Color.FromArgb(36, 15, 118, 110)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(105, 20, 184, 166)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(9, 8, 9, 8),
                Margin = new Thickness(0, 8, 0, 0),
                Visibility = Visibility.Collapsed
            };
            var es = new StackPanel();
            es.Children.Add(new TextBlock { Text = "INFORMAÇÃO", FontSize = 8.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)), Margin = new Thickness(0, 0, 0, 3) });
            _lblSideExtraText = new TextBlock { FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)), TextWrapping = TextWrapping.Wrap };
            es.Children.Add(_lblSideExtraText);
            _sideExtraCard.Child = es;
            DockPanel.SetDock(_sideExtraCard, Dock.Bottom);
            dock.Children.Add(_sideExtraCard);

            var topStack = new StackPanel();

            // Relógio Hero
            var clockCard = new Border {
                Background = new SolidColorBrush(Color.FromArgb(224, 15, 23, 42)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(9, 8, 9, 8),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var clkDock = new DockPanel();
            _lblSideClock = new TextBlock { Text = DateTime.Now.ToString("HH:mm"), FontSize = 23, FontWeight = FontWeights.ExtraBold, FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"), Foreground = new SolidColorBrush(Color.FromRgb(153, 246, 228)) };
            DockPanel.SetDock(_lblSideClock, Dock.Left);
            clkDock.Children.Add(_lblSideClock);
            _lblSideDate = new TextBlock { Text = GetWeekdayShortPtBr(DateTime.Now) + " · " + DateTime.Now.ToString("dd/MM"), FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 0, 2) };
            clkDock.Children.Add(_lblSideDate);
            clockCard.Child = clkDock;
            topStack.Children.Add(clockCard);

            // Clima & 3 Dias
            _sideWeatherCard = new Border {
                Background = new SolidColorBrush(Color.FromArgb(224, 15, 23, 42)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(9, 8, 9, 8),
                Margin = new Thickness(0, 0, 0, 8),
                Visibility = Visibility.Collapsed
            };
            var ws = new StackPanel();
            var wHead = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            wHead.Children.Add(new TextBlock { Text = "CLIMA & 3 DIAS", FontSize = 8.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)) });
            _lblSideCity = new TextBlock { FontSize = 8.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(153, 246, 228)), HorizontalAlignment = HorizontalAlignment.Right, MaxWidth = 96, TextTrimming = TextTrimming.CharacterEllipsis };
            DockPanel.SetDock(_lblSideCity, Dock.Right);
            wHead.Children.Add(_lblSideCity);
            ws.Children.Add(wHead);

            var wNow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 7) };
            _sideWeatherIconHost = new Grid { Width = 32, Height = 32, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            wNow.Children.Add(_sideWeatherIconHost);
            var wTxt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _lblSideWeatherTemp = new TextBlock { FontSize = 21, FontWeight = FontWeights.ExtraBold, Foreground = new SolidColorBrush(Color.FromRgb(248, 250, 252)), LineHeight = 22, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
            wTxt.Children.Add(_lblSideWeatherTemp);
            _lblSideWeatherCond = new TextBlock { FontSize = 9.5, Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)) };
            wTxt.Children.Add(_lblSideWeatherCond);
            wNow.Children.Add(wTxt);
            ws.Children.Add(wNow);

            _sideForecastGrid = new Grid();
            ws.Children.Add(_sideForecastGrid);
            _sideWeatherCard.Child = ws;
            topStack.Children.Add(_sideWeatherCard);

            // QR da Notícia / Aviso
            _sideQrCard = new Border {
                Background = new SolidColorBrush(Color.FromArgb(224, 15, 23, 42)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(120, 20, 184, 166)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(9, 8, 9, 8),
                Visibility = Visibility.Collapsed
            };
            var qrs = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            _lblSideQrTitle = new TextBlock { Text = "QR DA NOTÍCIA", FontSize = 8.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 5) };
            qrs.Children.Add(_lblSideQrTitle);
            var qrWhiteBox = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(6), Padding = new Thickness(5), HorizontalAlignment = HorizontalAlignment.Center };
            _imgSideQr = new Image { Width = 102, Height = 102, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(_imgSideQr, BitmapScalingMode.NearestNeighbor);
            qrWhiteBox.Child = _imgSideQr;
            qrs.Children.Add(qrWhiteBox);
            _lblSideQrCaption = new TextBlock { Text = "LEIA A MATÉRIA", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(153, 246, 228)), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 1) };
            qrs.Children.Add(_lblSideQrCaption);
            qrs.Children.Add(new TextBlock { Text = "Aponte a câmera do celular", FontSize = 8.5, Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)), HorizontalAlignment = HorizontalAlignment.Center });
            _sideQrCard.Child = qrs;
            topStack.Children.Add(_sideQrCard);

            dock.Children.Add(topStack);
            _sideInfoBar.Child = dock;
        }

        private void BuildExpandedBottomBar() {
            _expandedBottomBar = new Border {
                Background = new SolidColorBrush(Color.FromRgb(11, 17, 30)),
                Visibility = Visibility.Collapsed
            };
            var root = new StackPanel { Orientation = Orientation.Vertical };
            _expandedTopAccentBar = new Border { Height = 3, Background = new SolidColorBrush(Color.FromRgb(15, 118, 110)) };
            root.Children.Add(_expandedTopAccentBar);

            var grid = new Grid { Height = 91 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Left: badge + meta + 2 lines
            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 6, 14, 6) };
            var metaRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
            _expandedBadgeBox = new Border { Background = new SolidColorBrush(Color.FromRgb(15, 118, 110)), CornerRadius = new CornerRadius(4), Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(0, 0, 8, 0) };
            _lblExpandedBadgeText = new TextBlock { Text = "NOTÍCIAS", FontSize = 9.5, FontWeight = FontWeights.ExtraBold, Foreground = Brushes.White };
            _expandedBadgeBox.Child = _lblExpandedBadgeText;
            metaRow.Children.Add(_expandedBadgeBox);
            _lblExpandedMeta = new TextBlock { FontSize = 10, Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)), VerticalAlignment = VerticalAlignment.Center };
            metaRow.Children.Add(_lblExpandedMeta);
            left.Children.Add(metaRow);

            _lblExpandedTitle = new TextBlock { FontSize = 14.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(248, 250, 252)), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 2) };
            left.Children.Add(_lblExpandedTitle);
            _lblExpandedDesc = new TextBlock { FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(203, 213, 225)), TextTrimming = TextTrimming.CharacterEllipsis };
            left.Children.Add(_lblExpandedDesc);
            Grid.SetColumn(left, 0);
            grid.Children.Add(left);

            // Middle: Weather + 3 days
            _expandedWeatherPanel = new StackPanel {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Stretch,
                Background = new SolidColorBrush(Color.FromArgb(140, 15, 23, 42)),
                Margin = new Thickness(0),
                Visibility = Visibility.Collapsed
            };
            var wBorder = new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(30, 41, 59)), BorderThickness = new Thickness(1, 0, 0, 0), Padding = new Thickness(12, 0, 12, 0) };
            var wInner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _expandedWeatherIconHost = new Grid { Width = 26, Height = 26, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            wInner.Children.Add(_expandedWeatherIconHost);
            var wtStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            _lblExpandedWeatherTemp = new TextBlock { FontSize = 15, FontWeight = FontWeights.ExtraBold, Foreground = new SolidColorBrush(Color.FromRgb(248, 250, 252)) };
            wtStack.Children.Add(_lblExpandedWeatherTemp);
            _lblExpandedWeatherCity = new TextBlock { FontSize = 9.5, Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)), MaxWidth = 86, TextTrimming = TextTrimming.CharacterEllipsis };
            wtStack.Children.Add(_lblExpandedWeatherCity);
            wInner.Children.Add(wtStack);
            _expandedForecastPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            wInner.Children.Add(_expandedForecastPanel);
            wBorder.Child = wInner;
            _expandedWeatherPanel.Children.Add(wBorder);
            Grid.SetColumn(_expandedWeatherPanel, 1);
            grid.Children.Add(_expandedWeatherPanel);

            // Right: QR Code
            _expandedQrPanel = new Border {
                BorderBrush = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                BorderThickness = new Thickness(1, 0, 0, 0),
                Background = new SolidColorBrush(Color.FromArgb(224, 15, 23, 42)),
                Padding = new Thickness(12, 0, 14, 0),
                Visibility = Visibility.Collapsed
            };
            var qrRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var qrBox = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(5), Padding = new Thickness(3) };
            _imgExpandedQr = new Image { Width = 66, Height = 66, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(_imgExpandedQr, BitmapScalingMode.NearestNeighbor);
            qrBox.Child = _imgExpandedQr;
            qrRow.Children.Add(qrBox);
            _lblExpandedQrCaption = new TextBlock { Text = "LEIA A\nMATÉRIA", FontSize = 9, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(153, 246, 228)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), LineHeight = 11, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
            qrRow.Children.Add(_lblExpandedQrCaption);
            _expandedQrPanel.Child = qrRow;
            Grid.SetColumn(_expandedQrPanel, 2);
            grid.Children.Add(_expandedQrPanel);

            root.Children.Add(grid);
            _expandedBottomBar.Child = root;
        }

        private void RefreshWeatherIfDue(bool force) {
            if (_config == null || _config.WeatherEnabled == false) return;
            int intervalMin = _config.WeatherRefreshMinutes >= 15 ? _config.WeatherRefreshMinutes : 30;
            if (!force && _lastWeatherFetchUtc != DateTime.MinValue && (DateTime.UtcNow - _lastWeatherFetchUtc).TotalMinutes < intervalMin) {
                return;
            }
            if (System.Threading.Interlocked.Exchange(ref _weatherFetchInFlight, 1) != 0) return;
            _lastWeatherFetchUtc = DateTime.UtcNow;

            var cfgSnapshot = _config;
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                try {
                    double lat = cfgSnapshot.WeatherLat;
                    double lon = cfgSnapshot.WeatherLon;
                    string cityLabel = cfgSnapshot.WeatherCity ?? string.Empty;
                    bool isManual = string.Equals(cfgSnapshot.WeatherMode, "manual", StringComparison.OrdinalIgnoreCase);

                    if (isManual && !string.IsNullOrWhiteSpace(cityLabel)) {
                        if (Math.Abs(lat) < 0.0001 && Math.Abs(lon) < 0.0001) {
                            double rLat, rLon;
                            string rName;
                            if (WeatherService.TryResolveCity(cityLabel, out rLat, out rLon, out rName)) {
                                lat = rLat; lon = rLon; cityLabel = rName;
                                cfgSnapshot.WeatherLat = lat;
                                cfgSnapshot.WeatherLon = lon;
                                cfgSnapshot.WeatherCity = cityLabel;
                                cfgSnapshot.Save();
                            }
                        }
                    } else if (Math.Abs(lat) < 0.0001 && Math.Abs(lon) < 0.0001) {
                        double iLat, iLon;
                        string iCity;
                        if (WeatherService.TryResolveByIp(out iLat, out iLon, out iCity)) {
                            lat = iLat; lon = iLon; cityLabel = iCity;
                            cfgSnapshot.WeatherLat = lat;
                            cfgSnapshot.WeatherLon = lon;
                            if (string.IsNullOrWhiteSpace(cfgSnapshot.WeatherCity)) cfgSnapshot.WeatherCity = cityLabel;
                            cfgSnapshot.Save();
                        }
                    }

                    if (Math.Abs(lat) >= 0.0001 || Math.Abs(lon) >= 0.0001) {
                        var data = WeatherService.FetchCurrentWeather(lat, lon, cityLabel);
                        if (data != null) {
                            _cachedWeather = data;
                            Dispatcher.BeginInvoke(new Action(ApplyWeatherToTickerUi));
                        }
                    }
                } catch {
                } finally {
                    System.Threading.Interlocked.Exchange(ref _weatherFetchInFlight, 0);
                }
            });
        }

        private static void BuildAnimatedMeteocon(Grid host, WeatherIconKind kind) {
            if (host == null) return;
            host.Children.Clear();
            var canvas = new Canvas { Width = 24, Height = 24, ClipToBounds = false };
            var vb = new Viewbox { Width = 26, Height = 26, Stretch = Stretch.Uniform, Child = canvas };
            host.Children.Add(vb);

            switch (kind) {
                case WeatherIconKind.Sun: {
                    var glow = new System.Windows.Shapes.Ellipse {
                        Width = 22, Height = 22,
                        Fill = new RadialGradientBrush(Color.FromArgb(140, 253, 224, 71), Color.FromArgb(0, 245, 158, 11))
                    };
                    Canvas.SetLeft(glow, 1); Canvas.SetTop(glow, 1);
                    canvas.Children.Add(glow);

                    var raysCanvas = new Canvas { Width = 24, Height = 24 };
                    var rot = new RotateTransform(0, 12, 12);
                    raysCanvas.RenderTransform = rot;
                    for (int i = 0; i < 8; i++) {
                        double rad = i * Math.PI / 4.0;
                        var line = new System.Windows.Shapes.Line {
                            X1 = 12 + Math.Cos(rad) * 7.2, Y1 = 12 + Math.Sin(rad) * 7.2,
                            X2 = 12 + Math.Cos(rad) * 10.6, Y2 = 12 + Math.Sin(rad) * 10.6,
                            Stroke = new SolidColorBrush(Color.FromRgb(251, 191, 36)),
                            StrokeThickness = 2.0,
                            StrokeStartLineCap = PenLineCap.Round,
                            StrokeEndLineCap = PenLineCap.Round
                        };
                        raysCanvas.Children.Add(line);
                    }
                    rot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(12)) { RepeatBehavior = RepeatBehavior.Forever });
                    canvas.Children.Add(raysCanvas);

                    var core = new System.Windows.Shapes.Ellipse {
                        Width = 10.5, Height = 10.5,
                        Fill = new LinearGradientBrush(Color.FromRgb(254, 240, 138), Color.FromRgb(245, 158, 11), 45),
                        Stroke = new SolidColorBrush(Color.FromRgb(217, 119, 6)),
                        StrokeThickness = 1.0
                    };
                    Canvas.SetLeft(core, 6.75); Canvas.SetTop(core, 6.75);
                    canvas.Children.Add(core);
                    break;
                }
                case WeatherIconKind.Moon: {
                    var group = new Canvas { Width = 24, Height = 24 };
                    var rot = new RotateTransform(-6, 11, 12);
                    group.RenderTransform = rot;
                    var moon = new System.Windows.Shapes.Path {
                        Data = Geometry.Parse("M19.5,14 A7.5,7.5 0 1,1 10.5,4 A6.2,6.2 0 0,0 19.5,14 Z"),
                        Fill = new LinearGradientBrush(Color.FromRgb(219, 234, 254), Color.FromRgb(96, 165, 250), 60),
                        Stroke = new SolidColorBrush(Color.FromRgb(59, 130, 246)),
                        StrokeThickness = 0.8
                    };
                    group.Children.Add(moon);
                    rot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(-6, 6, TimeSpan.FromSeconds(3.2)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
                    canvas.Children.Add(group);

                    var star = new System.Windows.Shapes.Ellipse { Width = 3, Height = 3, Fill = new SolidColorBrush(Color.FromRgb(254, 240, 138)) };
                    Canvas.SetLeft(star, 17.5); Canvas.SetTop(star, 4.5);
                    star.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.25, 1.0, TimeSpan.FromSeconds(1.0)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
                    canvas.Children.Add(star);
                    break;
                }
                case WeatherIconKind.Cloud: {
                    var back = new System.Windows.Shapes.Path {
                        Data = Geometry.Parse("M18,14 L10,14 A3,3 0 0,1 10,8 A4,4 0 0,1 17.2,8.8 A2.7,2.7 0 0,1 18,14 Z"),
                        Fill = new LinearGradientBrush(Color.FromRgb(203, 213, 225), Color.FromRgb(148, 163, 184), 90)
                    };
                    var backTx = new TranslateTransform();
                    back.RenderTransform = backTx;
                    backTx.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-1.0, 1.0, TimeSpan.FromSeconds(3.0)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
                    canvas.Children.Add(back);

                    var front = new System.Windows.Shapes.Path {
                        Data = Geometry.Parse("M18.5,19 L6,19 A3.8,3.8 0 0,1 5.8,11.4 A4.8,4.8 0 0,1 15,12.2 A3.4,3.4 0 0,1 18.5,19 Z"),
                        Fill = new LinearGradientBrush(Color.FromRgb(255, 255, 255), Color.FromRgb(203, 213, 225), 90)
                    };
                    var frontTx = new TranslateTransform();
                    front.RenderTransform = frontTx;
                    frontTx.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(1.2, -1.2, TimeSpan.FromSeconds(2.6)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
                    canvas.Children.Add(front);
                    break;
                }
                case WeatherIconKind.Fog: {
                    var cloud = new System.Windows.Shapes.Path {
                        Data = Geometry.Parse("M18,13 L6.5,13 A3.3,3.3 0 0,1 6.3,6.4 A4.2,4.2 0 0,1 14.8,7.2 A2.9,2.9 0 0,1 18,13 Z"),
                        Fill = new LinearGradientBrush(Color.FromRgb(226, 232, 240), Color.FromRgb(148, 163, 184), 90)
                    };
                    canvas.Children.Add(cloud);
                    double[] ys = { 16.0, 19.0, 22.0 };
                    Color[] cols = { Color.FromRgb(203, 213, 225), Color.FromRgb(148, 163, 184), Color.FromRgb(100, 116, 139) };
                    for (int i = 0; i < 3; i++) {
                        var ln = new System.Windows.Shapes.Line {
                            X1 = 4 + (i % 2), Y1 = ys[i], X2 = 20 - (i % 2), Y2 = ys[i],
                            Stroke = new SolidColorBrush(cols[i]), StrokeThickness = 1.9,
                            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
                        };
                        var tx = new TranslateTransform();
                        ln.RenderTransform = tx;
                        tx.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(i % 2 == 0 ? -1.4 : 1.4, i % 2 == 0 ? 1.4 : -1.4, TimeSpan.FromSeconds(2.2)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
                        canvas.Children.Add(ln);
                    }
                    break;
                }
                case WeatherIconKind.Rain: {
                    double[] xs = { 7.5, 12.2, 16.8 };
                    for (int i = 0; i < 3; i++) {
                        var drop = new System.Windows.Shapes.Line {
                            X1 = xs[i], Y1 = 13.5, X2 = xs[i] - 1.2, Y2 = 17.5,
                            Stroke = new SolidColorBrush(Color.FromRgb(56, 189, 248)), StrokeThickness = 2.0,
                            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
                        };
                        var ty = new TranslateTransform();
                        drop.RenderTransform = ty;
                        var begin = TimeSpan.FromMilliseconds(i * 330);
                        ty.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 5.5, TimeSpan.FromSeconds(1.0)) { BeginTime = begin, RepeatBehavior = RepeatBehavior.Forever });
                        drop.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, 0.1, TimeSpan.FromSeconds(1.0)) { BeginTime = begin, RepeatBehavior = RepeatBehavior.Forever });
                        canvas.Children.Add(drop);
                    }
                    var cloud = new System.Windows.Shapes.Path {
                        Data = Geometry.Parse("M19,14 L5.8,14 A3.8,3.8 0 0,1 5.6,6.4 A4.8,4.8 0 0,1 15.2,7.2 A3.4,3.4 0 0,1 19,14 Z"),
                        Fill = new LinearGradientBrush(Color.FromRgb(226, 232, 240), Color.FromRgb(100, 116, 139), 90)
                    };
                    canvas.Children.Add(cloud);
                    break;
                }
                case WeatherIconKind.Storm: {
                    var bolt = new System.Windows.Shapes.Path {
                        Data = Geometry.Parse("M13.5,11.5 L9.2,17.5 L12.4,17.5 L10.2,23 L15.4,15.8 L12.2,15.8 Z"),
                        Fill = new LinearGradientBrush(Color.FromRgb(254, 240, 138), Color.FromRgb(245, 158, 11), 90)
                    };
                    bolt.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.25, 1.0, TimeSpan.FromSeconds(0.55)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
                    canvas.Children.Add(bolt);

                    var cloud = new System.Windows.Shapes.Path {
                        Data = Geometry.Parse("M19,13.5 L5.8,13.5 A3.8,3.8 0 0,1 5.6,5.9 A4.8,4.8 0 0,1 15.2,6.7 A3.4,3.4 0 0,1 19,13.5 Z"),
                        Fill = new LinearGradientBrush(Color.FromRgb(148, 163, 184), Color.FromRgb(71, 85, 105), 90)
                    };
                    canvas.Children.Add(cloud);
                    break;
                }
            }
        }

        private static Color GetTickerClockColor(string severity) {
            if (string.Equals(severity, "critical", StringComparison.OrdinalIgnoreCase)) return Color.FromRgb(254, 202, 202);
            if (string.Equals(severity, "warning", StringComparison.OrdinalIgnoreCase)) return Color.FromRgb(253, 230, 138);
            return Color.FromRgb(125, 211, 252);
        }

        private static string GetTickerBadgeLabel(string severity) {
            if (string.Equals(severity, "critical", StringComparison.OrdinalIgnoreCase)) return "URGENTE";
            if (string.Equals(severity, "warning", StringComparison.OrdinalIgnoreCase)) return "AVISO";
            return "INFORMATIVO";
        }
    }
}
