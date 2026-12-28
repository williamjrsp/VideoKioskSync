using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

namespace VideoKioskSync.Client
{
    public class MainWindow : Window
    {
        private ClientConfig _config;
        private SyncApiClient _api;
        private DispatcherTimer _telemetryTimer;
        private DispatcherTimer _availabilityTimer;
        private DispatcherTimer _playbackUiTimer;
        private DispatcherTimer _sessionCountdownTimer;
        private double _syncedPositionSeconds;
        private double _syncedDurationSeconds;
        private DateTime _syncedAtUtc = DateTime.MinValue;
        private int _sessionSyncedRemainingSec;
        private DateTime _sessionSyncedAtUtc = DateTime.MinValue;
        private int _sessionSyncedQueuePos;
        private int _sessionSyncedConnectedCount;
        private int _sessionSyncedMaxConn;
        private int _sessionSyncedPriorityGraceSec;
        private int _lastRenderedSessionSec = -1;
        private int _lastRenderedGraceSec = -1;
        private double _lastStatusRttSeconds;
        private bool _isCheckingAvailability;
        private DateTime _lastOfflineDiscoveryUtc = DateTime.MinValue;
        private readonly object _totemAvailabilityLock = new object();
        private readonly System.Collections.Generic.Dictionary<string, bool> _totemAvailability =
            new System.Collections.Generic.Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private readonly System.Collections.Generic.Dictionary<string, string> _totemKnownVersions =
            new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly System.Collections.Generic.Dictionary<string, string> _totemKnownPlatforms =
            new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // UI Controls - Header & Banners
        private TextBlock _lblTotemTitle;
        private Button _btnTitleMax;
        private Button _btnRenameOperator;
        private Border _connectedPlayerBadge;
        private Button _btnConnect;
        private Button _btnPair;
        private Button _btnReleaseControl;
        private Button _btnUnpair;
        private Button _btnFixedPassword;
        private Button _btnSettings;
        private Button _btnFooterFirewallPending;
        private bool _isFirewallPending;
        private bool _isSettingsViewOpen;
        private Button _btnUpdatePlayers;
        private bool _isUpdatingPlayers;
        private StackPanel _operatorPanel;
        private Grid _mainContentView;
        private Grid _settingsView;
        private StackPanel _settingsContentHost;
        private string _activeSettingsTab = "Geral";
        private bool _oneMinuteReminderShownForSession;
        private bool _renewalPromptShownForSession;
        private string _currentTotemFolder;
        private bool _isRefreshingFiles;
        private Border _inlineAlertBanner;
        private TextBlock _lblInlineAlert;
        private DispatcherTimer _inlineAlertTimer;
        private Border _statusBadge;
        private TextBlock _lblTotemSubtitle;
        private Grid _inlineOfflineStatusPanel;
        private Border _offlineBanner;
        private TextBlock _lblOfflineBannerText;
        private Border _observerBanner;
        private TextBlock _lblObserverBannerText;

        // UI Controls - Now Playing Card
        private TextBlock _lblNowPlaying;
        private TextBlock _lblTimeProgress;
        private ProgressBar _pbPlayback;
        private Button _btnPrev;
        private Button _btnPlayPause;
        private Button _btnStop;
        private Button _btnNext;
        private Button _btnMute;
        private Button _btnCloseKiosk;
        private Button _btnRestartPlayer;
        private Button _btnQuickRssToggle;
        private bool _activePlayerRssEnabled;
        private bool _isTogglingQuickRss;
        private bool _quickRssSyncedForConnection;
        private Button _btnAlertCenter;
        private bool _isKioskOpen;
        private bool? _lastRemoteKioskOpenState;
        private Border _badgePlaying;
        private TextBlock _lblSessionInfo;
        private TextBlock _lblOperatorFooter;
        private UpdateFooterBadge _updateFooterBadge;
        private UpdateManager _updateManager;
        private Grid _footerNoticeHost;
        private StackPanel _footerNoticeIconHost;
        private TextBlock _footerNoticeText;
        private StackPanel _footerNoticeButtons;
        private bool _inlineAlertActive;
        private string _inlineAlertText = string.Empty;
        private bool _inlineAlertIsWarning;
        private bool _inlineAlertIsSuccess;
        private bool _observerBannerActive;
        private bool _peerUpdateBannerActive;
        private string _peerUpdateMessage = string.Empty;
        private string _peerUpdateActionLabel = "Atualizar agora";
        private bool _peerUpdateActionEnabled = true;

        // UI Controls - Folder & Files Card
        private TextBlock _lblCurrentFolder;
        private Button _btnChangeFolder;
        private Button _btnRemoteImageDurations;
        private ListBox _lstFiles;
        private Border _filesPagerBar;
        private Button _btnFilesPagePrev;
        private Button _btnFilesPageNext;
        private TextBlock _lblFilesPageInfo;
        private int _filesCurrentPage = 0;
        private const int FilesPageSize = 7;
        private FolderResponse _lastFolderResponse;
        private Button _btnPlaySelected;
        private Button _btnDeleteSelected;

        // UI Controls - Totems Playlist & Upload Card
        private readonly System.Collections.Generic.HashSet<string> _selectedGroupFilters =
            new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private WrapPanel _groupFilterPanel;
        private Border _batchCommandBar;
        private TextBlock _lblBatchCount;
        private ListBox _lstTotemsPlaylist;
        private Border _totemsPagerBar;
        private Button _btnTotemsPagePrev;
        private Button _btnTotemsPageNext;
        private TextBlock _lblTotemsPageInfo;
        private int _totemsCurrentPage = 0;
        private const int TotemsPageSize = 5;
        private readonly System.Collections.Generic.HashSet<string> _checkedTotemKeys =
            new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool _hasInitializedCheckedTotems;
        private readonly System.Collections.Generic.List<CheckBox> _totemTargetCheckboxes = new System.Collections.Generic.List<CheckBox>();
        private string _highlightedTotemKey;
        private bool _isUpdatingTotemPlaylist;
        private Button _btnSearchNetwork;
        private StackPanel _networkDiscoveryPanel;
        private StackPanel _networkDiscoveryList;
        private TextBlock _lblNetworkDiscoveryStatus;
        private bool _isScanningNetwork;
        private System.Collections.Generic.List<DiscoveredTotem> _lastDiscoveredTotems;
        private bool _showNetworkDiscovery;
        private TextBlock _lblSelectedUploadFile;
        private readonly System.Collections.Generic.List<string> _uploadFilePaths =
            new System.Collections.Generic.List<string>();
        private readonly System.Collections.Generic.Dictionary<string, int> _uploadImageDurations =
            new System.Collections.Generic.Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private StackPanel _uploadImageDurationsPanel;
        private Button _btnToggleAllTargets;
        private CheckBox _chkPlayImmediately;
        private CheckBox _chkOverwrite;
        private Button _btnPreviewUpload;
        private Button _btnCancelUploadSelection;
        private Button _btnUpload;
        private Style _uploadAccentStyle;
        private Style _uploadDangerStyle;
        private System.Threading.CancellationTokenSource _uploadCts;
        private System.Threading.CancellationTokenSource _connectCts;
        private System.Threading.CancellationTokenSource _closingCts = new System.Threading.CancellationTokenSource();
        private int _connectionGeneration;
        private Action<string> _apiSessionLostHandler;
        private bool _playImmediatelyChecked = true;
        private bool _overwriteChecked = true;
        private double _lastUploadProgress;
        private string _lastUploadStatusText = "";
        private string _lastUploadStatusTooltip;
        private int _lastUploadStatusKind; // 0=neutral, 1=warning, 2=success, 3=error
        private bool? _lastUiIsPlaying;
        private bool? _lastUiIsMuted;
        private string _lastUiStartupMode;
        private bool? _lastUiRenewalBtnState;
        private readonly object _previewCacheLock = new object();
        private readonly System.Collections.Generic.HashSet<string> _sessionPreviewCacheFiles =
            new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private ProgressBar _pbUpload;
        private TextBlock _lblUploadStatus;
        private sealed class TotemUploadState
        {
            public string BadgeText;
            public string DetailMessage;
            public bool IsError;
            public bool IsRetrying;
            public bool IsSuccess;
            public DateTime? ExpiresAtUtc;
        }
        private readonly System.Collections.Generic.Dictionary<string, TotemUploadState> _totemUploadStates =
            new System.Collections.Generic.Dictionary<string, TotemUploadState>(StringComparer.OrdinalIgnoreCase);
        private readonly object _totemUploadStatesLock = new object();
        private sealed class TotemRowNotice
        {
            public string Text;
            public bool IsDanger;
            public DateTime ExpiresAtUtc;
        }
        private readonly System.Collections.Generic.Dictionary<string, TotemRowNotice> _totemRowNotices =
            new System.Collections.Generic.Dictionary<string, TotemRowNotice>(StringComparer.OrdinalIgnoreCase);
        private readonly object _totemRowNoticesLock = new object();
        private readonly System.Collections.Generic.HashSet<string> _revokedTotemKeys =
            new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private sealed class PendingBatchCommand
        {
            public string ActionType;
            public string Label;
            public bool BoolParam;
            public EmergencyAlertRequest AlertParam;
            public DateTime CreatedAtUtc;
        }

        private enum BatchExecResultKind
        {
            Success,
            Busy,
            Error
        }

        private sealed class BatchExecOutcome
        {
            public BatchExecResultKind Kind;
            public string Error;
        }

        private readonly object _pendingBatchLock = new object();
        private readonly System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<PendingBatchCommand>> _pendingBatchCommands =
            new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<PendingBatchCommand>>(StringComparer.OrdinalIgnoreCase);
        private readonly System.Collections.Generic.HashSet<string> _drainingPendingBatchKeys =
            new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private const int PendingBatchExpiryHours = 2;
        private bool _isRunningBatchCommand;

        // UI Controls - Remote Totem Config Card
        private RadioButton _radRemoteModeOff;
        private RadioButton _radRemoteModeKiosk;
        private RadioButton _radRemoteModeDesktop;
        private Border _badgeRemoteStartup;
        private Button _btnRemoteInfo;
        private RadioButton _radRemoteLoopPlaylist;
        private RadioButton _radRemoteLoopSingle;
        private int _remoteImageDurationSeconds = 10;
        private bool _isUpdatingConfigUi;
        private Button _btnViewScreenshot;
        private TextBlock _lblHealthTelemetry;
        private Border _remoteUpdateBanner;
        private TextBlock _lblRemoteUpdateBanner;
        private Button _btnApplyRemoteSelfUpdate;
        private Button _btnDismissRemoteSelfUpdate;
        private string _availableRemoteUpdateVersion;
        private string _dismissedRemoteUpdateVersion;
        private bool _bannerIsPlayerUpdate;
        private string _outdatedPlayerVersion;
        private string _dismissedPlayerUpdateKey;
        private bool _isSelfUpdatingRemote;

        private bool _isHeartbeatRunning;
        private bool _isPlaying;
        private bool _isMuted;
        private bool _isReconnecting;
        private bool _isObserverMode;
        private bool _isClosing;
        private bool _isUploading;
        private bool _userReleasedControl;
        private DateTime _lastAutoReconnectAttemptUtc = DateTime.MinValue;
        private DispatcherTimer _autoReconnectTimeoutTimer;
        private DispatcherTimer _autoReconnectCountdownTimer;
        private DateTime? _autoReconnectWindowStartUtc;
        private const int AutoReconnectTimeoutSeconds = 30;
        private bool _offlineBannerShown;
        private string _offlineMessage;
        private string _observerMessage;
        private string _lastConnectionText = "Desconectado";
        private bool _lastConnectedState;
        private int _consecutiveTelemetryFailures;
        private StatusResponse _lastStatus;

        public MainWindow()
        {
            Title = AppInfo.ClientTitle;
            Width = 940;
            Height = 715;
            MinWidth = 860;
            MinHeight = 680;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            AllowsTransparency = false;
            UiStyles.AttachMinMaxInfoHook(this);
            WindowChrome.SetWindowChrome(this, new WindowChrome {
                CaptionHeight = 32,
                ResizeBorderThickness = new Thickness(6),
                GlassFrameThickness = new Thickness(0),
                CornerRadius = new CornerRadius(8),
                UseAeroCaptionButtons = false
            });
            UiStyles.ApplyNotionWindowDefaults(this);

            _config = ClientConfig.Load();
            Theme.Apply(_config.Theme);
            Background = Theme.WindowBg;
            Foreground = Theme.TextPrimary;
            Icon = UiStyles.GetAppIcon();
            Opacity = 1;

            StateChanged += OnMainWindowStateChanged;
            BuildUi();

            Loaded += OnWindowLoaded;
            Closing += OnWindowClosing;
            PreviewKeyDown += OnRemoteWindowKeyDown;
        }

        private void BuildUi()
        {
            Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = UiStyles.CreateDarkScrollBarStyle();
            Background = Theme.WindowBg;
            Foreground = Theme.TextPrimary;
            _lastUiIsPlaying = null;
            _lastUiIsMuted = null;
            _lastUiStartupMode = null;
            _lastUiRenewalBtnState = null;
            _lastRemoteKioskOpenState = null;

            var outerBorder = new Border {
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                Background = Theme.WindowBg
            };

            var mainGrid = new Grid();
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Custom Notion TitleBar
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 1: Header
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 2: Offline Banner
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 3: Observer Banner
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 4: Remote Self-Update Banner
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 5: Content (No outer scroll)
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 6: Footer

            // 0: Title Bar
            var titleBar = BuildTitleBar();
            Grid.SetRow(titleBar, 0);
            mainGrid.Children.Add(titleBar);

            // 1: Header
            var header = BuildHeader();
            Grid.SetRow(header, 1);
            mainGrid.Children.Add(header);

            // 2: Offline Banner
            _offlineBanner = BuildOfflineBanner();
            Grid.SetRow(_offlineBanner, 2);
            mainGrid.Children.Add(_offlineBanner);

            // 3: Observer Banner
            _observerBanner = BuildObserverBanner();
            Grid.SetRow(_observerBanner, 3);
            mainGrid.Children.Add(_observerBanner);

            // 4: Remote Self-Update Banner
            _remoteUpdateBanner = BuildRemoteUpdateBanner();
            Grid.SetRow(_remoteUpdateBanner, 4);
            mainGrid.Children.Add(_remoteUpdateBanner);

            // 3: Content (Left = Upload + Configs/Inicialização; Right = Now Playing + Playlist) + Settings View
            var bodyHost = new Grid();

            _mainContentView = new Grid { Margin = new Thickness(12, 8, 12, 8), VerticalAlignment = VerticalAlignment.Stretch };
            _mainContentView.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
            _mainContentView.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            _mainContentView.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.12, GridUnitType.Star) });

            // Left Column: VKS Players (expande para preencher espaço) + Upload + Inicialização (no final)
            var leftGrid = new Grid { VerticalAlignment = VerticalAlignment.Stretch };
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var totemsCard = BuildTotemsPlaylistCard();
            totemsCard.VerticalAlignment = VerticalAlignment.Stretch;
            Grid.SetRow(totemsCard, 0);
            leftGrid.Children.Add(totemsCard);

            var uploadCard = BuildUploadCard();
            Grid.SetRow(uploadCard, 2);
            leftGrid.Children.Add(uploadCard);

            var remoteConfigCard = BuildRemoteConfigCard();
            Grid.SetRow(remoteConfigCard, 4);
            leftGrid.Children.Add(remoteConfigCard);

            Grid.SetColumn(leftGrid, 0);
            _mainContentView.Children.Add(leftGrid);

            // Right Column: Now Playing + Files/Playlist (Estica para alinhar as duas colunas)
            var rightGrid = new Grid { VerticalAlignment = VerticalAlignment.Stretch };
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var nowPlayingCard = BuildNowPlayingCard();
            Grid.SetRow(nowPlayingCard, 0);
            rightGrid.Children.Add(nowPlayingCard);

            var filesPanel = BuildFilesPanel();
            Grid.SetRow(filesPanel, 2);
            rightGrid.Children.Add(filesPanel);

            Grid.SetColumn(rightGrid, 2);
            _mainContentView.Children.Add(rightGrid);

            bodyHost.Children.Add(_mainContentView);

            _settingsView = BuildSettingsView();
            _settingsView.Visibility = Visibility.Collapsed;
            bodyHost.Children.Add(_settingsView);

            _inlineAlertBanner = BuildInlineAlertBanner();
            Panel.SetZIndex(_inlineAlertBanner, 50);
            bodyHost.Children.Add(_inlineAlertBanner);

            Grid.SetRow(bodyHost, 5);
            mainGrid.Children.Add(bodyHost);

            // 6: Footer
            var footer = BuildFooter();
            Grid.SetRow(footer, 6);
            mainGrid.Children.Add(footer);

            outerBorder.Child = mainGrid;
            Content = outerBorder;

            RefreshTotemsPlaylist();
            RenderNetworkDiscoveryList();
            RestoreVisualStateAfterRebuild();
        }

        private FrameworkElement BuildTitleBar()
        {
            var bar = new Border {
                Height = 32,
                Background = Theme.WindowBg,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(12, 0, 0, 0)
            };

            var dock = new DockPanel { LastChildFill = true };

            var captionStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Stretch };
            WindowChrome.SetIsHitTestVisibleInChrome(captionStack, true);
            DockPanel.SetDock(captionStack, Dock.Right);

            var btnMin = UiStyles.CreateChromeCaptionButton(UiStyles.CaptionKind.Minimize, false, () => WindowState = WindowState.Minimized);
            btnMin.ToolTip = "Minimizar";
            var btnMax = UiStyles.CreateChromeCaptionButton(
                WindowState == WindowState.Maximized ? UiStyles.CaptionKind.Restore : UiStyles.CaptionKind.Maximize,
                false,
                () => {
                    WindowState = (WindowState == WindowState.Maximized) ? WindowState.Normal : WindowState.Maximized;
                });
            btnMax.ToolTip = "Maximizar / Restaurar";
            _btnTitleMax = btnMax;
            var btnClose = UiStyles.CreateChromeCaptionButton(UiStyles.CaptionKind.Close, true, () => Close());
            btnClose.ToolTip = "Fechar";

            captionStack.Children.Add(btnMin);
            captionStack.Children.Add(btnMax);
            captionStack.Children.Add(btnClose);
            dock.Children.Add(captionStack);

            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(new TextBlock {
                Text = AppInfo.ClientTitle,
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
            dock.Children.Add(left);

            bar.Child = dock;
            return bar;
        }

        private void OnMainWindowStateChanged(object sender, EventArgs e)
        {
            if (_btnTitleMax != null)
            {
                UiStyles.UpdateChromeCaptionIcon(
                    _btnTitleMax,
                    WindowState == WindowState.Maximized ? UiStyles.CaptionKind.Restore : UiStyles.CaptionKind.Maximize);
            }
        }

        private void RestoreVisualStateAfterRebuild()
        {
            UpdateSelectedUploadFilesDisplay();

            if (_lblUploadStatus != null && !string.IsNullOrEmpty(_lastUploadStatusText))
            {
                _lblUploadStatus.Text = _lastUploadStatusText;
                _lblUploadStatus.ToolTip = _lastUploadStatusTooltip;
                _lblUploadStatus.Foreground = _lastUploadStatusKind == 3
                    ? Theme.DangerBrush
                    : (_lastUploadStatusKind == 2
                        ? Theme.SuccessBrush
                        : (_lastUploadStatusKind == 1 ? Theme.WarningBrush : Theme.TextSecondaryBrush));
            }
            if (_pbUpload != null && _isUploading)
            {
                _pbUpload.IsIndeterminate = false;
                _pbUpload.Value = _lastUploadProgress;
                _pbUpload.Visibility = Visibility.Visible;
            }

            SetConnectionState(_lastConnectedState, _lastConnectionText);

            if (_offlineBannerShown)
            {
                ShowOfflineBanner(true, _offlineMessage);
            }
            if (_isObserverMode && !string.IsNullOrEmpty(_observerMessage))
            {
                ShowObserverBanner(true, _observerMessage);
            }
            if (_lastConnectedState && _lastStatus != null)
            {
                UpdateStatusUi(_lastStatus);
            }
            if (_lastConnectedState && _lastFolderResponse != null)
            {
                if (_lblCurrentFolder != null)
                {
                    _lblCurrentFolder.Text = "Pasta: " + (_currentTotemFolder ?? string.Empty);
                    _lblCurrentFolder.ToolTip = _currentTotemFolder;
                }
                RenderFilesPage();
            }
            else if (!_lastConnectedState && _lblCurrentFolder != null)
            {
                _lblCurrentFolder.Text = "Pasta: Clique em \"Parear\" ou \"Buscar\" para iniciar";
            }
        }

        private FrameworkElement BuildHeader()
        {
            var headerBorder = new Border
            {
                Background = Theme.CardBg,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(18, 10, 18, 10),
                MinHeight = 58
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Left: App Glyph + Totem Name + Inline Edit + Subtitle
            var leftInfo = new Grid { VerticalAlignment = VerticalAlignment.Center };
            leftInfo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            leftInfo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var iconBox = new Border
            {
                Width = 32,
                Height = 32,
                CornerRadius = new CornerRadius(6),
                Background = Theme.Brush(Color.FromArgb(26, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B)),
                BorderBrush = Theme.Brush(Color.FromArgb(90, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            iconBox.Child = UiStyles.CreateVectorIcon(UiStyles.IconSliders, Theme.AccentLabelBrush, 15, 1.8, false);
            Grid.SetColumn(iconBox, 0);
            leftInfo.Children.Add(iconBox);

            var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _lblTotemTitle = new TextBlock
            {
                Text = "VKS Remote",
                FontSize = 15.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            };
            titleRow.Children.Add(_lblTotemTitle);

            string opDisplay = (_config != null && !string.IsNullOrWhiteSpace(_config.ClientName))
                ? _config.ClientName.Trim()
                : "Usuario";
            _btnRenameOperator = UiStyles.CreateGhostButton("Operador: " + opDisplay, 20, UiStyles.IconEdit);
            _btnRenameOperator.FontSize = 10.0;
            _btnRenameOperator.Padding = new Thickness(6, 0, 6, 0);
            _btnRenameOperator.Margin = new Thickness(10, 0, 0, 0);
            _btnRenameOperator.ToolTip = "Clique para alterar o nome deste Operador";
            _btnRenameOperator.Click += (s, e) => OnRenameOperatorClick();
            titleRow.Children.Add(_btnRenameOperator);

            titleStack.Children.Add(titleRow);

            var subRow = new Grid { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 8, 0) };
            subRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            subRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _connectedPlayerBadge = UiStyles.CreateStatusBadge(
                "Conectado a: VKS Player",
                Theme.SuccessTint,
                Theme.Success,
                Theme.Success,
                11.5,
                new Thickness(8, 2, 8, 2),
                Color.FromArgb(110, Theme.Success.R, Theme.Success.G, Theme.Success.B));
            _connectedPlayerBadge.Margin = new Thickness(0, 0, 8, 0);
            _connectedPlayerBadge.Visibility = Visibility.Collapsed;
            Grid.SetColumn(_connectedPlayerBadge, 0);
            subRow.Children.Add(_connectedPlayerBadge);

            var subRightHost = new Grid { VerticalAlignment = VerticalAlignment.Center };
            _lblTotemSubtitle = new TextBlock
            {
                Text = "Desconectado · Selecione um VKS Player na lista ou clique em Buscar",
                FontSize = 11.5,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            subRightHost.Children.Add(_lblTotemSubtitle);

            _inlineOfflineStatusPanel = BuildInlineOfflineStatusPanel();
            subRightHost.Children.Add(_inlineOfflineStatusPanel);

            Grid.SetColumn(subRightHost, 1);
            subRow.Children.Add(subRightHost);

            titleStack.Children.Add(subRow);
            Grid.SetColumn(titleStack, 1);
            leftInfo.Children.Add(titleStack);

            Grid.SetColumn(leftInfo, 0);
            grid.Children.Add(leftInfo);

            // Right: Status Badge + Actions + Theme Switch
            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            _statusBadge = UiStyles.CreateStatusBadge(
                "Conectado",
                Theme.SuccessTint,
                Theme.Success,
                Theme.Success,
                11,
                new Thickness(9, 4, 9, 4));
            _statusBadge.MaxWidth = 200;
            _statusBadge.Margin = new Thickness(8, 0, 8, 0);
            _statusBadge.Visibility = Visibility.Collapsed;
            rightBtns.Children.Add(_statusBadge);

            _btnConnect = UiStyles.CreatePrimaryButton("Conectar", 28, UiStyles.IconLink);
            _btnConnect.MinWidth = 82;
            _btnConnect.FontSize = 11.0;
            _btnConnect.Padding = new Thickness(10, 1, 10, 1);
            _btnConnect.Margin = new Thickness(0, 0, 6, 0);
            _btnConnect.ToolTip = "Conectar ao Totem pareado usando a confiança de 30 dias";
            _btnConnect.Click += (s, e) => RunSafeAsync(() => TryReconnectAsync(true), "Conexão");
            _btnConnect.Visibility = Visibility.Collapsed;
            rightBtns.Children.Add(_btnConnect);

            _btnReleaseControl = UiStyles.CreateGhostButton("Desconectar", 28, UiStyles.IconUnlock);
            _btnReleaseControl.MinWidth = 88;
            _btnReleaseControl.FontSize = 11.0;
            _btnReleaseControl.Padding = new Thickness(9, 1, 9, 1);
            _btnReleaseControl.Margin = new Thickness(0, 0, 6, 0);
            _btnReleaseControl.ToolTip = "Desconectar deste Totem e liberar a sessão (mantém o pareamento de 30 dias)";
            _btnReleaseControl.Click += OnReleaseControlClick;
            _btnReleaseControl.Visibility = Visibility.Collapsed;
            rightBtns.Children.Add(_btnReleaseControl);

            _btnPair = UiStyles.CreateGhostButton("Parear", 28, UiStyles.IconLink);
            _btnPair.MinWidth = 74;
            _btnPair.FontSize = 11.0;
            _btnPair.Padding = new Thickness(9, 1, 9, 1);
            _btnPair.Margin = new Thickness(0, 0, 6, 0);
            _btnPair.ToolTip = "Parear com um VKS Player na rede local ou por IP";
            _btnPair.Click += OnPairMenuClick;
            rightBtns.Children.Add(_btnPair);

            var btnTheme = new Button
            {
                Content = UiStyles.CreateVectorIcon(Theme.IsDark ? UiStyles.IconSun : UiStyles.IconMoon, Theme.TextPrimary, 13.5, 1.75, false),
                Width = 28,
                Height = 28,
                Margin = new Thickness(0, 0, 5, 0),
                ToolTip = Theme.IsDark ? "Alternar para Tema Claro" : "Alternar para Tema Escuro",
                Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 6, new Thickness(0), Theme.Border)
            };
            btnTheme.Click += (s, e) =>
            {
                bool wasSettingsOpen = _settingsView != null && _settingsView.Visibility == Visibility.Visible;
                Theme.ToggleTheme();
                _config.Theme = Theme.Current;
                _config.Save();
                BuildUi();
                if (wasSettingsOpen) ToggleSettingsView(true);
                if (_api != null && _lastConnectedState)
                {
                    RunSafeAsync(() => RefreshFilesAsync(), "Atualizar arquivos");
                }
            };
            rightBtns.Children.Add(btnTheme);

            var btnHelp = new Button
            {
                Content = new TextBlock { Text = "?", FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = Theme.TextPrimary },
                Width = 28,
                Height = 28,
                Margin = new Thickness(0, 0, 5, 0),
                ToolTip = "Ajuda e atalhos (Remote e Player)",
                Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 6, new Thickness(0), Theme.Border)
            };
            btnHelp.Click += (s, e) => ShowHelpDialog();
            rightBtns.Children.Add(btnHelp);

            _btnSettings = new Button
            {
                Content = UiStyles.CreateVectorIcon(UiStyles.IconSettings, Theme.TextPrimary, 13.5, 1.75, false),
                Width = 28,
                Height = 28,
                ToolTip = "Configurações (Notificações e Privacidade)",
                Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 6, new Thickness(0), Theme.Border)
            };
            _btnSettings.Click += (s, e) =>
            {
                bool isOpen = _settingsView != null && _settingsView.Visibility == Visibility.Visible;
                ToggleSettingsView(!isOpen);
            };
            rightBtns.Children.Add(_btnSettings);

            Grid.SetColumn(rightBtns, 1);
            grid.Children.Add(rightBtns);

            headerBorder.Child = grid;
            return headerBorder;
        }

        private Grid BuildInlineOfflineStatusPanel()
        {
            Color fg = Theme.IsDark ? Color.FromRgb(245, 175, 175) : Color.FromRgb(185, 28, 28);

            var panel = new Grid
            {
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Ícone de corrente quebrada (unlink)
            var brokenChainIcon = UiStyles.CreateVectorIcon(
                "M 10,13 A 5,5 0 0 0 17.54,13.54 L 20.54,10.54 A 5,5 0 0 0 13.46,3.46 L 11.75,5.18 M 14,11 A 5,5 0 0 0 6.46,10.46 L 3.46,13.46 A 5,5 0 0 0 10.54,20.54 L 12.25,18.82 M 2,2 L 22,22",
                Theme.DangerBrush,
                13,
                2.0,
                false);
            brokenChainIcon.Margin = new Thickness(0, 0, 6, 0);
            brokenChainIcon.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(brokenChainIcon, 0);
            panel.Children.Add(brokenChainIcon);

            _lblOfflineBannerText = new TextBlock
            {
                Text = "Conexão perdida · Reconectando (30s)",
                FontSize = 11,
                Foreground = Theme.Brush(fg),
                FontWeight = FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(_lblOfflineBannerText, 1);
            panel.Children.Add(_lblOfflineBannerText);

            return panel;
        }

        private Border BuildOfflineBanner()
        {
            return new Border { Visibility = Visibility.Collapsed };
        }

        private Border BuildObserverBanner()
        {
            return new Border { Visibility = Visibility.Collapsed };
        }

        private Border BuildRemoteUpdateBanner()
        {
            return new Border { Visibility = Visibility.Collapsed };
        }

        public void ShowPostUpdateNotice(bool success, string errorMessage)
        {
            if (success)
            {
                ShowInlineAlert(string.Format("VKS Remote atualizado com sucesso para a versão {0}!", AppInfo.Version), false, true);
            }
            else
            {
                ShowInlineAlert(string.IsNullOrEmpty(errorMessage) ? "Falha ao atualizar o VKS Remote; versão anterior restaurada." : errorMessage, true, false);
            }
        }

        private void SetBannerActionButtonLabel(string label)
        {
            _peerUpdateActionLabel = string.IsNullOrEmpty(label) ? "Atualizar agora" : label;
            RefreshFooterNotification();
        }

        private async Task CheckRemotePackageUpdateAsync(SyncApiClient api)
        {
            if (_isClosing || api == null || _isSelfUpdatingRemote) return;
            InfoResponse info = null;
            string err = null;
            bool ok = await Task.Run(() => api.TestConnection(out info, out err, 2500));
            if (_isClosing || _api != api || !ok || info == null) return;

            string activeIdKey = _config != null ? (!string.IsNullOrEmpty(_config.PairedTotemId) ? _config.PairedTotemId : _config.LastKnownIp) : string.Empty;
            if (!string.IsNullOrEmpty(info.Version))
            {
                var activeEntryObj = _config != null ? _config.FindSavedTotem(_config.PairedTotemId, _config.LastKnownIp) : null;
                string vKey = activeEntryObj != null ? GetTotemUploadStateKey(activeEntryObj) : activeIdKey;
                if (!string.IsNullOrEmpty(vKey))
                {
                    lock (_totemAvailabilityLock)
                    {
                        _totemKnownVersions[vKey] = info.Version;
                        if (!string.IsNullOrEmpty(info.Platform))
                        {
                            _totemKnownPlatforms[vKey] = info.Platform;
                        }
                    }
                }
            }

            string knownActivePlat = info.Platform;
            if (string.IsNullOrEmpty(knownActivePlat) && !string.IsNullOrEmpty(activeIdKey))
            {
                var activeEntryPlat = _config != null ? _config.FindSavedTotem(_config.PairedTotemId, _config.LastKnownIp) : null;
                string pKey = activeEntryPlat != null ? GetTotemUploadStateKey(activeEntryPlat) : activeIdKey;
                lock (_totemAvailabilityLock) { _totemKnownPlatforms.TryGetValue(pKey, out knownActivePlat); }
            }
            bool isAndroidTvTarget = string.Equals(knownActivePlat, "AndroidTV", StringComparison.OrdinalIgnoreCase);
            string expectedPlayerVer = isAndroidTvTarget
                ? RemoteUpdateCoordinator.TryGetLatestAndroidTvVersion()
                : AppInfo.Version;

            if (info.HasRemotePackage &&
                !isAndroidTvTarget &&
                !string.IsNullOrEmpty(info.RemotePackageVersion) &&
                AppInfo.CompareVersions(info.RemotePackageVersion, AppInfo.Version) > 0 &&
                !string.Equals(_dismissedRemoteUpdateVersion, info.RemotePackageVersion, StringComparison.OrdinalIgnoreCase))
            {
                _bannerIsPlayerUpdate = false;
                _outdatedPlayerVersion = null;
                _availableRemoteUpdateVersion = info.RemotePackageVersion;
                _peerUpdateMessage = string.Format(
                    "Atualizar Remote: v{0}",
                    AppInfo.FormatShortVersion(info.RemotePackageVersion));
                _peerUpdateActionLabel = "Atualizar Remote";
                _peerUpdateActionEnabled = true;
                _peerUpdateBannerActive = true;
                RefreshFooterNotification();
            }
            else if (!string.IsNullOrEmpty(info.Version) &&
                     !string.IsNullOrEmpty(expectedPlayerVer) &&
                     AppInfo.CompareVersions(expectedPlayerVer, info.Version) > 0)
            {
                string idKey = _config != null ? (!string.IsNullOrEmpty(_config.PairedTotemId) ? _config.PairedTotemId : _config.LastKnownIp) : string.Empty;
                string dismissKey = string.Format("{0}:{1}:{2}", idKey ?? string.Empty, info.Version, expectedPlayerVer);
                if (!string.Equals(_dismissedPlayerUpdateKey, dismissKey, StringComparison.OrdinalIgnoreCase))
                {
                    _bannerIsPlayerUpdate = true;
                    _outdatedPlayerVersion = info.Version;
                    _availableRemoteUpdateVersion = null;
                    string shortExpected = isAndroidTvTarget ? expectedPlayerVer : AppInfo.FormatShortVersion(expectedPlayerVer);
                    _peerUpdateMessage = isAndroidTvTarget
                        ? string.Format("Atualizar VKS TV: v{0}", shortExpected)
                        : string.Format("Atualizar Player: v{0}", shortExpected);
                    _peerUpdateActionLabel = isAndroidTvTarget ? "Atualizar VKS TV" : "Atualizar Player";
                    _peerUpdateActionEnabled = !_isObserverMode && !_isUpdatingPlayers && !_isUploading;
                    _peerUpdateBannerActive = true;
                    RefreshFooterNotification();
                }
                else
                {
                    if (!_isSelfUpdatingRemote)
                    {
                        _peerUpdateBannerActive = false;
                        RefreshFooterNotification();
                    }
                }
            }
            else
            {
                _bannerIsPlayerUpdate = false;
                _outdatedPlayerVersion = null;
                _availableRemoteUpdateVersion = null;
                if (!_isSelfUpdatingRemote)
                {
                    _peerUpdateBannerActive = false;
                    RefreshFooterNotification();
                }
            }
        }

        private async Task StartRemoteSelfUpdateAsync()
        {
            var api = _api;
            if (_isClosing || api == null || _isSelfUpdatingRemote) return;

            _isSelfUpdatingRemote = true;
            if (_btnApplyRemoteSelfUpdate != null) _btnApplyRemoteSelfUpdate.IsEnabled = false;
            if (_btnDismissRemoteSelfUpdate != null) _btnDismissRemoteSelfUpdate.IsEnabled = false;

            string updateDir = Path.Combine(ClientConfig.GetConfigDirectory(), "updates");
            string stagedPath = Path.Combine(updateDir, "vks_remote_staged_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");

            try
            {
                if (_lblRemoteUpdateBanner != null)
                {
                    _lblRemoteUpdateBanner.Text = "Baixando atualização do VKS Remote (0%)...";
                }

                string dlVer = null;
                string dlSha = null;
                string dlSig = null;
                string dlErr = null;
                bool ok = await Task.Run(() => api.DownloadRemotePackage(stagedPath, out dlVer, out dlSha, out dlSig, out dlErr, pct =>
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (!_isClosing && _lblRemoteUpdateBanner != null)
                        {
                            _lblRemoteUpdateBanner.Text = string.Format("Baixando atualização do VKS Remote ({0}%)...", pct);
                        }
                    }));
                }));

                if (_isClosing) return;
                if (!ok)
                {
                    ShowInlineAlert(dlErr ?? "Não foi possível baixar a atualização do VKS Remote.", true, false);
                    return;
                }

                if (_lblRemoteUpdateBanner != null)
                {
                    _lblRemoteUpdateBanner.Text = "Assinatura verificada! Aplicando atualização e reiniciando...";
                }

                string applyErr;
                if (!RemoteUpdateCoordinator.BeginRemoteSelfUpdate(this, stagedPath, out applyErr))
                {
                    try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
                    ShowInlineAlert(applyErr ?? "Não foi possível aplicar a atualização do VKS Remote.", true, false);
                }
            }
            finally
            {
                _isSelfUpdatingRemote = false;
                if (!_isClosing)
                {
                    if (_btnApplyRemoteSelfUpdate != null) _btnApplyRemoteSelfUpdate.IsEnabled = true;
                    if (_btnDismissRemoteSelfUpdate != null) _btnDismissRemoteSelfUpdate.IsEnabled = true;
                }
            }
        }

        private Border BuildNowPlayingCard()
        {
            var card = UiStyles.CreateHeroCard(new Thickness(12, 9, 12, 9), 6);

            var panel = new StackPanel();

            // Header row + Aviso Rápido + Playing Badge
            var titleDock = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };

            var titleRightCluster = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(titleRightCluster, Dock.Right);

            _btnQuickRssToggle = UiStyles.CreateIconOnlyButton(
                UiStyles.IconRss,
                "Notícias RSS / Faixa de Informações — Conecte a um player para ativar ou desativar",
                24);
            _btnQuickRssToggle.Margin = new Thickness(0, 0, 6, 0);
            _btnQuickRssToggle.VerticalAlignment = VerticalAlignment.Center;
            _btnQuickRssToggle.IsEnabled = false;
            _btnQuickRssToggle.Click += (s, e) => OnQuickRssToggleClick();
            titleRightCluster.Children.Add(_btnQuickRssToggle);

            _btnAlertCenter = UiStyles.CreateGhostButton("Central de Avisos", 24, UiStyles.IconBell);
            _btnAlertCenter.FontSize = 10.5;
            _btnAlertCenter.Padding = new Thickness(8, 0, 8, 0);
            _btnAlertCenter.Margin = new Thickness(0, 0, 6, 0);
            _btnAlertCenter.IsEnabled = false;
            _btnAlertCenter.ToolTip = "Enviar avisos imediatos ou agendados, gerenciar fila, modelos e configurações (Clima/Cidade, RSS, Padrão e Tags)";
            _btnAlertCenter.Click += (s, e) =>
            {
                if (_api == null || !_lastConnectedState) return;
                bool canEdit = !_isObserverMode && _api.HasValidSession;
                SavedTotemEntry activeEntry = _config != null ? _config.FindSavedTotem(_config.PairedTotemId, _config.LastKnownIp) : null;
                AlertCenterWindow.Show(this, _api, GetConnectedPlayerShortName(), canEdit, ShowInlineAlert, "send", _config, activeEntry, () => RefreshTotemsPlaylist());
                SyncQuickRssStateFromPlayer();
            };
            titleRightCluster.Children.Add(_btnAlertCenter);

            _badgePlaying = UiStyles.CreateStatusBadge("PARADO", Theme.Neutral, Theme.TextMuted, Theme.TextMuted, 10.5, new Thickness(8, 2, 8, 2));
            titleRightCluster.Children.Add(_badgePlaying);
            titleDock.Children.Add(titleRightCluster);

            titleDock.Children.Add(UiStyles.CreateSectionHeader("EM REPRODUÇÃO", UiStyles.IconMonitor, Theme.AccentLabelBrush));
            panel.Children.Add(titleDock);

            // Current Media Box + Inline Time Progress
            var mediaRow = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            mediaRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            mediaRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var mediaBox = new Border
            {
                Height = 28,
                Background = Theme.InputBg,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 0, 10, 0)
            };

            _lblNowPlaying = new TextBlock
            {
                Text = "Nenhuma mídia em reprodução",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            mediaBox.Child = _lblNowPlaying;
            Grid.SetColumn(mediaBox, 0);
            mediaRow.Children.Add(mediaBox);

            _lblTimeProgress = new TextBlock
            {
                Text = "00:00 / 00:00",
                FontSize = 11.5,
                FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            Grid.SetColumn(_lblTimeProgress, 1);
            mediaRow.Children.Add(_lblTimeProgress);

            panel.Children.Add(mediaRow);

            // Progress bar (visível apenas quando há mídia com duração ativa)
            _pbPlayback = new ProgressBar
            {
                Height = 4,
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Foreground = Theme.AccentBrush,
                Background = Theme.NeutralBrush(),
                BorderThickness = new Thickness(0),
                Margin = new Thickness(0, 0, 0, 6),
                Visibility = Visibility.Hidden
            };
            panel.Children.Add(_pbPlayback);

            // Centered Transport Controls (Anterior | Play/Pause Circular | Stop | Próximo | Som)
            var ctrlStack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0)
            };

            _btnPrev = UiStyles.CreateIconOnlyButton(UiStyles.IconPrev, "Anterior", 28, false, 12.5);
            _btnPrev.Width = 30;
            _btnPrev.Margin = new Thickness(0, 0, 6, 0);
            _btnPrev.Click += (s, e) => RunSafeAsync(async () =>
            {
                var api = _api;
                if (api == null) return;
                string err = null;
                bool ok = await Task.Run(() => api.SendControl("prev", out err));
                if (!_isClosing && !ok && !string.IsNullOrEmpty(err))
                {
                    ShowInlineAlert(err, true, false);
                }
            }, "Comando anterior");
            ctrlStack.Children.Add(_btnPrev);

            _btnPlayPause = new Button
            {
                Content = UiStyles.CreateVectorIcon(UiStyles.IconPause, Theme.AccentTextBrush, 13.5, 1.9, false),
                Width = 34,
                Height = 34,
                ToolTip = "Pausar",
                Margin = new Thickness(0, 0, 6, 0),
                Style = UiStyles.CreateModernButtonStyle(Theme.Accent, Theme.AccentHover, Theme.AccentPressed, Theme.AccentText, 17, new Thickness(0))
            };
            _btnPlayPause.Click += (s, e) => RunSafeAsync(async () =>
            {
                var api = _api;
                if (api == null) return;
                string action = _isPlaying ? "pause" : "play";
                string err = null;
                bool ok = await Task.Run(() => api.SendControl(action, out err));
                if (!_isClosing && !ok && !string.IsNullOrEmpty(err))
                {
                    ShowInlineAlert(err, true, false);
                }
            }, "Reprodução");
            ctrlStack.Children.Add(_btnPlayPause);

            _btnStop = UiStyles.CreateIconOnlyButton(UiStyles.IconStop, "Parar (Stop)", 28, false, 12);
            _btnStop.Width = 30;
            _btnStop.Margin = new Thickness(0, 0, 6, 0);
            _btnStop.Click += (s, e) => RunSafeAsync(async () =>
            {
                var api = _api;
                if (api == null) return;
                string err = null;
                bool ok = await Task.Run(() => api.SendControl("stop", out err));
                if (!_isClosing && !ok && !string.IsNullOrEmpty(err))
                {
                    ShowInlineAlert(err, true, false);
                }
            }, "Parar");
            ctrlStack.Children.Add(_btnStop);

            _btnNext = UiStyles.CreateIconOnlyButton(UiStyles.IconNext, "Próximo", 28, false, 12.5);
            _btnNext.Width = 30;
            _btnNext.Margin = new Thickness(0, 0, 8, 0);
            _btnNext.Click += (s, e) => RunSafeAsync(async () =>
            {
                var api = _api;
                if (api == null) return;
                string err = null;
                bool ok = await Task.Run(() => api.SendControl("next", out err));
                if (!_isClosing && !ok && !string.IsNullOrEmpty(err))
                {
                    ShowInlineAlert(err, true, false);
                }
            }, "Próxima mídia");
            ctrlStack.Children.Add(_btnNext);

            _btnMute = UiStyles.CreateIconOnlyButton(UiStyles.IconVolumeOff, "Alternar Som (Mudo / Ligado)", 28, false, 13.5);
            _btnMute.Width = 30;
            _btnMute.Margin = new Thickness(0, 0, 8, 0);
            _btnMute.Content = UiStyles.CreateVectorIcon(
                _isMuted ? UiStyles.IconVolumeOff : UiStyles.IconVolumeOn,
                _isMuted ? Theme.DangerBrush : Theme.SuccessBrush,
                14.5,
                1.85,
                false);
            _btnMute.Click += (s, e) => RunSafeAsync(async () =>
            {
                var api = _api;
                if (api == null) return;
                bool targetMuted = !_isMuted;
                string err = null;
                bool ok = await Task.Run(() => api.SetMute(targetMuted, out err));
                if (!_isClosing && !ok && !string.IsNullOrEmpty(err))
                {
                    ShowInlineAlert(err, true, false);
                }
            }, "Áudio");
            ctrlStack.Children.Add(_btnMute);

            _btnCloseKiosk = new Button
            {
                Width = 34,
                Height = 28,
                Margin = new Thickness(6, 0, 0, 0),
                Cursor = Cursors.Hand
            };
            _btnCloseKiosk.Click += (s, e) => RunSafeAsync(async () =>
            {
                var api = _api;
                if (api == null) return;
                string err = null;
                string action = _isKioskOpen ? "close-kiosk" : "open-standby";
                bool ok = await Task.Run(() => api.SendControl(action, out err));
                if (!_isClosing && !ok && !string.IsNullOrEmpty(err))
                {
                    ShowInlineAlert(err, true, false);
                }
            }, "Modo de espera");
            _lastRemoteKioskOpenState = null;
            UpdateRemoteKioskToggleButton(_isKioskOpen);
            ctrlStack.Children.Add(_btnCloseKiosk);

            _btnViewScreenshot = UiStyles.CreateIconOnlyButton(UiStyles.IconCamera, "Ver Tela — Visualizar captura ao vivo da tela do VKS Player", 28);
            _btnViewScreenshot.Margin = new Thickness(6, 0, 0, 0);
            _btnViewScreenshot.IsEnabled = false;
            _btnViewScreenshot.Click += (s, e) =>
            {
                if (_api == null || !_lastConnectedState) return;
                RemoteScreenshotWindow.Show(this, _api, GetConnectedPlayerShortName());
            };
            ctrlStack.Children.Add(_btnViewScreenshot);

            _btnRestartPlayer = UiStyles.CreateIconOnlyButton(UiStyles.IconRefresh, "Reiniciar Player — Reinicia remotamente o aplicativo VKS Player", 28);
            _btnRestartPlayer.Margin = new Thickness(6, 0, 0, 0);
            _btnRestartPlayer.IsEnabled = false;
            _btnRestartPlayer.Click += (s, e) =>
            {
                if (_api == null || _isObserverMode) return;
                var confirm = UiStyles.ShowThemedMessage(
                    this,
                    "Deseja reiniciar o aplicativo VKS Player conectado?",
                    "Reiniciar Player",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (confirm != MessageBoxResult.Yes) return;
                RunSafeAsync(async () =>
                {
                    var api = _api;
                    if (api == null) return;
                    string err = null;
                    bool ok = await Task.Run(() => api.SendControl("restart", out err));
                    if (!_isClosing)
                    {
                        if (ok) ShowInlineAlert("Reinício solicitado ao Player.", false, true);
                        else if (!string.IsNullOrEmpty(err)) ShowInlineAlert(err, true, false);
                    }
                }, "Reiniciar Player");
            };
            ctrlStack.Children.Add(_btnRestartPlayer);

            panel.Children.Add(ctrlStack);

            _lblHealthTelemetry = new TextBlock
            {
                Text = "",
                FontSize = 10.5,
                Foreground = Theme.TextMutedBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 5, 0, 0),
                Visibility = Visibility.Collapsed
            };
            panel.Children.Add(_lblHealthTelemetry);

            card.Child = panel;
            return card;
        }

        private Border BuildRemoteConfigCard()
        {
            var card = UiStyles.CreateCard(new Thickness(12, 9, 12, 9), 6);

            var stack = new StackPanel();

            // --- INICIALIZAÇÃO ---
            var initTop = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };

            var badgeCluster = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(badgeCluster, Dock.Right);

            _btnRemoteInfo = new Button
            {
                Content = new TextBlock
                {
                    Text = "i",
                    FontFamily = new FontFamily("Georgia"),
                    FontStyle = FontStyles.Italic,
                    FontWeight = FontWeights.Bold,
                    FontSize = 11.5,
                    Foreground = Theme.TextSecondaryBrush
                },
                Width = 22,
                Height = 22,
                Padding = new Thickness(0),
                Focusable = true,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
                ToolTip = "Configuração remota de inicialização do Totem:\n• Desligado: Sem inicialização no logon.\n• Kiosk: Substitui o Explorer (tela cheia exclusiva).\n• Área de Trabalho: Inicia sobre o Explorer no logon.",
                Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 11, new Thickness(0), Theme.Border)
            };
            badgeCluster.Children.Add(_btnRemoteInfo);

            _badgeRemoteStartup = UiStyles.CreateStatusBadge("Desativada", Theme.DangerTint, Theme.Danger, Theme.Danger, 10.5, new Thickness(8, 2, 8, 2));
            badgeCluster.Children.Add(_badgeRemoteStartup);
            initTop.Children.Add(badgeCluster);

            initTop.Children.Add(CreateConfigLabel("INICIALIZAÇÃO"));
            stack.Children.Add(initTop);

            var segmentHost = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                Background = Theme.NeutralBrush(),
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(3)
            };
            var segmentGrid = new StackPanel { Orientation = Orientation.Horizontal };

            _radRemoteModeOff = new RadioButton
            {
                GroupName = "RemoteStartupMode",
                Content = "Desligado",
                Padding = new Thickness(10, 5, 10, 5),
                Style = UiStyles.CreateModeSegmentStyle(),
                IsChecked = true,
                ToolTip = "O VKS Player não inicia automaticamente no logon."
            };
            _radRemoteModeOff.Click += (s, e) => OnChangeRemoteStartupMode("Normal");

            _radRemoteModeKiosk = new RadioButton
            {
                GroupName = "RemoteStartupMode",
                Content = "Kiosk",
                Padding = new Thickness(10, 5, 10, 5),
                Style = UiStyles.CreateModeSegmentStyle(),
                IsChecked = false,
                ToolTip = "Substitui o Windows Explorer no logon (tela cheia exclusiva)."
            };
            _radRemoteModeKiosk.Click += (s, e) => OnChangeRemoteStartupMode("Kiosk");

            _radRemoteModeDesktop = new RadioButton
            {
                GroupName = "RemoteStartupMode",
                Content = "Área de Trabalho",
                Padding = new Thickness(10, 5, 10, 5),
                Style = UiStyles.CreateModeSegmentStyle(),
                IsChecked = false,
                ToolTip = "Inicia normalmente no logon e abre o Player em tela cheia."
            };
            _radRemoteModeDesktop.Click += (s, e) => OnChangeRemoteStartupMode("Task");

            segmentGrid.Children.Add(_radRemoteModeOff);
            segmentGrid.Children.Add(_radRemoteModeKiosk);
            segmentGrid.Children.Add(_radRemoteModeDesktop);
            segmentHost.Child = segmentGrid;
            stack.Children.Add(segmentHost);

            card.Child = stack;
            return card;
        }


        private static TextBlock CreateConfigLabel(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private Border BuildTotemsPlaylistCard()
        {
            var card = UiStyles.CreateCard(new Thickness(12, 8, 12, 8), 6);

            var panel = new Grid();
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Header
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 1: Group filter pills
            panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 2: Totems list
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 3: Batch command bar
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 4: Pager
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 5: Network discovery

            var hdrDock = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };

            var rightHdrBtns = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            _btnToggleAllTargets = UiStyles.CreateGhostButton("Marcar todos", 26);
            _btnToggleAllTargets.FontSize = 10.5;
            _btnToggleAllTargets.Padding = new Thickness(8, 0, 8, 0);
            _btnToggleAllTargets.Margin = new Thickness(0, 0, 5, 0);
            _btnToggleAllTargets.ToolTip = "Marcar ou desmarcar todos os VKS Players para envio simultâneo";
            _btnToggleAllTargets.Click += (s, e) => OnToggleAllTargetsClick();
            rightHdrBtns.Children.Add(_btnToggleAllTargets);

            _btnUpdatePlayers = UiStyles.CreateGhostButton("Atualizar Versão", 26, UiStyles.IconUpload);
            _btnUpdatePlayers.FontSize = 10.5;
            _btnUpdatePlayers.Padding = new Thickness(8, 0, 8, 0);
            _btnUpdatePlayers.Margin = new Thickness(0, 0, 5, 0);
            _btnUpdatePlayers.Visibility = Visibility.Collapsed;
            _btnUpdatePlayers.ToolTip = "Atualizar remotamente o VKS Player conectado ou os marcados na lista";
            _btnUpdatePlayers.Click += (s, e) => RunSafeAsync(() => StartRemotePlayerUpdateAsync(), "Atualização remota");
            rightHdrBtns.Children.Add(_btnUpdatePlayers);

            _btnSearchNetwork = UiStyles.CreateGhostButton("Buscar", 26, UiStyles.IconSearch);
            _btnSearchNetwork.FontSize = 10.5;
            _btnSearchNetwork.Padding = new Thickness(8, 0, 8, 0);
            _btnSearchNetwork.ToolTip = "Buscar VKS Players não pareados na rede local";
            _btnSearchNetwork.Click += (s, e) => RunSafeAsync(() => ScanNetworkPlayersAsync(true), "Busca na rede");
            rightHdrBtns.Children.Add(_btnSearchNetwork);

            DockPanel.SetDock(rightHdrBtns, Dock.Right);
            hdrDock.Children.Add(rightHdrBtns);

            hdrDock.Children.Add(UiStyles.CreateSectionHeader("VKS PLAYERS", UiStyles.IconMonitor, Theme.TextSecondaryBrush));
            Grid.SetRow(hdrDock, 0);
            panel.Children.Add(hdrDock);

            _groupFilterPanel = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 5),
                Visibility = Visibility.Collapsed
            };
            Grid.SetRow(_groupFilterPanel, 1);
            panel.Children.Add(_groupFilterPanel);

            _lstTotemsPlaylist = new ListBox
            {
                Background = Theme.InputBg,
                BorderBrush = Theme.BorderBrush,
                Foreground = Theme.TextPrimary,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(2),
                MinHeight = 140,
                VerticalAlignment = VerticalAlignment.Stretch,
                ItemContainerStyle = UiStyles.CreateNotionListItemContainerStyle(),
                ToolTip = "Clique em um VKS Player para controlá-lo ou marque as caixas para envio simultâneo"
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(_lstTotemsPlaylist, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(_lstTotemsPlaylist, ScrollBarVisibility.Auto);
            _lstTotemsPlaylist.SelectionChanged += OnTotemsPlaylistSelectionChanged;
            Grid.SetRow(_lstTotemsPlaylist, 2);
            panel.Children.Add(_lstTotemsPlaylist);

            _batchCommandBar = BuildBatchCommandBar();
            Grid.SetRow(_batchCommandBar, 3);
            panel.Children.Add(_batchCommandBar);

            _totemsPagerBar = new Border
            {
                Margin = new Thickness(0, 6, 0, 0),
                Visibility = Visibility.Collapsed
            };
            var totemsPagerGrid = new Grid();
            totemsPagerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            totemsPagerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            totemsPagerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _btnTotemsPagePrev = UiStyles.CreateGhostButton("◀ Anterior", 22);
            _btnTotemsPagePrev.FontSize = 10;
            _btnTotemsPagePrev.Padding = new Thickness(8, 0, 8, 0);
            _btnTotemsPagePrev.Click += (s, e) =>
            {
                if (_totemsCurrentPage > 0)
                {
                    _totemsCurrentPage--;
                    RefreshTotemsPlaylist();
                }
            };
            Grid.SetColumn(_btnTotemsPagePrev, 0);
            totemsPagerGrid.Children.Add(_btnTotemsPagePrev);

            _lblTotemsPageInfo = new TextBlock
            {
                Text = "Página 1 de 1",
                FontSize = 10.5,
                Foreground = Theme.TextSecondaryBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_lblTotemsPageInfo, 1);
            totemsPagerGrid.Children.Add(_lblTotemsPageInfo);

            _btnTotemsPageNext = UiStyles.CreateGhostButton("Próxima ▶", 22);
            _btnTotemsPageNext.FontSize = 10;
            _btnTotemsPageNext.Padding = new Thickness(8, 0, 8, 0);
            _btnTotemsPageNext.Click += (s, e) =>
            {
                int totalCount = (_config != null && _config.SavedTotems != null) ? _config.SavedTotems.Count : 0;
                int totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)TotemsPageSize));
                if (_totemsCurrentPage < totalPages - 1)
                {
                    _totemsCurrentPage++;
                    RefreshTotemsPlaylist();
                }
            };
            Grid.SetColumn(_btnTotemsPageNext, 2);
            totemsPagerGrid.Children.Add(_btnTotemsPageNext);

            _totemsPagerBar.Child = totemsPagerGrid;
            Grid.SetRow(_totemsPagerBar, 4);
            panel.Children.Add(_totemsPagerBar);

            // Seção expansível: Disponíveis na Rede (apenas não pareados)
            _networkDiscoveryPanel = new StackPanel
            {
                Visibility = _showNetworkDiscovery ? Visibility.Visible : Visibility.Collapsed,
                Margin = new Thickness(0, 7, 0, 0)
            };
            _networkDiscoveryPanel.Children.Add(UiStyles.CreateHairlineDivider(new Thickness(0, 0, 0, 6)));

            var netHdrDock = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var btnHideNet = UiStyles.CreateGhostButton("Ocultar", 20);
            btnHideNet.FontSize = 10;
            btnHideNet.Padding = new Thickness(6, 0, 6, 0);
            btnHideNet.Click += (s, e) =>
            {
                _showNetworkDiscovery = false;
                if (_networkDiscoveryPanel != null) _networkDiscoveryPanel.Visibility = Visibility.Collapsed;
            };
            DockPanel.SetDock(btnHideNet, Dock.Right);
            netHdrDock.Children.Add(btnHideNet);
            netHdrDock.Children.Add(UiStyles.CreateSectionHeader("DISPONÍVEIS NA REDE", UiStyles.IconSearch, Theme.AccentLabelBrush));
            _networkDiscoveryPanel.Children.Add(netHdrDock);

            _lblNetworkDiscoveryStatus = new TextBlock
            {
                Text = "",
                FontSize = 10.5,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 4),
                Visibility = Visibility.Collapsed,
                TextWrapping = TextWrapping.Wrap
            };
            _networkDiscoveryPanel.Children.Add(_lblNetworkDiscoveryStatus);

            var netScroll = new ScrollViewer
            {
                MaxHeight = 98,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            _networkDiscoveryList = new StackPanel();
            netScroll.Content = _networkDiscoveryList;
            _networkDiscoveryPanel.Children.Add(netScroll);

            Grid.SetRow(_networkDiscoveryPanel, 5);
            panel.Children.Add(_networkDiscoveryPanel);

            card.Child = panel;
            return card;
        }

        private Border BuildBatchCommandBar()
        {
            var bar = new Border
            {
                Background = Theme.PanelAltBrush,
                BorderBrush = Theme.Brush(Color.FromArgb(100, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(7, 5, 7, 4),
                Margin = new Thickness(0, 6, 0, 0),
                Visibility = Visibility.Collapsed
            };

            var root = new StackPanel();
            _lblBatchCount = new TextBlock
            {
                Text = "0 selecionados",
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.AccentLabelBrush,
                Margin = new Thickness(0, 0, 0, 4)
            };
            root.Children.Add(_lblBatchCount);

            var wrap = new WrapPanel { Orientation = Orientation.Horizontal };

            var btnBatchPlay = CreateCompactBatchButton("Play", UiStyles.IconPlay, "Reproduzir em todos os Players marcados");
            btnBatchPlay.Click += (s, e) => RunSafeAsync(() => ExecuteBatchCommandAsync("play", "Play", false, null), "Comando em lote");
            wrap.Children.Add(btnBatchPlay);

            var btnBatchPause = CreateCompactBatchButton("Pause", UiStyles.IconPause, "Pausar todos os Players marcados");
            btnBatchPause.Click += (s, e) => RunSafeAsync(() => ExecuteBatchCommandAsync("pause", "Pause", false, null), "Comando em lote");
            wrap.Children.Add(btnBatchPause);

            var btnBatchStandby = CreateCompactBatchButton("Espera", UiStyles.IconMonitor, "Colocar todos os Players marcados em Modo de Espera");
            btnBatchStandby.Click += (s, e) => RunSafeAsync(() => ExecuteBatchCommandAsync("open-standby", "Modo de Espera", false, null), "Comando em lote");
            wrap.Children.Add(btnBatchStandby);

            var btnBatchMute = CreateCompactBatchButton("Mudo", UiStyles.IconVolumeOff, "Silenciar (Mudo) todos os Players marcados");
            btnBatchMute.Click += (s, e) => RunSafeAsync(() => ExecuteBatchCommandAsync("mute", "Silenciar", true, null), "Comando em lote");
            wrap.Children.Add(btnBatchMute);

            var btnBatchAlert = CreateCompactBatchButton("Avisos", UiStyles.IconBell, "Abrir Central de Avisos em lote para todos os Players marcados");
            btnBatchAlert.Click += (s, e) =>
            {
                var targets = GetSelectedUploadTargets();
                if (targets.Count < 1) return;
                EmergencyAlertRequest alertReq = null;
                if (AlertCenterWindow.ShowForBatch(this, targets.Count, out alertReq) && alertReq != null)
                {
                    RunSafeAsync(() => ExecuteBatchCommandAsync("alert", "Central de Avisos", false, alertReq), "Aviso em lote");
                }
            };
            wrap.Children.Add(btnBatchAlert);

            var btnBatchUpdate = CreateCompactBatchButton("Atualizar", UiStyles.IconUpload, "Atualizar remotamente a versão dos Players marcados");
            btnBatchUpdate.Click += (s, e) => RunSafeAsync(() => StartRemotePlayerUpdateAsync(), "Atualização em lote");
            wrap.Children.Add(btnBatchUpdate);

            root.Children.Add(wrap);
            bar.Child = root;
            return bar;
        }

        private static Button CreateCompactBatchButton(string label, string iconData, string tooltip)
        {
            var btn = UiStyles.CreateGhostButton(label, 22, iconData);
            btn.FontSize = 9.5;
            btn.Padding = new Thickness(5, 0, 5, 0);
            btn.Margin = new Thickness(0, 0, 3, 2);
            btn.ToolTip = tooltip;
            return btn;
        }

        private Border BuildUploadCard()
        {
            var card = UiStyles.CreateCard(new Thickness(12, 9, 12, 9), 6);

            var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Top };

            var hdrDock = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            _lblUploadStatus = new TextBlock
            {
                Text = "",
                FontSize = 11,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            DockPanel.SetDock(_lblUploadStatus, Dock.Right);
            hdrDock.Children.Add(_lblUploadStatus);

            hdrDock.Children.Add(UiStyles.CreateSectionHeader("ENVIAR NOVA MÍDIA", UiStyles.IconUpload, Theme.TextSecondaryBrush));
            panel.Children.Add(hdrDock);

            // Dropzone (Arraste um arquivo ou clique para escolher)
            var dropBorder = new Border
            {
                AllowDrop = true,
                Cursor = Cursors.Hand,
                Background = Theme.InputBg,
                BorderBrush = Theme.InputBorderBrush,
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 9, 10, 9),
                Margin = new Thickness(0, 0, 0, 8),
                ToolTip = "Arraste um ou mais vídeos/imagens aqui ou clique para escolher"
            };
            var dropStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var dropIco = UiStyles.CreateVectorIcon(UiStyles.IconUpload, Theme.AccentLabelBrush, 18, 1.75, false);
            dropIco.HorizontalAlignment = HorizontalAlignment.Center;
            dropIco.Margin = new Thickness(0, 0, 0, 3);
            dropStack.Children.Add(dropIco);
            dropStack.Children.Add(new TextBlock
            {
                Text = "Arraste mídias ou clique para escolher",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            _lblSelectedUploadFile = new TextBlock
            {
                Text = "Nenhum arquivo selecionado",
                FontSize = 11,
                Foreground = Theme.TextSecondaryBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 310,
                Margin = new Thickness(0, 2, 0, 0)
            };
            dropStack.Children.Add(_lblSelectedUploadFile);
            dropBorder.Child = dropStack;

            dropBorder.MouseLeftButtonUp += (s, e) => OnBrowseUploadFileClick(s, e);
            dropBorder.DragEnter += (s, e) =>
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effects = DragDropEffects.Copy;
                    dropBorder.BorderBrush = Theme.AccentLabelBrush;
                    dropBorder.Background = Theme.Brush(Theme.RowSelected);
                }
                else
                {
                    e.Effects = DragDropEffects.None;
                }
                e.Handled = true;
            };
            dropBorder.DragLeave += (s, e) =>
            {
                dropBorder.BorderBrush = Theme.InputBorderBrush;
                dropBorder.Background = Theme.InputBg;
            };
            dropBorder.Drop += (s, e) =>
            {
                dropBorder.BorderBrush = Theme.InputBorderBrush;
                dropBorder.Background = Theme.InputBg;
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (files != null && files.Length > 0)
                    {
                        SelectUploadFiles(files);
                    }
                }
                e.Handled = true;
            };
            panel.Children.Add(dropBorder);

            // Compact inline Checkboxes
            var checksWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 7), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };

            _chkPlayImmediately = new CheckBox
            {
                Content = "Reproduzir imediatamente",
                IsChecked = _playImmediatelyChecked,
                Style = UiStyles.CreateNotionCheckBoxStyle(),
                FontWeight = FontWeights.Medium,
                Margin = new Thickness(0, 1, 14, 1),
                ToolTip = "Trocar e reproduzir imediatamente ao enviar"
            };
            _chkPlayImmediately.Checked += (s, e) => { _playImmediatelyChecked = true; };
            _chkPlayImmediately.Unchecked += (s, e) => { _playImmediatelyChecked = false; };
            checksWrap.Children.Add(_chkPlayImmediately);

            _chkOverwrite = new CheckBox
            {
                Content = "Sobrescrever Mídia",
                IsChecked = _overwriteChecked,
                Style = UiStyles.CreateNotionCheckBoxStyle(),
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 1, 0, 1),
                ToolTip = "Substituir arquivo se já existir com o mesmo nome"
            };
            _chkOverwrite.Checked += (s, e) => { _overwriteChecked = true; };
            _chkOverwrite.Unchecked += (s, e) => { _overwriteChecked = false; };
            checksWrap.Children.Add(_chkOverwrite);
            panel.Children.Add(checksWrap);

            _uploadImageDurationsPanel = new StackPanel
            {
                Margin = new Thickness(0, 0, 0, 7),
                Visibility = Visibility.Collapsed
            };
            panel.Children.Add(_uploadImageDurationsPanel);

            // Preview + Cancel selection + Upload action row
            var uploadActionsGrid = new Grid { MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Center };
            uploadActionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            uploadActionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            uploadActionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            uploadActionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            uploadActionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _btnPreviewUpload = UiStyles.CreateGhostButton("Pré-visualizar", 30, UiStyles.IconEye);
            _btnPreviewUpload.FontSize = 11.0;
            _btnPreviewUpload.Padding = new Thickness(10, 0, 10, 0);
            _btnPreviewUpload.IsEnabled = HasValidUploadFiles();
            _btnPreviewUpload.ToolTip = "Abrir pré-visualização em janela pequena para confirmar se a mídia reproduz no motor do Player";
            _btnPreviewUpload.Click += OnPreviewUploadFileClick;
            Grid.SetColumn(_btnPreviewUpload, 0);
            uploadActionsGrid.Children.Add(_btnPreviewUpload);

            _btnCancelUploadSelection = UiStyles.CreateDangerButton("Cancelar", 30, UiStyles.IconClose);
            _btnCancelUploadSelection.FontSize = 11.0;
            _btnCancelUploadSelection.Padding = new Thickness(9, 0, 9, 0);
            _btnCancelUploadSelection.Visibility = HasValidUploadFiles() ? Visibility.Visible : Visibility.Collapsed;
            _btnCancelUploadSelection.ToolTip = "Cancelar e limpar os arquivos selecionados para envio";
            _btnCancelUploadSelection.Click += OnCancelUploadSelectionClick;
            Grid.SetColumn(_btnCancelUploadSelection, 2);
            uploadActionsGrid.Children.Add(_btnCancelUploadSelection);

            _btnUpload = UiStyles.CreateAccentButton("Enviar para o Player", 30, UiStyles.IconUpload);
            _btnUpload.MinWidth = 140;
            _btnUpload.Padding = new Thickness(12, 0, 12, 0);
            _btnUpload.FontSize = 11.0;
            _btnUpload.FontWeight = FontWeights.SemiBold;
            _uploadAccentStyle = _btnUpload.Style;
            _uploadDangerStyle = UiStyles.CreateModernButtonStyle(
                Theme.DangerTint,
                Theme.IsDark ? Color.FromRgb(64, 38, 41) : Color.FromRgb(245, 221, 221),
                Theme.IsDark ? Color.FromRgb(82, 46, 50) : Color.FromRgb(239, 204, 204),
                Theme.Danger,
                6,
                new Thickness(12, 2, 12, 2),
                Theme.IsDark ? Color.FromRgb(117, 61, 64) : Color.FromRgb(220, 169, 169));
            _btnUpload.IsEnabled = false;
            _btnUpload.Click += OnStartUploadClick;
            Grid.SetColumn(_btnUpload, 4);
            uploadActionsGrid.Children.Add(_btnUpload);

            panel.Children.Add(uploadActionsGrid);

            _pbUpload = new ProgressBar
            {
                Height = 4,
                Minimum = 0,
                Maximum = 100,
                IsIndeterminate = true,
                Foreground = Theme.AccentBrush,
                Background = Theme.NeutralBrush(),
                BorderThickness = new Thickness(0),
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 6, 0, 0)
            };
            panel.Children.Add(_pbUpload);

            card.Child = panel;
            return card;
        }

        private FrameworkElement BuildFilesPanel()
        {
            var card = UiStyles.CreateCard(new Thickness(12, 10, 12, 10), 6);
            card.VerticalAlignment = VerticalAlignment.Stretch;

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Header + Folder path + actions
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 1: File list (5 items)
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 2: Paginação
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 3: File action buttons

            // 0: Folder info row
            var folderGrid = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            folderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            folderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var folderInfoPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            folderInfoPanel.Children.Add(UiStyles.CreateSectionHeader("ARQUIVOS NA PASTA", UiStyles.IconFolder, Theme.TextSecondaryBrush));

            _lblCurrentFolder = new TextBlock
            {
                Text = "Pasta: Carregando...",
                FontSize = 11.5,
                Foreground = Theme.TextSecondaryBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 3, 10, 0)
            };
            folderInfoPanel.Children.Add(_lblCurrentFolder);
            Grid.SetColumn(folderInfoPanel, 0);
            folderGrid.Children.Add(folderInfoPanel);

            var folderBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            _btnChangeFolder = UiStyles.CreateGhostButton("Alterar Pasta...", 26, UiStyles.IconFolder);
            _btnChangeFolder.FontSize = 10.5;
            _btnChangeFolder.Padding = new Thickness(8, 0, 8, 0);
            _btnChangeFolder.Click += OnChangeFolderClick;
            folderBtns.Children.Add(_btnChangeFolder);

            _btnRemoteImageDurations = UiStyles.CreateGhostButton("Tempo Imagens", 26, UiStyles.IconImage);
            _btnRemoteImageDurations.FontSize = 10.5;
            _btnRemoteImageDurations.Padding = new Thickness(8, 0, 8, 0);
            _btnRemoteImageDurations.Margin = new Thickness(5, 0, 0, 0);
            _btnRemoteImageDurations.IsEnabled = false;
            _btnRemoteImageDurations.ToolTip = "Definir o tempo padrão e individual de exibição das imagens desta pasta (5s a 45s)";
            _btnRemoteImageDurations.Click += (s, e) => RunSafeAsync(() => ShowRemoteImageDurationDialogAsync(), "Tempo de imagens");
            folderBtns.Children.Add(_btnRemoteImageDurations);

            var btnRefresh = new Button
            {
                Content = UiStyles.CreateVectorIcon(UiStyles.IconRefresh, Theme.TextPrimary, 12.5, 1.75, false),
                Width = 26,
                Height = 26,
                ToolTip = "Recarregar Lista de Mídias",
                Margin = new Thickness(5, 0, 0, 0),
                Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 6, new Thickness(0), Theme.Border)
            };
            btnRefresh.Click += (s, e) => RunSafeAsync(() => RefreshFilesAsync(), "Recarregar mídias");
            folderBtns.Children.Add(btnRefresh);

            Grid.SetColumn(folderBtns, 1);
            folderGrid.Children.Add(folderBtns);

            Grid.SetRow(folderGrid, 0);
            grid.Children.Add(folderGrid);

            // 1: File ListBox (7 itens paginados, alinhado ao layout da esquerda)
            _lstFiles = new ListBox
            {
                Background = Theme.InputBg,
                BorderBrush = Theme.BorderBrush,
                Foreground = Theme.TextPrimary,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(2),
                Margin = new Thickness(0, 0, 0, 0),
                MinHeight = 196,
                VerticalAlignment = VerticalAlignment.Stretch,
                ItemContainerStyle = UiStyles.CreateNotionListItemContainerStyle()
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(_lstFiles, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(_lstFiles, ScrollBarVisibility.Auto);
            _lstFiles.SelectionChanged += (s, e) =>
            {
                bool hasSel = _lstFiles.SelectedItem != null;
                bool canEdit = !_isObserverMode && _api != null && _api.HasValidSession;
                _btnPlaySelected.IsEnabled = hasSel && canEdit;
                _btnDeleteSelected.IsEnabled = hasSel && canEdit;

                foreach (var itemObj in _lstFiles.Items)
                {
                    var itemLbi = itemObj as ListBoxItem;
                    if (itemLbi == null) continue;
                    var rowGrid = itemLbi.Content as Grid;
                    if (rowGrid == null) continue;
                    foreach (var child in rowGrid.Children)
                    {
                        var inlinePanel = child as StackPanel;
                        if (inlinePanel != null && Equals(inlinePanel.Tag, "inlineActions"))
                        {
                            inlinePanel.Visibility = (itemLbi == _lstFiles.SelectedItem && canEdit)
                                ? Visibility.Visible
                                : Visibility.Collapsed;
                        }
                    }
                }
            };
            _lstFiles.MouseDoubleClick += (s, e) =>
            {
                if (_lstFiles.SelectedItem != null && !_isObserverMode)
                {
                    OnPlaySelectedFileClick(s, e);
                }
            };
            Grid.SetRow(_lstFiles, 1);
            grid.Children.Add(_lstFiles);

            // 2: Paginação (conforme o VKS Player)
            _filesPagerBar = new Border
            {
                Margin = new Thickness(0, 8, 0, 0),
                Visibility = Visibility.Collapsed
            };
            var pagerGrid = new Grid();
            pagerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            pagerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pagerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _btnFilesPagePrev = UiStyles.CreateGhostButton("Anterior", 24, UiStyles.IconArrowLeft);
            _btnFilesPagePrev.FontSize = 10.5;
            _btnFilesPagePrev.Padding = new Thickness(8, 0, 8, 0);
            _btnFilesPagePrev.Click += (s, e) =>
            {
                if (_filesCurrentPage > 0)
                {
                    _filesCurrentPage--;
                    RenderFilesPage();
                }
            };
            Grid.SetColumn(_btnFilesPagePrev, 0);
            pagerGrid.Children.Add(_btnFilesPagePrev);

            _lblFilesPageInfo = new TextBlock
            {
                Text = "Página 1 de 1",
                FontSize = 10.5,
                Foreground = Theme.TextSecondaryBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_lblFilesPageInfo, 1);
            pagerGrid.Children.Add(_lblFilesPageInfo);

            _btnFilesPageNext = UiStyles.CreateGhostButton("Próxima", 24, UiStyles.IconNext);
            _btnFilesPageNext.FontSize = 10.5;
            _btnFilesPageNext.Padding = new Thickness(8, 0, 8, 0);
            _btnFilesPageNext.Click += (s, e) =>
            {
                int total = (_lastFolderResponse != null && _lastFolderResponse.Files != null) ? _lastFolderResponse.Files.Count : 0;
                int totalPages = Math.Max(1, (total + FilesPageSize - 1) / FilesPageSize);
                if (_filesCurrentPage < totalPages - 1)
                {
                    _filesCurrentPage++;
                    RenderFilesPage();
                }
            };
            Grid.SetColumn(_btnFilesPageNext, 2);
            pagerGrid.Children.Add(_btnFilesPageNext);

            _filesPagerBar.Child = pagerGrid;
            Grid.SetRow(_filesPagerBar, 2);
            grid.Children.Add(_filesPagerBar);

            // 3: File action buttons  [loop-mode | Tocar Agora | Apagar Arquivo] (centralizado com MaxWidth responsivo)
            var actionsGrid = new Grid { Margin = new Thickness(0, 10, 0, 0), MaxWidth = 440, HorizontalAlignment = HorizontalAlignment.Center };
            actionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            actionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            actionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            actionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Compact loop-mode segmented control (icons + tooltip)
            var loopActHost = new Border
            {
                Background = Theme.InputBg,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(2),
                Height = 30,
                ToolTip = "Modo de repetição"
            };
            var loopActGrid = new UniformGrid { Columns = 2 };

            _radRemoteLoopPlaylist = new RadioButton
            {
                GroupName = "RemoteLoopMode",
                Style = UiStyles.CreateModeSegmentStyle(),
                IsChecked = true,
                Padding = new Thickness(10, 0, 10, 0),
                ToolTip = "Pasta Completa — Reproduz todos os arquivos em sequência contínua.",
                Content = UiStyles.CreateIconTextContent(UiStyles.IconRepeatAll, "Pasta", null, 16, 5, false)
            };
            _radRemoteLoopPlaylist.Click += (s, e) => OnChangeRemoteLoopMode(true);

            _radRemoteLoopSingle = new RadioButton
            {
                GroupName = "RemoteLoopMode",
                Style = UiStyles.CreateModeSegmentStyle(),
                IsChecked = false,
                Padding = new Thickness(10, 0, 10, 0),
                ToolTip = "Arquivo Único — Mantém apenas a mídia selecionada em loop contínuo.",
                Content = UiStyles.CreateIconTextContent(UiStyles.IconRepeatOne, "Único", null, 16, 5, false)
            };
            _radRemoteLoopSingle.Click += (s, e) => OnChangeRemoteLoopMode(false);

            loopActGrid.Children.Add(_radRemoteLoopPlaylist);
            loopActGrid.Children.Add(_radRemoteLoopSingle);
            loopActHost.Child = loopActGrid;
            Grid.SetColumn(loopActHost, 0);
            actionsGrid.Children.Add(loopActHost);

            _btnPlaySelected = UiStyles.CreatePrimaryButton("Tocar Agora", 30, UiStyles.IconPlay);
            _btnPlaySelected.MinWidth = 104;
            _btnPlaySelected.FontSize = 11.0;
            _btnPlaySelected.Padding = new Thickness(10, 1, 10, 1);
            _btnPlaySelected.IsEnabled = false;
            _btnPlaySelected.Click += OnPlaySelectedFileClick;
            Grid.SetColumn(_btnPlaySelected, 2);
            actionsGrid.Children.Add(_btnPlaySelected);

            _btnDeleteSelected = UiStyles.CreateDangerButton("Apagar Arquivo", 30, UiStyles.IconTrash);
            _btnDeleteSelected.FontSize = 11.0;
            _btnDeleteSelected.IsEnabled = false;
            _btnDeleteSelected.Padding = new Thickness(10, 1, 10, 1);
            _btnDeleteSelected.Click += OnDeleteSelectedFileClick;
            Grid.SetColumn(_btnDeleteSelected, 4);
            actionsGrid.Children.Add(_btnDeleteSelected);

            Grid.SetRow(actionsGrid, 3);
            grid.Children.Add(actionsGrid);

            card.Child = grid;
            return card;
        }

        private FrameworkElement BuildFooter()
        {
            var footerBorder = new Border
            {
                Background = Theme.CardBg,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(18, 6, 18, 6),
                MinHeight = 36
            };

            var dock = new DockPanel();

            var lblVersionLeft = new TextBlock
            {
                Text = string.Format("Versão {0} | WJR 2026", AppInfo.Version),
                FontSize = 11.0,
                FontWeight = FontWeights.Medium,
                Foreground = Theme.TextMutedBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(lblVersionLeft, Dock.Left);
            dock.Children.Add(lblVersionLeft);

            _updateFooterBadge = new UpdateFooterBadge(
                () => ApplyReadyRemoteUpdate(this),
                () => ShowRemoteReleaseNotesDialog(this));

            _footerNoticeHost = new Grid
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 12, 0),
                Visibility = Visibility.Collapsed
            };
            _footerNoticeHost.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // 0: bullet
            _footerNoticeHost.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // 1: icon
            _footerNoticeHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // 2: text
            _footerNoticeHost.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // 3: buttons

            var sepDot = new TextBlock
            {
                Text = "•",
                FontSize = 11,
                Foreground = Theme.TextMutedBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            Grid.SetColumn(sepDot, 0);
            _footerNoticeHost.Children.Add(sepDot);

            _footerNoticeIconHost = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            Grid.SetColumn(_footerNoticeIconHost, 1);
            _footerNoticeHost.Children.Add(_footerNoticeIconHost);

            _footerNoticeText = new TextBlock
            {
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(_footerNoticeText, 2);
            _footerNoticeHost.Children.Add(_footerNoticeText);

            _footerNoticeButtons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            Grid.SetColumn(_footerNoticeButtons, 3);
            _footerNoticeHost.Children.Add(_footerNoticeButtons);

            var centerFooterHost = new Grid { VerticalAlignment = VerticalAlignment.Center };
            centerFooterHost.Children.Add(_footerNoticeHost);
            centerFooterHost.Children.Add(_updateFooterBadge.Root);

            var rightFooter = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };

            _operatorPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            _lblOperatorFooter = new TextBlock
            {
                Text = string.Format("Operador: {0} ({1})", _config.ClientName, Environment.MachineName),
                FontSize = 11,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            _operatorPanel.Children.Add(_lblOperatorFooter);

            var btnEditOp = UiStyles.CreateGhostButton("Operador", 22, UiStyles.IconEdit);
            btnEditOp.FontSize = 10.5;
            btnEditOp.Padding = new Thickness(6, 0, 6, 0);
            btnEditOp.Margin = new Thickness(0, 0, 6, 0);
            btnEditOp.ToolTip = "Alterar a identificação deste operador exibida no VKS Player";
            btnEditOp.Click += (s, e) => OnRenameOperatorClick();
            _operatorPanel.Children.Add(btnEditOp);
            rightFooter.Children.Add(_operatorPanel);

            _btnFooterFirewallPending = UiStyles.CreateGhostButton("Firewall pendente · Configurar", 24, UiStyles.IconShield);
            _btnFooterFirewallPending.FontSize = 10.5;
            _btnFooterFirewallPending.Padding = new Thickness(8, 0, 8, 0);
            _btnFooterFirewallPending.Margin = new Thickness(0, 0, 6, 0);
            _btnFooterFirewallPending.Foreground = Theme.WarningBrush;
            _btnFooterFirewallPending.BorderBrush = Theme.WarningBrush;
            _btnFooterFirewallPending.ToolTip = "Firewall do Windows pendente de liberação. Clique para abrir Rede & Firewall.";
            _btnFooterFirewallPending.Visibility = _isFirewallPending ? Visibility.Visible : Visibility.Collapsed;
            _btnFooterFirewallPending.Click += (s, e) => OpenSettingsToTab("Rede & Firewall");
            rightFooter.Children.Add(_btnFooterFirewallPending);

            _btnFixedPassword = UiStyles.CreateGhostButton("Senha Fixa", 24, UiStyles.IconKey);
            _btnFixedPassword.FontSize = 10.5;
            _btnFixedPassword.Padding = new Thickness(8, 0, 8, 0);
            _btnFixedPassword.Margin = new Thickness(0, 0, 6, 0);
            _btnFixedPassword.ToolTip = "Definir ou alterar senha fixa de 8 dígitos para renovação após 30 dias";
            _btnFixedPassword.Visibility = Visibility.Collapsed;
            _btnFixedPassword.Click += OnSetFixedPasswordClick;
            rightFooter.Children.Add(_btnFixedPassword);

            _btnUnpair = UiStyles.CreateDangerButton("Desparear", 24, UiStyles.IconTrash);
            _btnUnpair.FontSize = 10.5;
            _btnUnpair.Padding = new Thickness(8, 0, 8, 0);
            _btnUnpair.ToolTip = "Remover a confiança salva deste Totem";
            _btnUnpair.Visibility = Visibility.Collapsed;
            _btnUnpair.Click += OnUnpairClick;
            rightFooter.Children.Add(_btnUnpair);

            DockPanel.SetDock(rightFooter, Dock.Right);
            dock.Children.Add(rightFooter);

            _lblSessionInfo = new TextBlock
            {
                Text = _config.IsPaired ? string.Format("Token confiável salvo ({0} dias)", AppInfo.TokenValidityDays) : string.Empty,
                FontSize = 11,
                FontWeight = FontWeights.Medium,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(14, 0, 14, 0)
            };
            centerFooterHost.Children.Add(_lblSessionInfo);
            dock.Children.Add(centerFooterHost);

            footerBorder.Child = dock;
            RefreshFooterNotification();
            return footerBorder;
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            if (_telemetryTimer != null) return;

            _telemetryTimer = new DispatcherTimer();
            _telemetryTimer.Interval = TimeSpan.FromMilliseconds(2000);
            _telemetryTimer.Tick += OnTelemetryTick;

            _availabilityTimer = new DispatcherTimer();
            _availabilityTimer.Interval = TimeSpan.FromMilliseconds(15000);
            _availabilityTimer.Tick += (s, ev) => RunSafeAsync(() => RefreshTotemsAvailabilityAsync());
            _availabilityTimer.Start();

            _playbackUiTimer = new DispatcherTimer();
            _playbackUiTimer.Interval = TimeSpan.FromMilliseconds(200);
            _playbackUiTimer.Tick += OnPlaybackUiTick;

            _sessionCountdownTimer = new DispatcherTimer();
            _sessionCountdownTimer.Interval = TimeSpan.FromSeconds(1);
            _sessionCountdownTimer.Tick += OnSessionCountdownTick;

            _autoReconnectTimeoutTimer = new DispatcherTimer();
            _autoReconnectTimeoutTimer.Interval = TimeSpan.FromSeconds(AutoReconnectTimeoutSeconds);
            _autoReconnectTimeoutTimer.Tick += (s, ev) => StopAutoReconnectAndClearSearchInfo();

            _autoReconnectCountdownTimer = new DispatcherTimer();
            _autoReconnectCountdownTimer.Interval = TimeSpan.FromSeconds(1);
            _autoReconnectCountdownTimer.Tick += (s, ev) => UpdateAutoReconnectCountdownText();

            SetConnectionState(false, "Desconectado");
            StartOnlineUpdateMonitor();
            CheckRemoteFirewallPendingAsync();
            if (_lblCurrentFolder != null) _lblCurrentFolder.Text = "Pasta: Clique em \"Parear\" ou \"Buscar\" para iniciar";
            RunSafeAsync(() => RefreshTotemsAvailabilityAsync());
        }

        private void StartOnlineUpdateMonitor()
        {
            if (_updateManager != null) return;
            string updatesDir = Path.Combine(ClientConfig.GetConfigDirectory(), "updates");
            _updateManager = new UpdateManager(
                false,
                updatesDir,
                () => _config == null || _config.AutoCheckUpdates != false,
                action =>
                {
                    if (_isClosing || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
                    Dispatcher.BeginInvoke(action);
                });
            _updateManager.StateChanged += () =>
            {
                RefreshFooterNotification();
                if (_updateManager.IsUpdateReady && !_isClosing)
                {
                    RefreshTotemsPlaylist();
                }
            };
            _updateManager.Start();
        }

        private string GetBestCachedPlayerExePath(out string cachedVersion)
        {
            cachedVersion = string.Empty;
            if (_updateManager != null && !string.IsNullOrEmpty(_updateManager.StagedCompanionExePath) && File.Exists(_updateManager.StagedCompanionExePath))
            {
                cachedVersion = _updateManager.StagedCompanionVersion;
                return _updateManager.StagedCompanionExePath;
            }
            string diskCache = Path.Combine(Path.Combine(ClientConfig.GetConfigDirectory(), "updates"), Path.Combine("player_cache", "VideoKioskSyncPlayer.exe"));
            if (File.Exists(diskCache))
            {
                try
                {
                    var fvi = System.Diagnostics.FileVersionInfo.GetVersionInfo(diskCache);
                    cachedVersion = !string.IsNullOrEmpty(fvi.ProductVersion) ? fvi.ProductVersion.Trim() : (fvi.FileVersion ?? string.Empty);
                }
                catch { }
                return diskCache;
            }
            return null;
        }

        private void ShowRemoteReleaseNotesDialog(Window owner)
        {
            if (_updateManager == null || _updateManager.LatestRelease == null) return;
            var rel = _updateManager.LatestRelease;
            bool canInstall = _updateManager.IsUpdateReady;
            bool shouldInstall = ReleaseNotesWindow.Show(owner ?? this, rel.Version, AppInfo.Version, rel.ReleaseNotes, canInstall);
            if (shouldInstall && canInstall)
            {
                ApplyReadyRemoteUpdate(owner ?? this);
            }
        }

        private void ApplyReadyRemoteUpdate(Window owner)
        {
            if (_updateManager == null || !_updateManager.IsUpdateReady) return;
            string applyErr;
            if (!RemoteUpdateCoordinator.BeginRemoteSelfUpdate(owner ?? this, _updateManager.StagedExePath, out applyErr))
            {
                UiStyles.ShowThemedMessage(owner ?? this, applyErr ?? "Falha ao aplicar atualização.", "Erro na Atualização", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _isClosing = true;
            if (_updateManager != null)
            {
                _updateManager.Dispose();
                _updateManager = null;
            }
            CancelPendingConnectionAttempts();

            var uploadCts = _uploadCts;
            if (uploadCts != null)
            {
                try { uploadCts.Cancel(); } catch { }
            }

            if (_closingCts != null)
            {
                try { _closingCts.Cancel(); } catch { }
                try { _closingCts.Dispose(); } catch { }
                _closingCts = null;
            }

            if (_telemetryTimer != null) _telemetryTimer.Stop();
            if (_availabilityTimer != null) _availabilityTimer.Stop();
            if (_playbackUiTimer != null) _playbackUiTimer.Stop();
            if (_sessionCountdownTimer != null) _sessionCountdownTimer.Stop();
            if (_autoReconnectTimeoutTimer != null) _autoReconnectTimeoutTimer.Stop();
            if (_autoReconnectCountdownTimer != null) _autoReconnectCountdownTimer.Stop();
            if (_inlineAlertTimer != null) _inlineAlertTimer.Stop();

            MediaPreviewWindow.CloseActive();

            var apiToRelease = _api;
            AttachApiClient(null);
            if (apiToRelease != null)
            {
                Task.Run(() =>
                {
                    try { apiToRelease.ReleaseSession(); } catch { }
                });
            }

            CleanupPreviewCacheFilesAsync();
        }

        private async void RunSafeAsync(Func<Task> action, string contextLabel = null)
        {
            if (_isClosing || action == null) return;
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                if (!_isClosing)
                {
                    string prefix = string.IsNullOrEmpty(contextLabel) ? "Erro: " : (contextLabel + ": ");
                    ShowInlineAlert(prefix + ex.Message, true, false);
                }
            }
        }

        private int BeginNewConnectionAttempt(out System.Threading.CancellationToken token)
        {
            _connectionGeneration++;
            if (_connectCts != null)
            {
                try { _connectCts.Cancel(); } catch { }
                try { _connectCts.Dispose(); } catch { }
            }
            _connectCts = new System.Threading.CancellationTokenSource();
            token = _connectCts.Token;
            return _connectionGeneration;
        }

        private void CancelPendingConnectionAttempts()
        {
            _connectionGeneration++;
            if (_connectCts != null)
            {
                try { _connectCts.Cancel(); } catch { }
                try { _connectCts.Dispose(); } catch { }
                _connectCts = null;
            }
        }

        private void AttachApiClient(SyncApiClient api)
        {
            if (_api != null && _apiSessionLostHandler != null)
            {
                _api.SessionLost -= _apiSessionLostHandler;
            }
            _api = api;
            _apiSessionLostHandler = null;
            if (_api != null)
            {
                var capturedApi = _api;
                _apiSessionLostHandler = msg => OnApiSessionLost(capturedApi, msg);
                _api.SessionLost += _apiSessionLostHandler;
            }
        }

        private void OnApiSessionLost(SyncApiClient sourceApi, string message)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_isClosing || _isObserverMode || _api != sourceApi || _api == null) return;
                _isObserverMode = true;
                string msg = string.IsNullOrEmpty(message)
                    ? "Sessão liberada ou expirada no Totem. Clique em \"Assumir Controle\" para operar."
                    : (message + " Clique em \"Assumir Controle\" para operar.");
                ShowObserverBanner(true, msg);
                SetConnectionState(true, string.Format("Observando ({0})", _config.LastKnownIp));
            }));
        }

        private async Task TryConnectWithSavedConfig(int generation = -1)
        {
            if (_isClosing) return;
            System.Threading.CancellationToken unusedToken;
            int gen = generation >= 0 ? generation : BeginNewConnectionAttempt(out unusedToken);
            if (_telemetryTimer != null) _telemetryTimer.Stop();
            SetConnectionState(false, "Conectando (" + _config.LastKnownIp + ")...");

            string expectedBaseUrl = string.Format("https://{0}:{1}",
                string.IsNullOrEmpty(_config.LastKnownIp) ? "localhost" : _config.LastKnownIp,
                _config.HttpPort > 0 ? _config.HttpPort : AppInfo.DefaultHttpPort);
            if (_api == null || !string.Equals(_api.BaseUrl, expectedBaseUrl, StringComparison.OrdinalIgnoreCase))
            {
                AttachApiClient(new SyncApiClient(_config));
            }

            var api = _api;
            if (api == null) return;

            InfoResponse info = null;
            string err = null;
            bool connected = await Task.Run(() => api.TestConnection(out info, out err, 2500));
            if (_isClosing || gen != _connectionGeneration || _api != api) return;

            if (!connected && api.LastErrorWasCertMismatch)
            {
                HandleCertMismatch();
                return;
            }

            bool totemMismatch = connected && info != null &&
                !string.IsNullOrEmpty(_config.PairedTotemId) &&
                !string.IsNullOrEmpty(info.TotemId) &&
                !string.Equals(info.TotemId, _config.PairedTotemId, StringComparison.OrdinalIgnoreCase);

            if (!connected || info == null || totemMismatch)
            {
                await SearchTotemOnLanAsync(false, gen);
                return;
            }

            if (!string.IsNullOrEmpty(info.TotemName))
            {
                _config.PairedTotemName = info.TotemName;
                UpdateTotemTitleDisplay();
            }

            bool acquired = await AcquireSessionAndStartTelemetry(gen);
            if (_isClosing || gen != _connectionGeneration) return;
            if (!acquired && !IsTotemTokenRevoked(GetActiveTotemKey()) && !string.IsNullOrEmpty(_config.PairedTotemId))
            {
                await SearchTotemOnLanAsync(false, gen);
            }
        }

        private async Task SearchTotemOnLanAsync(bool showUnpairedDiscovery = false, int generation = -1)
        {
            if (_isClosing) return;
            if (generation >= 0 && generation != _connectionGeneration) return;
            if (!showUnpairedDiscovery && IsAutoReconnectWindowExpired())
            {
                StopAutoReconnectAndClearSearchInfo();
                return;
            }
            if (_telemetryTimer != null) _telemetryTimer.Stop();

            SetConnectionState(false, "Buscando na rede...");
            ShowOfflineBanner(true, "Buscando VKS Players na rede local...");

            var foundList = await Task.Run(() => DiscoveryClient.DiscoverTotems(2500, AppInfo.DefaultDiscoveryPort, _config.NetworkInterfaceId));
            if (_isClosing) return;
            if (generation >= 0 && generation != _connectionGeneration) return;

            _lastDiscoveredTotems = foundList ?? new System.Collections.Generic.List<DiscoveredTotem>();
            RefreshTotemsPlaylist();
            if (showUnpairedDiscovery)
            {
                RenderNetworkDiscoveryList();
            }

            if (!showUnpairedDiscovery && IsAutoReconnectWindowExpired())
            {
                StopAutoReconnectAndClearSearchInfo();
                return;
            }

            DiscoveredTotem matchedPaired = null;
            if (!string.IsNullOrEmpty(_config.PairedTotemId))
            {
                foreach (var item in _lastDiscoveredTotems)
                {
                    if (item != null && string.Equals(item.TotemId, _config.PairedTotemId, StringComparison.OrdinalIgnoreCase))
                    {
                        matchedPaired = item;
                        break;
                    }
                }
            }

            if (matchedPaired != null && !string.IsNullOrEmpty(matchedPaired.IpAddress))
            {
                string resolvedName = !string.IsNullOrEmpty(matchedPaired.TotemName) ? matchedPaired.TotemName : _config.PairedTotemName;
                int resolvedPort = matchedPaired.HttpPort > 0 ? matchedPaired.HttpPort : _config.HttpPort;

                if (!string.IsNullOrEmpty(_config.ServerProofKey))
                {
                    var probeCfg = new ClientConfig
                    {
                        LastKnownIp = matchedPaired.IpAddress,
                        HttpPort = resolvedPort,
                        CertFingerprint = _config.CertFingerprint,
                        ClientName = _config.ClientName
                    };
                    var probeApi = new SyncApiClient(probeCfg);
                    InfoResponse verifiedInfo = null;
                    string verifyErr = null;
                    bool verified = await Task.Run(() => probeApi.VerifyTotemIdentity(_config.PairedTotemId, _config.ServerProofKey, out verifiedInfo, out verifyErr));
                    if (_isClosing || generation != _connectionGeneration) return;
                    if (!verified && probeApi.LastErrorWasCertMismatch)
                    {
                        HandleCertMismatch();
                        return;
                    }
                    if (!verified)
                    {
                        SetConnectionState(false, "Identidade do Player não verificada (" + (verifyErr ?? "spoofing") + ")");
                        ShowOfflineBanner(true, "Resposta de descoberta rejeitada: falha na verificação criptográfica do Player.");
                        return;
                    }
                    if (verifiedInfo != null && !string.IsNullOrEmpty(verifiedInfo.TotemName))
                    {
                        resolvedName = verifiedInfo.TotemName;
                    }
                }

                _config.UpsertSavedTotem(_config.PairedTotemId, resolvedName, matchedPaired.IpAddress, resolvedPort, _config.AuthToken, _config.ServerProofKey, _config.CertFingerprint);
                if (!string.IsNullOrEmpty(resolvedName))
                {
                    UpdateTotemTitleDisplay();
                }

                _consecutiveTelemetryFailures = 0;
                ShowOfflineBanner(false);
                SetConnectionState(false, "Player reencontrado em " + matchedPaired.IpAddress + "...");

                AttachApiClient(new SyncApiClient(_config));
                await AcquireSessionAndStartTelemetry(generation);
            }
            else
            {
                var unpaired = _config != null ? _config.FilterUnpairedTotems(_lastDiscoveredTotems) : _lastDiscoveredTotems;
                SetConnectionState(false, "Player offline");
                if (showUnpairedDiscovery && unpaired != null && unpaired.Count > 0)
                {
                    ShowOfflineBanner(true, string.Format("Player salvo offline, mas {0} player(s) disponível(is) foram listados em \"VKS Players\".", unpaired.Count));
                }
                else
                {
                    ShowOfflineBanner(true, "VKS Player não encontrado na rede local. Verifique se o Player está aberto.");
                }
            }
        }

        private void BeginAutoReconnectWindowIfNeeded()
        {
            if (_autoReconnectWindowStartUtc.HasValue) return;
            _autoReconnectWindowStartUtc = DateTime.UtcNow;
            if (_autoReconnectTimeoutTimer != null)
            {
                _autoReconnectTimeoutTimer.Stop();
                _autoReconnectTimeoutTimer.Start();
            }
            if (_autoReconnectCountdownTimer != null)
            {
                _autoReconnectCountdownTimer.Stop();
                _autoReconnectCountdownTimer.Start();
            }
            UpdateAutoReconnectCountdownText();
        }

        private void UpdateAutoReconnectCountdownText()
        {
            if (!_autoReconnectWindowStartUtc.HasValue || _lblOfflineBannerText == null) return;
            int remaining = AutoReconnectTimeoutSeconds - (int)Math.Floor((DateTime.UtcNow - _autoReconnectWindowStartUtc.Value).TotalSeconds);
            if (remaining <= 0)
            {
                StopAutoReconnectAndClearSearchInfo();
                return;
            }
            _lblOfflineBannerText.Text = string.Format("Conexão perdida · Reconectando ({0}s)", remaining);
            _offlineMessage = _lblOfflineBannerText.Text;
            RefreshFooterNotification();
        }

        private bool IsAutoReconnectWindowExpired()
        {
            return _autoReconnectWindowStartUtc.HasValue &&
                   (DateTime.UtcNow - _autoReconnectWindowStartUtc.Value).TotalSeconds >= AutoReconnectTimeoutSeconds;
        }

        private void ResetAutoReconnectWindow()
        {
            _autoReconnectWindowStartUtc = null;
            if (_autoReconnectTimeoutTimer != null) _autoReconnectTimeoutTimer.Stop();
            if (_autoReconnectCountdownTimer != null) _autoReconnectCountdownTimer.Stop();
        }

        private void StopAutoReconnectAndClearSearchInfo()
        {
            CancelPendingConnectionAttempts();
            ResetAutoReconnectWindow();
            _consecutiveTelemetryFailures = 0;
            _isReconnecting = false;
            if (_telemetryTimer != null) _telemetryTimer.Stop();
            if (_isClosing) return;

            ShowOfflineBanner(false);
            if (!_lastConnectedState)
            {
                SetConnectionState(false, "Desconectado");
            }
        }

        private async Task TryReconnectAsync(bool forceRestart = false)
        {
            if (_isClosing) return;
            if (!forceRestart && _isReconnecting) return;

            System.Threading.CancellationToken connectToken;
            int gen = BeginNewConnectionAttempt(out connectToken);

            _isReconnecting = true;
            _lastAutoReconnectAttemptUtc = DateTime.UtcNow;
            if (forceRestart)
            {
                ResetAutoReconnectWindow();
            }
            BeginAutoReconnectWindowIfNeeded();
            if (_telemetryTimer != null) _telemetryTimer.Stop();

            try
            {
                _consecutiveTelemetryFailures = 0;
                await TryConnectWithSavedConfig(gen);
            }
            finally
            {
                if (gen == _connectionGeneration)
                {
                    _isReconnecting = false;
                    if (!_isClosing && !_lastConnectedState)
                    {
                        if (IsAutoReconnectWindowExpired())
                        {
                            StopAutoReconnectAndClearSearchInfo();
                        }
                        else if (_autoReconnectWindowStartUtc.HasValue && _config.IsPaired && _api != null && _telemetryTimer != null && !_telemetryTimer.IsEnabled)
                        {
                            _telemetryTimer.Start();
                        }
                    }
                }
            }
        }

        private async Task<bool> AcquireSessionAndStartTelemetry(int generation = -1)
        {
            if (_isClosing || _api == null) return false;
            if (generation >= 0 && generation != _connectionGeneration) return false;

            var api = _api;
            string err = null;
            bool isReadOnly = false;
            string activeOp = null;
            bool acquired = await Task.Run(() => api.AcquireSession(out isReadOnly, out activeOp, out err));
            if (_isClosing || _api != api || (generation >= 0 && generation != _connectionGeneration)) return false;

            if (!acquired)
            {
                if (api.LastErrorWasCertMismatch)
                {
                    HandleCertMismatch();
                    return false;
                }
                if (IsUnauthorizedOrUnpairedError(api, err))
                {
                    HandleRevokedToken(GetActiveTotemKey());
                    return false;
                }
                SetConnectionState(false, "Falha de conexão");
                ShowOfflineBanner(true, err ?? "Não foi possível conectar ao Totem.");
                return false;
            }

            string activeTotemKey = GetActiveTotemKey();
            ClearTotemTokenRevoked(activeTotemKey);
            SetTotemUploadState(activeTotemKey, null);
            ResetAutoReconnectWindow();
            _consecutiveTelemetryFailures = 0;
            ShowOfflineBanner(false);

            var sessInfo = api.LastSessionInfo;
            if (isReadOnly)
            {
                _isObserverMode = true;
                string obsText = FormatObserverBannerText(
                    activeOp,
                    sessInfo != null ? sessInfo.QueuePosition : 2,
                    sessInfo != null ? sessInfo.ConnectedCount : 2,
                    sessInfo != null ? sessInfo.MaxConnections : AppInfo.MaxConcurrentConnections,
                    sessInfo != null ? sessInfo.SessionRemainingSeconds : 0);
                ShowObserverBanner(true, obsText);
                SetConnectionState(true, string.Format("Observando ({0})", _config.LastKnownIp));
            }
            else
            {
                _userReleasedControl = false;
                _isObserverMode = false;
                ShowObserverBanner(false);
                SetConnectionState(true, string.Format("Conectado ({0})", _config.LastKnownIp));
            }

            if (sessInfo != null)
            {
                UpdateSessionInfoFooter(
                    sessInfo.SessionRemainingSeconds,
                    sessInfo.TokenRemainingDays,
                    sessInfo.TokenExpiresAt,
                    sessInfo.QueuePosition,
                    sessInfo.ConnectedCount,
                    sessInfo.MaxConnections);
            }

            ApplyControlPermissions();
            await RefreshFilesAsync();
            if (_isClosing || _api != api || (generation >= 0 && generation != _connectionGeneration)) return false;

            if (_telemetryTimer != null) _telemetryTimer.Start();
            RunSafeAsync(() => CheckRemotePackageUpdateAsync(api));
            return true;
        }

        private void OnPlaybackUiTick(object sender, EventArgs e)
        {
            if (_isClosing || !_lastConnectedState || !_isPlaying || _syncedDurationSeconds <= 0 || _syncedAtUtc == DateTime.MinValue)
            {
                if (_playbackUiTimer != null && _playbackUiTimer.IsEnabled) _playbackUiTimer.Stop();
                return;
            }
            double elapsed = (DateTime.UtcNow - _syncedAtUtc).TotalSeconds;
            double livePos = Math.Min(_syncedDurationSeconds, Math.Max(0, _syncedPositionSeconds + elapsed));
            if (_pbPlayback != null)
            {
                _pbPlayback.Value = livePos;
            }
            if (_lblTimeProgress != null)
            {
                var posTs = TimeSpan.FromSeconds(livePos);
                var durTs = TimeSpan.FromSeconds(_syncedDurationSeconds);
                _lblTimeProgress.Text = string.Format("{0:D2}:{1:D2} / {2:D2}:{3:D2}",
                    (int)posTs.TotalMinutes, posTs.Seconds,
                    (int)durTs.TotalMinutes, durTs.Seconds);
            }
        }

        private async void OnTelemetryTick(object sender, EventArgs e)
        {
            if (_isClosing || _isReconnecting || _isHeartbeatRunning || _isUpdatingPlayers || _api == null) return;
            _isHeartbeatRunning = true;

            try
            {
                var currentApi = _api;
                StatusResponse status = null;
                string err = null;
                var rttWatch = System.Diagnostics.Stopwatch.StartNew();
                bool ok = await Task.Run(() => currentApi.GetStatus(out status, out err));
                rttWatch.Stop();
                _lastStatusRttSeconds = rttWatch.Elapsed.TotalSeconds;

                if (_isClosing || _api != currentApi || _api == null) return;

                if (!ok || status == null)
                {
                    if (_isUploading || _isUpdatingPlayers) return;
                    if (currentApi.LastErrorWasCertMismatch)
                    {
                        currentApi.ClearLocalSession(false, null);
                        HandleCertMismatch();
                        return;
                    }
                    if (IsUnauthorizedOrUnpairedError(currentApi, err))
                    {
                        if (_telemetryTimer != null) _telemetryTimer.Stop();
                        currentApi.ClearLocalSession(false, null);
                        _isObserverMode = false;
                        ShowObserverBanner(false);
                        HandleRevokedToken(GetActiveTotemKey());
                        return;
                    }

                    _consecutiveTelemetryFailures++;
                    if (_consecutiveTelemetryFailures >= 2)
                    {
                        BeginAutoReconnectWindowIfNeeded();
                        if (IsAutoReconnectWindowExpired())
                        {
                            StopAutoReconnectAndClearSearchInfo();
                            return;
                        }
                        MarkActiveTotemAvailability(false);
                        ShowObserverBanner(false);
                        SetConnectionState(false, "Conexão perdida");
                        ShowOfflineBanner(true, "Conexão perdida com o Totem (" + _config.LastKnownIp + "). Tentando reconectar...");
                        RefreshTotemsPlaylist();
                        RunSafeAsync(() => RefreshTotemsAvailabilityAsync());
                        if (!_isReconnecting && (DateTime.UtcNow - _lastAutoReconnectAttemptUtc).TotalSeconds >= 10)
                        {
                            RunSafeAsync(() => TryReconnectAsync());
                        }
                    }
                    return;
                }

                if (_consecutiveTelemetryFailures > 0 || _offlineBannerShown || _autoReconnectWindowStartUtc.HasValue)
                {
                    ResetAutoReconnectWindow();
                    _consecutiveTelemetryFailures = 0;
                    ShowOfflineBanner(false);
                    SetConnectionState(true, string.Format(_isObserverMode ? "Observando ({0})" : "Conectado ({0})", _config.LastKnownIp));
                }

                if (!string.IsNullOrEmpty(status.TotemName) && !string.Equals(status.TotemName, _config.PairedTotemName, StringComparison.OrdinalIgnoreCase))
                {
                    _config.UpsertSavedTotem(_config.PairedTotemId, status.TotemName, _config.LastKnownIp, _config.HttpPort, _config.AuthToken);
                    UpdateTotemTitleDisplay();
                }

                if (_isObserverMode && status.IsSessionOwner && !_userReleasedControl)
                {
                    if (!string.IsNullOrEmpty(status.PromotedSessionId))
                    {
                        currentApi.PromoteLocalSession(status.PromotedSessionId);
                    }
                    _isObserverMode = false;
                    ShowObserverBanner(false);
                    SetConnectionState(true, string.Format("Conectado ({0})", _config.LastKnownIp));
                    ApplyControlPermissions();
                }
                else if (!_isObserverMode && !status.IsSessionOwner)
                {
                    if (!status.HasActiveSession && !status.IsInPriorityGrace)
                    {
                        if (_telemetryTimer != null) _telemetryTimer.Stop();
                        currentApi.ClearLocalSession(false, null);
                        _isObserverMode = false;
                        ShowObserverBanner(false);
                        ShowOfflineBanner(false);
                        SetConnectionState(false, "Desconectado");
                        SetTotemRowNotice(GetActiveTotemKey(), "Sessão liberada", false, 6);
                        RefreshTotemsPlaylist();
                        ShowInlineAlert("Sessão liberada pelo VKS Player. Clique em \"Conectar\" para operar novamente.", true, false);
                        return;
                    }

                    currentApi.ClearLocalSession(true, status.ActiveClientName);
                    _isObserverMode = true;
                    string lostMsg;
                    if (status.IsInPriorityGrace && status.PriorityGraceRemainingSeconds > 0)
                    {
                        lostMsg = string.Format(
                            "Sessão de 15 min expirada! Você tem {0}s de prioridade para clicar em \"Assumir Controle\" (sem precisar de PIN).",
                            status.PriorityGraceRemainingSeconds);
                    }
                    else
                    {
                        lostMsg = FormatObserverBannerText(status.ActiveClientName, status.QueuePosition, status.ConnectedCount, status.MaxConnections, status.SessionRemainingSeconds, status.PriorityGraceRemainingSeconds);
                    }
                    ShowObserverBanner(true, lostMsg);
                    SetConnectionState(true, string.Format("Observando ({0})", _config.LastKnownIp));
                    ApplyControlPermissions();
                }
                else if (_isObserverMode)
                {
                    string obsMsg;
                    if (status.IsInPriorityGrace && status.PriorityGraceRemainingSeconds > 0)
                    {
                        obsMsg = string.Format(
                            "Modo Observador ({0}º da fila) — Sessão anterior expirou. Aguardando reconexão prioritária ({1}s)...",
                            Math.Max(1, status.QueuePosition),
                            status.PriorityGraceRemainingSeconds);
                    }
                    else if (!status.HasActiveSession)
                    {
                        obsMsg = "O Totem está livre! Clique em \"Assumir Controle\" para operar.";
                    }
                    else
                    {
                        obsMsg = FormatObserverBannerText(status.ActiveClientName, status.QueuePosition, status.ConnectedCount, status.MaxConnections, status.SessionRemainingSeconds, status.PriorityGraceRemainingSeconds);
                    }
                    ShowObserverBanner(true, obsMsg);
                }

                UpdateStatusUi(status);
            }
            catch
            {
                if (_isClosing || _isUploading || _isUpdatingPlayers) return;
                _consecutiveTelemetryFailures++;
                if (_consecutiveTelemetryFailures >= 5)
                {
                    BeginAutoReconnectWindowIfNeeded();
                    if (IsAutoReconnectWindowExpired())
                    {
                        StopAutoReconnectAndClearSearchInfo();
                        return;
                    }
                    ShowObserverBanner(false);
                    SetConnectionState(false, "Falha de comunicação");
                    ShowOfflineBanner(true, "Falha ao se comunicar com o Totem. Tentando reconectar...");
                    if (!_isReconnecting && (DateTime.UtcNow - _lastAutoReconnectAttemptUtc).TotalSeconds >= 10)
                    {
                        RunSafeAsync(() => TryReconnectAsync());
                    }
                }
            }
            finally
            {
                _isHeartbeatRunning = false;
            }
        }

        private void UpdateStatusUi(StatusResponse s)
        {
            _lastStatus = s;
            _isPlaying = s.IsPlaying;
            _isMuted = s.IsMuted;

            bool displayFallback = s.SelectedDisplayIndex >= 0 && s.DisplayCount > 0 && s.SelectedDisplayIndex >= s.DisplayCount;
            bool folderEmpty = s.FolderEmptyWarning || (s.MediaCount == 0 && !string.IsNullOrEmpty(s.FolderPath));
            bool hasActiveAlert = !string.IsNullOrEmpty(s.ActiveAlertTitle);

            if (_lblNowPlaying != null)
            {
                if (string.IsNullOrEmpty(s.CurrentFileName) && string.IsNullOrEmpty(s.CurrentFile) && folderEmpty)
                {
                    _lblNowPlaying.Text = "Pasta configurada está vazia (nenhuma mídia)";
                }
                else
                {
                    _lblNowPlaying.Text = string.IsNullOrEmpty(s.CurrentFileName)
                        ? (string.IsNullOrEmpty(s.CurrentFile) ? "Nenhuma mídia em reprodução" : s.CurrentFile)
                        : s.CurrentFileName;
                }
            }

            if (_btnAlertCenter != null)
            {
                if (hasActiveAlert)
                {
                    _btnAlertCenter.ToolTip = "Aviso ativo: " + s.ActiveAlertTitle + " — Clique para gerenciar na Central de Avisos";
                }
                else if (s.ScheduledAlertCount > 0)
                {
                    _btnAlertCenter.ToolTip = string.Format("{0} aviso(s) agendado(s) — Clique para gerenciar na Central de Avisos", s.ScheduledAlertCount);
                }
                else
                {
                    _btnAlertCenter.ToolTip = "Gerenciar avisos ativos, fila, agendados (edição/tags), modelos e mensagem padrão";
                }
            }

            if (_lblHealthTelemetry != null)
            {
                var parts = new System.Collections.Generic.List<string>();
                bool lowDisk = s.DiskFreeBytes > 0 && s.DiskFreeBytes < (2L * 1024L * 1024L * 1024L);
                if (s.DiskFreeBytes > 0)
                {
                    parts.Add(string.Format("Disco livre: {0:0.0} GB", s.DiskFreeBytes / (1024.0 * 1024.0 * 1024.0)));
                }
                if (s.UptimeSeconds > 0)
                {
                    long up = s.UptimeSeconds;
                    parts.Add(up >= 3600
                        ? string.Format("Uptime: {0}h{1:D2}m", up / 3600, (up % 3600) / 60)
                        : string.Format("Uptime: {0}m", up / 60));
                }
                if (displayFallback)
                {
                    parts.Add("Monitor salvo desconectado (fallback primário)");
                }
                if (folderEmpty)
                {
                    parts.Add("Pasta vazia");
                }
                if (hasActiveAlert)
                {
                    parts.Add("Aviso ativo: " + s.ActiveAlertTitle);
                }
                if (s.ScheduledAlertCount > 0)
                {
                    parts.Add(string.Format("{0} aviso(s) agendado(s)", s.ScheduledAlertCount));
                }
                if (parts.Count > 0)
                {
                    _lblHealthTelemetry.Text = string.Join("  •  ", parts.ToArray());
                    _lblHealthTelemetry.Foreground = (lowDisk || displayFallback || folderEmpty || hasActiveAlert)
                        ? Theme.WarningBrush
                        : Theme.TextMutedBrush;
                    _lblHealthTelemetry.Visibility = Visibility.Visible;
                }
                else
                {
                    _lblHealthTelemetry.Visibility = Visibility.Collapsed;
                }
            }

            if (s.DurationSeconds > 0)
            {
                double compensatedPos = s.PositionSeconds + (_isPlaying ? (_lastStatusRttSeconds * 0.5) : 0.0);
                compensatedPos = Math.Max(0, Math.Min(compensatedPos, s.DurationSeconds));
                _syncedPositionSeconds = compensatedPos;
                _syncedDurationSeconds = s.DurationSeconds;
                _syncedAtUtc = DateTime.UtcNow;

                _pbPlayback.Visibility = Visibility.Visible;
                _pbPlayback.Maximum = s.DurationSeconds;
                _pbPlayback.Value = compensatedPos;
                var posTs = TimeSpan.FromSeconds(compensatedPos);
                _lblTimeProgress.Text = string.Format("{0:D2}:{1:D2} / {2}", (int)posTs.TotalMinutes, posTs.Seconds, s.DurationText ?? "00:00");

                if (_playbackUiTimer != null)
                {
                    if (_isPlaying && !_playbackUiTimer.IsEnabled) _playbackUiTimer.Start();
                    else if (!_isPlaying && _playbackUiTimer.IsEnabled) _playbackUiTimer.Stop();
                }
            }
            else
            {
                _syncedPositionSeconds = 0;
                _syncedDurationSeconds = 0;
                if (_playbackUiTimer != null && _playbackUiTimer.IsEnabled) _playbackUiTimer.Stop();
                _pbPlayback.Value = 0;
                _pbPlayback.Visibility = Visibility.Hidden;
                _lblTimeProgress.Text = string.IsNullOrEmpty(s.PositionText) ? "00:00 / 00:00" : s.PositionText;
            }

            _isKioskOpen = s.IsKioskOpen;
            UpdateRemoteKioskToggleButton(_isKioskOpen);

            if (!_lastUiIsPlaying.HasValue || _lastUiIsPlaying.Value != _isPlaying)
            {
                _lastUiIsPlaying = _isPlaying;
                if (_isPlaying)
                {
                    UiStyles.UpdateStatusBadge(_badgePlaying, Theme.SuccessTint, Theme.Success, Theme.Success, "REPRODUZINDO");
                    if (_btnPlayPause != null)
                    {
                        _btnPlayPause.Content = UiStyles.CreateVectorIcon(UiStyles.IconPause, Theme.AccentTextBrush, 14, 1.85, false);
                        _btnPlayPause.ToolTip = "Pausar";
                    }
                }
                else
                {
                    UiStyles.UpdateStatusBadge(_badgePlaying, Theme.WarningTint, Theme.Warning, Theme.Warning, "PAUSADO");
                    if (_btnPlayPause != null)
                    {
                        _btnPlayPause.Content = UiStyles.CreateVectorIcon(UiStyles.IconPlay, Theme.AccentTextBrush, 14, 1.85, false);
                        _btnPlayPause.ToolTip = "Reproduzir";
                    }
                }
            }

            if (_btnMute != null && (!_lastUiIsMuted.HasValue || _lastUiIsMuted.Value != _isMuted))
            {
                _lastUiIsMuted = _isMuted;
                _btnMute.Content = UiStyles.CreateVectorIcon(
                    _isMuted ? UiStyles.IconVolumeOff : UiStyles.IconVolumeOn,
                    _isMuted ? Theme.DangerBrush : Theme.SuccessBrush,
                    15,
                    1.85,
                    false);
                _btnMute.ToolTip = _isMuted ? "Som desativado (Mudo) — Clique para ativar" : "Som ativo — Clique para silenciar";
            }

            _isUpdatingConfigUi = true;
            try
            {
                bool isAndroidTv = string.Equals(s.Platform, "AndroidTV", StringComparison.OrdinalIgnoreCase);
                if (!string.IsNullOrEmpty(s.Platform) && _config != null)
                {
                    var activeObj = _config.FindSavedTotem(_config.PairedTotemId, _config.LastKnownIp);
                    string pKey = activeObj != null ? GetTotemUploadStateKey(activeObj) : (!string.IsNullOrEmpty(_config.PairedTotemId) ? _config.PairedTotemId : _config.LastKnownIp);
                    if (!string.IsNullOrEmpty(pKey))
                    {
                        lock (_totemAvailabilityLock) { _totemKnownPlatforms[pKey] = s.Platform; }
                    }
                }
                if (_radRemoteModeDesktop != null)
                {
                    _radRemoteModeDesktop.Visibility = isAndroidTv ? Visibility.Collapsed : Visibility.Visible;
                }
                if (_btnRemoteInfo != null)
                {
                    _btnRemoteInfo.ToolTip = isAndroidTv
                        ? "Configuração remota de inicialização do Android TV:\n• Desligado: App normal (não roda em segundo plano ao sair).\n• Kiosk: Launcher padrão com serviço ativo em segundo plano."
                        : "Configuração remota de inicialização do Totem:\n• Desligado: Sem inicialização no logon.\n• Kiosk: Substitui o Explorer (tela cheia exclusiva).\n• Área de Trabalho: Inicia sobre o Explorer no logon.";
                }
                if (_radRemoteModeOff != null)
                {
                    _radRemoteModeOff.ToolTip = isAndroidTv
                        ? "App normal — encerra serviço em segundo plano ao sair."
                        : "O VKS Player não inicia automaticamente no logon.";
                }
                if (_radRemoteModeKiosk != null)
                {
                    _radRemoteModeKiosk.ToolTip = isAndroidTv
                        ? "Define o VKS Player como Launcher padrão e mantém serviço ativo em segundo plano."
                        : "Substitui o Windows Explorer no logon (tela cheia exclusiva).";
                }

                string mode = s.StartupMode ?? "Normal";
                if (isAndroidTv && string.Equals(mode, "Task", StringComparison.OrdinalIgnoreCase))
                {
                    mode = "Normal";
                }
                bool startupChanged = !string.Equals(_lastUiStartupMode, mode, StringComparison.OrdinalIgnoreCase);
                if (string.Equals(mode, "Kiosk", StringComparison.OrdinalIgnoreCase))
                {
                    if (_radRemoteModeKiosk != null && _radRemoteModeKiosk.IsChecked != true) _radRemoteModeKiosk.IsChecked = true;
                    if (startupChanged)
                    {
                        UiStyles.UpdateStatusBadge(_badgeRemoteStartup, Theme.SuccessTint, Theme.Success, Theme.Success, "Kiosk Ativo");
                    }
                }
                else if (string.Equals(mode, "Task", StringComparison.OrdinalIgnoreCase))
                {
                    if (_radRemoteModeDesktop != null && _radRemoteModeDesktop.IsChecked != true) _radRemoteModeDesktop.IsChecked = true;
                    if (startupChanged)
                    {
                        Color desktopBg = Theme.IsDark ? Color.FromRgb(13, 42, 66) : Color.FromRgb(230, 240, 250);
                        UiStyles.UpdateStatusBadge(_badgeRemoteStartup, desktopBg, Theme.AccentLabel, Theme.AccentLabel, "Área de Trabalho");
                    }
                }
                else
                {
                    if (_radRemoteModeOff != null && _radRemoteModeOff.IsChecked != true) _radRemoteModeOff.IsChecked = true;
                    if (startupChanged)
                    {
                        UiStyles.UpdateStatusBadge(_badgeRemoteStartup, Theme.DangerTint, Theme.Danger, Theme.Danger, "Desativada");
                    }
                }
                _lastUiStartupMode = mode;

                bool isPlaylist = s.PlaylistMode && !s.LoopSingle;
                if (_radRemoteLoopPlaylist != null && _radRemoteLoopPlaylist.IsChecked != isPlaylist) _radRemoteLoopPlaylist.IsChecked = isPlaylist;
                if (_radRemoteLoopSingle != null && _radRemoteLoopSingle.IsChecked != !isPlaylist) _radRemoteLoopSingle.IsChecked = !isPlaylist;

                if (s.ImageDisplaySeconds >= 5 && s.ImageDisplaySeconds <= 45)
                {
                    _remoteImageDurationSeconds = SnapRemoteImageSecondsStep5(s.ImageDisplaySeconds);
                }
            }
            finally
            {
                _isUpdatingConfigUi = false;
            }

            UpdateSessionInfoFooter(
                s.SessionRemainingSeconds,
                s.TokenRemainingDays,
                s.TokenExpiresAt,
                s.QueuePosition,
                s.ConnectedCount,
                s.MaxConnections,
                s.PriorityGraceRemainingSeconds);

            if (!string.IsNullOrEmpty(s.FolderPath) &&
                !string.Equals(s.FolderPath, _currentTotemFolder, StringComparison.OrdinalIgnoreCase) &&
                !_isRefreshingFiles)
            {
                RunSafeAsync(() => RefreshFilesAsync());
            }
        }

        private void SyncRemoteConfigRadiosFromLastStatus()
        {
            _isUpdatingConfigUi = true;
            try
            {
                string mode = (_lastStatus != null && !string.IsNullOrEmpty(_lastStatus.StartupMode))
                    ? _lastStatus.StartupMode
                    : "Normal";
                if (string.Equals(mode, "Kiosk", StringComparison.OrdinalIgnoreCase))
                {
                    if (_radRemoteModeKiosk != null) _radRemoteModeKiosk.IsChecked = true;
                }
                else if (string.Equals(mode, "Task", StringComparison.OrdinalIgnoreCase))
                {
                    if (_radRemoteModeDesktop != null) _radRemoteModeDesktop.IsChecked = true;
                }
                else
                {
                    if (_radRemoteModeOff != null) _radRemoteModeOff.IsChecked = true;
                }

                bool isPlaylist = _lastStatus == null || (_lastStatus.PlaylistMode && !_lastStatus.LoopSingle);
                if (_radRemoteLoopPlaylist != null) _radRemoteLoopPlaylist.IsChecked = isPlaylist;
                if (_radRemoteLoopSingle != null) _radRemoteLoopSingle.IsChecked = !isPlaylist;
            }
            finally
            {
                _isUpdatingConfigUi = false;
            }
        }

        private void ResetActivePlayerUiState(string folderMessage = null)
        {
            _lastStatus = null;
            _lastFolderResponse = null;
            _currentTotemFolder = null;
            _filesCurrentPage = 0;
            _isPlaying = false;
            _isMuted = false;
            _isKioskOpen = false;
            _lastRemoteKioskOpenState = null;
            _lastUiIsPlaying = null;
            _lastUiIsMuted = null;
            _lastUiStartupMode = null;
            _lastUiRenewalBtnState = null;
            _oneMinuteReminderShownForSession = false;
            _renewalPromptShownForSession = false;
            _syncedPositionSeconds = 0;
            _syncedDurationSeconds = 0;
            _syncedAtUtc = DateTime.MinValue;

            if (_playbackUiTimer != null && _playbackUiTimer.IsEnabled) _playbackUiTimer.Stop();
            if (_pbPlayback != null)
            {
                _pbPlayback.Value = 0;
                _pbPlayback.Visibility = Visibility.Hidden;
            }
            if (_lblNowPlaying != null) _lblNowPlaying.Text = "Nenhuma mídia em reprodução";
            if (_lblHealthTelemetry != null) _lblHealthTelemetry.Visibility = Visibility.Collapsed;
            if (_lblTimeProgress != null) _lblTimeProgress.Text = "00:00 / 00:00";
            if (_badgePlaying != null)
            {
                UiStyles.UpdateStatusBadge(_badgePlaying, Theme.Neutral, Theme.TextMuted, Theme.TextMuted, "PARADO");
            }
            if (_btnPlayPause != null)
            {
                _btnPlayPause.Content = UiStyles.CreateVectorIcon(UiStyles.IconPause, Theme.AccentTextBrush, 13.5, 1.9, false);
                _btnPlayPause.ToolTip = "Pausar";
            }
            if (_btnMute != null)
            {
                _btnMute.Content = UiStyles.CreateVectorIcon(UiStyles.IconVolumeOn, Theme.SuccessBrush, 14.5, 1.85, false);
                _btnMute.ToolTip = "Alternar Som (Mudo / Ligado)";
            }
            if (_badgeRemoteStartup != null)
            {
                UiStyles.UpdateStatusBadge(_badgeRemoteStartup, Theme.DangerTint, Theme.Danger, Theme.Danger, "Desativada");
            }
            UpdateRemoteKioskToggleButton(false);
            SyncRemoteConfigRadiosFromLastStatus();

            if (_lstFiles != null) _lstFiles.Items.Clear();
            if (_filesPagerBar != null) _filesPagerBar.Visibility = Visibility.Collapsed;
            if (_btnPlaySelected != null) _btnPlaySelected.IsEnabled = false;
            if (_btnDeleteSelected != null) _btnDeleteSelected.IsEnabled = false;
            if (folderMessage != null && _lblCurrentFolder != null)
            {
                _lblCurrentFolder.Text = folderMessage;
                _lblCurrentFolder.ToolTip = null;
            }
        }

        private static string FormatObserverBannerText(string activeOp, int queuePos, int connectedCount, int maxConn, int remainingSec, int priorityGraceSec = 0)
        {
            if (priorityGraceSec > 0)
            {
                return string.Format(
                    "Modo Observador ({0}º da fila) — Aguardando reconexão prioritária do operador anterior ({1}s).",
                    Math.Max(1, queuePos), priorityGraceSec);
            }
            string opName = string.IsNullOrEmpty(activeOp) ? "Remoto" : activeOp;
            string queueInfo = queuePos > 1
                ? string.Format("{0}º da fila", queuePos)
                : "Modo Leitura";
            string connInfo = connectedCount > 0 && maxConn > 0
                ? string.Format(" • {0}/{1}", connectedCount, maxConn)
                : string.Empty;
            string timeInfo = remainingSec > 0
                ? string.Format(" (expira em {0:D2}:{1:D2})", remainingSec / 60, remainingSec % 60)
                : string.Empty;

            return string.Format(
                "Modo Observador ({0}{1}) — \"{2}\" está controlando{3}. Controles bloqueados; você assumirá automaticamente quando encerrar.",
                queueInfo, connInfo, opName, timeInfo);
        }

        private void UpdateRemoteKioskToggleButton(bool kioskOpen)
        {
            if (_btnCloseKiosk == null) return;
            if (_lastRemoteKioskOpenState.HasValue && _lastRemoteKioskOpenState.Value == kioskOpen) return;
            _lastRemoteKioskOpenState = kioskOpen;

            var templateSource = kioskOpen
                ? UiStyles.CreateDangerButton("", 28, UiStyles.IconMonitorClose)
                : UiStyles.CreateAccentButton("", 28, UiStyles.IconMonitor);
            _btnCloseKiosk.Style = templateSource.Style;
            _btnCloseKiosk.Width = 34;
            _btnCloseKiosk.Height = 28;
            _btnCloseKiosk.Padding = new Thickness(0);
            _btnCloseKiosk.Content = UiStyles.CreateVectorIcon(
                kioskOpen ? UiStyles.IconMonitorClose : UiStyles.IconMonitor,
                kioskOpen ? Theme.DangerBrush : Brushes.White,
                17,
                1.9,
                false);
            _btnCloseKiosk.ToolTip = kioskOpen
                ? "Fechar tela cheia / modo de espera no VKS Player"
                : "Abrir tela cheia em modo de espera no VKS Player";
        }

        private void UpdateSessionInfoFooter(int sessionRemainingSec, int tokenRemainingDays, string tokenExpiresAt, int queuePos, int connectedCount, int maxConn, int priorityGraceSec = 0)
        {
            if (_lblSessionInfo == null) return;

            if (!_lastConnectedState)
            {
                if (_sessionCountdownTimer != null && _sessionCountdownTimer.IsEnabled)
                {
                    _sessionCountdownTimer.Stop();
                }
                _sessionSyncedAtUtc = DateTime.MinValue;
                _lastRenderedSessionSec = -1;
                _lastRenderedGraceSec = -1;
                if (_lblTotemSubtitle != null)
                {
                    _lblTotemSubtitle.Text = GetTotemSubtitleDisplayText(false);
                }
                bool activeRevoked = IsTotemTokenRevoked(GetActiveTotemKey()) ||
                                     (!string.IsNullOrEmpty(_highlightedTotemKey) && IsTotemTokenRevoked(_highlightedTotemKey));
                if (activeRevoked)
                {
                    _lblSessionInfo.Foreground = Theme.IsDark
                        ? Theme.Brush(Color.FromRgb(253, 230, 138))
                        : Theme.WarningBrush;
                    _lblSessionInfo.Text = "Token Revogado";
                }
                else
                {
                    _lblSessionInfo.Foreground = Theme.TextSecondaryBrush;
                    _lblSessionInfo.Text = (!string.IsNullOrEmpty(_highlightedTotemKey) && _config != null && _config.IsPaired)
                        ? string.Format("Token válido por {0} dias", AppInfo.TokenValidityDays)
                        : string.Empty;
                }
                return;
            }

            int sec = Math.Max(0, sessionRemainingSec);
            int grace = Math.Max(0, priorityGraceSec);
            int remHours = _lastStatus != null ? _lastStatus.TokenRemainingHours : 0;
            bool inRenewalWindow = remHours > 0 && remHours <= AppInfo.TokenExpiryWarningHours;
            int days = tokenRemainingDays > 0 ? tokenRemainingDays : AppInfo.PinTokenValidityDays;

            if (inRenewalWindow)
            {
                _lblSessionInfo.Foreground = Theme.WarningBrush;
                _lblSessionInfo.Text = !string.IsNullOrEmpty(tokenExpiresAt)
                    ? string.Format("Token expira em {0}h ({1})", remHours, tokenExpiresAt)
                    : string.Format("Token expira em {0}h", remHours);
                bool showRenew = _lastStatus != null && _lastStatus.HasFixedPassword;
                if (_btnFixedPassword != null && showRenew && (!_lastUiRenewalBtnState.HasValue || !_lastUiRenewalBtnState.Value))
                {
                    _lastUiRenewalBtnState = true;
                    UiStyles.SetButtonIconText(_btnFixedPassword, UiStyles.IconKey, "Renovar (+30d)", Theme.WarningBrush, 11.5);
                }
                if (!_renewalPromptShownForSession && showRenew)
                {
                    _renewalPromptShownForSession = true;
                    ShowInlineAlert("Seu token expira em menos de 24h. Clique em \"Renovar (+30d)\" e reinsira a senha fixa para renovar por mais 30 dias.", true, false);
                }
            }
            else
            {
                _renewalPromptShownForSession = false;
                _lblSessionInfo.Foreground = Theme.TextSecondaryBrush;
                _lblSessionInfo.Text = !string.IsNullOrEmpty(tokenExpiresAt)
                    ? string.Format("Token válido até: {0} ({1} {2})", tokenExpiresAt, days, days == 1 ? "dia" : "dias")
                    : string.Format("Token válido por {0} dias", days);
                if (_btnFixedPassword != null && (!_lastUiRenewalBtnState.HasValue || _lastUiRenewalBtnState.Value))
                {
                    _lastUiRenewalBtnState = false;
                    UiStyles.SetButtonIconText(_btnFixedPassword, UiStyles.IconKey, "Senha Fixa", Theme.TextPrimary, 11.5);
                }
            }

            if (sessionRemainingSec > 90)
            {
                _oneMinuteReminderShownForSession = false;
            }

            _sessionSyncedRemainingSec = sec;
            _sessionSyncedAtUtc = DateTime.UtcNow;
            _sessionSyncedQueuePos = queuePos;
            _sessionSyncedConnectedCount = connectedCount;
            _sessionSyncedMaxConn = maxConn;
            _sessionSyncedPriorityGraceSec = grace;

            UpdateSessionSubtitleDisplay(sec, queuePos, connectedCount, maxConn, grace);

            if (_sessionCountdownTimer != null)
            {
                if ((sec > 0 || grace > 0) && !_sessionCountdownTimer.IsEnabled)
                {
                    _sessionCountdownTimer.Start();
                }
                else if (sec <= 0 && grace <= 0 && _sessionCountdownTimer.IsEnabled)
                {
                    _sessionCountdownTimer.Stop();
                }
            }
        }

        private void OnSessionCountdownTick(object sender, EventArgs e)
        {
            if (_isClosing || !_lastConnectedState || _sessionSyncedAtUtc == DateTime.MinValue)
            {
                if (_sessionCountdownTimer != null && _sessionCountdownTimer.IsEnabled)
                {
                    _sessionCountdownTimer.Stop();
                }
                return;
            }

            int elapsed = Math.Max(0, (int)Math.Floor((DateTime.UtcNow - _sessionSyncedAtUtc).TotalSeconds));
            int rem = Math.Max(0, _sessionSyncedRemainingSec - elapsed);
            int grace = _sessionSyncedPriorityGraceSec > 0 ? Math.Max(0, _sessionSyncedPriorityGraceSec - elapsed) : 0;
            if (rem == _lastRenderedSessionSec && grace == _lastRenderedGraceSec)
            {
                return;
            }

            UpdateSessionSubtitleDisplay(rem, _sessionSyncedQueuePos, _sessionSyncedConnectedCount, _sessionSyncedMaxConn, grace);

            if (rem <= 0 && grace <= 0 && _sessionCountdownTimer != null && _sessionCountdownTimer.IsEnabled)
            {
                _sessionCountdownTimer.Stop();
            }
        }

        private void UpdateSessionSubtitleDisplay(int sec, int queuePos, int connectedCount, int maxConn, int priorityGraceSec)
        {
            _lastRenderedSessionSec = sec;
            _lastRenderedGraceSec = priorityGraceSec;
            string mmss = string.Format("{0:D2}:{1:D2}", sec / 60, sec % 60);

            if (_isObserverMode)
            {
                if (_lblTotemSubtitle != null)
                {
                    if (priorityGraceSec > 0)
                    {
                        _lblTotemSubtitle.Text = string.Format("Prioridade: {0}s", priorityGraceSec);
                    }
                    else
                    {
                        string posPart = queuePos > 1 ? string.Format("Somente leitura ({0}º/{1})", queuePos, Math.Max(queuePos, connectedCount)) : "Somente leitura";
                        _lblTotemSubtitle.Text = string.Format("{0}  •  Sessão: {1}", posPart, mmss);
                    }
                }
            }
            else
            {
                bool expiringSoon = sec > 0 && sec <= 60;
                if (expiringSoon && !_oneMinuteReminderShownForSession)
                {
                    _oneMinuteReminderShownForSession = true;
                    if (_config != null && _config.NotifySessionExpiring)
                    {
                        ShowInlineAlert("Lembrete: sua sessão expira em menos de 1 minuto.", true, false);
                        if (_config.NotifySound)
                        {
                            ChimePlayer.Play(ChimeKind.Alert);
                        }
                    }
                }
                if (_lblTotemSubtitle != null)
                {
                    string connPart = connectedCount > 1 && maxConn > 0 ? string.Format("  •  Conexões: {0}/{1}", connectedCount, maxConn) : string.Empty;
                    string prefix = (expiringSoon && _config != null && _config.NotifySessionExpiring)
                        ? "⚠ Sessão expira em "
                        : "Sessão: ";
                    _lblTotemSubtitle.Text = string.Format("{0}{1}{2}", prefix, mmss, connPart);
                }
            }
        }

        private async Task RefreshFilesAsync()
        {
            var api = _api;
            if (_isClosing || api == null || _isRefreshingFiles) return;
            _isRefreshingFiles = true;

            try
            {
                FolderResponse folder = null;
                string err = null;
                bool ok = await Task.Run(() => api.GetFolder(out folder, out err));
                if (_isClosing || _api != api) return;

                if (ok && folder != null)
                {
                    _lastFolderResponse = folder;
                    _currentTotemFolder = folder.FolderPath ?? "";
                    if (_lblCurrentFolder != null)
                    {
                        _lblCurrentFolder.Text = "Pasta: " + _currentTotemFolder;
                        _lblCurrentFolder.ToolTip = _currentTotemFolder;
                    }

                    RenderFilesPage();
                }
            }
            catch (Exception ex)
            {
                if (!_isClosing && _lblCurrentFolder != null)
                {
                    _lblCurrentFolder.Text = "Erro ao listar pasta: " + ex.Message;
                }
            }
            finally
            {
                _isRefreshingFiles = false;
            }
        }

        private void RenderFilesPage()
        {
            if (_lstFiles == null) return;
            _lstFiles.Items.Clear();
            if (_btnPlaySelected != null) _btnPlaySelected.IsEnabled = false;
            if (_btnDeleteSelected != null) _btnDeleteSelected.IsEnabled = false;

            var files = (_lastFolderResponse != null) ? _lastFolderResponse.Files : null;
            int total = (files != null) ? files.Count : 0;
            int totalPages = Math.Max(1, (total + FilesPageSize - 1) / FilesPageSize);
            if (_filesCurrentPage >= totalPages) _filesCurrentPage = totalPages - 1;
            if (_filesCurrentPage < 0) _filesCurrentPage = 0;

            int start = _filesCurrentPage * FilesPageSize;
            int end = Math.Min(total, start + FilesPageSize);

            if (files != null)
            {
                for (int i = start; i < end; i++)
                {
                    var f = files[i];

                    var itemGrid = new Grid();
                    itemGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // 0: Index
                    itemGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // 1: Icon
                    itemGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // 2: Name
                    itemGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // 3: Status & Size pills
                    itemGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // 4: Inline actions

                    var idxPill = new Border
                    {
                        Background = Theme.NeutralBrush(),
                        CornerRadius = new CornerRadius(4),
                        Padding = new Thickness(5, 1, 5, 1),
                        Margin = new Thickness(0, 0, 8, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Opacity = f.IsDisabled ? 0.6 : 1.0
                    };
                    idxPill.Child = new TextBlock
                    {
                        Text = string.Format("{0:D2}", i + 1),
                        FontSize = 10.5,
                        FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Theme.TextSecondaryBrush
                    };
                    Grid.SetColumn(idxPill, 0);
                    itemGrid.Children.Add(idxPill);

                    var typeIcon = UiStyles.CreateVectorIcon(
                        f.IsImage ? UiStyles.IconImage : UiStyles.IconVideo,
                        f.IsDisabled ? Theme.TextMutedBrush : Theme.TextSecondaryBrush,
                        13,
                        1.6,
                        false);
                    typeIcon.Margin = new Thickness(0, 0, 7, 0);
                    if (f.IsDisabled) typeIcon.Opacity = 0.55;
                    Grid.SetColumn(typeIcon, 1);
                    itemGrid.Children.Add(typeIcon);

                    var nameBlock = new TextBlock
                    {
                        Text = f.FileName,
                        FontSize = 12.5,
                        Foreground = f.IsDisabled ? Theme.TextMutedBrush : Theme.TextPrimary,
                        Opacity = f.IsDisabled ? 0.72 : 1.0,
                        VerticalAlignment = VerticalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        ToolTip = f.FileName
                    };
                    Grid.SetColumn(nameBlock, 2);
                    itemGrid.Children.Add(nameBlock);

                    var metaPills = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(6, 0, 0, 0)
                    };

                    if (f.IsDisabled)
                    {
                        var pausedPill = UiStyles.CreateBadge(
                            "Pausado",
                            Theme.WarningTint,
                            Theme.Warning,
                            9.5,
                            new Thickness(6, 1, 6, 1));
                        pausedPill.Margin = new Thickness(0, 0, 4, 0);
                        pausedPill.ToolTip = "Mídia pausada — não será exibida na playlist até ser reativada";
                        metaPills.Children.Add(pausedPill);
                    }
                    else if (f.Schedule != null && f.Schedule.Enabled)
                    {
                        bool inWindow = f.IsCurrentlyScheduled;
                        Color schedBg = inWindow
                            ? Color.FromArgb(28, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B)
                            : Theme.WarningTint;
                        Color schedFg = inWindow ? Theme.AccentLabel : Theme.Warning;
                        var schedPill = UiStyles.CreateBadge(
                            inWindow ? "Agendado" : "Fora do horário",
                            schedBg,
                            schedFg,
                            9.5,
                            new Thickness(6, 1, 6, 1));
                        schedPill.Margin = new Thickness(0, 0, 4, 0);
                        schedPill.ToolTip = FormatMediaScheduleTooltip(f.Schedule, inWindow);
                        metaPills.Children.Add(schedPill);
                    }

                    var sizePill = UiStyles.CreateBadge(
                        f.SizeFormatted ?? "",
                        Theme.Neutral,
                        Theme.TextSecondary,
                        10.0,
                        new Thickness(6, 1, 6, 1),
                        Theme.Border);
                    metaPills.Children.Add(sizePill);

                    Grid.SetColumn(metaPills, 3);
                    itemGrid.Children.Add(metaPills);

                    int capturedIndex = i;
                    string capturedFileName = f.FileName;
                    long capturedFileSize = f.SizeBytes;
                    string capturedLastModified = f.LastModified;
                    bool capturedDisabled = f.IsDisabled;
                    MediaScheduleRule capturedSchedule = f.Schedule;
                    bool canEditRow = !_isObserverMode && _api != null && _api.HasValidSession;

                    var inlineActions = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Margin = new Thickness(6, 0, 0, 0),
                        Visibility = Visibility.Collapsed,
                        Tag = "inlineActions"
                    };

                    var btnMoveUp = UiStyles.CreateIconOnlyButton(UiStyles.IconArrowUp, "Mover para cima na playlist", 24, false, 11.5);
                    btnMoveUp.Width = 23;
                    btnMoveUp.MinWidth = 23;
                    btnMoveUp.Margin = new Thickness(0, 0, 2, 0);
                    btnMoveUp.IsEnabled = canEditRow && capturedIndex > 0;
                    btnMoveUp.Click += (bs, be) =>
                    {
                        be.Handled = true;
                        RunSafeAsync(() => MoveMediaOrderAsync(capturedIndex, capturedIndex - 1), "Ordenar playlist");
                    };
                    inlineActions.Children.Add(btnMoveUp);

                    var btnMoveDown = UiStyles.CreateIconOnlyButton(UiStyles.IconArrowDown, "Mover para baixo na playlist", 24, false, 11.5);
                    btnMoveDown.Width = 23;
                    btnMoveDown.MinWidth = 23;
                    btnMoveDown.Margin = new Thickness(0, 0, 3, 0);
                    btnMoveDown.IsEnabled = canEditRow && capturedIndex < total - 1;
                    btnMoveDown.Click += (bs, be) =>
                    {
                        be.Handled = true;
                        RunSafeAsync(() => MoveMediaOrderAsync(capturedIndex, capturedIndex + 1), "Ordenar playlist");
                    };
                    inlineActions.Children.Add(btnMoveDown);

                    var btnToggleMedia = new Button
                    {
                        Content = UiStyles.CreateVectorIcon(
                            capturedDisabled ? UiStyles.IconPlay : UiStyles.IconPause,
                            capturedDisabled ? Theme.SuccessBrush : Theme.WarningBrush,
                            11.5,
                            1.8,
                            false),
                        Width = 24,
                        Height = 24,
                        Padding = new Thickness(0),
                        Margin = new Thickness(0, 0, 3, 0),
                        IsEnabled = canEditRow,
                        ToolTip = capturedDisabled ? "Ativar mídia na playlist" : "Pausar mídia (pular na playlist)",
                        Focusable = true,
                        Style = UiStyles.CreateModernButtonStyle(
                            capturedDisabled ? Theme.SuccessTint : Theme.WarningTint,
                            Theme.NeutralHover,
                            Theme.NeutralPressed,
                            capturedDisabled ? Theme.Success : Theme.Warning,
                            6,
                            new Thickness(0),
                            Theme.Border)
                    };
                    btnToggleMedia.Click += (bs, be) =>
                    {
                        be.Handled = true;
                        RunSafeAsync(() => ToggleMediaDisabledAsync(capturedFileName, !capturedDisabled), "Alternar mídia");
                    };
                    inlineActions.Children.Add(btnToggleMedia);

                    bool hasActiveSched = capturedSchedule != null && capturedSchedule.Enabled;
                    var btnSchedule = new Button
                    {
                        Content = UiStyles.CreateVectorIcon(
                            UiStyles.IconClock,
                            hasActiveSched ? Theme.AccentLabelBrush : Theme.TextPrimary,
                            12.0,
                            1.75,
                            false),
                        Width = 24,
                        Height = 24,
                        Padding = new Thickness(0),
                        Margin = new Thickness(0, 0, 3, 0),
                        IsEnabled = canEditRow,
                        ToolTip = hasActiveSched ? "Editar agendamento desta mídia" : "Agendar exibição desta mídia",
                        Focusable = true,
                        Style = UiStyles.CreateModernButtonStyle(
                            hasActiveSched ? Color.FromArgb(28, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B) : Theme.Neutral,
                            Theme.NeutralHover,
                            Theme.NeutralPressed,
                            hasActiveSched ? Theme.AccentLabel : Theme.Text,
                            6,
                            new Thickness(0),
                            hasActiveSched ? Theme.Accent : Theme.Border)
                    };
                    btnSchedule.Click += (bs, be) =>
                    {
                        be.Handled = true;
                        if (_isObserverMode || _api == null || !_api.HasValidSession) return;
                        MediaScheduleRule updatedRule = null;
                        if (MediaScheduleDialog.Show(this, capturedFileName, capturedSchedule, out updatedRule))
                        {
                            RunSafeAsync(() => SaveMediaScheduleAsync(capturedFileName, updatedRule), "Agendar mídia");
                        }
                    };
                    inlineActions.Children.Add(btnSchedule);

                    var btnInlinePreview = UiStyles.CreateDeepBlueButton("Preview", 24, UiStyles.IconEye);
                    btnInlinePreview.FontSize = 10.0;
                    btnInlinePreview.Padding = new Thickness(6, 0, 6, 0);
                    btnInlinePreview.Margin = new Thickness(0, 0, 3, 0);
                    btnInlinePreview.ToolTip = "Abrir janela de pré-visualização desta mídia";
                    btnInlinePreview.Click += (bs, be) =>
                    {
                        be.Handled = true;
                        RunSafeAsync(() => PreviewRemoteFileAsync(capturedFileName, capturedFileSize, capturedLastModified), "Pré-visualização");
                    };
                    inlineActions.Children.Add(btnInlinePreview);

                    var btnInlineDel = new Button
                    {
                        Content = UiStyles.CreateVectorIcon(UiStyles.IconTrash, Theme.DangerBrush, 12.0, 1.8, false),
                        Width = 24,
                        Height = 24,
                        Padding = new Thickness(0),
                        ToolTip = "Apagar Arquivo",
                        Focusable = true,
                        Style = UiStyles.CreateModernButtonStyle(
                            Theme.DangerTint,
                            Theme.IsDark ? Color.FromRgb(64, 38, 41) : Color.FromRgb(245, 221, 221),
                            Theme.IsDark ? Color.FromRgb(82, 46, 50) : Color.FromRgb(239, 204, 204),
                            Theme.Danger,
                            6,
                            new Thickness(0),
                            Theme.IsDark ? Color.FromRgb(117, 61, 64) : Color.FromRgb(220, 169, 169))
                    };
                    btnInlineDel.Click += (bs, be) => OnDeleteSelectedFileClick(bs, be);
                    inlineActions.Children.Add(btnInlineDel);

                    Grid.SetColumn(inlineActions, 4);
                    itemGrid.Children.Add(inlineActions);

                    var lbi = new ListBoxItem
                    {
                        Content = itemGrid,
                        Tag = f.FileName
                    };
                    _lstFiles.Items.Add(lbi);
                }
            }

            if (_filesPagerBar != null)
            {
                if (total > FilesPageSize)
                {
                    _filesPagerBar.Visibility = Visibility.Visible;
                    if (_lblFilesPageInfo != null)
                    {
                        _lblFilesPageInfo.Text = string.Format("Página {0} de {1}  ({2}–{3} de {4})",
                            _filesCurrentPage + 1, totalPages, start + 1, end, total);
                    }
                    if (_btnFilesPagePrev != null) _btnFilesPagePrev.IsEnabled = _filesCurrentPage > 0;
                    if (_btnFilesPageNext != null) _btnFilesPageNext.IsEnabled = _filesCurrentPage < totalPages - 1;
                }
                else
                {
                    _filesPagerBar.Visibility = Visibility.Collapsed;
                }
            }
        }

        private static string FormatMediaScheduleTooltip(MediaScheduleRule rule, bool isCurrentlyActive)
        {
            if (rule == null || !rule.Enabled) return "Sem agendamento";
            var parts = new System.Collections.Generic.List<string>();
            parts.Add(isCurrentlyActive ? "Agendamento ativo agora" : "Fora da janela agendada");
            if (!string.IsNullOrEmpty(rule.StartDate) || !string.IsNullOrEmpty(rule.EndDate))
            {
                parts.Add(string.Format("Datas: {0} até {1}",
                    string.IsNullOrEmpty(rule.StartDate) ? "início livre" : rule.StartDate,
                    string.IsNullOrEmpty(rule.EndDate) ? "sem fim" : rule.EndDate));
            }
            if (!string.IsNullOrEmpty(rule.StartTime) || !string.IsNullOrEmpty(rule.EndTime))
            {
                parts.Add(string.Format("Horário: {0} – {1}",
                    string.IsNullOrEmpty(rule.StartTime) ? "00:00" : rule.StartTime,
                    string.IsNullOrEmpty(rule.EndTime) ? "23:59" : rule.EndTime));
            }
            if (rule.DaysOfWeek != null && rule.DaysOfWeek.Count > 0 && rule.DaysOfWeek.Count < 7)
            {
                string[] names = new string[] { "Dom", "Seg", "Ter", "Qua", "Qui", "Sex", "Sáb" };
                var dayLabels = new System.Collections.Generic.List<string>();
                for (int i = 0; i < rule.DaysOfWeek.Count; i++)
                {
                    int d = rule.DaysOfWeek[i];
                    if (d >= 0 && d < names.Length) dayLabels.Add(names[d]);
                }
                if (dayLabels.Count > 0)
                {
                    parts.Add("Dias: " + string.Join(", ", dayLabels.ToArray()));
                }
            }
            return string.Join("\n", parts.ToArray());
        }

        private void SelectFileInList(string fileName)
        {
            if (string.IsNullOrEmpty(fileName) || _lstFiles == null || _lastFolderResponse == null || _lastFolderResponse.Files == null) return;
            int idx = -1;
            for (int i = 0; i < _lastFolderResponse.Files.Count; i++)
            {
                if (string.Equals(_lastFolderResponse.Files[i].FileName, fileName, StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }
            if (idx < 0) return;
            int targetPage = idx / FilesPageSize;
            if (targetPage != _filesCurrentPage)
            {
                _filesCurrentPage = targetPage;
                RenderFilesPage();
            }
            for (int i = 0; i < _lstFiles.Items.Count; i++)
            {
                var lbi = _lstFiles.Items[i] as ListBoxItem;
                if (lbi != null && string.Equals(lbi.Tag as string, fileName, StringComparison.OrdinalIgnoreCase))
                {
                    _lstFiles.SelectedItem = lbi;
                    break;
                }
            }
        }

        private async Task MoveMediaOrderAsync(int fromIndex, int toIndex)
        {
            var api = _api;
            if (_isClosing || _isObserverMode || api == null || !api.HasValidSession) return;
            if (_lastFolderResponse == null || _lastFolderResponse.Files == null) return;
            var files = _lastFolderResponse.Files;
            if (fromIndex < 0 || fromIndex >= files.Count || toIndex < 0 || toIndex >= files.Count || fromIndex == toIndex) return;

            var newOrder = new System.Collections.Generic.List<string>();
            for (int i = 0; i < files.Count; i++)
            {
                newOrder.Add(files[i].FileName);
            }
            string movedName = newOrder[fromIndex];
            string tmp = newOrder[fromIndex];
            newOrder[fromIndex] = newOrder[toIndex];
            newOrder[toIndex] = tmp;

            string err = null;
            bool ok = await Task.Run(() => api.SetMediaOrder(newOrder, out err));
            if (_isClosing || _api != api) return;
            if (ok)
            {
                await RefreshFilesAsync();
                if (!_isClosing) SelectFileInList(movedName);
            }
            else
            {
                ShowInlineAlert(err ?? "Erro ao reordenar a playlist.", true, false);
            }
        }

        private async Task ToggleMediaDisabledAsync(string fileName, bool disabled)
        {
            var api = _api;
            if (_isClosing || _isObserverMode || api == null || !api.HasValidSession || string.IsNullOrEmpty(fileName)) return;

            string err = null;
            bool ok = await Task.Run(() => api.ToggleMedia(fileName, disabled, out err));
            if (_isClosing || _api != api) return;
            if (ok)
            {
                await RefreshFilesAsync();
                if (!_isClosing)
                {
                    SelectFileInList(fileName);
                    ShowInlineAlert(
                        disabled
                            ? string.Format("Mídia \"{0}\" pausada na playlist.", fileName)
                            : string.Format("Mídia \"{0}\" reativada na playlist.", fileName),
                        false,
                        true);
                }
            }
            else
            {
                ShowInlineAlert(err ?? "Erro ao alterar status da mídia.", true, false);
            }
        }

        private async Task SaveMediaScheduleAsync(string fileName, MediaScheduleRule updatedRule)
        {
            var api = _api;
            if (_isClosing || _isObserverMode || api == null || !api.HasValidSession || string.IsNullOrEmpty(fileName)) return;

            string err = null;
            bool ok = await Task.Run(() => api.SetMediaSchedule(fileName, updatedRule, out err));
            if (_isClosing || _api != api) return;
            if (ok)
            {
                await RefreshFilesAsync();
                if (!_isClosing)
                {
                    SelectFileInList(fileName);
                    bool enabled = updatedRule != null && updatedRule.Enabled;
                    ShowInlineAlert(
                        enabled
                            ? string.Format("Agendamento salvo para \"{0}\".", fileName)
                            : string.Format("Agendamento removido de \"{0}\".", fileName),
                        false,
                        true);
                }
            }
            else
            {
                ShowInlineAlert(err ?? "Erro ao salvar agendamento da mídia.", true, false);
            }
        }

        private async Task PreviewRemoteFileAsync(string filename, long expectedSizeBytes, string lastModified)
        {
            var api = _api;
            if (string.IsNullOrEmpty(filename) || api == null || _isClosing) return;

            string scopeKey = (_config != null && !string.IsNullOrEmpty(_config.PairedTotemId))
                ? _config.PairedTotemId
                : (_config != null ? (_config.LastKnownIp ?? "player") : "player");
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                scopeKey = scopeKey.Replace(c, '_');
            }
            string safeName = Path.GetFileName(filename);
            string versionTag = BuildPreviewVersionTag(expectedSizeBytes, lastModified);
            string previewDir = Path.GetTempPath();
            string cachePath = Path.Combine(previewDir, string.Format("vks_preview_{0}_{1}_{2}", scopeKey, versionTag, safeName));

            bool hasCache = false;
            try
            {
                if (File.Exists(cachePath))
                {
                    long existingLen = new FileInfo(cachePath).Length;
                    if (existingLen > 0 && (expectedSizeBytes <= 0 || existingLen == expectedSizeBytes))
                    {
                        hasCache = true;
                    }
                }
            }
            catch { }

            if (!hasCache)
            {
                ShowInlineAlert(string.Format("Baixando prévia de \"{0}\"...", safeName), false, false);
                string err = null;
                bool ok = await Task.Run(() => api.DownloadMediaForPreview(filename, cachePath, out err));
                if (_isClosing) return;
                if (!ok)
                {
                    ShowInlineAlert(err ?? "Não foi possível baixar a mídia para pré-visualização.", true, false);
                    return;
                }
            }

            lock (_previewCacheLock)
            {
                _sessionPreviewCacheFiles.Add(cachePath);
            }

            if (!_isClosing && File.Exists(cachePath))
            {
                MediaPreviewWindow.ShowPreview(this, cachePath, safeName, msg => ShowInlineAlert(msg, true, false));
            }
        }

        private static string BuildPreviewVersionTag(long sizeBytes, string lastModified)
        {
            string raw = sizeBytes.ToString() + "|" + (lastModified ?? string.Empty);
            unchecked
            {
                uint hash = 2166136261u;
                for (int i = 0; i < raw.Length; i++)
                {
                    hash ^= raw[i];
                    hash *= 16777619u;
                }
                return hash.ToString("x8");
            }
        }

        private void CleanupPreviewCacheFilesAsync()
        {
            System.Collections.Generic.List<string> sessionFiles;
            lock (_previewCacheLock)
            {
                sessionFiles = new System.Collections.Generic.List<string>(_sessionPreviewCacheFiles);
                _sessionPreviewCacheFiles.Clear();
            }

            Task.Run(() =>
            {
                for (int i = 0; i < sessionFiles.Count; i++)
                {
                    try
                    {
                        if (File.Exists(sessionFiles[i])) File.Delete(sessionFiles[i]);
                    }
                    catch { }
                }

                try
                {
                    string tempDir = Path.GetTempPath();
                    DateTime cutoff = DateTime.UtcNow.AddHours(-24);
                    string[] oldFiles = Directory.GetFiles(tempDir, "vks_preview_*");
                    for (int i = 0; i < oldFiles.Length; i++)
                    {
                        try
                        {
                            if (File.GetLastWriteTimeUtc(oldFiles[i]) < cutoff)
                            {
                                File.Delete(oldFiles[i]);
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            });
        }

        private void OnPlaySelectedFileClick(object sender, RoutedEventArgs e)
        {
            RunSafeAsync(async () =>
            {
                var lbi = _lstFiles != null ? _lstFiles.SelectedItem as ListBoxItem : null;
                var api = _api;
                if (lbi == null || api == null) return;

                var filename = lbi.Tag as string;
                if (string.IsNullOrEmpty(filename)) return;

                _btnPlaySelected.IsEnabled = false;
                try
                {
                    string err = null;
                    bool ok = await Task.Run(() => api.SelectMedia(filename, out err));
                    if (_isClosing || _api != api) return;
                    if (ok)
                    {
                        if (_lblNowPlaying != null) _lblNowPlaying.Text = filename;
                    }
                    else
                    {
                        ShowInlineAlert(err ?? "Erro ao trocar mídia.", true, false);
                    }
                }
                finally
                {
                    if (!_isClosing && _btnPlaySelected != null && _lstFiles != null)
                    {
                        _btnPlaySelected.IsEnabled = _lstFiles.SelectedItem != null && !_isObserverMode && _api != null && _api.HasValidSession;
                    }
                }
            }, "Trocar mídia");
        }

        private void OnDeleteSelectedFileClick(object sender, RoutedEventArgs e)
        {
            RunSafeAsync(async () =>
            {
                var lbi = _lstFiles != null ? _lstFiles.SelectedItem as ListBoxItem : null;
                if (lbi == null || _api == null) return;

                var filename = lbi.Tag as string;
                if (string.IsNullOrEmpty(filename)) return;

                var confirm = UiStyles.ShowThemedMessage(
                    this,
                    string.Format("Tem certeza que deseja apagar o arquivo '{0}' do Totem?", filename),
                    "Confirmar Exclusão Remota",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                if (confirm != MessageBoxResult.Yes || _isClosing) return;

                var api = _api;
                if (api == null) return;

                _btnDeleteSelected.IsEnabled = false;
                try
                {
                    string err = null;
                    bool ok = await Task.Run(() => api.DeleteMedia(filename, out err));
                    if (_isClosing || _api != api) return;
                    if (ok)
                    {
                        await RefreshFilesAsync();
                    }
                    else
                    {
                        ShowInlineAlert(err ?? "Erro ao apagar arquivo no Totem.", true, false);
                    }
                }
                finally
                {
                    if (!_isClosing && _btnDeleteSelected != null && _lstFiles != null)
                    {
                        _btnDeleteSelected.IsEnabled = _lstFiles.SelectedItem != null && !_isObserverMode && _api != null && _api.HasValidSession;
                    }
                }
            }, "Apagar mídia");
        }

        private void OnChangeFolderClick(object sender, RoutedEventArgs e)
        {
            RunSafeAsync(async () =>
            {
                var api = _api;
                if (api == null || _isClosing) return;

                var current = _currentTotemFolder ?? string.Empty;
                var dlg = new FolderDialog(api, current);
                dlg.Owner = this;
                if (dlg.ShowDialog() == true && !_isClosing && _api == api)
                {
                    await RefreshFilesAsync();
                }
            }, "Alterar pasta");
        }

        private bool HasValidUploadFiles()
        {
            for (int i = 0; i < _uploadFilePaths.Count; i++)
            {
                if (!string.IsNullOrEmpty(_uploadFilePaths[i]) && File.Exists(_uploadFilePaths[i]))
                {
                    return true;
                }
            }
            return false;
        }

        private System.Collections.Generic.List<string> GetValidUploadFiles()
        {
            var valid = new System.Collections.Generic.List<string>();
            for (int i = 0; i < _uploadFilePaths.Count; i++)
            {
                string p = _uploadFilePaths[i];
                if (!string.IsNullOrEmpty(p) && File.Exists(p))
                {
                    valid.Add(p);
                }
            }
            return valid;
        }

        private void SelectUploadFiles(string[] filePaths)
        {
            if (_isUploading || filePaths == null || filePaths.Length == 0) return;

            var valid = new System.Collections.Generic.List<string>();
            var seen = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < filePaths.Length; i++)
            {
                string p = filePaths[i];
                if (!string.IsNullOrEmpty(p) && File.Exists(p) && seen.Add(p))
                {
                    valid.Add(p);
                }
            }
            if (valid.Count == 0) return;

            _uploadFilePaths.Clear();
            _uploadFilePaths.AddRange(valid);
            UpdateSelectedUploadFilesDisplay();
        }

        private void UpdateSelectedUploadFilesDisplay()
        {
            var valid = GetValidUploadFiles();
            if (_lblSelectedUploadFile != null)
            {
                if (valid.Count == 0)
                {
                    _lblSelectedUploadFile.Text = "Nenhum arquivo selecionado";
                    _lblSelectedUploadFile.Foreground = Theme.TextSecondaryBrush;
                    _lblSelectedUploadFile.ToolTip = null;
                }
                else if (valid.Count == 1)
                {
                    var fi = new FileInfo(valid[0]);
                    _lblSelectedUploadFile.Text = string.Format("{0} ({1:0.0} MB)", fi.Name, fi.Length / (1024.0 * 1024.0));
                    _lblSelectedUploadFile.Foreground = Theme.TextPrimary;
                    _lblSelectedUploadFile.ToolTip = valid[0];
                }
                else
                {
                    long totalBytes = 0;
                    var names = new System.Collections.Generic.List<string>();
                    for (int i = 0; i < valid.Count; i++)
                    {
                        var fi = new FileInfo(valid[i]);
                        totalBytes += fi.Length;
                        names.Add(string.Format("{0}. {1} ({2:0.0} MB)", i + 1, fi.Name, fi.Length / (1024.0 * 1024.0)));
                    }
                    _lblSelectedUploadFile.Text = string.Format("{0} arquivos selecionados ({1:0.0} MB)", valid.Count, totalBytes / (1024.0 * 1024.0));
                    _lblSelectedUploadFile.Foreground = Theme.TextPrimary;
                    _lblSelectedUploadFile.ToolTip = string.Join("\n", names.ToArray());
                }
            }

            if (_btnPreviewUpload != null)
            {
                _btnPreviewUpload.IsEnabled = valid.Count > 0;
                _btnPreviewUpload.ToolTip = valid.Count > 1
                    ? "Abrir pré-visualização do primeiro arquivo selecionado para confirmar se reproduz no motor do Player"
                    : "Abrir pré-visualização em janela pequena para confirmar se a mídia reproduz no motor do Player";
            }
            RenderUploadImageDurations(valid);
            UpdateUploadButtonState();
        }

        private static bool IsImageMediaPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string ext = Path.GetExtension(path);
            if (string.IsNullOrEmpty(ext)) return false;
            string lower = ext.ToLowerInvariant();
            return lower == ".jpg" || lower == ".jpeg" || lower == ".png" ||
                   lower == ".bmp" || lower == ".gif" || lower == ".tif" || lower == ".tiff";
        }

        private void RenderUploadImageDurations(System.Collections.Generic.List<string> validFiles)
        {
            if (_uploadImageDurationsPanel == null) return;
            _uploadImageDurationsPanel.Children.Clear();

            var images = new System.Collections.Generic.List<string>();
            if (validFiles != null)
            {
                for (int i = 0; i < validFiles.Count; i++)
                {
                    if (IsImageMediaPath(validFiles[i])) images.Add(validFiles[i]);
                }
            }

            if (images.Count == 0)
            {
                _uploadImageDurationsPanel.Visibility = Visibility.Collapsed;
                return;
            }

            _uploadImageDurationsPanel.Visibility = Visibility.Visible;

            var scroll = new ScrollViewer
            {
                MaxHeight = 76,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            var rowsHost = new StackPanel();

            for (int i = 0; i < images.Count; i++)
            {
                string imgPath = images[i];
                int sec;
                if (!_uploadImageDurations.TryGetValue(imgPath, out sec) || sec < 5 || sec > 45)
                {
                    sec = SnapRemoteImageSecondsStep5(_remoteImageDurationSeconds);
                }
                else
                {
                    sec = SnapRemoteImageSecondsStep5(sec);
                }
                _uploadImageDurations[imgPath] = sec;

                var rowGrid = new Grid { Margin = new Thickness(0, 1.5, 0, 1.5) };
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var lblName = new TextBlock
                {
                    Text = images.Count == 1 ? ("Exibição da imagem (" + Path.GetFileName(imgPath) + "):") : ("Exibição: " + Path.GetFileName(imgPath)),
                    FontSize = 10.5,
                    Foreground = Theme.TextSecondaryBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 0, 8, 0),
                    ToolTip = Path.GetFileName(imgPath)
                };
                Grid.SetColumn(lblName, 0);
                rowGrid.Children.Add(lblName);

                var stepper = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

                var lblVal = new TextBlock
                {
                    Text = string.Format("{0}s", sec),
                    FontSize = 10.5,
                    FontFamily = new FontFamily("Consolas"),
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Theme.TextPrimary,
                    Width = 30,
                    TextAlignment = TextAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };

                var btnMinus = new Button
                {
                    Content = new TextBlock { Text = "−", FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = Theme.TextPrimary, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                    Width = 20,
                    Height = 20,
                    Focusable = true,
                    IsEnabled = sec > 5,
                    Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 5, new Thickness(0), Theme.Border)
                };
                var btnPlus = new Button
                {
                    Content = new TextBlock { Text = "+", FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = Theme.TextPrimary, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                    Width = 20,
                    Height = 20,
                    Focusable = true,
                    IsEnabled = sec < 45,
                    Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 5, new Thickness(0), Theme.Border)
                };

                string capturedPath = imgPath;
                btnMinus.Click += (s, e) =>
                {
                    int cur = _uploadImageDurations.ContainsKey(capturedPath) ? _uploadImageDurations[capturedPath] : 10;
                    int next = Math.Max(5, cur - 5);
                    _uploadImageDurations[capturedPath] = next;
                    lblVal.Text = string.Format("{0}s", next);
                    btnMinus.IsEnabled = next > 5;
                    btnPlus.IsEnabled = next < 45;
                };
                btnPlus.Click += (s, e) =>
                {
                    int cur = _uploadImageDurations.ContainsKey(capturedPath) ? _uploadImageDurations[capturedPath] : 10;
                    int next = Math.Min(45, cur + 5);
                    _uploadImageDurations[capturedPath] = next;
                    lblVal.Text = string.Format("{0}s", next);
                    btnMinus.IsEnabled = next > 5;
                    btnPlus.IsEnabled = next < 45;
                };

                stepper.Children.Add(btnMinus);
                stepper.Children.Add(lblVal);
                stepper.Children.Add(btnPlus);
                Grid.SetColumn(stepper, 1);
                rowGrid.Children.Add(stepper);

                rowsHost.Children.Add(rowGrid);
            }

            scroll.Content = rowsHost;
            _uploadImageDurationsPanel.Children.Add(scroll);
        }

        private void OnCancelUploadSelectionClick(object sender, RoutedEventArgs e)
        {
            if (_isUploading) return;
            _uploadFilePaths.Clear();
            _uploadImageDurations.Clear();
            SetUploadStatusDisplay(string.Empty, 0, null);
            UpdateSelectedUploadFilesDisplay();
        }

        private void OnPreviewUploadFileClick(object sender, RoutedEventArgs e)
        {
            var valid = GetValidUploadFiles();
            if (valid.Count == 0)
            {
                ShowInlineAlert("Selecione um arquivo de mídia válido antes de pré-visualizar.", true, false);
                return;
            }
            MediaPreviewWindow.ShowPreview(this, valid[0], null, msg => ShowInlineAlert(msg, true, false));
        }

        private void OnBrowseUploadFileClick(object sender, RoutedEventArgs e)
        {
            if (_isUploading) return;
            var ofd = new OpenFileDialog
            {
                Title = "Selecione uma ou mais mídias para enviar ao Totem",
                Multiselect = true,
                Filter = "Mídias Suportadas (*.mp4;*.wmv;*.avi;*.mov;*.mkv;*.jpg;*.png)|*.mp4;*.m4v;*.wmv;*.avi;*.mov;*.mkv;*.jpg;*.jpeg;*.png;*.bmp;*.gif|Vídeos (*.mp4;*.wmv;*.avi;*.mov;*.mkv)|*.mp4;*.m4v;*.wmv;*.avi;*.mov;*.mkv|Imagens (*.jpg;*.png;*.bmp;*.gif)|*.jpg;*.jpeg;*.png;*.bmp;*.gif|Todos os Arquivos (*.*)|*.*"
            };

            if (ofd.ShowDialog() == true)
            {
                SelectUploadFiles(ofd.FileNames);
            }
        }

        private async Task StartRemotePlayerUpdateAsync()
        {
            var targets = GetSelectedUploadTargets();
            bool allAndroidTv = targets != null && targets.Count > 0;
            if (allAndroidTv)
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    string k = GetTotemUploadStateKey(targets[i]);
                    string plat = null;
                    lock (_totemAvailabilityLock) { _totemKnownPlatforms.TryGetValue(k, out plat); }
                    if (!string.Equals(plat, "AndroidTV", StringComparison.OrdinalIgnoreCase))
                    {
                        allAndroidTv = false;
                        break;
                    }
                }
            }

            if (allAndroidTv)
            {
                string apkPath = RemoteUpdateCoordinator.TryGetLatestAndroidTvApkPath();
                await RunPlayerUpdateForTargetsAsync(targets, apkPath);
                return;
            }

            string cachedVer;
            string cachedExe = GetBestCachedPlayerExePath(out cachedVer);
            await RunPlayerUpdateForTargetsAsync(targets, cachedExe);
        }

        private async Task TriggerActivePlayerUpdateFromBannerAsync()
        {
            if (_config == null || !_config.IsPaired || string.IsNullOrEmpty(_config.LastKnownIp))
            {
                ShowInlineAlert("Nenhum VKS Player ativo conectado para atualizar.", true, false);
                return;
            }
            if (_isObserverMode)
            {
                ShowInlineAlert("Modo Observador: apenas o operador ativo pode atualizar o VKS Player.", true, false);
                return;
            }

            SavedTotemEntry activeEntry = _config.FindSavedTotem(_config.PairedTotemId, _config.LastKnownIp);
            if (activeEntry == null)
            {
                activeEntry = new SavedTotemEntry
                {
                    TotemId = _config.PairedTotemId,
                    TotemName = _config.PairedTotemName,
                    LastKnownIp = _config.LastKnownIp,
                    HttpPort = _config.HttpPort > 0 ? _config.HttpPort : AppInfo.DefaultHttpPort,
                    AuthToken = _config.AuthToken,
                    ServerProofKey = _config.ServerProofKey,
                    CertFingerprint = _config.CertFingerprint
                };
            }

            string activeKey = GetTotemUploadStateKey(activeEntry);
            string activePlat = null;
            lock (_totemAvailabilityLock) { _totemKnownPlatforms.TryGetValue(activeKey, out activePlat); }
            if (string.Equals(activePlat, "AndroidTV", StringComparison.OrdinalIgnoreCase))
            {
                string apkPath = RemoteUpdateCoordinator.TryGetLatestAndroidTvApkPath();
                if (_remoteUpdateBanner != null && !_isSelfUpdatingRemote)
                {
                    _remoteUpdateBanner.Visibility = Visibility.Collapsed;
                }
                await RunPlayerUpdateForTargetsAsync(new System.Collections.Generic.List<SavedTotemEntry> { activeEntry }, apkPath);
                return;
            }

            string cachedVer;
            string cachedExe = GetBestCachedPlayerExePath(out cachedVer);
            string preselectedExe = null;
            if (!string.IsNullOrEmpty(cachedExe) &&
                (string.IsNullOrEmpty(_outdatedPlayerVersion) ||
                 string.IsNullOrEmpty(cachedVer) ||
                 AppInfo.CompareVersions(cachedVer, _outdatedPlayerVersion) > 0))
            {
                preselectedExe = cachedExe;
            }
            string localPlayerExe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "VideoKioskSyncPlayer.exe");
            if (!File.Exists(localPlayerExe)) localPlayerExe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "VideoKioskSync Player.exe");
            if (string.IsNullOrEmpty(preselectedExe) && File.Exists(localPlayerExe))
            {
                try
                {
                    var fvi = System.Diagnostics.FileVersionInfo.GetVersionInfo(localPlayerExe);
                    string localVer = !string.IsNullOrEmpty(fvi.ProductVersion) ? fvi.ProductVersion.Trim() : (fvi.FileVersion != null ? fvi.FileVersion.Trim() : string.Empty);
                    if (string.IsNullOrEmpty(_outdatedPlayerVersion) ||
                        string.IsNullOrEmpty(localVer) ||
                        AppInfo.CompareVersions(localVer, _outdatedPlayerVersion) > 0)
                    {
                        preselectedExe = localPlayerExe;
                    }
                }
                catch
                {
                    preselectedExe = localPlayerExe;
                }
            }

            if (_remoteUpdateBanner != null && !_isSelfUpdatingRemote)
            {
                _remoteUpdateBanner.Visibility = Visibility.Collapsed;
            }
            await RunPlayerUpdateForTargetsAsync(new System.Collections.Generic.List<SavedTotemEntry> { activeEntry }, preselectedExe);
        }

        private async Task RunPlayerUpdateForTargetsAsync(System.Collections.Generic.List<SavedTotemEntry> targets, string preselectedExePath)
        {
            if (_isUpdatingPlayers || _isUploading)
            {
                ShowInlineAlert("Aguarde a operação atual terminar antes de iniciar uma atualização.", true, false);
                return;
            }

            string activeId = _config != null ? _config.PairedTotemId : string.Empty;
            string activeIp = _config != null ? _config.LastKnownIp : string.Empty;
            int activePort = _config != null ? _config.HttpPort : AppInfo.DefaultHttpPort;

            _isUpdatingPlayers = true;
            if (_btnUpdatePlayers != null) _btnUpdatePlayers.IsEnabled = false;
            try
            {
                await RemoteUpdateCoordinator.RunAsync(
                    this,
                    targets,
                    _api,
                    _isObserverMode,
                    _config,
                    entry => IsSameTotemEntry(entry, activeId, activeIp, activePort),
                    entry => GetTotemUploadStateKey(entry),
                    () =>
                    {
                        lock (_totemUploadStatesLock) { _totemUploadStates.Clear(); }
                    },
                    (statusKey, badgeText, isErr, isOk) =>
                    {
                        SetTotemUploadState(statusKey, new TotemUploadState
                        {
                            BadgeText = badgeText,
                            DetailMessage = badgeText,
                            IsError = isErr,
                            IsSuccess = isOk
                        });
                        Dispatcher.BeginInvoke(new Action(() => { if (!_isClosing) RefreshTotemsPlaylist(); }));
                    },
                    () => RefreshTotemsPlaylist(),
                    (msg, isWarn, isSuccess) => ShowInlineAlert(msg, isWarn, isSuccess),
                    () => RunSafeAsync(() => ReconnectActiveAfterUpdateAsync(), "Reconectar Player"),
                    () => _isClosing,
                    preselectedExePath);
            }
            finally
            {
                _isUpdatingPlayers = false;
                if (_btnUpdatePlayers != null) _btnUpdatePlayers.IsEnabled = true;
            }
        }

        private async Task ReconnectActiveAfterUpdateAsync()
        {
            if (_isClosing || _config == null || !_config.IsPaired) return;
            _isUpdatingPlayers = false;
            System.Threading.CancellationToken unusedToken;
            int gen = BeginNewConnectionAttempt(out unusedToken);
            _isReconnecting = true;
            if (_telemetryTimer != null) _telemetryTimer.Stop();

            ResetAutoReconnectWindow();
            _consecutiveTelemetryFailures = 0;
            ShowOfflineBanner(false);
            SetConnectionState(false, "Reconectando (" + _config.LastKnownIp + ")...");

            string expectedBaseUrl = string.Format("https://{0}:{1}",
                string.IsNullOrEmpty(_config.LastKnownIp) ? "localhost" : _config.LastKnownIp,
                _config.HttpPort > 0 ? _config.HttpPort : AppInfo.DefaultHttpPort);
            if (_api == null || !string.Equals(_api.BaseUrl, expectedBaseUrl, StringComparison.OrdinalIgnoreCase))
            {
                AttachApiClient(new SyncApiClient(_config));
            }

            bool reconnected = false;
            try
            {
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    if (_isClosing || gen != _connectionGeneration) return;
                    var api = _api;
                    if (api == null) break;

                    InfoResponse info = null;
                    string err = null;
                    bool ok = await Task.Run(() => api.TestConnection(out info, out err, 3000));
                    if (_isClosing || gen != _connectionGeneration || _api != api) return;

                    if (!ok && api.LastErrorWasCertMismatch)
                    {
                        HandleCertMismatch();
                        return;
                    }

                    if (!ok && !string.IsNullOrEmpty(_config.LastKnownIp))
                    {
                        int curPort = _config.HttpPort > 0 ? _config.HttpPort : AppInfo.DefaultHttpPort;
                        var candidatePorts = new System.Collections.Generic.List<int>();
                        if (curPort != AppInfo.DefaultHttpPort) candidatePorts.Add(AppInfo.DefaultHttpPort);
                        for (int delta = 1; delta <= 2; delta++)
                        {
                            int p = curPort + delta;
                            if (p <= 65535 && !candidatePorts.Contains(p)) candidatePorts.Add(p);
                        }

                        for (int ci = 0; ci < candidatePorts.Count; ci++)
                        {
                            if (_isClosing || gen != _connectionGeneration) return;
                            int candPort = candidatePorts[ci];
                            var probeCfg = new ClientConfig
                            {
                                PairedTotemId = _config.PairedTotemId,
                                PairedTotemName = _config.PairedTotemName,
                                LastKnownIp = _config.LastKnownIp,
                                HttpPort = candPort,
                                AuthToken = _config.AuthToken,
                                ServerProofKey = _config.ServerProofKey,
                                CertFingerprint = _config.CertFingerprint,
                                ClientName = _config.ClientName
                            };
                            var probeApi = new SyncApiClient(probeCfg);
                            InfoResponse probeInfo = null;
                            string probeErr = null;
                            bool probeOk = await Task.Run(() => probeApi.TestConnection(out probeInfo, out probeErr, 1000));
                            if (_isClosing || gen != _connectionGeneration) return;
                            if (probeOk && probeInfo != null)
                            {
                                bool probeSame = string.IsNullOrEmpty(_config.PairedTotemId) ||
                                    string.IsNullOrEmpty(probeInfo.TotemId) ||
                                    string.Equals(probeInfo.TotemId, _config.PairedTotemId, StringComparison.OrdinalIgnoreCase);
                                if (probeSame)
                                {
                                    _config.HttpPort = candPort;
                                    var saved = _config.FindSavedTotem(_config.PairedTotemId, _config.LastKnownIp);
                                    if (saved != null) saved.HttpPort = candPort;
                                    _config.Save();
                                    AttachApiClient(new SyncApiClient(_config));
                                    info = probeInfo;
                                    ok = true;
                                    break;
                                }
                            }
                        }
                    }

                    if (ok && info != null)
                    {
                        bool sameTotem = string.IsNullOrEmpty(_config.PairedTotemId) ||
                            string.IsNullOrEmpty(info.TotemId) ||
                            string.Equals(info.TotemId, _config.PairedTotemId, StringComparison.OrdinalIgnoreCase);
                        if (sameTotem)
                        {
                            if (!string.IsNullOrEmpty(info.TotemName))
                            {
                                _config.PairedTotemName = info.TotemName;
                                UpdateTotemTitleDisplay();
                            }
                            if (await AcquireSessionAndStartTelemetry(gen))
                            {
                                MarkActiveTotemAvailability(true);
                                RefreshTotemsPlaylist();
                                reconnected = true;
                                break;
                            }
                            if (IsTotemTokenRevoked(GetActiveTotemKey()))
                            {
                                return;
                            }
                        }
                    }

                    if (attempt + 1 < 6)
                    {
                        await Task.Delay(1000);
                    }
                }
            }
            finally
            {
                if (gen == _connectionGeneration)
                {
                    _isReconnecting = false;
                }
            }

            if (!reconnected && !_isClosing && gen == _connectionGeneration)
            {
                await TryReconnectAsync(true);
            }
            if (!_isClosing)
            {
                await RefreshTotemsAvailabilityAsync();
            }
        }

        private void SetUploadStatusDisplay(string text, int kind = 0, string tooltip = null)
        {
            _lastUploadStatusText = text ?? string.Empty;
            _lastUploadStatusKind = kind;
            _lastUploadStatusTooltip = tooltip;
            if (_lblUploadStatus != null)
            {
                _lblUploadStatus.Foreground = kind == 3
                    ? Theme.DangerBrush
                    : (kind == 2
                        ? Theme.SuccessBrush
                        : (kind == 1 ? Theme.WarningBrush : Theme.TextSecondaryBrush));
                _lblUploadStatus.Text = _lastUploadStatusText;
                _lblUploadStatus.ToolTip = tooltip;
            }
        }

        private void OnStartUploadClick(object sender, RoutedEventArgs e)
        {
            RunSafeAsync(() => StartUploadAsync(), "Envio de mídia");
        }

        private async Task StartUploadAsync()
        {
            if (_isUploading)
            {
                var activeCts = _uploadCts;
                if (activeCts != null && !activeCts.IsCancellationRequested)
                {
                    activeCts.Cancel();
                    SetUploadStatusDisplay("Cancelando envio...", 1, null);
                    UpdateUploadButtonState();
                }
                return;
            }

            var filesToUpload = GetValidUploadFiles();
            if (filesToUpload.Count == 0) return;
            var uploadImageDurationsSnapshot = new System.Collections.Generic.Dictionary<string, int>(_uploadImageDurations, StringComparer.OrdinalIgnoreCase);

            var targets = GetSelectedUploadTargets();
            if (targets.Count == 0)
            {
                ShowInlineAlert("Selecione pelo menos um VKS Player de destino para enviar a mídia.", true, false);
                return;
            }

            if (_lastStatus != null && _lastStatus.DiskFreeBytes > 0)
            {
                string chkId = _config != null ? _config.PairedTotemId : string.Empty;
                string chkIp = _config != null ? _config.LastKnownIp : string.Empty;
                int chkPort = _config != null ? _config.HttpPort : AppInfo.DefaultHttpPort;
                bool activeInTargets = false;
                for (int i = 0; i < targets.Count; i++)
                {
                    if (IsSameTotemEntry(targets[i], chkId, chkIp, chkPort))
                    {
                        activeInTargets = true;
                        break;
                    }
                }
                if (activeInTargets)
                {
                    long totalUploadBytes = 0;
                    for (int i = 0; i < filesToUpload.Count; i++)
                    {
                        try { totalUploadBytes += new FileInfo(filesToUpload[i]).Length; } catch { }
                    }
                    double uploadMb = totalUploadBytes / (1024.0 * 1024.0);
                    double freeMb = _lastStatus.DiskFreeBytes / (1024.0 * 1024.0);
                    if (totalUploadBytes >= _lastStatus.DiskFreeBytes)
                    {
                        UiStyles.ShowThemedMessage(
                            this,
                            string.Format("Espaço insuficiente no VKS Player conectado.\nTamanho do envio: {0:0.0} MB\nEspaço livre: {1:0.0} MB", uploadMb, freeMb),
                            "Disco Cheio no Player",
                            MessageBoxButton.OK,
                            MessageBoxImage.Error);
                        return;
                    }
                    if (totalUploadBytes > (long)(_lastStatus.DiskFreeBytes * 0.95))
                    {
                        var confirmSpace = UiStyles.ShowThemedMessage(
                            this,
                            string.Format("Atenção: este envio ({0:0.0} MB) ocupará mais de 95% do espaço livre no Player ({1:0.0} MB).\nDeseja continuar?", uploadMb, freeMb),
                            "Espaço Crítico no Player",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Warning);
                        if (confirmSpace != MessageBoxResult.Yes) return;
                    }
                }
            }

            var myCts = new System.Threading.CancellationTokenSource();
            _uploadCts = myCts;
            var cancelToken = myCts.Token;

            _isUploading = true;
            _lastUploadProgress = 0;
            UpdateUploadButtonState();
            if (_pbUpload != null)
            {
                _pbUpload.IsIndeterminate = false;
                _pbUpload.Value = 0;
                _pbUpload.Visibility = Visibility.Visible;
            }
            SetUploadStatusDisplay(FormatUploadStatusText(filesToUpload.Count, targets.Count, 0, null), 0, null);

            lock (_totemUploadStatesLock)
            {
                _totemUploadStates.Clear();
            }
            RefreshTotemsPlaylist();

            var playImmediately = _chkPlayImmediately != null ? (_chkPlayImmediately.IsChecked == true) : _playImmediatelyChecked;
            var overwrite = _chkOverwrite != null ? (_chkOverwrite.IsChecked == true) : _overwriteChecked;
            var activeApiSnapshot = _api;
            bool isObserverSnapshot = _isObserverMode;
            string activeId = _config != null ? _config.PairedTotemId : string.Empty;
            string activeIp = _config != null ? _config.LastKnownIp : string.Empty;
            int activePort = _config != null ? _config.HttpPort : AppInfo.DefaultHttpPort;
            string clientNameSnapshot = _config != null ? _config.ClientName : "Usuario";
            int[] progressPerTarget = new int[targets.Count];
            string[] results = new string[targets.Count];
            bool[] successes = new bool[targets.Count];
            bool activeIncluded = false;
            const int maxAttempts = 3;

            long totalBytesSent = 0;
            int lastAvgPct = 0;
            string currentSpeedText = null;
            var speedStopwatch = System.Diagnostics.Stopwatch.StartNew();
            long lastSampleBytes = 0;
            long lastSampleMs = 0;
            double smoothedBps = 0;

            var speedTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            speedTimer.Tick += (s, ev) =>
            {
                if (_isClosing || cancelToken.IsCancellationRequested) return;
                long nowMs = speedStopwatch.ElapsedMilliseconds;
                long dtMs = nowMs - lastSampleMs;
                if (dtMs <= 0) return;

                long currentBytes = System.Threading.Interlocked.Read(ref totalBytesSent);
                long deltaBytes = currentBytes - lastSampleBytes;
                lastSampleBytes = currentBytes;
                lastSampleMs = nowMs;

                double instantBps = (deltaBytes * 1000.0) / dtMs;
                if (smoothedBps <= 0)
                {
                    smoothedBps = instantBps;
                }
                else
                {
                    smoothedBps = (smoothedBps * 0.65) + (instantBps * 0.35);
                }

                currentSpeedText = FormatTransferSpeed(smoothedBps);
                SetUploadStatusDisplay(FormatUploadStatusText(filesToUpload.Count, targets.Count, lastAvgPct, currentSpeedText), 0, null);
            };
            speedTimer.Start();

            try
            {
                var tasks = new System.Collections.Generic.List<Task>();
                for (int i = 0; i < targets.Count; i++)
                {
                    int idx = i;
                    var entry = targets[i];
                    bool isActive = IsSameTotemEntry(entry, activeId, activeIp, activePort);
                    if (isActive) activeIncluded = true;

                    tasks.Add(Task.Run(() =>
                    {
                        string targetName = !string.IsNullOrEmpty(entry.TotemName) ? entry.TotemName : entry.LastKnownIp;
                        string statusKey = GetTotemUploadStateKey(entry);
                        int filesOk = 0;
                        int maxAttemptsUsed = 1;
                        var fileErrors = new System.Collections.Generic.List<string>();

                        SyncApiClient clientToUse = null;
                        bool createdTemp = false;
                        string sessionAcquireError = null;
                        bool sessionReady = false;

                        try
                        {
                            if (isActive && activeApiSnapshot != null && !isObserverSnapshot)
                            {
                                clientToUse = activeApiSnapshot;
                            }
                            else
                            {
                                var tempCfg = new ClientConfig
                                {
                                    PairedTotemId = entry.TotemId,
                                    PairedTotemName = entry.TotemName,
                                    LastKnownIp = entry.LastKnownIp,
                                    HttpPort = entry.HttpPort > 0 ? entry.HttpPort : AppInfo.DefaultHttpPort,
                                    AuthToken = entry.AuthToken,
                                    ServerProofKey = entry.ServerProofKey,
                                    CertFingerprint = entry.CertFingerprint,
                                    ClientName = clientNameSnapshot
                                };
                                clientToUse = new SyncApiClient(tempCfg);
                                createdTemp = true;
                            }

                            // Acquire session ONCE per target before uploading all files in the batch
                            if (clientToUse.HasValidSession && !createdTemp)
                            {
                                sessionReady = true;
                            }
                            else
                            {
                                for (int attempt = 1; attempt <= maxAttempts; attempt++)
                                {
                                    if (_isClosing || cancelToken.IsCancellationRequested) break;
                                    if (attempt > maxAttemptsUsed) maxAttemptsUsed = attempt;
                                    if (attempt > 1)
                                    {
                                        SetTotemUploadState(statusKey, new TotemUploadState
                                        {
                                            BadgeText = string.Format("Tentativa {0}/{1}", attempt, maxAttempts),
                                            DetailMessage = string.Format("Reconectando sessão ({0}/{1}) após erro: {2}", attempt, maxAttempts, sessionAcquireError),
                                            IsRetrying = true
                                        });
                                        Dispatcher.BeginInvoke(new Action(() =>
                                        {
                                            if (!_isClosing) RefreshTotemsPlaylist();
                                        }));
                                        if (cancelToken.WaitHandle.WaitOne(attempt == 2 ? 1500 : 3000) || _isClosing || cancelToken.IsCancellationRequested)
                                        {
                                            break;
                                        }
                                    }

                                    bool isReadOnly;
                                    string activeOp;
                                    string sessErr;
                                    if (clientToUse.AcquireSession(out isReadOnly, out activeOp, out sessErr))
                                    {
                                        if (isReadOnly)
                                        {
                                            sessionAcquireError = "Em uso por " + (activeOp ?? "outro operador");
                                            break;
                                        }
                                        sessionReady = true;
                                        break;
                                    }

                                    sessionAcquireError = sessErr ?? "Offline ou sem resposta";
                                    if (!IsRetryableUploadError(clientToUse, sessionAcquireError) || attempt == maxAttempts) break;
                                }
                            }

                            if (!sessionReady)
                            {
                                if (!cancelToken.IsCancellationRequested)
                                {
                                    fileErrors.Add(sessionAcquireError ?? "Offline ou sem resposta");
                                }
                            }
                            else
                            {
                                for (int fileIdx = 0; fileIdx < filesToUpload.Count; fileIdx++)
                                {
                                    if (_isClosing || cancelToken.IsCancellationRequested) break;

                                    string filePath = filesToUpload[fileIdx];
                                    string fileName = Path.GetFileName(filePath);
                                    string lastError = "Erro desconhecido.";
                                    bool uploadedFile = false;
                                    bool playThisFile = playImmediately && (fileIdx == 0);

                                    for (int attempt = 1; attempt <= maxAttempts; attempt++)
                                    {
                                        if (_isClosing || cancelToken.IsCancellationRequested) break;
                                        if (attempt > maxAttemptsUsed) maxAttemptsUsed = attempt;

                                        if (attempt > 1)
                                        {
                                            SetTotemUploadState(statusKey, new TotemUploadState
                                            {
                                                BadgeText = string.Format("Tentativa {0}/{1}", attempt, maxAttempts),
                                                DetailMessage = string.Format("Tentando reenviar {0} ({1}/{2}) após erro: {3}", fileName, attempt, maxAttempts, lastError),
                                                IsRetrying = true
                                            });
                                            Dispatcher.BeginInvoke(new Action(() =>
                                            {
                                                if (!_isClosing) RefreshTotemsPlaylist();
                                            }));

                                            if (cancelToken.WaitHandle.WaitOne(attempt == 2 ? 1500 : 3000) || _isClosing || cancelToken.IsCancellationRequested)
                                            {
                                                break;
                                            }
                                        }

                                        try
                                        {
                                            if (!clientToUse.HasValidSession)
                                            {
                                                bool isReadOnlyRetry;
                                                string activeOpRetry;
                                                string retrySessErr;
                                                if (!clientToUse.AcquireSession(out isReadOnlyRetry, out activeOpRetry, out retrySessErr))
                                                {
                                                    lastError = retrySessErr ?? "Offline ou sem resposta";
                                                    if (!IsRetryableUploadError(clientToUse, lastError) || attempt == maxAttempts) break;
                                                    continue;
                                                }
                                                if (isReadOnlyRetry)
                                                {
                                                    lastError = "Em uso por " + (activeOpRetry ?? "outro operador");
                                                    break;
                                                }
                                            }

                                            int currentFileIdx = fileIdx;
                                            int? customImageDuration = null;
                                            int mappedSec;
                                            if (IsImageMediaPath(filePath) && uploadImageDurationsSnapshot.TryGetValue(filePath, out mappedSec))
                                            {
                                                customImageDuration = mappedSec;
                                            }
                                            string uploadErr;
                                            bool ok = clientToUse.UploadMedia(
                                                filePath,
                                                playThisFile,
                                                overwrite,
                                                out uploadErr,
                                                pct =>
                                                {
                                                    if (cancelToken.IsCancellationRequested) return;
                                                    int targetPct = ((currentFileIdx * 100) + pct) / filesToUpload.Count;
                                                    System.Threading.Volatile.Write(ref progressPerTarget[idx], targetPct);
                                                    int sum = 0;
                                                    for (int k = 0; k < progressPerTarget.Length; k++) sum += System.Threading.Volatile.Read(ref progressPerTarget[k]);
                                                    int avg = sum / progressPerTarget.Length;
                                                    Dispatcher.BeginInvoke(new Action(() =>
                                                    {
                                                        if (_isClosing || cancelToken.IsCancellationRequested) return;
                                                        lastAvgPct = avg;
                                                        _lastUploadProgress = avg;
                                                        if (_pbUpload != null) _pbUpload.Value = avg;
                                                        SetUploadStatusDisplay(FormatUploadStatusText(filesToUpload.Count, targets.Count, avg, currentSpeedText), 0, null);
                                                    }));
                                                },
                                                cancelToken,
                                                delta =>
                                                {
                                                    if (delta > 0 && !cancelToken.IsCancellationRequested)
                                                    {
                                                        System.Threading.Interlocked.Add(ref totalBytesSent, delta);
                                                    }
                                                },
                                                customImageDuration);

                                            if (ok)
                                            {
                                                uploadedFile = true;
                                                break;
                                            }

                                            lastError = uploadErr ?? "Falha no envio";
                                            if (!IsRetryableUploadError(clientToUse, lastError)) break;
                                        }
                                        catch (Exception ex)
                                        {
                                            lastError = ex.Message;
                                            if (!IsRetryableUploadError(clientToUse, lastError)) break;
                                        }
                                    }

                                    if (uploadedFile)
                                    {
                                        filesOk++;
                                    }
                                    else
                                    {
                                        fileErrors.Add(filesToUpload.Count == 1 ? lastError : string.Format("{0}: {1}", fileName, lastError));
                                    }
                                }
                            }
                        }
                        finally
                        {
                            if (createdTemp && clientToUse != null)
                            {
                                try { clientToUse.ReleaseSession(); } catch { }
                            }
                        }

                        System.Threading.Volatile.Write(ref progressPerTarget[idx], 100);
                        bool allFilesOk = filesOk == filesToUpload.Count;
                        successes[idx] = allFilesOk;
                        if (allFilesOk)
                        {
                            results[idx] = targetName + ": OK";
                            string detailOk = filesToUpload.Count == 1
                                ? (maxAttemptsUsed > 1
                                    ? string.Format("Enviado com sucesso na tentativa {0}/{1}.", maxAttemptsUsed, maxAttempts)
                                    : "Mídia enviada com sucesso.")
                                : string.Format("{0} arquivo(s) enviados com sucesso.", filesToUpload.Count);
                            SetTotemUploadState(statusKey, new TotemUploadState
                            {
                                BadgeText = "Enviado",
                                DetailMessage = detailOk,
                                IsSuccess = true,
                                ExpiresAtUtc = DateTime.UtcNow.AddSeconds(5)
                            });
                        }
                        else if (cancelToken.IsCancellationRequested)
                        {
                            results[idx] = targetName + ": Cancelado";
                            SetTotemUploadState(statusKey, new TotemUploadState
                            {
                                BadgeText = "Cancelado",
                                DetailMessage = filesOk > 0
                                    ? string.Format("Envio cancelado ({0} de {1} arquivo(s) já enviado(s)).", filesOk, filesToUpload.Count)
                                    : "Envio cancelado pelo operador.",
                                IsRetrying = true
                            });
                        }
                        else
                        {
                            string joinedErr = string.Join("; ", fileErrors.ToArray());
                            results[idx] = targetName + ": " + joinedErr;
                            SetTotemUploadState(statusKey, new TotemUploadState
                            {
                                BadgeText = filesOk > 0 ? string.Format("{0}/{1}", filesOk, filesToUpload.Count) : "Erro",
                                DetailMessage = filesOk > 0
                                    ? string.Format("{0} de {1} enviado(s). Erros: {2}", filesOk, filesToUpload.Count, joinedErr)
                                    : string.Format("Falha após {0} tentativa(s): {1}", maxAttemptsUsed, joinedErr),
                                IsError = true
                            });
                        }
                    }));
                }

                await Task.WhenAll(tasks.ToArray());
                if (_isClosing) return;
                RefreshTotemsPlaylist();

                int okCount = 0;
                var failedDetails = new System.Collections.Generic.List<string>();
                for (int i = 0; i < successes.Length; i++)
                {
                    if (successes[i]) okCount++;
                    else if (!string.IsNullOrEmpty(results[i])) failedDetails.Add(results[i]);
                }

                if (cancelToken.IsCancellationRequested)
                {
                    SetUploadStatusDisplay(
                        okCount > 0
                            ? string.Format("Envio cancelado ({0}/{1} Players concluídos).", okCount, targets.Count)
                            : "Envio cancelado pelo operador.",
                        1,
                        null);
                    ShowInlineAlert("Envio de mídia cancelado.", true, false);
                }
                else if (okCount == targets.Count)
                {
                    string okText;
                    if (filesToUpload.Count == 1)
                    {
                        okText = targets.Count == 1
                            ? (playImmediately ? "Enviada e reproduzindo!" : "Enviada com sucesso!")
                            : string.Format("Enviado para {0} de {1} Players!", okCount, targets.Count);
                    }
                    else
                    {
                        okText = targets.Count == 1
                            ? string.Format("{0} arquivos enviados com sucesso!", filesToUpload.Count)
                            : string.Format("{0} arquivos enviados para {1} Players!", filesToUpload.Count, okCount);
                    }
                    SetUploadStatusDisplay(okText, 2, null);

                    if (_config != null && _config.NotifyUploadComplete)
                    {
                        string alertMsg;
                        if (filesToUpload.Count == 1)
                        {
                            alertMsg = targets.Count == 1
                                ? (playImmediately ? "Mídia enviada e colocada em reprodução!" : "Envio de mídia concluído com sucesso!")
                                : string.Format("Mídia enviada simultaneamente para {0} VKS Players!", okCount);
                        }
                        else
                        {
                            alertMsg = targets.Count == 1
                                ? string.Format("{0} mídias enviadas para o VKS Player!", filesToUpload.Count)
                                : string.Format("{0} mídias enviadas simultaneamente para {1} VKS Players!", filesToUpload.Count, okCount);
                        }
                        ShowInlineAlert(alertMsg, false, true);
                        if (_config.NotifySound)
                        {
                            ChimePlayer.Play(ChimeKind.Success);
                        }
                    }
                }
                else if (okCount > 0)
                {
                    int failCount = targets.Count - okCount;
                    SetUploadStatusDisplay(
                        string.Format("Parcial: {0}/{1} enviados ({2} erro{3})", okCount, targets.Count, failCount, failCount == 1 ? "" : "s"),
                        1,
                        string.Join("\n", failedDetails.ToArray()));
                    ShowInlineAlert(string.Join(" • ", failedDetails.ToArray()), true, false);
                }
                else
                {
                    SetUploadStatusDisplay(
                        targets.Count == 1 ? ("Falha: " + results[0]) : "Falha no envio para os Players",
                        3,
                        string.Join("\n", failedDetails.ToArray()));
                    ShowInlineAlert(string.Join(" • ", failedDetails.ToArray()), true, false);
                }

                if (activeIncluded && okCount > 0 && _api != null)
                {
                    await RefreshFilesAsync();
                }
            }
            catch (Exception ex)
            {
                if (!_isClosing)
                {
                    SetUploadStatusDisplay("Erro: " + ex.Message, 3, null);
                }
            }
            finally
            {
                speedTimer.Stop();
                speedStopwatch.Stop();
                _isUploading = false;
                if (object.ReferenceEquals(_uploadCts, myCts))
                {
                    _uploadCts = null;
                }
                try { myCts.Dispose(); } catch { }
                if (!_isClosing)
                {
                    UpdateUploadButtonState();
                    if (_pbUpload != null) _pbUpload.Visibility = Visibility.Collapsed;
                }
            }
        }

        private static string FormatUploadStatusText(int fileCount, int targetCount, int pct, string speedText)
        {
            string baseText;
            if (fileCount == 1)
            {
                baseText = targetCount == 1
                    ? string.Format("Enviando... {0}%", pct)
                    : string.Format("Enviando para {0} Players... {1}%", targetCount, pct);
            }
            else
            {
                baseText = targetCount == 1
                    ? string.Format("Enviando {0} arquivos... {1}%", fileCount, pct)
                    : string.Format("Enviando {0} arquivos para {1} Players... {2}%", fileCount, targetCount, pct);
            }

            return string.IsNullOrEmpty(speedText) ? baseText : string.Format("{0} • {1}", baseText, speedText);
        }

        private static string FormatTransferSpeed(double bytesPerSec)
        {
            if (bytesPerSec >= 1024.0 * 1024.0)
            {
                return string.Format("{0:F1} MB/s", bytesPerSec / (1024.0 * 1024.0));
            }
            if (bytesPerSec >= 1024.0)
            {
                return string.Format("{0:F0} KB/s", bytesPerSec / 1024.0);
            }
            return string.Format("{0:F0} B/s", Math.Max(0, bytesPerSec));
        }

        private void OnForceUnlockClick(object sender, RoutedEventArgs e)
        {
            RunSafeAsync(async () =>
            {
                if (_api == null || _isClosing) return;

                var confirm = UiStyles.ShowThemedMessage(
                    this,
                    "Deseja forçar o desbloqueio da sessão no Totem?\nIsso desconectará o operador atual.",
                    "Forçar Desbloqueio",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                if (confirm != MessageBoxResult.Yes || _isClosing) return;

                var api = _api;
                if (api == null) return;

                string err = null;
                bool ok = await Task.Run(() => api.ForceUnlock(out err));
                if (_isClosing || _api != api) return;
                if (ok)
                {
                    _userReleasedControl = false;
                    ShowObserverBanner(false);
                    await AcquireSessionAndStartTelemetry();
                }
                else
                {
                    ShowInlineAlert(err ?? "Não foi possível forçar o desbloqueio.", true, false);
                }
            }, "Forçar desbloqueio");
        }

        private async Task TryAcquireExclusiveControlAsync()
        {
            var api = _api;
            if (_isClosing || api == null) return;
            string err = null;
            bool isReadOnly = false;
            string activeOp = null;
            bool ok = await Task.Run(() => api.AcquireSession(out isReadOnly, out activeOp, out err));
            if (_isClosing || _api != api) return;

            if (!ok)
            {
                if (IsUnauthorizedOrUnpairedError(api, err))
                {
                    HandleRevokedToken(GetActiveTotemKey());
                    return;
                }
                ShowInlineAlert(err ?? "Não foi possível assumir o controle do Totem.", true, false);
                return;
            }

            if (!isReadOnly)
            {
                _userReleasedControl = false;
                _isObserverMode = false;
                ShowObserverBanner(false);
                SetConnectionState(true, "Conectado (" + _config.LastKnownIp + ")");
                var sessInfo = api.LastSessionInfo;
                if (sessInfo != null)
                {
                    UpdateSessionInfoFooter(
                        sessInfo.SessionRemainingSeconds,
                        sessInfo.TokenRemainingDays,
                        sessInfo.TokenExpiresAt,
                        sessInfo.QueuePosition,
                        sessInfo.ConnectedCount,
                        sessInfo.MaxConnections);
                }
                ApplyControlPermissions();
                ShowInlineAlert("Controle exclusivo adquirido! Você agora é o operador deste Totem.", false, true);
                await RefreshFilesAsync();
                if (!_isClosing && _api == api && _telemetryTimer != null && !_telemetryTimer.IsEnabled)
                {
                    _telemetryTimer.Start();
                }
                RunSafeAsync(() => CheckRemotePackageUpdateAsync(api));
            }
            else
            {
                ShowInlineAlert(string.Format("O Totem ainda está sob controle do operador '{0}'. Aguarde a liberação.", activeOp ?? "Remoto"), true, false);
            }
        }

        private void OnReleaseControlClick(object sender, RoutedEventArgs e)
        {
            RunSafeAsync(async () =>
            {
                var api = _api;
                if (_isClosing || api == null) return;

                _userReleasedControl = true;
                CancelPendingConnectionAttempts();
                ResetAutoReconnectWindow();
                _isReconnecting = false;
                if (_telemetryTimer != null) _telemetryTimer.Stop();
                await Task.Run(() => { try { api.ReleaseSession(); } catch { } });
                if (_isClosing) return;
                MarkActiveTotemAvailability(true);
                _isObserverMode = false;
                ShowObserverBanner(false);
                ShowOfflineBanner(false);
                ResetActivePlayerUiState("Pasta: Desconectado");
                SetConnectionState(false, "Desconectado");
            }, "Desconectar");
        }

        private void OnUnpairClick(object sender, RoutedEventArgs e)
        {
            RunSafeAsync(async () =>
            {
                if (_isClosing) return;
                var confirm = UiStyles.ShowThemedMessage(
                    this,
                    "Deseja desparear este VKS Player?\nIsso removerá a confiança salva neste computador.",
                    "Desparear VKS Player",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (confirm != MessageBoxResult.Yes || _isClosing) return;

                CancelPendingConnectionAttempts();
                if (_telemetryTimer != null) _telemetryTimer.Stop();

                string oldKey = GetActiveTotemKey();
                var prevApi = _api;
                AttachApiClient(null);
                if (prevApi != null)
                {
                    await Task.Run(() =>
                    {
                        string unpairErr;
                        prevApi.Unpair(out unpairErr);
                    });
                }
                if (_isClosing) return;

                RemoveTotemTransientState(oldKey);
                _config.ClearPairing();
                _userReleasedControl = false;
                _isObserverMode = false;
                _isReconnecting = false;
                ShowObserverBanner(false);
                ResetAutoReconnectWindow();
                _consecutiveTelemetryFailures = 0;
                ShowOfflineBanner(false);
                ResetActivePlayerUiState("Pasta: VKS Player despareado");
                UpdateTotemTitleDisplay();
                RenderNetworkDiscoveryList();
                SetConnectionState(false, "Desconectado");
            }, "Desparear");
        }

        private void OnSetFixedPasswordClick(object sender, RoutedEventArgs e)
        {
            if (_isClosing || _api == null || !_config.IsPaired) return;

            bool isRenewalMode = _lastStatus != null
                && _lastStatus.HasFixedPassword
                && _lastStatus.TokenRemainingHours > 0
                && _lastStatus.TokenRemainingHours <= AppInfo.TokenExpiryWarningHours;

            var dlg = new Window
            {
                Title = isRenewalMode
                    ? string.Format("Renovar Senha Fixa (+{0} dias)", AppInfo.FixedPasswordTokenValidityDays)
                    : "Definir Senha Fixa",
                Width = 430,
                MinHeight = 215,
                MaxHeight = 360,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Background = Theme.WindowBg,
                Foreground = Theme.TextPrimary
            };
            UiStyles.ApplyNotionWindowDefaults(dlg);

            string rulesTooltip = isRenewalMode
                ? string.Format("Seu token está nas últimas 24 horas de validade. Ao revalidar a senha fixa atual, o acesso confiável será renovado por mais {0} dias.", AppInfo.FixedPasswordTokenValidityDays)
                : string.Format("Regras de senha válida:\n• Entre 6 e 12 caracteres\n• Aceita letras, números e símbolos (@#$%_-=!.*+?&)\n• Não utilize mais de 2 números ou letras sequenciais (ex.: 123, abc)\n• Não utilize todos os caracteres iguais\n• Validade de {0} dias (renovação automática ao conectar)", AppInfo.FixedPasswordTokenValidityDays);

            var stack = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
            var titleRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 12)
            };
            titleRow.Children.Add(new TextBlock
            {
                Text = isRenewalMode
                    ? string.Format("Reinsira sua senha fixa para renovar por +{0} dias:", AppInfo.FixedPasswordTokenValidityDays)
                    : "Defina uma senha fixa (6 a 12 caracteres):",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            });

            var infoBadge = new Border
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(9),
                Background = Theme.Brush(Theme.Neutral),
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Help,
                ToolTip = rulesTooltip,
                Child = new TextBlock
                {
                    Text = "i",
                    FontSize = 11,
                    FontWeight = FontWeights.Bold,
                    FontStyle = FontStyles.Italic,
                    Foreground = Theme.AccentBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, -1, 1, 0)
                }
            };
            titleRow.Children.Add(infoBadge);
            stack.Children.Add(titleRow);

            var txtPwd = new PasswordBox
            {
                MaxLength = AppInfo.FixedPasswordMaxLength,
                Height = 36,
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Style = UiStyles.CreateModernPasswordBoxStyle(),
                Margin = new Thickness(0, 0, 0, 8)
            };
            stack.Children.Add(txtPwd);

            var lblErr = new TextBlock
            {
                Text = "",
                FontSize = 11,
                Foreground = Theme.DangerBrush,
                TextWrapping = TextWrapping.Wrap,
                MinHeight = 16,
                Margin = new Thickness(0, 0, 0, 10)
            };
            stack.Children.Add(lblErr);

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var btnCancel = UiStyles.CreateGhostButton("Cancelar", 30);
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.IsCancel = true;
            btnCancel.Click += (cs, ce) => dlg.Close();
            btnRow.Children.Add(btnCancel);

            var btnSave = UiStyles.CreatePrimaryButton(isRenewalMode ? "Renovar (+30 dias)" : "Salvar Senha Fixa", 30, UiStyles.IconKey);
            btnSave.IsDefault = true;
            btnSave.Click += (ss, se) => RunSafeAsync(async () =>
            {
                var api = _api;
                if (api == null)
                {
                    lblErr.Foreground = Theme.DangerBrush;
                    lblErr.Text = "Conexão com o Player foi encerrada.";
                    return;
                }

                string pwd = (txtPwd.Password ?? "").Replace(" ", "").Trim();
                string valErr;
                if (!isRenewalMode && !AppInfo.IsValidFixedPassword(pwd, out valErr))
                {
                    lblErr.Foreground = Theme.DangerBrush;
                    lblErr.Text = valErr;
                    txtPwd.Focus();
                    return;
                }
                if (isRenewalMode && string.IsNullOrEmpty(pwd))
                {
                    lblErr.Foreground = Theme.DangerBrush;
                    lblErr.Text = "Informe a senha fixa para renovar.";
                    txtPwd.Focus();
                    return;
                }

                btnSave.IsEnabled = false;
                lblErr.Foreground = Theme.TextSecondaryBrush;
                lblErr.Text = isRenewalMode ? "Revalidando no Player..." : "Salvando no Player...";
                string apiErr = null;
                string renewMsg = null;
                bool ok = isRenewalMode
                    ? await Task.Run(() => api.RenewFixedPassword(pwd, out renewMsg, out apiErr))
                    : await Task.Run(() => api.SetFixedPassword(pwd, out apiErr));
                if (_isClosing) return;
                if (ok)
                {
                    dlg.Close();
                    _renewalPromptShownForSession = false;
                    ShowInlineAlert(
                        isRenewalMode
                            ? (renewMsg ?? "Senha fixa revalidada! Acesso renovado por mais 30 dias.")
                            : "Senha fixa configurada com sucesso neste VKS Player (validade: 30 dias)!",
                        false,
                        true);
                }
                else
                {
                    btnSave.IsEnabled = true;
                    lblErr.Foreground = Theme.DangerBrush;
                    lblErr.Text = apiErr ?? "Falha ao salvar senha fixa.";
                }
            }, "Senha fixa");
            btnRow.Children.Add(btnSave);
            stack.Children.Add(btnRow);

            UiStyles.ApplyNotionChrome(dlg, dlg.Title, stack, false, false);
            txtPwd.Focus();
            dlg.ShowDialog();
        }

        private void OnRenameOperatorClick()
        {
            string current = string.IsNullOrEmpty(_config.ClientName) ? "Usuario" : _config.ClientName;
            var dlg = new PromptDialog("Identificação do Operador", "Digite sua identificação exibida no VKS Player:", current);
            dlg.Owner = this;
            if (dlg.ShowDialog() == true)
            {
                string newName = (dlg.ResultText ?? "").Trim();
                if (string.IsNullOrEmpty(newName)) newName = "Usuario";
                _config.ClientName = newName;
                _config.Save();
                UpdateTotemTitleDisplay();
            }
        }

        private void ApplyQuickRssToggleVisual()
        {
            if (_btnQuickRssToggle == null) return;
            if (_activePlayerRssEnabled)
            {
                Color teal = Color.FromRgb(15, 118, 110);
                Color tealHover = Color.FromRgb(13, 148, 136);
                Color tealPressed = Color.FromRgb(17, 94, 89);
                _btnQuickRssToggle.Style = UiStyles.CreateModernButtonStyle(
                    teal, tealHover, tealPressed, Colors.White, 5, new Thickness(0), tealHover);
                _btnQuickRssToggle.Content = UiStyles.CreateVectorIcon(UiStyles.IconRss, Brushes.White, 13, 1.9, false);
                _btnQuickRssToggle.ToolTip = "Notícias RSS: ATIVAS na faixa de informações — Clique para desativar";
            }
            else
            {
                _btnQuickRssToggle.Style = UiStyles.CreateModernButtonStyle(
                    Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.TextSecondary, 5, new Thickness(0), Theme.Border);
                _btnQuickRssToggle.Content = UiStyles.CreateVectorIcon(UiStyles.IconRss, Theme.TextMutedBrush, 13, 1.8, false);
                _btnQuickRssToggle.ToolTip = _lastConnectedState
                    ? "Notícias RSS: DESATIVADAS — Clique para ativar as notícias configuradas na faixa de informações"
                    : "Notícias RSS / Faixa de Informações — Conecte a um player para ativar ou desativar";
            }
        }

        private void SyncQuickRssStateFromPlayer()
        {
            var apiSnap = _api;
            if (apiSnap == null || !_lastConnectedState || _isClosing) return;
            Task.Run(() =>
            {
                TotemConfigResponse cfg;
                string err;
                if (apiSnap.GetTotemConfig(out cfg, out err) && cfg != null)
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_isClosing || _api != apiSnap) return;
                        _activePlayerRssEnabled = cfg.RssEnabled;
                        ApplyQuickRssToggleVisual();
                    }));
                }
            });
        }

        private void OnQuickRssToggleClick()
        {
            var apiSnap = _api;
            if (apiSnap == null || !_lastConnectedState || _isObserverMode || _isTogglingQuickRss || _isClosing) return;
            _isTogglingQuickRss = true;
            if (_btnQuickRssToggle != null) _btnQuickRssToggle.IsEnabled = false;
            bool targetEnabled = !_activePlayerRssEnabled;

            Task.Run(() =>
            {
                TotemConfigResponse cfg;
                string gErr;
                bool gotCfg = apiSnap.GetTotemConfig(out cfg, out gErr) && cfg != null;
                if (!gotCfg)
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        _isTogglingQuickRss = false;
                        if (_btnQuickRssToggle != null) _btnQuickRssToggle.IsEnabled = _lastConnectedState && !_isObserverMode;
                        ShowInlineAlert(gErr ?? "Não foi possível consultar a configuração RSS do player.", true, false);
                    }));
                    return;
                }

                var feeds = cfg.RssFeeds ?? new System.Collections.Generic.List<RssFeedItem>();
                if (targetEnabled && feeds.Count == 0)
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        _isTogglingQuickRss = false;
                        if (_btnQuickRssToggle != null) _btnQuickRssToggle.IsEnabled = _lastConnectedState && !_isObserverMode;
                        ShowInlineAlert("Nenhum feed RSS configurado neste player ainda. Abrindo Central de Avisos → RSS / Notícias.", false, false);
                        SavedTotemEntry activeEntry = _config != null ? _config.FindSavedTotem(_config.PairedTotemId, _config.LastKnownIp) : null;
                        AlertCenterWindow.Show(this, apiSnap, GetConnectedPlayerShortName(), true, ShowInlineAlert, "rss", _config, activeEntry, () => RefreshTotemsPlaylist());
                        SyncQuickRssStateFromPlayer();
                    }));
                    return;
                }

                var req = new RssConfigRequest
                {
                    RssEnabled = targetEnabled,
                    RssRefreshMinutes = cfg.RssRefreshMinutes >= 15 ? cfg.RssRefreshMinutes : 30,
                    RssMaxItemsPerFeed = cfg.RssMaxItemsPerFeed >= 1 ? cfg.RssMaxItemsPerFeed : 8,
                    RssAlertPasses = cfg.RssAlertPasses >= 1 ? cfg.RssAlertPasses : 1,
                    RssHeadlinesPerCycle = cfg.RssHeadlinesPerCycle >= 1 ? cfg.RssHeadlinesPerCycle : 3,
                    RssFeeds = feeds
                };
                string sErr;
                bool ok = apiSnap.SetRssConfig(req, out sErr);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _isTogglingQuickRss = false;
                    if (_btnQuickRssToggle != null) _btnQuickRssToggle.IsEnabled = _lastConnectedState && !_isObserverMode;
                    if (_isClosing || _api != apiSnap) return;
                    if (ok)
                    {
                        _activePlayerRssEnabled = targetEnabled;
                        ApplyQuickRssToggleVisual();
                        ShowInlineAlert(
                            targetEnabled
                                ? string.Format("Notícias RSS ativadas na faixa de informações ({0} feed(s)).", feeds.Count)
                                : "Notícias RSS desativadas na faixa de informações.",
                            false, true);
                    }
                    else
                    {
                        ShowInlineAlert(sErr ?? "Falha ao alterar o estado do RSS no player.", true, false);
                    }
                }));
            });
        }

        private void OnRenameTotemClick(object sender, RoutedEventArgs e)
        {
            RunSafeAsync(async () =>
            {
                if (_api == null || _isObserverMode || _isClosing) return;

                string current = !string.IsNullOrEmpty(_config.PairedTotemName) ? _config.PairedTotemName : "KIOSK TELA1";
                var dlg = new PromptDialog("Renomear VKS Player", "Dê um nome para identificar este Player na rede.\nEx: TV Recepção, Painel 2º Andar, Totem Sala VIP", current);
                dlg.Owner = this;
                if (dlg.ShowDialog() == true && !_isClosing)
                {
                    var api = _api;
                    if (api == null) return;

                    string newName = (dlg.ResultText ?? "").Trim();
                    if (string.IsNullOrEmpty(newName) || string.Equals(newName, current, StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }

                    string err = null;
                    bool ok = await Task.Run(() => api.RenameTotem(newName, out err));
                    if (_isClosing || _api != api) return;
                    if (ok)
                    {
                        _config.UpsertSavedTotem(_config.PairedTotemId, newName, _config.LastKnownIp, _config.HttpPort, _config.AuthToken);
                        UpdateTotemTitleDisplay();
                        ShowInlineAlert(string.Format("Nome do VKS Player alterado para \"{0}\".", newName), false, true);
                    }
                    else
                    {
                        ShowInlineAlert(err ?? "Erro ao alterar identificação.", true, false);
                    }
                }
            }, "Renomear Player");
        }

        private void OnPairMenuClick(object sender, RoutedEventArgs e)
        {
            RunSafeAsync(() => ShowPairingDialogAsync(), "Pareamento");
        }

        private async Task ShowPairingDialogAsync()
        {
            if (_isClosing) return;
            if (_telemetryTimer != null) _telemetryTimer.Stop();

            var dlg = new PairingDialog(_config, string.Empty, _config.HttpPort, _lastConnectedState);
            dlg.Owner = this;
            if (dlg.ShowDialog() == true)
            {
                await CompletePairingDialogSuccessAsync(dlg);
            }
            else if (dlg.WasUnpaired)
            {
                if (_isClosing) return;
                CancelPendingConnectionAttempts();
                ResetAutoReconnectWindow();
                _isReconnecting = false;
                _userReleasedControl = false;

                if (_api != null)
                {
                    var prevApi = _api;
                    AttachApiClient(null);
                    await Task.Run(() => { try { prevApi.ReleaseSession(); } catch { } });
                    if (_isClosing) return;
                }

                _isObserverMode = false;
                ShowObserverBanner(false);
                _consecutiveTelemetryFailures = 0;
                ShowOfflineBanner(false);
                ResetActivePlayerUiState("Pasta: Nenhum VKS Player conectado");
                UpdateTotemTitleDisplay();
                RenderNetworkDiscoveryList();
                SetConnectionState(false, "Desconectado");
            }
            else if (!_isClosing && _api != null && _lastConnectedState && _telemetryTimer != null)
            {
                _telemetryTimer.Start();
            }
        }

        private static int SnapRemoteImageSecondsStep5(int value)
        {
            if (value <= 0) return 10;
            int snapped = ((value + 2) / 5) * 5;
            if (snapped < 5) snapped = 5;
            if (snapped > 45) snapped = 45;
            return snapped;
        }

        private async Task ShowRemoteImageDurationDialogAsync()
        {
            if (_isObserverMode || _isClosing) return;
            await ImageDurationDialog.ShowAsync(
                this,
                _api,
                _lastFolderResponse,
                _remoteImageDurationSeconds,
                SnapRemoteImageSecondsStep5,
                IsImageMediaPath,
                () => _isClosing,
                sec => { _remoteImageDurationSeconds = sec; },
                (msg, isWarn, isSuccess) => ShowInlineAlert(msg, isWarn, isSuccess),
                RunSafeAsync);
        }

        private void ApplyControlPermissions()
        {
            bool canEdit = !_isObserverMode && _api != null && _api.HasValidSession;

            if (_btnRemoteImageDurations != null) _btnRemoteImageDurations.IsEnabled = canEdit;
            if (_btnPrev != null) _btnPrev.IsEnabled = canEdit;
            if (_btnPlayPause != null) _btnPlayPause.IsEnabled = canEdit;
            if (_btnStop != null) _btnStop.IsEnabled = canEdit;
            if (_btnNext != null) _btnNext.IsEnabled = canEdit;
            if (_btnMute != null) _btnMute.IsEnabled = canEdit;
            if (_btnCloseKiosk != null) _btnCloseKiosk.IsEnabled = canEdit;
            if (_btnRestartPlayer != null) _btnRestartPlayer.IsEnabled = canEdit;
            bool isPaired = _config != null && _config.IsPaired;
            bool isConnected = _lastConnectedState && _api != null;
            if (_btnViewScreenshot != null) _btnViewScreenshot.IsEnabled = isConnected;
            if (_btnAlertCenter != null) _btnAlertCenter.IsEnabled = isConnected;
            if (_btnQuickRssToggle != null)
            {
                _btnQuickRssToggle.IsEnabled = isConnected && canEdit && !_isTogglingQuickRss;
                if (!isConnected)
                {
                    _quickRssSyncedForConnection = false;
                    _activePlayerRssEnabled = false;
                    ApplyQuickRssToggleVisual();
                }
                else if (!_quickRssSyncedForConnection)
                {
                    _quickRssSyncedForConnection = true;
                    SyncQuickRssStateFromPlayer();
                }
            }
            if (_remoteUpdateBanner != null && _remoteUpdateBanner.Visibility == Visibility.Visible && _bannerIsPlayerUpdate && _btnApplyRemoteSelfUpdate != null)
            {
                _btnApplyRemoteSelfUpdate.IsEnabled = !_isObserverMode && !_isUpdatingPlayers && !_isUploading;
            }

            if (_btnConnect != null) _btnConnect.Visibility = (isPaired && !isConnected) ? Visibility.Visible : Visibility.Collapsed;
            if (_btnReleaseControl != null) _btnReleaseControl.Visibility = isConnected ? Visibility.Visible : Visibility.Collapsed;
            if (_btnUnpair != null) _btnUnpair.Visibility = isPaired ? Visibility.Visible : Visibility.Collapsed;
            if (_btnFixedPassword != null) _btnFixedPassword.Visibility = (isPaired && isConnected) ? Visibility.Visible : Visibility.Collapsed;
            if (_btnPair != null)
            {
                _btnPair.Visibility = !isConnected ? Visibility.Visible : Visibility.Collapsed;
                _btnPair.Content = UiStyles.CreateIconTextContent(UiStyles.IconLink, isPaired ? "Parear Outro" : "Parear", Theme.TextPrimary);
            }
            if (_btnPlaySelected != null) _btnPlaySelected.IsEnabled = canEdit && _lstFiles != null && _lstFiles.SelectedItem != null;
            if (_btnDeleteSelected != null) _btnDeleteSelected.IsEnabled = canEdit && _lstFiles != null && _lstFiles.SelectedItem != null;
            if (_btnChangeFolder != null) _btnChangeFolder.IsEnabled = canEdit;
            if (_connectedPlayerBadge != null)
            {
                _connectedPlayerBadge.Visibility = isConnected ? Visibility.Visible : Visibility.Collapsed;
            }
            if (_operatorPanel != null) _operatorPanel.Visibility = Visibility.Collapsed;

            if (_radRemoteModeOff != null) _radRemoteModeOff.IsEnabled = canEdit;
            if (_radRemoteModeKiosk != null) _radRemoteModeKiosk.IsEnabled = canEdit;
            if (_radRemoteModeDesktop != null) _radRemoteModeDesktop.IsEnabled = canEdit;
            if (_radRemoteLoopPlaylist != null) _radRemoteLoopPlaylist.IsEnabled = canEdit;
            if (_radRemoteLoopSingle != null) _radRemoteLoopSingle.IsEnabled = canEdit;
            if (_lstFiles != null)
            {
                foreach (var itemObj in _lstFiles.Items)
                {
                    var itemLbi = itemObj as ListBoxItem;
                    if (itemLbi == null) continue;
                    var rowGrid = itemLbi.Content as Grid;
                    if (rowGrid == null) continue;
                    foreach (var child in rowGrid.Children)
                    {
                        var inlinePanel = child as StackPanel;
                        if (inlinePanel != null && Equals(inlinePanel.Tag, "inlineActions"))
                        {
                            inlinePanel.Visibility = (itemLbi == _lstFiles.SelectedItem && canEdit)
                                ? Visibility.Visible
                                : Visibility.Collapsed;
                        }
                    }
                }
            }
            UpdateUploadButtonState();
        }

        private void OnChangeRemoteStartupMode(string mode)
        {
            RunSafeAsync(async () =>
            {
                var api = _api;
                if (_isUpdatingConfigUi || api == null) return;
                if (_isObserverMode)
                {
                    SyncRemoteConfigRadiosFromLastStatus();
                    ShowInlineAlert("Modo Observador: apenas o operador ativo pode alterar configurações.", true, false);
                    return;
                }

                string err = null;
                bool ok = await Task.Run(() => api.SetRemoteStartupMode(mode, out err));
                if (_isClosing || _api != api) return;
                if (!ok)
                {
                    SyncRemoteConfigRadiosFromLastStatus();
                    ShowInlineAlert(err ?? "Erro ao alterar modo de inicialização no VKS Player.", true, false);
                }
            }, "Modo de inicialização");
        }

        private void OnChangeRemoteLoopMode(bool playlistMode)
        {
            RunSafeAsync(async () =>
            {
                var api = _api;
                if (_isUpdatingConfigUi || api == null) return;
                if (_isObserverMode)
                {
                    SyncRemoteConfigRadiosFromLastStatus();
                    ShowInlineAlert("Modo Observador: apenas o operador ativo pode alterar a repetição.", true, false);
                    return;
                }

                string err = null;
                bool ok = await Task.Run(() => api.SetRemoteLoopMode(playlistMode, out err));
                if (_isClosing || _api != api) return;
                if (!ok)
                {
                    SyncRemoteConfigRadiosFromLastStatus();
                    ShowInlineAlert(err ?? "Erro ao alterar modo de repetição no VKS Player.", true, false);
                }
            }, "Modo de repetição");
        }

        private Grid BuildSettingsView()
        {
            var outer = new Grid { Margin = new Thickness(16, 10, 16, 10) };
            outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Top bar: <- Voltar | Configurações
            var topCard = UiStyles.CreateCard(new Thickness(12, 8, 12, 8), 6);
            var topRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var btnBack = UiStyles.CreateGhostButton("Voltar", 28, UiStyles.IconArrowLeft);
            btnBack.Margin = new Thickness(0, 0, 12, 0);
            btnBack.Click += (s, e) => ToggleSettingsView(false);
            topRow.Children.Add(btnBack);
            topRow.Children.Add(new TextBlock
            {
                Text = "Configurações",
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            });
            topCard.Child = topRow;
            Grid.SetRow(topCard, 0);
            outer.Children.Add(topCard);

            // Body: Left nav + Right content
            var body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var navCard = UiStyles.CreateCard(new Thickness(8, 8, 8, 8), 6);
            var navStack = new StackPanel();
            navStack.Children.Add(CreateSettingsNavButton("Geral", UiStyles.IconBell));
            navStack.Children.Add(CreateSettingsNavButton("Rede & Firewall", UiStyles.IconShield, _isFirewallPending));
            navStack.Children.Add(CreateSettingsNavButton("Player", UiStyles.IconMonitor));
            navStack.Children.Add(CreateSettingsNavButton("Privacidade", UiStyles.IconShield));
            navStack.Children.Add(CreateSettingsNavButton("Atualizações", UiStyles.IconRefresh));
            navCard.Child = navStack;
            Grid.SetColumn(navCard, 0);
            body.Children.Add(navCard);

            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            _settingsContentHost = new StackPanel();
            scroll.Content = _settingsContentHost;
            Grid.SetColumn(scroll, 2);
            body.Children.Add(scroll);

            Grid.SetRow(body, 2);
            outer.Children.Add(body);

            RenderSettingsTab(_activeSettingsTab);
            return outer;
        }

        private void OpenSettingsToTab(string tabName)
        {
            _activeSettingsTab = tabName;
            if (_settingsView != null)
            {
                var parent = _settingsView.Parent as Grid;
                if (parent != null)
                {
                    bool wasVisible = _settingsView.Visibility == Visibility.Visible;
                    parent.Children.Remove(_settingsView);
                    _settingsView = BuildSettingsView();
                    _settingsView.Visibility = wasVisible ? Visibility.Visible : Visibility.Collapsed;
                    parent.Children.Add(_settingsView);
                }
            }
            ToggleSettingsView(true);
        }

        private void CheckRemoteFirewallPendingAsync()
        {
            Task.Run(() =>
            {
                bool configured = RemoteFirewallHelper.IsFirewallConfigured(AppInfo.DefaultDiscoveryPort);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_isClosing) return;
                    _isFirewallPending = !configured;
                    UpdateFirewallPendingIndicators();
                }));
            });
        }

        private object BuildSettingsButtonContent(bool settingsOpen)
        {
            var iconBrush = settingsOpen ? Theme.AccentTextBrush : Theme.TextPrimary;
            var icon = UiStyles.CreateVectorIcon(UiStyles.IconSettings, iconBrush, 13.5, 1.75, false);
            if (!_isFirewallPending || settingsOpen) return icon;

            var grid = new Grid { Width = 30, Height = 30 };
            grid.Children.Add(icon);
            var dot = new Border
            {
                Width = 7,
                Height = 7,
                CornerRadius = new CornerRadius(3.5),
                Background = Theme.WarningBrush,
                BorderBrush = Theme.CardBg,
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 3, 3, 0)
            };
            grid.Children.Add(dot);
            return grid;
        }

        private void UpdateFirewallPendingIndicators()
        {
            if (_btnSettings != null)
            {
                _btnSettings.Content = BuildSettingsButtonContent(_isSettingsViewOpen);
                if (!_isSettingsViewOpen)
                {
                    _btnSettings.ToolTip = _isFirewallPending
                        ? "Configurações (1 pendência: Firewall do Windows)"
                        : "Configurações";
                }
            }
            if (_btnFooterFirewallPending != null)
            {
                _btnFooterFirewallPending.Visibility = _isFirewallPending ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private Button CreateSettingsNavButton(string title, string icon, bool showWarningDot = false)
        {
            bool active = string.Equals(_activeSettingsTab, title, StringComparison.OrdinalIgnoreCase);
            var btn = active
                ? UiStyles.CreatePrimaryButton(title, 34, icon)
                : UiStyles.CreateGhostButton(title, 34, icon);
            if (showWarningDot)
            {
                var dock = new DockPanel { LastChildFill = true, HorizontalAlignment = HorizontalAlignment.Stretch };
                var dot = new Border
                {
                    Width = 7,
                    Height = 7,
                    CornerRadius = new CornerRadius(3.5),
                    Background = Theme.WarningBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(6, 0, 2, 0),
                    ToolTip = "Pendência de configuração"
                };
                DockPanel.SetDock(dot, Dock.Right);
                dock.Children.Add(dot);
                dock.Children.Add(UiStyles.CreateIconTextContent(icon, title, active ? Theme.AccentTextBrush : Theme.TextPrimary, 14, 7, false));
                btn.Content = dock;
            }
            btn.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            btn.Margin = new Thickness(0, 0, 0, 4);
            btn.Click += (s, e) =>
            {
                _activeSettingsTab = title;
                if (_settingsView != null)
                {
                    var parent = _settingsView.Parent as Grid;
                    if (parent != null)
                    {
                        parent.Children.Remove(_settingsView);
                        _settingsView = BuildSettingsView();
                        parent.Children.Add(_settingsView);
                        return;
                    }
                }
                RenderSettingsTab(title);
            };
            return btn;
        }

        private void ToggleSettingsView(bool show)
        {
            if (_mainContentView == null || _settingsView == null) return;
            _isSettingsViewOpen = show;
            if (show)
            {
                RenderSettingsTab(_activeSettingsTab);
                _mainContentView.Visibility = Visibility.Collapsed;
                _settingsView.Visibility = Visibility.Visible;
            }
            else
            {
                _settingsView.Visibility = Visibility.Collapsed;
                _mainContentView.Visibility = Visibility.Visible;
            }

            if (_btnSettings != null)
            {
                if (show)
                {
                    _btnSettings.Content = BuildSettingsButtonContent(true);
                    _btnSettings.ToolTip = "Voltar para a tela principal";
                    _btnSettings.Style = UiStyles.CreateModernButtonStyle(Theme.Accent, Theme.AccentHover, Theme.AccentPressed, Theme.AccentText, 6, new Thickness(0));
                }
                else
                {
                    _btnSettings.Content = BuildSettingsButtonContent(false);
                    _btnSettings.ToolTip = _isFirewallPending
                        ? "Configurações (1 pendência: Firewall do Windows)"
                        : "Configurações";
                    _btnSettings.Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 6, new Thickness(0), Theme.Border);
                }
            }
        }

        private void RenderSettingsTab(string tab)
        {
            if (_settingsContentHost == null) return;
            _settingsContentHost.Children.Clear();

            bool isPaired = _config != null && _config.IsPaired;
            bool isConnected = _lastConnectedState && _api != null;
            bool canEdit = !_isObserverMode && _api != null && _api.HasValidSession;

            if (tab == "Geral" || tab == "Notificações")
            {
                var card = UiStyles.CreateCard(new Thickness(16, 14, 16, 14), 6);
                var stack = new StackPanel();
                stack.Children.Add(UiStyles.CreateSectionHeader("NOTIFICAÇÕES", UiStyles.IconBell, Theme.AccentLabelBrush));

                stack.Children.Add(CreateSettingsToggleRow(
                    "Conexão perdida",
                    "Avisar quando o totem ficar offline",
                    _config.NotifyConnectionLost,
                    val => { _config.NotifyConnectionLost = val; _config.Save(); }));

                stack.Children.Add(CreateSettingsToggleRow(
                    "Envio de mídia concluído",
                    "Confirmar quando o upload terminar",
                    _config.NotifyUploadComplete,
                    val => { _config.NotifyUploadComplete = val; _config.Save(); }));

                stack.Children.Add(CreateSettingsToggleRow(
                    "Sessão prestes a expirar",
                    "Lembrete 1 minuto antes de encerrar a sessão",
                    _config.NotifySessionExpiring,
                    val => { _config.NotifySessionExpiring = val; _config.Save(); }));

                stack.Children.Add(CreateSettingsToggleRow(
                    "Sons de alerta",
                    "Tocar som nas notificações e lembretes",
                    _config.NotifySound,
                    val => { _config.NotifySound = val; _config.Save(); if (val) ChimePlayer.Play(ChimeKind.Success); }));

                card.Child = stack;
                _settingsContentHost.Children.Add(card);
            }
            else if (tab == "Rede & Firewall")
            {
                // Card: Interface de Rede e Descoberta
                var netCard = UiStyles.CreateCard(new Thickness(16, 14, 16, 14), 6);
                netCard.Margin = new Thickness(0, 0, 0, 12);
                var netStack = new StackPanel();
                netStack.Children.Add(UiStyles.CreateSectionHeader("INTERFACE DE REDE E DESCOBERTA", UiStyles.IconMonitor, Theme.AccentLabelBrush));

                var lblNetDesc = new TextBlock
                {
                    Text = "Escolha em qual placa de rede o VKS Remote envia a descoberta UDP. Se a placa salva for desconectada, a busca volta automaticamente para as redes físicas.",
                    FontSize = 11.5,
                    Foreground = Theme.TextSecondaryBrush,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 6, 0, 10)
                };
                netStack.Children.Add(lblNetDesc);

                var ifaceRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
                ifaceRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                ifaceRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                ifaceRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var cmbIface = new ComboBox
                {
                    Height = 28,
                    Style = UiStyles.CreateModernComboBoxStyle()
                };
                var btnRefreshIfaces = UiStyles.CreateGhostButton("Atualizar", 28, UiStyles.IconRefresh);
                bool suppressIfaceChange = false;
                Action populateIfaces = () =>
                {
                    suppressIfaceChange = true;
                    cmbIface.Items.Clear();
                    cmbIface.Items.Add(new ComboBoxItem { Content = "Automático (todas as redes físicas)", Tag = string.Empty });
                    cmbIface.Items.Add(new ComboBoxItem { Content = "Todas as redes (inclui VPN / virtuais)", Tag = "all" });
                    var list = AppInfo.GetAvailableIpv4Interfaces();
                    for (int i = 0; i < list.Count; i++)
                    {
                        cmbIface.Items.Add(new ComboBoxItem { Content = list[i].DisplayText, Tag = list[i].Id });
                    }
                    string saved = _config.NetworkInterfaceId ?? string.Empty;
                    int idx = 0;
                    for (int i = 0; i < cmbIface.Items.Count; i++)
                    {
                        var ci = cmbIface.Items[i] as ComboBoxItem;
                        if (ci != null && string.Equals(ci.Tag as string ?? string.Empty, saved, StringComparison.OrdinalIgnoreCase))
                        {
                            idx = i;
                            break;
                        }
                    }
                    cmbIface.SelectedIndex = idx;
                    suppressIfaceChange = false;
                };
                populateIfaces();

                cmbIface.SelectionChanged += (s, ev) =>
                {
                    if (suppressIfaceChange) return;
                    var ci = cmbIface.SelectedItem as ComboBoxItem;
                    _config.NetworkInterfaceId = ci != null ? (ci.Tag as string ?? string.Empty) : string.Empty;
                    _config.Save();
                    ShowInlineAlert("Interface de rede de descoberta atualizada.", false, true);
                };
                btnRefreshIfaces.Click += (s, ev) => populateIfaces();

                Grid.SetColumn(cmbIface, 0);
                ifaceRow.Children.Add(cmbIface);
                Grid.SetColumn(btnRefreshIfaces, 2);
                ifaceRow.Children.Add(btnRefreshIfaces);
                netStack.Children.Add(ifaceRow);

                netStack.Children.Add(new TextBlock
                {
                    Text = "Sub-redes extras (opcional — CIDR, faixa ou IP:porta separados por vírgula):",
                    FontSize = 11.5,
                    Foreground = Theme.TextSecondaryBrush,
                    Margin = new Thickness(0, 0, 0, 4)
                });
                var extraRow = new Grid();
                extraRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                extraRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                extraRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var txtExtra = new TextBox
                {
                    Text = _config.ExtraScanSubnets ?? string.Empty,
                    Height = 28,
                    Style = UiStyles.CreateModernTextBoxStyle(),
                    ToolTip = "Ex.: 192.168.1.0/24, 10.10.20.1-50, 192.168.2.0/24:48902"
                };
                var btnSaveExtra = UiStyles.CreatePrimaryButton("Salvar", 28, UiStyles.IconCheck);
                btnSaveExtra.Click += (s, ev) =>
                {
                    _config.ExtraScanSubnets = (txtExtra.Text ?? string.Empty).Trim();
                    _config.Save();
                    ShowInlineAlert("Sub-redes extras salvas.", false, true);
                };
                Grid.SetColumn(txtExtra, 0);
                extraRow.Children.Add(txtExtra);
                Grid.SetColumn(btnSaveExtra, 2);
                extraRow.Children.Add(btnSaveExtra);
                netStack.Children.Add(extraRow);

                netCard.Child = netStack;
                _settingsContentHost.Children.Add(netCard);

                // Card: Firewall do Windows (Remote)
                var fwCard = UiStyles.CreateCard(new Thickness(16, 14, 16, 14), 6);
                var fwStack = new StackPanel();
                var fwHeaderDock = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
                var badgeFw = UiStyles.CreateStatusBadge("Verificando...", Theme.Neutral, Theme.TextSecondary, Theme.TextMuted, 10.5, new Thickness(8, 2, 8, 2));
                DockPanel.SetDock(badgeFw, Dock.Right);
                fwHeaderDock.Children.Add(badgeFw);
                fwHeaderDock.Children.Add(UiStyles.CreateSectionHeader("FIREWALL DO WINDOWS", UiStyles.IconShield, Theme.AccentLabelBrush));
                fwStack.Children.Add(fwHeaderDock);

                var lblFwDesc = new TextBlock
                {
                    Text = string.Format("Libera o executável do Remote e a porta UDP {0} (descoberta na rede local/VPN) no Firewall do Windows.", AppInfo.DefaultDiscoveryPort),
                    FontSize = 11.5,
                    Foreground = Theme.TextSecondaryBrush,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 10)
                };
                fwStack.Children.Add(lblFwDesc);

                var btnConfigureFw = UiStyles.CreateGhostButton("Liberar Firewall", 28, UiStyles.IconShield);
                btnConfigureFw.HorizontalAlignment = HorizontalAlignment.Left;
                fwStack.Children.Add(btnConfigureFw);

                Action refreshFwBadge = () =>
                {
                    Task.Run(() =>
                    {
                        bool configured = RemoteFirewallHelper.IsFirewallConfigured(AppInfo.DefaultDiscoveryPort);
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (_isClosing) return;
                            _isFirewallPending = !configured;
                            UpdateFirewallPendingIndicators();
                            if (configured)
                            {
                                UiStyles.UpdateStatusBadge(badgeFw, Theme.SuccessTint, Theme.Success, Theme.Success, "Liberado");
                            }
                            else
                            {
                                UiStyles.UpdateStatusBadge(badgeFw, Theme.WarningTint, Theme.Warning, Theme.Warning, "Pendente");
                            }
                        }));
                    });
                };
                refreshFwBadge();

                btnConfigureFw.Click += (s, e) =>
                {
                    string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                    string fwErr;
                    if (RemoteFirewallHelper.ConfigureFirewall(AppInfo.DefaultDiscoveryPort, exePath, out fwErr))
                    {
                        refreshFwBadge();
                        UiStyles.ShowThemedMessage(this, "Regras do Firewall do Windows configuradas com sucesso para o VKS Remote!", "Firewall Configurado", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    else
                    {
                        refreshFwBadge();
                        UiStyles.ShowThemedMessage(this, "Não foi possível configurar o Firewall:\n\n" + fwErr, "Firewall", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                };

                fwCard.Child = fwStack;
                _settingsContentHost.Children.Add(fwCard);
            }
            else if (tab == "Atualizações")
            {
                // Card: Atualizações do Remote
                var updCard = UiStyles.CreateCard(new Thickness(16, 14, 16, 14), 6);
                var updStack = new StackPanel();
                var updHeaderDock = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                var badgeUpd = UiStyles.CreateStatusBadge(
                    "v" + AppInfo.Version,
                    Theme.Neutral,
                    Theme.Border,
                    Theme.TextSecondary,
                    10.5,
                    new Thickness(8, 2, 8, 2));
                DockPanel.SetDock(badgeUpd, Dock.Right);
                updHeaderDock.Children.Add(badgeUpd);
                updHeaderDock.Children.Add(UiStyles.CreateSectionHeader("ATUALIZAÇÕES DO REMOTE", UiStyles.IconRefresh, Theme.AccentLabelBrush));
                updStack.Children.Add(updHeaderDock);

                updStack.Children.Add(CreateSettingsInfoRow("Versão atual", AppInfo.DisplayVersion + " (" + AppInfo.Version + ")"));

                var lblUpdStatus = new TextBlock
                {
                    Text = "Ainda não verificado.",
                    FontSize = 11.5,
                    Foreground = Theme.TextSecondaryBrush,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 8, 0, 8)
                };
                updStack.Children.Add(lblUpdStatus);

                var chkAutoCheck = new CheckBox
                {
                    Content = "Verificar automaticamente (ao abrir e a cada 6 horas)",
                    IsChecked = _config.AutoCheckUpdates != false,
                    Style = UiStyles.CreateNotionCheckBoxStyle(),
                    Foreground = Theme.TextPrimary,
                    FontSize = 12,
                    Margin = new Thickness(0, 0, 0, 10)
                };
                chkAutoCheck.Checked += (s, e) =>
                {
                    _config.AutoCheckUpdates = true;
                    _config.Save();
                    if (_updateManager != null) _updateManager.UpdateScheduleState();
                };
                chkAutoCheck.Unchecked += (s, e) =>
                {
                    _config.AutoCheckUpdates = false;
                    _config.Save();
                    if (_updateManager != null) _updateManager.UpdateScheduleState();
                };
                updStack.Children.Add(chkAutoCheck);

                var updBtns = new WrapPanel { Orientation = Orientation.Horizontal };
                var btnRestartUpd = UiStyles.CreatePrimaryButton("Reiniciar e atualizar", 28, UiStyles.IconRefresh);
                btnRestartUpd.Margin = new Thickness(0, 0, 8, 4);
                btnRestartUpd.Visibility = Visibility.Collapsed;
                var btnCheckUpd = UiStyles.CreatePrimaryButton("Verificar atualizações", 28, UiStyles.IconRefresh);
                btnCheckUpd.Margin = new Thickness(0, 0, 8, 4);
                var btnReleaseNotes = UiStyles.CreateGhostButton("Novidades da versão", 28, UiStyles.IconFile);
                btnReleaseNotes.Margin = new Thickness(0, 0, 8, 4);
                var btnForceUpd = UiStyles.CreateGhostButton("Forçar atualização", 28, UiStyles.IconRefresh);
                btnForceUpd.Margin = new Thickness(0, 0, 0, 4);
                updBtns.Children.Add(btnRestartUpd);
                updBtns.Children.Add(btnCheckUpd);
                updBtns.Children.Add(btnReleaseNotes);
                updBtns.Children.Add(btnForceUpd);
                updStack.Children.Add(updBtns);

                Action syncRemoteUpdUi = () =>
                {
                    if (_updateManager == null) return;
                    bool busy = _updateManager.State == UpdateState.Checking || _updateManager.State == UpdateState.Downloading;
                    bool ready = _updateManager.IsUpdateReady;
                    btnCheckUpd.IsEnabled = !busy;
                    btnForceUpd.IsEnabled = !busy;
                    btnReleaseNotes.IsEnabled = _updateManager.LatestRelease != null;
                    btnRestartUpd.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
                    lblUpdStatus.Text = _updateManager.StatusMessage;

                    if (ready)
                    {
                        UiStyles.UpdateStatusBadge(badgeUpd, Theme.SuccessTint, Theme.Success, Theme.Success, "v" + _updateManager.LatestRelease.Version);
                        lblUpdStatus.Foreground = Theme.SuccessBrush;
                    }
                    else if (_updateManager.State == UpdateState.Error)
                    {
                        UiStyles.UpdateStatusBadge(badgeUpd, Theme.DangerTint, Theme.Danger, Theme.Danger, "Erro");
                        lblUpdStatus.Foreground = Theme.DangerBrush;
                    }
                    else if (_updateManager.State == UpdateState.UpToDate)
                    {
                        UiStyles.UpdateStatusBadge(badgeUpd, Theme.SuccessTint, Theme.Success, Theme.Success, "Atualizado");
                        lblUpdStatus.Foreground = Theme.SuccessBrush;
                    }
                    else
                    {
                        UiStyles.UpdateStatusBadge(badgeUpd, Theme.Neutral, Theme.TextSecondary, Theme.TextMuted, "v" + AppInfo.Version);
                        lblUpdStatus.Foreground = Theme.TextSecondaryBrush;
                    }
                };
                if (_updateManager != null)
                {
                    Action handler = () => syncRemoteUpdUi();
                    _updateManager.StateChanged += handler;
                    updCard.Unloaded += (s, e) =>
                    {
                        if (_updateManager != null) _updateManager.StateChanged -= handler;
                    };
                }
                syncRemoteUpdUi();

                btnRestartUpd.Click += (s, e) => ApplyReadyRemoteUpdate(this);
                btnCheckUpd.Click += async (s, e) =>
                {
                    if (_updateManager != null) await _updateManager.CheckAndDownloadAsync(false, true);
                };
                btnReleaseNotes.Click += (s, e) => ShowRemoteReleaseNotesDialog(this);
                btnForceUpd.Click += async (s, e) =>
                {
                    if (_updateManager == null) return;
                    var ans = UiStyles.ShowThemedMessage(
                        this,
                        "Deseja baixar e reinstalar a última versão publicada mesmo que seja igual à atual?",
                        "Forçar atualização",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);
                    if (ans != MessageBoxResult.Yes) return;
                    await _updateManager.CheckAndDownloadAsync(true, true);
                    if (_updateManager.IsUpdateReady)
                    {
                        ApplyReadyRemoteUpdate(this);
                    }
                };

                updCard.Child = updStack;
                _settingsContentHost.Children.Add(updCard);

                // Card: Atualização automática do Player
                var pUpdCard = UiStyles.CreateCard(new Thickness(16, 14, 16, 14), 6);
                pUpdCard.Margin = new Thickness(0, 12, 0, 0);
                var pUpdStack = new StackPanel();
                pUpdStack.Children.Add(UiStyles.CreateSectionHeader("ATUALIZAÇÃO AUTOMÁTICA DO PLAYER", UiStyles.IconRefresh, Theme.AccentLabelBrush));

                if (!isConnected)
                {
                    pUpdStack.Children.Add(CreateSettingsInfoRow("Agendamento no Player", "Conecte-se a um VKS Player para configurar a verificação e instalação fora do horário."));
                }
                else
                {
                    var lblPUpdStatus = new TextBlock
                    {
                        Text = "Carregando configurações de atualização do Player...",
                        FontSize = 11.5,
                        Foreground = Theme.TextSecondaryBrush,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 4, 0, 8)
                    };
                    pUpdStack.Children.Add(lblPUpdStatus);

                    var chkPAutoCheck = new CheckBox
                    {
                        Content = "Verificar novas versões automaticamente pela internet",
                        Style = UiStyles.CreateNotionCheckBoxStyle(),
                        Foreground = Theme.TextPrimary,
                        FontSize = 12,
                        IsEnabled = false,
                        Margin = new Thickness(0, 0, 0, 8)
                    };
                    pUpdStack.Children.Add(chkPAutoCheck);

                    var pTimeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
                    var chkPOffHours = new CheckBox
                    {
                        Content = "Instalar automaticamente fora do horário às",
                        Style = UiStyles.CreateNotionCheckBoxStyle(),
                        Foreground = Theme.TextPrimary,
                        FontSize = 12,
                        VerticalAlignment = VerticalAlignment.Center,
                        IsEnabled = false,
                        Margin = new Thickness(0, 0, 8, 0)
                    };
                    var txtPTime = new TextBox
                    {
                        Text = "03:00",
                        Width = 62,
                        Height = 26,
                        FontSize = 11.5,
                        HorizontalContentAlignment = HorizontalAlignment.Center,
                        VerticalContentAlignment = VerticalAlignment.Center,
                        Style = UiStyles.CreateModernTextBoxStyle(),
                        IsEnabled = false
                    };
                    pTimeRow.Children.Add(chkPOffHours);
                    pTimeRow.Children.Add(txtPTime);
                    pUpdStack.Children.Add(pTimeRow);

                    var btnSavePUpd = UiStyles.CreatePrimaryButton("Salvar no Player", 28, UiStyles.IconCheck);
                    btnSavePUpd.HorizontalAlignment = HorizontalAlignment.Left;
                    btnSavePUpd.IsEnabled = false;
                    pUpdStack.Children.Add(btnSavePUpd);

                    chkPOffHours.Checked += (s, e) => { txtPTime.IsEnabled = canEdit; };
                    chkPOffHours.Unchecked += (s, e) => { txtPTime.IsEnabled = false; };

                    var apiRefUpd = _api;
                    Task.Run(() =>
                    {
                        UpdateConfigResponse uResp;
                        string uErr;
                        bool ok = apiRefUpd.GetUpdateConfig(out uResp, out uErr);
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (_isClosing) return;
                            if (!ok || uResp == null)
                            {
                                lblPUpdStatus.Text = "Este Player ainda não suporta esta opção remotamente (atualize-o uma vez).";
                                return;
                            }
                            chkPAutoCheck.IsChecked = uResp.AutoCheckUpdates;
                            chkPOffHours.IsChecked = uResp.AutoInstallOffHours;
                            txtPTime.Text = SharedGitHubUpdateService.NormalizeInstallTime(uResp.AutoInstallTime);
                            chkPAutoCheck.IsEnabled = canEdit;
                            chkPOffHours.IsEnabled = canEdit;
                            txtPTime.IsEnabled = canEdit && uResp.AutoInstallOffHours;
                            btnSavePUpd.IsEnabled = canEdit;
                            lblPUpdStatus.Text = canEdit
                                ? "Configure se o Player busca versões na internet e se instala sozinho no horário escolhido."
                                : "Modo Observador: somente o operador exclusivo pode alterar estas opções.";
                        }));
                    });

                    btnSavePUpd.Click += (s, e) =>
                    {
                        int hh, mm;
                        if (!SharedGitHubUpdateService.IsValidInstallTime(txtPTime.Text, out hh, out mm))
                        {
                            UiStyles.ShowThemedMessage(this, "Informe um horário válido no formato HH:mm (ex.: 03:00).", "Horário inválido", MessageBoxButton.OK, MessageBoxImage.Warning);
                            return;
                        }
                        string normTime = string.Format("{0:00}:{1:00}", hh, mm);
                        bool ac = chkPAutoCheck.IsChecked == true;
                        bool oh = chkPOffHours.IsChecked == true;
                        btnSavePUpd.IsEnabled = false;
                        RunSafeAsync(async () =>
                        {
                            string setErr = null;
                            bool ok = await Task.Run(() => apiRefUpd.SetUpdateConfig(ac, oh, normTime, out setErr));
                            if (!_isClosing)
                            {
                                btnSavePUpd.IsEnabled = canEdit;
                                if (ok)
                                {
                                    txtPTime.Text = normTime;
                                    ShowInlineAlert("Configurações de atualização salvas no Player.", false, true);
                                    lblPUpdStatus.Foreground = Theme.SuccessBrush;
                                    lblPUpdStatus.Text = oh
                                        ? ("Salvo! Instalação automática fora do horário às " + normTime + ".")
                                        : "Salvo! Instalação automática fora do horário desativada.";
                                }
                                else
                                {
                                    ShowInlineAlert(setErr ?? "Falha ao salvar no Player.", true, false);
                                }
                            }
                        }, "Salvar atualização do Player");
                    };
                }

                pUpdCard.Child = pUpdStack;
                _settingsContentHost.Children.Add(pUpdCard);
            }
            else if (tab == "Player")
            {
                var card = UiStyles.CreateCard(new Thickness(16, 14, 16, 14), 6);
                var stack = new StackPanel();
                stack.Children.Add(UiStyles.CreateSectionHeader("EXIBIÇÃO E MONITOR DO PLAYER", UiStyles.IconMonitor, Theme.AccentLabelBrush));

                if (!isConnected)
                {
                    stack.Children.Add(CreateSettingsInfoRow("Monitor de exibição", "Conecte-se a um VKS Player para visualizar e alterar o monitor alvo."));
                }
                else
                {
                    var row = new Border
                    {
                        BorderBrush = Theme.BorderBrush,
                        BorderThickness = new Thickness(0, 0, 0, 1),
                        Padding = new Thickness(0, 10, 0, 10)
                    };
                    var dock = new DockPanel();
                    var rightPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    var cmbDisp = new ComboBox { Width = 230, Height = 28, Margin = new Thickness(0, 0, 6, 0), IsEnabled = canEdit, Style = UiStyles.CreateModernComboBoxStyle() };
                    var btnApplyDisp = UiStyles.CreatePrimaryButton("Aplicar", 28, UiStyles.IconCheck);
                    btnApplyDisp.IsEnabled = false;
                    rightPanel.Children.Add(cmbDisp);
                    rightPanel.Children.Add(btnApplyDisp);
                    DockPanel.SetDock(rightPanel, Dock.Right);
                    dock.Children.Add(rightPanel);

                    var lblSub = new TextBlock
                    {
                        Text = "Carregando lista de monitores do Player...",
                        FontSize = 11,
                        Foreground = Theme.TextSecondaryBrush,
                        TextWrapping = TextWrapping.Wrap
                    };
                    var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
                    textStack.Children.Add(new TextBlock { Text = "Monitor alvo (Multi-Display)", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary });
                    textStack.Children.Add(lblSub);
                    dock.Children.Add(textStack);
                    row.Child = dock;
                    stack.Children.Add(row);

                    var apiRef = _api;
                    Task.Run(() =>
                    {
                        DisplaysResponse dResp;
                        string dErr;
                        bool ok = apiRef.GetDisplays(out dResp, out dErr);
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (_isClosing) return;
                            if (!ok || dResp == null)
                            {
                                lblSub.Text = !string.IsNullOrEmpty(dErr) ? dErr : "Não foi possível consultar monitores.";
                                return;
                            }
                            cmbDisp.Items.Clear();
                            var autoIt = new ComboBoxItem { Content = "Automático (Monitor Principal)", Tag = -1 };
                            cmbDisp.Items.Add(autoIt);
                            ComboBoxItem sel = autoIt;
                            if (dResp.Displays != null)
                            {
                                for (int i = 0; i < dResp.Displays.Count; i++)
                                {
                                    var d = dResp.Displays[i];
                                    var ci = new ComboBoxItem { Content = d.FriendlyName, Tag = d.Index };
                                    cmbDisp.Items.Add(ci);
                                    if (d.Index == dResp.SelectedDisplayIndex) sel = ci;
                                }
                            }
                            cmbDisp.SelectedItem = sel;
                            btnApplyDisp.IsEnabled = canEdit;
                            lblSub.Text = canEdit
                                ? "Escolha em qual monitor a janela Kiosk em tela cheia será aberta."
                                : "Modo Observador: somente o operador exclusivo pode alterar o monitor.";
                        }));
                    });

                    btnApplyDisp.Click += (s, e) =>
                    {
                        var selItem = cmbDisp.SelectedItem as ComboBoxItem;
                        if (selItem == null || !(selItem.Tag is int)) return;
                        int chosen = (int)selItem.Tag;
                        btnApplyDisp.IsEnabled = false;
                        RunSafeAsync(async () =>
                        {
                            string setErr = null;
                            bool ok = await Task.Run(() => apiRef.SetDisplay(chosen, out setErr));
                            if (!_isClosing)
                            {
                                btnApplyDisp.IsEnabled = canEdit;
                                if (ok) ShowInlineAlert("Monitor alvo atualizado no Player.", false, true);
                                else ShowInlineAlert(setErr ?? "Falha ao definir monitor.", true, false);
                            }
                        }, "Definir monitor");
                    };
                }

                card.Child = stack;
                _settingsContentHost.Children.Add(card);
            }
            else if (tab == "Privacidade")
            {
                var card = UiStyles.CreateCard(new Thickness(16, 14, 16, 14), 6);
                var stack = new StackPanel();
                stack.Children.Add(UiStyles.CreateSectionHeader("PRIVACIDADE E SESSÃO", UiStyles.IconShield, Theme.AccentLabelBrush));

                string expText = (_lastStatus != null && !string.IsNullOrEmpty(_lastStatus.TokenExpiresAt))
                    ? string.Format("PIN: {0} dias · Senha fixa: {1} dias (até {2}, renovável 24h antes)", AppInfo.PinTokenValidityDays, AppInfo.FixedPasswordTokenValidityDays, _lastStatus.TokenExpiresAt)
                    : string.Format("PIN: {0} dias · Senha fixa: {1} dias (renovável 24h antes de expirar)", AppInfo.PinTokenValidityDays, AppInfo.FixedPasswordTokenValidityDays);

                stack.Children.Add(CreateSettingsInfoRow("Confiar neste computador", expText));
                stack.Children.Add(CreateSettingsInfoRow("Expiração da sessão",
                    string.Format("{0} minutos de inatividade ({1} min de prioridade para reconectar)",
                        AppInfo.SessionTimeoutSeconds / 60, AppInfo.OperatorPriorityGraceSeconds / 60)));

                var auditRow = CreateSettingsActionRow(
                    "Dispositivos confiados e auditoria",
                    "Visualizar dispositivos pareados no Player, revogar acessos individuais e consultar log de auditoria",
                    "Gerenciar",
                    _lastConnectedState && _api != null,
                    (s, e) => TrustedClientsAuditDialog.Show(this, _api, !_isObserverMode && _lastStatus != null && _lastStatus.CanSetFixedPassword, ShowInlineAlert));
                stack.Children.Add(auditRow);

                var revokeRow = CreateSettingsActionRow(
                    "Revogar acesso confiável",
                    "Remove o token salvo e exige novo PIN ou Senha Fixa no próximo acesso",
                    "Revogar",
                    isPaired,
                    (s, e) => { ToggleSettingsView(false); OnUnpairClick(s, e); });
                stack.Children.Add(revokeRow);

                card.Child = stack;
                _settingsContentHost.Children.Add(card);
            }
        }

        private static Border CreateSettingsActionRow(string title, string subtitle, string buttonText, bool enabled, RoutedEventHandler onClick)
        {
            var row = new Border
            {
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(0, 10, 0, 10)
            };
            var dock = new DockPanel();
            var btn = UiStyles.CreateGhostButton(buttonText, 28);
            btn.IsEnabled = enabled;
            btn.Click += onClick;
            DockPanel.SetDock(btn, Dock.Right);
            dock.Children.Add(btn);

            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            textStack.Children.Add(new TextBlock { Text = title, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary });
            textStack.Children.Add(new TextBlock { Text = subtitle, FontSize = 11, Foreground = Theme.TextSecondaryBrush, TextWrapping = TextWrapping.Wrap });
            dock.Children.Add(textStack);
            row.Child = dock;
            return row;
        }

        private static Border CreateSettingsToggleRow(string title, string subtitle, bool initialValue, Action<bool> onChanged)
        {
            var row = new Border
            {
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(0, 10, 0, 10)
            };
            var dock = new DockPanel();
            var chk = new CheckBox
            {
                IsChecked = initialValue,
                Style = UiStyles.CreateNotionCheckBoxStyle(),
                VerticalAlignment = VerticalAlignment.Center
            };
            chk.Checked += (s, e) => onChanged(true);
            chk.Unchecked += (s, e) => onChanged(false);
            DockPanel.SetDock(chk, Dock.Right);
            dock.Children.Add(chk);

            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            textStack.Children.Add(new TextBlock { Text = title, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary });
            textStack.Children.Add(new TextBlock { Text = subtitle, FontSize = 11, Foreground = Theme.TextSecondaryBrush, TextWrapping = TextWrapping.Wrap });
            dock.Children.Add(textStack);
            row.Child = dock;
            return row;
        }

        private static Border CreateSettingsInfoRow(string title, string subtitle)
        {
            var row = new Border
            {
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(0, 10, 0, 10)
            };
            var textStack = new StackPanel();
            textStack.Children.Add(new TextBlock { Text = title, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary });
            textStack.Children.Add(new TextBlock { Text = subtitle, FontSize = 11, Foreground = Theme.TextSecondaryBrush, TextWrapping = TextWrapping.Wrap });
            row.Child = textStack;
            return row;
        }

        private Border BuildInlineAlertBanner()
        {
            return new Border { Visibility = Visibility.Collapsed };
        }

        private void ShowInlineAlert(string message, bool isWarning, bool isSuccess)
        {
            if (string.IsNullOrEmpty(message)) return;
            _inlineAlertText = message;
            _inlineAlertIsWarning = isWarning;
            _inlineAlertIsSuccess = isSuccess;
            _inlineAlertActive = true;
            RefreshFooterNotification();

            if (_inlineAlertTimer == null)
            {
                _inlineAlertTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                _inlineAlertTimer.Tick += (s, e) =>
                {
                    _inlineAlertTimer.Stop();
                    _inlineAlertActive = false;
                    RefreshFooterNotification();
                };
            }
            _inlineAlertTimer.Stop();
            _inlineAlertTimer.Start();
        }

        private void RefreshFooterNotification()
        {
            if (_footerNoticeHost == null || _footerNoticeText == null || _footerNoticeButtons == null || _footerNoticeIconHost == null)
            {
                return;
            }

            _footerNoticeIconHost.Children.Clear();
            _footerNoticeButtons.Children.Clear();

            // Prioridade: Offline > Modo Observador > Aviso rápido/Erro > Atualização do Player/Remote (via rede) > UpdateManager (internet)
            if (_offlineBannerShown)
            {
                string msg = string.IsNullOrEmpty(_offlineMessage) ? "Conexão perdida · Tentando reconectar..." : _offlineMessage;
                _footerNoticeIconHost.Children.Add(UiStyles.CreateVectorIcon(UiStyles.IconAlert, Theme.DangerBrush, 12, 1.9, false));
                _footerNoticeText.Text = msg;
                _footerNoticeText.ToolTip = msg;
                _footerNoticeText.Foreground = Theme.DangerBrush;
                _footerNoticeHost.Visibility = Visibility.Visible;
                if (_updateFooterBadge != null) _updateFooterBadge.Root.Visibility = Visibility.Collapsed;
                if (_lblSessionInfo != null) _lblSessionInfo.Visibility = Visibility.Collapsed;
                return;
            }

            if (_observerBannerActive)
            {
                string msg = string.IsNullOrEmpty(_observerMessage) ? "Modo Observador — Outro operador no controle." : _observerMessage;
                _footerNoticeIconHost.Children.Add(UiStyles.CreateVectorIcon(UiStyles.IconEye, Theme.WarningBrush, 12, 1.8, false));
                _footerNoticeText.Text = msg;
                _footerNoticeText.ToolTip = msg;
                _footerNoticeText.Foreground = Theme.WarningBrush;

                var btnTake = UiStyles.CreatePrimaryButton("Assumir", 22);
                btnTake.FontSize = 10;
                btnTake.Padding = new Thickness(7, 0, 7, 0);
                btnTake.Margin = new Thickness(0, 0, 5, 0);
                btnTake.ToolTip = "Assumir Controle exclusivo deste Player";
                btnTake.Click += (s, e) => RunSafeAsync(() => TryAcquireExclusiveControlAsync(), "Assumir controle");
                _footerNoticeButtons.Children.Add(btnTake);

                var btnForce = UiStyles.CreateDangerButton("Forçar", 22, UiStyles.IconUnlock);
                btnForce.FontSize = 10;
                btnForce.Padding = new Thickness(7, 0, 7, 0);
                btnForce.ToolTip = "Forçar Liberação da sessão atual";
                btnForce.Click += OnForceUnlockClick;
                _footerNoticeButtons.Children.Add(btnForce);

                _footerNoticeHost.Visibility = Visibility.Visible;
                if (_updateFooterBadge != null) _updateFooterBadge.Root.Visibility = Visibility.Collapsed;
                if (_lblSessionInfo != null) _lblSessionInfo.Visibility = Visibility.Collapsed;
                return;
            }

            if (_inlineAlertActive && !string.IsNullOrEmpty(_inlineAlertText))
            {
                Brush fg = _inlineAlertIsWarning ? Theme.WarningBrush : (_inlineAlertIsSuccess ? Theme.SuccessBrush : Theme.AccentLabelBrush);
                string ico = _inlineAlertIsWarning ? UiStyles.IconAlert : (_inlineAlertIsSuccess ? UiStyles.IconCheck : UiStyles.IconInfo);
                _footerNoticeIconHost.Children.Add(UiStyles.CreateVectorIcon(ico, fg, 12, 1.9, false));
                _footerNoticeText.Text = _inlineAlertText;
                _footerNoticeText.ToolTip = _inlineAlertText;
                _footerNoticeText.Foreground = fg;

                var btnClose = UiStyles.CreateGhostButton("×", 20);
                btnClose.FontSize = 11;
                btnClose.Padding = new Thickness(6, 0, 6, 0);
                btnClose.ToolTip = "Fechar aviso";
                btnClose.Click += (s, e) =>
                {
                    if (_inlineAlertTimer != null) _inlineAlertTimer.Stop();
                    _inlineAlertActive = false;
                    RefreshFooterNotification();
                };
                _footerNoticeButtons.Children.Add(btnClose);

                _footerNoticeHost.Visibility = Visibility.Visible;
                if (_updateFooterBadge != null) _updateFooterBadge.Root.Visibility = Visibility.Collapsed;
                if (_lblSessionInfo != null) _lblSessionInfo.Visibility = Visibility.Collapsed;
                return;
            }

            if (_peerUpdateBannerActive && !string.IsNullOrEmpty(_peerUpdateMessage))
            {
                _footerNoticeIconHost.Children.Add(UiStyles.CreateVectorIcon(UiStyles.IconRefresh, Theme.AccentLabelBrush, 12, 1.9, false));
                _footerNoticeText.Text = _peerUpdateMessage;
                _footerNoticeText.ToolTip = _peerUpdateMessage;
                _footerNoticeText.Foreground = Theme.AccentLabelBrush;

                var btnAction = UiStyles.CreatePrimaryButton(_peerUpdateActionLabel, 22, UiStyles.IconRefresh);
                btnAction.FontSize = 10;
                btnAction.Padding = new Thickness(7, 0, 7, 0);
                btnAction.Margin = new Thickness(0, 0, 5, 0);
                btnAction.IsEnabled = _peerUpdateActionEnabled;
                btnAction.Click += (s, e) =>
                {
                    if (_bannerIsPlayerUpdate)
                        RunSafeAsync(() => TriggerActivePlayerUpdateFromBannerAsync(), "Atualizar VKS Player");
                    else
                        RunSafeAsync(() => StartRemoteSelfUpdateAsync(), "Atualizar Remote");
                };
                _footerNoticeButtons.Children.Add(btnAction);

                var btnLater = UiStyles.CreateGhostButton("Depois", 22);
                btnLater.FontSize = 10;
                btnLater.Padding = new Thickness(6, 0, 6, 0);
                btnLater.Click += (s, e) =>
                {
                    if (_bannerIsPlayerUpdate)
                    {
                        string idKey = _config != null ? (!string.IsNullOrEmpty(_config.PairedTotemId) ? _config.PairedTotemId : _config.LastKnownIp) : string.Empty;
                        _dismissedPlayerUpdateKey = string.Format("{0}:{1}:{2}", idKey ?? string.Empty, _outdatedPlayerVersion ?? string.Empty, AppInfo.Version);
                    }
                    else
                    {
                        _dismissedRemoteUpdateVersion = _availableRemoteUpdateVersion;
                    }
                    _peerUpdateBannerActive = false;
                    RefreshFooterNotification();
                };
                _footerNoticeButtons.Children.Add(btnLater);

                _footerNoticeHost.Visibility = Visibility.Visible;
                if (_updateFooterBadge != null) _updateFooterBadge.Root.Visibility = Visibility.Collapsed;
                if (_lblSessionInfo != null) _lblSessionInfo.Visibility = Visibility.Collapsed;
                return;
            }

            _footerNoticeHost.Visibility = Visibility.Collapsed;
            if (_updateFooterBadge != null && _updateManager != null)
            {
                _updateFooterBadge.Apply(_updateManager);
                bool updVisible = _updateFooterBadge.Root.Visibility == Visibility.Visible;
                if (_lblSessionInfo != null) _lblSessionInfo.Visibility = updVisible ? Visibility.Collapsed : Visibility.Visible;
            }
            else if (_lblSessionInfo != null)
            {
                _lblSessionInfo.Visibility = Visibility.Visible;
            }
        }

        private string GetConnectedPlayerShortName()
        {
            string name = _config != null ? _config.PairedTotemName : null;
            if (!string.IsNullOrEmpty(name)) return name;
            if (_config != null && !string.IsNullOrEmpty(_config.LastKnownIp)) return _config.LastKnownIp;
            return "VKS Player";
        }

        private string GetTotemTitleDisplayText(bool connected)
        {
            return "VKS Remote";
        }

        private string GetTotemSubtitleDisplayText(bool connected)
        {
            if (connected)
            {
                return "Sessão ativa";
            }
            if (IsTotemTokenRevoked(GetActiveTotemKey()))
            {
                return "Token revogado ou inválido · Remova e pareie novamente";
            }
            return "Desconectado · Selecione um VKS Player na lista ou clique em Buscar";
        }

        private void UpdateTotemTitleDisplay()
        {
            if (_lblTotemTitle != null)
            {
                _lblTotemTitle.Text = GetTotemTitleDisplayText(_lastConnectedState);
                _lblTotemTitle.Foreground = Theme.TextPrimary;
            }
            if (_btnRenameOperator != null)
            {
                string opName = (_config != null && !string.IsNullOrWhiteSpace(_config.ClientName))
                    ? _config.ClientName.Trim()
                    : "Usuario";
                _btnRenameOperator.Content = UiStyles.CreateIconTextContent(
                    UiStyles.IconEdit,
                    "Operador: " + opName,
                    Theme.TextPrimary,
                    12,
                    5,
                    false);
            }
            if (_connectedPlayerBadge != null)
            {
                _connectedPlayerBadge.Visibility = _lastConnectedState ? Visibility.Visible : Visibility.Collapsed;
                if (_lastConnectedState)
                {
                    UiStyles.UpdateStatusBadge(
                        _connectedPlayerBadge,
                        Theme.SuccessTint,
                        Theme.Success,
                        Theme.Success,
                        "Conectado a: " + GetConnectedPlayerShortName());
                }
            }
            if (_lblTotemSubtitle != null)
            {
                _lblTotemSubtitle.Text = GetTotemSubtitleDisplayText(_lastConnectedState);
                _lblTotemSubtitle.Foreground = Theme.TextSecondaryBrush;
            }
            RefreshTotemsPlaylist();
        }

        private void RefreshTotemsPlaylist()
        {
            if (_lstTotemsPlaylist == null) return;

            _isUpdatingTotemPlaylist = true;
            try
            {
                _lstTotemsPlaylist.Items.Clear();
                _totemTargetCheckboxes.Clear();

                var rawSaved = (_config != null && _config.SavedTotems != null) ? _config.SavedTotems : null;
                RenderGroupFilterPills();
                if (rawSaved == null || rawSaved.Count == 0)
                {
                    _totemsCurrentPage = 0;
                    _checkedTotemKeys.Clear();
                    if (_totemsPagerBar != null) _totemsPagerBar.Visibility = Visibility.Collapsed;
                    _lstTotemsPlaylist.Items.Add(new ListBoxItem
                    {
                        IsEnabled = false,
                        Focusable = false,
                        Content = new TextBlock
                        {
                            Text = "Nenhum VKS Player pareado ainda.",
                            FontSize = 11,
                            Foreground = Theme.TextMutedBrush,
                            Margin = new Thickness(4, 2, 4, 2)
                        }
                    });
                    if (_btnToggleAllTargets != null) _btnToggleAllTargets.Visibility = Visibility.Collapsed;
                    AppendDiscoveredPlayersToPlaylist();
                    UpdateUploadButtonState();
                    return;
                }

                var saved = GetFilteredSavedTotems();
                string activeId = _config != null ? _config.PairedTotemId : string.Empty;
                string activeIp = _config != null ? _config.LastKnownIp : string.Empty;
                int activePort = _config != null ? _config.HttpPort : AppInfo.DefaultHttpPort;
                if (_lastConnectedState)
                {
                    int activeIndex = saved.FindIndex(e => IsSameTotemEntry(e, activeId, activeIp, activePort));
                    if (activeIndex > 0)
                    {
                        var activeEntry = saved[activeIndex];
                        saved.RemoveAt(activeIndex);
                        saved.Insert(0, activeEntry);
                    }
                }

                if (!_hasInitializedCheckedTotems)
                {
                    _hasInitializedCheckedTotems = true;
                }

                if (_btnToggleAllTargets != null)
                {
                    _btnToggleAllTargets.Visibility = saved.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
                }

                if (saved.Count == 0)
                {
                    _lstTotemsPlaylist.Items.Add(new ListBoxItem
                    {
                        IsEnabled = false,
                        Focusable = false,
                        Content = new TextBlock
                        {
                            Text = "Nenhum VKS Player neste grupo.",
                            FontSize = 11,
                            Foreground = Theme.TextMutedBrush,
                            Margin = new Thickness(4, 2, 4, 2)
                        }
                    });
                    AppendDiscoveredPlayersToPlaylist();
                    if (_btnUpdatePlayers != null) _btnUpdatePlayers.Visibility = Visibility.Collapsed;
                    UpdateUploadButtonState();
                    return;
                }

                _totemsCurrentPage = 0;
                if (_totemsPagerBar != null)
                {
                    _totemsPagerBar.Visibility = Visibility.Collapsed;
                }

                int startIdx = 0;
                int endIdx = saved.Count;
                int selectedIdx = -1;
                bool anyOutdatedPlayer = false;

                for (int i = startIdx; i < endIdx; i++)
                {
                    var entry = saved[i];
                    string entryKey = GetTotemUploadStateKey(entry);
                    bool isActive = IsSameTotemEntry(entry, activeId, activeIp, activePort);
                    bool isHighlighted = !string.IsNullOrEmpty(_highlightedTotemKey) && string.Equals(entryKey, _highlightedTotemKey, StringComparison.OrdinalIgnoreCase);
                    if (isHighlighted)
                    {
                        selectedIdx = i - startIdx;
                    }

                    bool shouldCheck = _checkedTotemKeys.Contains(entryKey);

                    string name = !string.IsNullOrEmpty(entry.TotemName) ? entry.TotemName : entry.LastKnownIp;

                    var rowGrid = new Grid { Margin = new Thickness(2, 1, 2, 1) };
                    rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // 0: Checkbox
                    rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // 1: Index
                    rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // 2: Info
                    rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // 3: Active badge
                    rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // 4: Excluir/Desparear

                    string capturedKey = entryKey;
                    var chk = new CheckBox
                    {
                        IsChecked = shouldCheck,
                        Tag = entry,
                        Style = UiStyles.CreateNotionCheckBoxStyle(),
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 6, 0),
                        ToolTip = "Marcar para envio simultâneo de mídia"
                    };
                    chk.PreviewMouseLeftButtonDown += (s, e) => { e.Handled = false; };
                    chk.Checked += (s, e) =>
                    {
                        if (!_isUpdatingTotemPlaylist && !string.IsNullOrEmpty(capturedKey)) _checkedTotemKeys.Add(capturedKey);
                        UpdateUploadButtonState();
                    };
                    chk.Unchecked += (s, e) =>
                    {
                        if (!_isUpdatingTotemPlaylist && !string.IsNullOrEmpty(capturedKey)) _checkedTotemKeys.Remove(capturedKey);
                        UpdateUploadButtonState();
                    };
                    _totemTargetCheckboxes.Add(chk);
                    Grid.SetColumn(chk, 0);
                    rowGrid.Children.Add(chk);

                    TotemRowNotice rowNotice = GetTotemRowNotice(entry);
                    bool isTokenRevoked = IsTotemTokenRevoked(entryKey);
                    bool isPeerOnline = false;
                    bool hasPeerAvailability = (!isActive || !_lastConnectedState) && TryGetTotemAvailability(entry, out isPeerOnline);
                    if (isTokenRevoked || (isActive && !_lastConnectedState && _autoReconnectWindowStartUtc.HasValue))
                    {
                        hasPeerAvailability = true;
                        isPeerOnline = false;
                    }
                    bool isActiveDisconnected = isActive && !_lastConnectedState;
                    bool isManualDisconnect = false;
                    bool isActiveOffline = isActiveDisconnected && hasPeerAvailability && !isPeerOnline;
                    var idxBadge = new Border
                    {
                        Background = (isActiveOffline && isManualDisconnect)
                            ? Theme.Brush(Theme.WarningTint)
                            : (isActive && _lastConnectedState ? Theme.Brush(Color.FromArgb(26, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B)) : Theme.NeutralBrush()),
                        CornerRadius = new CornerRadius(3),
                        Padding = new Thickness(5, 1, 5, 1),
                        Margin = new Thickness(0, 0, 7, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    idxBadge.Child = new TextBlock
                    {
                        Text = (i + 1).ToString("00"),
                        FontSize = 10,
                        FontFamily = new FontFamily("Consolas"),
                        FontWeight = FontWeights.SemiBold,
                        Foreground = (isActiveOffline && isManualDisconnect)
                            ? Theme.WarningBrush
                            : (isActive && _lastConnectedState ? Theme.AccentLabelBrush : Theme.TextSecondaryBrush)
                    };
                    Grid.SetColumn(idxBadge, 1);
                    rowGrid.Children.Add(idxBadge);

                    string rowStatusLabel = (isActive && _lastConnectedState)
                        ? "Conectado"
                        : (hasPeerAvailability ? (isPeerOnline ? "Online" : "Offline") : string.Empty);
                    string rowSubText = string.IsNullOrEmpty(rowStatusLabel)
                        ? entry.LastKnownIp
                        : string.Format("{0}  ·  {1}", entry.LastKnownIp, rowStatusLabel);

                    var lblInfoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    var lblInfo = new TextBlock
                    {
                        Text = name,
                        FontSize = 11.5,
                        FontWeight = (isActive && _lastConnectedState) ? FontWeights.SemiBold : FontWeights.Medium,
                        Foreground = isTokenRevoked
                            ? Theme.TextPrimary
                            : ((isActive && _lastConnectedState)
                                ? Theme.TextPrimary
                                : (hasPeerAvailability ? (isPeerOnline ? Theme.TextPrimary : Theme.TextMutedBrush) : Theme.TextSecondaryBrush)),
                        TextTrimming = TextTrimming.CharacterEllipsis
                    };
                    var lblSubInfo = new TextBlock
                    {
                        Text = rowSubText,
                        FontSize = 9.5,
                        FontFamily = new FontFamily("Consolas"),
                        Foreground = (isActive && _lastConnectedState)
                            ? Theme.SuccessBrush
                            : (hasPeerAvailability && isPeerOnline ? Theme.TextSecondaryBrush : Theme.TextMutedBrush),
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        Margin = new Thickness(0, 1, 0, 0)
                    };
                    lblInfoStack.Children.Add(lblInfo);
                    lblInfoStack.Children.Add(lblSubInfo);

                    if (!isTokenRevoked && rowNotice == null && hasPeerAvailability && isPeerOnline)
                    {
                        var infoGrid = new Grid { VerticalAlignment = VerticalAlignment.Center };
                        infoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        infoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                        var onlineDot = new Border
                        {
                            Width = 8,
                            Height = 8,
                            CornerRadius = new CornerRadius(4),
                            Background = Theme.SuccessBrush,
                            Margin = new Thickness(0, 0, 6, 0),
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        Grid.SetColumn(onlineDot, 0);
                        infoGrid.Children.Add(onlineDot);

                        Grid.SetColumn(lblInfoStack, 1);
                        infoGrid.Children.Add(lblInfoStack);

                        Grid.SetColumn(infoGrid, 2);
                        rowGrid.Children.Add(infoGrid);
                    }
                    else
                    {
                        Grid.SetColumn(lblInfoStack, 2);
                        rowGrid.Children.Add(lblInfoStack);
                    }

                    var badgesPanel = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        VerticalAlignment = VerticalAlignment.Center
                    };

                    var groupEntry = entry;
                    var entryTags = ClientConfig.ParseGroupTags(entry.GroupName);
                    string cityBadgeLabel = (entry.CityName ?? string.Empty).Trim();
                    string allTagsText = entryTags.Count > 0 ? string.Join(", ", entryTags.ToArray()) : string.Empty;
                    string editTooltip;
                    if (!string.IsNullOrEmpty(cityBadgeLabel) && entryTags.Count > 0)
                    {
                        editTooltip = string.Format("Cidade: {0} | Tags: {1} — Clique para editar", cityBadgeLabel, allTagsText);
                    }
                    else if (!string.IsNullOrEmpty(cityBadgeLabel))
                    {
                        editTooltip = string.Format("Cidade: {0} — Clique para editar", cityBadgeLabel);
                    }
                    else if (entryTags.Count > 0)
                    {
                        editTooltip = string.Format("Tags: {0} — Clique para editar", allTagsText);
                    }
                    else
                    {
                        editTooltip = "Sem tag — Clique para editar";
                    }

                    if (!string.IsNullOrEmpty(cityBadgeLabel))
                    {
                        var cityBtn = new Button
                        {
                            Height = 20,
                            Padding = new Thickness(5, 0, 5, 0),
                            Margin = new Thickness(4, 0, 0, 0),
                            VerticalAlignment = VerticalAlignment.Center,
                            Cursor = Cursors.Hand,
                            Focusable = true,
                            ToolTip = editTooltip,
                            Style = UiStyles.CreateModernButtonStyle(
                                Theme.Neutral,
                                Theme.NeutralHover,
                                Theme.NeutralPressed,
                                Theme.TextSecondary,
                                4,
                                new Thickness(5, 0, 5, 0),
                                Theme.Border)
                        };
                        var cityStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                        var cityIcon = UiStyles.CreateVectorIcon(UiStyles.IconTag, Theme.TextMutedBrush, 9.0, 1.7, false);
                        cityIcon.Margin = new Thickness(0, 0, 2, 0);
                        cityStack.Children.Add(cityIcon);
                        cityStack.Children.Add(new TextBlock
                        {
                            Text = cityBadgeLabel,
                            FontSize = 9.0,
                            FontWeight = FontWeights.Medium,
                            Foreground = Theme.TextSecondaryBrush,
                            MaxWidth = 86,
                            TextTrimming = TextTrimming.CharacterEllipsis,
                            VerticalAlignment = VerticalAlignment.Center
                        });
                        cityBtn.Content = cityStack;
                        cityBtn.Click += (gs, ge) =>
                        {
                            ge.Handled = true;
                            ShowChangeTotemGroupDialog(groupEntry);
                        };
                        badgesPanel.Children.Add(cityBtn);
                    }
                    else
                    {
                        var editTagBtn = new Button
                        {
                            Height = 20,
                            Width = 20,
                            Padding = new Thickness(0),
                            Margin = new Thickness(4, 0, 0, 0),
                            Opacity = 0.55,
                            VerticalAlignment = VerticalAlignment.Center,
                            Cursor = Cursors.Hand,
                            Focusable = true,
                            ToolTip = editTooltip,
                            Content = UiStyles.CreateVectorIcon(UiStyles.IconTag, Theme.TextMutedBrush, 10.0, 1.7, false),
                            Style = UiStyles.CreateModernButtonStyle(
                                Theme.Neutral,
                                Theme.NeutralHover,
                                Theme.NeutralPressed,
                                Theme.TextSecondary,
                                4,
                                new Thickness(0),
                                Theme.Border)
                        };
                        editTagBtn.Click += (gs, ge) =>
                        {
                            ge.Handled = true;
                            ShowChangeTotemGroupDialog(groupEntry);
                        };
                        badgesPanel.Children.Add(editTagBtn);
                    }

                    string knownTotemVer = null;
                    string knownPlatform = null;
                    lock (_totemAvailabilityLock)
                    {
                        _totemKnownVersions.TryGetValue(entryKey, out knownTotemVer);
                        _totemKnownPlatforms.TryGetValue(entryKey, out knownPlatform);
                    }
                    bool isAndroidTotem = string.Equals(knownPlatform, "AndroidTV", StringComparison.OrdinalIgnoreCase);
                    string availPlayerVer;
                    if (isAndroidTotem)
                    {
                        availPlayerVer = RemoteUpdateCoordinator.TryGetLatestAndroidTvVersion();
                    }
                    else
                    {
                        GetBestCachedPlayerExePath(out availPlayerVer);
                        if (string.IsNullOrEmpty(availPlayerVer)) availPlayerVer = AppInfo.Version;
                    }
                    bool totemOutdated = !string.IsNullOrEmpty(knownTotemVer) &&
                                         !string.IsNullOrEmpty(availPlayerVer) &&
                                         AppInfo.CompareVersions(availPlayerVer, knownTotemVer) > 0;
                    if (totemOutdated && !isTokenRevoked)
                    {
                        anyOutdatedPlayer = true;
                        string shortAvailVer = AppInfo.FormatShortVersion(availPlayerVer);
                        string shortKnownVer = AppInfo.FormatShortVersion(knownTotemVer);
                        var updateBadge = new Border
                        {
                            Background = Theme.Brush(Color.FromArgb(Theme.IsDark ? (byte)36 : (byte)28, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B)),
                            BorderBrush = Theme.AccentBrush,
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(4),
                            Padding = new Thickness(5, 1, 5, 1),
                            Margin = new Thickness(5, 0, 0, 0),
                            VerticalAlignment = VerticalAlignment.Center,
                            IsHitTestVisible = true,
                            ToolTip = string.Format("Atualização disponível ({0} → {1}) — use \"Atualizar Player\" no rodapé ou \"Atualizar Versão\" acima.", shortKnownVer, shortAvailVer)
                        };
                        updateBadge.Child = new TextBlock
                        {
                            Text = shortAvailVer,
                            FontSize = 9.0,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = Theme.AccentBrush,
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        badgesPanel.Children.Add(updateBadge);
                    }

                    var pendingQueue = GetPendingBatchCommandsSnapshot(entryKey);
                    if (pendingQueue.Count > 0)
                    {
                        string pendingKey = entryKey;
                        string pendingPlayerName = name;
                        var tipLines = new System.Collections.Generic.List<string>();
                        tipLines.Add("Fila pendente (será executada quando o Player ficar livre):");
                        for (int pIdx = 0; pIdx < pendingQueue.Count; pIdx++)
                        {
                            var pc = pendingQueue[pIdx];
                            string localTime = pc.CreatedAtUtc.ToLocalTime().ToString("HH:mm");
                            tipLines.Add(string.Format("• {0} ({1})", pc.Label ?? pc.ActionType, localTime));
                        }
                        tipLines.Add("");
                        tipLines.Add("Clique para cancelar fila pendente");

                        var btnPending = new Button
                        {
                            Height = 20,
                            Padding = new Thickness(6, 0, 6, 0),
                            Margin = new Thickness(5, 0, 0, 0),
                            VerticalAlignment = VerticalAlignment.Center,
                            Cursor = Cursors.Hand,
                            Focusable = true,
                            ToolTip = string.Join("\n", tipLines.ToArray()),
                            Style = UiStyles.CreateModernButtonStyle(
                                Theme.WarningTint,
                                Theme.IsDark ? Color.FromArgb(62, 245, 158, 11) : Color.FromArgb(52, Theme.Warning.R, Theme.Warning.G, Theme.Warning.B),
                                Theme.IsDark ? Color.FromArgb(84, 245, 158, 11) : Color.FromArgb(72, Theme.Warning.R, Theme.Warning.G, Theme.Warning.B),
                                Theme.Warning,
                                4,
                                new Thickness(6, 0, 6, 0),
                                Theme.Warning)
                        };
                        btnPending.Content = new TextBlock
                        {
                            Text = string.Format("{0} pendente(s)", pendingQueue.Count),
                            FontSize = 9.5,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = Theme.WarningBrush,
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        btnPending.Click += (ps, pe) =>
                        {
                            pe.Handled = true;
                            int curCount = GetPendingBatchCommandsSnapshot(pendingKey).Count;
                            if (curCount <= 0)
                            {
                                RefreshTotemsPlaylist();
                                return;
                            }
                            var confirmClear = UiStyles.ShowThemedMessage(
                                this,
                                string.Format("Cancelar {0} comando(s) pendente(s) na fila de \"{1}\"?", curCount, pendingPlayerName),
                                "Cancelar Fila Pendente",
                                MessageBoxButton.YesNo,
                                MessageBoxImage.Question);
                            if (confirmClear == MessageBoxResult.Yes)
                            {
                                ClearPendingBatchCommands(pendingKey);
                                RefreshTotemsPlaylist();
                                ShowInlineAlert(string.Format("Fila pendente de \"{0}\" cancelada.", pendingPlayerName), false, false);
                            }
                        };
                        badgesPanel.Children.Add(btnPending);
                    }

                    var uploadState = GetTotemUploadState(entry);
                    if (uploadState != null && !string.IsNullOrEmpty(uploadState.BadgeText))
                    {
                        Brush stateBg = uploadState.IsError
                            ? Theme.Brush(Theme.DangerTint)
                            : (uploadState.IsRetrying
                                ? Theme.Brush(Theme.WarningTint)
                                : Theme.Brush(Theme.SuccessTint));
                        Brush stateFg = uploadState.IsError
                            ? Theme.DangerBrush
                            : (uploadState.IsRetrying ? Theme.WarningBrush : Theme.SuccessBrush);

                        var stateBadge = new Border
                        {
                            Background = stateBg,
                            BorderBrush = stateFg,
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(4),
                            Padding = new Thickness(6, 1, 6, 1),
                            Margin = new Thickness(6, 0, 0, 0),
                            VerticalAlignment = VerticalAlignment.Center,
                            ToolTip = uploadState.DetailMessage
                        };
                        stateBadge.Child = new TextBlock
                        {
                            Text = uploadState.BadgeText,
                            FontSize = 9.5,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = stateFg
                        };
                        badgesPanel.Children.Add(stateBadge);
                    }

                    Button btnRenameRow = null;
                    if (isTokenRevoked)
                    {
                        var revokedEntry = entry;
                        Brush revBg = Theme.IsDark
                            ? Theme.Brush(Color.FromArgb(34, 245, 158, 11))
                            : Theme.Brush(Theme.WarningTint);
                        Brush revBorder = Theme.IsDark
                            ? Theme.Brush(Color.FromArgb(120, 245, 158, 11))
                            : Theme.WarningBrush;
                        Brush revFg = Theme.IsDark
                            ? Theme.Brush(Color.FromRgb(253, 230, 138))
                            : Theme.WarningBrush;
                        Brush revHoverBg = Theme.IsDark
                            ? Theme.Brush(Color.FromArgb(58, 245, 158, 11))
                            : Theme.Brush(Color.FromArgb(52, Theme.Warning.R, Theme.Warning.G, Theme.Warning.B));
                        Brush revHoverBorder = Theme.IsDark
                            ? Theme.Brush(Color.FromArgb(170, 245, 158, 11))
                            : Theme.WarningBrush;
                        Brush revHoverFg = Theme.IsDark
                            ? Theme.Brush(Color.FromRgb(254, 243, 199))
                            : Theme.WarningBrush;

                        var lblRevoked = new TextBlock
                        {
                            Text = "Revogado",
                            FontSize = 9.5,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = revFg,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        var revBorderBox = new Border
                        {
                            Background = revBg,
                            BorderBrush = revBorder,
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(4),
                            Child = lblRevoked
                        };
                        var btnRevokedRow = new Button
                        {
                            Content = revBorderBox,
                            Width = 68,
                            Height = 20,
                            Padding = new Thickness(0),
                            Margin = new Thickness(6, 0, 0, 0),
                            Cursor = Cursors.Hand,
                            Background = Brushes.Transparent,
                            BorderThickness = new Thickness(0),
                            VerticalAlignment = VerticalAlignment.Center,
                            Focusable = true,
                            ToolTip = "Token revogado. Clique para reparear com este VKS Player."
                        };
                        var revTpl = new ControlTemplate(typeof(Button));
                        revTpl.VisualTree = new FrameworkElementFactory(typeof(ContentPresenter));
                        btnRevokedRow.Template = revTpl;
                        btnRevokedRow.MouseEnter += (s, e) =>
                        {
                            lblRevoked.Text = "Reparear";
                            lblRevoked.Foreground = revHoverFg;
                            revBorderBox.Background = revHoverBg;
                            revBorderBox.BorderBrush = revHoverBorder;
                        };
                        btnRevokedRow.MouseLeave += (s, e) =>
                        {
                            lblRevoked.Text = "Revogado";
                            lblRevoked.Foreground = revFg;
                            revBorderBox.Background = revBg;
                            revBorderBox.BorderBrush = revBorder;
                        };
                        btnRevokedRow.Click += (s, e) =>
                        {
                            e.Handled = true;
                            RunSafeAsync(() => PairDiscoveredTotemAsync(new DiscoveredTotem
                            {
                                TotemId = revokedEntry.TotemId,
                                TotemName = revokedEntry.TotemName,
                                IpAddress = revokedEntry.LastKnownIp,
                                HttpPort = revokedEntry.HttpPort > 0 ? revokedEntry.HttpPort : AppInfo.DefaultHttpPort
                            }), "Reparear Player");
                        };
                        badgesPanel.Children.Add(btnRevokedRow);
                    }
                    else if (rowNotice != null && !string.IsNullOrEmpty(rowNotice.Text))
                    {
                        Brush noticeBg = rowNotice.IsDanger ? Theme.Brush(Theme.DangerTint) : Theme.Brush(Theme.WarningTint);
                        Brush noticeFg = rowNotice.IsDanger ? Theme.DangerBrush : Theme.WarningBrush;
                        var noticeBadge = new Border
                        {
                            Background = noticeBg,
                            BorderBrush = noticeFg,
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(4),
                            Padding = new Thickness(6, 1, 6, 1),
                            Margin = new Thickness(6, 0, 0, 0),
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        noticeBadge.Child = new TextBlock
                        {
                            Text = rowNotice.Text,
                            FontSize = 9.5,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = noticeFg
                        };
                        badgesPanel.Children.Add(noticeBadge);
                    }
                    else if (isActive && (_lastConnectedState || isManualDisconnect))
                    {
                        if (_lastConnectedState && !_isObserverMode)
                        {
                            btnRenameRow = UiStyles.CreateIconOnlyButton(
                                UiStyles.IconEdit,
                                "Editar VKS Player (nome, cidade e tags)",
                                22);
                            btnRenameRow.Margin = new Thickness(4, 0, 2, 0);
                            btnRenameRow.VerticalAlignment = VerticalAlignment.Center;
                            btnRenameRow.Opacity = 0.0;
                            btnRenameRow.IsHitTestVisible = false;
                            btnRenameRow.Click += (s, ev) =>
                            {
                                ev.Handled = true;
                                ShowChangeTotemGroupDialog(groupEntry);
                            };
                            badgesPanel.Children.Add(btnRenameRow);
                        }

                        var activeBadge = new Border
                        {
                            Background = Theme.Brush(_lastConnectedState
                                ? Theme.SuccessTint
                                : (isManualDisconnect
                                    ? Theme.WarningTint
                                    : Color.FromArgb(45, Theme.Danger.R, Theme.Danger.G, Theme.Danger.B))),
                            BorderBrush = _lastConnectedState
                                ? Theme.SuccessBrush
                                : (isManualDisconnect ? Theme.WarningBrush : Theme.DangerBrush),
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(4),
                            Padding = new Thickness(6, 1, 6, 1),
                            Margin = new Thickness(6, 0, 0, 0),
                            VerticalAlignment = VerticalAlignment.Center,
                            ToolTip = _lastConnectedState
                                ? "Player conectado e ativo no momento."
                                : (isManualDisconnect
                                    ? "Você desconectou deste Player. Clique para reconectar."
                                    : "Player pré-selecionado, mas atualmente desconectado.")
                        };
                        if (_lastConnectedState)
                        {
                            var btnConnectedRow = new Button
                            {
                                Content = UiStyles.CreateVectorIcon(UiStyles.IconLink, Theme.SuccessBrush, 12.5, 2.0, false),
                                Width = 22,
                                Height = 22,
                                Padding = new Thickness(0),
                                Margin = new Thickness(4, 0, 0, 0),
                                Cursor = System.Windows.Input.Cursors.Hand,
                                VerticalAlignment = VerticalAlignment.Center,
                                Focusable = true,
                                ToolTip = string.Format("Conectado ({0}) — Clique para desconectar", entry.LastKnownIp),
                                Style = UiStyles.CreateModernButtonStyle(
                                    Theme.SuccessTint,
                                    Theme.DangerTint,
                                    Theme.DangerTint,
                                    Theme.Danger,
                                    5,
                                    new Thickness(0))
                            };
                            btnConnectedRow.MouseEnter += delegate
                            {
                                btnConnectedRow.Content = UiStyles.CreateVectorIcon(UiStyles.IconLink, Theme.DangerBrush, 12.5, 2.0, false);
                            };
                            btnConnectedRow.MouseLeave += delegate
                            {
                                btnConnectedRow.Content = UiStyles.CreateVectorIcon(UiStyles.IconLink, Theme.SuccessBrush, 12.5, 2.0, false);
                            };
                            btnConnectedRow.Click += (bs, be) =>
                            {
                                be.Handled = true;
                                OnReleaseControlClick(btnConnectedRow, new RoutedEventArgs());
                            };
                            badgesPanel.Children.Add(btnConnectedRow);
                        }
                        else if (isManualDisconnect)
                        {
                            var reconnectEntry = entry;
                            var disconnectedLabel = new TextBlock
                            {
                                Text = "Desconectado",
                                FontSize = 9.5,
                                FontWeight = FontWeights.SemiBold,
                                Foreground = Theme.WarningBrush
                            };
                            activeBadge.Child = disconnectedLabel;
                            activeBadge.Cursor = System.Windows.Input.Cursors.Hand;
                            activeBadge.MouseEnter += delegate
                            {
                                disconnectedLabel.Text = "Reconectar";
                                disconnectedLabel.Foreground = Theme.SuccessBrush;
                                activeBadge.Background = Theme.Brush(Theme.SuccessTint);
                                activeBadge.BorderBrush = Theme.SuccessBrush;
                            };
                            activeBadge.MouseLeave += delegate
                            {
                                disconnectedLabel.Text = "Desconectado";
                                disconnectedLabel.Foreground = Theme.WarningBrush;
                                activeBadge.Background = Theme.Brush(Theme.WarningTint);
                                activeBadge.BorderBrush = Theme.WarningBrush;
                            };
                            activeBadge.MouseLeftButtonDown += (s, e) =>
                            {
                                e.Handled = true;
                                RunSafeAsync(() => SwitchActiveTotemAsync(reconnectEntry), "Reconectar Player");
                            };
                        }
                        else
                        {
                            activeBadge.Padding = new Thickness(5, 3, 5, 3);
                            activeBadge.Child = UiStyles.CreateVectorIcon("M 6,6 L 18,18 M 18,6 L 6,18", Theme.DangerBrush, 10.5, 2.2, false);
                        }
                        if (!_lastConnectedState)
                        {
                            badgesPanel.Children.Add(activeBadge);
                        }
                    }

                    else if (hasPeerAvailability)
                    {
                        if (isPeerOnline)
                        {
                            var connectEntry = entry;
                            var btnConnectRow = new Button
                            {
                                Content = UiStyles.CreateVectorIcon(UiStyles.IconLink, Theme.SuccessBrush, 12.0, 2.0, false),
                                Width = 22,
                                Height = 22,
                                Padding = new Thickness(0),
                                Margin = new Thickness(4, 0, 0, 0),
                                Cursor = Cursors.Hand,
                                VerticalAlignment = VerticalAlignment.Center,
                                Focusable = true,
                                ToolTip = string.Format("Online ({0}) — Clique para conectar", entry.LastKnownIp),
                                Style = UiStyles.CreateModernButtonStyle(
                                    Theme.SuccessTint,
                                    Theme.Accent,
                                    Theme.AccentPressed,
                                    Theme.AccentText,
                                    5,
                                    new Thickness(0))
                            };
                            btnConnectRow.MouseEnter += (s, e) =>
                            {
                                btnConnectRow.Content = UiStyles.CreateVectorIcon(UiStyles.IconLink, Brushes.White, 12.0, 2.0, false);
                            };
                            btnConnectRow.MouseLeave += (s, e) =>
                            {
                                btnConnectRow.Content = UiStyles.CreateVectorIcon(UiStyles.IconLink, Theme.SuccessBrush, 12.0, 2.0, false);
                            };
                            btnConnectRow.Click += (s, e) =>
                            {
                                e.Handled = true;
                                RunSafeAsync(() => SwitchActiveTotemAsync(connectEntry), "Conectar Player");
                            };
                            badgesPanel.Children.Add(btnConnectRow);
                        }
                    }

                    if (badgesPanel.Children.Count > 0)
                    {
                        Grid.SetColumn(badgesPanel, 3);
                        rowGrid.Children.Add(badgesPanel);
                    }

                    var capturedEntry = entry;
                    var btnDel = new Button
                    {
                        Content = UiStyles.CreateVectorIcon(UiStyles.IconTrash, Theme.TextPrimary, 13.5, 1.85, false),
                        Width = 22,
                        Height = 22,
                        Padding = new Thickness(0),
                        Margin = new Thickness(5, 0, 0, 0),
                        Focusable = true,
                        VerticalAlignment = VerticalAlignment.Center,
                        ToolTip = "Excluir e desparear este VKS Player",
                        Style = UiStyles.CreateModernButtonStyle(
                            Theme.Neutral,
                            Theme.DangerTint,
                            Theme.DangerTint,
                            Theme.Danger,
                            5,
                            new Thickness(0))
                    };
                    btnDel.Click += (s, e) =>
                    {
                        e.Handled = true;
                        RunSafeAsync(() => RemovePairedTotemAsync(capturedEntry), "Remover Player");
                    };
                    Grid.SetColumn(btnDel, 4);
                    rowGrid.Children.Add(btnDel);

                    bool isActiveConnected = isActive && _lastConnectedState;
                    bool isDimmedOffline = hasPeerAvailability && !isPeerOnline && !isTokenRevoked && !isActiveConnected;
                    Brush rowAccentBorder = Theme.BorderBrush;
                    Brush rowAccentBg = Brushes.Transparent;
                    if (isActiveConnected)
                    {
                        rowAccentBorder = Theme.SuccessBrush;
                        rowAccentBg = Theme.Brush(Color.FromArgb(20, Theme.Success.R, Theme.Success.G, Theme.Success.B));
                    }
                    else if (isTokenRevoked)
                    {
                        rowAccentBorder = Theme.WarningBrush;
                        rowAccentBg = Theme.Brush(Color.FromArgb(18, 245, 158, 11));
                    }
                    else if (isActiveOffline && isManualDisconnect)
                    {
                        rowAccentBorder = Theme.WarningBrush;
                        rowAccentBg = Theme.Brush(Color.FromArgb(18, Theme.Warning.R, Theme.Warning.G, Theme.Warning.B));
                    }
                    else if (hasPeerAvailability && isPeerOnline)
                    {
                        rowAccentBorder = Theme.SuccessBrush;
                        rowAccentBg = Theme.Brush(Color.FromArgb(14, Theme.Success.R, Theme.Success.G, Theme.Success.B));
                    }

                    UIElement rowContent = new Border
                    {
                        Background = rowAccentBg,
                        BorderBrush = rowAccentBorder,
                        BorderThickness = new Thickness(3, 0, 0, 0),
                        Opacity = isDimmedOffline ? 0.56 : 1.0,
                        ToolTip = isDimmedOffline ? string.Format("Offline — {0} ({1}) inacessível no momento", name, entry.LastKnownIp) : null,
                        CornerRadius = new CornerRadius(3),
                        Padding = new Thickness(5, 1, 2, 1),
                        Child = rowGrid
                    };

                    var lbi = new ListBoxItem
                    {
                        Content = rowContent,
                        Tag = entry,
                        Padding = new Thickness(4, 2, 4, 2),
                        Margin = new Thickness(0, 1, 0, 1),
                        BorderBrush = isTokenRevoked
                            ? Theme.Brush(Color.FromArgb(145, 245, 158, 11))
                            : (isActiveConnected
                                ? Theme.Brush(Color.FromArgb(Theme.IsDark ? (byte)107 : (byte)140, Theme.Success.R, Theme.Success.G, Theme.Success.B))
                                : Theme.BorderBrush),
                        BorderThickness = new Thickness(1),
                        ToolTip = (uploadState != null && !string.IsNullOrEmpty(uploadState.DetailMessage))
                            ? uploadState.DetailMessage
                            : (isActiveOffline ? "Player pré-selecionado, mas atualmente desconectado." : null)
                    };
                    if (btnRenameRow != null)
                    {
                        lbi.MouseEnter += (s, ev) =>
                        {
                            btnRenameRow.Opacity = 1.0;
                            btnRenameRow.IsHitTestVisible = true;
                        };
                        lbi.MouseLeave += (s, ev) =>
                        {
                            btnRenameRow.Opacity = 0.0;
                            btnRenameRow.IsHitTestVisible = false;
                        };
                    }
                    _lstTotemsPlaylist.Items.Add(lbi);
                }

                AppendDiscoveredPlayersToPlaylist();
                if (_btnUpdatePlayers != null)
                {
                    _btnUpdatePlayers.Visibility = anyOutdatedPlayer ? Visibility.Visible : Visibility.Collapsed;
                }

                if (selectedIdx >= 0 && selectedIdx < _lstTotemsPlaylist.Items.Count)
                {
                    _lstTotemsPlaylist.SelectedIndex = selectedIdx;
                }
            }
            finally
            {
                _isUpdatingTotemPlaylist = false;
            }

            UpdateUploadButtonState();
        }

        private async Task RefreshTotemsAvailabilityAsync()
        {
            if (_isCheckingAvailability || _isUpdatingPlayers || _isClosing || _config == null || _config.SavedTotems == null || _config.SavedTotems.Count == 0)
            {
                return;
            }

            _isCheckingAvailability = true;
            try
            {
                var snapshot = new System.Collections.Generic.List<SavedTotemEntry>(_config.SavedTotems);
                string activeId = _config.PairedTotemId;
                string activeIp = _config.LastKnownIp;
                int activePort = _config.HttpPort;
                bool anyChanged = false;

                var tasks = new System.Collections.Generic.List<Task>();
                for (int i = 0; i < snapshot.Count; i++)
                {
                    var entry = snapshot[i];
                    if (entry == null || string.IsNullOrEmpty(entry.LastKnownIp)) continue;

                    bool isActive = IsSameTotemEntry(entry, activeId, activeIp, activePort);
                    string key = GetTotemUploadStateKey(entry);
                    if (isActive && _lastConnectedState)
                    {
                        if (!_isObserverMode && _api != null && _api.HasValidSession && HasPendingBatchCommands(key))
                        {
                            TriggerDrainPendingBatchCommands(entry);
                        }
                        continue;
                    }

                    bool forceOfflineActive = IsTotemTokenRevoked(key) || (isActive && !_lastConnectedState && _autoReconnectWindowStartUtc.HasValue);
                    tasks.Add(Task.Run(() =>
                    {
                        bool online = false;
                        InfoResponse info = null;
                        if (!forceOfflineActive)
                        {
                            try
                            {
                                int triedPort = entry.HttpPort > 0 ? entry.HttpPort : AppInfo.DefaultHttpPort;
                                var probeCfg = new ClientConfig
                                {
                                    LastKnownIp = entry.LastKnownIp,
                                    HttpPort = triedPort,
                                    AuthToken = entry.AuthToken,
                                    CertFingerprint = entry.CertFingerprint
                                };
                                var probeClient = new SyncApiClient(probeCfg);
                                string err;
                                online = probeClient.TestConnection(out info, out err, 2000);

                                // Fallback automático de porta (ex.: Player reiniciou na 48899 após ter caído para 48900 durante um update)
                                if (!online && !_isClosing)
                                {
                                    var fallbackPorts = new System.Collections.Generic.List<int>();
                                    if (triedPort != AppInfo.DefaultHttpPort) fallbackPorts.Add(AppInfo.DefaultHttpPort);
                                    for (int delta = 1; delta <= 3; delta++)
                                    {
                                        int p = AppInfo.DefaultHttpPort + delta;
                                        if (p != triedPort && p <= 65535 && !fallbackPorts.Contains(p)) fallbackPorts.Add(p);
                                    }
                                    for (int pi = 0; pi < fallbackPorts.Count; pi++)
                                    {
                                        int candidatePort = fallbackPorts[pi];
                                        var fbCfg = new ClientConfig
                                        {
                                            LastKnownIp = entry.LastKnownIp,
                                            HttpPort = candidatePort,
                                            AuthToken = entry.AuthToken,
                                            CertFingerprint = entry.CertFingerprint
                                        };
                                        var fbClient = new SyncApiClient(fbCfg);
                                        InfoResponse fbInfo;
                                        string fbErr;
                                        if (fbClient.TestConnection(out fbInfo, out fbErr, 1200) && fbInfo != null)
                                        {
                                            bool sameId = !string.IsNullOrEmpty(entry.TotemId) &&
                                                          string.Equals(fbInfo.TotemId, entry.TotemId, StringComparison.OrdinalIgnoreCase);
                                            bool sameCert = string.IsNullOrEmpty(entry.TotemId) &&
                                                            !string.IsNullOrEmpty(entry.CertFingerprint) &&
                                                            string.Equals(fbInfo.CertFingerprint, entry.CertFingerprint, StringComparison.OrdinalIgnoreCase);
                                            if (sameId || sameCert)
                                            {
                                                entry.HttpPort = candidatePort;
                                                if (isActive && _config != null) _config.HttpPort = candidatePort;
                                                if (_config != null) _config.Save();
                                                info = fbInfo;
                                                online = true;
                                                anyChanged = true;
                                                break;
                                            }
                                        }
                                    }
                                }
                            }
                            catch
                            {
                                online = false;
                            }
                        }

                        lock (_totemAvailabilityLock)
                        {
                            bool prev;
                            if (!_totemAvailability.TryGetValue(key, out prev) || prev != online)
                            {
                                _totemAvailability[key] = online;
                                anyChanged = true;
                            }
                            if (online && info != null && !string.IsNullOrEmpty(info.Version))
                            {
                                string prevVer;
                                if (!_totemKnownVersions.TryGetValue(key, out prevVer) || !string.Equals(prevVer, info.Version, StringComparison.OrdinalIgnoreCase))
                                {
                                    _totemKnownVersions[key] = info.Version;
                                    anyChanged = true;
                                }
                                if (!string.IsNullOrEmpty(info.Platform))
                                {
                                    string prevPlat;
                                    if (!_totemKnownPlatforms.TryGetValue(key, out prevPlat) || !string.Equals(prevPlat, info.Platform, StringComparison.OrdinalIgnoreCase))
                                    {
                                        _totemKnownPlatforms[key] = info.Platform;
                                        anyChanged = true;
                                    }
                                }
                            }
                        }

                        if (online && info != null && !info.IsSessionActive && HasPendingBatchCommands(key))
                        {
                            TriggerDrainPendingBatchCommands(entry);
                        }
                    }));
                }

                if (tasks.Count > 0)
                {
                    await Task.WhenAll(tasks.ToArray());
                }

                bool hasOfflineWithId = false;
                for (int i = 0; i < snapshot.Count; i++)
                {
                    var entry = snapshot[i];
                    if (entry == null || string.IsNullOrEmpty(entry.TotemId)) continue;
                    string key = GetTotemUploadStateKey(entry);
                    bool isOnline;
                    if (!IsTotemTokenRevoked(key) &&
                        (!TryGetTotemAvailability(entry, out isOnline) || !isOnline))
                    {
                        hasOfflineWithId = true;
                        break;
                    }
                }

                if (hasOfflineWithId && !_isClosing && (DateTime.UtcNow - _lastOfflineDiscoveryUtc).TotalSeconds >= 20)
                {
                    _lastOfflineDiscoveryUtc = DateTime.UtcNow;
                    var discovered = await Task.Run(() => DiscoveryClient.DiscoverTotems(1500, AppInfo.DefaultDiscoveryPort, _config.NetworkInterfaceId));
                    if (!_isClosing && discovered != null && discovered.Count > 0)
                    {
                        _lastDiscoveredTotems = discovered;
                        if (await ReconcileDiscoveredTotemsWithSavedAsync(discovered))
                        {
                            anyChanged = true;
                        }
                    }
                }

                if (anyChanged && !_isClosing)
                {
                    RefreshTotemsPlaylist();
                }
            }
            catch { }
            finally
            {
                _isCheckingAvailability = false;
            }
        }

        private bool TryGetTotemAvailability(SavedTotemEntry entry, out bool isOnline)
        {
            isOnline = false;
            string key = GetTotemUploadStateKey(entry);
            if (string.IsNullOrEmpty(key)) return false;
            lock (_totemAvailabilityLock)
            {
                return _totemAvailability.TryGetValue(key, out isOnline);
            }
        }

        private static string GetTotemUploadStateKey(SavedTotemEntry entry)
        {
            if (entry == null) return string.Empty;
            if (!string.IsNullOrEmpty(entry.TotemId)) return entry.TotemId;
            return entry.LastKnownIp ?? string.Empty;
        }

        private string GetActiveTotemKey()
        {
            if (_config == null) return string.Empty;
            if (!string.IsNullOrEmpty(_config.PairedTotemId)) return _config.PairedTotemId;
            return _config.LastKnownIp ?? string.Empty;
        }

        private void MarkActiveTotemAvailability(bool isOnline)
        {
            string key = GetActiveTotemKey();
            if (string.IsNullOrEmpty(key)) return;
            lock (_totemAvailabilityLock)
            {
                _totemAvailability[key] = isOnline;
            }
        }

        private static bool IsSameTotemEntry(SavedTotemEntry entry, string activeId, string activeIp, int activePort)
        {
            if (entry == null) return false;
            if (!string.IsNullOrEmpty(activeId) && !string.IsNullOrEmpty(entry.TotemId))
            {
                return string.Equals(entry.TotemId, activeId, StringComparison.OrdinalIgnoreCase);
            }
            if (!string.IsNullOrEmpty(activeIp) && !string.IsNullOrEmpty(entry.LastKnownIp))
            {
                int entryPort = entry.HttpPort > 0 ? entry.HttpPort : AppInfo.DefaultHttpPort;
                int effActivePort = activePort > 0 ? activePort : AppInfo.DefaultHttpPort;
                return string.Equals(entry.LastKnownIp, activeIp, StringComparison.OrdinalIgnoreCase) &&
                       entryPort == effActivePort;
            }
            return false;
        }

        private void RemoveTotemTransientState(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            _checkedTotemKeys.Remove(key);
            if (string.Equals(_highlightedTotemKey, key, StringComparison.OrdinalIgnoreCase))
            {
                _highlightedTotemKey = null;
            }
            lock (_totemAvailabilityLock)
            {
                _totemAvailability.Remove(key);
            }
            lock (_totemUploadStatesLock)
            {
                _totemUploadStates.Remove(key);
            }
            lock (_totemRowNoticesLock)
            {
                _totemRowNotices.Remove(key);
                _revokedTotemKeys.Remove(key);
            }
            ClearPendingBatchCommands(key);
        }

        private static bool IsUnauthorizedOrUnpairedError(SyncApiClient client, string error)
        {
            if (client != null)
            {
                if (client.LastErrorWasAuthFailure || client.LastHttpStatusCode == 401)
                {
                    return true;
                }
                if (client.LastHttpStatusCode > 0 && client.LastHttpStatusCode != 403)
                {
                    return false;
                }
            }
            if (string.IsNullOrEmpty(error)) return false;
            string lower = error.ToLowerInvariant();
            return lower.Contains("401") ||
                   lower.Contains("não autorizado") ||
                   lower.Contains("nao autorizado") ||
                   lower.Contains("unauthorized") ||
                   lower.Contains("não pareado") ||
                   lower.Contains("nao pareado") ||
                   lower.Contains("revogad") ||
                   lower.Contains("token inválido") ||
                   lower.Contains("token invalido") ||
                   lower.Contains("token expirado") ||
                   lower.Contains("token revogado") ||
                   lower.Contains("unpair");
        }

        private bool IsTotemTokenRevoked(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            lock (_totemRowNoticesLock)
            {
                return _revokedTotemKeys.Contains(key);
            }
        }

        private void ClearTotemTokenRevoked(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            lock (_totemRowNoticesLock)
            {
                _revokedTotemKeys.Remove(key);
            }
        }

        private bool _isHandlingRevokedToken;

        private void HandleCertMismatch()
        {
            CancelPendingConnectionAttempts();
            ResetAutoReconnectWindow();
            _consecutiveTelemetryFailures = 0;
            _isReconnecting = false;
            if (_telemetryTimer != null) _telemetryTimer.Stop();
            MarkActiveTotemAvailability(false);
            if (_isClosing) return;

            _isObserverMode = false;
            ShowObserverBanner(false);
            if (_remoteUpdateBanner != null && !_isSelfUpdatingRemote) _remoteUpdateBanner.Visibility = Visibility.Collapsed;
            ShowOfflineBanner(false);
            ResetActivePlayerUiState("Pasta: Certificado TLS alterado");
            SetConnectionState(false, "Certificado TLS alterado");
            RefreshTotemsPlaylist();
            ShowInlineAlert("O certificado TLS do Player foi alterado. Clique em \"Parear\" para re-parear com o PIN.", true, false);
        }

        private void HandleRevokedToken(string key)
        {
            CancelPendingConnectionAttempts();
            ResetAutoReconnectWindow();
            _consecutiveTelemetryFailures = 0;
            _isReconnecting = false;
            if (_telemetryTimer != null) _telemetryTimer.Stop();
            MarkActiveTotemAvailability(false);
            if (_isClosing) return;

            ShowOfflineBanner(false);
            RunSafeAsync(() => HandleRevokedTokenAsync(key), "Renovação de Token");
        }

        private async Task HandleRevokedTokenAsync(string key)
        {
            if (_isHandlingRevokedToken || _isClosing) return;
            _isHandlingRevokedToken = true;
            try
            {
                if (_config != null && !string.IsNullOrEmpty(_config.LastKnownIp))
                {
                    var probeCfg = new ClientConfig
                    {
                        LastKnownIp = _config.LastKnownIp,
                        HttpPort = _config.HttpPort > 0 ? _config.HttpPort : AppInfo.DefaultHttpPort,
                        AuthToken = _config.AuthToken,
                        PairedTotemId = _config.PairedTotemId,
                        ServerProofKey = _config.ServerProofKey,
                        CertFingerprint = _config.CertFingerprint,
                        ClientName = _config.ClientName
                    };
                    var probeApi = new SyncApiClient(probeCfg);
                    InfoResponse info = null;
                    string infoErr = null;
                    bool infoOk = await Task.Run(() => probeApi.TestConnection(out info, out infoErr));
                    if (_isClosing) return;

                    if (!infoOk && probeApi.LastErrorWasCertMismatch)
                    {
                        HandleCertMismatch();
                        return;
                    }

                    if (info != null && info.HasFixedPassword)
                    {
                        var pwdDlg = new PromptDialog(
                            "Renovar Acesso — Senha Fixa",
                            "Token expirado. Digite a Senha Fixa para renovar ou cancele para parear com PIN:",
                            "",
                            true);
                        pwdDlg.Owner = this;
                        if (pwdDlg.ShowDialog() == true && !string.IsNullOrEmpty(pwdDlg.ResultText))
                        {
                            string fixedPwd = pwdDlg.ResultText;
                            string clientName = string.IsNullOrEmpty(_config.ClientName) ? Environment.MachineName : _config.ClientName;
                            PairResponse pairResp = null;
                            string pairErr = null;
                            bool paired = await Task.Run(() => probeApi.PairWithFixedPassword(fixedPwd, clientName, out pairResp, out pairErr));
                            if (_isClosing) return;

                            if (paired && pairResp != null && pairResp.Success)
                            {
                                string resolvedId = !string.IsNullOrEmpty(pairResp.TotemId) ? pairResp.TotemId : _config.PairedTotemId;
                                string resolvedName = !string.IsNullOrEmpty(pairResp.TotemName) ? pairResp.TotemName : _config.PairedTotemName;
                                string proofKey = !string.IsNullOrEmpty(pairResp.ProofKey) ? pairResp.ProofKey : (_config.ServerProofKey ?? string.Empty);
                                string fp = !string.IsNullOrEmpty(probeCfg.CertFingerprint)
                                    ? probeCfg.CertFingerprint
                                    : (!string.IsNullOrEmpty(probeApi.LastPeerCertFingerprint) ? probeApi.LastPeerCertFingerprint : (pairResp.CertFingerprint ?? _config.CertFingerprint ?? string.Empty));

                                ClearTotemTokenRevoked(key);
                                _config.UpsertSavedTotem(resolvedId, resolvedName, _config.LastKnownIp, probeCfg.HttpPort, pairResp.Token, proofKey, fp);
                                AttachApiClient(new SyncApiClient(_config));
                                ShowInlineAlert("Acesso renovado com sucesso via Senha Fixa.", false, true);
                                await TryConnectWithSavedConfig();
                                return;
                            }

                            ShowInlineAlert("Falha ao renovar com Senha Fixa: " + (pairErr ?? "Senha incorreta."), true, false);
                        }
                    }
                }

                if (!string.IsNullOrEmpty(key))
                {
                    lock (_totemRowNoticesLock)
                    {
                        _revokedTotemKeys.Add(key);
                        _totemRowNotices.Remove(key);
                    }
                }
                if (_isClosing) return;

                ResetActivePlayerUiState("Pasta: Token revogado");
                SetConnectionState(false, "Token revogado");
                RefreshTotemsPlaylist();
                ShowInlineAlert("Token revogado ou inválido. Remova e pareie novamente.", true, false);
            }
            finally
            {
                _isHandlingRevokedToken = false;
            }
        }

        private void SetTotemRowNotice(string key, string text, bool isDanger, int durationSeconds)
        {
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(text)) return;
            var notice = new TotemRowNotice
            {
                Text = text,
                IsDanger = isDanger,
                ExpiresAtUtc = DateTime.UtcNow.AddSeconds(Math.Max(1, durationSeconds))
            };
            lock (_totemRowNoticesLock)
            {
                _totemRowNotices[key] = notice;
            }

            var closingToken = _closingCts != null ? _closingCts.Token : System.Threading.CancellationToken.None;
            Task.Delay(TimeSpan.FromSeconds(Math.Max(1, durationSeconds)), closingToken).ContinueWith(t =>
            {
                if (t.IsCanceled || _isClosing) return;
                bool removed = false;
                lock (_totemRowNoticesLock)
                {
                    TotemRowNotice current;
                    if (_totemRowNotices.TryGetValue(key, out current) && object.ReferenceEquals(current, notice))
                    {
                        _totemRowNotices.Remove(key);
                        removed = true;
                    }
                }
                if (removed)
                {
                    try
                    {
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (!_isClosing) RefreshTotemsPlaylist();
                        }));
                    }
                    catch { }
                }
            });
        }

        private TotemRowNotice GetTotemRowNotice(SavedTotemEntry entry)
        {
            string key = GetTotemUploadStateKey(entry);
            if (string.IsNullOrEmpty(key)) return null;
            lock (_totemRowNoticesLock)
            {
                TotemRowNotice notice;
                if (!_totemRowNotices.TryGetValue(key, out notice) || notice == null) return null;
                if (DateTime.UtcNow >= notice.ExpiresAtUtc)
                {
                    _totemRowNotices.Remove(key);
                    return null;
                }
                return notice;
            }
        }

        private void SetTotemUploadState(string key, TotemUploadState state)
        {
            if (string.IsNullOrEmpty(key)) return;
            lock (_totemUploadStatesLock)
            {
                if (state == null) _totemUploadStates.Remove(key);
                else _totemUploadStates[key] = state;
            }

            if (state != null && state.ExpiresAtUtc.HasValue)
            {
                TimeSpan delay = state.ExpiresAtUtc.Value - DateTime.UtcNow;
                if (delay < TimeSpan.Zero) delay = TimeSpan.Zero;
                var closingToken = _closingCts != null ? _closingCts.Token : System.Threading.CancellationToken.None;
                Task.Delay(delay, closingToken).ContinueWith(t =>
                {
                    if (t.IsCanceled || _isClosing) return;
                    bool removed = false;
                    lock (_totemUploadStatesLock)
                    {
                        TotemUploadState current;
                        if (_totemUploadStates.TryGetValue(key, out current) && object.ReferenceEquals(current, state))
                        {
                            _totemUploadStates.Remove(key);
                            removed = true;
                        }
                    }
                    if (removed)
                    {
                        try
                        {
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if (!_isClosing) RefreshTotemsPlaylist();
                            }));
                        }
                        catch { }
                    }
                });
            }
        }

        private TotemUploadState GetTotemUploadState(SavedTotemEntry entry)
        {
            string key = GetTotemUploadStateKey(entry);
            if (string.IsNullOrEmpty(key)) return null;
            lock (_totemUploadStatesLock)
            {
                TotemUploadState state;
                if (!_totemUploadStates.TryGetValue(key, out state) || state == null) return null;
                if (state.ExpiresAtUtc.HasValue && DateTime.UtcNow >= state.ExpiresAtUtc.Value)
                {
                    _totemUploadStates.Remove(key);
                    return null;
                }
                return state;
            }
        }

        private static bool IsRetryableUploadError(SyncApiClient client, string error)
        {
            if (client != null && (client.LastErrorWasAuthFailure || client.LastHttpStatusCode == 401 || client.LastHttpStatusCode == 403))
            {
                return false;
            }
            if (string.IsNullOrEmpty(error)) return true;
            string lower = error.ToLowerInvariant();
            if (lower.Contains("arquivo local") ||
                lower.Contains("em uso por") ||
                lower.Contains("cancelad") ||
                lower.Contains("já existe") ||
                lower.Contains("ja existe") ||
                lower.Contains("401") ||
                lower.Contains("token inválido") ||
                lower.Contains("token invalido") ||
                lower.Contains("token expirado") ||
                lower.Contains("token revogado") ||
                lower.Contains("não pareado") ||
                lower.Contains("nao pareado") ||
                lower.Contains("não autorizado") ||
                lower.Contains("nao autorizado"))
            {
                return false;
            }
            return true;
        }

        private async Task RemovePairedTotemAsync(SavedTotemEntry entry)
        {
            if (entry == null || _config == null || _isClosing) return;

            string displayName = !string.IsNullOrEmpty(entry.TotemName) ? entry.TotemName : entry.LastKnownIp;
            var confirm = UiStyles.ShowThemedMessage(
                this,
                string.Format("Deseja excluir e desparear \"{0}\"?\nEle poderá ser listado novamente na busca de rede.", displayName),
                "Excluir VKS Player",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes || _isClosing) return;

            string removedKey = GetTotemUploadStateKey(entry);
            RemoveTotemTransientState(removedKey);
            bool isActive = IsSameTotemEntry(entry, _config.PairedTotemId, _config.LastKnownIp, _config.HttpPort);

            if (isActive)
            {
                CancelPendingConnectionAttempts();
                ResetAutoReconnectWindow();
                _isReconnecting = false;
                if (_telemetryTimer != null) _telemetryTimer.Stop();
                if (_api != null)
                {
                    var prevApi = _api;
                    AttachApiClient(null);
                    await Task.Run(() =>
                    {
                        string unpairErr;
                        prevApi.Unpair(out unpairErr);
                    });
                    if (_isClosing) return;
                }
                _userReleasedControl = false;
                _isObserverMode = false;
                ShowObserverBanner(false);
                _consecutiveTelemetryFailures = 0;
                ShowOfflineBanner(false);
                ResetActivePlayerUiState("Pasta: Nenhum VKS Player conectado");
                _config.RemoveSavedTotem(entry.TotemId, entry.LastKnownIp);
                SetConnectionState(false, "Desconectado");
            }
            else
            {
                if (!string.IsNullOrEmpty(entry.LastKnownIp) && !string.IsNullOrEmpty(entry.AuthToken))
                {
                    var remoteCfg = new ClientConfig
                    {
                        PairedTotemId = entry.TotemId,
                        PairedTotemName = entry.TotemName,
                        LastKnownIp = entry.LastKnownIp,
                        HttpPort = entry.HttpPort > 0 ? entry.HttpPort : AppInfo.DefaultHttpPort,
                        AuthToken = entry.AuthToken,
                        ServerProofKey = entry.ServerProofKey,
                        CertFingerprint = entry.CertFingerprint,
                        ClientName = _config.ClientName
                    };
                    System.Threading.ThreadPool.QueueUserWorkItem(_ =>
                    {
                        try
                        {
                            var tempApi = new SyncApiClient(remoteCfg);
                            string unpairErr;
                            tempApi.Unpair(out unpairErr);
                        }
                        catch { }
                    });
                }
                _config.RemoveSavedTotem(entry.TotemId, entry.LastKnownIp);
                RefreshTotemsPlaylist();
                ApplyControlPermissions();
            }

            RenderNetworkDiscoveryList();
        }

        private void AppendDiscoveredPlayersToPlaylist()
        {
            if (_lstTotemsPlaylist == null) return;

            var all = _lastDiscoveredTotems ?? new System.Collections.Generic.List<DiscoveredTotem>();
            var unpaired = _config != null ? _config.FilterUnpairedTotems(all) : all;

            if (!_isScanningNetwork && unpaired.Count == 0)
            {
                return;
            }

            // Separador interno (Opção 2)
            var sepGrid = new Grid { Margin = new Thickness(2, 4, 2, 2) };
            sepGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sepGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var sepLabel = new TextBlock
            {
                Text = "ENCONTRADOS NA REDE",
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.AccentBrush,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(sepLabel, 0);
            sepGrid.Children.Add(sepLabel);

            var sepLine = new Border
            {
                Height = 1,
                Background = Theme.BorderBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(sepLine, 1);
            sepGrid.Children.Add(sepLine);

            _lstTotemsPlaylist.Items.Add(new ListBoxItem
            {
                IsEnabled = false,
                Focusable = false,
                Padding = new Thickness(2, 1, 2, 1),
                Content = sepGrid
            });

            if (_isScanningNetwork && unpaired.Count == 0)
            {
                _lstTotemsPlaylist.Items.Add(new ListBoxItem
                {
                    IsEnabled = false,
                    Focusable = false,
                    Padding = new Thickness(6, 3, 6, 3),
                    Content = new TextBlock
                    {
                        Text = "Buscando VKS Players na rede local...",
                        FontSize = 11,
                        Foreground = Theme.TextSecondaryBrush
                    }
                });
                return;
            }

            foreach (var t in unpaired)
            {
                var totemItem = t;
                var rowGrid = new Grid { Margin = new Thickness(2, 1, 2, 1) };
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var onlineDot = new Border
                {
                    Width = 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4),
                    Background = Theme.SuccessBrush,
                    Margin = new Thickness(4, 0, 8, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(onlineDot, 0);
                rowGrid.Children.Add(onlineDot);

                string displayName = string.IsNullOrEmpty(totemItem.TotemName) ? totemItem.IpAddress : totemItem.TotemName;
                var lblInfo = new TextBlock
                {
                    Text = string.Format("{0}  ·  {1}:{2}", displayName, totemItem.IpAddress, totemItem.HttpPort),
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Theme.TextPrimary,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 8, 0)
                };
                Grid.SetColumn(lblInfo, 1);
                rowGrid.Children.Add(lblInfo);

                var btnPairItem = UiStyles.CreatePrimaryButton("Parear", 22);
                btnPairItem.FontSize = 10.5;
                btnPairItem.Padding = new Thickness(10, 0, 10, 0);
                btnPairItem.VerticalAlignment = VerticalAlignment.Center;
                btnPairItem.IsEnabled = true;
                btnPairItem.Click += (s, e) =>
                {
                    e.Handled = true;
                    RunSafeAsync(() => PairDiscoveredTotemAsync(totemItem), "Parear Player");
                };
                Grid.SetColumn(btnPairItem, 2);
                rowGrid.Children.Add(btnPairItem);

                var lbi = new ListBoxItem
                {
                    Content = rowGrid,
                    Padding = new Thickness(4, 3, 4, 3),
                    Margin = new Thickness(0, 1, 0, 1),
                    Background = Theme.Brush(Color.FromArgb(20, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B)),
                    BorderBrush = Theme.Brush(Color.FromArgb(90, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B)),
                    BorderThickness = new Thickness(1),
                    ToolTip = "VKS Player online encontrado na rede local. Clique em Parear para conectar."
                };
                _lstTotemsPlaylist.Items.Add(lbi);
            }
        }

        private async Task<bool> ReconcileDiscoveredTotemsWithSavedAsync(System.Collections.Generic.List<DiscoveredTotem> discovered)
        {
            if (discovered == null || discovered.Count == 0 || _config == null || _config.SavedTotems == null || _config.SavedTotems.Count == 0 || _isClosing)
            {
                return false;
            }

            var byId = new System.Collections.Generic.Dictionary<string, DiscoveredTotem>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < discovered.Count; i++)
            {
                var item = discovered[i];
                if (item != null && !string.IsNullOrEmpty(item.TotemId) && !string.IsNullOrEmpty(item.IpAddress) && !byId.ContainsKey(item.TotemId))
                {
                    byId[item.TotemId] = item;
                }
            }
            if (byId.Count == 0) return false;

            var snapshot = new System.Collections.Generic.List<SavedTotemEntry>(_config.SavedTotems);
            var tasks = new System.Collections.Generic.List<Task<bool>>();
            for (int i = 0; i < snapshot.Count; i++)
            {
                var entry = snapshot[i];
                if (entry == null || string.IsNullOrEmpty(entry.TotemId)) continue;

                DiscoveredTotem match;
                if (!byId.TryGetValue(entry.TotemId, out match)) continue;

                int resolvedPort = match.HttpPort > 0 ? match.HttpPort : AppInfo.DefaultHttpPort;
                bool endpointChanged = !string.Equals(entry.LastKnownIp, match.IpAddress, StringComparison.OrdinalIgnoreCase) ||
                                       entry.HttpPort != resolvedPort;
                if (!endpointChanged) continue;

                string key = GetTotemUploadStateKey(entry);
                if (IsTotemTokenRevoked(key)) continue;

                var capturedEntry = entry;
                var capturedMatch = match;
                int capturedPort = resolvedPort;
                tasks.Add(Task.Run(() =>
                {
                    try
                    {
                        var probeCfg = new ClientConfig
                        {
                            LastKnownIp = capturedMatch.IpAddress,
                            HttpPort = capturedPort,
                            CertFingerprint = capturedEntry.CertFingerprint,
                            ClientName = _config.ClientName
                        };
                        var probeApi = new SyncApiClient(probeCfg);
                        InfoResponse verifiedInfo;
                        string verifyErr;
                        bool verified = !string.IsNullOrEmpty(capturedEntry.ServerProofKey)
                            ? probeApi.VerifyTotemIdentity(capturedEntry.TotemId, capturedEntry.ServerProofKey, out verifiedInfo, out verifyErr, 1500)
                            : probeApi.TestConnection(out verifiedInfo, out verifyErr, 1500);
                        if (!verified || verifiedInfo == null) return false;
                        if (!string.IsNullOrEmpty(capturedEntry.TotemId) &&
                            !string.Equals(verifiedInfo.TotemId, capturedEntry.TotemId, StringComparison.OrdinalIgnoreCase))
                        {
                            return false;
                        }

                        string resolvedName = !string.IsNullOrEmpty(verifiedInfo.TotemName)
                            ? verifiedInfo.TotemName
                            : (!string.IsNullOrEmpty(capturedMatch.TotemName) ? capturedMatch.TotemName : capturedEntry.TotemName);
                        _config.UpdateSavedTotemEndpoint(capturedEntry.TotemId, capturedMatch.IpAddress, capturedPort, resolvedName);
                        lock (_totemAvailabilityLock)
                        {
                            _totemAvailability[key] = true;
                        }
                        return true;
                    }
                    catch
                    {
                        return false;
                    }
                }));
            }

            if (tasks.Count == 0) return false;
            bool[] results = await Task.WhenAll(tasks.ToArray());
            bool anyUpdated = false;
            for (int i = 0; i < results.Length; i++)
            {
                if (results[i])
                {
                    anyUpdated = true;
                }
            }
            if (anyUpdated && !_isClosing)
            {
                UpdateTotemTitleDisplay();
            }
            return anyUpdated;
        }

        private async Task ScanNetworkPlayersAsync(bool expandPanel)
        {
            if (_isScanningNetwork || _isClosing) return;
            _isScanningNetwork = true;
            _showNetworkDiscovery = false;
            if (_networkDiscoveryPanel != null) _networkDiscoveryPanel.Visibility = Visibility.Collapsed;

            if (_btnSearchNetwork != null) _btnSearchNetwork.IsEnabled = false;
            RefreshTotemsPlaylist();

            try
            {
                var found = await Task.Run(() => DiscoveryClient.DiscoverTotems(2200, AppInfo.DefaultDiscoveryPort, _config.NetworkInterfaceId));
                if (_isClosing) return;
                _lastDiscoveredTotems = found ?? new System.Collections.Generic.List<DiscoveredTotem>();
                _lastOfflineDiscoveryUtc = DateTime.UtcNow;
                await ReconcileDiscoveredTotemsWithSavedAsync(_lastDiscoveredTotems);
            }
            catch (Exception ex)
            {
                ShowInlineAlert("Erro na busca: " + ex.Message, true, false);
            }
            finally
            {
                _isScanningNetwork = false;
                if (_btnSearchNetwork != null) _btnSearchNetwork.IsEnabled = true;
                RefreshTotemsPlaylist();
            }
        }

        private void RenderNetworkDiscoveryList()
        {
            _showNetworkDiscovery = false;
            if (_networkDiscoveryPanel != null) _networkDiscoveryPanel.Visibility = Visibility.Collapsed;
            RefreshTotemsPlaylist();
        }

        private async Task PairDiscoveredTotemAsync(DiscoveredTotem totem)
        {
            if (totem == null || _isClosing) return;
            if (_telemetryTimer != null) _telemetryTimer.Stop();

            var dlg = new PairingDialog(_config, totem.IpAddress, totem.HttpPort, _lastConnectedState, totem);
            dlg.Owner = this;
            if (dlg.ShowDialog() == true)
            {
                await CompletePairingDialogSuccessAsync(dlg);
            }
            else if (!_isClosing && _api != null && _lastConnectedState && _telemetryTimer != null)
            {
                _telemetryTimer.Start();
            }
        }

        private async Task CompletePairingDialogSuccessAsync(PairingDialog dlg)
        {
            if (dlg == null || _isClosing) return;
            CancelPendingConnectionAttempts();
            int pairGen = _connectionGeneration;
            ResetAutoReconnectWindow();
            _isReconnecting = false;
            _userReleasedControl = false;

            if (_api != null)
            {
                var prevApi = _api;
                AttachApiClient(null);
                await Task.Run(() => { try { prevApi.ReleaseSession(); } catch { } });
                if (_isClosing || pairGen != _connectionGeneration) return;
            }

            string totemName = !string.IsNullOrEmpty(dlg.PairedTotemName) ? dlg.PairedTotemName : dlg.PairedHost;
            ClearTotemTokenRevoked(dlg.PairedTotemId);
            ClearTotemTokenRevoked(dlg.PairedHost);
            ClearTotemTokenRevoked(GetTotemUploadStateKey(new SavedTotemEntry
            {
                TotemId = dlg.PairedTotemId,
                LastKnownIp = dlg.PairedHost,
                HttpPort = dlg.PairedPort
            }));
            _config.UpsertSavedTotem(dlg.PairedTotemId, totemName, dlg.PairedHost, dlg.PairedPort, dlg.PairedToken, dlg.PairedProofKey, dlg.PairedCertFingerprint);
            ResetActivePlayerUiState("Pasta: Conectando...");
            UpdateTotemTitleDisplay();

            if (_showNetworkDiscovery && _lastDiscoveredTotems != null)
            {
                var remaining = _config.FilterUnpairedTotems(_lastDiscoveredTotems);
                if (remaining.Count == 0)
                {
                    _showNetworkDiscovery = false;
                }
            }
            RenderNetworkDiscoveryList();

            await TryConnectWithSavedConfig(pairGen);
        }

        private void OnTotemsPlaylistSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isUpdatingTotemPlaylist || _isClosing || _lstTotemsPlaylist == null) return;
            var item = _lstTotemsPlaylist.SelectedItem as ListBoxItem;
            if (item == null) return;
            var entry = item.Tag as SavedTotemEntry;
            if (entry == null) return;

            string key = GetTotemUploadStateKey(entry);
            if (string.Equals(_highlightedTotemKey, key, StringComparison.OrdinalIgnoreCase)) return;

            _highlightedTotemKey = key;
            if (!_lastConnectedState)
            {
                UpdateSessionInfoFooter(0, 0, null, 0, 0, 0);
            }
        }

        private async Task SwitchActiveTotemAsync(SavedTotemEntry entry)
        {
            if (entry == null || _config == null || _isClosing) return;

            CancelPendingConnectionAttempts();
            int switchGen = _connectionGeneration;
            ResetAutoReconnectWindow();
            _isReconnecting = false;
            _highlightedTotemKey = GetTotemUploadStateKey(entry);

            if (_telemetryTimer != null) _telemetryTimer.Stop();
            if (_api != null)
            {
                var prevApi = _api;
                AttachApiClient(null);
                await Task.Run(() => { try { prevApi.ReleaseSession(); } catch { } });
                if (_isClosing || switchGen != _connectionGeneration) return;
            }

            _config.PairedTotemId = entry.TotemId;
            _config.PairedTotemName = entry.TotemName;
            _config.LastKnownIp = entry.LastKnownIp;
            _config.HttpPort = entry.HttpPort > 0 ? entry.HttpPort : AppInfo.DefaultHttpPort;
            _config.AuthToken = entry.AuthToken;
            _config.ServerProofKey = entry.ServerProofKey;
            _config.CertFingerprint = entry.CertFingerprint;
            _config.Save();

            ResetActivePlayerUiState("Pasta: Conectando...");

            _userReleasedControl = false;
            _isObserverMode = false;
            ShowObserverBanner(false);
            if (_remoteUpdateBanner != null && !_isSelfUpdatingRemote) _remoteUpdateBanner.Visibility = Visibility.Collapsed;
            RefreshTotemsPlaylist();
            await TryReconnectAsync(true);
        }

        private System.Collections.Generic.List<SavedTotemEntry> GetSelectedUploadTargets()
        {
            var list = new System.Collections.Generic.List<SavedTotemEntry>();
            if (_config == null || _config.SavedTotems == null) return list;
            for (int i = 0; i < _config.SavedTotems.Count; i++)
            {
                var entry = _config.SavedTotems[i];
                if (entry == null) continue;
                string key = GetTotemUploadStateKey(entry);
                if (!string.IsNullOrEmpty(key) && _checkedTotemKeys.Contains(key))
                {
                    list.Add(entry);
                }
            }
            return list;
        }

        private void OnToggleAllTargetsClick()
        {
            var visible = GetFilteredSavedTotems();
            if (visible.Count == 0) return;
            bool anyUnchecked = false;
            for (int i = 0; i < visible.Count; i++)
            {
                string key = GetTotemUploadStateKey(visible[i]);
                if (!string.IsNullOrEmpty(key) && !_checkedTotemKeys.Contains(key))
                {
                    anyUnchecked = true;
                    break;
                }
            }

            if (anyUnchecked)
            {
                for (int i = 0; i < visible.Count; i++)
                {
                    string key = GetTotemUploadStateKey(visible[i]);
                    if (!string.IsNullOrEmpty(key)) _checkedTotemKeys.Add(key);
                }
            }
            else
            {
                for (int i = 0; i < visible.Count; i++)
                {
                    string key = GetTotemUploadStateKey(visible[i]);
                    if (!string.IsNullOrEmpty(key)) _checkedTotemKeys.Remove(key);
                }
            }

            RefreshTotemsPlaylist();
        }

        private void UpdateUploadButtonState()
        {
            UpdateBatchCommandBar();
            if (_btnUpload == null) return;
            var targets = GetSelectedUploadTargets();
            int count = targets.Count;
            int fileCount = GetValidUploadFiles().Count;
            var visible = GetFilteredSavedTotems();
            int visibleChecked = 0;
            for (int i = 0; i < visible.Count; i++)
            {
                string k = GetTotemUploadStateKey(visible[i]);
                if (!string.IsNullOrEmpty(k) && _checkedTotemKeys.Contains(k)) visibleChecked++;
            }
            string label;
            if (fileCount > 1)
            {
                label = count <= 1
                    ? string.Format("Enviar ({0}) para o Player", fileCount)
                    : string.Format("Enviar ({0}) para {1} Players", fileCount, count);
            }
            else
            {
                label = count <= 1
                    ? "Enviar para o Player"
                    : string.Format("Enviar para {0} Players", count);
            }
            if (_isUploading)
            {
                if (_btnCancelUploadSelection != null) _btnCancelUploadSelection.Visibility = Visibility.Collapsed;
                if (_uploadDangerStyle != null) _btnUpload.Style = _uploadDangerStyle;
                bool cancelling = _uploadCts != null && _uploadCts.IsCancellationRequested;
                UiStyles.SetButtonIconText(_btnUpload, UiStyles.IconStop, cancelling ? "Cancelando..." : "Cancelar Envio", Theme.DangerBrush, 13, false);
                _btnUpload.IsEnabled = !cancelling;
                return;
            }

            if (_uploadAccentStyle != null) _btnUpload.Style = _uploadAccentStyle;
            UiStyles.SetButtonIconText(_btnUpload, UiStyles.IconUpload, label, Theme.AccentTextBrush, 13, false);

            bool hasFile = fileCount > 0;
            _btnUpload.IsEnabled = hasFile && count > 0;
            if (_btnCancelUploadSelection != null)
            {
                _btnCancelUploadSelection.Visibility = hasFile ? Visibility.Visible : Visibility.Collapsed;
            }

            if (_btnToggleAllTargets != null)
            {
                bool allChecked = visible.Count > 0 && visibleChecked == visible.Count;
                _btnToggleAllTargets.Content = allChecked ? "Desmarcar" : "Marcar todos";
            }
        }

        private static string GetNormalizedGroupName(SavedTotemEntry entry)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.GroupName)) return "Geral";
            return entry.GroupName.Trim();
        }

        private const string UntagFilterLabel = "Sem tag";

        private System.Collections.Generic.List<SavedTotemEntry> GetFilteredSavedTotems()
        {
            var result = new System.Collections.Generic.List<SavedTotemEntry>();
            if (_config == null || _config.SavedTotems == null) return result;
            bool showAll = _selectedGroupFilters.Count == 0;
            for (int i = 0; i < _config.SavedTotems.Count; i++)
            {
                var entry = _config.SavedTotems[i];
                if (entry == null) continue;
                if (showAll)
                {
                    result.Add(entry);
                    continue;
                }
                var parsedTags = ClientConfig.ParseGroupTags(entry.GroupName);
                var entryTags = new System.Collections.Generic.HashSet<string>(
                    parsedTags,
                    StringComparer.OrdinalIgnoreCase);
                bool matchesAll = true;
                foreach (string reqTag in _selectedGroupFilters)
                {
                    if (string.Equals(reqTag, UntagFilterLabel, StringComparison.OrdinalIgnoreCase))
                    {
                        if (parsedTags.Count > 0)
                        {
                            matchesAll = false;
                            break;
                        }
                    }
                    else if (!entryTags.Contains(reqTag))
                    {
                        matchesAll = false;
                        break;
                    }
                }
                if (matchesAll)
                {
                    result.Add(entry);
                }
            }
            return result;
        }

        private void RenderGroupFilterPills()
        {
            if (_groupFilterPanel == null) return;
            _groupFilterPanel.Children.Clear();

            if (_config == null || _config.SavedTotems == null || _config.SavedTotems.Count == 0)
            {
                _selectedGroupFilters.Clear();
                _groupFilterPanel.Visibility = Visibility.Collapsed;
                return;
            }

            var groups = _config.GetDistinctGroups();
            if (groups == null) groups = new System.Collections.Generic.List<string>();

            bool hasUntagged = false;
            for (int i = 0; i < _config.SavedTotems.Count; i++)
            {
                var e = _config.SavedTotems[i];
                if (e != null && ClientConfig.ParseGroupTags(e.GroupName).Count == 0)
                {
                    hasUntagged = true;
                    break;
                }
            }

            var validGroups = new System.Collections.Generic.HashSet<string>(groups, StringComparer.OrdinalIgnoreCase);
            if (hasUntagged) validGroups.Add(UntagFilterLabel);
            _selectedGroupFilters.RemoveWhere(t => !validGroups.Contains(t));

            var pillLabels = new System.Collections.Generic.List<string>();
            pillLabels.Add("Todos");
            for (int i = 0; i < groups.Count; i++)
            {
                string g = groups[i];
                if (!string.IsNullOrWhiteSpace(g) &&
                    !string.Equals(g, "Todos", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(g, UntagFilterLabel, StringComparison.OrdinalIgnoreCase))
                {
                    pillLabels.Add(g.Trim());
                }
            }
            if (hasUntagged)
            {
                pillLabels.Add(UntagFilterLabel);
            }

            for (int i = 0; i < pillLabels.Count; i++)
            {
                string label = pillLabels[i];
                bool isAllPill = string.Equals(label, "Todos", StringComparison.OrdinalIgnoreCase);
                bool isUntagPill = string.Equals(label, UntagFilterLabel, StringComparison.OrdinalIgnoreCase);
                bool isActive = isAllPill ? (_selectedGroupFilters.Count == 0) : _selectedGroupFilters.Contains(label);
                var btn = new Button
                {
                    Content = label,
                    Height = 21,
                    FontSize = 10.0,
                    FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Medium,
                    Margin = new Thickness(0, 0, 4, 3),
                    Cursor = Cursors.Hand,
                    Focusable = true,
                    ToolTip = isAllPill
                        ? "Mostrar todos os players"
                        : (isUntagPill
                            ? "Mostrar players sem nenhuma tag"
                            : "Clique para combinar ou remover esta tag do filtro"),
                    Style = isActive
                        ? UiStyles.CreateModernButtonStyle(
                            Theme.Accent,
                            Theme.AccentHover,
                            Theme.AccentPressed,
                            Theme.AccentText,
                            10,
                            new Thickness(8, 0, 8, 0))
                        : UiStyles.CreateModernButtonStyle(
                            Theme.Neutral,
                            Theme.NeutralHover,
                            Theme.NeutralPressed,
                            Theme.TextSecondary,
                            10,
                            new Thickness(8, 0, 8, 0),
                            Theme.Border)
                };
                string capturedLabel = label;
                btn.Click += (s, e) =>
                {
                    if (string.Equals(capturedLabel, "Todos", StringComparison.OrdinalIgnoreCase))
                    {
                        _selectedGroupFilters.Clear();
                    }
                    else
                    {
                        if (!_selectedGroupFilters.Remove(capturedLabel))
                        {
                            _selectedGroupFilters.Add(capturedLabel);
                        }
                    }
                    RefreshTotemsPlaylist();
                };
                _groupFilterPanel.Children.Add(btn);
            }

            _groupFilterPanel.Visibility = Visibility.Visible;
        }

        private void ShowChangeTotemGroupDialog(SavedTotemEntry entry)
        {
            if (entry == null || _config == null || _isClosing) return;

            string originalName = (entry.TotemName ?? string.Empty).Trim();
            string displayName = !string.IsNullOrEmpty(originalName) ? originalName : entry.LastKnownIp;
            var selectedTags = new System.Collections.Generic.List<string>(ClientConfig.ParseGroupTags(entry.GroupName));
            string originalCity = (entry.CityName ?? string.Empty).Trim();
            string selectedCity = originalCity;
            bool suppressCitySearch = false;
            int citySearchGen = 0;
            bool dlgClosed = false;

            var dlg = new Window
            {
                Title = "Editar VKS Player",
                Width = 460,
                MinHeight = 360,
                MaxHeight = 620,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Background = Theme.WindowBg,
                Foreground = Theme.TextPrimary,
                Icon = UiStyles.GetAppIcon(),
                ShowInTaskbar = false
            };
            dlg.Closed += (cs, ce) => { dlgClosed = true; };
            UiStyles.ApplyNotionWindowDefaults(dlg);

            var root = new StackPanel { Margin = new Thickness(18, 14, 18, 14) };
            root.Children.Add(new TextBlock
            {
                Text = "NOME DO PLAYER",
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextMutedBrush,
                Margin = new Thickness(0, 0, 0, 4)
            });
            var txtPlayerName = new TextBox
            {
                Height = 30,
                FontSize = 12,
                Padding = new Thickness(9, 4, 9, 4),
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = Theme.InputBg,
                Foreground = Theme.TextPrimary,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CaretBrush = Theme.TextPrimary,
                Text = originalName,
                Margin = new Thickness(0, 0, 0, 10)
            };
            root.Children.Add(txtPlayerName);

            root.Children.Add(new TextBlock
            {
                Text = string.Format("Combine até {0} tags (incluindo cidade) para \"{1}\":", ClientConfig.MaxTotemTags, displayName),
                FontSize = 12,
                Foreground = Theme.TextSecondaryBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });

            var lblSelectedHeader = new TextBlock
            {
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextMutedBrush,
                Margin = new Thickness(0, 0, 0, 4)
            };
            root.Children.Add(lblSelectedHeader);

            var selectedWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            root.Children.Add(selectedWrap);

            // Campo dedicado de busca de cidade (Open-Meteo Geocoding)
            root.Children.Add(new TextBlock
            {
                Text = "CIDADE DO PLAYER (DIGITE PARA BUSCAR E VINCULAR AO CLIMA)",
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextMutedBrush,
                Margin = new Thickness(0, 0, 0, 4)
            });
            var txtCitySearch = new TextBox
            {
                Height = 30,
                FontSize = 12,
                Padding = new Thickness(9, 4, 9, 4),
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = Theme.InputBg,
                Foreground = Theme.TextPrimary,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CaretBrush = Theme.TextPrimary,
                Text = originalCity,
                Margin = new Thickness(0, 0, 0, 3)
            };
            root.Children.Add(txtCitySearch);

            var lblCityStatus = new TextBlock
            {
                Text = string.IsNullOrEmpty(originalCity)
                    ? "Digite pelo menos 2 letras para selecionar uma cidade."
                    : string.Format("Cidade vinculada: {0}", originalCity),
                FontSize = 10,
                Foreground = string.IsNullOrEmpty(originalCity) ? Theme.TextMutedBrush : Theme.AccentLabelBrush,
                Margin = new Thickness(0, 0, 0, 4)
            };
            root.Children.Add(lblCityStatus);

            var citySuggestionsBorder = new Border
            {
                Background = Theme.PanelAltBrush,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(4),
                Margin = new Thickness(0, 0, 0, 8),
                Visibility = Visibility.Collapsed
            };
            var citySuggestionsHost = new StackPanel();
            citySuggestionsBorder.Child = citySuggestionsHost;
            root.Children.Add(citySuggestionsBorder);

            root.Children.Add(new TextBlock
            {
                Text = "ADICIONAR OUTRA TAG",
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextMutedBrush,
                Margin = new Thickness(0, 4, 0, 4)
            });

            var addRow = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var txtNewTag = new TextBox
            {
                Height = 30,
                FontSize = 12,
                Padding = new Thickness(9, 4, 9, 4),
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = Theme.InputBg,
                Foreground = Theme.TextPrimary,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CaretBrush = Theme.TextPrimary
            };
            Grid.SetColumn(txtNewTag, 0);
            addRow.Children.Add(txtNewTag);

            var btnAddTag = UiStyles.CreateGhostButton("+ Adicionar", 30);
            btnAddTag.Padding = new Thickness(10, 0, 10, 0);
            btnAddTag.FontSize = 11.5;
            Grid.SetColumn(btnAddTag, 2);
            addRow.Children.Add(btnAddTag);
            root.Children.Add(addRow);

            var lblFeedback = new TextBlock
            {
                FontSize = 10.5,
                Foreground = Theme.WarningBrush,
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 2, 0, 6)
            };
            root.Children.Add(lblFeedback);

            var availableTags = new System.Collections.Generic.List<string>();
            var seenAvail = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (seenAvail.Add("Geral")) availableTags.Add("Geral");
            var existingGroups = _config.GetDistinctGroups();
            if (existingGroups != null)
            {
                for (int i = 0; i < existingGroups.Count; i++)
                {
                    string g = (existingGroups[i] ?? string.Empty).Trim();
                    if (!string.IsNullOrEmpty(g) && seenAvail.Add(g)) availableTags.Add(g);
                }
            }
            for (int i = 0; i < selectedTags.Count; i++)
            {
                if (seenAvail.Add(selectedTags[i])) availableTags.Add(selectedTags[i]);
            }

            root.Children.Add(new TextBlock
            {
                Text = "TAGS EXISTENTES (CLIQUE PARA ATIVAR / DESATIVAR)",
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextMutedBrush,
                Margin = new Thickness(0, 6, 0, 6)
            });

            var pillsWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
            root.Children.Add(pillsWrap);

            Action rebuildTagUi = null;
            Action<string> showLimitWarn = msg =>
            {
                lblFeedback.Text = msg;
                lblFeedback.Visibility = string.IsNullOrEmpty(msg) ? Visibility.Collapsed : Visibility.Visible;
            };
            Action<string> toggleTag = tag =>
            {
                string clean = (tag ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(clean)) return;
                int existingIdx = -1;
                for (int i = 0; i < selectedTags.Count; i++)
                {
                    if (string.Equals(selectedTags[i], clean, StringComparison.OrdinalIgnoreCase))
                    {
                        existingIdx = i;
                        break;
                    }
                }
                if (existingIdx >= 0)
                {
                    selectedTags.RemoveAt(existingIdx);
                    showLimitWarn(string.Empty);
                }
                else
                {
                    if (selectedTags.Count >= ClientConfig.MaxTotemTags)
                    {
                        showLimitWarn(string.Format("Limite de {0} tags por player atingido. Remova uma antes de adicionar outra.", ClientConfig.MaxTotemTags));
                        return;
                    }
                    selectedTags.Add(clean);
                    if (seenAvail.Add(clean)) availableTags.Add(clean);
                    showLimitWarn(string.Empty);
                }
                rebuildTagUi();
            };

            rebuildTagUi = () =>
            {
                lblSelectedHeader.Text = string.Format("SELECIONADAS ({0}/{1}):", selectedTags.Count, ClientConfig.MaxTotemTags);
                selectedWrap.Children.Clear();
                if (selectedTags.Count == 0)
                {
                    selectedWrap.Children.Add(new TextBlock
                    {
                        Text = "Nenhuma tag selecionada (player ficará sem tag).",
                        FontSize = 11,
                        Foreground = Theme.TextMutedBrush,
                        VerticalAlignment = VerticalAlignment.Center
                    });
                }
                else
                {
                    for (int i = 0; i < selectedTags.Count; i++)
                    {
                        string t = selectedTags[i];
                        var selBtn = UiStyles.CreatePrimaryButton(t + "  ×", 24, UiStyles.IconTag);
                        selBtn.FontSize = 11;
                        selBtn.Margin = new Thickness(0, 0, 6, 4);
                        selBtn.ToolTip = "Clique para remover esta tag";
                        string captured = t;
                        selBtn.Click += (ss, se) => toggleTag(captured);
                        selectedWrap.Children.Add(selBtn);
                    }
                    var btnClearAllTags = UiStyles.CreateDangerButton("Limpar todas", 24);
                    btnClearAllTags.FontSize = 10.5;
                    btnClearAllTags.Padding = new Thickness(7, 0, 7, 0);
                    btnClearAllTags.Margin = new Thickness(0, 0, 0, 4);
                    btnClearAllTags.ToolTip = "Remover todas as tags deste player";
                    btnClearAllTags.Click += (cs, ce) =>
                    {
                        selectedTags.Clear();
                        selectedCity = string.Empty;
                        suppressCitySearch = true;
                        try { txtCitySearch.Text = string.Empty; } finally { suppressCitySearch = false; }
                        showLimitWarn(string.Empty);
                        rebuildTagUi();
                    };
                    selectedWrap.Children.Add(btnClearAllTags);
                }

                pillsWrap.Children.Clear();
                for (int i = 0; i < availableTags.Count; i++)
                {
                    string grpName = availableTags[i];
                    bool isSelected = false;
                    for (int j = 0; j < selectedTags.Count; j++)
                    {
                        if (string.Equals(selectedTags[j], grpName, StringComparison.OrdinalIgnoreCase))
                        {
                            isSelected = true;
                            break;
                        }
                    }
                    var pillBtn = isSelected
                        ? UiStyles.CreatePrimaryButton(grpName, 26, UiStyles.IconTag)
                        : UiStyles.CreateGhostButton(grpName, 26, UiStyles.IconTag);
                    pillBtn.FontSize = 11.5;
                    pillBtn.Margin = new Thickness(0, 0, 6, 6);
                    string captured = grpName;
                    pillBtn.Click += (ps, pe) => toggleTag(captured);
                    pillsWrap.Children.Add(pillBtn);
                }
            };

            Action tryAddTypedTag = () =>
            {
                string raw = (txtNewTag.Text ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(raw)) return;
                string[] parts = raw.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                {
                    string p = parts[i].Trim();
                    if (!string.IsNullOrEmpty(p))
                    {
                        bool already = false;
                        for (int j = 0; j < selectedTags.Count; j++)
                        {
                            if (string.Equals(selectedTags[j], p, StringComparison.OrdinalIgnoreCase))
                            {
                                already = true;
                                break;
                            }
                        }
                        if (!already) toggleTag(p);
                        else if (seenAvail.Add(p)) availableTags.Add(p);
                    }
                }
                txtNewTag.Text = string.Empty;
                txtNewTag.Focus();
            };

            btnAddTag.Click += (asnd, ae) => tryAddTypedTag();
            txtNewTag.KeyDown += (ks, ke) =>
            {
                if (ke.Key == Key.Enter && !string.IsNullOrWhiteSpace(txtNewTag.Text))
                {
                    ke.Handled = true;
                    tryAddTypedTag();
                }
            };

            var cityDebounce = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(350)
            };
            cityDebounce.Tick += (ts, te) =>
            {
                cityDebounce.Stop();
                string q = (txtCitySearch.Text ?? string.Empty).Trim();
                if (q.Length < 2)
                {
                    citySuggestionsBorder.Visibility = Visibility.Collapsed;
                    return;
                }
                int gen = ++citySearchGen;
                lblCityStatus.Text = "Buscando cidades...";
                lblCityStatus.Foreground = Theme.TextMutedBrush;
                Task.Run(() =>
                {
                    var found = CityGeocodingService.SearchCities(q, 5);
                    dlg.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (dlgClosed || gen != citySearchGen) return;
                        citySuggestionsHost.Children.Clear();
                        if (found == null || found.Count == 0)
                        {
                            citySuggestionsBorder.Visibility = Visibility.Collapsed;
                            lblCityStatus.Text = "Nenhuma cidade encontrada para \"" + q + "\".";
                            lblCityStatus.Foreground = Theme.TextMutedBrush;
                            return;
                        }
                        for (int i = 0; i < found.Count; i++)
                        {
                            var item = found[i];
                            var btnItem = UiStyles.CreateGhostButton(item.DisplayLabel, 25, UiStyles.IconTag);
                            btnItem.HorizontalAlignment = HorizontalAlignment.Stretch;
                            btnItem.HorizontalContentAlignment = HorizontalAlignment.Left;
                            btnItem.FontSize = 11;
                            btnItem.Margin = new Thickness(0, 0, 0, 2);
                            btnItem.Click += (isnd, ie) =>
                            {
                                suppressCitySearch = true;
                                try
                                {
                                    // Substitui a tag da cidade anterior pela nova selecionada
                                    if (!string.IsNullOrEmpty(selectedCity))
                                    {
                                        for (int j = selectedTags.Count - 1; j >= 0; j--)
                                        {
                                            if (string.Equals(selectedTags[j], selectedCity, StringComparison.OrdinalIgnoreCase))
                                            {
                                                selectedTags.RemoveAt(j);
                                            }
                                        }
                                    }
                                    if (selectedTags.Count == 1 && string.Equals(selectedTags[0], "Geral", StringComparison.OrdinalIgnoreCase))
                                    {
                                        selectedTags.Clear();
                                    }
                                    bool existsInSel = false;
                                    for (int j = 0; j < selectedTags.Count; j++)
                                    {
                                        if (string.Equals(selectedTags[j], item.Name, StringComparison.OrdinalIgnoreCase))
                                        {
                                            existsInSel = true;
                                            break;
                                        }
                                    }
                                    if (!existsInSel)
                                    {
                                        if (selectedTags.Count >= ClientConfig.MaxTotemTags)
                                        {
                                            showLimitWarn(string.Format("Limite de {0} tags atingido. Remova uma tag antes de vincular a cidade.", ClientConfig.MaxTotemTags));
                                        }
                                        else
                                        {
                                            selectedTags.Insert(0, item.Name);
                                            if (seenAvail.Add(item.Name)) availableTags.Add(item.Name);
                                            showLimitWarn(string.Empty);
                                        }
                                    }
                                    selectedCity = item.Name;
                                    txtCitySearch.Text = item.Name;
                                    txtCitySearch.CaretIndex = txtCitySearch.Text.Length;
                                    citySuggestionsBorder.Visibility = Visibility.Collapsed;
                                    lblCityStatus.Text = string.Format("Cidade selecionada: {0}", item.DisplayLabel);
                                    lblCityStatus.Foreground = Theme.SuccessBrush;
                                    rebuildTagUi();
                                }
                                finally
                                {
                                    suppressCitySearch = false;
                                }
                            };
                            citySuggestionsHost.Children.Add(btnItem);
                        }
                        citySuggestionsBorder.Visibility = Visibility.Visible;
                        lblCityStatus.Text = "Selecione a cidade na lista acima.";
                        lblCityStatus.Foreground = Theme.TextSecondaryBrush;
                    }));
                });
            };

            txtCitySearch.TextChanged += (ts, te) =>
            {
                if (suppressCitySearch) return;
                string raw = (txtCitySearch.Text ?? string.Empty).Trim();
                if (raw.Length == 0)
                {
                    selectedCity = string.Empty;
                    citySuggestionsBorder.Visibility = Visibility.Collapsed;
                    lblCityStatus.Text = "Nenhuma cidade vinculada.";
                    lblCityStatus.Foreground = Theme.TextMutedBrush;
                    return;
                }
                cityDebounce.Stop();
                if (raw.Length >= 2)
                {
                    cityDebounce.Start();
                }
                else
                {
                    citySuggestionsBorder.Visibility = Visibility.Collapsed;
                }
            };

            rebuildTagUi();

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var btnCancel = UiStyles.CreateGhostButton("Cancelar", 28);
            btnCancel.MinWidth = 84;
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.IsCancel = true;
            btnCancel.Click += (s, e) => { dlg.DialogResult = false; dlg.Close(); };
            btnRow.Children.Add(btnCancel);

            var btnSave = UiStyles.CreatePrimaryButton("Salvar", 28, UiStyles.IconSave);
            btnSave.MinWidth = 90;
            btnSave.IsDefault = true;
            btnSave.Click += (s, e) =>
            {
                string typed = (txtNewTag.Text ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(typed) && selectedTags.Count < ClientConfig.MaxTotemTags)
                {
                    tryAddTypedTag();
                }
                string newName = (txtPlayerName.Text ?? string.Empty).Trim();
                bool nameChanged = !string.IsNullOrEmpty(newName) && !string.Equals(newName, originalName, StringComparison.OrdinalIgnoreCase);

                string chosen = ClientConfig.FormatGroupTags(selectedTags);
                int port = entry.HttpPort > 0 ? entry.HttpPort : AppInfo.DefaultHttpPort;
                _config.SetTotemGroup(entry.TotemId, entry.LastKnownIp, port, chosen, selectedCity);

                string activeId = _config.PairedTotemId;
                string activeIp = _config.LastKnownIp;
                int activePort = _config.HttpPort > 0 ? _config.HttpPort : AppInfo.DefaultHttpPort;
                bool isActiveConnected = IsSameTotemEntry(entry, activeId, activeIp, activePort) &&
                                         _lastConnectedState && _api != null && !_isObserverMode;

                if (nameChanged)
                {
                    entry.TotemName = newName;
                    if (isActiveConnected)
                    {
                        _config.PairedTotemName = newName;
                        _config.Save();
                        UpdateTotemTitleDisplay();
                        var renameApi = _api;
                        string renameTarget = newName;
                        Task.Run(() =>
                        {
                            string rErr;
                            bool rOk = renameApi.RenameTotem(renameTarget, out rErr);
                            if (!rOk)
                            {
                                Dispatcher.BeginInvoke(new Action(() =>
                                {
                                    if (!_isClosing)
                                    {
                                        ShowInlineAlert(rErr ?? "Erro ao alterar identificação no player.", true, false);
                                    }
                                }));
                            }
                        });
                    }
                    else
                    {
                        _config.Save();
                    }
                }

                // Se editou o player atualmente conectado e mudou a cidade, atualiza o clima no Player automaticamente
                if (!string.IsNullOrEmpty(selectedCity) &&
                    !string.Equals(selectedCity, originalCity, StringComparison.OrdinalIgnoreCase) &&
                    isActiveConnected)
                {
                    var apiSnap = _api;
                    string citySnap = selectedCity;
                    Task.Run(() =>
                    {
                        TotemConfigResponse curCfg;
                        string gErr;
                        bool wEnabled = true;
                        bool wShowCity = false;
                        int wRefresh = 30;
                        if (apiSnap.GetTotemConfig(out curCfg, out gErr) && curCfg != null)
                        {
                            wEnabled = curCfg.WeatherEnabled;
                            wShowCity = curCfg.WeatherShowCity;
                            wRefresh = curCfg.WeatherRefreshMinutes >= 15 ? curCfg.WeatherRefreshMinutes : 30;
                        }
                        string wErr;
                        apiSnap.SetWeatherConfig(new WeatherConfigRequest
                        {
                            WeatherEnabled = wEnabled,
                            WeatherShowCity = wShowCity,
                            WeatherMode = "manual",
                            WeatherCity = citySnap,
                            WeatherRefreshMinutes = wRefresh
                        }, out wErr);
                    });
                }

                string finalName = nameChanged ? newName : displayName;
                string tagsSummary = string.IsNullOrEmpty(chosen) ? "sem tag" : chosen;
                dlg.DialogResult = true;
                dlg.Close();
                RefreshTotemsPlaylist();
                ShowInlineAlert(string.Format("VKS Player \"{0}\" atualizado ({1}).", finalName, tagsSummary), false, true);
            };
            btnRow.Children.Add(btnSave);
            root.Children.Add(btnRow);

            UiStyles.ApplyNotionChrome(dlg, dlg.Title, root, false, false);
            dlg.Loaded += (s, e) => { txtPlayerName.Focus(); txtPlayerName.SelectAll(); };
            dlg.ShowDialog();
        }

        private void UpdateBatchCommandBar()
        {
            if (_batchCommandBar == null) return;
            var targets = GetSelectedUploadTargets();
            if (targets.Count >= 2)
            {
                if (_lblBatchCount != null)
                {
                    _lblBatchCount.Text = string.Format("{0} selecionados — Ações em lote", targets.Count);
                }
                _batchCommandBar.Visibility = Visibility.Visible;
                _batchCommandBar.IsEnabled = !_isRunningBatchCommand;
            }
            else
            {
                _batchCommandBar.Visibility = Visibility.Collapsed;
            }
        }

        private void PruneExpiredPendingBatchCommandsLocked(string specificKey)
        {
            DateTime cutoff = DateTime.UtcNow.AddHours(-PendingBatchExpiryHours);
            if (!string.IsNullOrEmpty(specificKey))
            {
                System.Collections.Generic.List<PendingBatchCommand> list;
                if (_pendingBatchCommands.TryGetValue(specificKey, out list) && list != null)
                {
                    list.RemoveAll(c => c == null || c.CreatedAtUtc < cutoff);
                    if (list.Count == 0) _pendingBatchCommands.Remove(specificKey);
                }
                return;
            }

            var emptyKeys = new System.Collections.Generic.List<string>();
            foreach (var kv in _pendingBatchCommands)
            {
                if (kv.Value == null)
                {
                    emptyKeys.Add(kv.Key);
                    continue;
                }
                kv.Value.RemoveAll(c => c == null || c.CreatedAtUtc < cutoff);
                if (kv.Value.Count == 0) emptyKeys.Add(kv.Key);
            }
            for (int i = 0; i < emptyKeys.Count; i++)
            {
                _pendingBatchCommands.Remove(emptyKeys[i]);
            }
        }

        private static PendingBatchCommand ClonePendingBatchCommand(PendingBatchCommand src)
        {
            if (src == null) return null;
            EmergencyAlertRequest alertCopy = null;
            if (src.AlertParam != null)
            {
                alertCopy = new EmergencyAlertRequest
                {
                    AlertId = src.AlertParam.AlertId,
                    Title = src.AlertParam.Title,
                    Message = src.AlertParam.Message,
                    Mode = src.AlertParam.Mode,
                    Severity = src.AlertParam.Severity,
                    DurationSeconds = src.AlertParam.DurationSeconds,
                    ScheduledStartUtc = src.AlertParam.ScheduledStartUtc
                };
            }
            return new PendingBatchCommand
            {
                ActionType = src.ActionType,
                Label = src.Label,
                BoolParam = src.BoolParam,
                AlertParam = alertCopy,
                CreatedAtUtc = src.CreatedAtUtc
            };
        }

        private void EnqueuePendingBatchCommand(string key, PendingBatchCommand cmd)
        {
            if (string.IsNullOrEmpty(key) || cmd == null) return;
            lock (_pendingBatchLock)
            {
                PruneExpiredPendingBatchCommandsLocked(key);
                System.Collections.Generic.List<PendingBatchCommand> list;
                if (!_pendingBatchCommands.TryGetValue(key, out list) || list == null)
                {
                    list = new System.Collections.Generic.List<PendingBatchCommand>();
                    _pendingBatchCommands[key] = list;
                }
                list.Add(ClonePendingBatchCommand(cmd));
            }
        }

        private System.Collections.Generic.List<PendingBatchCommand> GetPendingBatchCommandsSnapshot(string key)
        {
            var result = new System.Collections.Generic.List<PendingBatchCommand>();
            if (string.IsNullOrEmpty(key)) return result;
            lock (_pendingBatchLock)
            {
                PruneExpiredPendingBatchCommandsLocked(key);
                System.Collections.Generic.List<PendingBatchCommand> list;
                if (_pendingBatchCommands.TryGetValue(key, out list) && list != null)
                {
                    result.AddRange(list);
                }
            }
            return result;
        }

        private bool HasPendingBatchCommands(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            lock (_pendingBatchLock)
            {
                PruneExpiredPendingBatchCommandsLocked(key);
                System.Collections.Generic.List<PendingBatchCommand> list;
                return _pendingBatchCommands.TryGetValue(key, out list) && list != null && list.Count > 0;
            }
        }

        private void ClearPendingBatchCommands(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            lock (_pendingBatchLock)
            {
                _pendingBatchCommands.Remove(key);
            }
        }

        private static bool IsBusyOrLockedError(SyncApiClient client, bool isReadOnly, string error)
        {
            if (isReadOnly) return true;
            if (client != null && (client.LastHttpStatusCode == 423 || client.LastHttpStatusCode == 429))
            {
                return true;
            }
            if (string.IsNullOrEmpty(error)) return false;
            string lower = error.ToLowerInvariant();
            return lower.Contains("423") ||
                   lower.Contains("ocupad") ||
                   lower.Contains("em uso") ||
                   lower.Contains("locked") ||
                   lower.Contains("bloquead") ||
                   lower.Contains("outro operador") ||
                   lower.Contains("somente leitura") ||
                   lower.Contains("observador");
        }

        private static bool ExecuteSingleCommandOnApi(SyncApiClient client, PendingBatchCommand cmd, out string err)
        {
            err = null;
            if (client == null || cmd == null)
            {
                err = "Comando inválido.";
                return false;
            }
            if (string.Equals(cmd.ActionType, "mute", StringComparison.OrdinalIgnoreCase))
            {
                return client.SetMute(cmd.BoolParam, out err);
            }
            if (string.Equals(cmd.ActionType, "alert", StringComparison.OrdinalIgnoreCase))
            {
                string msg = null;
                return client.SendOrScheduleAlert(cmd.AlertParam, out msg, out err);
            }
            return client.SendControl(cmd.ActionType, out err);
        }

        private Task<BatchExecOutcome> ExecuteBatchCommandOnTargetAsync(
            SavedTotemEntry entry,
            PendingBatchCommand cmd,
            SyncApiClient activeApiSnapshot,
            bool isObserverSnapshot,
            string activeId,
            string activeIp,
            int activePort,
            string clientNameSnapshot)
        {
            return Task.Run(() =>
            {
                if (entry == null || cmd == null)
                {
                    return new BatchExecOutcome { Kind = BatchExecResultKind.Error, Error = "Alvo inválido." };
                }

                bool isActive = IsSameTotemEntry(entry, activeId, activeIp, activePort);
                if (isActive && !isObserverSnapshot && activeApiSnapshot != null && activeApiSnapshot.HasValidSession)
                {
                    string activeErr = null;
                    bool activeOk = ExecuteSingleCommandOnApi(activeApiSnapshot, cmd, out activeErr);
                    if (activeOk)
                    {
                        return new BatchExecOutcome { Kind = BatchExecResultKind.Success };
                    }
                    if (IsBusyOrLockedError(activeApiSnapshot, false, activeErr))
                    {
                        return new BatchExecOutcome { Kind = BatchExecResultKind.Busy, Error = activeErr };
                    }
                    return new BatchExecOutcome { Kind = BatchExecResultKind.Error, Error = activeErr ?? "Falha ao executar comando." };
                }

                var tempCfg = new ClientConfig
                {
                    PairedTotemId = entry.TotemId,
                    PairedTotemName = entry.TotemName,
                    LastKnownIp = entry.LastKnownIp,
                    HttpPort = entry.HttpPort > 0 ? entry.HttpPort : AppInfo.DefaultHttpPort,
                    AuthToken = entry.AuthToken,
                    ServerProofKey = entry.ServerProofKey,
                    CertFingerprint = entry.CertFingerprint,
                    ClientName = clientNameSnapshot
                };
                var tempClient = new SyncApiClient(tempCfg);
                try
                {
                    bool isReadOnly = false;
                    string activeOp = null;
                    string sessErr = null;
                    bool acquired = tempClient.AcquireSession(out isReadOnly, out activeOp, out sessErr);
                    if (!acquired)
                    {
                        if (IsBusyOrLockedError(tempClient, isReadOnly, sessErr))
                        {
                            return new BatchExecOutcome { Kind = BatchExecResultKind.Busy, Error = sessErr };
                        }
                        return new BatchExecOutcome { Kind = BatchExecResultKind.Error, Error = sessErr ?? "Player offline ou inacessível." };
                    }
                    if (isReadOnly)
                    {
                        return new BatchExecOutcome
                        {
                            Kind = BatchExecResultKind.Busy,
                            Error = "Em uso por " + (activeOp ?? "outro operador")
                        };
                    }

                    string cmdErr = null;
                    bool ok = ExecuteSingleCommandOnApi(tempClient, cmd, out cmdErr);
                    if (ok)
                    {
                        return new BatchExecOutcome { Kind = BatchExecResultKind.Success };
                    }
                    if (IsBusyOrLockedError(tempClient, false, cmdErr))
                    {
                        return new BatchExecOutcome { Kind = BatchExecResultKind.Busy, Error = cmdErr };
                    }
                    return new BatchExecOutcome { Kind = BatchExecResultKind.Error, Error = cmdErr ?? "Falha ao executar comando." };
                }
                catch (Exception ex)
                {
                    return new BatchExecOutcome { Kind = BatchExecResultKind.Error, Error = ex.Message };
                }
                finally
                {
                    try { tempClient.ReleaseSession(); } catch { }
                }
            });
        }

        private async Task ExecuteBatchCommandAsync(string actionType, string label, bool boolParam, EmergencyAlertRequest alertParam)
        {
            if (_isClosing || _isRunningBatchCommand) return;
            var targets = GetSelectedUploadTargets();
            if (targets.Count == 0)
            {
                ShowInlineAlert("Marque pelo menos um VKS Player para executar o comando em lote.", true, false);
                return;
            }

            _isRunningBatchCommand = true;
            UpdateBatchCommandBar();
            try
            {
                var activeApiSnapshot = _api;
                bool isObserverSnapshot = _isObserverMode;
                string activeId = _config != null ? _config.PairedTotemId : string.Empty;
                string activeIp = _config != null ? _config.LastKnownIp : string.Empty;
                int activePort = _config != null ? _config.HttpPort : AppInfo.DefaultHttpPort;
                string clientNameSnapshot = _config != null ? _config.ClientName : "Usuario";

                var baseCmd = new PendingBatchCommand
                {
                    ActionType = actionType,
                    Label = label,
                    BoolParam = boolParam,
                    AlertParam = alertParam,
                    CreatedAtUtc = DateTime.UtcNow
                };

                int sentCount = 0;
                int busyCount = 0;
                int errorCount = 0;
                var outcomeLock = new object();

                using (var sem = new System.Threading.SemaphoreSlim(6))
                {
                    var tasks = new System.Collections.Generic.List<Task>();
                    for (int i = 0; i < targets.Count; i++)
                    {
                        var entry = targets[i];
                        var cmdForTarget = ClonePendingBatchCommand(baseCmd);
                        tasks.Add(Task.Run(async () =>
                        {
                            await sem.WaitAsync();
                            try
                            {
                                BatchExecOutcome outcome = await ExecuteBatchCommandOnTargetAsync(
                                    entry,
                                    cmdForTarget,
                                    activeApiSnapshot,
                                    isObserverSnapshot,
                                    activeId,
                                    activeIp,
                                    activePort,
                                    clientNameSnapshot);

                                if (outcome.Kind == BatchExecResultKind.Success)
                                {
                                    lock (outcomeLock) { sentCount++; }
                                }
                                else if (outcome.Kind == BatchExecResultKind.Busy)
                                {
                                    string key = GetTotemUploadStateKey(entry);
                                    EnqueuePendingBatchCommand(key, cmdForTarget);
                                    lock (outcomeLock) { busyCount++; }
                                }
                                else
                                {
                                    lock (outcomeLock) { errorCount++; }
                                }
                            }
                            finally
                            {
                                sem.Release();
                            }
                        }));
                    }
                    await Task.WhenAll(tasks.ToArray());
                }

                if (_isClosing) return;
                RefreshTotemsPlaylist();

                string summary = busyCount > 0
                    ? string.Format("Comando '{0}': {1} enviado(s), {2} ocupado(s) (adicionado à fila pendente), {3} erro(s).", label, sentCount, busyCount, errorCount)
                    : string.Format("Comando '{0}': {1} enviado(s), 0 ocupado(s), {2} erro(s).", label, sentCount, errorCount);
                ShowInlineAlert(summary, busyCount > 0 || errorCount > 0, busyCount == 0 && errorCount == 0);
            }
            finally
            {
                _isRunningBatchCommand = false;
                if (!_isClosing)
                {
                    UpdateBatchCommandBar();
                }
            }
        }

        private void TriggerDrainPendingBatchCommands(SavedTotemEntry entry)
        {
            if (_isClosing || entry == null) return;
            string key = GetTotemUploadStateKey(entry);
            if (string.IsNullOrEmpty(key)) return;

            lock (_pendingBatchLock)
            {
                PruneExpiredPendingBatchCommandsLocked(key);
                System.Collections.Generic.List<PendingBatchCommand> list;
                if (!_pendingBatchCommands.TryGetValue(key, out list) || list == null || list.Count == 0)
                {
                    return;
                }
                if (_drainingPendingBatchKeys.Contains(key))
                {
                    return;
                }
                _drainingPendingBatchKeys.Add(key);
            }

            Task.Run(() => DrainPendingBatchCommandsWorker(entry, key));
        }

        private void DrainPendingBatchCommandsWorker(SavedTotemEntry entry, string key)
        {
            var succeeded = new System.Collections.Generic.List<PendingBatchCommand>();
            string displayName = !string.IsNullOrEmpty(entry.TotemName) ? entry.TotemName : entry.LastKnownIp;
            SyncApiClient tempClient = null;
            try
            {
                var pending = GetPendingBatchCommandsSnapshot(key);
                if (pending.Count == 0 || _isClosing) return;

                string activeId = _config != null ? _config.PairedTotemId : string.Empty;
                string activeIp = _config != null ? _config.LastKnownIp : string.Empty;
                int activePort = _config != null ? _config.HttpPort : AppInfo.DefaultHttpPort;
                string clientName = _config != null ? _config.ClientName : "Usuario";
                var activeApi = _api;
                bool useActiveApi = _lastConnectedState &&
                                    !_isObserverMode &&
                                    activeApi != null &&
                                    activeApi.HasValidSession &&
                                    IsSameTotemEntry(entry, activeId, activeIp, activePort);

                SyncApiClient clientToUse;
                if (useActiveApi)
                {
                    clientToUse = activeApi;
                }
                else
                {
                    var tempCfg = new ClientConfig
                    {
                        PairedTotemId = entry.TotemId,
                        PairedTotemName = entry.TotemName,
                        LastKnownIp = entry.LastKnownIp,
                        HttpPort = entry.HttpPort > 0 ? entry.HttpPort : AppInfo.DefaultHttpPort,
                        AuthToken = entry.AuthToken,
                        ServerProofKey = entry.ServerProofKey,
                        CertFingerprint = entry.CertFingerprint,
                        ClientName = clientName
                    };
                    tempClient = new SyncApiClient(tempCfg);
                    bool isReadOnly = false;
                    string activeOp = null;
                    string sessErr = null;
                    if (!tempClient.AcquireSession(out isReadOnly, out activeOp, out sessErr) || isReadOnly)
                    {
                        return;
                    }
                    clientToUse = tempClient;
                }

                for (int i = 0; i < pending.Count; i++)
                {
                    if (_isClosing) break;
                    var cmd = pending[i];
                    string cmdErr = null;
                    if (ExecuteSingleCommandOnApi(clientToUse, cmd, out cmdErr))
                    {
                        succeeded.Add(cmd);
                    }
                    else if (IsBusyOrLockedError(clientToUse, false, cmdErr))
                    {
                        break;
                    }
                }

                if (succeeded.Count > 0)
                {
                    lock (_pendingBatchLock)
                    {
                        System.Collections.Generic.List<PendingBatchCommand> currentList;
                        if (_pendingBatchCommands.TryGetValue(key, out currentList) && currentList != null)
                        {
                            for (int i = 0; i < succeeded.Count; i++)
                            {
                                currentList.Remove(succeeded[i]);
                            }
                            if (currentList.Count == 0)
                            {
                                _pendingBatchCommands.Remove(key);
                            }
                        }
                    }
                }
            }
            catch { }
            finally
            {
                if (tempClient != null)
                {
                    try { tempClient.ReleaseSession(); } catch { }
                }
                lock (_pendingBatchLock)
                {
                    _drainingPendingBatchKeys.Remove(key);
                }
            }

            if (succeeded.Count > 0 && !_isClosing)
            {
                try
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_isClosing) return;
                        RefreshTotemsPlaylist();
                        ShowInlineAlert(
                            string.Format("Fila pendente executada em \"{0}\": {1} comando(s) enviado(s).", displayName, succeeded.Count),
                            false,
                            true);
                    }));
                }
                catch { }
            }
        }

        private void SetConnectionState(bool connected, string statusText)
        {
            bool wasConnected = _lastConnectedState;
            _lastConnectedState = connected;
            _lastConnectionText = statusText;
            if (!wasConnected && connected)
            {
                if (_config != null && _config.NotifySound)
                {
                    ChimePlayer.Play(ChimeKind.Connected);
                }
            }
            else if (wasConnected && !connected)
            {
                if (statusText == "Conexão perdida" || statusText == "Falha de comunicação" || statusText == "Player offline" || statusText == "Falha de conexão")
                {
                    if (_config != null && _config.NotifyConnectionLost && _config.NotifySound)
                    {
                        ChimePlayer.Play(ChimeKind.Alert);
                    }
                }
                else if (statusText == "Desconectado")
                {
                    if (_config != null && _config.NotifySound)
                    {
                        ChimePlayer.Play(ChimeKind.Disconnected);
                    }
                }
            }
            if (connected && _config != null && _config.SavedTotems != null && _config.SavedTotems.Count > 1)
            {
                int activeIndex = _config.SavedTotems.FindIndex(e => IsSameTotemEntry(e, _config.PairedTotemId, _config.LastKnownIp, _config.HttpPort));
                if (activeIndex > 0)
                {
                    var activeEntry = _config.SavedTotems[activeIndex];
                    _config.SavedTotems.RemoveAt(activeIndex);
                    _config.SavedTotems.Insert(0, activeEntry);
                    _config.Save();
                }
            }
            UpdateTotemTitleDisplay();

            if (_statusBadge != null)
            {
                if (connected)
                {
                    _statusBadge.Visibility = Visibility.Visible;
                    Color bg = _isObserverMode ? Theme.WarningTint : Theme.SuccessTint;
                    Color fg = _isObserverMode ? Theme.Warning : Theme.Success;
                    UiStyles.UpdateStatusBadge(_statusBadge, bg, fg, fg, statusText);
                    _statusBadge.ToolTip = statusText;
                }
                else
                {
                    _statusBadge.Visibility = Visibility.Collapsed;
                    if (_remoteUpdateBanner != null && !_isSelfUpdatingRemote) _remoteUpdateBanner.Visibility = Visibility.Collapsed;
                    if (_playbackUiTimer != null && _playbackUiTimer.IsEnabled) _playbackUiTimer.Stop();
                    _syncedPositionSeconds = 0;
                    _syncedDurationSeconds = 0;
                    if (_pbPlayback != null)
                    {
                        _pbPlayback.Value = 0;
                        _pbPlayback.Visibility = Visibility.Hidden;
                    }
                    UpdateSessionInfoFooter(0, 0, null, 0, 0, 0);
                }
            }

            ApplyControlPermissions();
        }

        public void ShowOfflineBanner(bool show, string message = null)
        {
            _offlineBannerShown = show;
            if (!string.IsNullOrEmpty(message)) _offlineMessage = message;

            if (_offlineBanner != null) _offlineBanner.Visibility = Visibility.Collapsed;
            if (_inlineOfflineStatusPanel != null) _inlineOfflineStatusPanel.Visibility = Visibility.Collapsed;
            if (_lblTotemSubtitle != null) _lblTotemSubtitle.Visibility = Visibility.Visible;
            if (_autoReconnectWindowStartUtc.HasValue)
            {
                UpdateAutoReconnectCountdownText();
                return;
            }
            else if (!string.IsNullOrEmpty(message) && _lblOfflineBannerText != null)
            {
                _lblOfflineBannerText.Text = message;
            }
            RefreshFooterNotification();
        }

        public void ShowObserverBanner(bool show, string message = null)
        {
            _observerBannerActive = show;
            if (!string.IsNullOrEmpty(message)) _observerMessage = message;
            if (_observerBanner != null) _observerBanner.Visibility = Visibility.Collapsed;
            RefreshFooterNotification();
        }

        private void OnRemoteWindowKeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.None) return;
            if (_settingsView != null && _settingsView.Visibility == Visibility.Visible) return;

            var focused = Keyboard.FocusedElement as DependencyObject;
            if (focused is TextBox || focused is PasswordBox || focused is ComboBox || focused is Slider)
            {
                return;
            }

            if (e.Key == Key.Left)
            {
                if (_btnPrev != null && _btnPrev.IsEnabled)
                {
                    e.Handled = true;
                    _btnPrev.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
            }
            else if (e.Key == Key.Right)
            {
                if (_btnNext != null && _btnNext.IsEnabled)
                {
                    e.Handled = true;
                    _btnNext.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
            }
            else if (e.Key == Key.Space)
            {
                if (_btnPlayPause != null && _btnPlayPause.IsEnabled)
                {
                    e.Handled = true;
                    _btnPlayPause.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
            }
        }

        private void ShowHelpDialog()
        {
            var dlg = new Window
            {
                Title = "Ajuda — VideoKioskSync Remote",
                Width = 540,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Background = Theme.WindowBg,
                Foreground = Theme.TextPrimary,
                Icon = UiStyles.GetAppIcon()
            };
            UiStyles.ApplyNotionWindowDefaults(dlg);

            var root = new StackPanel { Margin = new Thickness(20) };

            root.Children.Add(new TextBlock
            {
                Text = "Atalhos no Remote",
                FontSize = 14.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 0, 0, 4)
            });
            root.Children.Add(new TextBlock
            {
                Text = "No Remote funcionam apenas os atalhos de controle de reprodução (quando nenhum campo de texto estiver em foco):",
                FontSize = 12,
                Foreground = Theme.TextMutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });

            var remoteCard = UiStyles.CreateCard(new Thickness(12, 10, 12, 10), 8);
            remoteCard.Margin = new Thickness(0, 0, 0, 14);
            var remoteList = new StackPanel();
            var remoteItems = new[]
            {
                new[] { "←", "Retroceder (mídia anterior)" },
                new[] { "→", "Avançar (próxima mídia)" },
                new[] { "Espaço", "Play / Pause" }
            };
            AddShortcutRows(remoteList, remoteItems, 95);
            remoteCard.Child = remoteList;
            root.Children.Add(remoteCard);

            root.Children.Add(new TextBlock
            {
                Text = "Atalhos Diretamente no Player (TV / Totem)",
                FontSize = 14.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 0, 0, 4)
            });
            root.Children.Add(new TextBlock
            {
                Text = "Para consultar o PIN sem pausar a reprodução ou operar o Player localmente:",
                FontSize = 12,
                Foreground = Theme.TextMutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });

            var playerCard = UiStyles.CreateCard(new Thickness(12, 10, 12, 10), 8);
            playerCard.Margin = new Thickness(0, 0, 0, 12);
            var playerList = new StackPanel();
            var playerItems = new[]
            {
                new[] { "← / →", "Mídia anterior / Próxima mídia" },
                new[] { "↑ (Seta Cima)", "Exibir barra de controles na tela por 3s" },
                new[] { "↓ (Seta Baixo)", "Exibir PIN de pareamento por 10s (sem pausar)" },
                new[] { "Enter", "1x: PIN 15s · 2x seguidas: 30s · 1x com card aberto: fecha" },
                new[] { "Espaço", "Play / Pause" },
                new[] { "M / R / F11 / Esc", "Mudo / Girar 90° / Janela ou Tela Cheia / Sair" }
            };
            AddShortcutRows(playerList, playerItems, 145);
            playerCard.Child = playerList;
            root.Children.Add(playerCard);

            var btnClose = UiStyles.CreatePrimaryButton("Entendi", 32, null);
            btnClose.HorizontalAlignment = HorizontalAlignment.Right;
            btnClose.MinWidth = 96;
            btnClose.IsDefault = true;
            btnClose.IsCancel = true;
            btnClose.Click += (s, e) => dlg.Close();
            root.Children.Add(btnClose);

            UiStyles.ApplyNotionChrome(dlg, "Ajuda — VideoKioskSync Remote", root, false, false);
            dlg.ShowDialog();
        }

        private static void AddShortcutRows(StackPanel host, string[][] items, double keyColWidth)
        {
            for (int i = 0; i < items.Length; i++)
            {
                var row = new Grid { Margin = new Thickness(0, i == 0 ? 0 : 6, 0, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(keyColWidth) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var keyBadge = new Border
                {
                    Background = Theme.NeutralBrush(),
                    BorderBrush = Theme.BorderBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(6, 2, 6, 2),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Child = new TextBlock
                    {
                        Text = items[i][0],
                        FontSize = 11.5,
                        FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Theme.TextPrimary
                    }
                };
                Grid.SetColumn(keyBadge, 0);
                row.Children.Add(keyBadge);

                var desc = new TextBlock
                {
                    Text = items[i][1],
                    FontSize = 12,
                    Foreground = Theme.TextPrimary,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextWrapping = TextWrapping.Wrap
                };
                Grid.SetColumn(desc, 1);
                row.Children.Add(desc);

                host.Children.Add(row);
            }
        }
    }

    public class PromptDialog : Window
    {
        public string ResultText { get; private set; }

        public PromptDialog(string title, string prompt, string defaultValue = "", bool isPassword = false)
        {
            Title = title;
            Width = 440;
            MinHeight = 185;
            MaxHeight = 320;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ResizeMode = ResizeMode.NoResize;
            UiStyles.ApplyNotionWindowDefaults(this);
            Background = Theme.WindowBg;
            Foreground = Theme.TextPrimary;
            Icon = UiStyles.GetAppIcon();

            var grid = new Grid { Margin = new Thickness(20, 16, 20, 16) };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var lbl = new TextBlock
            {
                Text = prompt,
                FontSize = 12.5,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 0, 0, 10),
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetRow(lbl, 0);
            grid.Children.Add(lbl);

            TextBox txt = null;
            PasswordBox pwd = null;
            if (isPassword)
            {
                pwd = new PasswordBox
                {
                    Height = 32,
                    Style = UiStyles.CreateModernPasswordBoxStyle(),
                    Margin = new Thickness(0, 0, 0, 14)
                };
                Grid.SetRow(pwd, 1);
                grid.Children.Add(pwd);
            }
            else
            {
                txt = new TextBox
                {
                    Text = defaultValue,
                    Height = 32,
                    Style = UiStyles.CreateModernTextBoxStyle(),
                    Margin = new Thickness(0, 0, 0, 14)
                };
                Grid.SetRow(txt, 1);
                grid.Children.Add(txt);
            }

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var btnCancel = UiStyles.CreateGhostButton("Cancelar", 30);
            btnCancel.Width = 90;
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.IsCancel = true;
            btnCancel.Click += (s, e) => { DialogResult = false; Close(); };
            btns.Children.Add(btnCancel);

            var btnOk = UiStyles.CreatePrimaryButton("Salvar", 30, UiStyles.IconSave);
            btnOk.Width = 98;
            btnOk.IsDefault = true;
            Action submit = () =>
            {
                ResultText = isPassword ? (pwd.Password ?? string.Empty).Trim() : (txt.Text ?? string.Empty).Trim();
                DialogResult = true;
                Close();
            };
            btnOk.Click += (s, e) => submit();
            if (isPassword)
            {
                pwd.KeyDown += (s, e) => { if (e.Key == Key.Enter) submit(); };
            }
            else
            {
                txt.KeyDown += (s, e) => { if (e.Key == Key.Enter) submit(); };
            }
            btns.Children.Add(btnOk);

            Grid.SetRow(btns, 2);
            grid.Children.Add(btns);

            UiStyles.ApplyNotionChrome(this, Title, grid, false, false);
            Loaded += (s, e) =>
            {
                if (isPassword)
                {
                    pwd.Focus();
                }
                else
                {
                    txt.Focus();
                    txt.SelectAll();
                }
            };
        }
    }
}
