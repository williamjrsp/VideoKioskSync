using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace VideoKioskSync.Client
{
    public class MainWindow : Window
    {
        private ClientConfig _config;
        private SyncApiClient _api;
        private DispatcherTimer _telemetryTimer;

        // UI Controls - Header & Banners
        private TextBlock _lblTotemTitle;
        private Button _btnRenameTotem;
        private Button _btnReleaseControl;
        private Button _btnUnpair;
        private Border _statusBadge;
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
        private Border _badgePlaying;
        private TextBlock _lblOperatorFooter;

        // UI Controls - Folder & Files Card
        private TextBlock _lblCurrentFolder;
        private Button _btnChangeFolder;
        private ListBox _lstFiles;
        private Button _btnPlaySelected;
        private Button _btnDeleteSelected;

        // UI Controls - Upload Card
        private TextBlock _lblSelectedUploadFile;
        private string _uploadFilePath;
        private CheckBox _chkPlayImmediately;
        private CheckBox _chkOverwrite;
        private Button _btnUpload;
        private ProgressBar _pbUpload;
        private TextBlock _lblUploadStatus;

        // UI Controls - Remote Totem Config Card
        private RadioButton _radRemoteModeOff;
        private RadioButton _radRemoteModeKiosk;
        private RadioButton _radRemoteModeDesktop;
        private Border _badgeRemoteStartup;
        private Button _btnRemoteInfo;
        private RadioButton _radRemoteLoopSingle;
        private RadioButton _radRemoteLoopPlaylist;
        private Button _btnRemoteAudio;
        private TextBlock _lblRemoteAudioStatus;
        private bool _isUpdatingConfigUi;

        private bool _isHeartbeatRunning;
        private bool _isPlaying;
        private bool _isMuted;
        private bool _isReconnecting;
        private bool _isObserverMode;
        private bool _isClosing;
        private bool _userReleasedControl;
        private DateTime _lastAutoReconnectAttemptUtc = DateTime.MinValue;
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
            Width = 990;
            Height = 665;
            MinWidth = 920;
            MinHeight = 630;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            UiStyles.ApplyNotionWindowDefaults(this);

            _config = ClientConfig.Load();
            Theme.Apply(_config.Theme);
            Background = Theme.WindowBg;
            Foreground = Theme.TextPrimary;
            Icon = UiStyles.GetAppIcon();

            BuildUi();

            Loaded += OnWindowLoaded;
            Closing += OnWindowClosing;
        }

        private void BuildUi()
        {
            Background = Theme.WindowBg;
            Foreground = Theme.TextPrimary;

            var mainGrid = new Grid();
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Header
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 1: Offline Banner
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 2: Observer Banner
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 3: Content (No outer scroll)
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 4: Footer

            // 0: Header
            var header = BuildHeader();
            Grid.SetRow(header, 0);
            mainGrid.Children.Add(header);

            // 1: Offline Banner
            _offlineBanner = BuildOfflineBanner();
            Grid.SetRow(_offlineBanner, 1);
            mainGrid.Children.Add(_offlineBanner);

            // 2: Observer Banner
            _observerBanner = BuildObserverBanner();
            Grid.SetRow(_observerBanner, 2);
            mainGrid.Children.Add(_observerBanner);

            // 3: Content (Left = Config + Upload; Right = Media Context: Now Playing + Controls + Playlist)
            var contentGrid = new Grid { Margin = new Thickness(16, 10, 16, 10) };
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.96, GridUnitType.Star) });
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.24, GridUnitType.Star) });

            // Left Column: Remote Config + Upload
            var leftGrid = new Grid();
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Remote Config
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 2: Upload

            var remoteConfigCard = BuildRemoteConfigCard();
            Grid.SetRow(remoteConfigCard, 0);
            leftGrid.Children.Add(remoteConfigCard);

            var uploadCard = BuildUploadCard();
            Grid.SetRow(uploadCard, 2);
            leftGrid.Children.Add(uploadCard);

            Grid.SetColumn(leftGrid, 0);
            contentGrid.Children.Add(leftGrid);

            // Right Column: Media Context (Player Controls + Progress + Dynamic Playlist)
            var rightGrid = new Grid();
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Now Playing + Controls
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 2: Files/Playlist

            var nowPlayingCard = BuildNowPlayingCard();
            Grid.SetRow(nowPlayingCard, 0);
            rightGrid.Children.Add(nowPlayingCard);

            var filesPanel = BuildFilesPanel();
            Grid.SetRow(filesPanel, 2);
            rightGrid.Children.Add(filesPanel);

            Grid.SetColumn(rightGrid, 2);
            contentGrid.Children.Add(rightGrid);

            Grid.SetRow(contentGrid, 3);
            mainGrid.Children.Add(contentGrid);

            // 4: Footer
            var footer = BuildFooter();
            Grid.SetRow(footer, 4);
            mainGrid.Children.Add(footer);

            Content = mainGrid;

            RestoreVisualStateAfterRebuild();
        }

        private void RestoreVisualStateAfterRebuild()
        {
            if (!string.IsNullOrEmpty(_uploadFilePath) && File.Exists(_uploadFilePath) && _lblSelectedUploadFile != null)
            {
                var fi = new FileInfo(_uploadFilePath);
                _lblSelectedUploadFile.Text = string.Format("{0} ({1:0.0} MB)", fi.Name, fi.Length / (1024.0 * 1024.0));
                _lblSelectedUploadFile.Foreground = Theme.TextPrimary;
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
            if (_lastStatus != null)
            {
                UpdateStatusUi(_lastStatus);
            }
        }

        private FrameworkElement BuildHeader()
        {
            var headerBorder = new Border
            {
                Background = Theme.CardBg,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(18, 10, 18, 10)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Left: App Glyph + Totem Name + Inline Edit + Subtitle
            var leftInfo = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var iconBox = new Border
            {
                Width = 32,
                Height = 32,
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Color.FromArgb(26, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(90, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            iconBox.Child = UiStyles.CreateVectorIcon(UiStyles.IconSliders, Theme.AccentBrush, 15, 1.8, false);
            leftInfo.Children.Add(iconBox);

            var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _lblTotemTitle = new TextBlock
            {
                Text = !string.IsNullOrEmpty(_config.PairedTotemName) ? _config.PairedTotemName : AppInfo.ClientTitle,
                FontSize = 15.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 260
            };
            titleRow.Children.Add(_lblTotemTitle);

            _btnRenameTotem = UiStyles.CreateGhostButton("Identificação", 24, UiStyles.IconEdit);
            _btnRenameTotem.Padding = new Thickness(7, 0, 7, 0);
            _btnRenameTotem.FontSize = 11;
            _btnRenameTotem.Margin = new Thickness(8, 0, 0, 0);
            _btnRenameTotem.ToolTip = "Alterar remotamente a identificação deste Totem na rede local";
            _btnRenameTotem.Click += OnRenameTotemClick;
            titleRow.Children.Add(_btnRenameTotem);

            titleStack.Children.Add(titleRow);

            var lblSub = new TextBlock
            {
                Text = "Controle de forma remota o VKS Player",
                FontSize = 11.5,
                Foreground = Theme.TextSecondaryBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            titleStack.Children.Add(lblSub);
            leftInfo.Children.Add(titleStack);

            Grid.SetColumn(leftInfo, 0);
            grid.Children.Add(leftInfo);

            // Right: Status Badge + Actions + Theme Switch
            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            _statusBadge = UiStyles.CreateStatusBadge(
                "Desconectado",
                Theme.DangerTint,
                Theme.Danger,
                Theme.Danger,
                11,
                new Thickness(9, 4, 9, 4));
            _statusBadge.MaxWidth = 200;
            _statusBadge.Margin = new Thickness(8, 0, 8, 0);
            rightBtns.Children.Add(_statusBadge);

            _btnReleaseControl = UiStyles.CreateGhostButton("Desconectar", 30, UiStyles.IconUnlock);
            _btnReleaseControl.Margin = new Thickness(0, 0, 6, 0);
            _btnReleaseControl.ToolTip = "Apenas libera a sessão para outro Client na rede assumir (mantém pareamento)";
            _btnReleaseControl.Click += OnReleaseControlClick;
            _btnReleaseControl.Visibility = Visibility.Collapsed;
            rightBtns.Children.Add(_btnReleaseControl);

            _btnUnpair = UiStyles.CreateDangerButton("Desparear", 30, UiStyles.IconTrash);
            _btnUnpair.Margin = new Thickness(0, 0, 6, 0);
            _btnUnpair.ToolTip = "Força a desconexão e remove a confiança deste Client no Player";
            _btnUnpair.Click += OnUnpairClick;
            _btnUnpair.Visibility = Visibility.Collapsed;
            rightBtns.Children.Add(_btnUnpair);

            var btnPair = UiStyles.CreateGhostButton("Conectar / Parear", 30, UiStyles.IconLink);
            btnPair.Margin = new Thickness(0, 0, 6, 0);
            btnPair.ToolTip = "Conectar a um Totem salvo ou parear novo Player na rede";
            btnPair.Click += OnPairMenuClick;
            rightBtns.Children.Add(btnPair);

            var btnTheme = new Button
            {
                Content = UiStyles.CreateVectorIcon(Theme.IsDark ? UiStyles.IconSun : UiStyles.IconMoon, Theme.TextPrimary, 14, 1.75, false),
                Width = 30,
                Height = 30,
                ToolTip = Theme.IsDark ? "Alternar para Tema Claro" : "Alternar para Tema Escuro",
                Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 6, new Thickness(0), Theme.Border)
            };
            btnTheme.Click += (s, e) =>
            {
                Theme.ToggleTheme();
                _config.Theme = Theme.Current;
                _config.Save();
                BuildUi();
                if (_api != null)
                {
                    var task = RefreshFilesAsync();
                }
            };
            rightBtns.Children.Add(btnTheme);

            Grid.SetColumn(rightBtns, 1);
            grid.Children.Add(rightBtns);

            headerBorder.Child = grid;
            return headerBorder;
        }

        private Border BuildOfflineBanner()
        {
            Color bg = Theme.IsDark ? Color.FromRgb(42, 24, 24) : Color.FromRgb(253, 242, 242);
            Color fg = Theme.IsDark ? Color.FromRgb(252, 210, 210) : Color.FromRgb(153, 27, 27);
            Color bd = Color.FromArgb(120, Theme.Danger.R, Theme.Danger.G, Theme.Danger.B);

            var banner = new Border
            {
                Background = new SolidColorBrush(bg),
                BorderBrush = new SolidColorBrush(bd),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(18, 6, 18, 6),
                Visibility = Visibility.Collapsed
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var msgPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var alertIcon = UiStyles.CreateVectorIcon(UiStyles.IconAlert, Theme.DangerBrush, 14, 1.8, false);
            alertIcon.Margin = new Thickness(0, 0, 8, 0);
            msgPanel.Children.Add(alertIcon);

            _lblOfflineBannerText = new TextBlock
            {
                Text = "Totem não encontrado na rede local. Verifique se o Player está aberto.",
                FontSize = 12,
                Foreground = new SolidColorBrush(fg),
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            msgPanel.Children.Add(_lblOfflineBannerText);
            Grid.SetColumn(msgPanel, 0);
            grid.Children.Add(msgPanel);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };

            var btnRetry = UiStyles.CreateGhostButton("Reconectar", 26, UiStyles.IconRefresh);
            btnRetry.Click += async (s, e) => await TryReconnectAsync();
            btns.Children.Add(btnRetry);

            var btnFind = UiStyles.CreateGhostButton("Buscar", 26, UiStyles.IconSearch);
            btnFind.Margin = new Thickness(6, 0, 0, 0);
            btnFind.ToolTip = "Buscar Totem automaticamente na rede local via UDP";
            btnFind.Click += async (s, e) => await SearchTotemOnLanAsync();
            btns.Children.Add(btnFind);

            var btnNewPin = UiStyles.CreateGhostButton("Novo PIN", 26, UiStyles.IconKey);
            btnNewPin.Margin = new Thickness(6, 0, 0, 0);
            btnNewPin.Click += OnPairMenuClick;
            btns.Children.Add(btnNewPin);

            Grid.SetColumn(btns, 1);
            grid.Children.Add(btns);

            banner.Child = grid;
            return banner;
        }

        private Border BuildObserverBanner()
        {
            Color bg = Theme.IsDark ? Color.FromRgb(43, 33, 18) : Color.FromRgb(255, 251, 235);
            Color fg = Theme.IsDark ? Color.FromRgb(253, 230, 180) : Color.FromRgb(120, 53, 15);
            Color bd = Color.FromArgb(120, Theme.Warning.R, Theme.Warning.G, Theme.Warning.B);

            var banner = new Border
            {
                Background = new SolidColorBrush(bg),
                BorderBrush = new SolidColorBrush(bd),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(18, 6, 18, 6),
                Visibility = Visibility.Collapsed
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var msgPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var eyeIcon = UiStyles.CreateVectorIcon(UiStyles.IconEye, Theme.WarningBrush, 14, 1.8, false);
            eyeIcon.Margin = new Thickness(0, 0, 8, 0);
            msgPanel.Children.Add(eyeIcon);

            _lblObserverBannerText = new TextBlock
            {
                Text = "Modo Observador — Outro operador está controlando o Totem em tempo real.",
                FontSize = 12,
                Foreground = new SolidColorBrush(fg),
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            msgPanel.Children.Add(_lblObserverBannerText);
            Grid.SetColumn(msgPanel, 0);
            grid.Children.Add(msgPanel);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };

            var btnTake = UiStyles.CreatePrimaryButton("Assumir Controle", 26);
            btnTake.Padding = new Thickness(10, 2, 10, 2);
            btnTake.FontSize = 11.5;
            btnTake.Click += async (s, e) => await TryAcquireExclusiveControlAsync();
            btns.Children.Add(btnTake);

            var btnForce = UiStyles.CreateDangerButton("Forçar Liberação", 26, UiStyles.IconUnlock);
            btnForce.FontSize = 11.5;
            btnForce.Margin = new Thickness(6, 0, 0, 0);
            btnForce.Click += OnForceUnlockClick;
            btns.Children.Add(btnForce);

            Grid.SetColumn(btns, 1);
            grid.Children.Add(btns);

            banner.Child = grid;
            return banner;
        }

        private Border BuildNowPlayingCard()
        {
            var card = UiStyles.CreateHeroCard(new Thickness(12, 9, 12, 9), 6);

            var panel = new StackPanel();

            // Header row + Playing Badge
            var titleDock = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };

            _badgePlaying = UiStyles.CreateStatusBadge("PARADO", Theme.Neutral, Theme.TextMuted, Theme.TextMuted, 10.5, new Thickness(8, 2, 8, 2));
            DockPanel.SetDock(_badgePlaying, Dock.Right);
            titleDock.Children.Add(_badgePlaying);

            titleDock.Children.Add(UiStyles.CreateSectionHeader("EM REPRODUÇÃO NO TOTEM", UiStyles.IconMonitor, Theme.AccentBrush));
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

            // Progress bar
            _pbPlayback = new ProgressBar
            {
                Height = 5,
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Foreground = Theme.AccentBrush,
                Background = Theme.NeutralBrush(),
                BorderThickness = new Thickness(0),
                Margin = new Thickness(0, 0, 0, 7)
            };
            panel.Children.Add(_pbPlayback);

            // Universal Icon-Only Playback Controls (Anterior | Play/Pause | Stop | Próximo | Som)
            var ctrlGrid = new Grid();
            ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _btnPrev = UiStyles.CreateIconOnlyButton(UiStyles.IconPrev, "Anterior", 30);
            _btnPrev.Click += async (s, e) =>
            {
                if (_api == null) return;
                string err = null;
                bool ok = await Task.Run(() => _api.SendControl("prev", out err));
                if (!ok && !string.IsNullOrEmpty(err))
                {
                    MessageBox.Show(err, "VideoKioskSync Client", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };
            Grid.SetColumn(_btnPrev, 0);
            ctrlGrid.Children.Add(_btnPrev);

            _btnPlayPause = UiStyles.CreateIconOnlyButton(UiStyles.IconPause, "Pausar", 30, true);
            _btnPlayPause.Click += async (s, e) =>
            {
                if (_api == null) return;
                string action = _isPlaying ? "pause" : "play";
                string err = null;
                bool ok = await Task.Run(() => _api.SendControl(action, out err));
                if (!ok && !string.IsNullOrEmpty(err))
                {
                    MessageBox.Show(err, "VideoKioskSync Client", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };
            Grid.SetColumn(_btnPlayPause, 2);
            ctrlGrid.Children.Add(_btnPlayPause);

            _btnStop = UiStyles.CreateIconOnlyButton(UiStyles.IconStop, "Parar (Stop)", 30);
            _btnStop.Click += async (s, e) =>
            {
                if (_api == null) return;
                string err = null;
                bool ok = await Task.Run(() => _api.SendControl("stop", out err));
                if (!ok && !string.IsNullOrEmpty(err))
                {
                    MessageBox.Show(err, "VideoKioskSync Client", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };
            Grid.SetColumn(_btnStop, 4);
            ctrlGrid.Children.Add(_btnStop);

            _btnNext = UiStyles.CreateIconOnlyButton(UiStyles.IconNext, "Próximo", 30);
            _btnNext.Click += async (s, e) =>
            {
                if (_api == null) return;
                string err = null;
                bool ok = await Task.Run(() => _api.SendControl("next", out err));
                if (!ok && !string.IsNullOrEmpty(err))
                {
                    MessageBox.Show(err, "VideoKioskSync Client", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };
            Grid.SetColumn(_btnNext, 6);
            ctrlGrid.Children.Add(_btnNext);

            _btnMute = UiStyles.CreateIconOnlyButton(UiStyles.IconVolumeOff, "Alternar Som (Mudo / Ligado)", 30);
            _btnMute.Click += async (s, e) =>
            {
                if (_api == null) return;
                string err = null;
                bool ok = await Task.Run(() => _api.SetMute(!_isMuted, out err));
                if (!ok && !string.IsNullOrEmpty(err))
                {
                    MessageBox.Show(err, "VideoKioskSync Client", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };
            Grid.SetColumn(_btnMute, 8);
            ctrlGrid.Children.Add(_btnMute);

            panel.Children.Add(ctrlGrid);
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
                Focusable = false,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
                ToolTip = "Configuração remota de inicialização do Totem:\n• Desligado: Sem inicialização no logon.\n• Kiosk: Substitui o Explorer (tela cheia exclusiva).\n• Área de Trabalho: Inicia sobre o Explorer no logon.",
                Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 11, new Thickness(0), Theme.Border)
            };
            badgeCluster.Children.Add(_btnRemoteInfo);

            _badgeRemoteStartup = UiStyles.CreateStatusBadge("Inicialização Desativada", Theme.DangerTint, Theme.Danger, Theme.Danger, 10.5, new Thickness(8, 2, 8, 2));
            badgeCluster.Children.Add(_badgeRemoteStartup);
            initTop.Children.Add(badgeCluster);

            initTop.Children.Add(CreateConfigLabel("INICIALIZAÇÃO"));
            stack.Children.Add(initTop);

            var segmentHost = new Border
            {
                Background = Theme.NeutralBrush(),
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(3)
            };
            var segmentGrid = new UniformGrid { Columns = 3 };

            _radRemoteModeOff = new RadioButton
            {
                GroupName = "RemoteStartupMode",
                Content = "Desligado",
                Style = UiStyles.CreateModeSegmentStyle(),
                IsChecked = true,
                ToolTip = "O Player Não é Inicializado Automaticamente no Totem."
            };
            _radRemoteModeOff.Click += (s, e) => OnChangeRemoteStartupMode("Normal");

            _radRemoteModeKiosk = new RadioButton
            {
                GroupName = "RemoteStartupMode",
                Content = "Kiosk",
                Style = UiStyles.CreateModeSegmentStyle(),
                IsChecked = false,
                ToolTip = "O Player Substitui o Windows Explorer no Logon do Usuário no Totem (sem área de trabalho)."
            };
            _radRemoteModeKiosk.Click += (s, e) => OnChangeRemoteStartupMode("Kiosk");

            _radRemoteModeDesktop = new RadioButton
            {
                GroupName = "RemoteStartupMode",
                Content = "Área de Trabalho",
                Style = UiStyles.CreateModeSegmentStyle(),
                IsChecked = false,
                ToolTip = "O Totem Carrega Normalmente e Após Alguns Segundos o Player Abre em Tela Cheia."
            };
            _radRemoteModeDesktop.Click += (s, e) => OnChangeRemoteStartupMode("Task");

            segmentGrid.Children.Add(_radRemoteModeOff);
            segmentGrid.Children.Add(_radRemoteModeKiosk);
            segmentGrid.Children.Add(_radRemoteModeDesktop);
            segmentHost.Child = segmentGrid;
            stack.Children.Add(segmentHost);

            stack.Children.Add(UiStyles.CreateHairlineDivider(new Thickness(0, 6, 0, 6)));

            // --- REPETIÇÃO ---
            var lblLoop = CreateConfigLabel("REPETIÇÃO");
            lblLoop.Margin = new Thickness(0, 0, 0, 4);
            stack.Children.Add(lblLoop);

            var radStack = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            _radRemoteLoopSingle = new RadioButton
            {
                GroupName = "RemoteLoopMode",
                Content = "Repetir o Arquivo Selecionado",
                Style = UiStyles.CreateModernRadioStyle(),
                Margin = new Thickness(0, 1, 10, 1),
                IsChecked = true
            };
            _radRemoteLoopSingle.Click += (s, e) => OnChangeRemoteLoopMode(false);
            radStack.Children.Add(_radRemoteLoopSingle);

            _radRemoteLoopPlaylist = new RadioButton
            {
                GroupName = "RemoteLoopMode",
                Content = "Repetir Conteúdo da Pasta",
                Style = UiStyles.CreateModernRadioStyle(),
                Margin = new Thickness(0, 1, 0, 1),
                IsChecked = false
            };
            _radRemoteLoopPlaylist.Click += (s, e) => OnChangeRemoteLoopMode(true);
            radStack.Children.Add(_radRemoteLoopPlaylist);
            stack.Children.Add(radStack);

            stack.Children.Add(UiStyles.CreateHairlineDivider(new Thickness(0, 6, 0, 6)));

            // --- ÁUDIO ---
            var audioRow = new DockPanel();
            var lblAudio = CreateConfigLabel("ÁUDIO");
            lblAudio.Margin = new Thickness(0, 0, 12, 0);
            DockPanel.SetDock(lblAudio, Dock.Left);
            audioRow.Children.Add(lblAudio);

            var audioStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _btnRemoteAudio = new Button
            {
                Width = 38,
                Height = 28,
                Padding = new Thickness(0),
                Focusable = false,
                VerticalAlignment = VerticalAlignment.Center,
                Content = UiStyles.BuildVolumeIcon(_isMuted),
                Style = UiStyles.CreateVolumeButtonStyle(_isMuted),
                ToolTip = "Alternar áudio remoto do Totem (Mudo / Som Ligado)"
            };
            _btnRemoteAudio.Click += (s, e) => OnToggleRemoteAudio();
            audioStack.Children.Add(_btnRemoteAudio);

            _lblRemoteAudioStatus = new TextBlock
            {
                Text = _isMuted ? "Mute" : "Som Ligado",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = _isMuted ? Theme.DangerBrush : Theme.SuccessBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            audioStack.Children.Add(_lblRemoteAudioStatus);
            audioRow.Children.Add(audioStack);

            stack.Children.Add(audioRow);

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

            // File browse + Selected name pill
            var selGrid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            selGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            selGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var btnBrowse = UiStyles.CreateGhostButton("Arquivo...", 28, UiStyles.IconFile);
            btnBrowse.Margin = new Thickness(0, 0, 6, 0);
            btnBrowse.ToolTip = "Selecionar mídia para enviar ao Totem";
            btnBrowse.Click += OnBrowseUploadFileClick;
            Grid.SetColumn(btnBrowse, 0);
            selGrid.Children.Add(btnBrowse);

            var selBox = new Border
            {
                Height = 28,
                Background = Theme.InputBg,
                BorderBrush = Theme.InputBorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(9, 0, 9, 0)
            };
            _lblSelectedUploadFile = new TextBlock
            {
                Text = "Nenhum arquivo selecionado",
                FontSize = 12,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            selBox.Child = _lblSelectedUploadFile;
            Grid.SetColumn(selBox, 1);
            selGrid.Children.Add(selBox);

            panel.Children.Add(selGrid);

            // Compact inline Checkboxes
            var checksWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 7), VerticalAlignment = VerticalAlignment.Center };

            _chkPlayImmediately = new CheckBox
            {
                Content = "Reproduzir imediatamente",
                IsChecked = true,
                Style = UiStyles.CreateNotionCheckBoxStyle(),
                FontWeight = FontWeights.Medium,
                Margin = new Thickness(0, 1, 14, 1),
                ToolTip = "Trocar e reproduzir imediatamente ao enviar"
            };
            checksWrap.Children.Add(_chkPlayImmediately);

            _chkOverwrite = new CheckBox
            {
                Content = "Substituir se existir",
                IsChecked = true,
                Style = UiStyles.CreateNotionCheckBoxStyle(),
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 1, 0, 1),
                ToolTip = "Substituir arquivo se já existir com o mesmo nome"
            };
            checksWrap.Children.Add(_chkOverwrite);
            panel.Children.Add(checksWrap);

            // Upload button
            _btnUpload = UiStyles.CreateAccentButton("Enviar Mídia para o Totem", 30, UiStyles.IconUpload);
            _btnUpload.FontSize = 12;
            _btnUpload.FontWeight = FontWeights.SemiBold;
            _btnUpload.IsEnabled = false;
            _btnUpload.Click += OnStartUploadClick;
            panel.Children.Add(_btnUpload);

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
            var card = UiStyles.CreateCard(new Thickness(14, 12, 14, 12), 6);

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Header + Folder path + actions
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 1: File list
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 2: File action buttons

            // 0: Folder info row
            var folderGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            folderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            folderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var folderInfoPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            folderInfoPanel.Children.Add(UiStyles.CreateSectionHeader("ARQUIVOS NA PASTA DO TOTEM", UiStyles.IconFolder, Theme.TextSecondaryBrush));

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

            _btnChangeFolder = UiStyles.CreateGhostButton("Alterar Pasta...", 28, UiStyles.IconFolder);
            _btnChangeFolder.Click += OnChangeFolderClick;
            folderBtns.Children.Add(_btnChangeFolder);

            var btnRefresh = new Button
            {
                Content = UiStyles.CreateVectorIcon(UiStyles.IconRefresh, Theme.TextPrimary, 13, 1.75, false),
                Width = 28,
                Height = 28,
                ToolTip = "Recarregar Lista de Mídias",
                Margin = new Thickness(6, 0, 0, 0),
                Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 6, new Thickness(0), Theme.Border)
            };
            btnRefresh.Click += async (s, e) => await RefreshFilesAsync();
            folderBtns.Children.Add(btnRefresh);

            Grid.SetColumn(folderBtns, 1);
            folderGrid.Children.Add(folderBtns);

            Grid.SetRow(folderGrid, 0);
            grid.Children.Add(folderGrid);

            // 1: File ListBox (dinâmica: 3 linhas por padrão, expande com scroll até 10 linhas)
            _lstFiles = new ListBox
            {
                Background = Theme.InputBg,
                BorderBrush = Theme.BorderBrush,
                Foreground = Theme.TextPrimary,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(2),
                Margin = new Thickness(0, 0, 0, 10),
                MinHeight = 96,
                MaxHeight = 290,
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

            // 2: File action buttons
            var actionsGrid = new Grid();
            actionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            actionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _btnPlaySelected = UiStyles.CreatePrimaryButton("Tocar Agora", 34, UiStyles.IconPlay);
            _btnPlaySelected.IsEnabled = false;
            _btnPlaySelected.Click += OnPlaySelectedFileClick;
            Grid.SetColumn(_btnPlaySelected, 0);
            actionsGrid.Children.Add(_btnPlaySelected);

            _btnDeleteSelected = UiStyles.CreateDangerButton("Apagar Arquivo", 34, UiStyles.IconTrash);
            _btnDeleteSelected.IsEnabled = false;
            _btnDeleteSelected.Padding = new Thickness(12, 3, 12, 3);
            _btnDeleteSelected.Click += OnDeleteSelectedFileClick;
            Grid.SetColumn(_btnDeleteSelected, 2);
            actionsGrid.Children.Add(_btnDeleteSelected);

            Grid.SetRow(actionsGrid, 2);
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
                Padding = new Thickness(18, 6, 18, 6)
            };

            var dock = new DockPanel();

            var lblVersionLeft = new TextBlock
            {
                Text = string.Format("Versão {0} | WJR 2026", AppInfo.DisplayVersion.TrimStart('v')),
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextMutedBrush,
                Opacity = 0.55,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(lblVersionLeft, Dock.Left);
            dock.Children.Add(lblVersionLeft);

            var operatorPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            _lblOperatorFooter = new TextBlock
            {
                Text = string.Format("Operador: {0} ({1})", _config.ClientName, Environment.MachineName),
                FontSize = 11,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            operatorPanel.Children.Add(_lblOperatorFooter);

            var btnEditOp = UiStyles.CreateGhostButton("Alterar Nome", 22, UiStyles.IconEdit);
            btnEditOp.FontSize = 10.5;
            btnEditOp.Padding = new Thickness(6, 0, 6, 0);
            btnEditOp.ToolTip = "Alterar sua identificação exibida no Player";
            btnEditOp.Click += (s, e) => OnRenameOperatorClick();
            operatorPanel.Children.Add(btnEditOp);

            DockPanel.SetDock(operatorPanel, Dock.Right);
            dock.Children.Add(operatorPanel);

            footerBorder.Child = dock;
            return footerBorder;
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            _telemetryTimer = new DispatcherTimer();
            _telemetryTimer.Interval = TimeSpan.FromSeconds(AppInfo.HeartbeatIntervalSeconds);
            _telemetryTimer.Tick += OnTelemetryTick;

            SetConnectionState(false, "Desconectado");
            if (_lblCurrentFolder != null) _lblCurrentFolder.Text = "Pasta: Clique em \"Conectar / Parear\" para iniciar";
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _isClosing = true;

            if (_telemetryTimer != null)
            {
                _telemetryTimer.Stop();
            }

            if (_api != null)
            {
                try
                {
                    _api.ReleaseSession();
                }
                catch { }
            }
        }

        private void AttachApiClient(SyncApiClient api)
        {
            if (_api != null)
            {
                _api.SessionLost -= OnApiSessionLost;
            }
            _api = api;
            if (_api != null)
            {
                _api.SessionLost += OnApiSessionLost;
            }
        }

        private void OnApiSessionLost(string message)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_isClosing || _isObserverMode) return;
                _isObserverMode = true;
                string msg = string.IsNullOrEmpty(message)
                    ? "Sessão liberada ou expirada no Totem. Clique em \"Assumir Controle\" para operar."
                    : (message + " Clique em \"Assumir Controle\" para operar.");
                ShowObserverBanner(true, msg);
                SetConnectionState(true, string.Format("Observando ({0})", _config.LastKnownIp));
            }));
        }

        private async Task TryConnectWithSavedConfig()
        {
            if (_isClosing) return;
            if (_telemetryTimer != null) _telemetryTimer.Stop();
            SetConnectionState(false, "Conectando (" + _config.LastKnownIp + ")...");

            AttachApiClient(new SyncApiClient(_config));

            InfoResponse info = null;
            string err = null;
            bool connected = await Task.Run(() => _api.TestConnection(out info, out err));
            if (_isClosing) return;

            bool totemMismatch = connected && info != null &&
                !string.IsNullOrEmpty(_config.PairedTotemId) &&
                !string.IsNullOrEmpty(info.TotemId) &&
                !string.Equals(info.TotemId, _config.PairedTotemId, StringComparison.OrdinalIgnoreCase);

            if (!connected || info == null || totemMismatch)
            {
                await SearchTotemOnLanAsync();
                return;
            }

            if (!string.IsNullOrEmpty(info.TotemName))
            {
                _lblTotemTitle.Text = info.TotemName;
            }

            bool acquired = await AcquireSessionAndStartTelemetry();
            if (!acquired && !_isClosing && !string.IsNullOrEmpty(_config.PairedTotemId))
            {
                await SearchTotemOnLanAsync();
            }
        }

        private async Task SearchTotemOnLanAsync()
        {
            if (_isClosing) return;
            if (_telemetryTimer != null) _telemetryTimer.Stop();

            SetConnectionState(false, "Buscando na rede...");
            ShowOfflineBanner(true, "Totem não encontrado em " + _config.LastKnownIp + ". Buscando na rede local via UDP...");

            string newIp = null;
            int newPort = 0;
            string newName = null;
            bool found = await Task.Run(() => DiscoveryClient.TryFindTotemByUuid(_config.PairedTotemId, 3000, out newIp, out newPort, out newName));
            if (_isClosing) return;

            if (found && !string.IsNullOrEmpty(newIp))
            {
                string resolvedName = !string.IsNullOrEmpty(newName) ? newName : _config.PairedTotemName;
                int resolvedPort = newPort > 0 ? newPort : _config.HttpPort;
                _config.UpsertSavedTotem(_config.PairedTotemId, resolvedName, newIp, resolvedPort, _config.AuthToken);
                if (!string.IsNullOrEmpty(resolvedName))
                {
                    _lblTotemTitle.Text = resolvedName;
                }

                _consecutiveTelemetryFailures = 0;
                ShowOfflineBanner(false);
                SetConnectionState(false, "Totem reencontrado em " + newIp + "...");

                AttachApiClient(new SyncApiClient(_config));
                await AcquireSessionAndStartTelemetry();
            }
            else
            {
                SetConnectionState(false, "Totem offline");
                ShowOfflineBanner(true, "Totem não encontrado na rede local. Verifique se o Player está aberto no Totem.");
            }
        }

        private async Task TryReconnectAsync()
        {
            if (_isReconnecting || _isClosing) return;
            _isReconnecting = true;
            _lastAutoReconnectAttemptUtc = DateTime.UtcNow;
            if (_telemetryTimer != null) _telemetryTimer.Stop();

            try
            {
                _consecutiveTelemetryFailures = 0;
                ShowOfflineBanner(false);
                await TryConnectWithSavedConfig();
            }
            finally
            {
                _isReconnecting = false;
                if (!_isClosing && !_lastConnectedState && _config.IsPaired && _api != null && _telemetryTimer != null && !_telemetryTimer.IsEnabled)
                {
                    _telemetryTimer.Start();
                }
            }
        }

        private async Task<bool> AcquireSessionAndStartTelemetry()
        {
            if (_isClosing || _api == null) return false;

            string err = null;
            bool isReadOnly = false;
            string activeOp = null;
            bool acquired = await Task.Run(() => _api.AcquireSession(out isReadOnly, out activeOp, out err));
            if (_isClosing) return false;

            if (!acquired)
            {
                SetConnectionState(false, "Falha de conexão");
                ShowOfflineBanner(true, err ?? "Não foi possível conectar ao Totem.");
                return false;
            }

            _consecutiveTelemetryFailures = 0;
            ShowOfflineBanner(false);

            if (isReadOnly)
            {
                _isObserverMode = true;
                ShowObserverBanner(true, string.Format("Modo Observador — O operador \"{0}\" está no controle. Visualização em tempo real.", activeOp ?? "Remoto"));
                SetConnectionState(true, string.Format("Observando ({0})", _config.LastKnownIp));
            }
            else
            {
                _userReleasedControl = false;
                _isObserverMode = false;
                ShowObserverBanner(false);
                SetConnectionState(true, string.Format("Conectado ({0})", _config.LastKnownIp));
            }

            ApplyControlPermissions();
            await RefreshFilesAsync();
            if (_isClosing) return false;

            if (_telemetryTimer != null) _telemetryTimer.Start();
            return true;
        }

        private async void OnTelemetryTick(object sender, EventArgs e)
        {
            if (_isClosing || _isReconnecting || _isHeartbeatRunning || _api == null) return;
            _isHeartbeatRunning = true;

            try
            {
                var currentApi = _api;
                StatusResponse status = null;
                string err = null;
                bool ok = await Task.Run(() => currentApi.GetStatus(out status, out err));

                if (_isClosing || _api != currentApi || _api == null) return;

                if (!ok || status == null)
                {
                    _consecutiveTelemetryFailures++;
                    if (_consecutiveTelemetryFailures >= 3)
                    {
                        SetConnectionState(false, "Conexão perdida");
                        ShowOfflineBanner(true, "Conexão perdida com o Totem (" + _config.LastKnownIp + "). Tentando reconectar...");
                        if (!_isReconnecting && (DateTime.UtcNow - _lastAutoReconnectAttemptUtc).TotalSeconds >= 10)
                        {
                            var reconnectTask = TryReconnectAsync();
                        }
                    }
                    return;
                }

                if (_consecutiveTelemetryFailures > 0 || _offlineBannerShown)
                {
                    _consecutiveTelemetryFailures = 0;
                    ShowOfflineBanner(false);
                    SetConnectionState(true, string.Format(_isObserverMode ? "Observando ({0})" : "Conectado ({0})", _config.LastKnownIp));
                }

                if (!string.IsNullOrEmpty(status.TotemName) && !string.Equals(status.TotemName, _config.PairedTotemName, StringComparison.OrdinalIgnoreCase))
                {
                    _config.UpsertSavedTotem(_config.PairedTotemId, status.TotemName, _config.LastKnownIp, _config.HttpPort, _config.AuthToken);
                    _lblTotemTitle.Text = status.TotemName;
                }

                if (!_isObserverMode && !status.IsSessionOwner)
                {
                    bool reacquired = false;
                    if (!status.HasActiveSession && !_userReleasedControl)
                    {
                        string reErr = null;
                        bool reReadOnly = false;
                        string reOp = null;
                        bool reOk = await Task.Run(() => currentApi.AcquireSession(out reReadOnly, out reOp, out reErr));
                        if (_isClosing || _api != currentApi || _api == null) return;
                        if (reOk && !reReadOnly)
                        {
                            reacquired = true;
                            _isObserverMode = false;
                            ShowObserverBanner(false);
                            SetConnectionState(true, string.Format("Conectado ({0})", _config.LastKnownIp));
                        }
                    }

                    if (!reacquired)
                    {
                        _api.ClearLocalSession(true, status.ActiveClientName);
                        _isObserverMode = true;
                        string lostMsg = status.HasActiveSession
                            ? string.Format("Modo Observador — O operador \"{0}\" assumiu o controle.", status.ActiveClientName ?? "Remoto")
                            : "Sessão liberada ou expirada no Totem. Clique em \"Assumir Controle\" para operar.";
                        ShowObserverBanner(true, lostMsg);
                        SetConnectionState(true, string.Format("Observando ({0})", _config.LastKnownIp));
                    }
                }
                else if (_isObserverMode)
                {
                    string obsMsg = !status.HasActiveSession
                        ? "O Totem está livre! Clique em \"Assumir Controle\" para operar."
                        : string.Format("Modo Observador — O operador \"{0}\" está no controle. Visualização em tempo real.", status.ActiveClientName ?? "Remoto");
                    ShowObserverBanner(true, obsMsg);
                }

                UpdateStatusUi(status);
            }
            catch
            {
                if (_isClosing) return;
                _consecutiveTelemetryFailures++;
                if (_consecutiveTelemetryFailures >= 3)
                {
                    SetConnectionState(false, "Falha de comunicação");
                    ShowOfflineBanner(true, "Falha ao se comunicar com o Totem. Tentando reconectar...");
                    if (!_isReconnecting && (DateTime.UtcNow - _lastAutoReconnectAttemptUtc).TotalSeconds >= 10)
                    {
                        var reconnectTask = TryReconnectAsync();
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

            _lblNowPlaying.Text = string.IsNullOrEmpty(s.CurrentFileName)
                ? (string.IsNullOrEmpty(s.CurrentFile) ? "Nenhuma mídia em reprodução" : s.CurrentFile)
                : s.CurrentFileName;

            if (s.DurationSeconds > 0)
            {
                _pbPlayback.Maximum = s.DurationSeconds;
                _pbPlayback.Value = Math.Min(s.PositionSeconds, s.DurationSeconds);
                _lblTimeProgress.Text = string.Format("{0} / {1}", s.PositionText ?? "00:00", s.DurationText ?? "00:00");
            }
            else
            {
                _pbPlayback.Value = 0;
                _lblTimeProgress.Text = string.IsNullOrEmpty(s.PositionText) ? "00:00 / 00:00" : s.PositionText;
            }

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

            if (_btnMute != null)
            {
                _btnMute.Content = UiStyles.CreateVectorIcon(
                    _isMuted ? UiStyles.IconVolumeOff : UiStyles.IconVolumeOn,
                    Theme.TextPrimary,
                    14,
                    1.85,
                    false);
                _btnMute.ToolTip = _isMuted ? "Ativar Som" : "Silenciar (Mudo)";
            }

            _isUpdatingConfigUi = true;
            try
            {
                string mode = s.StartupMode ?? "Normal";
                if (string.Equals(mode, "Kiosk", StringComparison.OrdinalIgnoreCase))
                {
                    if (_radRemoteModeKiosk != null) _radRemoteModeKiosk.IsChecked = true;
                    UiStyles.UpdateStatusBadge(_badgeRemoteStartup, Theme.SuccessTint, Theme.Success, Theme.Success, "Kiosk Ativo");
                }
                else if (string.Equals(mode, "Task", StringComparison.OrdinalIgnoreCase))
                {
                    if (_radRemoteModeDesktop != null) _radRemoteModeDesktop.IsChecked = true;
                    UiStyles.UpdateStatusBadge(_badgeRemoteStartup, Color.FromArgb(28, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B), Theme.Accent, Theme.Accent, "Área de Trabalho Ativa");
                }
                else
                {
                    if (_radRemoteModeOff != null) _radRemoteModeOff.IsChecked = true;
                    UiStyles.UpdateStatusBadge(_badgeRemoteStartup, Theme.DangerTint, Theme.Danger, Theme.Danger, "Inicialização Desativada");
                }

                bool isPlaylist = s.PlaylistMode || (!s.LoopSingle && s.PlaylistMode);
                if (s.LoopSingle) isPlaylist = false;
                if (_radRemoteLoopPlaylist != null) _radRemoteLoopPlaylist.IsChecked = isPlaylist;
                if (_radRemoteLoopSingle != null) _radRemoteLoopSingle.IsChecked = !isPlaylist;

                if (_btnRemoteAudio != null)
                {
                    _btnRemoteAudio.Content = UiStyles.BuildVolumeIcon(_isMuted);
                    _btnRemoteAudio.Style = UiStyles.CreateVolumeButtonStyle(_isMuted);
                }
                if (_lblRemoteAudioStatus != null)
                {
                    _lblRemoteAudioStatus.Text = _isMuted ? "Mute" : "Som Ligado";
                    _lblRemoteAudioStatus.Foreground = _isMuted ? Theme.DangerBrush : Theme.SuccessBrush;
                }
            }
            finally
            {
                _isUpdatingConfigUi = false;
            }
        }

        private async Task RefreshFilesAsync()
        {
            if (_isClosing || _api == null) return;

            try
            {
                FolderResponse folder = null;
                string err = null;
                bool ok = await Task.Run(() => _api.GetFolder(out folder, out err));
                if (_isClosing) return;

                if (ok && folder != null)
                {
                    _lblCurrentFolder.Text = "Pasta: " + (folder.FolderPath ?? "");
                    _lblCurrentFolder.ToolTip = folder.FolderPath ?? "";

                    _lstFiles.Items.Clear();
                    if (folder.Files != null)
                    {
                        for (int i = 0; i < folder.Files.Count; i++)
                        {
                            var f = folder.Files[i];

                            var itemGrid = new Grid();
                            itemGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Index
                            itemGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Icon
                            itemGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Name
                            itemGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Size

                            var idxPill = new Border
                            {
                                Background = Theme.NeutralBrush(),
                                CornerRadius = new CornerRadius(4),
                                Padding = new Thickness(5, 1, 5, 1),
                                Margin = new Thickness(0, 0, 8, 0),
                                VerticalAlignment = VerticalAlignment.Center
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
                                Theme.TextSecondaryBrush,
                                13,
                                1.6,
                                false);
                            typeIcon.Margin = new Thickness(0, 0, 7, 0);
                            Grid.SetColumn(typeIcon, 1);
                            itemGrid.Children.Add(typeIcon);

                            var nameBlock = new TextBlock
                            {
                                Text = f.FileName,
                                FontSize = 12.5,
                                Foreground = Theme.TextPrimary,
                                VerticalAlignment = VerticalAlignment.Center,
                                TextTrimming = TextTrimming.CharacterEllipsis
                            };
                            Grid.SetColumn(nameBlock, 2);
                            itemGrid.Children.Add(nameBlock);

                            var sizePill = UiStyles.CreateBadge(
                                f.SizeFormatted ?? "",
                                Theme.Neutral,
                                Theme.TextSecondary,
                                10.5,
                                new Thickness(7, 1, 7, 1),
                                Theme.Border);
                            sizePill.Margin = new Thickness(8, 0, 0, 0);
                            Grid.SetColumn(sizePill, 3);
                            itemGrid.Children.Add(sizePill);

                            var lbi = new ListBoxItem
                            {
                                Content = itemGrid,
                                Tag = f.FileName
                            };
                            _lstFiles.Items.Add(lbi);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _lblCurrentFolder.Text = "Erro ao listar pasta: " + ex.Message;
            }
        }

        private async void OnPlaySelectedFileClick(object sender, RoutedEventArgs e)
        {
            var lbi = _lstFiles.SelectedItem as ListBoxItem;
            if (lbi == null || _api == null) return;

            var filename = lbi.Tag as string;
            if (string.IsNullOrEmpty(filename)) return;

            _btnPlaySelected.IsEnabled = false;
            try
            {
                string err = null;
                bool ok = await Task.Run(() => _api.SelectMedia(filename, out err));
                if (ok)
                {
                    _lblNowPlaying.Text = filename;
                }
                else
                {
                    MessageBox.Show(err ?? "Erro ao trocar mídia.", "VideoKioskSync Client", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            finally
            {
                _btnPlaySelected.IsEnabled = _lstFiles.SelectedItem != null && !_isObserverMode;
            }
        }

        private async void OnDeleteSelectedFileClick(object sender, RoutedEventArgs e)
        {
            var lbi = _lstFiles.SelectedItem as ListBoxItem;
            if (lbi == null || _api == null) return;

            var filename = lbi.Tag as string;
            if (string.IsNullOrEmpty(filename)) return;

            var confirm = MessageBox.Show(
                string.Format("Tem certeza que deseja apagar o arquivo '{0}' do Totem?", filename),
                "Confirmar Exclusão Remota",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm != MessageBoxResult.Yes) return;

            _btnDeleteSelected.IsEnabled = false;
            try
            {
                string err = null;
                bool ok = await Task.Run(() => _api.DeleteMedia(filename, out err));
                if (ok)
                {
                    await RefreshFilesAsync();
                }
                else
                {
                    MessageBox.Show(err ?? "Erro ao apagar arquivo no Totem.", "VideoKioskSync Client", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            finally
            {
                _btnDeleteSelected.IsEnabled = _lstFiles.SelectedItem != null && !_isObserverMode;
            }
        }

        private async void OnChangeFolderClick(object sender, RoutedEventArgs e)
        {
            if (_api == null) return;

            var current = _lblCurrentFolder.Text.Replace("Pasta: ", "").Trim();
            var dlg = new FolderDialog(_api, current);
            dlg.Owner = this;
            if (dlg.ShowDialog() == true)
            {
                await RefreshFilesAsync();
            }
        }

        private void OnBrowseUploadFileClick(object sender, RoutedEventArgs e)
        {
            var ofd = new OpenFileDialog
            {
                Title = "Selecione uma mídia para enviar ao Totem",
                Filter = "Mídias Suportadas (*.mp4;*.wmv;*.avi;*.mov;*.mkv;*.jpg;*.png)|*.mp4;*.m4v;*.wmv;*.avi;*.mov;*.mkv;*.jpg;*.jpeg;*.png;*.bmp;*.gif|Vídeos (*.mp4;*.wmv;*.avi;*.mov;*.mkv)|*.mp4;*.m4v;*.wmv;*.avi;*.mov;*.mkv|Imagens (*.jpg;*.png;*.bmp;*.gif)|*.jpg;*.jpeg;*.png;*.bmp;*.gif|Todos os Arquivos (*.*)|*.*"
            };

            if (ofd.ShowDialog() == true)
            {
                _uploadFilePath = ofd.FileName;
                var fi = new FileInfo(_uploadFilePath);
                _lblSelectedUploadFile.Text = string.Format("{0} ({1:0.0} MB)", fi.Name, fi.Length / (1024.0 * 1024.0));
                _lblSelectedUploadFile.Foreground = Theme.TextPrimary;
                _lblSelectedUploadFile.ToolTip = _uploadFilePath;
                _btnUpload.IsEnabled = !_isObserverMode && _api != null && _api.HasValidSession;
            }
        }

        private async void OnStartUploadClick(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_uploadFilePath) || !File.Exists(_uploadFilePath) || _api == null) return;

            _btnUpload.IsEnabled = false;
            _pbUpload.IsIndeterminate = false;
            _pbUpload.Value = 0;
            _pbUpload.Visibility = Visibility.Visible;
            _lblUploadStatus.Foreground = Theme.TextSecondaryBrush;
            _lblUploadStatus.Text = "Enviando... 0%";

            var playImmediately = _chkPlayImmediately.IsChecked == true;
            var overwrite = _chkOverwrite.IsChecked == true;

            try
            {
                string err = null;
                bool ok = await Task.Run(() => _api.UploadMedia(
                    _uploadFilePath,
                    playImmediately,
                    overwrite,
                    out err,
                    pct => Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_isClosing) return;
                        _pbUpload.Value = pct;
                        _lblUploadStatus.Text = string.Format("Enviando... {0}%", pct);
                    }))));

                if (ok)
                {
                    _lblUploadStatus.Foreground = Theme.SuccessBrush;
                    _lblUploadStatus.Text = playImmediately ? "Enviada e reproduzindo!" : "Enviada com sucesso!";
                    await RefreshFilesAsync();
                }
                else
                {
                    _lblUploadStatus.Foreground = Theme.DangerBrush;
                    _lblUploadStatus.Text = "Falha: " + (err ?? "Erro desconhecido");
                }
            }
            catch (Exception ex)
            {
                _lblUploadStatus.Foreground = Theme.DangerBrush;
                _lblUploadStatus.Text = "Erro: " + ex.Message;
            }
            finally
            {
                _btnUpload.IsEnabled = !_isObserverMode && _api != null && _api.HasValidSession;
                _pbUpload.Visibility = Visibility.Collapsed;
            }
        }

        private async void OnForceUnlockClick(object sender, RoutedEventArgs e)
        {
            if (_api == null) return;

            var confirm = MessageBox.Show(
                "Deseja forçar o desbloqueio da sessão no Totem?\nIsso desconectará o operador atual.",
                "Forçar Desbloqueio",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes) return;

            string err = null;
            bool ok = await Task.Run(() => _api.ForceUnlock(out err));
            if (_isClosing) return;
            if (ok)
            {
                _userReleasedControl = false;
                ShowObserverBanner(false);
                await AcquireSessionAndStartTelemetry();
            }
            else
            {
                MessageBox.Show(err ?? "Não foi possível forçar o desbloqueio.", "VideoKioskSync Client", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async Task TryAcquireExclusiveControlAsync()
        {
            if (_isClosing || _api == null) return;
            string err = null;
            bool isReadOnly = false;
            string activeOp = null;
            bool ok = await Task.Run(() => _api.AcquireSession(out isReadOnly, out activeOp, out err));
            if (_isClosing) return;

            if (ok && !isReadOnly)
            {
                _userReleasedControl = false;
                _isObserverMode = false;
                ShowObserverBanner(false);
                SetConnectionState(true, "Conectado (" + _config.LastKnownIp + ")");
                ApplyControlPermissions();
                MessageBox.Show("Controle exclusivo adquirido com sucesso! Você agora é o operador deste Totem.", "VideoKioskSync Client", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show(string.Format("O Totem ainda está sob controle do operador '{0}'. Aguarde a liberação.", activeOp ?? "Remoto"), "VideoKioskSync Client", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void OnReleaseControlClick(object sender, RoutedEventArgs e)
        {
            if (_isClosing || _api == null || _isObserverMode) return;
            var confirm = MessageBox.Show(
                "Deseja liberar o controle deste Totem?\nOutro operador na rede poderá assumir o controle.",
                "Liberar Controle",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm != MessageBoxResult.Yes) return;

            _userReleasedControl = true;
            await Task.Run(() => _api.ReleaseSession());
            if (_isClosing) return;
            _isObserverMode = true;
            ShowObserverBanner(true, "Você liberou o controle deste Totem e agora está em Modo Observador.");
            SetConnectionState(true, "Observando (" + _config.LastKnownIp + ")");
            ApplyControlPermissions();
        }

        private async void OnUnpairClick(object sender, RoutedEventArgs e)
        {
            if (_isClosing || _api == null) return;
            var confirm = MessageBox.Show(
                "Deseja desparear este Totem?\nIsso forçará a desconexão e removerá a confiança salva tanto no Player quanto neste Client.",
                "Desparear Totem",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            if (_telemetryTimer != null) _telemetryTimer.Stop();

            var prevApi = _api;
            AttachApiClient(null);
            await Task.Run(() =>
            {
                string unpairErr;
                prevApi.Unpair(out unpairErr);
            });
            if (_isClosing) return;

            _config.ClearPairing();
            _userReleasedControl = false;
            _isObserverMode = false;
            ShowObserverBanner(false);
            _consecutiveTelemetryFailures = 0;
            ShowOfflineBanner(false);
            _lblTotemTitle.Text = AppInfo.ClientTitle;
            if (_lstFiles != null) _lstFiles.Items.Clear();
            if (_lblCurrentFolder != null) _lblCurrentFolder.Text = "Pasta: Totem despareado";
            SetConnectionState(false, "Desconectado");
        }

        private void OnRenameOperatorClick()
        {
            string current = string.IsNullOrEmpty(_config.ClientName) ? "Usuario1" : _config.ClientName;
            var dlg = new PromptDialog("Identificação do Operador", "Digite sua identificação exibida no VKS Player:", current);
            dlg.Owner = this;
            if (dlg.ShowDialog() == true)
            {
                string newName = (dlg.ResultText ?? "").Trim();
                if (string.IsNullOrEmpty(newName)) newName = "Usuario1";
                _config.ClientName = newName;
                _config.Save();
                if (_lblOperatorFooter != null)
                {
                    _lblOperatorFooter.Text = string.Format("Operador: {0} ({1})", _config.ClientName, Environment.MachineName);
                }
            }
        }

        private async void OnRenameTotemClick(object sender, RoutedEventArgs e)
        {
            if (_api == null || _isObserverMode) return;

            string current = !string.IsNullOrEmpty(_config.PairedTotemName) ? _config.PairedTotemName : "KIOSK TELA1";
            var dlg = new PromptDialog("Identificação do VKS Player", "Identificação do VKS Player (Ex: Localização da Tela (11° - Recepção)):", current);
            dlg.Owner = this;
            if (dlg.ShowDialog() == true)
            {
                string newName = (dlg.ResultText ?? "").Trim();
                if (string.IsNullOrEmpty(newName) || string.Equals(newName, current, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                string err = null;
                bool ok = await Task.Run(() => _api.RenameTotem(newName, out err));
                if (ok)
                {
                    _config.UpsertSavedTotem(_config.PairedTotemId, newName, _config.LastKnownIp, _config.HttpPort, _config.AuthToken);
                    _lblTotemTitle.Text = newName;
                    MessageBox.Show(string.Format("Identificação do Totem alterada com sucesso para:\n\"{0}\"", newName), "VideoKioskSync Client", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show(err ?? "Erro ao alterar identificação.", "VideoKioskSync Client", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void OnPairMenuClick(object sender, RoutedEventArgs e)
        {
            ShowPairingDialog();
        }

        private async void ShowPairingDialog()
        {
            if (_isClosing) return;
            if (_telemetryTimer != null) _telemetryTimer.Stop();

            var dlg = new PairingDialog(_config, string.Empty, _config.HttpPort, _lastConnectedState);
            dlg.Owner = this;
            if (dlg.ShowDialog() == true)
            {
                if (_isClosing) return;
                _userReleasedControl = false;

                if (_api != null)
                {
                    var prevApi = _api;
                    AttachApiClient(null);
                    await Task.Run(() => { try { prevApi.ReleaseSession(); } catch { } });
                    if (_isClosing) return;
                }

                string totemName = !string.IsNullOrEmpty(dlg.PairedTotemName) ? dlg.PairedTotemName : dlg.PairedHost;
                _config.UpsertSavedTotem(dlg.PairedTotemId, totemName, dlg.PairedHost, dlg.PairedPort, dlg.PairedToken);
                _lblTotemTitle.Text = totemName;

                await TryConnectWithSavedConfig();
            }
            else if (dlg.WasUnpaired)
            {
                if (_isClosing) return;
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
                _lblTotemTitle.Text = AppInfo.ClientTitle;
                if (_lstFiles != null) _lstFiles.Items.Clear();
                if (_lblCurrentFolder != null) _lblCurrentFolder.Text = "Pasta: Nenhum totem conectado";
                SetConnectionState(false, "Desconectado");
            }
            else if (!_isClosing && _api != null && _lastConnectedState && _telemetryTimer != null)
            {
                _telemetryTimer.Start();
            }
        }

        private void ApplyControlPermissions()
        {
            bool canEdit = !_isObserverMode && _api != null && _api.HasValidSession;

            if (_btnPrev != null) _btnPrev.IsEnabled = canEdit;
            if (_btnPlayPause != null) _btnPlayPause.IsEnabled = canEdit;
            if (_btnStop != null) _btnStop.IsEnabled = canEdit;
            if (_btnNext != null) _btnNext.IsEnabled = canEdit;
            if (_btnMute != null) _btnMute.IsEnabled = canEdit;
            if (_btnUnpair != null) _btnUnpair.Visibility = (_api != null && _config.IsPaired) ? Visibility.Visible : Visibility.Collapsed;
            if (_btnPlaySelected != null) _btnPlaySelected.IsEnabled = canEdit && _lstFiles != null && _lstFiles.SelectedItem != null;
            if (_btnDeleteSelected != null) _btnDeleteSelected.IsEnabled = canEdit && _lstFiles != null && _lstFiles.SelectedItem != null;
            if (_btnUpload != null) _btnUpload.IsEnabled = canEdit && !string.IsNullOrEmpty(_uploadFilePath);
            if (_btnChangeFolder != null) _btnChangeFolder.IsEnabled = canEdit;
            if (_btnRenameTotem != null) _btnRenameTotem.IsEnabled = canEdit;
            if (_btnReleaseControl != null) _btnReleaseControl.Visibility = (!_isObserverMode && canEdit) ? Visibility.Visible : Visibility.Collapsed;

            if (_radRemoteModeOff != null) _radRemoteModeOff.IsEnabled = canEdit;
            if (_radRemoteModeKiosk != null) _radRemoteModeKiosk.IsEnabled = canEdit;
            if (_radRemoteModeDesktop != null) _radRemoteModeDesktop.IsEnabled = canEdit;
            if (_radRemoteLoopSingle != null) _radRemoteLoopSingle.IsEnabled = canEdit;
            if (_radRemoteLoopPlaylist != null) _radRemoteLoopPlaylist.IsEnabled = canEdit;
            if (_btnRemoteAudio != null) _btnRemoteAudio.IsEnabled = canEdit;
        }

        private async void OnChangeRemoteStartupMode(string mode)
        {
            if (_isUpdatingConfigUi || _api == null) return;
            if (_isObserverMode)
            {
                MessageBox.Show("Você está em Modo Observador.\nApenas o operador conectado pode alterar configurações do Totem.", "VideoKioskSync Client", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string err = null;
            bool ok = await Task.Run(() => _api.SetRemoteStartupMode(mode, out err));
            if (!ok)
            {
                MessageBox.Show(err ?? "Erro ao alterar modo de inicialização no Totem.", "VideoKioskSync Client", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void OnChangeRemoteLoopMode(bool playlistMode)
        {
            if (_isUpdatingConfigUi || _api == null) return;
            if (_isObserverMode)
            {
                MessageBox.Show("Você está em Modo Observador.\nApenas o operador conectado pode alterar o modo de repetição do Totem.", "VideoKioskSync Client", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string err = null;
            bool ok = await Task.Run(() => _api.SetRemoteLoopMode(playlistMode, out err));
            if (!ok)
            {
                MessageBox.Show(err ?? "Erro ao alterar modo de repetição no Totem.", "VideoKioskSync Client", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void OnToggleRemoteAudio()
        {
            if (_api == null) return;
            if (_isObserverMode)
            {
                MessageBox.Show("Você está em Modo Observador.\nApenas o operador conectado pode alterar o som do Totem.", "VideoKioskSync Client", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string err = null;
            bool ok = await Task.Run(() => _api.SetMute(!_isMuted, out err));
            if (!ok && !string.IsNullOrEmpty(err))
            {
                MessageBox.Show(err, "VideoKioskSync Client", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void SetConnectionState(bool connected, string statusText)
        {
            _lastConnectedState = connected;
            _lastConnectionText = statusText;

            if (_statusBadge != null)
            {
                if (connected)
                {
                    Color bg = _isObserverMode ? Theme.WarningTint : Theme.SuccessTint;
                    Color fg = _isObserverMode ? Theme.Warning : Theme.Success;
                    UiStyles.UpdateStatusBadge(_statusBadge, bg, fg, fg, statusText);
                }
                else
                {
                    UiStyles.UpdateStatusBadge(_statusBadge, Theme.DangerTint, Theme.Danger, Theme.Danger, statusText);
                }
                _statusBadge.ToolTip = statusText;
            }

            ApplyControlPermissions();
        }

        public void ShowOfflineBanner(bool show, string message = null)
        {
            _offlineBannerShown = show;
            if (!string.IsNullOrEmpty(message)) _offlineMessage = message;

            if (_offlineBanner == null) return;
            _offlineBanner.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!string.IsNullOrEmpty(message) && _lblOfflineBannerText != null)
            {
                _lblOfflineBannerText.Text = message;
            }
        }

        public void ShowObserverBanner(bool show, string message = null)
        {
            if (!string.IsNullOrEmpty(message)) _observerMessage = message;

            if (_observerBanner == null) return;
            Visibility targetVis = show ? Visibility.Visible : Visibility.Collapsed;
            if (_observerBanner.Visibility != targetVis)
            {
                _observerBanner.Visibility = targetVis;
            }
            if (!string.IsNullOrEmpty(message) && _lblObserverBannerText != null && _lblObserverBannerText.Text != message)
            {
                _lblObserverBannerText.Text = message;
            }
        }
    }

    public class PromptDialog : Window
    {
        public string ResultText { get; private set; }

        public PromptDialog(string title, string prompt, string defaultValue = "")
        {
            Title = title;
            Width = 440;
            Height = 190;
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

            var txt = new TextBox
            {
                Text = defaultValue,
                Height = 32,
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 0, 14)
            };
            Grid.SetRow(txt, 1);
            grid.Children.Add(txt);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var btnCancel = UiStyles.CreateGhostButton("Cancelar", 30);
            btnCancel.Width = 90;
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.Click += (s, e) => { DialogResult = false; Close(); };
            btns.Children.Add(btnCancel);

            var btnOk = UiStyles.CreatePrimaryButton("Salvar", 30, UiStyles.IconSave);
            btnOk.Width = 98;
            Action submit = () =>
            {
                ResultText = txt.Text.Trim();
                DialogResult = true;
                Close();
            };
            btnOk.Click += (s, e) => submit();
            txt.KeyDown += (s, e) => { if (e.Key == Key.Enter) submit(); };
            btns.Children.Add(btnOk);

            Grid.SetRow(btns, 2);
            grid.Children.Add(btns);

            Content = grid;
            Loaded += (s, e) => { txt.Focus(); txt.SelectAll(); };
        }
    }
}
