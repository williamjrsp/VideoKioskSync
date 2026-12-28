using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VideoKioskSync
{
    public static class AlertCenterWindow
    {
        public static void Show(Window owner, SyncApiClient api, string playerName, bool canEdit, Action<string, bool, bool> onNotify)
        {
            Show(owner, api, playerName, canEdit, onNotify, "send");
        }

        public static void Show(Window owner, SyncApiClient api, string playerName, bool canEdit, Action<string, bool, bool> onNotify, string initialTab)
        {
            Show(owner, api, playerName, canEdit, onNotify, initialTab, null, null, null);
        }

        public static void Show(
            Window owner,
            SyncApiClient api,
            string playerName,
            bool canEdit,
            Action<string, bool, bool> onNotify,
            string initialTab,
            ClientConfig clientConfig,
            SavedTotemEntry activeEntry,
            Action onPlayerTagsChanged)
        {
            if (api == null)
            {
                if (onNotify != null) onNotify("Conecte-se ao VKS Player antes de abrir a Central de Avisos.", true, false);
                return;
            }

            string safeName = string.IsNullOrWhiteSpace(playerName) ? "VKS Player" : playerName.Trim();
            ShowInternal(owner, api, safeName, 1, false, canEdit, onNotify, initialTab ?? "send", clientConfig, activeEntry, onPlayerTagsChanged);
        }

        public static bool ShowForBatch(Window owner, int targetCount, out EmergencyAlertRequest confirmedRequest)
        {
            confirmedRequest = null;
            int safeCount = targetCount > 0 ? targetCount : 1;
            string targetSummary = string.Format("{0} Players selecionados", safeCount);
            EmergencyAlertRequest res = ShowInternal(owner, null, targetSummary, safeCount, true, true, null, "send", null, null, null);
            if (res != null)
            {
                confirmedRequest = res;
                AlertLibraryStore.RecordSent(res, targetSummary);
                return true;
            }
            return false;
        }

        private static EmergencyAlertRequest ShowInternal(
            Window owner,
            SyncApiClient api,
            string targetDescription,
            int targetCount,
            bool isBatch,
            bool canEdit,
            Action<string, bool, bool> onNotify,
            string initialTab,
            ClientConfig clientConfig,
            SavedTotemEntry activeEntry,
            Action onPlayerTagsChanged)
        {
            EmergencyAlertRequest batchResult = null;
            var defaults = AlertLibraryStore.GetDefaults();

            var dlg = new Window
            {
                Title = isBatch
                    ? string.Format("Central de Avisos — Envio em Lote ({0} Players)", targetCount)
                    : string.Format("Central de Avisos — {0}", targetDescription),
                Width = 940,
                Height = 700,
                MinWidth = 780,
                MinHeight = 520,
                WindowStartupLocation = (owner != null && owner.IsLoaded) ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Background = Theme.WindowBg,
                Foreground = Theme.TextPrimary,
                Icon = UiStyles.GetAppIcon(),
                ShowInTaskbar = false
            };
            if (owner != null && owner.IsLoaded)
            {
                dlg.Owner = owner;
            }
            UiStyles.ApplyNotionWindowDefaults(dlg);

            var root = new Grid { Margin = new Thickness(14, 12, 14, 12) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Nav bar
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Content
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer

            // TOP NAV TABS
            var navDock = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var btnRefresh = UiStyles.CreateGhostButton("Recarregar", 28, UiStyles.IconRefresh);
            btnRefresh.FontSize = 11;
            btnRefresh.Visibility = isBatch ? Visibility.Collapsed : Visibility.Visible;
            DockPanel.SetDock(btnRefresh, Dock.Right);
            navDock.Children.Add(btnRefresh);

            var navBar = new Border
            {
                Background = Theme.PanelAltBrush,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(3),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            var navStack = new StackPanel { Orientation = Orientation.Horizontal };
            bool startInSettings = initialTab == "settings" || initialTab == "weather" || initialTab == "rss" || initialTab == "layout" || initialTab == "tags" || initialTab == "defaults";
            var tabSend = MakeTabRadio("AlertCenter_Tab", "Enviar Agora", !startInSettings && (initialTab == "send" || initialTab == "active"));
            var tabSched = MakeTabRadio("AlertCenter_Tab", "Agendados", initialTab == "scheduled");
            var tabTemplates = MakeTabRadio("AlertCenter_Tab", "Modelos", initialTab == "templates");
            var tabSettings = MakeTabRadio("AlertCenter_Tab", "Configurações", startInSettings);

            navStack.Children.Add(tabSend);
            if (!isBatch)
            {
                navStack.Children.Add(tabSched);
            }
            navStack.Children.Add(tabTemplates);
            navStack.Children.Add(tabSettings);
            navBar.Child = navStack;
            navDock.Children.Add(navBar);
            Grid.SetRow(navDock, 0);
            root.Children.Add(navDock);

            // CONTENT HOST
            var contentHost = new Grid();
            Grid.SetRow(contentHost, 1);
            root.Children.Add(contentHost);

            var viewSend = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0) };
            var viewSched = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0), Visibility = Visibility.Collapsed };
            var viewTemplates = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0), Visibility = Visibility.Collapsed };
            var viewSettings = new Grid { Visibility = Visibility.Collapsed };
            viewSettings.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
            viewSettings.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            viewSettings.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var settingsNavCard = UiStyles.CreateCard(new Thickness(8, 8, 8, 8), 6);
            settingsNavCard.VerticalAlignment = VerticalAlignment.Top;
            var settingsNavStack = new StackPanel();
            settingsNavStack.Children.Add(new TextBlock
            {
                Text = "CONFIGURAÇÕES",
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextMutedBrush,
                Margin = new Thickness(8, 2, 8, 8)
            });

            string initSettingsSec = initialTab == "tags" ? "tags" : (initialTab == "layout" ? "layout" : (initialTab == "rss" ? "rss" : (initialTab == "defaults" || isBatch ? "defaults" : "weather")));
            Func<string, bool, RadioButton> makeSideNav = (label, isChecked) =>
            {
                var rb = MakeTabRadio("AlertCenter_SettingsSec", label, isChecked);
                rb.HorizontalAlignment = HorizontalAlignment.Stretch;
                rb.HorizontalContentAlignment = HorizontalAlignment.Left;
                rb.Margin = new Thickness(0, 0, 0, 4);
                rb.Padding = new Thickness(10, 7, 10, 7);
                return rb;
            };
            var secWeather = makeSideNav("Clima & Cidade", initSettingsSec == "weather");
            var secRss = makeSideNav("RSS / Notícias", initSettingsSec == "rss");
            var secLayout = makeSideNav("Layout da Tela", initSettingsSec == "layout");
            var secDefaults = makeSideNav("Mensagem Padrão", initSettingsSec == "defaults");
            var secTags = makeSideNav("Tags de Avisos", initSettingsSec == "tags");
            settingsNavStack.Children.Add(secWeather);
            settingsNavStack.Children.Add(secRss);
            settingsNavStack.Children.Add(secLayout);
            settingsNavStack.Children.Add(secDefaults);
            settingsNavStack.Children.Add(secTags);
            settingsNavCard.Child = settingsNavStack;
            Grid.SetColumn(settingsNavCard, 0);
            viewSettings.Children.Add(settingsNavCard);

            var settingsRightScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0) };
            var settingsRightHost = new Grid();
            var weatherHost = new StackPanel();
            var rssHost = new StackPanel { Visibility = Visibility.Collapsed };
            var layoutHost = new StackPanel { Visibility = Visibility.Collapsed };
            var defaultsHost = new StackPanel { Visibility = Visibility.Collapsed };
            var tagsHost = new StackPanel { Visibility = Visibility.Collapsed };
            settingsRightHost.Children.Add(weatherHost);
            settingsRightHost.Children.Add(rssHost);
            settingsRightHost.Children.Add(layoutHost);
            settingsRightHost.Children.Add(defaultsHost);
            settingsRightHost.Children.Add(tagsHost);
            settingsRightScroll.Content = settingsRightHost;
            Grid.SetColumn(settingsRightScroll, 2);
            viewSettings.Children.Add(settingsRightScroll);

            contentHost.Children.Add(viewSend);
            contentHost.Children.Add(viewSched);
            contentHost.Children.Add(viewTemplates);
            contentHost.Children.Add(viewSettings);

            var activeHost = new StackPanel();

            var schedHost = new StackPanel();
            viewSched.Content = schedHost;

            var templatesHost = new StackPanel();
            viewTemplates.Content = templatesHost;

            // FOOTER
            var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var btnClose = UiStyles.CreateGhostButton("Fechar", 28);
            btnClose.MinWidth = 82;
            btnClose.IsCancel = true;
            btnClose.Click += (s, e) => dlg.Close();
            DockPanel.SetDock(btnClose, Dock.Right);
            footer.Children.Add(btnClose);

            var lblStatus = new TextBlock
            {
                Text = isBatch ? string.Format("Destino em lote: {0}", targetDescription) : "Carregando...",
                FontSize = 11,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            footer.Children.Add(lblStatus);
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);

            bool isClosed = false;
            dlg.Closed += (s, e) => { isClosed = true; };

            ScheduledAlertsResponse lastResp = new ScheduledAlertsResponse();
            string activeTagFilter = string.Empty;

            Action switchSettingsSection = () =>
            {
                weatherHost.Visibility = secWeather.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                rssHost.Visibility = secRss.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                layoutHost.Visibility = secLayout.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                defaultsHost.Visibility = secDefaults.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                tagsHost.Visibility = secTags.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            };
            secWeather.Checked += (s, e) => switchSettingsSection();
            secRss.Checked += (s, e) => switchSettingsSection();
            secLayout.Checked += (s, e) => switchSettingsSection();
            secDefaults.Checked += (s, e) => switchSettingsSection();
            secTags.Checked += (s, e) => switchSettingsSection();

            Action switchTab = () =>
            {
                viewSend.Visibility = tabSend.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                viewSched.Visibility = tabSched.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                viewTemplates.Visibility = tabTemplates.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                viewSettings.Visibility = tabSettings.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                switchSettingsSection();
            };
            tabSend.Checked += (s, e) => switchTab();
            tabSched.Checked += (s, e) => switchTab();
            tabTemplates.Checked += (s, e) => switchTab();
            tabSettings.Checked += (s, e) => switchTab();

            // =========================================================================
            // ABA 1: ENVIAR AGORA (COM MODELOS, RECENTES, PRÉVIA, QR E AGENDAR INLINE)
            // =========================================================================
            var sendCols = new Grid();
            sendCols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.18, GridUnitType.Star) });
            sendCols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            sendCols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.82, GridUnitType.Star) });

            var sendLeftCard = UiStyles.CreateCard(new Thickness(12, 10, 12, 12), 6);
            var sendLeft = new StackPanel();
            if (!canEdit)
            {
                sendLeft.IsEnabled = false;
                sendLeft.Opacity = 0.65;
            }

            sendLeft.Children.Add(MakeFieldLabel("MODELOS RÁPIDOS (1 CLIQUE)"));
            var quickTplWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            sendLeft.Children.Add(quickTplWrap);

            sendLeft.Children.Add(MakeFieldLabel("TÍTULO (OPCIONAL)"));
            var txtSendTitle = new TextBox
            {
                Text = defaults.DefaultTitlePrefix ?? string.Empty,
                Height = 28,
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 0, 8)
            };
            sendLeft.Children.Add(txtSendTitle);

            sendLeft.Children.Add(MakeFieldLabel("MENSAGEM (OBRIGATÓRIA)"));
            var txtSendMsg = new TextBox
            {
                Height = 82,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalContentAlignment = VerticalAlignment.Top,
                Padding = new Thickness(8, 6, 8, 6),
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 0, 8)
            };
            sendLeft.Children.Add(txtSendMsg);

            sendLeft.Children.Add(MakeFieldLabel("MODO E SEVERIDADE"));
            var sendMsRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var radSendTicker = MakeTabRadio("Send_Mode", "Faixa Rolante", !string.Equals(defaults.DefaultMode, "fullscreen", StringComparison.OrdinalIgnoreCase));
            var radSendFs = MakeTabRadio("Send_Mode", "Tela Cheia", string.Equals(defaults.DefaultMode, "fullscreen", StringComparison.OrdinalIgnoreCase));
            var radSendInfo = MakeTabRadio("Send_Sev", "Informativo", string.IsNullOrEmpty(defaults.DefaultSeverity) || defaults.DefaultSeverity == "info");
            var radSendWarn = MakeTabRadio("Send_Sev", "Aviso", defaults.DefaultSeverity == "warning");
            var radSendCrit = MakeTabRadio("Send_Sev", "Crítico", defaults.DefaultSeverity == "critical");
            radSendFs.Margin = new Thickness(0, 0, 12, 2);
            sendMsRow.Children.Add(radSendTicker);
            sendMsRow.Children.Add(radSendFs);
            sendMsRow.Children.Add(radSendInfo);
            sendMsRow.Children.Add(radSendWarn);
            sendMsRow.Children.Add(radSendCrit);
            sendLeft.Children.Add(sendMsRow);

            sendLeft.Children.Add(MakeFieldLabel("DURAÇÃO (MINUTOS)"));
            int defMins = defaults.DefaultDurationSeconds > 0 ? Math.Max(1, defaults.DefaultDurationSeconds / 60) : 3;
            var sendDurWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var txtSendMins = new TextBox
            {
                Text = defMins.ToString(CultureInfo.InvariantCulture),
                Width = 56,
                Height = 26,
                MaxLength = 4,
                FontFamily = new FontFamily("Consolas"),
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 6, 4)
            };
            sendDurWrap.Children.Add(txtSendMins);
            int[] quickMins = new int[] { 1, 3, 5, 15, 30 };
            for (int i = 0; i < quickMins.Length; i++)
            {
                int mVal = quickMins[i];
                var chip = UiStyles.CreateGhostButton(string.Format("{0}m", mVal), 26);
                chip.FontSize = 10.5;
                chip.Padding = new Thickness(8, 0, 8, 0);
                chip.Margin = new Thickness(0, 0, 4, 4);
                chip.Click += (cs, ce) => { txtSendMins.Text = mVal.ToString(CultureInfo.InvariantCulture); };
                sendDurWrap.Children.Add(chip);
            }
            sendLeft.Children.Add(sendDurWrap);

            sendLeft.Children.Add(MakeFieldLabel("QR CODE OPCIONAL (URL)"));
            var txtSendQr = new TextBox
            {
                Height = 28,
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 0, 8)
            };
            sendLeft.Children.Add(txtSendQr);

            sendLeft.Children.Add(MakeFieldLabel("TAGS"));
            var sendSelectedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sendTagsWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            sendLeft.Children.Add(sendTagsWrap);

            var sendNewTagRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            var txtSendNewTag = new TextBox { Width = 145, Height = 25, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 6, 0) };
            var btnSendAddTag = UiStyles.CreateGhostButton("+ Nova tag", 25);
            btnSendAddTag.FontSize = 10.5;
            sendNewTagRow.Children.Add(txtSendNewTag);
            sendNewTagRow.Children.Add(btnSendAddTag);
            sendLeft.Children.Add(sendNewTagRow);

            // Toggle agendar disparo único (com calendário e relógio do app)
            var chkSendSchedule = new CheckBox
            {
                Content = "Agendar disparo único (até 14 dias)",
                Style = UiStyles.CreateNotionCheckBoxStyle(),
                FontSize = 11.5,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 2, 0, 6),
                Visibility = isBatch ? Visibility.Collapsed : Visibility.Visible
            };
            sendLeft.Children.Add(chkSendSchedule);

            DateTime inlineSchedLocal = DateTime.Now.AddMinutes(10);
            var inlineSchedBox = new Border
            {
                Background = Theme.PanelAltBrush,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 8),
                Visibility = Visibility.Collapsed
            };
            var inlineSchedDock = new DockPanel();
            var btnPickInlineDt = UiStyles.CreateGhostButton("Alterar Data / Hora", 26, UiStyles.IconClock);
            btnPickInlineDt.FontSize = 10.5;
            DockPanel.SetDock(btnPickInlineDt, Dock.Right);
            inlineSchedDock.Children.Add(btnPickInlineDt);
            var lblInlineDt = new TextBlock
            {
                Text = inlineSchedLocal.ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.InvariantCulture),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.AccentLabelBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            inlineSchedDock.Children.Add(lblInlineDt);
            inlineSchedBox.Child = inlineSchedDock;
            sendLeft.Children.Add(inlineSchedBox);

            btnPickInlineDt.Click += (s, e) =>
            {
                DateTime chosen;
                if (ThemedDateTimePicker.ShowDialog(dlg, inlineSchedLocal, DateTime.Today, DateTime.Today.AddDays(14), out chosen))
                {
                    inlineSchedLocal = chosen;
                    lblInlineDt.Text = inlineSchedLocal.ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.InvariantCulture);
                }
            };

            var lblSendError = new TextBlock
            {
                FontSize = 11,
                Foreground = Theme.DangerBrush,
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 2, 0, 6)
            };
            sendLeft.Children.Add(lblSendError);

            var btnSendSubmit = UiStyles.CreatePrimaryButton("Revisar e Enviar", 30, UiStyles.IconAlert);
            btnSendSubmit.HorizontalAlignment = HorizontalAlignment.Right;
            btnSendSubmit.MinWidth = 165;
            btnSendSubmit.IsDefault = true;
            sendLeft.Children.Add(btnSendSubmit);

            Brush submitBtnFg = Theme.EnterpriseRemoteMode
                ? Theme.AccentTextBrush
                : (Theme.IsDark ? Theme.Brush(Color.FromRgb(209, 250, 229)) : Brushes.White);

            chkSendSchedule.Checked += (s, e) =>
            {
                inlineSchedBox.Visibility = Visibility.Visible;
                UiStyles.SetButtonIconText(btnSendSubmit, UiStyles.IconClock, "Revisar e Agendar", submitBtnFg, 11, false);
            };
            chkSendSchedule.Unchecked += (s, e) =>
            {
                inlineSchedBox.Visibility = Visibility.Collapsed;
                UiStyles.SetButtonIconText(btnSendSubmit, UiStyles.IconAlert, "Revisar e Enviar", submitBtnFg, 11, false);
            };

            sendLeftCard.Child = sendLeft;
            Grid.SetColumn(sendLeftCard, 0);
            sendCols.Children.Add(sendLeftCard);

            // Coluna Direita de "Enviar Agora": Prévia + Recentes
            var sendRight = new StackPanel();
            var previewCard = UiStyles.CreateCard(new Thickness(12, 10, 12, 10), 6);
            previewCard.Margin = new Thickness(0, 0, 0, 10);
            var previewInner = new StackPanel();
            previewInner.Children.Add(UiStyles.CreateSectionHeader("PRÉVIA AO VIVO", UiStyles.IconMonitor, Theme.TextSecondaryBrush));

            var previewScreen = new Border
            {
                Background = Theme.Brush(Color.FromRgb(10, 18, 34)),
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(0, 8, 0, 0),
                Padding = new Thickness(10)
            };
            var previewRow = new DockPanel();
            var qrPreviewBox = new Border
            {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(3),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            var imgQrPreview = new Image { Width = 44, Height = 44, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(imgQrPreview, BitmapScalingMode.NearestNeighbor);
            qrPreviewBox.Child = imgQrPreview;
            DockPanel.SetDock(qrPreviewBox, Dock.Right);
            previewRow.Children.Add(qrPreviewBox);

            var previewTextStack = new StackPanel();
            var lblPreviewBadge = UiStyles.CreateBadge("INFORMATIVO", EmergencyAlertDialog.GetSeverityTint("info"), Theme.AccentLabel, 9.5, new Thickness(6, 2, 6, 2));
            lblPreviewBadge.HorizontalAlignment = HorizontalAlignment.Left;
            lblPreviewBadge.Margin = new Thickness(0, 0, 0, 5);
            previewTextStack.Children.Add(lblPreviewBadge);

            var lblPreviewTitle = new TextBlock { FontSize = 12, FontWeight = FontWeights.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
            previewTextStack.Children.Add(lblPreviewTitle);
            var lblPreviewMsg = new TextBlock { FontSize = 11.5, Foreground = Theme.Brush(Color.FromRgb(226, 232, 240)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            previewTextStack.Children.Add(lblPreviewMsg);
            previewRow.Children.Add(previewTextStack);
            previewScreen.Child = previewRow;
            previewInner.Children.Add(previewScreen);
            previewCard.Child = previewInner;
            sendRight.Children.Add(previewCard);

            var recentCard = UiStyles.CreateCard(new Thickness(12, 10, 12, 10), 6);
            var recentInner = new StackPanel();
            var recentHeader = new DockPanel();
            var btnClearRecent = UiStyles.CreateDangerButton("Limpar", 20);
            btnClearRecent.FontSize = 10;
            btnClearRecent.Padding = new Thickness(7, 0, 7, 0);
            btnClearRecent.ToolTip = "Apagar todas as mensagens enviadas recentemente";
            btnClearRecent.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(btnClearRecent, Dock.Right);
            recentHeader.Children.Add(btnClearRecent);
            recentHeader.Children.Add(UiStyles.CreateSectionHeader("ENVIADOS RECENTEMENTE", UiStyles.IconClock, Theme.TextSecondaryBrush));
            recentInner.Children.Add(recentHeader);
            var recentStack = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            recentInner.Children.Add(recentStack);
            recentCard.Child = recentInner;
            sendRight.Children.Add(recentCard);

            if (!isBatch)
            {
                var activeQueueCard = UiStyles.CreateCard(new Thickness(12, 10, 12, 10), 6);
                activeQueueCard.Margin = new Thickness(0, 10, 0, 0);
                activeQueueCard.Child = activeHost;
                sendRight.Children.Add(activeQueueCard);
            }

            Grid.SetColumn(sendRight, 2);
            sendCols.Children.Add(sendRight);
            viewSend.Content = sendCols;

            Func<string> getSendSev = () =>
            {
                if (radSendCrit.IsChecked == true) return "critical";
                if (radSendWarn.IsChecked == true) return "warning";
                return "info";
            };

            Action updateSendPreview = () =>
            {
                string sev = getSendSev();
                Color sevColor = EmergencyAlertDialog.GetSeverityColor(sev);
                Color sevTint = EmergencyAlertDialog.GetSeverityTint(sev);
                var badgeText = lblPreviewBadge.Child as TextBlock;
                if (badgeText != null)
                {
                    badgeText.Text = EmergencyAlertDialog.GetSeverityDisplayLabel(sev).ToUpperInvariant();
                    badgeText.Foreground = Theme.Brush(sevColor);
                }
                lblPreviewBadge.Background = Theme.Brush(sevTint);

                string t = txtSendTitle.Text != null ? txtSendTitle.Text.Trim() : string.Empty;
                lblPreviewTitle.Text = t;
                lblPreviewTitle.Visibility = t.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

                string m = txtSendMsg.Text != null ? txtSendMsg.Text.Trim() : string.Empty;
                lblPreviewMsg.Text = m.Length > 0 ? m : "Digite a mensagem ao lado ou escolha um modelo...";

                string qrErr;
                string qrText = txtSendQr.Text != null ? txtSendQr.Text.Trim() : string.Empty;
                if (qrText.Length > 0 && QrCodeGenerator.IsSupportedUrl(qrText, out qrErr))
                {
                    var bmp = QrCodeGenerator.CreateBitmapSource(qrText, 88);
                    imgQrPreview.Source = bmp;
                    qrPreviewBox.Visibility = bmp != null ? Visibility.Visible : Visibility.Collapsed;
                }
                else
                {
                    qrPreviewBox.Visibility = Visibility.Collapsed;
                }
            };

            Action rebuildSendTags = null;
            rebuildSendTags = () =>
            {
                sendTagsWrap.Children.Clear();
                var allTags = AlertLibraryStore.ListTags();
                if (allTags.Count == 0)
                {
                    sendTagsWrap.Children.Add(new TextBlock { Text = "Nenhuma tag cadastrada.", FontSize = 10.5, Foreground = Theme.TextMutedBrush });
                    return;
                }
                for (int i = 0; i < allTags.Count; i++)
                {
                    string t = allTags[i];
                    bool isSelected = sendSelectedTags.Contains(t);
                    var pill = isSelected
                        ? UiStyles.CreatePrimaryButton(t, 24, UiStyles.IconTag)
                        : UiStyles.CreateGhostButton(t, 24, UiStyles.IconTag);
                    pill.FontSize = 11;
                    pill.Padding = new Thickness(8, 0, 8, 0);
                    pill.Margin = new Thickness(0, 0, 6, 5);
                    pill.ToolTip = isSelected ? "Clique para remover esta tag" : "Clique para ativar esta tag";
                    string captured = t;
                    pill.Click += (s, e) =>
                    {
                        if (!sendSelectedTags.Remove(captured))
                        {
                            sendSelectedTags.Add(captured);
                        }
                        rebuildSendTags();
                    };
                    sendTagsWrap.Children.Add(pill);
                }
            };

            Action<EmergencyAlertRequest> loadIntoSendForm = req =>
            {
                if (req == null) return;
                txtSendTitle.Text = req.Title ?? string.Empty;
                txtSendMsg.Text = req.Message ?? string.Empty;
                radSendFs.IsChecked = string.Equals(req.Mode, "fullscreen", StringComparison.OrdinalIgnoreCase);
                radSendTicker.IsChecked = !radSendFs.IsChecked;
                string sev = (req.Severity ?? "info").ToLowerInvariant();
                radSendCrit.IsChecked = sev == "critical";
                radSendWarn.IsChecked = sev == "warning";
                radSendInfo.IsChecked = sev != "critical" && sev != "warning";
                if (req.DurationSeconds > 0)
                {
                    txtSendMins.Text = Math.Max(1, (int)Math.Ceiling(req.DurationSeconds / 60.0)).ToString(CultureInfo.InvariantCulture);
                }
                txtSendQr.Text = req.QrUrl ?? string.Empty;
                sendSelectedTags.Clear();
                if (req.Tags != null)
                {
                    for (int i = 0; i < req.Tags.Count; i++) sendSelectedTags.Add(req.Tags[i]);
                }
                rebuildSendTags();
                updateSendPreview();
            };

            Action rebuildQuickTemplatesAndRecent = null;
            rebuildQuickTemplatesAndRecent = () =>
            {
                quickTplWrap.Children.Clear();
                var list = AlertLibraryStore.ListTemplates();
                if (list.Count == 0)
                {
                    quickTplWrap.Children.Add(new TextBlock { Text = "Nenhum modelo salvo. Crie na aba Modelos.", FontSize = 10.5, Foreground = Theme.TextMutedBrush });
                }
                else
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var tpl = list[i];
                        var btn = UiStyles.CreateGhostButton(tpl.Name, 25);
                        btn.FontSize = 10.5;
                        btn.Padding = new Thickness(9, 0, 9, 0);
                        btn.Margin = new Thickness(0, 0, 5, 4);
                        btn.ToolTip = tpl.Message;
                        btn.Click += (s, e) =>
                        {
                            loadIntoSendForm(new EmergencyAlertRequest
                            {
                                Title = tpl.Title,
                                Message = tpl.Message,
                                Mode = tpl.Mode,
                                Severity = tpl.Severity,
                                DurationSeconds = tpl.DurationSeconds,
                                QrUrl = tpl.QrUrl,
                                Tags = tpl.Tags
                            });
                            lblStatus.Text = string.Format("Modelo \"{0}\" carregado.", tpl.Name);
                        };
                        quickTplWrap.Children.Add(btn);
                    }
                }

                recentStack.Children.Clear();
                var history = AlertLibraryStore.ListHistory();
                btnClearRecent.Visibility = history.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (history.Count == 0)
                {
                    recentStack.Children.Add(new TextBlock { Text = "Nenhum envio recente registrado.", FontSize = 11, Foreground = Theme.TextMutedBrush });
                }
                else
                {
                    int limit = Math.Min(6, history.Count);
                    for (int i = 0; i < limit; i++)
                    {
                        var h = history[i];
                        string prefix = !string.IsNullOrWhiteSpace(h.Request.Title) ? h.Request.Title + " — " : string.Empty;
                        string prev = prefix + (h.Request.Message ?? string.Empty);
                        if (prev.Length > 64) prev = prev.Substring(0, 61) + "...";

                        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
                        var actionsPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                        DockPanel.SetDock(actionsPanel, Dock.Right);

                        var btnUse = UiStyles.CreateGhostButton("Usar", 22);
                        btnUse.FontSize = 10;
                        btnUse.Padding = new Thickness(8, 0, 8, 0);
                        btnUse.Margin = new Thickness(0, 0, 4, 0);
                        btnUse.Click += (s, e) => { loadIntoSendForm(h.Request); };
                        actionsPanel.Children.Add(btnUse);

                        var btnDeleteRecent = UiStyles.CreateDangerButton(null, 22, UiStyles.IconTrash);
                        btnDeleteRecent.Width = 22;
                        btnDeleteRecent.Padding = new Thickness(0);
                        btnDeleteRecent.ToolTip = "Apagar esta mensagem recente";
                        string entryId = h.Id;
                        btnDeleteRecent.Click += (s, e) =>
                        {
                            if (AlertLibraryStore.RemoveHistoryEntry(entryId))
                            {
                                lblStatus.Text = "Mensagem recente removida.";
                                rebuildQuickTemplatesAndRecent();
                            }
                        };
                        actionsPanel.Children.Add(btnDeleteRecent);

                        row.Children.Add(actionsPanel);
                        row.Children.Add(new TextBlock
                        {
                            Text = prev,
                            FontSize = 11,
                            Foreground = Theme.TextSecondaryBrush,
                            TextTrimming = TextTrimming.CharacterEllipsis,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(0, 0, 6, 0)
                        });
                        recentStack.Children.Add(row);
                    }
                }
            };

            btnClearRecent.Click += (s, e) =>
            {
                var dr = UiStyles.ShowThemedMessage(
                    dlg,
                    "Deseja apagar todas as mensagens enviadas recentemente?",
                    "Limpar Recentes",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (dr == MessageBoxResult.Yes)
                {
                    int removed = AlertLibraryStore.ClearHistory();
                    lblStatus.Text = removed + " mensagem(ns) recente(s) removida(s).";
                    rebuildQuickTemplatesAndRecent();
                }
            };

            btnSendAddTag.Click += (s, e) =>
            {
                string t = txtSendNewTag.Text != null ? txtSendNewTag.Text.Trim() : string.Empty;
                if (t.Length == 0) return;
                AlertLibraryStore.AddTag(t);
                sendSelectedTags.Add(t);
                txtSendNewTag.Text = string.Empty;
                rebuildSendTags();
            };

            txtSendTitle.TextChanged += (s, e) => updateSendPreview();
            txtSendMsg.TextChanged += (s, e) => updateSendPreview();
            txtSendQr.TextChanged += (s, e) => updateSendPreview();
            radSendInfo.Checked += (s, e) => updateSendPreview();
            radSendWarn.Checked += (s, e) => updateSendPreview();
            radSendCrit.Checked += (s, e) => updateSendPreview();

            Action loadFromPlayerAsync = null;

            btnSendSubmit.Click += async (s, e) =>
            {
                if (!canEdit) return;
                lblSendError.Visibility = Visibility.Collapsed;

                string msg = txtSendMsg.Text != null ? txtSendMsg.Text.Trim() : string.Empty;
                if (!string.IsNullOrWhiteSpace(defaults.DefaultSignature) &&
                    msg.Length > 0 &&
                    msg.IndexOf(defaults.DefaultSignature, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    msg = msg + " — " + defaults.DefaultSignature;
                }
                if (msg.Length == 0)
                {
                    lblSendError.Text = "Digite a mensagem do informativo.";
                    lblSendError.Visibility = Visibility.Visible;
                    txtSendMsg.Focus();
                    return;
                }

                int mins;
                if (!int.TryParse((txtSendMins.Text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out mins) || mins < 1 || mins > 1440)
                {
                    lblSendError.Text = "Informe uma duração válida entre 1 e 1440 minutos.";
                    lblSendError.Visibility = Visibility.Visible;
                    txtSendMins.Focus();
                    return;
                }

                string qr = txtSendQr.Text != null ? txtSendQr.Text.Trim() : string.Empty;
                string qrErr;
                if (!QrCodeGenerator.IsSupportedUrl(qr, out qrErr))
                {
                    lblSendError.Text = qrErr;
                    lblSendError.Visibility = Visibility.Visible;
                    txtSendQr.Focus();
                    return;
                }

                DateTime? schedLocal = null;
                if (!isBatch && chkSendSchedule.IsChecked == true)
                {
                    if (inlineSchedLocal <= DateTime.Now)
                    {
                        lblSendError.Text = "Escolha uma data e horário no futuro para agendar.";
                        lblSendError.Visibility = Visibility.Visible;
                        return;
                    }
                    schedLocal = inlineSchedLocal;
                }

                string sev = getSendSev();
                var req = new EmergencyAlertRequest
                {
                    Title = txtSendTitle.Text != null ? txtSendTitle.Text.Trim() : string.Empty,
                    Message = msg,
                    Mode = radSendFs.IsChecked == true ? "fullscreen" : "ticker",
                    Severity = sev,
                    DurationSeconds = mins * 60,
                    ScheduledStartUtc = schedLocal.HasValue
                        ? schedLocal.Value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
                        : null,
                    QrUrl = qr,
                    Tags = new List<string>(sendSelectedTags),
                    Priority = sev == "critical" ? 1 : 0
                };

                if (!EmergencyAlertDialog.ShowReviewConfirmationModal(dlg, req, targetDescription, schedLocal, EmergencyAlertDialog.FormatDurationShort(req.DurationSeconds)))
                {
                    return;
                }

                if (isBatch)
                {
                    batchResult = req;
                    dlg.Close();
                    return;
                }

                btnSendSubmit.IsEnabled = false;
                lblStatus.Text = schedLocal.HasValue ? "Agendando aviso..." : "Enviando aviso...";
                string apiMsg = null;
                string apiErr = null;
                bool ok = await Task.Run(() => api.SendOrScheduleAlert(req, out apiMsg, out apiErr));
                if (isClosed) return;

                btnSendSubmit.IsEnabled = canEdit;
                if (ok)
                {
                    if (!schedLocal.HasValue)
                    {
                        AlertLibraryStore.RecordSent(req, targetDescription);
                        rebuildQuickTemplatesAndRecent();
                    }
                    string okText = !string.IsNullOrEmpty(apiMsg)
                        ? apiMsg
                        : (schedLocal.HasValue ? "Aviso agendado com sucesso." : "Aviso enviado com sucesso.");
                    lblStatus.Text = okText;
                    if (onNotify != null) onNotify(okText, false, true);
                    if (loadFromPlayerAsync != null) loadFromPlayerAsync();
                }
                else
                {
                    string failText = !string.IsNullOrEmpty(apiErr) ? apiErr : "Falha ao enviar aviso.";
                    lblSendError.Text = failText;
                    lblSendError.Visibility = Visibility.Visible;
                    lblStatus.Text = failText;
                    if (onNotify != null) onNotify(failText, true, false);
                }
            };

            // =========================================================================
            // HELPERS PARA AS OUTRAS ABAS
            // =========================================================================
            Action<EmergencyAlertRequest, bool> openScheduleEditor = (sourceAlert, isEditMode) =>
            {
                if (!canEdit || isBatch) return;
                EmergencyAlertRequest saved;
                if (ShowScheduleEditorModal(dlg, api, targetDescription, sourceAlert, isEditMode, out saved))
                {
                    if (onNotify != null)
                    {
                        onNotify(isEditMode ? "Agendamento atualizado." : "Aviso agendado com sucesso.", false, true);
                    }
                    if (loadFromPlayerAsync != null) loadFromPlayerAsync();
                }
            };

            Action renderActiveAndQueue = () =>
            {
                activeHost.Children.Clear();
                activeHost.Children.Add(UiStyles.CreateSectionHeader("ALERTA ATIVO AGORA", UiStyles.IconAlert, Theme.TextSecondaryBrush));

                if (lastResp.ActiveAlert != null)
                {
                    var act = lastResp.ActiveAlert;
                    Color sevColor = EmergencyAlertDialog.GetSeverityColor(act.Severity);
                    Color sevTint = EmergencyAlertDialog.GetSeverityTint(act.Severity);
                    var card = new Border
                    {
                        Background = Theme.Brush(sevTint),
                        BorderBrush = Theme.Brush(Color.FromArgb(145, sevColor.R, sevColor.G, sevColor.B)),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(6),
                        Padding = new Thickness(12, 10, 12, 10),
                        Margin = new Thickness(0, 8, 0, 14)
                    };
                    var st = new StackPanel();
                    var pills = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
                    pills.Children.Add(MakePill(EmergencyAlertDialog.GetSeverityDisplayLabel(act.Severity), sevTint, sevColor));
                    pills.Children.Add(MakePill(EmergencyAlertDialog.GetModeShortLabel(act.Mode), Theme.Neutral, Theme.TextSecondary));
                    pills.Children.Add(MakePill(EmergencyAlertDialog.FormatDurationShort(act.DurationSeconds), Theme.Neutral, Theme.TextSecondary));
                    if (act.Tags != null)
                    {
                        for (int i = 0; i < act.Tags.Count; i++)
                        {
                            pills.Children.Add(MakePill("#" + act.Tags[i], EmergencyAlertDialog.GetSeverityTint("info"), Theme.AccentLabel));
                        }
                    }
                    st.Children.Add(pills);

                    if (!string.IsNullOrWhiteSpace(act.Title))
                    {
                        st.Children.Add(new TextBlock { Text = act.Title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
                    }
                    st.Children.Add(new TextBlock { Text = act.Message ?? string.Empty, FontSize = 12, Foreground = Theme.TextSecondaryBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });

                    var btnClear = UiStyles.CreateDangerButton(
                        (lastResp.QueuedAlerts != null && lastResp.QueuedAlerts.Count > 0) ? "Encerrar e Avançar Fila" : "Encerrar Alerta Ativo",
                        28,
                        UiStyles.IconStop);
                    btnClear.HorizontalAlignment = HorizontalAlignment.Left;
                    btnClear.IsEnabled = canEdit;
                    btnClear.Click += async (s, e) =>
                    {
                        btnClear.IsEnabled = false;
                        string err = null;
                        bool ok = await Task.Run(() => api.ClearActiveAlert(out err));
                        if (isClosed) return;
                        if (ok)
                        {
                            if (onNotify != null) onNotify("Alerta ativo encerrado.", false, true);
                            loadFromPlayerAsync();
                        }
                        else
                        {
                            btnClear.IsEnabled = canEdit;
                            lblStatus.Text = err ?? "Falha ao encerrar alerta.";
                        }
                    };
                    st.Children.Add(btnClear);
                    card.Child = st;
                    activeHost.Children.Add(card);
                }
                else
                {
                    var empty = UiStyles.CreateCard(new Thickness(12, 10, 12, 10), 6);
                    empty.Margin = new Thickness(0, 8, 0, 14);
                    empty.Child = new TextBlock { Text = "Nenhum alerta ativo no momento.", FontSize = 12, Foreground = Theme.TextMutedBrush };
                    activeHost.Children.Add(empty);
                }

                var qList = lastResp.QueuedAlerts ?? new List<EmergencyAlertRequest>();
                activeHost.Children.Add(UiStyles.CreateSectionHeader(string.Format("FILA DE EXIBIÇÃO ({0})", qList.Count), UiStyles.IconClock, Theme.TextSecondaryBrush));
                if (qList.Count == 0)
                {
                    activeHost.Children.Add(new TextBlock { Text = "Nenhum informativo aguardando na fila.", FontSize = 11.5, Foreground = Theme.TextMutedBrush, Margin = new Thickness(2, 8, 2, 0) });
                }
                else
                {
                    for (int i = 0; i < qList.Count; i++)
                    {
                        var q = qList[i];
                        var row = UiStyles.CreateCard(new Thickness(10, 8, 10, 8), 6);
                        row.Margin = new Thickness(0, 6, 0, 0);
                        var st = new StackPanel();
                        st.Children.Add(new TextBlock
                        {
                            Text = string.Format("#{0} · {1} · {2}", i + 1, EmergencyAlertDialog.GetSeverityDisplayLabel(q.Severity), EmergencyAlertDialog.FormatDurationShort(q.DurationSeconds)),
                            FontSize = 10.5,
                            FontWeight = FontWeights.Bold,
                            Foreground = Theme.AccentLabelBrush
                        });
                        if (!string.IsNullOrWhiteSpace(q.Title))
                        {
                            st.Children.Add(new TextBlock { Text = q.Title, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary, Margin = new Thickness(0, 2, 0, 0) });
                        }
                        st.Children.Add(new TextBlock { Text = q.Message ?? string.Empty, FontSize = 11.5, Foreground = Theme.TextSecondaryBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
                        row.Child = st;
                        activeHost.Children.Add(row);
                    }
                }
            };

            Action renderScheduled = null;
            renderScheduled = () =>
            {
                schedHost.Children.Clear();
                var topBar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
                var btnNewSched = UiStyles.CreatePrimaryButton("Novo Agendamento", 28, UiStyles.IconClock);
                btnNewSched.IsEnabled = canEdit;
                btnNewSched.Click += (s, e) => openScheduleEditor(null, false);
                DockPanel.SetDock(btnNewSched, Dock.Right);
                topBar.Children.Add(btnNewSched);
                topBar.Children.Add(UiStyles.CreateSectionHeader("AVISOS AGENDADOS", UiStyles.IconClock, Theme.TextSecondaryBrush));
                schedHost.Children.Add(topBar);

                var allSched = lastResp.ScheduledAlerts ?? new List<EmergencyAlertRequest>();
                var tagSet = new List<string>(AlertLibraryStore.ListTags());
                for (int i = 0; i < allSched.Count; i++)
                {
                    if (allSched[i].Tags == null) continue;
                    for (int j = 0; j < allSched[i].Tags.Count; j++)
                    {
                        string t = allSched[i].Tags[j];
                        bool exists = false;
                        for (int k = 0; k < tagSet.Count; k++)
                        {
                            if (string.Equals(tagSet[k], t, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                        }
                        if (!exists) tagSet.Add(t);
                    }
                }

                var filterWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
                var btnAllFilter = string.IsNullOrEmpty(activeTagFilter)
                    ? UiStyles.CreatePrimaryButton("Todas (" + allSched.Count + ")", 24)
                    : UiStyles.CreateGhostButton("Todas (" + allSched.Count + ")", 24);
                btnAllFilter.FontSize = 10.5;
                btnAllFilter.Margin = new Thickness(0, 0, 6, 4);
                btnAllFilter.Click += (s, e) => { activeTagFilter = string.Empty; renderScheduled(); };
                filterWrap.Children.Add(btnAllFilter);

                for (int i = 0; i < tagSet.Count; i++)
                {
                    string tag = tagSet[i];
                    bool isSelected = string.Equals(activeTagFilter, tag, StringComparison.OrdinalIgnoreCase);
                    var btnTag = isSelected ? UiStyles.CreatePrimaryButton("#" + tag, 24) : UiStyles.CreateGhostButton("#" + tag, 24);
                    btnTag.FontSize = 10.5;
                    btnTag.Margin = new Thickness(0, 0, 6, 4);
                    btnTag.Click += (s, e) => { activeTagFilter = tag; renderScheduled(); };
                    filterWrap.Children.Add(btnTag);
                }
                schedHost.Children.Add(filterWrap);

                var filtered = new List<EmergencyAlertRequest>();
                for (int i = 0; i < allSched.Count; i++)
                {
                    var item = allSched[i];
                    if (string.IsNullOrEmpty(activeTagFilter)) { filtered.Add(item); continue; }
                    if (item.Tags != null)
                    {
                        for (int j = 0; j < item.Tags.Count; j++)
                        {
                            if (string.Equals(item.Tags[j], activeTagFilter, StringComparison.OrdinalIgnoreCase))
                            {
                                filtered.Add(item);
                                break;
                            }
                        }
                    }
                }

                if (filtered.Count == 0)
                {
                    schedHost.Children.Add(new TextBlock
                    {
                        Text = string.IsNullOrEmpty(activeTagFilter)
                            ? "Nenhum alerta agendado neste Player."
                            : string.Format("Nenhum alerta agendado com a tag #{0}.", activeTagFilter),
                        FontSize = 12,
                        Foreground = Theme.TextMutedBrush,
                        Margin = new Thickness(2, 6, 2, 0)
                    });
                    return;
                }

                for (int i = 0; i < filtered.Count; i++)
                {
                    var item = filtered[i];
                    Color sevColor = EmergencyAlertDialog.GetSeverityColor(item.Severity);
                    Color sevTint = EmergencyAlertDialog.GetSeverityTint(item.Severity);
                    var card = UiStyles.CreateCard(new Thickness(12, 10, 12, 10), 6);
                    card.Margin = new Thickness(0, 0, 0, 8);
                    var st = new StackPanel();

                    var header = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
                    var actions = new StackPanel { Orientation = Orientation.Horizontal };
                    DockPanel.SetDock(actions, Dock.Right);

                    string capturedId = item.AlertId;

                    // ANTECIPAR (ENVIAR AGORA)
                    var btnSendNow = UiStyles.CreatePrimaryButton("Enviar Agora", 24, UiStyles.IconPlay);
                    btnSendNow.FontSize = 10.5;
                    btnSendNow.Margin = new Thickness(0, 0, 5, 0);
                    btnSendNow.IsEnabled = canEdit;
                    btnSendNow.ToolTip = "Antecipar e exibir este aviso imediatamente no Player";
                    btnSendNow.Click += async (s, e) =>
                    {
                        var immediateReq = new EmergencyAlertRequest
                        {
                            Title = item.Title,
                            Message = item.Message,
                            Mode = item.Mode,
                            Severity = item.Severity,
                            DurationSeconds = item.DurationSeconds,
                            ScheduledStartUtc = null,
                            Tags = item.Tags != null ? new List<string>(item.Tags) : new List<string>(),
                            QrUrl = item.QrUrl ?? string.Empty,
                            Priority = item.Priority
                        };

                        bool removeOriginal;
                        if (!EmergencyAlertDialog.ShowReviewConfirmationModal(
                            dlg,
                            immediateReq,
                            targetDescription,
                            null,
                            EmergencyAlertDialog.FormatDurationShort(immediateReq.DurationSeconds),
                            true,
                            out removeOriginal))
                        {
                            return;
                        }

                        btnSendNow.IsEnabled = false;
                        string apiMsg = null;
                        string apiErr = null;
                        bool sendOk = await Task.Run(() => api.SendOrScheduleAlert(immediateReq, out apiMsg, out apiErr));
                        if (isClosed) return;

                        if (sendOk)
                        {
                            AlertLibraryStore.RecordSent(immediateReq, targetDescription);
                            rebuildQuickTemplatesAndRecent();

                            if (removeOriginal && !string.IsNullOrEmpty(capturedId))
                            {
                                string cancelErr = null;
                                await Task.Run(() => api.CancelScheduledAlert(capturedId, out cancelErr));
                            }
                            if (onNotify != null)
                            {
                                onNotify(removeOriginal ? "Aviso enviado agora e agendamento removido." : "Aviso enviado agora (agendamento mantido).", false, true);
                            }
                            loadFromPlayerAsync();
                        }
                        else
                        {
                            btnSendNow.IsEnabled = canEdit;
                            lblStatus.Text = apiErr ?? "Falha ao antecipar aviso.";
                        }
                    };
                    actions.Children.Add(btnSendNow);

                    bool isSchedEnabled = item.Enabled;
                    var btnToggleEnabled = isSchedEnabled
                        ? UiStyles.CreateGhostButton("Desativar", 24)
                        : UiStyles.CreatePrimaryButton("Ativar", 24);
                    btnToggleEnabled.FontSize = 10.5;
                    btnToggleEnabled.Margin = new Thickness(0, 0, 5, 0);
                    btnToggleEnabled.IsEnabled = canEdit;
                    btnToggleEnabled.ToolTip = isSchedEnabled
                        ? "Pausar este agendamento (não será disparado no horário)"
                        : "Reativar este agendamento para disparar no horário";
                    btnToggleEnabled.Click += async (s, e) =>
                    {
                        btnToggleEnabled.IsEnabled = false;
                        var updated = new EmergencyAlertRequest
                        {
                            AlertId = item.AlertId,
                            Title = item.Title,
                            Message = item.Message,
                            Mode = item.Mode,
                            Severity = item.Severity,
                            DurationSeconds = item.DurationSeconds,
                            ScheduledStartUtc = item.ScheduledStartUtc,
                            Tags = item.Tags != null ? new List<string>(item.Tags) : new List<string>(),
                            QrUrl = item.QrUrl ?? string.Empty,
                            Priority = item.Priority,
                            Enabled = !isSchedEnabled
                        };
                        string tMsg = null;
                        string tErr = null;
                        bool tOk = await Task.Run(() => api.SendOrScheduleAlert(updated, out tMsg, out tErr));
                        if (isClosed) return;
                        if (tOk)
                        {
                            if (onNotify != null)
                            {
                                onNotify(updated.Enabled ? "Agendamento ativado." : "Agendamento desativado.", false, true);
                            }
                            loadFromPlayerAsync();
                        }
                        else
                        {
                            btnToggleEnabled.IsEnabled = canEdit;
                            lblStatus.Text = tErr ?? "Falha ao alterar estado do agendamento.";
                        }
                    };
                    actions.Children.Add(btnToggleEnabled);

                    var btnEdit = UiStyles.CreateGhostButton("Editar", 24);
                    btnEdit.FontSize = 10.5;
                    btnEdit.Margin = new Thickness(0, 0, 5, 0);
                    btnEdit.IsEnabled = canEdit;
                    btnEdit.Click += (s, e) => openScheduleEditor(item, true);
                    actions.Children.Add(btnEdit);

                    var btnDup = UiStyles.CreateGhostButton("Duplicar", 24);
                    btnDup.FontSize = 10.5;
                    btnDup.Margin = new Thickness(0, 0, 5, 0);
                    btnDup.IsEnabled = canEdit;
                    btnDup.Click += (s, e) => openScheduleEditor(item, false);
                    actions.Children.Add(btnDup);

                    var btnCancel = UiStyles.CreateDangerButton("Cancelar", 24, UiStyles.IconClose);
                    btnCancel.FontSize = 10.5;
                    btnCancel.IsEnabled = canEdit && !string.IsNullOrEmpty(capturedId);
                    btnCancel.Click += async (s, e) =>
                    {
                        btnCancel.IsEnabled = false;
                        string err = null;
                        bool ok = await Task.Run(() => api.CancelScheduledAlert(capturedId, out err));
                        if (isClosed) return;
                        if (ok)
                        {
                            if (onNotify != null) onNotify("Agendamento cancelado.", false, true);
                            loadFromPlayerAsync();
                        }
                        else
                        {
                            btnCancel.IsEnabled = canEdit;
                            lblStatus.Text = err ?? "Falha ao cancelar agendamento.";
                        }
                    };
                    actions.Children.Add(btnCancel);
                    header.Children.Add(actions);

                    header.Children.Add(new TextBlock
                    {
                        Text = EmergencyAlertDialog.FormatScheduledUtcAsLocal(item.ScheduledStartUtc),
                        FontSize = 12,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Theme.AccentLabelBrush,
                        VerticalAlignment = VerticalAlignment.Center
                    });
                    st.Children.Add(header);

                    var pills = new WrapPanel { Margin = new Thickness(0, 0, 0, 5) };
                    if (!item.Enabled)
                    {
                        pills.Children.Add(MakePill("PAUSADO", Theme.DangerTint, Theme.Danger));
                    }
                    pills.Children.Add(MakePill(EmergencyAlertDialog.GetSeverityDisplayLabel(item.Severity), sevTint, sevColor));
                    pills.Children.Add(MakePill(EmergencyAlertDialog.GetModeShortLabel(item.Mode), Theme.Neutral, Theme.TextSecondary));
                    pills.Children.Add(MakePill(EmergencyAlertDialog.FormatDurationShort(item.DurationSeconds), Theme.Neutral, Theme.TextSecondary));
                    if (!string.IsNullOrWhiteSpace(item.QrUrl))
                    {
                        pills.Children.Add(MakePill("QR Code", Theme.Neutral, Theme.TextSecondary));
                    }
                    if (item.Tags != null)
                    {
                        for (int t = 0; t < item.Tags.Count; t++)
                        {
                            pills.Children.Add(MakePill("#" + item.Tags[t], EmergencyAlertDialog.GetSeverityTint("info"), Theme.AccentLabel));
                        }
                    }
                    st.Children.Add(pills);

                    if (!string.IsNullOrWhiteSpace(item.Title))
                    {
                        st.Children.Add(new TextBlock { Text = item.Title, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary });
                    }
                    st.Children.Add(new TextBlock { Text = item.Message ?? string.Empty, FontSize = 11.5, Foreground = Theme.TextSecondaryBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });

                    card.Opacity = item.Enabled ? 1.0 : 0.7;
                    card.Child = st;
                    schedHost.Children.Add(card);
                }
            };

            Action renderTemplates = null;
            renderTemplates = () =>
            {
                templatesHost.Children.Clear();
                var topBar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
                var btnNewTpl = UiStyles.CreatePrimaryButton("Novo Modelo", 28, UiStyles.IconAlert);
                btnNewTpl.Click += (s, e) =>
                {
                    if (ShowTemplateEditorModal(dlg, null))
                    {
                        renderTemplates();
                        rebuildQuickTemplatesAndRecent();
                    }
                };
                DockPanel.SetDock(btnNewTpl, Dock.Right);
                topBar.Children.Add(btnNewTpl);
                topBar.Children.Add(UiStyles.CreateSectionHeader("MODELOS SALVOS (REAPROVEITAMENTO EM 1 CLIQUE)", UiStyles.IconAlert, Theme.TextSecondaryBrush));
                templatesHost.Children.Add(topBar);

                var list = AlertLibraryStore.ListTemplates();
                if (list.Count == 0)
                {
                    templatesHost.Children.Add(new TextBlock
                    {
                        Text = "Nenhum modelo salvo ainda. Clique em \"Novo Modelo\" para salvar uma mensagem reutilizável.",
                        FontSize = 12,
                        Foreground = Theme.TextMutedBrush
                    });
                    return;
                }

                for (int i = 0; i < list.Count; i++)
                {
                    var tpl = list[i];
                    var card = UiStyles.CreateCard(new Thickness(12, 10, 12, 10), 6);
                    card.Margin = new Thickness(0, 0, 0, 8);
                    var st = new StackPanel();

                    var hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                    var btns = new StackPanel { Orientation = Orientation.Horizontal };
                    DockPanel.SetDock(btns, Dock.Right);

                    var btnUseTpl = UiStyles.CreatePrimaryButton("Usar em Enviar Agora", 24);
                    btnUseTpl.FontSize = 10.5;
                    btnUseTpl.Margin = new Thickness(0, 0, 6, 0);
                    btnUseTpl.Click += (s, e) =>
                    {
                        loadIntoSendForm(new EmergencyAlertRequest
                        {
                            Title = tpl.Title,
                            Message = tpl.Message,
                            Mode = tpl.Mode,
                            Severity = tpl.Severity,
                            DurationSeconds = tpl.DurationSeconds,
                            QrUrl = tpl.QrUrl,
                            Tags = tpl.Tags
                        });
                        tabSend.IsChecked = true;
                    };
                    btns.Children.Add(btnUseTpl);

                    var btnEdit = UiStyles.CreateGhostButton("Editar", 24);
                    btnEdit.FontSize = 10.5;
                    btnEdit.Margin = new Thickness(0, 0, 6, 0);
                    btnEdit.Click += (s, e) =>
                    {
                        if (ShowTemplateEditorModal(dlg, tpl))
                        {
                            renderTemplates();
                            rebuildQuickTemplatesAndRecent();
                        }
                    };
                    btns.Children.Add(btnEdit);

                    string tplId = tpl.Id;
                    var btnDel = UiStyles.CreateDangerButton("Excluir", 24, UiStyles.IconClose);
                    btnDel.FontSize = 10.5;
                    btnDel.Click += (s, e) =>
                    {
                        AlertLibraryStore.RemoveTemplate(tplId);
                        renderTemplates();
                        rebuildQuickTemplatesAndRecent();
                    };
                    btns.Children.Add(btnDel);
                    hdr.Children.Add(btns);

                    hdr.Children.Add(new TextBlock { Text = tpl.Name, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary, VerticalAlignment = VerticalAlignment.Center });
                    st.Children.Add(hdr);

                    var pills = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
                    pills.Children.Add(MakePill(EmergencyAlertDialog.GetSeverityDisplayLabel(tpl.Severity), EmergencyAlertDialog.GetSeverityTint(tpl.Severity), EmergencyAlertDialog.GetSeverityColor(tpl.Severity)));
                    pills.Children.Add(MakePill(EmergencyAlertDialog.GetModeShortLabel(tpl.Mode), Theme.Neutral, Theme.TextSecondary));
                    pills.Children.Add(MakePill(EmergencyAlertDialog.FormatDurationShort(tpl.DurationSeconds), Theme.Neutral, Theme.TextSecondary));
                    st.Children.Add(pills);

                    if (!string.IsNullOrWhiteSpace(tpl.Title))
                    {
                        st.Children.Add(new TextBlock { Text = tpl.Title, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary });
                    }
                    st.Children.Add(new TextBlock { Text = tpl.Message ?? string.Empty, FontSize = 11.5, Foreground = Theme.TextSecondaryBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });

                    card.Child = st;
                    templatesHost.Children.Add(card);
                }
            };

            Action renderTags = null;
            renderTags = () =>
            {
                tagsHost.Children.Clear();
                tagsHost.Children.Add(UiStyles.CreateSectionHeader("GERENCIAR TAGS", UiStyles.IconTag, Theme.TextSecondaryBrush));

                var addRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 12) };
                var txtTag = new TextBox { Width = 220, Height = 28, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 8, 0) };
                var btnAdd = UiStyles.CreatePrimaryButton("Adicionar Tag", 28);
                btnAdd.Click += (s, e) =>
                {
                    string v = txtTag.Text != null ? txtTag.Text.Trim() : string.Empty;
                    if (v.Length == 0) return;
                    AlertLibraryStore.AddTag(v);
                    txtTag.Text = string.Empty;
                    renderTags();
                    renderScheduled();
                    rebuildSendTags();
                };
                addRow.Children.Add(txtTag);
                addRow.Children.Add(btnAdd);
                tagsHost.Children.Add(addRow);

                var tags = AlertLibraryStore.ListTags();
                if (tags.Count == 0)
                {
                    tagsHost.Children.Add(new TextBlock { Text = "Nenhuma tag cadastrada ainda.", FontSize = 12, Foreground = Theme.TextMutedBrush });
                    return;
                }

                for (int i = 0; i < tags.Count; i++)
                {
                    string tag = tags[i];
                    var rowCard = UiStyles.CreateCard(new Thickness(10, 8, 10, 8), 6);
                    rowCard.Margin = new Thickness(0, 0, 0, 6);
                    var dock = new DockPanel();
                    var btns = new StackPanel { Orientation = Orientation.Horizontal };
                    DockPanel.SetDock(btns, Dock.Right);

                    var txtRename = new TextBox { Width = 150, Height = 24, Text = tag, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 6, 0) };
                    var btnRename = UiStyles.CreateGhostButton("Renomear", 24);
                    btnRename.FontSize = 10.5;
                    btnRename.Margin = new Thickness(0, 0, 6, 0);
                    btnRename.Click += (s, e) =>
                    {
                        string next = txtRename.Text != null ? txtRename.Text.Trim() : string.Empty;
                        if (next.Length > 0 && AlertLibraryStore.RenameTag(tag, next))
                        {
                            renderTags();
                            renderTemplates();
                            renderScheduled();
                            rebuildSendTags();
                        }
                    };
                    var btnDel = UiStyles.CreateDangerButton("Excluir", 24, UiStyles.IconClose);
                    btnDel.FontSize = 10.5;
                    btnDel.Click += (s, e) =>
                    {
                        AlertLibraryStore.RemoveTag(tag);
                        if (string.Equals(activeTagFilter, tag, StringComparison.OrdinalIgnoreCase)) activeTagFilter = string.Empty;
                        renderTags();
                        renderTemplates();
                        renderScheduled();
                        rebuildSendTags();
                    };

                    btns.Children.Add(txtRename);
                    btns.Children.Add(btnRename);
                    btns.Children.Add(btnDel);
                    dock.Children.Add(btns);
                    dock.Children.Add(new TextBlock { Text = "#" + tag, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.AccentLabelBrush, VerticalAlignment = VerticalAlignment.Center });
                    rowCard.Child = dock;
                    tagsHost.Children.Add(rowCard);
                }
            };

            Action renderDefaults = () =>
            {
                defaultsHost.Children.Clear();
                var cur = AlertLibraryStore.GetDefaults();
                var card = UiStyles.CreateCard(new Thickness(14, 12, 14, 12), 6);
                var st = new StackPanel();
                st.Children.Add(UiStyles.CreateSectionHeader("CONTROLE DE MENSAGEM PADRÃO (PREENCHIMENTO INICIAL)", UiStyles.IconSettings, Theme.TextSecondaryBrush));
                st.Children.Add(new TextBlock
                {
                    Text = "Define os valores iniciais carregados automaticamente ao abrir a aba Enviar Agora.",
                    FontSize = 11.5,
                    Foreground = Theme.TextSecondaryBrush,
                    Margin = new Thickness(0, 6, 0, 12)
                });

                st.Children.Add(MakeFieldLabel("MODO PADRÃO"));
                var modeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
                var radT = MakeTabRadio("Def_Mode", "Faixa Rolante", !string.Equals(cur.DefaultMode, "fullscreen", StringComparison.OrdinalIgnoreCase));
                var radF = MakeTabRadio("Def_Mode", "Tela Cheia", string.Equals(cur.DefaultMode, "fullscreen", StringComparison.OrdinalIgnoreCase));
                modeRow.Children.Add(radT);
                modeRow.Children.Add(radF);
                st.Children.Add(modeRow);

                st.Children.Add(MakeFieldLabel("SEVERIDADE PADRÃO"));
                var sevRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
                var radI = MakeTabRadio("Def_Sev", "Informativo", cur.DefaultSeverity == "info");
                var radW = MakeTabRadio("Def_Sev", "Aviso", cur.DefaultSeverity == "warning");
                var radC = MakeTabRadio("Def_Sev", "Crítico", cur.DefaultSeverity == "critical");
                sevRow.Children.Add(radI);
                sevRow.Children.Add(radW);
                sevRow.Children.Add(radC);
                st.Children.Add(sevRow);

                st.Children.Add(MakeFieldLabel("DURAÇÃO PADRÃO (MINUTOS)"));
                var txtDur = new TextBox
                {
                    Width = 90,
                    Height = 28,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Text = Math.Max(1, cur.DefaultDurationSeconds / 60).ToString(CultureInfo.InvariantCulture),
                    Style = UiStyles.CreateModernTextBoxStyle(),
                    Margin = new Thickness(0, 0, 0, 10)
                };
                st.Children.Add(txtDur);

                st.Children.Add(MakeFieldLabel("TÍTULO INICIAL / PREFIXO PADRÃO (OPCIONAL)"));
                var txtPrefix = new TextBox { Height = 28, Text = cur.DefaultTitlePrefix ?? string.Empty, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 10) };
                st.Children.Add(txtPrefix);

                st.Children.Add(MakeFieldLabel("ASSINATURA PADRÃO AO FINAL DA MENSAGEM (OPCIONAL)"));
                var txtSig = new TextBox { Height = 28, Text = cur.DefaultSignature ?? string.Empty, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 12) };
                st.Children.Add(txtSig);

                var btnSaveDef = UiStyles.CreatePrimaryButton("Salvar Padrão", 30, UiStyles.IconCheck);
                btnSaveDef.HorizontalAlignment = HorizontalAlignment.Left;
                btnSaveDef.Click += (s, e) =>
                {
                    int mins;
                    if (!int.TryParse((txtDur.Text ?? string.Empty).Trim(), out mins) || mins < 1) mins = 3;
                    string sev = radC.IsChecked == true ? "critical" : (radW.IsChecked == true ? "warning" : "info");
                    AlertLibraryStore.SaveDefaults(new DefaultAlertSettings
                    {
                        DefaultMode = radF.IsChecked == true ? "fullscreen" : "ticker",
                        DefaultSeverity = sev,
                        DefaultDurationSeconds = mins * 60,
                        DefaultTitlePrefix = txtPrefix.Text ?? string.Empty,
                        DefaultSignature = txtSig.Text ?? string.Empty
                    });
                    defaults = AlertLibraryStore.GetDefaults();
                    lblStatus.Text = "Configuração padrão salva com sucesso.";
                    if (onNotify != null) onNotify("Mensagem padrão atualizada.", false, true);
                };
                st.Children.Add(btnSaveDef);

                card.Child = st;
                defaultsHost.Children.Add(card);
            };

            Action renderWeatherSettings = () =>
            {
                weatherHost.Children.Clear();
                var wCard = UiStyles.CreateCard(new Thickness(14, 12, 14, 12), 6);
                var wStack = new StackPanel();
                wStack.Children.Add(UiStyles.CreateSectionHeader("CLIMA & CIDADE NA FAIXA DE INFORMAÇÕES", UiStyles.IconMonitor, Theme.TextSecondaryBrush));
                wStack.Children.Add(new TextBlock
                {
                    Text = "Integra com Open-Meteo para exibir ícone dinâmico e temperatura ao lado da hora/data na faixa Mix C. A cidade escolhida também é vinculada às tags do player (até 5 tags).",
                    FontSize = 11.5,
                    Foreground = Theme.TextSecondaryBrush,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 6, 0, 12)
                });

                if (isBatch || api == null)
                {
                    wStack.Children.Add(new TextBlock
                    {
                        Text = "Abra a Central de Avisos conectada a um Player específico para configurar o clima e a cidade dele.",
                        FontSize = 12,
                        Foreground = Theme.TextMutedBrush,
                        TextWrapping = TextWrapping.Wrap
                    });
                    wCard.Child = wStack;
                    weatherHost.Children.Add(wCard);
                    return;
                }

                var chkWEnabled = new CheckBox
                {
                    Content = "Exibir clima e temperatura na faixa de informações",
                    IsChecked = true,
                    Style = UiStyles.CreateNotionCheckBoxStyle(),
                    Margin = new Thickness(0, 0, 0, 6)
                };
                wStack.Children.Add(chkWEnabled);

                var chkWCity = new CheckBox
                {
                    Content = "Exibir nome curto da cidade ao lado da temperatura",
                    IsChecked = false,
                    Style = UiStyles.CreateNotionCheckBoxStyle(),
                    Margin = new Thickness(0, 0, 0, 12)
                };
                wStack.Children.Add(chkWCity);

                wStack.Children.Add(MakeFieldLabel("ORIGEM DA LOCALIZAÇÃO"));
                var locRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
                var radLocManual = MakeTabRadio("Weather_Loc", "Cidade (Tag do Player)", true);
                var radLocIp = MakeTabRadio("Weather_Loc", "Automático por IP", false);
                locRow.Children.Add(radLocManual);
                locRow.Children.Add(radLocIp);
                wStack.Children.Add(locRow);

                wStack.Children.Add(MakeFieldLabel("CIDADE (DIGITE PARA BUSCAR)"));
                string initialCity = activeEntry != null ? (activeEntry.CityName ?? string.Empty).Trim() : string.Empty;
                string selectedCityName = initialCity;
                bool suppressCitySearch = false;
                int citySearchGen = 0;

                var txtWCity = new TextBox
                {
                    Height = 30,
                    Text = initialCity,
                    Style = UiStyles.CreateModernTextBoxStyle(),
                    Margin = new Thickness(0, 0, 0, 4)
                };
                wStack.Children.Add(txtWCity);

                var lblCityHint = new TextBlock
                {
                    Text = string.IsNullOrEmpty(initialCity)
                        ? "Digite pelo menos 2 letras para buscar cidades (ex.: Curitiba, São Paulo, Recife)."
                        : string.Format("Cidade atual vinculada: {0}", initialCity),
                    FontSize = 10.5,
                    Foreground = string.IsNullOrEmpty(initialCity) ? Theme.TextMutedBrush : Theme.AccentLabelBrush,
                    Margin = new Thickness(0, 0, 0, 4)
                };
                wStack.Children.Add(lblCityHint);

                var citySuggestionsBorder = new Border
                {
                    Background = Theme.PanelAltBrush,
                    BorderBrush = Theme.BorderBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(4),
                    Margin = new Thickness(0, 0, 0, 10),
                    Visibility = Visibility.Collapsed
                };
                var citySuggestionsHost = new StackPanel();
                citySuggestionsBorder.Child = citySuggestionsHost;
                wStack.Children.Add(citySuggestionsBorder);

                var cityDebounce = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(350)
                };
                cityDebounce.Tick += (ts, te) =>
                {
                    cityDebounce.Stop();
                    string q = (txtWCity.Text ?? string.Empty).Trim();
                    if (q.Length < 2)
                    {
                        citySuggestionsBorder.Visibility = Visibility.Collapsed;
                        return;
                    }
                    int gen = ++citySearchGen;
                    lblCityHint.Text = "Buscando cidades...";
                    lblCityHint.Foreground = Theme.TextMutedBrush;
                    Task.Run(() =>
                    {
                        var found = CityGeocodingService.SearchCities(q, 6);
                        dlg.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (isClosed || gen != citySearchGen) return;
                            citySuggestionsHost.Children.Clear();
                            if (found == null || found.Count == 0)
                            {
                                citySuggestionsBorder.Visibility = Visibility.Collapsed;
                                lblCityHint.Text = "Nenhuma cidade encontrada para \"" + q + "\".";
                                lblCityHint.Foreground = Theme.TextMutedBrush;
                                return;
                            }
                            for (int i = 0; i < found.Count; i++)
                            {
                                var item = found[i];
                                var btnItem = UiStyles.CreateGhostButton(item.DisplayLabel, 26, UiStyles.IconTag);
                                btnItem.HorizontalAlignment = HorizontalAlignment.Stretch;
                                btnItem.HorizontalContentAlignment = HorizontalAlignment.Left;
                                btnItem.FontSize = 11.5;
                                btnItem.Margin = new Thickness(0, 0, 0, 2);
                                btnItem.Click += (isnd, ie) =>
                                {
                                    suppressCitySearch = true;
                                    try
                                    {
                                        txtWCity.Text = item.Name;
                                        txtWCity.CaretIndex = txtWCity.Text.Length;
                                        selectedCityName = item.Name;
                                        radLocManual.IsChecked = true;
                                        citySuggestionsBorder.Visibility = Visibility.Collapsed;
                                        lblCityHint.Text = string.Format("Cidade selecionada: {0} — será vinculada às tags do player.", item.DisplayLabel);
                                        lblCityHint.Foreground = Theme.SuccessBrush;
                                    }
                                    finally
                                    {
                                        suppressCitySearch = false;
                                    }
                                };
                                citySuggestionsHost.Children.Add(btnItem);
                            }
                            citySuggestionsBorder.Visibility = Visibility.Visible;
                            lblCityHint.Text = "Selecione a cidade na lista acima.";
                            lblCityHint.Foreground = Theme.TextSecondaryBrush;
                        }));
                    });
                };

                txtWCity.TextChanged += (ts, te) =>
                {
                    if (suppressCitySearch) return;
                    selectedCityName = (txtWCity.Text ?? string.Empty).Trim();
                    cityDebounce.Stop();
                    if (selectedCityName.Length >= 2)
                    {
                        cityDebounce.Start();
                    }
                    else
                    {
                        citySuggestionsBorder.Visibility = Visibility.Collapsed;
                    }
                };

                radLocIp.Checked += (ls, le) =>
                {
                    txtWCity.IsEnabled = false;
                    citySuggestionsBorder.Visibility = Visibility.Collapsed;
                };
                radLocManual.Checked += (ls, le) =>
                {
                    txtWCity.IsEnabled = true;
                };

                wStack.Children.Add(MakeFieldLabel("INTERVALO DE ATUALIZAÇÃO"));
                var intRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
                var rad15 = MakeTabRadio("Weather_Int", "15 min", false);
                var rad30 = MakeTabRadio("Weather_Int", "30 min", true);
                var rad60 = MakeTabRadio("Weather_Int", "1h", false);
                var rad120 = MakeTabRadio("Weather_Int", "2h", false);
                var rad180 = MakeTabRadio("Weather_Int", "3h", false);
                intRow.Children.Add(rad15);
                intRow.Children.Add(rad30);
                intRow.Children.Add(rad60);
                intRow.Children.Add(rad120);
                intRow.Children.Add(rad180);
                wStack.Children.Add(intRow);

                wStack.Children.Add(MakeFieldLabel("VELOCIDADE DA FAIXA ROLANTE"));
                var spdRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
                var radSpdSlow = MakeTabRadio("Ticker_Spd", "Lenta", false);
                var radSpdNormal = MakeTabRadio("Ticker_Spd", "Normal", true);
                var radSpdFast = MakeTabRadio("Ticker_Spd", "Rápida", false);
                spdRow.Children.Add(radSpdSlow);
                spdRow.Children.Add(radSpdNormal);
                spdRow.Children.Add(radSpdFast);
                wStack.Children.Add(spdRow);

                var btnSaveWeather = UiStyles.CreatePrimaryButton("Salvar Clima e Faixa", 30, UiStyles.IconCheck);
                btnSaveWeather.HorizontalAlignment = HorizontalAlignment.Left;
                btnSaveWeather.IsEnabled = canEdit;
                btnSaveWeather.Click += async (ws, we) =>
                {
                    btnSaveWeather.IsEnabled = false;
                    string cityToSave = !string.IsNullOrWhiteSpace(selectedCityName)
                        ? selectedCityName.Trim()
                        : (txtWCity.Text ?? string.Empty).Trim();
                    bool isManual = radLocManual.IsChecked == true;
                    var wReq = new WeatherConfigRequest
                    {
                        WeatherEnabled = chkWEnabled.IsChecked == true,
                        WeatherShowCity = chkWCity.IsChecked == true,
                        WeatherMode = isManual ? "manual" : "ip",
                        WeatherCity = cityToSave,
                        WeatherRefreshMinutes = rad15.IsChecked == true ? 15 : (rad60.IsChecked == true ? 60 : (rad120.IsChecked == true ? 120 : (rad180.IsChecked == true ? 180 : 30))),
                        TickerSpeed = radSpdSlow.IsChecked == true ? "slow" : (radSpdFast.IsChecked == true ? "fast" : "normal")
                    };
                    string wErr = null;
                    bool wOk = await Task.Run(() => api.SetWeatherConfig(wReq, out wErr));
                    if (isClosed) return;
                    btnSaveWeather.IsEnabled = canEdit;
                    if (wOk)
                    {
                        if (isManual && !string.IsNullOrEmpty(cityToSave) && clientConfig != null && activeEntry != null)
                        {
                            int port = activeEntry.HttpPort > 0 ? activeEntry.HttpPort : AppInfo.DefaultHttpPort;
                            clientConfig.SetTotemCityTag(activeEntry.TotemId, activeEntry.LastKnownIp, port, cityToSave);
                            if (onPlayerTagsChanged != null) onPlayerTagsChanged();
                            lblCityHint.Text = string.Format("Cidade salva e adicionada como tag do player: {0}", cityToSave);
                            lblCityHint.Foreground = Theme.SuccessBrush;
                        }
                        lblStatus.Text = "Configuração de clima e cidade salva no Player.";
                        if (onNotify != null) onNotify("Clima e cidade atualizados.", false, true);
                    }
                    else
                    {
                        lblStatus.Text = wErr ?? "Falha ao salvar configuração de clima.";
                    }
                };
                wStack.Children.Add(btnSaveWeather);

                wCard.Child = wStack;
                weatherHost.Children.Add(wCard);

                Task.Run(() =>
                {
                    TotemConfigResponse cfg;
                    string gErr;
                    if (api.GetTotemConfig(out cfg, out gErr) && cfg != null)
                    {
                        dlg.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (isClosed) return;
                            suppressCitySearch = true;
                            try
                            {
                                chkWEnabled.IsChecked = cfg.WeatherEnabled;
                                chkWCity.IsChecked = cfg.WeatherShowCity;
                                bool isManual = string.Equals(cfg.WeatherMode, "manual", StringComparison.OrdinalIgnoreCase);
                                radLocManual.IsChecked = isManual;
                                radLocIp.IsChecked = !isManual;
                                txtWCity.IsEnabled = isManual;
                                string resolvedCity = !string.IsNullOrWhiteSpace(cfg.WeatherCity)
                                    ? cfg.WeatherCity.Trim()
                                    : initialCity;
                                txtWCity.Text = resolvedCity;
                                selectedCityName = resolvedCity;
                                if (!string.IsNullOrEmpty(resolvedCity))
                                {
                                    lblCityHint.Text = string.Format("Cidade atual vinculada: {0}", resolvedCity);
                                    lblCityHint.Foreground = Theme.AccentLabelBrush;
                                }
                                int rMin = cfg.WeatherRefreshMinutes;
                                rad15.IsChecked = rMin <= 15;
                                rad30.IsChecked = rMin > 15 && rMin < 60;
                                rad60.IsChecked = rMin >= 60 && rMin < 120;
                                rad120.IsChecked = rMin >= 120 && rMin < 180;
                                rad180.IsChecked = rMin >= 180;
                                string spdVal = (cfg.TickerSpeed ?? "normal").Trim().ToLowerInvariant();
                                radSpdSlow.IsChecked = spdVal == "slow";
                                radSpdFast.IsChecked = spdVal == "fast";
                                radSpdNormal.IsChecked = spdVal != "slow" && spdVal != "fast";
                            }
                            finally
                            {
                                suppressCitySearch = false;
                            }
                        }));
                    }
                });
            };

            Action renderRssSettings = () =>
            {
                rssHost.Children.Clear();
                var rCard = UiStyles.CreateCard(new Thickness(14, 12, 14, 12), 6);
                var rStack = new StackPanel();
                rStack.Children.Add(UiStyles.CreateSectionHeader("RSS / NOTÍCIAS NA FAIXA DE INFORMAÇÕES", UiStyles.IconMonitor, Theme.TextSecondaryBrush));
                rStack.Children.Add(new TextBlock
                {
                    Text = "Exibe manchetes RSS/Atom de forma independente na faixa Mix C (selo verde-petróleo). Sem avisos ativos, as notícias rodam continuamente; avisos urgentes interrompem na hora; informativos e alertas intercalam na proporção abaixo.",
                    FontSize = 11.5,
                    Foreground = Theme.TextSecondaryBrush,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 6, 0, 12)
                });

                if (isBatch || api == null)
                {
                    rStack.Children.Add(new TextBlock
                    {
                        Text = "Abra a Central de Avisos conectada a um Player específico para configurar os feeds RSS dele.",
                        FontSize = 12,
                        Foreground = Theme.TextMutedBrush,
                        TextWrapping = TextWrapping.Wrap
                    });
                    rCard.Child = rStack;
                    rssHost.Children.Add(rCard);
                    return;
                }

                var chkRssEnabled = new CheckBox
                {
                    Content = "Ativar notícias RSS contínuas na faixa de informações",
                    IsChecked = false,
                    Style = UiStyles.CreateNotionCheckBoxStyle(),
                    Margin = new Thickness(0, 0, 0, 12)
                };
                rStack.Children.Add(chkRssEnabled);

                rStack.Children.Add(MakeFieldLabel("INTERVALO DE ATUALIZAÇÃO"));
                var rIntRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
                var radRss15 = MakeTabRadio("Rss_Interval", "15 min", false);
                var radRss30 = MakeTabRadio("Rss_Interval", "30 min", true);
                var radRss60 = MakeTabRadio("Rss_Interval", "60 min", false);
                rIntRow.Children.Add(radRss15);
                rIntRow.Children.Add(radRss30);
                rIntRow.Children.Add(radRss60);
                rStack.Children.Add(rIntRow);

                rStack.Children.Add(MakeFieldLabel("MANCHETES POR FEED"));
                var rMaxRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
                var radMax5 = MakeTabRadio("Rss_Max", "5", false);
                var radMax8 = MakeTabRadio("Rss_Max", "8", true);
                var radMax10 = MakeTabRadio("Rss_Max", "10", false);
                rMaxRow.Children.Add(radMax5);
                rMaxRow.Children.Add(radMax8);
                rMaxRow.Children.Add(radMax10);
                rStack.Children.Add(rMaxRow);

                var interleaveGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
                interleaveGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                interleaveGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
                interleaveGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var alertPassStack = new StackPanel();
                alertPassStack.Children.Add(MakeFieldLabel("PASSAGENS DO AVISO / CICLO"));
                var rAlertPassRow = new StackPanel { Orientation = Orientation.Horizontal };
                var radPass1 = MakeTabRadio("Rss_AlertPass", "1×", true);
                var radPass2 = MakeTabRadio("Rss_AlertPass", "2×", false);
                var radPass3 = MakeTabRadio("Rss_AlertPass", "3×", false);
                rAlertPassRow.Children.Add(radPass1);
                rAlertPassRow.Children.Add(radPass2);
                rAlertPassRow.Children.Add(radPass3);
                alertPassStack.Children.Add(rAlertPassRow);
                Grid.SetColumn(alertPassStack, 0);
                interleaveGrid.Children.Add(alertPassStack);

                var rssCycleStack = new StackPanel();
                rssCycleStack.Children.Add(MakeFieldLabel("MANCHETES RSS / CICLO"));
                var rCycleRow = new StackPanel { Orientation = Orientation.Horizontal };
                var radCycle1 = MakeTabRadio("Rss_Cycle", "1", false);
                var radCycle2 = MakeTabRadio("Rss_Cycle", "2", false);
                var radCycle3 = MakeTabRadio("Rss_Cycle", "3", true);
                var radCycle5 = MakeTabRadio("Rss_Cycle", "5", false);
                rCycleRow.Children.Add(radCycle1);
                rCycleRow.Children.Add(radCycle2);
                rCycleRow.Children.Add(radCycle3);
                rCycleRow.Children.Add(radCycle5);
                rssCycleStack.Children.Add(rCycleRow);
                Grid.SetColumn(rssCycleStack, 2);
                interleaveGrid.Children.Add(rssCycleStack);

                rStack.Children.Add(interleaveGrid);

                rStack.Children.Add(MakeFieldLabel("FEEDS PARA ESTE PLAYER (CLIQUE PARA ATIVAR/DESATIVAR)"));
                var activeFeedUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var pillsWrap = new WrapPanel { Margin = new Thickness(0, 4, 0, 12) };
                rStack.Children.Add(pillsWrap);

                Action rebuildFeedPills = null;
                rebuildFeedPills = () =>
                {
                    pillsWrap.Children.Clear();
                    var libFeeds = AlertLibraryStore.ListRssFeeds();
                    if (libFeeds.Count == 0)
                    {
                        pillsWrap.Children.Add(new TextBlock
                        {
                            Text = "Nenhum feed cadastrado. Adicione abaixo.",
                            FontSize = 11.5,
                            Foreground = Theme.TextMutedBrush
                        });
                        return;
                    }
                    for (int i = 0; i < libFeeds.Count; i++)
                    {
                        var feed = libFeeds[i];
                        bool isActive = activeFeedUrls.Contains(feed.Url);
                        var pillBorder = new Border
                        {
                            CornerRadius = new CornerRadius(12),
                            Padding = new Thickness(10, 5, 6, 5),
                            Margin = new Thickness(0, 0, 6, 6),
                            Cursor = System.Windows.Input.Cursors.Hand,
                            BorderThickness = new Thickness(1),
                            Background = isActive
                                ? new SolidColorBrush(Color.FromRgb(15, 118, 110)) // #0F766E
                                : Theme.PanelAltBrush,
                            BorderBrush = isActive
                                ? new SolidColorBrush(Color.FromRgb(20, 184, 166))
                                : Theme.BorderBrush,
                            ToolTip = feed.Url
                        };
                        var pillRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                        var pillLbl = new TextBlock
                        {
                            Text = feed.Name,
                            FontSize = 11.5,
                            FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal,
                            Foreground = isActive ? Brushes.White : Theme.TextSecondaryBrush,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(0, 0, 6, 0)
                        };
                        pillRow.Children.Add(pillLbl);

                        var btnDel = new TextBlock
                        {
                            Text = "✕",
                            FontSize = 10,
                            Foreground = isActive ? new SolidColorBrush(Color.FromRgb(204, 251, 241)) : Theme.TextMutedBrush,
                            VerticalAlignment = VerticalAlignment.Center,
                            Padding = new Thickness(3, 0, 3, 0),
                            Cursor = System.Windows.Input.Cursors.Hand,
                            ToolTip = "Remover feed da biblioteca"
                        };
                        string capturedUrl = feed.Url;
                        btnDel.MouseLeftButtonDown += (s, ev) =>
                        {
                            ev.Handled = true;
                            AlertLibraryStore.RemoveRssFeed(capturedUrl);
                            activeFeedUrls.Remove(capturedUrl);
                            rebuildFeedPills();
                        };
                        pillRow.Children.Add(btnDel);
                        pillBorder.Child = pillRow;
                        pillBorder.MouseLeftButtonDown += (s, ev) =>
                        {
                            if (activeFeedUrls.Contains(capturedUrl)) activeFeedUrls.Remove(capturedUrl);
                            else activeFeedUrls.Add(capturedUrl);
                            rebuildFeedPills();
                        };
                        pillsWrap.Children.Add(pillBorder);
                    }
                };

                rStack.Children.Add(MakeFieldLabel("ADICIONAR NOVO FEED RSS / ATOM À BIBLIOTECA"));
                var addGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
                addGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
                addGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                addGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                addGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                addGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var txtRssName = new TextBox
                {
                    Height = 30,
                    Style = UiStyles.CreateModernTextBoxStyle(),
                    ToolTip = "Nome curto exibido no selo da faixa (ex.: G1, UOL, CNN)"
                };
                Grid.SetColumn(txtRssName, 0);
                addGrid.Children.Add(txtRssName);

                var txtRssUrl = new TextBox
                {
                    Height = 30,
                    Style = UiStyles.CreateModernTextBoxStyle(),
                    ToolTip = "URL completa do feed RSS ou Atom (http:// ou https://)"
                };
                Grid.SetColumn(txtRssUrl, 2);
                addGrid.Children.Add(txtRssUrl);

                var btnAddFeed = UiStyles.CreateGhostButton("+ Adicionar Feed", 30);
                Func<string, string, Task> validateAndAddFeedAsync = null;
                validateAndAddFeedAsync = async (rawName, rawUrl) =>
                {
                    string n = (rawName ?? string.Empty).Trim();
                    string u = (rawUrl ?? string.Empty).Trim();
                    if (u.Length == 0 || (!u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                    {
                        lblStatus.Text = "Informe uma URL RSS/Atom válida (http:// ou https://).";
                        return;
                    }
                    if (n.Length == 0) n = "NOTÍCIAS";

                    btnAddFeed.IsEnabled = false;
                    lblStatus.Text = "Validando feed RSS/Atom...";

                    string normUrl = string.Empty;
                    bool converted = false;
                    int count = 0;
                    string sample = string.Empty;
                    string vErr = string.Empty;
                    bool ok = await Task.Run(() => RssFeedService.ValidateFeedUrl(u, out normUrl, out converted, out count, out sample, out vErr));
                    if (isClosed) return;
                    btnAddFeed.IsEnabled = true;

                    if (!ok)
                    {
                        lblStatus.Text = vErr;
                        return;
                    }

                    AlertLibraryStore.AddOrUpdateRssFeed(n, normUrl);
                    activeFeedUrls.Add(normUrl);
                    txtRssName.Text = string.Empty;
                    txtRssUrl.Text = string.Empty;
                    rebuildFeedPills();

                    string convNote = converted ? " (URL do Google Notícias convertida para /rss)" : string.Empty;
                    string preview = sample.Length > 55 ? sample.Substring(0, 52) + "..." : sample;
                    lblStatus.Text = string.Format("Feed \"{0}\" validado ({1} manchetes){2}. Ex.: \"{3}\"", n, count, convNote, preview);
                };

                btnAddFeed.Click += async (s, e) => await validateAndAddFeedAsync(txtRssName.Text, txtRssUrl.Text);
                Grid.SetColumn(btnAddFeed, 4);
                addGrid.Children.Add(btnAddFeed);
                rStack.Children.Add(addGrid);

                rStack.Children.Add(MakeFieldLabel("ATALHOS RÁPIDOS (GOOGLE NOTÍCIAS RSS)"));
                var shortcutWrap = new WrapPanel { Margin = new Thickness(0, 2, 0, 8) };
                var presetList = new List<KeyValuePair<string, string>>();
                string playerCity = (activeEntry != null && !string.IsNullOrWhiteSpace(activeEntry.CityName)) ? activeEntry.CityName.Trim() : string.Empty;
                if (playerCity.Length > 0)
                {
                    presetList.Add(new KeyValuePair<string, string>("Local: " + playerCity, RssFeedService.BuildGoogleNewsSearchUrl(playerCity)));
                }
                presetList.Add(new KeyValuePair<string, string>("Brasil", "https://news.google.com/rss?hl=pt-BR&gl=BR&ceid=BR:pt-419"));
                presetList.Add(new KeyValuePair<string, string>("Mundo", RssFeedService.BuildGoogleNewsSearchUrl("Mundo")));
                presetList.Add(new KeyValuePair<string, string>("Economia", RssFeedService.BuildGoogleNewsSearchUrl("Economia")));
                presetList.Add(new KeyValuePair<string, string>("Negócios", RssFeedService.BuildGoogleNewsSearchUrl("Negócios")));
                presetList.Add(new KeyValuePair<string, string>("Tecnologia", RssFeedService.BuildGoogleNewsSearchUrl("Tecnologia")));
                presetList.Add(new KeyValuePair<string, string>("Esportes", RssFeedService.BuildGoogleNewsSearchUrl("Esportes")));
                presetList.Add(new KeyValuePair<string, string>("Saúde", RssFeedService.BuildGoogleNewsSearchUrl("Saúde")));
                presetList.Add(new KeyValuePair<string, string>("Ciência", RssFeedService.BuildGoogleNewsSearchUrl("Ciência")));
                presetList.Add(new KeyValuePair<string, string>("Entretenimento", RssFeedService.BuildGoogleNewsSearchUrl("Entretenimento")));
                presetList.Add(new KeyValuePair<string, string>("Trânsito", RssFeedService.BuildGoogleNewsSearchUrl("Trânsito")));
                foreach (var p in presetList)
                {
                    var chip = p.Key.StartsWith("Local: ")
                        ? UiStyles.CreatePrimaryButton("+ " + p.Key, 24)
                        : UiStyles.CreateGhostButton("+ " + p.Key, 24);
                    chip.FontSize = 11;
                    chip.Margin = new Thickness(0, 0, 6, 4);
                    chip.ToolTip = "Validar e adicionar feed Google Notícias: " + p.Key;
                    string pLabel = p.Key.StartsWith("Local: ") ? playerCity : p.Key;
                    string pUrl = p.Value;
                    chip.Click += async (s, e) =>
                    {
                        txtRssName.Text = pLabel;
                        txtRssUrl.Text = pUrl;
                        await validateAndAddFeedAsync(pLabel, pUrl);
                    };
                    shortcutWrap.Children.Add(chip);
                }
                rStack.Children.Add(shortcutWrap);

                var quickTopicGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
                quickTopicGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                quickTopicGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                quickTopicGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var txtQuickTopic = new TextBox
                {
                    Height = 28,
                    Style = UiStyles.CreateModernTextBoxStyle(),
                    ToolTip = "Digite uma cidade ou tema (ex.: Campinas, Logística, Ferrovia) para gerar um feed RSS local do Google Notícias"
                };
                Grid.SetColumn(txtQuickTopic, 0);
                quickTopicGrid.Children.Add(txtQuickTopic);
                var btnQuickTopic = UiStyles.CreateGhostButton("+ Criar RSS por Cidade/Tema", 28);
                btnQuickTopic.FontSize = 11;
                Action submitQuickTopic = async () =>
                {
                    string topic = (txtQuickTopic.Text ?? string.Empty).Trim();
                    if (topic.Length < 2)
                    {
                        lblStatus.Text = "Digite ao menos 2 letras para buscar notícias locais ou tema.";
                        return;
                    }
                    string url = RssFeedService.BuildGoogleNewsSearchUrl(topic);
                    txtQuickTopic.Text = string.Empty;
                    await validateAndAddFeedAsync(topic, url);
                };
                btnQuickTopic.Click += (s, e) => submitQuickTopic();
                txtQuickTopic.KeyDown += (s, e) =>
                {
                    if (e.Key == System.Windows.Input.Key.Enter)
                    {
                        e.Handled = true;
                        submitQuickTopic();
                    }
                };
                Grid.SetColumn(btnQuickTopic, 2);
                quickTopicGrid.Children.Add(btnQuickTopic);
                rStack.Children.Add(quickTopicGrid);

                var saveBtnRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var btnSaveRss = UiStyles.CreatePrimaryButton("Salvar RSS no Player", 30);
                btnSaveRss.HorizontalAlignment = HorizontalAlignment.Left;
                btnSaveRss.MinWidth = 175;
                saveBtnRow.Children.Add(btnSaveRss);
                var btnGoLayout = UiStyles.CreateGhostButton("Escolher Layout da Tela e QR Code →", 30);
                btnGoLayout.FontSize = 11;
                btnGoLayout.Margin = new Thickness(10, 0, 0, 0);
                btnGoLayout.Click += (s, e) => { secLayout.IsChecked = true; };
                saveBtnRow.Children.Add(btnGoLayout);
                btnSaveRss.Click += async (s, e) =>
                {
                    var libFeeds = AlertLibraryStore.ListRssFeeds();
                    var selectedFeeds = new List<RssFeedItem>();
                    for (int i = 0; i < libFeeds.Count; i++)
                    {
                        var f = libFeeds[i];
                        if (activeFeedUrls.Contains(f.Url))
                        {
                            selectedFeeds.Add(new RssFeedItem { Name = f.Name, Url = f.Url, Enabled = true });
                        }
                    }
                    var req = new RssConfigRequest
                    {
                        RssEnabled = chkRssEnabled.IsChecked == true,
                        RssRefreshMinutes = radRss15.IsChecked == true ? 15 : (radRss60.IsChecked == true ? 60 : 30),
                        RssMaxItemsPerFeed = radMax5.IsChecked == true ? 5 : (radMax10.IsChecked == true ? 10 : 8),
                        RssAlertPasses = radPass2.IsChecked == true ? 2 : (radPass3.IsChecked == true ? 3 : 1),
                        RssHeadlinesPerCycle = radCycle1.IsChecked == true ? 1 : (radCycle2.IsChecked == true ? 2 : (radCycle5.IsChecked == true ? 5 : 3)),
                        RssFeeds = selectedFeeds
                    };
                    btnSaveRss.IsEnabled = false;
                    lblStatus.Text = "Salvando RSS no Player...";
                    string rErr = null;
                    bool ok = await Task.Run(() => api.SetRssConfig(req, out rErr));
                    if (isClosed) return;
                    btnSaveRss.IsEnabled = true;
                    if (ok)
                    {
                        lblStatus.Text = string.Format("RSS salvo no Player ({0} feed(s) ativo(s)).", selectedFeeds.Count);
                        if (onNotify != null) onNotify("Configuração de RSS atualizada no Player.", false, true);
                    }
                    else
                    {
                        lblStatus.Text = rErr ?? "Falha ao salvar RSS no Player.";
                    }
                };
                rStack.Children.Add(saveBtnRow);

                rCard.Child = rStack;
                rssHost.Children.Add(rCard);
                rebuildFeedPills();

                Task.Run(() =>
                {
                    TotemConfigResponse cfg;
                    string gErr;
                    if (api.GetTotemConfig(out cfg, out gErr) && cfg != null)
                    {
                        dlg.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (isClosed) return;
                            chkRssEnabled.IsChecked = cfg.RssEnabled;
                            int rMin = cfg.RssRefreshMinutes;
                            radRss15.IsChecked = rMin > 0 && rMin <= 15;
                            radRss60.IsChecked = rMin >= 60;
                            radRss30.IsChecked = !(radRss15.IsChecked == true) && !(radRss60.IsChecked == true);
                            int rMax = cfg.RssMaxItemsPerFeed;
                            radMax5.IsChecked = rMax > 0 && rMax <= 5;
                            radMax10.IsChecked = rMax >= 10;
                            radMax8.IsChecked = !(radMax5.IsChecked == true) && !(radMax10.IsChecked == true);
                            int rPasses = cfg.RssAlertPasses;
                            radPass2.IsChecked = rPasses == 2;
                            radPass3.IsChecked = rPasses >= 3;
                            radPass1.IsChecked = !(radPass2.IsChecked == true) && !(radPass3.IsChecked == true);
                            int rCycle = cfg.RssHeadlinesPerCycle;
                            radCycle1.IsChecked = rCycle == 1;
                            radCycle2.IsChecked = rCycle == 2;
                            radCycle5.IsChecked = rCycle >= 5;
                            radCycle3.IsChecked = !(radCycle1.IsChecked == true) && !(radCycle2.IsChecked == true) && !(radCycle5.IsChecked == true);

                            activeFeedUrls.Clear();
                            if (cfg.RssFeeds != null)
                            {
                                for (int i = 0; i < cfg.RssFeeds.Count; i++)
                                {
                                    var pf = cfg.RssFeeds[i];
                                    if (pf != null && pf.Enabled && !string.IsNullOrWhiteSpace(pf.Url))
                                    {
                                        activeFeedUrls.Add(pf.Url.Trim());
                                        AlertLibraryStore.AddOrUpdateRssFeed(pf.Name, pf.Url);
                                    }
                                }
                            }
                            rebuildFeedPills();
                        }));
                    }
                });
            };

            Action renderLayoutSettings = () =>
            {
                layoutHost.Children.Clear();
                var lCard = UiStyles.CreateCard(new Thickness(14, 12, 14, 12), 6);
                var lStack = new StackPanel();
                lStack.Children.Add(UiStyles.CreateSectionHeader("LAYOUT DA TELA (ZERO SOBREPOSIÇÃO AO VÍDEO)", UiStyles.IconMonitor, Theme.TextSecondaryBrush));
                lStack.Children.Add(new TextBlock
                {
                    Text = "Escolha como as notícias RSS, avisos, previsão de 3 dias, QR Code e o Card Extra ficam posicionados ao redor do vídeo. A pré-visualização 16:9 abaixo reflete suas escolhas em tempo real antes de aplicar.",
                    FontSize = 11.5,
                    Foreground = Theme.TextSecondaryBrush,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 6, 0, 10)
                });

                if (isBatch || api == null)
                {
                    lStack.Children.Add(new TextBlock
                    {
                        Text = "Abra a Central de Avisos conectada a um Player específico para configurar e pré-visualizar o layout dele.",
                        FontSize = 12,
                        Foreground = Theme.TextMutedBrush,
                        TextWrapping = TextWrapping.Wrap
                    });
                    lCard.Child = lStack;
                    layoutHost.Children.Add(lCard);
                    return;
                }

                string selectedLayout = ScreenLayoutHelper.Compact;
                string previewScenario = "rss"; // rss | info | critical | idle
                string previewCity = (activeEntry != null && !string.IsNullOrWhiteSpace(activeEntry.CityName)) ? activeEntry.CityName.Trim() : "Cidade";
                System.Windows.Media.Imaging.BitmapImage liveSnapshotBmp = null;
                var sampleQrBmp = QrCodeGenerator.CreateBitmapSource("https://news.google.com", 96);

                // 5 wireframe cards
                var thumbGrid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 5, Margin = new Thickness(0, 0, 0, 10) };
                var thumbBorders = new Dictionary<string, Border>(StringComparer.OrdinalIgnoreCase);

                Func<string, UIElement> buildWire = key =>
                {
                    var box = new Border
                    {
                        Height = 38,
                        Background = new SolidColorBrush(Color.FromRgb(2, 6, 23)),
                        BorderBrush = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(3),
                        Padding = new Thickness(2),
                        Margin = new Thickness(0, 0, 0, 4)
                    };
                    var g = new Grid();
                    var vidBrush = new SolidColorBrush(Color.FromRgb(30, 58, 95));
                    var barBrush = new SolidColorBrush(Color.FromRgb(15, 118, 110));
                    var topBrush = new SolidColorBrush(Color.FromRgb(51, 65, 85));

                    if (key == ScreenLayoutHelper.TopBottom)
                    {
                        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
                        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(7) });
                        var t = new Border { Background = topBrush, CornerRadius = new CornerRadius(1), Margin = new Thickness(0, 0, 0, 1.5) };
                        var v = new Border { Background = vidBrush, CornerRadius = new CornerRadius(1) };
                        var b = new Border { Background = barBrush, CornerRadius = new CornerRadius(1), Margin = new Thickness(0, 1.5, 0, 0) };
                        Grid.SetRow(t, 0); Grid.SetRow(v, 1); Grid.SetRow(b, 2);
                        g.Children.Add(t); g.Children.Add(v); g.Children.Add(b);
                    }
                    else if (key == ScreenLayoutHelper.LBarRight || key == ScreenLayoutHelper.LBarLeft)
                    {
                        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
                        var mid = new Grid();
                        if (key == ScreenLayoutHelper.LBarLeft)
                        {
                            mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
                            mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                            var sd = new Border { Background = barBrush, CornerRadius = new CornerRadius(1), Margin = new Thickness(0, 0, 1.5, 0) };
                            var v = new Border { Background = vidBrush, CornerRadius = new CornerRadius(1) };
                            Grid.SetColumn(sd, 0); Grid.SetColumn(v, 1);
                            mid.Children.Add(sd); mid.Children.Add(v);
                        }
                        else
                        {
                            mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                            mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
                            var v = new Border { Background = vidBrush, CornerRadius = new CornerRadius(1) };
                            var sd = new Border { Background = barBrush, CornerRadius = new CornerRadius(1), Margin = new Thickness(1.5, 0, 0, 0) };
                            Grid.SetColumn(v, 0); Grid.SetColumn(sd, 1);
                            mid.Children.Add(v); mid.Children.Add(sd);
                        }
                        var b = new Border { Background = barBrush, CornerRadius = new CornerRadius(1), Margin = new Thickness(0, 1.5, 0, 0) };
                        Grid.SetRow(mid, 0); Grid.SetRow(b, 1);
                        g.Children.Add(mid); g.Children.Add(b);
                    }
                    else if (key == ScreenLayoutHelper.BottomExpanded)
                    {
                        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(11) });
                        var v = new Border { Background = vidBrush, CornerRadius = new CornerRadius(1) };
                        var b = new Border { Background = barBrush, CornerRadius = new CornerRadius(1), Margin = new Thickness(0, 1.5, 0, 0) };
                        Grid.SetRow(v, 0); Grid.SetRow(b, 1);
                        g.Children.Add(v); g.Children.Add(b);
                    }
                    else
                    {
                        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
                        var v = new Border { Background = vidBrush, CornerRadius = new CornerRadius(1) };
                        var b = new Border { Background = barBrush, CornerRadius = new CornerRadius(1), Margin = new Thickness(0, 1.5, 0, 0) };
                        Grid.SetRow(v, 0); Grid.SetRow(b, 1);
                        g.Children.Add(v); g.Children.Add(b);
                    }
                    box.Child = g;
                    return box;
                };

                var layoutDefs = new[]
                {
                    new { Key = ScreenLayoutHelper.Compact, Title = "Faixa Compacta" },
                    new { Key = ScreenLayoutHelper.LBarRight, Title = "L-Bar Direita" },
                    new { Key = ScreenLayoutHelper.LBarLeft, Title = "L-Bar Esquerda" },
                    new { Key = ScreenLayoutHelper.BottomExpanded, Title = "Rodapé Expandido" },
                    new { Key = ScreenLayoutHelper.TopBottom, Title = "Topo + Rodapé" }
                };

                Action rebuildPreview = null;

                foreach (var def in layoutDefs)
                {
                    string capturedKey = def.Key;
                    var tb = new Border
                    {
                        Background = Theme.PanelAltBrush,
                        BorderBrush = Theme.BorderBrush,
                        BorderThickness = new Thickness(1.5),
                        CornerRadius = new CornerRadius(6),
                        Padding = new Thickness(6),
                        Margin = new Thickness(0, 0, 6, 0),
                        Cursor = System.Windows.Input.Cursors.Hand
                    };
                    var ts = new StackPanel();
                    ts.Children.Add(buildWire(def.Key));
                    ts.Children.Add(new TextBlock
                    {
                        Text = def.Title,
                        FontSize = 10,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Theme.TextPrimary,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                    tb.Child = ts;
                    tb.MouseLeftButtonDown += (s, ev) =>
                    {
                        selectedLayout = capturedKey;
                        if (rebuildPreview != null) rebuildPreview();
                    };
                    thumbBorders[capturedKey] = tb;
                    thumbGrid.Children.Add(tb);
                }
                lStack.Children.Add(thumbGrid);

                // Scenario + Refresh Snapshot bar
                var previewToolbar = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
                var btnGrabSnap = UiStyles.CreateGhostButton("Atualizar captura", 24, UiStyles.IconRefresh);
                btnGrabSnap.FontSize = 10.5;
                btnGrabSnap.Padding = new Thickness(8, 0, 8, 0);
                DockPanel.SetDock(btnGrabSnap, Dock.Right);
                previewToolbar.Children.Add(btnGrabSnap);

                var scenRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                scenRow.Children.Add(new TextBlock { Text = "CENÁRIO:", FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = Theme.TextMutedBrush, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
                var radScRss = MakeTabRadio("Layout_PrevScen", "Notícia RSS", true);
                var radScInfo = MakeTabRadio("Layout_PrevScen", "Aviso", false);
                var radScCrit = MakeTabRadio("Layout_PrevScen", "Urgente", false);
                var radScIdle = MakeTabRadio("Layout_PrevScen", "Sem RSS/Aviso", false);
                radScRss.Height = 22; radScInfo.Height = 22; radScCrit.Height = 22; radScIdle.Height = 22;
                radScRss.FontSize = 10; radScInfo.FontSize = 10; radScCrit.FontSize = 10; radScIdle.FontSize = 10;
                radScRss.Checked += (s, e) => { previewScenario = "rss"; if (rebuildPreview != null) rebuildPreview(); };
                radScInfo.Checked += (s, e) => { previewScenario = "info"; if (rebuildPreview != null) rebuildPreview(); };
                radScCrit.Checked += (s, e) => { previewScenario = "critical"; if (rebuildPreview != null) rebuildPreview(); };
                radScIdle.Checked += (s, e) => { previewScenario = "idle"; if (rebuildPreview != null) rebuildPreview(); };
                scenRow.Children.Add(radScRss);
                scenRow.Children.Add(radScInfo);
                scenRow.Children.Add(radScCrit);
                scenRow.Children.Add(radScIdle);
                previewToolbar.Children.Add(scenRow);
                lStack.Children.Add(previewToolbar);

                // Live 16:9 preview frame
                var previewHost = new Border
                {
                    Width = 533,
                    Height = 300,
                    Background = new SolidColorBrush(Color.FromRgb(2, 6, 23)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                    BorderThickness = new Thickness(1.5),
                    CornerRadius = new CornerRadius(8),
                    ClipToBounds = true,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 12)
                };
                lStack.Children.Add(previewHost);

                // Options below preview
                var chkShowQr = new CheckBox
                {
                    Content = "Exibir QR Code com o link da notícia (e de avisos com link)",
                    IsChecked = true,
                    Style = UiStyles.CreateNotionCheckBoxStyle(),
                    Margin = new Thickness(0, 0, 0, 6)
                };
                var chkAlwaysWeather = new CheckBox
                {
                    Content = "Manter Clima/Relógio sempre visível mesmo sem RSS ou avisos",
                    IsChecked = false,
                    Style = UiStyles.CreateNotionCheckBoxStyle(),
                    Margin = new Thickness(0, 0, 0, 10)
                };
                lStack.Children.Add(chkShowQr);
                lStack.Children.Add(chkAlwaysWeather);

                lStack.Children.Add(MakeFieldLabel("TEXTO DO CARD EXTRA (OPCIONAL — EX.: WI-FI, BOAS-VINDAS, SETOR — OCULTA SE VAZIO)"));
                var txtExtraCard = new TextBox
                {
                    Height = 28,
                    MaxLength = 140,
                    Style = UiStyles.CreateModernTextBoxStyle(),
                    Margin = new Thickness(0, 0, 0, 10),
                    ToolTip = "Aparece nos layouts L-Bar e Topo+Rodapé. Deixe vazio para ocultar."
                };
                lStack.Children.Add(txtExtraCard);

                chkShowQr.Checked += (s, e) => { if (rebuildPreview != null) rebuildPreview(); };
                chkShowQr.Unchecked += (s, e) => { if (rebuildPreview != null) rebuildPreview(); };
                chkAlwaysWeather.Checked += (s, e) => { if (rebuildPreview != null) rebuildPreview(); };
                chkAlwaysWeather.Unchecked += (s, e) => { if (rebuildPreview != null) rebuildPreview(); };
                txtExtraCard.TextChanged += (s, e) => { if (rebuildPreview != null) rebuildPreview(); };

                rebuildPreview = () =>
                {
                    foreach (var kv in thumbBorders)
                    {
                        bool active = string.Equals(kv.Key, selectedLayout, StringComparison.OrdinalIgnoreCase);
                        kv.Value.BorderBrush = active
                            ? new SolidColorBrush(Color.FromRgb(20, 184, 166))
                            : Theme.BorderBrush;
                        kv.Value.Background = active
                            ? new SolidColorBrush(Color.FromArgb(40, 15, 118, 110))
                            : Theme.PanelAltBrush;
                    }

                    bool isIdle = previewScenario == "idle";
                    bool alwaysW = chkAlwaysWeather.IsChecked == true;
                    bool showPanels = !isIdle || alwaysW;
                    string extra = (txtExtraCard.Text ?? string.Empty).Trim();
                    bool hasExtra = extra.Length > 0;
                    bool showQr = !isIdle && chkShowQr.IsChecked == true && (previewScenario == "rss" || previewScenario == "info" || previewScenario == "critical");

                    Color accentColor = previewScenario == "critical"
                        ? Color.FromRgb(220, 38, 38)
                        : (previewScenario == "info" ? Color.FromRgb(2, 132, 199) : Color.FromRgb(15, 118, 110));
                    string badgeTxt = previewScenario == "critical" ? "URGENTE" : (previewScenario == "info" ? "INFORMATIVO" : (isIdle ? "INFORMAÇÕES" : "TECNOLOGIA"));
                    string titleTxt = previewScenario == "critical"
                        ? "Atenção: treinamento de segurança no bloco B"
                        : (previewScenario == "info" ? "Aviso interno: manutenção de rede às 22h" : (isIdle ? (hasExtra ? extra : previewCity) : "Nova atualização traz QR Code e previsão de 3 dias"));
                    string descTxt = previewScenario == "critical"
                        ? "Dirija-se ao ponto de encontro sinalizado."
                        : (previewScenario == "info" ? "Serviços essenciais seguem operando normalmente." : (isIdle ? DateTime.Now.ToString("dd/MM/yyyy") : "Aponte a câmera do celular para ler a matéria completa sem pausar o vídeo."));
                    var accentBrush = new SolidColorBrush(accentColor);
                    var darkBg = new SolidColorBrush(Color.FromRgb(11, 17, 30));

                    var outer = new Grid { Background = new SolidColorBrush(Color.FromRgb(2, 6, 23)) };
                    outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                    outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                    // Top bar (top_bottom)
                    if (showPanels && selectedLayout == ScreenLayoutHelper.TopBottom)
                    {
                        var top = new Border { Height = 26, Background = darkBg, BorderBrush = accentBrush, BorderThickness = new Thickness(0, 0, 0, 1.5), Padding = new Thickness(8, 0, 8, 0) };
                        var td = new DockPanel { LastChildFill = false };
                        if (hasExtra)
                        {
                            var ep = new Border { Background = new SolidColorBrush(Color.FromArgb(40, 20, 184, 166)), BorderBrush = new SolidColorBrush(Color.FromArgb(120, 20, 184, 166)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 1, 6, 1), VerticalAlignment = VerticalAlignment.Center };
                            ep.Child = new TextBlock { Text = extra, FontSize = 7.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(153, 246, 228)), MaxWidth = 170, TextTrimming = TextTrimming.CharacterEllipsis };
                            DockPanel.SetDock(ep, Dock.Left);
                            td.Children.Add(ep);
                        }
                        var tr = new TextBlock { Text = string.Format("26°C {0}  ·  TER 29°  QUA 24°  QUI 27°  |  {1}", previewCity, DateTime.Now.ToString("HH:mm")), FontSize = 7.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)), VerticalAlignment = VerticalAlignment.Center };
                        DockPanel.SetDock(tr, Dock.Right);
                        td.Children.Add(tr);
                        top.Child = td;
                        Grid.SetRow(top, 0);
                        outer.Children.Add(top);
                    }

                    // Middle row (Sidebar + Video)
                    var mid = new Grid();
                    mid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    mid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    var videoCell = new Border
                    {
                        Background = new LinearGradientBrush(Color.FromRgb(30, 58, 95), Color.FromRgb(2, 6, 23), 45)
                    };
                    if (liveSnapshotBmp != null)
                    {
                        videoCell.Child = new Image { Source = liveSnapshotBmp, Stretch = Stretch.Uniform };
                    }
                    else
                    {
                        var vMsg = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                        vMsg.Children.Add(new TextBlock { Text = "VÍDEO / TELA DO PLAYER (16:9)", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromArgb(110, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Center });
                        vMsg.Children.Add(new TextBlock { Text = showPanels ? "Zero sobreposição à mídia" : "Tela cheia 100%", FontSize = 8.5, Foreground = new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) });
                        videoCell.Child = vMsg;
                    }
                    Grid.SetColumn(videoCell, 1);
                    mid.Children.Add(videoCell);

                    if (showPanels && (selectedLayout == ScreenLayoutHelper.LBarRight || selectedLayout == ScreenLayoutHelper.LBarLeft))
                    {
                        bool isLeft = selectedLayout == ScreenLayoutHelper.LBarLeft;
                        var side = new Border
                        {
                            Width = 118,
                            Background = darkBg,
                            BorderBrush = accentBrush,
                            BorderThickness = isLeft ? new Thickness(0, 0, 1.5, 0) : new Thickness(1.5, 0, 0, 0),
                            Padding = new Thickness(6)
                        };
                        var sdock = new DockPanel();
                        if (hasExtra)
                        {
                            var exc = new Border { Background = new SolidColorBrush(Color.FromArgb(36, 15, 118, 110)), BorderBrush = new SolidColorBrush(Color.FromArgb(110, 20, 184, 166)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(5, 4, 5, 4), Margin = new Thickness(0, 5, 0, 0) };
                            exc.Child = new TextBlock { Text = extra, FontSize = 7, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)), TextWrapping = TextWrapping.Wrap, MaxHeight = 28 };
                            DockPanel.SetDock(exc, Dock.Bottom);
                            sdock.Children.Add(exc);
                        }
                        var sstack = new StackPanel();
                        var clkC = new Border { Background = new SolidColorBrush(Color.FromRgb(15, 23, 42)), BorderBrush = new SolidColorBrush(Color.FromRgb(30, 41, 59)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 0, 0, 5) };
                        clkC.Child = new TextBlock { Text = DateTime.Now.ToString("HH:mm") + "  ·  " + DateTime.Now.ToString("dd/MM"), FontSize = 9.5, FontWeight = FontWeights.ExtraBold, Foreground = new SolidColorBrush(Color.FromRgb(153, 246, 228)), HorizontalAlignment = HorizontalAlignment.Center };
                        sstack.Children.Add(clkC);

                        var wc = new Border { Background = new SolidColorBrush(Color.FromRgb(15, 23, 42)), BorderBrush = new SolidColorBrush(Color.FromRgb(30, 41, 59)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(5, 4, 5, 4), Margin = new Thickness(0, 0, 0, 5) };
                        var ws = new StackPanel();
                        ws.Children.Add(new TextBlock { Text = "26°C  " + previewCity, FontSize = 8.5, FontWeight = FontWeights.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
                        ws.Children.Add(new TextBlock { Text = "TER 29°/18° · QUA 24°/17°\nQUI 27°/18°", FontSize = 6.8, Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)), Margin = new Thickness(0, 2, 0, 0) });
                        wc.Child = ws;
                        sstack.Children.Add(wc);

                        if (showQr && sampleQrBmp != null)
                        {
                            var qrc = new Border { Background = new SolidColorBrush(Color.FromRgb(15, 23, 42)), BorderBrush = new SolidColorBrush(Color.FromArgb(120, 20, 184, 166)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(5), HorizontalAlignment = HorizontalAlignment.Stretch };
                            var qst = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                            var qb = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(3), Padding = new Thickness(3) };
                            qb.Child = new Image { Source = sampleQrBmp, Width = 54, Height = 54, Stretch = Stretch.Uniform };
                            qst.Children.Add(qb);
                            qst.Children.Add(new TextBlock { Text = previewScenario == "rss" ? "LEIA A MATÉRIA" : "ACESSE O LINK", FontSize = 6.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(153, 246, 228)), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) });
                            qrc.Child = qst;
                            sstack.Children.Add(qrc);
                        }
                        sdock.Children.Add(sstack);
                        side.Child = sdock;
                        Grid.SetColumn(side, isLeft ? 0 : 2);
                        mid.Children.Add(side);
                    }
                    Grid.SetRow(mid, 1);
                    outer.Children.Add(mid);

                    // Bottom bar
                    if (showPanels && selectedLayout == ScreenLayoutHelper.BottomExpanded)
                    {
                        var eb = new Border { Height = 52, Background = darkBg, BorderBrush = accentBrush, BorderThickness = new Thickness(0, 2, 0, 0), Padding = new Thickness(8, 4, 8, 4) };
                        var eg = new Grid();
                        eg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        eg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        eg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        var ls = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                        ls.Children.Add(new TextBlock { Text = badgeTxt + "  ·  " + DateTime.Now.ToString("HH:mm"), FontSize = 6.8, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(153, 246, 228)) });
                        ls.Children.Add(new TextBlock { Text = titleTxt, FontSize = 8.5, FontWeight = FontWeights.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
                        ls.Children.Add(new TextBlock { Text = descTxt, FontSize = 7, Foreground = new SolidColorBrush(Color.FromRgb(203, 213, 225)), TextTrimming = TextTrimming.CharacterEllipsis });
                        Grid.SetColumn(ls, 0); eg.Children.Add(ls);

                        var wt = new TextBlock { Text = "26°C " + previewCity + "\nTER 29° QUA 24° QUI 27°", FontSize = 6.8, Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0), TextAlignment = TextAlignment.Center };
                        Grid.SetColumn(wt, 1); eg.Children.Add(wt);

                        if (showQr && sampleQrBmp != null)
                        {
                            var qrb = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(3), Padding = new Thickness(2), VerticalAlignment = VerticalAlignment.Center };
                            qrb.Child = new Image { Source = sampleQrBmp, Width = 34, Height = 34 };
                            Grid.SetColumn(qrb, 2); eg.Children.Add(qrb);
                        }
                        eb.Child = eg;
                        Grid.SetRow(eb, 2);
                        outer.Children.Add(eb);
                    }
                    else if (showPanels && (!isIdle || selectedLayout == ScreenLayoutHelper.Compact))
                    {
                        var tbH = selectedLayout == ScreenLayoutHelper.TopBottom ? 32 : 28;
                        var bar = new Border { Height = tbH, Background = darkBg, BorderBrush = accentBrush, BorderThickness = new Thickness(0, 2, 0, 0) };
                        var bg = new Grid();
                        bg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        bg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        bg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        bg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                        var bd = new Border { Background = accentBrush, Padding = new Thickness(8, 0, 10, 0), VerticalAlignment = VerticalAlignment.Stretch };
                        bd.Child = new TextBlock { Text = badgeTxt, FontSize = 7.5, FontWeight = FontWeights.ExtraBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
                        Grid.SetColumn(bd, 0); bg.Children.Add(bd);

                        var mt = new TextBlock { Text = titleTxt + "  —  " + descTxt, FontSize = 8, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0), TextTrimming = TextTrimming.CharacterEllipsis };
                        Grid.SetColumn(mt, 1); bg.Children.Add(mt);

                        if (showQr && (selectedLayout == ScreenLayoutHelper.Compact || selectedLayout == ScreenLayoutHelper.TopBottom) && sampleQrBmp != null)
                        {
                            var qrb = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(2), Padding = new Thickness(1.5), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
                            qrb.Child = new Image { Source = sampleQrBmp, Width = selectedLayout == ScreenLayoutHelper.TopBottom ? 22 : 19, Height = selectedLayout == ScreenLayoutHelper.TopBottom ? 22 : 19 };
                            Grid.SetColumn(qrb, 2); bg.Children.Add(qrb);
                        }

                        if (selectedLayout == ScreenLayoutHelper.Compact)
                        {
                            var clk = new TextBlock { Text = string.Format("26°C {0} | {1}", previewCity, DateTime.Now.ToString("HH:mm")), FontSize = 7.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(153, 246, 228)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                            Grid.SetColumn(clk, 3); bg.Children.Add(clk);
                        }

                        bar.Child = bg;
                        Grid.SetRow(bar, 2);
                        outer.Children.Add(bar);
                    }

                    previewHost.Child = outer;
                };

                Action fetchSnapshotAsync = () =>
                {
                    btnGrabSnap.IsEnabled = false;
                    Task.Run(() =>
                    {
                        byte[] jpg;
                        string sErr;
                        System.Windows.Media.Imaging.BitmapImage loaded = null;
                        if (api.GetScreenshotBytes(out jpg, out sErr) && jpg != null && jpg.Length > 0)
                        {
                            try
                            {
                                var bi = new System.Windows.Media.Imaging.BitmapImage();
                                using (var ms = new System.IO.MemoryStream(jpg))
                                {
                                    bi.BeginInit();
                                    bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                                    bi.StreamSource = ms;
                                    bi.EndInit();
                                }
                                bi.Freeze();
                                loaded = bi;
                            }
                            catch { }
                        }
                        dlg.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (isClosed) return;
                            btnGrabSnap.IsEnabled = true;
                            if (loaded != null) liveSnapshotBmp = loaded;
                            rebuildPreview();
                        }));
                    });
                };
                btnGrabSnap.Click += (s, e) => fetchSnapshotAsync();

                var btnSaveLayout = UiStyles.CreatePrimaryButton("Aplicar Layout no Player", 30);
                btnSaveLayout.HorizontalAlignment = HorizontalAlignment.Left;
                btnSaveLayout.MinWidth = 195;
                btnSaveLayout.Click += async (s, e) =>
                {
                    var req = new LayoutConfigRequest
                    {
                        ScreenLayout = selectedLayout,
                        RssShowQrCode = chkShowQr.IsChecked == true,
                        LayoutExtraText = (txtExtraCard.Text ?? string.Empty).Trim(),
                        LayoutAlwaysShowWeather = chkAlwaysWeather.IsChecked == true
                    };
                    btnSaveLayout.IsEnabled = false;
                    lblStatus.Text = "Aplicando layout no Player...";
                    string lErr = null;
                    bool ok = await Task.Run(() => api.SetLayoutConfig(req, out lErr));
                    if (isClosed) return;
                    btnSaveLayout.IsEnabled = true;
                    if (ok)
                    {
                        lblStatus.Text = "Layout aplicado no Player com sucesso.";
                        if (onNotify != null) onNotify("Layout da tela atualizado no Player.", false, true);
                    }
                    else
                    {
                        lblStatus.Text = lErr ?? "Falha ao aplicar layout no Player.";
                    }
                };
                lStack.Children.Add(btnSaveLayout);

                lCard.Child = lStack;
                layoutHost.Children.Add(lCard);
                rebuildPreview();
                fetchSnapshotAsync();

                Task.Run(() =>
                {
                    TotemConfigResponse cfg;
                    string gErr;
                    if (api.GetTotemConfig(out cfg, out gErr) && cfg != null)
                    {
                        dlg.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (isClosed) return;
                            selectedLayout = ScreenLayoutHelper.Normalize(cfg.ScreenLayout);
                            chkShowQr.IsChecked = cfg.RssShowQrCode;
                            chkAlwaysWeather.IsChecked = cfg.LayoutAlwaysShowWeather;
                            txtExtraCard.Text = cfg.LayoutExtraText ?? string.Empty;
                            if (!string.IsNullOrWhiteSpace(cfg.WeatherCity)) previewCity = cfg.WeatherCity.Trim();
                            rebuildPreview();
                        }));
                    }
                });
            };

            loadFromPlayerAsync = async () =>
            {
                if (isClosed || isBatch || api == null) return;
                btnRefresh.IsEnabled = false;
                lblStatus.Text = "Consultando Player...";
                ScheduledAlertsResponse resp = null;
                string err = null;
                bool ok = await Task.Run(() => api.GetAlerts(out resp, out err));
                if (isClosed) return;
                btnRefresh.IsEnabled = true;

                if (ok && resp != null)
                {
                    lastResp = resp;
                    int qCount = resp.QueuedAlerts != null ? resp.QueuedAlerts.Count : 0;
                    int sCount = resp.ScheduledAlerts != null ? resp.ScheduledAlerts.Count : 0;
                    tabSched.Content = string.Format("Agendados ({0})", sCount);
                    lblStatus.Text = string.Format("{0} ativo · {1} na fila · {2} agendado(s)", resp.ActiveAlert != null ? 1 : 0, qCount, sCount);
                }
                else
                {
                    lblStatus.Text = err ?? "Falha ao consultar alertas.";
                }
                renderActiveAndQueue();
                renderScheduled();
            };

            btnRefresh.Click += (s, e) => loadFromPlayerAsync();

            dlg.Loaded += (s, e) =>
            {
                switchTab();
                rebuildSendTags();
                rebuildQuickTemplatesAndRecent();
                updateSendPreview();
                renderTemplates();
                renderTags();
                renderDefaults();
                renderWeatherSettings();
                renderRssSettings();
                renderLayoutSettings();
                if (!isBatch) loadFromPlayerAsync();
            };

            UiStyles.ApplyNotionChrome(dlg, dlg.Title, root, true, true);
            dlg.ShowDialog();
            return batchResult;
        }

        private static bool ShowScheduleEditorModal(
            Window owner,
            SyncApiClient api,
            string playerName,
            EmergencyAlertRequest source,
            bool isEdit,
            out EmergencyAlertRequest savedResult)
        {
            savedResult = null;
            bool done = false;
            var defaults = AlertLibraryStore.GetDefaults();

            var dlg = new Window
            {
                Title = isEdit ? "Editar Aviso Agendado" : "Novo Aviso Agendado",
                Width = 540,
                Height = 600,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = owner,
                Background = Theme.WindowBg,
                Foreground = Theme.TextPrimary,
                Icon = UiStyles.GetAppIcon(),
                ShowInTaskbar = false
            };
            UiStyles.ApplyNotionWindowDefaults(dlg);

            var root = new Grid { Margin = new Thickness(14, 12, 14, 12) };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var st = new StackPanel();
            st.Children.Add(MakeFieldLabel("TÍTULO (OPCIONAL)"));
            var txtTitle = new TextBox
            {
                Height = 28,
                Text = source != null ? (source.Title ?? string.Empty) : (defaults.DefaultTitlePrefix ?? string.Empty),
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 0, 8)
            };
            st.Children.Add(txtTitle);

            st.Children.Add(MakeFieldLabel("MENSAGEM (OBRIGATÓRIA)"));
            var txtMsg = new TextBox
            {
                Height = 80,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalContentAlignment = VerticalAlignment.Top,
                Padding = new Thickness(8, 6, 8, 6),
                Text = source != null ? (source.Message ?? string.Empty) : string.Empty,
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 0, 8)
            };
            st.Children.Add(txtMsg);

            st.Children.Add(MakeFieldLabel("MODO E SEVERIDADE"));
            var msRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            bool isFs = source != null
                ? string.Equals(source.Mode, "fullscreen", StringComparison.OrdinalIgnoreCase)
                : string.Equals(defaults.DefaultMode, "fullscreen", StringComparison.OrdinalIgnoreCase);
            string initSev = source != null ? (source.Severity ?? "info") : (defaults.DefaultSeverity ?? "info");
            var radT = MakeTabRadio("Ed_Mode", "Faixa Rolante", !isFs);
            var radF = MakeTabRadio("Ed_Mode", "Tela Cheia", isFs);
            var radI = MakeTabRadio("Ed_Sev", "Informativo", initSev == "info");
            var radW = MakeTabRadio("Ed_Sev", "Aviso", initSev == "warning");
            var radC = MakeTabRadio("Ed_Sev", "Crítico", initSev == "critical");
            msRow.Children.Add(radT);
            msRow.Children.Add(radF);
            msRow.Children.Add(radI);
            msRow.Children.Add(radW);
            msRow.Children.Add(radC);
            st.Children.Add(msRow);

            st.Children.Add(MakeFieldLabel("DURAÇÃO (MINUTOS, 0 = MANUAL)"));
            int initMins = source != null ? (source.DurationSeconds / 60) : Math.Max(1, defaults.DefaultDurationSeconds / 60);
            var txtMins = new TextBox
            {
                Width = 90,
                Height = 28,
                HorizontalAlignment = HorizontalAlignment.Left,
                Text = initMins.ToString(CultureInfo.InvariantCulture),
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 0, 8)
            };
            st.Children.Add(txtMins);

            st.Children.Add(MakeFieldLabel("DATA E HORÁRIO (LOCAL, ATÉ 14 DIAS)"));
            DateTime selectedLocal = DateTime.Now.AddMinutes(10);
            DateTime parsedUtc;
            if (source != null && !string.IsNullOrWhiteSpace(source.ScheduledStartUtc) &&
                DateTime.TryParse(source.ScheduledStartUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out parsedUtc))
            {
                selectedLocal = parsedUtc.ToLocalTime();
            }

            var dtCard = new Border
            {
                Background = Theme.PanelAltBrush,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var dtDock = new DockPanel();
            var btnPickDt = UiStyles.CreateGhostButton("Escolher Data / Hora", 26, UiStyles.IconClock);
            btnPickDt.FontSize = 10.5;
            DockPanel.SetDock(btnPickDt, Dock.Right);
            dtDock.Children.Add(btnPickDt);
            var lblDt = new TextBlock
            {
                Text = selectedLocal.ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.InvariantCulture),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.AccentLabelBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            dtDock.Children.Add(lblDt);
            dtCard.Child = dtDock;
            st.Children.Add(dtCard);

            btnPickDt.Click += (s, e) =>
            {
                DateTime chosen;
                if (ThemedDateTimePicker.ShowDialog(dlg, selectedLocal, DateTime.Today, DateTime.Today.AddDays(14), out chosen))
                {
                    selectedLocal = chosen;
                    lblDt.Text = selectedLocal.ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.InvariantCulture);
                }
            };

            st.Children.Add(MakeFieldLabel("QR CODE OPCIONAL (URL)"));
            var txtQr = new TextBox
            {
                Height = 28,
                Text = source != null ? (source.QrUrl ?? string.Empty) : string.Empty,
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 0, 8)
            };
            st.Children.Add(txtQr);

            st.Children.Add(MakeFieldLabel("TAGS"));
            var selTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (source != null && source.Tags != null)
            {
                for (int i = 0; i < source.Tags.Count; i++) selTags.Add(source.Tags[i]);
            }
            var tagsWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var knownTags = AlertLibraryStore.ListTags();
            for (int i = 0; i < knownTags.Count; i++)
            {
                string t = knownTags[i];
                var chk = new CheckBox { Content = t, IsChecked = selTags.Contains(t), Style = UiStyles.CreateNotionCheckBoxStyle(), Margin = new Thickness(0, 0, 8, 4), Foreground = Theme.TextPrimary };
                chk.Checked += (s, e) => selTags.Add(t);
                chk.Unchecked += (s, e) => selTags.Remove(t);
                tagsWrap.Children.Add(chk);
            }
            st.Children.Add(tagsWrap);

            var lblErr = new TextBlock { Foreground = Theme.DangerBrush, FontSize = 11, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
            st.Children.Add(lblErr);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = st };
            Grid.SetRow(scroll, 0);
            root.Children.Add(scroll);

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            var btnCancel = UiStyles.CreateGhostButton("Cancelar", 28);
            btnCancel.IsCancel = true;
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.Click += (s, e) => dlg.Close();
            var btnSave = UiStyles.CreatePrimaryButton(isEdit ? "Revisar e Salvar" : "Revisar e Agendar", 28, UiStyles.IconCheck);
            btnSave.IsDefault = true;
            btnRow.Children.Add(btnCancel);
            btnRow.Children.Add(btnSave);
            Grid.SetRow(btnRow, 1);
            root.Children.Add(btnRow);

            EmergencyAlertRequest pendingResult = null;
            btnSave.Click += async (s, e) =>
            {
                lblErr.Visibility = Visibility.Collapsed;
                string msg = txtMsg.Text != null ? txtMsg.Text.Trim() : string.Empty;
                if (msg.Length == 0) { lblErr.Text = "Informe a mensagem."; lblErr.Visibility = Visibility.Visible; return; }

                int mins;
                if (!int.TryParse((txtMins.Text ?? string.Empty).Trim(), out mins) || mins < 0)
                {
                    lblErr.Text = "Duração inválida."; lblErr.Visibility = Visibility.Visible; return;
                }

                if (selectedLocal <= DateTime.Now)
                {
                    lblErr.Text = "Escolha uma data/hora no futuro."; lblErr.Visibility = Visibility.Visible; return;
                }

                string qr = txtQr.Text != null ? txtQr.Text.Trim() : string.Empty;
                string qrErr;
                if (!QrCodeGenerator.IsSupportedUrl(qr, out qrErr))
                {
                    lblErr.Text = qrErr; lblErr.Visibility = Visibility.Visible; return;
                }

                string sev = radC.IsChecked == true ? "critical" : (radW.IsChecked == true ? "warning" : "info");
                var req = new EmergencyAlertRequest
                {
                    AlertId = (isEdit && source != null) ? source.AlertId : null,
                    Title = txtTitle.Text != null ? txtTitle.Text.Trim() : string.Empty,
                    Message = msg,
                    Mode = radF.IsChecked == true ? "fullscreen" : "ticker",
                    Severity = sev,
                    DurationSeconds = mins * 60,
                    ScheduledStartUtc = selectedLocal.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                    QrUrl = qr,
                    Tags = new List<string>(selTags),
                    Priority = sev == "critical" ? 1 : 0
                };

                if (!EmergencyAlertDialog.ShowReviewConfirmationModal(dlg, req, playerName, selectedLocal, EmergencyAlertDialog.FormatDurationShort(req.DurationSeconds)))
                {
                    return;
                }

                btnSave.IsEnabled = false;
                string apiMsg = null;
                string apiErr = null;
                bool ok = await Task.Run(() => api.SendOrScheduleAlert(req, out apiMsg, out apiErr));
                if (ok)
                {
                    pendingResult = req;
                    done = true;
                    dlg.Close();
                }
                else
                {
                    btnSave.IsEnabled = true;
                    lblErr.Text = apiErr ?? "Falha ao salvar agendamento.";
                    lblErr.Visibility = Visibility.Visible;
                }
            };

            UiStyles.ApplyNotionChrome(dlg, dlg.Title, root, false, false);
            dlg.ShowDialog();
            savedResult = pendingResult;
            return done;
        }

        private static bool ShowTemplateEditorModal(Window owner, SavedAlertTemplate existing)
        {
            bool saved = false;
            var dlg = new Window
            {
                Title = existing == null ? "Novo Modelo Salvo" : "Editar Modelo Salvo",
                Width = 480,
                Height = 500,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = owner,
                Background = Theme.WindowBg,
                Foreground = Theme.TextPrimary,
                Icon = UiStyles.GetAppIcon(),
                ShowInTaskbar = false
            };
            UiStyles.ApplyNotionWindowDefaults(dlg);

            var root = new Grid { Margin = new Thickness(14, 12, 14, 12) };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var st = new StackPanel();
            st.Children.Add(MakeFieldLabel("NOME DO MODELO (BOTÃO RÁPIDO)"));
            var txtName = new TextBox { Height = 28, Text = existing != null ? existing.Name : string.Empty, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 8) };
            st.Children.Add(txtName);

            st.Children.Add(MakeFieldLabel("TÍTULO (OPCIONAL)"));
            var txtTitle = new TextBox { Height = 28, Text = existing != null ? existing.Title : string.Empty, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 8) };
            st.Children.Add(txtTitle);

            st.Children.Add(MakeFieldLabel("MENSAGEM"));
            var txtMsg = new TextBox { Height = 95, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(8, 6, 8, 6), Text = existing != null ? existing.Message : string.Empty, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 8) };
            st.Children.Add(txtMsg);

            st.Children.Add(MakeFieldLabel("MODO E SEVERIDADE"));
            var msRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            bool isFs = existing != null && string.Equals(existing.Mode, "fullscreen", StringComparison.OrdinalIgnoreCase);
            string sev = existing != null ? (existing.Severity ?? "info") : "info";
            var radT = MakeTabRadio("Tpl_Mode", "Faixa Rolante", !isFs);
            var radF = MakeTabRadio("Tpl_Mode", "Tela Cheia", isFs);
            var radI = MakeTabRadio("Tpl_Sev", "Informativo", sev == "info");
            var radW = MakeTabRadio("Tpl_Sev", "Aviso", sev == "warning");
            var radC = MakeTabRadio("Tpl_Sev", "Crítico", sev == "critical");
            msRow.Children.Add(radT); msRow.Children.Add(radF); msRow.Children.Add(radI); msRow.Children.Add(radW); msRow.Children.Add(radC);
            st.Children.Add(msRow);

            st.Children.Add(MakeFieldLabel("DURAÇÃO PADRÃO (MINUTOS)"));
            int minsInit = existing != null && existing.DurationSeconds > 0 ? Math.Max(1, existing.DurationSeconds / 60) : 3;
            var txtMins = new TextBox { Width = 80, Height = 28, HorizontalAlignment = HorizontalAlignment.Left, Text = minsInit.ToString(CultureInfo.InvariantCulture), Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 8) };
            st.Children.Add(txtMins);

            st.Children.Add(MakeFieldLabel("QR CODE OPCIONAL (URL)"));
            var txtQr = new TextBox { Height = 28, Text = existing != null ? (existing.QrUrl ?? string.Empty) : string.Empty, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 8) };
            st.Children.Add(txtQr);

            var lblTplErr = new TextBlock { Foreground = Theme.DangerBrush, FontSize = 11, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 2, 0, 4) };
            st.Children.Add(lblTplErr);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = st };
            Grid.SetRow(scroll, 0);
            root.Children.Add(scroll);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            var btnCancel = UiStyles.CreateGhostButton("Cancelar", 28);
            btnCancel.IsCancel = true;
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.Click += (s, e) => dlg.Close();
            var btnSave = UiStyles.CreatePrimaryButton("Salvar Modelo", 28, UiStyles.IconCheck);
            btnSave.IsDefault = true;
            btnSave.Click += (s, e) =>
            {
                lblTplErr.Visibility = Visibility.Collapsed;
                string tplName = txtName.Text != null ? txtName.Text.Trim() : string.Empty;
                string tplMsg = txtMsg.Text != null ? txtMsg.Text.Trim() : string.Empty;
                if (tplName.Length == 0)
                {
                    lblTplErr.Text = "Informe o nome do modelo.";
                    lblTplErr.Visibility = Visibility.Visible;
                    txtName.Focus();
                    return;
                }
                if (tplMsg.Length == 0)
                {
                    lblTplErr.Text = "Informe a mensagem do modelo.";
                    lblTplErr.Visibility = Visibility.Visible;
                    txtMsg.Focus();
                    return;
                }
                string qrUrl = txtQr.Text != null ? txtQr.Text.Trim() : string.Empty;
                string qrErr;
                if (!QrCodeGenerator.IsSupportedUrl(qrUrl, out qrErr))
                {
                    lblTplErr.Text = qrErr;
                    lblTplErr.Visibility = Visibility.Visible;
                    txtQr.Focus();
                    return;
                }
                int mins;
                if (!int.TryParse((txtMins.Text ?? string.Empty).Trim(), out mins) || mins < 1) mins = 3;
                string sVal = radC.IsChecked == true ? "critical" : (radW.IsChecked == true ? "warning" : "info");
                AlertLibraryStore.UpsertTemplate(new SavedAlertTemplate
                {
                    Id = existing != null ? existing.Id : null,
                    Name = tplName,
                    Title = txtTitle.Text,
                    Message = tplMsg,
                    Mode = radF.IsChecked == true ? "fullscreen" : "ticker",
                    Severity = sVal,
                    DurationSeconds = mins * 60,
                    QrUrl = qrUrl,
                    Tags = existing != null ? existing.Tags : new List<string>()
                });
                saved = true;
                dlg.Close();
            };
            btns.Children.Add(btnCancel);
            btns.Children.Add(btnSave);
            Grid.SetRow(btns, 1);
            root.Children.Add(btns);

            UiStyles.ApplyNotionChrome(dlg, dlg.Title, root, false, false);
            dlg.ShowDialog();
            return saved;
        }

        private static RadioButton MakeTabRadio(string group, string text, bool isChecked)
        {
            return new RadioButton
            {
                GroupName = group,
                Content = text,
                IsChecked = isChecked,
                Height = 26,
                Padding = new Thickness(10, 3, 10, 3),
                Margin = new Thickness(0, 0, 4, 2),
                Style = UiStyles.CreateModeSegmentStyle()
            };
        }

        private static Border MakePill(string text, Color bg, Color fg)
        {
            var b = UiStyles.CreateBadge(text, bg, fg, 9.5, new Thickness(6, 1.5, 6, 1.5));
            b.Margin = new Thickness(0, 0, 5, 2);
            return b;
        }

        private static TextBlock MakeFieldLabel(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 4)
            };
        }
    }
}
