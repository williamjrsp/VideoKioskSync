using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VideoKioskSync
{
    /// <summary>
    /// Central de Avisos local do Player (Enviar Agora, Ativos & Fila, Agendados com Editar/Antecipar/Cancelar).
    /// Reutiliza ScheduledAlertStore, KioskPlayerWindow, QrCodeGenerator e ThemedDateTimePicker.
    /// </summary>
    public static class LocalAlertCenterWindow
    {
        public static void Show(Window owner, Func<KioskPlayerWindow> getKiosk, string playerName, Action<string, bool> onNotify)
        {
            string safeName = string.IsNullOrWhiteSpace(playerName) ? "VKS Player" : playerName.Trim();

            var dlg = new Window
            {
                Title = string.Format("Central de Avisos Local — {0}", safeName),
                Width = 860,
                Height = 650,
                MinWidth = 720,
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
            navStack.Children.Add(tabSend);
            navStack.Children.Add(tabActive);
            navStack.Children.Add(tabSched);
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

            contentHost.Children.Add(viewSend);
            contentHost.Children.Add(viewActive);
            contentHost.Children.Add(viewSched);

            var activeHost = new StackPanel();
            viewActive.Content = activeHost;

            var schedHost = new StackPanel();
            viewSched.Content = schedHost;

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
            };
            tabSend.Checked += (s, e) => switchTab();
            tabActive.Checked += (s, e) => switchTab();
            tabSched.Checked += (s, e) => switchTab();

            // ==================== ABA 1: ENVIAR AGORA ====================
            var sendCols = new Grid();
            sendCols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            sendCols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            sendCols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.85, GridUnitType.Star) });

            var sendLeftCard = UiStyles.CreateCard(new Thickness(12, 10, 12, 12), 6);
            var sendLeft = new StackPanel();

            sendLeft.Children.Add(MakeFieldLabel("TÍTULO (OPCIONAL)"));
            var txtTitle = new TextBox { Height = 28, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 8) };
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
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 0, 8)
            };
            sendLeft.Children.Add(txtMsg);

            sendLeft.Children.Add(MakeFieldLabel("MODO E SEVERIDADE"));
            var msRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var radTicker = MakeTabRadio("LA_Mode", "Faixa Rolante", true);
            var radFs = MakeTabRadio("LA_Mode", "Tela Cheia", false);
            radFs.Margin = new Thickness(0, 0, 12, 2);
            var radInfo = MakeTabRadio("LA_Sev", "Informativo", true);
            var radWarn = MakeTabRadio("LA_Sev", "Aviso", false);
            var radCrit = MakeTabRadio("LA_Sev", "Crítico", false);
            msRow.Children.Add(radTicker);
            msRow.Children.Add(radFs);
            msRow.Children.Add(radInfo);
            msRow.Children.Add(radWarn);
            msRow.Children.Add(radCrit);
            sendLeft.Children.Add(msRow);

            sendLeft.Children.Add(MakeFieldLabel("DURAÇÃO (MINUTOS, 0 = MANUAL)"));
            var durWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var txtMins = new TextBox
            {
                Text = "3",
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
                Brush fg = btnSubmit.Foreground ?? Theme.TextPrimary;
                UiStyles.SetButtonIconText(btnSubmit, UiStyles.IconClock, "Agendar Aviso", fg, 11, false);
            };
            chkSched.Unchecked += (s, e) =>
            {
                inlineSchedBox.Visibility = Visibility.Collapsed;
                Brush fg = btnSubmit.Foreground ?? Theme.TextPrimary;
                UiStyles.SetButtonIconText(btnSubmit, UiStyles.IconAlert, "Exibir Agora", fg, 11, false);
            };

            sendLeftCard.Child = sendLeft;
            Grid.SetColumn(sendLeftCard, 0);
            sendCols.Children.Add(sendLeftCard);

            // Prévia ao vivo
            var previewCard = UiStyles.CreateCard(new Thickness(12, 10, 12, 10), 6);
            previewCard.VerticalAlignment = VerticalAlignment.Top;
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
            Grid.SetColumn(previewCard, 2);
            sendCols.Children.Add(previewCard);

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
                lblPrevMsg.Text = m.Length > 0 ? m : "Digite a mensagem ao lado...";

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

            txtTitle.TextChanged += (s, e) => updatePreview();
            txtMsg.TextChanged += (s, e) => updatePreview();
            txtQr.TextChanged += (s, e) => updatePreview();
            radInfo.Checked += (s, e) => updatePreview();
            radWarn.Checked += (s, e) => updatePreview();
            radCrit.Checked += (s, e) => updatePreview();

            Action refreshLists = null;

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
                    lblStatus.Text = "Aviso enviado para a tela do Player.";
                    if (onNotify != null) onNotify("Aviso exibido no Player.", false);
                }

                txtTitle.Text = string.Empty;
                txtMsg.Text = string.Empty;
                if (refreshLists != null) refreshLists();
            };

            Action<EmergencyAlertRequest, bool> openEditor = (source, isEdit) =>
            {
                if (ShowScheduleEditorModal(dlg, source, isEdit))
                {
                    lblStatus.Text = isEdit ? "Agendamento atualizado." : "Aviso agendado.";
                    if (refreshLists != null) refreshLists();
                }
            };

            refreshLists = () =>
            {
                var kiosk = getKiosk != null ? getKiosk() : null;
                var active = (kiosk != null && !kiosk.IsClosingOrClosed) ? kiosk.GetActiveAlert() : null;
                var queued = (kiosk != null && !kiosk.IsClosingOrClosed) ? kiosk.GetQueuedAlerts() : new List<EmergencyAlertRequest>();
                var sched = ScheduledAlertStore.ListAll();

                tabActive.Content = queued.Count > 0 ? string.Format("Ativos & Fila ({0})", (active != null ? 1 : 0) + queued.Count) : "Ativos & Fila";
                tabSched.Content = string.Format("Agendados ({0})", sched.Count);
                lblStatus.Text = string.Format("{0} ativo · {1} na fila · {2} agendado(s)", active != null ? 1 : 0, queued.Count, sched.Count);

                // Render Ativos & Fila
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
                    st.Children.Add(pills);
                    if (!string.IsNullOrWhiteSpace(active.Title))
                    {
                        st.Children.Add(new TextBlock { Text = active.Title, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary, Margin = new Thickness(0, 0, 0, 3) });
                    }
                    st.Children.Add(new TextBlock { Text = active.Message ?? string.Empty, FontSize = 12, Foreground = Theme.TextSecondaryBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });

                    var btnClear = UiStyles.CreateDangerButton(queued.Count > 0 ? "Encerrar e Avançar Fila" : "Encerrar Alerta Ativo", 28, UiStyles.IconStop);
                    btnClear.HorizontalAlignment = HorizontalAlignment.Left;
                    btnClear.Click += (s, e) =>
                    {
                        if (kiosk != null && !kiosk.IsClosingOrClosed) kiosk.ClearEmergencyAlert();
                        refreshLists();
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

                // Render Agendados
                schedHost.Children.Clear();
                var topBar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
                var btnNew = UiStyles.CreatePrimaryButton("Novo Agendamento", 28, UiStyles.IconClock);
                btnNew.Click += (s, e) => openEditor(null, false);
                DockPanel.SetDock(btnNew, Dock.Right);
                topBar.Children.Add(btnNew);
                topBar.Children.Add(UiStyles.CreateSectionHeader("AVISOS AGENDADOS", UiStyles.IconClock, Theme.TextSecondaryBrush));
                schedHost.Children.Add(topBar);

                if (sched.Count == 0)
                {
                    schedHost.Children.Add(new TextBlock { Text = "Nenhum aviso agendado.", FontSize = 12, Foreground = Theme.TextMutedBrush });
                }
                else
                {
                    for (int i = 0; i < sched.Count; i++)
                    {
                        var item = sched[i];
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
                            var dr = UiStyles.ShowThemedMessage(
                                dlg,
                                "Exibir este aviso agora na tela do Player?\n\nSim = Enviar agora e remover o agendamento original\nNão = Manter agendado sem enviar",
                                "Antecipar Aviso",
                                MessageBoxButton.YesNo,
                                MessageBoxImage.Question);
                            if (dr != MessageBoxResult.Yes) return;
                            var k = getKiosk != null ? getKiosk() : null;
                            if (k == null || k.IsClosingOrClosed)
                            {
                                UiStyles.ShowThemedMessage(dlg, "Abra o modo Tela Cheia (Kiosk) para exibir avisos.", "Player", MessageBoxButton.OK, MessageBoxImage.Warning);
                                return;
                            }
                            k.ShowEmergencyAlert(item);
                            ScheduledAlertStore.Remove(id);
                            refreshLists();
                        };
                        acts.Children.Add(btnNow);

                        var btnEdit = UiStyles.CreateGhostButton("Editar", 24);
                        btnEdit.FontSize = 10.5;
                        btnEdit.Margin = new Thickness(0, 0, 5, 0);
                        btnEdit.Click += (s, e) => openEditor(item, true);
                        acts.Children.Add(btnEdit);

                        var btnCancel = UiStyles.CreateDangerButton("Cancelar", 24, UiStyles.IconClose);
                        btnCancel.FontSize = 10.5;
                        btnCancel.Click += (s, e) => { ScheduledAlertStore.Remove(id); refreshLists(); };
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

                        if (!string.IsNullOrWhiteSpace(item.Title))
                        {
                            st.Children.Add(new TextBlock { Text = item.Title, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary });
                        }
                        st.Children.Add(new TextBlock { Text = item.Message ?? string.Empty, FontSize = 11.5, Foreground = Theme.TextSecondaryBrush, TextWrapping = TextWrapping.Wrap });
                        card.Child = st;
                        schedHost.Children.Add(card);
                    }
                }
            };

            btnRefresh.Click += (s, e) => refreshLists();
            dlg.Loaded += (s, e) => { updatePreview(); refreshLists(); };

            UiStyles.ApplyNotionChrome(dlg, dlg.Title, root, true, true);
            dlg.ShowDialog();
        }

        private static bool ShowScheduleEditorModal(Window owner, EmergencyAlertRequest source, bool isEdit)
        {
            bool saved = false;
            var dlg = new Window
            {
                Title = isEdit ? "Editar Aviso Agendado" : "Novo Aviso Agendado",
                Width = 500,
                Height = 520,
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
                if (!int.TryParse((txtMins.Text ?? string.Empty).Trim(), out mins) || mins < 0) { lblErr.Text = "Duração inválida."; lblErr.Visibility = Visibility.Visible; return; }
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
