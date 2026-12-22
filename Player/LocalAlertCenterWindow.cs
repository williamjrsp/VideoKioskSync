using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VideoKioskSync
{
    /// <summary>
    /// Central de Avisos local do Player com paridade completa com o Remote:
    /// Enviar Agora (modelos rápidos, tags, prévia ao vivo, enviados recentemente),
    /// Ativos & Fila, Agendados (filtro por tags, QR, editar, antecipar), Modelos, Tags e Padrão.
    /// </summary>
    public static class LocalAlertCenterWindow
    {
        public static void Show(Window owner, Func<KioskPlayerWindow> getKiosk, string playerName, Action<string, bool> onNotify)
        {
            string safeName = string.IsNullOrWhiteSpace(playerName) ? "VKS Player" : playerName.Trim();
            var defaults = AlertLibraryStore.GetDefaults();
            var sendSelectedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string activeTagFilter = string.Empty;

            var dlg = new Window
            {
                Title = string.Format("Central de Avisos Local — {0}", safeName),
                Width = 940,
                Height = 690,
                MinWidth = 760,
                MinHeight = 520,
                WindowStartupLocation = (owner != null && owner.IsLoaded) ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Background = Theme.WindowBg,
                Foreground = Theme.TextPrimary,
                Icon = UiStyles.GetAppIcon(),
                ShowInTaskbar = false
            };
            if (owner != null && owner.IsLoaded) dlg.Owner = owner;
            UiStyles.ApplyNotionWindowDefaults(dlg);

            var root = new Grid { Margin = new Thickness(14, 12, 14, 12) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Top Nav Tabs
            var navDock = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var btnRefresh = UiStyles.CreateGhostButton("Recarregar", 28, UiStyles.IconRefresh);
            btnRefresh.FontSize = 11;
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
            var tabSend = MakeTabRadio("LocalAlert_Tab", "Enviar Agora", true);
            var tabActive = MakeTabRadio("LocalAlert_Tab", "Ativos & Fila", false);
            var tabSched = MakeTabRadio("LocalAlert_Tab", "Agendados", false);
            var tabTemplates = MakeTabRadio("LocalAlert_Tab", "Modelos", false);
            var tabTags = MakeTabRadio("LocalAlert_Tab", "Tags", false);
            var tabDefaults = MakeTabRadio("LocalAlert_Tab", "Padrão", false);

            navStack.Children.Add(tabSend);
            navStack.Children.Add(tabActive);
            navStack.Children.Add(tabSched);
            navStack.Children.Add(tabTemplates);
            navStack.Children.Add(tabTags);
            navStack.Children.Add(tabDefaults);
            navBar.Child = navStack;
            navDock.Children.Add(navBar);
            Grid.SetRow(navDock, 0);
            root.Children.Add(navDock);

            // Content host
            var contentHost = new Grid();
            Grid.SetRow(contentHost, 1);
            root.Children.Add(contentHost);

            var viewSend = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0) };
            var viewActive = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0), Visibility = Visibility.Collapsed };
            var viewSched = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0), Visibility = Visibility.Collapsed };
            var viewTemplates = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0), Visibility = Visibility.Collapsed };
            var viewTags = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0), Visibility = Visibility.Collapsed };
            var viewDefaults = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0), Visibility = Visibility.Collapsed };

            contentHost.Children.Add(viewSend);
            contentHost.Children.Add(viewActive);
            contentHost.Children.Add(viewSched);
            contentHost.Children.Add(viewTemplates);
            contentHost.Children.Add(viewTags);
            contentHost.Children.Add(viewDefaults);

            var activeHost = new StackPanel();
            viewActive.Content = activeHost;
            var schedHost = new StackPanel();
            viewSched.Content = schedHost;
            var templatesHost = new StackPanel();
            viewTemplates.Content = templatesHost;
            var tagsHost = new StackPanel();
            viewTags.Content = tagsHost;
            var defaultsHost = new StackPanel();
            viewDefaults.Content = defaultsHost;

            // Footer
            var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var btnClose = UiStyles.CreateGhostButton("Fechar", 28);
            btnClose.MinWidth = 82;
            btnClose.IsCancel = true;
            btnClose.Click += (s, e) => dlg.Close();
            DockPanel.SetDock(btnClose, Dock.Right);
            footer.Children.Add(btnClose);

            var lblStatus = new TextBlock
            {
                Text = "Pronto.",
                FontSize = 11,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            footer.Children.Add(lblStatus);
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);

            Action switchTab = () =>
            {
                viewSend.Visibility = tabSend.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                viewActive.Visibility = tabActive.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                viewSched.Visibility = tabSched.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                viewTemplates.Visibility = tabTemplates.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                viewTags.Visibility = tabTags.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                viewDefaults.Visibility = tabDefaults.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            };
            tabSend.Checked += (s, e) => switchTab();
            tabActive.Checked += (s, e) => switchTab();
            tabSched.Checked += (s, e) => switchTab();
            tabTemplates.Checked += (s, e) => switchTab();
            tabTags.Checked += (s, e) => switchTab();
            tabDefaults.Checked += (s, e) => switchTab();

            // ==================== ABA 1: ENVIAR AGORA ====================
            var sendCols = new Grid();
            sendCols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            sendCols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            sendCols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.85, GridUnitType.Star) });

            var sendLeftCard = UiStyles.CreateCard(new Thickness(12, 10, 12, 12), 6);
            var sendLeft = new StackPanel();

            sendLeft.Children.Add(MakeFieldLabel("MODELOS RÁPIDOS (1 CLIQUE)"));
            var quickTplWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            sendLeft.Children.Add(quickTplWrap);

            sendLeft.Children.Add(MakeFieldLabel("TÍTULO (OPCIONAL)"));
            var txtTitle = new TextBox
            {
                Height = 28,
                Text = defaults.DefaultTitlePrefix ?? string.Empty,
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 0, 8)
            };
            sendLeft.Children.Add(txtTitle);

            sendLeft.Children.Add(MakeFieldLabel("MENSAGEM (OBRIGATÓRIA)"));
            var txtMsg = new TextBox
            {
                Height = 84,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalContentAlignment = VerticalAlignment.Top,
                Padding = new Thickness(8, 6, 8, 6),
                Text = defaults.DefaultSignature ?? string.Empty,
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 0, 8)
            };
            sendLeft.Children.Add(txtMsg);

            sendLeft.Children.Add(MakeFieldLabel("MODO E SEVERIDADE"));
            bool defFs = string.Equals(defaults.DefaultMode, "fullscreen", StringComparison.OrdinalIgnoreCase);
            string defSev = (defaults.DefaultSeverity ?? "info").ToLowerInvariant();
            var msRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var radTicker = MakeTabRadio("LA_Mode", "Faixa Rolante", !defFs);
            var radFs = MakeTabRadio("LA_Mode", "Tela Cheia", defFs);
            radFs.Margin = new Thickness(0, 0, 12, 2);
            var radInfo = MakeTabRadio("LA_Sev", "Informativo", defSev != "warning" && defSev != "critical");
            var radWarn = MakeTabRadio("LA_Sev", "Aviso", defSev == "warning");
            var radCrit = MakeTabRadio("LA_Sev", "Crítico", defSev == "critical");
            msRow.Children.Add(radTicker);
            msRow.Children.Add(radFs);
            msRow.Children.Add(radInfo);
            msRow.Children.Add(radWarn);
            msRow.Children.Add(radCrit);
            sendLeft.Children.Add(msRow);

            sendLeft.Children.Add(MakeFieldLabel("DURAÇÃO (MINUTOS, 0 = MANUAL)"));
            var durWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            int defMins = defaults.DefaultDurationSeconds <= 0 ? 0 : Math.Max(1, (int)Math.Ceiling(defaults.DefaultDurationSeconds / 60.0));
            var txtMins = new TextBox
            {
                Text = defMins.ToString(CultureInfo.InvariantCulture),
                Width = 56,
                Height = 26,
                MaxLength = 4,
                FontFamily = new FontFamily("Consolas"),
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 6, 4)
            };
            durWrap.Children.Add(txtMins);
            int[] quickMins = new int[] { 1, 3, 5, 15, 30 };
            for (int i = 0; i < quickMins.Length; i++)
            {
                int mVal = quickMins[i];
                var chip = UiStyles.CreateGhostButton(string.Format("{0}m", mVal), 26);
                chip.FontSize = 10.5;
                chip.Padding = new Thickness(8, 0, 8, 0);
                chip.Margin = new Thickness(0, 0, 4, 4);
                chip.Click += (cs, ce) => { txtMins.Text = mVal.ToString(CultureInfo.InvariantCulture); };
                durWrap.Children.Add(chip);
            }
            sendLeft.Children.Add(durWrap);

            sendLeft.Children.Add(MakeFieldLabel("QR CODE OPCIONAL (URL)"));
            var txtQr = new TextBox { Height = 28, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 8) };
            sendLeft.Children.Add(txtQr);

            sendLeft.Children.Add(MakeFieldLabel("TAGS"));
            var sendTagsWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            sendLeft.Children.Add(sendTagsWrap);

            var chkSched = new CheckBox
            {
                Content = "Agendar disparo único (até 14 dias)",
                Style = UiStyles.CreateNotionCheckBoxStyle(),
                FontSize = 11.5,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 2, 0, 6)
            };
            sendLeft.Children.Add(chkSched);

            DateTime inlineSchedLocal = DateTime.Now.AddMinutes(10);
            var inlineSchedBox = new Border
            {
                Background = Theme.PanelAltBrush,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 8),
                Visibility = Visibility.Collapsed
            };
            var inlineDock = new DockPanel();
            var btnPickDt = UiStyles.CreateGhostButton("Alterar Data / Hora", 26, UiStyles.IconClock);
            btnPickDt.FontSize = 10.5;
            DockPanel.SetDock(btnPickDt, Dock.Right);
            inlineDock.Children.Add(btnPickDt);
            var lblInlineDt = new TextBlock
            {
                Text = inlineSchedLocal.ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.InvariantCulture),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.AccentLabelBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            inlineDock.Children.Add(lblInlineDt);
            inlineSchedBox.Child = inlineDock;
            sendLeft.Children.Add(inlineSchedBox);

            btnPickDt.Click += (s, e) =>
            {
                DateTime chosen;
                if (ThemedDateTimePicker.ShowDialog(dlg, inlineSchedLocal, DateTime.Today, DateTime.Today.AddDays(14), out chosen))
                {
                    inlineSchedLocal = chosen;
                    lblInlineDt.Text = inlineSchedLocal.ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.InvariantCulture);
                }
            };

            var lblErr = new TextBlock
            {
                FontSize = 11,
                Foreground = Theme.DangerBrush,
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 2, 0, 6)
            };
            sendLeft.Children.Add(lblErr);

            var btnSubmit = UiStyles.CreatePrimaryButton("Exibir Agora", 30, UiStyles.IconAlert);
            btnSubmit.HorizontalAlignment = HorizontalAlignment.Right;
            btnSubmit.MinWidth = 150;
            btnSubmit.IsDefault = true;
            sendLeft.Children.Add(btnSubmit);

            chkSched.Checked += (s, e) =>
            {
                inlineSchedBox.Visibility = Visibility.Visible;
                UiStyles.SetButtonIconText(btnSubmit, UiStyles.IconClock, "Agendar Aviso", btnSubmit.Foreground ?? Theme.TextPrimary, 11, false);
            };
            chkSched.Unchecked += (s, e) =>
            {
                inlineSchedBox.Visibility = Visibility.Collapsed;
                UiStyles.SetButtonIconText(btnSubmit, UiStyles.IconAlert, "Exibir Agora", btnSubmit.Foreground ?? Theme.TextPrimary, 11, false);
            };

            sendLeftCard.Child = sendLeft;
            Grid.SetColumn(sendLeftCard, 0);
            sendCols.Children.Add(sendLeftCard);

            // Coluna Direita: Prévia + Enviados Recentemente
            var sendRight = new StackPanel();
            var previewCard = UiStyles.CreateCard(new Thickness(12, 10, 12, 10), 6);
            previewCard.Margin = new Thickness(0, 0, 0, 10);
            var previewInner = new StackPanel();
            previewInner.Children.Add(UiStyles.CreateSectionHeader("PRÉVIA NA TELA", UiStyles.IconMonitor, Theme.TextSecondaryBrush));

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
            var imgQrPreview = new Image { Width = 48, Height = 48, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(imgQrPreview, BitmapScalingMode.NearestNeighbor);
            qrPreviewBox.Child = imgQrPreview;
            DockPanel.SetDock(qrPreviewBox, Dock.Right);
            previewRow.Children.Add(qrPreviewBox);

            var previewText = new StackPanel();
            var lblBadge = UiStyles.CreateBadge("INFORMATIVO", GetSevTint("info"), Theme.AccentLabel, 9.5, new Thickness(6, 2, 6, 2));
            lblBadge.HorizontalAlignment = HorizontalAlignment.Left;
            lblBadge.Margin = new Thickness(0, 0, 0, 5);
            previewText.Children.Add(lblBadge);

            var lblPrevTitle = new TextBlock { FontSize = 12, FontWeight = FontWeights.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
            previewText.Children.Add(lblPrevTitle);
            var lblPrevMsg = new TextBlock { FontSize = 11.5, Foreground = Theme.Brush(Color.FromRgb(226, 232, 240)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            previewText.Children.Add(lblPrevMsg);
            previewRow.Children.Add(previewText);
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

            Grid.SetColumn(sendRight, 2);
            sendCols.Children.Add(sendRight);
            viewSend.Content = sendCols;

            Func<string> getSev = () => radCrit.IsChecked == true ? "critical" : (radWarn.IsChecked == true ? "warning" : "info");
            Action updatePreview = () =>
            {
                string sev = getSev();
                var bt = lblBadge.Child as TextBlock;
                if (bt != null) { bt.Text = GetSevLabel(sev).ToUpperInvariant(); bt.Foreground = Theme.Brush(GetSevColor(sev)); }
                lblBadge.Background = Theme.Brush(GetSevTint(sev));

                string t = txtTitle.Text != null ? txtTitle.Text.Trim() : string.Empty;
                lblPrevTitle.Text = t;
                lblPrevTitle.Visibility = t.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

                string m = txtMsg.Text != null ? txtMsg.Text.Trim() : string.Empty;
                lblPrevMsg.Text = m.Length > 0 ? m : "Digite a mensagem ao lado ou escolha um modelo...";

                string qrErr;
                string qrTxt = txtQr.Text != null ? txtQr.Text.Trim() : string.Empty;
                if (qrTxt.Length > 0 && QrCodeGenerator.IsSupportedUrl(qrTxt, out qrErr))
                {
                    var bmp = QrCodeGenerator.CreateBitmapSource(qrTxt, 96);
                    imgQrPreview.Source = bmp;
                    qrPreviewBox.Visibility = bmp != null ? Visibility.Visible : Visibility.Collapsed;
                }
                else
                {
                    qrPreviewBox.Visibility = Visibility.Collapsed;
                }
            };

            Action rebuildSendTags = () =>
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
                    var chk = new CheckBox
                    {
                        Content = t,
                        IsChecked = sendSelectedTags.Contains(t),
                        Style = UiStyles.CreateNotionCheckBoxStyle(),
                        Margin = new Thickness(0, 0, 8, 4),
                        FontSize = 11,
                        Foreground = Theme.TextPrimary
                    };
                    chk.Checked += (s, e) => sendSelectedTags.Add(t);
                    chk.Unchecked += (s, e) => sendSelectedTags.Remove(t);
                    sendTagsWrap.Children.Add(chk);
                }
            };

            Action<EmergencyAlertRequest> loadIntoSendForm = req =>
            {
                if (req == null) return;
                txtTitle.Text = req.Title ?? string.Empty;
                txtMsg.Text = req.Message ?? string.Empty;
                radFs.IsChecked = string.Equals(req.Mode, "fullscreen", StringComparison.OrdinalIgnoreCase);
                radTicker.IsChecked = !radFs.IsChecked;
                string sev = (req.Severity ?? "info").ToLowerInvariant();
                radCrit.IsChecked = sev == "critical";
                radWarn.IsChecked = sev == "warning";
                radInfo.IsChecked = sev != "critical" && sev != "warning";
                txtMins.Text = req.DurationSeconds <= 0 ? "0" : Math.Max(1, (int)Math.Ceiling(req.DurationSeconds / 60.0)).ToString(CultureInfo.InvariantCulture);
                txtQr.Text = req.QrUrl ?? string.Empty;
                sendSelectedTags.Clear();
                if (req.Tags != null)
                {
                    for (int i = 0; i < req.Tags.Count; i++) sendSelectedTags.Add(req.Tags[i]);
                }
                rebuildSendTags();
                updatePreview();
                tabSend.IsChecked = true;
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
                        btnUse.Click += (s, e) => loadIntoSendForm(h.Request);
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
                                rebuildQuickTemplatesAndRecent();
                                lblStatus.Text = "Mensagem removida do histórico recente.";
                            }
                        };
                        actionsPanel.Children.Add(btnDeleteRecent);

                        row.Children.Add(actionsPanel);
                        row.Children.Add(new TextBlock
                        {
                            Text = prev,
                            FontSize = 11,
                            Foreground = Theme.TextSecondaryBrush,
                            VerticalAlignment = VerticalAlignment.Center,
                            TextTrimming = TextTrimming.CharacterEllipsis
                        });
                        recentStack.Children.Add(row);
                    }
                }
            };

            btnClearRecent.Click += (s, e) =>
            {
                if (UiStyles.ShowThemedMessage(
                    dlg,
                    "Deseja apagar todas as mensagens da lista de enviados recentemente?",
                    "Limpar Enviados Recentemente",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

                int removed = AlertLibraryStore.ClearHistory();
                rebuildQuickTemplatesAndRecent();
                lblStatus.Text = removed > 0 ? string.Format("{0} mensagem(ns) removida(s).", removed) : "Histórico já está vazio.";
            };

            txtTitle.TextChanged += (s, e) => updatePreview();
            txtMsg.TextChanged += (s, e) => updatePreview();
            txtQr.TextChanged += (s, e) => updatePreview();
            radInfo.Checked += (s, e) => updatePreview();
            radWarn.Checked += (s, e) => updatePreview();
            radCrit.Checked += (s, e) => updatePreview();

            Action refreshAll = null;

            btnSubmit.Click += (s, e) =>
            {
                lblErr.Visibility = Visibility.Collapsed;
                string msg = txtMsg.Text != null ? txtMsg.Text.Trim() : string.Empty;
                if (msg.Length == 0) { lblErr.Text = "Digite a mensagem."; lblErr.Visibility = Visibility.Visible; txtMsg.Focus(); return; }

                int mins;
                if (!int.TryParse((txtMins.Text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out mins) || mins < 0 || mins > 1440)
                {
                    lblErr.Text = "Duração inválida (0 a 1440 min)."; lblErr.Visibility = Visibility.Visible; return;
                }

                string qr = txtQr.Text != null ? txtQr.Text.Trim() : string.Empty;
                string qrErr;
                if (!QrCodeGenerator.IsSupportedUrl(qr, out qrErr))
                {
                    lblErr.Text = qrErr; lblErr.Visibility = Visibility.Visible; return;
                }

                string sev = getSev();
                var req = new EmergencyAlertRequest
                {
                    Title = txtTitle.Text != null ? txtTitle.Text.Trim() : string.Empty,
                    Message = msg,
                    Mode = radFs.IsChecked == true ? "fullscreen" : "ticker",
                    Severity = sev,
                    DurationSeconds = mins * 60,
                    QrUrl = qr,
                    Tags = new List<string>(sendSelectedTags),
                    Priority = sev == "critical" ? 1 : 0
                };

                if (chkSched.IsChecked == true)
                {
                    if (inlineSchedLocal <= DateTime.Now)
                    {
                        lblErr.Text = "Escolha uma data e horário no futuro."; lblErr.Visibility = Visibility.Visible; return;
                    }
                    req.ScheduledStartUtc = inlineSchedLocal.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
                    string sErr;
                    if (!ScheduledAlertStore.AddOrUpdate(req, out sErr))
                    {
                        lblErr.Text = sErr ?? "Falha ao agendar."; lblErr.Visibility = Visibility.Visible; return;
                    }
                    AlertLibraryStore.RecordSent(req, safeName);
                    lblStatus.Text = "Aviso agendado com sucesso.";
                    if (onNotify != null) onNotify("Aviso agendado com sucesso.", false);
                }
                else
                {
                    var kiosk = getKiosk != null ? getKiosk() : null;
                    if (kiosk == null || kiosk.IsClosingOrClosed)
                    {
                        lblErr.Text = "Abra o modo Tela Cheia (Kiosk) para exibir avisos."; lblErr.Visibility = Visibility.Visible; return;
                    }
                    kiosk.ShowEmergencyAlert(req);
                    AlertLibraryStore.RecordSent(req, safeName);
                    lblStatus.Text = "Aviso enviado para a tela do Player.";
                    if (onNotify != null) onNotify("Aviso exibido no Player.", false);
                }

                txtTitle.Text = string.Empty;
                txtMsg.Text = string.Empty;
                if (refreshAll != null) refreshAll();
            };

            Action<EmergencyAlertRequest, bool> openScheduleEditor = (source, isEdit) =>
            {
                if (ShowScheduleEditorModal(dlg, source, isEdit))
                {
                    lblStatus.Text = isEdit ? "Agendamento atualizado." : "Aviso agendado.";
                    if (refreshAll != null) refreshAll();
                }
            };

            Action renderActive = () =>
            {
                var kiosk = getKiosk != null ? getKiosk() : null;
                var active = (kiosk != null && !kiosk.IsClosingOrClosed) ? kiosk.GetActiveAlert() : null;
                var queued = (kiosk != null && !kiosk.IsClosingOrClosed) ? kiosk.GetQueuedAlerts() : new List<EmergencyAlertRequest>();

                tabActive.Content = queued.Count > 0 ? string.Format("Ativos & Fila ({0})", (active != null ? 1 : 0) + queued.Count) : "Ativos & Fila";

                activeHost.Children.Clear();
                activeHost.Children.Add(UiStyles.CreateSectionHeader("ALERTA ATIVO AGORA", UiStyles.IconAlert, Theme.TextSecondaryBrush));
                if (active != null)
                {
                    Color sc = GetSevColor(active.Severity);
                    Color stTint = GetSevTint(active.Severity);
                    var card = new Border
                    {
                        Background = Theme.Brush(stTint),
                        BorderBrush = Theme.Brush(Color.FromArgb(145, sc.R, sc.G, sc.B)),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(6),
                        Padding = new Thickness(12, 10, 12, 10),
                        Margin = new Thickness(0, 8, 0, 14)
                    };
                    var st = new StackPanel();
                    var pills = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
                    pills.Children.Add(MakePill(GetSevLabel(active.Severity), stTint, sc));
                    pills.Children.Add(MakePill(active.Mode == "fullscreen" ? "Tela Cheia" : "Faixa Rolante", Theme.Neutral, Theme.TextSecondary));
                    pills.Children.Add(MakePill(FormatDur(active.DurationSeconds), Theme.Neutral, Theme.TextSecondary));
                    if (!string.IsNullOrWhiteSpace(active.QrUrl)) pills.Children.Add(MakePill("QR", Theme.Neutral, Theme.AccentLabel));
                    st.Children.Add(pills);
                    if (!string.IsNullOrWhiteSpace(active.Title))
                        st.Children.Add(new TextBlock { Text = active.Title, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary, Margin = new Thickness(0, 0, 0, 3) });
                    st.Children.Add(new TextBlock { Text = active.Message ?? string.Empty, FontSize = 12, Foreground = Theme.TextSecondaryBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });

                    var btnClear = UiStyles.CreateDangerButton(queued.Count > 0 ? "Encerrar e Avançar Fila" : "Encerrar Alerta Ativo", 28, UiStyles.IconStop);
                    btnClear.HorizontalAlignment = HorizontalAlignment.Left;
                    btnClear.Click += (s, e) =>
                    {
                        if (kiosk != null && !kiosk.IsClosingOrClosed) kiosk.ClearEmergencyAlert();
                        if (refreshAll != null) refreshAll();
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

                activeHost.Children.Add(UiStyles.CreateSectionHeader(string.Format("FILA DE EXIBIÇÃO ({0})", queued.Count), UiStyles.IconClock, Theme.TextSecondaryBrush));
                if (queued.Count == 0)
                {
                    activeHost.Children.Add(new TextBlock { Text = "Nenhum informativo aguardando na fila.", FontSize = 11.5, Foreground = Theme.TextMutedBrush, Margin = new Thickness(2, 8, 2, 0) });
                }
                else
                {
                    for (int i = 0; i < queued.Count; i++)
                    {
                        var q = queued[i];
                        var row = UiStyles.CreateCard(new Thickness(10, 8, 10, 8), 6);
                        row.Margin = new Thickness(0, 6, 0, 0);
                        var qs = new StackPanel();
                        qs.Children.Add(new TextBlock { Text = string.Format("#{0} · {1} · {2}", i + 1, GetSevLabel(q.Severity), FormatDur(q.DurationSeconds)), FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = Theme.AccentLabelBrush });
                        if (!string.IsNullOrWhiteSpace(q.Title)) qs.Children.Add(new TextBlock { Text = q.Title, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary });
                        qs.Children.Add(new TextBlock { Text = q.Message ?? string.Empty, FontSize = 11.5, Foreground = Theme.TextSecondaryBrush, TextWrapping = TextWrapping.Wrap });
                        row.Child = qs;
                        activeHost.Children.Add(row);
                    }
                }
            };

            Action renderScheduled = null;
            renderScheduled = () =>
            {
                var allSched = ScheduledAlertStore.ListAll();
                tabSched.Content = string.Format("Agendados ({0})", allSched.Count);
                schedHost.Children.Clear();

                var topBar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
                var btnNew = UiStyles.CreatePrimaryButton("Novo Agendamento", 28, UiStyles.IconClock);
                btnNew.Click += (s, e) => openScheduleEditor(null, false);
                DockPanel.SetDock(btnNew, Dock.Right);
                topBar.Children.Add(btnNew);
                topBar.Children.Add(UiStyles.CreateSectionHeader("AVISOS AGENDADOS", UiStyles.IconClock, Theme.TextSecondaryBrush));
                schedHost.Children.Add(topBar);

                // Filtro por Tags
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
                        Text = string.IsNullOrEmpty(activeTagFilter) ? "Nenhum aviso agendado." : ("Nenhum aviso agendado com a tag #" + activeTagFilter + "."),
                        FontSize = 12,
                        Foreground = Theme.TextMutedBrush
                    });
                    return;
                }

                for (int i = 0; i < filtered.Count; i++)
                {
                    var item = filtered[i];
                    var card = UiStyles.CreateCard(new Thickness(12, 10, 12, 10), 6);
                    card.Margin = new Thickness(0, 0, 0, 8);
                    var st = new StackPanel();
                    var hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
                    var acts = new StackPanel { Orientation = Orientation.Horizontal };
                    DockPanel.SetDock(acts, Dock.Right);

                    string id = item.AlertId;
                    var btnNow = UiStyles.CreatePrimaryButton("Enviar Agora", 24, UiStyles.IconPlay);
                    btnNow.FontSize = 10.5;
                    btnNow.Margin = new Thickness(0, 0, 5, 0);
                    btnNow.Click += (s, e) =>
                    {
                        var choice = ShowSendNowChoiceModal(dlg, item);
                        if (choice == MessageBoxResult.Cancel) return;
                        var k = getKiosk != null ? getKiosk() : null;
                        if (k == null || k.IsClosingOrClosed)
                        {
                            UiStyles.ShowThemedMessage(dlg, "Abra o modo Tela Cheia (Kiosk) para exibir avisos.", "Player", MessageBoxButton.OK, MessageBoxImage.Warning);
                            return;
                        }
                        var imm = new EmergencyAlertRequest
                        {
                            Title = item.Title,
                            Message = item.Message,
                            Mode = item.Mode,
                            Severity = item.Severity,
                            DurationSeconds = item.DurationSeconds,
                            QrUrl = item.QrUrl,
                            Tags = item.Tags != null ? new List<string>(item.Tags) : new List<string>(),
                            Priority = string.Equals(item.Severity, "critical", StringComparison.OrdinalIgnoreCase) ? 1 : 0
                        };
                        k.ShowEmergencyAlert(imm);
                        AlertLibraryStore.RecordSent(imm, safeName);
                        if (choice == MessageBoxResult.Yes)
                        {
                            ScheduledAlertStore.Remove(id);
                            lblStatus.Text = "Aviso enviado agora e agendamento removido.";
                        }
                        else
                        {
                            lblStatus.Text = "Aviso enviado agora (agendamento mantido).";
                        }
                        if (refreshAll != null) refreshAll();
                    };
                    acts.Children.Add(btnNow);

                    var btnEdit = UiStyles.CreateGhostButton("Editar", 24);
                    btnEdit.FontSize = 10.5;
                    btnEdit.Margin = new Thickness(0, 0, 5, 0);
                    btnEdit.Click += (s, e) => openScheduleEditor(item, true);
                    acts.Children.Add(btnEdit);

                    var btnCancel = UiStyles.CreateDangerButton("Cancelar", 24, UiStyles.IconClose);
                    btnCancel.FontSize = 10.5;
                    btnCancel.Click += (s, e) => { ScheduledAlertStore.Remove(id); if (refreshAll != null) refreshAll(); };
                    acts.Children.Add(btnCancel);

                    hdr.Children.Add(acts);
                    hdr.Children.Add(new TextBlock
                    {
                        Text = FormatUtcAsLocal(item.ScheduledStartUtc),
                        FontSize = 12,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Theme.AccentLabelBrush,
                        VerticalAlignment = VerticalAlignment.Center
                    });
                    st.Children.Add(hdr);

                    var pills = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
                    pills.Children.Add(MakePill(GetSevLabel(item.Severity), GetSevTint(item.Severity), GetSevColor(item.Severity)));
                    pills.Children.Add(MakePill(item.Mode == "fullscreen" ? "Tela Cheia" : "Faixa Rolante", Theme.Neutral, Theme.TextSecondary));
                    pills.Children.Add(MakePill(FormatDur(item.DurationSeconds), Theme.Neutral, Theme.TextSecondary));
                    if (!string.IsNullOrWhiteSpace(item.QrUrl)) pills.Children.Add(MakePill("QR", Theme.Neutral, Theme.AccentLabel));
                    if (item.Tags != null)
                    {
                        for (int ti = 0; ti < item.Tags.Count; ti++)
                            pills.Children.Add(MakePill("#" + item.Tags[ti], Theme.Neutral, Theme.TextSecondary));
                    }
                    st.Children.Add(pills);

                    if (!string.IsNullOrWhiteSpace(item.Title))
                        st.Children.Add(new TextBlock { Text = item.Title, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary });
                    st.Children.Add(new TextBlock { Text = item.Message ?? string.Empty, FontSize = 11.5, Foreground = Theme.TextSecondaryBrush, TextWrapping = TextWrapping.Wrap });
                    card.Child = st;
                    schedHost.Children.Add(card);
                }
            };

            // ==================== ABA 4: MODELOS ====================
            Action renderTemplates = null;
            renderTemplates = () =>
            {
                templatesHost.Children.Clear();
                var topBar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
                var btnNewTpl = UiStyles.CreatePrimaryButton("Novo Modelo", 28, UiStyles.IconSave);
                btnNewTpl.Click += (s, e) =>
                {
                    if (ShowTemplateEditorModal(dlg, null))
                    {
                        rebuildQuickTemplatesAndRecent();
                        renderTemplates();
                        lblStatus.Text = "Modelo salvo.";
                    }
                };
                DockPanel.SetDock(btnNewTpl, Dock.Right);
                topBar.Children.Add(btnNewTpl);
                topBar.Children.Add(UiStyles.CreateSectionHeader("MODELOS SALVOS (REAPROVEITAMENTO EM 1 CLIQUE)", UiStyles.IconFile, Theme.TextSecondaryBrush));
                templatesHost.Children.Add(topBar);

                var list = AlertLibraryStore.ListTemplates();
                if (list.Count == 0)
                {
                    templatesHost.Children.Add(new TextBlock { Text = "Nenhum modelo salvo ainda. Clique em \"Novo Modelo\" para criar.", FontSize = 12, Foreground = Theme.TextMutedBrush });
                    return;
                }

                for (int i = 0; i < list.Count; i++)
                {
                    var tpl = list[i];
                    var card = UiStyles.CreateCard(new Thickness(12, 10, 12, 10), 6);
                    card.Margin = new Thickness(0, 0, 0, 8);
                    var st = new StackPanel();
                    var hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
                    var acts = new StackPanel { Orientation = Orientation.Horizontal };
                    DockPanel.SetDock(acts, Dock.Right);

                    var btnUse = UiStyles.CreatePrimaryButton("Usar", 24, UiStyles.IconPlay);
                    btnUse.FontSize = 10.5;
                    btnUse.Margin = new Thickness(0, 0, 5, 0);
                    btnUse.Click += (s, e) =>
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
                    };
                    acts.Children.Add(btnUse);

                    var btnEdit = UiStyles.CreateGhostButton("Editar", 24);
                    btnEdit.FontSize = 10.5;
                    btnEdit.Margin = new Thickness(0, 0, 5, 0);
                    btnEdit.Click += (s, e) =>
                    {
                        if (ShowTemplateEditorModal(dlg, tpl))
                        {
                            rebuildQuickTemplatesAndRecent();
                            renderTemplates();
                            lblStatus.Text = "Modelo atualizado.";
                        }
                    };
                    acts.Children.Add(btnEdit);

                    string tplId = tpl.Id;
                    var btnDel = UiStyles.CreateDangerButton("Excluir", 24, UiStyles.IconTrash);
                    btnDel.FontSize = 10.5;
                    btnDel.Click += (s, e) =>
                    {
                        if (UiStyles.ShowThemedMessage(dlg, "Excluir o modelo \"" + tpl.Name + "\"?", "Excluir Modelo", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                        AlertLibraryStore.RemoveTemplate(tplId);
                        rebuildQuickTemplatesAndRecent();
                        renderTemplates();
                    };
                    acts.Children.Add(btnDel);

                    hdr.Children.Add(acts);
                    hdr.Children.Add(new TextBlock { Text = tpl.Name, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary, VerticalAlignment = VerticalAlignment.Center });
                    st.Children.Add(hdr);

                    var pills = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
                    pills.Children.Add(MakePill(GetSevLabel(tpl.Severity), GetSevTint(tpl.Severity), GetSevColor(tpl.Severity)));
                    pills.Children.Add(MakePill(tpl.Mode == "fullscreen" ? "Tela Cheia" : "Faixa Rolante", Theme.Neutral, Theme.TextSecondary));
                    pills.Children.Add(MakePill(FormatDur(tpl.DurationSeconds), Theme.Neutral, Theme.TextSecondary));
                    if (!string.IsNullOrWhiteSpace(tpl.QrUrl)) pills.Children.Add(MakePill("QR", Theme.Neutral, Theme.AccentLabel));
                    if (tpl.Tags != null)
                    {
                        for (int ti = 0; ti < tpl.Tags.Count; ti++)
                            pills.Children.Add(MakePill("#" + tpl.Tags[ti], Theme.Neutral, Theme.TextSecondary));
                    }
                    st.Children.Add(pills);
                    st.Children.Add(new TextBlock { Text = tpl.Message ?? string.Empty, FontSize = 11.5, Foreground = Theme.TextSecondaryBrush, TextWrapping = TextWrapping.Wrap });
                    card.Child = st;
                    templatesHost.Children.Add(card);
                }
            };

            // ==================== ABA 5: TAGS ====================
            Action renderTags = null;
            renderTags = () =>
            {
                tagsHost.Children.Clear();
                tagsHost.Children.Add(UiStyles.CreateSectionHeader("GERENCIAR TAGS", UiStyles.IconTag, Theme.TextSecondaryBrush));

                var addRow = new DockPanel { Margin = new Thickness(0, 10, 0, 12) };
                var btnAdd = UiStyles.CreatePrimaryButton("Adicionar Tag", 28, UiStyles.IconTag);
                DockPanel.SetDock(btnAdd, Dock.Right);
                addRow.Children.Add(btnAdd);
                var txtNewTag = new TextBox { Height = 28, Margin = new Thickness(0, 0, 8, 0), Style = UiStyles.CreateModernTextBoxStyle() };
                addRow.Children.Add(txtNewTag);
                tagsHost.Children.Add(addRow);

                btnAdd.Click += (s, e) =>
                {
                    string v = txtNewTag.Text != null ? txtNewTag.Text.Trim() : string.Empty;
                    if (v.Length == 0) return;
                    AlertLibraryStore.AddTag(v);
                    txtNewTag.Text = string.Empty;
                    rebuildSendTags();
                    renderScheduled();
                    renderTags();
                };

                var tags = AlertLibraryStore.ListTags();
                if (tags.Count == 0)
                {
                    tagsHost.Children.Add(new TextBlock { Text = "Nenhuma tag cadastrada ainda.", FontSize = 12, Foreground = Theme.TextMutedBrush });
                    return;
                }

                for (int i = 0; i < tags.Count; i++)
                {
                    string tag = tags[i];
                    var row = UiStyles.CreateCard(new Thickness(10, 7, 10, 7), 6);
                    row.Margin = new Thickness(0, 0, 0, 6);
                    var dock = new DockPanel();
                    var acts = new StackPanel { Orientation = Orientation.Horizontal };
                    DockPanel.SetDock(acts, Dock.Right);

                    var txtRename = new TextBox { Text = tag, Width = 160, Height = 24, FontSize = 11, Margin = new Thickness(0, 0, 6, 0), Style = UiStyles.CreateModernTextBoxStyle() };
                    var btnRen = UiStyles.CreateGhostButton("Renomear", 24);
                    btnRen.FontSize = 10.5;
                    btnRen.Margin = new Thickness(0, 0, 5, 0);
                    btnRen.Click += (s, e) =>
                    {
                        string next = txtRename.Text != null ? txtRename.Text.Trim() : string.Empty;
                        if (next.Length > 0 && AlertLibraryStore.RenameTag(tag, next))
                        {
                            rebuildSendTags();
                            renderScheduled();
                            renderTemplates();
                            renderTags();
                            lblStatus.Text = string.Format("Tag renomeada para #{0}.", next);
                        }
                    };
                    var btnDel = UiStyles.CreateDangerButton("Excluir", 24, UiStyles.IconTrash);
                    btnDel.FontSize = 10.5;
                    btnDel.Click += (s, e) =>
                    {
                        AlertLibraryStore.RemoveTag(tag);
                        sendSelectedTags.Remove(tag);
                        if (string.Equals(activeTagFilter, tag, StringComparison.OrdinalIgnoreCase)) activeTagFilter = string.Empty;
                        rebuildSendTags();
                        renderScheduled();
                        renderTags();
                    };
                    acts.Children.Add(txtRename);
                    acts.Children.Add(btnRen);
                    acts.Children.Add(btnDel);

                    dock.Children.Add(acts);
                    dock.Children.Add(new TextBlock { Text = "#" + tag, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.AccentLabelBrush, VerticalAlignment = VerticalAlignment.Center });
                    row.Child = dock;
                    tagsHost.Children.Add(row);
                }
            };

            // ==================== ABA 6: PADRÃO ====================
            Action renderDefaults = () =>
            {
                defaultsHost.Children.Clear();
                var cur = AlertLibraryStore.GetDefaults();
                var card = UiStyles.CreateCard(new Thickness(14, 12, 14, 14), 6);
                var st = new StackPanel();
                st.Children.Add(UiStyles.CreateSectionHeader("CONTROLE DE MENSAGEM PADRÃO (PREENCHIMENTO AUTOMÁTICO)", UiStyles.IconSliders, Theme.TextSecondaryBrush));
                st.Children.Add(new TextBlock
                {
                    Text = "Estes valores preenchem automaticamente o formulário ao abrir a Central de Avisos.",
                    FontSize = 11.5,
                    Foreground = Theme.TextSecondaryBrush,
                    Margin = new Thickness(0, 6, 0, 12)
                });

                st.Children.Add(MakeFieldLabel("MODO E SEVERIDADE PADRÃO"));
                bool isFsDef = string.Equals(cur.DefaultMode, "fullscreen", StringComparison.OrdinalIgnoreCase);
                string sevDef = (cur.DefaultSeverity ?? "info").ToLowerInvariant();
                var ms = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
                var rdT = MakeTabRadio("LD_Mode", "Faixa Rolante", !isFsDef);
                var rdF = MakeTabRadio("LD_Mode", "Tela Cheia", isFsDef);
                rdF.Margin = new Thickness(0, 0, 12, 2);
                var rdI = MakeTabRadio("LD_Sev", "Informativo", sevDef != "warning" && sevDef != "critical");
                var rdW = MakeTabRadio("LD_Sev", "Aviso", sevDef == "warning");
                var rdC = MakeTabRadio("LD_Sev", "Crítico", sevDef == "critical");
                ms.Children.Add(rdT); ms.Children.Add(rdF); ms.Children.Add(rdI); ms.Children.Add(rdW); ms.Children.Add(rdC);
                st.Children.Add(ms);

                st.Children.Add(MakeFieldLabel("DURAÇÃO PADRÃO (MINUTOS, 0 = MANUAL)"));
                int curMins = cur.DefaultDurationSeconds <= 0 ? 0 : Math.Max(1, (int)Math.Ceiling(cur.DefaultDurationSeconds / 60.0));
                var txtDefMins = new TextBox { Width = 80, Height = 28, HorizontalAlignment = HorizontalAlignment.Left, Text = curMins.ToString(CultureInfo.InvariantCulture), Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 10) };
                st.Children.Add(txtDefMins);

                st.Children.Add(MakeFieldLabel("TÍTULO PADRÃO (OPCIONAL)"));
                var txtDefPrefix = new TextBox { Height = 28, Text = cur.DefaultTitlePrefix ?? string.Empty, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 10) };
                st.Children.Add(txtDefPrefix);

                st.Children.Add(MakeFieldLabel("ASSINATURA / RODAPÉ PADRÃO (OPCIONAL)"));
                var txtDefSig = new TextBox { Height = 28, Text = cur.DefaultSignature ?? string.Empty, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 12) };
                st.Children.Add(txtDefSig);

                var btnSaveDef = UiStyles.CreatePrimaryButton("Salvar Padrão", 28, UiStyles.IconSave);
                btnSaveDef.HorizontalAlignment = HorizontalAlignment.Left;
                btnSaveDef.Click += (s, e) =>
                {
                    int dm;
                    if (!int.TryParse((txtDefMins.Text ?? string.Empty).Trim(), out dm) || dm < 0 || dm > 1440) dm = 3;
                    AlertLibraryStore.SaveDefaults(new DefaultAlertSettings
                    {
                        DefaultMode = rdF.IsChecked == true ? "fullscreen" : "ticker",
                        DefaultSeverity = rdC.IsChecked == true ? "critical" : (rdW.IsChecked == true ? "warning" : "info"),
                        DefaultDurationSeconds = dm * 60,
                        DefaultTitlePrefix = txtDefPrefix.Text != null ? txtDefPrefix.Text.Trim() : string.Empty,
                        DefaultSignature = txtDefSig.Text != null ? txtDefSig.Text.Trim() : string.Empty
                    });
                    defaults = AlertLibraryStore.GetDefaults();
                    lblStatus.Text = "Configurações padrão salvas.";
                    if (onNotify != null) onNotify("Padrão de avisos atualizado.", false);
                };
                st.Children.Add(btnSaveDef);
                card.Child = st;
                defaultsHost.Children.Add(card);
            };

            refreshAll = () =>
            {
                rebuildSendTags();
                rebuildQuickTemplatesAndRecent();
                renderActive();
                renderScheduled();
                renderTemplates();
                renderTags();
                renderDefaults();
                var k = getKiosk != null ? getKiosk() : null;
                var act = (k != null && !k.IsClosingOrClosed) ? k.GetActiveAlert() : null;
                var qd = (k != null && !k.IsClosingOrClosed) ? k.GetQueuedAlerts() : new List<EmergencyAlertRequest>();
                var sc = ScheduledAlertStore.ListAll();
                lblStatus.Text = string.Format("{0} ativo · {1} na fila · {2} agendado(s)", act != null ? 1 : 0, qd.Count, sc.Count);
            };

            btnRefresh.Click += (s, e) => refreshAll();
            dlg.Loaded += (s, e) => { updatePreview(); refreshAll(); };

            UiStyles.ApplyNotionChrome(dlg, dlg.Title, root, true, true);
            dlg.ShowDialog();
        }

        private static MessageBoxResult ShowSendNowChoiceModal(Window owner, EmergencyAlertRequest item)
        {
            MessageBoxResult result = MessageBoxResult.Cancel;
            var dlg = new Window
            {
                Title = "Antecipar Aviso Agendado",
                Width = 440,
                Height = 220,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = owner,
                Background = Theme.WindowBg,
                Foreground = Theme.TextPrimary,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false
            };
            UiStyles.ApplyNotionWindowDefaults(dlg);

            var root = new StackPanel { Margin = new Thickness(16, 14, 16, 14) };
            root.Children.Add(new TextBlock
            {
                Text = "Enviar este aviso agora na tela do Player?",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 0, 0, 6)
            });
            root.Children.Add(new TextBlock
            {
                Text = !string.IsNullOrWhiteSpace(item.Title) ? item.Title : (item.Message ?? string.Empty),
                FontSize = 11.5,
                Foreground = Theme.TextSecondaryBrush,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 52,
                Margin = new Thickness(0, 0, 0, 12)
            });

            var chkRemove = new CheckBox
            {
                Content = "Remover o agendamento original após enviar",
                IsChecked = true,
                Style = UiStyles.CreateNotionCheckBoxStyle(),
                FontSize = 11.5,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 0, 0, 14)
            };
            root.Children.Add(chkRemove);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var btnCancel = UiStyles.CreateGhostButton("Cancelar", 28);
            btnCancel.IsCancel = true;
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.Click += (s, e) => { result = MessageBoxResult.Cancel; dlg.Close(); };

            var btnSend = UiStyles.CreatePrimaryButton("Enviar Agora", 28, UiStyles.IconPlay);
            btnSend.IsDefault = true;
            btnSend.Click += (s, e) =>
            {
                result = chkRemove.IsChecked == true ? MessageBoxResult.Yes : MessageBoxResult.No;
                dlg.Close();
            };

            btns.Children.Add(btnCancel);
            btns.Children.Add(btnSend);
            root.Children.Add(btns);

            UiStyles.ApplyNotionChrome(dlg, dlg.Title, root, false, false);
            dlg.ShowDialog();
            return result;
        }

        private static bool ShowTemplateEditorModal(Window owner, SavedAlertTemplate existing)
        {
            bool saved = false;
            var selectedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (existing != null && existing.Tags != null)
            {
                for (int i = 0; i < existing.Tags.Count; i++) selectedTags.Add(existing.Tags[i]);
            }

            var dlg = new Window
            {
                Title = existing != null ? "Editar Modelo" : "Novo Modelo",
                Width = 500,
                Height = 560,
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
            st.Children.Add(MakeFieldLabel("NOME DO MODELO (OBRIGATÓRIO)"));
            var txtName = new TextBox { Height = 28, Text = existing != null ? (existing.Name ?? string.Empty) : string.Empty, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 8) };
            st.Children.Add(txtName);

            st.Children.Add(MakeFieldLabel("TÍTULO DO AVISO (OPCIONAL)"));
            var txtTitle = new TextBox { Height = 28, Text = existing != null ? (existing.Title ?? string.Empty) : string.Empty, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 8) };
            st.Children.Add(txtTitle);

            st.Children.Add(MakeFieldLabel("MENSAGEM (OBRIGATÓRIA)"));
            var txtMsg = new TextBox { Height = 82, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(8, 6, 8, 6), Text = existing != null ? (existing.Message ?? string.Empty) : string.Empty, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 8) };
            st.Children.Add(txtMsg);

            st.Children.Add(MakeFieldLabel("MODO E SEVERIDADE"));
            bool isFs = existing != null && string.Equals(existing.Mode, "fullscreen", StringComparison.OrdinalIgnoreCase);
            string sev = existing != null ? (existing.Severity ?? "info").ToLowerInvariant() : "info";
            var ms = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var radT = MakeTabRadio("LT_Mode", "Faixa Rolante", !isFs);
            var radF = MakeTabRadio("LT_Mode", "Tela Cheia", isFs);
            radF.Margin = new Thickness(0, 0, 12, 2);
            var radI = MakeTabRadio("LT_Sev", "Informativo", sev != "warning" && sev != "critical");
            var radW = MakeTabRadio("LT_Sev", "Aviso", sev == "warning");
            var radC = MakeTabRadio("LT_Sev", "Crítico", sev == "critical");
            ms.Children.Add(radT); ms.Children.Add(radF); ms.Children.Add(radI); ms.Children.Add(radW); ms.Children.Add(radC);
            st.Children.Add(ms);

            st.Children.Add(MakeFieldLabel("DURAÇÃO (MINUTOS, 0 = MANUAL)"));
            int initMins = existing != null ? (existing.DurationSeconds <= 0 ? 0 : Math.Max(1, existing.DurationSeconds / 60)) : 3;
            var txtMins = new TextBox { Width = 84, Height = 28, HorizontalAlignment = HorizontalAlignment.Left, Text = initMins.ToString(CultureInfo.InvariantCulture), Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 8) };
            st.Children.Add(txtMins);

            st.Children.Add(MakeFieldLabel("QR CODE OPCIONAL (URL)"));
            var txtQr = new TextBox { Height = 28, Text = existing != null ? (existing.QrUrl ?? string.Empty) : string.Empty, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 8) };
            st.Children.Add(txtQr);

            var allTags = AlertLibraryStore.ListTags();
            if (allTags.Count > 0)
            {
                st.Children.Add(MakeFieldLabel("TAGS"));
                var tw = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
                for (int i = 0; i < allTags.Count; i++)
                {
                    string t = allTags[i];
                    var chk = new CheckBox { Content = t, IsChecked = selectedTags.Contains(t), Style = UiStyles.CreateNotionCheckBoxStyle(), Margin = new Thickness(0, 0, 8, 4), FontSize = 11, Foreground = Theme.TextPrimary };
                    chk.Checked += (s, e) => selectedTags.Add(t);
                    chk.Unchecked += (s, e) => selectedTags.Remove(t);
                    tw.Children.Add(chk);
                }
                st.Children.Add(tw);
            }

            var lblErr = new TextBlock { Foreground = Theme.DangerBrush, FontSize = 11, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
            st.Children.Add(lblErr);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = st };
            Grid.SetRow(scroll, 0);
            root.Children.Add(scroll);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            var btnCancel = UiStyles.CreateGhostButton("Cancelar", 28);
            btnCancel.IsCancel = true;
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.Click += (s, e) => dlg.Close();
            var btnSave = UiStyles.CreatePrimaryButton("Salvar Modelo", 28, UiStyles.IconSave);
            btnSave.IsDefault = true;
            btnSave.Click += (s, e) =>
            {
                lblErr.Visibility = Visibility.Collapsed;
                string name = txtName.Text != null ? txtName.Text.Trim() : string.Empty;
                string msg = txtMsg.Text != null ? txtMsg.Text.Trim() : string.Empty;
                if (name.Length == 0) { lblErr.Text = "Informe o nome do modelo."; lblErr.Visibility = Visibility.Visible; return; }
                if (msg.Length == 0) { lblErr.Text = "Informe a mensagem."; lblErr.Visibility = Visibility.Visible; return; }
                int mins;
                if (!int.TryParse((txtMins.Text ?? string.Empty).Trim(), out mins) || mins < 0 || mins > 1440) { lblErr.Text = "Duração inválida."; lblErr.Visibility = Visibility.Visible; return; }
                string qr = txtQr.Text != null ? txtQr.Text.Trim() : string.Empty;
                string qrErr;
                if (!QrCodeGenerator.IsSupportedUrl(qr, out qrErr)) { lblErr.Text = qrErr; lblErr.Visibility = Visibility.Visible; return; }

                AlertLibraryStore.UpsertTemplate(new SavedAlertTemplate
                {
                    Id = existing != null ? existing.Id : null,
                    Name = name,
                    Title = txtTitle.Text != null ? txtTitle.Text.Trim() : string.Empty,
                    Message = msg,
                    Mode = radF.IsChecked == true ? "fullscreen" : "ticker",
                    Severity = radC.IsChecked == true ? "critical" : (radW.IsChecked == true ? "warning" : "info"),
                    DurationSeconds = mins * 60,
                    QrUrl = qr,
                    Tags = new List<string>(selectedTags)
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

        private static bool ShowScheduleEditorModal(Window owner, EmergencyAlertRequest source, bool isEdit)
        {
            bool saved = false;
            var selectedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (source != null && source.Tags != null)
            {
                for (int i = 0; i < source.Tags.Count; i++) selectedTags.Add(source.Tags[i]);
            }

            var dlg = new Window
            {
                Title = isEdit ? "Editar Aviso Agendado" : "Novo Aviso Agendado",
                Width = 500,
                Height = 580,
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
            var txtTitle = new TextBox { Height = 28, Text = source != null ? (source.Title ?? string.Empty) : string.Empty, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 8) };
            st.Children.Add(txtTitle);

            st.Children.Add(MakeFieldLabel("MENSAGEM (OBRIGATÓRIA)"));
            var txtMsg = new TextBox { Height = 82, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(8, 6, 8, 6), Text = source != null ? (source.Message ?? string.Empty) : string.Empty, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 8) };
            st.Children.Add(txtMsg);

            st.Children.Add(MakeFieldLabel("MODO E SEVERIDADE"));
            var ms = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            bool isFs = source != null && string.Equals(source.Mode, "fullscreen", StringComparison.OrdinalIgnoreCase);
            string sev = source != null ? (source.Severity ?? "info") : "info";
            var radT = MakeTabRadio("LE_Mode", "Faixa Rolante", !isFs);
            var radF = MakeTabRadio("LE_Mode", "Tela Cheia", isFs);
            radF.Margin = new Thickness(0, 0, 12, 2);
            var radI = MakeTabRadio("LE_Sev", "Informativo", sev == "info");
            var radW = MakeTabRadio("LE_Sev", "Aviso", sev == "warning");
            var radC = MakeTabRadio("LE_Sev", "Crítico", sev == "critical");
            ms.Children.Add(radT); ms.Children.Add(radF); ms.Children.Add(radI); ms.Children.Add(radW); ms.Children.Add(radC);
            st.Children.Add(ms);

            st.Children.Add(MakeFieldLabel("DURAÇÃO (MINUTOS, 0 = MANUAL)"));
            var txtMins = new TextBox { Width = 84, Height = 28, HorizontalAlignment = HorizontalAlignment.Left, Text = source != null ? (source.DurationSeconds / 60).ToString(CultureInfo.InvariantCulture) : "3", Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 8) };
            st.Children.Add(txtMins);

            st.Children.Add(MakeFieldLabel("QR CODE OPCIONAL (URL)"));
            var txtQr = new TextBox { Height = 28, Text = source != null ? (source.QrUrl ?? string.Empty) : string.Empty, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 8) };
            st.Children.Add(txtQr);

            var allTags = AlertLibraryStore.ListTags();
            if (allTags.Count > 0)
            {
                st.Children.Add(MakeFieldLabel("TAGS"));
                var tw = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
                for (int i = 0; i < allTags.Count; i++)
                {
                    string t = allTags[i];
                    var chk = new CheckBox { Content = t, IsChecked = selectedTags.Contains(t), Style = UiStyles.CreateNotionCheckBoxStyle(), Margin = new Thickness(0, 0, 8, 4), FontSize = 11, Foreground = Theme.TextPrimary };
                    chk.Checked += (s, e) => selectedTags.Add(t);
                    chk.Unchecked += (s, e) => selectedTags.Remove(t);
                    tw.Children.Add(chk);
                }
                st.Children.Add(tw);
            }

            st.Children.Add(MakeFieldLabel("DATA E HORÁRIO (LOCAL, ATÉ 14 DIAS)"));
            DateTime selectedLocal = DateTime.Now.AddMinutes(10);
            DateTime parsedUtc;
            if (source != null && ScheduledAlertStore.TryParseUtc(source.ScheduledStartUtc, out parsedUtc)) selectedLocal = parsedUtc.ToLocalTime();

            var dtCard = new Border { Background = Theme.PanelAltBrush, BorderBrush = Theme.BorderBrush, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 8) };
            var dtDock = new DockPanel();
            var btnPick = UiStyles.CreateGhostButton("Escolher Data / Hora", 26, UiStyles.IconClock);
            btnPick.FontSize = 10.5;
            DockPanel.SetDock(btnPick, Dock.Right);
            dtDock.Children.Add(btnPick);
            var lblDt = new TextBlock { Text = selectedLocal.ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.InvariantCulture), FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Theme.AccentLabelBrush, VerticalAlignment = VerticalAlignment.Center };
            dtDock.Children.Add(lblDt);
            dtCard.Child = dtDock;
            st.Children.Add(dtCard);

            btnPick.Click += (s, e) =>
            {
                DateTime chosen;
                if (ThemedDateTimePicker.ShowDialog(dlg, selectedLocal, DateTime.Today, DateTime.Today.AddDays(14), out chosen))
                {
                    selectedLocal = chosen;
                    lblDt.Text = selectedLocal.ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.InvariantCulture);
                }
            };

            var lblErr = new TextBlock { Foreground = Theme.DangerBrush, FontSize = 11, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
            st.Children.Add(lblErr);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = st };
            Grid.SetRow(scroll, 0);
            root.Children.Add(scroll);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            var btnCancel = UiStyles.CreateGhostButton("Cancelar", 28);
            btnCancel.IsCancel = true;
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.Click += (s, e) => dlg.Close();
            var btnSave = UiStyles.CreatePrimaryButton(isEdit ? "Salvar Alterações" : "Agendar", 28, UiStyles.IconCheck);
            btnSave.IsDefault = true;
            btnSave.Click += (s, e) =>
            {
                lblErr.Visibility = Visibility.Collapsed;
                string msg = txtMsg.Text != null ? txtMsg.Text.Trim() : string.Empty;
                if (msg.Length == 0) { lblErr.Text = "Informe a mensagem."; lblErr.Visibility = Visibility.Visible; return; }
                int mins;
                if (!int.TryParse((txtMins.Text ?? string.Empty).Trim(), out mins) || mins < 0 || mins > 1440) { lblErr.Text = "Duração inválida."; lblErr.Visibility = Visibility.Visible; return; }
                string qr = txtQr.Text != null ? txtQr.Text.Trim() : string.Empty;
                string qrErr;
                if (!QrCodeGenerator.IsSupportedUrl(qr, out qrErr)) { lblErr.Text = qrErr; lblErr.Visibility = Visibility.Visible; return; }
                if (selectedLocal <= DateTime.Now) { lblErr.Text = "Escolha uma data/hora no futuro."; lblErr.Visibility = Visibility.Visible; return; }
                string sv = radC.IsChecked == true ? "critical" : (radW.IsChecked == true ? "warning" : "info");
                var req = new EmergencyAlertRequest
                {
                    AlertId = (isEdit && source != null) ? source.AlertId : null,
                    Title = txtTitle.Text != null ? txtTitle.Text.Trim() : string.Empty,
                    Message = msg,
                    Mode = radF.IsChecked == true ? "fullscreen" : "ticker",
                    Severity = sv,
                    DurationSeconds = mins * 60,
                    QrUrl = qr,
                    Tags = new List<string>(selectedTags),
                    ScheduledStartUtc = selectedLocal.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                    Priority = sv == "critical" ? 1 : 0
                };
                string err;
                if (!ScheduledAlertStore.AddOrUpdate(req, out err)) { lblErr.Text = err ?? "Falha ao salvar."; lblErr.Visibility = Visibility.Visible; return; }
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
            return new RadioButton { GroupName = group, Content = text, IsChecked = isChecked, Height = 26, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 4, 2), Style = UiStyles.CreateModeSegmentStyle() };
        }

        private static Border MakePill(string text, Color bg, Color fg)
        {
            var b = UiStyles.CreateBadge(text, bg, fg, 9.5, new Thickness(6, 1.5, 6, 1.5));
            b.Margin = new Thickness(0, 0, 5, 2);
            return b;
        }

        private static TextBlock MakeFieldLabel(string text)
        {
            return new TextBlock { Text = text, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = Theme.TextSecondaryBrush, Margin = new Thickness(0, 0, 0, 4) };
        }

        private static Color GetSevColor(string severity)
        {
            if (string.Equals(severity, "critical", StringComparison.OrdinalIgnoreCase)) return Theme.Danger;
            if (string.Equals(severity, "warning", StringComparison.OrdinalIgnoreCase)) return Theme.Warning;
            return Theme.AccentLabel;
        }

        private static Color GetSevTint(string severity)
        {
            if (string.Equals(severity, "critical", StringComparison.OrdinalIgnoreCase)) return Theme.DangerTint;
            if (string.Equals(severity, "warning", StringComparison.OrdinalIgnoreCase)) return Theme.WarningTint;
            return Color.FromArgb(28, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B);
        }

        private static string GetSevLabel(string severity)
        {
            if (string.Equals(severity, "critical", StringComparison.OrdinalIgnoreCase)) return "Crítico";
            if (string.Equals(severity, "warning", StringComparison.OrdinalIgnoreCase)) return "Aviso";
            return "Informativo";
        }

        private static string FormatDur(int sec)
        {
            if (sec <= 0) return "Manual";
            if (sec % 3600 == 0) return (sec / 3600) + "h";
            if (sec % 60 == 0) return (sec / 60) + " min";
            return sec + "s";
        }

        private static string FormatUtcAsLocal(string isoUtc)
        {
            DateTime dt;
            if (ScheduledAlertStore.TryParseUtc(isoUtc, out dt)) return dt.ToLocalTime().ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.InvariantCulture);
            return isoUtc ?? "-";
        }
    }
}
