using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace VideoKioskSync {
    public class MainWindow : Window {
        private const string EmptyPathText = "Nenhum arquivo selecionado";
        private const string PlayButtonLabel = "PLAY";
        private const string ContinueButtonLabel = "CONTINUAR";

        private readonly SyncConfig _config;
        private readonly PlaylistManager _playlist;
        private readonly PairingService _pairingService;
        private readonly SessionManager _sessionManager;
        private KioskPlayerWindow _kioskWindow;

        // UI Controls - Header
        private Border _totemHeaderBadge;

        // UI Controls - Conexão e Sessão
        private TextBox _txtTotemIdent;
        private TextBlock _lblPinTotemName;
        private TextBlock _txtCurrentPin;
        private Border _sessionBadge;
        private Button _btnUnlockSession;
        private Button _btnUnpairActive;
        private Button _btnClearAllPaired;

        // UI Controls - Arquivo e Playlist
        private TextBlock _txtSelectedPath;
        private TextBlock _lblFolderStats;
        private ListBox _lstVideos;
        private Button _btnPlay;
        private Button _btnCtrlPrev;
        private Button _btnCtrlPlayPause;
        private Button _btnCtrlStop;
        private Button _btnCtrlNext;
        private Button _btnCtrlMute;

        // UI Controls - Configurações (Inicialização, Repetição e Áudio)
        private Border _badgeShell;
        private RadioButton _radModeOff;
        private RadioButton _radModeKiosk;
        private RadioButton _radModeDesktop;
        private Button _btnInfo;
        private RadioButton _radLoopSingle;
        private RadioButton _radLoopPlaylist;
        private Button _btnAudio;
        private TextBlock _txtAudioStatus;

        private bool _applyingMode;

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
            Height = 620;
            MinWidth = 840;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            UiStyles.ApplyNotionWindowDefaults(this);
            Background = Theme.WindowBg;
            Foreground = Theme.TextPrimary;
            Icon = UiStyles.GetAppIcon();

            BuildContent();

            Closed += (s, e) => {
                _playlist.PlaylistRefreshed -= OnPlaylistRefreshed;
                _pairingService.PinChanged -= OnPinChanged;
                _sessionManager.SessionStateChanged -= OnSessionStateChanged;
                if (_kioskWindow != null) {
                    _kioskWindow.Close();
                    _kioskWindow = null;
                }
                StartupEngine.EnsureExplorerRunning();
            };
        }

        private void BuildContent() {
            Background = Theme.WindowBg;
            Foreground = Theme.TextPrimary;

            var rootGrid = new Grid();
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Header
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 1: Workspace (2 columns)
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 2: Footer

            // 0. HEADER
            var header = BuildHeader();
            Grid.SetRow(header, 0);
            rootGrid.Children.Add(header);

            // 1. TWO-COLUMN WORKSPACE
            var contentGrid = new Grid { Margin = new Thickness(16, 14, 16, 14) };
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.02, GridUnitType.Star) });
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.18, GridUnitType.Star) });

            // Left Column: Card 1 (Conexão Remota) + Card 2 (Configurações)
            var leftGrid = new Grid();
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var syncCard = BuildRemoteConnectionCard();
            Grid.SetRow(syncCard, 0);
            leftGrid.Children.Add(syncCard);

            var configCard = BuildConfigCard();
            Grid.SetRow(configCard, 2);
            leftGrid.Children.Add(configCard);

            Grid.SetColumn(leftGrid, 0);
            contentGrid.Children.Add(leftGrid);

            // Right Column: Card 3 (Mídias & Play CTA)
            var mediaCard = BuildMediaPanel();
            Grid.SetColumn(mediaCard, 2);
            contentGrid.Children.Add(mediaCard);

            Grid.SetRow(contentGrid, 1);
            rootGrid.Children.Add(contentGrid);

            // 2. FOOTER
            var footer = BuildFooter();
            Grid.SetRow(footer, 2);
            rootGrid.Children.Add(footer);

            Content = rootGrid;

            SyncStartupModeUi();
            RefreshPlaylistUI();
            RestoreVisualState();
        }

        private FrameworkElement BuildHeader() {
            var headerBorder = new Border {
                Background = Theme.CardBg,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(18, 10, 18, 10)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Left: Icon + Title + Subtitle
            var leftHeader = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var iconBox = new Border {
                Width = 32,
                Height = 32,
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Theme.SuccessTint),
                BorderBrush = new SolidColorBrush(Color.FromArgb(90, Theme.Success.R, Theme.Success.G, Theme.Success.B)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            iconBox.Child = UiStyles.CreateVectorIcon(UiStyles.IconMonitor, Theme.SuccessBrush, 16, 1.8, false);
            leftHeader.Children.Add(iconBox);

            var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleStack.Children.Add(new TextBlock {
                Text = AppInfo.PlayerTitle,
                FontSize = 15.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            titleStack.Children.Add(new TextBlock {
                Text = "Exiba mídias em tela cheia offline ou controle na rede local pelo VKS Client",
                FontSize = 11.5,
                Foreground = Theme.TextSecondaryBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            leftHeader.Children.Add(titleStack);

            Grid.SetColumn(leftHeader, 0);
            grid.Children.Add(leftHeader);

            // Right: Badges & Theme Button
            var rightHeader = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            string totemDisplay = !string.IsNullOrEmpty(_config.TotemName) ? _config.TotemName : "KIOSK TELA1";
            _totemHeaderBadge = UiStyles.CreateStatusBadge(
                totemDisplay,
                Theme.Neutral,
                Theme.Text,
                null,
                11,
                new Thickness(9, 4, 9, 4),
                Theme.Border);
            _totemHeaderBadge.MaxWidth = 175;
            _totemHeaderBadge.Margin = new Thickness(0, 0, 8, 0);
            rightHeader.Children.Add(_totemHeaderBadge);

            var serverBadge = UiStyles.CreateStatusBadge(
                "Online",
                Theme.SuccessTint,
                Theme.Success,
                Theme.Success,
                11,
                new Thickness(9, 4, 9, 4));
            serverBadge.Margin = new Thickness(0, 0, 8, 0);
            serverBadge.ToolTip = "Servidor de controle remoto ativo na rede local";
            rightHeader.Children.Add(serverBadge);

            var btnTheme = new Button {
                Content = UiStyles.CreateVectorIcon(Theme.IsDark ? UiStyles.IconSun : UiStyles.IconMoon, Theme.TextPrimary, 14, 1.75, false),
                Width = 30,
                Height = 30,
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

            Grid.SetColumn(rightHeader, 1);
            grid.Children.Add(rightHeader);

            headerBorder.Child = grid;
            return headerBorder;
        }

        private Border BuildRemoteConnectionCard() {
            var card = UiStyles.CreateHeroCard(new Thickness(14, 12, 14, 12), 6);

            var stack = new StackPanel();

            // Header bar: Section title + Port chip + Port button
            var topRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };

            var portCluster = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(portCluster, Dock.Right);

            var portBadge = UiStyles.CreateBadge(
                string.Format("HTTP :{0} • UDP :{1}", _config.EffectiveHttpPort, _config.DiscoveryPort),
                Theme.Neutral,
                Theme.TextSecondary,
                10.5,
                new Thickness(7, 2, 7, 2),
                Theme.Border);
            portBadge.Margin = new Thickness(0, 0, 6, 0);
            if (_config.EffectiveHttpPort != _config.HttpPort) {
                portBadge.ToolTip = string.Format("Porta configurada {0} ocupada; usando fallback temporário {1}", _config.HttpPort, _config.EffectiveHttpPort);
            }
            portCluster.Children.Add(portBadge);

            var btnPort = UiStyles.CreateGhostButton("Porta", 22, UiStyles.IconRefresh);
            btnPort.FontSize = 10.5;
            btnPort.Padding = new Thickness(6, 0, 6, 0);
            btnPort.ToolTip = "Alterar ou restaurar porta HTTP padrão (8899)";
            btnPort.Click += (s, e) => OnChangePortClick(portBadge);
            portCluster.Children.Add(btnPort);

            topRow.Children.Add(portCluster);

            var lblSection = UiStyles.CreateSectionHeader("CONEXÃO REMOTA", UiStyles.IconLink, Theme.AccentBrush);
            topRow.Children.Add(lblSection);
            stack.Children.Add(topRow);

            // Identificação row
            var nickGrid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            nickGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            nickGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            nickGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var lblNick = new TextBlock {
                Text = "Identificação:",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            Grid.SetColumn(lblNick, 0);
            nickGrid.Children.Add(lblNick);

            string currentIdent = string.IsNullOrEmpty(_config.TotemName) ? "KIOSK TELA1" : _config.TotemName;
            _txtTotemIdent = new TextBox {
                Text = currentIdent,
                Height = 28,
                Style = UiStyles.CreateModernTextBoxStyle(),
                ToolTip = "Nome para identificar este Kiosk na rede (editável aqui ou pelo VKS Client)"
            };
            Grid.SetColumn(_txtTotemIdent, 1);
            nickGrid.Children.Add(_txtTotemIdent);

            var btnSaveNick = UiStyles.CreateAccentButton("Salvar", 28, UiStyles.IconSave);
            btnSaveNick.Margin = new Thickness(6, 0, 0, 0);
            btnSaveNick.Padding = new Thickness(10, 2, 10, 2);
            Grid.SetColumn(btnSaveNick, 2);
            nickGrid.Children.Add(btnSaveNick);
            stack.Children.Add(nickGrid);

            var lblIdentHelp = new TextBlock {
                Text = "Identifique este Kiosk (ex: Recepção, Corredor). Também pode ser alterado pelo Client.",
                FontSize = 10.5,
                Foreground = Theme.TextMutedBrush,
                Margin = new Thickness(0, 0, 0, 6),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            stack.Children.Add(lblIdentHelp);

            var lblNickFeedback = new TextBlock {
                Text = "",
                FontSize = 11,
                Foreground = Theme.SuccessBrush,
                Margin = new Thickness(0, -2, 0, 6),
                Visibility = Visibility.Collapsed,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            stack.Children.Add(lblNickFeedback);

            Action saveNickname = () => {
                string newName = (_txtTotemIdent.Text ?? "").Trim();
                if (string.IsNullOrEmpty(newName)) {
                    newName = "KIOSK TELA1";
                    _txtTotemIdent.Text = newName;
                }
                _config.TotemName = newName;
                _config.Save();
                UiStyles.UpdateStatusBadge(_totemHeaderBadge, Theme.Neutral, Theme.Text, null, newName);
                if (_lblPinTotemName != null) _lblPinTotemName.Text = newName;
                lblNickFeedback.Text = string.Format("Identificação salva e anunciada como \"{0}\"", newName);
                lblNickFeedback.Visibility = Visibility.Visible;
                var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                timer.Tick += (ts, te) => {
                    lblNickFeedback.Visibility = Visibility.Collapsed;
                    timer.Stop();
                };
                timer.Start();
            };

            btnSaveNick.Click += (s, e) => saveNickname();
            _txtTotemIdent.KeyDown += (s, e) => {
                if (e.Key == Key.Enter) saveNickname();
            };

            // PIN box (Notion inner subtle block) com identificação do Kiosk em destaque
            var pinContainer = new Border {
                Background = Theme.PanelAltBrush,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 8)
            };

            var pinOuter = new StackPanel();

            var pinTotemBanner = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var ipBadge = UiStyles.CreateBadge(
                "IP: " + AppInfo.GetLocalLanIpAddress(),
                Theme.Neutral,
                Theme.TextSecondary,
                10.5,
                new Thickness(6, 1, 6, 1),
                Theme.Border);
            ipBadge.ToolTip = "Endereço IP local deste Player para conexão manual";
            DockPanel.SetDock(ipBadge, Dock.Right);
            pinTotemBanner.Children.Add(ipBadge);

            var nameRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var tagIco = UiStyles.CreateVectorIcon(UiStyles.IconTag, Theme.AccentBrush, 12, 1.8, false);
            tagIco.Margin = new Thickness(0, 0, 5, 0);
            nameRow.Children.Add(tagIco);
            _lblPinTotemName = new TextBlock {
                Text = currentIdent,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.AccentBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            nameRow.Children.Add(_lblPinTotemName);
            pinTotemBanner.Children.Add(nameRow);
            pinOuter.Children.Add(pinTotemBanner);

            var pinGrid = new Grid();
            pinGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pinGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var pinLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var keyIcon = UiStyles.CreateVectorIcon(UiStyles.IconKey, Theme.AccentBrush, 15, 1.8, false);
            keyIcon.Margin = new Thickness(0, 0, 8, 0);
            pinLeft.Children.Add(keyIcon);

            _txtCurrentPin = new TextBlock {
                Text = "PIN: " + FormatPin(_pairingService.CurrentPin),
                FontSize = 17,
                FontFamily = new FontFamily("Cascadia Code, Consolas, Courier New, monospace"),
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            };
            pinLeft.Children.Add(_txtCurrentPin);
            Grid.SetColumn(pinLeft, 0);
            pinGrid.Children.Add(pinLeft);

            var pinActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var btnCopyPin = UiStyles.CreateGhostButton("Copiar", 28, UiStyles.IconCopy);
            btnCopyPin.Margin = new Thickness(0, 0, 6, 0);
            btnCopyPin.Click += (s, e) => {
                try {
                    Clipboard.SetText(_pairingService.CurrentPin ?? "");
                    UiStyles.SetButtonIconText(btnCopyPin, UiStyles.IconCheck, "Copiado", Theme.SuccessBrush, 12.5);
                    var copyTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                    copyTimer.Tick += (ts, te) => {
                        UiStyles.SetButtonIconText(btnCopyPin, UiStyles.IconCopy, "Copiar", Theme.TextPrimary, 12.5);
                        copyTimer.Stop();
                    };
                    copyTimer.Start();
                } catch { }
            };
            pinActions.Children.Add(btnCopyPin);

            var btnNewPin = UiStyles.CreateGhostButton("Novo PIN", 28, UiStyles.IconRefresh);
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
                FormatSessionBadgeText(_sessionManager.IsSessionActive, _sessionManager.ActiveClientName, _sessionManager.ActiveClientHostname, _sessionManager.ActiveClientIp),
                _sessionManager.IsSessionActive ? Theme.WarningTint : Theme.SuccessTint,
                _sessionManager.IsSessionActive ? Theme.Warning : Theme.Success,
                _sessionManager.IsSessionActive ? Theme.Warning : Theme.Success,
                11,
                new Thickness(9, 4, 9, 4));
            _sessionBadge.HorizontalAlignment = HorizontalAlignment.Stretch;
            _sessionBadge.Margin = new Thickness(0, 0, 0, 6);
            sessionOuter.Children.Add(_sessionBadge);

            var sessionBtns = new WrapPanel { Orientation = Orientation.Horizontal };

            _btnUnlockSession = UiStyles.CreateGhostButton("Liberar Sessão", 26, UiStyles.IconUnlock);
            _btnUnlockSession.FontSize = 11;
            _btnUnlockSession.Margin = new Thickness(0, 0, 6, 0);
            _btnUnlockSession.ToolTip = "Apenas desconecta o Client atual para que outro possa assumir (mantém confiança)";
            _btnUnlockSession.Click += (s, e) => {
                _sessionManager.ForceUnlock();
                MessageBox.Show("Sessão liberada. O Client atual foi desconectado, mantendo os pareamentos confiados.", "VideoKioskSync Player", MessageBoxButton.OK, MessageBoxImage.Information);
            };
            sessionBtns.Children.Add(_btnUnlockSession);

            _btnUnpairActive = UiStyles.CreateDangerButton("Desparear", 26, UiStyles.IconLink);
            _btnUnpairActive.FontSize = 11;
            _btnUnpairActive.Margin = new Thickness(0, 0, 6, 0);
            _btnUnpairActive.ToolTip = "Desconecta e remove a confiança do Client conectado atualmente";
            _btnUnpairActive.Click += (s, e) => {
                string activeToken = _sessionManager.ActiveToken;
                if (string.IsNullOrEmpty(activeToken)) {
                    MessageBox.Show("Nenhum Client conectado no momento para desparear.", "VideoKioskSync Player", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                _pairingService.RevokeToken(activeToken);
                _sessionManager.ForceUnlock();
                MessageBox.Show("Client conectado foi despareado e precisará de novo PIN para conectar.", "VideoKioskSync Player", MessageBoxButton.OK, MessageBoxImage.Information);
            };
            sessionBtns.Children.Add(_btnUnpairActive);

            _btnClearAllPaired = UiStyles.CreateGhostButton("Limpar Confiados", 26, UiStyles.IconTrash);
            _btnClearAllPaired.FontSize = 11;
            _btnClearAllPaired.ToolTip = "Remove a confiança de todos os Clients pareados anteriormente (reset completo)";
            _btnClearAllPaired.Click += (s, e) => {
                var confirm = MessageBox.Show(
                    "Deseja limpar todas as conexões confiadas (pareadas)?\nTodos os Clients precisarão parear novamente com um novo PIN.",
                    "Resetar Conexões Pareadas",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (confirm != MessageBoxResult.Yes) return;
                _pairingService.RevokeAllTokens();
                _sessionManager.ForceUnlock();
                MessageBox.Show("Todas as conexões confiadas foram removidas.", "VideoKioskSync Player", MessageBoxButton.OK, MessageBoxImage.Information);
            };
            sessionBtns.Children.Add(_btnClearAllPaired);

            sessionOuter.Children.Add(sessionBtns);
            stack.Children.Add(sessionOuter);

            card.Child = stack;
            return card;
        }

        private Border BuildConfigCard() {
            var card = UiStyles.CreateCard(new Thickness(14, 12, 14, 12), 6);

            var stack = new StackPanel();

            var hdr = UiStyles.CreateSectionHeader("CONFIGURAÇÕES DO TOTEM", UiStyles.IconSliders, Theme.TextSecondaryBrush);
            hdr.Margin = new Thickness(0, 0, 0, 10);
            stack.Children.Add(hdr);

            // --- INICIALIZAÇÃO ---
            var initTop = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };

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

            _badgeShell = UiStyles.CreateStatusBadge("Inicialização Desativada", Theme.DangerTint, Theme.Danger, Theme.Danger, 10.5, new Thickness(8, 2, 8, 2));
            badgeCluster.Children.Add(_badgeShell);
            initTop.Children.Add(badgeCluster);

            initTop.Children.Add(CreateConfigLabel("INICIALIZAÇÃO"));
            stack.Children.Add(initTop);

            var segmentHost = new Border {
                Background = Theme.NeutralBrush(),
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(3)
            };
            var segmentGrid = new UniformGrid { Columns = 3 };

            _radModeOff = new RadioButton {
                GroupName = "StartupMode",
                Content = "Desligado",
                Style = UiStyles.CreateModeSegmentStyle(),
                IsChecked = _config.StartupMode == StartupModeKind.Normal,
                ToolTip = "O Player Não é Inicializado no Perfil do Usuário."
            };
            _radModeOff.Click += (s, e) => ApplyStartupMode(StartupModeKind.Normal);

            _radModeKiosk = new RadioButton {
                GroupName = "StartupMode",
                Content = "Kiosk",
                Style = UiStyles.CreateModeSegmentStyle(),
                IsChecked = _config.StartupMode == StartupModeKind.Kiosk,
                ToolTip = "O Player Substitui o Windows Explorer no Logon do Usuário (sem área de trabalho)."
            };
            _radModeKiosk.Click += (s, e) => ApplyStartupMode(StartupModeKind.Kiosk);

            _radModeDesktop = new RadioButton {
                GroupName = "StartupMode",
                Content = "Área de Trabalho",
                Style = UiStyles.CreateModeSegmentStyle(),
                IsChecked = _config.StartupMode == StartupModeKind.Task,
                ToolTip = "O Perfil do Usuário Carrega Normalmente e Após Alguns Segundos o Player Abre em Tela Cheia."
            };
            _radModeDesktop.Click += (s, e) => ApplyStartupMode(StartupModeKind.Task);

            segmentGrid.Children.Add(_radModeOff);
            segmentGrid.Children.Add(_radModeKiosk);
            segmentGrid.Children.Add(_radModeDesktop);
            segmentHost.Child = segmentGrid;
            stack.Children.Add(segmentHost);

            stack.Children.Add(UiStyles.CreateHairlineDivider(new Thickness(0, 10, 0, 10)));

            // --- REPETIÇÃO ---
            var lblLoop = CreateConfigLabel("REPETIÇÃO");
            lblLoop.Margin = new Thickness(0, 0, 0, 6);
            stack.Children.Add(lblLoop);

            var radStack = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            _radLoopSingle = new RadioButton {
                GroupName = "LoopMode",
                Content = "Repetir o Arquivo Selecionado",
                Style = UiStyles.CreateModernRadioStyle(),
                Margin = new Thickness(0, 2, 18, 2),
                IsChecked = !_config.PlaylistMode
            };
            _radLoopSingle.Click += (s, e) => SetLoopMode(false);
            radStack.Children.Add(_radLoopSingle);

            _radLoopPlaylist = new RadioButton {
                GroupName = "LoopMode",
                Content = "Repetir Conteúdo da Pasta",
                Style = UiStyles.CreateModernRadioStyle(),
                Margin = new Thickness(0, 2, 0, 2),
                IsChecked = _config.PlaylistMode
            };
            _radLoopPlaylist.Click += (s, e) => SetLoopMode(true);
            radStack.Children.Add(_radLoopPlaylist);
            stack.Children.Add(radStack);

            stack.Children.Add(UiStyles.CreateHairlineDivider(new Thickness(0, 10, 0, 10)));

            // --- ÁUDIO ---
            var audioRow = new DockPanel();
            var lblAudio = CreateConfigLabel("ÁUDIO");
            lblAudio.Margin = new Thickness(0, 0, 12, 0);
            DockPanel.SetDock(lblAudio, Dock.Left);
            audioRow.Children.Add(lblAudio);

            var audioStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _btnAudio = new Button {
                Width = 38,
                Height = 28,
                Padding = new Thickness(0),
                Focusable = false,
                VerticalAlignment = VerticalAlignment.Center,
                Content = UiStyles.BuildVolumeIcon(_config.Muted),
                Style = UiStyles.CreateVolumeButtonStyle(_config.Muted),
                ToolTip = "Alternar áudio do Totem (Mudo / Som Ligado)"
            };
            _btnAudio.Click += (s, e) => SetMuted(!_config.Muted);
            audioStack.Children.Add(_btnAudio);

            _txtAudioStatus = new TextBlock {
                Text = _config.Muted ? "Mute" : "Som Ligado",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = _config.Muted ? Theme.DangerBrush : Theme.SuccessBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            audioStack.Children.Add(_txtAudioStatus);
            audioRow.Children.Add(audioStack);

            stack.Children.Add(audioRow);

            card.Child = stack;
            return card;
        }

        private Border BuildMediaPanel() {
            var card = UiStyles.CreateCard(new Thickness(14, 12, 14, 12), 6);

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Header + Stats
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 1: Path + Browse buttons
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 2: Playlist ListBox
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 3: Play CTA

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

            topDock.Children.Add(UiStyles.CreateSectionHeader("MÍDIAS E PLAYLIST", UiStyles.IconFolder, Theme.TextSecondaryBrush));
            Grid.SetRow(topDock, 0);
            grid.Children.Add(topDock);

            // 1: Selected File / Folder Bar
            var sourceGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            sourceGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sourceGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var pathPill = new Border {
                Height = 30,
                Background = Theme.InputBg,
                BorderBrush = Theme.InputBorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 0, 10, 0),
                Margin = new Thickness(0, 0, 6, 0)
            };
            _txtSelectedPath = new TextBlock {
                Text = EmptyPathText,
                FontSize = 12,
                Foreground = Theme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            pathPill.Child = _txtSelectedPath;
            Grid.SetColumn(pathPill, 0);
            sourceGrid.Children.Add(pathPill);

            var browseStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var btnBrowseFile = UiStyles.CreateGhostButton("Arquivo...", 30, UiStyles.IconFile);
            btnBrowseFile.Margin = new Thickness(0, 0, 6, 0);
            btnBrowseFile.ToolTip = "Selecionar um arquivo de vídeo ou imagem";
            btnBrowseFile.Click += (s, e) => BrowseVideoFile();
            browseStack.Children.Add(btnBrowseFile);

            var btnBrowseFolder = UiStyles.CreateGhostButton("Pasta...", 30, UiStyles.IconFolder);
            btnBrowseFolder.ToolTip = "Selecionar a pasta de mídias do Totem";
            btnBrowseFolder.Click += (s, e) => BrowseLocalFolder();
            browseStack.Children.Add(btnBrowseFolder);

            Grid.SetColumn(browseStack, 1);
            sourceGrid.Children.Add(browseStack);

            Grid.SetRow(sourceGrid, 1);
            grid.Children.Add(sourceGrid);

            // 2: Playlist ListBox
            var listHostGrid = new Grid();
            listHostGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            listHostGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var listHdr = new TextBlock {
                Text = "Arquivos Encontrados na Pasta",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 5)
            };
            Grid.SetRow(listHdr, 0);
            listHostGrid.Children.Add(listHdr);

            _lstVideos = new ListBox {
                Background = Theme.InputBg,
                Foreground = Theme.TextPrimary,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(2),
                MinHeight = 96,
                MaxHeight = 300,
                VerticalAlignment = VerticalAlignment.Stretch,
                ItemContainerStyle = UiStyles.CreateNotionListItemContainerStyle()
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(_lstVideos, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(_lstVideos, ScrollBarVisibility.Auto);
            _lstVideos.SelectionChanged += (s, e) => {
                if (_lstVideos.SelectedIndex >= 0 && _lstVideos.SelectedIndex < _playlist.Files.Count) {
                    _playlist.CurrentIndex = _lstVideos.SelectedIndex;
                    _config.LastVideoPath = _playlist.Current;
                    _config.Save();
                    SetSelectedPath(_playlist.Current);
                }
            };
            _lstVideos.MouseDoubleClick += (s, e) => {
                if (_lstVideos.SelectedIndex >= 0) {
                    _playlist.CurrentIndex = _lstVideos.SelectedIndex;
                    StartKioskPlayback();
                }
            };
            Grid.SetRow(_lstVideos, 1);
            listHostGrid.Children.Add(_lstVideos);

            Grid.SetRow(listHostGrid, 2);
            grid.Children.Add(listHostGrid);

            // 3: Controls + Primary CTA Button
            var mediaBottomStack = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };

            var localCtrlGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            localCtrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            localCtrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            localCtrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            localCtrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            localCtrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            localCtrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            localCtrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            localCtrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            localCtrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _btnCtrlPrev = UiStyles.CreateIconOnlyButton(UiStyles.IconPrev, "Anterior", 30);
            _btnCtrlPrev.Click += (s, e) => {
                if (_kioskWindow != null && _kioskWindow.IsLoaded) _kioskWindow.PlayPrevious();
                else StartKioskPlayback();
            };
            Grid.SetColumn(_btnCtrlPrev, 0);
            localCtrlGrid.Children.Add(_btnCtrlPrev);

            _btnCtrlPlayPause = UiStyles.CreateIconOnlyButton(UiStyles.IconPlay, "Reproduzir / Pausar", 30, true);
            _btnCtrlPlayPause.Click += (s, e) => {
                if (_kioskWindow != null && _kioskWindow.IsLoaded) _kioskWindow.TogglePlayPause();
                else StartKioskPlayback();
            };
            Grid.SetColumn(_btnCtrlPlayPause, 2);
            localCtrlGrid.Children.Add(_btnCtrlPlayPause);

            _btnCtrlStop = UiStyles.CreateIconOnlyButton(UiStyles.IconStop, "Parar (Stop)", 30);
            _btnCtrlStop.Click += (s, e) => {
                if (_kioskWindow != null && _kioskWindow.IsLoaded) _kioskWindow.Stop();
            };
            Grid.SetColumn(_btnCtrlStop, 4);
            localCtrlGrid.Children.Add(_btnCtrlStop);

            _btnCtrlNext = UiStyles.CreateIconOnlyButton(UiStyles.IconNext, "Próximo", 30);
            _btnCtrlNext.Click += (s, e) => {
                if (_kioskWindow != null && _kioskWindow.IsLoaded) _kioskWindow.PlayNext();
                else StartKioskPlayback();
            };
            Grid.SetColumn(_btnCtrlNext, 6);
            localCtrlGrid.Children.Add(_btnCtrlNext);

            _btnCtrlMute = UiStyles.CreateIconOnlyButton(_config.Muted ? UiStyles.IconVolumeOff : UiStyles.IconVolumeOn, "Alternar Som (Mudo / Ligado)", 30);
            _btnCtrlMute.Click += (s, e) => SetMuted(!_config.Muted);
            Grid.SetColumn(_btnCtrlMute, 8);
            localCtrlGrid.Children.Add(_btnCtrlMute);

            mediaBottomStack.Children.Add(localCtrlGrid);

            _btnPlay = UiStyles.CreatePrimaryButton(PlayButtonLabel, 34, UiStyles.IconPlay);
            _btnPlay.FontSize = 13;
            _btnPlay.FontWeight = FontWeights.Bold;
            _btnPlay.Click += (s, e) => StartKioskPlayback();
            mediaBottomStack.Children.Add(_btnPlay);

            Grid.SetRow(mediaBottomStack, 3);
            grid.Children.Add(mediaBottomStack);

            card.Child = grid;
            return card;
        }

        private FrameworkElement BuildFooter() {
            var footerBorder = new Border {
                Background = Theme.CardBg,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(18, 6, 18, 6)
            };

            var dock = new DockPanel();

            var txtVersionLeft = new TextBlock {
                Text = string.Format("Versão {0} | WJR 2026", AppInfo.DisplayVersion.TrimStart('v')),
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextMutedBrush,
                Opacity = 0.55,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(txtVersionLeft, Dock.Left);
            dock.Children.Add(txtVersionLeft);

            footerBorder.Child = dock;
            return footerBorder;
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

        private static TextBlock CreateConfigLabel(string text) {
            return new TextBlock {
                Text = text,
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private static string FormatPin(string pin) {
            if (string.IsNullOrEmpty(pin)) return "------";
            return pin.Length == 6 ? pin.Substring(0, 3) + " " + pin.Substring(3) : pin;
        }

        private void SetSelectedPath(string path) {
            if (_txtSelectedPath == null) return;
            bool hasPath = !string.IsNullOrEmpty(path);
            _txtSelectedPath.Text = hasPath ? path : EmptyPathText;
            _txtSelectedPath.ToolTip = hasPath ? path : EmptyPathText;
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
                Filter = "Arquivos de Mídia (*.mp4;*.mkv;*.avi;*.webm;*.mov;*.wmv;*.m4v;*.jpg;*.jpeg;*.png;*.bmp;*.gif)|" +
                        "*.mp4;*.mkv;*.avi;*.webm;*.mov;*.wmv;*.m4v;*.jpg;*.jpeg;*.png;*.bmp;*.gif|" +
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

            _config.LastVideoPath = filePath;
            _config.FolderPath = Path.GetDirectoryName(filePath);
            _config.Save();

            SetSelectedPath(filePath);

            _playlist.LoadFolder(_config.FolderPath, filePath);
            RefreshPlaylistUI();
        }

        private void BrowseLocalFolder() {
            string initial = !string.IsNullOrEmpty(_config.FolderPath) && Directory.Exists(_config.FolderPath)
                ? _config.FolderPath
                : null;
            string folder = FolderBrowser.ShowDialog("Selecione uma Pasta com Vídeos/Imagens", initial);
            if (string.IsNullOrEmpty(folder)) return;

            _config.FolderPath = folder;
            _config.LastVideoPath = string.Empty;
            _config.Save();

            SetSelectedPath("Pasta: " + folder);
            _playlist.LoadFolder(folder);
            RefreshPlaylistUI();
        }

        public void StartKioskPlayback(string initialFilePath = null) {
            bool created = false;
            if (_kioskWindow == null || !_kioskWindow.IsLoaded) {
                _kioskWindow = new KioskPlayerWindow(_playlist, _config, _pairingService, _sessionManager, initialFilePath);
                AttachKioskWindow(_kioskWindow);
                created = true;
            }

            if (!_kioskWindow.IsVisible) _kioskWindow.Show();
            _kioskWindow.Activate();
            if (!string.IsNullOrEmpty(initialFilePath)) {
                if (!created) _kioskWindow.PlayVideo(initialFilePath);
            } else if (!_kioskWindow.IsPlaying) {
                _kioskWindow.LoadCurrentVideo();
            }
            WindowState = WindowState.Minimized;
            UpdatePlayButton(true);
        }

        private void UpdatePlayButton(bool isPlaying) {
            if (_btnCtrlPlayPause != null) {
                _btnCtrlPlayPause.Content = UiStyles.CreateVectorIcon(
                    isPlaying ? UiStyles.IconPause : UiStyles.IconPlay,
                    Theme.AccentTextBrush,
                    14,
                    1.85,
                    false);
                _btnCtrlPlayPause.ToolTip = isPlaying ? "Pausar" : "Reproduzir";
            }
            if (_btnPlay == null) return;
            UiStyles.SetButtonIconText(
                _btnPlay,
                UiStyles.IconPlay,
                isPlaying ? ContinueButtonLabel : PlayButtonLabel,
                Brushes.White,
                13,
                true);
        }

        private void AttachKioskWindow(KioskPlayerWindow window) {
            if (window == null) return;
            window.PlaybackStateChanged += (path, isPlaying) => {
                Dispatcher.BeginInvoke(new Action(() => {
                    UpdatePlayButton(isPlaying);
                    UpdatePlaylistSelection();
                }));
            };
            window.MuteStateChanged += (muted) => {
                Dispatcher.BeginInvoke(new Action(() => {
                    _config.Muted = muted;
                    UpdateAudioVisual();
                }));
            };
            window.Closed += (s, e) => {
                _kioskWindow = null;
                App.SetKioskWindow(null);
                UpdatePlayButton(false);
                if (WindowState == WindowState.Minimized) {
                    WindowState = WindowState.Normal;
                    Activate();
                }
            };
        }

        private void RefreshPlaylistUI() {
            if (_lstVideos == null) return;
            _lstVideos.Items.Clear();

            int videoCount = 0;
            int imageCount = 0;

            for (int i = 0; i < _playlist.Files.Count; i++) {
                string f = _playlist.Files[i];
                bool isImg = PlaylistManager.IsImageFile(f);
                if (isImg) imageCount++; else videoCount++;

                var rowGrid = new Grid();
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var idxPill = new Border {
                    Background = Theme.NeutralBrush(),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(5, 1, 5, 1),
                    Margin = new Thickness(0, 0, 8, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                idxPill.Child = new TextBlock {
                    Text = string.Format(CultureInfo.InvariantCulture, "{0:D2}", i + 1),
                    FontSize = 10.5,
                    FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Theme.TextSecondaryBrush
                };
                Grid.SetColumn(idxPill, 0);
                rowGrid.Children.Add(idxPill);

                var typeIcon = UiStyles.CreateVectorIcon(
                    isImg ? UiStyles.IconImage : UiStyles.IconVideo,
                    Theme.TextSecondaryBrush,
                    13,
                    1.6,
                    false);
                typeIcon.Margin = new Thickness(0, 0, 7, 0);
                Grid.SetColumn(typeIcon, 1);
                rowGrid.Children.Add(typeIcon);

                var lblName = new TextBlock {
                    Text = Path.GetFileName(f),
                    FontSize = 12.5,
                    Foreground = Theme.TextPrimary,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                Grid.SetColumn(lblName, 2);
                rowGrid.Children.Add(lblName);

                var lbi = new ListBoxItem {
                    Content = rowGrid,
                    Tag = f
                };
                _lstVideos.Items.Add(lbi);
            }

            if (_lblFolderStats != null) {
                _lblFolderStats.Text = string.Format("{0} mídias ({1} vídeos, {2} imagens)",
                    _playlist.Files.Count, videoCount, imageCount);
            }

            UpdatePlaylistSelection();
        }

        private void UpdatePlaylistSelection() {
            if (_lstVideos == null) return;
            if (_playlist.CurrentIndex >= 0 && _playlist.CurrentIndex < _lstVideos.Items.Count) {
                _lstVideos.SelectedIndex = _playlist.CurrentIndex;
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
                    MessageBox.Show("Não foi possível aplicar o modo de inicialização:\n\n" + err, "Inicialização", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            } catch (Exception ex) {
                MessageBox.Show("Erro ao configurar inicialização: " + ex.Message, "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            } finally {
                _applyingMode = false;
                SyncStartupModeUi();
            }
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
                        break;
                    case StartupModeKind.Task:
                        UiStyles.UpdateStatusBadge(_badgeShell, Color.FromArgb(28, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B), Theme.Accent, Theme.Accent, "Área de Trabalho Ativa");
                        break;
                    default:
                        UiStyles.UpdateStatusBadge(_badgeShell, Theme.DangerTint, Theme.Danger, Theme.Danger, "Inicialização Desativada");
                        break;
                }
            }
        }

        private void SetLoopMode(bool playlistMode) {
            _config.PlaylistMode = playlistMode;
            _config.Save();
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
            if (_btnAudio == null) return;
            bool muted = _config.Muted;
            _btnAudio.Content = UiStyles.BuildVolumeIcon(muted);
            _btnAudio.Style = UiStyles.CreateVolumeButtonStyle(muted);
            if (_txtAudioStatus != null) {
                _txtAudioStatus.Text = muted ? "Mute" : "Som Ligado";
                _txtAudioStatus.Foreground = muted ? Theme.DangerBrush : Theme.SuccessBrush;
            }
            if (_btnCtrlMute != null) {
                _btnCtrlMute.Content = UiStyles.CreateVectorIcon(muted ? UiStyles.IconVolumeOff : UiStyles.IconVolumeOn, Theme.TextPrimary, 14, 1.85, false);
            }
        }

        public void UpdateTotemNameFromRemote(string newName) {
            if (string.IsNullOrEmpty(newName)) return;
            Dispatcher.BeginInvoke(new Action(() => {
                if (_txtTotemIdent != null) _txtTotemIdent.Text = newName;
                if (_lblPinTotemName != null) _lblPinTotemName.Text = newName;
                if (_totemHeaderBadge != null) UiStyles.UpdateStatusBadge(_totemHeaderBadge, Theme.Neutral, Theme.Text, null, newName);
            }));
        }

        private static string FormatSessionBadgeText(bool isActive, string clientName, string hostname, string ip) {
            if (!isActive) return "Sessão Livre (Aguardando Conexão/Pareamento)";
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
            Dispatcher.BeginInvoke(new Action(() => {
                RefreshPlaylistUI();
                if (_playlist.Files.Count == 0) {
                    SetSelectedPath(!string.IsNullOrEmpty(_config.FolderPath) ? ("Pasta: " + _config.FolderPath) : EmptyPathText);
                } else if (!string.IsNullOrEmpty(_playlist.Current)) {
                    SetSelectedPath(_playlist.Current);
                }
            }));
        }

        private void OnPinChanged(string newPin) {
            Dispatcher.BeginInvoke(new Action(() => {
                if (_txtCurrentPin != null) {
                    _txtCurrentPin.Text = "PIN: " + FormatPin(newPin);
                }
            }));
        }

        private void OnSessionStateChanged(bool isActive, string clientName) {
            Dispatcher.BeginInvoke(new Action(() => {
                if (_sessionBadge != null) {
                    string text = FormatSessionBadgeText(
                        isActive,
                        isActive ? (_sessionManager.ActiveClientName ?? clientName) : null,
                        isActive ? _sessionManager.ActiveClientHostname : null,
                        isActive ? _sessionManager.ActiveClientIp : null);
                    UiStyles.UpdateStatusBadge(
                        _sessionBadge,
                        isActive ? Theme.WarningTint : Theme.SuccessTint,
                        isActive ? Theme.Warning : Theme.Success,
                        isActive ? Theme.Warning : Theme.Success,
                        text);
                }
            }));
        }

        private void OnChangePortClick(Border portBadge) {
            var dlg = new Window {
                Title = "Porta HTTP do Servidor",
                Width = 360,
                Height = 190,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Background = Theme.WindowBg,
                Foreground = Theme.TextPrimary,
                Icon = UiStyles.GetAppIcon()
            };
            UiStyles.ApplyNotionWindowDefaults(dlg);

            var grid = new Grid { Margin = new Thickness(18, 14, 18, 14) };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            grid.Children.Add(new TextBlock {
                Text = "Porta HTTP do servidor (padrão 8899; fallback automático 8900–8909 se ocupada):",
                FontSize = 12,
                Foreground = Theme.TextPrimary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            });

            var txtPort = new TextBox {
                Text = (_config.HttpPort > 0 ? _config.HttpPort : AppInfo.DefaultHttpPort).ToString(),
                Height = 30,
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 0, 14)
            };
            Grid.SetRow(txtPort, 1);
            grid.Children.Add(txtPort);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var btnDefault = UiStyles.CreateGhostButton("Padrão (8899)", 28, UiStyles.IconRefresh);
            btnDefault.Margin = new Thickness(0, 0, 8, 0);
            btnDefault.Click += (s, e) => { txtPort.Text = AppInfo.DefaultHttpPort.ToString(); };
            btns.Children.Add(btnDefault);

            var btnApply = UiStyles.CreatePrimaryButton("Aplicar", 28, UiStyles.IconCheck);
            btnApply.Click += (s, e) => {
                int newPort;
                if (!int.TryParse((txtPort.Text ?? "").Trim(), out newPort) || newPort < 1024 || newPort > 65535) {
                    MessageBox.Show("Informe uma porta válida entre 1024 e 65535.", "Porta Inválida", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                int actualPort;
                string err;
                if (App.RestartHttpServer(newPort, out actualPort, out err)) {
                    var tb = portBadge.Child as TextBlock;
                    if (tb != null) tb.Text = string.Format("HTTP :{0} • UDP :{1}", actualPort, _config.DiscoveryPort);
                    dlg.Close();
                } else {
                    MessageBox.Show("Não foi possível abrir a porta " + newPort + ":\n" + err, "Erro de Porta", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            };
            btns.Children.Add(btnApply);

            Grid.SetRow(btns, 2);
            grid.Children.Add(btns);
            dlg.Content = grid;
            dlg.ShowDialog();
        }
    }
}
