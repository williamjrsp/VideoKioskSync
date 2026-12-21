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
        public static bool EnterpriseRemoteMode = false;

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
        public static Color AccentLabel;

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
        public static SolidColorBrush AccentLabelBrush { get { return Brush(AccentLabel); } }
        public static SolidColorBrush AccentTextBrush { get { return Brush(AccentText); } }
        public static SolidColorBrush DangerBrush { get { return Brush(Danger); } }
        public static SolidColorBrush SuccessBrush { get { return Brush(Success); } }
        public static SolidColorBrush WarningBrush { get { return Brush(Warning); } }
        public static SolidColorBrush BlueBrush { get { return Brush(Blue); } }
        public static SolidColorBrush NeutralBrush() { return Brush(Neutral); }

        private static readonly object _brushCacheLock = new object();
        private static readonly System.Collections.Generic.Dictionary<Color, SolidColorBrush> _solidBrushCache =
            new System.Collections.Generic.Dictionary<Color, SolidColorBrush>();

        private static LinearGradientBrush _windowGradient;
        private static LinearGradientBrush _cardGradient;
        private static LinearGradientBrush _heroCardGradient;
        private static LinearGradientBrush _heroBorderGradient;
        private static LinearGradientBrush _primaryButtonGradient;
        private static LinearGradientBrush _primaryButtonHoverGradient;
        private static LinearGradientBrush _blueButtonGradient;
        private static LinearGradientBrush _blueButtonHoverGradient;
        private static LinearGradientBrush _dangerButtonGradient;

        // Flat / Subtle Notion Surfaces (frozen & cached per theme)
        public static LinearGradientBrush WindowGradient { get { return _windowGradient; } }
        public static LinearGradientBrush CardGradient { get { return _cardGradient; } }
        public static LinearGradientBrush HeroCardGradient { get { return _heroCardGradient; } }
        public static LinearGradientBrush HeroBorderGradient { get { return _heroBorderGradient; } }
        public static LinearGradientBrush PrimaryButtonGradient { get { return _primaryButtonGradient; } }
        public static LinearGradientBrush PrimaryButtonHoverGradient { get { return _primaryButtonHoverGradient; } }
        public static LinearGradientBrush BlueButtonGradient { get { return _blueButtonGradient; } }
        public static LinearGradientBrush BlueButtonHoverGradient { get { return _blueButtonHoverGradient; } }
        public static LinearGradientBrush DangerButtonGradient { get { return _dangerButtonGradient; } }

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

            if (EnterpriseRemoteMode) {
                ApplyEnterpriseRemote(kind);
                RebuildCachedGradients();
                return;
            }

            if (kind == ThemeKind.Light) {
                // Notion Document Light Palette (High Card Contrast)
                Background = Color.FromRgb(236, 234, 228);          // #ECEAE4 Warm Canvas
                BackgroundBottom = Color.FromRgb(231, 228, 221);    // #E7E4DD
                Panel = Color.FromRgb(255, 255, 255);               // #FFFFFF Card
                PanelBottom = Color.FromRgb(255, 255, 255);
                PanelAlt = Color.FromRgb(245, 243, 238);            // #F5F3EE
                HeroPanel = Color.FromRgb(255, 255, 255);
                HeroPanelBottom = Color.FromRgb(252, 251, 249);
                HeroBorder = Color.FromRgb(184, 179, 170);          // #B8B3AA Strong Stroke
                HeroBorderBottom = Color.FromRgb(184, 179, 170);
                Border = Color.FromRgb(206, 202, 194);              // #CECAC2 Crisp Hairline
                Divider = Color.FromRgb(212, 208, 200);
                Text = Color.FromRgb(55, 53, 47);                   // #37352F Primary Text
                TextSecondary = Color.FromRgb(107, 103, 96);        // #6B6760 Secondary Text
                TextMuted = Color.FromRgb(145, 141, 132);           // #918D84 Tertiary Text
                Neutral = Color.FromRgb(243, 241, 236);             // #F3F1EC Hover/Subtle Fill
                NeutralHover = Color.FromRgb(232, 230, 223);        // #E8E6DF Pressed/Hover
                NeutralPressed = Color.FromRgb(219, 217, 209);
                NeutralBorder = Color.FromRgb(194, 190, 181);       // #C2BEB5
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
                InputBackground = Color.FromRgb(247, 246, 243);
                InputBorder = Color.FromRgb(194, 190, 181);
                TooltipBackground = Color.FromRgb(255, 255, 255);
                TooltipBorder = Color.FromRgb(212, 209, 203);
                RowHover = Color.FromArgb(16, 55, 53, 47);          // Subtle 6% neutral hover
                RowSelected = Color.FromArgb(28, 46, 170, 220);
                AccentLabel = Accent;
            } else {
                // Grafite Neutro Refinado (High-Contrast Fluent Dark)
                Background = Color.FromRgb(22, 22, 22);             // #161616
                BackgroundBottom = Color.FromRgb(22, 22, 22);
                Panel = Color.FromRgb(32, 32, 32);                  // #202020
                PanelBottom = Color.FromRgb(32, 32, 32);
                PanelAlt = Color.FromRgb(43, 43, 43);               // #2B2B2B
                HeroPanel = Color.FromRgb(36, 36, 36);              // #242424
                HeroPanelBottom = Color.FromRgb(36, 36, 36);
                HeroBorder = Color.FromRgb(74, 74, 74);             // #4A4A4A Strong Stroke
                HeroBorderBottom = Color.FromRgb(74, 74, 74);
                Border = Color.FromRgb(56, 56, 56);                 // #383838 Hairline Stroke
                Divider = Color.FromRgb(50, 50, 50);
                Text = Color.FromRgb(245, 245, 245);                // #F5F5F5 Primary Text
                TextSecondary = Color.FromRgb(194, 194, 194);       // #C2C2C2 Secondary Text
                TextMuted = Color.FromRgb(154, 154, 154);           // #9A9A9A Tertiary Text (>=5.2:1 AA+)
                Neutral = Color.FromRgb(45, 45, 45);                // #2D2D2D
                NeutralHover = Color.FromRgb(58, 58, 58);           // #3A3A3A
                NeutralPressed = Color.FromRgb(71, 71, 71);         // #474747
                NeutralBorder = Color.FromRgb(68, 68, 68);          // #444444
                Accent = Color.FromRgb(24, 116, 184);               // #1874B8 Refined Steel Blue
                AccentGradientBottom = Color.FromRgb(20, 98, 156);  // #14629C
                AccentHover = Color.FromRgb(44, 134, 202);          // #2C86CA
                AccentPressed = Color.FromRgb(18, 86, 138);         // #12568A
                AccentText = Colors.White;                          // #FFFFFF
                Danger = Color.FromRgb(248, 113, 113);              // #F87171 High-Contrast Red
                DangerHover = Color.FromRgb(239, 68, 68);
                DangerPressed = Color.FromRgb(220, 38, 38);
                DangerTint = Color.FromArgb(38, 248, 113, 113);
                Success = Color.FromRgb(34, 197, 94);               // #22C55E Fluent Green
                SuccessHover = Color.FromRgb(22, 163, 74);
                SuccessPressed = Color.FromRgb(21, 128, 61);
                SuccessTint = Color.FromArgb(38, 34, 197, 94);
                Warning = Color.FromRgb(245, 158, 11);              // #F59E0B High-Contrast Amber
                WarningTint = Color.FromArgb(36, 245, 158, 11);
                Info = Color.FromRgb(24, 116, 184);
                Blue = Color.FromRgb(24, 116, 184);
                BlueGradientBottom = Color.FromRgb(20, 98, 156);
                BlueHover = Color.FromRgb(44, 134, 202);
                BluePressed = Color.FromRgb(18, 86, 138);
                InputBackground = Color.FromRgb(24, 24, 24);        // #181818
                InputBorder = Color.FromRgb(62, 62, 62);            // #3E3E3E
                TooltipBackground = Color.FromRgb(38, 38, 38);
                TooltipBorder = Color.FromRgb(74, 74, 74);
                RowHover = Color.FromArgb(20, 245, 245, 245);
                RowSelected = Color.FromArgb(40, 59, 154, 225);
                AccentLabel = Color.FromRgb(92, 179, 242);          // #5CB3F2 Luminous Cerulean Label
            }

            RebuildCachedGradients();
        }

        private static LinearGradientBrush CreateFrozenGradient(Color top, Color bottom, Point start, Point end) {
            var g = new LinearGradientBrush(top, bottom, start, end);
            g.Freeze();
            return g;
        }

        private static void RebuildCachedGradients() {
            _windowGradient = CreateFrozenGradient(Background, BackgroundBottom, new Point(0, 0), new Point(0, 1));
            _cardGradient = CreateFrozenGradient(Panel, PanelBottom, new Point(0, 0), new Point(0, 1));
            _heroCardGradient = CreateFrozenGradient(HeroPanel, HeroPanelBottom, new Point(0, 0), new Point(0, 1));
            _heroBorderGradient = CreateFrozenGradient(HeroBorder, HeroBorderBottom, new Point(0, 0), new Point(1, 1));
            _primaryButtonGradient = CreateFrozenGradient(Success, Success, new Point(0, 0), new Point(0, 1));
            _primaryButtonHoverGradient = CreateFrozenGradient(SuccessHover, SuccessHover, new Point(0, 0), new Point(0, 1));
            _blueButtonGradient = CreateFrozenGradient(Accent, Accent, new Point(0, 0), new Point(0, 1));
            _blueButtonHoverGradient = CreateFrozenGradient(AccentHover, AccentHover, new Point(0, 0), new Point(0, 1));
            Color dangerSolid = IsDark ? Color.FromRgb(185, 45, 45) : Color.FromRgb(201, 56, 56);
            _dangerButtonGradient = CreateFrozenGradient(dangerSolid, dangerSolid, new Point(0, 0), new Point(0, 1));
        }

        private static void ApplyEnterpriseRemote(ThemeKind kind) {
            if (kind == ThemeKind.Light) {
                // IDE Light Modern (with darker blue buttons, 100% WCAG 2.1 AA+)
                Background = Color.FromRgb(248, 248, 248);          // #F8F8F8
                BackgroundBottom = Color.FromRgb(248, 248, 248);
                Panel = Color.FromRgb(255, 255, 255);               // #FFFFFF
                PanelBottom = Color.FromRgb(255, 255, 255);
                PanelAlt = Color.FromRgb(243, 243, 243);            // #F3F3F3
                HeroPanel = Color.FromRgb(255, 255, 255);           // #FFFFFF
                HeroPanelBottom = Color.FromRgb(255, 255, 255);
                HeroBorder = Color.FromRgb(206, 206, 206);          // #CECECE
                HeroBorderBottom = Color.FromRgb(206, 206, 206);
                Border = Color.FromRgb(229, 229, 229);              // #E5E5E5
                Divider = Color.FromRgb(229, 229, 229);
                Text = Color.FromRgb(59, 59, 59);                   // #3B3B3B
                TextSecondary = Color.FromRgb(97, 97, 97);          // #616161
                TextMuted = Color.FromRgb(113, 113, 113);           // #717171
                Neutral = Color.FromRgb(232, 232, 232);             // #E8E8E8
                NeutralHover = Color.FromRgb(218, 218, 218);        // #DADADA
                NeutralPressed = Color.FromRgb(204, 204, 204);      // #CCCCCC
                NeutralBorder = Color.FromRgb(206, 206, 206);       // #CECECE
                Accent = Color.FromRgb(0, 79, 154);                 // #004F9A Darker Modern Blue
                AccentGradientBottom = Color.FromRgb(0, 79, 154);
                AccentHover = Color.FromRgb(0, 95, 184);            // #005FB8
                AccentPressed = Color.FromRgb(0, 63, 125);          // #003F7D
                AccentText = Colors.White;                          // #FFFFFF
                Danger = Color.FromRgb(199, 46, 46);                // #C72E2E
                DangerHover = Color.FromRgb(175, 38, 38);
                DangerPressed = Color.FromRgb(148, 30, 30);
                DangerTint = Color.FromRgb(251, 234, 234);          // #FBEAEA
                Success = Color.FromRgb(16, 124, 65);               // #107C41
                SuccessHover = Color.FromRgb(13, 102, 53);
                SuccessPressed = Color.FromRgb(10, 82, 43);
                SuccessTint = Color.FromRgb(231, 244, 236);         // #E7F4EC
                Warning = Color.FromRgb(154, 103, 0);               // #9A6700
                WarningTint = Color.FromRgb(251, 244, 231);         // #FBF4E7
                Info = Color.FromRgb(0, 79, 154);
                Blue = Color.FromRgb(0, 79, 154);
                BlueGradientBottom = Color.FromRgb(0, 79, 154);
                BlueHover = Color.FromRgb(0, 95, 184);
                BluePressed = Color.FromRgb(0, 63, 125);
                InputBackground = Color.FromRgb(243, 243, 243);     // #F3F3F3
                InputBorder = Color.FromRgb(206, 206, 206);         // #CECECE
                TooltipBackground = Color.FromRgb(255, 255, 255);
                TooltipBorder = Color.FromRgb(206, 206, 206);
                RowHover = Color.FromRgb(242, 242, 242);            // #F2F2F2
                RowSelected = Color.FromRgb(232, 234, 237);         // #E8EAED Matte Neutral Selection
                AccentLabel = Color.FromRgb(0, 95, 184);            // #005FB8
            } else {
                // IDE Dark Modern (neutral charcoal + darker blue buttons, 100% WCAG 2.1 AA+)
                Background = Color.FromRgb(24, 24, 24);             // #181818
                BackgroundBottom = Color.FromRgb(24, 24, 24);
                Panel = Color.FromRgb(31, 31, 31);                  // #1F1F1F
                PanelBottom = Color.FromRgb(31, 31, 31);
                PanelAlt = Color.FromRgb(36, 36, 36);               // #242424
                HeroPanel = Color.FromRgb(36, 36, 36);              // #242424
                HeroPanelBottom = Color.FromRgb(36, 36, 36);
                HeroBorder = Color.FromRgb(60, 60, 60);             // #3C3C3C
                HeroBorderBottom = Color.FromRgb(60, 60, 60);
                Border = Color.FromRgb(43, 43, 43);                 // #2B2B2B
                Divider = Color.FromRgb(43, 43, 43);
                Text = Color.FromRgb(212, 212, 212);                // #D4D4D4
                TextSecondary = Color.FromRgb(157, 157, 157);       // #9D9D9D
                TextMuted = Color.FromRgb(133, 133, 133);           // #858585
                Neutral = Color.FromRgb(49, 49, 49);                // #313131
                NeutralHover = Color.FromRgb(60, 60, 60);           // #3C3C3C
                NeutralPressed = Color.FromRgb(71, 71, 71);         // #474747
                NeutralBorder = Color.FromRgb(60, 60, 60);          // #3C3C3C
                Accent = Color.FromRgb(0, 95, 168);                 // #005FA8 Darker Modern Blue
                AccentGradientBottom = Color.FromRgb(0, 95, 168);
                AccentHover = Color.FromRgb(0, 110, 194);           // #006EC2
                AccentPressed = Color.FromRgb(0, 78, 138);          // #004E8A
                AccentText = Colors.White;                          // #FFFFFF
                Danger = Color.FromRgb(241, 76, 76);                // #F14C4C
                DangerHover = Color.FromRgb(220, 62, 62);
                DangerPressed = Color.FromRgb(192, 48, 48);
                DangerTint = Color.FromRgb(51, 28, 30);             // #331C1E
                Success = Color.FromRgb(63, 185, 80);               // #3FB950
                SuccessHover = Color.FromRgb(46, 160, 67);
                SuccessPressed = Color.FromRgb(35, 134, 54);
                SuccessTint = Color.FromRgb(23, 43, 30);            // #172B1E
                Warning = Color.FromRgb(204, 167, 0);               // #CCA700
                WarningTint = Color.FromRgb(44, 38, 20);            // #2C2614
                Info = Color.FromRgb(0, 95, 168);
                Blue = Color.FromRgb(0, 95, 168);
                BlueGradientBottom = Color.FromRgb(0, 95, 168);
                BlueHover = Color.FromRgb(0, 110, 194);
                BluePressed = Color.FromRgb(0, 78, 138);
                InputBackground = Color.FromRgb(24, 24, 24);        // #181818
                InputBorder = Color.FromRgb(60, 60, 60);            // #3C3C3C
                TooltipBackground = Color.FromRgb(36, 36, 36);
                TooltipBorder = Color.FromRgb(60, 60, 60);
                RowHover = Color.FromRgb(38, 40, 42);               // #26282A
                RowSelected = Color.FromRgb(45, 48, 52);            // #2D3034 Matte Neutral Selection
                AccentLabel = Color.FromRgb(77, 170, 252);          // #4DAAFC Official Dark Modern Link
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
            lock (_brushCacheLock) {
                SolidColorBrush cached;
                if (_solidBrushCache.TryGetValue(color, out cached)) {
                    return cached;
                }
                var b = new SolidColorBrush(color);
                b.Freeze();
                _solidBrushCache[color] = b;
                return b;
            }
        }

        public static Color WithAlpha(Color color, byte alpha) {
            return Color.FromArgb(alpha, color.R, color.G, color.B);
        }
    }
}
