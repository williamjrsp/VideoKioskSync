using System;
using System.Windows;
using System.Windows.Media;

namespace VideoKioskSync {
    public enum ThemeKind {
        Dark = 0,
        Light = 1
    }

    public static class Theme {
        public static ThemeKind Current = ThemeKind.Dark;

        public static Color Background;
        public static Color BackgroundBottom;
        public static Color Panel;
        public static Color PanelBottom;
        public static Color PanelAlt;
        public static Color HeroPanel;
        public static Color HeroPanelBottom;
        public static Color HeroBorder;
        public static Color HeroBorderBottom;
        public static Color Border;
        public static Color Divider;
        public static Color Text;
        public static Color TextSecondary;
        public static Color TextMuted;
        public static Color Neutral;
        public static Color NeutralHover;
        public static Color NeutralPressed;
        public static Color NeutralBorder;
        public static Color Accent;
        public static Color AccentHover;
        public static Color AccentPressed;
        public static Color AccentText;
        public static Color AccentGradientBottom;
        public static Color Danger;
        public static Color DangerHover;
        public static Color DangerPressed;
        public static Color DangerTint;
        public static Color Success;
        public static Color SuccessHover;
        public static Color SuccessPressed;
        public static Color SuccessTint;
        public static Color Warning;
        public static Color WarningTint;
        public static Color Info;
        public static Color Blue;
        public static Color BlueHover;
        public static Color BluePressed;
        public static Color BlueGradientBottom;
        public static Color InputBackground;
        public static Color InputBorder;
        public static Color TooltipBackground;
        public static Color TooltipBorder;
        public static Color RowHover;
        public static Color RowSelected;

        // Dynamic Brushes
        public static Brush WindowBg { get { return WindowGradient; } }
        public static Brush CardBg { get { return CardGradient; } }
        public static Brush HeroCardBg { get { return HeroCardGradient; } }
        public static Brush HeroBorderBrush { get { return HeroBorderGradient; } }
        public static SolidColorBrush BorderBrush { get { return Brush(Border); } }
        public static SolidColorBrush NeutralBorderBrush { get { return Brush(NeutralBorder); } }
        public static SolidColorBrush TextPrimary { get { return Brush(Text); } }
        public static SolidColorBrush TextSecondaryBrush { get { return Brush(TextSecondary); } }
        public static SolidColorBrush TextMutedBrush { get { return Brush(TextMuted); } }
        public static SolidColorBrush InputBg { get { return Brush(InputBackground); } }
        public static SolidColorBrush InputBorderBrush { get { return Brush(InputBorder); } }
        public static SolidColorBrush PanelAltBrush { get { return Brush(PanelAlt); } }
        public static SolidColorBrush AccentBrush { get { return Brush(Accent); } }
        public static SolidColorBrush AccentTextBrush { get { return Brush(AccentText); } }
        public static SolidColorBrush DangerBrush { get { return Brush(Danger); } }
        public static SolidColorBrush SuccessBrush { get { return Brush(Success); } }
        public static SolidColorBrush WarningBrush { get { return Brush(Warning); } }
        public static SolidColorBrush BlueBrush { get { return Brush(Blue); } }
        public static SolidColorBrush NeutralBrush() { return Brush(Neutral); }

        // Flat / Subtle Notion Surfaces
        public static LinearGradientBrush WindowGradient {
            get {
                return new LinearGradientBrush(Background, BackgroundBottom, new Point(0, 0), new Point(0, 1));
            }
        }

        public static LinearGradientBrush CardGradient {
            get {
                return new LinearGradientBrush(Panel, PanelBottom, new Point(0, 0), new Point(0, 1));
            }
        }

        public static LinearGradientBrush HeroCardGradient {
            get {
                return new LinearGradientBrush(HeroPanel, HeroPanelBottom, new Point(0, 0), new Point(0, 1));
            }
        }

        public static LinearGradientBrush HeroBorderGradient {
            get {
                return new LinearGradientBrush(HeroBorder, HeroBorderBottom, new Point(0, 0), new Point(1, 1));
            }
        }

        public static LinearGradientBrush PrimaryButtonGradient {
            get {
                return new LinearGradientBrush(Success, Success, new Point(0, 0), new Point(0, 1));
            }
        }

        public static LinearGradientBrush PrimaryButtonHoverGradient {
            get {
                return new LinearGradientBrush(SuccessHover, SuccessHover, new Point(0, 0), new Point(0, 1));
            }
        }

        public static LinearGradientBrush BlueButtonGradient {
            get {
                return new LinearGradientBrush(Accent, Accent, new Point(0, 0), new Point(0, 1));
            }
        }

        public static LinearGradientBrush BlueButtonHoverGradient {
            get {
                return new LinearGradientBrush(AccentHover, AccentHover, new Point(0, 0), new Point(0, 1));
            }
        }

        public static LinearGradientBrush DangerButtonGradient {
            get {
                Color solid = IsDark ? Color.FromRgb(185, 45, 45) : Color.FromRgb(201, 56, 56);
                return new LinearGradientBrush(solid, solid, new Point(0, 0), new Point(0, 1));
            }
        }

        public static bool IsDark {
            get { return Current == ThemeKind.Dark; }
            set {
                if (value != IsDark) {
                    Apply(value ? ThemeKind.Dark : ThemeKind.Light);
                }
            }
        }

        static Theme() {
            Apply(ThemeKind.Dark);
        }

        public static Color WarningColor() {
            return Warning;
        }

        public static void Apply(ThemeKind kind) {
            Current = kind;

            if (kind == ThemeKind.Light) {
                // Notion Document Light Palette
                Background = Color.FromRgb(249, 248, 246);          // Subtle Warm Paper Canvas
                BackgroundBottom = Color.FromRgb(247, 246, 243);
                Panel = Color.FromRgb(255, 255, 255);               // #FFFFFF Card
                PanelBottom = Color.FromRgb(255, 255, 255);
                PanelAlt = Color.FromRgb(247, 246, 243);            // #F7F6F3
                HeroPanel = Color.FromRgb(255, 255, 255);
                HeroPanelBottom = Color.FromRgb(252, 251, 249);
                HeroBorder = Color.FromRgb(212, 209, 203);          // #D4D1CB Strong Stroke
                HeroBorderBottom = Color.FromRgb(212, 209, 203);
                Border = Color.FromRgb(233, 231, 226);              // #E9E7E2 Hairline Stroke
                Divider = Color.FromRgb(233, 231, 226);
                Text = Color.FromRgb(55, 53, 47);                   // #37352F Primary Text
                TextSecondary = Color.FromRgb(107, 103, 96);        // #6B6760 Secondary Text
                TextMuted = Color.FromRgb(155, 151, 142);           // #9B978E Tertiary Text
                Neutral = Color.FromRgb(247, 246, 243);             // #F7F6F3 Hover/Subtle Fill
                NeutralHover = Color.FromRgb(238, 238, 234);        // #EEEEEA Pressed/Hover
                NeutralPressed = Color.FromRgb(227, 226, 221);
                NeutralBorder = Color.FromRgb(212, 209, 203);       // #D4D1CB
                Accent = Color.FromRgb(46, 170, 220);               // #2EAADC Notion Accent
                AccentGradientBottom = Color.FromRgb(46, 170, 220);
                AccentHover = Color.FromRgb(37, 150, 196);
                AccentPressed = Color.FromRgb(29, 127, 168);
                AccentText = Colors.White;                          // #FFFFFF
                Danger = Color.FromRgb(201, 56, 56);                // High-contrast Notion Red
                DangerHover = Color.FromRgb(176, 46, 46);
                DangerPressed = Color.FromRgb(148, 36, 36);
                DangerTint = Color.FromArgb(24, 224, 62, 62);
                Success = Color.FromRgb(15, 123, 108);              // #0F7B6C Notion Green (WCAG AA+ >=5.2:1 w/ white)
                SuccessHover = Color.FromRgb(12, 102, 89);
                SuccessPressed = Color.FromRgb(9, 82, 71);
                SuccessTint = Color.FromArgb(24, 15, 123, 108);
                Warning = Color.FromRgb(180, 83, 9);                // High-contrast Amber
                WarningTint = Color.FromArgb(28, 217, 115, 13);
                Info = Color.FromRgb(46, 170, 220);
                Blue = Color.FromRgb(46, 170, 220);
                BlueGradientBottom = Color.FromRgb(46, 170, 220);
                BlueHover = Color.FromRgb(37, 150, 196);
                BluePressed = Color.FromRgb(29, 127, 168);
                InputBackground = Color.FromRgb(255, 255, 255);
                InputBorder = Color.FromRgb(212, 209, 203);
                TooltipBackground = Color.FromRgb(255, 255, 255);
                TooltipBorder = Color.FromRgb(212, 209, 203);
                RowHover = Color.FromArgb(16, 55, 53, 47);          // Subtle 6% neutral hover
                RowSelected = Color.FromArgb(28, 46, 170, 220);
            } else {
                // Notion Document Dark Palette
                Background = Color.FromRgb(25, 25, 25);             // #191919
                BackgroundBottom = Color.FromRgb(25, 25, 25);
                Panel = Color.FromRgb(32, 32, 32);                  // #202020
                PanelBottom = Color.FromRgb(32, 32, 32);
                PanelAlt = Color.FromRgb(39, 39, 37);
                HeroPanel = Color.FromRgb(34, 34, 32);
                HeroPanelBottom = Color.FromRgb(34, 34, 32);
                HeroBorder = Color.FromRgb(74, 72, 68);             // #4A4844 Strong Stroke
                HeroBorderBottom = Color.FromRgb(74, 72, 68);
                Border = Color.FromRgb(51, 50, 47);                 // #33322F Hairline Stroke
                Divider = Color.FromRgb(47, 46, 43);
                Text = Color.FromRgb(230, 229, 225);                // #E6E5E1 Primary Text
                TextSecondary = Color.FromRgb(179, 177, 170);       // #B3B1AA Secondary Text
                TextMuted = Color.FromRgb(130, 127, 120);           // #827F78 Tertiary Text
                Neutral = Color.FromRgb(42, 42, 40);                // #2A2A28 Hover
                NeutralHover = Color.FromRgb(52, 51, 48);           // #343330 Pressed
                NeutralPressed = Color.FromRgb(62, 61, 57);
                NeutralBorder = Color.FromRgb(74, 72, 68);          // #4A4844
                Accent = Color.FromRgb(92, 196, 232);               // #5CC4E8 Notion Dark Accent
                AccentGradientBottom = Color.FromRgb(92, 196, 232);
                AccentHover = Color.FromRgb(116, 206, 235);
                AccentPressed = Color.FromRgb(67, 168, 204);
                AccentText = Color.FromRgb(16, 40, 51);             // #102833 Dark Accent Text (9.2:1)
                Danger = Color.FromRgb(235, 87, 87);                // #EB5757
                DangerHover = Color.FromRgb(215, 65, 65);
                DangerPressed = Color.FromRgb(185, 45, 45);
                DangerTint = Color.FromArgb(30, 235, 87, 87);
                Success = Color.FromRgb(45, 164, 142);              // Crisp Emerald on dark
                SuccessHover = Color.FromRgb(38, 145, 125);
                SuccessPressed = Color.FromRgb(28, 118, 101);
                SuccessTint = Color.FromArgb(30, 45, 164, 142);
                Warning = Color.FromRgb(242, 153, 74);              // #F2994A
                WarningTint = Color.FromArgb(30, 242, 153, 74);
                Info = Color.FromRgb(92, 196, 232);
                Blue = Color.FromRgb(92, 196, 232);
                BlueGradientBottom = Color.FromRgb(92, 196, 232);
                BlueHover = Color.FromRgb(116, 206, 235);
                BluePressed = Color.FromRgb(67, 168, 204);
                InputBackground = Color.FromRgb(25, 25, 25);        // #191919
                InputBorder = Color.FromRgb(64, 62, 58);
                TooltipBackground = Color.FromRgb(34, 34, 32);
                TooltipBorder = Color.FromRgb(74, 72, 68);
                RowHover = Color.FromArgb(18, 230, 229, 225);       // Subtle 6% neutral hover
                RowSelected = Color.FromArgb(34, 92, 196, 232);
            }
        }

        public static ThemeKind Toggle() {
            Apply(Current == ThemeKind.Dark ? ThemeKind.Light : ThemeKind.Dark);
            return Current;
        }

        public static void ToggleTheme() {
            Toggle();
        }

        public static SolidColorBrush Brush(Color color) {
            return new SolidColorBrush(color);
        }

        public static Color WithAlpha(Color color, byte alpha) {
            return Color.FromArgb(alpha, color.R, color.G, color.B);
        }
    }
}
