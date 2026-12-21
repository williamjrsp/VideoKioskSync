using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VideoKioskSync
{
    public static class QuickInfoDialog
    {
        public static void Show(Window owner, SyncApiClient api, string playerName, bool canEdit, Action<string, bool, bool> onNotify)
        {
            if (api == null)
            {
                if (onNotify != null) onNotify("Conecte-se ao VKS Player antes de enviar um informativo.", true, false);
                return;
            }

            string safeName = string.IsNullOrWhiteSpace(playerName) ? "VKS Player" : playerName.Trim();
            ShowInternal(owner, api, safeName, 1, false, canEdit, onNotify);
        }

        public static bool ShowForBatch(Window owner, int targetCount, out EmergencyAlertRequest confirmedRequest)
        {
            confirmedRequest = null;
            int safeCount = targetCount > 0 ? targetCount : 1;
            string targetSummary = string.Format("{0} Players selecionados", safeCount);
            EmergencyAlertRequest result = ShowInternal(owner, null, targetSummary, safeCount, true, true, null);
            if (result != null)
            {
                confirmedRequest = result;
                AlertLibraryStore.RecordSent(result, targetSummary);
                return true;
            }
            return false;
        }

        private static EmergencyAlertRequest ShowInternal(
            Window owner,
            SyncApiClient api,
            string targetDescription,
            int targetCount,
            bool isBatch,
            bool canEdit,
            Action<string, bool, bool> onNotify)
        {
            EmergencyAlertRequest batchConfirmed = null;
            var defaults = AlertLibraryStore.GetDefaults();

            var dlg = new Window
            {
                Title = isBatch
                    ? string.Format("Informativo Pontual em Lote ({0} Players)", targetCount)
                    : string.Format("Informativo Pontual — {0}", targetDescription),
                Width = 780,
                Height = 640,
                MinWidth = 640,
                MinHeight = 520,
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
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Active banner / batch banner
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Body
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer

            // Banner superior
            var activeBanner = new Border
            {
                Background = Theme.PanelAltBrush,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 10),
                Visibility = isBatch ? Visibility.Visible : Visibility.Collapsed
            };
            var activeBannerText = new TextBlock
            {
                Text = isBatch
                    ? string.Format("Destino do envio em lote: {0}", targetDescription)
                    : string.Empty,
                FontSize = 11.5,
                Foreground = Theme.TextPrimary,
                TextWrapping = TextWrapping.Wrap
            };
            activeBanner.Child = activeBannerText;
            Grid.SetRow(activeBanner, 0);
            root.Children.Add(activeBanner);

            // Corpo em 2 colunas: Esquerda (Composer) | Direita (Modelos + Recentes + Prévia)
            var cols = new Grid();
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.85, GridUnitType.Star) });
            Grid.SetRow(cols, 1);
            root.Children.Add(cols);

            // ESTADO DO FORMULÁRIO
            string rawTitleTemplate = defaults.DefaultTitlePrefix ?? string.Empty;
            string rawMsgTemplate = string.Empty;
            var placeholderInputs = new Dictionary<string, TextBox>(StringComparer.OrdinalIgnoreCase);
            var selectedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool suppressTemplateSync = false;

            // COLUNA ESQUERDA
            var leftCard = UiStyles.CreateCard(new Thickness(12, 10, 12, 12), 6);
            var leftStack = new StackPanel();
            if (!canEdit)
            {
                leftStack.IsEnabled = false;
                leftStack.Opacity = 0.65;
            }

            leftStack.Children.Add(new TextBlock
            {
                Text = "TÍTULO (OPCIONAL)",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 4)
            });
            var txtTitle = new TextBox
            {
                Text = defaults.DefaultTitlePrefix ?? string.Empty,
                Height = 28,
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 0, 8)
            };
            leftStack.Children.Add(txtTitle);

            leftStack.Children.Add(new TextBlock
            {
                Text = "MENSAGEM (OBRIGATÓRIA)",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 4)
            });
            var txtMessage = new TextBox
            {
                Height = 82,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalContentAlignment = VerticalAlignment.Top,
                Padding = new Thickness(8, 6, 8, 6),
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 0, 8)
            };
            leftStack.Children.Add(txtMessage);

            // Painel dinâmico de Variáveis ({Pessoa}, {Local}, etc.)
            var varsPanel = new Border
            {
                Background = Theme.PanelAltBrush,
                BorderBrush = Theme.Brush(Color.FromArgb(90, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 7, 8, 7),
                Margin = new Thickness(0, 0, 0, 8),
                Visibility = Visibility.Collapsed
            };
            var varsStack = new StackPanel();
            varsPanel.Child = varsStack;
            leftStack.Children.Add(varsPanel);

            // Modo + Severidade
            leftStack.Children.Add(new TextBlock
            {
                Text = "MODO E SEVERIDADE",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 4)
            });
            var modeRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            var radTicker = new RadioButton
            {
                GroupName = "QuickInfo_Mode",
                Content = "Faixa Rolante",
                IsChecked = !string.Equals(defaults.DefaultMode, "fullscreen", StringComparison.OrdinalIgnoreCase),
                Height = 25,
                Padding = new Thickness(10, 2, 10, 2),
                Margin = new Thickness(0, 0, 6, 4),
                Style = UiStyles.CreateModeSegmentStyle()
            };
            var radFullscreen = new RadioButton
            {
                GroupName = "QuickInfo_Mode",
                Content = "Tela Cheia",
                IsChecked = string.Equals(defaults.DefaultMode, "fullscreen", StringComparison.OrdinalIgnoreCase),
                Height = 25,
                Padding = new Thickness(10, 2, 10, 2),
                Margin = new Thickness(0, 0, 12, 4),
                Style = UiStyles.CreateModeSegmentStyle()
            };
            var radInfo = new RadioButton
            {
                GroupName = "QuickInfo_Sev",
                Content = "Informativo",
                IsChecked = string.Equals(defaults.DefaultSeverity, "info", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(defaults.DefaultSeverity),
                Height = 25,
                Padding = new Thickness(10, 2, 10, 2),
                Margin = new Thickness(0, 0, 4, 4),
                Style = UiStyles.CreateModeSegmentStyle()
            };
            var radWarning = new RadioButton
            {
                GroupName = "QuickInfo_Sev",
                Content = "Aviso",
                IsChecked = string.Equals(defaults.DefaultSeverity, "warning", StringComparison.OrdinalIgnoreCase),
                Height = 25,
                Padding = new Thickness(10, 2, 10, 2),
                Margin = new Thickness(0, 0, 4, 4),
                Style = UiStyles.CreateModeSegmentStyle()
            };
            var radCritical = new RadioButton
            {
                GroupName = "QuickInfo_Sev",
                Content = "Crítico",
                IsChecked = string.Equals(defaults.DefaultSeverity, "critical", StringComparison.OrdinalIgnoreCase),
                Height = 25,
                Padding = new Thickness(10, 2, 10, 2),
                Margin = new Thickness(0, 0, 0, 4),
                Style = UiStyles.CreateModeSegmentStyle()
            };
            modeRow.Children.Add(radTicker);
            modeRow.Children.Add(radFullscreen);
            modeRow.Children.Add(radInfo);
            modeRow.Children.Add(radWarning);
            modeRow.Children.Add(radCritical);
            leftStack.Children.Add(modeRow);

            // Duração com chips rápidos
            leftStack.Children.Add(new TextBlock
            {
                Text = "DURAÇÃO (MINUTOS)",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 2, 0, 4)
            });
            int defMins = defaults.DefaultDurationSeconds > 0 ? Math.Max(1, defaults.DefaultDurationSeconds / 60) : 3;
            var durWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var txtDurationMins = new TextBox
            {
                Text = defMins.ToString(CultureInfo.InvariantCulture),
                Width = 54,
                Height = 26,
                MaxLength = 4,
                FontFamily = new FontFamily("Consolas"),
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 6, 4)
            };
            durWrap.Children.Add(txtDurationMins);
            int[] quickMins = new int[] { 1, 3, 5, 15, 30 };
            for (int i = 0; i < quickMins.Length; i++)
            {
                int mVal = quickMins[i];
                var chip = UiStyles.CreateGhostButton(string.Format("{0}m", mVal), 26);
                chip.FontSize = 10.5;
                chip.Padding = new Thickness(8, 0, 8, 0);
                chip.Margin = new Thickness(0, 0, 4, 4);
                chip.Click += (cs, ce) =>
                {
                    txtDurationMins.Text = mVal.ToString(CultureInfo.InvariantCulture);
                };
                durWrap.Children.Add(chip);
            }
            leftStack.Children.Add(durWrap);

            // QR Code URL opcional
            leftStack.Children.Add(new TextBlock
            {
                Text = "QR CODE OPCIONAL (URL)",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 4)
            });
            var txtQrUrl = new TextBox
            {
                Height = 28,
                Style = UiStyles.CreateModernTextBoxStyle(),
                ToolTip = "Opcional: cole uma URL http:// ou https:// para exibir um QR Code junto ao informativo",
                Margin = new Thickness(0, 0, 0, 8)
            };
            leftStack.Children.Add(txtQrUrl);

            // Tags
            leftStack.Children.Add(new TextBlock
            {
                Text = "TAGS",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 4)
            });
            var tagsWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            leftStack.Children.Add(tagsWrap);

            var newTagRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            var txtNewTag = new TextBox
            {
                Width = 150,
                Height = 25,
                Style = UiStyles.CreateModernTextBoxStyle(),
                Margin = new Thickness(0, 0, 6, 0)
            };
            var btnAddTag = UiStyles.CreateGhostButton("+ Nova tag", 25);
            btnAddTag.FontSize = 10.5;
            newTagRow.Children.Add(txtNewTag);
            newTagRow.Children.Add(btnAddTag);
            leftStack.Children.Add(newTagRow);

            var lblError = new TextBlock
            {
                FontSize = 11,
                Foreground = Theme.DangerBrush,
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 2, 0, 4)
            };
            leftStack.Children.Add(lblError);

            var leftScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(0, 0, 4, 0),
                Content = leftStack
            };
            leftCard.Child = leftScroll;
            Grid.SetColumn(leftCard, 0);
            cols.Children.Add(leftCard);

            // COLUNA DIREITA: Prévia + Modelos Rápidos + Recentes
            var rightStack = new StackPanel();

            // Prévia compacta
            var previewCard = UiStyles.CreateCard(new Thickness(12, 10, 12, 10), 6);
            previewCard.Margin = new Thickness(0, 0, 0, 10);
            var previewInner = new StackPanel();
            previewInner.Children.Add(UiStyles.CreateSectionHeader("PRÉVIA DO INFORMATIVO", UiStyles.IconMonitor, Theme.TextSecondaryBrush));

            var previewScreen = new Border
            {
                Background = Theme.Brush(Color.FromRgb(10, 18, 34)),
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(0, 8, 0, 0),
                Padding = new Thickness(10, 10, 10, 10)
            };
            var previewContentRow = new DockPanel();
            var qrPreviewBox = new Border
            {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(3),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            var imgQrPreview = new Image { Width = 44, Height = 44, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(imgQrPreview, BitmapScalingMode.NearestNeighbor);
            qrPreviewBox.Child = imgQrPreview;
            DockPanel.SetDock(qrPreviewBox, Dock.Right);
            previewContentRow.Children.Add(qrPreviewBox);

            var previewTextStack = new StackPanel();
            var lblPreviewBadge = UiStyles.CreateBadge("INFORMATIVO", EmergencyAlertDialog.GetSeverityTint("info"), Theme.AccentLabel, 9.5, new Thickness(6, 2, 6, 2));
            lblPreviewBadge.HorizontalAlignment = HorizontalAlignment.Left;
            lblPreviewBadge.Margin = new Thickness(0, 0, 0, 5);
            previewTextStack.Children.Add(lblPreviewBadge);

            var lblPreviewTitle = new TextBlock
            {
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed
            };
            previewTextStack.Children.Add(lblPreviewTitle);

            var lblPreviewMsg = new TextBlock
            {
                FontSize = 11.5,
                Foreground = Theme.Brush(Color.FromRgb(226, 232, 240)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            };
            previewTextStack.Children.Add(lblPreviewMsg);
            previewContentRow.Children.Add(previewTextStack);
            previewScreen.Child = previewContentRow;
            previewInner.Children.Add(previewScreen);
            previewCard.Child = previewInner;
            rightStack.Children.Add(previewCard);

            // Modelos Salvos
            var templatesCard = UiStyles.CreateCard(new Thickness(12, 10, 12, 10), 6);
            templatesCard.Margin = new Thickness(0, 0, 0, 10);
            var templatesInner = new StackPanel();
            templatesInner.Children.Add(UiStyles.CreateSectionHeader("MODELOS SALVOS (1 CLIQUE)", UiStyles.IconAlert, Theme.TextSecondaryBrush));
            var templatesWrap = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            templatesInner.Children.Add(templatesWrap);
            templatesCard.Child = templatesInner;
            rightStack.Children.Add(templatesCard);

            // Enviados Recentemente
            var historyCard = UiStyles.CreateCard(new Thickness(12, 10, 12, 10), 6);
            var historyInner = new StackPanel();
            var historyHeader = new DockPanel();
            var btnClearHistory = UiStyles.CreateDangerButton("Limpar", 20);
            btnClearHistory.FontSize = 10;
            btnClearHistory.Padding = new Thickness(7, 0, 7, 0);
            btnClearHistory.ToolTip = "Apagar todas as mensagens enviadas recentemente";
            btnClearHistory.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(btnClearHistory, Dock.Right);
            historyHeader.Children.Add(btnClearHistory);
            historyHeader.Children.Add(UiStyles.CreateSectionHeader("ENVIADOS RECENTEMENTE", UiStyles.IconClock, Theme.TextSecondaryBrush));
            historyInner.Children.Add(historyHeader);
            var historyStack = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            historyInner.Children.Add(historyStack);
            historyCard.Child = historyInner;
            rightStack.Children.Add(historyCard);

            var rightScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(0, 0, 4, 0),
                Content = rightStack
            };
            Grid.SetColumn(rightScroll, 2);
            cols.Children.Add(rightScroll);

            // FOOTER
            var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var footerBtns = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(footerBtns, Dock.Right);

            var btnClose = UiStyles.CreateGhostButton("Fechar", 30);
            btnClose.MinWidth = 82;
            btnClose.Margin = new Thickness(0, 0, 8, 0);
            btnClose.IsCancel = true;
            btnClose.Click += (s, e) => dlg.Close();
            footerBtns.Children.Add(btnClose);

            var btnSend = UiStyles.CreatePrimaryButton("Revisar e Enviar", 30, UiStyles.IconAlert);
            btnSend.MinWidth = 155;
            btnSend.IsEnabled = canEdit;
            footerBtns.Children.Add(btnSend);
            footer.Children.Add(footerBtns);

            var lblFooterStatus = new TextBlock
            {
                Text = "Pronto para enviar.",
                FontSize = 11,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            footer.Children.Add(lblFooterStatus);
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);

            // HELPERS INTERNOS
            Func<string> getSeverity = () =>
            {
                if (radCritical.IsChecked == true) return "critical";
                if (radWarning.IsChecked == true) return "warning";
                return "info";
            };

            Action updatePreview = () =>
            {
                string sev = getSeverity();
                Color sevColor = EmergencyAlertDialog.GetSeverityColor(sev);
                Color sevTint = EmergencyAlertDialog.GetSeverityTint(sev);
                var badgeText = lblPreviewBadge.Child as TextBlock;
                if (badgeText != null)
                {
                    badgeText.Text = EmergencyAlertDialog.GetSeverityDisplayLabel(sev).ToUpperInvariant();
                    badgeText.Foreground = Theme.Brush(sevColor);
                }
                lblPreviewBadge.Background = Theme.Brush(sevTint);

                string t = txtTitle.Text != null ? txtTitle.Text.Trim() : string.Empty;
                if (t.Length > 0)
                {
                    lblPreviewTitle.Text = t;
                    lblPreviewTitle.Visibility = Visibility.Visible;
                }
                else
                {
                    lblPreviewTitle.Visibility = Visibility.Collapsed;
                }

                string m = txtMessage.Text != null ? txtMessage.Text.Trim() : string.Empty;
                lblPreviewMsg.Text = m.Length > 0 ? m : "Digite a mensagem ao lado ou escolha um modelo...";

                string qrErr;
                string qrText = txtQrUrl.Text != null ? txtQrUrl.Text.Trim() : string.Empty;
                if (qrText.Length > 0 && QrCodeGenerator.IsSupportedUrl(qrText, out qrErr))
                {
                    var bmp = QrCodeGenerator.CreateBitmapSource(qrText, 88);
                    if (bmp != null)
                    {
                        imgQrPreview.Source = bmp;
                        qrPreviewBox.Visibility = Visibility.Visible;
                    }
                    else
                    {
                        qrPreviewBox.Visibility = Visibility.Collapsed;
                    }
                }
                else
                {
                    qrPreviewBox.Visibility = Visibility.Collapsed;
                }
            };

            Action applyPlaceholdersToInputs = () =>
            {
                if (placeholderInputs.Count == 0) return;
                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in placeholderInputs)
                {
                    string val = kv.Value.Text != null ? kv.Value.Text.Trim() : string.Empty;
                    map[kv.Key] = val.Length > 0 ? val : ("{" + kv.Key + "}");
                }
                suppressTemplateSync = true;
                txtTitle.Text = AlertLibraryStore.ApplyPlaceholders(rawTitleTemplate, map);
                txtMessage.Text = AlertLibraryStore.ApplyPlaceholders(rawMsgTemplate, map);
                suppressTemplateSync = false;
                updatePreview();
            };

            Action<string, string> rebuildPlaceholdersUi = (titleTpl, msgTpl) =>
            {
                rawTitleTemplate = titleTpl ?? string.Empty;
                rawMsgTemplate = msgTpl ?? string.Empty;
                placeholderInputs.Clear();
                varsStack.Children.Clear();

                var vars = AlertLibraryStore.ExtractPlaceholders(rawTitleTemplate + "\n" + rawMsgTemplate);
                if (vars.Count == 0)
                {
                    varsPanel.Visibility = Visibility.Collapsed;
                    return;
                }

                varsStack.Children.Add(new TextBlock
                {
                    Text = "PREENCHER VARIÁVEIS DO MODELO",
                    FontSize = 9.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = Theme.AccentLabelBrush,
                    Margin = new Thickness(0, 0, 0, 6)
                });

                for (int i = 0; i < vars.Count; i++)
                {
                    string varName = vars[i];
                    var row = new Grid { Margin = new Thickness(0, 0, 0, 5) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(105) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                    row.Children.Add(new TextBlock
                    {
                        Text = varName + ":",
                        FontSize = 11,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Theme.TextPrimary,
                        VerticalAlignment = VerticalAlignment.Center
                    });

                    var box = new TextBox
                    {
                        Height = 25,
                        Style = UiStyles.CreateModernTextBoxStyle()
                    };
                    box.TextChanged += (s, e) => applyPlaceholdersToInputs();
                    Grid.SetColumn(box, 1);
                    row.Children.Add(box);
                    varsStack.Children.Add(row);
                    placeholderInputs[varName] = box;
                }

                varsPanel.Visibility = Visibility.Visible;
            };

            Action rebuildTagsUi = null;
            rebuildTagsUi = () =>
            {
                tagsWrap.Children.Clear();
                var allTags = AlertLibraryStore.ListTags();
                if (allTags.Count == 0)
                {
                    tagsWrap.Children.Add(new TextBlock
                    {
                        Text = "Nenhuma tag cadastrada ainda.",
                        FontSize = 10.5,
                        Foreground = Theme.TextMutedBrush,
                        Margin = new Thickness(0, 2, 0, 4)
                    });
                    return;
                }
                for (int i = 0; i < allTags.Count; i++)
                {
                    string t = allTags[i];
                    bool isSel = selectedTags.Contains(t);
                    var chk = new CheckBox
                    {
                        Content = t,
                        IsChecked = isSel,
                        Style = UiStyles.CreateNotionCheckBoxStyle(),
                        Margin = new Thickness(0, 0, 8, 4),
                        FontSize = 11,
                        Foreground = Theme.TextPrimary
                    };
                    chk.Checked += (s, e) => selectedTags.Add(t);
                    chk.Unchecked += (s, e) => selectedTags.Remove(t);
                    tagsWrap.Children.Add(chk);
                }
            };

            Action<EmergencyAlertRequest, string, string> loadIntoForm = (req, tplTitle, tplMsg) =>
            {
                if (req == null) return;
                suppressTemplateSync = true;
                txtTitle.Text = tplTitle ?? (req.Title ?? string.Empty);
                txtMessage.Text = tplMsg ?? (req.Message ?? string.Empty);
                suppressTemplateSync = false;

                radFullscreen.IsChecked = string.Equals(req.Mode, "fullscreen", StringComparison.OrdinalIgnoreCase);
                radTicker.IsChecked = !radFullscreen.IsChecked;

                string sev = (req.Severity ?? "info").ToLowerInvariant();
                radCritical.IsChecked = sev == "critical";
                radWarning.IsChecked = sev == "warning";
                radInfo.IsChecked = sev != "critical" && sev != "warning";

                if (req.DurationSeconds > 0)
                {
                    txtDurationMins.Text = Math.Max(1, (int)Math.Ceiling(req.DurationSeconds / 60.0)).ToString(CultureInfo.InvariantCulture);
                }
                txtQrUrl.Text = req.QrUrl ?? string.Empty;

                selectedTags.Clear();
                if (req.Tags != null)
                {
                    for (int i = 0; i < req.Tags.Count; i++)
                    {
                        selectedTags.Add(req.Tags[i]);
                    }
                }
                rebuildTagsUi();
                rebuildPlaceholdersUi(tplTitle ?? req.Title, tplMsg ?? req.Message);
                updatePreview();
            };

            Action rebuildTemplatesAndHistory = null;
            rebuildTemplatesAndHistory = () =>
            {
                templatesWrap.Children.Clear();
                var templates = AlertLibraryStore.ListTemplates();
                if (templates.Count == 0)
                {
                    templatesWrap.Children.Add(new TextBlock
                    {
                        Text = "Nenhum modelo salvo. Crie modelos na Central de Avisos.",
                        FontSize = 11,
                        Foreground = Theme.TextMutedBrush,
                        TextWrapping = TextWrapping.Wrap
                    });
                }
                else
                {
                    for (int i = 0; i < templates.Count; i++)
                    {
                        var tpl = templates[i];
                        var btn = UiStyles.CreateGhostButton(tpl.Name, 26);
                        btn.FontSize = 11;
                        btn.Padding = new Thickness(9, 0, 9, 0);
                        btn.Margin = new Thickness(0, 0, 6, 6);
                        btn.ToolTip = tpl.Message;
                        btn.Click += (s, e) =>
                        {
                            var r = new EmergencyAlertRequest
                            {
                                Title = tpl.Title,
                                Message = tpl.Message,
                                Mode = tpl.Mode,
                                Severity = tpl.Severity,
                                DurationSeconds = tpl.DurationSeconds,
                                QrUrl = tpl.QrUrl,
                                Tags = tpl.Tags
                            };
                            loadIntoForm(r, tpl.Title, tpl.Message);
                            lblFooterStatus.Text = string.Format("Modelo \"{0}\" carregado.", tpl.Name);
                        };
                        templatesWrap.Children.Add(btn);
                    }
                }

                historyStack.Children.Clear();
                var history = AlertLibraryStore.ListHistory();
                btnClearHistory.Visibility = history.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (history.Count == 0)
                {
                    historyStack.Children.Add(new TextBlock
                    {
                        Text = "Nenhum envio recente registrado.",
                        FontSize = 11,
                        Foreground = Theme.TextMutedBrush
                    });
                }
                else
                {
                    int limit = Math.Min(6, history.Count);
                    for (int i = 0; i < limit; i++)
                    {
                        var h = history[i];
                        string titlePart = !string.IsNullOrWhiteSpace(h.Request.Title) ? h.Request.Title + " — " : string.Empty;
                        string preview = titlePart + (h.Request.Message ?? string.Empty);
                        if (preview.Length > 68) preview = preview.Substring(0, 65) + "...";

                        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
                        var actionsPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

                        var btnLoad = UiStyles.CreateGhostButton("Usar", 22);
                        btnLoad.FontSize = 10;
                        btnLoad.Padding = new Thickness(8, 0, 8, 0);
                        btnLoad.Margin = new Thickness(0, 0, 4, 0);
                        btnLoad.Click += (s, e) =>
                        {
                            loadIntoForm(h.Request, null, null);
                            lblFooterStatus.Text = "Aviso recente carregado para revisão.";
                        };
                        actionsPanel.Children.Add(btnLoad);

                        var btnDeleteHist = UiStyles.CreateDangerButton(string.Empty, 22, UiStyles.IconTrash);
                        btnDeleteHist.Width = 24;
                        btnDeleteHist.Padding = new Thickness(0);
                        btnDeleteHist.ToolTip = "Apagar esta mensagem recente";
                        string entryId = h.Id;
                        btnDeleteHist.Click += (s, e) =>
                        {
                            if (AlertLibraryStore.RemoveHistoryEntry(entryId))
                            {
                                lblFooterStatus.Text = "Mensagem recente removida.";
                                rebuildTemplatesAndHistory();
                            }
                        };
                        actionsPanel.Children.Add(btnDeleteHist);

                        DockPanel.SetDock(actionsPanel, Dock.Right);
                        row.Children.Add(actionsPanel);

                        row.Children.Add(new TextBlock
                        {
                            Text = preview,
                            FontSize = 11,
                            Foreground = Theme.TextSecondaryBrush,
                            TextTrimming = TextTrimming.CharacterEllipsis,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(0, 0, 6, 0)
                        });
                        historyStack.Children.Add(row);
                    }
                }
            };

            btnClearHistory.Click += (s, e) =>
            {
                var dr = UiStyles.ShowThemedMessage(
                    dlg,
                    "Deseja apagar todas as mensagens enviadas recentemente?",
                    "Limpar Recentes",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (dr == MessageBoxResult.Yes)
                {
                    int removed = AlertLibraryStore.ClearHistory();
                    lblFooterStatus.Text = removed + " mensagem(ns) recente(s) removida(s).";
                    rebuildTemplatesAndHistory();
                }
            };

            btnAddTag.Click += (s, e) =>
            {
                string t = txtNewTag.Text != null ? txtNewTag.Text.Trim() : string.Empty;
                if (t.Length == 0) return;
                AlertLibraryStore.AddTag(t);
                selectedTags.Add(t);
                txtNewTag.Text = string.Empty;
                rebuildTagsUi();
            };

            txtTitle.TextChanged += (s, e) =>
            {
                if (!suppressTemplateSync) updatePreview();
            };
            txtMessage.TextChanged += (s, e) =>
            {
                if (!suppressTemplateSync) updatePreview();
            };
            txtQrUrl.TextChanged += (s, e) => updatePreview();
            radInfo.Checked += (s, e) => updatePreview();
            radWarning.Checked += (s, e) => updatePreview();
            radCritical.Checked += (s, e) => updatePreview();

            bool isClosed = false;
            dlg.Closed += (s, e) => { isClosed = true; };

            btnSend.Click += async (s, e) =>
            {
                if (!canEdit) return;
                lblError.Visibility = Visibility.Collapsed;

                // Garante que nenhuma variável ficou sem preencher
                foreach (var kv in placeholderInputs)
                {
                    if (string.IsNullOrWhiteSpace(kv.Value.Text))
                    {
                        lblError.Text = string.Format("Preencha o campo \"{0}\" do modelo antes de continuar.", kv.Key);
                        lblError.Visibility = Visibility.Visible;
                        kv.Value.Focus();
                        return;
                    }
                }

                string msg = txtMessage.Text != null ? txtMessage.Text.Trim() : string.Empty;
                if (!string.IsNullOrWhiteSpace(defaults.DefaultSignature) &&
                    msg.Length > 0 &&
                    msg.IndexOf(defaults.DefaultSignature, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    msg = msg + " — " + defaults.DefaultSignature;
                }
                if (msg.Length == 0)
                {
                    lblError.Text = "Digite a mensagem do informativo.";
                    lblError.Visibility = Visibility.Visible;
                    txtMessage.Focus();
                    return;
                }

                int mins;
                if (!int.TryParse((txtDurationMins.Text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out mins) || mins < 1 || mins > 1440)
                {
                    lblError.Text = "Informe uma duração válida entre 1 e 1440 minutos.";
                    lblError.Visibility = Visibility.Visible;
                    txtDurationMins.Focus();
                    return;
                }

                string qrUrl = txtQrUrl.Text != null ? txtQrUrl.Text.Trim() : string.Empty;
                string qrErr;
                if (!QrCodeGenerator.IsSupportedUrl(qrUrl, out qrErr))
                {
                    lblError.Text = qrErr;
                    lblError.Visibility = Visibility.Visible;
                    txtQrUrl.Focus();
                    return;
                }

                string sev = getSeverity();
                var req = new EmergencyAlertRequest
                {
                    Title = txtTitle.Text != null ? txtTitle.Text.Trim() : string.Empty,
                    Message = msg,
                    Mode = radFullscreen.IsChecked == true ? "fullscreen" : "ticker",
                    Severity = sev,
                    DurationSeconds = mins * 60,
                    QrUrl = qrUrl,
                    Tags = new List<string>(selectedTags),
                    Priority = sev == "critical" ? 1 : 0
                };

                string durLabel = EmergencyAlertDialog.FormatDurationShort(req.DurationSeconds);
                if (!EmergencyAlertDialog.ShowReviewConfirmationModal(dlg, req, targetDescription, null, durLabel))
                {
                    return;
                }

                if (isBatch)
                {
                    batchConfirmed = req;
                    dlg.Close();
                    return;
                }

                btnSend.IsEnabled = false;
                lblFooterStatus.Text = "Enviando informativo...";
                string apiMsg = null;
                string apiErr = null;
                bool ok = await Task.Run(() => api.SendOrScheduleAlert(req, out apiMsg, out apiErr));
                if (isClosed) return;

                btnSend.IsEnabled = canEdit;
                if (ok)
                {
                    AlertLibraryStore.RecordSent(req, targetDescription);
                    string okText = !string.IsNullOrEmpty(apiMsg) ? apiMsg : "Informativo enviado com sucesso.";
                    lblFooterStatus.Text = okText;
                    if (onNotify != null) onNotify(okText, false, true);
                    rebuildTemplatesAndHistory();
                }
                else
                {
                    string failText = !string.IsNullOrEmpty(apiErr) ? apiErr : "Falha ao enviar informativo.";
                    lblError.Text = failText;
                    lblError.Visibility = Visibility.Visible;
                    lblFooterStatus.Text = failText;
                    if (onNotify != null) onNotify(failText, true, false);
                }
            };

            dlg.Loaded += async (s, e) =>
            {
                rebuildTagsUi();
                rebuildTemplatesAndHistory();
                updatePreview();
                if (!isBatch && api != null)
                {
                    ScheduledAlertsResponse resp = null;
                    string err = null;
                    bool ok = await Task.Run(() => api.GetAlerts(out resp, out err));
                    if (!isClosed && ok && resp != null && resp.ActiveAlert != null)
                    {
                        string title = !string.IsNullOrWhiteSpace(resp.ActiveAlert.Title) ? resp.ActiveAlert.Title : resp.ActiveAlert.Message;
                        int qCount = resp.QueuedAlerts != null ? resp.QueuedAlerts.Count : 0;
                        activeBannerText.Text = string.Format(
                            "Alerta ativo agora: \"{0}\" ({1} na fila). Novos informativos entram na fila; Crítico substitui imediatamente.",
                            title,
                            qCount);
                        activeBanner.Visibility = Visibility.Visible;
                    }
                }
            };

            UiStyles.ApplyNotionChrome(dlg, dlg.Title, root, true, true);
            dlg.ShowDialog();
            return batchConfirmed;
        }
    }
}
