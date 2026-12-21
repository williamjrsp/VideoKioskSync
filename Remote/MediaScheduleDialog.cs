using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VideoKioskSync
{
    public static class MediaScheduleDialog
    {
        public static bool Show(Window owner, string fileName, MediaScheduleRule currentRule, out MediaScheduleRule updatedRule)
        {
            updatedRule = null;
            bool accepted = false;
            MediaScheduleRule resultRule = null;

            var rule = currentRule ?? new MediaScheduleRule();

            var dlg = new Window
            {
                Title = "Agendamento de Mídia",
                Width = 500,
                SizeToContent = SizeToContent.Height,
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

            var root = new StackPanel { Margin = new Thickness(16, 14, 16, 14) };

            // Header with file info
            var headerRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 10)
            };
            var headerIcon = UiStyles.CreateVectorIcon(UiStyles.IconClock, Theme.AccentBrush, 16, 1.8, false);
            headerIcon.Margin = new Thickness(0, 0, 8, 0);
            headerRow.Children.Add(headerIcon);
            headerRow.Children.Add(new TextBlock
            {
                Text = string.IsNullOrEmpty(fileName) ? "Mídia selecionada" : fileName,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 430,
                ToolTip = fileName
            });
            root.Children.Add(headerRow);

            // Master enable checkbox
            var chkEnabled = new CheckBox
            {
                Content = "Ativar agendamento para esta mídia",
                IsChecked = rule.Enabled,
                Style = UiStyles.CreateNotionCheckBoxStyle(),
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 10)
            };
            root.Children.Add(chkEnabled);

            // Fields container card
            var fieldsCard = UiStyles.CreateCard(new Thickness(12, 10, 12, 12), 6);
            var fieldsStack = new StackPanel();
            fieldsCard.Child = fieldsStack;
            root.Children.Add(fieldsCard);

            // 1) Optional date range
            fieldsStack.Children.Add(new TextBlock
            {
                Text = "PERÍODO DE DATAS (OPCIONAL)",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 6)
            });

            var dateGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            dateGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            dateGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            dateGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            DateTime parsedStartDate;
            bool hasStartDate = TryParseIsoDate(rule.StartDate, out parsedStartDate);
            DateTime parsedEndDate;
            bool hasEndDate = TryParseIsoDate(rule.EndDate, out parsedEndDate);

            var startCol = new StackPanel();
            var chkStartDate = new CheckBox
            {
                Content = "Data de início",
                IsChecked = hasStartDate,
                Style = UiStyles.CreateNotionCheckBoxStyle(),
                FontSize = 11.5,
                Margin = new Thickness(0, 0, 0, 5)
            };
            var dpStartDate = CreateThemedDatePicker(hasStartDate ? parsedStartDate : DateTime.Today);
            dpStartDate.IsEnabled = hasStartDate;
            startCol.Children.Add(chkStartDate);
            startCol.Children.Add(dpStartDate);
            Grid.SetColumn(startCol, 0);
            dateGrid.Children.Add(startCol);

            var endCol = new StackPanel();
            var chkEndDate = new CheckBox
            {
                Content = "Data de término",
                IsChecked = hasEndDate,
                Style = UiStyles.CreateNotionCheckBoxStyle(),
                FontSize = 11.5,
                Margin = new Thickness(0, 0, 0, 5)
            };
            var dpEndDate = CreateThemedDatePicker(hasEndDate ? parsedEndDate : DateTime.Today);
            dpEndDate.IsEnabled = hasEndDate;
            endCol.Children.Add(chkEndDate);
            endCol.Children.Add(dpEndDate);
            Grid.SetColumn(endCol, 2);
            dateGrid.Children.Add(endCol);

            fieldsStack.Children.Add(dateGrid);

            fieldsStack.Children.Add(UiStyles.CreateHairlineDivider(new Thickness(0, 0, 0, 10)));

            // 2) Optional time range
            fieldsStack.Children.Add(new TextBlock
            {
                Text = "JANELA DE HORÁRIO (OPCIONAL)",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 6)
            });

            var timeGrid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            timeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            timeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            timeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var startTimeCol = new StackPanel();
            startTimeCol.Children.Add(new TextBlock
            {
                Text = "Horário inicial (HH:mm)",
                FontSize = 11.5,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 4)
            });
            var txtStartTime = new TextBox
            {
                Text = rule.StartTime ?? string.Empty,
                MaxLength = 5,
                Height = 28,
                FontFamily = new FontFamily("Consolas"),
                Style = UiStyles.CreateModernTextBoxStyle(),
                ToolTip = "Formato 24h, ex: 08:00 ou 22:00"
            };
            startTimeCol.Children.Add(txtStartTime);
            Grid.SetColumn(startTimeCol, 0);
            timeGrid.Children.Add(startTimeCol);

            var endTimeCol = new StackPanel();
            endTimeCol.Children.Add(new TextBlock
            {
                Text = "Horário final (HH:mm)",
                FontSize = 11.5,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 4)
            });
            var txtEndTime = new TextBox
            {
                Text = rule.EndTime ?? string.Empty,
                MaxLength = 5,
                Height = 28,
                FontFamily = new FontFamily("Consolas"),
                Style = UiStyles.CreateModernTextBoxStyle(),
                ToolTip = "Formato 24h, ex: 18:00 ou 06:00"
            };
            endTimeCol.Children.Add(txtEndTime);
            Grid.SetColumn(endTimeCol, 2);
            timeGrid.Children.Add(endTimeCol);

            fieldsStack.Children.Add(timeGrid);

            fieldsStack.Children.Add(new TextBlock
            {
                Text = "Deixe em branco para exibir o dia inteiro. Virada de meia-noite é suportada (ex: 22:00 até 06:00).",
                FontSize = 10.5,
                Foreground = Theme.TextMutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 10)
            });

            fieldsStack.Children.Add(UiStyles.CreateHairlineDivider(new Thickness(0, 0, 0, 10)));

            // 3) Days of week checkboxes
            fieldsStack.Children.Add(new TextBlock
            {
                Text = "DIAS DA SEMANA",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 6)
            });

            string[] dayLabels = new string[] { "Dom", "Seg", "Ter", "Qua", "Qui", "Sex", "Sáb" };
            var dayCheckBoxes = new CheckBox[7];
            var existingDays = new HashSet<int>();
            if (rule.DaysOfWeek != null)
            {
                for (int i = 0; i < rule.DaysOfWeek.Count; i++)
                {
                    existingDays.Add(rule.DaysOfWeek[i]);
                }
            }

            var daysPanel = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            for (int d = 0; d < 7; d++)
            {
                var cb = new CheckBox
                {
                    Content = dayLabels[d],
                    IsChecked = existingDays.Contains(d),
                    Style = UiStyles.CreateNotionCheckBoxStyle(),
                    FontSize = 11.5,
                    Margin = new Thickness(0, 0, 12, 4)
                };
                dayCheckBoxes[d] = cb;
                daysPanel.Children.Add(cb);
            }
            fieldsStack.Children.Add(daysPanel);

            fieldsStack.Children.Add(new TextBlock
            {
                Text = "Se nenhum dia estiver marcado, a mídia poderá tocar em todos os dias da semana.",
                FontSize = 10.5,
                Foreground = Theme.TextMutedBrush,
                TextWrapping = TextWrapping.Wrap
            });

            // Validation error label
            var lblError = new TextBlock
            {
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = Theme.DangerBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0),
                Visibility = Visibility.Collapsed
            };
            root.Children.Add(lblError);

            // Toggle interactivity
            Action syncFieldStates = () =>
            {
                bool isOn = chkEnabled.IsChecked == true;
                fieldsCard.IsEnabled = isOn;
                fieldsCard.Opacity = isOn ? 1.0 : 0.55;
                dpStartDate.IsEnabled = isOn && (chkStartDate.IsChecked == true);
                dpEndDate.IsEnabled = isOn && (chkEndDate.IsChecked == true);
            };
            chkEnabled.Checked += (s, e) => { lblError.Visibility = Visibility.Collapsed; syncFieldStates(); };
            chkEnabled.Unchecked += (s, e) => { lblError.Visibility = Visibility.Collapsed; syncFieldStates(); };
            chkStartDate.Checked += (s, e) => syncFieldStates();
            chkStartDate.Unchecked += (s, e) => syncFieldStates();
            chkEndDate.Checked += (s, e) => syncFieldStates();
            chkEndDate.Unchecked += (s, e) => syncFieldStates();
            syncFieldStates();

            // Footer buttons
            var footerDock = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };

            var btnClear = UiStyles.CreateDangerButton("Limpar Agendamento", 30, UiStyles.IconTrash);
            btnClear.ToolTip = "Desativa e remove todas as regras de agendamento desta mídia";
            btnClear.Click += (s, e) =>
            {
                resultRule = new MediaScheduleRule { Enabled = false };
                accepted = true;
                dlg.Close();
            };
            DockPanel.SetDock(btnClear, Dock.Left);
            footerDock.Children.Add(btnClear);

            var rightButtons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            var btnCancel = UiStyles.CreateGhostButton("Cancelar", 30);
            btnCancel.MinWidth = 82;
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.IsCancel = true;
            btnCancel.Click += (s, e) =>
            {
                accepted = false;
                dlg.Close();
            };
            rightButtons.Children.Add(btnCancel);

            var btnSave = UiStyles.CreatePrimaryButton("Salvar", 30, UiStyles.IconSave);
            btnSave.MinWidth = 90;
            btnSave.IsDefault = true;
            btnSave.Click += (s, e) =>
            {
                lblError.Visibility = Visibility.Collapsed;
                bool isEnabled = chkEnabled.IsChecked == true;

                string startDateStr = string.Empty;
                string endDateStr = string.Empty;
                DateTime? startDt = null;
                DateTime? endDt = null;

                if (chkStartDate.IsChecked == true)
                {
                    if (!dpStartDate.SelectedDate.HasValue)
                    {
                        if (isEnabled)
                        {
                            lblError.Text = "Selecione uma data de início válida ou desmarque a opção.";
                            lblError.Visibility = Visibility.Visible;
                            return;
                        }
                    }
                    else
                    {
                        startDt = dpStartDate.SelectedDate.Value.Date;
                        startDateStr = startDt.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    }
                }

                if (chkEndDate.IsChecked == true)
                {
                    if (!dpEndDate.SelectedDate.HasValue)
                    {
                        if (isEnabled)
                        {
                            lblError.Text = "Selecione uma data de término válida ou desmarque a opção.";
                            lblError.Visibility = Visibility.Visible;
                            return;
                        }
                    }
                    else
                    {
                        endDt = dpEndDate.SelectedDate.Value.Date;
                        endDateStr = endDt.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    }
                }

                if (isEnabled && startDt.HasValue && endDt.HasValue && startDt.Value > endDt.Value)
                {
                    lblError.Text = "A data de início não pode ser posterior à data de término.";
                    lblError.Visibility = Visibility.Visible;
                    return;
                }

                string rawStartTime = (txtStartTime.Text ?? string.Empty).Trim();
                string rawEndTime = (txtEndTime.Text ?? string.Empty).Trim();
                string normalizedStartTime = string.Empty;
                string normalizedEndTime = string.Empty;

                if (!string.IsNullOrEmpty(rawStartTime))
                {
                    if (!TryNormalizeHourMinute(rawStartTime, out normalizedStartTime))
                    {
                        if (isEnabled)
                        {
                            lblError.Text = "Horário inicial inválido. Use o formato HH:mm (ex: 08:00 ou 22:30).";
                            lblError.Visibility = Visibility.Visible;
                            return;
                        }
                    }
                }

                if (!string.IsNullOrEmpty(rawEndTime))
                {
                    if (!TryNormalizeHourMinute(rawEndTime, out normalizedEndTime))
                    {
                        if (isEnabled)
                        {
                            lblError.Text = "Horário final inválido. Use o formato HH:mm (ex: 18:00 ou 06:00).";
                            lblError.Visibility = Visibility.Visible;
                            return;
                        }
                    }
                }

                var selectedDays = new List<int>();
                for (int d = 0; d < 7; d++)
                {
                    if (dayCheckBoxes[d].IsChecked == true)
                    {
                        selectedDays.Add(d);
                    }
                }

                resultRule = new MediaScheduleRule
                {
                    Enabled = isEnabled,
                    StartDate = startDateStr,
                    EndDate = endDateStr,
                    StartTime = normalizedStartTime,
                    EndTime = normalizedEndTime,
                    DaysOfWeek = selectedDays
                };
                accepted = true;
                dlg.Close();
            };
            rightButtons.Children.Add(btnSave);

            DockPanel.SetDock(rightButtons, Dock.Right);
            footerDock.Children.Add(rightButtons);
            root.Children.Add(footerDock);

            UiStyles.ApplyNotionChrome(dlg, dlg.Title, root, false, false);
            dlg.ShowDialog();

            if (accepted)
            {
                updatedRule = resultRule;
                return true;
            }
            return false;
        }

        private static DatePicker CreateThemedDatePicker(DateTime initialDate)
        {
            return new DatePicker
            {
                SelectedDate = initialDate,
                Height = 28,
                Style = UiStyles.CreateModernDatePickerStyle()
            };
        }

        private static bool TryParseIsoDate(string value, out DateTime parsed)
        {
            parsed = DateTime.Today;
            if (string.IsNullOrWhiteSpace(value)) return false;
            return DateTime.TryParseExact(
                value.Trim(),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out parsed);
        }

        private static bool TryNormalizeHourMinute(string raw, out string normalized)
        {
            normalized = string.Empty;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string[] parts = raw.Trim().Split(':');
            if (parts.Length != 2) return false;
            int hh;
            int mm;
            if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out hh)) return false;
            if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out mm)) return false;
            if (hh < 0 || hh > 23 || mm < 0 || mm > 59) return false;
            normalized = string.Format(CultureInfo.InvariantCulture, "{0:D2}:{1:D2}", hh, mm);
            return true;
        }
    }
}
