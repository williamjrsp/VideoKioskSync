using System;
using System.Windows;
using System.Windows.Media;

namespace VideoKioskSync {
    public enum ThemeKind {
        Dark = 0,
        Light = 1
    }

    public static class Theme {
        public static ThemeKind Current = ThemeKind.Light;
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
            Apply(ThemeKind.Light);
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
                // Stitch Light Palette (Instalador Office)
                Background = Color.FromRgb(255, 255, 255);          // #FFFFFF Clean White Canvas
                BackgroundBottom = Color.FromRgb(255, 255, 255);
                Panel = Color.FromRgb(255, 255, 255);               // #FFFFFF Card
                PanelBottom = Color.FromRgb(255, 255, 255);
                PanelAlt = Color.FromRgb(242, 243, 251);            // #F2F3FB Header/Footer/Muted
                HeroPanel = Color.FromRgb(234, 242, 255);           // #EAF2FF Stitch Banner
                HeroPanelBottom = Color.FromRgb(234, 242, 255);
                HeroBorder = Color.FromRgb(199, 220, 255);          // #C7DCFF
                HeroBorderBottom = Color.FromRgb(199, 220, 255);
                Border = Color.FromRgb(217, 223, 234);              // #D9DFEA Crisp Border
                Divider = Color.FromRgb(226, 232, 240);             // #E2E8F0
                Text = Color.FromRgb(25, 28, 33);                   // #191C21 Primary Text
                TextSecondary = Color.FromRgb(65, 71, 82);          // #414752 Secondary Text
                TextMuted = Color.FromRgb(100, 116, 139);           // #64748B Muted Text
                Neutral = Color.FromRgb(255, 255, 255);             // #FFFFFF Outline Button Bg
                NeutralHover = Color.FromRgb(0, 103, 192);          // #0067C0 Fill on Hover
                NeutralPressed = Color.FromRgb(0, 69, 120);         // #004578 Fill on Press
                NeutralBorder = Color.FromRgb(193, 198, 212);       // #C1C6D4
                Accent = Color.FromRgb(0, 103, 192);                // #0067C0 Stitch Accent
                AccentGradientBottom = Color.FromRgb(0, 103, 192);
                AccentHover = Color.FromRgb(0, 90, 158);            // #005A9E
                AccentPressed = Color.FromRgb(0, 69, 120);          // #004578
                AccentText = Colors.White;                          // #FFFFFF
                Danger = Color.FromRgb(185, 28, 28);                // #B91C1C
                DangerHover = Color.FromRgb(196, 43, 28);           // #C42B1C
                DangerPressed = Color.FromRgb(153, 27, 27);         // #991B1B
                DangerTint = Color.FromRgb(255, 255, 255);          // Outline-first
                Success = Color.FromRgb(4, 120, 87);                // #047857
                SuccessHover = Color.FromRgb(6, 95, 70);
                SuccessPressed = Color.FromRgb(6, 78, 59);
                SuccessTint = Color.FromRgb(236, 253, 245);         // #ECFDF5
                Warning = Color.FromRgb(180, 83, 9);
                WarningTint = Color.FromRgb(254, 243, 199);
                Info = Color.FromRgb(0, 103, 192);
                Blue = Color.FromRgb(0, 103, 192);
                BlueGradientBottom = Color.FromRgb(0, 103, 192);
                BlueHover = Color.FromRgb(0, 90, 158);
                BluePressed = Color.FromRgb(0, 69, 120);
                InputBackground = Color.FromRgb(255, 255, 255);
                InputBorder = Color.FromRgb(193, 198, 212);
                TooltipBackground = Color.FromRgb(255, 255, 255);
                TooltipBorder = Color.FromRgb(217, 223, 234);
                RowHover = Color.FromRgb(248, 250, 252);            // #F8FAFC
                RowSelected = Color.FromRgb(244, 249, 255);         // #F4F9FF
                AccentLabel = Color.FromRgb(0, 103, 192);
            } else {
                // Stitch Dark Palette (Mesmo estilo do Instalador Office)
                Background = Color.FromRgb(22, 27, 34);             // #161B22
                BackgroundBottom = Color.FromRgb(22, 27, 34);
                Panel = Color.FromRgb(22, 27, 34);                  // #161B22
                PanelBottom = Color.FromRgb(22, 27, 34);
                PanelAlt = Color.FromRgb(17, 22, 30);               // #11161E Header/Footer/Muted
                HeroPanel = Color.FromRgb(19, 37, 61);              // #13253D Stitch Dark Banner
                HeroPanelBottom = Color.FromRgb(19, 37, 61);
                HeroBorder = Color.FromRgb(31, 63, 104);            // #1F3F68
                HeroBorderBottom = Color.FromRgb(31, 63, 104);
                Border = Color.FromRgb(38, 47, 63);                 // #262F3F
                Divider = Color.FromRgb(38, 47, 63);
                Text = Color.FromRgb(241, 245, 249);                // #F1F5F9
                TextSecondary = Color.FromRgb(203, 213, 225);       // #CBD5E1
                TextMuted = Color.FromRgb(148, 163, 184);           // #94A3B8
                Neutral = Color.FromRgb(22, 27, 34);                // #161B22 Outline Button Bg
                NeutralHover = Color.FromRgb(43, 136, 216);         // #2B88D8 Fill on Hover
                NeutralPressed = Color.FromRgb(0, 90, 158);         // #005A9E Fill on Press
                NeutralBorder = Color.FromRgb(56, 68, 89);          // #384459
                Accent = Color.FromRgb(43, 136, 216);               // #2B88D8
                AccentGradientBottom = Color.FromRgb(43, 136, 216);
                AccentHover = Color.FromRgb(0, 103, 192);           // #0067C0
                AccentPressed = Color.FromRgb(0, 90, 158);          // #005A9E
                AccentText = Colors.White;                          // #FFFFFF
                Danger = Color.FromRgb(248, 113, 113);              // #F87171
                DangerHover = Color.FromRgb(196, 43, 28);           // #C42B1C
                DangerPressed = Color.FromRgb(153, 27, 27);         // #991B1B
                DangerTint = Color.FromRgb(22, 27, 34);             // Outline-first
                Success = Color.FromRgb(52, 211, 153);              // #34D399
                SuccessHover = Color.FromRgb(16, 185, 129);
                SuccessPressed = Color.FromRgb(5, 150, 105);
                SuccessTint = Color.FromRgb(15, 41, 34);            // #0F2922
                Warning = Color.FromRgb(245, 158, 11);
                WarningTint = Color.FromRgb(44, 38, 20);
                Info = Color.FromRgb(43, 136, 216);
                Blue = Color.FromRgb(43, 136, 216);
                BlueGradientBottom = Color.FromRgb(43, 136, 216);
                BlueHover = Color.FromRgb(0, 103, 192);
                BluePressed = Color.FromRgb(0, 90, 158);
                InputBackground = Color.FromRgb(18, 23, 31);        // #12171F
                InputBorder = Color.FromRgb(56, 68, 89);            // #384459
                TooltipBackground = Color.FromRgb(22, 27, 34);
                TooltipBorder = Color.FromRgb(56, 68, 89);
                RowHover = Color.FromRgb(28, 35, 48);               // #1C2330
                RowSelected = Color.FromRgb(20, 34, 54);            // #142236
                AccentLabel = Color.FromRgb(96, 165, 250);          // #60A5FA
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
                Background = Color.FromRgb(255, 255, 255);
                BackgroundBottom = Color.FromRgb(255, 255, 255);
                Panel = Color.FromRgb(255, 255, 255);
                PanelBottom = Color.FromRgb(255, 255, 255);
                PanelAlt = Color.FromRgb(242, 243, 251);
                HeroPanel = Color.FromRgb(234, 242, 255);
                HeroPanelBottom = Color.FromRgb(234, 242, 255);
                HeroBorder = Color.FromRgb(199, 220, 255);
                HeroBorderBottom = Color.FromRgb(199, 220, 255);
                Border = Color.FromRgb(217, 223, 234);
                Divider = Color.FromRgb(226, 232, 240);
                Text = Color.FromRgb(25, 28, 33);
                TextSecondary = Color.FromRgb(65, 71, 82);
                TextMuted = Color.FromRgb(100, 116, 139);
                Neutral = Color.FromRgb(255, 255, 255);
                NeutralHover = Color.FromRgb(0, 103, 192);
                NeutralPressed = Color.FromRgb(0, 69, 120);
                NeutralBorder = Color.FromRgb(193, 198, 212);
                Accent = Color.FromRgb(0, 103, 192);
                AccentGradientBottom = Color.FromRgb(0, 103, 192);
                AccentHover = Color.FromRgb(0, 90, 158);
                AccentPressed = Color.FromRgb(0, 69, 120);
                AccentText = Colors.White;
                Danger = Color.FromRgb(185, 28, 28);
                DangerHover = Color.FromRgb(196, 43, 28);
                DangerPressed = Color.FromRgb(153, 27, 27);
                DangerTint = Color.FromRgb(255, 255, 255);
                Success = Color.FromRgb(4, 120, 87);
                SuccessHover = Color.FromRgb(6, 95, 70);
                SuccessPressed = Color.FromRgb(6, 78, 59);
                SuccessTint = Color.FromRgb(236, 253, 245);
                Warning = Color.FromRgb(180, 83, 9);
                WarningTint = Color.FromRgb(254, 243, 199);
                Info = Color.FromRgb(0, 103, 192);
                Blue = Color.FromRgb(0, 103, 192);
                BlueGradientBottom = Color.FromRgb(0, 103, 192);
                BlueHover = Color.FromRgb(0, 90, 158);
                BluePressed = Color.FromRgb(0, 69, 120);
                InputBackground = Color.FromRgb(255, 255, 255);
                InputBorder = Color.FromRgb(193, 198, 212);
                TooltipBackground = Color.FromRgb(255, 255, 255);
                TooltipBorder = Color.FromRgb(217, 223, 234);
                RowHover = Color.FromRgb(248, 250, 252);
                RowSelected = Color.FromRgb(244, 249, 255);
                AccentLabel = Color.FromRgb(0, 103, 192);
            } else {
                Background = Color.FromRgb(22, 27, 34);
                BackgroundBottom = Color.FromRgb(22, 27, 34);
                Panel = Color.FromRgb(22, 27, 34);
                PanelBottom = Color.FromRgb(22, 27, 34);
                PanelAlt = Color.FromRgb(17, 22, 30);
                HeroPanel = Color.FromRgb(19, 37, 61);
                HeroPanelBottom = Color.FromRgb(19, 37, 61);
                HeroBorder = Color.FromRgb(31, 63, 104);
                HeroBorderBottom = Color.FromRgb(31, 63, 104);
                Border = Color.FromRgb(38, 47, 63);
                Divider = Color.FromRgb(38, 47, 63);
                Text = Color.FromRgb(241, 245, 249);
                TextSecondary = Color.FromRgb(203, 213, 225);
                TextMuted = Color.FromRgb(148, 163, 184);
                Neutral = Color.FromRgb(22, 27, 34);
                NeutralHover = Color.FromRgb(43, 136, 216);
                NeutralPressed = Color.FromRgb(0, 90, 158);
                NeutralBorder = Color.FromRgb(56, 68, 89);
                Accent = Color.FromRgb(43, 136, 216);
                AccentGradientBottom = Color.FromRgb(43, 136, 216);
                AccentHover = Color.FromRgb(0, 103, 192);
                AccentPressed = Color.FromRgb(0, 90, 158);
                AccentText = Colors.White;
                Danger = Color.FromRgb(248, 113, 113);
                DangerHover = Color.FromRgb(196, 43, 28);
                DangerPressed = Color.FromRgb(153, 27, 27);
                DangerTint = Color.FromRgb(22, 27, 34);
                Success = Color.FromRgb(52, 211, 153);
                SuccessHover = Color.FromRgb(16, 185, 129);
                SuccessPressed = Color.FromRgb(5, 150, 105);
                SuccessTint = Color.FromRgb(15, 41, 34);
                Warning = Color.FromRgb(245, 158, 11);
                WarningTint = Color.FromRgb(44, 38, 20);
                Info = Color.FromRgb(43, 136, 216);
                Blue = Color.FromRgb(43, 136, 216);
                BlueGradientBottom = Color.FromRgb(43, 136, 216);
                BlueHover = Color.FromRgb(0, 103, 192);
                BluePressed = Color.FromRgb(0, 90, 158);
                InputBackground = Color.FromRgb(18, 23, 31);
                InputBorder = Color.FromRgb(56, 68, 89);
                TooltipBackground = Color.FromRgb(22, 27, 34);
                TooltipBorder = Color.FromRgb(56, 68, 89);
                RowHover = Color.FromRgb(28, 35, 48);
                RowSelected = Color.FromRgb(20, 34, 54);
                AccentLabel = Color.FromRgb(96, 165, 250);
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
