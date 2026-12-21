using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VideoKioskSync.Client
{
    public static class TrustedClientsAuditDialog
    {
        public static void Show(
            Window owner,
            SyncApiClient api,
            bool canRevokeOthers,
            Action<string, bool, bool> showAlert)
        {
            if (api == null)
            {
                if (showAlert != null) showAlert("Conecte-se ao VKS Player antes de gerenciar dispositivos.", true, false);
                return;
            }

            var dlg = new Window
            {
                Title = "Dispositivos Confiados e Auditoria",
                Width = 640,
                Height = 460,
                MinWidth = 520,
                MinHeight = 360,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = owner,
                Icon = UiStyles.GetAppIcon(),
                ShowInTaskbar = false
            };
            UiStyles.ApplyNotionWindowDefaults(dlg);

            var root = new Grid { Margin = new Thickness(16, 12, 16, 14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var tabRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var btnRefresh = UiStyles.CreateGhostButton("Recarregar", 26, UiStyles.IconRefresh);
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
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = listHost
            };
            var cardBorder = UiStyles.CreateCard(new Thickness(10), 6);
            cardBorder.Child = scroll;
            Grid.SetRow(cardBorder, 1);
            root.Children.Add(cardBorder);

            var footerDock = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var btnClose = UiStyles.CreateGhostButton("Fechar", 28);
            btnClose.MinWidth = 82;
            btnClose.IsCancel = true;
            btnClose.Click += (s, e) => dlg.Close();
            DockPanel.SetDock(btnClose, Dock.Right);
            footerDock.Children.Add(btnClose);

            var lblStatus = new TextBlock
            {
                Text = "Carregando...",
                FontSize = 11,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            footerDock.Children.Add(lblStatus);
            Grid.SetRow(footerDock, 2);
            root.Children.Add(footerDock);

            Action loadCurrentTab = null;
            loadCurrentTab = async () =>
            {
                listHost.Children.Clear();
                lblStatus.Text = "Carregando dados do VKS Player...";

                if (!showAudit)
                {
                    TrustedClientsResponse resp = null;
                    string err = null;
                    bool ok = await Task.Run(() => api.GetTrustedClients(out resp, out err));
                    if (!ok || resp == null)
                    {
                        lblStatus.Text = err ?? "Falha ao consultar dispositivos confiados.";
                        return;
                    }
                    var clients = resp.Clients ?? new List<TrustedClientSummary>();
                    lblStatus.Text = string.Format("{0} dispositivo(s) confiado(s)", clients.Count);
                    if (clients.Count == 0)
                    {
                        listHost.Children.Add(new TextBlock
                        {
                            Text = "Nenhum dispositivo pareado encontrado.",
                            FontSize = 12,
                            Foreground = Theme.TextMutedBrush,
                            Margin = new Thickness(4, 8, 4, 8)
                        });
                        return;
                    }

                    for (int i = 0; i < clients.Count; i++)
                    {
                        var c = clients[i];
                        var rowBorder = new Border
                        {
                            Background = Theme.PanelAltBrush,
                            BorderBrush = c.IsCurrent ? Theme.AccentBrush : Theme.BorderBrush,
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(6),
                            Padding = new Thickness(10, 8, 10, 8),
                            Margin = new Thickness(0, 0, 0, 6)
                        };
                        var g = new Grid();
                        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                        var info = new StackPanel();
                        string title = (c.ClientName ?? "Cliente Remoto") + (c.IsCurrent ? "  (Este dispositivo)" : "");
                        info.Children.Add(new TextBlock
                        {
                            Text = title,
                            FontSize = 12.5,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = Theme.TextPrimary
                        });
                        string meta = string.Format("Origem: {0}  ·  IP: {1}  ·  Último acesso: {2}  ·  Expira: {3}",
                            c.PairedViaPin ? "PIN" : "Senha Fixa",
                            string.IsNullOrEmpty(c.LastIp) ? "-" : c.LastIp,
                            string.IsNullOrEmpty(c.LastSeenAt) ? (c.PairedAt ?? "-") : c.LastSeenAt,
                            c.ExpiresAt ?? "-");
                        info.Children.Add(new TextBlock
                        {
                            Text = meta,
                            FontSize = 10.5,
                            Foreground = Theme.TextSecondaryBrush,
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 2, 0, 0)
                        });
                        Grid.SetColumn(info, 0);
                        g.Children.Add(info);

                        if (canRevokeOthers && !c.IsCurrent)
                        {
                            string capturedId = c.ClientId;
                            string capturedName = c.ClientName ?? capturedId;
                            var btnRevoke = UiStyles.CreateDangerButton("Revogar", 24, UiStyles.IconTrash);
                            btnRevoke.FontSize = 10.5;
                            btnRevoke.Margin = new Thickness(8, 0, 0, 0);
                            btnRevoke.Click += async (s, e) =>
                            {
                                btnRevoke.IsEnabled = false;
                                string revErr = null;
                                bool revOk = await Task.Run(() => api.RevokeTrustedClient(capturedId, out revErr));
                                if (revOk)
                                {
                                    if (showAlert != null) showAlert(string.Format("Dispositivo \"{0}\" revogado.", capturedName), false, true);
                                    loadCurrentTab();
                                }
                                else
                                {
                                    btnRevoke.IsEnabled = true;
                                    lblStatus.Text = revErr ?? "Erro ao revogar dispositivo.";
                                }
                            };
                            Grid.SetColumn(btnRevoke, 1);
                            g.Children.Add(btnRevoke);
                        }

                        rowBorder.Child = g;
                        listHost.Children.Add(rowBorder);
                    }
                }
                else
                {
                    AuditLogResponse resp = null;
                    string err = null;
                    bool ok = await Task.Run(() => api.GetAuditLog(100, out resp, out err));
                    if (!ok || resp == null)
                    {
                        lblStatus.Text = err ?? "Falha ao consultar log de auditoria.";
                        return;
                    }
                    var entries = resp.Entries ?? new List<AuditLogEntry>();
                    lblStatus.Text = string.Format("Últimos {0} evento(s) registrados no Player", entries.Count);
                    if (entries.Count == 0)
                    {
                        listHost.Children.Add(new TextBlock
                        {
                            Text = "Nenhum evento de auditoria registrado ainda.",
                            FontSize = 12,
                            Foreground = Theme.TextMutedBrush,
                            Margin = new Thickness(4, 8, 4, 8)
                        });
                        return;
                    }

                    for (int i = 0; i < entries.Count; i++)
                    {
                        var ev = entries[i];
                        var rowBorder = new Border
                        {
                            BorderBrush = Theme.BorderBrush,
                            BorderThickness = new Thickness(0, 0, 0, 1),
                            Padding = new Thickness(4, 6, 4, 6)
                        };
                        var sp = new StackPanel();
                        sp.Children.Add(new TextBlock
                        {
                            Text = string.Format("[{0}] {1}  ·  {2} ({3})",
                                ev.TimestampUtc ?? "-",
                                ev.EventType ?? "EVENT",
                                ev.Actor ?? "-",
                                ev.Ip ?? "-"),
                            FontSize = 11,
                            FontFamily = new FontFamily("Consolas"),
                            FontWeight = FontWeights.SemiBold,
                            Foreground = Theme.TextPrimary,
                            TextWrapping = TextWrapping.Wrap
                        });
                        if (!string.IsNullOrEmpty(ev.Detail))
                        {
                            sp.Children.Add(new TextBlock
                            {
                                Text = ev.Detail,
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

            btnTabClients.Click += (s, e) =>
            {
                showAudit = false;
                btnTabClients.Style = UiStyles.CreateModernButtonStyle(Theme.Accent, Theme.AccentHover, Theme.AccentPressed, Theme.AccentText, 6, new Thickness(10, 3, 10, 3));
                btnTabAudit.Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 6, new Thickness(10, 3, 10, 3), Theme.Border);
                loadCurrentTab();
            };
            btnTabAudit.Click += (s, e) =>
            {
                showAudit = true;
                btnTabAudit.Style = UiStyles.CreateModernButtonStyle(Theme.Accent, Theme.AccentHover, Theme.AccentPressed, Theme.AccentText, 6, new Thickness(10, 3, 10, 3));
                btnTabClients.Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 6, new Thickness(10, 3, 10, 3), Theme.Border);
                loadCurrentTab();
            };
            btnRefresh.Click += (s, e) => loadCurrentTab();
            dlg.Loaded += (s, e) => loadCurrentTab();

            UiStyles.ApplyNotionChrome(dlg, dlg.Title, root, true, true);
            dlg.ShowDialog();
        }
    }
}
