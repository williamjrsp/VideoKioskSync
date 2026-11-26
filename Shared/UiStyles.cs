using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace VideoKioskSync {
    public static class UiStyles {
        // Monochrome 24x24 Viewbox SVG Path Geometry Library (Notion line-weight style)
        public const string IconMonitor = "M 3,4 H 21 V 16 H 3 Z M 8,20 H 16 M 12,16 V 20";
        public const string IconSliders = "M 4,7 H 20 M 4,12 H 20 M 4,17 H 20 M 8,4 V 10 M 16,9 V 15 M 11,14 V 20";
        public const string IconPlay = "M 6,4 L 20,12 L 6,20 Z";
        public const string IconPause = "M 6,4 H 10 V 20 H 6 Z M 14,4 H 18 V 20 H 14 Z";
        public const string IconPrev = "M 19,20 L 9,12 L 19,4 Z M 5,19 V 5";
        public const string IconNext = "M 5,4 L 15,12 L 5,20 Z M 19,5 V 19";
        public const string IconFolder = "M 3,6 C 3,4.9 3.9,4 5,4 H 9.5 L 11.5,7 H 19 C 20.1,7 21,7.9 21,9 V 18 C 21,19.1 20.1,20 19,20 H 5 C 3.9,20 3,19.1 3,18 Z";
        public const string IconFile = "M 14,2 H 6 C 4.9,2 4,2.9 4,4 V 20 C 4,21.1 4.9,22 6,22 H 18 C 19.1,22 20,21.1 20,20 V 8 Z M 14,2 V 8 H 20";
        public const string IconVideo = "M 3,6 H 16 V 18 H 3 Z M 16,10 L 21,7 V 17 L 16,14 Z";
        public const string IconImage = "M 3,5 H 21 V 19 H 3 Z M 8,10 A 1.5,1.5 0 1 1 8.1,10 M 21,15 L 16,10 L 5,19";
        public const string IconUpload = "M 21,15 V 19 C 21,20.1 20.1,21 19,21 H 5 C 3.9,21 3,20.1 3,19 V 15 M 17,8 L 12,3 L 7,8 M 12,3 V 15";
        public const string IconTrash = "M 3,6 H 21 M 8,6 V 4 H 16 V 6 M 19,6 L 18,20 H 6 L 5,6";
        public const string IconRefresh = "M 21,12 A 9,9 0 1 1 18.3,5.6 M 21,4 V 9 H 16";
        public const string IconKey = "M 21,2 L 19,4 M 11.4,11.6 A 5.5,5.5 0 1 1 7.6,7.8 M 11.4,11.6 L 21,2 M 18,5 L 20,7";
        public const string IconCopy = "M 9,9 H 20 V 20 H 9 Z M 5,15 H 4 C 2.9,15 2,14.1 2,13 V 4 C 2,2.9 2.9,2 4,2 H 13 C 14.1,2 15,2.9 15,4 V 5";
        public const string IconEdit = "M 12,20 H 21 M 16.5,3.5 C 17.3,2.7 18.7,2.7 19.5,3.5 C 20.3,4.3 20.3,5.7 19.5,6.5 L 7,19 L 3,20 L 4,16 Z";
        public const string IconLink = "M 10,13 A 5,5 0 0 0 17.5,13.5 L 19,12 A 5,5 0 0 0 12,5 L 10,7 M 14,11 A 5,5 0 0 0 6.5,10.5 L 5,12 A 5,5 0 0 0 12,19 L 14,17";
        public const string IconUnlock = "M 7,11 V 7 A 5,5 0 0 1 16.9,6 M 5,11 H 19 V 21 H 5 Z";
        public const string IconSun = "M 12,17 A 5,5 0 1 1 12,7 A 5,5 0 0 1 12,17 Z M 12,2 V 4 M 12,20 V 22 M 4.9,4.9 L 6.3,6.3 M 17.7,17.7 L 19.1,19.1 M 2,12 H 4 M 20,12 H 22 M 4.9,19.1 L 6.3,17.7 M 17.7,6.3 L 19.1,4.9";
        public const string IconMoon = "M 21,12.8 A 9,9 0 1 1 11.2,3 A 7,7 0 0 0 21,12.8 Z";
        public const string IconSearch = "M 11,19 A 8,8 0 1 0 11,3 A 8,8 0 0 0 11,19 Z M 21,21 L 16.6,16.6";
        public const string IconCheck = "M 5,13 L 9,17 L 19,7";
        public const string IconAlert = "M 12,9 V 13 M 12,17 H 12.01 M 10.3,3.9 L 1.8,18.2 C 1.1,19.5 2,21 3.5,21 H 20.5 C 22,21 22.9,19.5 22.2,18.2 L 13.7,3.9 C 12.9,2.6 11.1,2.6 10.3,3.9 Z";
        public const string IconSave = "M 19,21 H 5 C 3.9,21 3,20.1 3,19 V 5 C 3,3.9 3.9,3 5,3 H 16 L 21,8 V 19 C 21,20.1 20.1,21 19,21 Z M 17,21 V 13 H 7 V 21 M 7,3 V 8 H 15";
        public const string IconTag = "M 20.6,13.4 L 13.4,20.6 C 12.6,21.4 11.4,21.4 10.6,20.6 L 2,12 V 2 H 12 L 20.6,10.6 C 21.4,11.4 21.4,12.6 20.6,13.4 Z M 7,7 H 7.01";
        public const string IconEye = "M 2,12 C 4.5,7.5 8,5 12,5 C 16,5 19.5,7.5 22,12 C 19.5,16.5 16,19 12,19 C 8,19 4.5,16.5 2,12 Z M 12,15 A 3,3 0 1 1 12,9 A 3,3 0 0 1 12,15 Z";
        public const string IconVolumeOn = "M 4,9 H 8 L 13,5 V 19 L 8,15 H 4 Z M 16.5,8.5 C 18.2,10.3 18.2,13.7 16.5,15.5 M 19,6 C 21.8,9 21.8,15 19,18";
        public const string IconVolumeOff = "M 4,9 H 8 L 13,5 V 19 L 8,15 H 4 Z M 16,9 L 21,15 M 21,9 L 16,15";
        public const string IconStop = "M 6,6 H 18 V 18 H 6 Z";
        public const string IconStar = "M 12,2 L 15,8.6 L 22,9.3 L 16.8,14 L 18.2,21 L 12,17.4 L 5.8,21 L 7.2,14 L 2,9.3 L 9,8.6 Z";

        public static void ApplyNotionWindowDefaults(Window window) {
            if (window == null) return;
            window.UseLayoutRounding = true;
            window.SnapsToDevicePixels = true;
            window.FontFamily = new FontFamily("Segoe UI, system-ui, sans-serif");
            TextOptions.SetTextFormattingMode(window, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(window, TextRenderingMode.ClearType);
        }

        public static FrameworkElement CreateVectorIcon(string pathData, Brush stroke, double size = 14, double strokeThickness = 1.75, bool fill = false) {
            var canvas = new Canvas {
                Width = 24,
                Height = 24,
                IsHitTestVisible = false
            };

            var path = new System.Windows.Shapes.Path {
                Data = Geometry.Parse(pathData),
                Stroke = stroke,
                StrokeThickness = strokeThickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                SnapsToDevicePixels = false
            };
            if (fill) {
                path.Fill = stroke;
            }
            canvas.Children.Add(path);

            return new Viewbox {
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = canvas,
                IsHitTestVisible = false
            };
        }

        public static Button CreateIconOnlyButton(string pathData, string tooltip, double height = 30, bool isAccent = false, double iconSize = 14) {
            var fg = isAccent ? Theme.AccentTextBrush : Theme.TextPrimary;
            var btn = new Button {
                Content = CreateVectorIcon(pathData, fg, iconSize, 1.85, false),
                Height = height,
                MinWidth = height + 4,
                ToolTip = tooltip,
                Focusable = false,
                Padding = new Thickness(0),
                Style = isAccent
                    ? CreateModernButtonStyle(Theme.Accent, Theme.AccentHover, Theme.AccentPressed, Theme.AccentText, 6, new Thickness(0))
                    : CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 6, new Thickness(0), Theme.Border)
            };
            return btn;
        }

        public static StackPanel CreateIconTextContent(string pathData, string text, Brush foreground, double iconSize = 13, double gap = 6, bool fill = false) {
            var stack = new StackPanel {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            if (!string.IsNullOrEmpty(pathData)) {
                var icon = CreateVectorIcon(pathData, foreground, iconSize, 1.75, fill);
                icon.Margin = new Thickness(0, 0, gap, 0);
                stack.Children.Add(icon);
            }
            var lbl = new TextBlock {
                Text = text ?? string.Empty,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            stack.Children.Add(lbl);
            return stack;
        }

        public static void SetButtonIconText(Button btn, string pathData, string text, Brush foreground, double iconSize = 13, bool fill = false) {
            if (btn == null) return;
            btn.Content = CreateIconTextContent(pathData, text, foreground, iconSize, 6, fill);
        }

        public static FrameworkElement CreateSectionHeader(string title, string iconData = null, Brush accentBrush = null) {
            var color = accentBrush ?? Theme.TextSecondaryBrush;
            var stack = new StackPanel {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (!string.IsNullOrEmpty(iconData)) {
                var ico = CreateVectorIcon(iconData, color, 12, 1.8, false);
                ico.Margin = new Thickness(0, 0, 6, 0);
                stack.Children.Add(ico);
            }
            stack.Children.Add(new TextBlock {
                Text = title,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = color,
                VerticalAlignment = VerticalAlignment.Center
            });
            return stack;
        }

        public static Style CreateModernButtonStyle(
            Color normalColor,
            Color hoverColor,
            Color pressedColor,
            Color textColor,
            int cornerRadius,
            Thickness padding,
            Color? borderColor = null)
        {
            var normalBrush = new SolidColorBrush(normalColor);
            var hoverBrush = new SolidColorBrush(hoverColor);
            var pressedBrush = new SolidColorBrush(pressedColor);
            var borderBrush = borderColor.HasValue ? new SolidColorBrush(borderColor.Value) : null;

            return CreateGradientButtonStyle(normalBrush, hoverBrush, pressedBrush, textColor, cornerRadius, padding, borderBrush);
        }

        public static Style CreateGradientButtonStyle(
            Brush normalBrush,
            Brush hoverBrush,
            Brush pressedBrush,
            Color textColor,
            int cornerRadius,
            Thickness padding,
            Brush borderBrush = null)
        {
            var style = new Style(typeof(Button));

            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border), "border");
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(cornerRadius));
            border.SetValue(Border.BackgroundProperty, normalBrush);
            border.SetValue(Border.PaddingProperty, padding);
            border.SetValue(Border.SnapsToDevicePixelsProperty, true);

            if (borderBrush != null) {
                border.SetValue(Border.BorderBrushProperty, borderBrush);
                border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            }

            var contentPresenter = new FrameworkElementFactory(typeof(ContentPresenter));
            contentPresenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            contentPresenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            contentPresenter.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            border.AppendChild(contentPresenter);

            template.VisualTree = border;

            var hoverTrigger = new Trigger { Property = Button.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, hoverBrush, "border"));
            template.Triggers.Add(hoverTrigger);

            var pressedTrigger = new Trigger { Property = Button.IsPressedProperty, Value = true };
            pressedTrigger.Setters.Add(new Setter(Border.BackgroundProperty, pressedBrush, "border"));
            template.Triggers.Add(pressedTrigger);

            var disabledTrigger = new Trigger { Property = Button.IsEnabledProperty, Value = false };
            disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.55));
            template.Triggers.Add(disabledTrigger);

            style.Setters.Add(new Setter(Button.TemplateProperty, template));
            style.Setters.Add(new Setter(Button.ForegroundProperty, new SolidColorBrush(textColor)));
            style.Setters.Add(new Setter(Button.FontSizeProperty, 12.0));
            style.Setters.Add(new Setter(Button.CursorProperty, Cursors.Hand));
            style.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, CreateFocusVisualStyle(cornerRadius)));

            return style;
        }

        private static Style CreateFocusVisualStyle(int cornerRadius) {
            var focusStyle = new Style();
            var template = new ControlTemplate();
            var rect = new FrameworkElementFactory(typeof(Border));
            rect.SetValue(Border.BorderBrushProperty, Theme.AccentBrush);
            rect.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            rect.SetValue(Border.CornerRadiusProperty, new CornerRadius(cornerRadius));
            rect.SetValue(Border.MarginProperty, new Thickness(-2));
            template.VisualTree = rect;
            focusStyle.Setters.Add(new Setter(Control.TemplateProperty, template));
            return focusStyle;
        }

        public static Style CreateModernTextBoxStyle() {
            var style = new Style(typeof(TextBox));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Theme.Brush(Theme.InputBackground)));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Theme.Brush(Theme.Text)));
            style.Setters.Add(new Setter(TextBox.CaretBrushProperty, Theme.Brush(Theme.Text)));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, Theme.Brush(Theme.InputBorder)));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 4, 8, 4)));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 12.5));
            style.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));

            var template = new ControlTemplate(typeof(TextBox));
            var bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            bd.SetValue(Border.SnapsToDevicePixelsProperty, true);

            var scroll = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
            scroll.SetValue(FrameworkElement.MarginProperty, new Thickness(0));
            bd.AppendChild(scroll);
            template.VisualTree = bd;

            var focusTrigger = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focusTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.AccentBrush, "bd"));
            template.Triggers.Add(focusTrigger);

            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        public static Button CreatePrimaryButton(string text, int height = 32, string iconData = null) {
            var fg = Colors.White;
            var btn = new Button {
                Style = CreateGradientButtonStyle(
                    Theme.PrimaryButtonGradient,
                    Theme.PrimaryButtonHoverGradient,
                    new SolidColorBrush(Theme.SuccessPressed),
                    fg,
                    6,
                    new Thickness(12, 4, 12, 4)),
                Height = height,
                FontWeight = FontWeights.SemiBold
            };
            if (!string.IsNullOrEmpty(iconData)) {
                btn.Content = CreateIconTextContent(iconData, text, new SolidColorBrush(fg), 13, 6, false);
            } else {
                btn.Content = text;
            }
            return btn;
        }

        public static Button CreateAccentButton(string text, int height = 30, string iconData = null) {
            var fg = Theme.AccentText;
            var btn = new Button {
                Style = CreateGradientButtonStyle(
                    Theme.BlueButtonGradient,
                    Theme.BlueButtonHoverGradient,
                    new SolidColorBrush(Theme.AccentPressed),
                    fg,
                    6,
                    new Thickness(12, 4, 12, 4)),
                Height = height,
                FontWeight = FontWeights.SemiBold
            };
            if (!string.IsNullOrEmpty(iconData)) {
                btn.Content = CreateIconTextContent(iconData, text, new SolidColorBrush(fg), 13, 6, false);
            } else {
                btn.Content = text;
            }
            return btn;
        }

        public static Button CreateGhostButton(string text, int height = 28, string iconData = null) {
            var fg = Theme.Text;
            var btn = new Button {
                Style = CreateModernButtonStyle(
                    Theme.Neutral,
                    Theme.NeutralHover,
                    Theme.NeutralPressed,
                    fg,
                    6,
                    new Thickness(10, 3, 10, 3),
                    Theme.Border),
                Height = height,
                FontWeight = FontWeights.Medium
            };
            if (!string.IsNullOrEmpty(iconData)) {
                btn.Content = CreateIconTextContent(iconData, text, new SolidColorBrush(fg), 12.5, 6, false);
            } else {
                btn.Content = text;
            }
            return btn;
        }

        public static Button CreateDangerButton(string text, int height = 28, string iconData = null) {
            Color normal = Theme.DangerTint;
            Color hover = Color.FromArgb(46, Theme.Danger.R, Theme.Danger.G, Theme.Danger.B);
            Color pressed = Color.FromArgb(72, Theme.Danger.R, Theme.Danger.G, Theme.Danger.B);
            Color border = Color.FromArgb(115, Theme.Danger.R, Theme.Danger.G, Theme.Danger.B);

            var btn = new Button {
                Style = CreateModernButtonStyle(
                    normal,
                    hover,
                    pressed,
                    Theme.Danger,
                    6,
                    new Thickness(10, 3, 10, 3),
                    border),
                Height = height,
                FontWeight = FontWeights.SemiBold
            };
            if (!string.IsNullOrEmpty(iconData)) {
                btn.Content = CreateIconTextContent(iconData, text, Theme.DangerBrush, 12.5, 6, false);
            } else {
                btn.Content = text;
            }
            return btn;
        }

        public static Button CreateBlueButton(string text, int height = 30, string iconData = null) {
            return CreateAccentButton(text, height, iconData);
        }

        public static Border CreateBadge(string text, Color bg, Color fg, double fontSize = 11, Thickness? padding = null, Color? border = null) {
            return CreateStatusBadge(text, bg, fg, null, fontSize, padding, border);
        }

        public static Border CreateStatusBadge(string text, Color bg, Color fg, Color? dotColor, double fontSize = 11, Thickness? padding = null, Color? border = null) {
            var b = new Border {
                Background = new SolidColorBrush(bg),
                CornerRadius = new CornerRadius(5),
                Padding = padding.HasValue ? padding.Value : new Thickness(8, 3, 8, 3),
                VerticalAlignment = VerticalAlignment.Center
            };
            if (border.HasValue) {
                b.BorderBrush = new SolidColorBrush(border.Value);
                b.BorderThickness = new Thickness(1);
            } else {
                b.BorderBrush = new SolidColorBrush(Color.FromArgb(45, fg.R, fg.G, fg.B));
                b.BorderThickness = new Thickness(1);
            }

            if (dotColor.HasValue) {
                var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var dot = new System.Windows.Shapes.Ellipse {
                    Width = 6,
                    Height = 6,
                    Fill = new SolidColorBrush(dotColor.Value),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 6, 0)
                };
                row.Children.Add(dot);
                row.Children.Add(new TextBlock {
                    Text = text,
                    FontSize = fontSize,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(fg),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                b.Child = row;
            } else {
                b.Child = new TextBlock {
                    Text = text,
                    FontSize = fontSize,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(fg),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
            }
            return b;
        }

        public static void UpdateStatusBadge(Border badge, Color bg, Color fg, Color? dotColor, string text) {
            if (badge == null) return;
            badge.Background = new SolidColorBrush(bg);
            badge.BorderBrush = new SolidColorBrush(Color.FromArgb(55, fg.R, fg.G, fg.B));

            var sp = badge.Child as StackPanel;
            if (sp != null && sp.Children.Count >= 2) {
                var dot = sp.Children[0] as System.Windows.Shapes.Ellipse;
                var tb = sp.Children[1] as TextBlock;
                if (dot != null && dotColor.HasValue) dot.Fill = new SolidColorBrush(dotColor.Value);
                if (tb != null) {
                    tb.Text = text;
                    tb.Foreground = new SolidColorBrush(fg);
                }
            } else if (badge.Child is TextBlock) {
                var tb = (TextBlock)badge.Child;
                tb.Text = text;
                tb.Foreground = new SolidColorBrush(fg);
            }
        }

        public static Border CreateCard(Thickness? padding = null, int cornerRadius = 6) {
            return new Border {
                Background = Theme.CardBg,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(cornerRadius),
                Padding = padding.HasValue ? padding.Value : new Thickness(12)
            };
        }

        public static Border CreateHeroCard(Thickness? padding = null, int cornerRadius = 6) {
            return new Border {
                Background = Theme.HeroCardBg,
                BorderBrush = Theme.HeroBorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(cornerRadius),
                Padding = padding.HasValue ? padding.Value : new Thickness(12)
            };
        }

        public static Border CreateHairlineDivider(Thickness? margin = null) {
            return new Border {
                Height = 1,
                Background = new SolidColorBrush(Theme.Divider),
                Margin = margin.HasValue ? margin.Value : new Thickness(0, 8, 0, 8)
            };
        }

        public static Style CreateModernRadioStyle() {
            var template = new ControlTemplate(typeof(RadioButton));

            var stack = new FrameworkElementFactory(typeof(StackPanel));
            stack.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);

            var ringHost = new FrameworkElementFactory(typeof(Grid));
            ringHost.SetValue(FrameworkElement.WidthProperty, 15.0);
            ringHost.SetValue(FrameworkElement.HeightProperty, 15.0);
            ringHost.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

            var ring = new FrameworkElementFactory(typeof(System.Windows.Shapes.Ellipse), "PART_Ring");
            ring.SetValue(FrameworkElement.WidthProperty, 15.0);
            ring.SetValue(FrameworkElement.HeightProperty, 15.0);
            ring.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty, 1.8);
            ring.SetValue(System.Windows.Shapes.Shape.StrokeProperty, Theme.Brush(Theme.NeutralBorder));
            ring.SetValue(System.Windows.Shapes.Shape.FillProperty, Brushes.Transparent);
            ringHost.AppendChild(ring);

            var dot = new FrameworkElementFactory(typeof(System.Windows.Shapes.Ellipse), "PART_Dot");
            dot.SetValue(FrameworkElement.WidthProperty, 7.0);
            dot.SetValue(FrameworkElement.HeightProperty, 7.0);
            dot.SetValue(System.Windows.Shapes.Shape.FillProperty, Theme.Brush(Theme.Accent));
            dot.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            ringHost.AppendChild(dot);

            stack.AppendChild(ringHost);

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.MarginProperty, new Thickness(7, 0, 0, 0));
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            presenter.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            stack.AppendChild(presenter);

            template.VisualTree = stack;

            var marcado = new Trigger { Property = RadioButton.IsCheckedProperty, Value = true };
            marcado.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "PART_Dot"));
            marcado.Setters.Add(new Setter(System.Windows.Shapes.Shape.StrokeProperty, Theme.Brush(Theme.Accent), "PART_Ring"));
            template.Triggers.Add(marcado);

            var desmarcado = new Trigger { Property = RadioButton.IsCheckedProperty, Value = false };
            desmarcado.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed, "PART_Dot"));
            desmarcado.Setters.Add(new Setter(System.Windows.Shapes.Shape.StrokeProperty, Theme.Brush(Theme.NeutralBorder), "PART_Ring"));
            template.Triggers.Add(desmarcado);

            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5));
            template.Triggers.Add(disabled);

            var style = new Style(typeof(RadioButton));
            style.Setters.Add(new Setter(RadioButton.TemplateProperty, template));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Theme.Brush(Theme.Text)));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 12.0));
            style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Medium));
            style.Setters.Add(new Setter(Control.CursorProperty, Cursors.Hand));
            return style;
        }

        public static Style CreateModeSegmentStyle() {
            var template = new ControlTemplate(typeof(RadioButton));

            var segment = new FrameworkElementFactory(typeof(Border), "PART_Segment");
            segment.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            segment.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            segment.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            segment.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            segment.SetValue(Border.PaddingProperty, new Thickness(8, 5, 8, 5));

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            segment.AppendChild(presenter);

            template.VisualTree = segment;

            var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Brush(Theme.NeutralHover), "PART_Segment"));
            template.Triggers.Add(hoverTrigger);

            var marcado = new Trigger { Property = RadioButton.IsCheckedProperty, Value = true };
            marcado.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Brush(Theme.Accent), "PART_Segment"));
            marcado.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.Brush(Theme.Accent), "PART_Segment"));
            marcado.Setters.Add(new Setter(Control.ForegroundProperty, Theme.AccentTextBrush));
            marcado.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            template.Triggers.Add(marcado);

            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5));
            template.Triggers.Add(disabled);

            var style = new Style(typeof(RadioButton));
            style.Setters.Add(new Setter(RadioButton.TemplateProperty, template));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Theme.Brush(Theme.TextSecondary)));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 11.5));
            style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Medium));
            style.Setters.Add(new Setter(Control.CursorProperty, Cursors.Hand));
            return style;
        }

        public static Style CreateNotionCheckBoxStyle() {
            var style = new Style(typeof(CheckBox));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Theme.Brush(Theme.Text)));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 12.0));
            style.Setters.Add(new Setter(Control.CursorProperty, Cursors.Hand));

            var template = new ControlTemplate(typeof(CheckBox));
            var stack = new FrameworkElementFactory(typeof(StackPanel));
            stack.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);

            var box = new FrameworkElementFactory(typeof(Border), "PART_Box");
            box.SetValue(FrameworkElement.WidthProperty, 15.0);
            box.SetValue(FrameworkElement.HeightProperty, 15.0);
            box.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            box.SetValue(Border.BackgroundProperty, Theme.Brush(Theme.InputBackground));
            box.SetValue(Border.BorderBrushProperty, Theme.Brush(Theme.NeutralBorder));
            box.SetValue(Border.BorderThicknessProperty, new Thickness(1.2));
            box.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

            var tick = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path), "PART_Tick");
            tick.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M 3,7.5 L 6,10.5 L 11.5,4.5"));
            tick.SetValue(System.Windows.Shapes.Shape.StrokeProperty, Theme.AccentTextBrush);
            tick.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty, 1.8);
            tick.SetValue(System.Windows.Shapes.Shape.StrokeStartLineCapProperty, PenLineCap.Round);
            tick.SetValue(System.Windows.Shapes.Shape.StrokeEndLineCapProperty, PenLineCap.Round);
            tick.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            box.AppendChild(tick);

            stack.AppendChild(box);

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.MarginProperty, new Thickness(7, 0, 0, 0));
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            stack.AppendChild(presenter);

            template.VisualTree = stack;

            var checkedTrigger = new Trigger { Property = CheckBox.IsCheckedProperty, Value = true };
            checkedTrigger.Setters.Add(new Setter(Border.BackgroundProperty, Theme.AccentBrush, "PART_Box"));
            checkedTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.AccentBrush, "PART_Box"));
            checkedTrigger.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "PART_Tick"));
            template.Triggers.Add(checkedTrigger);

            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        public static Style CreateNotionListItemContainerStyle() {
            var style = new Style(typeof(ListBoxItem));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6, 5, 6, 5)));
            style.Setters.Add(new Setter(Control.MarginProperty, new Thickness(2, 1, 2, 1)));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Theme.TextPrimary));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            style.Setters.Add(new Setter(Control.CursorProperty, Cursors.Hand));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));

            var template = new ControlTemplate(typeof(ListBoxItem));
            var bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            bd.SetValue(Border.SnapsToDevicePixelsProperty, true);

            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);

            template.VisualTree = bd;

            var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Brush(Theme.RowHover), "bd"));
            template.Triggers.Add(hoverTrigger);

            var selTrigger = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
            selTrigger.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Brush(Theme.RowSelected), "bd"));
            selTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.AccentBrush, "bd"));
            template.Triggers.Add(selTrigger);

            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        public static ImageSource GetAppIcon() {
            try {
                string exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                using (var ico = System.Drawing.Icon.ExtractAssociatedIcon(exePath)) {
                    if (ico != null) {
                        return System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                            ico.Handle,
                            Int32Rect.Empty,
                            System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                    }
                }
            } catch { }

            try {
                string file = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "icone.ico");
                if (System.IO.File.Exists(file)) {
                    return System.Windows.Media.Imaging.BitmapFrame.Create(new Uri(file, UriKind.Absolute));
                }
            } catch { }

            return null;
        }

        public static FrameworkElement BuildVolumeIcon(bool muted) {
            var canvas = new Canvas { Width = 24, Height = 22 };

            var speaker = new System.Windows.Shapes.Path {
                Data = Geometry.Parse("M 3,9 L 7.5,9 L 12,5 L 12,17 L 7.5,13 L 3,13 Z"),
                Fill = Theme.Brush(muted ? Theme.TextMuted : Theme.Text),
                Stretch = Stretch.None
            };
            canvas.Children.Add(speaker);

            if (muted) {
                var xShape = new System.Windows.Shapes.Path {
                    Data = Geometry.Parse("M 14.5,7.5 L 20.5,13.5 M 20.5,7.5 L 14.5,13.5"),
                    Stroke = Theme.DangerBrush,
                    StrokeThickness = 1.9,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
                canvas.Children.Add(xShape);
            } else {
                var wave1 = new System.Windows.Shapes.Path {
                    Data = Geometry.Parse("M 14.5,8 A 4,4 0 0 1 14.5,14"),
                    Stroke = Theme.SuccessBrush,
                    StrokeThickness = 1.8,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
                canvas.Children.Add(wave1);

                var wave2 = new System.Windows.Shapes.Path {
                    Data = Geometry.Parse("M 17,5.5 A 7,7 0 0 1 17,16.5"),
                    Stroke = Theme.SuccessBrush,
                    StrokeThickness = 1.8,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
                canvas.Children.Add(wave2);
            }

            return new Viewbox {
                Width = 20,
                Height = 18,
                Stretch = Stretch.Uniform,
                Child = canvas,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        public static Style CreateVolumeButtonStyle(bool muted) {
            Color normal = muted ? Theme.DangerTint : Theme.SuccessTint;
            Color hover = muted ? Color.FromArgb(52, Theme.Danger.R, Theme.Danger.G, Theme.Danger.B) : Color.FromArgb(52, Theme.Success.R, Theme.Success.G, Theme.Success.B);
            Color pressed = muted ? Color.FromArgb(75, Theme.Danger.R, Theme.Danger.G, Theme.Danger.B) : Color.FromArgb(75, Theme.Success.R, Theme.Success.G, Theme.Success.B);
            Color borderColor = muted ? Theme.Danger : Theme.Success;

            return CreateModernButtonStyle(
                normal,
                hover,
                pressed,
                Theme.Text,
                6,
                new Thickness(6, 2, 6, 2),
                Color.FromArgb(140, borderColor.R, borderColor.G, borderColor.B));
        }
    }
}
