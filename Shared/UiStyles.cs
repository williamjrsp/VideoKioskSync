using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;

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
        public const string IconTrash = "M 3,6 H 21 M 8,6 V 4 H 16 V 6 M 19,6 L 18,20 H 6 L 5,6 M 10,11 V 17 M 14,11 V 17";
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
        public const string IconClose = "M 6,6 L 18,18 M 18,6 L 6,18";
        public const string IconStar = "M 12,2 L 15,8.6 L 22,9.3 L 16.8,14 L 18.2,21 L 12,17.4 L 5.8,21 L 7.2,14 L 2,9.3 L 9,8.6 Z";
        public const string IconSettings = "M 12,15 A 3,3 0 1 0 12,9 A 3,3 0 0 0 12,15 Z M 19.4,15 A 1.65,1.65 0 0 0 19.7,16.8 L 19.8,16.9 A 2,2 0 1 1 17,19.7 L 16.9,19.6 A 1.65,1.65 0 0 0 15,19.9 A 1.65,1.65 0 0 0 14,21.4 V 21.5 A 2,2 0 1 1 10,21.5 V 21.4 A 1.65,1.65 0 0 0 9,19.9 A 1.65,1.65 0 0 0 7.2,19.6 L 7.1,19.7 A 2,2 0 1 1 4.3,16.9 L 4.4,16.8 A 1.65,1.65 0 0 0 4.6,15 A 1.65,1.65 0 0 0 3.1,14 H 3 A 2,2 0 1 1 3,10 H 3.1 A 1.65,1.65 0 0 0 4.6,9 A 1.65,1.65 0 0 0 4.3,7.2 L 4.2,7.1 A 2,2 0 1 1 7,4.3 L 7.1,4.4 A 1.65,1.65 0 0 0 9,4.1 A 1.65,1.65 0 0 0 10,2.6 V 2.5 A 2,2 0 1 1 14,2.5 V 2.6 A 1.65,1.65 0 0 0 15,4.1 A 1.65,1.65 0 0 0 16.8,4.4 L 16.9,4.3 A 2,2 0 1 1 19.7,7.1 L 19.6,7.2 A 1.65,1.65 0 0 0 19.4,9 A 1.65,1.65 0 0 0 20.9,10 H 21 A 2,2 0 1 1 21,14 H 20.9 A 1.65,1.65 0 0 0 19.4,15 Z";
        public const string IconArrowLeft = "M 19,12 H 5 M 12,19 L 5,12 L 12,5";
        public const string IconBell = "M 18,8 A 6,6 0 0 0 6,8 C 6,15 3,17 3,17 H 21 C 21,17 18,15 18,8 M 13.7,21 A 2,2 0 0 1 10.3,21";
        public const string IconShield = "M 12,2 L 4,5 V 11 C 4,16.5 7.4,21.6 12,23 C 16.6,21.6 20,16.5 20,11 V 5 L 12,2 Z";
        public const string IconInfo = "M 12,16 V 12 M 12,8 H 12.01 M 22,12 A 10,10 0 1 1 2,12 A 10,10 0 0 1 22,12 Z";
        public const string IconClock = "M 12,6 V 12 L 16,14 M 22,12 A 10,10 0 1 1 2,12 A 10,10 0 0 1 22,12 Z";
        public const string IconArrowUp = "M 12,19 V 5 M 5,12 L 12,5 L 19,12";
        public const string IconArrowDown = "M 12,5 V 19 M 5,12 L 12,19 L 19,12";
        public const string IconCamera = "M 23,19 A 2,2 0 0 1 21,21 H 3 A 2,2 0 0 1 1,19 V 8 A 2,2 0 0 1 3,6 H 7 L 9,3 H 15 L 17,6 H 21 A 2,2 0 0 1 23,8 Z M 12,17 A 4,4 0 1 1 12,9 A 4,4 0 0 1 12,17 Z";
        public const string IconUser = "M 20,21 V 19 A 4,4 0 0 0 16,15 H 8 A 4,4 0 0 0 4,19 V 21 M 12,11 A 4,4 0 1 0 12,3 A 4,4 0 0 0 12,11 Z";
        public const string IconRepeatAll = "M 7,7 H 18 M 15,4 L 18,7 L 15,10 M 17,17 H 6 M 9,20 L 6,17 L 9,14 M 6,7 C 4,7 3,8.3 3,10 V 12 M 18,17 C 20,17 21,15.7 21,14 V 12";
        public const string IconRepeatOne = "M 7,7 H 18 M 15,4 L 18,7 L 15,10 M 17,17 H 6 M 9,20 L 6,17 L 9,14 M 6,7 C 4,7 3,8.3 3,10 V 12 M 18,17 C 20,17 21,15.7 21,14 V 12 M 12,9 V 15 M 11,10.5 L 12,9";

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
                StrokeThickness = strokeThickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                SnapsToDevicePixels = false
            };
            if (stroke != null) {
                path.Stroke = stroke;
                if (fill) {
                    path.Fill = stroke;
                }
            } else {
                var fgBinding = new System.Windows.Data.Binding("Foreground") {
                    RelativeSource = new System.Windows.Data.RelativeSource(
                        System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Control), 1)
                };
                path.SetBinding(System.Windows.Shapes.Path.StrokeProperty, fgBinding);
                if (fill) {
                    path.SetBinding(System.Windows.Shapes.Path.FillProperty, fgBinding);
                }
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
            if (Theme.EnterpriseRemoteMode) {
                var eFg = isAccent ? Theme.AccentTextBrush : Theme.TextPrimary;
                return new Button {
                    Content = CreateVectorIcon(pathData, eFg, iconSize, 1.85, false),
                    Height = height,
                    MinWidth = height + 4,
                    ToolTip = tooltip,
                    Focusable = true,
                    Padding = new Thickness(0),
                    Style = isAccent
                        ? CreateModernButtonStyle(Theme.Accent, Theme.AccentHover, Theme.AccentPressed, Theme.AccentText, 6, new Thickness(0))
                        : CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 6, new Thickness(0), Theme.Border)
                };
            }

            var fg = isAccent
                ? (Theme.IsDark ? Theme.Brush(Color.FromRgb(224, 242, 254)) : Theme.AccentTextBrush)
                : Theme.TextPrimary;
            var btn = new Button {
                Content = CreateVectorIcon(pathData, fg, iconSize, 1.85, false),
                Height = height,
                MinWidth = height + 4,
                ToolTip = tooltip,
                Focusable = true,
                Padding = new Thickness(0),
                Style = isAccent
                    ? (Theme.IsDark
                        ? CreateGradientButtonStyle(
                            Theme.Brush(Color.FromArgb(46, 19, 102, 162)),
                            Theme.Brush(Color.FromArgb(72, 19, 102, 162)),
                            Theme.Brush(Color.FromArgb(96, 19, 102, 162)),
                            Color.FromRgb(224, 242, 254),
                            6,
                            new Thickness(0),
                            Theme.Brush(Color.FromArgb(128, 40, 130, 200)),
                            Theme.Brush(Color.FromArgb(178, 40, 130, 200)))
                        : CreateModernButtonStyle(Theme.Accent, Theme.AccentHover, Theme.AccentPressed, Theme.AccentText, 6, new Thickness(0)))
                    : CreateModernButtonStyle(Theme.Neutral, Theme.NeutralHover, Theme.NeutralPressed, Theme.Text, 6, new Thickness(0), Theme.Border)
            };
            return btn;
        }

        public static StackPanel CreateIconTextContent(string pathData, string text, Brush foreground, double iconSize = 10.5, double gap = 4, bool fill = false) {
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

        public static void SetButtonIconText(Button btn, string pathData, string text, Brush foreground, double iconSize = 10.5, bool fill = false) {
            if (btn == null) return;
            btn.Content = CreateIconTextContent(pathData, text, foreground, iconSize, 4, fill);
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
            var normalBrush = Theme.Brush(normalColor);
            var hoverBrush = Theme.Brush(hoverColor);
            var pressedBrush = Theme.Brush(pressedColor);
            var borderBrush = borderColor.HasValue ? Theme.Brush(borderColor.Value) : null;

            return CreateGradientButtonStyle(normalBrush, hoverBrush, pressedBrush, textColor, cornerRadius, padding, borderBrush);
        }

        public static Style CreateGradientButtonStyle(
            Brush normalBrush,
            Brush hoverBrush,
            Brush pressedBrush,
            Color textColor,
            int cornerRadius,
            Thickness padding,
            Brush borderBrush = null,
            Brush hoverBorderBrush = null)
        {
            var style = new Style(typeof(Button));

            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border), "border");
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(cornerRadius));
            border.SetValue(Border.BackgroundProperty, normalBrush);
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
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
            if (hoverBorderBrush != null) {
                hoverTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, hoverBorderBrush, "border"));
            }
            template.Triggers.Add(hoverTrigger);

            var pressedTrigger = new Trigger { Property = Button.IsPressedProperty, Value = true };
            pressedTrigger.Setters.Add(new Setter(Border.BackgroundProperty, pressedBrush, "border"));
            template.Triggers.Add(pressedTrigger);

            var disabledTrigger = new Trigger { Property = Button.IsEnabledProperty, Value = false };
            disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.55));
            template.Triggers.Add(disabledTrigger);

            style.Setters.Add(new Setter(Button.TemplateProperty, template));
            style.Setters.Add(new Setter(Control.PaddingProperty, padding));
            style.Setters.Add(new Setter(Button.ForegroundProperty, Theme.Brush(textColor)));
            style.Setters.Add(new Setter(Button.FontSizeProperty, 10.2));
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

            var disabledTrigger = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.55));
            template.Triggers.Add(disabledTrigger);

            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        public static Style CreateModernDatePickerStyle() {
            var style = new Style(typeof(DatePicker));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Theme.Brush(Theme.InputBackground)));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Theme.TextPrimary));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, Theme.Brush(Theme.InputBorder)));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 11.5));
            style.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));

            // Style for DatePickerTextBox (PART_TextBox)
            var tbStyle = new Style(typeof(System.Windows.Controls.Primitives.DatePickerTextBox));
            tbStyle.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            tbStyle.Setters.Add(new Setter(Control.ForegroundProperty, Theme.TextPrimary));
            tbStyle.Setters.Add(new Setter(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, Theme.TextPrimary));
            tbStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            tbStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 2, 4, 2)));
            tbStyle.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));

            var tbTemplate = new ControlTemplate(typeof(System.Windows.Controls.Primitives.DatePickerTextBox));
            var tbScroll = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
            tbScroll.SetValue(FrameworkElement.MarginProperty, new Thickness(0));
            tbScroll.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            tbTemplate.VisualTree = tbScroll;
            tbStyle.Setters.Add(new Setter(Control.TemplateProperty, tbTemplate));

            // Icon-only button template for PART_Button
            var calBtnTemplate = new ControlTemplate(typeof(Button));
            var calBtnBd = new FrameworkElementFactory(typeof(Border), "cbd");
            calBtnBd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            calBtnBd.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            var calCanvas = new FrameworkElementFactory(typeof(Canvas));
            calCanvas.SetValue(FrameworkElement.WidthProperty, 24.0);
            calCanvas.SetValue(FrameworkElement.HeightProperty, 24.0);
            calCanvas.SetValue(UIElement.IsHitTestVisibleProperty, false);
            var calPath = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
            calPath.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M 4,6 H 20 V 20 H 4 Z M 4,10 H 20 M 8,3 V 6 M 16,3 V 6"));
            calPath.SetValue(System.Windows.Shapes.Path.StrokeProperty, Theme.TextSecondaryBrush);
            calPath.SetValue(System.Windows.Shapes.Path.StrokeThicknessProperty, 1.8);
            calPath.SetValue(System.Windows.Shapes.Path.StrokeStartLineCapProperty, PenLineCap.Round);
            calPath.SetValue(System.Windows.Shapes.Path.StrokeEndLineCapProperty, PenLineCap.Round);
            calPath.SetValue(System.Windows.Shapes.Path.StrokeLineJoinProperty, PenLineJoin.Round);
            calCanvas.AppendChild(calPath);
            var calBox = new FrameworkElementFactory(typeof(Viewbox));
            calBox.SetValue(FrameworkElement.WidthProperty, 14.0);
            calBox.SetValue(FrameworkElement.HeightProperty, 14.0);
            calBox.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            calBox.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            calBox.AppendChild(calCanvas);
            calBtnBd.AppendChild(calBox);
            calBtnTemplate.VisualTree = calBtnBd;

            var calHover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            calHover.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Brush(Theme.NeutralHover), "cbd"));
            calBtnTemplate.Triggers.Add(calHover);

            var calBtnStyle = new Style(typeof(Button));
            calBtnStyle.Setters.Add(new Setter(Control.TemplateProperty, calBtnTemplate));
            calBtnStyle.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));

            var template = new ControlTemplate(typeof(DatePicker));
            var outer = new FrameworkElementFactory(typeof(Border), "bd");
            outer.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            outer.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            outer.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            outer.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            outer.SetValue(Border.SnapsToDevicePixelsProperty, true);

            var root = new FrameworkElementFactory(typeof(Grid), "PART_Root");
            var colText = new FrameworkElementFactory(typeof(ColumnDefinition));
            colText.SetValue(ColumnDefinition.WidthProperty, new GridLength(1, GridUnitType.Star));
            var colBtn = new FrameworkElementFactory(typeof(ColumnDefinition));
            colBtn.SetValue(ColumnDefinition.WidthProperty, new GridLength(28));
            root.AppendChild(colText);
            root.AppendChild(colBtn);

            var partText = new FrameworkElementFactory(typeof(System.Windows.Controls.Primitives.DatePickerTextBox), "PART_TextBox");
            partText.SetValue(Control.StyleProperty, tbStyle);
            partText.SetValue(Grid.ColumnProperty, 0);
            partText.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            root.AppendChild(partText);

            var partBtn = new FrameworkElementFactory(typeof(Button), "PART_Button");
            partBtn.SetValue(Control.StyleProperty, calBtnStyle);
            partBtn.SetValue(Grid.ColumnProperty, 1);
            partBtn.SetValue(FrameworkElement.WidthProperty, 24.0);
            partBtn.SetValue(FrameworkElement.HeightProperty, 24.0);
            partBtn.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 2, 0));
            partBtn.SetValue(FrameworkElement.FocusableProperty, false);
            partBtn.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            root.AppendChild(partBtn);

            var partDisabled = new FrameworkElementFactory(typeof(Grid), "PART_DisabledVisual");
            partDisabled.SetValue(UIElement.OpacityProperty, 0.55);
            partDisabled.SetValue(UIElement.IsHitTestVisibleProperty, false);
            partDisabled.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            root.AppendChild(partDisabled);

            outer.AppendChild(root);
            template.VisualTree = outer;

            var focusTrigger = new Trigger { Property = UIElement.IsKeyboardFocusWithinProperty, Value = true };
            focusTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.AccentBrush, "bd"));
            template.Triggers.Add(focusTrigger);

            var disabledTrigger = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.55));
            template.Triggers.Add(disabledTrigger);

            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        public static Style CreateModernPasswordBoxStyle() {
            var style = new Style(typeof(PasswordBox));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Theme.Brush(Theme.InputBackground)));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Theme.Brush(Theme.Text)));
            style.Setters.Add(new Setter(PasswordBox.CaretBrushProperty, Theme.Brush(Theme.Text)));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, Theme.Brush(Theme.InputBorder)));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 4, 8, 4)));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 12.5));
            style.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));

            var template = new ControlTemplate(typeof(PasswordBox));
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

            var disabledTrigger = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.55));
            template.Triggers.Add(disabledTrigger);

            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        public static Style CreateModernComboBoxItemStyle() {
            var style = new Style(typeof(ComboBoxItem));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Theme.TextPrimary));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 5, 8, 5)));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 11.5));
            style.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));

            var template = new ControlTemplate(typeof(ComboBoxItem));
            var bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            bd.SetValue(Border.SnapsToDevicePixelsProperty, true);

            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            bd.AppendChild(cp);
            template.VisualTree = bd;

            var selTrigger = new Trigger { Property = ComboBoxItem.IsSelectedProperty, Value = true };
            selTrigger.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Brush(Color.FromArgb(42, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B)), "bd"));
            selTrigger.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            template.Triggers.Add(selTrigger);

            var hiTrigger = new Trigger { Property = ComboBoxItem.IsHighlightedProperty, Value = true };
            hiTrigger.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Brush(Theme.NeutralHover), "bd"));
            template.Triggers.Add(hiTrigger);

            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        public static Style CreateModernComboBoxStyle() {
            var style = new Style(typeof(ComboBox));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Theme.Brush(Theme.InputBackground)));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Theme.TextPrimary));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, Theme.Brush(Theme.InputBorder)));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(9, 0, 24, 0)));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 11.5));
            style.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
            style.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            style.Setters.Add(new Setter(ComboBox.MaxDropDownHeightProperty, 220.0));
            style.Setters.Add(new Setter(ItemsControl.ItemContainerStyleProperty, CreateModernComboBoxItemStyle()));

            // ToggleButton template so the whole pill opens/closes the dropdown cleanly
            var toggleTemplate = new ControlTemplate(typeof(System.Windows.Controls.Primitives.ToggleButton));
            var tBd = new FrameworkElementFactory(typeof(Border), "tbd");
            tBd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            tBd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            tBd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            tBd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            tBd.SetValue(Border.SnapsToDevicePixelsProperty, true);

            var arrowGrid = new FrameworkElementFactory(typeof(Grid));
            var colFill = new FrameworkElementFactory(typeof(ColumnDefinition));
            colFill.SetValue(ColumnDefinition.WidthProperty, new GridLength(1, GridUnitType.Star));
            var colArrow = new FrameworkElementFactory(typeof(ColumnDefinition));
            colArrow.SetValue(ColumnDefinition.WidthProperty, new GridLength(24));
            arrowGrid.AppendChild(colFill);
            arrowGrid.AppendChild(colArrow);

            var arrowCanvas = new FrameworkElementFactory(typeof(Canvas));
            arrowCanvas.SetValue(FrameworkElement.WidthProperty, 24.0);
            arrowCanvas.SetValue(FrameworkElement.HeightProperty, 24.0);
            arrowCanvas.SetValue(UIElement.IsHitTestVisibleProperty, false);
            var arrowPath = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
            arrowPath.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M 6,9 L 12,15 L 18,9"));
            arrowPath.SetValue(System.Windows.Shapes.Path.StrokeProperty, Theme.TextSecondaryBrush);
            arrowPath.SetValue(System.Windows.Shapes.Path.StrokeThicknessProperty, 2.0);
            arrowPath.SetValue(System.Windows.Shapes.Path.StrokeStartLineCapProperty, PenLineCap.Round);
            arrowPath.SetValue(System.Windows.Shapes.Path.StrokeEndLineCapProperty, PenLineCap.Round);
            arrowPath.SetValue(System.Windows.Shapes.Path.StrokeLineJoinProperty, PenLineJoin.Round);
            arrowCanvas.AppendChild(arrowPath);

            var arrowBox = new FrameworkElementFactory(typeof(Viewbox));
            arrowBox.SetValue(FrameworkElement.WidthProperty, 11.0);
            arrowBox.SetValue(FrameworkElement.HeightProperty, 11.0);
            arrowBox.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            arrowBox.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            arrowBox.SetValue(Grid.ColumnProperty, 1);
            arrowBox.AppendChild(arrowCanvas);
            arrowGrid.AppendChild(arrowBox);

            tBd.AppendChild(arrowGrid);
            toggleTemplate.VisualTree = tBd;

            var tHover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            tHover.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Brush(Theme.NeutralHover), "tbd"));
            tHover.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.AccentBrush, "tbd"));
            toggleTemplate.Triggers.Add(tHover);

            var tChecked = new Trigger { Property = System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, Value = true };
            tChecked.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.AccentBrush, "tbd"));
            toggleTemplate.Triggers.Add(tChecked);

            var toggleStyle = new Style(typeof(System.Windows.Controls.Primitives.ToggleButton));
            toggleStyle.Setters.Add(new Setter(Control.TemplateProperty, toggleTemplate));

            var template = new ControlTemplate(typeof(ComboBox));
            var root = new FrameworkElementFactory(typeof(Grid));

            var toggle = new FrameworkElementFactory(typeof(System.Windows.Controls.Primitives.ToggleButton), "ToggleButton");
            toggle.SetValue(Control.StyleProperty, toggleStyle);
            toggle.SetValue(Control.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            toggle.SetValue(Control.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            toggle.SetValue(Control.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            toggle.SetValue(FrameworkElement.FocusableProperty, false);
            toggle.SetValue(System.Windows.Controls.Primitives.ButtonBase.ClickModeProperty, ClickMode.Press);
            toggle.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,
                new System.Windows.Data.Binding("IsDropDownOpen") {
                    RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent),
                    Mode = System.Windows.Data.BindingMode.TwoWay
                });
            root.AppendChild(toggle);

            var cp = new FrameworkElementFactory(typeof(ContentPresenter), "ContentSite");
            cp.SetValue(UIElement.IsHitTestVisibleProperty, false);
            cp.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(ComboBox.SelectionBoxItemProperty));
            cp.SetValue(ContentPresenter.ContentTemplateProperty, new TemplateBindingExtension(ComboBox.SelectionBoxItemTemplateProperty));
            cp.SetValue(ContentPresenter.ContentStringFormatProperty, new TemplateBindingExtension(ComboBox.SelectionBoxItemStringFormatProperty));
            cp.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            cp.SetValue(System.Windows.Documents.TextElement.ForegroundProperty, Theme.TextPrimary);
            root.AppendChild(cp);

            var popup = new FrameworkElementFactory(typeof(System.Windows.Controls.Primitives.Popup), "Popup");
            popup.SetValue(System.Windows.Controls.Primitives.Popup.PlacementProperty, System.Windows.Controls.Primitives.PlacementMode.Bottom);
            popup.SetValue(System.Windows.Controls.Primitives.Popup.IsOpenProperty, new TemplateBindingExtension(ComboBox.IsDropDownOpenProperty));
            popup.SetValue(System.Windows.Controls.Primitives.Popup.AllowsTransparencyProperty, true);
            popup.SetValue(FrameworkElement.FocusableProperty, false);
            popup.SetValue(System.Windows.Controls.Primitives.Popup.PopupAnimationProperty, System.Windows.Controls.Primitives.PopupAnimation.Slide);
            popup.SetBinding(FrameworkElement.MinWidthProperty,
                new System.Windows.Data.Binding("ActualWidth") {
                    RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
                });
            popup.SetValue(FrameworkElement.MaxHeightProperty, new TemplateBindingExtension(ComboBox.MaxDropDownHeightProperty));

            var dropBorder = new FrameworkElementFactory(typeof(Border), "DropDownBorder");
            dropBorder.SetValue(Border.BackgroundProperty, Theme.CardBg);
            dropBorder.SetValue(Border.BorderBrushProperty, Theme.BorderBrush);
            dropBorder.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            dropBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            dropBorder.SetValue(Border.PaddingProperty, new Thickness(3));
            dropBorder.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 3, 0, 0));

            var scroll = new FrameworkElementFactory(typeof(ScrollViewer));
            scroll.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
            scroll.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
            scroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
            var itemsPresenter = new FrameworkElementFactory(typeof(ItemsPresenter));
            itemsPresenter.SetValue(KeyboardNavigation.DirectionalNavigationProperty, KeyboardNavigationMode.Contained);
            scroll.AppendChild(itemsPresenter);
            dropBorder.AppendChild(scroll);
            popup.AppendChild(dropBorder);
            root.AppendChild(popup);

            template.VisualTree = root;

            var disabledTrigger = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.55));
            template.Triggers.Add(disabledTrigger);

            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        public static Button CreatePrimaryButton(string text, int height = 24, string iconData = null) {
            if (Theme.EnterpriseRemoteMode) {
                var eStyle = CreateModernButtonStyle(
                    Theme.Accent,
                    Theme.AccentHover,
                    Theme.AccentPressed,
                    Theme.AccentText,
                    6,
                    new Thickness(10, 2, 10, 2));
                var eBtn = new Button {
                    Style = eStyle,
                    Height = height,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold
                };
                if (!string.IsNullOrEmpty(iconData)) {
                    eBtn.Content = CreateIconTextContent(iconData, text, Theme.AccentTextBrush, 11.5, 5, false);
                } else {
                    eBtn.Content = text;
                }
                return eBtn;
            }

            var fg = Theme.IsDark ? Color.FromRgb(209, 250, 229) : Colors.White;
            var style = Theme.IsDark
                ? CreateGradientButtonStyle(
                    Theme.Brush(Color.FromArgb(36, 22, 163, 74)),
                    Theme.Brush(Color.FromArgb(61, 22, 163, 74)),
                    Theme.Brush(Color.FromArgb(84, 22, 163, 74)),
                    fg,
                    6,
                    new Thickness(7, 1, 7, 1),
                    Theme.Brush(Color.FromArgb(107, 34, 197, 94)),
                    Theme.Brush(Color.FromArgb(158, 34, 197, 94)))
                : CreateGradientButtonStyle(
                    Theme.PrimaryButtonGradient,
                    Theme.PrimaryButtonHoverGradient,
                    Theme.Brush(Theme.SuccessPressed),
                    fg,
                    6,
                    new Thickness(7, 1, 7, 1));
            var btn = new Button {
                Style = style,
                Height = height,
                FontWeight = FontWeights.SemiBold
            };
            if (!string.IsNullOrEmpty(iconData)) {
                btn.Content = CreateIconTextContent(iconData, text, Theme.Brush(fg), 10.5, 4, false);
            } else {
                btn.Content = text;
            }
            return btn;
        }

        public static Button CreateAccentButton(string text, int height = 23, string iconData = null) {
            if (Theme.EnterpriseRemoteMode) {
                return CreatePrimaryButton(text, height, iconData);
            }

            var fg = Theme.IsDark ? Color.FromRgb(224, 242, 254) : Theme.AccentText;
            var style = Theme.IsDark
                ? CreateGradientButtonStyle(
                    Theme.Brush(Color.FromArgb(46, 19, 102, 162)),
                    Theme.Brush(Color.FromArgb(72, 19, 102, 162)),
                    Theme.Brush(Color.FromArgb(96, 19, 102, 162)),
                    fg,
                    6,
                    new Thickness(7, 1, 7, 1),
                    Theme.Brush(Color.FromArgb(128, 40, 130, 200)),
                    Theme.Brush(Color.FromArgb(178, 40, 130, 200)))
                : CreateGradientButtonStyle(
                    Theme.BlueButtonGradient,
                    Theme.BlueButtonHoverGradient,
                    Theme.Brush(Theme.AccentPressed),
                    fg,
                    6,
                    new Thickness(7, 1, 7, 1));
            var btn = new Button {
                Style = style,
                Height = height,
                FontWeight = FontWeights.SemiBold
            };
            if (!string.IsNullOrEmpty(iconData)) {
                btn.Content = CreateIconTextContent(iconData, text, Theme.Brush(fg), 10.5, 4, false);
            } else {
                btn.Content = text;
            }
            return btn;
        }

        public static Button CreateGhostButton(string text, int height = 23, string iconData = null) {
            var fg = Theme.Text;
            var btn = new Button {
                Style = CreateModernButtonStyle(
                    Theme.Neutral,
                    Theme.NeutralHover,
                    Theme.NeutralPressed,
                    fg,
                    6,
                    new Thickness(6, 1, 6, 1),
                    Theme.Border),
                Height = height,
                FontWeight = FontWeights.Medium
            };
            if (!string.IsNullOrEmpty(iconData)) {
                btn.Content = CreateIconTextContent(iconData, text, Theme.Brush(fg), 10.5, 4, false);
            } else {
                btn.Content = text;
            }
            return btn;
        }

        public static Button CreateDangerButton(string text, int height = 23, string iconData = null) {
            if (Theme.EnterpriseRemoteMode) {
                Color eNormal = Theme.DangerTint;
                Color eHover = Theme.IsDark ? Color.FromRgb(68, 34, 37) : Color.FromRgb(246, 218, 218);
                Color ePressed = Theme.IsDark ? Color.FromRgb(86, 41, 45) : Color.FromRgb(240, 200, 200);
                Color eBorder = Theme.IsDark ? Color.FromRgb(122, 52, 56) : Color.FromRgb(229, 168, 168);

                var eBtn = new Button {
                    Style = CreateModernButtonStyle(
                        eNormal,
                        eHover,
                        ePressed,
                        Theme.Danger,
                        6,
                        new Thickness(9, 2, 9, 2),
                        eBorder),
                    Height = height,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold
                };
                if (!string.IsNullOrEmpty(iconData)) {
                    eBtn.Content = CreateIconTextContent(iconData, text, Theme.DangerBrush, 11.5, 5, false);
                } else {
                    eBtn.Content = text;
                }
                return eBtn;
            }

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
                    new Thickness(6, 1, 6, 1),
                    border),
                Height = height,
                FontWeight = FontWeights.SemiBold
            };
            if (!string.IsNullOrEmpty(iconData)) {
                btn.Content = CreateIconTextContent(iconData, text, Theme.DangerBrush, 10.5, 4, false);
            } else {
                btn.Content = text;
            }
            return btn;
        }

        public static Button CreateBlueButton(string text, int height = 23, string iconData = null) {
            return CreateAccentButton(text, height, iconData);
        }

        public static Button CreateDeepBlueButton(string text, int height = 24, string iconData = null) {
            if (Theme.EnterpriseRemoteMode) {
                return CreatePrimaryButton(text, height, iconData);
            }

            var fg = Theme.IsDark ? Color.FromRgb(224, 242, 254) : Colors.White;
            var style = Theme.IsDark
                ? CreateGradientButtonStyle(
                    Theme.Brush(Color.FromArgb(46, 19, 102, 162)),
                    Theme.Brush(Color.FromArgb(72, 19, 102, 162)),
                    Theme.Brush(Color.FromArgb(96, 19, 102, 162)),
                    fg,
                    6,
                    new Thickness(7, 1, 7, 1),
                    Theme.Brush(Color.FromArgb(128, 40, 130, 200)),
                    Theme.Brush(Color.FromArgb(178, 40, 130, 200)))
                : CreateModernButtonStyle(
                    Color.FromRgb(0, 90, 158),
                    Color.FromRgb(0, 108, 190),
                    Color.FromRgb(0, 72, 126),
                    fg,
                    6,
                    new Thickness(7, 1, 7, 1));
            var btn = new Button {
                Style = style,
                Height = height,
                FontWeight = FontWeights.SemiBold
            };
            if (!string.IsNullOrEmpty(iconData)) {
                btn.Content = CreateIconTextContent(iconData, text, Theme.Brush(fg), 10.5, 4, false);
            } else {
                btn.Content = text;
            }
            return btn;
        }

        public static Border CreateBadge(string text, Color bg, Color fg, double fontSize = 11, Thickness? padding = null, Color? border = null) {
            return CreateStatusBadge(text, bg, fg, null, fontSize, padding, border);
        }

        public static Border CreateStatusBadge(string text, Color bg, Color fg, Color? dotColor, double fontSize = 11, Thickness? padding = null, Color? border = null) {
            var b = new Border {
                Background = Theme.Brush(bg),
                CornerRadius = new CornerRadius(5),
                Padding = padding.HasValue ? padding.Value : new Thickness(8, 3, 8, 3),
                VerticalAlignment = VerticalAlignment.Center
            };
            if (border.HasValue) {
                b.BorderBrush = Theme.Brush(border.Value);
                b.BorderThickness = new Thickness(1);
            } else {
                b.BorderBrush = Theme.Brush(Color.FromArgb(45, fg.R, fg.G, fg.B));
                b.BorderThickness = new Thickness(1);
            }

            if (dotColor.HasValue) {
                var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var dot = new System.Windows.Shapes.Ellipse {
                    Width = 6,
                    Height = 6,
                    Fill = Theme.Brush(dotColor.Value),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 6, 0)
                };
                row.Children.Add(dot);
                row.Children.Add(new TextBlock {
                    Text = text,
                    FontSize = fontSize,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Theme.Brush(fg),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                b.Child = row;
            } else {
                b.Child = new TextBlock {
                    Text = text,
                    FontSize = fontSize,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Theme.Brush(fg),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
            }
            return b;
        }

        public static void UpdateStatusBadge(Border badge, Color bg, Color fg, Color? dotColor, string text) {
            if (badge == null) return;
            badge.Background = Theme.Brush(bg);
            badge.BorderBrush = Theme.Brush(Color.FromArgb(55, fg.R, fg.G, fg.B));

            var sp = badge.Child as StackPanel;
            if (sp != null && sp.Children.Count >= 2) {
                var dot = sp.Children[0] as System.Windows.Shapes.Ellipse;
                var tb = sp.Children[1] as TextBlock;
                if (dot != null && dotColor.HasValue) dot.Fill = Theme.Brush(dotColor.Value);
                if (tb != null) {
                    tb.Text = text;
                    tb.Foreground = Theme.Brush(fg);
                }
            } else if (badge.Child is TextBlock) {
                var tb = (TextBlock)badge.Child;
                tb.Text = text;
                tb.Foreground = Theme.Brush(fg);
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
                Background = Theme.Brush(Theme.Divider),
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
            segment.SetValue(Border.PaddingProperty, new Thickness(6, 2, 6, 2));

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            segment.AppendChild(presenter);

            template.VisualTree = segment;

            var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Brush(Theme.NeutralHover), "PART_Segment"));
            template.Triggers.Add(hoverTrigger);

            var marcado = new Trigger { Property = RadioButton.IsCheckedProperty, Value = true };
            if (Theme.EnterpriseRemoteMode) {
                marcado.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Brush(Theme.Accent), "PART_Segment"));
                marcado.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.Brush(Theme.Accent), "PART_Segment"));
                marcado.Setters.Add(new Setter(Control.ForegroundProperty, Theme.AccentTextBrush));
            } else if (Theme.IsDark) {
                marcado.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Brush(Color.FromArgb(46, 19, 102, 162)), "PART_Segment"));
                marcado.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.Brush(Color.FromArgb(128, 40, 130, 200)), "PART_Segment"));
                marcado.Setters.Add(new Setter(Control.ForegroundProperty, Theme.Brush(Color.FromRgb(224, 242, 254))));
            } else {
                marcado.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Brush(Theme.Accent), "PART_Segment"));
                marcado.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.Brush(Theme.Accent), "PART_Segment"));
                marcado.Setters.Add(new Setter(Control.ForegroundProperty, Theme.AccentTextBrush));
            }
            marcado.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            template.Triggers.Add(marcado);

            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5));
            template.Triggers.Add(disabled);

            var style = new Style(typeof(RadioButton));
            style.Setters.Add(new Setter(RadioButton.TemplateProperty, template));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Theme.Brush(Theme.TextSecondary)));
            style.Setters.Add(new Setter(Control.FontSizeProperty, Theme.EnterpriseRemoteMode ? 11.0 : 10.0));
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
            presenter.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            stack.AppendChild(presenter);

            template.VisualTree = stack;

            var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.AccentBrush, "PART_Box"));
            template.Triggers.Add(hoverTrigger);

            var checkedTrigger = new Trigger { Property = CheckBox.IsCheckedProperty, Value = true };
            checkedTrigger.Setters.Add(new Setter(Border.BackgroundProperty, Theme.AccentBrush, "PART_Box"));
            checkedTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.AccentBrush, "PART_Box"));
            checkedTrigger.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "PART_Tick"));
            template.Triggers.Add(checkedTrigger);

            var disabledTrigger = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5));
            template.Triggers.Add(disabledTrigger);

            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            style.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, CreateFocusVisualStyle(4)));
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

            if (Theme.EnterpriseRemoteMode) {
                var dock = new FrameworkElementFactory(typeof(DockPanel));
                var selBar = new FrameworkElementFactory(typeof(Border), "PART_SelBar");
                selBar.SetValue(FrameworkElement.WidthProperty, 3.0);
                selBar.SetValue(Border.CornerRadiusProperty, new CornerRadius(1.5));
                selBar.SetValue(Border.BackgroundProperty, Brushes.Transparent);
                selBar.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 1, 6, 1));
                selBar.SetValue(DockPanel.DockProperty, Dock.Left);
                dock.AppendChild(selBar);

                var cp = new FrameworkElementFactory(typeof(ContentPresenter));
                cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
                cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
                dock.AppendChild(cp);

                bd.AppendChild(dock);
            } else {
                var cp = new FrameworkElementFactory(typeof(ContentPresenter));
                cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
                cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
                bd.AppendChild(cp);
            }

            template.VisualTree = bd;

            var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            if (Theme.EnterpriseRemoteMode) {
                hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Brush(Theme.RowHover), "bd"));
                hoverTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.BorderBrush, "bd"));
            } else if (Theme.IsDark) {
                hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Brush(Color.FromArgb(13, 230, 235, 240)), "bd"));
                hoverTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.Brush(Color.FromArgb(82, 215, 224, 232)), "bd"));
            } else {
                hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Brush(Theme.RowHover), "bd"));
            }
            template.Triggers.Add(hoverTrigger);

            var selTrigger = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
            if (Theme.EnterpriseRemoteMode) {
                selTrigger.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Brush(Theme.RowSelected), "bd"));
                selTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.Brush(Theme.IsDark ? Color.FromRgb(74, 78, 84) : Color.FromRgb(186, 192, 200)), "bd"));
                selTrigger.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Brush(Theme.IsDark ? Color.FromRgb(118, 124, 134) : Color.FromRgb(128, 136, 146)), "PART_SelBar"));
            } else if (Theme.IsDark) {
                selTrigger.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Brush(Color.FromArgb(14, 230, 235, 240)), "bd"));
                selTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.Brush(Color.FromArgb(56, 215, 224, 232)), "bd"));
            } else {
                selTrigger.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Brush(Theme.RowSelected), "bd"));
                selTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.AccentBrush, "bd"));
            }
            template.Triggers.Add(selTrigger);

            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        private static readonly object _appIconLock = new object();
        private static ImageSource _cachedAppIcon;
        private static bool _appIconLoaded;

        public static ImageSource GetAppIcon() {
            lock (_appIconLock) {
                if (_appIconLoaded) return _cachedAppIcon;
                _appIconLoaded = true;

                try {
                    using (var proc = System.Diagnostics.Process.GetCurrentProcess()) {
                        string exePath = proc.MainModule != null ? proc.MainModule.FileName : null;
                        if (!string.IsNullOrEmpty(exePath)) {
                            using (var ico = System.Drawing.Icon.ExtractAssociatedIcon(exePath)) {
                                if (ico != null) {
                                    var src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                                        ico.Handle,
                                        Int32Rect.Empty,
                                        System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                                    if (src.CanFreeze) src.Freeze();
                                    _cachedAppIcon = src;
                                    return _cachedAppIcon;
                                }
                            }
                        }
                    }
                } catch { }

                string[] iconCandidates = new string[] { "vks.ico", "icone.ico" };
                for (int i = 0; i < iconCandidates.Length; i++) {
                    try {
                        string file = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, iconCandidates[i]);
                        if (System.IO.File.Exists(file)) {
                            var bmp = new System.Windows.Media.Imaging.BitmapImage();
                            bmp.BeginInit();
                            bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                            bmp.UriSource = new Uri(file, UriKind.Absolute);
                            bmp.EndInit();
                            if (bmp.CanFreeze) bmp.Freeze();
                            _cachedAppIcon = bmp;
                            return _cachedAppIcon;
                        }
                    } catch { }
                }

                return null;
            }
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

        public static MessageBoxResult ShowThemedMessage(
            Window owner,
            string message,
            string title,
            MessageBoxButton buttons = MessageBoxButton.OK,
            MessageBoxImage icon = MessageBoxImage.Information)
        {
            MessageBoxResult result = buttons == MessageBoxButton.YesNo ? MessageBoxResult.No : MessageBoxResult.OK;

            bool hasVisibleOwner = owner != null && owner.IsLoaded && owner.IsVisible;
            var dlg = new Window {
                Title = string.IsNullOrEmpty(title) ? AppInfo.AppTitle : title,
                Width = 430,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = hasVisibleOwner ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Background = Theme.WindowBg,
                Foreground = Theme.TextPrimary,
                Icon = GetAppIcon(),
                ShowInTaskbar = !hasVisibleOwner,
                Topmost = !hasVisibleOwner
            };
            if (hasVisibleOwner) {
                dlg.Owner = owner;
            }
            ApplyNotionWindowDefaults(dlg);

            string iconData = IconCheck;
            Color iconColor = Theme.Success;
            if (icon == MessageBoxImage.Error) {
                iconData = IconAlert;
                iconColor = Theme.Danger;
            } else if (icon == MessageBoxImage.Warning) {
                iconData = IconAlert;
                iconColor = Theme.Warning;
            } else if (icon == MessageBoxImage.Question) {
                iconData = IconLink;
                iconColor = Theme.Accent;
            }

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var bodyGrid = new Grid { Margin = new Thickness(20, 18, 20, 18) };
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var iconCircle = new Border {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(17),
                Background = Theme.Brush(Color.FromArgb(32, iconColor.R, iconColor.G, iconColor.B)),
                BorderBrush = Theme.Brush(Color.FromArgb(95, iconColor.R, iconColor.G, iconColor.B)),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Top
            };
            iconCircle.Child = CreateVectorIcon(iconData, Theme.Brush(iconColor), 16, 1.85, false);
            Grid.SetColumn(iconCircle, 0);
            bodyGrid.Children.Add(iconCircle);

            var txtMsg = new TextBlock {
                Text = message ?? string.Empty,
                FontSize = 12.5,
                Foreground = Theme.TextPrimary,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 19,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(txtMsg, 2);
            bodyGrid.Children.Add(txtMsg);

            Grid.SetRow(bodyGrid, 0);
            root.Children.Add(bodyGrid);

            var footer = new Border {
                Background = Theme.CardBg,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(16, 10, 16, 10)
            };
            var btnPanel = new StackPanel {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            if (buttons == MessageBoxButton.YesNo) {
                var btnNo = CreateGhostButton("Não", 30);
                btnNo.MinWidth = 76;
                btnNo.Margin = new Thickness(0, 0, 8, 0);
                btnNo.IsCancel = true;
                btnNo.Click += (s, e) => { result = MessageBoxResult.No; dlg.Close(); };
                btnPanel.Children.Add(btnNo);

                bool isDestructive = icon == MessageBoxImage.Warning || icon == MessageBoxImage.Error;
                var btnYes = isDestructive ? CreateDangerButton("Sim", 30) : CreatePrimaryButton("Sim", 30);
                btnYes.MinWidth = 76;
                btnYes.IsDefault = true;
                btnYes.Click += (s, e) => { result = MessageBoxResult.Yes; dlg.Close(); };
                btnPanel.Children.Add(btnYes);
            } else {
                var btnOk = CreatePrimaryButton("OK", 30);
                btnOk.MinWidth = 84;
                btnOk.IsDefault = true;
                btnOk.IsCancel = true;
                btnOk.Click += (s, e) => { result = MessageBoxResult.OK; dlg.Close(); };
                btnPanel.Children.Add(btnOk);
            }

            footer.Child = btnPanel;
            Grid.SetRow(footer, 1);
            root.Children.Add(footer);

            ApplyNotionChrome(dlg, dlg.Title, root, false, false);
            dlg.ShowDialog();
            return result;
        }

        public static void ApplyNotionChrome(
            Window window,
            string title,
            FrameworkElement content,
            bool canResize = false,
            bool showMinMax = false)
        {
            if (window == null) return;
            window.WindowStyle = WindowStyle.None;
            window.ResizeMode = canResize ? ResizeMode.CanResize : ResizeMode.NoResize;
            window.AllowsTransparency = false;
            if (canResize) {
                AttachMinMaxInfoHook(window);
            }
            window.Background = Theme.WindowBg;
            window.Foreground = Theme.TextPrimary;
            window.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = CreateDarkScrollBarStyle();
            WindowChrome.SetWindowChrome(window, new WindowChrome {
                CaptionHeight = 32,
                ResizeBorderThickness = new Thickness(canResize ? 6 : 0),
                GlassFrameThickness = new Thickness(0),
                CornerRadius = new CornerRadius(8),
                UseAeroCaptionButtons = false
            });

            var outer = new Border {
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                Background = Theme.WindowBg
            };

            var shell = new Grid();
            shell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var titleBar = new Border {
                Height = 32,
                Background = Theme.WindowBg,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(12, 0, 0, 0)
            };

            var dock = new DockPanel { LastChildFill = true };
            var captionStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Stretch };
            WindowChrome.SetIsHitTestVisibleInChrome(captionStack, true);
            DockPanel.SetDock(captionStack, Dock.Right);

            if (showMinMax) {
                var btnMin = CreateChromeCaptionButton(CaptionKind.Minimize, false, () => window.WindowState = WindowState.Minimized);
                btnMin.ToolTip = "Minimizar";
                captionStack.Children.Add(btnMin);

                if (canResize) {
                    var btnMax = CreateChromeCaptionButton(
                        window.WindowState == WindowState.Maximized ? CaptionKind.Restore : CaptionKind.Maximize,
                        false,
                        () => {
                            window.WindowState = (window.WindowState == WindowState.Maximized) ? WindowState.Normal : WindowState.Maximized;
                        });
                    btnMax.ToolTip = "Maximizar / Restaurar";
                    window.StateChanged += (s, e) => {
                        UpdateChromeCaptionIcon(
                            btnMax,
                            window.WindowState == WindowState.Maximized ? CaptionKind.Restore : CaptionKind.Maximize);
                    };
                    captionStack.Children.Add(btnMax);
                }
            }

            var btnClose = CreateChromeCaptionButton(CaptionKind.Close, true, () => window.Close());
            btnClose.ToolTip = "Fechar";
            captionStack.Children.Add(btnClose);
            dock.Children.Add(captionStack);

            dock.Children.Add(new TextBlock {
                Text = string.IsNullOrEmpty(title) ? AppInfo.AppTitle : title,
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = Theme.TextSecondaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            titleBar.Child = dock;
            Grid.SetRow(titleBar, 0);
            shell.Children.Add(titleBar);

            Grid.SetRow(content, 1);
            shell.Children.Add(content);

            outer.Child = shell;
            window.Content = outer;
            window.Opacity = 1;
        }

        public enum CaptionKind {
            Minimize,
            Maximize,
            Restore,
            Close
        }

        private static string GetCaptionPathData(CaptionKind kind) {
            switch (kind) {
                case CaptionKind.Minimize: return "M 1,6 H 11";
                case CaptionKind.Maximize: return "M 1.5,1.5 H 10.5 V 10.5 H 1.5 Z";
                case CaptionKind.Restore: return "M 3.5,1.5 H 10.5 V 8.5 M 1.5,3.5 H 8.5 V 10.5 H 1.5 Z";
                default: return "M 1.5,1.5 L 10.5,10.5 M 10.5,1.5 L 1.5,10.5";
            }
        }

        private static UIElement CreateCaptionVector(CaptionKind kind, Brush stroke) {
            var canvas = new Canvas { Width = 12, Height = 12 };
            var path = new System.Windows.Shapes.Path {
                Data = Geometry.Parse(GetCaptionPathData(kind)),
                Stroke = stroke,
                StrokeThickness = 1.15,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                SnapsToDevicePixels = true
            };
            canvas.Children.Add(path);
            return canvas;
        }

        public static void UpdateChromeCaptionIcon(Button btn, CaptionKind kind) {
            if (btn == null) return;
            var c = btn.Content as Canvas;
            if (c != null && c.Children.Count > 0) {
                var p = c.Children[0] as System.Windows.Shapes.Path;
                if (p != null) {
                    p.Data = Geometry.Parse(GetCaptionPathData(kind));
                }
            }
        }

        public static Button CreateChromeCaptionButton(CaptionKind kind, bool isClose, Action onClick)
        {
            var hoverBrush = isClose ? Theme.DangerBrush : Theme.Brush(Theme.NeutralHover);
            var btn = new Button {
                Content = CreateCaptionVector(kind, Theme.TextSecondaryBrush),
                Width = 46,
                Height = 32,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Focusable = false,
                Cursor = Cursors.Hand
            };
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            btn.Template = tpl;
            btn.MouseEnter += (s, e) => {
                btn.Background = hoverBrush;
                var c = btn.Content as Canvas;
                if (c != null && c.Children.Count > 0) {
                    var p = c.Children[0] as System.Windows.Shapes.Path;
                    if (p != null) p.Stroke = isClose ? Brushes.White : Theme.TextPrimary;
                }
            };
            btn.MouseLeave += (s, e) => {
                btn.Background = Brushes.Transparent;
                var c = btn.Content as Canvas;
                if (c != null && c.Children.Count > 0) {
                    var p = c.Children[0] as System.Windows.Shapes.Path;
                    if (p != null) p.Stroke = Theme.TextSecondaryBrush;
                }
            };
            btn.Click += (s, e) => onClick();
            return btn;
        }

        private static string ColorToHex(Color c) {
            return string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", c.A, c.R, c.G, c.B);
        }

        private static ControlTemplate BuildScrollBarTemplate(bool horizontal, string normalHex, string hoverHex, string dragHex) {
            string decCmd = horizontal ? "ScrollBar.PageLeftCommand" : "ScrollBar.PageUpCommand";
            string incCmd = horizontal ? "ScrollBar.PageRightCommand" : "ScrollBar.PageDownCommand";
            string dirRev = horizontal ? "False" : "True";
            string thumbMargin = horizontal ? "2,1,2,1" : "1,2,1,2";

            string xaml =
                "<ControlTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
                "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" " +
                "TargetType=\"{x:Type ScrollBar}\">" +
                "<Grid Background=\"Transparent\" SnapsToDevicePixels=\"True\">" +
                "<Track x:Name=\"PART_Track\" IsDirectionReversed=\"" + dirRev + "\">" +
                "<Track.DecreaseRepeatButton>" +
                "<RepeatButton Command=\"" + decCmd + "\" Focusable=\"False\" IsTabStop=\"False\">" +
                "<RepeatButton.Template><ControlTemplate TargetType=\"{x:Type RepeatButton}\"><Border Background=\"Transparent\"/></ControlTemplate></RepeatButton.Template>" +
                "</RepeatButton>" +
                "</Track.DecreaseRepeatButton>" +
                "<Track.Thumb>" +
                "<Thumb Focusable=\"False\" IsTabStop=\"False\">" +
                "<Thumb.Template>" +
                "<ControlTemplate TargetType=\"{x:Type Thumb}\">" +
                "<Border x:Name=\"ThumbBorder\" CornerRadius=\"4\" Margin=\"" + thumbMargin + "\" Background=\"" + normalHex + "\"/>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property=\"IsMouseOver\" Value=\"True\"><Setter TargetName=\"ThumbBorder\" Property=\"Background\" Value=\"" + hoverHex + "\"/></Trigger>" +
                "<Trigger Property=\"IsDragging\" Value=\"True\"><Setter TargetName=\"ThumbBorder\" Property=\"Background\" Value=\"" + dragHex + "\"/></Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>" +
                "</Thumb.Template>" +
                "</Thumb>" +
                "</Track.Thumb>" +
                "<Track.IncreaseRepeatButton>" +
                "<RepeatButton Command=\"" + incCmd + "\" Focusable=\"False\" IsTabStop=\"False\">" +
                "<RepeatButton.Template><ControlTemplate TargetType=\"{x:Type RepeatButton}\"><Border Background=\"Transparent\"/></ControlTemplate></RepeatButton.Template>" +
                "</RepeatButton>" +
                "</Track.IncreaseRepeatButton>" +
                "</Track>" +
                "</Grid>" +
                "</ControlTemplate>";

            return (ControlTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
        }

        public static Style CreateDarkScrollBarStyle() {
            string normalHex = ColorToHex(Theme.NeutralBorder);
            string hoverHex = ColorToHex(Theme.TextMuted);
            string dragHex = ColorToHex(Theme.Accent);

            var style = new Style(typeof(System.Windows.Controls.Primitives.ScrollBar));
            style.Setters.Add(new Setter(FrameworkElement.OverridesDefaultStyleProperty, true));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(FrameworkElement.WidthProperty, 8.0));
            style.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 8.0));
            style.Setters.Add(new Setter(Control.TemplateProperty, BuildScrollBarTemplate(false, normalHex, hoverHex, dragHex)));

            var horizTrigger = new Trigger { Property = System.Windows.Controls.Primitives.ScrollBar.OrientationProperty, Value = Orientation.Horizontal };
            horizTrigger.Setters.Add(new Setter(FrameworkElement.WidthProperty, double.NaN));
            horizTrigger.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 0.0));
            horizTrigger.Setters.Add(new Setter(FrameworkElement.HeightProperty, 8.0));
            horizTrigger.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 8.0));
            horizTrigger.Setters.Add(new Setter(Control.TemplateProperty, BuildScrollBarTemplate(true, normalHex, hoverHex, dragHex)));
            style.Triggers.Add(horizTrigger);

            return style;
        }

        public static void AttachMinMaxInfoHook(Window window) {
            if (window == null) return;
            window.SourceInitialized += (s, e) => {
                var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                var source = System.Windows.Interop.HwndSource.FromHwnd(handle);
                if (source != null) {
                    source.AddHook((IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) => {
                        const int WM_GETMINMAXINFO = 0x0024;
                        if (msg == WM_GETMINMAXINFO) {
                            HandleChromeMinMaxInfo(window, hwnd, lParam);
                            handled = true;
                        }
                        return IntPtr.Zero;
                    });
                }
            };
        }

        private static void HandleChromeMinMaxInfo(Window window, IntPtr hwnd, IntPtr lParam) {
            var mmi = (CHROME_MINMAXINFO)Marshal.PtrToStructure(lParam, typeof(CHROME_MINMAXINFO));
            const int MONITOR_DEFAULTTONEAREST = 0x00000002;
            IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            if (monitor != IntPtr.Zero) {
                var monitorInfo = new CHROME_MONITORINFO();
                monitorInfo.cbSize = Marshal.SizeOf(typeof(CHROME_MONITORINFO));
                if (GetMonitorInfo(monitor, ref monitorInfo)) {
                    CHROME_RECT rcWorkArea = monitorInfo.rcWork;
                    CHROME_RECT rcMonitorArea = monitorInfo.rcMonitor;
                    mmi.ptMaxPosition.x = Math.Abs(rcWorkArea.left - rcMonitorArea.left);
                    mmi.ptMaxPosition.y = Math.Abs(rcWorkArea.top - rcMonitorArea.top);
                    mmi.ptMaxSize.x = Math.Abs(rcWorkArea.right - rcWorkArea.left);
                    mmi.ptMaxSize.y = Math.Abs(rcWorkArea.bottom - rcWorkArea.top);
                }
            }
            double scaleX = 1.0;
            double scaleY = 1.0;
            var pSource = PresentationSource.FromVisual(window);
            if (pSource != null && pSource.CompositionTarget != null) {
                scaleX = pSource.CompositionTarget.TransformToDevice.M11;
                scaleY = pSource.CompositionTarget.TransformToDevice.M22;
            }
            int minW = (int)Math.Ceiling(window.MinWidth * scaleX);
            int minH = (int)Math.Ceiling(window.MinHeight * scaleY);
            if (minW > 0) mmi.ptMinTrackSize.x = Math.Max(mmi.ptMinTrackSize.x, minW);
            if (minH > 0) mmi.ptMinTrackSize.y = Math.Max(mmi.ptMinTrackSize.y, minH);
            Marshal.StructureToPtr(mmi, lParam, true);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CHROME_POINT { public int x; public int y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct CHROME_MINMAXINFO {
            public CHROME_POINT ptReserved;
            public CHROME_POINT ptMaxSize;
            public CHROME_POINT ptMaxPosition;
            public CHROME_POINT ptMinTrackSize;
            public CHROME_POINT ptMaxTrackSize;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct CHROME_MONITORINFO {
            public int cbSize;
            public CHROME_RECT rcMonitor;
            public CHROME_RECT rcWork;
            public int dwFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CHROME_RECT { public int left; public int top; public int right; public int bottom; }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref CHROME_MONITORINFO lpmi);
    }

    /// <summary>
    /// Componente compacto de rodapé exibido ao lado da versão:
    /// "• Atualização v1.1.1 pronta [Reiniciar e atualizar] [O que há de novo]"
    /// </summary>
    public sealed class UpdateFooterBadge {
        public StackPanel Root { get; private set; }
        private readonly TextBlock _lblStatus;
        private readonly Button _btnRestart;
        private readonly Button _btnNotes;

        public UpdateFooterBadge(Action onRestartClick, Action onNotesClick) {
            Root = new StackPanel {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0),
                Visibility = Visibility.Collapsed
            };

            Root.Children.Add(new TextBlock {
                Text = "•",
                FontSize = 11,
                Foreground = Theme.TextMutedBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            });

            _lblStatus = new TextBlock {
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.AccentLabelBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            Root.Children.Add(_lblStatus);

            _btnRestart = UiStyles.CreatePrimaryButton("Reiniciar e atualizar", 20, UiStyles.IconRefresh);
            _btnRestart.FontSize = 10;
            _btnRestart.Padding = new Thickness(7, 0, 7, 0);
            _btnRestart.Margin = new Thickness(0, 0, 6, 0);
            _btnRestart.VerticalAlignment = VerticalAlignment.Center;
            _btnRestart.ToolTip = "Aplicar a atualização já baixada e reiniciar automaticamente";
            _btnRestart.Click += (s, e) => { if (onRestartClick != null) onRestartClick(); };
            Root.Children.Add(_btnRestart);

            _btnNotes = new Button {
                Content = "O que há de novo",
                FontSize = 10.5,
                FontWeight = FontWeights.Medium,
                Foreground = Theme.AccentLabelBrush,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(2, 1, 2, 1),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Ver as novidades desta nova versão"
            };
            _btnNotes.Click += (s, e) => { if (onNotesClick != null) onNotesClick(); };
            Root.Children.Add(_btnNotes);
        }

        public void Apply(UpdateManager manager) {
            if (manager == null) {
                Root.Visibility = Visibility.Collapsed;
                return;
            }

            if (manager.State == UpdateState.Checking) {
                _lblStatus.Text = "Verificando atualizações...";
                _lblStatus.Foreground = Theme.TextMutedBrush;
                _btnRestart.Visibility = Visibility.Collapsed;
                _btnNotes.Visibility = Visibility.Collapsed;
                Root.Visibility = Visibility.Visible;
            } else if (manager.State == UpdateState.Downloading && manager.LatestRelease != null) {
                _lblStatus.Text = "Baixando v" + AppInfo.FormatShortVersion(manager.LatestRelease.Version) + "...";
                _lblStatus.Foreground = Theme.TextSecondaryBrush;
                _btnRestart.Visibility = Visibility.Collapsed;
                _btnNotes.Visibility = Visibility.Visible;
                Root.Visibility = Visibility.Visible;
            } else if (manager.IsUpdateReady) {
                _lblStatus.Text = "Atualização v" + AppInfo.FormatShortVersion(manager.LatestRelease.Version) + " pronta";
                _lblStatus.Foreground = Theme.SuccessBrush;
                _btnRestart.Visibility = Visibility.Visible;
                _btnNotes.Visibility = Visibility.Visible;
                Root.Visibility = Visibility.Visible;
            } else {
                Root.Visibility = Visibility.Collapsed;
            }
        }
    }
}
