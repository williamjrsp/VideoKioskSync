using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VideoKioskSync.Client
{
    public static class ImageDurationDialog
    {
        public static async Task ShowAsync(
            Window owner,
            SyncApiClient api,
            FolderResponse folderResponse,
            int currentDefaultSeconds,
            Func<int, int> snapStep5,
            Func<string, bool> isImageMediaPath,
            Func<bool> isClosingFn,
            Action<int> onSavedDefaultSeconds,
            Action<string, bool, bool> showAlert,
            Action<Func<Task>, string> runSafeAsync)
        {
            if (api == null || (isClosingFn != null && isClosingFn())) return;

            TotemConfigResponse cfg = null;
            string cfgErr = null;
            await Task.Run(() => api.GetRemoteConfig(out cfg, out cfgErr));
            if (isClosingFn != null && isClosingFn()) return;

            int selectedDefault = snapStep5(cfg != null && cfg.ImageDisplaySeconds > 0 ? cfg.ImageDisplaySeconds : currentDefaultSeconds);
            var existingMap = (cfg != null && cfg.ImageDurations != null)
                ? new Dictionary<string, int>(cfg.ImageDurations, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            var win = new Window
            {
                Title = "Tempo de Exibição das Imagens",
                Width = 480,
                Height = 420,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = owner,
                ResizeMode = ResizeMode.NoResize,
                Background = Theme.WindowBg,
                Foreground = Theme.TextPrimary,
                Icon = UiStyles.GetAppIcon()
            };
            UiStyles.ApplyNotionWindowDefaults(win);

            var root = new Grid { Margin = new Thickness(14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var lblDesc = new TextBlock
            {
                Text = "Defina por quantos segundos cada imagem fica visível no loop da pasta (de 5s em 5s, até 45s).",
                FontSize = 11.5,
                Foreground = Theme.TextSecondaryBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            };
            Grid.SetRow(lblDesc, 0);
            root.Children.Add(lblDesc);

            var defaultCard = UiStyles.CreateCard(new Thickness(10, 8, 10, 8), 6);
            defaultCard.Margin = new Thickness(0, 0, 0, 10);
            var defaultStack = new StackPanel();
            defaultStack.Children.Add(new TextBlock
            {
                Text = "TEMPO PADRÃO DE EXIBIÇÃO DE IMAGENS",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 6)
            });

            var presetsWrap = new WrapPanel();
            int[] presets = new int[] { 5, 10, 15, 20, 25, 30, 35, 40, 45 };
            for (int i = 0; i < presets.Length; i++)
            {
                int secVal = presets[i];
                var rad = new RadioButton
                {
                    GroupName = "RemoteDefaultImgDur",
                    Content = string.Format("{0}s", secVal),
                    IsChecked = secVal == selectedDefault,
                    Padding = new Thickness(8, 4, 8, 4),
                    Margin = new Thickness(0, 0, 4, 4),
                    Style = UiStyles.CreateModeSegmentStyle()
                };
                rad.Click += (s, e) => { selectedDefault = secVal; };
                presetsWrap.Children.Add(rad);
            }
            defaultStack.Children.Add(presetsWrap);
            defaultCard.Child = defaultStack;
            Grid.SetRow(defaultCard, 1);
            root.Children.Add(defaultCard);

            var listCard = UiStyles.CreateCard(new Thickness(10, 8, 10, 8), 6);
            var listGrid = new Grid();
            listGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            listGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            listGrid.Children.Add(new TextBlock
            {
                Text = "TEMPO INDIVIDUAL POR IMAGEM NA PASTA",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 6)
            });

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var rowsHost = new StackPanel();
            var pendingOverrides = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            var imgNames = new List<string>();
            if (folderResponse != null && folderResponse.Files != null)
            {
                for (int i = 0; i < folderResponse.Files.Count; i++)
                {
                    var f = folderResponse.Files[i];
                    if (f != null && !string.IsNullOrEmpty(f.FileName) && isImageMediaPath(f.FileName))
                    {
                        imgNames.Add(f.FileName);
                    }
                }
            }

            if (imgNames.Count == 0)
            {
                rowsHost.Children.Add(new TextBlock
                {
                    Text = "Nenhuma imagem encontrada na pasta selecionada do Player.",
                    FontSize = 11.5,
                    Foreground = Theme.TextMutedBrush,
                    Margin = new Thickness(4, 6, 4, 6)
                });
            }
            else
            {
                for (int i = 0; i < imgNames.Count; i++)
                {
                    string fname = imgNames[i];
                    int curVal = 0;
                    int foundVal;
                    if (existingMap.TryGetValue(fname, out foundVal) && foundVal > 0)
                    {
                        curVal = snapStep5(foundVal);
                    }
                    pendingOverrides[fname] = curVal;

                    var rGrid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                    rGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    rGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    var lblFile = new TextBlock
                    {
                        Text = fname,
                        FontSize = 11.5,
                        Foreground = Theme.TextPrimary,
                        VerticalAlignment = VerticalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        Margin = new Thickness(0, 0, 8, 0),
                        ToolTip = fname
                    };
                    Grid.SetColumn(lblFile, 0);
                    rGrid.Children.Add(lblFile);

                    var stepper = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    var lblStep = new TextBlock
                    {
                        Text = curVal <= 0 ? "Padrão" : string.Format("{0}s", curVal),
                        FontSize = 11,
                        FontFamily = new FontFamily("Consolas"),
                        FontWeight = FontWeights.SemiBold,
                        Foreground = curVal <= 0 ? Theme.TextSecondaryBrush : Theme.AccentBrush,
                        Width = 52,
                        TextAlignment = TextAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };

                    var btnPrev = new Button
                    {
                        Content = new TextBlock { Text = "‹", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = Theme.TextPrimary, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                        Width = 22,
                        Height = 22,
                        Focusable = true,
                        Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 5, new Thickness(0), Theme.Border)
                    };
                    var btnNext = new Button
                    {
                        Content = new TextBlock { Text = "›", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = Theme.TextPrimary, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                        Width = 22,
                        Height = 22,
                        Focusable = true,
                        Style = UiStyles.CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 5, new Thickness(0), Theme.Border)
                    };

                    string capturedName = fname;
                    btnPrev.Click += (s, e) =>
                    {
                        int v = pendingOverrides[capturedName];
                        v = (v <= 0) ? 0 : (v <= 5 ? 0 : v - 5);
                        pendingOverrides[capturedName] = v;
                        lblStep.Text = v <= 0 ? "Padrão" : string.Format("{0}s", v);
                        lblStep.Foreground = v <= 0 ? Theme.TextSecondaryBrush : Theme.AccentBrush;
                    };
                    btnNext.Click += (s, e) =>
                    {
                        int v = pendingOverrides[capturedName];
                        v = (v <= 0) ? 5 : Math.Min(45, v + 5);
                        pendingOverrides[capturedName] = v;
                        lblStep.Text = string.Format("{0}s", v);
                        lblStep.Foreground = Theme.AccentBrush;
                    };

                    stepper.Children.Add(btnPrev);
                    stepper.Children.Add(lblStep);
                    stepper.Children.Add(btnNext);
                    Grid.SetColumn(stepper, 1);
                    rGrid.Children.Add(stepper);
                    rowsHost.Children.Add(rGrid);
                }
            }

            scroll.Content = rowsHost;
            Grid.SetRow(scroll, 1);
            listGrid.Children.Add(scroll);
            listCard.Child = listGrid;
            Grid.SetRow(listCard, 2);
            root.Children.Add(listCard);

            var bottomBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var btnCancel = UiStyles.CreateGhostButton("Cancelar", 30);
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.IsCancel = true;
            btnCancel.Click += (s, e) => win.Close();
            bottomBtns.Children.Add(btnCancel);

            var btnSave = UiStyles.CreatePrimaryButton("Salvar", 30, UiStyles.IconSave);
            btnSave.IsDefault = true;
            btnSave.Click += (s, e) => runSafeAsync(async () =>
            {
                if (api == null)
                {
                    if (showAlert != null) showAlert("Conexão com o Player foi encerrada.", true, false);
                    return;
                }
                btnSave.IsEnabled = false;
                string err = null;
                bool ok = await Task.Run(() => api.SetImageDisplaySeconds(selectedDefault, out err, pendingOverrides));
                if (isClosingFn != null && isClosingFn()) return;
                if (ok)
                {
                    if (onSavedDefaultSeconds != null) onSavedDefaultSeconds(selectedDefault);
                    win.Close();
                    if (showAlert != null) showAlert(string.Format("Tempo de exibição das imagens salvo (padrão {0}s).", selectedDefault), false, true);
                }
                else
                {
                    btnSave.IsEnabled = true;
                    if (showAlert != null) showAlert(err ?? "Falha ao salvar tempo das imagens.", true, false);
                }
            }, "Tempo das imagens");
            bottomBtns.Children.Add(btnSave);
            Grid.SetRow(bottomBtns, 3);
            root.Children.Add(bottomBtns);

            UiStyles.ApplyNotionChrome(win, win.Title, root, false, false);
            win.ShowDialog();
        }
    }
}
