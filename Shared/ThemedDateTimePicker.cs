using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace VideoKioskSync
{
    /// <summary>
    /// Seletor dinâmico de Data (calendário) e Hora (relógio) 100% tematizado
    /// conforme Theme.IsDark / Theme.* do VideoKioskSync (C# 5 compatível).
    /// </summary>
    public static class ThemedDateTimePicker
    {
        private static readonly string[] MonthNamesPt = new string[] {
            "", "Janeiro", "Fevereiro", "Março", "Abril", "Maio", "Junho",
            "Julho", "Agosto", "Setembro", "Outubro", "Novembro", "Dezembro"
        };

        public static bool ShowDialog(
            Window owner,
            DateTime initialLocal,
            DateTime minDate,
            DateTime maxDate,
            out DateTime selectedLocal)
        {
            selectedLocal = initialLocal;
            DateTime minDay = minDate.Date;
            DateTime maxDay = maxDate.Date;
            DateTime curDate = initialLocal.Date;
            if (curDate < minDay) curDate = minDay;
            if (curDate > maxDay) curDate = maxDay;

            int viewYear = curDate.Year;
            int viewMonth = curDate.Month;
            int curHour = initialLocal.Hour;
            int curMin = initialLocal.Minute;
            bool accepted = false;

            var dlg = new Window
            {
                Title = "Selecionar Data e Horário",
                Width = 460,
                SizeToContent = SizeToContent.Height,
                MaxHeight = Math.Max(420, SystemParameters.WorkArea.Height - 40),
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = (owner != null && owner.IsLoaded) ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Background = Theme.WindowBg,
                Foreground = Theme.TextPrimary,
                Icon = UiStyles.GetAppIcon(),
                ShowInTaskbar = false
            };
            if (owner != null && owner.IsLoaded) dlg.Owner = owner;
            UiStyles.ApplyNotionWindowDefaults(dlg);

            var root = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };

            var cols = new Grid();
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.28, GridUnitType.Star) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.92, GridUnitType.Star) });

            // COLUNA ESQUERDA: CALENDÁRIO
            var calCard = UiStyles.CreateCard(new Thickness(10, 10, 10, 10), 6);
            var calStack = new StackPanel();

            var navDock = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var btnPrevMonth = UiStyles.CreateGhostButton("‹", 24);
            btnPrevMonth.Width = 28;
            btnPrevMonth.Padding = new Thickness(0);
            DockPanel.SetDock(btnPrevMonth, Dock.Left);
            navDock.Children.Add(btnPrevMonth);

            var btnNextMonth = UiStyles.CreateGhostButton("›", 24);
            btnNextMonth.Width = 28;
            btnNextMonth.Padding = new Thickness(0);
            DockPanel.SetDock(btnNextMonth, Dock.Right);
            navDock.Children.Add(btnNextMonth);

            var lblMonthYear = new TextBlock
            {
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            navDock.Children.Add(lblMonthYear);
            calStack.Children.Add(navDock);

            var dowGrid = new UniformGrid { Columns = 7, Margin = new Thickness(0, 0, 0, 4) };
            string[] dows = new string[] { "D", "S", "T", "Q", "Q", "S", "S" };
            for (int i = 0; i < 7; i++)
            {
                dowGrid.Children.Add(new TextBlock
                {
                    Text = dows[i],
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    Foreground = Theme.TextMutedBrush,
                    HorizontalAlignment = HorizontalAlignment.Center
                });
            }
            calStack.Children.Add(dowGrid);

            var daysGrid = new UniformGrid { Columns = 7, Rows = 6 };
            calStack.Children.Add(daysGrid);

            calCard.Child = calStack;
            Grid.SetColumn(calCard, 0);
            cols.Children.Add(calCard);

            // COLUNA DIREITA: RELÓGIO (HORA : MINUTO)
            var timeCard = UiStyles.CreateCard(new Thickness(10, 10, 10, 10), 6);
            var timeStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

            timeStack.Children.Add(new TextBlock
            {
                Text = "HORÁRIO (LOCAL)",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextSecondaryBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 10)
            });

            var clockRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 10)
            };

            // Hora
            var hourStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var btnHourUp = UiStyles.CreateGhostButton("▲", 24);
            btnHourUp.Width = 52;
            var lblHour = new TextBlock
            {
                Text = curHour.ToString("D2", CultureInfo.InvariantCulture),
                FontSize = 24,
                FontWeight = FontWeights.Bold,
                FontFamily = new FontFamily("Consolas"),
                Foreground = Theme.TextPrimary,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 6)
            };
            var btnHourDown = UiStyles.CreateGhostButton("▼", 24);
            btnHourDown.Width = 52;
            hourStack.Children.Add(btnHourUp);
            hourStack.Children.Add(lblHour);
            hourStack.Children.Add(btnHourDown);

            var colon = new TextBlock
            {
                Text = ":",
                FontSize = 22,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextMutedBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 8, 2)
            };

            // Minuto
            var minStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var btnMinUp = UiStyles.CreateGhostButton("▲", 24);
            btnMinUp.Width = 52;
            var lblMin = new TextBlock
            {
                Text = curMin.ToString("D2", CultureInfo.InvariantCulture),
                FontSize = 24,
                FontWeight = FontWeights.Bold,
                FontFamily = new FontFamily("Consolas"),
                Foreground = Theme.TextPrimary,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 6)
            };
            var btnMinDown = UiStyles.CreateGhostButton("▼", 24);
            btnMinDown.Width = 52;
            minStack.Children.Add(btnMinUp);
            minStack.Children.Add(lblMin);
            minStack.Children.Add(btnMinDown);

            clockRow.Children.Add(hourStack);
            clockRow.Children.Add(colon);
            clockRow.Children.Add(minStack);
            timeStack.Children.Add(clockRow);

            Action syncPreview = null;
            Action redrawCal = null;

            // Atalhos rápidos
            var quickRow = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            int[] quickDeltas = new int[] { 5, 15, 30, 60 };
            string[] quickLabels = new string[] { "+5m", "+15m", "+30m", "+1h" };
            for (int i = 0; i < quickDeltas.Length; i++)
            {
                int delta = quickDeltas[i];
                var qBtn = UiStyles.CreateGhostButton(quickLabels[i], 22);
                qBtn.FontSize = 10;
                qBtn.Padding = new Thickness(6, 0, 6, 0);
                qBtn.Margin = new Thickness(2);
                qBtn.Click += (s, e) =>
                {
                    DateTime bumped = curDate.AddHours(curHour).AddMinutes(curMin).AddMinutes(delta);
                    if (bumped.Date > maxDay) bumped = maxDay.AddHours(23).AddMinutes(59);
                    curDate = bumped.Date;
                    viewYear = curDate.Year;
                    viewMonth = curDate.Month;
                    curHour = bumped.Hour;
                    curMin = bumped.Minute;
                    if (syncPreview != null) syncPreview();
                    if (redrawCal != null) redrawCal();
                };
                quickRow.Children.Add(qBtn);
            }
            timeStack.Children.Add(quickRow);

            timeCard.Child = timeStack;
            Grid.SetColumn(timeCard, 2);
            cols.Children.Add(timeCard);

            root.Children.Add(cols);

            var lblPreview = new TextBlock
            {
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.AccentLabelBrush,
                Margin = new Thickness(2, 10, 0, 0)
            };
            root.Children.Add(lblPreview);

            syncPreview = () =>
            {
                lblHour.Text = curHour.ToString("D2", CultureInfo.InvariantCulture);
                lblMin.Text = curMin.ToString("D2", CultureInfo.InvariantCulture);
                lblPreview.Text = string.Format(
                    "Selecionado: {0} às {1:D2}:{2:D2}",
                    curDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                    curHour,
                    curMin);
            };

            redrawCal = () =>
            {
                RenderCalendar(daysGrid, lblMonthYear, btnPrevMonth, btnNextMonth, viewYear, viewMonth, curDate, minDay, maxDay, d =>
                {
                    curDate = d;
                    syncPreview();
                    redrawCal();
                });
            };

            btnPrevMonth.Click += (s, e) =>
            {
                DateTime prev = new DateTime(viewYear, viewMonth, 1).AddMonths(-1);
                viewYear = prev.Year;
                viewMonth = prev.Month;
                redrawCal();
            };
            btnNextMonth.Click += (s, e) =>
            {
                DateTime next = new DateTime(viewYear, viewMonth, 1).AddMonths(1);
                viewYear = next.Year;
                viewMonth = next.Month;
                redrawCal();
            };

            btnHourUp.Click += (s, e) => { curHour = (curHour + 1) % 24; syncPreview(); };
            btnHourDown.Click += (s, e) => { curHour = (curHour + 23) % 24; syncPreview(); };
            btnMinUp.Click += (s, e) => { curMin = (curMin + 1) % 60; syncPreview(); };
            btnMinDown.Click += (s, e) => { curMin = (curMin + 59) % 60; syncPreview(); };

            var footer = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0)
            };
            var btnCancel = UiStyles.CreateGhostButton("Cancelar", 28);
            btnCancel.IsCancel = true;
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.Click += (s, e) => dlg.Close();

            var btnApply = UiStyles.CreatePrimaryButton("Aplicar Data/Hora", 28, UiStyles.IconCheck);
            btnApply.MinWidth = 145;
            btnApply.IsDefault = true;
            btnApply.Click += (s, e) =>
            {
                accepted = true;
                dlg.Close();
            };
            footer.Children.Add(btnCancel);
            footer.Children.Add(btnApply);
            root.Children.Add(footer);

            syncPreview();
            redrawCal();

            UiStyles.ApplyNotionChrome(dlg, dlg.Title, root, false, false);
            dlg.ShowDialog();

            if (accepted)
            {
                selectedLocal = curDate.AddHours(curHour).AddMinutes(curMin);
                return true;
            }
            return false;
        }

        private static void RenderCalendar(
            UniformGrid grid,
            TextBlock lblMonthYear,
            Button btnPrev,
            Button btnNext,
            int year,
            int month,
            DateTime selectedDate,
            DateTime minDate,
            DateTime maxDate,
            Action<DateTime> onSelectDate)
        {
            grid.Children.Clear();
            lblMonthYear.Text = string.Format("{0} {1}", MonthNamesPt[month], year);

            DateTime firstOfMonth = new DateTime(year, month, 1);
            DateTime lastOfMonth = firstOfMonth.AddMonths(1).AddDays(-1);
            btnPrev.IsEnabled = firstOfMonth > new DateTime(minDate.Year, minDate.Month, 1);
            btnNext.IsEnabled = lastOfMonth < new DateTime(maxDate.Year, maxDate.Month, 1).AddMonths(1).AddDays(-1);

            int startOffset = (int)firstOfMonth.DayOfWeek; // 0 = Domingo
            int daysInMonth = DateTime.DaysInMonth(year, month);

            for (int i = 0; i < startOffset; i++)
            {
                grid.Children.Add(new Border());
            }

            for (int day = 1; day <= daysInMonth; day++)
            {
                DateTime dt = new DateTime(year, month, day);
                bool inRange = dt >= minDate && dt <= maxDate;
                bool isSelected = dt == selectedDate.Date;

                Button b = isSelected
                    ? UiStyles.CreatePrimaryButton(day.ToString(CultureInfo.InvariantCulture), 26)
                    : UiStyles.CreateGhostButton(day.ToString(CultureInfo.InvariantCulture), 26);
                b.FontSize = 11;
                b.Padding = new Thickness(0);
                b.Margin = new Thickness(1);
                b.IsEnabled = inRange;
                if (!inRange)
                {
                    b.Opacity = 0.28;
                }
                else
                {
                    DateTime captured = dt;
                    b.Click += (s, e) => onSelectDate(captured);
                }
                grid.Children.Add(b);
            }

            int used = startOffset + daysInMonth;
            for (int i = used; i < 42; i++)
            {
                grid.Children.Add(new Border());
            }
        }
    }
}
