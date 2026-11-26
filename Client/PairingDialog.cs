using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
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
        private TextBlock _lblStatus;
        private TextBlock _lblSelectedTarget;
        private Button _btnConnect;
        private Button _btnScan;
        private Button _btnUnpairCurrent;
        private ProgressBar _progBar;
        private StackPanel _historyPanel;
        private StackPanel _totemsListPanel;
        private Expander _manualIpExpander;
        private ClientConfig _clientConfig;
        private bool _isCurrentlyConnected;

        private string _selectedHost;
        private int _selectedPort = AppInfo.DefaultHttpPort;
        private string _selectedTotemId;
        private string _selectedTotemName;
        private SavedTotemEntry _selectedSavedEntry;
        private bool _suppressHostTextChanged;

        public string PairedHost { get; private set; }
        public int PairedPort { get; private set; }
        public string PairedToken { get; private set; }
        public string PairedTotemId { get; private set; }
        public string PairedTotemName { get; private set; }
        public bool WasUnpaired { get; private set; }

        public PairingDialog(ClientConfig config = null, string initialHost = null, int initialPort = 8899, bool isCurrentlyConnected = false)
        {
            _clientConfig = config ?? ClientConfig.Load();
            _isCurrentlyConnected = isCurrentlyConnected;
            Title = "Conectar ao Totem — VideoKioskSync Client";
            Width = 540;
            Height = 620;
            MinWidth = 490;
            MinHeight = 540;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.CanResize;
            UiStyles.ApplyNotionWindowDefaults(this);
            Background = Theme.WindowBg;
            Foreground = Theme.TextPrimary;
            Icon = UiStyles.GetAppIcon();

            BuildUi(initialHost ?? string.Empty, initialPort > 0 ? initialPort : AppInfo.DefaultHttpPort);
            Loaded += OnDialogLoaded;
        }

        private void OnDialogLoaded(object sender, RoutedEventArgs e)
        {
            // Inicia descoberta automática na rede ao abrir o diálogo
            OnScanClick(this, new RoutedEventArgs());
        }

        private void BuildUi(string initialHost, int initialPort)
        {
            var outerGrid = new Grid();
            outerGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 0: Scrollable content
            outerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 1: Fixed footer

            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };

            var root = new StackPanel { Margin = new Thickness(20, 14, 20, 12) };

            // 0: Header
            var headerPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            var hdrRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var ico = UiStyles.CreateVectorIcon(UiStyles.IconLink, Theme.AccentBrush, 16, 1.9, false);
            ico.Margin = new Thickness(0, 0, 8, 0);
            hdrRow.Children.Add(ico);
            hdrRow.Children.Add(new TextBlock
            {
                Text = "Conectar ou Parear Totem",
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary
            });
            headerPanel.Children.Add(hdrRow);
            headerPanel.Children.Add(new TextBlock
            {
                Text = "Escolha um acesso anterior, selecione um totem na rede ou informe o IP manualmente",
                FontSize = 11.5,
                Foreground = Theme.TextSecondaryBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0)
            });
            root.Children.Add(headerPanel);

            // 1: Últimos Acessos (Histórico de Pareamentos)
            _historyPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            root.Children.Add(_historyPanel);
            RebuildHistorySection();

            // 2: Totens na Rede Local (Descoberta UDP)
            var discoverCard = UiStyles.CreateCard(new Thickness(12, 10, 12, 10), 6);
            discoverCard.Margin = new Thickness(0, 0, 0, 10);
            var discoverStack = new StackPanel();

            var discoverHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            _btnScan = UiStyles.CreateGhostButton("Buscar na Rede", 28, UiStyles.IconSearch);
            _btnScan.Padding = new Thickness(10, 2, 10, 2);
            _btnScan.FontSize = 11.5;
            _btnScan.Click += OnScanClick;
            DockPanel.SetDock(_btnScan, Dock.Right);
            discoverHdr.Children.Add(_btnScan);

            discoverHdr.Children.Add(UiStyles.CreateSectionHeader("TOTENS NA REDE LOCAL", UiStyles.IconMonitor, Theme.AccentBrush));
            discoverStack.Children.Add(discoverHdr);

            _totemsListPanel = new StackPanel();
            discoverStack.Children.Add(_totemsListPanel);
            discoverCard.Child = discoverStack;
            root.Children.Add(discoverCard);

            // 3: Totem Selecionado + PIN de Pareamento
            var pairCard = UiStyles.CreateHeroCard(new Thickness(12, 10, 12, 10), 6);
            pairCard.Margin = new Thickness(0, 0, 0, 10);
            var pairStack = new StackPanel();

            _lblSelectedTarget = new TextBlock
            {
                Text = "Nenhum totem selecionado. Clique em um totem acima ou informe o IP abaixo.",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextSecondaryBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            };
            pairStack.Children.Add(_lblSelectedTarget);

            // PIN + Operator Name side by side or stacked cleanly
            var pinLabel = new TextBlock
            {
                Text = "Token / PIN de Pareamento (6 dígitos — pressione Ctrl+P no Player):",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 0, 0, 5)
            };
            pairStack.Children.Add(pinLabel);

            _txtPin = new TextBox
            {
                FontSize = 20,
                FontWeight = FontWeights.Bold,
                FontFamily = new FontFamily("Cascadia Code, Consolas, Courier New, monospace"),
                MaxLength = 6,
                Height = 38,
                VerticalContentAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                Padding = new Thickness(8, 0, 8, 0),
                Background = Theme.InputBg,
                Foreground = Theme.AccentBrush,
                BorderBrush = Theme.AccentBrush,
                BorderThickness = new Thickness(1.5),
                Margin = new Thickness(0, 0, 0, 8)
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
                if (e.Key == Key.Enter) OnConnectClick(this, new RoutedEventArgs());
            };
            pairStack.Children.Add(_txtPin);

            // Nome do Operador
            pairStack.Children.Add(new TextBlock
            {
                Text = "Nome deste Operador / Computador:",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 0, 0, 4)
            });

            _txtClientName = new TextBox
            {
                Text = (_clientConfig != null && !string.IsNullOrEmpty(_clientConfig.ClientName)) ? _clientConfig.ClientName : Environment.MachineName,
                Height = 30,
                Style = UiStyles.CreateModernTextBoxStyle()
            };
            pairStack.Children.Add(_txtClientName);

            pairCard.Child = pairStack;
            root.Children.Add(pairCard);

            // 4: Conexão Manual por IP / Hostname (Opcional)
            _manualIpExpander = new Expander
            {
                Header = new TextBlock
                {
                    Text = "Endereço IP / Hostname manual (opcional)",
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Theme.TextSecondaryBrush
                },
                IsExpanded = false,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 0, 0, 8)
            };

            var manualCard = UiStyles.CreateCard(new Thickness(12, 8, 12, 8), 6);
            manualCard.Margin = new Thickness(0, 6, 0, 0);
            var manualStack = new StackPanel();
            manualStack.Children.Add(new TextBlock
            {
                Text = "Use apenas se o Totem não aparecer na busca automática:",
                FontSize = 11,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 5)
            });
            _txtHost = new TextBox
            {
                Text = initialHost,
                Height = 30,
                Style = UiStyles.CreateModernTextBoxStyle(),
                ToolTip = "Ex: 192.168.1.50, 192.168.1.50:8900 ou nome-do-pc (opcional)"
            };
            _txtHost.TextChanged += (s, e) =>
            {
                if (_suppressHostTextChanged) return;
                var typed = (_txtHost.Text ?? "").Trim();
                if (!string.IsNullOrEmpty(typed))
                {
                    string parsedHost;
                    int parsedPort;
                    TryParseHostAndPort(typed, out parsedHost, out parsedPort);
                    _selectedHost = parsedHost;
                    _selectedPort = parsedPort > 0 ? parsedPort : AppInfo.DefaultHttpPort;
                    _selectedTotemId = null;
                    _selectedTotemName = null;
                    _selectedSavedEntry = _clientConfig != null ? _clientConfig.FindSavedTotem(null, parsedHost) : null;
                }
            };
            manualStack.Children.Add(_txtHost);
            manualCard.Child = manualStack;
            _manualIpExpander.Content = manualCard;
            root.Children.Add(_manualIpExpander);

            // 5: Status & Progress
            var statusPanel = new StackPanel { Margin = new Thickness(0, 2, 0, 2), MinHeight = 22 };
            _progBar = new ProgressBar
            {
                Height = 4,
                IsIndeterminate = true,
                Foreground = Theme.AccentBrush,
                Background = Theme.NeutralBrush(),
                BorderThickness = new Thickness(0),
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 0, 0, 5)
            };
            statusPanel.Children.Add(_progBar);

            _lblStatus = new TextBlock
            {
                Text = "",
                FontSize = 11.5,
                Foreground = Theme.TextSecondaryBrush,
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
                Padding = new Thickness(20, 10, 20, 10)
            };

            var footerDock = new DockPanel();

            if (_isCurrentlyConnected || (_clientConfig != null && _clientConfig.IsPaired))
            {
                _btnUnpairCurrent = UiStyles.CreateDangerButton("Desparear Atual", 32, UiStyles.IconTrash);
                _btnUnpairCurrent.Padding = new Thickness(10, 3, 10, 3);
                _btnUnpairCurrent.FontSize = 11.5;
                _btnUnpairCurrent.Click += OnUnpairCurrentClick;
                DockPanel.SetDock(_btnUnpairCurrent, Dock.Left);
                footerDock.Children.Add(_btnUnpairCurrent);
            }

            var btnPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            var btnCancel = UiStyles.CreateGhostButton("Cancelar", 32);
            btnCancel.Width = 92;
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.Click += (s, e) => { DialogResult = false; Close(); };
            btnPanel.Children.Add(btnCancel);

            _btnConnect = UiStyles.CreatePrimaryButton("Conectar / Parear", 32, UiStyles.IconLink);
            _btnConnect.Padding = new Thickness(14, 3, 14, 3);
            _btnConnect.Click += OnConnectClick;
            btnPanel.Children.Add(_btnConnect);

            footerDock.Children.Add(btnPanel);
            footerBar.Child = footerDock;
            Grid.SetRow(footerBar, 1);
            outerGrid.Children.Add(footerBar);

            Content = outerGrid;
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
            var card = UiStyles.CreateCard(new Thickness(12, 10, 12, 10), 6);
            var stack = new StackPanel();
            var hdr = UiStyles.CreateSectionHeader("ÚLTIMOS ACESSOS (PAREADOS)", UiStyles.IconTag, Theme.TextSecondaryBrush);
            hdr.Margin = new Thickness(0, 0, 0, 6);
            stack.Children.Add(hdr);

            int maxToShow = Math.Min(_clientConfig.SavedTotems.Count, 5);
            for (int i = 0; i < maxToShow; i++)
            {
                var entry = _clientConfig.SavedTotems[i];
                if (entry == null) continue;

                var rowGrid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var captured = entry;

                var starColor = entry.IsFavorite ? Color.FromRgb(234, 179, 8) : Theme.TextMuted;
                var btnFav = new Button
                {
                    Content = UiStyles.CreateVectorIcon(UiStyles.IconStar, new SolidColorBrush(starColor), 13, 1.8, entry.IsFavorite),
                    Width = 26,
                    Height = 26,
                    Padding = new Thickness(0),
                    Margin = new Thickness(0, 0, 6, 0),
                    Focusable = false,
                    ToolTip = entry.IsFavorite ? "Remover dos favoritos" : "Favoritar conexão (estilo AnyDesk)",
                    Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 6, new Thickness(0))
                };
                btnFav.Click += (s, e) =>
                {
                    _clientConfig.ToggleFavorite(captured.TotemId, captured.LastKnownIp);
                    RebuildHistorySection();
                };
                Grid.SetColumn(btnFav, 0);
                rowGrid.Children.Add(btnFav);

                var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                infoStack.Children.Add(new TextBlock
                {
                    Text = (entry.IsFavorite ? "★ " : "") + (string.IsNullOrEmpty(entry.TotemName) ? entry.LastKnownIp : entry.TotemName),
                    FontSize = 12,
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
                    FontSize = 10.5,
                    Foreground = Theme.TextSecondaryBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                Grid.SetColumn(infoStack, 1);
                rowGrid.Children.Add(infoStack);

                var btnUse = UiStyles.CreatePrimaryButton("Conectar", 26);
                btnUse.Padding = new Thickness(10, 2, 10, 2);
                btnUse.FontSize = 11;
                btnUse.Margin = new Thickness(0, 0, 5, 0);
                btnUse.Click += (s, e) => ConnectToSavedEntryAsync(captured);
                Grid.SetColumn(btnUse, 2);
                rowGrid.Children.Add(btnUse);

                var btnRemove = UiStyles.CreateGhostButton("", 26, UiStyles.IconTrash);
                btnRemove.Width = 28;
                btnRemove.Padding = new Thickness(0);
                btnRemove.ToolTip = "Desparear e remover este totem dos últimos acessos";
                btnRemove.Click += (s, e) =>
                {
                    _clientConfig.RemoveSavedTotem(captured.TotemId, captured.LastKnownIp);
                    RebuildHistorySection();
                };
                Grid.SetColumn(btnRemove, 3);
                rowGrid.Children.Add(btnRemove);

                var rowBorder = new Border
                {
                    Background = Theme.InputBg,
                    BorderBrush = Theme.BorderBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(8, 5, 8, 5),
                    Margin = new Thickness(0, 2, 0, 2),
                    Child = rowGrid
                };
                stack.Children.Add(rowBorder);
            }

            card.Child = stack;
            _historyPanel.Children.Add(card);
        }

        private async void ConnectToSavedEntryAsync(SavedTotemEntry entry)
        {
            if (entry == null) return;

            var clientName = (_txtClientName.Text ?? "").Trim();
            if (string.IsNullOrEmpty(clientName)) clientName = Environment.MachineName;

            SetBusy(true, string.Format("Conectando a \"{0}\"...", entry.TotemName));
            try
            {
                string targetIp = entry.LastKnownIp;
                int targetPort = entry.HttpPort > 0 ? entry.HttpPort : AppInfo.DefaultHttpPort;

                var testConfig = new ClientConfig
                {
                    LastKnownIp = targetIp,
                    HttpPort = targetPort,
                    AuthToken = entry.AuthToken,
                    PairedTotemId = entry.TotemId,
                    ClientName = clientName
                };
                var api = new SyncApiClient(testConfig);

                InfoResponse info = null;
                string err = null;
                bool connected = await Task.Run(() => api.TestConnection(out info, out err));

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
                    if (found && !string.IsNullOrEmpty(foundIp))
                    {
                        targetIp = foundIp;
                        targetPort = foundPort > 0 ? foundPort : targetPort;
                        testConfig.LastKnownIp = targetIp;
                        testConfig.HttpPort = targetPort;
                        api = new SyncApiClient(testConfig);
                        connected = await Task.Run(() => api.TestConnection(out info, out err));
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

                if (!tokenOk)
                {
                    // Token expirado/revogado -> seleciona o totem e pede novo PIN
                    SelectTotemTarget(targetIp, targetPort, entry.TotemId, (info != null && !string.IsNullOrEmpty(info.TotemName)) ? info.TotemName : entry.TotemName, null);
                    SetBusy(false, "Pareamento expirado neste Totem. Digite o PIN de 6 dígitos para parear novamente.");
                    _lblStatus.Foreground = Theme.WarningBrush;
                    _txtPin.Focus();
                    return;
                }

                string resolvedName = (info != null && !string.IsNullOrEmpty(info.TotemName)) ? info.TotemName : entry.TotemName;
                string resolvedId = (info != null && !string.IsNullOrEmpty(info.TotemId)) ? info.TotemId : entry.TotemId;

                PairedHost = targetIp;
                PairedPort = targetPort;
                PairedToken = entry.AuthToken;
                PairedTotemId = resolvedId;
                PairedTotemName = resolvedName;

                if (_clientConfig != null)
                {
                    _clientConfig.ClientName = clientName;
                    _clientConfig.UpsertSavedTotem(resolvedId, resolvedName, targetIp, targetPort, entry.AuthToken);
                }

                _lblStatus.Foreground = Theme.SuccessBrush;
                _lblStatus.Text = "Conectado com sucesso!";
                await Task.Delay(250);

                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                SetBusy(false, "Erro ao conectar: " + ex.Message);
                _lblStatus.Foreground = Theme.DangerBrush;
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
                    _txtHost.Text = string.IsNullOrEmpty(host)
                        ? string.Empty
                        : (_selectedPort != AppInfo.DefaultHttpPort ? string.Format("{0}:{1}", host, _selectedPort) : host);
                }
                finally
                {
                    _suppressHostTextChanged = false;
                }
            }

            if (savedEntry != null && !string.IsNullOrEmpty(savedEntry.AuthToken))
            {
                _lblSelectedTarget.Text = string.Format("Selecionado: {0} ({1}) — Já pareado! Clique em \"Conectar / Parear\" ou digite um novo PIN.",
                    string.IsNullOrEmpty(totemName) ? host : totemName, host);
                _lblSelectedTarget.Foreground = Theme.SuccessBrush;
            }
            else
            {
                _lblSelectedTarget.Text = string.Format("Selecionado: {0} ({1}) — Digite o PIN de 6 dígitos exibido no Player.",
                    string.IsNullOrEmpty(totemName) ? host : totemName, host);
                _lblSelectedTarget.Foreground = Theme.AccentBrush;
                _txtPin.Focus();
            }
        }

        private async void OnScanClick(object sender, RoutedEventArgs e)
        {
            _btnScan.IsEnabled = false;
            _lblStatus.Foreground = Theme.TextSecondaryBrush;
            _lblStatus.Text = "Buscando totens na rede local via UDP...";
            _progBar.Visibility = Visibility.Visible;

            try
            {
                var totems = await Task.Run(() => DiscoveryClient.DiscoverTotems(2200));
                _totemsListPanel.Children.Clear();

                if (totems != null && totems.Count > 0)
                {
                    foreach (var t in totems)
                    {
                        var totemItem = t;
                        var saved = _clientConfig != null ? _clientConfig.FindSavedTotem(totemItem.TotemId, totemItem.IpAddress) : null;
                        string suffix = saved != null ? "  [Pareado]" : "  [Novo — requer PIN]";
                        var btnTotem = UiStyles.CreateGhostButton(
                            string.Format("{0}  •  {1}:{2}{3}", totemItem.TotemName, totemItem.IpAddress, totemItem.HttpPort, suffix),
                            30,
                            UiStyles.IconMonitor);
                        btnTotem.HorizontalContentAlignment = HorizontalAlignment.Left;
                        btnTotem.Margin = new Thickness(0, 2, 0, 2);
                        btnTotem.Click += (bs, be) =>
                        {
                            var match = _clientConfig != null ? _clientConfig.FindSavedTotem(totemItem.TotemId, totemItem.IpAddress) : null;
                            SelectTotemTarget(totemItem.IpAddress, totemItem.HttpPort, totemItem.TotemId, totemItem.TotemName, match);
                        };
                        _totemsListPanel.Children.Add(btnTotem);
                    }

                    _lblStatus.Foreground = Theme.SuccessBrush;
                    _lblStatus.Text = string.Format("{0} totem(ns) encontrado(s). Clique em um totem para conectar ou parear.", totems.Count);
                }
                else
                {
                    _totemsListPanel.Children.Add(new TextBlock
                    {
                        Text = "Nenhum totem encontrado na rede local. Verifique se o Player está aberto ou use a opção manual abaixo.",
                        FontSize = 11.5,
                        Foreground = Theme.TextSecondaryBrush,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 2, 0, 2)
                    });
                    _lblStatus.Foreground = Theme.WarningBrush;
                    _lblStatus.Text = "Nenhum totem respondeu ao broadcast UDP.";
                }
            }
            catch (Exception ex)
            {
                _lblStatus.Foreground = Theme.DangerBrush;
                _lblStatus.Text = "Erro na busca: " + ex.Message;
            }
            finally
            {
                _btnScan.IsEnabled = true;
                _progBar.Visibility = Visibility.Collapsed;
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

            // IPv6 entre colchetes: [::1]:8899
            if (host.StartsWith("["))
            {
                int closeBracket = host.IndexOf(']');
                if (closeBracket > 1)
                {
                    string ip6 = host.Substring(1, closeBracket - 1).Trim();
                    string rest = host.Substring(closeBracket + 1).Trim();
                    if (rest.StartsWith(":"))
                    {
                        int p;
                        if (int.TryParse(rest.Substring(1).Trim(), out p) && p >= 1 && p <= 65535)
                        {
                            host = ip6;
                            port = p;
                            return true;
                        }
                    }
                    host = ip6;
                    return !string.IsNullOrEmpty(host);
                }
            }

            int firstColon = host.IndexOf(':');
            int lastColon = host.LastIndexOf(':');
            if (firstColon > 0 && firstColon == lastColon)
            {
                int p;
                string portPart = host.Substring(lastColon + 1).Trim();
                if (int.TryParse(portPart, out p) && p >= 1 && p <= 65535)
                {
                    host = host.Substring(0, lastColon).Trim();
                    port = p;
                    return !string.IsNullOrEmpty(host);
                }
            }

            return !string.IsNullOrEmpty(host);
        }

        private async void OnConnectClick(object sender, RoutedEventArgs e)
        {
            var rawHost = !string.IsNullOrEmpty(_selectedHost) ? _selectedHost : (_txtHost.Text ?? "").Trim();
            string host;
            int parsedPort;
            TryParseHostAndPort(rawHost, out host, out parsedPort);
            int effectivePort = parsedPort > 0 ? parsedPort : (_selectedPort > 0 ? _selectedPort : AppInfo.DefaultHttpPort);

            var pin = (_txtPin.Text ?? "").Trim();
            var clientName = (_txtClientName.Text ?? "").Trim();

            if (string.IsNullOrEmpty(host))
            {
                _lblStatus.Foreground = Theme.DangerBrush;
                _lblStatus.Text = "Selecione um totem na lista acima ou informe o IP / Hostname na opção manual.";
                if (_manualIpExpander != null) _manualIpExpander.IsExpanded = true;
                _txtHost.Focus();
                return;
            }

            if (string.IsNullOrEmpty(clientName))
            {
                clientName = Environment.MachineName;
            }

            // Se já está pareado e o usuário não digitou um PIN novo, conecta direto com o token salvo
            if (_selectedSavedEntry != null && !string.IsNullOrEmpty(_selectedSavedEntry.AuthToken) && string.IsNullOrEmpty(pin))
            {
                _selectedSavedEntry.LastKnownIp = host;
                if (effectivePort > 0) _selectedSavedEntry.HttpPort = effectivePort;
                ConnectToSavedEntryAsync(_selectedSavedEntry);
                return;
            }

            if (pin.Length != 6)
            {
                _lblStatus.Foreground = Theme.DangerBrush;
                _lblStatus.Text = "Informe o PIN de pareamento com 6 dígitos exibido no Player.";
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
                if (!connected)
                {
                    SetBusy(false, "Não foi possível conectar ao Totem: " + (err ?? "Servidor offline"));
                    _lblStatus.Foreground = Theme.DangerBrush;
                    return;
                }

                PairResponse pairRes = null;
                bool paired = await Task.Run(() => api.Pair(pin, clientName, out pairRes, out err));
                if (!paired || pairRes == null || !pairRes.Success)
                {
                    string msg = pairRes != null && !string.IsNullOrEmpty(pairRes.Error) ? pairRes.Error : (err ?? "Falha no pareamento.");
                    SetBusy(false, "Falha no pareamento: " + msg);
                    _lblStatus.Foreground = Theme.DangerBrush;
                    return;
                }

                PairedHost = host;
                PairedPort = port;
                PairedToken = pairRes.Token;
                PairedTotemId = pairRes.TotemId;
                PairedTotemName = !string.IsNullOrEmpty(pairRes.TotemName) ? pairRes.TotemName : _selectedTotemName;

                if (_clientConfig != null)
                {
                    _clientConfig.ClientName = clientName;
                    _clientConfig.UpsertSavedTotem(PairedTotemId, PairedTotemName, PairedHost, PairedPort, PairedToken);
                }

                _lblStatus.Foreground = Theme.SuccessBrush;
                _lblStatus.Text = "Pareamento realizado com sucesso!";
                await Task.Delay(350);

                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                SetBusy(false, "Erro de conexão: " + ex.Message);
                _lblStatus.Foreground = Theme.DangerBrush;
            }
        }

        private void OnUnpairCurrentClick(object sender, RoutedEventArgs e)
        {
            if (_clientConfig == null) return;
            var confirm = MessageBox.Show(
                "Deseja desparear o totem atual e remover seu token salvo?",
                "Desparear Totem",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            _clientConfig.ClearPairing();
            WasUnpaired = true;
            _selectedSavedEntry = null;
            RebuildHistorySection();
            if (_btnUnpairCurrent != null) _btnUnpairCurrent.Visibility = Visibility.Collapsed;
            _lblStatus.Foreground = Theme.SuccessBrush;
            _lblStatus.Text = "Totem atual despareado. Selecione outro totem ou cancele.";
        }

        private void SetBusy(bool busy, string status)
        {
            _btnConnect.IsEnabled = !busy;
            _btnScan.IsEnabled = !busy;
            if (_txtHost != null) _txtHost.IsEnabled = !busy;
            _txtPin.IsEnabled = !busy;
            _txtClientName.IsEnabled = !busy;
            _progBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            _lblStatus.Text = status;
            _lblStatus.Foreground = Theme.TextSecondaryBrush;
        }
    }
}
