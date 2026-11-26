using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VideoKioskSync.Client
{
    public class FolderDialog : Window
    {
        private readonly SyncApiClient _api;
        private TextBox _txtPath;
        private ListBox _lstPreview;
        private TextBlock _lblPreviewHeader;
        private TextBlock _lblStatus;
        private Button _btnSave;
        private ProgressBar _progBar;

        public string NewFolder { get; private set; }

        public FolderDialog(SyncApiClient api, string currentPath)
        {
            _api = api;
            Title = "Alterar Pasta de Mídias do Totem";
            Width = 560;
            Height = 470;
            MinWidth = 480;
            MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.CanResize;
            UiStyles.ApplyNotionWindowDefaults(this);
            Background = Theme.WindowBg;
            Foreground = Theme.TextPrimary;
            Icon = UiStyles.GetAppIcon();

            BuildUi(currentPath ?? "");
        }

        private void BuildUi(string currentPath)
        {
            var outer = new Grid();
            outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var root = new Grid { Margin = new Thickness(20, 16, 20, 12) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Header
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 1: Input & Browse
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 2: Shortcuts
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 3: Preview ListBox
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 4: Status

            // 0: Header
            var hdrRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 12) };
            var ico = UiStyles.CreateVectorIcon(UiStyles.IconFolder, Theme.AccentBrush, 16, 1.9, false);
            ico.Margin = new Thickness(0, 0, 8, 0);
            hdrRow.Children.Add(ico);
            hdrRow.Children.Add(new TextBlock
            {
                Text = "Pasta de Mídias do Totem",
                FontSize = 16.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary
            });
            Grid.SetRow(hdrRow, 0);
            root.Children.Add(hdrRow);

            // 1: Input with Browse button
            var inputPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            inputPanel.Children.Add(new TextBlock
            {
                Text = "Caminho da pasta no Totem:",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 0, 0, 5)
            });

            var pathGrid = new Grid();
            pathGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pathGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _txtPath = new TextBox
            {
                Text = currentPath,
                Height = 32,
                Style = UiStyles.CreateModernTextBoxStyle(),
                ToolTip = "Digite o caminho da pasta no computador do Totem (ex: C:\\Videos)"
            };
            _txtPath.TextChanged += (s, e) => UpdateFolderPreview();
            Grid.SetColumn(_txtPath, 0);
            Grid.SetColumnSpan(_txtPath, 2);
            pathGrid.Children.Add(_txtPath);

            inputPanel.Children.Add(pathGrid);
            Grid.SetRow(inputPanel, 1);
            root.Children.Add(inputPanel);

            // 2: Quick suggestions
            var quickPanel = new WrapPanel { Margin = new Thickness(0, 0, 0, 12), VerticalAlignment = VerticalAlignment.Center };
            quickPanel.Children.Add(new TextBlock
            {
                Text = "Atalhos:",
                FontSize = 11.5,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            });

            Action<string, string> addQuick = (name, path) =>
            {
                var btn = UiStyles.CreateGhostButton(name, 26);
                btn.Padding = new Thickness(8, 0, 8, 0);
                btn.FontSize = 11;
                btn.Margin = new Thickness(0, 2, 6, 2);
                btn.Click += (s, e) => { _txtPath.Text = path; };
                quickPanel.Children.Add(btn);
            };

            addQuick("Desktop", @"%USERPROFILE%\Desktop");
            addQuick("Videos", @"%USERPROFILE%\Videos");
            addQuick("C:\\", @"C:\");

            Grid.SetRow(quickPanel, 2);
            root.Children.Add(quickPanel);

            // 3: Files Preview List
            var previewGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            previewGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            previewGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _lblPreviewHeader = new TextBlock
            {
                Text = "Mídias encontradas nesta pasta:",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 5)
            };
            Grid.SetRow(_lblPreviewHeader, 0);
            previewGrid.Children.Add(_lblPreviewHeader);

            _lstPreview = new ListBox
            {
                Background = Theme.InputBg,
                BorderBrush = Theme.BorderBrush,
                Foreground = Theme.TextPrimary,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(2),
                ItemContainerStyle = UiStyles.CreateNotionListItemContainerStyle()
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(_lstPreview, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(_lstPreview, ScrollBarVisibility.Auto);
            Grid.SetRow(_lstPreview, 1);
            previewGrid.Children.Add(_lstPreview);

            Grid.SetRow(previewGrid, 3);
            root.Children.Add(previewGrid);

            // 4: Status & Prog
            var statusPanel = new StackPanel { MinHeight = 20 };
            _progBar = new ProgressBar
            {
                Height = 3,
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
            Grid.SetRow(statusPanel, 4);
            root.Children.Add(statusPanel);

            Grid.SetRow(root, 0);
            outer.Children.Add(root);

            // Footer buttons
            var footerBar = new Border
            {
                Background = Theme.CardBg,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(20, 10, 20, 10)
            };
            var btnPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            var btnCancel = UiStyles.CreateGhostButton("Cancelar", 32);
            btnCancel.Width = 96;
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.Click += (s, e) => { DialogResult = false; Close(); };
            btnPanel.Children.Add(btnCancel);

            _btnSave = UiStyles.CreatePrimaryButton("Salvar e Carregar", 32, UiStyles.IconSave);
            _btnSave.Width = 158;
            _btnSave.Click += OnSaveClick;
            btnPanel.Children.Add(_btnSave);

            footerBar.Child = btnPanel;
            Grid.SetRow(footerBar, 1);
            outer.Children.Add(footerBar);

            Content = outer;
            UpdateFolderPreview();
        }

        private void OnBrowseFolderClick(object sender, RoutedEventArgs e)
        {
            string current = Environment.ExpandEnvironmentVariables((_txtPath.Text ?? "").Trim());
            string selected = FolderBrowser.ShowDialog("Selecione a Pasta de Mídias (você pode ver os arquivos dentro)", current);
            if (!string.IsNullOrEmpty(selected))
            {
                _txtPath.Text = selected;
                UpdateFolderPreview();
            }
        }

        private void UpdateFolderPreview()
        {
            if (_lstPreview == null) return;
            _lstPreview.Items.Clear();

            string rawPath = (_txtPath.Text ?? "").Trim();
            if (string.IsNullOrEmpty(rawPath))
            {
                _lblPreviewHeader.Text = "Nenhuma pasta informada.";
                return;
            }

            string expanded = Environment.ExpandEnvironmentVariables(rawPath);

            if (Directory.Exists(expanded))
            {
                try
                {
                    string[] supported = { ".mp4", ".m4v", ".wmv", ".avi", ".mov", ".mkv", ".jpg", ".jpeg", ".png", ".bmp", ".gif" };
                    var files = Directory.GetFiles(expanded);
                    int count = 0;

                    foreach (var f in files)
                    {
                        string ext = Path.GetExtension(f).ToLowerInvariant();
                        bool isMatch = false;
                        for (int i = 0; i < supported.Length; i++)
                        {
                            if (supported[i] == ext) { isMatch = true; break; }
                        }

                        if (isMatch)
                        {
                            var fi = new FileInfo(f);
                            bool isImg = ext == ".jpg" || ext == ".jpeg" || ext == ".png" || ext == ".bmp" || ext == ".gif";
                            string sizeStr = string.Format("{0:0.0} MB", fi.Length / (1024.0 * 1024.0));

                            var row = new Grid();
                            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                            var ico = UiStyles.CreateVectorIcon(isImg ? UiStyles.IconImage : UiStyles.IconVideo, Theme.TextSecondaryBrush, 13, 1.6, false);
                            ico.Margin = new Thickness(0, 0, 8, 0);
                            Grid.SetColumn(ico, 0);
                            row.Children.Add(ico);

                            var nameTxt = new TextBlock {
                                Text = fi.Name,
                                FontSize = 12,
                                Foreground = Theme.TextPrimary,
                                VerticalAlignment = VerticalAlignment.Center,
                                TextTrimming = TextTrimming.CharacterEllipsis
                            };
                            Grid.SetColumn(nameTxt, 1);
                            row.Children.Add(nameTxt);

                            var sizeTxt = new TextBlock {
                                Text = sizeStr,
                                FontSize = 11,
                                Foreground = Theme.TextSecondaryBrush,
                                Margin = new Thickness(8, 0, 0, 0),
                                VerticalAlignment = VerticalAlignment.Center
                            };
                            Grid.SetColumn(sizeTxt, 2);
                            row.Children.Add(sizeTxt);

                            _lstPreview.Items.Add(new ListBoxItem { Content = row });
                            count++;
                        }
                    }

                    _lblPreviewHeader.Text = string.Format("Mídias encontradas nesta pasta ({0} arquivos):", count);
                    if (count == 0)
                    {
                        _lstPreview.Items.Add("Nenhum arquivo de vídeo ou imagem encontrado nesta pasta.");
                    }
                }
                catch (Exception ex)
                {
                    _lblPreviewHeader.Text = "Não foi possível listar arquivos locais: " + ex.Message;
                }
            }
            else
            {
                _lblPreviewHeader.Text = "Pasta remota no Totem:";
                _lstPreview.Items.Add("Este caminho será verificado e carregado diretamente no Totem ao salvar.");
            }
        }

        private async void OnSaveClick(object sender, RoutedEventArgs e)
        {
            var path = (_txtPath.Text ?? "").Trim();
            if (string.IsNullOrEmpty(path))
            {
                _lblStatus.Foreground = Theme.DangerBrush;
                _lblStatus.Text = "O caminho da pasta não pode ser vazio.";
                return;
            }

            _btnSave.IsEnabled = false;
            _txtPath.IsEnabled = false;
            _progBar.Visibility = Visibility.Visible;
            _lblStatus.Foreground = Theme.TextSecondaryBrush;
            _lblStatus.Text = "Enviando comando para o Totem...";

            try
            {
                string err = null;
                bool ok = await Task.Run(() => _api.SetFolder(path, out err));
                if (ok)
                {
                    NewFolder = path;
                    _lblStatus.Foreground = Theme.SuccessBrush;
                    _lblStatus.Text = "Pasta alterada com sucesso!";
                    await Task.Delay(400);
                    DialogResult = true;
                    Close();
                }
                else
                {
                    _lblStatus.Foreground = Theme.DangerBrush;
                    _lblStatus.Text = "Erro ao alterar pasta no Totem: " + (err ?? "Falha na requisição");
                    _btnSave.IsEnabled = true;
                    _txtPath.IsEnabled = true;
                    _progBar.Visibility = Visibility.Collapsed;
                }
            }
            catch (Exception ex)
            {
                _lblStatus.Foreground = Theme.DangerBrush;
                _lblStatus.Text = "Erro: " + ex.Message;
                _btnSave.IsEnabled = true;
                _txtPath.IsEnabled = true;
                _progBar.Visibility = Visibility.Collapsed;
            }
        }
    }
}
