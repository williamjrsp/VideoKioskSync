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
            if (api == null)
            {
                if (onNotify != null) onNotify("Conecte-se ao VKS Player antes de abrir a Central de Avisos.", true, false);
                return;
            }

            string safeName = string.IsNullOrWhiteSpace(playerName) ? "VKS Player" : playerName.Trim();

            var dlg = new Window
            {
                Title = string.Format("Central de Avisos — {0}", safeName),
                Width = 920,
                Height = 680,
                MinWidth = 760,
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
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Nav bar
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Content
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer

            // TOP NAV TABS
            var navDock = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var btnRefresh = UiStyles.CreateGhostButton("Atualizar Player", 28, UiStyles.IconRefresh);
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
            var tabActive = MakeTabRadio("AlertCenter_Tab", "Ativos & Fila", true);
            var tabSched = MakeTabRadio("AlertCenter_Tab", "Agendados", false);
            var tabTemplates = MakeTabRadio("AlertCenter_Tab", "Modelos Salvos", false);
            var tabTags = MakeTabRadio("AlertCenter_Tab", "Tags", false);
            var tabDefaults = MakeTabRadio("AlertCenter_Tab", "Mensagem Padrão", false);
            navStack.Children.Add(tabActive);
            navStack.Children.Add(tabSched);
            navStack.Children.Add(tabTemplates);
            navStack.Children.Add(tabTags);
            navStack.Children.Add(tabDefaults);
            navBar.Child = navStack;
            navDock.Children.Add(navBar);
            Grid.SetRow(navDock, 0);
            root.Children.Add(navDock);

            // CONTENT HOST
            var contentHost = new Grid();
            Grid.SetRow(contentHost, 1);
            root.Children.Add(contentHost);

            var viewActive = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0) };
            var viewSched = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0), Visibility = Visibility.Collapsed };
            var viewTemplates = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0), Visibility = Visibility.Collapsed };
            var viewTags = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0), Visibility = Visibility.Collapsed };
            var viewDefaults = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0), Visibility = Visibility.Collapsed };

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
                Text = "Carregando...",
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

            Action switchTab = () =>
            {
                viewActive.Visibility = tabActive.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                viewSched.Visibility = tabSched.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                viewTemplates.Visibility = tabTemplates.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                viewTags.Visibility = tabTags.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                viewDefaults.Visibility = tabDefaults.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            };
            tabActive.Checked += (s, e) => switchTab();
            tabSched.Checked += (s, e) => switchTab();
            tabTemplates.Checked += (s, e) => switchTab();
            tabTags.Checked += (s, e) => switchTab();
            tabDefaults.Checked += (s, e) => switchTab();

            Action loadFromPlayerAsync = null;

            Action<EmergencyAlertRequest, bool> openScheduleEditor = (sourceAlert, isEditMode) =>
            {
                if (!canEdit) return;
                EmergencyAlertRequest saved;
                if (ShowScheduleEditorModal(dlg, api, safeName, sourceAlert, isEditMode, out saved))
                {
                    if (onNotify != null)
                    {
                        onNotify(isEditMode ? "Agendamento atualizado." : "Aviso agendado com sucesso.", false, true);
                    }
                    loadFromPlayerAsync();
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
                        st.Children.Add(new TextBlock
                        {
                            Text = act.Title,
                            FontSize = 13.5,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = Theme.TextPrimary,
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 0, 0, 4)
                        });
                    }
                    st.Children.Add(new TextBlock
                    {
                        Text = act.Message ?? string.Empty,
                        FontSize = 12,
                        Foreground = Theme.TextSecondaryBrush,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 0, 0, 10)
                    });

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
                    empty.Child = new TextBlock
                    {
                        Text = "Nenhum alerta ativo no momento.",
                        FontSize = 12,
                        Foreground = Theme.TextMutedBrush
                    };
                    activeHost.Children.Add(empty);
                }

                var qList = lastResp.QueuedAlerts ?? new List<EmergencyAlertRequest>();
                activeHost.Children.Add(UiStyles.CreateSectionHeader(
                    string.Format("FILA DE EXIBIÇÃO ({0})", qList.Count),
                    UiStyles.IconClock,
                    Theme.TextSecondaryBrush));

                if (qList.Count == 0)
                {
                    activeHost.Children.Add(new TextBlock
                    {
                        Text = "Nenhum informativo aguardando na fila.",
                        FontSize = 11.5,
                        Foreground = Theme.TextMutedBrush,
                        Margin = new Thickness(2, 8, 2, 0)
                    });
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

                // Coleta tags disponíveis (cadastradas + presentes nos agendamentos)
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

                // Filtro por Tag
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
                    var btnTag = isSelected
                        ? UiStyles.CreatePrimaryButton("#" + tag, 24)
                        : UiStyles.CreateGhostButton("#" + tag, 24);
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
                    if (string.IsNullOrEmpty(activeTagFilter))
                    {
                        filtered.Add(item);
                        continue;
                    }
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

                if (!string.IsNullOrEmpty(activeTagFilter) && filtered.Count > 0 && canEdit)
                {
                    var btnCancelTag = UiStyles.CreateDangerButton(
                        string.Format("Cancelar {0} agendado(s) da tag #{1}", filtered.Count, activeTagFilter),
                        26,
                        UiStyles.IconClose);
                    btnCancelTag.HorizontalAlignment = HorizontalAlignment.Left;
                    btnCancelTag.Margin = new Thickness(0, 0, 0, 10);
                    btnCancelTag.Click += async (s, e) =>
                    {
                        var res = MessageBox.Show(
                            dlg,
                            string.Format("Cancelar todos os {0} avisos agendados com a tag #{1}?", filtered.Count, activeTagFilter),
                            "Confirmar cancelamento por tag",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Warning);
                        if (res != MessageBoxResult.Yes) return;
                        btnCancelTag.IsEnabled = false;
                        await Task.Run(() =>
                        {
                            for (int k = 0; k < filtered.Count; k++)
                            {
                                string err;
                                api.CancelScheduledAlert(filtered[k].AlertId, out err);
                            }
                        });
                        if (!isClosed) loadFromPlayerAsync();
                    };
                    schedHost.Children.Add(btnCancelTag);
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

                    string capturedId = item.AlertId;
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
                    }
                };
                DockPanel.SetDock(btnNewTpl, Dock.Right);
                topBar.Children.Add(btnNewTpl);
                topBar.Children.Add(UiStyles.CreateSectionHeader("MODELOS SALVOS (SUPORTAM VARIÁVEIS {Pessoa}, {Local})", UiStyles.IconAlert, Theme.TextSecondaryBrush));
                templatesHost.Children.Add(topBar);

                var list = AlertLibraryStore.ListTemplates();
                if (list.Count == 0)
                {
                    templatesHost.Children.Add(new TextBlock
                    {
                        Text = "Nenhum modelo salvo ainda. Clique em \"Novo Modelo\" para criar um template reutilizável.",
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
                    var btnEdit = UiStyles.CreateGhostButton("Editar", 24);
                    btnEdit.FontSize = 10.5;
                    btnEdit.Margin = new Thickness(0, 0, 6, 0);
                    btnEdit.Click += (s, e) =>
                    {
                        if (ShowTemplateEditorModal(dlg, tpl)) renderTemplates();
                    };
                    btns.Children.Add(btnEdit);

                    string tplId = tpl.Id;
                    var btnDel = UiStyles.CreateDangerButton("Excluir", 24, UiStyles.IconClose);
                    btnDel.FontSize = 10.5;
                    btnDel.Click += (s, e) =>
                    {
                        AlertLibraryStore.RemoveTemplate(tplId);
                        renderTemplates();
                    };
                    btns.Children.Add(btnDel);
                    hdr.Children.Add(btns);

                    hdr.Children.Add(new TextBlock
                    {
                        Text = tpl.Name,
                        FontSize = 13,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Theme.TextPrimary,
                        VerticalAlignment = VerticalAlignment.Center
                    });
                    st.Children.Add(hdr);

                    var pills = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
                    pills.Children.Add(MakePill(EmergencyAlertDialog.GetSeverityDisplayLabel(tpl.Severity), EmergencyAlertDialog.GetSeverityTint(tpl.Severity), EmergencyAlertDialog.GetSeverityColor(tpl.Severity)));
                    pills.Children.Add(MakePill(EmergencyAlertDialog.GetModeShortLabel(tpl.Mode), Theme.Neutral, Theme.TextSecondary));
                    pills.Children.Add(MakePill(EmergencyAlertDialog.FormatDurationShort(tpl.DurationSeconds), Theme.Neutral, Theme.TextSecondary));
                    var vars = AlertLibraryStore.ExtractPlaceholders((tpl.Title ?? string.Empty) + "\n" + (tpl.Message ?? string.Empty));
                    if (vars.Count > 0)
                    {
                        pills.Children.Add(MakePill("Variáveis: " + string.Join(", ", vars.ToArray()), EmergencyAlertDialog.GetSeverityTint("info"), Theme.AccentLabel));
                    }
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
                tagsHost.Children.Add(UiStyles.CreateSectionHeader("GERENCIAR TAGS", UiStyles.IconAlert, Theme.TextSecondaryBrush));

                var addRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 12) };
                var txtTag = new TextBox
                {
                    Width = 220,
                    Height = 28,
                    Style = UiStyles.CreateModernTextBoxStyle(),
                    Margin = new Thickness(0, 0, 8, 0)
                };
                var btnAdd = UiStyles.CreatePrimaryButton("Adicionar Tag", 28);
                btnAdd.Click += (s, e) =>
                {
                    string v = txtTag.Text != null ? txtTag.Text.Trim() : string.Empty;
                    if (v.Length == 0) return;
                    AlertLibraryStore.AddTag(v);
                    txtTag.Text = string.Empty;
                    renderTags();
                    renderScheduled();
                };
                addRow.Children.Add(txtTag);
                addRow.Children.Add(btnAdd);
                tagsHost.Children.Add(addRow);

                var tags = AlertLibraryStore.ListTags();
                if (tags.Count == 0)
                {
                    tagsHost.Children.Add(new TextBlock
                    {
                        Text = "Nenhuma tag cadastrada ainda. Crie suas próprias tags acima para organizar agendamentos e modelos.",
                        FontSize = 12,
                        Foreground = Theme.TextMutedBrush,
                        TextWrapping = TextWrapping.Wrap
                    });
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

                    var txtRename = new TextBox
                    {
                        Width = 150,
                        Height = 24,
                        Text = tag,
                        Style = UiStyles.CreateModernTextBoxStyle(),
                        Margin = new Thickness(0, 0, 6, 0)
                    };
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
                    };

                    btns.Children.Add(txtRename);
                    btns.Children.Add(btnRename);
                    btns.Children.Add(btnDel);
                    dock.Children.Add(btns);

                    dock.Children.Add(new TextBlock
                    {
                        Text = "#" + tag,
                        FontSize = 12.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Theme.AccentLabelBrush,
                        VerticalAlignment = VerticalAlignment.Center
                    });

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
                    Text = "Define os valores iniciais carregados automaticamente ao abrir o Informativo Pontual.",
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
                var txtPrefix = new TextBox
                {
                    Height = 28,
                    Text = cur.DefaultTitlePrefix ?? string.Empty,
                    Style = UiStyles.CreateModernTextBoxStyle(),
                    Margin = new Thickness(0, 0, 0, 10)
                };
                st.Children.Add(txtPrefix);

                st.Children.Add(MakeFieldLabel("ASSINATURA PADRÃO AO FINAL DA MENSAGEM (OPCIONAL)"));
                var txtSig = new TextBox
                {
                    Height = 28,
                    Text = cur.DefaultSignature ?? string.Empty,
                    Style = UiStyles.CreateModernTextBoxStyle(),
                    Margin = new Thickness(0, 0, 0, 12)
                };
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
                    lblStatus.Text = "Configuração padrão salva com sucesso.";
                    if (onNotify != null) onNotify("Mensagem padrão atualizada.", false, true);
                };
                st.Children.Add(btnSaveDef);

                card.Child = st;
                defaultsHost.Children.Add(card);
            };

            loadFromPlayerAsync = async () =>
            {
                if (isClosed) return;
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
                renderTemplates();
                renderTags();
                renderDefaults();
                loadFromPlayerAsync();
            };

            UiStyles.ApplyNotionChrome(dlg, dlg.Title, root, true, true);
            dlg.ShowDialog();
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
                Height = 620,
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
            DateTime initLocal = DateTime.Now.AddMinutes(10);
            DateTime parsedUtc;
            if (source != null && !string.IsNullOrWhiteSpace(source.ScheduledStartUtc) &&
                DateTime.TryParse(source.ScheduledStartUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out parsedUtc))
            {
                initLocal = parsedUtc.ToLocalTime();
            }
            var dtRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            var dpDate = new DatePicker
            {
                SelectedDate = initLocal.Date,
                DisplayDateStart = DateTime.Today,
                DisplayDateEnd = DateTime.Today.AddDays(14),
                Width = 170,
                Height = 28,
                Margin = new Thickness(0, 0, 8, 0)
            };
            var txtTime = new TextBox
            {
                Width = 90,
                Height = 28,
                Text = initLocal.ToString("HH:mm", CultureInfo.InvariantCulture),
                Style = UiStyles.CreateModernTextBoxStyle()
            };
            dtRow.Children.Add(dpDate);
            dtRow.Children.Add(txtTime);
            st.Children.Add(dtRow);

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
                var chk = new CheckBox { Content = t, IsChecked = selTags.Contains(t), Margin = new Thickness(0, 0, 8, 4), Foreground = Theme.TextPrimary };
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

                if (!dpDate.SelectedDate.HasValue)
                {
                    lblErr.Text = "Selecione a data."; lblErr.Visibility = Visibility.Visible; return;
                }
                string[] hm = (txtTime.Text ?? string.Empty).Trim().Split(':');
                int hh, mm;
                if (hm.Length != 2 || !int.TryParse(hm[0], out hh) || !int.TryParse(hm[1], out mm) || hh < 0 || hh > 23 || mm < 0 || mm > 59)
                {
                    lblErr.Text = "Horário inválido (use HH:mm)."; lblErr.Visibility = Visibility.Visible; return;
                }

                DateTime schedLocal = dpDate.SelectedDate.Value.Date.AddHours(hh).AddMinutes(mm);
                if (schedLocal <= DateTime.Now)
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
                    ScheduledStartUtc = schedLocal.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                    QrUrl = qr,
                    Tags = new List<string>(selTags),
                    Priority = sev == "critical" ? 1 : 0
                };

                if (!EmergencyAlertDialog.ShowReviewConfirmationModal(dlg, req, playerName, schedLocal, EmergencyAlertDialog.FormatDurationShort(req.DurationSeconds)))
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
            st.Children.Add(MakeFieldLabel("NOME DO MODELO (BOTÃO RÁPIDO)"));
            var txtName = new TextBox { Height = 28, Text = existing != null ? existing.Name : string.Empty, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 8) };
            st.Children.Add(txtName);

            st.Children.Add(MakeFieldLabel("TÍTULO (OPCIONAL — ACEITA {Variável})"));
            var txtTitle = new TextBox { Height = 28, Text = existing != null ? existing.Title : string.Empty, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 8) };
            st.Children.Add(txtTitle);

            st.Children.Add(MakeFieldLabel("MENSAGEM (ACEITA {Pessoa}, {Local}, ETC.)"));
            var txtMsg = new TextBox { Height = 85, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(8, 6, 8, 6), Text = existing != null ? existing.Message : string.Empty, Style = UiStyles.CreateModernTextBoxStyle(), Margin = new Thickness(0, 0, 0, 8) };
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

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = st };
            Grid.SetRow(scroll, 0);
            root.Children.Add(scroll);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            var btnCancel = UiStyles.CreateGhostButton("Cancelar", 28);
            btnCancel.IsCancel = true;
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.Click += (s, e) => dlg.Close();
            var btnSave = UiStyles.CreatePrimaryButton("Salvar Modelo", 28, UiStyles.IconCheck);
            btnSave.Click += (s, e) =>
            {
                int mins;
                if (!int.TryParse((txtMins.Text ?? string.Empty).Trim(), out mins) || mins < 1) mins = 3;
                string sVal = radC.IsChecked == true ? "critical" : (radW.IsChecked == true ? "warning" : "info");
                AlertLibraryStore.UpsertTemplate(new SavedAlertTemplate
                {
                    Id = existing != null ? existing.Id : null,
                    Name = txtName.Text,
                    Title = txtTitle.Text,
                    Message = txtMsg.Text,
                    Mode = radF.IsChecked == true ? "fullscreen" : "ticker",
                    Severity = sVal,
                    DurationSeconds = mins * 60,
                    QrUrl = txtQr.Text,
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
