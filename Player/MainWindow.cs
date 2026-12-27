using System;
using System.Globalization;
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

namespace VideoKioskSync {
    public class MainWindow : Window {
        private const string EmptyPathText = "Nenhum arquivo selecionado";

        private readonly SyncConfig _config;
        private readonly PlaylistManager _playlist;
        private readonly PairingService _pairingService;
        private readonly SessionManager _sessionManager;
        private KioskPlayerWindow _kioskWindow;
        private Window _previewWindow;
        private string _previewFilePath;
        private bool _isClosing;
        private bool _forceExit;
        private bool _trayBalloonShown;
        private System.Windows.Forms.NotifyIcon _trayIcon;
        private System.Drawing.Icon _trayAppIcon;
        private bool _suppressListSelection;
        private System.Windows.Interop.HwndSource _hwndSource;

        // UI Controls - Header
        private Button _btnTitleMax;
        private TextBlock _lblHeaderPlayerTitle;
        private TextBlock _lblHeaderHostInfo;
        private Button _btnQuickAlert;
        private Button _btnStandbyToggle;
        private bool? _lastStandbyOpenState;
        private DateTime _lastScheduledAlertPollUtc = DateTime.MinValue;
        private string _preferredSelectedFilePath;

        // UI Controls - Conexão e Sessão
        private TextBlock _lblTrustedDevicesCount;
        private TextBlock _txtCurrentPin;
        private Button _btnCopyPin;
        private DispatcherTimer _copyPinTimer;
        private Border _sessionBadge;
        private string _lastSessionBadgeKey;
        private Button _btnUnlockSession;
        private Button _btnUnpairActive;
        private Button _btnClearAllPaired;
        private ListBox _lstRecentConnections;
        private TextBlock _lblRecentConnectionsCount;
        private string _lastRecentConnectionsSignature;

        // UI Controls - Arquivo e Playlist
        private TextBlock _txtSelectedPath;
        private TextBlock _lblFolderStats;
        private ListBox _lstVideos;
        private Border _playlistPagerBar;
        private Button _btnPagePrev;
        private Button _btnPageNext;
        private TextBlock _lblPageInfo;
        private int _currentPage = 0;
        private int _playlistPageSize = 5;
        private const int MinPlaylistPageSize = 5;
        private const int PlaylistVisibleRows = 5;
        private const double PlaylistRowHeight = 32.0;
        private Button _btnCtrlPrev;
        private Button _btnCtrlPlayPause;
        private Button _btnCtrlStop;
        private Button _btnCtrlNext;
        private Button _btnCtrlMute;
        private RadioButton _radCtrlLoopPlaylist;
        private RadioButton _radCtrlLoopSingle;

        // UI Controls - Monitor / Exibição no Totem
        private Border _badgeMonitorStatus;
        private string _lastMonitorBadgeState;
        private string _lastVerifiedActivePath;
        private bool _lastVerifiedActiveExists;
        private TextBlock _lblMonitorFileName;
        private TextBlock _lblTimeProgress;
        private Border _progressTrack;
        private Border _progressFill;
        private TextBlock _lblFooterDisplay;
        private Button _btnSettings;
        private Button _btnFooterFirewallPending;
        private bool _isFirewallPending;
        private UpdateFooterBadge _updateFooterBadge;
        private UpdateManager _updateManager;
        private DispatcherTimer _monitorTimer;
        private string _notifiedOnlineVersion = string.Empty;
        private DateTime? _lastOffHoursInstallAttemptDate;
        private DateTime _lastOffHoursPollUtc = DateTime.MinValue;

        // UI Controls - Configurações (Inicialização)
        private Border _badgeShell;
        private RadioButton _radModeOff;
        private RadioButton _radModeKiosk;
        private RadioButton _radModeDesktop;
        private Button _btnInfo;
        private TextBlock _lblStartupModeDesc;
        private ComboBox _cmbTargetDisplay;
        private bool _suppressDisplaySelection;

        private bool _applyingMode;

        // UI Controls - Barra de Status de Transferência (Recebimento de Mídia)
        private StackPanel _uploadTransferBar;
        private ProgressBar _pbIncomingTransfer;
        private TextBlock _lblIncomingTransfer;
        private Button _btnStopIncomingTransfer;
        private DispatcherTimer _incomingTransferHideTimer;

        public event Action CancelIncomingUploadRequested;

        public KioskPlayerWindow KioskWindow {
            get { return _kioskWindow; }
        }

        public MainWindow(
            SyncConfig config,
            PlaylistManager playlist,
            PairingService pairingService,
            SessionManager sessionManager,
            KioskPlayerWindow existingKiosk = null)
        {
            _config = config;
            _playlist = playlist != null ? playlist : new PlaylistManager();
            _pairingService = pairingService;
            _sessionManager = sessionManager;
            _kioskWindow = existingKiosk;

            Theme.Apply(_config.Theme);

            InitializeWindow();
            SourceInitialized += OnMainWindowSourceInitialized;
            Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = UiStyles.CreateDarkScrollBarStyle();

            _playlist.PlaylistRefreshed += OnPlaylistRefreshed;
            _pairingService.PinChanged += OnPinChanged;
            _sessionManager.SessionStateChanged += OnSessionStateChanged;

            if (_kioskWindow != null) {
                AttachKioskWindow(_kioskWindow);
            }

            LoadInitialData();
        }

        private void InitializeWindow() {
            Title = AppInfo.PlayerTitle;
            Width = 960;
            Height = 640;
            MinWidth = 880;
            MinHeight = 580;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            AllowsTransparency = false;
            WindowChrome.SetWindowChrome(this, new WindowChrome {
                CaptionHeight = 32,
                ResizeBorderThickness = new Thickness(6),
                GlassFrameThickness = new Thickness(0),
                CornerRadius = new CornerRadius(8),
                UseAeroCaptionButtons = false
            });
            UiStyles.ApplyNotionWindowDefaults(this);
            Background = Theme.WindowBg;
            Foreground = Theme.TextPrimary;
            Icon = UiStyles.GetAppIcon();
            Opacity = 1;

            Loaded += (s, e) => {
                UpdateFooterDisplayResolution();
                StartInternetUpdateMonitor();
                CheckPlayerFirewallPendingAsync();
            };
            StateChanged += (s, e) => {
                if (_btnTitleMax != null) {
                    UiStyles.UpdateChromeCaptionIcon(
                        _btnTitleMax,
                        WindowState == WindowState.Maximized ? UiStyles.CaptionKind.Restore : UiStyles.CaptionKind.Maximize);
                }
            };
            PreviewKeyDown += (s, e) => {
                if (e.Key == Key.Escape) {
                    e.Handled = true;
                    if (_kioskWindow != null && !_kioskWindow.IsClosingOrClosed && _kioskWindow.IsLoaded) {
                        _kioskWindow.Close();
                    } else {
                        OpenKioskStandby();
                    }
                }
            };

            BuildContent();
            InitializeTrayIcon();

            _monitorTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _monitorTimer.Tick += (s, e) => {
                RefreshMonitorDisplay();
                RefreshSessionBadge();
                PollScheduledAlertsFromMain();
                CheckOffHoursAutoInstall();
            };
            _monitorTimer.Start();

            Closing += (s, e) => {
                if (!_forceExit && !Dispatcher.HasShutdownStarted) {
                    e.Cancel = true;
                    ShowInTaskbar = false;
                    Hide();
                    if (!_trayBalloonShown && _trayIcon != null) {
                        _trayBalloonShown = true;
                        try {
                            _trayIcon.ShowBalloonTip(
                                3000,
                                "VideoKioskSync Player",
                                "O Player continua ativo na bandeja do sistema.",
                                System.Windows.Forms.ToolTipIcon.Info);
                        } catch { }
                    }
                    return;
                }

                _isClosing = true;
                if (_previewWindow != null) {
                    try { _previewWindow.Close(); } catch { }
                    _previewWindow = null;
                    _previewFilePath = null;
                }
                if (_kioskWindow != null) {
                    var kw = _kioskWindow;
                    _kioskWindow = null;
                    App.SetKioskWindow(null);
                    try { kw.Close(); } catch { }
                }
            };

            Closed += (s, e) => {
                _isClosing = true;
                DisposeTrayIcon();
                if (_monitorTimer != null) _monitorTimer.Stop();
                if (_updateManager != null) {
                    _updateManager.Dispose();
                    _updateManager = null;
                }
                if (_incomingTransferHideTimer != null) _incomingTransferHideTimer.Stop();
                if (_copyPinTimer != null) _copyPinTimer.Stop();
                if (_hwndSource != null) {
                    try { _hwndSource.RemoveHook(WndProc); } catch { }
                    _hwndSource = null;
                }
                _playlist.PlaylistRefreshed -= OnPlaylistRefreshed;
                _pairingService.PinChanged -= OnPinChanged;
                _sessionManager.SessionStateChanged -= OnSessionStateChanged;
                if (_kioskWindow != null) {
                    var kw = _kioskWindow;
                    _kioskWindow = null;
                    App.SetKioskWindow(null);
                    try { kw.Close(); } catch { }
                }
                StartupEngine.EnsureExplorerRunning();
            };
        }

        private void InitializeTrayIcon() {
            try {
                try {
                    string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                    if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath)) {
                        _trayAppIcon = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
                    }
                } catch { }

                var menu = new System.Windows.Forms.ContextMenuStrip();
                var openItem = new System.Windows.Forms.ToolStripMenuItem("Abrir Painel VKS Player");
                openItem.Font = new System.Drawing.Font(openItem.Font, System.Drawing.FontStyle.Bold);
                openItem.Click += (s, e) => RestoreFromTray();
                menu.Items.Add(openItem);

                var standbyItem = new System.Windows.Forms.ToolStripMenuItem("Modo de Espera (Tela Cheia)");
                standbyItem.Click += (s, e) => Dispatcher.BeginInvoke(new Action(() => OpenStandbyWindowFromTray()));
                menu.Items.Add(standbyItem);

                menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());

                var exitItem = new System.Windows.Forms.ToolStripMenuItem("Encerrar VKS Player");
                exitItem.Click += (s, e) => RequestForceExit();
                menu.Items.Add(exitItem);

                _trayIcon = new System.Windows.Forms.NotifyIcon {
                    Icon = _trayAppIcon ?? System.Drawing.SystemIcons.Application,
                    Text = "VideoKioskSync Player",
                    ContextMenuStrip = menu,
                    Visible = true
                };
                _trayIcon.DoubleClick += (s, e) => RestoreFromTray();
                _trayIcon.MouseClick += (s, e) => {
                    if (e.Button == System.Windows.Forms.MouseButtons.Left) {
                        RestoreFromTray();
                    }
                };
            } catch { }
        }

        private void DisposeTrayIcon() {
            if (_trayIcon != null) {
                try { _trayIcon.Visible = false; } catch { }
                try {
                    if (_trayIcon.ContextMenuStrip != null) {
                        _trayIcon.ContextMenuStrip.Dispose();
                    }
                } catch { }
                try { _trayIcon.Dispose(); } catch { }
                _trayIcon = null;
            }
            if (_trayAppIcon != null) {
                try { _trayAppIcon.Dispose(); } catch { }
                _trayAppIcon = null;
            }
        }

        public void RestoreFromTray() {
            if (_isClosing || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(RestoreFromTray));
                return;
            }
            if (_isClosing) return;
            ShowInTaskbar = true;
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
        }

        public void HideToTraySilently() {
            if (_isClosing || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(HideToTraySilently));
                return;
            }
            if (_isClosing) return;
            ShowInTaskbar = false;
            Hide();
        }

        public void RequestForceExit() {
            _forceExit = true;
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(RequestForceExit));
                return;
            }
            Close();
        }

        private void OpenStandbyWindowFromTray() {
            if (_isClosing) return;
            OpenKioskStandby();
        }

        private void BuildContent() {
            _lastMonitorBadgeState = null;
            _lastSessionBadgeKey = null;
            Background = Theme.WindowBg;
            Foreground = Theme.TextPrimary;

            var outerBorder = new Border {
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                Background = Theme.WindowBg
            };

            var rootGrid = new Grid();
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Custom Notion TitleBar
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 1: Header
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 2: Workspace (2 columns)
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 3: Footer

            // 0. TITLE BAR
            var titleBar = BuildTitleBar();
            Grid.SetRow(titleBar, 0);
            rootGrid.Children.Add(titleBar);

            // 1. HEADER
            var header = BuildHeader();
            Grid.SetRow(header, 1);
            rootGrid.Children.Add(header);

            // 1. TWO-COLUMN WORKSPACE (Left: Monitor + Inicialização + Arquivos na Pasta, Right: Conexão Remota + Últimas Conexões)
            var contentGrid = new Grid { Margin = new Thickness(14, 10, 14, 10), VerticalAlignment = VerticalAlignment.Stretch };
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.22, GridUnitType.Star) });
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star), MinWidth = 340 });

            // Right Column (now on Left): Monitor (top) + Inicialização (meio) + Arquivos na Pasta (bottom, restante)
            var rightGrid = new Grid { VerticalAlignment = VerticalAlignment.Stretch };
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var monitorCard = BuildMonitorCard();
            Grid.SetRow(monitorCard, 0);
            rightGrid.Children.Add(monitorCard);

            var configCard = BuildConfigCard();
            Grid.SetRow(configCard, 2);
            rightGrid.Children.Add(configCard);

            var mediaCard = BuildMediaPanel();
            mediaCard.VerticalAlignment = VerticalAlignment.Stretch;
            Grid.SetRow(mediaCard, 4);
            rightGrid.Children.Add(mediaCard);

            Grid.SetColumn(rightGrid, 0);
            contentGrid.Children.Add(rightGrid);

            // Left Column (now on Right): Conexão Remota (top, Auto) + Últimas Conexões Recebidas (bottom, restante)
            var leftGrid = new Grid { VerticalAlignment = VerticalAlignment.Stretch };
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var syncCard = BuildRemoteConnectionCard();
            syncCard.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetRow(syncCard, 0);
            leftGrid.Children.Add(syncCard);

            var recentConnectionsCard = BuildRecentConnectionsCard();
            recentConnectionsCard.VerticalAlignment = VerticalAlignment.Stretch;
            Grid.SetRow(recentConnectionsCard, 2);
            leftGrid.Children.Add(recentConnectionsCard);

            Grid.SetColumn(leftGrid, 2);
            contentGrid.Children.Add(leftGrid);

            Grid.SetRow(contentGrid, 2);
            rootGrid.Children.Add(contentGrid);

            // 3. FOOTER
            var footer = BuildFooter();
            Grid.SetRow(footer, 3);
            rootGrid.Children.Add(footer);

            outerBorder.Child = rootGrid;
            Content = outerBorder;

            SyncStartupModeUi();
            RefreshPlaylistUI();
            RefreshRecentConnectionsUI(true);
            RestoreVisualState();
            RefreshMonitorDisplay();
        }

        private FrameworkElement BuildTitleBar() {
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
            _btnTitleMax = UiStyles.CreateChromeCaptionButton(
                WindowState == WindowState.Maximized ? UiStyles.CaptionKind.Restore : UiStyles.CaptionKind.Maximize,
                false,
                () => {
                    WindowState = (WindowState == WindowState.Maximized) ? WindowState.Normal : WindowState.Maximized;
                });
            _btnTitleMax.ToolTip = "Maximizar / Restaurar";
            var btnClose = UiStyles.CreateChromeCaptionButton(UiStyles.CaptionKind.Close, true, () => Close());
            btnClose.ToolTip = "Fechar";

            captionStack.Children.Add(btnMin);
            captionStack.Children.Add(_btnTitleMax);
            captionStack.Children.Add(btnClose);
            dock.Children.Add(captionStack);

            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(new TextBlock {
                Text = AppInfo.PlayerTitle,
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
            dock.Children.Add(left);

            bar.Child = dock;
            return bar;
        }

        private FrameworkElement BuildHeader() {
            var headerBorder = new Border {
                Background = Theme.CardBg,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(16, 8, 16, 8)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Left: Icon + Totem Name + Subtitle (matching Remote screenshot hierarchy)
            var leftHeader = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var iconBox = new Border {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Theme.SuccessTint),
                BorderBrush = new SolidColorBrush(Color.FromArgb(90, Theme.Success.R, Theme.Success.G, Theme.Success.B)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            iconBox.Child = UiStyles.CreateVectorIcon(UiStyles.IconMonitor, Theme.SuccessBrush, 16, 1.85, false);
            leftHeader.Children.Add(iconBox);

            string totemDisplay = !string.IsNullOrEmpty(_config.TotemName) ? _config.TotemName : "KIOSK TELA1";
            var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };

            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _lblHeaderPlayerTitle = new TextBlock {
                Text = "VKS Player : " + totemDisplay,
                FontSize = 15.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            titleRow.Children.Add(_lblHeaderPlayerTitle);

            var btnEditPlayerName = UiStyles.CreateIconOnlyButton(UiStyles.IconEdit, "Editar nome do Player", 22, false, 12);
            btnEditPlayerName.Margin = new Thickness(6, 0, 0, 0);
            btnEditPlayerName.VerticalAlignment = VerticalAlignment.Center;
            btnEditPlayerName.Click += (s, e) => OnEditPlayerNameClick();
            titleRow.Children.Add(btnEditPlayerName);

            titleStack.Children.Add(titleRow);
            _lblHeaderHostInfo = new TextBlock {
                Text = string.Format("IP: {0}:{1} · Host: {2}", AppInfo.GetLocalLanIpAddress(), _config.EffectiveHttpPort, Environment.MachineName),
                FontSize = 11.5,
                Foreground = Theme.TextSecondaryBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1, 0, 0),
                ToolTip = "Endereço IP, porta HTTP e hostname deste VKS Player na rede local"
            };
            titleStack.Children.Add(_lblHeaderHostInfo);
            leftHeader.Children.Add(titleStack);

            Grid.SetColumn(leftHeader, 0);
            grid.Children.Add(leftHeader);

            // Right: Aviso Rápido + Primary CTA (Tela Cheia) + Theme + Port Settings
            var rightHeader = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            _btnQuickAlert = UiStyles.CreateGhostButton("Central de Avisos", 30, UiStyles.IconBell);
            _btnQuickAlert.FontSize = 11.5;
            _btnQuickAlert.Padding = new Thickness(10, 0, 10, 0);
            _btnQuickAlert.Margin = new Thickness(0, 0, 6, 0);
            _btnQuickAlert.ToolTip = "Enviar avisos, gerenciar fila e agendamentos locais no Player";
            _btnQuickAlert.Click += (s, e) => LocalAlertCenterWindow.Show(this, () => _kioskWindow, _config != null ? _config.TotemName : "VKS Player", null);
            rightHeader.Children.Add(_btnQuickAlert);

            _cmbTargetDisplay = new ComboBox {
                Width = 175,
                Height = 30,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Style = UiStyles.CreateModernComboBoxStyle(),
                ToolTip = "Monitor alvo para exibição em tela cheia (Kiosk)"
            };
            PopulateTargetDisplayCombo();
            _cmbTargetDisplay.DropDownOpened += (s, e) => PopulateTargetDisplayCombo();
            _cmbTargetDisplay.SelectionChanged += (s, e) => {
                if (_suppressDisplaySelection) return;
                var item = _cmbTargetDisplay.SelectedItem as ComboBoxItem;
                if (item != null && item.Tag is int) {
                    int idx = (int)item.Tag;
                    _config.TargetDisplayIndex = idx;
                    _config.Save();
                    AuditLogger.Log("CONFIG_DISPLAY", "Local", null, "TargetDisplayIndex=" + idx);
                    if (_kioskWindow != null && !_kioskWindow.IsClosingOrClosed) {
                        _kioskWindow.ApplyTargetDisplay(idx);
                        PositionControlWindowOppositeKioskIfMultiMonitor();
                    }
                    UpdateFooterDisplayResolution();
                }
            };
            rightHeader.Children.Add(_cmbTargetDisplay);

            _btnStandbyToggle = UiStyles.CreateDeepBlueButton("Modo de Espera", 30, UiStyles.IconMonitor);
            _btnStandbyToggle.MinWidth = 132;
            _btnStandbyToggle.FontSize = 11.5;
            _btnStandbyToggle.Padding = new Thickness(12, 0, 12, 0);
            _btnStandbyToggle.Margin = new Thickness(0, 0, 8, 0);
            _btnStandbyToggle.Click += (s, e) => {
                if (_kioskWindow != null && _kioskWindow.IsLoaded) {
                    _kioskWindow.Close();
                } else {
                    OpenKioskStandby();
                }
            };
            _lastStandbyOpenState = null;
            UpdateStandbyToggleButton(_kioskWindow != null && _kioskWindow.IsLoaded);
            rightHeader.Children.Add(_btnStandbyToggle);

            var btnTheme = new Button {
                Content = UiStyles.CreateVectorIcon(Theme.IsDark ? UiStyles.IconSun : UiStyles.IconMoon, Theme.TextPrimary, 14, 1.75, false),
                Width = 30,
                Height = 30,
                Margin = new Thickness(0, 0, 6, 0),
                ToolTip = Theme.IsDark ? "Alternar para Tema Claro" : "Alternar para Tema Escuro",
                Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 6, new Thickness(0), Theme.Border)
            };
            btnTheme.Click += (s, e) => {
                Theme.Toggle();
                _config.Theme = Theme.IsDark ? ThemeKind.Dark : ThemeKind.Light;
                _config.Save();
                BuildContent();
            };
            rightHeader.Children.Add(btnTheme);

            _btnSettings = new Button {
                Content = BuildSettingsButtonContent(),
                Width = 30,
                Height = 30,
                Margin = new Thickness(0, 0, 6, 0),
                ToolTip = _isFirewallPending
                    ? "Configurações do Player (1 pendência: Firewall do Windows)"
                    : "Configurações do Player (Rede, Atualizações e Sistema)",
                Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 6, new Thickness(0), Theme.Border)
            };
            _btnSettings.Click += (s, e) => ShowSettingsDialog();
            rightHeader.Children.Add(_btnSettings);

            var btnHelp = new Button {
                Content = new TextBlock { Text = "?", FontSize = 14, FontWeight = FontWeights.Bold, Foreground = Theme.TextPrimary },
                Width = 30,
                Height = 30,
                ToolTip = "Ajuda e atalhos do Player (Kiosk)",
                Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 6, new Thickness(0), Theme.Border)
            };
            btnHelp.Click += (s, e) => ShowHelpDialog();
            rightHeader.Children.Add(btnHelp);

            Grid.SetColumn(rightHeader, 1);
            grid.Children.Add(rightHeader);

            headerBorder.Child = grid;
            return headerBorder;
        }

        private Border BuildMonitorCard() {
            var card = UiStyles.CreateHeroCard(new Thickness(14, 10, 14, 10), 8);

            var panel = new StackPanel();

            // 0. Header row + Status Badge
            var titleDock = new DockPanel { Margin = new Thickness(0, 0, 0, 7) };

            _badgeMonitorStatus = UiStyles.CreateStatusBadge("PARADO", Theme.Neutral, Theme.TextMuted, Theme.TextMuted, 10.5, new Thickness(8, 2, 8, 2));
            DockPanel.SetDock(_badgeMonitorStatus, Dock.Right);
            titleDock.Children.Add(_badgeMonitorStatus);

            titleDock.Children.Add(UiStyles.CreateSectionHeader("EM REPRODUÇÃO", UiStyles.IconMonitor, Theme.AccentBrush));
            panel.Children.Add(titleDock);

            // 1. Current Media Box + Inline Time Progress
            var mediaRow = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            mediaRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            mediaRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var mediaBox = new Border {
                Height = 30,
                Background = Theme.InputBg,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 0, 10, 0)
            };

            _lblMonitorFileName = new TextBlock {
                Text = "Nenhuma mídia selecionada",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            mediaBox.Child = _lblMonitorFileName;
            Grid.SetColumn(mediaBox, 0);
            mediaRow.Children.Add(mediaBox);

            _lblTimeProgress = new TextBlock {
                Text = "00:00 / 00:00",
                FontSize = 11.0,
                FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            Grid.SetColumn(_lblTimeProgress, 1);
            mediaRow.Children.Add(_lblTimeProgress);

            panel.Children.Add(mediaRow);

            // 2. Progress bar
            _progressTrack = new Border {
                Height = 5,
                CornerRadius = new CornerRadius(2.5),
                Background = Theme.NeutralBrush(),
                ClipToBounds = true,
                Margin = new Thickness(0, 0, 0, 8)
            };
            _progressFill = new Border {
                Height = 5,
                Width = 0,
                CornerRadius = new CornerRadius(2.5),
                Background = Theme.AccentBrush,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            _progressTrack.Child = _progressFill;
            _progressTrack.SizeChanged += (s, e) => RefreshMonitorDisplay();
            panel.Children.Add(_progressTrack);

            // 3. Transport controls row centered (Prev, Play/Pause circular, Stop, Next, Mute, Fechar Tela Cheia)
            var centerCtrl = new StackPanel {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            _btnCtrlPrev = UiStyles.CreateIconOnlyButton(UiStyles.IconPrev, "Anterior", 34);
            _btnCtrlPrev.Width = 38;
            _btnCtrlPrev.Margin = new Thickness(0, 0, 8, 0);
            _btnCtrlPrev.Click += (s, e) => {
                if (_kioskWindow != null && _kioskWindow.IsLoaded) _kioskWindow.PlayPrevious();
                else StartKioskPlayback();
            };
            centerCtrl.Children.Add(_btnCtrlPrev);

            _btnCtrlPlayPause = new Button {
                Content = UiStyles.CreateVectorIcon(UiStyles.IconPlay, Brushes.White, 16, 1.9, false),
                Width = 42,
                Height = 42,
                ToolTip = "Iniciar exibição em tela cheia / Pausar / Continuar",
                Margin = new Thickness(0, 0, 8, 0),
                Style = UiStyles.CreateModernButtonStyle(
                    Color.FromRgb(0, 90, 158),
                    Color.FromRgb(0, 108, 190),
                    Color.FromRgb(0, 72, 126),
                    Colors.White,
                    21,
                    new Thickness(0))
            };
            _btnCtrlPlayPause.Click += (s, e) => {
                if (_kioskWindow != null && _kioskWindow.IsLoaded) _kioskWindow.TogglePlayPause();
                else StartKioskPlayback();
            };
            centerCtrl.Children.Add(_btnCtrlPlayPause);

            _btnCtrlStop = UiStyles.CreateIconOnlyButton(UiStyles.IconStop, "Parar (Stop)", 34);
            _btnCtrlStop.Width = 38;
            _btnCtrlStop.Margin = new Thickness(0, 0, 8, 0);
            _btnCtrlStop.Click += (s, e) => {
                if (_kioskWindow != null && _kioskWindow.IsLoaded) _kioskWindow.Stop();
            };
            centerCtrl.Children.Add(_btnCtrlStop);

            _btnCtrlNext = UiStyles.CreateIconOnlyButton(UiStyles.IconNext, "Próximo", 34);
            _btnCtrlNext.Width = 38;
            _btnCtrlNext.Margin = new Thickness(0, 0, 8, 0);
            _btnCtrlNext.Click += (s, e) => {
                if (_kioskWindow != null && _kioskWindow.IsLoaded) _kioskWindow.PlayNext();
                else StartKioskPlayback();
            };
            centerCtrl.Children.Add(_btnCtrlNext);

            _btnCtrlMute = new Button {
                Width = 38,
                Height = 34,
                Padding = new Thickness(0),
                Margin = new Thickness(0),
                Focusable = false,
                Content = UiStyles.CreateVectorIcon(
                    _config.Muted ? UiStyles.IconVolumeOff : UiStyles.IconVolumeOn,
                    _config.Muted ? Theme.DangerBrush : Theme.SuccessBrush,
                    15,
                    1.85,
                    false),
                ToolTip = _config.Muted ? "Som desativado (Mudo) — Clique para ativar" : "Som ativo — Clique para silenciar",
                Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 6, new Thickness(0), Theme.Border)
            };
            _btnCtrlMute.Click += (s, e) => SetMuted(!_config.Muted);
            centerCtrl.Children.Add(_btnCtrlMute);

            panel.Children.Add(centerCtrl);
            card.Child = panel;
            return card;
        }

        private Border BuildRemoteConnectionCard() {
            var card = UiStyles.CreateHeroCard(new Thickness(16, 13, 16, 13), 8);

            var scroll = new ScrollViewer {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };

            var stack = new StackPanel();

            // Header bar: Section title
            var topRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };

            var lblSection = UiStyles.CreateSectionHeader("CONEXÃO REMOTA", UiStyles.IconLink, Theme.AccentBrush);
            topRow.Children.Add(lblSection);
            stack.Children.Add(topRow);

            // PIN box compacto: contador de dispositivos confiados + PIN em destaque + Copiar/Novo PIN
            var pinContainer = new Border {
                Background = Theme.PanelAltBrush,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 8)
            };

            var pinOuter = new StackPanel();

            var trustedRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var btnManageTrusted = UiStyles.CreateGhostButton("Gerenciar", 22, UiStyles.IconShield);
            btnManageTrusted.FontSize = 10;
            btnManageTrusted.Padding = new Thickness(7, 1, 7, 1);
            btnManageTrusted.ToolTip = "Visualizar e revogar dispositivos confiados individualmente ou consultar o log de auditoria";
            btnManageTrusted.Click += (s, e) => ShowTrustedClientsAndAuditDialog();
            DockPanel.SetDock(btnManageTrusted, Dock.Right);
            trustedRow.Children.Add(btnManageTrusted);

            var trustedLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var trustedIcon = UiStyles.CreateVectorIcon(UiStyles.IconLink, Theme.TextSecondaryBrush, 12, 1.75, false);
            trustedIcon.Margin = new Thickness(0, 0, 6, 0);
            trustedLeft.Children.Add(trustedIcon);
            _lblTrustedDevicesCount = new TextBlock {
                Text = FormatTrustedDevicesText(),
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = Theme.TextSecondaryBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            trustedLeft.Children.Add(_lblTrustedDevicesCount);
            trustedRow.Children.Add(trustedLeft);
            pinOuter.Children.Add(trustedRow);

            var pinGrid = new Grid();
            pinGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pinGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var pinLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var keyIcon = UiStyles.CreateVectorIcon(UiStyles.IconKey, Theme.AccentBrush, 16, 1.85, false);
            keyIcon.Margin = new Thickness(0, 0, 8, 0);
            pinLeft.Children.Add(keyIcon);

            _txtCurrentPin = new TextBlock {
                Text = "PIN: " + FormatPin(_pairingService.CurrentPin),
                FontSize = 18,
                FontFamily = new FontFamily("Cascadia Code, Consolas, Courier New, monospace"),
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            };
            pinLeft.Children.Add(_txtCurrentPin);
            Grid.SetColumn(pinLeft, 0);
            pinGrid.Children.Add(pinLeft);

            var pinActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            Color pinBtnBg = Theme.IsDark ? Color.FromRgb(46, 52, 62) : Color.FromRgb(241, 244, 249);
            Color pinBtnHover = Theme.IsDark ? Color.FromRgb(60, 68, 82) : Color.FromRgb(229, 234, 243);
            Color pinBtnPressed = Theme.IsDark ? Color.FromRgb(38, 43, 52) : Color.FromRgb(216, 223, 235);
            Color pinBtnBorder = Theme.IsDark ? Color.FromRgb(82, 92, 108) : Color.FromRgb(185, 195, 210);

            _btnCopyPin = new Button {
                Height = 28,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 5, 0),
                Style = UiStyles.CreateModernButtonStyle(pinBtnBg, pinBtnHover, pinBtnPressed, Theme.Text, 6, new Thickness(8, 2, 8, 2), pinBtnBorder),
                Content = UiStyles.CreateIconTextContent(UiStyles.IconCopy, "Copiar PIN", Theme.TextPrimary, 11.5, 5, false)
            };
            _btnCopyPin.Click += (s, e) => {
                try {
                    Clipboard.SetText(_pairingService.CurrentPin ?? "");
                    UiStyles.SetButtonIconText(_btnCopyPin, UiStyles.IconCheck, "Copiado", Theme.SuccessBrush, 11.5);
                    if (_copyPinTimer == null) {
                        _copyPinTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                        _copyPinTimer.Tick += (ts, te) => {
                            _copyPinTimer.Stop();
                            if (_btnCopyPin != null) {
                                UiStyles.SetButtonIconText(_btnCopyPin, UiStyles.IconCopy, "Copiar PIN", Theme.TextPrimary, 11.5);
                            }
                        };
                    }
                    _copyPinTimer.Stop();
                    _copyPinTimer.Start();
                } catch { }
            };
            pinActions.Children.Add(_btnCopyPin);

            var btnNewPin = new Button {
                Height = 28,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Style = UiStyles.CreateModernButtonStyle(pinBtnBg, pinBtnHover, pinBtnPressed, Theme.Text, 6, new Thickness(8, 2, 8, 2), pinBtnBorder),
                Content = UiStyles.CreateIconTextContent(UiStyles.IconRefresh, "Novo PIN", Theme.TextPrimary, 11.5, 5, false)
            };
            btnNewPin.Click += (s, e) => _pairingService.GenerateNewPin();
            pinActions.Children.Add(btnNewPin);

            Grid.SetColumn(pinActions, 1);
            pinGrid.Children.Add(pinActions);
            pinOuter.Children.Add(pinGrid);

            pinContainer.Child = pinOuter;
            stack.Children.Add(pinContainer);

            // Session status & Disconnect / Unpair / Reset Trust
            var sessionOuter = new StackPanel();
            _sessionBadge = UiStyles.CreateStatusBadge(
                FormatSessionBadgeText(_sessionManager.IsSessionActive, _sessionManager.ActiveClientName, _sessionManager.ActiveClientHostname, _sessionManager.ActiveClientIp, _sessionManager.PriorityGraceRemainingSeconds),
                (_sessionManager.IsSessionActive || _sessionManager.PriorityGraceRemainingSeconds > 0) ? Theme.WarningTint : Theme.SuccessTint,
                (_sessionManager.IsSessionActive || _sessionManager.PriorityGraceRemainingSeconds > 0) ? Theme.Warning : Theme.Success,
                (_sessionManager.IsSessionActive || _sessionManager.PriorityGraceRemainingSeconds > 0) ? Theme.Warning : Theme.Success,
                11,
                new Thickness(9, 4, 9, 4));
            _sessionBadge.HorizontalAlignment = HorizontalAlignment.Stretch;
            _sessionBadge.Margin = new Thickness(0, 0, 0, 6);
            sessionOuter.Children.Add(_sessionBadge);

            var sessionBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) };

            _btnUnlockSession = UiStyles.CreateGhostButton("Liberar Sessão", 26, UiStyles.IconUnlock);
            _btnUnlockSession.FontSize = 10.5;
            _btnUnlockSession.Padding = new Thickness(7, 2, 7, 2);
            _btnUnlockSession.Margin = new Thickness(0, 0, 4, 0);
            _btnUnlockSession.ToolTip = "Apenas desconecta o VKS Remote atual para que outro possa assumir (mantém confiança)";
            _btnUnlockSession.Click += (s, e) => {
                _sessionManager.ForceUnlock();
                AuditLogger.Log("SESSION_FORCE_UNLOCK", "Player Local", "127.0.0.1", "Sessão liberada manualmente na tela do Player");
                UiStyles.ShowThemedMessage(this, "Sessão liberada. O VKS Remote atual foi desconectado, mantendo os pareamentos confiados.", "VideoKioskSync Player", MessageBoxButton.OK, MessageBoxImage.Information);
            };
            sessionBtns.Children.Add(_btnUnlockSession);

            _btnUnpairActive = UiStyles.CreateDangerButton("Desparear", 26, UiStyles.IconLink);
            _btnUnpairActive.FontSize = 10.5;
            _btnUnpairActive.Padding = new Thickness(7, 2, 7, 2);
            _btnUnpairActive.Margin = new Thickness(0, 0, 4, 0);
            _btnUnpairActive.ToolTip = "Desconecta e remove a confiança do VKS Remote conectado atualmente";
            _btnUnpairActive.Click += (s, e) => {
                string activeToken = _sessionManager.ActiveToken;
                if (string.IsNullOrEmpty(activeToken)) {
                    UiStyles.ShowThemedMessage(this, "Nenhum VKS Remote conectado no momento para desparear.", "VideoKioskSync Player", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                _pairingService.RevokeTokenByHash(activeToken);
                _sessionManager.RemoveRecentByToken(activeToken);
                _sessionManager.ForceUnlock();
                AuditLogger.Log("UNPAIR", "Player Local", "127.0.0.1", "Sessão ativa despareada na tela do Player");
                RefreshRecentConnectionsUI(true);
                UiStyles.ShowThemedMessage(this, "O VKS Remote conectado foi despareado e precisará de novo PIN para conectar.", "VideoKioskSync Player", MessageBoxButton.OK, MessageBoxImage.Information);
            };
            sessionBtns.Children.Add(_btnUnpairActive);

            _btnClearAllPaired = UiStyles.CreateGhostButton("Limpar Confiados", 26, UiStyles.IconTrash);
            _btnClearAllPaired.FontSize = 10.5;
            _btnClearAllPaired.Padding = new Thickness(7, 2, 7, 2);
            _btnClearAllPaired.ToolTip = "Remove a confiança de todos os dispositivos pareados anteriormente (reset completo)";
            _btnClearAllPaired.Click += (s, e) => {
                var confirm = UiStyles.ShowThemedMessage(
                    this,
                    "Deseja limpar todas as conexões confiadas (pareadas)?\nTodos os dispositivos precisarão parear novamente com um novo PIN.",
                    "Resetar Conexões Pareadas",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (confirm != MessageBoxResult.Yes) return;
                _pairingService.RevokeAllTokens();
                _sessionManager.ClearRecentConnections();
                _sessionManager.ForceUnlock();
                AuditLogger.Log("CLIENT_REVOKED_ALL", "Player Local", "127.0.0.1", "Todas as conexões confiadas foram removidas");
                RefreshRecentConnectionsUI(true);
                UiStyles.ShowThemedMessage(this, "Todas as conexões confiadas foram removidas.", "VideoKioskSync Player", MessageBoxButton.OK, MessageBoxImage.Information);
            };
            sessionBtns.Children.Add(_btnClearAllPaired);

            sessionOuter.Children.Add(sessionBtns);
            stack.Children.Add(sessionOuter);

            scroll.Content = stack;
            card.Child = scroll;
            return card;
        }

        private FrameworkElement BuildConfigCard() {
            var card = UiStyles.CreateCard(new Thickness(16, 10, 16, 10), 8);
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Top };

            // Linha 1: Cabeçalho único + [i] + Badge
            var initTop = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };

            var badgeCluster = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(badgeCluster, Dock.Right);

            _btnInfo = new Button {
                Content = new TextBlock {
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
                Focusable = false,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
                ToolTip = "Selecione o modo de inicialização do Totem:\n• Desligado: Sem inicialização no logon.\n• Kiosk: Substitui o Explorer (tela cheia exclusiva).\n• Área de Trabalho: Inicia sobre o Explorer no logon.",
                Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 11, new Thickness(0), Theme.Border)
            };
            badgeCluster.Children.Add(_btnInfo);

            _badgeShell = UiStyles.CreateStatusBadge("Desativada", Theme.DangerTint, Theme.Danger, Theme.Danger, 10.5, new Thickness(8, 2, 8, 2));
            badgeCluster.Children.Add(_badgeShell);
            initTop.Children.Add(badgeCluster);

            initTop.Children.Add(UiStyles.CreateSectionHeader("INICIALIZAÇÃO", UiStyles.IconSliders, Theme.TextSecondaryBrush));
            stack.Children.Add(initTop);

            // Linha 2: Seletor 276px + Descrição na mesma linha
            var bodyRow = new Grid();
            bodyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bodyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            bodyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var segmentHost = new Border {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Background = Theme.NeutralBrush(),
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(3)
            };
            var segmentGrid = new StackPanel { Orientation = Orientation.Horizontal };

            _radModeOff = new RadioButton {
                GroupName = "StartupMode",
                Content = "Desligado",
                Padding = new Thickness(9, 5, 9, 5),
                Style = UiStyles.CreateModeSegmentStyle(),
                IsChecked = _config.StartupMode == StartupModeKind.Normal,
                ToolTip = "O Player Não é Inicializado no Perfil do Usuário."
            };
            _radModeOff.Click += (s, e) => ApplyStartupMode(StartupModeKind.Normal);

            _radModeKiosk = new RadioButton {
                GroupName = "StartupMode",
                Content = "Modo Kiosk",
                Padding = new Thickness(9, 5, 9, 5),
                Style = UiStyles.CreateModeSegmentStyle(),
                IsChecked = _config.StartupMode == StartupModeKind.Kiosk,
                ToolTip = "O Player Substitui o Windows Explorer no Logon do Usuário (sem área de trabalho)."
            };
            _radModeKiosk.Click += (s, e) => ApplyStartupMode(StartupModeKind.Kiosk);

            _radModeDesktop = new RadioButton {
                GroupName = "StartupMode",
                Content = "Área Trabalho",
                Padding = new Thickness(9, 5, 9, 5),
                Style = UiStyles.CreateModeSegmentStyle(),
                IsChecked = _config.StartupMode == StartupModeKind.Task,
                ToolTip = "O Perfil do Usuário Carrega Normalmente e Após Alguns Segundos o Player Abre em Tela Cheia."
            };
            _radModeDesktop.Click += (s, e) => ApplyStartupMode(StartupModeKind.Task);

            segmentGrid.Children.Add(_radModeOff);
            segmentGrid.Children.Add(_radModeKiosk);
            segmentGrid.Children.Add(_radModeDesktop);
            segmentHost.Child = segmentGrid;
            Grid.SetColumn(segmentHost, 0);
            bodyRow.Children.Add(segmentHost);

            _lblStartupModeDesc = new TextBlock {
                Text = "O Player não é iniciado automaticamente no logon do usuário.",
                FontSize = 11,
                Foreground = Theme.TextMutedBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetColumn(_lblStartupModeDesc, 2);
            bodyRow.Children.Add(_lblStartupModeDesc);

            stack.Children.Add(bodyRow);

            card.Child = stack;
            return card;
        }

        private void PopulateTargetDisplayCombo() {
            if (_cmbTargetDisplay == null) return;
            _suppressDisplaySelection = true;
            try {
                _cmbTargetDisplay.Items.Clear();
                int target = _config != null ? _config.TargetDisplayIndex : -1;
                var autoItem = new ComboBoxItem {
                    Content = "Monitor: Automático",
                    ToolTip = "Automático (Monitor Principal)",
                    Tag = -1
                };
                _cmbTargetDisplay.Items.Add(autoItem);
                ComboBoxItem selected = autoItem;

                var displays = DisplayHelper.GetDisplays();
                for (int i = 0; i < displays.Count; i++) {
                    var d = displays[i];
                    var ci = new ComboBoxItem {
                        Content = string.Format("Monitor {0} ({1}x{2})", d.Index + 1, d.Width, d.Height),
                        ToolTip = d.FriendlyName,
                        Tag = d.Index
                    };
                    _cmbTargetDisplay.Items.Add(ci);
                    if (d.Index == target) selected = ci;
                }
                _cmbTargetDisplay.SelectedItem = selected;
            } finally {
                _suppressDisplaySelection = false;
            }
        }

        private Border BuildRecentConnectionsCard() {
            var card = UiStyles.CreateCard(new Thickness(16, 13, 16, 13), 8);

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var topDock = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            _lblRecentConnectionsCount = new TextBlock {
                Text = "0 conexões",
                FontSize = 11,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(_lblRecentConnectionsCount, Dock.Right);
            topDock.Children.Add(_lblRecentConnectionsCount);

            topDock.Children.Add(UiStyles.CreateSectionHeader("ÚLTIMAS CONEXÕES RECEBIDAS", UiStyles.IconLink, Theme.TextSecondaryBrush));
            Grid.SetRow(topDock, 0);
            grid.Children.Add(topDock);

            _lstRecentConnections = new ListBox {
                Background = Theme.InputBg,
                Foreground = Theme.TextPrimary,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(2),
                MinHeight = 140,
                VerticalAlignment = VerticalAlignment.Stretch,
                ItemContainerStyle = UiStyles.CreateNotionListItemContainerStyle()
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(_lstRecentConnections, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(_lstRecentConnections, ScrollBarVisibility.Auto);
            Grid.SetRow(_lstRecentConnections, 1);
            grid.Children.Add(_lstRecentConnections);

            card.Child = grid;
            return card;
        }

        private static bool IsPairedClientActiveUtc(PairedClientInfo pc) {
            if (pc == null || string.IsNullOrEmpty(pc.Token)) return false;
            if (string.IsNullOrEmpty(pc.ExpiresAt)) return true;
            DateTime exp;
            if (!DateTime.TryParse(
                pc.ExpiresAt,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out exp))
            {
                return false;
            }
            return exp > DateTime.UtcNow;
        }

        private void RefreshRecentConnectionsUI(bool force = false) {
            if (_lstRecentConnections == null || _sessionManager == null) return;

            var rawList = _sessionManager.GetRecentConnections();
            var list = new System.Collections.Generic.List<RecentConnectionInfo>();
            if (_pairingService != null) {
                for (int i = 0; i < rawList.Count; i++) {
                    var r = rawList[i];
                    if (!string.IsNullOrEmpty(r.Token) && _pairingService.IsTokenHashValid(r.Token)) {
                        list.Add(r);
                    }
                }
            } else {
                var pairedClients = SyncConfig.LoadPairedClients();
                var validTokens = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < pairedClients.Count; i++) {
                    if (IsPairedClientActiveUtc(pairedClients[i])) {
                        validTokens.Add(pairedClients[i].Token);
                    }
                }
                for (int i = 0; i < rawList.Count; i++) {
                    var r = rawList[i];
                    if (!string.IsNullOrEmpty(r.Token) && validTokens.Contains(r.Token)) {
                        list.Add(r);
                    }
                }
            }
            var sigBuilder = new System.Text.StringBuilder();
            for (int i = 0; i < list.Count; i++) {
                var c = list[i];
                sigBuilder.Append(c.SessionId).Append('|').Append(c.ClientName).Append('|').Append(c.RemoteIp)
                          .Append('|').Append(c.ConnectedAtLocal.Ticks).Append('|').Append(c.IsActive ? '1' : '0').Append(';');
            }
            string sig = sigBuilder.ToString();
            if (!force && string.Equals(sig, _lastRecentConnectionsSignature, StringComparison.Ordinal)) {
                return;
            }
            _lastRecentConnectionsSignature = sig;

            if (_lblRecentConnectionsCount != null) {
                _lblRecentConnectionsCount.Text = list.Count == 1 ? "1 conexão" : string.Format("{0} conexões", list.Count);
            }

            _lstRecentConnections.Items.Clear();
            if (list.Count == 0) {
                _lstRecentConnections.Items.Add(new ListBoxItem {
                    IsEnabled = false,
                    Focusable = false,
                    Content = new TextBlock {
                        Text = "Nenhuma conexão recebida ainda.",
                        FontSize = 11.5,
                        Foreground = Theme.TextMutedBrush,
                        Margin = new Thickness(6, 4, 6, 4)
                    }
                });
                return;
            }

            for (int i = 0; i < list.Count; i++) {
                var conn = list[i];
                var rowGrid = new Grid { Margin = new Thickness(2, 1, 2, 1) };
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var idxBadge = new Border {
                    Background = conn.IsActive ? new SolidColorBrush(Theme.SuccessTint) : Theme.NeutralBrush(),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(5, 1, 5, 1),
                    Margin = new Thickness(0, 0, 7, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                idxBadge.Child = new TextBlock {
                    Text = (i + 1).ToString("00"),
                    FontSize = 10,
                    FontFamily = new FontFamily("Consolas"),
                    FontWeight = FontWeights.SemiBold,
                    Foreground = conn.IsActive ? Theme.SuccessBrush : Theme.TextSecondaryBrush
                };
                Grid.SetColumn(idxBadge, 0);
                rowGrid.Children.Add(idxBadge);

                var statusDot = new Border {
                    Width = 7,
                    Height = 7,
                    CornerRadius = new CornerRadius(3.5),
                    Background = conn.IsActive ? Theme.SuccessBrush : Theme.TextMutedBrush,
                    Margin = new Thickness(0, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(statusDot, 1);
                rowGrid.Children.Add(statusDot);

                string namePart = !string.IsNullOrEmpty(conn.ClientName) ? conn.ClientName : (!string.IsNullOrEmpty(conn.Hostname) ? conn.Hostname : "Remoto");
                string ipPart = !string.IsNullOrEmpty(conn.RemoteIp) ? conn.RemoteIp : "-";
                string timePart = conn.ConnectedAtLocal.ToString("HH:mm");

                var lblInfo = new TextBlock {
                    Text = string.Format("{0} · {1} · {2}", namePart, ipPart, timePart),
                    FontSize = 11.5,
                    FontWeight = conn.IsActive ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = conn.IsActive ? Theme.TextPrimary : Theme.TextSecondaryBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 6, 0)
                };
                Grid.SetColumn(lblInfo, 2);
                rowGrid.Children.Add(lblInfo);

                var btnsPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (conn.IsActive) {
                    var capturedConn = conn;
                    var btnDisconnect = UiStyles.CreateDangerButton("Encerrar", 22);
                    btnDisconnect.FontSize = 9.5;
                    btnDisconnect.Padding = new Thickness(7, 0, 7, 0);
                    btnDisconnect.Margin = new Thickness(0, 0, 4, 0);
                    btnDisconnect.ToolTip = "Encerrar esta sessão ativa";
                    btnDisconnect.Click += (s, e) => {
                        e.Handled = true;
                        _sessionManager.DisconnectByTokenOrSession(capturedConn.SessionId, null);
                        RefreshSessionBadge();
                        RefreshRecentConnectionsUI(true);
                    };
                    btnsPanel.Children.Add(btnDisconnect);
                }

                if (!string.IsNullOrEmpty(conn.Token)) {
                    var capturedConn = conn;
                    var btnUnpairRow = UiStyles.CreateGhostButton("Desparear", 22);
                    btnUnpairRow.FontSize = 9.5;
                    btnUnpairRow.Padding = new Thickness(7, 0, 7, 0);
                    btnUnpairRow.ToolTip = "Revogar o token deste dispositivo";
                    btnUnpairRow.Click += (s, e) => {
                        e.Handled = true;
                        _pairingService.RevokeTokenByHash(capturedConn.Token);
                        _sessionManager.RemoveRecentByToken(capturedConn.Token);
                        _sessionManager.DisconnectByTokenOrSession(capturedConn.SessionId, capturedConn.Token);
                        RefreshSessionBadge();
                        RefreshRecentConnectionsUI(true);
                    };
                    btnsPanel.Children.Add(btnUnpairRow);
                }

                Grid.SetColumn(btnsPanel, 4);
                rowGrid.Children.Add(btnsPanel);

                _lstRecentConnections.Items.Add(new ListBoxItem {
                    Content = rowGrid,
                    Padding = new Thickness(4, 2, 4, 2),
                    Margin = new Thickness(0, 1, 0, 1),
                    BorderBrush = conn.IsActive ? new SolidColorBrush(Color.FromArgb(120, Theme.Success.R, Theme.Success.G, Theme.Success.B)) : Theme.BorderBrush,
                    BorderThickness = new Thickness(1)
                });
            }
        }

        private Border BuildMediaPanel() {
            var card = UiStyles.CreateCard(new Thickness(16, 13, 16, 13), 8);

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Header + Stats
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 1: Path + Browse buttons
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 2: Playlist ListBox (expande até o rodapé)

            // 0: Header + Stats
            var topDock = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            _lblFolderStats = new TextBlock {
                Text = "Nenhuma pasta carregada",
                FontSize = 11,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(_lblFolderStats, Dock.Right);
            topDock.Children.Add(_lblFolderStats);

            topDock.Children.Add(UiStyles.CreateSectionHeader("ARQUIVOS NA PASTA", UiStyles.IconFolder, Theme.TextSecondaryBrush));
            Grid.SetRow(topDock, 0);
            grid.Children.Add(topDock);

            // 1: Selected File / Folder Bar
            var sourceGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            sourceGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sourceGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var pathPill = new Border {
                Height = 28,
                Background = Theme.InputBg,
                BorderBrush = Theme.InputBorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 0, 10, 0),
                Margin = new Thickness(0, 0, 6, 0)
            };
            _txtSelectedPath = new TextBlock {
                Text = EmptyPathText,
                FontSize = 11.0,
                Foreground = Theme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            pathPill.Child = _txtSelectedPath;
            Grid.SetColumn(pathPill, 0);
            sourceGrid.Children.Add(pathPill);

            var browseStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var btnBrowseFile = UiStyles.CreateGhostButton("Arquivo", 28, UiStyles.IconFile);
            btnBrowseFile.Margin = new Thickness(0, 0, 6, 0);
            btnBrowseFile.ToolTip = "Selecionar um arquivo de vídeo ou imagem";
            btnBrowseFile.Click += (s, e) => BrowseVideoFile();
            browseStack.Children.Add(btnBrowseFile);

            var btnBrowseFolder = UiStyles.CreateGhostButton("Pasta", 28, UiStyles.IconFolder);
            btnBrowseFolder.Margin = new Thickness(0, 0, 6, 0);
            btnBrowseFolder.ToolTip = "Selecionar a pasta de mídias do Totem";
            btnBrowseFolder.Click += (s, e) => BrowseLocalFolder();
            browseStack.Children.Add(btnBrowseFolder);

            var btnImgDuration = UiStyles.CreateGhostButton("Tempo Imagens", 28, UiStyles.IconImage);
            btnImgDuration.FontSize = 11;
            btnImgDuration.Padding = new Thickness(8, 0, 8, 0);
            btnImgDuration.ToolTip = "Configurar o tempo padrão e individual de exibição das imagens desta pasta (5s a 45s)";
            btnImgDuration.Click += (s, e) => ShowImageDurationSettingsDialog();
            browseStack.Children.Add(btnImgDuration);

            Grid.SetColumn(browseStack, 1);
            sourceGrid.Children.Add(browseStack);

            Grid.SetRow(sourceGrid, 1);
            grid.Children.Add(sourceGrid);

            // 2: Playlist ListBox (5 itens fixos sem scroll, paginação colada logo abaixo)
            var listHostGrid = new Grid { VerticalAlignment = VerticalAlignment.Stretch };
            listHostGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            listHostGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            listHostGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            listHostGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var listHdrDock = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var listHint = new TextBlock {
                Text = "Duplo clique para tocar",
                FontSize = 10.5,
                Foreground = Theme.TextMutedBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(listHint, Dock.Right);
            listHdrDock.Children.Add(listHint);

            listHdrDock.Children.Add(new TextBlock {
                Text = "Arquivos Encontrados na Pasta",
                FontSize = 11.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetRow(listHdrDock, 0);
            listHostGrid.Children.Add(listHdrDock);

            _lstVideos = new ListBox {
                Background = Theme.InputBg,
                Foreground = Theme.TextPrimary,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(2),
                MinHeight = PlaylistVisibleRows * PlaylistRowHeight + 6,
                VerticalAlignment = VerticalAlignment.Stretch,
                ItemContainerStyle = UiStyles.CreateNotionListItemContainerStyle()
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(_lstVideos, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(_lstVideos, ScrollBarVisibility.Auto);
            _lstVideos.SizeChanged += (s, e) => {
                if (!e.HeightChanged) return;
                double usableHeight = Math.Max(0, e.NewSize.Height - 6);
                int nextSize = Math.Max(MinPlaylistPageSize, (int)Math.Floor(usableHeight / PlaylistRowHeight));
                if (nextSize != _playlistPageSize) {
                    _playlistPageSize = nextSize;
                    var files = _playlist.AllFiles;
                    int curIdx = FindPathIndex(files, _playlist.Current);
                    if (curIdx >= 0 && curIdx < files.Count) {
                        _currentPage = curIdx / _playlistPageSize;
                    }
                    RenderPlaylistPage();
                }
            };
            _lstVideos.SelectionChanged += (s, e) => {
                var selectedLbi = _lstVideos.SelectedItem as ListBoxItem;
                if (!_suppressListSelection && selectedLbi != null && selectedLbi.Tag is int) {
                    int globalIdx = (int)selectedLbi.Tag;
                    var files = _playlist.AllFiles;
                    if (globalIdx >= 0 && globalIdx < files.Count) {
                        bool kioskPlaying = _kioskWindow != null && !_kioskWindow.IsClosingOrClosed && _kioskWindow.IsPlaying;
                        if (!kioskPlaying) {
                            _playlist.SetCurrentByPath(files[globalIdx]);
                            _config.LastVideoPath = files[globalIdx];
                            _config.Save();
                            SetSelectedPath(files[globalIdx]);
                            RefreshMonitorDisplay();
                        }
                    }
                }
                foreach (var itemObj in _lstVideos.Items) {
                    var itemLbi = itemObj as ListBoxItem;
                    if (itemLbi == null) continue;
                    var rGrid = itemLbi.Content as Grid;
                    if (rGrid == null) continue;
                    foreach (var child in rGrid.Children) {
                        var el = child as FrameworkElement;
                        if (el != null && Equals(el.Tag, "inlineActions")) {
                            el.Visibility = (itemLbi == _lstVideos.SelectedItem) ? Visibility.Visible : Visibility.Collapsed;
                        }
                    }
                }
            };
            _lstVideos.MouseDoubleClick += (s, e) => {
                var selectedLbi = _lstVideos.SelectedItem as ListBoxItem;
                if (selectedLbi != null && selectedLbi.Tag is int) {
                    int globalIdx = (int)selectedLbi.Tag;
                    var files = _playlist.AllFiles;
                    if (globalIdx >= 0 && globalIdx < files.Count) {
                        _playlist.SetCurrentByPath(files[globalIdx]);
                        StartKioskPlayback(files[globalIdx]);
                    }
                }
            };
            Grid.SetRow(_lstVideos, 1);
            listHostGrid.Children.Add(_lstVideos);

            _playlistPagerBar = new Border {
                Margin = new Thickness(0, 8, 0, 0),
                Visibility = Visibility.Collapsed
            };
            var pagerGrid = new Grid();
            pagerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            pagerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pagerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _btnPagePrev = UiStyles.CreateGhostButton("Anterior", 24, UiStyles.IconArrowLeft);
            _btnPagePrev.FontSize = 10.5;
            _btnPagePrev.Padding = new Thickness(8, 0, 8, 0);
            _btnPagePrev.Click += (s, e) => {
                if (_currentPage > 0) {
                    _currentPage--;
                    RenderPlaylistPage();
                }
            };
            Grid.SetColumn(_btnPagePrev, 0);
            pagerGrid.Children.Add(_btnPagePrev);

            _lblPageInfo = new TextBlock {
                Text = "Página 1 de 1",
                FontSize = 10.5,
                Foreground = Theme.TextSecondaryBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_lblPageInfo, 1);
            pagerGrid.Children.Add(_lblPageInfo);

            _btnPageNext = UiStyles.CreateGhostButton("Próxima", 24, UiStyles.IconNext);
            _btnPageNext.FontSize = 10.5;
            _btnPageNext.Padding = new Thickness(8, 0, 8, 0);
            _btnPageNext.Click += (s, e) => {
                int totalPages = Math.Max(1, (_playlist.AllFiles.Count + _playlistPageSize - 1) / _playlistPageSize);
                if (_currentPage < totalPages - 1) {
                    _currentPage++;
                    RenderPlaylistPage();
                }
            };
            Grid.SetColumn(_btnPageNext, 2);
            pagerGrid.Children.Add(_btnPageNext);

            _playlistPagerBar.Child = pagerGrid;
            Grid.SetRow(_playlistPagerBar, 2);
            listHostGrid.Children.Add(_playlistPagerBar);

            // Bottom action bar (centralizado com MaxWidth responsivo)
            var actionBar = new Grid { Margin = new Thickness(0, 10, 0, 0), MaxWidth = 410, HorizontalAlignment = HorizontalAlignment.Center };
            actionBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            actionBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            actionBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actionBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            actionBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var loopHost = new Border {
                Background = Theme.NeutralBrush(),
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(2),
                Height = 32,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Modo de repetição"
            };
            var loopGrid = new UniformGrid { Columns = 2 };

            _radCtrlLoopPlaylist = new RadioButton {
                GroupName = "PlayerLoopMode",
                Style = UiStyles.CreateModeSegmentStyle(),
                IsChecked = _config.PlaylistMode,
                Padding = new Thickness(10, 0, 10, 0),
                ToolTip = "Pasta Completa — Reproduz todos os arquivos em sequência contínua.",
                Content = UiStyles.CreateIconTextContent(UiStyles.IconRepeatAll, "Pasta", null, 15, 5, false)
            };
            _radCtrlLoopPlaylist.Click += (s, e) => SetLoopMode(true);

            _radCtrlLoopSingle = new RadioButton {
                GroupName = "PlayerLoopMode",
                Style = UiStyles.CreateModeSegmentStyle(),
                IsChecked = !_config.PlaylistMode,
                Padding = new Thickness(10, 0, 10, 0),
                ToolTip = "Arquivo Único — Mantém apenas a mídia selecionada em loop contínuo.",
                Content = UiStyles.CreateIconTextContent(UiStyles.IconRepeatOne, "Único", null, 15, 5, false)
            };
            _radCtrlLoopSingle.Click += (s, e) => SetLoopMode(false);

            loopGrid.Children.Add(_radCtrlLoopPlaylist);
            loopGrid.Children.Add(_radCtrlLoopSingle);
            loopHost.Child = loopGrid;
            Grid.SetColumn(loopHost, 0);
            actionBar.Children.Add(loopHost);

            var btnPlayNow = UiStyles.CreateDeepBlueButton("Tocar Agora", 30, UiStyles.IconPlay);
            btnPlayNow.MinWidth = 110;
            btnPlayNow.FontSize = 11;
            btnPlayNow.Padding = new Thickness(10, 0, 10, 0);
            btnPlayNow.ToolTip = "Inicia a reprodução em tela cheia da mídia selecionada";
            btnPlayNow.Click += (s, e) => StartKioskPlayback(GetSelectedPlaylistFile());
            Grid.SetColumn(btnPlayNow, 2);
            actionBar.Children.Add(btnPlayNow);

            var btnDeleteSelected = UiStyles.CreateDangerButton("Apagar Arquivo", 30, UiStyles.IconTrash);
            btnDeleteSelected.FontSize = 11;
            btnDeleteSelected.Padding = new Thickness(9, 0, 9, 0);
            btnDeleteSelected.ToolTip = "Remove o arquivo selecionado da pasta de mídias";
            btnDeleteSelected.Click += (s, e) => {
                string target = GetSelectedPlaylistFile();
                if (!string.IsNullOrEmpty(target) && File.Exists(target)) {
                    DeleteMediaFile(target);
                }
            };
            Grid.SetColumn(btnDeleteSelected, 4);
            actionBar.Children.Add(btnDeleteSelected);

            Grid.SetRow(actionBar, 3);
            listHostGrid.Children.Add(actionBar);

            Grid.SetRow(listHostGrid, 2);
            grid.Children.Add(listHostGrid);

            card.Child = grid;
            return card;
        }

        private FrameworkElement BuildFooter() {
            var footerBorder = new Border {
                Background = Theme.CardBg,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(16, 6, 16, 6)
            };

            var dock = new DockPanel();

            _lblFooterDisplay = new TextBlock {
                Text = FormatDisplayResolutionText(),
                FontSize = 10.5,
                Foreground = Theme.TextMutedBrush,
                Opacity = 0.75,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(_lblFooterDisplay, Dock.Right);
            dock.Children.Add(_lblFooterDisplay);

            _btnFooterFirewallPending = UiStyles.CreateGhostButton("Firewall pendente · Configurar", 22, UiStyles.IconShield);
            _btnFooterFirewallPending.FontSize = 10.0;
            _btnFooterFirewallPending.Padding = new Thickness(8, 0, 8, 0);
            _btnFooterFirewallPending.Margin = new Thickness(0, 0, 10, 0);
            _btnFooterFirewallPending.Foreground = Theme.WarningBrush;
            _btnFooterFirewallPending.BorderBrush = Theme.WarningBrush;
            _btnFooterFirewallPending.ToolTip = "Firewall do Windows pendente de configuração. Clique para abrir Rede & Firewall.";
            _btnFooterFirewallPending.Visibility = _isFirewallPending ? Visibility.Visible : Visibility.Collapsed;
            _btnFooterFirewallPending.Click += (s, e) => ShowSettingsDialog("Rede & Firewall");
            DockPanel.SetDock(_btnFooterFirewallPending, Dock.Right);
            dock.Children.Add(_btnFooterFirewallPending);

            var txtVersionLeft = new TextBlock {
                Text = string.Format("Versão {0}  |  WJR 2026", AppInfo.DisplayVersion.TrimStart('v')),
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextMutedBrush,
                Opacity = 0.65,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(txtVersionLeft, Dock.Left);
            dock.Children.Add(txtVersionLeft);

            _updateFooterBadge = new UpdateFooterBadge(
                () => ApplyReadyUpdate(this),
                () => ShowReleaseNotesDialog(this));
            DockPanel.SetDock(_updateFooterBadge.Root, Dock.Left);
            dock.Children.Add(_updateFooterBadge.Root);

            _uploadTransferBar = new StackPanel {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(14, 0, 14, 0),
                Visibility = Visibility.Collapsed
            };
            _pbIncomingTransfer = new ProgressBar {
                Width = 110,
                Height = 5,
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Foreground = Theme.AccentBrush,
                Background = Theme.InputBg,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            _lblIncomingTransfer = new TextBlock {
                Text = "Recebendo mídia...",
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.AccentBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 340,
                VerticalAlignment = VerticalAlignment.Center
            };
            _btnStopIncomingTransfer = UiStyles.CreateDangerButton("Parar", 22, UiStyles.IconStop);
            _btnStopIncomingTransfer.FontSize = 10.5;
            _btnStopIncomingTransfer.Padding = new Thickness(8, 0, 8, 0);
            _btnStopIncomingTransfer.Margin = new Thickness(8, 0, 0, 0);
            _btnStopIncomingTransfer.VerticalAlignment = VerticalAlignment.Center;
            _btnStopIncomingTransfer.ToolTip = "Interromper recebimento da mídia atual";
            _btnStopIncomingTransfer.Click += OnStopIncomingTransferClick;

            _uploadTransferBar.Children.Add(_pbIncomingTransfer);
            _uploadTransferBar.Children.Add(_lblIncomingTransfer);
            _uploadTransferBar.Children.Add(_btnStopIncomingTransfer);
            dock.Children.Add(_uploadTransferBar);

            footerBorder.Child = dock;
            return footerBorder;
        }

        public void UpdateUploadTransferStatus(string filename, int percent, bool isCompleted, string error) {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            Dispatcher.BeginInvoke(new Action(() => {
                if (_uploadTransferBar == null || _lblIncomingTransfer == null || _pbIncomingTransfer == null) return;

                if (_incomingTransferHideTimer != null) {
                    _incomingTransferHideTimer.Stop();
                }

                string safeName = string.IsNullOrEmpty(filename) ? "arquivo" : filename;
                _uploadTransferBar.Visibility = Visibility.Visible;
                if (_updateFooterBadge != null) _updateFooterBadge.Root.Visibility = Visibility.Collapsed;

                if (!string.IsNullOrEmpty(error)) {
                    _pbIncomingTransfer.Visibility = Visibility.Collapsed;
                    if (_btnStopIncomingTransfer != null) _btnStopIncomingTransfer.Visibility = Visibility.Collapsed;
                    bool isCancelled = error.ToLowerInvariant().Contains("cancelad");
                    _lblIncomingTransfer.Foreground = isCancelled ? Theme.WarningBrush : Theme.DangerBrush;
                    _lblIncomingTransfer.Text = isCancelled
                        ? string.Format("Recebimento cancelado: {0}", safeName)
                        : string.Format("Falha ao receber: {0}", safeName);
                    _uploadTransferBar.ToolTip = error;
                    ScheduleHideIncomingTransferBar(5);
                    return;
                }

                if (isCompleted) {
                    _pbIncomingTransfer.Visibility = Visibility.Visible;
                    _pbIncomingTransfer.Value = 100;
                    _pbIncomingTransfer.Foreground = Theme.SuccessBrush;
                    _lblIncomingTransfer.Foreground = Theme.SuccessBrush;
                    _lblIncomingTransfer.Text = string.Format("Mídia recebida: {0}", safeName);
                    if (_btnStopIncomingTransfer != null) _btnStopIncomingTransfer.Visibility = Visibility.Collapsed;
                    _uploadTransferBar.ToolTip = null;
                    ScheduleHideIncomingTransferBar(5);
                } else {
                    _pbIncomingTransfer.Visibility = Visibility.Visible;
                    _pbIncomingTransfer.Value = Math.Max(0, Math.Min(100, percent));
                    _pbIncomingTransfer.Foreground = Theme.AccentBrush;
                    _lblIncomingTransfer.Foreground = Theme.AccentBrush;
                    _lblIncomingTransfer.Text = string.Format("Recebendo mídia: {0} ({1}%)", safeName, Math.Max(0, Math.Min(100, percent)));
                    if (_btnStopIncomingTransfer != null) _btnStopIncomingTransfer.Visibility = Visibility.Visible;
                    _uploadTransferBar.ToolTip = null;
                }
            }));
        }

        private void OnStopIncomingTransferClick(object sender, RoutedEventArgs e) {
            var confirm = UiStyles.ShowThemedMessage(
                this,
                "Deseja interromper o recebimento da mídia atual?",
                "Parar Recebimento",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes) return;

            var handler = CancelIncomingUploadRequested;
            if (handler != null) {
                handler();
            }
        }

        private void ScheduleHideIncomingTransferBar(int seconds) {
            if (_incomingTransferHideTimer == null) {
                _incomingTransferHideTimer = new DispatcherTimer();
                _incomingTransferHideTimer.Tick += (s, e) => {
                    _incomingTransferHideTimer.Stop();
                    if (_uploadTransferBar != null) {
                        _uploadTransferBar.Visibility = Visibility.Collapsed;
                    }
                    if (_updateFooterBadge != null && _updateManager != null) {
                        _updateFooterBadge.Apply(_updateManager);
                    }
                };
            }
            _incomingTransferHideTimer.Interval = TimeSpan.FromSeconds(seconds);
            _incomingTransferHideTimer.Start();
        }

        private void RestoreVisualState() {
            if (!string.IsNullOrEmpty(_playlist.Current) && File.Exists(_playlist.Current)) {
                SetSelectedPath(_playlist.Current);
            } else if (!string.IsNullOrEmpty(_config.LastVideoPath) && File.Exists(_config.LastVideoPath)) {
                SetSelectedPath(_config.LastVideoPath);
            } else if (!string.IsNullOrEmpty(_config.FolderPath)) {
                SetSelectedPath("Pasta: " + _config.FolderPath);
            } else {
                SetSelectedPath(null);
            }

            if (_kioskWindow != null && _kioskWindow.IsPlaying) {
                UpdatePlayButton(true);
            }
        }

        private string FormatDisplayResolutionText() {
            bool fallback;
            int effIdx = DisplayHelper.ResolveEffectiveDisplayIndex(_config != null ? _config.TargetDisplayIndex : -1, out fallback);
            var displays = DisplayHelper.GetDisplays();
            string dispText = "Display Primário";
            for (int i = 0; i < displays.Count; i++) {
                if (displays[i].Index == effIdx) {
                    dispText = string.Format("Monitor {0}: {1}x{2}{3}",
                        displays[i].Index + 1, displays[i].Width, displays[i].Height,
                        fallback ? " (fallback)" : "");
                    break;
                }
            }
            long freeBytes, totalBytes;
            DisplayHelper.GetDiskFreeBytes(_playlist != null ? _playlist.FolderPath : null, out freeBytes, out totalBytes);
            string diskText = freeBytes > 0 ? string.Format(" · Livre: {0:0.0} GB", freeBytes / (1024.0 * 1024.0 * 1024.0)) : "";
            long upSec = AppInfo.ProcessUptimeSeconds;
            string upText = upSec >= 3600
                ? string.Format(" · Ativo: {0}h{1:D2}m", upSec / 3600, (upSec % 3600) / 60)
                : string.Format(" · Ativo: {0}m", upSec / 60);
            return dispText + diskText + upText;
        }

        private void UpdateFooterDisplayResolution() {
            if (_lblFooterDisplay != null) {
                _lblFooterDisplay.Text = FormatDisplayResolutionText();
            }
        }

        private string GetSelectedPlaylistFile() {
            if (_lstVideos != null) {
                var selectedLbi = _lstVideos.SelectedItem as ListBoxItem;
                if (selectedLbi != null && selectedLbi.Tag is int) {
                    int idx = (int)selectedLbi.Tag;
                    var files = _playlist.AllFiles;
                    if (idx >= 0 && idx < files.Count) {
                        return files[idx];
                    }
                }
            }
            return _playlist.Current;
        }

        private static int FindPathIndex(System.Collections.Generic.List<string> files, string targetPath) {
            if (files == null || string.IsNullOrEmpty(targetPath)) return -1;
            for (int i = 0; i < files.Count; i++) {
                if (string.Equals(files[i], targetPath, StringComparison.OrdinalIgnoreCase)) {
                    return i;
                }
            }
            return -1;
        }

        private static string FormatPin(string pin) {
            if (string.IsNullOrEmpty(pin)) return "----";
            return pin;
        }

        private void SetSelectedPath(string path) {
            if (_txtSelectedPath == null) return;
            bool hasPath = !string.IsNullOrEmpty(path);
            _txtSelectedPath.Text = hasPath ? path : EmptyPathText;
            _txtSelectedPath.ToolTip = hasPath ? path : EmptyPathText;
            RefreshMonitorDisplay();
        }

        private void LoadInitialData() {
            if (!string.IsNullOrEmpty(_config.LastVideoPath) && File.Exists(_config.LastVideoPath)) {
                SelectVideoFile(_config.LastVideoPath);
            } else if (!string.IsNullOrEmpty(_config.FolderPath) && Directory.Exists(_config.FolderPath)) {
                _playlist.LoadFolder(_config.FolderPath, null);
                RefreshPlaylistUI();
                SetSelectedPath("Pasta: " + _config.FolderPath);
            }
            SyncStartupModeUi();
        }

        public void BrowseVideoFile() {
            var dlg = new OpenFileDialog {
                Title = "Selecione um Arquivo de Vídeo ou Imagem",
                Filter = "Arquivos de Mídia (*.mp4;*.mkv;*.avi;*.webm;*.mov;*.wmv;*.m4v;*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff)|" +
                        "*.mp4;*.mkv;*.avi;*.webm;*.mov;*.wmv;*.m4v;*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff|" +
                        "Vídeos (*.mp4;*.mkv;*.avi;*.webm;*.mov;*.wmv;*.m4v)|*.mp4;*.mkv;*.avi;*.webm;*.mov;*.wmv;*.m4v|" +
                        "Imagens (*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff)|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff|" +
                        "Todos os Arquivos (*.*)|*.*",
                CheckFileExists = true
            };

            if (!string.IsNullOrEmpty(_config.FolderPath) && Directory.Exists(_config.FolderPath)) {
                dlg.InitialDirectory = _config.FolderPath;
            }

            if (dlg.ShowDialog() == true) {
                SelectVideoFile(dlg.FileName);
            }
        }

        public void SelectVideoFile(string filePath) {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;

            string folder = Path.GetDirectoryName(filePath);
            _config.LastVideoPath = filePath;
            _config.FolderPath = folder;
            _config.AddFolderToHistory(folder);
            _config.Save();

            SetSelectedPath(filePath);

            _playlist.LoadFolder(_config.FolderPath, filePath);
            RefreshPlaylistUI();
            if (_kioskWindow != null && !_kioskWindow.IsClosingOrClosed && _kioskWindow.IsLoaded && _kioskWindow.IsPlaying) {
                _kioskWindow.PlayVideo(filePath);
            }
        }

        private void BrowseLocalFolder() {
            string initial = !string.IsNullOrEmpty(_config.FolderPath) && Directory.Exists(_config.FolderPath)
                ? _config.FolderPath
                : null;
            string folder = FolderBrowser.ShowDialog(this, "Selecione uma Pasta com Vídeos/Imagens", initial);
            if (string.IsNullOrEmpty(folder)) return;

            _config.FolderPath = folder;
            _config.LastVideoPath = string.Empty;
            _config.AddFolderToHistory(folder);
            _config.Save();

            SetSelectedPath("Pasta: " + folder);
            _playlist.LoadFolder(folder);
            RefreshPlaylistUI();
            if (_kioskWindow != null && !_kioskWindow.IsClosingOrClosed && _kioskWindow.IsLoaded && _kioskWindow.IsPlaying) {
                _kioskWindow.LoadCurrentVideo();
            }
        }

        public void PositionControlWindowOppositeKioskIfMultiMonitor() {
            if (_isClosing || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            if (Dispatcher.Thread != System.Threading.Thread.CurrentThread) {
                Dispatcher.BeginInvoke(new Action(PositionControlWindowOppositeKioskIfMultiMonitor));
                return;
            }
            if (!IsVisible) return;
            int targetIdx = _config != null ? _config.TargetDisplayIndex : -1;
            DisplayHelper.PositionWindowOppositeDisplay(this, targetIdx);
        }

        public void OpenKioskStandby() {
            if (_isClosing) return;
            if (_kioskWindow == null || _kioskWindow.IsClosingOrClosed) {
                _kioskWindow = new KioskPlayerWindow(_playlist, _config, _pairingService, _sessionManager, null);
                AttachKioskWindow(_kioskWindow);
                App.SetKioskWindow(_kioskWindow);
            }
            PositionControlWindowOppositeKioskIfMultiMonitor();
            _kioskWindow.ShowStandbyScreen();
            if (!_kioskWindow.IsVisible) _kioskWindow.Show();
            _kioskWindow.Activate();
            _kioskWindow.Focus();
            Keyboard.Focus(_kioskWindow);
            UpdatePlayButton(false);
        }

        public void StartKioskPlayback(string initialFilePath = null) {
            if (_isClosing) return;
            bool created = false;
            if (_kioskWindow == null || _kioskWindow.IsClosingOrClosed) {
                _kioskWindow = new KioskPlayerWindow(_playlist, _config, _pairingService, _sessionManager, initialFilePath);
                AttachKioskWindow(_kioskWindow);
                App.SetKioskWindow(_kioskWindow);
                created = true;
            }

            PositionControlWindowOppositeKioskIfMultiMonitor();
            if (!_kioskWindow.IsVisible) _kioskWindow.Show();
            _kioskWindow.Activate();
            _kioskWindow.Focus();
            Keyboard.Focus(_kioskWindow);
            if (!string.IsNullOrEmpty(initialFilePath)) {
                if (!created) _kioskWindow.PlayVideo(initialFilePath);
            } else if (!_kioskWindow.IsPlaying) {
                _kioskWindow.LoadCurrentVideo();
            }
            UpdatePlayButton(_kioskWindow.IsPlaying);
        }

        private void UpdatePlayButton(bool isPlaying) {
            if (_btnCtrlPlayPause != null) {
                _btnCtrlPlayPause.Content = UiStyles.CreateVectorIcon(
                    isPlaying ? UiStyles.IconPause : UiStyles.IconPlay,
                    Brushes.White,
                    16,
                    1.9,
                    false);
                _btnCtrlPlayPause.ToolTip = isPlaying ? "Pausar exibição" : "Iniciar ou continuar exibição em tela cheia";
            }
            RefreshMonitorDisplay();
        }

        private void AttachKioskWindow(KioskPlayerWindow window) {
            if (window == null) return;
            window.PlaybackStateChanged += (path, isPlaying) => {
                if (_isClosing || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
                Dispatcher.BeginInvoke(new Action(() => {
                    if (_isClosing || Dispatcher.HasShutdownStarted) return;
                    UpdatePlayButton(isPlaying);
                    UpdatePlaylistSelection();
                }));
            };
            window.MuteStateChanged += (muted) => {
                if (_isClosing || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
                Dispatcher.BeginInvoke(new Action(() => {
                    if (_isClosing || Dispatcher.HasShutdownStarted) return;
                    _config.Muted = muted;
                    UpdateAudioVisual();
                }));
            };
            window.Closed += (s, e) => {
                if (object.ReferenceEquals(_kioskWindow, s)) {
                    _kioskWindow = null;
                    App.SetKioskWindow(null);
                }
                if (_isClosing || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
                UpdatePlayButton(false);
                if (WindowState == WindowState.Minimized) {
                    WindowState = WindowState.Normal;
                }
                Activate();
                Focus();
                Keyboard.Focus(this);
            };
        }

        private void RefreshPlaylistUI() {
            if (_lstVideos == null) return;

            var files = _playlist.AllFiles;
            int videoCount = 0;
            int imageCount = 0;
            for (int i = 0; i < files.Count; i++) {
                if (PlaylistManager.IsImageFile(files[i])) imageCount++;
                else videoCount++;
            }

            if (_lblFolderStats != null) {
                if (files.Count == 0 && _config != null && !string.IsNullOrEmpty(_config.FolderPath)) {
                    _lblFolderStats.Text = "Pasta configurada está vazia";
                    _lblFolderStats.Foreground = Theme.WarningBrush;
                } else {
                    _lblFolderStats.Text = string.Format("{0} mídias ({1} vídeos, {2} imagens)",
                        files.Count, videoCount, imageCount);
                    _lblFolderStats.Foreground = Theme.TextSecondaryBrush;
                }
            }

            string focusPath = !string.IsNullOrEmpty(_preferredSelectedFilePath) ? _preferredSelectedFilePath : _playlist.Current;
            int curIdx = FindPathIndex(files, focusPath);
            if (curIdx >= 0 && curIdx < files.Count) {
                _currentPage = curIdx / _playlistPageSize;
            } else {
                _currentPage = 0;
            }

            RenderPlaylistPage();
        }

        private void RenderPlaylistPage() {
            if (_lstVideos == null) return;
            var files = _playlist.AllFiles;
            string folder = !string.IsNullOrEmpty(_playlist.FolderPath) ? _playlist.FolderPath : (_config != null ? _config.FolderPath : string.Empty);
            DateTime localNow = DateTime.Now;

            _suppressListSelection = true;
            try {
                _lstVideos.Items.Clear();

                int total = files.Count;
                int totalPages = Math.Max(1, (total + _playlistPageSize - 1) / _playlistPageSize);
                if (_currentPage >= totalPages) _currentPage = totalPages - 1;
                if (_currentPage < 0) _currentPage = 0;

                int start = _currentPage * _playlistPageSize;
                int end = Math.Min(total, start + _playlistPageSize);

                for (int i = start; i < end; i++) {
                    string f = files[i];
                    string fname = Path.GetFileName(f);
                    bool isImg = PlaylistManager.IsImageFile(f);
                    bool isDisabled = PlaylistRulesStore.IsDisabled(folder, fname);
                    MediaScheduleRule sched = PlaylistRulesStore.GetSchedule(folder, fname);
                    bool hasSchedule = sched != null && sched.Enabled;
                    bool isScheduledNow = !hasSchedule || PlaylistRulesStore.IsScheduleActiveAt(sched, localNow);

                    var rowGrid = new Grid();
                    rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    var idxPill = new Border {
                        Background = Theme.NeutralBrush(),
                        CornerRadius = new CornerRadius(4),
                        Padding = new Thickness(5, 1, 5, 1),
                        Margin = new Thickness(0, 0, 8, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    idxPill.Child = new TextBlock {
                        Text = string.Format(CultureInfo.InvariantCulture, "{0:D2}", i + 1),
                        FontSize = 9.8,
                        FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Theme.TextSecondaryBrush
                    };
                    Grid.SetColumn(idxPill, 0);
                    rowGrid.Children.Add(idxPill);

                    var typeIcon = UiStyles.CreateVectorIcon(
                        isImg ? UiStyles.IconImage : UiStyles.IconVideo,
                        Theme.TextSecondaryBrush,
                        12,
                        1.6,
                        false);
                    typeIcon.Margin = new Thickness(0, 0, 6, 0);
                    Grid.SetColumn(typeIcon, 1);
                    rowGrid.Children.Add(typeIcon);

                    var lblName = new TextBlock {
                        Text = fname,
                        FontSize = 11.2,
                        Foreground = Theme.TextPrimary,
                        Opacity = isDisabled ? 0.52 : (hasSchedule && !isScheduledNow ? 0.65 : 1.0),
                        VerticalAlignment = VerticalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    };
                    Grid.SetColumn(lblName, 2);
                    rowGrid.Children.Add(lblName);

                    var badgesPanel = new StackPanel {
                        Orientation = Orientation.Horizontal,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(6, 0, 0, 0)
                    };
                    if (isDisabled) {
                        var bPaused = UiStyles.CreateStatusBadge("Pausado", Theme.WarningTint, Theme.Warning, Theme.Warning, 9.0, new Thickness(5, 1, 5, 1));
                        bPaused.Margin = new Thickness(0, 0, 4, 0);
                        badgesPanel.Children.Add(bPaused);
                    }
                    if (hasSchedule) {
                        var bSched = isScheduledNow
                            ? UiStyles.CreateStatusBadge("Agendado", Color.FromArgb(30, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B), Theme.Accent, Theme.Accent, 9.0, new Thickness(5, 1, 5, 1))
                            : UiStyles.CreateStatusBadge("Fora do horário", Theme.WarningTint, Theme.Warning, Theme.Warning, 9.0, new Thickness(5, 1, 5, 1));
                        badgesPanel.Children.Add(bSched);
                    }
                    Grid.SetColumn(badgesPanel, 3);
                    rowGrid.Children.Add(badgesPanel);

                    string capturedPath = f;
                    int capturedIndex = i;
                    bool capturedDisabled = isDisabled;
                    var inlineActions = new StackPanel {
                        Orientation = Orientation.Horizontal,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(6, 0, 0, 0),
                        Visibility = Visibility.Collapsed,
                        Tag = "inlineActions"
                    };

                    var btnMoveUp = new Button {
                        Content = new TextBlock { Text = "↑", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = Theme.TextPrimary },
                        Width = 20,
                        Height = 20,
                        Padding = new Thickness(0),
                        Margin = new Thickness(0, 0, 3, 0),
                        Focusable = false,
                        IsEnabled = i > 0,
                        ToolTip = "Mover mídia para cima na playlist",
                        Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 5, new Thickness(0), Theme.Border)
                    };
                    btnMoveUp.Click += (bs, be) => { be.Handled = true; MovePlaylistItem(capturedIndex, -1); };
                    inlineActions.Children.Add(btnMoveUp);

                    var btnMoveDown = new Button {
                        Content = new TextBlock { Text = "↓", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = Theme.TextPrimary },
                        Width = 20,
                        Height = 20,
                        Padding = new Thickness(0),
                        Margin = new Thickness(0, 0, 3, 0),
                        Focusable = false,
                        IsEnabled = i < total - 1,
                        ToolTip = "Mover mídia para baixo na playlist",
                        Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 5, new Thickness(0), Theme.Border)
                    };
                    btnMoveDown.Click += (bs, be) => { be.Handled = true; MovePlaylistItem(capturedIndex, 1); };
                    inlineActions.Children.Add(btnMoveDown);

                    var btnToggleDisable = UiStyles.CreateGhostButton(capturedDisabled ? "Ativar" : "Pausar", 20);
                    btnToggleDisable.FontSize = 9.5;
                    btnToggleDisable.Padding = new Thickness(6, 0, 6, 0);
                    btnToggleDisable.Margin = new Thickness(0, 0, 4, 0);
                    btnToggleDisable.ToolTip = capturedDisabled ? "Reativar esta mídia na playlist" : "Pausar esta mídia (pular na playlist sem apagar o arquivo)";
                    btnToggleDisable.Click += (bs, be) => { be.Handled = true; TogglePlaylistItemDisabled(capturedPath, !capturedDisabled); };
                    inlineActions.Children.Add(btnToggleDisable);

                    var btnInlinePreview = UiStyles.CreateDeepBlueButton("Preview", 20, UiStyles.IconPlay);
                    btnInlinePreview.FontSize = 9.8;
                    btnInlinePreview.Padding = new Thickness(7, 0, 7, 0);
                    btnInlinePreview.Margin = new Thickness(0, 0, 4, 0);
                    btnInlinePreview.ToolTip = "Abrir janela de pré-visualização desta mídia";
                    btnInlinePreview.Click += (bs, be) => OpenMediaPreview(capturedPath);
                    inlineActions.Children.Add(btnInlinePreview);

                    var btnInlineDel = new Button {
                        Width = 20,
                        Height = 20,
                        Padding = new Thickness(0),
                        Focusable = false,
                        ToolTip = "Apagar este arquivo do computador",
                        Content = UiStyles.CreateVectorIcon(UiStyles.IconTrash, Theme.DangerBrush, 11, 1.8, false),
                        Style = UiStyles.CreateModernButtonStyle(
                            Theme.DangerTint,
                            Color.FromArgb(65, Theme.Danger.R, Theme.Danger.G, Theme.Danger.B),
                            Color.FromArgb(95, Theme.Danger.R, Theme.Danger.G, Theme.Danger.B),
                            Theme.Danger,
                            5,
                            new Thickness(0),
                            Color.FromArgb(90, Theme.Danger.R, Theme.Danger.G, Theme.Danger.B))
                    };
                    btnInlineDel.Click += (bs, be) => DeleteMediaFile(capturedPath);
                    inlineActions.Children.Add(btnInlineDel);

                    Grid.SetColumn(inlineActions, 4);
                    rowGrid.Children.Add(inlineActions);

                    var lbi = new ListBoxItem {
                        Content = rowGrid,
                        Tag = i
                    };
                    _lstVideos.Items.Add(lbi);
                }

                if (_playlistPagerBar != null) {
                    if (total > _playlistPageSize) {
                        _playlistPagerBar.Visibility = Visibility.Visible;
                        if (_lblPageInfo != null) {
                            _lblPageInfo.Text = string.Format("Página {0} de {1}  ({2}–{3} de {4})",
                                _currentPage + 1, totalPages, start + 1, end, total);
                        }
                        if (_btnPagePrev != null) _btnPagePrev.IsEnabled = _currentPage > 0;
                        if (_btnPageNext != null) _btnPageNext.IsEnabled = _currentPage < totalPages - 1;
                    } else {
                        _playlistPagerBar.Visibility = Visibility.Collapsed;
                    }
                }

                string selectedTarget = !string.IsNullOrEmpty(_preferredSelectedFilePath) ? _preferredSelectedFilePath : _playlist.Current;
                _preferredSelectedFilePath = null;
                int activeIdx = FindPathIndex(files, selectedTarget);
                if (activeIdx >= start && activeIdx < end) {
                    int localIdx = activeIdx - start;
                    if (localIdx >= 0 && localIdx < _lstVideos.Items.Count) {
                        _lstVideos.SelectedIndex = localIdx;
                    }
                }
            } finally {
                _suppressListSelection = false;
            }
        }

        private void MovePlaylistItem(int index, int delta) {
            var all = _playlist.AllFiles;
            int target = index + delta;
            if (index < 0 || index >= all.Count || target < 0 || target >= all.Count) return;

            string folder = !string.IsNullOrEmpty(_playlist.FolderPath) ? _playlist.FolderPath : (_config != null ? _config.FolderPath : string.Empty);
            if (string.IsNullOrEmpty(folder)) return;

            var order = new System.Collections.Generic.List<string>(all.Count);
            for (int i = 0; i < all.Count; i++) {
                order.Add(Path.GetFileName(all[i]));
            }
            string movedName = order[index];
            order[index] = order[target];
            order[target] = movedName;

            _preferredSelectedFilePath = all[index];
            _currentPage = target / _playlistPageSize;
            PlaylistRulesStore.SetOrder(folder, order);
            _playlist.ReloadRules();
            RefreshPlaylistUI();
        }

        private void TogglePlaylistItemDisabled(string filePath, bool disabled) {
            if (string.IsNullOrEmpty(filePath)) return;
            string folder = !string.IsNullOrEmpty(_playlist.FolderPath) ? _playlist.FolderPath : (_config != null ? _config.FolderPath : string.Empty);
            if (string.IsNullOrEmpty(folder)) return;

            _preferredSelectedFilePath = filePath;
            PlaylistRulesStore.SetDisabled(folder, Path.GetFileName(filePath), disabled);
            _playlist.ReloadRules();
            RefreshPlaylistUI();
        }

        private void DeleteMediaFile(string filePath) {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;
            string filename = Path.GetFileName(filePath);
            var confirm = UiStyles.ShowThemedMessage(
                this,
                string.Format("Tem certeza que deseja apagar o arquivo '{0}'?\nEsta ação remove o arquivo da pasta do Totem.", filename),
                "Confirmar Exclusão",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            try {
                if (_previewWindow != null &&
                    string.Equals(_previewFilePath, filePath, StringComparison.OrdinalIgnoreCase)) {
                    try { _previewWindow.Close(); } catch { }
                    _previewWindow = null;
                    _previewFilePath = null;
                }

                if (_kioskWindow != null && !_kioskWindow.IsClosingOrClosed && _kioskWindow.IsLoaded &&
                    string.Equals(_kioskWindow.CurrentVideoPath, filePath, StringComparison.OrdinalIgnoreCase)) {
                    _kioskWindow.Stop();
                }

                File.Delete(filePath);

                string folder = !string.IsNullOrEmpty(_playlist.FolderPath) ? _playlist.FolderPath : _config.FolderPath;
                if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder)) {
                    _playlist.LoadFolder(folder, null);
                }
                if (string.Equals(_config.LastVideoPath, filePath, StringComparison.OrdinalIgnoreCase)) {
                    _config.LastVideoPath = _playlist.Current ?? string.Empty;
                    _config.Save();
                }
                RefreshPlaylistUI();
                SetSelectedPath(!string.IsNullOrEmpty(_playlist.Current)
                    ? _playlist.Current
                    : (!string.IsNullOrEmpty(folder) ? ("Pasta: " + folder) : null));
                RefreshMonitorDisplay();
            } catch (Exception ex) {
                UiStyles.ShowThemedMessage(this, "Não foi possível apagar o arquivo:\n" + ex.Message, "Erro ao Apagar", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void UpdatePlaylistSelection() {
            if (_lstVideos == null) return;
            var files = _playlist.AllFiles;
            int idx = FindPathIndex(files, _playlist.Current);
            if (idx < 0 || idx >= files.Count) return;

            int targetPage = idx / _playlistPageSize;
            if (targetPage != _currentPage) {
                _currentPage = targetPage;
                RenderPlaylistPage();
                return;
            }

            int localIdx = idx - (_currentPage * _playlistPageSize);
            if (localIdx >= 0 && localIdx < _lstVideos.Items.Count) {
                _suppressListSelection = true;
                try {
                    _lstVideos.SelectedIndex = localIdx;
                    _lstVideos.ScrollIntoView(_lstVideos.SelectedItem);
                } finally {
                    _suppressListSelection = false;
                }
            }
        }

        private void ApplyStartupMode(StartupModeKind mode) {
            if (_applyingMode) return;
            _applyingMode = true;

            try {
                string err;
                if (StartupEngine.ApplyStartupMode(mode, out err)) {
                    _config.StartupMode = mode;
                    _config.Save();
                } else {
                    UiStyles.ShowThemedMessage(this, "Não foi possível aplicar o modo de inicialização:\n\n" + err, "Inicialização", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            } catch (Exception ex) {
                UiStyles.ShowThemedMessage(this, "Erro ao configurar inicialização: " + ex.Message, "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            } finally {
                _applyingMode = false;
                SyncStartupModeUi();
            }
        }

        private static int SnapImageSecondsToStep5(int value) {
            if (value <= 0) return 10;
            int snapped = ((value + 2) / 5) * 5;
            if (snapped < 5) snapped = 5;
            if (snapped > 45) snapped = 45;
            return snapped;
        }

        private void ShowImageDurationSettingsDialog() {
            var win = new Window {
                Title = "Tempo de Exibição das Imagens",
                Width = 480,
                Height = 420,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Background = Theme.WindowBg,
                Foreground = Theme.TextPrimary
            };
            UiStyles.ApplyNotionWindowDefaults(win);

            var root = new Grid { Margin = new Thickness(14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var lblDesc = new TextBlock {
                Text = "Defina por quantos segundos cada imagem fica visível no loop da pasta (de 5s em 5s, até 45s).",
                FontSize = 11.5,
                Foreground = Theme.TextSecondaryBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            };
            Grid.SetRow(lblDesc, 0);
            root.Children.Add(lblDesc);

            int selectedDefault = SnapImageSecondsToStep5(_config.ImageDisplaySeconds);
            var defaultCard = UiStyles.CreateCard(new Thickness(10, 8, 10, 8), 6);
            defaultCard.Margin = new Thickness(0, 0, 0, 10);
            var defaultStack = new StackPanel();
            defaultStack.Children.Add(new TextBlock {
                Text = "TEMPO PADRÃO DE EXIBIÇÃO DE IMAGENS",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 6)
            });

            var presetsWrap = new WrapPanel();
            int[] presets = new int[] { 5, 10, 15, 20, 25, 30, 35, 40, 45 };
            for (int i = 0; i < presets.Length; i++) {
                int secVal = presets[i];
                var rad = new RadioButton {
                    GroupName = "DefaultImgDur",
                    Content = string.Format("{0}s", secVal),
                    IsChecked = secVal == selectedDefault,
                    Padding = new Thickness(8, 4, 8, 4),
                    Margin = new Thickness(0, 0, 4, 4),
                    Style = UiStyles.CreateModeSegmentStyle()
                };
                rad.Click += (s, e) => { selectedDefault = secVal; };
                presetsWrap.Children.Add(rad);
            }
            defaultStack.Children.Add(presetsWrap);
            defaultCard.Child = defaultStack;
            Grid.SetRow(defaultCard, 1);
            root.Children.Add(defaultCard);

            var listCard = UiStyles.CreateCard(new Thickness(10, 8, 10, 8), 6);
            var listGrid = new Grid();
            listGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            listGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            listGrid.Children.Add(new TextBlock {
                Text = "TEMPO INDIVIDUAL POR IMAGEM NA PASTA",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 6)
            });

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var rowsHost = new StackPanel();
            var pendingOverrides = new System.Collections.Generic.Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            var imgFiles = new System.Collections.Generic.List<string>();
            var allFiles = _playlist.AllFiles;
            for (int i = 0; i < allFiles.Count; i++) {
                if (PlaylistManager.IsImageFile(allFiles[i])) {
                    imgFiles.Add(allFiles[i]);
                }
            }

            if (imgFiles.Count == 0) {
                rowsHost.Children.Add(new TextBlock {
                    Text = "Nenhuma imagem encontrada na pasta selecionada.",
                    FontSize = 11.5,
                    Foreground = Theme.TextMutedBrush,
                    Margin = new Thickness(4, 6, 4, 6)
                });
            } else {
                for (int i = 0; i < imgFiles.Count; i++) {
                    string fname = Path.GetFileName(imgFiles[i]);
                    int curVal = 0;
                    if (_config.ImageDurations != null && _config.ImageDurations.ContainsKey(fname)) {
                        curVal = SnapImageSecondsToStep5(_config.ImageDurations[fname]);
                    }
                    pendingOverrides[fname] = curVal;

                    var rGrid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                    rGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    rGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    var lblFile = new TextBlock {
                        Text = fname,
                        FontSize = 11.5,
                        Foreground = Theme.TextPrimary,
                        VerticalAlignment = VerticalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        Margin = new Thickness(0, 0, 8, 0),
                        ToolTip = fname
                    };
                    Grid.SetColumn(lblFile, 0);
                    rGrid.Children.Add(lblFile);

                    var stepper = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    var lblStep = new TextBlock {
                        Text = curVal <= 0 ? "Padrão" : string.Format("{0}s", curVal),
                        FontSize = 11,
                        FontFamily = new FontFamily("Consolas"),
                        FontWeight = FontWeights.SemiBold,
                        Foreground = curVal <= 0 ? Theme.TextSecondaryBrush : Theme.AccentBrush,
                        Width = 52,
                        TextAlignment = TextAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };

                    var btnPrev = new Button {
                        Content = new TextBlock { Text = "‹", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = Theme.TextPrimary, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                        Width = 22,
                        Height = 22,
                        Focusable = false,
                        Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 5, new Thickness(0), Theme.Border)
                    };
                    var btnNext = new Button {
                        Content = new TextBlock { Text = "›", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = Theme.TextPrimary, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                        Width = 22,
                        Height = 22,
                        Focusable = false,
                        Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 5, new Thickness(0), Theme.Border)
                    };

                    string capturedName = fname;
                    btnPrev.Click += (s, e) => {
                        int v = pendingOverrides[capturedName];
                        v = (v <= 0) ? 0 : (v <= 5 ? 0 : v - 5);
                        pendingOverrides[capturedName] = v;
                        lblStep.Text = v <= 0 ? "Padrão" : string.Format("{0}s", v);
                        lblStep.Foreground = v <= 0 ? Theme.TextSecondaryBrush : Theme.AccentBrush;
                    };
                    btnNext.Click += (s, e) => {
                        int v = pendingOverrides[capturedName];
                        v = (v <= 0) ? 5 : Math.Min(45, v + 5);
                        pendingOverrides[capturedName] = v;
                        lblStep.Text = string.Format("{0}s", v);
                        lblStep.Foreground = Theme.AccentBrush;
                    };

                    stepper.Children.Add(btnPrev);
                    stepper.Children.Add(lblStep);
                    stepper.Children.Add(btnNext);
                    Grid.SetColumn(stepper, 1);
                    rGrid.Children.Add(stepper);
                    rowsHost.Children.Add(rGrid);
                }
            }

            scroll.Content = rowsHost;
            Grid.SetRow(scroll, 1);
            listGrid.Children.Add(scroll);
            listCard.Child = listGrid;
            Grid.SetRow(listCard, 2);
            root.Children.Add(listCard);

            var bottomBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var btnCancel = UiStyles.CreateGhostButton("Cancelar", 30);
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.Click += (s, e) => win.Close();
            bottomBtns.Children.Add(btnCancel);

            var btnSave = UiStyles.CreatePrimaryButton("Salvar", 30, UiStyles.IconSave);
            btnSave.Click += (s, e) => {
                _config.ImageDisplaySeconds = selectedDefault;
                if (_config.ImageDurations == null) {
                    _config.ImageDurations = new System.Collections.Generic.Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                }
                foreach (var kv in pendingOverrides) {
                    if (kv.Value <= 0) _config.ImageDurations.Remove(kv.Key);
                    else _config.ImageDurations[kv.Key] = kv.Value;
                }
                _config.Save();
                win.Close();
            };
            bottomBtns.Children.Add(btnSave);
            Grid.SetRow(bottomBtns, 3);
            root.Children.Add(bottomBtns);

            UiStyles.ApplyNotionChrome(win, win.Title, root, false, false);
            win.ShowDialog();
        }

        private void SyncStartupModeUi() {
            StartupModeKind active = StartupEngine.GetActiveStartupMode();

            if (_radModeOff != null) _radModeOff.IsChecked = active == StartupModeKind.Normal;
            if (_radModeKiosk != null) _radModeKiosk.IsChecked = active == StartupModeKind.Kiosk;
            if (_radModeDesktop != null) _radModeDesktop.IsChecked = active == StartupModeKind.Task;

            if (_badgeShell != null) {
                switch (active) {
                    case StartupModeKind.Kiosk:
                        UiStyles.UpdateStatusBadge(_badgeShell, Theme.SuccessTint, Theme.Success, Theme.Success, "Kiosk Ativo");
                        if (_lblStartupModeDesc != null) _lblStartupModeDesc.Text = "Substitui o Windows Explorer no logon e abre em tela cheia exclusiva.";
                        break;
                    case StartupModeKind.Task:
                        UiStyles.UpdateStatusBadge(_badgeShell, Color.FromArgb(28, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B), Theme.Accent, Theme.Accent, "Área de Trabalho Ativa");
                        if (_lblStartupModeDesc != null) _lblStartupModeDesc.Text = "Carrega o Windows normalmente e inicia o Player em tela cheia após alguns segundos.";
                        break;
                    default:
                        UiStyles.UpdateStatusBadge(_badgeShell, Theme.DangerTint, Theme.Danger, Theme.Danger, "Inicialização Desativada");
                        if (_lblStartupModeDesc != null) _lblStartupModeDesc.Text = "O Player não é iniciado automaticamente no logon do usuário.";
                        break;
                }
            }
        }

        private void SetLoopMode(bool playlistMode) {
            _config.PlaylistMode = playlistMode;
            _config.Save();
            SyncLoopModeUi();
            RefreshMonitorDisplay();
        }

        private void SyncLoopModeUi() {
            bool playlistMode = _config.PlaylistMode;
            if (_radCtrlLoopPlaylist != null) _radCtrlLoopPlaylist.IsChecked = playlistMode;
            if (_radCtrlLoopSingle != null) _radCtrlLoopSingle.IsChecked = !playlistMode;
        }

        private void SetMuted(bool muted) {
            _config.Muted = muted;
            _config.Save();
            if (_kioskWindow != null) {
                _kioskWindow.SetMuted(muted);
            }
            UpdateAudioVisual();
        }

        private void UpdateAudioVisual() {
            if (_btnCtrlMute == null) return;
            bool muted = _config.Muted;
            _btnCtrlMute.Content = UiStyles.CreateVectorIcon(
                muted ? UiStyles.IconVolumeOff : UiStyles.IconVolumeOn,
                muted ? Theme.DangerBrush : Theme.SuccessBrush,
                15,
                1.85,
                false);
            _btnCtrlMute.ToolTip = muted ? "Som desativado (Mudo) — Clique para ativar" : "Som ativo — Clique para silenciar";
        }

        private void UpdateStandbyToggleButton(bool kioskOpen) {
            if (_btnStandbyToggle == null) return;
            if (_lastStandbyOpenState.HasValue && _lastStandbyOpenState.Value == kioskOpen) return;
            _lastStandbyOpenState = kioskOpen;

            var templateSource = kioskOpen
                ? UiStyles.CreateDangerButton("Fechar", 30, UiStyles.IconMonitor)
                : UiStyles.CreateDeepBlueButton("Modo de Espera", 30, UiStyles.IconMonitor);
            _btnStandbyToggle.Style = templateSource.Style;
            _btnStandbyToggle.Content = templateSource.Content;
            _btnStandbyToggle.ToolTip = kioskOpen
                ? "Fecha a janela de modo de espera / tela cheia (Esc para voltar)"
                : "Abre a tela cheia em modo de espera aguardando envio de mídia pelo VKS Remote (Esc para voltar)";
        }

        private void RefreshMonitorDisplay() {
            if (_lblMonitorFileName == null) return;

            StatusResponse status = null;
            bool kioskLoaded = _kioskWindow != null && _kioskWindow.IsLoaded;
            if (kioskLoaded) {
                try { status = _kioskWindow.GetStatus(); } catch { status = null; }
            }

            bool isPlaying = status != null && status.IsPlaying;
            string playlistCurrent = _playlist.Current;
            string activePath = (status != null && !string.IsNullOrEmpty(status.CurrentFile))
                ? status.CurrentFile
                : (!string.IsNullOrEmpty(playlistCurrent) ? playlistCurrent : _config.LastVideoPath);

            UpdateStandbyToggleButton(kioskLoaded);

            if (_badgeMonitorStatus != null) {
                string nextBadgeState = isPlaying ? "REPRODUZINDO" : (kioskLoaded ? "PAUSADO" : "PARADO");
                if (!string.Equals(_lastMonitorBadgeState, nextBadgeState, StringComparison.Ordinal)) {
                    _lastMonitorBadgeState = nextBadgeState;
                    if (isPlaying) {
                        UiStyles.UpdateStatusBadge(_badgeMonitorStatus, Theme.SuccessTint, Theme.Success, Theme.Success, "REPRODUZINDO");
                    } else if (kioskLoaded) {
                        UiStyles.UpdateStatusBadge(_badgeMonitorStatus, Theme.WarningTint, Theme.Warning, Theme.Warning, "PAUSADO");
                    } else {
                        UiStyles.UpdateStatusBadge(_badgeMonitorStatus, Theme.Neutral, Theme.TextMuted, Theme.TextMuted, "PARADO");
                    }
                }
            }

            bool hasActiveFile = false;
            if (!string.IsNullOrEmpty(activePath)) {
                if ((kioskLoaded && status != null && string.Equals(activePath, status.CurrentFile, StringComparison.OrdinalIgnoreCase)) ||
                    string.Equals(activePath, playlistCurrent, StringComparison.OrdinalIgnoreCase)) {
                    hasActiveFile = true;
                } else {
                    if (!string.Equals(_lastVerifiedActivePath, activePath, StringComparison.OrdinalIgnoreCase)) {
                        _lastVerifiedActivePath = activePath;
                        _lastVerifiedActiveExists = File.Exists(activePath);
                    }
                    hasActiveFile = _lastVerifiedActiveExists;
                }
            }
            if (hasActiveFile) {
                _lblMonitorFileName.Text = Path.GetFileName(activePath);
            } else {
                _lblMonitorFileName.Text = "Nenhuma mídia selecionada";
            }

            string posText = status != null && !string.IsNullOrEmpty(status.PositionText) ? status.PositionText : "00:00";
            string durText = status != null && !string.IsNullOrEmpty(status.DurationText) ? status.DurationText : "00:00";

            if (_lblTimeProgress != null) {
                _lblTimeProgress.Text = string.Format("{0} / {1}", posText, durText);
            }

            if (_progressTrack != null && _progressFill != null) {
                double trackW = _progressTrack.ActualWidth;
                if (trackW > 0 && status != null && status.DurationSeconds > 0) {
                    double ratio = Math.Max(0.0, Math.Min(1.0, status.PositionSeconds / status.DurationSeconds));
                    _progressFill.Width = trackW * ratio;
                } else {
                    _progressFill.Width = 0;
                }
            }
        }

        public void UpdateTotemNameFromRemote(string newName) {
            if (string.IsNullOrEmpty(newName)) return;
            if (_isClosing || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            Dispatcher.BeginInvoke(new Action(() => {
                if (_isClosing || Dispatcher.HasShutdownStarted) return;
                if (_lblHeaderPlayerTitle != null) _lblHeaderPlayerTitle.Text = "VKS Player : " + newName;
                if (_kioskWindow != null && !_kioskWindow.IsClosingOrClosed) _kioskWindow.RefreshStandbyInfo();
            }));
        }

        private void OnEditPlayerNameClick() {
            var dlg = new Window {
                Title = "Renomear VKS Player",
                Width = 380,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                Icon = UiStyles.GetAppIcon(),
                ShowInTaskbar = false
            };
            UiStyles.ApplyNotionWindowDefaults(dlg);

            var root = new StackPanel { Margin = new Thickness(18, 14, 18, 16) };
            root.Children.Add(new TextBlock {
                Text = "Nome do Player:",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 0, 0, 6)
            });

            string currentName = string.IsNullOrEmpty(_config.TotemName) ? "KIOSK TELA1" : _config.TotemName;
            var txtName = new TextBox {
                Text = currentName,
                Height = 30,
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 0, 14)
            };
            root.Children.Add(txtName);

            var btnRow = new StackPanel {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            var btnCancel = UiStyles.CreateGhostButton("Cancelar", 28);
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.Click += (s, e) => dlg.Close();

            var btnSave = UiStyles.CreateDeepBlueButton("Salvar", 28, UiStyles.IconSave);
            Action commitName = () => {
                string newName = (txtName.Text ?? "").Trim();
                if (string.IsNullOrEmpty(newName)) {
                    newName = "KIOSK TELA1";
                }
                _config.TotemName = newName;
                _config.Save();
                if (_lblHeaderPlayerTitle != null) {
                    _lblHeaderPlayerTitle.Text = "VKS Player : " + newName;
                }
                if (_kioskWindow != null && !_kioskWindow.IsClosingOrClosed) {
                    _kioskWindow.RefreshStandbyInfo();
                }
                dlg.Close();
            };
            btnSave.Click += (s, e) => commitName();
            txtName.KeyDown += (s, e) => {
                if (e.Key == Key.Enter) {
                    e.Handled = true;
                    commitName();
                } else if (e.Key == Key.Escape) {
                    e.Handled = true;
                    dlg.Close();
                }
            };

            btnRow.Children.Add(btnCancel);
            btnRow.Children.Add(btnSave);
            root.Children.Add(btnRow);

            dlg.Loaded += (s, e) => {
                txtName.Focus();
                txtName.SelectAll();
            };

            UiStyles.ApplyNotionChrome(dlg, dlg.Title, root, false, false);
            dlg.ShowDialog();
        }

        public void RefreshConfigFromRemote() {
            if (_isClosing || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            Dispatcher.BeginInvoke(new Action(() => {
                if (_isClosing || Dispatcher.HasShutdownStarted) return;
                _applyingMode = true;
                try {
                    SyncStartupModeUi();
                    SyncLoopModeUi();
                    PopulateTargetDisplayCombo();
                    UpdateAudioVisual();
                    UpdateFooterDisplayResolution();
                    RefreshMonitorDisplay();
                    if (_updateManager != null) _updateManager.UpdateScheduleState();
                } finally {
                    _applyingMode = false;
                }
            }));
        }

        private static string FormatSessionBadgeText(bool isActive, string clientName, string hostname, string ip, int priorityGraceSec) {
            if (!isActive) {
                if (priorityGraceSec > 0) {
                    return string.Format("Aguardando reconexão prioritária ({0}s)", priorityGraceSec);
                }
                return "Sessão Livre (Aguardando Conexão/Pareamento)";
            }
            string name = string.IsNullOrEmpty(clientName) ? "Usuario1" : clientName;
            var meta = new System.Collections.Generic.List<string>();
            if (!string.IsNullOrEmpty(hostname)) meta.Add(hostname);
            if (!string.IsNullOrEmpty(ip)) meta.Add(ip);
            if (meta.Count > 0) {
                return string.Format("Conectado: {0} ({1})", name, string.Join(" • ", meta.ToArray()));
            }
            return string.Format("Conectado: {0}", name);
        }

        private void OnPlaylistRefreshed() {
            if (_isClosing || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            Dispatcher.BeginInvoke(new Action(() => {
                if (_isClosing || Dispatcher.HasShutdownStarted) return;
                RefreshPlaylistUI();
                var files = _playlist.Files;
                if (files.Count == 0) {
                    SetSelectedPath(!string.IsNullOrEmpty(_config.FolderPath) ? ("Pasta: " + _config.FolderPath) : EmptyPathText);
                } else if (!string.IsNullOrEmpty(_playlist.Current)) {
                    SetSelectedPath(_playlist.Current);
                }
            }));
        }

        private void OnPinChanged(string newPin) {
            if (_isClosing || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            Dispatcher.BeginInvoke(new Action(() => {
                if (_isClosing || Dispatcher.HasShutdownStarted) return;
                if (_txtCurrentPin != null) {
                    _txtCurrentPin.Text = "PIN: " + FormatPin(newPin);
                }
            }));
        }

        private void OnSessionStateChanged(bool isActive, string clientName) {
            if (_isClosing || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            Dispatcher.BeginInvoke(new Action(() => {
                if (_isClosing || Dispatcher.HasShutdownStarted) return;
                RefreshSessionBadge(clientName);
            }));
        }

        private static string FormatTrustedDevicesText() {
            try {
                var clients = SyncConfig.LoadPairedClients();
                int count = 0;
                for (int i = 0; i < clients.Count; i++) {
                    if (IsPairedClientActiveUtc(clients[i])) count++;
                }
                if (count <= 0) return "Nenhum dispositivo confiado pareado";
                if (count == 1) return "Dispositivos confiados: 1 pareado";
                return string.Format("Dispositivos confiados: {0} pareados", count);
            } catch {
                return "Dispositivos confiados: --";
            }
        }

        private void RefreshSessionBadge(string fallbackClientName = null) {
            RefreshRecentConnectionsUI();
            if (_pairingService != null) {
                _pairingService.EnsurePinFresh();
            }
            if (_lblTrustedDevicesCount != null) {
                string trustedText = FormatTrustedDevicesText();
                if (!string.Equals(_lblTrustedDevicesCount.Text, trustedText, StringComparison.Ordinal)) {
                    _lblTrustedDevicesCount.Text = trustedText;
                }
            }
            if (_sessionBadge == null || _sessionManager == null) return;
            bool isActive = _sessionManager.IsSessionActive;
            int graceSec = isActive ? 0 : _sessionManager.PriorityGraceRemainingSeconds;
            bool isWarn = isActive || graceSec > 0;
            string text = FormatSessionBadgeText(
                isActive,
                isActive ? (_sessionManager.ActiveClientName ?? fallbackClientName) : null,
                isActive ? _sessionManager.ActiveClientHostname : null,
                isActive ? _sessionManager.ActiveClientIp : null,
                graceSec);
            string badgeKey = (isWarn ? "W|" : "S|") + text;
            if (!string.Equals(_lastSessionBadgeKey, badgeKey, StringComparison.Ordinal)) {
                _lastSessionBadgeKey = badgeKey;
                UiStyles.UpdateStatusBadge(
                    _sessionBadge,
                    isWarn ? Theme.WarningTint : Theme.SuccessTint,
                    isWarn ? Theme.Warning : Theme.Success,
                    isWarn ? Theme.Warning : Theme.Success,
                    text);
            }
        }

        public void PromptFirewallOnFirstRunIfNeeded() {
            if (_config == null || _config.FirewallPrompted) return;
            _config.FirewallPrompted = true;
            _config.Save();

            int httpPort = _config.EffectiveHttpPort;
            int udpPort = _config.DiscoveryPort;
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                bool configured = FirewallHelper.IsFirewallConfigured(httpPort, udpPort);
                if (configured) return;
                Dispatcher.BeginInvoke(new Action(() => {
                    if (_isClosing) return;
                    var res = UiStyles.ShowThemedMessage(
                        this,
                        string.Format(
                            "Deseja configurar as regras do Firewall do Windows para o VideoKioskSync Player?\n\n" +
                            "Isso libera as portas TCP {0}, UDP {1} e o executável em \"{2}\" para que o VideoKioskSync Remote possa encontrar e controlar este Player na rede.\n\n" +
                            "(Você também pode fazer isso a qualquer momento em Configurações.)",
                            httpPort, udpPort, StartupEngine.GetDeploymentFolder() ?? "C:\\Program Files\\VideoKioskSync"),
                        "Configuração do Firewall",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);
                    if (res == MessageBoxResult.Yes) {
                        string err;
                        if (FirewallHelper.ConfigureFirewall(httpPort, udpPort, StartupEngine.GetCurrentExePath(), out err)) {
                            UiStyles.ShowThemedMessage(this, "Regras do Firewall do Windows configuradas com sucesso!", "Firewall Configurado", MessageBoxButton.OK, MessageBoxImage.Information);
                        } else {
                            UiStyles.ShowThemedMessage(this, "Não foi possível configurar o Firewall:\n\n" + err, "Firewall", MessageBoxButton.OK, MessageBoxImage.Warning);
                        }
                    }
                }));
            });
        }

        private object BuildSettingsButtonContent() {
            var icon = UiStyles.CreateVectorIcon(UiStyles.IconSettings, Theme.TextPrimary, 14, 1.75, false);
            if (!_isFirewallPending) return icon;

            var grid = new Grid { Width = 30, Height = 30 };
            grid.Children.Add(icon);
            var dot = new Border {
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

        private void CheckPlayerFirewallPendingAsync() {
            int hp = _config.EffectiveHttpPort;
            int up = _config.DiscoveryPort;
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                bool ok = FirewallHelper.IsFirewallConfigured(hp, up);
                Dispatcher.BeginInvoke(new Action(() => {
                    if (_isClosing) return;
                    _isFirewallPending = !ok;
                    UpdatePlayerFirewallPendingIndicators();
                }));
            });
        }

        private void UpdatePlayerFirewallPendingIndicators() {
            if (_btnSettings != null) {
                _btnSettings.Content = BuildSettingsButtonContent();
                _btnSettings.ToolTip = _isFirewallPending
                    ? "Configurações do Player (1 pendência: Firewall do Windows)"
                    : "Configurações do Player (Rede, Atualizações e Sistema)";
            }
            if (_btnFooterFirewallPending != null) {
                _btnFooterFirewallPending.Visibility = _isFirewallPending ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void ShowSettingsDialog(string initialTab = "Rede & Firewall") {
            var dlg = new Window {
                Title = "Configurações — VideoKioskSync Player",
                Width = 660,
                Height = 460,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Background = Theme.WindowBg,
                Foreground = Theme.TextPrimary,
                Icon = UiStyles.GetAppIcon(),
                ShowInTaskbar = false
            };
            UiStyles.ApplyNotionWindowDefaults(dlg);

            var shell = new Grid { Margin = new Thickness(16, 12, 16, 12) };
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            shell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(175) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var navCard = UiStyles.CreateCard(new Thickness(8, 8, 8, 8), 8);
            var navStack = new StackPanel();
            navCard.Child = navStack;
            Grid.SetColumn(navCard, 0);
            body.Children.Add(navCard);

            var scroll = new ScrollViewer {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            var root = new StackPanel();
            scroll.Content = root;
            Grid.SetColumn(scroll, 2);
            body.Children.Add(scroll);

            Grid.SetRow(body, 0);
            shell.Children.Add(body);

            // --- CARD 1: REDE E PORTA HTTP ---
            var netCard = UiStyles.CreateCard(new Thickness(14, 12, 14, 12), 8);
            netCard.Margin = new Thickness(0, 0, 0, 12);
            var netStack = new StackPanel();
            netStack.Children.Add(UiStyles.CreateSectionHeader("REDE E PORTA HTTP", UiStyles.IconSliders, Theme.TextSecondaryBrush));

            var lblActive = new TextBlock {
                Text = string.Format("Em uso atualmente: HTTP :{0}  •  UDP :{1}", _config.EffectiveHttpPort, _config.DiscoveryPort),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 8, 0, 4)
            };
            netStack.Children.Add(lblActive);

            var lblPortDesc = new TextBlock {
                Text = "Porta HTTP do servidor (padrão 48899; fallback automático 48900–48909 se ocupada):",
                FontSize = 11.5,
                Foreground = Theme.TextSecondaryBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            };
            netStack.Children.Add(lblPortDesc);

            var portRow = new Grid();
            portRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            portRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            portRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            portRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            portRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var txtPort = new TextBox {
                Text = (_config.HttpPort > 0 ? _config.HttpPort : AppInfo.DefaultHttpPort).ToString(),
                Height = 30,
                Style = UiStyles.CreateModernTextBoxStyle()
            };
            Grid.SetColumn(txtPort, 0);
            portRow.Children.Add(txtPort);

            var btnDefaultPort = UiStyles.CreateGhostButton("Padrão", 30, UiStyles.IconRefresh);
            btnDefaultPort.ToolTip = "Restaurar porta padrão 48899";
            btnDefaultPort.Click += (s, e) => { txtPort.Text = AppInfo.DefaultHttpPort.ToString(); };
            Grid.SetColumn(btnDefaultPort, 2);
            portRow.Children.Add(btnDefaultPort);

            var btnApplyPort = UiStyles.CreateDeepBlueButton("Aplicar", 30, UiStyles.IconCheck);
            Grid.SetColumn(btnApplyPort, 4);
            portRow.Children.Add(btnApplyPort);

            netStack.Children.Add(portRow);
            netCard.Child = netStack;
            root.Children.Add(netCard);

            // --- CARD 2: FIREWALL DO WINDOWS ---
            var fwCard = UiStyles.CreateCard(new Thickness(14, 12, 14, 12), 8);
            fwCard.Margin = new Thickness(0, 0, 0, 12);
            var fwStack = new StackPanel();

            var fwTop = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var badgeFw = UiStyles.CreateStatusBadge("Verificando...", Theme.Neutral, Theme.Border, Theme.TextSecondary, 10.5, new Thickness(8, 2, 8, 2));
            DockPanel.SetDock(badgeFw, Dock.Right);
            fwTop.Children.Add(badgeFw);
            fwTop.Children.Add(UiStyles.CreateSectionHeader("FIREWALL DO WINDOWS", UiStyles.IconShield, Theme.TextSecondaryBrush));
            fwStack.Children.Add(fwTop);

            var lblFwDesc = new TextBlock {
                Text = string.Format("Libera as portas TCP {0}, UDP {1} e o executável do Player no Firewall do Windows (requer autorização de administrador).",
                    _config.EffectiveHttpPort, _config.DiscoveryPort),
                FontSize = 11.5,
                Foreground = Theme.TextSecondaryBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            };
            fwStack.Children.Add(lblFwDesc);

            var btnConfigureFw = UiStyles.CreateDeepBlueButton("Configurar Firewall", 30, UiStyles.IconShield);
            btnConfigureFw.HorizontalAlignment = HorizontalAlignment.Left;
            fwStack.Children.Add(btnConfigureFw);

            fwCard.Child = fwStack;
            root.Children.Add(fwCard);

            Action refreshFwStatus = () => {
                int hp = _config.EffectiveHttpPort;
                int up = _config.DiscoveryPort;
                lblFwDesc.Text = string.Format("Libera as portas TCP {0}, UDP {1} e o executável do Player no Firewall do Windows (requer autorização de administrador).", hp, up);
                System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                    bool ok = FirewallHelper.IsFirewallConfigured(hp, up);
                    dlg.Dispatcher.BeginInvoke(new Action(() => {
                        _isFirewallPending = !ok;
                        UpdatePlayerFirewallPendingIndicators();
                        if (ok) {
                            UiStyles.UpdateStatusBadge(badgeFw, Theme.SuccessTint, Theme.Success, Theme.Success, "Configurado");
                        } else {
                            UiStyles.UpdateStatusBadge(badgeFw, Theme.WarningTint, Theme.Warning, Theme.Warning, "Pendente");
                        }
                    }));
                });
            };
            refreshFwStatus();

            btnApplyPort.Click += (s, e) => {
                int newPort;
                if (!int.TryParse((txtPort.Text ?? "").Trim(), out newPort) || newPort < 1024 || newPort > 65535) {
                    UiStyles.ShowThemedMessage(dlg, "Informe uma porta válida entre 1024 e 65535.", "Porta Inválida", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                int actualPort;
                string err;
                if (App.RestartHttpServer(newPort, out actualPort, out err)) {
                    if (_lblHeaderHostInfo != null) {
                        _lblHeaderHostInfo.Text = string.Format("IP: {0}:{1} · Host: {2}", AppInfo.GetLocalLanIpAddress(), _config.EffectiveHttpPort, Environment.MachineName);
                    }
                    if (_kioskWindow != null && !_kioskWindow.IsClosingOrClosed) {
                        _kioskWindow.RefreshStandbyInfo();
                    }
                    lblActive.Text = string.Format("Em uso atualmente: HTTP :{0}  •  UDP :{1}", _config.EffectiveHttpPort, _config.DiscoveryPort);
                    refreshFwStatus();
                    UiStyles.ShowThemedMessage(dlg, string.Format("Porta HTTP atualizada para {0}. Se necessário, clique em \"Configurar Firewall\" para atualizar a regra.", actualPort), "Porta Atualizada", MessageBoxButton.OK, MessageBoxImage.Information);
                } else {
                    UiStyles.ShowThemedMessage(dlg, "Não foi possível abrir a porta " + newPort + ":\n" + err, "Erro de Porta", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            };

            btnConfigureFw.Click += (s, e) => {
                string fwErr;
                if (FirewallHelper.ConfigureFirewall(_config.EffectiveHttpPort, _config.DiscoveryPort, StartupEngine.GetCurrentExePath(), out fwErr)) {
                    _config.FirewallPrompted = true;
                    _config.Save();
                    refreshFwStatus();
                    UiStyles.ShowThemedMessage(dlg, "Regras do Firewall do Windows configuradas com sucesso!", "Firewall Configurado", MessageBoxButton.OK, MessageBoxImage.Information);
                } else {
                    refreshFwStatus();
                    UiStyles.ShowThemedMessage(dlg, "Não foi possível configurar o Firewall:\n\n" + fwErr, "Firewall", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };

            // --- CARD: ATUALIZAÇÕES ---
            var updCard = UiStyles.CreateCard(new Thickness(14, 12, 14, 12), 8);
            updCard.Margin = new Thickness(0, 0, 0, 14);
            var updStack = new StackPanel();

            var updTop = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var badgeUpd = UiStyles.CreateStatusBadge(
                "v" + AppInfo.Version,
                Theme.Neutral,
                Theme.Border,
                Theme.TextSecondary,
                10.5,
                new Thickness(8, 2, 8, 2));
            DockPanel.SetDock(badgeUpd, Dock.Right);
            updTop.Children.Add(badgeUpd);
            updTop.Children.Add(UiStyles.CreateSectionHeader("ATUALIZAÇÕES", UiStyles.IconRefresh, Theme.AccentLabelBrush));
            updStack.Children.Add(updTop);

            updStack.Children.Add(new TextBlock {
                Text = string.Format("Versão atual: {0} ({1})", AppInfo.DisplayVersion, AppInfo.Version),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 0, 0, 2)
            });

            var lblUpdStatus = new TextBlock {
                Text = "Ainda não verificado.",
                FontSize = 11.5,
                Foreground = Theme.TextSecondaryBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            };
            updStack.Children.Add(lblUpdStatus);

            var chkAutoUpdate = new CheckBox {
                Content = "Verificar automaticamente (ao abrir e a cada 6 horas)",
                IsChecked = _config.AutoCheckUpdates != false,
                Style = UiStyles.CreateNotionCheckBoxStyle(),
                Foreground = Theme.TextPrimary,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 8)
            };
            chkAutoUpdate.Checked += (s, e) => {
                _config.AutoCheckUpdates = true;
                _config.Save();
                if (_updateManager != null) _updateManager.UpdateScheduleState();
            };
            chkAutoUpdate.Unchecked += (s, e) => {
                _config.AutoCheckUpdates = false;
                _config.Save();
                if (_updateManager != null) _updateManager.UpdateScheduleState();
            };
            updStack.Children.Add(chkAutoUpdate);

            var offHoursRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            var chkOffHours = new CheckBox {
                Content = "Instalar automaticamente fora do horário às",
                IsChecked = _config.AutoInstallOffHours,
                Style = UiStyles.CreateNotionCheckBoxStyle(),
                Foreground = Theme.TextPrimary,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            var txtOffHoursTime = new TextBox {
                Text = SharedGitHubUpdateService.NormalizeInstallTime(_config.AutoInstallTime),
                Width = 62,
                Height = 26,
                FontSize = 11.5,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Style = UiStyles.CreateModernTextBoxStyle(),
                IsEnabled = _config.AutoInstallOffHours
            };
            var btnSaveTime = UiStyles.CreateGhostButton("Salvar", 26);
            btnSaveTime.Margin = new Thickness(6, 0, 0, 0);
            btnSaveTime.IsEnabled = _config.AutoInstallOffHours;

            Action saveOffHours = () => {
                int h, m;
                if (!SharedGitHubUpdateService.IsValidInstallTime(txtOffHoursTime.Text, out h, out m)) {
                    UiStyles.ShowThemedMessage(dlg, "Informe um horário válido no formato HH:mm (ex.: 03:00).", "Horário inválido", MessageBoxButton.OK, MessageBoxImage.Warning);
                    txtOffHoursTime.Text = SharedGitHubUpdateService.NormalizeInstallTime(_config.AutoInstallTime);
                    return;
                }
                _config.AutoInstallOffHours = chkOffHours.IsChecked == true;
                _config.AutoInstallTime = string.Format("{0:00}:{1:00}", h, m);
                txtOffHoursTime.Text = _config.AutoInstallTime;
                _config.Save();
                lblUpdStatus.Foreground = Theme.SuccessBrush;
                lblUpdStatus.Text = _config.AutoInstallOffHours
                    ? ("Instalação automática agendada para às " + _config.AutoInstallTime + ".")
                    : "Instalação automática fora do horário desativada.";
            };
            chkOffHours.Checked += (s, e) => {
                txtOffHoursTime.IsEnabled = true;
                btnSaveTime.IsEnabled = true;
                _config.AutoInstallOffHours = true;
                _config.Save();
            };
            chkOffHours.Unchecked += (s, e) => {
                txtOffHoursTime.IsEnabled = false;
                btnSaveTime.IsEnabled = false;
                _config.AutoInstallOffHours = false;
                _config.Save();
            };
            btnSaveTime.Click += (s, e) => saveOffHours();

            offHoursRow.Children.Add(chkOffHours);
            offHoursRow.Children.Add(txtOffHoursTime);
            offHoursRow.Children.Add(btnSaveTime);
            updStack.Children.Add(offHoursRow);

            var updBtns = new WrapPanel { Orientation = Orientation.Horizontal };
            var btnRestartUpd = UiStyles.CreatePrimaryButton("Reiniciar e atualizar", 28, UiStyles.IconRefresh);
            btnRestartUpd.Margin = new Thickness(0, 0, 8, 4);
            btnRestartUpd.Visibility = Visibility.Collapsed;
            var btnCheckUpdNow = UiStyles.CreatePrimaryButton("Verificar atualizações", 28, UiStyles.IconRefresh);
            btnCheckUpdNow.Margin = new Thickness(0, 0, 8, 4);
            var btnReleaseNotes = UiStyles.CreateGhostButton("Novidades da versão", 28, UiStyles.IconFile);
            btnReleaseNotes.Margin = new Thickness(0, 0, 8, 4);
            var btnForceUpd = UiStyles.CreateGhostButton("Forçar atualização", 28, UiStyles.IconRefresh);
            btnForceUpd.Margin = new Thickness(0, 0, 0, 4);
            updBtns.Children.Add(btnRestartUpd);
            updBtns.Children.Add(btnCheckUpdNow);
            updBtns.Children.Add(btnReleaseNotes);
            updBtns.Children.Add(btnForceUpd);
            updStack.Children.Add(updBtns);

            Action syncUpdateCardUi = () => {
                if (_updateManager == null) return;
                bool busy = _updateManager.State == UpdateState.Checking || _updateManager.State == UpdateState.Downloading;
                bool ready = _updateManager.IsUpdateReady;
                btnCheckUpdNow.IsEnabled = !busy;
                btnForceUpd.IsEnabled = !busy;
                btnReleaseNotes.IsEnabled = _updateManager.LatestRelease != null;
                btnRestartUpd.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
                btnCheckUpdNow.Style = ready
                    ? UiStyles.CreateGhostButton("", 28).Style
                    : UiStyles.CreatePrimaryButton("", 28).Style;
                lblUpdStatus.Text = _updateManager.StatusMessage;

                if (ready) {
                    UiStyles.UpdateStatusBadge(badgeUpd, Theme.SuccessTint, Theme.Success, Theme.Success, "v" + _updateManager.LatestRelease.Version);
                    lblUpdStatus.Foreground = Theme.SuccessBrush;
                } else if (_updateManager.State == UpdateState.Error) {
                    UiStyles.UpdateStatusBadge(badgeUpd, Theme.DangerTint, Theme.Danger, Theme.Danger, "Erro");
                    lblUpdStatus.Foreground = Theme.DangerBrush;
                } else if (_updateManager.State == UpdateState.UpToDate) {
                    UiStyles.UpdateStatusBadge(badgeUpd, Theme.SuccessTint, Theme.Success, Theme.Success, "Atualizado");
                    lblUpdStatus.Foreground = Theme.SuccessBrush;
                } else {
                    UiStyles.UpdateStatusBadge(badgeUpd, Theme.Neutral, Theme.TextSecondary, Theme.TextMuted, "v" + AppInfo.Version);
                    lblUpdStatus.Foreground = Theme.TextSecondaryBrush;
                }
            };

            Action onDlgUpdateChanged = () => syncUpdateCardUi();
            if (_updateManager != null) _updateManager.StateChanged += onDlgUpdateChanged;
            dlg.Closed += (s, e) => {
                if (_updateManager != null) _updateManager.StateChanged -= onDlgUpdateChanged;
            };
            syncUpdateCardUi();

            btnRestartUpd.Click += (s, e) => ApplyReadyUpdate(dlg);
            btnCheckUpdNow.Click += async (s, e) => {
                if (_updateManager != null) await _updateManager.CheckAndDownloadAsync(false, true);
            };
            btnReleaseNotes.Click += (s, e) => ShowReleaseNotesDialog(dlg);
            btnForceUpd.Click += async (s, e) => {
                if (_updateManager == null) return;
                var ans = UiStyles.ShowThemedMessage(
                    dlg,
                    "Deseja baixar e reinstalar a última versão publicada mesmo que seja igual à atual?",
                    "Forçar atualização",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (ans != MessageBoxResult.Yes) return;
                await _updateManager.CheckAndDownloadAsync(true, true);
                if (_updateManager.IsUpdateReady) {
                    ApplyReadyUpdate(dlg);
                }
            };

            updCard.Child = updStack;
            root.Children.Add(updCard);

            // --- CARD 3: PASTA PADRÃO DO SISTEMA ---
            var deployCard = UiStyles.CreateCard(new Thickness(14, 12, 14, 12), 8);
            deployCard.Margin = new Thickness(0, 0, 0, 14);
            var deployStack = new StackPanel();

            var deployTop = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var badgeDeploy = UiStyles.CreateStatusBadge("Verificando...", Theme.Neutral, Theme.Border, Theme.TextSecondary, 10.5, new Thickness(8, 2, 8, 2));
            DockPanel.SetDock(badgeDeploy, Dock.Right);
            deployTop.Children.Add(badgeDeploy);
            deployTop.Children.Add(UiStyles.CreateSectionHeader("PASTA PADRÃO DO SISTEMA", UiStyles.IconFolder, Theme.TextSecondaryBrush));
            deployStack.Children.Add(deployTop);

            string deployFolder = StartupEngine.GetDeploymentFolder() ?? "C:\\Program Files\\VideoKioskSync";
            var lblDeployPath = new TextBlock {
                Text = deployFolder,
                FontSize = 11.5,
                FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
                Foreground = Theme.TextPrimary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 4)
            };
            deployStack.Children.Add(lblDeployPath);

            var lblDeployDesc = new TextBlock {
                Text = "Local fixo onde ficam a cópia de inicialização (Kiosk / Área de Trabalho) e o script RESTAURAR_EXPLORER.cmd.",
                FontSize = 11.5,
                Foreground = Theme.TextSecondaryBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            };
            deployStack.Children.Add(lblDeployDesc);

            var deployBtns = new StackPanel { Orientation = Orientation.Horizontal };
            var btnDeployCopy = UiStyles.CreateGhostButton("Implantar / Atualizar Cópia", 28, UiStyles.IconSave);
            btnDeployCopy.Margin = new Thickness(0, 0, 8, 0);
            deployBtns.Children.Add(btnDeployCopy);

            var btnOpenDeployFolder = UiStyles.CreateGhostButton("Abrir Pasta", 28, UiStyles.IconFolder);
            deployBtns.Children.Add(btnOpenDeployFolder);
            deployStack.Children.Add(deployBtns);

            deployCard.Child = deployStack;
            root.Children.Add(deployCard);

            Action refreshDeployStatus = () => {
                string targetExe = StartupEngine.GetDeploymentExePath();
                string emergencyCmd = !string.IsNullOrEmpty(deployFolder) ? Path.Combine(deployFolder, StartupEngine.EmergencyScriptName) : null;
                bool ready = !string.IsNullOrEmpty(targetExe) && File.Exists(targetExe) && !string.IsNullOrEmpty(emergencyCmd) && File.Exists(emergencyCmd);
                if (ready) {
                    UiStyles.UpdateStatusBadge(badgeDeploy, Theme.SuccessTint, Theme.Success, Theme.Success, "Implantado");
                } else {
                    UiStyles.UpdateStatusBadge(badgeDeploy, Theme.Neutral, Theme.Border, Theme.TextSecondary, "Pendente");
                }
            };
            refreshDeployStatus();

            btnDeployCopy.Click += (s, e) => {
                string deployed;
                if (StartupEngine.Deploy(out deployed)) {
                    refreshDeployStatus();
                    UiStyles.ShowThemedMessage(dlg, "Cópia do Player e RESTAURAR_EXPLORER.cmd atualizados em:\n" + deployed, "Implantação Concluída", MessageBoxButton.OK, MessageBoxImage.Information);
                } else {
                    refreshDeployStatus();
                    UiStyles.ShowThemedMessage(dlg, "Não foi possível implantar os arquivos em:\n" + deployFolder, "Implantação", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };

            btnOpenDeployFolder.Click += (s, e) => {
                try {
                    if (Directory.Exists(deployFolder)) {
                        System.Diagnostics.Process.Start("explorer.exe", "\"" + deployFolder + "\"");
                    } else {
                        UiStyles.ShowThemedMessage(dlg, "A pasta ainda não foi criada. Clique em \"Implantar / Atualizar Cópia\" ou ative um modo de inicialização.", "Pasta Inexistente", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                } catch (Exception ex) {
                    UiStyles.ShowThemedMessage(dlg, "Erro ao abrir pasta: " + ex.Message, "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            };

            // Footer
            var footerBar = new StackPanel {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0)
            };
            var btnClose = UiStyles.CreateGhostButton("Fechar", 30, null);
            btnClose.MinWidth = 90;
            btnClose.IsCancel = true;
            btnClose.Click += (s, e) => dlg.Close();
            footerBar.Children.Add(btnClose);
            Grid.SetRow(footerBar, 1);
            shell.Children.Add(footerBar);

            string activeTab = string.IsNullOrEmpty(initialTab) ? "Rede & Firewall" : initialTab;
            Action renderTabs = null;
            Action applyTabVisibility = () => {
                netCard.Visibility = activeTab == "Rede & Firewall" ? Visibility.Visible : Visibility.Collapsed;
                fwCard.Visibility = activeTab == "Rede & Firewall" ? Visibility.Visible : Visibility.Collapsed;
                updCard.Visibility = activeTab == "Atualizações" ? Visibility.Visible : Visibility.Collapsed;
                deployCard.Visibility = activeTab == "Sistema" ? Visibility.Visible : Visibility.Collapsed;
            };
            renderTabs = () => {
                navStack.Children.Clear();
                string[] tabTitles = new string[] { "Rede & Firewall", "Atualizações", "Sistema" };
                string[] tabIcons = new string[] { UiStyles.IconShield, UiStyles.IconRefresh, UiStyles.IconFolder };
                for (int i = 0; i < tabTitles.Length; i++) {
                    string title = tabTitles[i];
                    string icon = tabIcons[i];
                    bool isActive = activeTab == title;
                    var btn = isActive
                        ? UiStyles.CreatePrimaryButton(title, 34, icon)
                        : UiStyles.CreateGhostButton(title, 34, icon);
                    if (title == "Rede & Firewall" && _isFirewallPending) {
                        var dock = new DockPanel { LastChildFill = true, HorizontalAlignment = HorizontalAlignment.Stretch };
                        var dot = new Border {
                            Width = 7,
                            Height = 7,
                            CornerRadius = new CornerRadius(3.5),
                            Background = Theme.WarningBrush,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(6, 0, 2, 0),
                            ToolTip = "Pendência de Firewall"
                        };
                        DockPanel.SetDock(dot, Dock.Right);
                        dock.Children.Add(dot);
                        dock.Children.Add(UiStyles.CreateIconTextContent(icon, title, isActive ? Theme.AccentTextBrush : Theme.TextPrimary, 14, 7, false));
                        btn.Content = dock;
                    }
                    btn.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                    btn.Margin = new Thickness(0, 0, 0, 4);
                    string captured = title;
                    btn.Click += (s, e) => {
                        activeTab = captured;
                        applyTabVisibility();
                        renderTabs();
                    };
                    navStack.Children.Add(btn);
                }
            };
            applyTabVisibility();
            renderTabs();

            UiStyles.ApplyNotionChrome(dlg, dlg.Title, shell, false, false);
            dlg.ShowDialog();
        }

        private void StartInternetUpdateMonitor() {
            if (_updateManager != null) return;
            string updatesDir = Path.Combine(SyncConfig.GetConfigDirectory(), "updates");
            _updateManager = new UpdateManager(
                true,
                updatesDir,
                () => _config.AutoCheckUpdates != false,
                action => {
                    if (_isClosing || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
                    Dispatcher.BeginInvoke(action);
                });
            _updateManager.StateChanged += () => {
                bool transferActive = _uploadTransferBar != null && _uploadTransferBar.Visibility == Visibility.Visible;
                if (_updateFooterBadge != null && !transferActive) _updateFooterBadge.Apply(_updateManager);
                if (_updateManager.IsUpdateReady && _updateManager.HasNewerRelease) {
                    string ver = _updateManager.LatestRelease.Version;
                    if (!string.Equals(_notifiedOnlineVersion, ver, StringComparison.OrdinalIgnoreCase)) {
                        _notifiedOnlineVersion = ver;
                        AuditLogger.Log("ONLINE_UPDATE_READY", "Player", "GitHub", "Atualização baixada e validada: v" + ver);
                        if (_trayIcon != null && !IsVisible) {
                            try {
                                _trayIcon.ShowBalloonTip(
                                    5000,
                                    "VideoKioskSync Player",
                                    string.Format("Atualização v{0} pronta para instalar.", ver),
                                    System.Windows.Forms.ToolTipIcon.Info);
                            } catch { }
                        }
                    }
                }
            };
            _updateManager.Start();
        }

        private void CheckOffHoursAutoInstall() {
            if (_isClosing || _updateManager == null || !_updateManager.IsUpdateReady || !_updateManager.HasNewerRelease) return;
            if (!_config.AutoInstallOffHours) return;
            DateTime utcNow = DateTime.UtcNow;
            if ((utcNow - _lastOffHoursPollUtc).TotalSeconds < 15) return;
            _lastOffHoursPollUtc = utcNow;

            DateTime nowLocal = DateTime.Now;
            if (SharedGitHubUpdateService.ShouldAutoInstallNow(
                _config.AutoInstallOffHours,
                _config.AutoInstallTime,
                nowLocal,
                _lastOffHoursInstallAttemptDate)) {
                _lastOffHoursInstallAttemptDate = nowLocal.Date;
                AuditLogger.Log("ONLINE_UPDATE_OFFHOURS", "Player", "Agendador", "Aplicando atualização automática fora do horário: v" + _updateManager.LatestRelease.Version);
                ApplyReadyUpdate(this);
            }
        }

        private void ShowReleaseNotesDialog(Window owner) {
            if (_updateManager == null || _updateManager.LatestRelease == null) return;
            var rel = _updateManager.LatestRelease;
            bool canInstall = _updateManager.IsUpdateReady;
            bool shouldInstall = ReleaseNotesWindow.Show(owner ?? this, rel.Version, AppInfo.Version, rel.ReleaseNotes, canInstall);
            if (shouldInstall && canInstall) {
                ApplyReadyUpdate(owner ?? this);
            }
        }

        private void ApplyReadyUpdate(Window owner) {
            if (_updateManager == null || !_updateManager.IsUpdateReady) return;
            string applyErr;
            if (!App.BeginSelfUpdateFromInternet(_updateManager.StagedExePath, _updateManager.LatestRelease.Version, out applyErr)) {
                UiStyles.ShowThemedMessage(owner ?? this, applyErr ?? "Não foi possível iniciar a atualização.", "Erro na Atualização", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OpenMediaPreview(string filePath) {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) {
                UiStyles.ShowThemedMessage(this, "Arquivo não encontrado para pré-visualização.", "Preview", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (_previewWindow != null) {
                try { _previewWindow.Close(); } catch { }
                _previewWindow = null;
                _previewFilePath = null;
            }

            bool isImage = PlaylistManager.IsImageFile(filePath);
            string fileName = Path.GetFileName(filePath);

            var win = new Window {
                Title = "Preview · " + fileName,
                Width = 540,
                Height = 360,
                MinWidth = 360,
                MinHeight = 240,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                Icon = UiStyles.GetAppIcon(),
                ShowInTaskbar = false
            };
            UiStyles.ApplyNotionWindowDefaults(win);

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            if (!isImage) {
                root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            var viewport = new Border {
                Background = Brushes.Black
            };

            MediaElement media = null;
            DispatcherTimer progressTimer = null;
            int videoDeg = 0;
            uint tkhdW = 0, tkhdH = 0;

            if (isImage) {
                try {
                    var bmp = new System.Windows.Media.Imaging.BitmapImage();
                    bmp.BeginInit();
                    bmp.CreateOptions = System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreImageCache;
                    bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                    bmp.UriSource = new Uri(filePath, UriKind.Absolute);
                    bmp.EndInit();
                    bmp.Freeze();

                    int imgDeg;
                    bool imgFlip;
                    MediaOrientationHelper.GetImageTransform(filePath, out imgDeg, out imgFlip);
                    Transform imgTransform = Transform.Identity;
                    if (imgDeg != 0 || imgFlip) {
                        var tg = new TransformGroup();
                        if (imgDeg != 0) tg.Children.Add(new RotateTransform(imgDeg));
                        if (imgFlip) tg.Children.Add(new ScaleTransform(-1, 1));
                        imgTransform = tg;
                    }

                    viewport.Child = new Image {
                        Source = bmp,
                        Stretch = Stretch.Uniform,
                        LayoutTransform = imgTransform
                    };
                } catch (Exception ex) {
                    viewport.Child = new TextBlock {
                        Text = "Erro ao carregar imagem: " + ex.Message,
                        Foreground = Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(16)
                    };
                }
            } else {
                var mediaGrid = new Grid();
                MediaOrientationHelper.TryGetVideoInfo(filePath, out videoDeg, out tkhdW, out tkhdH);
                var previewViewbox = new Viewbox {
                    Stretch = Stretch.Uniform,
                    StretchDirection = StretchDirection.Both
                };
                media = new MediaElement {
                    LoadedBehavior = MediaState.Manual,
                    UnloadedBehavior = MediaState.Stop,
                    Stretch = Stretch.Uniform,
                    IsMuted = true,
                    Volume = 1.0,
                    Width = (tkhdW > 0 && tkhdH > 0) ? (double)tkhdW : 540,
                    Height = (tkhdW > 0 && tkhdH > 0) ? (double)tkhdH : 360,
                    LayoutTransform = videoDeg != 0 ? (Transform)new RotateTransform(videoDeg) : Transform.Identity
                };
                var lblMediaError = new TextBlock {
                    Text = "",
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(16),
                    Visibility = Visibility.Collapsed
                };
                media.MediaFailed += (s, e) => {
                    if (progressTimer != null) progressTimer.Stop();
                    lblMediaError.Text = "Não foi possível reproduzir o vídeo.";
                    lblMediaError.Visibility = Visibility.Visible;
                };
                media.MediaEnded += (s, e) => {
                    media.Position = TimeSpan.Zero;
                    media.Play();
                };
                previewViewbox.Child = media;
                mediaGrid.Children.Add(previewViewbox);
                mediaGrid.Children.Add(lblMediaError);
                viewport.Child = mediaGrid;
            }

            Grid.SetRow(viewport, 0);
            root.Children.Add(viewport);

            if (!isImage && media != null) {
                var controlsBar = new Border {
                    Background = Theme.CardBg,
                    BorderBrush = Theme.BorderBrush,
                    BorderThickness = new Thickness(0, 1, 0, 0),
                    Padding = new Thickness(12, 8, 12, 8)
                };

                var ctrlGrid = new Grid();
                ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                bool isPlaying = true;
                var btnPlayPause = UiStyles.CreateIconOnlyButton(UiStyles.IconPause, "Pausar", 28, false, 13);
                btnPlayPause.Click += (s, e) => {
                    if (isPlaying) {
                        media.Pause();
                        isPlaying = false;
                        btnPlayPause.Content = UiStyles.CreateVectorIcon(UiStyles.IconPlay, Theme.TextPrimary, 13, 1.85, false);
                        btnPlayPause.ToolTip = "Reproduzir";
                    } else {
                        media.Play();
                        isPlaying = true;
                        btnPlayPause.Content = UiStyles.CreateVectorIcon(UiStyles.IconPause, Theme.TextPrimary, 13, 1.85, false);
                        btnPlayPause.ToolTip = "Pausar";
                    }
                };
                Grid.SetColumn(btnPlayPause, 0);
                ctrlGrid.Children.Add(btnPlayPause);

                bool isSeeking = false;
                var slider = new Slider {
                    Minimum = 0,
                    Maximum = 100,
                    Value = 0,
                    IsMoveToPointEnabled = true,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(10, 0, 10, 0)
                };
                slider.PreviewMouseLeftButtonDown += (s, e) => { isSeeking = true; };
                slider.PreviewMouseLeftButtonUp += (s, e) => {
                    try {
                        if (media.NaturalDuration.HasTimeSpan) {
                            media.Position = TimeSpan.FromSeconds(slider.Value);
                        }
                    } catch { }
                    isSeeking = false;
                };
                slider.LostMouseCapture += (s, e) => { isSeeking = false; };
                slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((s, e) => { isSeeking = true; }));
                slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((s, e) => {
                    try {
                        if (media.NaturalDuration.HasTimeSpan) {
                            media.Position = TimeSpan.FromSeconds(slider.Value);
                        }
                    } catch { }
                    isSeeking = false;
                }));
                Grid.SetColumn(slider, 1);
                ctrlGrid.Children.Add(slider);

                var lblTime = new TextBlock {
                    Text = "00:00 / 00:00",
                    FontSize = 11.5,
                    FontFamily = new FontFamily("Cascadia Code, Consolas, Courier New, monospace"),
                    Foreground = Theme.TextSecondaryBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 10, 0)
                };
                Grid.SetColumn(lblTime, 2);
                ctrlGrid.Children.Add(lblTime);

                var btnMute = UiStyles.CreateIconOnlyButton(UiStyles.IconVolumeOff, "Ativar áudio", 28, false, 14);
                btnMute.Click += (s, e) => {
                    media.IsMuted = !media.IsMuted;
                    btnMute.Content = UiStyles.CreateVectorIcon(
                        media.IsMuted ? UiStyles.IconVolumeOff : UiStyles.IconVolumeOn,
                        Theme.TextPrimary,
                        14,
                        1.85,
                        false);
                    btnMute.ToolTip = media.IsMuted ? "Ativar áudio" : "Silenciar áudio";
                };
                Grid.SetColumn(btnMute, 3);
                ctrlGrid.Children.Add(btnMute);

                controlsBar.Child = ctrlGrid;
                Grid.SetRow(controlsBar, 1);
                root.Children.Add(controlsBar);

                media.MediaOpened += (s, e) => {
                    int nw = media.NaturalVideoWidth;
                    int nh = media.NaturalVideoHeight;
                    if (nw > 0 && nh > 0) {
                        if ((videoDeg == 90 || videoDeg == 270) && tkhdW > 0 && tkhdH > 0) {
                            bool tkhdLandscape = tkhdW > tkhdH;
                            bool tkhdPortrait = tkhdH > tkhdW;
                            bool naturalLandscape = nw > nh;
                            bool naturalPortrait = nh > nw;
                            if ((tkhdLandscape && naturalPortrait) || (tkhdPortrait && naturalLandscape)) {
                                media.LayoutTransform = Transform.Identity;
                            }
                        }
                        media.Width = nw;
                        media.Height = nh;
                    }
                    if (media.NaturalDuration.HasTimeSpan) {
                        double totalSec = media.NaturalDuration.TimeSpan.TotalSeconds;
                        slider.Maximum = totalSec > 0 ? totalSec : 1;
                    }
                };

                progressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                progressTimer.Tick += (s, e) => {
                    try {
                        TimeSpan pos = media.Position;
                        TimeSpan dur = media.NaturalDuration.HasTimeSpan ? media.NaturalDuration.TimeSpan : TimeSpan.Zero;
                        if (!isSeeking && dur.TotalSeconds > 0) {
                            slider.Maximum = dur.TotalSeconds;
                            slider.Value = Math.Min(dur.TotalSeconds, pos.TotalSeconds);
                        }
                        lblTime.Text = string.Format("{0:D2}:{1:D2} / {2:D2}:{3:D2}",
                            (int)pos.TotalMinutes, pos.Seconds, (int)dur.TotalMinutes, dur.Seconds);
                    } catch { }
                };

                win.Loaded += (s, e) => {
                    media.Source = new Uri(filePath, UriKind.Absolute);
                    media.Play();
                    progressTimer.Start();
                };
            }

            win.PreviewKeyDown += (s, e) => {
                if (e.Key == Key.Escape) {
                    e.Handled = true;
                    win.Close();
                }
            };

            win.Closed += (s, e) => {
                if (progressTimer != null) progressTimer.Stop();
                if (media != null) {
                    try {
                        media.Stop();
                        media.Close();
                        media.Source = null;
                    } catch { }
                }
                if (_previewWindow == win) {
                    _previewWindow = null;
                    _previewFilePath = null;
                }
            };

            _previewWindow = win;
            _previewFilePath = filePath;
            UiStyles.ApplyNotionChrome(win, win.Title, root, true, true);
            win.Show();
        }

        private void OnMainWindowSourceInitialized(object sender, EventArgs e) {
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var source = System.Windows.Interop.HwndSource.FromHwnd(handle);
            if (source != null) {
                _hwndSource = source;
                source.AddHook(WndProc);
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) {
            const int WM_GETMINMAXINFO = 0x0024;
            if (msg == WM_GETMINMAXINFO) {
                WmGetMinMaxInfo(hwnd, lParam);
                handled = true;
            }
            return IntPtr.Zero;
        }

        private void WmGetMinMaxInfo(IntPtr hwnd, IntPtr lParam) {
            var mmi = (MINMAXINFO)Marshal.PtrToStructure(lParam, typeof(MINMAXINFO));
            const int MONITOR_DEFAULTTONEAREST = 0x00000002;
            IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            if (monitor != IntPtr.Zero) {
                var monitorInfo = new MONITORINFO();
                monitorInfo.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (GetMonitorInfo(monitor, ref monitorInfo)) {
                    RECT rcWorkArea = monitorInfo.rcWork;
                    RECT rcMonitorArea = monitorInfo.rcMonitor;
                    mmi.ptMaxPosition.x = Math.Abs(rcWorkArea.left - rcMonitorArea.left);
                    mmi.ptMaxPosition.y = Math.Abs(rcWorkArea.top - rcMonitorArea.top);
                    mmi.ptMaxSize.x = Math.Abs(rcWorkArea.right - rcWorkArea.left);
                    mmi.ptMaxSize.y = Math.Abs(rcWorkArea.bottom - rcWorkArea.top);
                }
            }
            double scaleX = 1.0;
            double scaleY = 1.0;
            var pSource = PresentationSource.FromVisual(this);
            if (pSource != null && pSource.CompositionTarget != null) {
                scaleX = pSource.CompositionTarget.TransformToDevice.M11;
                scaleY = pSource.CompositionTarget.TransformToDevice.M22;
            }
            int minW = (int)Math.Ceiling(MinWidth * scaleX);
            int minH = (int)Math.Ceiling(MinHeight * scaleY);
            if (minW > 0) mmi.ptMinTrackSize.x = Math.Max(mmi.ptMinTrackSize.x, minW);
            if (minH > 0) mmi.ptMinTrackSize.y = Math.Max(mmi.ptMinTrackSize.y, minH);
            Marshal.StructureToPtr(mmi, lParam, true);
        }

        private void ShowHelpDialog() {
            var dlg = new Window {
                Title = "Ajuda — VideoKioskSync Player",
                Width = 520,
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

            root.Children.Add(new TextBlock {
                Text = "Instruções e Atalhos do Player (Tela Kiosk)",
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 0, 0, 6)
            });
            root.Children.Add(new TextBlock {
                Text = "Use os atalhos abaixo diretamente na janela de reprodução (Kiosk) sem interromper o vídeo ou imagem em exibição:",
                FontSize = 12,
                Foreground = Theme.TextMutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            });

            var shortcutsCard = UiStyles.CreateCard(new Thickness(12, 10, 12, 10), 8);
            var shortcutsList = new StackPanel();
            var items = new[] {
                new[] { "← / →", "Mídia anterior / Próxima mídia" },
                new[] { "↑ (Seta Cima)", "Exibe a barra de controles na tela por 3s" },
                new[] { "↓ (Seta Baixo)", "Exibe o card de PIN de pareamento por 10s (sem pausar)" },
                new[] { "Enter", "1x: exibe PIN por 15s · 2x seguidas: 30s · 1x com card aberto: fecha" },
                new[] { "Espaço", "Play / Pause" },
                new[] { "M / R", "Silenciar (Mudo) / Girar mídia 90°" },
                new[] { "F11 ou Alt+Enter", "Alternar entre Tela Cheia e Janela" },
                new[] { "Esc", "Fechar a tela de reprodução (Kiosk)" }
            };
            for (int i = 0; i < items.Length; i++) {
                var row = new Grid { Margin = new Thickness(0, i == 0 ? 0 : 6, 0, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(145) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var keyBadge = new Border {
                    Background = Theme.NeutralBrush(),
                    BorderBrush = Theme.BorderBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(6, 2, 6, 2),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Child = new TextBlock {
                        Text = items[i][0],
                        FontSize = 11.5,
                        FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Theme.TextPrimary
                    }
                };
                Grid.SetColumn(keyBadge, 0);
                row.Children.Add(keyBadge);

                var desc = new TextBlock {
                    Text = items[i][1],
                    FontSize = 12,
                    Foreground = Theme.TextPrimary,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextWrapping = TextWrapping.Wrap
                };
                Grid.SetColumn(desc, 1);
                row.Children.Add(desc);

                shortcutsList.Children.Add(row);
            }
            shortcutsCard.Child = shortcutsList;
            root.Children.Add(shortcutsCard);

            root.Children.Add(new TextBlock {
                Text = "Dica: para parear um novo Remote durante a reprodução, pressione ↓ (10s) ou Enter (15s/30s) na tela do Player. No Remote, os atalhos de teclado controlam apenas Avançar, Retroceder e Play/Pause.",
                FontSize = 11.5,
                Foreground = Theme.TextMutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 12, 0, 14)
            });

            var btnClose = UiStyles.CreatePrimaryButton("Entendi", 32, null);
            btnClose.HorizontalAlignment = HorizontalAlignment.Right;
            btnClose.MinWidth = 96;
            btnClose.IsDefault = true;
            btnClose.IsCancel = true;
            btnClose.Click += (s, e) => dlg.Close();
            root.Children.Add(btnClose);

            UiStyles.ApplyNotionChrome(dlg, "Ajuda — VideoKioskSync Player", root, false, false);
            dlg.ShowDialog();
        }

        private void ShowTrustedClientsAndAuditDialog() {
            var dlg = new Window {
                Title = "Dispositivos Confiados e Auditoria",
                Width = 640,
                Height = 460,
                MinWidth = 520,
                MinHeight = 360,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                Icon = UiStyles.GetAppIcon(),
                ShowInTaskbar = false
            };
            UiStyles.ApplyNotionWindowDefaults(dlg);

            var root = new Grid { Margin = new Thickness(16, 12, 16, 14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var tabRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var btnRefresh = UiStyles.CreateGhostButton("Atualizar", 26, UiStyles.IconRefresh);
            DockPanel.SetDock(btnRefresh, Dock.Right);
            tabRow.Children.Add(btnRefresh);

            var tabsStack = new StackPanel { Orientation = Orientation.Horizontal };
            bool showAudit = false;
            var btnTabClients = UiStyles.CreatePrimaryButton("Dispositivos Confiados", 28, UiStyles.IconShield);
            btnTabClients.Margin = new Thickness(0, 0, 6, 0);
            var btnTabAudit = UiStyles.CreateGhostButton("Log de Auditoria", 28, UiStyles.IconInfo);
            tabsStack.Children.Add(btnTabClients);
            tabsStack.Children.Add(btnTabAudit);
            tabRow.Children.Add(tabsStack);
            Grid.SetRow(tabRow, 0);
            root.Children.Add(tabRow);

            var listHost = new StackPanel();
            var scroll = new ScrollViewer {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = listHost
            };
            var cardBorder = UiStyles.CreateCard(new Thickness(10), 6);
            cardBorder.Child = scroll;
            Grid.SetRow(cardBorder, 1);
            root.Children.Add(cardBorder);

            var footerDock = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var btnClose = UiStyles.CreateGhostButton("Fechar", 28);
            btnClose.Click += (s, e) => dlg.Close();
            DockPanel.SetDock(btnClose, Dock.Right);
            footerDock.Children.Add(btnClose);

            var btnExportCsv = UiStyles.CreateGhostButton("Exportar CSV", 28);
            btnExportCsv.Margin = new Thickness(0, 0, 6, 0);
            btnExportCsv.Visibility = Visibility.Collapsed;
            btnExportCsv.Click += (s, e) => {
                var sfd = new Microsoft.Win32.SaveFileDialog {
                    Title = "Exportar Log de Auditoria",
                    Filter = "CSV (*.csv)|*.csv",
                    FileName = "vks-audit-export-" + DateTime.Now.ToString("yyyy-MM-dd") + ".csv"
                };
                if (sfd.ShowDialog(dlg) == true) {
                    try {
                        AuditLogger.ExportRecentToCsv(sfd.FileName, 500);
                        MessageBox.Show(dlg, "Log exportado com sucesso:\n" + sfd.FileName, "Auditoria", MessageBoxButton.OK, MessageBoxImage.Information);
                    } catch (Exception ex) {
                        MessageBox.Show(dlg, "Erro ao exportar CSV: " + ex.Message, "Auditoria", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }
            };
            DockPanel.SetDock(btnExportCsv, Dock.Right);
            footerDock.Children.Add(btnExportCsv);

            var btnOpenLogsDir = UiStyles.CreateGhostButton("Abrir Pasta", 28);
            btnOpenLogsDir.Margin = new Thickness(0, 0, 6, 0);
            btnOpenLogsDir.Visibility = Visibility.Collapsed;
            btnOpenLogsDir.ToolTip = AuditLogger.GetLogsDirectory();
            btnOpenLogsDir.Click += (s, e) => {
                try {
                    string logsDir = AuditLogger.GetLogsDirectory();
                    if (!Directory.Exists(logsDir)) Directory.CreateDirectory(logsDir);
                    System.Diagnostics.Process.Start("explorer.exe", logsDir);
                } catch { }
            };
            DockPanel.SetDock(btnOpenLogsDir, Dock.Right);
            footerDock.Children.Add(btnOpenLogsDir);

            var lblStatus = new TextBlock {
                Text = "",
                FontSize = 11,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            footerDock.Children.Add(lblStatus);
            Grid.SetRow(footerDock, 2);
            root.Children.Add(footerDock);

            Action renderTab = null;
            renderTab = () => {
                listHost.Children.Clear();
                btnOpenLogsDir.Visibility = showAudit ? Visibility.Visible : Visibility.Collapsed;
                btnExportCsv.Visibility = showAudit ? Visibility.Visible : Visibility.Collapsed;
                if (!showAudit) {
                    var clients = _pairingService.ListPairedClients(null);
                    lblStatus.Text = string.Format("{0} dispositivo(s) confiado(s)", clients.Count);
                    if (clients.Count == 0) {
                        listHost.Children.Add(new TextBlock {
                            Text = "Nenhum dispositivo pareado encontrado.",
                            FontSize = 12,
                            Foreground = Theme.TextMutedBrush,
                            Margin = new Thickness(4, 8, 4, 8)
                        });
                        return;
                    }
                    for (int i = 0; i < clients.Count; i++) {
                        var c = clients[i];
                        var rowBorder = new Border {
                            Background = Theme.PanelAltBrush,
                            BorderBrush = Theme.BorderBrush,
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(6),
                            Padding = new Thickness(10, 8, 10, 8),
                            Margin = new Thickness(0, 0, 0, 6)
                        };
                        var g = new Grid();
                        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                        var info = new StackPanel();
                        info.Children.Add(new TextBlock {
                            Text = c.ClientName ?? "Cliente Remoto",
                            FontSize = 12.5,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = Theme.TextPrimary
                        });
                        info.Children.Add(new TextBlock {
                            Text = string.Format("Origem: {0}  ·  IP: {1}  ·  Último acesso: {2}  ·  Expira: {3}",
                                c.PairedViaPin ? "PIN" : "Senha Fixa",
                                string.IsNullOrEmpty(c.LastIp) ? "-" : c.LastIp,
                                string.IsNullOrEmpty(c.LastSeenAt) ? (c.PairedAt ?? "-") : c.LastSeenAt,
                                c.ExpiresAt ?? "-"),
                            FontSize = 10.5,
                            Foreground = Theme.TextSecondaryBrush,
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 2, 0, 0)
                        });
                        Grid.SetColumn(info, 0);
                        g.Children.Add(info);

                        string capturedId = c.ClientId;
                        string capturedName = c.ClientName ?? capturedId;
                        var btnRevoke = UiStyles.CreateDangerButton("Revogar", 24, UiStyles.IconTrash);
                        btnRevoke.FontSize = 10.5;
                        btnRevoke.Margin = new Thickness(8, 0, 0, 0);
                        btnRevoke.Click += (s, e) => {
                            string revHash, revName;
                            if (_pairingService.RevokeClientById(capturedId, out revHash, out revName)) {
                                if (!string.IsNullOrEmpty(revHash)) {
                                    _sessionManager.DisconnectByTokenOrSession(null, revHash);
                                    _sessionManager.RemoveRecentByToken(revHash);
                                }
                                AuditLogger.Log("CLIENT_REVOKED", "Player Local", "127.0.0.1", "Revogado dispositivo: " + (revName ?? capturedName));
                                RefreshRecentConnectionsUI(true);
                                RefreshSessionBadge();
                                renderTab();
                            }
                        };
                        Grid.SetColumn(btnRevoke, 1);
                        g.Children.Add(btnRevoke);
                        rowBorder.Child = g;
                        listHost.Children.Add(rowBorder);
                    }
                } else {
                    var entries = AuditLogger.ReadRecent(100);
                    lblStatus.Text = string.Format("Últimos {0} evento(s) registrados", entries.Count);
                    if (entries.Count == 0) {
                        listHost.Children.Add(new TextBlock {
                            Text = "Nenhum evento de auditoria registrado ainda.",
                            FontSize = 12,
                            Foreground = Theme.TextMutedBrush,
                            Margin = new Thickness(4, 8, 4, 8)
                        });
                        return;
                    }
                    for (int i = 0; i < entries.Count; i++) {
                        var ev = entries[i];
                        var rowBorder = new Border {
                            BorderBrush = Theme.BorderBrush,
                            BorderThickness = new Thickness(0, 0, 0, 1),
                            Padding = new Thickness(4, 6, 4, 6)
                        };
                        var sp = new StackPanel();
                        string tsDisplay = !string.IsNullOrEmpty(ev.TimestampLocal) ? ev.TimestampLocal : (ev.TimestampUtc ?? "-");
                        string resDisplay = !string.IsNullOrEmpty(ev.Result) && !string.Equals(ev.Result, "OK", StringComparison.OrdinalIgnoreCase)
                            ? (" [" + ev.Result + "]")
                            : string.Empty;
                        string machineInfo = string.Empty;
                        if (!string.IsNullOrEmpty(ev.WindowsUser) && ev.WindowsUser != "-") {
                            machineInfo += " · Win: " + ev.WindowsUser;
                        }
                        if (!string.IsNullOrEmpty(ev.Hostname) && ev.Hostname != "-") {
                            machineInfo += "@" + ev.Hostname;
                        }
                        sp.Children.Add(new TextBlock {
                            Text = string.Format("[{0}] {1}{2}  ·  {3}{4} ({5})",
                                tsDisplay,
                                ev.EventType ?? "EVENT",
                                resDisplay,
                                ev.Actor ?? "-",
                                machineInfo,
                                ev.Ip ?? "-"),
                            FontSize = 11,
                            FontFamily = new FontFamily("Consolas"),
                            FontWeight = FontWeights.SemiBold,
                            Foreground = Theme.TextPrimary,
                            TextWrapping = TextWrapping.Wrap
                        });
                        string targetLine = (!string.IsNullOrEmpty(ev.Target) && ev.Target != "-")
                            ? ("Alvo: " + ev.Target + (ev.SizeBytes > 0 ? (" (" + ev.SizeBytes + " bytes)") : string.Empty))
                            : string.Empty;
                        string detailLine = !string.IsNullOrEmpty(ev.Detail) ? ev.Detail : string.Empty;
                        string combinedDetail = !string.IsNullOrEmpty(targetLine) && !string.IsNullOrEmpty(detailLine)
                            ? (targetLine + "  ·  " + detailLine)
                            : (!string.IsNullOrEmpty(targetLine) ? targetLine : detailLine);
                        if (!string.IsNullOrEmpty(combinedDetail)) {
                            sp.Children.Add(new TextBlock {
                                Text = combinedDetail,
                                FontSize = 11,
                                Foreground = Theme.TextSecondaryBrush,
                                TextWrapping = TextWrapping.Wrap,
                                Margin = new Thickness(0, 2, 0, 0)
                            });
                        }
                        rowBorder.Child = sp;
                        listHost.Children.Add(rowBorder);
                    }
                }
            };

            btnTabClients.Click += (s, e) => {
                showAudit = false;
                btnTabClients.Style = UiStyles.CreateModernButtonStyle(Theme.Accent, Theme.AccentHover, Theme.AccentPressed, Theme.AccentText, 6, new Thickness(10, 3, 10, 3));
                btnTabAudit.Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 6, new Thickness(10, 3, 10, 3), Theme.Border);
                renderTab();
            };
            btnTabAudit.Click += (s, e) => {
                showAudit = true;
                btnTabAudit.Style = UiStyles.CreateModernButtonStyle(Theme.Accent, Theme.AccentHover, Theme.AccentPressed, Theme.AccentText, 6, new Thickness(10, 3, 10, 3));
                btnTabClients.Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 6, new Thickness(10, 3, 10, 3), Theme.Border);
                renderTab();
            };
            btnRefresh.Click += (s, e) => renderTab();
            renderTab();

            UiStyles.ApplyNotionChrome(dlg, dlg.Title, root, true, true);
            dlg.ShowDialog();
        }

        private void PollScheduledAlertsFromMain() {
            if (_isClosing) return;
            DateTime nowUtc = DateTime.UtcNow;
            if ((nowUtc - _lastScheduledAlertPollUtc).TotalSeconds < 5.0) return;
            _lastScheduledAlertPollUtc = nowUtc;

            try {
                var due = ScheduledAlertStore.PopDueAlerts(nowUtc);
                if (due != null && due.Count > 0) {
                    ShowEmergencyAlertLocally(due[due.Count - 1]);
                }
            } catch { }
        }

        private void ShowEmergencyAlertLocally(EmergencyAlertRequest alert) {
            if (_isClosing || alert == null) return;
            if (_kioskWindow == null || _kioskWindow.IsClosingOrClosed) {
                if (_playlist.Files.Count > 0) {
                    StartKioskPlayback();
                } else {
                    OpenKioskStandby();
                }
            }
            if (_kioskWindow != null && !_kioskWindow.IsClosingOrClosed) {
                _kioskWindow.ShowEmergencyAlert(alert);
            }
        }

        private void ShowLocalAlertDialog() {
            var activeAlert = (_kioskWindow != null && !_kioskWindow.IsClosingOrClosed) ? _kioskWindow.GetActiveAlert() : null;

            var dlg = new Window {
                Title = "Aviso Rápido na Tela",
                Width = 460,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Icon = UiStyles.GetAppIcon(),
                ShowInTaskbar = false
            };
            UiStyles.ApplyNotionWindowDefaults(dlg);

            var root = new StackPanel { Margin = new Thickness(18, 14, 18, 16) };

            if (activeAlert != null) {
                var activeBanner = UiStyles.CreateStatusBadge(
                    "Aviso ativo: " + (!string.IsNullOrEmpty(activeAlert.Title) ? activeAlert.Title : (activeAlert.Message ?? "Em exibição")),
                    Theme.WarningTint,
                    Theme.Warning,
                    Theme.Warning,
                    11,
                    new Thickness(10, 6, 10, 6));
                activeBanner.HorizontalAlignment = HorizontalAlignment.Stretch;
                activeBanner.Margin = new Thickness(0, 0, 0, 10);
                root.Children.Add(activeBanner);
            }

            root.Children.Add(new TextBlock {
                Text = "Título do Aviso:",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 0, 0, 4)
            });
            var txtTitle = new TextBox {
                Text = activeAlert != null ? (activeAlert.Title ?? string.Empty) : string.Empty,
                Height = 30,
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 0, 10)
            };
            root.Children.Add(txtTitle);

            root.Children.Add(new TextBlock {
                Text = "Mensagem:",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 0, 0, 4)
            });
            var txtMessage = new TextBox {
                Text = activeAlert != null ? (activeAlert.Message ?? string.Empty) : string.Empty,
                Height = 68,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 0, 10)
            };
            root.Children.Add(txtMessage);

            var optGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            optGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            optGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            optGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            optGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            optGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });

            var modePanel = new StackPanel();
            modePanel.Children.Add(new TextBlock { Text = "Modo:", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextSecondaryBrush, Margin = new Thickness(0, 0, 0, 4) });
            var cmbMode = new ComboBox { Height = 28, Style = UiStyles.CreateModernComboBoxStyle() };
            cmbMode.Items.Add(new ComboBoxItem { Content = "Faixa (Ticker)", Tag = "ticker" });
            cmbMode.Items.Add(new ComboBoxItem { Content = "Tela Cheia", Tag = "fullscreen" });
            cmbMode.SelectedIndex = (activeAlert != null && string.Equals(activeAlert.Mode, "fullscreen", StringComparison.OrdinalIgnoreCase)) ? 1 : 0;
            modePanel.Children.Add(cmbMode);
            Grid.SetColumn(modePanel, 0);
            optGrid.Children.Add(modePanel);

            var sevPanel = new StackPanel();
            sevPanel.Children.Add(new TextBlock { Text = "Severidade:", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextSecondaryBrush, Margin = new Thickness(0, 0, 0, 4) });
            var cmbSeverity = new ComboBox { Height = 28, Style = UiStyles.CreateModernComboBoxStyle() };
            cmbSeverity.Items.Add(new ComboBoxItem { Content = "Informativo", Tag = "info" });
            cmbSeverity.Items.Add(new ComboBoxItem { Content = "Atenção", Tag = "warning" });
            cmbSeverity.Items.Add(new ComboBoxItem { Content = "Crítico", Tag = "critical" });
            int sevIdx = 0;
            if (activeAlert != null) {
                if (string.Equals(activeAlert.Severity, "warning", StringComparison.OrdinalIgnoreCase)) sevIdx = 1;
                else if (string.Equals(activeAlert.Severity, "critical", StringComparison.OrdinalIgnoreCase)) sevIdx = 2;
            }
            cmbSeverity.SelectedIndex = sevIdx;
            sevPanel.Children.Add(cmbSeverity);
            Grid.SetColumn(sevPanel, 2);
            optGrid.Children.Add(sevPanel);

            var durPanel = new StackPanel();
            durPanel.Children.Add(new TextBlock { Text = "Duração (s):", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextSecondaryBrush, Margin = new Thickness(0, 0, 0, 4) });
            var txtDuration = new TextBox {
                Text = activeAlert != null ? activeAlert.DurationSeconds.ToString(CultureInfo.InvariantCulture) : "0",
                Height = 28,
                ToolTip = "0 = permanece visível até ser encerrado manualmente",
                Style = UiStyles.CreateModernTextBoxStyle()
            };
            durPanel.Children.Add(txtDuration);
            Grid.SetColumn(durPanel, 4);
            optGrid.Children.Add(durPanel);

            root.Children.Add(optGrid);

            var btnDock = new DockPanel();
            if (activeAlert != null) {
                var btnClear = UiStyles.CreateDangerButton("Encerrar Aviso", 28, UiStyles.IconClose);
                btnClear.Click += (s, e) => {
                    if (_kioskWindow != null && !_kioskWindow.IsClosingOrClosed) {
                        _kioskWindow.ClearEmergencyAlert();
                    }
                    AuditLogger.Log("ALERT_CLEAR", "Player Local", "127.0.0.1", "Aviso encerrado localmente");
                    dlg.Close();
                };
                DockPanel.SetDock(btnClear, Dock.Left);
                btnDock.Children.Add(btnClear);
            }

            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var btnCancel = UiStyles.CreateGhostButton("Cancelar", 28);
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.Click += (s, e) => dlg.Close();

            var btnShow = UiStyles.CreateDeepBlueButton("Exibir Aviso", 28, UiStyles.IconAlert);
            btnShow.Click += (s, e) => {
                string title = (txtTitle.Text ?? string.Empty).Trim();
                string message = (txtMessage.Text ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(title) && string.IsNullOrEmpty(message)) {
                    UiStyles.ShowThemedMessage(dlg, "Informe o título ou a mensagem do aviso.", "Aviso Rápido", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                int durSec = 0;
                int parsedDur;
                if (int.TryParse((txtDuration.Text ?? "0").Trim(), out parsedDur) && parsedDur > 0) {
                    durSec = parsedDur;
                }
                var selModeItem = cmbMode.SelectedItem as ComboBoxItem;
                var selSevItem = cmbSeverity.SelectedItem as ComboBoxItem;
                string mode = (selModeItem != null && selModeItem.Tag != null) ? selModeItem.Tag.ToString() : "ticker";
                string sev = (selSevItem != null && selSevItem.Tag != null) ? selSevItem.Tag.ToString() : "info";

                var req = new EmergencyAlertRequest {
                    Title = title,
                    Message = message,
                    Mode = mode,
                    Severity = sev,
                    DurationSeconds = durSec
                };
                ShowEmergencyAlertLocally(req);
                AuditLogger.Log("ALERT_SHOW", "Player Local", "127.0.0.1", string.Format("[{0}/{1}] {2}", mode, sev, !string.IsNullOrEmpty(title) ? title : message));
                dlg.Close();
            };

            rightBtns.Children.Add(btnCancel);
            rightBtns.Children.Add(btnShow);
            DockPanel.SetDock(rightBtns, Dock.Right);
            btnDock.Children.Add(rightBtns);
            root.Children.Add(btnDock);

            UiStyles.ApplyNotionChrome(dlg, dlg.Title, root, false, false);
            dlg.ShowDialog();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MINMAXINFO {
            public POINT ptReserved;
            public POINT ptMaxSize;
            public POINT ptMaxPosition;
            public POINT ptMinTrackSize;
            public POINT ptMaxTrackSize;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MONITORINFO {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public int dwFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT {
            public int left;
            public int top;
            public int right;
            public int bottom;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);
    }
}
