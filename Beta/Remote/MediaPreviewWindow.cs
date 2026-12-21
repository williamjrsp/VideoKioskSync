using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace VideoKioskSync.Client
{
    public static class MediaPreviewWindow
    {
        private static Window _activeWindow;

        public static void CloseActive()
        {
            if (_activeWindow != null)
            {
                try { _activeWindow.Close(); } catch { }
                _activeWindow = null;
            }
        }

        public static void ShowPreview(Window owner, string filePath, string displayFileName, Action<string> onError)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                if (onError != null) onError("Arquivo não encontrado para pré-visualização.");
                return;
            }

            CloseActive();

            string ext = (Path.GetExtension(filePath) ?? string.Empty).ToLowerInvariant();
            bool isImage = ext == ".jpg" || ext == ".jpeg" || ext == ".png" || ext == ".bmp" || ext == ".gif" || ext == ".tif" || ext == ".tiff";
            string fileName = !string.IsNullOrEmpty(displayFileName) ? displayFileName : Path.GetFileName(filePath);

            var win = new Window
            {
                Title = "Preview · " + fileName,
                Width = 540,
                Height = 360,
                MinWidth = 360,
                MinHeight = 240,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = owner,
                Icon = UiStyles.GetAppIcon(),
                ShowInTaskbar = false
            };
            UiStyles.ApplyNotionWindowDefaults(win);

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            if (!isImage)
            {
                root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            var viewport = new Border
            {
                Background = Brushes.Black
            };

            MediaElement media = null;
            DispatcherTimer progressTimer = null;

            if (isImage)
            {
                try
                {
                    var bmp = new System.Windows.Media.Imaging.BitmapImage();
                    bmp.BeginInit();
                    bmp.CreateOptions = System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreImageCache;
                    bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                    bmp.UriSource = new Uri(filePath, UriKind.Absolute);
                    bmp.EndInit();
                    bmp.Freeze();
                    viewport.Child = new Image
                    {
                        Source = bmp,
                        Stretch = Stretch.Uniform
                    };
                }
                catch (Exception ex)
                {
                    viewport.Child = new TextBlock
                    {
                        Text = "Erro ao carregar imagem: " + ex.Message,
                        Foreground = Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(16)
                    };
                }
            }
            else
            {
                var mediaGrid = new Grid();
                media = new MediaElement
                {
                    LoadedBehavior = MediaState.Manual,
                    UnloadedBehavior = MediaState.Stop,
                    Stretch = Stretch.Uniform,
                    IsMuted = true,
                    Volume = 1.0
                };
                var lblMediaError = new TextBlock
                {
                    Text = "",
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(16),
                    Visibility = Visibility.Collapsed
                };
                media.MediaFailed += (s, e) =>
                {
                    if (progressTimer != null) progressTimer.Stop();
                    lblMediaError.Text = "Não foi possível reproduzir o vídeo.";
                    lblMediaError.Visibility = Visibility.Visible;
                };
                media.MediaEnded += (s, e) =>
                {
                    media.Position = TimeSpan.Zero;
                    media.Play();
                };
                mediaGrid.Children.Add(media);
                mediaGrid.Children.Add(lblMediaError);
                viewport.Child = mediaGrid;
            }

            Grid.SetRow(viewport, 0);
            root.Children.Add(viewport);

            if (!isImage && media != null)
            {
                var controlsBar = new Border
                {
                    Background = Theme.CardBg,
                    BorderBrush = Theme.BorderBrush,
                    BorderThickness = new Thickness(0, 1, 0, 0),
                    Padding = new Thickness(12, 8, 12, 8)
                };

                var ctrlGrid = new Grid();
                ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                bool isPlaying = true;
                var btnPlayPause = UiStyles.CreateIconOnlyButton(UiStyles.IconPause, "Pausar", 28, false, 13);
                btnPlayPause.Click += (s, e) =>
                {
                    if (isPlaying)
                    {
                        media.Pause();
                        isPlaying = false;
                        btnPlayPause.Content = UiStyles.CreateVectorIcon(UiStyles.IconPlay, Theme.TextPrimary, 13, 1.85, false);
                        btnPlayPause.ToolTip = "Reproduzir";
                    }
                    else
                    {
                        media.Play();
                        isPlaying = true;
                        btnPlayPause.Content = UiStyles.CreateVectorIcon(UiStyles.IconPause, Theme.TextPrimary, 13, 1.85, false);
                        btnPlayPause.ToolTip = "Pausar";
                    }
                };
                Grid.SetColumn(btnPlayPause, 0);
                ctrlGrid.Children.Add(btnPlayPause);

                bool isSeeking = false;
                var slider = new Slider
                {
                    Minimum = 0,
                    Maximum = 100,
                    Value = 0,
                    IsMoveToPointEnabled = true,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(10, 0, 10, 0)
                };
                slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((s, e) => { isSeeking = true; }));
                slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((s, e) =>
                {
                    if (media.NaturalDuration.HasTimeSpan)
                    {
                        media.Position = TimeSpan.FromSeconds(slider.Value);
                    }
                    isSeeking = false;
                }));
                slider.PreviewMouseLeftButtonDown += (s, e) => { isSeeking = true; };
                slider.PreviewMouseLeftButtonUp += (s, e) =>
                {
                    if (media.NaturalDuration.HasTimeSpan)
                    {
                        media.Position = TimeSpan.FromSeconds(slider.Value);
                    }
                    isSeeking = false;
                };
                slider.LostMouseCapture += (s, e) => { isSeeking = false; };
                Grid.SetColumn(slider, 1);
                ctrlGrid.Children.Add(slider);

                var lblTime = new TextBlock
                {
                    Text = "00:00 / 00:00",
                    FontSize = 11.5,
                    FontFamily = new FontFamily("Cascadia Code, Consolas, Courier New, monospace"),
                    Foreground = Theme.TextSecondaryBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 10, 0)
                };
                Grid.SetColumn(lblTime, 2);
                ctrlGrid.Children.Add(lblTime);

                var btnMute = UiStyles.CreateIconOnlyButton(UiStyles.IconVolumeOff, "Ativar áudio", 28, false, 14);
                btnMute.Click += (s, e) =>
                {
                    media.IsMuted = !media.IsMuted;
                    btnMute.Content = UiStyles.CreateVectorIcon(
                        media.IsMuted ? UiStyles.IconVolumeOff : UiStyles.IconVolumeOn,
                        Theme.TextPrimary,
                        14,
                        1.85,
                        false);
                    btnMute.ToolTip = media.IsMuted ? "Ativar áudio" : "Silenciar áudio";
                };
                Grid.SetColumn(btnMute, 3);
                ctrlGrid.Children.Add(btnMute);

                controlsBar.Child = ctrlGrid;
                Grid.SetRow(controlsBar, 1);
                root.Children.Add(controlsBar);

                media.MediaOpened += (s, e) =>
                {
                    if (media.NaturalDuration.HasTimeSpan)
                    {
                        double totalSec = media.NaturalDuration.TimeSpan.TotalSeconds;
                        slider.Maximum = totalSec > 0 ? totalSec : 1;
                    }
                };

                progressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                progressTimer.Tick += (s, e) =>
                {
                    TimeSpan pos = media.Position;
                    TimeSpan dur = media.NaturalDuration.HasTimeSpan ? media.NaturalDuration.TimeSpan : TimeSpan.Zero;
                    if (!isSeeking && dur.TotalSeconds > 0)
                    {
                        slider.Maximum = dur.TotalSeconds;
                        slider.Value = Math.Min(dur.TotalSeconds, pos.TotalSeconds);
                    }
                    lblTime.Text = string.Format("{0:D2}:{1:D2} / {2:D2}:{3:D2}",
                        (int)pos.TotalMinutes, pos.Seconds,
                        (int)dur.TotalMinutes, dur.Seconds);
                };

                win.Loaded += (s, e) =>
                {
                    media.Source = new Uri(filePath, UriKind.Absolute);
                    media.Play();
                    progressTimer.Start();
                };
            }

            win.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    win.Close();
                }
            };

            win.Closed += (s, e) =>
            {
                if (progressTimer != null) progressTimer.Stop();
                if (media != null)
                {
                    try
                    {
                        media.Stop();
                        media.Close();
                        media.Source = null;
                    }
                    catch { }
                }
                if (_activeWindow == win)
                {
                    _activeWindow = null;
                }
            };

            _activeWindow = win;
            UiStyles.ApplyNotionChrome(win, win.Title, root, true, true);
            win.Show();
        }
    }
}
