using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace VideoKioskSync.Client
{
    public class PairingDialog : Window
    {
        private TextBox _txtHost;
        private TextBox _txtPin;
        private TextBox _txtClientName;
        private TextBox _txtExtraSubnets;
        private TextBlock _lblStatus;
        private TextBlock _lblSelectedTarget;
        private TextBlock _lblAuthPrompt;
        private Border _discoverCard;
        private Border _manualCard;
        private StackPanel _ipSection;
        private StackPanel _pairSection;
        private Button _btnConnect;
        private Button _btnConfirmIp;
        private Button _btnScan;
        private Button _btnUnpairCurrent;
        private ProgressBar _progBar;
        private ComboBox _cmbNetworkIface;
        private StackPanel _historyPanel;
        private StackPanel _totemsListPanel;
        private ClientConfig _clientConfig;
        private bool _isCurrentlyConnected;
        private DiscoveredTotem _preselectedTotem;
        private List<DiscoveredTotem> _lastDiscoveredTotems;
        private bool _hasScannedOnce;

        private string _selectedHost;
        private int _selectedPort = AppInfo.DefaultHttpPort;
        private string _selectedTotemId;
        private string _selectedTotemName;
        private SavedTotemEntry _selectedSavedEntry;
        private bool _suppressHostTextChanged;
        private bool _isBusy;
        private bool _isClosed;
        private CancellationTokenSource _cts = new CancellationTokenSource();
        private System.Windows.Threading.DispatcherTimer _lockoutTimer;
        private DateTime _lockoutUntilUtc = DateTime.MinValue;
        private bool _lockoutGeneratedNewPin;

        public string PairedHost { get; private set; }
        public int PairedPort { get; private set; }
        public string PairedToken { get; private set; }
        public string PairedTotemId { get; private set; }
        public string PairedTotemName { get; private set; }
        public string PairedProofKey { get; private set; }
        public string PairedCertFingerprint { get; private set; }
        public bool WasUnpaired { get; private set; }

        public PairingDialog(ClientConfig config = null, string initialHost = null, int initialPort = AppInfo.DefaultHttpPort, bool isCurrentlyConnected = false, DiscoveredTotem preselectedTotem = null)
        {
            _clientConfig = config ?? ClientConfig.Load();
            _isCurrentlyConnected = isCurrentlyConnected;
            _preselectedTotem = preselectedTotem;

            bool compactMode = _preselectedTotem != null;
            Title = compactMode
                ? "Parear VKS Player — VideoKioskSync Remote"
                : "Conectar ou Parear VKS Player — VideoKioskSync Remote";
            Width = compactMode ? 360 : 500;
            if (compactMode)
            {
                SizeToContent = SizeToContent.Height;
                MinWidth = 340;
                ResizeMode = ResizeMode.NoResize;
            }
            else
            {
                Height = 565;
                MinWidth = 460;
                MinHeight = 480;
                ResizeMode = ResizeMode.CanResize;
            }
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            UiStyles.ApplyNotionWindowDefaults(this);
            Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = UiStyles.CreateDarkScrollBarStyle();
            Background = Theme.WindowBg;
            Foreground = Theme.TextPrimary;
            Icon = UiStyles.GetAppIcon();

            string effectiveHost = compactMode ? (_preselectedTotem.IpAddress ?? string.Empty) : (initialHost ?? string.Empty);
            int effectivePort = compactMode && _preselectedTotem.HttpPort > 0
                ? _preselectedTotem.HttpPort
                : (initialPort > 0 ? initialPort : AppInfo.DefaultHttpPort);

            BuildUi(effectiveHost, effectivePort);
            Loaded += OnDialogLoaded;
            Closed += OnDialogClosed;
        }

        private void OnDialogClosed(object sender, EventArgs e)
        {
            _isClosed = true;
            StopLockoutCountdown(false);
            if (_cts != null)
            {
                try { _cts.Cancel(); } catch { }
                try { _cts.Dispose(); } catch { }
                _cts = null;
            }
        }

        private bool IsCancelledOrClosed()
        {
            var cts = _cts;
            return _isClosed || cts == null || cts.IsCancellationRequested;
        }

        private async void OnDialogLoaded(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_preselectedTotem != null)
                {
                    await PreparePreselectedTotemAsync(_preselectedTotem);
                    return;
                }
                OnScanClick(this, new RoutedEventArgs());
            }
            catch { }
        }

        private async Task PreparePreselectedTotemAsync(DiscoveredTotem totem)
        {
            if (totem == null || IsCancelledOrClosed()) return;
            int port = totem.HttpPort > 0 ? totem.HttpPort : AppInfo.DefaultHttpPort;

            SetBusy(true, string.Format("Verificando {0}...", string.IsNullOrEmpty(totem.TotemName) ? totem.IpAddress : totem.TotemName));
            try
            {
                var testCfg = new ClientConfig { LastKnownIp = totem.IpAddress, HttpPort = port };
                var api = new SyncApiClient(testCfg);
                InfoResponse info = null;
                string err = null;
                bool ok = await Task.Run(() => api.TestConnection(out info, out err));
                if (IsCancelledOrClosed()) return;

                if (ok && info != null)
                {
                    SelectTotemTarget(
                        totem.IpAddress,
                        port,
                        !string.IsNullOrEmpty(info.TotemId) ? info.TotemId : totem.TotemId,
                        !string.IsNullOrEmpty(info.TotemName) ? info.TotemName : totem.TotemName,
                        null);
                    SetBusy(false, string.Empty);
                }
                else
                {
                    SelectTotemTarget(totem.IpAddress, port, totem.TotemId, totem.TotemName, null);
                    SetBusy(false, "Não foi possível consultar o status prévio. Informe o PIN para parear.");
                    _lblStatus.Foreground = Theme.WarningBrush;
                }
            }
            catch
            {
                if (IsCancelledOrClosed()) return;
                SelectTotemTarget(totem.IpAddress, port, totem.TotemId, totem.TotemName, null);
                SetBusy(false, "Informe o PIN de 4 dígitos para parear.");
            }
        }

        private void BuildUi(string initialHost, int initialPort)
        {
            bool compactMode = _preselectedTotem != null;
            _selectedPort = initialPort > 0 ? initialPort : AppInfo.DefaultHttpPort;

            string displayInitialHost = initialHost ?? string.Empty;
            if (!string.IsNullOrEmpty(displayInitialHost) && _selectedPort != AppInfo.DefaultHttpPort && displayInitialHost.IndexOf(':') < 0)
            {
                displayInitialHost = string.Format("{0}:{1}", displayInitialHost, _selectedPort);
            }

            var outerGrid = new Grid();
            outerGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 0: Scrollable content
            outerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 1: Fixed footer

            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = compactMode ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };

            var root = new StackPanel { Margin = compactMode ? new Thickness(12, 10, 12, 8) : new Thickness(16, 12, 16, 10) };

            // 0: Header
            var headerPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            var hdrRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var ico = UiStyles.CreateVectorIcon(UiStyles.IconLink, compactMode ? Theme.TextPrimary : Theme.AccentLabelBrush, compactMode ? 14 : 15, 1.9, false);
            ico.Margin = new Thickness(0, 0, 7, 0);
            hdrRow.Children.Add(ico);
            hdrRow.Children.Add(new TextBlock
            {
                Text = compactMode ? "Parear VKS Player" : "Conectar ou Parear VKS Player",
                FontSize = compactMode ? 13.5 : 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary
            });
            headerPanel.Children.Add(hdrRow);
            if (!compactMode)
            {
                headerPanel.Children.Add(new TextBlock
                {
                    Text = "Conecte a um player salvo, selecione um disponível na rede ou informe o IP.",
                    FontSize = 11,
                    Foreground = Theme.TextSecondaryBrush,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }
            root.Children.Add(headerPanel);

            // 1: Últimos Acessos (Pareados)
            _historyPanel = new StackPanel
            {
                Margin = new Thickness(0, 0, 0, 8),
                Visibility = compactMode ? Visibility.Collapsed : Visibility.Visible
            };
            root.Children.Add(_historyPanel);
            if (!compactMode)
            {
                RebuildHistorySection();
            }

            // 2: Disponíveis na Rede (Descoberta UDP — oculta players já pareados)
            _discoverCard = UiStyles.CreateCard(new Thickness(10, 8, 10, 8), 6);
            _discoverCard.Margin = new Thickness(0, 0, 0, 8);
            _discoverCard.Visibility = compactMode ? Visibility.Collapsed : Visibility.Visible;
            var discoverStack = new StackPanel();

            var discoverHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            _btnScan = UiStyles.CreateGhostButton("Buscar", 26, UiStyles.IconSearch);
            _btnScan.Padding = new Thickness(10, 1, 10, 1);
            _btnScan.FontSize = 11;
            _btnScan.Click += OnScanClick;
            DockPanel.SetDock(_btnScan, Dock.Right);
            discoverHdr.Children.Add(_btnScan);

            discoverHdr.Children.Add(UiStyles.CreateSectionHeader("DISPONÍVEIS NA REDE", UiStyles.IconMonitor, Theme.AccentLabelBrush));
            discoverStack.Children.Add(discoverHdr);

            // Seletor rápido de Interface de Rede (UDP broadcast)
            var ifaceRow = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            ifaceRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ifaceRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var lblIface = new TextBlock
            {
                Text = "Rede:",
                FontSize = 10.5,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            ifaceRow.Children.Add(lblIface);
            _cmbNetworkIface = new ComboBox
            {
                Height = 24,
                FontSize = 10.5,
                Style = UiStyles.CreateModernComboBoxStyle(),
                ToolTip = "Escolha em qual placa de rede enviar a descoberta UDP"
            };
            PopulatePairingNetworkCombo(_cmbNetworkIface, _clientConfig != null ? _clientConfig.NetworkInterfaceId : string.Empty);
            _cmbNetworkIface.SelectionChanged += (s, ev) =>
            {
                var item = _cmbNetworkIface.SelectedItem as ComboBoxItem;
                string selectedId = item != null ? (item.Tag as string ?? string.Empty) : string.Empty;
                if (_clientConfig != null && !string.Equals(_clientConfig.NetworkInterfaceId ?? string.Empty, selectedId, StringComparison.OrdinalIgnoreCase))
                {
                    _clientConfig.NetworkInterfaceId = selectedId;
                    try { _clientConfig.Save(); } catch { }
                }
            };
            Grid.SetColumn(_cmbNetworkIface, 1);
            ifaceRow.Children.Add(_cmbNetworkIface);
            discoverStack.Children.Add(ifaceRow);

            // Sub-redes extras opcionais (varredura TCP /api/info para VLANs/VPNs/outra subnet)
            var extraScanRow = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            extraScanRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            extraScanRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var lblExtra = new TextBlock
            {
                Text = "Sub-redes:",
                FontSize = 10.5,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            extraScanRow.Children.Add(lblExtra);
            _txtExtraSubnets = new TextBox
            {
                Text = _clientConfig != null ? (_clientConfig.ExtraScanSubnets ?? string.Empty) : string.Empty,
                Height = 24,
                FontSize = 10.5,
                Style = UiStyles.CreateModernTextBoxStyle(),
                ToolTip = "Opcional: ex.: 192.168.1.0/24, 10.10.20.1-50, 192.168.2.0/24:48902"
            };
            Grid.SetColumn(_txtExtraSubnets, 1);
            extraScanRow.Children.Add(_txtExtraSubnets);
            discoverStack.Children.Add(extraScanRow);

            _totemsListPanel = new StackPanel();
            discoverStack.Children.Add(_totemsListPanel);
            _discoverCard.Child = discoverStack;
            root.Children.Add(_discoverCard);

            // 3: Card Unificado: Conexão Manual / Pareamento (IP + PIN + Operador)
            _manualCard = compactMode
                ? UiStyles.CreateCard(new Thickness(10, 8, 10, 9), 6)
                : UiStyles.CreateCard(new Thickness(10, 8, 10, 8), 6);
            _manualCard.Margin = compactMode ? new Thickness(0, 0, 0, 6) : new Thickness(0, 0, 0, 8);
            var manualStack = new StackPanel();

            _ipSection = new StackPanel { Visibility = compactMode ? Visibility.Collapsed : Visibility.Visible };
            _ipSection.Children.Add(UiStyles.CreateSectionHeader("CONEXÃO MANUAL / PAREAMENTO", UiStyles.IconMonitor, Theme.TextSecondaryBrush));

            var ipRow = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            ipRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ipRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            ipRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _txtHost = new TextBox
            {
                Text = displayInitialHost,
                Height = 30,
                Style = UiStyles.CreateModernTextBoxStyle(),
                ToolTip = "IP ou hostname do VKS Player (ex: 192.168.1.50 ou 192.168.1.50:48899)"
            };
            _txtHost.TextChanged += (s, e) =>
            {
                if (_suppressHostTextChanged) return;
                var typed = (_txtHost.Text ?? "").Trim();
                if (!string.IsNullOrEmpty(typed))
                {
                    string parsedHost;
                    int parsedPort;
                    if (TryParseHostAndPort(typed, out parsedHost, out parsedPort))
                    {
                        _selectedHost = parsedHost;
                        _selectedPort = parsedPort > 0 ? parsedPort : AppInfo.DefaultHttpPort;
                        _selectedTotemId = null;
                        _selectedTotemName = null;
                        _selectedSavedEntry = _clientConfig != null ? _clientConfig.FindSavedTotem(null, parsedHost) : null;
                    }
                    else
                    {
                        _selectedHost = null;
                        _selectedSavedEntry = null;
                    }
                }
            };
            _txtHost.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter && !_isBusy) OnConfirmManualIpClick(this, new RoutedEventArgs());
            };
            Grid.SetColumn(_txtHost, 0);
            ipRow.Children.Add(_txtHost);

            _btnConfirmIp = UiStyles.CreateGhostButton("Verificar", 30, UiStyles.IconCheck);
            _btnConfirmIp.Padding = new Thickness(11, 2, 11, 2);
            _btnConfirmIp.FontSize = 11.5;
            _btnConfirmIp.Click += OnConfirmManualIpClick;
            Grid.SetColumn(_btnConfirmIp, 2);
            ipRow.Children.Add(_btnConfirmIp);

            _ipSection.Children.Add(ipRow);
            manualStack.Children.Add(_ipSection);

            // Subseção contextual de Pareamento (PIN + Nome do Operador)
            _pairSection = new StackPanel { Visibility = Visibility.Collapsed };
            if (!compactMode)
            {
                _pairSection.Children.Add(UiStyles.CreateHairlineDivider(new Thickness(0, 8, 0, 8)));
            }

            _lblSelectedTarget = new TextBlock
            {
                Text = "",
                FontSize = compactMode ? 10.5 : 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = compactMode ? Theme.TextPrimary : Theme.AccentLabelBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, compactMode ? 4 : 6)
            };
            _pairSection.Children.Add(_lblSelectedTarget);

            _lblAuthPrompt = new TextBlock
            {
                Text = "PIN de 4 dígitos (Ctrl+P no VKS Player):",
                FontSize = compactMode ? 10 : 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 0, 0, 3)
            };
            _pairSection.Children.Add(_lblAuthPrompt);

            _txtPin = new TextBox
            {
                Style = UiStyles.CreateModernTextBoxStyle(),
                FontSize = compactMode ? 16 : 19,
                FontWeight = FontWeights.Bold,
                FontFamily = new FontFamily("Cascadia Code, Consolas, Courier New, monospace"),
                MaxLength = AppInfo.PinLength,
                Height = compactMode ? 34 : 38,
                VerticalContentAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                Padding = new Thickness(8, 0, 8, 0),
                Margin = new Thickness(0, 0, 0, 6)
            };
            _txtPin.TextChanged += (s, e) =>
            {
                var cleaned = Regex.Replace(_txtPin.Text, @"[^\d]", "");
                if (cleaned != _txtPin.Text)
                {
                    _txtPin.Text = cleaned;
                    _txtPin.SelectionStart = cleaned.Length;
                }
            };
            _txtPin.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter && !_isBusy) OnConnectClick(this, new RoutedEventArgs());
            };
            _pairSection.Children.Add(_txtPin);

            _pairSection.Children.Add(new TextBlock
            {
                Text = "Nome deste Operador / Computador:",
                FontSize = compactMode ? 10 : 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 0, 0, 3)
            });

            _txtClientName = new TextBox
            {
                Text = (_clientConfig != null && !string.IsNullOrEmpty(_clientConfig.ClientName)) ? _clientConfig.ClientName : Environment.MachineName,
                Height = compactMode ? 26 : 28,
                FontSize = compactMode ? 11 : 12.5,
                Background = Theme.InputBg,
                Foreground = Theme.TextPrimary,
                CaretBrush = Theme.TextPrimary,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(8, 0, 8, 0),
                BorderThickness = new Thickness(0),
                BorderBrush = Brushes.Transparent
            };
            if (!compactMode)
            {
                _txtClientName.Style = UiStyles.CreateModernTextBoxStyle();
            }
            _pairSection.Children.Add(_txtClientName);

            manualStack.Children.Add(_pairSection);
            _manualCard.Child = manualStack;
            root.Children.Add(_manualCard);

            // 4: Status & Progress
            var statusPanel = new StackPanel
            {
                Margin = new Thickness(0, 2, 0, 0),
                MinHeight = compactMode ? 0 : 20,
                Visibility = compactMode ? Visibility.Collapsed : Visibility.Visible
            };
            _progBar = new ProgressBar
            {
                Height = 4,
                IsIndeterminate = true,
                Foreground = Theme.AccentBrush,
                Background = Theme.NeutralBrush(),
                BorderThickness = new Thickness(0),
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 0, 0, 4)
            };
            statusPanel.Children.Add(_progBar);

            _lblStatus = new TextBlock
            {
                Text = "",
                FontSize = compactMode ? 10 : 11,
                Foreground = compactMode ? Theme.TextPrimary : Theme.TextSecondaryBrush,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center
            };
            statusPanel.Children.Add(_lblStatus);
            root.Children.Add(statusPanel);

            scroll.Content = root;
            Grid.SetRow(scroll, 0);
            outerGrid.Children.Add(scroll);

            // Footer Bar
            var footerBar = new Border
            {
                Background = Theme.CardBg,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = compactMode ? new Thickness(12, 6, 12, 6) : new Thickness(16, 8, 16, 8)
            };

            var footerDock = new DockPanel();

            if (!compactMode && (_isCurrentlyConnected || (_clientConfig != null && _clientConfig.IsPaired)))
            {
                _btnUnpairCurrent = UiStyles.CreateDangerButton("Desparear Atual", 30, UiStyles.IconTrash);
                _btnUnpairCurrent.Padding = new Thickness(10, 2, 10, 2);
                _btnUnpairCurrent.FontSize = 11;
                _btnUnpairCurrent.Click += OnUnpairCurrentClick;
                DockPanel.SetDock(_btnUnpairCurrent, Dock.Left);
                footerDock.Children.Add(_btnUnpairCurrent);
            }

            var btnPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            var btnCancel = UiStyles.CreateGhostButton("Cancelar", compactMode ? 28 : 30);
            btnCancel.Width = compactMode ? 80 : 88;
            btnCancel.FontSize = compactMode ? 11 : 12;
            btnCancel.IsCancel = true;
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.Click += (s, e) =>
            {
                if (_isClosed) return;
                try { DialogResult = false; } catch { }
                Close();
            };
            btnPanel.Children.Add(btnCancel);

            _btnConnect = UiStyles.CreatePrimaryButton(compactMode ? "Parear e Conectar" : "Conectar / Parear", compactMode ? 28 : 30, UiStyles.IconLink);
            _btnConnect.FontSize = compactMode ? 11 : 12;
            _btnConnect.IsDefault = true;
            _btnConnect.Padding = new Thickness(12, 2, 12, 2);
            _btnConnect.Click += OnConnectClick;
            btnPanel.Children.Add(_btnConnect);

            footerDock.Children.Add(btnPanel);
            footerBar.Child = footerDock;
            Grid.SetRow(footerBar, 1);
            outerGrid.Children.Add(footerBar);

            UiStyles.ApplyNotionChrome(this, Title, outerGrid, !compactMode, false);
        }

        private void RebuildHistorySection()
        {
            _historyPanel.Children.Clear();
            if (_clientConfig == null || _clientConfig.SavedTotems == null || _clientConfig.SavedTotems.Count == 0)
            {
                _historyPanel.Visibility = Visibility.Collapsed;
                return;
            }

            _historyPanel.Visibility = Visibility.Visible;
            var card = UiStyles.CreateCard(new Thickness(10, 8, 10, 8), 6);
            var stack = new StackPanel();
            var hdr = UiStyles.CreateSectionHeader("PLAYERS PAREADOS", UiStyles.IconTag, Theme.TextSecondaryBrush);
            hdr.Margin = new Thickness(0, 0, 0, 5);
            stack.Children.Add(hdr);

            var snapshot = new List<SavedTotemEntry>(_clientConfig.SavedTotems);
            for (int i = 0; i < snapshot.Count; i++)
            {
                var entry = snapshot[i];
                if (entry == null) continue;

                var rowGrid = new Grid { Margin = new Thickness(0, 1, 0, 1) };
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var captured = entry;

                var starColor = entry.IsFavorite ? Color.FromRgb(234, 179, 8) : Theme.TextMuted;
                var starBrush = new SolidColorBrush(starColor);
                starBrush.Freeze();
                var btnFav = new Button
                {
                    Content = UiStyles.CreateVectorIcon(UiStyles.IconStar, starBrush, 12.5, 1.8, entry.IsFavorite),
                    Width = 24,
                    Height = 24,
                    Padding = new Thickness(0),
                    Margin = new Thickness(0, 0, 6, 0),
                    Focusable = false,
                    ToolTip = entry.IsFavorite ? "Remover dos favoritos" : "Favoritar conexão",
                    Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 6, new Thickness(0))
                };
                btnFav.Click += (s, e) =>
                {
                    if (_isBusy || _isClosed) return;
                    _clientConfig.ToggleFavorite(captured.TotemId, captured.LastKnownIp);
                    RebuildHistorySection();
                };
                Grid.SetColumn(btnFav, 0);
                rowGrid.Children.Add(btnFav);

                var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                infoStack.Children.Add(new TextBlock
                {
                    Text = (entry.IsFavorite ? "★ " : "") + (string.IsNullOrEmpty(entry.TotemName) ? entry.LastKnownIp : entry.TotemName),
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Theme.TextPrimary,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                infoStack.Children.Add(new TextBlock
                {
                    Text = string.Format("{0}:{1}{2}",
                        entry.LastKnownIp,
                        entry.HttpPort > 0 ? entry.HttpPort : AppInfo.DefaultHttpPort,
                        string.IsNullOrEmpty(entry.LastConnected) ? "" : "  •  " + entry.LastConnected),
                    FontSize = 10,
                    Foreground = Theme.TextSecondaryBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                Grid.SetColumn(infoStack, 1);
                rowGrid.Children.Add(infoStack);

                var btnUse = UiStyles.CreatePrimaryButton("Conectar", 24);
                btnUse.Padding = new Thickness(9, 1, 9, 1);
                btnUse.FontSize = 11;
                btnUse.Margin = new Thickness(0, 0, 4, 0);
                btnUse.Click += (s, e) => ConnectToSavedEntryAsync(captured);
                Grid.SetColumn(btnUse, 2);
                rowGrid.Children.Add(btnUse);

                var btnRemove = new Button
                {
                    Content = UiStyles.CreateVectorIcon(UiStyles.IconTrash, Theme.TextSecondaryBrush, 12.5, 1.75, false),
                    Width = 26,
                    Height = 24,
                    Padding = new Thickness(0),
                    Focusable = false,
                    Style = UiStyles.CreateModernButtonStyle(
                        Theme.Neutral,
                        Theme.NeutralHover,
                        Theme.NeutralPressed,
                        Theme.Text,
                        6,
                        new Thickness(0),
                        Theme.Border)
                };
                btnRemove.ToolTip = "Excluir e desparear este VKS Player";
                btnRemove.Click += (s, e) => RemoveSavedEntryAsync(captured);
                Grid.SetColumn(btnRemove, 3);
                rowGrid.Children.Add(btnRemove);

                var rowBorder = new Border
                {
                    Background = Theme.InputBg,
                    BorderBrush = Theme.BorderBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(7, 4, 7, 4),
                    Margin = new Thickness(0, 1.5, 0, 1.5),
                    Child = rowGrid
                };
                stack.Children.Add(rowBorder);
            }

            card.Child = stack;
            _historyPanel.Children.Add(card);
        }

        private async void RemoveSavedEntryAsync(SavedTotemEntry entry)
        {
            if (entry == null || _isBusy || IsCancelledOrClosed()) return;
            SetBusy(true, string.Format("Despareando \"{0}\"...", string.IsNullOrEmpty(entry.TotemName) ? entry.LastKnownIp : entry.TotemName));
            try
            {
                if (!string.IsNullOrEmpty(entry.LastKnownIp) && !string.IsNullOrEmpty(entry.AuthToken))
                {
                    string ip = entry.LastKnownIp;
                    int port = entry.HttpPort > 0 ? entry.HttpPort : AppInfo.DefaultHttpPort;
                    string tok = entry.AuthToken;
                    string certFp = entry.CertFingerprint;
                    await Task.Run(() =>
                    {
                        try
                        {
                            var tmpCfg = new ClientConfig { LastKnownIp = ip, HttpPort = port, AuthToken = tok, CertFingerprint = certFp };
                            string uErr;
                            new SyncApiClient(tmpCfg).Unpair(out uErr);
                        }
                        catch { }
                    });
                }

                if (IsCancelledOrClosed()) return;

                bool wasActive = _clientConfig != null &&
                    ((!string.IsNullOrEmpty(entry.TotemId) && string.Equals(_clientConfig.PairedTotemId, entry.TotemId, StringComparison.OrdinalIgnoreCase)) ||
                     (string.IsNullOrEmpty(entry.TotemId) && string.Equals(_clientConfig.LastKnownIp, entry.LastKnownIp, StringComparison.OrdinalIgnoreCase)));

                if (_clientConfig != null)
                {
                    _clientConfig.RemoveSavedTotem(entry.TotemId, entry.LastKnownIp);
                }
                if (wasActive)
                {
                    WasUnpaired = true;
                }
                if (_selectedSavedEntry != null && object.ReferenceEquals(_selectedSavedEntry, entry))
                {
                    _selectedSavedEntry = null;
                }

                RebuildHistorySection();
                RenderDiscoveredTotems();
                if (_btnUnpairCurrent != null && (_clientConfig == null || !_clientConfig.IsPaired))
                {
                    _btnUnpairCurrent.Visibility = Visibility.Collapsed;
                }
                SetBusy(false, "Player despareado e removido.");
                _lblStatus.Foreground = Theme.SuccessBrush;
            }
            catch (Exception ex)
            {
                if (!IsCancelledOrClosed())
                {
                    SetBusy(false, "Erro ao desparear: " + ex.Message);
                    _lblStatus.Foreground = Theme.DangerBrush;
                }
            }
        }

        private async void ConnectToSavedEntryAsync(SavedTotemEntry entry, string overrideHost = null, int overridePort = 0)
        {
            if (entry == null || _isBusy || IsCancelledOrClosed()) return;

            var clientName = (_txtClientName.Text ?? "").Trim();
            if (string.IsNullOrEmpty(clientName)) clientName = Environment.MachineName;

            SetBusy(true, string.Format("Conectando a \"{0}\"...", entry.TotemName));
            try
            {
                string targetIp = !string.IsNullOrEmpty(overrideHost) ? overrideHost : entry.LastKnownIp;
                int targetPort = overridePort > 0 ? overridePort : (entry.HttpPort > 0 ? entry.HttpPort : AppInfo.DefaultHttpPort);

                var testConfig = new ClientConfig
                {
                    LastKnownIp = targetIp,
                    HttpPort = targetPort,
                    AuthToken = entry.AuthToken,
                    PairedTotemId = entry.TotemId,
                    ServerProofKey = entry.ServerProofKey,
                    CertFingerprint = entry.CertFingerprint,
                    ClientName = clientName
                };
                var api = new SyncApiClient(testConfig);

                InfoResponse info = null;
                string err = null;
                bool connected = await Task.Run(() => api.TestConnection(out info, out err));
                if (IsCancelledOrClosed()) return;

                if (!connected && api.LastErrorWasCertMismatch)
                {
                    SelectTotemTarget(targetIp, targetPort, entry.TotemId, entry.TotemName, null);
                    SetBusy(false, "Certificado TLS do Player foi alterado. Informe o PIN de 4 dígitos para re-parear.");
                    _lblStatus.Foreground = Theme.WarningBrush;
                    _txtPin.Focus();
                    return;
                }

                // Se IP antigo não respondeu ou pertence a outro Totem, tenta localizar pelo TotemId na rede local
                bool totemMismatch = connected && info != null &&
                    !string.IsNullOrEmpty(entry.TotemId) &&
                    !string.IsNullOrEmpty(info.TotemId) &&
                    !string.Equals(info.TotemId, entry.TotemId, StringComparison.OrdinalIgnoreCase);

                if ((!connected || totemMismatch) && !string.IsNullOrEmpty(entry.TotemId))
                {
                    SetBusy(true, string.Format("Buscando \"{0}\" na rede local...", entry.TotemName));
                    string foundIp = null;
                    int foundPort = 0;
                    string foundName = null;
                    bool found = await Task.Run(() => DiscoveryClient.TryFindTotemByUuid(entry.TotemId, 2500, out foundIp, out foundPort, out foundName));
                    if (IsCancelledOrClosed()) return;

                    if (found && !string.IsNullOrEmpty(foundIp))
                    {
                        targetIp = foundIp;
                        targetPort = foundPort > 0 ? foundPort : targetPort;
                        testConfig.LastKnownIp = targetIp;
                        testConfig.HttpPort = targetPort;
                        api = new SyncApiClient(testConfig);
                        connected = await Task.Run(() => api.VerifyTotemIdentity(entry.TotemId, entry.ServerProofKey, out info, out err));
                        if (IsCancelledOrClosed()) return;
                        if (!connected && api.LastErrorWasCertMismatch)
                        {
                            SelectTotemTarget(targetIp, targetPort, entry.TotemId, entry.TotemName, null);
                            SetBusy(false, "Certificado TLS do Player foi alterado. Informe o PIN de 4 dígitos para re-parear.");
                            _lblStatus.Foreground = Theme.WarningBrush;
                            _txtPin.Focus();
                            return;
                        }
                    }
                    else if (totemMismatch)
                    {
                        connected = false;
                        err = "Outro Totem respondeu no endereço salvo.";
                    }
                }

                if (!connected)
                {
                    SetBusy(false, string.Format("Totem \"{0}\" não está acessível na rede ({1}).", entry.TotemName, err ?? "Offline"));
                    _lblStatus.Foreground = Theme.WarningBrush;
                    return;
                }

                // Verifica se o token salvo ainda é válido via endpoint somente-leitura (sem criar/liberar sessão)
                TotemConfigResponse remoteCfg = null;
                string cfgErr = null;
                bool tokenOk = await Task.Run(() => api.GetRemoteConfig(out remoteCfg, out cfgErr));
                if (IsCancelledOrClosed()) return;

                if (!tokenOk)
                {
                    if (api.LastErrorWasAuthFailure)
                    {
                        if (info != null && info.HasFixedPassword)
                        {
                            string fixedPwd = ShowFixedPasswordPrompt();
                            if (!string.IsNullOrEmpty(fixedPwd))
                            {
                                SetBusy(true, "Renovando acesso com Senha Fixa...");
                                PairResponse pairRes = null;
                                string pairErr = null;
                                bool paired = await Task.Run(() => api.PairWithFixedPassword(fixedPwd, clientName, out pairRes, out pairErr));
                                if (IsCancelledOrClosed()) return;

                                if (paired && pairRes != null && pairRes.Success)
                                {
                                    string okName = !string.IsNullOrEmpty(pairRes.TotemName) ? pairRes.TotemName : ((info != null && !string.IsNullOrEmpty(info.TotemName)) ? info.TotemName : entry.TotemName);
                                    string okId = !string.IsNullOrEmpty(pairRes.TotemId) ? pairRes.TotemId : ((info != null && !string.IsNullOrEmpty(info.TotemId)) ? info.TotemId : entry.TotemId);

                                    PairedHost = targetIp;
                                    PairedPort = targetPort;
                                    PairedToken = pairRes.Token;
                                    PairedTotemId = okId;
                                    PairedTotemName = okName;
                                    PairedProofKey = !string.IsNullOrEmpty(pairRes.ProofKey) ? pairRes.ProofKey : (entry.ServerProofKey ?? string.Empty);
                                    PairedCertFingerprint = !string.IsNullOrEmpty(entry.CertFingerprint)
                                        ? entry.CertFingerprint
                                        : (!string.IsNullOrEmpty(testConfig.CertFingerprint) ? testConfig.CertFingerprint : (!string.IsNullOrEmpty(api.LastPeerCertFingerprint) ? api.LastPeerCertFingerprint : (pairRes.CertFingerprint ?? string.Empty)));

                                    if (_clientConfig != null)
                                    {
                                        _clientConfig.ClientName = clientName;
                                        _clientConfig.UpsertSavedTotem(PairedTotemId, PairedTotemName, PairedHost, PairedPort, PairedToken, PairedProofKey, PairedCertFingerprint);
                                    }

                                    _lblStatus.Foreground = Theme.SuccessBrush;
                                    _lblStatus.Text = "Acesso renovado com Senha Fixa!";
                                    await Task.Delay(250);
                                    if (IsCancelledOrClosed()) return;

                                    try { DialogResult = true; } catch { }
                                    Close();
                                    return;
                                }

                                SelectTotemTarget(targetIp, targetPort, entry.TotemId, (info != null && !string.IsNullOrEmpty(info.TotemName)) ? info.TotemName : entry.TotemName, null);
                                SetBusy(false, "Senha Fixa inválida (" + (pairErr ?? "falha") + "). Informe o PIN de 4 dígitos para parear.");
                                _lblStatus.Foreground = Theme.WarningBrush;
                                _txtPin.Focus();
                                return;
                            }
                        }

                        // Token explicitamente revogado/expirado (HTTP 401/403) -> exige novo PIN de 4 dígitos
                        SelectTotemTarget(targetIp, targetPort, entry.TotemId, (info != null && !string.IsNullOrEmpty(info.TotemName)) ? info.TotemName : entry.TotemName, null);

                        SetBusy(false, "Conexão não autorizada ou expirada. Digite o PIN de 4 dígitos exibido no VKS Player para parear.");
                        _lblStatus.Foreground = Theme.WarningBrush;
                        _txtPin.Focus();
                        return;
                    }

                    // Erro transitório de rede/timeout/500: não força re-pareamento
                    SetBusy(false, string.Format("Falha ao validar conexão com \"{0}\" ({1}). Tente novamente.", entry.TotemName, cfgErr ?? "Erro de rede"));
                    _lblStatus.Foreground = Theme.WarningBrush;
                    return;
                }

                string resolvedName = (info != null && !string.IsNullOrEmpty(info.TotemName)) ? info.TotemName : entry.TotemName;
                string resolvedId = (info != null && !string.IsNullOrEmpty(info.TotemId)) ? info.TotemId : entry.TotemId;

                if (IsCancelledOrClosed()) return;

                PairedHost = targetIp;
                PairedPort = targetPort;
                PairedToken = entry.AuthToken;
                PairedTotemId = resolvedId;
                PairedTotemName = resolvedName;
                PairedProofKey = entry.ServerProofKey ?? string.Empty;
                PairedCertFingerprint = !string.IsNullOrEmpty(entry.CertFingerprint)
                    ? entry.CertFingerprint
                    : (testConfig.CertFingerprint ?? api.LastPeerCertFingerprint ?? string.Empty);

                if (_clientConfig != null)
                {
                    _clientConfig.ClientName = clientName;
                    _clientConfig.UpsertSavedTotem(resolvedId, resolvedName, targetIp, targetPort, entry.AuthToken, PairedProofKey, PairedCertFingerprint);
                }

                _lblStatus.Foreground = Theme.SuccessBrush;
                _lblStatus.Text = "Conectado com sucesso!";
                await Task.Delay(250);
                if (IsCancelledOrClosed()) return;

                try { DialogResult = true; } catch { }
                Close();
            }
            catch (Exception ex)
            {
                if (!IsCancelledOrClosed())
                {
                    SetBusy(false, "Erro ao conectar: " + ex.Message);
                    _lblStatus.Foreground = Theme.DangerBrush;
                }
            }
        }

        private async void OnConfirmManualIpClick(object sender, RoutedEventArgs e)
        {
            if (_isBusy || IsCancelledOrClosed()) return;

            var raw = (_txtHost.Text ?? "").Trim();
            string host;
            int parsedPort;
            if (!TryParseHostAndPort(raw, out host, out parsedPort) || string.IsNullOrEmpty(host))
            {
                _lblStatus.Foreground = Theme.DangerBrush;
                _lblStatus.Text = "Informe um endereço IP/hostname e porta válidos (ex.: 192.168.1.50 ou 192.168.1.50:48899).";
                _txtHost.Focus();
                return;
            }
            int port = parsedPort > 0 ? parsedPort : AppInfo.DefaultHttpPort;

            var saved = _clientConfig != null ? _clientConfig.FindSavedTotem(null, host) : null;
            if (saved != null && !string.IsNullOrEmpty(saved.AuthToken))
            {
                ConnectToSavedEntryAsync(saved, host, port);
                return;
            }

            SetBusy(true, string.Format("Verificando Totem em {0}:{1}...", host, port));
            try
            {
                var testCfg = new ClientConfig { LastKnownIp = host, HttpPort = port };
                var api = new SyncApiClient(testCfg);
                InfoResponse info = null;
                string err = null;
                bool ok = await Task.Run(() => api.TestConnection(out info, out err));
                if (IsCancelledOrClosed()) return;

                SetBusy(false, "");
                if (!ok || info == null)
                {
                    _lblStatus.Foreground = Theme.DangerBrush;
                    _lblStatus.Text = "Não foi possível localizar o Player nesse endereço: " + (err ?? "Offline");
                    return;
                }

                var matchedById = _clientConfig != null ? _clientConfig.FindSavedTotem(info.TotemId, host) : null;
                if (matchedById != null && !string.IsNullOrEmpty(matchedById.AuthToken))
                {
                    ConnectToSavedEntryAsync(matchedById, host, port);
                    return;
                }

                SelectTotemTarget(host, port, info.TotemId, info.TotemName, null);
            }
            catch (Exception ex)
            {
                if (!IsCancelledOrClosed())
                {
                    SetBusy(false, "Erro ao verificar endereço: " + ex.Message);
                    _lblStatus.Foreground = Theme.DangerBrush;
                }
            }
        }

        private void SelectTotemTarget(string host, int port, string totemId, string totemName, SavedTotemEntry savedEntry)
        {
            _selectedHost = host;
            _selectedPort = port > 0 ? port : AppInfo.DefaultHttpPort;
            _selectedTotemId = totemId;
            _selectedTotemName = totemName;
            _selectedSavedEntry = savedEntry;

            if (_txtHost != null)
            {
                _suppressHostTextChanged = true;
                try
                {
                    string hostDisplay = host ?? string.Empty;
                    if (!string.IsNullOrEmpty(hostDisplay) && hostDisplay.IndexOf(':') >= 0 && !hostDisplay.StartsWith("[", StringComparison.Ordinal))
                    {
                        hostDisplay = "[" + hostDisplay + "]";
                    }
                    _txtHost.Text = string.IsNullOrEmpty(hostDisplay)
                        ? string.Empty
                        : (_selectedPort != AppInfo.DefaultHttpPort ? string.Format("{0}:{1}", hostDisplay, _selectedPort) : hostDisplay);
                }
                finally
                {
                    _suppressHostTextChanged = false;
                }
            }

            if (savedEntry != null && !string.IsNullOrEmpty(savedEntry.AuthToken))
            {
                if (_pairSection != null) _pairSection.Visibility = Visibility.Collapsed;
                ConnectToSavedEntryAsync(savedEntry);
                return;
            }

            if (_pairSection != null) _pairSection.Visibility = Visibility.Visible;
            if (_txtPin != null)
            {
                _txtPin.Text = string.Empty;
                _txtPin.MaxLength = AppInfo.PinLength;
            }
            if (_lblAuthPrompt != null)
            {
                _lblAuthPrompt.Text = "PIN de 4 dígitos (Ctrl+P no VKS Player):";
            }

            string displayTarget = string.IsNullOrEmpty(totemName) ? host : totemName;
            _lblSelectedTarget.Text = string.Format("Alvo: {0} ({1}:{2})", displayTarget, host, _selectedPort);
            _lblSelectedTarget.Foreground = _preselectedTotem != null ? Theme.TextPrimary : Theme.AccentLabelBrush;
            _txtPin.Focus();
        }

        private void RenderDiscoveredTotems()
        {
            if (_totemsListPanel == null) return;
            _totemsListPanel.Children.Clear();

            if (!_hasScannedOnce) return;

            var all = _lastDiscoveredTotems ?? new List<DiscoveredTotem>();
            var unpaired = _clientConfig != null
                ? _clientConfig.FilterUnpairedTotems(all)
                : all;

            if (unpaired.Count > 0)
            {
                foreach (var t in unpaired)
                {
                    var totemItem = t;
                    string label = string.Format("{0}  •  {1}:{2}  [Não pareado]",
                        string.IsNullOrEmpty(totemItem.TotemName) ? totemItem.IpAddress : totemItem.TotemName,
                        totemItem.IpAddress,
                        totemItem.HttpPort);

                    var btnTotem = UiStyles.CreateGhostButton(label, 28, UiStyles.IconMonitor);
                    btnTotem.HorizontalContentAlignment = HorizontalAlignment.Left;
                    btnTotem.FontSize = 11.5;
                    btnTotem.Margin = new Thickness(0, 1.5, 0, 1.5);
                    btnTotem.Click += (bs, be) =>
                    {
                        if (_isBusy || _isClosed) return;
                        SelectTotemTarget(totemItem.IpAddress, totemItem.HttpPort, totemItem.TotemId, totemItem.TotemName, null);
                    };
                    _totemsListPanel.Children.Add(btnTotem);
                }

                _lblStatus.Foreground = Theme.SuccessBrush;
                _lblStatus.Text = string.Format("{0} player(s) disponível(is) na rede. Selecione um para parear.", unpaired.Count);
            }
            else if (all.Count > 0)
            {
                _totemsListPanel.Children.Add(new TextBlock
                {
                    Text = "Todos os VKS Players encontrados na rede já estão pareados acima.",
                    FontSize = 11,
                    Foreground = Theme.TextSecondaryBrush,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 2)
                });
                _lblStatus.Foreground = Theme.TextSecondaryBrush;
                _lblStatus.Text = "Nenhum novo player não pareado encontrado.";
            }
            else
            {
                _totemsListPanel.Children.Add(new TextBlock
                {
                    Text = "Nenhum VKS Player encontrado na rede local. Verifique se o Player está aberto ou use o IP manual.",
                    FontSize = 11,
                    Foreground = Theme.TextSecondaryBrush,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 2)
                });
                _lblStatus.Foreground = Theme.WarningBrush;
                _lblStatus.Text = "Nenhum player respondeu na rede local.";
            }
        }

        private static void PopulatePairingNetworkCombo(ComboBox combo, string savedId)
        {
            if (combo == null) return;
            combo.Items.Clear();
            combo.Items.Add(new ComboBoxItem { Content = "Automático (todas as redes físicas)", Tag = string.Empty });
            combo.Items.Add(new ComboBoxItem { Content = "Todas as redes (inclui VPN / virtuais)", Tag = "all" });

            var ifaces = AppInfo.GetAvailableIpv4Interfaces();
            for (int i = 0; i < ifaces.Count; i++)
            {
                combo.Items.Add(new ComboBoxItem { Content = ifaces[i].DisplayText, Tag = ifaces[i].Id });
            }

            string target = savedId ?? string.Empty;
            int selectIdx = 0;
            for (int i = 0; i < combo.Items.Count; i++)
            {
                var ci = combo.Items[i] as ComboBoxItem;
                if (ci != null && string.Equals(ci.Tag as string ?? string.Empty, target, StringComparison.OrdinalIgnoreCase))
                {
                    selectIdx = i;
                    break;
                }
            }
            combo.SelectedIndex = selectIdx;
        }

        private async void OnScanClick(object sender, RoutedEventArgs e)
        {
            if (_isBusy || IsCancelledOrClosed()) return;
            if (_btnScan != null) _btnScan.IsEnabled = false;
            string extraSubnets = _txtExtraSubnets != null ? (_txtExtraSubnets.Text ?? string.Empty).Trim() : string.Empty;
            if (_clientConfig != null && !string.Equals(_clientConfig.ExtraScanSubnets ?? string.Empty, extraSubnets, StringComparison.Ordinal))
            {
                _clientConfig.ExtraScanSubnets = extraSubnets;
                try { _clientConfig.Save(); } catch { }
            }
            string selectedNetId = _clientConfig != null ? _clientConfig.NetworkInterfaceId : string.Empty;

            _lblStatus.Foreground = Theme.TextSecondaryBrush;
            _lblStatus.Text = string.IsNullOrEmpty(extraSubnets)
                ? "Buscando VKS Players na rede local..."
                : "Buscando via broadcast UDP e sub-redes extras...";
            _progBar.Visibility = Visibility.Visible;

            try
            {
                var found = await Task.Run(() =>
                {
                    var udpFound = DiscoveryClient.DiscoverTotems(2200, AppInfo.DefaultDiscoveryPort, selectedNetId) ?? new List<DiscoveredTotem>();
                    if (string.IsNullOrEmpty(extraSubnets)) return udpFound;

                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < udpFound.Count; i++)
                    {
                        if (udpFound[i] != null && !string.IsNullOrEmpty(udpFound[i].TotemId))
                        {
                            seen.Add(udpFound[i].TotemId);
                        }
                    }

                    var extraFound = DiscoveryClient.ScanSubnets(extraSubnets, 350);
                    for (int i = 0; i < extraFound.Count; i++)
                    {
                        var t = extraFound[i];
                        if (t != null && !string.IsNullOrEmpty(t.TotemId) && seen.Add(t.TotemId))
                        {
                            udpFound.Add(t);
                        }
                    }
                    return udpFound;
                });
                if (IsCancelledOrClosed()) return;

                _lastDiscoveredTotems = found;
                _hasScannedOnce = true;
                RenderDiscoveredTotems();
            }
            catch (Exception ex)
            {
                if (!IsCancelledOrClosed())
                {
                    _lblStatus.Foreground = Theme.DangerBrush;
                    _lblStatus.Text = "Erro na busca: " + ex.Message;
                }
            }
            finally
            {
                if (!IsCancelledOrClosed())
                {
                    if (_btnScan != null) _btnScan.IsEnabled = !_isBusy;
                    if (!_isBusy) _progBar.Visibility = Visibility.Collapsed;
                }
            }
        }

        public static bool TryParseHostAndPort(string input, out string host, out int port)
        {
            host = (input ?? string.Empty).Trim();
            port = 0;
            if (string.IsNullOrEmpty(host)) return false;

            if (host.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                host = host.Substring(7).Trim();
            }
            else if (host.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                host = host.Substring(8).Trim();
            }

            int slashIdx = host.IndexOf('/');
            if (slashIdx >= 0)
            {
                host = host.Substring(0, slashIdx).Trim();
            }

            if (string.IsNullOrEmpty(host)) return false;
            if (host.IndexOf('@') >= 0 || host.IndexOf(' ') >= 0 || host.IndexOf('\t') >= 0) return false;

            // IPv6 entre colchetes: [::1]:48899 ou [::1]
            if (host.StartsWith("[", StringComparison.Ordinal))
            {
                int closeBracket = host.IndexOf(']');
                if (closeBracket <= 1) return false;

                string ip6 = host.Substring(1, closeBracket - 1).Trim();
                string rest = host.Substring(closeBracket + 1).Trim();
                if (Uri.CheckHostName(ip6) != UriHostNameType.IPv6) return false;

                if (!string.IsNullOrEmpty(rest))
                {
                    if (!rest.StartsWith(":", StringComparison.Ordinal)) return false;
                    int p;
                    if (!int.TryParse(rest.Substring(1).Trim(), out p) || p < 1 || p > 65535) return false;
                    port = p;
                }
                host = ip6;
                return true;
            }

            int firstColon = host.IndexOf(':');
            int lastColon = host.LastIndexOf(':');
            if (firstColon > 0 && firstColon == lastColon)
            {
                string hostPart = host.Substring(0, lastColon).Trim();
                string portPart = host.Substring(lastColon + 1).Trim();
                int p;
                if (!int.TryParse(portPart, out p) || p < 1 || p > 65535)
                {
                    return false;
                }
                if (string.IsNullOrEmpty(hostPart) || Uri.CheckHostName(hostPart) == UriHostNameType.Unknown)
                {
                    return false;
                }
                host = hostPart;
                port = p;
                return true;
            }

            // IPv6 sem colchetes (ex.: "::1") ou IPv4/hostname sem porta
            return Uri.CheckHostName(host) != UriHostNameType.Unknown;
        }

        private async void OnConnectClick(object sender, RoutedEventArgs e)
        {
            if (_isBusy || IsCancelledOrClosed()) return;

            var rawHost = !string.IsNullOrEmpty(_selectedHost) ? _selectedHost : (_txtHost.Text ?? "").Trim();
            string host;
            int parsedPort;
            if (!TryParseHostAndPort(rawHost, out host, out parsedPort) || string.IsNullOrEmpty(host))
            {
                _lblStatus.Foreground = Theme.DangerBrush;
                _lblStatus.Text = "Selecione um player na lista acima ou informe um IP/porta válido e clique em Verificar.";
                if (_txtHost != null) _txtHost.Focus();
                return;
            }
            int effectivePort = parsedPort > 0 ? parsedPort : (_selectedPort > 0 ? _selectedPort : AppInfo.DefaultHttpPort);

            var pin = (_txtPin.Text ?? "").Trim();
            var clientName = (_txtClientName.Text ?? "").Trim();

            if (string.IsNullOrEmpty(clientName))
            {
                clientName = Environment.MachineName;
            }

            // Se já está pareado e o usuário não digitou um PIN novo, conecta direto com o token salvo
            if (_selectedSavedEntry != null && !string.IsNullOrEmpty(_selectedSavedEntry.AuthToken) && string.IsNullOrEmpty(pin))
            {
                ConnectToSavedEntryAsync(_selectedSavedEntry, host, effectivePort);
                return;
            }

            if (_pairSection != null && _pairSection.Visibility != Visibility.Visible)
            {
                OnConfirmManualIpClick(sender, e);
                return;
            }

            if (pin.Length != AppInfo.PinLength)
            {
                _lblStatus.Foreground = Theme.DangerBrush;
                _lblStatus.Text = "Informe o PIN de pareamento com 4 dígitos exibido no Player.";
                _txtPin.Focus();
                return;
            }

            SetBusy(true, "Conectando ao Totem e validando PIN...");

            try
            {
                int port = effectivePort > 0 ? effectivePort : AppInfo.DefaultHttpPort;
                var testConfig = new ClientConfig
                {
                    LastKnownIp = host,
                    HttpPort = port,
                    ClientName = clientName
                };
                var api = new SyncApiClient(testConfig);

                InfoResponse info = null;
                string err = null;
                bool connected = await Task.Run(() => api.TestConnection(out info, out err));
                if (IsCancelledOrClosed()) return;

                if (!connected)
                {
                    string msg = (_preselectedTotem != null && string.Equals(_preselectedTotem.Version, "1.0.0", StringComparison.OrdinalIgnoreCase))
                        ? "Este VKS Player está na versão 1.0.0 (HTTP sem TLS), incompatível com o Remote atual. Atualize o Player manualmente no computador de destino."
                        : ("Não foi possível conectar ao Totem: " + (err ?? "Servidor offline"));
                    SetBusy(false, msg);
                    _lblStatus.Foreground = Theme.DangerBrush;
                    return;
                }

                PairResponse pairRes = null;
                bool paired = await Task.Run(() => api.Pair(pin, clientName, out pairRes, out err));
                if (IsCancelledOrClosed()) return;

                if (!paired || pairRes == null || !pairRes.Success)
                {
                    string msg = pairRes != null && !string.IsNullOrEmpty(pairRes.Error) ? pairRes.Error : (err ?? "Falha no pareamento.");
                    SetBusy(false, "Falha no pareamento: " + msg);
                    _lblStatus.Foreground = Theme.DangerBrush;
                    TryStartLockoutCountdown(msg);
                    return;
                }

                if (IsCancelledOrClosed()) return;

                PairedHost = host;
                PairedPort = port;
                PairedToken = pairRes.Token;
                PairedTotemId = pairRes.TotemId;
                PairedTotemName = !string.IsNullOrEmpty(pairRes.TotemName) ? pairRes.TotemName : _selectedTotemName;
                PairedProofKey = pairRes.ProofKey ?? string.Empty;
                PairedCertFingerprint = !string.IsNullOrEmpty(testConfig.CertFingerprint)
                    ? testConfig.CertFingerprint
                    : (!string.IsNullOrEmpty(api.LastPeerCertFingerprint) ? api.LastPeerCertFingerprint : (pairRes.CertFingerprint ?? string.Empty));

                if (_clientConfig != null)
                {
                    _clientConfig.ClientName = clientName;
                    _clientConfig.UpsertSavedTotem(PairedTotemId, PairedTotemName, PairedHost, PairedPort, PairedToken, PairedProofKey, PairedCertFingerprint);
                }

                _lblStatus.Foreground = Theme.SuccessBrush;
                _lblStatus.Text = "Pareamento realizado com sucesso!";
                await Task.Delay(350);
                if (IsCancelledOrClosed()) return;

                try { DialogResult = true; } catch { }
                Close();
            }
            catch (Exception ex)
            {
                if (!IsCancelledOrClosed())
                {
                    SetBusy(false, "Erro de conexão: " + ex.Message);
                    _lblStatus.Foreground = Theme.DangerBrush;
                }
            }
        }

        private async void OnUnpairCurrentClick(object sender, RoutedEventArgs e)
        {
            if (_clientConfig == null || _isBusy || IsCancelledOrClosed()) return;
            var confirm = UiStyles.ShowThemedMessage(
                this,
                "Deseja desparear o VKS Player atual e remover seu token salvo?",
                "Desparear VKS Player",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes || IsCancelledOrClosed()) return;

            string ip = _clientConfig.LastKnownIp;
            int port = _clientConfig.HttpPort > 0 ? _clientConfig.HttpPort : AppInfo.DefaultHttpPort;
            string token = _clientConfig.AuthToken;
            string certFp = _clientConfig.CertFingerprint;

            SetBusy(true, "Despareando VKS Player atual...");
            try
            {
                if (!string.IsNullOrEmpty(ip) && !string.IsNullOrEmpty(token))
                {
                    await Task.Run(() =>
                    {
                        try
                        {
                            var tmpCfg = new ClientConfig { LastKnownIp = ip, HttpPort = port, AuthToken = token, CertFingerprint = certFp };
                            string uErr;
                            new SyncApiClient(tmpCfg).Unpair(out uErr);
                        }
                        catch { }
                    });
                }
                if (IsCancelledOrClosed()) return;

                _clientConfig.ClearPairing();
                WasUnpaired = true;
                _selectedSavedEntry = null;
                RebuildHistorySection();
                RenderDiscoveredTotems();
                if (_btnUnpairCurrent != null) _btnUnpairCurrent.Visibility = Visibility.Collapsed;
                SetBusy(false, "Player atual despareado. Selecione outro ou cancele.");
                _lblStatus.Foreground = Theme.SuccessBrush;
            }
            catch (Exception ex)
            {
                if (!IsCancelledOrClosed())
                {
                    SetBusy(false, "Erro ao desparear: " + ex.Message);
                    _lblStatus.Foreground = Theme.DangerBrush;
                }
            }
        }

        private string ShowFixedPasswordPrompt()
        {
            var dlg = new Window
            {
                Title = "Renovar Acesso — Senha Fixa",
                Width = 440,
                MinHeight = 185,
                MaxHeight = 320,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Background = Theme.WindowBg,
                Foreground = Theme.TextPrimary,
                Icon = UiStyles.GetAppIcon()
            };
            UiStyles.ApplyNotionWindowDefaults(dlg);

            var grid = new Grid { Margin = new Thickness(20, 16, 20, 16) };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var lbl = new TextBlock
            {
                Text = "Token expirado. Digite a Senha Fixa para renovar ou cancele para parear com PIN:",
                FontSize = 12.5,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 0, 0, 10),
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetRow(lbl, 0);
            grid.Children.Add(lbl);

            var pwd = new PasswordBox
            {
                Height = 32,
                Style = UiStyles.CreateModernPasswordBoxStyle(),
                Margin = new Thickness(0, 0, 0, 14)
            };
            Grid.SetRow(pwd, 1);
            grid.Children.Add(pwd);

            string result = null;
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var btnCancel = UiStyles.CreateGhostButton("Cancelar", 30);
            btnCancel.Width = 90;
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.IsCancel = true;
            btnCancel.Click += (s, e) => { dlg.DialogResult = false; dlg.Close(); };
            btns.Children.Add(btnCancel);

            var btnOk = UiStyles.CreatePrimaryButton("Confirmar", 30, UiStyles.IconKey);
            btnOk.Width = 108;
            btnOk.IsDefault = true;
            Action submit = () =>
            {
                result = (pwd.Password ?? string.Empty).Trim();
                dlg.DialogResult = true;
                dlg.Close();
            };
            btnOk.Click += (s, e) => submit();
            pwd.KeyDown += (s, e) => { if (e.Key == Key.Enter) submit(); };
            btns.Children.Add(btnOk);

            Grid.SetRow(btns, 2);
            grid.Children.Add(btns);

            UiStyles.ApplyNotionChrome(dlg, dlg.Title, grid, false, false);
            dlg.Loaded += (s, e) => pwd.Focus();

            return dlg.ShowDialog() == true ? result : null;
        }

        private void SetBusy(bool busy, string status)
        {
            _isBusy = busy;
            _btnConnect.IsEnabled = !busy;
            if (_btnConfirmIp != null) _btnConfirmIp.IsEnabled = !busy;
            if (_btnScan != null) _btnScan.IsEnabled = !busy;
            if (_btnUnpairCurrent != null) _btnUnpairCurrent.IsEnabled = !busy;
            if (_historyPanel != null) _historyPanel.IsEnabled = !busy;
            if (_totemsListPanel != null) _totemsListPanel.IsEnabled = !busy;
            if (_txtHost != null) _txtHost.IsEnabled = !busy;
            _txtPin.IsEnabled = !busy;
            _txtClientName.IsEnabled = !busy;
            _progBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            _lblStatus.Text = status ?? string.Empty;
            _lblStatus.Foreground = Theme.TextSecondaryBrush;
            var statusParent = _lblStatus.Parent as FrameworkElement;
            if (statusParent != null && _preselectedTotem != null)
            {
                statusParent.Visibility = (busy || !string.IsNullOrEmpty(status))
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
        }

        private bool TryStartLockoutCountdown(string serverMessage)
        {
            if (string.IsNullOrEmpty(serverMessage)) return false;
            var match = Regex.Match(serverMessage, @"(?:Bloqueado por|Aguarde)\s+(\d+)\s*s", RegexOptions.IgnoreCase);
            int secs;
            if (!match.Success || !int.TryParse(match.Groups[1].Value, out secs) || secs <= 0)
            {
                return false;
            }

            _lockoutGeneratedNewPin = serverMessage.IndexOf("novo PIN", StringComparison.OrdinalIgnoreCase) >= 0;
            _lockoutUntilUtc = DateTime.UtcNow.AddSeconds(secs);

            if (_lockoutTimer == null)
            {
                _lockoutTimer = new System.Windows.Threading.DispatcherTimer();
                _lockoutTimer.Interval = TimeSpan.FromSeconds(1);
                _lockoutTimer.Tick += OnLockoutTimerTick;
            }
            if (!_lockoutTimer.IsEnabled)
            {
                _lockoutTimer.Start();
            }

            UpdateLockoutCountdownUi();
            return true;
        }

        private void OnLockoutTimerTick(object sender, EventArgs e)
        {
            UpdateLockoutCountdownUi();
        }

        private void UpdateLockoutCountdownUi()
        {
            if (_isClosed || _lockoutUntilUtc == DateTime.MinValue)
            {
                StopLockoutCountdown(false);
                return;
            }

            int rem = (int)Math.Ceiling((_lockoutUntilUtc - DateTime.UtcNow).TotalSeconds);
            if (rem <= 0)
            {
                StopLockoutCountdown(true);
                return;
            }

            _btnConnect.IsEnabled = false;
            _lblStatus.Foreground = Theme.DangerBrush;
            _lblStatus.Text = _lockoutGeneratedNewPin
                ? string.Format("Muitas tentativas incorretas. Novo PIN gerado no Player — aguarde {0}s.", rem)
                : string.Format("Muitas tentativas incorretas. Aguarde {0}s para tentar novamente.", rem);
            var statusParent = _lblStatus.Parent as FrameworkElement;
            if (statusParent != null && _preselectedTotem != null)
            {
                statusParent.Visibility = Visibility.Visible;
            }
        }

        private void StopLockoutCountdown(bool notifyUnlocked)
        {
            if (_lockoutTimer != null && _lockoutTimer.IsEnabled)
            {
                _lockoutTimer.Stop();
            }
            _lockoutUntilUtc = DateTime.MinValue;
            _lockoutGeneratedNewPin = false;

            if (!_isClosed)
            {
                _btnConnect.IsEnabled = !_isBusy;
                if (notifyUnlocked && !_isBusy)
                {
                    _lblStatus.Foreground = Theme.TextSecondaryBrush;
                    _lblStatus.Text = "Bloqueio encerrado. Você já pode tentar novamente.";
                    var statusParent = _lblStatus.Parent as FrameworkElement;
                    if (statusParent != null && _preselectedTotem != null)
                    {
                        statusParent.Visibility = Visibility.Visible;
                    }
                }
            }
        }
    }
}
