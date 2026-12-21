using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VideoKioskSync
{
    public static class EmergencyAlertDialog
    {
        private class AlertComposerControls
        {
            public FrameworkElement RootPanel;
            public TextBox TxtTitle;
            public TextBox TxtMessage;
            public RadioButton RadTicker;
            public RadioButton RadFullscreen;
            public RadioButton RadInfo;
            public RadioButton RadWarning;
            public RadioButton RadCritical;
            public TextBox TxtDurationValue;
            public RadioButton RadMinutes;
            public RadioButton RadHours;
            public CheckBox ChkManualDuration;
            public CheckBox ChkSchedule;
            public DatePicker DpScheduleDate;
            public TextBox TxtScheduleTime;
            public TextBlock LblValidationError;
            public Action SyncStates;
        }

        public static void Show(Window owner, SyncApiClient api, string playerName, bool canEdit, Action<string, bool, bool> onNotify)
        {
            if (api == null)
            {
                if (onNotify != null) onNotify("Conecte-se ao VKS Player antes de gerenciar alertas.", true, false);
                return;
            }

            string safePlayerName = string.IsNullOrWhiteSpace(playerName) ? "VKS Player" : playerName.Trim();

            var dlg = new Window
            {
                Title = string.Format("Aviso Rápido e Emergência — {0}", safePlayerName),
                Width = 860,
                Height = 685,
                MinWidth = 700,
                MinHeight = 560,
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
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var mainCols = new Grid();
            mainCols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            mainCols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            mainCols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.85, GridUnitType.Star) });
            Grid.SetRow(mainCols, 0);
            root.Children.Add(mainCols);

            // LEFT COLUMN: Composer
            var leftCard = UiStyles.CreateCard(new Thickness(12, 10, 12, 12), 6);
            var leftGrid = new Grid();
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var leftHeader = UiStyles.CreateSectionHeader("NOVO AVISO OU ALERTA", UiStyles.IconAlert, Theme.TextSecondaryBrush);
            leftHeader.Margin = new Thickness(0, 0, 0, 8);
            Grid.SetRow(leftHeader, 0);
            leftGrid.Children.Add(leftHeader);

            var composerStack = new StackPanel();
            if (!canEdit)
            {
                var roBanner = new Border
                {
                    Background = Theme.Brush(Theme.WarningTint),
                    BorderBrush = Theme.Brush(Color.FromArgb(110, Theme.Warning.R, Theme.Warning.G, Theme.Warning.B)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 7, 10, 7),
                    Margin = new Thickness(0, 0, 0, 10)
                };
                roBanner.Child = new TextBlock
                {
                    Text = "Modo Observador: você pode visualizar alertas ativos e agendados, mas precisa da sessão de controle para enviar ou encerrar avisos.",
                    FontSize = 11,
                    Foreground = Theme.WarningBrush,
                    TextWrapping = TextWrapping.Wrap
                };
                composerStack.Children.Add(roBanner);
            }

            var composer = BuildComposerForm("SingleAlert");
            if (!canEdit)
            {
                composer.RootPanel.IsEnabled = false;
                composer.RootPanel.Opacity = 0.6;
            }
            composerStack.Children.Add(composer.RootPanel);

            var leftScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(0, 0, 4, 0),
                Content = composerStack
            };
            Grid.SetRow(leftScroll, 1);
            leftGrid.Children.Add(leftScroll);

            var btnSubmit = UiStyles.CreatePrimaryButton("Revisar e Enviar", 32, UiStyles.IconAlert);
            btnSubmit.Margin = new Thickness(0, 10, 0, 0);
            btnSubmit.HorizontalAlignment = HorizontalAlignment.Right;
            btnSubmit.MinWidth = 165;
            btnSubmit.IsDefault = true;
            btnSubmit.IsEnabled = canEdit;
            Grid.SetRow(btnSubmit, 2);
            leftGrid.Children.Add(btnSubmit);

            Action updateSubmitLabel = () =>
            {
                bool isSched = composer.ChkSchedule.IsChecked == true;
                string label = isSched ? "Revisar e Agendar" : "Revisar e Enviar";
                Brush fg = Theme.EnterpriseRemoteMode
                    ? Theme.AccentTextBrush
                    : (Theme.IsDark ? Theme.Brush(Color.FromRgb(209, 250, 229)) : Brushes.White);
                UiStyles.SetButtonIconText(btnSubmit, isSched ? UiStyles.IconClock : UiStyles.IconAlert, label, fg, 11, false);
            };
            composer.ChkSchedule.Checked += (s, e) => updateSubmitLabel();
            composer.ChkSchedule.Unchecked += (s, e) => updateSubmitLabel();
            updateSubmitLabel();

            leftCard.Child = leftGrid;
            Grid.SetColumn(leftCard, 0);
            mainCols.Children.Add(leftCard);

            // RIGHT COLUMN: Live Visual Preview + Active & Scheduled Alerts
            var rightColGrid = new Grid();
            rightColGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rightColGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            rightColGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var livePreviewCard = BuildLiveAlertPreviewCard(composer);
            Grid.SetRow(livePreviewCard, 0);
            rightColGrid.Children.Add(livePreviewCard);

            var rightCard = UiStyles.CreateCard(new Thickness(12, 10, 12, 12), 6);
            var rightGrid = new Grid();
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var rightHeaderDock = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var btnRefresh = UiStyles.CreateGhostButton("Recarregar", 24, UiStyles.IconRefresh);
            btnRefresh.FontSize = 10.5;
            DockPanel.SetDock(btnRefresh, Dock.Right);
            rightHeaderDock.Children.Add(btnRefresh);

            var rightHeaderTitle = UiStyles.CreateSectionHeader("ALERTAS ATIVOS E AGENDADOS", UiStyles.IconBell, Theme.TextSecondaryBrush);
            rightHeaderDock.Children.Add(rightHeaderTitle);
            Grid.SetRow(rightHeaderDock, 0);
            rightGrid.Children.Add(rightHeaderDock);

            var alertsListHost = new StackPanel();
            var rightScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(0, 0, 4, 0),
                Content = alertsListHost
            };
            Grid.SetRow(rightScroll, 1);
            rightGrid.Children.Add(rightScroll);

            rightCard.Child = rightGrid;
            Grid.SetRow(rightCard, 2);
            rightColGrid.Children.Add(rightCard);

            Grid.SetColumn(rightColGrid, 2);
            mainCols.Children.Add(rightColGrid);

            // FOOTER
            var footerDock = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var btnClose = UiStyles.CreateGhostButton("Fechar", 28);
            btnClose.MinWidth = 82;
            btnClose.IsCancel = true;
            btnClose.Click += (s, e) => dlg.Close();
            DockPanel.SetDock(btnClose, Dock.Right);
            footerDock.Children.Add(btnClose);

            var lblStatus = new TextBlock
            {
                Text = "Carregando alertas...",
                FontSize = 11,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            footerDock.Children.Add(lblStatus);
            Grid.SetRow(footerDock, 1);
            root.Children.Add(footerDock);

            bool isClosed = false;
            dlg.Closed += (s, e) => { isClosed = true; };

            Action loadAlertsAsync = null;
            loadAlertsAsync = async () =>
            {
                if (isClosed) return;
                btnRefresh.IsEnabled = false;
                lblStatus.Text = "Consultando alertas no Player...";

                ScheduledAlertsResponse resp = null;
                string err = null;
                bool ok = await Task.Run(() => api.GetAlerts(out resp, out err));
                if (isClosed) return;

                btnRefresh.IsEnabled = true;
                alertsListHost.Children.Clear();

                if (!ok || resp == null)
                {
                    lblStatus.Text = err ?? "Falha ao consultar alertas.";
                    alertsListHost.Children.Add(new TextBlock
                    {
                        Text = err ?? "Não foi possível carregar os alertas do Player.",
                        FontSize = 11.5,
                        Foreground = Theme.DangerBrush,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(2, 6, 2, 6)
                    });
                    return;
                }

                // Active alert section
                alertsListHost.Children.Add(new TextBlock
                {
                    Text = "ALERTA ATIVO AGORA",
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    Foreground = Theme.TextMutedBrush,
                    Margin = new Thickness(0, 2, 0, 6)
                });

                if (resp.ActiveAlert != null)
                {
                    var active = resp.ActiveAlert;
                    Color sevColor = GetSeverityColor(active.Severity);
                    Color sevTint = GetSeverityTint(active.Severity);

                    var activeCard = new Border
                    {
                        Background = Theme.Brush(sevTint),
                        BorderBrush = Theme.Brush(Color.FromArgb(145, sevColor.R, sevColor.G, sevColor.B)),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(6),
                        Padding = new Thickness(10, 8, 10, 8),
                        Margin = new Thickness(0, 0, 0, 12)
                    };
                    var aStack = new StackPanel();

                    var pillsRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
                    var sevBadge = UiStyles.CreateBadge(GetSeverityDisplayLabel(active.Severity), sevTint, sevColor, 10, new Thickness(6, 2, 6, 2));
                    sevBadge.Margin = new Thickness(0, 0, 6, 2);
                    pillsRow.Children.Add(sevBadge);

                    var modeBadge = UiStyles.CreateBadge(GetModeShortLabel(active.Mode), Theme.Neutral, Theme.TextSecondary, 10, new Thickness(6, 2, 6, 2), Theme.Border);
                    modeBadge.Margin = new Thickness(0, 0, 6, 2);
                    pillsRow.Children.Add(modeBadge);

                    var durBadge = UiStyles.CreateBadge(FormatDurationShort(active.DurationSeconds), Theme.Neutral, Theme.TextSecondary, 10, new Thickness(6, 2, 6, 2), Theme.Border);
                    durBadge.Margin = new Thickness(0, 0, 0, 2);
                    pillsRow.Children.Add(durBadge);
                    aStack.Children.Add(pillsRow);

                    if (!string.IsNullOrWhiteSpace(active.Title))
                    {
                        aStack.Children.Add(new TextBlock
                        {
                            Text = active.Title,
                            FontSize = 12.5,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = Theme.TextPrimary,
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 0, 0, 3)
                        });
                    }
                    aStack.Children.Add(new TextBlock
                    {
                        Text = active.Message ?? string.Empty,
                        FontSize = 11.5,
                        Foreground = Theme.TextSecondaryBrush,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 0, 0, 8)
                    });

                    var btnClearActive = UiStyles.CreateDangerButton("Encerrar Alerta Ativo", 26, UiStyles.IconStop);
                    btnClearActive.HorizontalAlignment = HorizontalAlignment.Left;
                    btnClearActive.IsEnabled = canEdit;
                    btnClearActive.Click += async (cs, ce) =>
                    {
                        btnClearActive.IsEnabled = false;
                        string clearErr = null;
                        bool clearOk = await Task.Run(() => api.ClearActiveAlert(out clearErr));
                        if (isClosed) return;
                        if (clearOk)
                        {
                            if (onNotify != null) onNotify("Alerta ativo encerrado.", false, true);
                            loadAlertsAsync();
                        }
                        else
                        {
                            btnClearActive.IsEnabled = canEdit;
                            lblStatus.Text = clearErr ?? "Falha ao encerrar alerta ativo.";
                            if (onNotify != null) onNotify(lblStatus.Text, true, false);
                        }
                    };
                    aStack.Children.Add(btnClearActive);
                    activeCard.Child = aStack;
                    alertsListHost.Children.Add(activeCard);
                }
                else
                {
                    var emptyActive = new Border
                    {
                        Background = Theme.PanelAltBrush,
                        BorderBrush = Theme.BorderBrush,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(6),
                        Padding = new Thickness(10, 8, 10, 8),
                        Margin = new Thickness(0, 0, 0, 12)
                    };
                    emptyActive.Child = new TextBlock
                    {
                        Text = "Nenhum alerta ativo no momento.",
                        FontSize = 11.5,
                        Foreground = Theme.TextMutedBrush
                    };
                    alertsListHost.Children.Add(emptyActive);
                }

                // Scheduled alerts section
                var scheduled = resp.ScheduledAlerts ?? new List<EmergencyAlertRequest>();
                alertsListHost.Children.Add(new TextBlock
                {
                    Text = string.Format("ALERTAS AGENDADOS ({0})", scheduled.Count),
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    Foreground = Theme.TextMutedBrush,
                    Margin = new Thickness(0, 2, 0, 6)
                });

                if (scheduled.Count == 0)
                {
                    alertsListHost.Children.Add(new TextBlock
                    {
                        Text = "Nenhum alerta agendado para este Player.",
                        FontSize = 11.5,
                        Foreground = Theme.TextMutedBrush,
                        Margin = new Thickness(2, 2, 2, 6)
                    });
                }
                else
                {
                    for (int i = 0; i < scheduled.Count; i++)
                    {
                        var item = scheduled[i];
                        if (item == null) continue;
                        Color sevColor = GetSeverityColor(item.Severity);
                        Color sevTint = GetSeverityTint(item.Severity);

                        var rowBorder = new Border
                        {
                            Background = Theme.PanelAltBrush,
                            BorderBrush = Theme.BorderBrush,
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(6),
                            Padding = new Thickness(10, 8, 10, 8),
                            Margin = new Thickness(0, 0, 0, 6)
                        };
                        var rowStack = new StackPanel();

                        var topDock = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                        string capturedId = item.AlertId;
                        var btnCancelSched = UiStyles.CreateDangerButton("Cancelar", 22, UiStyles.IconClose);
                        btnCancelSched.FontSize = 10;
                        btnCancelSched.IsEnabled = canEdit && !string.IsNullOrEmpty(capturedId);
                        btnCancelSched.Click += async (cs, ce) =>
                        {
                            btnCancelSched.IsEnabled = false;
                            string cancelErr = null;
                            bool cancelOk = await Task.Run(() => api.CancelScheduledAlert(capturedId, out cancelErr));
                            if (isClosed) return;
                            if (cancelOk)
                            {
                                if (onNotify != null) onNotify("Alerta agendado cancelado.", false, true);
                                loadAlertsAsync();
                            }
                            else
                            {
                                btnCancelSched.IsEnabled = canEdit;
                                lblStatus.Text = cancelErr ?? "Falha ao cancelar alerta agendado.";
                                if (onNotify != null) onNotify(lblStatus.Text, true, false);
                            }
                        };
                        DockPanel.SetDock(btnCancelSched, Dock.Right);
                        topDock.Children.Add(btnCancelSched);

                        var whenStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                        var clkIcon = UiStyles.CreateVectorIcon(UiStyles.IconClock, Theme.AccentLabelBrush, 11.5, 1.8, false);
                        clkIcon.Margin = new Thickness(0, 0, 5, 0);
                        whenStack.Children.Add(clkIcon);
                        whenStack.Children.Add(new TextBlock
                        {
                            Text = FormatScheduledUtcAsLocal(item.ScheduledStartUtc),
                            FontSize = 11.5,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = Theme.AccentLabelBrush,
                            VerticalAlignment = VerticalAlignment.Center
                        });
                        topDock.Children.Add(whenStack);
                        rowStack.Children.Add(topDock);

                        var metaWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
                        var bSev = UiStyles.CreateBadge(GetSeverityDisplayLabel(item.Severity), sevTint, sevColor, 9.5, new Thickness(5, 1.5, 5, 1.5));
                        bSev.Margin = new Thickness(0, 0, 5, 2);
                        metaWrap.Children.Add(bSev);

                        var bMode = UiStyles.CreateBadge(GetModeShortLabel(item.Mode), Theme.Neutral, Theme.TextSecondary, 9.5, new Thickness(5, 1.5, 5, 1.5), Theme.Border);
                        bMode.Margin = new Thickness(0, 0, 5, 2);
                        metaWrap.Children.Add(bMode);

                        var bDur = UiStyles.CreateBadge(FormatDurationShort(item.DurationSeconds), Theme.Neutral, Theme.TextSecondary, 9.5, new Thickness(5, 1.5, 5, 1.5), Theme.Border);
                        metaWrap.Children.Add(bDur);
                        rowStack.Children.Add(metaWrap);

                        if (!string.IsNullOrWhiteSpace(item.Title))
                        {
                            rowStack.Children.Add(new TextBlock
                            {
                                Text = item.Title,
                                FontSize = 11.5,
                                FontWeight = FontWeights.SemiBold,
                                Foreground = Theme.TextPrimary,
                                TextWrapping = TextWrapping.Wrap
                            });
                        }
                        rowStack.Children.Add(new TextBlock
                        {
                            Text = item.Message ?? string.Empty,
                            FontSize = 11,
                            Foreground = Theme.TextSecondaryBrush,
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 2, 0, 0)
                        });

                        rowBorder.Child = rowStack;
                        alertsListHost.Children.Add(rowBorder);
                    }
                }

                int activeCount = resp.ActiveAlert != null ? 1 : 0;
                lblStatus.Text = string.Format("{0} ativo · {1} agendado(s)", activeCount, scheduled.Count);
            };

            btnRefresh.Click += (s, e) => loadAlertsAsync();

            btnSubmit.Click += async (s, e) =>
            {
                if (!canEdit) return;
                EmergencyAlertRequest req;
                DateTime? scheduledLocal;
                string durationLabel;
                if (!TryBuildAndValidateRequest(composer, out req, out scheduledLocal, out durationLabel))
                {
                    return;
                }

                // MANDATORY review & confirmation modal
                bool confirmed = ShowReviewConfirmationModal(dlg, req, safePlayerName, scheduledLocal, durationLabel);
                if (!confirmed)
                {
                    return;
                }

                btnSubmit.IsEnabled = false;
                lblStatus.Text = scheduledLocal.HasValue ? "Agendando alerta..." : "Enviando alerta...";

                string apiMsg = null;
                string apiErr = null;
                bool sendOk = await Task.Run(() => api.SendOrScheduleAlert(req, out apiMsg, out apiErr));
                if (isClosed) return;

                btnSubmit.IsEnabled = canEdit;
                if (sendOk)
                {
                    composer.TxtTitle.Text = string.Empty;
                    composer.TxtMessage.Text = string.Empty;
                    composer.LblValidationError.Visibility = Visibility.Collapsed;
                    string successMsg = !string.IsNullOrEmpty(apiMsg)
                        ? apiMsg
                        : (scheduledLocal.HasValue ? "Alerta agendado com sucesso." : "Alerta enviado com sucesso.");
                    lblStatus.Text = successMsg;
                    if (onNotify != null) onNotify(successMsg, false, true);
                    loadAlertsAsync();
                }
                else
                {
                    string failMsg = !string.IsNullOrEmpty(apiErr) ? apiErr : "Falha ao enviar alerta.";
                    composer.LblValidationError.Text = failMsg;
                    composer.LblValidationError.Visibility = Visibility.Visible;
                    lblStatus.Text = failMsg;
                    if (onNotify != null) onNotify(failMsg, true, false);
                }
            };

            dlg.Loaded += (s, e) => loadAlertsAsync();

            UiStyles.ApplyNotionChrome(dlg, dlg.Title, root, true, true);
            dlg.ShowDialog();
        }

        public static bool ShowForBatch(Window owner, int targetCount, out EmergencyAlertRequest confirmedRequest)
        {
            confirmedRequest = null;
            bool confirmed = false;
            EmergencyAlertRequest finalReq = null;

            int safeCount = targetCount > 0 ? targetCount : 1;
            string targetSummary = string.Format("{0} Players selecionados", safeCount);

            var dlg = new Window
            {
                Title = string.Format("Aviso Rápido em Lote ({0} Players)", safeCount),
                Width = 540,
                SizeToContent = SizeToContent.Height,
                MaxHeight = 680,
                ResizeMode = ResizeMode.NoResize,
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

            var root = new Grid { Margin = new Thickness(16, 14, 16, 14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Batch target banner
            var targetBanner = new Border
            {
                Background = Theme.PanelAltBrush,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 10)
            };
            var targetRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var targetIcon = UiStyles.CreateVectorIcon(UiStyles.IconMonitor, Theme.AccentLabelBrush, 14, 1.8, false);
            targetIcon.Margin = new Thickness(0, 0, 8, 0);
            targetRow.Children.Add(targetIcon);
            targetRow.Children.Add(new TextBlock
            {
                Text = string.Format("Destino do envio em lote: {0}", targetSummary),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary
            });
            targetBanner.Child = targetRow;
            Grid.SetRow(targetBanner, 0);
            root.Children.Add(targetBanner);

            var composer = BuildComposerForm("BatchAlert");
            var batchStack = new StackPanel();
            var card = UiStyles.CreateCard(new Thickness(12, 10, 12, 12), 6);
            card.Child = composer.RootPanel;
            card.Margin = new Thickness(0, 0, 0, 10);
            batchStack.Children.Add(card);
            batchStack.Children.Add(BuildLiveAlertPreviewCard(composer));

            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                MaxHeight = 560,
                Content = batchStack
            };
            Grid.SetRow(scroll, 1);
            root.Children.Add(scroll);

            // Footer
            var btnPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0)
            };

            var btnCancel = UiStyles.CreateGhostButton("Cancelar", 30);
            btnCancel.MinWidth = 86;
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.IsCancel = true;
            btnCancel.Click += (s, e) =>
            {
                confirmed = false;
                dlg.Close();
            };
            btnPanel.Children.Add(btnCancel);

            var btnReview = UiStyles.CreatePrimaryButton("Revisar e Enviar", 30, UiStyles.IconAlert);
            btnReview.MinWidth = 158;
            btnReview.IsDefault = true;
            btnPanel.Children.Add(btnReview);

            Action updateBtnLabel = () =>
            {
                bool isSched = composer.ChkSchedule.IsChecked == true;
                string label = isSched ? "Revisar e Agendar" : "Revisar e Enviar";
                Brush fg = Theme.EnterpriseRemoteMode
                    ? Theme.AccentTextBrush
                    : (Theme.IsDark ? Theme.Brush(Color.FromRgb(209, 250, 229)) : Brushes.White);
                UiStyles.SetButtonIconText(btnReview, isSched ? UiStyles.IconClock : UiStyles.IconAlert, label, fg, 11, false);
            };
            composer.ChkSchedule.Checked += (s, e) => updateBtnLabel();
            composer.ChkSchedule.Unchecked += (s, e) => updateBtnLabel();
            updateBtnLabel();

            btnReview.Click += (s, e) =>
            {
                EmergencyAlertRequest req;
                DateTime? scheduledLocal;
                string durationLabel;
                if (!TryBuildAndValidateRequest(composer, out req, out scheduledLocal, out durationLabel))
                {
                    return;
                }

                // MANDATORY review & confirmation modal
                if (ShowReviewConfirmationModal(dlg, req, targetSummary, scheduledLocal, durationLabel))
                {
                    finalReq = req;
                    confirmed = true;
                    dlg.Close();
                }
            };

            Grid.SetRow(btnPanel, 2);
            root.Children.Add(btnPanel);

            UiStyles.ApplyNotionChrome(dlg, dlg.Title, root, false, false);
            dlg.ShowDialog();

            if (confirmed && finalReq != null)
            {
                confirmedRequest = finalReq;
                return true;
            }
            return false;
        }

        private static AlertComposerControls BuildComposerForm(string radioPrefix)
        {
            var c = new AlertComposerControls();
            var stack = new StackPanel();
            c.RootPanel = stack;

            // Title
            stack.Children.Add(new TextBlock
            {
                Text = "Título (opcional)",
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 4)
            });
            c.TxtTitle = new TextBox
            {
                Height = 28,
                MaxLength = 120,
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 0, 8)
            };
            stack.Children.Add(c.TxtTitle);

            // Message (required, multiline)
            stack.Children.Add(new TextBlock
            {
                Text = "Mensagem (obrigatória)",
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 4)
            });
            c.TxtMessage = new TextBox
            {
                Height = 62,
                MaxLength = 1000,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalContentAlignment = VerticalAlignment.Top,
                Padding = new Thickness(8, 6, 8, 6),
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 0, 9)
            };
            stack.Children.Add(c.TxtMessage);

            // Mode
            stack.Children.Add(new TextBlock
            {
                Text = "MODO DE EXIBIÇÃO",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 5)
            });
            c.RadTicker = new RadioButton
            {
                GroupName = radioPrefix + "_Mode",
                Content = "Faixa Rolante (Ticker)",
                IsChecked = true,
                Style = UiStyles.CreateModernRadioStyle(),
                Margin = new Thickness(0, 0, 0, 5)
            };
            c.RadFullscreen = new RadioButton
            {
                GroupName = radioPrefix + "_Mode",
                Content = "Tela Cheia (Fullscreen — mídia continua mutada ao fundo)",
                IsChecked = false,
                Style = UiStyles.CreateModernRadioStyle(),
                Margin = new Thickness(0, 0, 0, 9)
            };
            stack.Children.Add(c.RadTicker);
            stack.Children.Add(c.RadFullscreen);

            // Severity
            stack.Children.Add(new TextBlock
            {
                Text = "SEVERIDADE",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 5)
            });
            var sevWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            c.RadInfo = new RadioButton
            {
                GroupName = radioPrefix + "_Severity",
                Content = "Informativo",
                IsChecked = true,
                Height = 26,
                Padding = new Thickness(10, 3, 10, 3),
                Margin = new Thickness(0, 0, 6, 4),
                Style = UiStyles.CreateModeSegmentStyle()
            };
            c.RadWarning = new RadioButton
            {
                GroupName = radioPrefix + "_Severity",
                Content = "Aviso",
                IsChecked = false,
                Height = 26,
                Padding = new Thickness(10, 3, 10, 3),
                Margin = new Thickness(0, 0, 6, 4),
                Style = UiStyles.CreateModeSegmentStyle()
            };
            c.RadCritical = new RadioButton
            {
                GroupName = radioPrefix + "_Severity",
                Content = "Crítico / Emergência",
                IsChecked = false,
                Height = 26,
                Padding = new Thickness(10, 3, 10, 3),
                Margin = new Thickness(0, 0, 0, 4),
                Style = UiStyles.CreateModeSegmentStyle()
            };
            sevWrap.Children.Add(c.RadInfo);
            sevWrap.Children.Add(c.RadWarning);
            sevWrap.Children.Add(c.RadCritical);
            stack.Children.Add(sevWrap);

            // Duration
            stack.Children.Add(new TextBlock
            {
                Text = "DURAÇÃO",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 6)
            });

            var durRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 8)
            };
            c.TxtDurationValue = new TextBox
            {
                Text = "5",
                Width = 68,
                Height = 28,
                MaxLength = 5,
                FontFamily = new FontFamily("Consolas"),
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 8, 0)
            };
            durRow.Children.Add(c.TxtDurationValue);

            var unitBorder = new Border
            {
                Background = Theme.PanelAltBrush,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(2)
            };
            var unitPanel = new StackPanel { Orientation = Orientation.Horizontal };
            c.RadMinutes = new RadioButton
            {
                GroupName = radioPrefix + "_DurUnit",
                Content = "Minutos",
                IsChecked = true,
                Height = 24,
                Padding = new Thickness(10, 2, 10, 2),
                Style = UiStyles.CreateModeSegmentStyle()
            };
            c.RadHours = new RadioButton
            {
                GroupName = radioPrefix + "_DurUnit",
                Content = "Horas",
                IsChecked = false,
                Height = 24,
                Padding = new Thickness(10, 2, 10, 2),
                Style = UiStyles.CreateModeSegmentStyle()
            };
            unitPanel.Children.Add(c.RadMinutes);
            unitPanel.Children.Add(c.RadHours);
            unitBorder.Child = unitPanel;
            durRow.Children.Add(unitBorder);
            stack.Children.Add(durRow);

            c.ChkManualDuration = new CheckBox
            {
                Content = "Sem tempo limite (até encerrar manualmente)",
                IsChecked = false,
                Style = UiStyles.CreateNotionCheckBoxStyle(),
                FontSize = 11.5,
                Margin = new Thickness(0, 0, 0, 8)
            };
            stack.Children.Add(c.ChkManualDuration);

            stack.Children.Add(UiStyles.CreateHairlineDivider(new Thickness(0, 0, 0, 8)));

            // Scheduling toggle
            c.ChkSchedule = new CheckBox
            {
                Content = "Agendar disparo único (até 14 dias)",
                IsChecked = false,
                Style = UiStyles.CreateNotionCheckBoxStyle(),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 8)
            };
            stack.Children.Add(c.ChkSchedule);

            DateTime defaultLocal = DateTime.Now.AddMinutes(15);
            if (defaultLocal.Date > DateTime.Today.AddDays(14))
            {
                defaultLocal = DateTime.Today.AddDays(14);
            }

            var schedGrid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            schedGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            schedGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            schedGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });

            var dateCol = new StackPanel();
            dateCol.Children.Add(new TextBlock
            {
                Text = "Data (horário local)",
                FontSize = 11,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 4)
            });
            c.DpScheduleDate = new DatePicker
            {
                SelectedDate = defaultLocal.Date,
                DisplayDateStart = DateTime.Today,
                DisplayDateEnd = DateTime.Today.AddDays(14),
                Height = 28,
                Style = UiStyles.CreateModernDatePickerStyle()
            };
            dateCol.Children.Add(c.DpScheduleDate);
            Grid.SetColumn(dateCol, 0);
            schedGrid.Children.Add(dateCol);

            var timeCol = new StackPanel();
            timeCol.Children.Add(new TextBlock
            {
                Text = "Horário (HH:mm)",
                FontSize = 11,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 4)
            });
            c.TxtScheduleTime = new TextBox
            {
                Text = defaultLocal.ToString("HH:mm", CultureInfo.InvariantCulture),
                Height = 28,
                MaxLength = 5,
                FontFamily = new FontFamily("Consolas"),
                Style = UiStyles.CreateModernTextBoxStyle(),
                ToolTip = "Horário local no formato 24h (ex: 14:30)"
            };
            timeCol.Children.Add(c.TxtScheduleTime);
            Grid.SetColumn(timeCol, 2);
            schedGrid.Children.Add(timeCol);

            stack.Children.Add(schedGrid);

            c.LblValidationError = new TextBlock
            {
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = Theme.DangerBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0),
                Visibility = Visibility.Collapsed
            };
            stack.Children.Add(c.LblValidationError);

            c.SyncStates = () =>
            {
                bool manual = c.ChkManualDuration.IsChecked == true;
                c.TxtDurationValue.IsEnabled = !manual;
                unitBorder.IsEnabled = !manual;
                durRow.Opacity = manual ? 0.5 : 1.0;

                bool sched = c.ChkSchedule.IsChecked == true;
                schedGrid.IsEnabled = sched;
                schedGrid.Opacity = sched ? 1.0 : 0.5;
            };

            c.ChkManualDuration.Checked += (s, e) => { c.LblValidationError.Visibility = Visibility.Collapsed; c.SyncStates(); };
            c.ChkManualDuration.Unchecked += (s, e) => { c.LblValidationError.Visibility = Visibility.Collapsed; c.SyncStates(); };
            c.ChkSchedule.Checked += (s, e) => { c.LblValidationError.Visibility = Visibility.Collapsed; c.SyncStates(); };
            c.ChkSchedule.Unchecked += (s, e) => { c.LblValidationError.Visibility = Visibility.Collapsed; c.SyncStates(); };
            c.SyncStates();

            return c;
        }

        private static Border BuildLiveAlertPreviewCard(AlertComposerControls c)
        {
            var card = UiStyles.CreateCard(new Thickness(12, 10, 12, 12), 6);
            var stack = new StackPanel();
            var hdr = UiStyles.CreateSectionHeader("PRÉVIA AO VIVO NA TELA DO PLAYER", UiStyles.IconEye, Theme.TextSecondaryBrush);
            hdr.Margin = new Thickness(0, 0, 0, 8);
            stack.Children.Add(hdr);

            // Mini 16:9 TV frame
            var tvFrame = new Border
            {
                Background = Brushes.Black,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                ClipToBounds = true,
                Height = 165
            };
            var tvGrid = new Grid();
            tvGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            tvGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Row 0: Simulated media stage OR Fullscreen alert overlay
            var stageGrid = new Grid { Background = new SolidColorBrush(Color.FromRgb(11, 22, 41)) };
            var mediaMock = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            mediaMock.Children.Add(new TextBlock
            {
                Text = "Mídia em Reprodução",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                HorizontalAlignment = HorizontalAlignment.Center
            });
            mediaMock.Children.Add(new TextBlock
            {
                Text = "(encaixada acima da faixa, sem cortes)",
                FontSize = 10,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0)
            });
            stageGrid.Children.Add(mediaMock);

            var fullOverlay = new Grid
            {
                Background = new SolidColorBrush(Color.FromRgb(11, 59, 102)),
                Visibility = Visibility.Collapsed
            };
            var fullCenter = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(14)
            };
            var fullPill = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(0, 0, 0, 6),
                Background = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255))
            };
            var lblFullSev = new TextBlock { Text = "AVISO INFORMATIVO", FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = Brushes.White };
            fullPill.Child = lblFullSev;
            fullCenter.Children.Add(fullPill);

            var lblFullTitle = new TextBlock
            {
                Text = "Comunicado",
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            fullCenter.Children.Add(lblFullTitle);

            var lblFullMsg = new TextBlock
            {
                Text = "Digite a mensagem para visualizar...",
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 46,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 4, 0, 0)
            };
            fullCenter.Children.Add(lblFullMsg);
            fullOverlay.Children.Add(fullCenter);
            stageGrid.Children.Add(fullOverlay);
            Grid.SetRow(stageGrid, 0);
            tvGrid.Children.Add(stageGrid);

            // Row 1: Mix C Ticker Preview
            var tickerHost = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(11, 17, 30)),
                ClipToBounds = true
            };
            var tickerStack = new StackPanel { Orientation = Orientation.Vertical };
            var topAccent = new Border { Height = 2, Background = new SolidColorBrush(Color.FromRgb(2, 132, 199)) };
            tickerStack.Children.Add(topAccent);

            var barGrid = new Grid { Height = 30 };
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var badgeHost = new Grid();
            var badgePoly = new System.Windows.Shapes.Polygon
            {
                Points = new PointCollection { new Point(0, 0), new Point(1, 0), new Point(0.86, 1), new Point(0, 1) },
                Stretch = Stretch.Fill,
                Fill = new SolidColorBrush(Color.FromRgb(2, 132, 199))
            };
            badgeHost.Children.Add(badgePoly);
            var badgeRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 14, 0) };
            badgeRow.Children.Add(new System.Windows.Shapes.Ellipse { Width = 5, Height = 5, Fill = Brushes.White, Margin = new Thickness(0, 0, 5, 0) });
            var lblBadge = new TextBlock { Text = "INFORMATIVO", FontSize = 9.5, FontWeight = FontWeights.ExtraBold, Foreground = Brushes.White };
            badgeRow.Children.Add(lblBadge);
            badgeHost.Children.Add(badgeRow);
            Grid.SetColumn(badgeHost, 0);
            barGrid.Children.Add(badgeHost);

            var lblTickerBody = new TextBlock
            {
                FontSize = 10.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 6, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(lblTickerBody, 1);
            barGrid.Children.Add(lblTickerBody);

            var clockHost = new Grid();
            var clockPoly = new System.Windows.Shapes.Polygon
            {
                Points = new PointCollection { new Point(0.12, 0), new Point(1, 0), new Point(1, 1), new Point(0, 1) },
                Stretch = Stretch.Fill,
                Fill = new SolidColorBrush(Color.FromRgb(17, 26, 46))
            };
            clockHost.Children.Add(clockPoly);
            var lblClock = new TextBlock
            {
                Text = DateTime.Now.ToString("HH:mm") + " | " + DateTime.Now.ToString("dd/MM"),
                FontSize = 9.5,
                FontFamily = new FontFamily("Consolas"),
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(125, 211, 252)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 8, 0)
            };
            clockHost.Children.Add(lblClock);
            Grid.SetColumn(clockHost, 2);
            barGrid.Children.Add(clockHost);

            tickerStack.Children.Add(barGrid);
            tickerHost.Child = tickerStack;
            Grid.SetRow(tickerHost, 1);
            tvGrid.Children.Add(tickerHost);

            tvFrame.Child = tvGrid;
            stack.Children.Add(tvFrame);
            card.Child = stack;

            Action updatePreview = () =>
            {
                bool isFull = c.RadFullscreen != null && c.RadFullscreen.IsChecked == true;
                string sev = "info";
                if (c.RadCritical != null && c.RadCritical.IsChecked == true) sev = "critical";
                else if (c.RadWarning != null && c.RadWarning.IsChecked == true) sev = "warning";

                string title = (c.TxtTitle != null ? c.TxtTitle.Text : string.Empty).Trim();
                string msg = (c.TxtMessage != null ? c.TxtMessage.Text : string.Empty).Trim();
                if (string.IsNullOrEmpty(msg)) msg = "Digite a mensagem ao lado para visualizar o resultado...";

                Color accent = sev == "critical" ? Color.FromRgb(220, 38, 38) : (sev == "warning" ? Color.FromRgb(217, 119, 6) : Color.FromRgb(2, 132, 199));
                Color fullBg = sev == "critical" ? Color.FromRgb(127, 29, 29) : (sev == "warning" ? Color.FromRgb(120, 53, 15) : Color.FromRgb(11, 59, 102));
                Color clockFg = sev == "critical" ? Color.FromRgb(254, 202, 202) : (sev == "warning" ? Color.FromRgb(253, 230, 138) : Color.FromRgb(125, 211, 252));
                string shortLbl = sev == "critical" ? "URGENTE" : (sev == "warning" ? "AVISO" : "INFORMATIVO");

                if (isFull)
                {
                    tickerHost.Visibility = Visibility.Collapsed;
                    fullOverlay.Background = new SolidColorBrush(fullBg);
                    lblFullSev.Text = GetSeverityDisplayLabel(sev).ToUpperInvariant();
                    lblFullTitle.Text = string.IsNullOrEmpty(title) ? lblFullSev.Text : title;
                    lblFullMsg.Text = msg;
                    fullOverlay.Visibility = Visibility.Visible;
                }
                else
                {
                    fullOverlay.Visibility = Visibility.Collapsed;
                    topAccent.Background = new SolidColorBrush(accent);
                    badgePoly.Fill = new SolidColorBrush(accent);
                    lblBadge.Text = shortLbl;
                    lblClock.Text = DateTime.Now.ToString("HH:mm") + " | " + DateTime.Now.ToString("dd/MM");
                    lblClock.Foreground = new SolidColorBrush(clockFg);

                    lblTickerBody.Inlines.Clear();
                    if (!string.IsNullOrEmpty(title))
                    {
                        lblTickerBody.Inlines.Add(new System.Windows.Documents.Run(title) { FontWeight = FontWeights.Bold, Foreground = Brushes.White });
                        lblTickerBody.Inlines.Add(new System.Windows.Documents.Run("  |  ") { Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)) });
                    }
                    lblTickerBody.Inlines.Add(new System.Windows.Documents.Run(msg) { Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)) });
                    tickerHost.Visibility = Visibility.Visible;
                }
            };

            if (c.TxtTitle != null) c.TxtTitle.TextChanged += (s, e) => updatePreview();
            if (c.TxtMessage != null) c.TxtMessage.TextChanged += (s, e) => updatePreview();
            if (c.RadTicker != null) c.RadTicker.Checked += (s, e) => updatePreview();
            if (c.RadFullscreen != null) c.RadFullscreen.Checked += (s, e) => updatePreview();
            if (c.RadInfo != null) c.RadInfo.Checked += (s, e) => updatePreview();
            if (c.RadWarning != null) c.RadWarning.Checked += (s, e) => updatePreview();
            if (c.RadCritical != null) c.RadCritical.Checked += (s, e) => updatePreview();
            updatePreview();

            return card;
        }

        private static bool TryBuildAndValidateRequest(
            AlertComposerControls c,
            out EmergencyAlertRequest request,
            out DateTime? scheduledLocal,
            out string durationDisplay)
        {
            request = null;
            scheduledLocal = null;
            durationDisplay = string.Empty;
            c.LblValidationError.Visibility = Visibility.Collapsed;

            string title = (c.TxtTitle.Text ?? string.Empty).Trim();
            string message = (c.TxtMessage.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(message))
            {
                ShowValidationError(c, "Informe a mensagem do alerta antes de continuar.");
                c.TxtMessage.Focus();
                return false;
            }

            string mode = (c.RadFullscreen.IsChecked == true) ? "fullscreen" : "ticker";
            string severity = "info";
            if (c.RadCritical.IsChecked == true) severity = "critical";
            else if (c.RadWarning.IsChecked == true) severity = "warning";

            int durationSeconds = 0;
            if (c.ChkManualDuration.IsChecked == true)
            {
                durationSeconds = 0;
                durationDisplay = "Sem tempo limite (até encerrar manualmente)";
            }
            else
            {
                int val;
                string rawDur = (c.TxtDurationValue.Text ?? string.Empty).Trim();
                if (!int.TryParse(rawDur, NumberStyles.None, CultureInfo.InvariantCulture, out val) || val <= 0)
                {
                    ShowValidationError(c, "Informe uma duração numérica inteira maior que zero.");
                    c.TxtDurationValue.Focus();
                    return false;
                }
                bool isHours = c.RadHours.IsChecked == true;
                int maxVal = isHours ? 336 : 20160; // até 14 dias
                if (val > maxVal)
                {
                    ShowValidationError(c, isHours
                        ? "A duração em horas não pode exceder 336 horas (14 dias)."
                        : "A duração em minutos não pode exceder 20160 minutos (14 dias).");
                    c.TxtDurationValue.Focus();
                    return false;
                }
                durationSeconds = isHours ? val * 3600 : val * 60;
                durationDisplay = isHours
                    ? string.Format("{0} {1}", val, val == 1 ? "hora" : "horas")
                    : string.Format("{0} {1}", val, val == 1 ? "minuto" : "minutos");
            }

            string scheduledUtc = string.Empty;
            if (c.ChkSchedule.IsChecked == true)
            {
                if (!c.DpScheduleDate.SelectedDate.HasValue)
                {
                    ShowValidationError(c, "Selecione uma data válida para o agendamento.");
                    return false;
                }
                int hh;
                int mm;
                if (!TryParseHourMinute(c.TxtScheduleTime.Text, out hh, out mm))
                {
                    ShowValidationError(c, "Horário agendado inválido. Use o formato HH:mm (ex: 14:30).");
                    c.TxtScheduleTime.Focus();
                    return false;
                }
                DateTime chosenDate = c.DpScheduleDate.SelectedDate.Value.Date;
                DateTime localDt = new DateTime(chosenDate.Year, chosenDate.Month, chosenDate.Day, hh, mm, 0, DateTimeKind.Local);
                DateTime nowLocal = DateTime.Now;
                if (localDt <= nowLocal)
                {
                    ShowValidationError(c, "A data e horário do agendamento devem estar no futuro.");
                    return false;
                }
                if (localDt > nowLocal.AddDays(14))
                {
                    ShowValidationError(c, "O agendamento deve ser de no máximo 14 dias a partir de agora.");
                    return false;
                }
                scheduledLocal = localDt;
                scheduledUtc = localDt.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            }

            request = new EmergencyAlertRequest
            {
                AlertId = Guid.NewGuid().ToString("N"),
                Title = title,
                Message = message,
                Mode = mode,
                Severity = severity,
                DurationSeconds = durationSeconds,
                ScheduledStartUtc = scheduledUtc
            };
            return true;
        }

        public static bool ShowReviewConfirmationModal(
            Window owner,
            EmergencyAlertRequest req,
            string targetDescription,
            DateTime? scheduledLocal,
            string durationDisplay)
        {
            bool unusedRemove;
            return ShowReviewConfirmationModal(owner, req, targetDescription, scheduledLocal, durationDisplay, false, out unusedRemove);
        }

        public static bool ShowReviewConfirmationModal(
            Window owner,
            EmergencyAlertRequest req,
            string targetDescription,
            DateTime? scheduledLocal,
            string durationDisplay,
            bool askRemoveOriginalSchedule,
            out bool removeOriginalSchedule)
        {
            bool confirmed = false;
            removeOriginalSchedule = true;
            bool isScheduled = scheduledLocal.HasValue;

            var reviewDlg = new Window
            {
                Title = isScheduled ? "Revisar e Confirmar Agendamento" : "Revisar e Confirmar Envio de Alerta",
                Width = 520,
                SizeToContent = SizeToContent.Height,
                MaxHeight = 640,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = (owner != null && owner.IsLoaded) ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Background = Theme.WindowBg,
                Foreground = Theme.TextPrimary,
                Icon = UiStyles.GetAppIcon(),
                ShowInTaskbar = false
            };
            if (owner != null && owner.IsLoaded)
            {
                reviewDlg.Owner = owner;
            }
            UiStyles.ApplyNotionWindowDefaults(reviewDlg);

            Color sevColor = GetSeverityColor(req.Severity);
            Color sevTint = GetSeverityTint(req.Severity);

            var root = new StackPanel { Margin = new Thickness(16, 14, 16, 14) };

            // Top confirmation header
            var headerRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 10)
            };
            var iconCircle = new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(15),
                Background = Theme.Brush(sevTint),
                BorderBrush = Theme.Brush(Color.FromArgb(140, sevColor.R, sevColor.G, sevColor.B)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 10, 0)
            };
            iconCircle.Child = UiStyles.CreateVectorIcon(isScheduled ? UiStyles.IconClock : UiStyles.IconAlert, Theme.Brush(sevColor), 15, 1.85, false);
            headerRow.Children.Add(iconCircle);

            var headerTextStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            headerTextStack.Children.Add(new TextBlock
            {
                Text = isScheduled ? "Revise os dados antes de agendar" : "Revise os dados antes de enviar",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary
            });
            headerTextStack.Children.Add(new TextBlock
            {
                Text = "Confirme o conteúdo exato que será exibido nas telas de destino.",
                FontSize = 11,
                Foreground = Theme.TextSecondaryBrush
            });
            headerRow.Children.Add(headerTextStack);
            root.Children.Add(headerRow);

            // Message Preview Box
            var previewBox = new Border
            {
                Background = Theme.Brush(sevTint),
                BorderBrush = Theme.Brush(Color.FromArgb(150, sevColor.R, sevColor.G, sevColor.B)),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 12)
            };
            var previewStack = new StackPanel();
            previewStack.Children.Add(new TextBlock
            {
                Text = "PRÉ-VISUALIZAÇÃO DO CONTEÚDO",
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.Brush(sevColor),
                Margin = new Thickness(0, 0, 0, 6)
            });

            if (!string.IsNullOrWhiteSpace(req.Title))
            {
                previewStack.Children.Add(new TextBlock
                {
                    Text = req.Title,
                    FontSize = 14,
                    FontWeight = FontWeights.Bold,
                    Foreground = Theme.TextPrimary,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 4)
                });
            }
            else
            {
                previewStack.Children.Add(new TextBlock
                {
                    Text = "(Sem título)",
                    FontSize = 12,
                    FontStyle = FontStyles.Italic,
                    Foreground = Theme.TextMutedBrush,
                    Margin = new Thickness(0, 0, 0, 4)
                });
            }

            var msgScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                MaxHeight = 140,
                Content = new TextBlock
                {
                    Text = req.Message ?? string.Empty,
                    FontSize = 12.5,
                    Foreground = Theme.TextPrimary,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 18
                }
            };
            previewStack.Children.Add(msgScroll);
            previewBox.Child = previewStack;
            root.Children.Add(previewBox);

            // Details Card
            var detailsCard = UiStyles.CreateCard(new Thickness(12, 10, 12, 10), 6);
            var detailsGrid = new Grid();
            detailsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            detailsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            string modeFullLabel = string.Equals(req.Mode, "fullscreen", StringComparison.OrdinalIgnoreCase)
                ? "Tela Cheia (Fullscreen — mídia continua mutada ao fundo)"
                : "Faixa Rolante (Ticker)";
            string dispatchLabel = isScheduled
                ? string.Format("Agendado para {0}", scheduledLocal.Value.ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.InvariantCulture))
                : "Envio Imediato";

            AddSummaryRow(detailsGrid, 0, "Destino:", targetDescription, Theme.TextPrimary, true);
            AddSummaryRow(detailsGrid, 1, "Modo:", modeFullLabel, Theme.TextPrimary, false);
            AddSummaryRow(detailsGrid, 2, "Severidade:", GetSeverityDisplayLabel(req.Severity), Theme.Brush(sevColor), true);
            AddSummaryRow(detailsGrid, 3, "Duração:", durationDisplay, Theme.TextPrimary, false);
            AddSummaryRow(detailsGrid, 4, "Disparo:", dispatchLabel, isScheduled ? Theme.AccentLabelBrush : Theme.TextPrimary, true);
            int nextRow = 5;
            if (req.Tags != null && req.Tags.Count > 0)
            {
                AddSummaryRow(detailsGrid, nextRow++, "Tags:", string.Join(", ", req.Tags.ToArray()), Theme.TextPrimary, false);
            }
            if (!string.IsNullOrWhiteSpace(req.QrUrl))
            {
                AddSummaryRow(detailsGrid, nextRow++, "QR Code:", req.QrUrl.Trim(), Theme.AccentLabelBrush, false);
            }

            detailsCard.Child = detailsGrid;
            root.Children.Add(detailsCard);

            CheckBox chkRemoveOriginal = null;
            if (askRemoveOriginalSchedule)
            {
                var optBorder = new Border
                {
                    Background = Theme.PanelAltBrush,
                    BorderBrush = Theme.BorderBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 10, 0, 0)
                };
                chkRemoveOriginal = new CheckBox
                {
                    Content = "Remover o agendamento original após enviar agora (desmarque para mantê-lo no horário programado)",
                    IsChecked = true,
                    Style = UiStyles.CreateNotionCheckBoxStyle(),
                    FontSize = 11.5,
                    Foreground = Theme.TextPrimary
                };
                optBorder.Child = chkRemoveOriginal;
                root.Children.Add(optBorder);
            }

            // Footer buttons
            var btnRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 14, 0, 0)
            };

            var btnBack = UiStyles.CreateGhostButton("Voltar e Editar", 30, UiStyles.IconArrowLeft);
            btnBack.Margin = new Thickness(0, 0, 8, 0);
            btnBack.IsCancel = true;
            btnBack.Click += (s, e) =>
            {
                confirmed = false;
                reviewDlg.Close();
            };
            btnRow.Children.Add(btnBack);

            string confirmText = isScheduled ? "Confirmar Agendamento" : "Confirmar e Enviar";
            bool isCritical = string.Equals(req.Severity, "critical", StringComparison.OrdinalIgnoreCase);
            var btnConfirm = isCritical
                ? UiStyles.CreateDangerButton(confirmText, 30, UiStyles.IconCheck)
                : UiStyles.CreatePrimaryButton(confirmText, 30, UiStyles.IconCheck);
            btnConfirm.MinWidth = 165;
            btnConfirm.IsDefault = true;
            btnConfirm.Click += (s, e) =>
            {
                confirmed = true;
                reviewDlg.Close();
            };
            btnRow.Children.Add(btnConfirm);
            root.Children.Add(btnRow);

            UiStyles.ApplyNotionChrome(reviewDlg, reviewDlg.Title, root, false, false);
            reviewDlg.ShowDialog();
            removeOriginalSchedule = chkRemoveOriginal != null && chkRemoveOriginal.IsChecked == true;
            return confirmed;
        }

        private static void AddSummaryRow(Grid grid, int rowIndex, string label, string value, Brush valueBrush, bool boldValue)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var margin = new Thickness(0, rowIndex == 0 ? 0 : 4, 0, 0);

            var lbl = new TextBlock
            {
                Text = label,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextSecondaryBrush,
                Margin = margin
            };
            Grid.SetRow(lbl, rowIndex);
            Grid.SetColumn(lbl, 0);
            grid.Children.Add(lbl);

            var val = new TextBlock
            {
                Text = value ?? string.Empty,
                FontSize = 11.5,
                FontWeight = boldValue ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = valueBrush ?? Theme.TextPrimary,
                TextWrapping = TextWrapping.Wrap,
                Margin = margin
            };
            Grid.SetRow(val, rowIndex);
            Grid.SetColumn(val, 1);
            grid.Children.Add(val);
        }

        private static void ShowValidationError(AlertComposerControls c, string text)
        {
            c.LblValidationError.Text = text;
            c.LblValidationError.Visibility = Visibility.Visible;
        }

        private static bool TryParseHourMinute(string raw, out int hour, out int minute)
        {
            hour = 0;
            minute = 0;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string[] parts = raw.Trim().Split(':');
            if (parts.Length != 2) return false;
            if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out hour)) return false;
            if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out minute)) return false;
            return hour >= 0 && hour <= 23 && minute >= 0 && minute <= 59;
        }

        public static Color GetSeverityColor(string severity)
        {
            if (string.Equals(severity, "critical", StringComparison.OrdinalIgnoreCase)) return Theme.Danger;
            if (string.Equals(severity, "warning", StringComparison.OrdinalIgnoreCase)) return Theme.Warning;
            return Theme.AccentLabel;
        }

        public static Color GetSeverityTint(string severity)
        {
            if (string.Equals(severity, "critical", StringComparison.OrdinalIgnoreCase)) return Theme.DangerTint;
            if (string.Equals(severity, "warning", StringComparison.OrdinalIgnoreCase)) return Theme.WarningTint;
            return Color.FromArgb(28, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B);
        }

        public static string GetSeverityDisplayLabel(string severity)
        {
            if (string.Equals(severity, "critical", StringComparison.OrdinalIgnoreCase)) return "Crítico / Emergência";
            if (string.Equals(severity, "warning", StringComparison.OrdinalIgnoreCase)) return "Aviso";
            return "Informativo";
        }

        public static string GetModeShortLabel(string mode)
        {
            if (string.Equals(mode, "fullscreen", StringComparison.OrdinalIgnoreCase)) return "Tela Cheia";
            return "Faixa Rolante";
        }

        public static string FormatDurationShort(int seconds)
        {
            if (seconds <= 0) return "Manual";
            if (seconds % 3600 == 0)
            {
                int hrs = seconds / 3600;
                return string.Format("{0}h", hrs);
            }
            if (seconds % 60 == 0)
            {
                int mins = seconds / 60;
                return string.Format("{0} min", mins);
            }
            return string.Format("{0}s", seconds);
        }

        public static string FormatScheduledUtcAsLocal(string isoUtc)
        {
            if (string.IsNullOrWhiteSpace(isoUtc)) return "-";
            DateTime parsed;
            if (DateTime.TryParse(isoUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out parsed))
            {
                return parsed.ToLocalTime().ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.InvariantCulture);
            }
            return isoUtc;
        }
    }
}
