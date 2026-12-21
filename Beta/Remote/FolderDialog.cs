using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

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
        private Button _btnCancel;
        private Button _btnUp;
        private Button _btnGo;
        private WrapPanel _quickPanel;
        private WrapPanel _historyPanel;
        private StackPanel _historySection;
        private ProgressBar _progBar;
        private string _parentPath;
        private DispatcherTimer _debounceTimer;
        private bool _suppressTextChanged;
        private bool _isClosed;
        private bool _isSaving;
        private int _browseRequestId;
        private CancellationTokenSource _cts = new CancellationTokenSource();

        public string NewFolder { get; private set; }

        public FolderDialog(SyncApiClient api, string currentPath)
        {
            _api = api;
            Title = "Alterar Pasta de Mídias do Totem";
            Width = 640;
            Height = 560;
            MinWidth = 540;
            MinHeight = 460;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.CanResize;
            UiStyles.ApplyNotionWindowDefaults(this);
            Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = UiStyles.CreateDarkScrollBarStyle();
            Background = Theme.WindowBg;
            Foreground = Theme.TextPrimary;
            Icon = UiStyles.GetAppIcon();

            _debounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(380) };
            _debounceTimer.Tick += (s, e) =>
            {
                _debounceTimer.Stop();
                if (_isClosed || _isSaving) return;
                var _t = LoadRemoteBrowseAsync((_txtPath.Text ?? "").Trim());
            };

            Closed += OnDialogClosed;
            BuildUi(currentPath ?? "");
        }

        private void OnDialogClosed(object sender, EventArgs e)
        {
            _isClosed = true;
            if (_debounceTimer != null)
            {
                _debounceTimer.Stop();
            }
            if (_cts != null)
            {
                try { _cts.Cancel(); } catch { }
                try { _cts.Dispose(); } catch { }
                _cts = null;
            }
        }

        private void BuildUi(string currentPath)
        {
            var outer = new Grid();
            outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var root = new Grid { Margin = new Thickness(20, 16, 20, 12) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Header
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 1: Input & Up/Go
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 2: Drives / Shortcuts
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 3: Player History
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 4: Remote Browser ListBox
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 5: Status

            // 0: Header
            var hdrRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 12) };
            var ico = UiStyles.CreateVectorIcon(UiStyles.IconFolder, Theme.AccentBrush, 16, 1.9, false);
            ico.Margin = new Thickness(0, 0, 8, 0);
            hdrRow.Children.Add(ico);
            hdrRow.Children.Add(new TextBlock
            {
                Text = "Pasta de Mídias no VKS Player (Totem)",
                FontSize = 16.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary
            });
            Grid.SetRow(hdrRow, 0);
            root.Children.Add(hdrRow);

            // 1: Input + Subir nível + Abrir
            var inputPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            inputPanel.Children.Add(new TextBlock
            {
                Text = "Caminho da pasta no computador do Totem:",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 0, 0, 5)
            });

            var pathGrid = new Grid();
            pathGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            pathGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pathGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _btnUp = UiStyles.CreateGhostButton("Subir", 32, UiStyles.IconArrowLeft);
            _btnUp.Margin = new Thickness(0, 0, 6, 0);
            _btnUp.ToolTip = "Voltar para a pasta pai no Totem";
            _btnUp.IsEnabled = false;
            _btnUp.Click += (s, e) =>
            {
                if (!_isSaving && !string.IsNullOrEmpty(_parentPath))
                {
                    NavigateRemote(_parentPath);
                }
            };
            Grid.SetColumn(_btnUp, 0);
            pathGrid.Children.Add(_btnUp);

            _txtPath = new TextBox
            {
                Text = currentPath,
                Height = 32,
                Style = UiStyles.CreateModernTextBoxStyle(),
                ToolTip = "Digite ou navegue pelo disco do Totem (ex: C:\\)"
            };
            _txtPath.TextChanged += (s, e) =>
            {
                if (_suppressTextChanged || _isClosed || _isSaving) return;
                if (_debounceTimer != null)
                {
                    _debounceTimer.Stop();
                    _debounceTimer.Start();
                }
            };
            _txtPath.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter && !_isSaving)
                {
                    if (_debounceTimer != null) _debounceTimer.Stop();
                    var _t = LoadRemoteBrowseAsync((_txtPath.Text ?? "").Trim());
                }
            };
            Grid.SetColumn(_txtPath, 1);
            pathGrid.Children.Add(_txtPath);

            _btnGo = UiStyles.CreateGhostButton("Abrir", 32, UiStyles.IconRefresh);
            _btnGo.Margin = new Thickness(6, 0, 0, 0);
            _btnGo.ToolTip = "Listar pastas e mídias deste caminho no Totem";
            _btnGo.Click += (s, e) =>
            {
                if (_isSaving) return;
                if (_debounceTimer != null) _debounceTimer.Stop();
                var _t = LoadRemoteBrowseAsync((_txtPath.Text ?? "").Trim());
            };
            Grid.SetColumn(_btnGo, 2);
            pathGrid.Children.Add(_btnGo);

            inputPanel.Children.Add(pathGrid);
            Grid.SetRow(inputPanel, 1);
            root.Children.Add(inputPanel);

            // 2: Drives / Atalhos do Totem
            _quickPanel = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(_quickPanel, 2);
            root.Children.Add(_quickPanel);

            // 3: Histórico de Pastas do Player
            _historySection = new StackPanel { Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };
            _historySection.Children.Add(new TextBlock
            {
                Text = "Histórico recente do Player (clique para voltar):",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 4)
            });
            _historyPanel = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            _historySection.Children.Add(_historyPanel);
            Grid.SetRow(_historySection, 3);
            root.Children.Add(_historySection);

            // 4: Remote Browser List
            var previewGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            previewGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            previewGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _lblPreviewHeader = new TextBlock
            {
                Text = "Consultando pastas do Totem...",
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
            _lstPreview.MouseDoubleClick += (s, e) =>
            {
                if (_isSaving) return;
                var lbi = _lstPreview.SelectedItem as ListBoxItem;
                if (lbi != null && lbi.Tag is string)
                {
                    NavigateRemote((string)lbi.Tag);
                }
            };
            Grid.SetRow(_lstPreview, 1);
            previewGrid.Children.Add(_lstPreview);

            Grid.SetRow(previewGrid, 4);
            root.Children.Add(previewGrid);

            // 5: Status & Prog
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
            Grid.SetRow(statusPanel, 5);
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

            _btnCancel = UiStyles.CreateGhostButton("Cancelar", 32);
            _btnCancel.Width = 96;
            _btnCancel.IsCancel = true;
            _btnCancel.Margin = new Thickness(0, 0, 8, 0);
            _btnCancel.Click += (s, e) =>
            {
                if (_isClosed) return;
                try { DialogResult = false; } catch { }
                Close();
            };
            btnPanel.Children.Add(_btnCancel);

            _btnSave = UiStyles.CreatePrimaryButton("Salvar e Carregar", 32, UiStyles.IconSave);
            _btnSave.Width = 158;
            _btnSave.Click += OnSaveClick;
            btnPanel.Children.Add(_btnSave);

            footerBar.Child = btnPanel;
            Grid.SetRow(footerBar, 1);
            outer.Children.Add(footerBar);

            UiStyles.ApplyNotionChrome(this, Title, outer, true, false);
            var _initTask = LoadRemoteBrowseAsync(currentPath);
        }

        private void NavigateRemote(string path)
        {
            if (_isClosed || _isSaving) return;
            if (_debounceTimer != null) _debounceTimer.Stop();
            _suppressTextChanged = true;
            try { _txtPath.Text = path ?? string.Empty; } finally { _suppressTextChanged = false; }
            var _t = LoadRemoteBrowseAsync(path);
        }

        private async Task LoadRemoteBrowseAsync(string path)
        {
            if (_api == null || _lstPreview == null || _isClosed || _isSaving) return;
            var cts = _cts;
            if (cts == null) return;
            CancellationToken ct = cts.Token;
            int reqId = ++_browseRequestId;
            _progBar.Visibility = Visibility.Visible;

            try
            {
                RemoteBrowseResponse resp = null;
                string err = null;
                bool ok = await Task.Run(() => _api.BrowseRemoteFolder(path, out resp, out err));

                // Descarta respostas obsoletas ou após fechamento da janela
                if (_isClosed || ct.IsCancellationRequested || reqId != _browseRequestId || _isSaving)
                {
                    return;
                }

                _progBar.Visibility = Visibility.Collapsed;
                _lstPreview.Items.Clear();

                if (!ok || resp == null)
                {
                    _lblPreviewHeader.Text = "Não foi possível consultar o Totem: " + (err ?? "Offline");
                    _lblStatus.Text = string.Empty;
                    return;
                }

                _parentPath = resp.ParentPath;
                if (_btnUp != null) _btnUp.IsEnabled = !string.IsNullOrEmpty(_parentPath);

                // Atualiza unidades e atalhos do Totem
                if (_quickPanel != null)
                {
                    _quickPanel.Children.Clear();
                    _quickPanel.Children.Add(new TextBlock
                    {
                        Text = "Discos e atalhos do Totem:",
                        FontSize = 11.5,
                        Foreground = Theme.TextSecondaryBrush,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 8, 0)
                    });
                    if (resp.Drives != null)
                    {
                        foreach (var d in resp.Drives)
                        {
                            string drivePath = d;
                            var btn = UiStyles.CreateGhostButton(drivePath, 24);
                            btn.Padding = new Thickness(8, 0, 8, 0);
                            btn.FontSize = 11;
                            btn.Margin = new Thickness(0, 2, 6, 2);
                            btn.Click += (s, e) => NavigateRemote(drivePath);
                            _quickPanel.Children.Add(btn);
                        }
                    }
                    if (!string.IsNullOrEmpty(resp.DesktopPath))
                    {
                        string dp = resp.DesktopPath;
                        var btn = UiStyles.CreateGhostButton("Desktop", 24);
                        btn.Padding = new Thickness(8, 0, 8, 0);
                        btn.FontSize = 11;
                        btn.Margin = new Thickness(0, 2, 6, 2);
                        btn.Click += (s, e) => NavigateRemote(dp);
                        _quickPanel.Children.Add(btn);
                    }
                    if (!string.IsNullOrEmpty(resp.VideosPath))
                    {
                        string vp = resp.VideosPath;
                        var btn = UiStyles.CreateGhostButton("Videos", 24);
                        btn.Padding = new Thickness(8, 0, 8, 0);
                        btn.FontSize = 11;
                        btn.Margin = new Thickness(0, 2, 6, 2);
                        btn.Click += (s, e) => NavigateRemote(vp);
                        _quickPanel.Children.Add(btn);
                    }
                }

                // Atualiza histórico do Player
                if (_historyPanel != null && _historySection != null)
                {
                    _historyPanel.Children.Clear();
                    if (resp.FolderHistory != null && resp.FolderHistory.Count > 0)
                    {
                        _historySection.Visibility = Visibility.Visible;
                        foreach (var h in resp.FolderHistory)
                        {
                            string histPath = h;
                            var btn = UiStyles.CreateGhostButton(histPath, 24, UiStyles.IconFolder);
                            btn.Padding = new Thickness(8, 0, 8, 0);
                            btn.FontSize = 10.5;
                            btn.Margin = new Thickness(0, 2, 6, 2);
                            btn.ToolTip = "Voltar para: " + histPath;
                            btn.Click += (s, e) => NavigateRemote(histPath);
                            _historyPanel.Children.Add(btn);
                        }
                    }
                    else
                    {
                        _historySection.Visibility = Visibility.Collapsed;
                    }
                }

                if (!resp.Success)
                {
                    _lblPreviewHeader.Text = resp.Error ?? "Pasta não encontrada no Totem.";
                    _lblStatus.Text = string.Empty;
                    return;
                }

                // Exibe eventual aviso/erro parcial (ex.: sem permissão para listar subpastas) mesmo com Success == true
                if (!string.IsNullOrEmpty(resp.Error))
                {
                    _lblStatus.Foreground = Theme.WarningBrush;
                    _lblStatus.Text = resp.Error;
                }
                else
                {
                    _lblStatus.Text = string.Empty;
                }

                int dirCount = resp.Directories != null ? resp.Directories.Count : 0;
                int fileCount = resp.Files != null ? resp.Files.Count : 0;
                _lblPreviewHeader.Text = string.Format("No Totem: {0} subpasta(s) • {1} mídia(s) — duplo clique abre a pasta", dirCount, fileCount);

                if (resp.Directories != null)
                {
                    foreach (var dir in resp.Directories)
                    {
                        string dirName = dir;
                        try
                        {
                            string fn = Path.GetFileName(dir);
                            if (!string.IsNullOrEmpty(fn)) dirName = fn;
                        }
                        catch { }

                        var row = new Grid();
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                        var ico = UiStyles.CreateVectorIcon(UiStyles.IconFolder, Theme.AccentBrush, 13, 1.7, false);
                        ico.Margin = new Thickness(0, 0, 8, 0);
                        Grid.SetColumn(ico, 0);
                        row.Children.Add(ico);

                        var nameTxt = new TextBlock { Text = dirName, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                        Grid.SetColumn(nameTxt, 1);
                        row.Children.Add(nameTxt);

                        var tagTxt = new TextBlock { Text = "Pasta", FontSize = 10.5, Foreground = Theme.TextSecondaryBrush, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                        Grid.SetColumn(tagTxt, 2);
                        row.Children.Add(tagTxt);

                        _lstPreview.Items.Add(new ListBoxItem { Content = row, Tag = dir });
                    }
                }

                if (resp.Files != null)
                {
                    foreach (var f in resp.Files)
                    {
                        if (f == null) continue;
                        var row = new Grid();
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                        var ico = UiStyles.CreateVectorIcon(f.IsImage ? UiStyles.IconImage : UiStyles.IconVideo, Theme.TextSecondaryBrush, 13, 1.6, false);
                        ico.Margin = new Thickness(0, 0, 8, 0);
                        Grid.SetColumn(ico, 0);
                        row.Children.Add(ico);

                        var nameTxt = new TextBlock { Text = f.FileName, FontSize = 12, Foreground = Theme.TextPrimary, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                        Grid.SetColumn(nameTxt, 1);
                        row.Children.Add(nameTxt);

                        var sizeTxt = new TextBlock { Text = f.SizeFormatted ?? "", FontSize = 11, Foreground = Theme.TextSecondaryBrush, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                        Grid.SetColumn(sizeTxt, 2);
                        row.Children.Add(sizeTxt);

                        _lstPreview.Items.Add(new ListBoxItem { Content = row });
                    }
                }

                if (dirCount == 0 && fileCount == 0)
                {
                    _lstPreview.Items.Add(!string.IsNullOrEmpty(resp.Error)
                        ? resp.Error
                        : "Nenhuma subpasta ou mídia encontrada nesta pasta do Totem.");
                }
            }
            catch (Exception ex)
            {
                if (!_isClosed && reqId == _browseRequestId && !_isSaving)
                {
                    _progBar.Visibility = Visibility.Collapsed;
                    _lblPreviewHeader.Text = "Erro ao consultar pasta do Totem: " + ex.Message;
                }
            }
        }

        private void SetSavingState(bool saving)
        {
            _isSaving = saving;
            if (_btnSave != null) _btnSave.IsEnabled = !saving;
            if (_btnCancel != null) _btnCancel.IsEnabled = !saving;
            if (_btnUp != null) _btnUp.IsEnabled = !saving && !string.IsNullOrEmpty(_parentPath);
            if (_btnGo != null) _btnGo.IsEnabled = !saving;
            if (_txtPath != null) _txtPath.IsEnabled = !saving;
            if (_lstPreview != null) _lstPreview.IsEnabled = !saving;
            if (_quickPanel != null) _quickPanel.IsEnabled = !saving;
            if (_historyPanel != null) _historyPanel.IsEnabled = !saving;
            if (_progBar != null) _progBar.Visibility = saving ? Visibility.Visible : Visibility.Collapsed;
        }

        private async void OnSaveClick(object sender, RoutedEventArgs e)
        {
            if (_isSaving || _isClosed) return;
            if (_debounceTimer != null) _debounceTimer.Stop();

            var path = (_txtPath.Text ?? "").Trim();
            if (string.IsNullOrEmpty(path))
            {
                _lblStatus.Foreground = Theme.DangerBrush;
                _lblStatus.Text = "O caminho da pasta não pode ser vazio.";
                return;
            }

            SetSavingState(true);
            _lblStatus.Foreground = Theme.TextSecondaryBrush;
            _lblStatus.Text = "Enviando comando para o Totem...";

            try
            {
                string err = null;
                bool ok = await Task.Run(() => _api.SetFolder(path, out err));
                if (_isClosed) return;

                if (ok)
                {
                    NewFolder = path;
                    _lblStatus.Foreground = Theme.SuccessBrush;
                    _lblStatus.Text = "Pasta alterada com sucesso!";
                    await Task.Delay(400);
                    if (_isClosed) return;
                    try { DialogResult = true; } catch { }
                    Close();
                }
                else
                {
                    _lblStatus.Foreground = Theme.DangerBrush;
                    _lblStatus.Text = "Erro ao alterar pasta no Totem: " + (err ?? "Falha na requisição");
                    SetSavingState(false);
                }
            }
            catch (Exception ex)
            {
                if (_isClosed) return;
                _lblStatus.Foreground = Theme.DangerBrush;
                _lblStatus.Text = "Erro: " + ex.Message;
                SetSavingState(false);
            }
        }
    }
}
