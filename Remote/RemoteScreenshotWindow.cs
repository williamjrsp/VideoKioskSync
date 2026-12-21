using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace VideoKioskSync {
    public static class RemoteScreenshotWindow {
        public static void Show(Window owner, SyncApiClient api, string playerName) {
            if (api == null) return;

            string title = string.IsNullOrEmpty(playerName) ? "Captura de Tela — VKS Player" : ("Tela ao Vivo — " + playerName);
            var dlg = new Window {
                Title = title,
                Width = 780,
                Height = 500,
                MinWidth = 480,
                MinHeight = 320,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = owner,
                Background = Theme.WindowBg,
                Foreground = Theme.TextPrimary,
                Icon = UiStyles.GetAppIcon(),
                ShowInTaskbar = false
            };
            UiStyles.ApplyNotionWindowDefaults(dlg);

            var root = new Grid { Margin = new Thickness(14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var topBar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };

            var rightControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var chkAuto = new CheckBox {
                Content = "Auto-atualizar (3s)",
                FontSize = 11.5,
                Foreground = Theme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0),
                Style = UiStyles.CreateNotionCheckBoxStyle()
            };
            var btnRefresh = UiStyles.CreatePrimaryButton("Recarregar Agora", 28, UiStyles.IconRefresh);
            rightControls.Children.Add(chkAuto);
            rightControls.Children.Add(btnRefresh);
            DockPanel.SetDock(rightControls, Dock.Right);
            topBar.Children.Add(rightControls);

            var lblStatus = new TextBlock {
                Text = "Carregando captura do monitor Kiosk...",
                FontSize = 11.5,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            topBar.Children.Add(lblStatus);

            Grid.SetRow(topBar, 0);
            root.Children.Add(topBar);

            var imageHost = new Border {
                Background = Brushes.Black,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                ClipToBounds = true
            };
            var imgPreview = new Image {
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(imgPreview, BitmapScalingMode.HighQuality);
            imageHost.Child = imgPreview;
            Grid.SetRow(imageHost, 1);
            root.Children.Add(imageHost);

            var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var btnClose = UiStyles.CreateGhostButton("Fechar", 28);
            btnClose.IsCancel = true;
            btnClose.Click += (s, e) => dlg.Close();
            DockPanel.SetDock(btnClose, Dock.Right);
            footer.Children.Add(btnClose);
            footer.Children.Add(new TextBlock {
                Text = "Captura exclusiva do monitor configurado para reprodução Kiosk.",
                FontSize = 11,
                Foreground = Theme.TextMutedBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);

            bool closed = false;
            bool isFetching = false;
            var autoTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };

            Action fetchCapture = () => {
                if (closed || isFetching) return;
                isFetching = true;
                lblStatus.Text = "Capturando tela...";
                lblStatus.Foreground = Theme.TextSecondaryBrush;

                Task.Run(() => {
                    byte[] bytes;
                    string err;
                    bool ok = api.GetScreenshotBytes(out bytes, out err);
                    dlg.Dispatcher.BeginInvoke(new Action(() => {
                        isFetching = false;
                        if (closed) return;
                        if (!ok || bytes == null || bytes.Length == 0) {
                            lblStatus.Text = !string.IsNullOrEmpty(err) ? err : "Falha na captura.";
                            lblStatus.Foreground = Theme.DangerBrush;
                            return;
                        }
                        try {
                            using (var ms = new MemoryStream(bytes)) {
                                var bmp = new BitmapImage();
                                bmp.BeginInit();
                                bmp.CacheOption = BitmapCacheOption.OnLoad;
                                bmp.StreamSource = ms;
                                bmp.EndInit();
                                bmp.Freeze();
                                imgPreview.Source = bmp;
                            }
                            lblStatus.Text = string.Format("Atualizado às {0:HH:mm:ss} ({1} KB)",
                                DateTime.Now, Math.Max(1, bytes.Length / 1024));
                            lblStatus.Foreground = Theme.SuccessBrush;
                        } catch (Exception ex) {
                            lblStatus.Text = "Erro ao decodificar imagem: " + ex.Message;
                            lblStatus.Foreground = Theme.DangerBrush;
                        }
                    }));
                });
            };

            btnRefresh.Click += (s, e) => fetchCapture();
            autoTimer.Tick += (s, e) => fetchCapture();
            chkAuto.Checked += (s, e) => { autoTimer.Start(); fetchCapture(); };
            chkAuto.Unchecked += (s, e) => autoTimer.Stop();
            dlg.Closed += (s, e) => {
                closed = true;
                autoTimer.Stop();
            };

            UiStyles.ApplyNotionChrome(dlg, title, root, true, true);
            dlg.Loaded += (s, e) => fetchCapture();
            dlg.Show();
        }
    }
}
