using System;
using System.Drawing;

namespace WOTBO.UI
{
    /// <summary>
    /// Палитра интерфейса WOTBO. Два готовых набора — тёмный (как было)
    /// и светлый «Дневной»; переключаются без перезапуска через <see cref="AppTheme"/>.
    /// </summary>
    internal sealed class ThemePalette
    {
        // --- базовые цвета окон ---
        public Color WindowBackColor { get; set; }
        public Color HeaderTopColor { get; set; }
        public Color HeaderBottomColor { get; set; }
        public Color HeaderBorderColor { get; set; }
        public Color HeaderTextColor { get; set; }
        public Color HeadingColor { get; set; }
        public Color TextColor { get; set; }
        public Color MutedColor { get; set; }
        public Color SuccessColor { get; set; }
        public Color WarnColor { get; set; }
        public Color ErrorColor { get; set; }
        public Color ErrorTextColor { get; set; }
        public Color InfoColor { get; set; }
        public Color LinkHoverColor { get; set; }
        public Color InputBackColor { get; set; }
        public Color FieldBorderColor { get; set; }

        // --- кнопки ---
        public Color ActionBackColor { get; set; }
        public Color ActionHoverColor { get; set; }
        public Color ActionPressedColor { get; set; }
        public Color ActionBorderColor { get; set; }
        public Color ActionTextColor { get; set; }
        public Color SecondaryBackColor { get; set; }
        public Color SecondaryHoverColor { get; set; }
        public Color SecondaryPressedColor { get; set; }
        public Color SecondaryBorderColor { get; set; }
        public Color SecondaryTextColor { get; set; }
        public Color ToggleBackColor { get; set; }
        public Color ToggleHoverColor { get; set; }
        public Color TogglePressedColor { get; set; }
        public Color ToggleBorderColor { get; set; }
        public Color ToggleTextColor { get; set; }

        // --- навигация ---
        public Color NavActiveColor { get; set; }
        public Color NavInactiveColor { get; set; }
        public Color NavHoverColor { get; set; }

        // --- кнопки шапки ---
        public Color CloseIconColor { get; set; }
        public Color CloseDisabledIconColor { get; set; }
        public Color CloseHoverColor { get; set; }
        public Color ClosePressedColor { get; set; }
        public Color HeaderButtonHoverBack { get; set; }
        public Color HeaderButtonHoverIcon { get; set; }

        // --- чекбоксы ---
        public Color CheckUncheckedTop { get; set; }
        public Color CheckUncheckedBottom { get; set; }
        public Color CheckUncheckedHoverTop { get; set; }
        public Color CheckUncheckedHoverBottom { get; set; }
        public Color CheckUncheckedBorder { get; set; }
        public Color CheckUncheckedDisabledTop { get; set; }
        public Color CheckUncheckedDisabledBottom { get; set; }
        public Color CheckUncheckedDisabledBorder { get; set; }
        public Color CheckCheckedTop { get; set; }
        public Color CheckCheckedBottom { get; set; }
        public Color CheckCheckedHoverTop { get; set; }
        public Color CheckCheckedHoverBottom { get; set; }
        public Color CheckCheckedDisabledTop { get; set; }
        public Color CheckCheckedDisabledBottom { get; set; }
        public Color CheckCheckedDisabledBorder { get; set; }
        public Color CheckCheckedDisabledTick { get; set; }
        public Color CheckAccent { get; set; }
        public Color CheckDisabledText { get; set; }
        public Color CheckTickColor { get; set; }

        // --- стрелка отката ---
        public Color ArrowIconColor { get; set; }
        public Color ArrowAccentColor { get; set; }
        public Color ArrowDisabledColor { get; set; }
        public Color ArrowHoverBackColor { get; set; }
        public int ArrowHoverAlpha { get; set; }

        // --- полосы прокрутки ---
        public Color ScrollThumbColor { get; set; }
        public Color ScrollThumbHoverColor { get; set; }
        public Color ScrollTrackColor { get; set; }

        // --- ползунок ---
        public Color TrackLineColor { get; set; }
        public Color TrackActiveColor { get; set; }
        public Color TrackThumbFill { get; set; }
        public Color TrackThumbBorder { get; set; }
        public Color TrackFocusColor { get; set; }

        // --- подсказки ---
        public Color TipBackColor { get; set; }
        public Color TipTextColor { get; set; }
        public Color TipBorderColor { get; set; }

        // --- журнал ---
        public Color LogBackgroundColor { get; set; }
        public Color LogHeaderTextColor { get; set; }
        public Color LogHeaderLineColor { get; set; }
        public Color LogTimeColor { get; set; }
        public Color LogCategoryColor { get; set; }
        public Color LogSelectedColor { get; set; }
        public Color LogHoverColor { get; set; }
        public Color LogChipBackColor { get; set; }
        public Color LogChipActiveBackColor { get; set; }
        public Color LogChipBorderColor { get; set; }
        public Color LogChipHoverColor { get; set; }
        public Color LogSearchBackColor { get; set; }
        public Color LogLatestBackColor { get; set; }
        public Color LogLatestBorderColor { get; set; }
        public Color LogChipAllColor { get; set; }
        public Color LogLevelErrorColor { get; set; }
        public Color LogLevelWarnColor { get; set; }
        public Color LogLevelInfoColor { get; set; }
        public Color LogLevelDebugColor { get; set; }
        public Color LogLevelTraceColor { get; set; }
        public Color LogPlainLevelColor { get; set; }
        public Color LogMessagePlainColor { get; set; }
        public Color LogMessageErrorColor { get; set; }
        public Color LogMessageWarnColor { get; set; }
        public Color LogMessageInfoColor { get; set; }
        public Color LogMessageDebugColor { get; set; }
        public Color LogMessageTraceColor { get; set; }

        private static ThemePalette CreateDarkDefault()
        {
            return new ThemePalette
            {
                WindowBackColor = Color.FromArgb(24, 30, 36),
                HeaderTopColor = Color.FromArgb(44, 57, 67),
                HeaderBottomColor = Color.FromArgb(35, 44, 55),
                HeaderBorderColor = Color.FromArgb(17, 22, 28),
                HeaderTextColor = Color.White,
                HeadingColor = Color.White,
                TextColor = Color.FromArgb(215, 223, 231),
                MutedColor = Color.FromArgb(125, 139, 152),
                SuccessColor = Color.FromArgb(123, 200, 147),
                WarnColor = Color.FromArgb(240, 180, 90),
                ErrorColor = Color.FromArgb(255, 120, 120),
                ErrorTextColor = Color.FromArgb(235, 158, 158),
                InfoColor = Color.FromArgb(121, 192, 255),
                LinkHoverColor = Color.White,
                InputBackColor = Color.FromArgb(16, 21, 26),
                FieldBorderColor = Color.FromArgb(48, 59, 70),

                ActionBackColor = Color.FromArgb(42, 59, 77),
                ActionHoverColor = Color.FromArgb(52, 73, 94),
                ActionPressedColor = Color.FromArgb(33, 47, 62),
                ActionBorderColor = Color.FromArgb(62, 86, 110),
                ActionTextColor = Color.FromArgb(230, 238, 246),
                SecondaryBackColor = Color.FromArgb(35, 44, 55),
                SecondaryHoverColor = Color.FromArgb(44, 57, 67),
                SecondaryPressedColor = Color.FromArgb(30, 38, 46),
                SecondaryBorderColor = Color.FromArgb(48, 59, 70),
                SecondaryTextColor = Color.FromArgb(230, 238, 246),
                ToggleBackColor = Color.FromArgb(52, 78, 104),
                ToggleHoverColor = Color.FromArgb(64, 95, 126),
                TogglePressedColor = Color.FromArgb(44, 67, 89),
                ToggleBorderColor = Color.FromArgb(91, 127, 160),
                ToggleTextColor = Color.White,

                NavActiveColor = Color.White,
                NavInactiveColor = Color.FromArgb(215, 223, 231),
                NavHoverColor = Color.White,

                CloseIconColor = Color.FromArgb(205, 215, 225),
                CloseDisabledIconColor = Color.FromArgb(95, 108, 120),
                CloseHoverColor = Color.FromArgb(180, 70, 70),
                ClosePressedColor = Color.FromArgb(150, 52, 52),
                HeaderButtonHoverBack = Color.FromArgb(26, 255, 255, 255),
                HeaderButtonHoverIcon = Color.White,

                CheckUncheckedTop = Color.FromArgb(46, 60, 73),
                CheckUncheckedBottom = Color.FromArgb(29, 38, 48),
                CheckUncheckedHoverTop = Color.FromArgb(53, 71, 88),
                CheckUncheckedHoverBottom = Color.FromArgb(34, 45, 56),
                CheckUncheckedBorder = Color.FromArgb(78, 99, 119),
                CheckUncheckedDisabledTop = Color.FromArgb(36, 46, 56),
                CheckUncheckedDisabledBottom = Color.FromArgb(27, 35, 43),
                CheckUncheckedDisabledBorder = Color.FromArgb(53, 65, 77),
                CheckCheckedTop = Color.FromArgb(76, 147, 207),
                CheckCheckedBottom = Color.FromArgb(44, 99, 150),
                CheckCheckedHoverTop = Color.FromArgb(90, 162, 221),
                CheckCheckedHoverBottom = Color.FromArgb(50, 114, 169),
                CheckCheckedDisabledTop = Color.FromArgb(69, 85, 102),
                CheckCheckedDisabledBottom = Color.FromArgb(52, 63, 75),
                CheckCheckedDisabledBorder = Color.FromArgb(77, 93, 110),
                CheckCheckedDisabledTick = Color.FromArgb(139, 153, 167),
                CheckAccent = Color.FromArgb(121, 192, 255),
                CheckDisabledText = Color.FromArgb(125, 139, 152),
                CheckTickColor = Color.White,

                ArrowIconColor = Color.FromArgb(219, 228, 236),
                ArrowAccentColor = Color.FromArgb(121, 192, 255),
                ArrowDisabledColor = Color.FromArgb(219, 228, 236),
                ArrowHoverBackColor = Color.FromArgb(121, 192, 255),
                ArrowHoverAlpha = 36,

                ScrollThumbColor = Color.FromArgb(68, 84, 100),
                ScrollThumbHoverColor = Color.FromArgb(94, 116, 137),
                ScrollTrackColor = Color.FromArgb(24, 30, 37),

                TrackLineColor = Color.FromArgb(66, 82, 98),
                TrackActiveColor = Color.FromArgb(91, 127, 160),
                TrackThumbFill = Color.FromArgb(230, 238, 246),
                TrackThumbBorder = Color.FromArgb(91, 127, 160),
                TrackFocusColor = Color.FromArgb(121, 192, 255),

                TipBackColor = Color.FromArgb(24, 32, 42),
                TipTextColor = Color.FromArgb(230, 237, 245),
                TipBorderColor = Color.FromArgb(91, 127, 160),

                LogBackgroundColor = Color.FromArgb(16, 20, 25),
                LogHeaderTextColor = Color.FromArgb(125, 139, 152),
                LogHeaderLineColor = Color.FromArgb(43, 54, 65),
                LogTimeColor = Color.FromArgb(112, 126, 140),
                LogCategoryColor = Color.FromArgb(166, 179, 191),
                LogSelectedColor = Color.FromArgb(43, 62, 82),
                LogHoverColor = Color.FromArgb(27, 35, 44),
                LogChipBackColor = Color.FromArgb(30, 38, 46),
                LogChipActiveBackColor = Color.FromArgb(43, 62, 82),
                LogChipBorderColor = Color.FromArgb(48, 59, 70),
                LogChipHoverColor = Color.FromArgb(37, 48, 60),
                LogSearchBackColor = Color.FromArgb(16, 21, 26),
                LogLatestBackColor = Color.FromArgb(52, 78, 104),
                LogLatestBorderColor = Color.FromArgb(91, 127, 160),
                LogChipAllColor = Color.FromArgb(215, 223, 231),
                LogLevelErrorColor = Color.FromArgb(255, 111, 111),
                LogLevelWarnColor = Color.FromArgb(240, 180, 90),
                LogLevelInfoColor = Color.FromArgb(121, 192, 255),
                LogLevelDebugColor = Color.FromArgb(150, 162, 174),
                LogLevelTraceColor = Color.FromArgb(120, 132, 144),
                LogPlainLevelColor = Color.FromArgb(165, 174, 183),
                LogMessagePlainColor = Color.FromArgb(200, 205, 210),
                LogMessageErrorColor = Color.FromArgb(255, 155, 155),
                LogMessageWarnColor = Color.FromArgb(244, 201, 134),
                LogMessageInfoColor = Color.FromArgb(185, 221, 248),
                LogMessageDebugColor = Color.FromArgb(170, 180, 190),
                LogMessageTraceColor = Color.FromArgb(126, 137, 148),
            };
        }

        private static ThemePalette CreateLightDefault()
        {
            return new ThemePalette
            {
                WindowBackColor = Color.FromArgb(247, 248, 250),
                HeaderTopColor = Color.FromArgb(255, 255, 255),
                HeaderBottomColor = Color.FromArgb(237, 240, 243),
                HeaderBorderColor = Color.FromArgb(207, 215, 223),
                HeaderTextColor = Color.FromArgb(27, 37, 48),
                HeadingColor = Color.FromArgb(27, 37, 48),
                TextColor = Color.FromArgb(30, 41, 53),
                MutedColor = Color.FromArgb(102, 117, 133),
                SuccessColor = Color.FromArgb(26, 127, 55),
                WarnColor = Color.FromArgb(154, 103, 0),
                ErrorColor = Color.FromArgb(207, 34, 46),
                ErrorTextColor = Color.FromArgb(180, 35, 24),
                InfoColor = Color.FromArgb(0, 103, 192),
                LinkHoverColor = Color.FromArgb(0, 87, 156),
                InputBackColor = Color.FromArgb(255, 255, 255),
                FieldBorderColor = Color.FromArgb(195, 204, 213),

                ActionBackColor = Color.FromArgb(0, 103, 192),
                ActionHoverColor = Color.FromArgb(11, 114, 200),
                ActionPressedColor = Color.FromArgb(0, 86, 159),
                ActionBorderColor = Color.FromArgb(0, 87, 156),
                ActionTextColor = Color.White,
                SecondaryBackColor = Color.FromArgb(255, 255, 255),
                SecondaryHoverColor = Color.FromArgb(238, 244, 250),
                SecondaryPressedColor = Color.FromArgb(225, 234, 243),
                SecondaryBorderColor = Color.FromArgb(195, 204, 213),
                SecondaryTextColor = Color.FromArgb(30, 41, 53),
                ToggleBackColor = Color.FromArgb(207, 230, 249),
                ToggleHoverColor = Color.FromArgb(191, 220, 245),
                TogglePressedColor = Color.FromArgb(179, 212, 242),
                ToggleBorderColor = Color.FromArgb(0, 103, 192),
                ToggleTextColor = Color.FromArgb(0, 87, 156),

                NavActiveColor = Color.FromArgb(0, 103, 192),
                NavInactiveColor = Color.FromArgb(41, 55, 68),
                NavHoverColor = Color.FromArgb(0, 103, 192),

                CloseIconColor = Color.FromArgb(61, 75, 89),
                CloseDisabledIconColor = Color.FromArgb(151, 163, 175),
                CloseHoverColor = Color.FromArgb(196, 43, 28),
                ClosePressedColor = Color.FromArgb(164, 38, 26),
                HeaderButtonHoverBack = Color.FromArgb(18, 0, 103, 192),
                HeaderButtonHoverIcon = Color.FromArgb(0, 103, 192),

                CheckUncheckedTop = Color.FromArgb(255, 255, 255),
                CheckUncheckedBottom = Color.FromArgb(238, 241, 244),
                CheckUncheckedHoverTop = Color.FromArgb(255, 255, 255),
                CheckUncheckedHoverBottom = Color.FromArgb(234, 243, 252),
                CheckUncheckedBorder = Color.FromArgb(147, 163, 179),
                CheckUncheckedDisabledTop = Color.FromArgb(241, 244, 247),
                CheckUncheckedDisabledBottom = Color.FromArgb(232, 236, 240),
                CheckUncheckedDisabledBorder = Color.FromArgb(190, 200, 210),
                CheckCheckedTop = Color.FromArgb(62, 160, 238),
                CheckCheckedBottom = Color.FromArgb(0, 103, 192),
                CheckCheckedHoverTop = Color.FromArgb(74, 170, 245),
                CheckCheckedHoverBottom = Color.FromArgb(11, 114, 200),
                CheckCheckedDisabledTop = Color.FromArgb(159, 187, 214),
                CheckCheckedDisabledBottom = Color.FromArgb(126, 157, 186),
                CheckCheckedDisabledBorder = Color.FromArgb(140, 168, 196),
                CheckCheckedDisabledTick = Color.FromArgb(237, 243, 249),
                CheckAccent = Color.FromArgb(0, 103, 192),
                CheckDisabledText = Color.FromArgb(138, 150, 163),
                CheckTickColor = Color.White,

                ArrowIconColor = Color.FromArgb(77, 93, 109),
                ArrowAccentColor = Color.FromArgb(0, 103, 192),
                ArrowDisabledColor = Color.FromArgb(150, 162, 175),
                ArrowHoverBackColor = Color.FromArgb(0, 103, 192),
                ArrowHoverAlpha = 30,

                ScrollThumbColor = Color.FromArgb(194, 203, 213),
                ScrollThumbHoverColor = Color.FromArgb(147, 163, 179),
                ScrollTrackColor = Color.FromArgb(232, 236, 240),

                TrackLineColor = Color.FromArgb(195, 204, 213),
                TrackActiveColor = Color.FromArgb(0, 103, 192),
                TrackThumbFill = Color.FromArgb(255, 255, 255),
                TrackThumbBorder = Color.FromArgb(147, 163, 179),
                TrackFocusColor = Color.FromArgb(0, 103, 192),

                TipBackColor = Color.FromArgb(255, 255, 255),
                TipTextColor = Color.FromArgb(30, 41, 53),
                TipBorderColor = Color.FromArgb(195, 204, 213),

                LogBackgroundColor = Color.FromArgb(255, 255, 255),
                LogHeaderTextColor = Color.FromArgb(102, 117, 133),
                LogHeaderLineColor = Color.FromArgb(211, 218, 225),
                LogTimeColor = Color.FromArgb(125, 139, 152),
                LogCategoryColor = Color.FromArgb(102, 117, 133),
                LogSelectedColor = Color.FromArgb(214, 232, 248),
                LogHoverColor = Color.FromArgb(240, 244, 248),
                LogChipBackColor = Color.FromArgb(238, 242, 246),
                LogChipActiveBackColor = Color.FromArgb(214, 232, 248),
                LogChipBorderColor = Color.FromArgb(195, 204, 213),
                LogChipHoverColor = Color.FromArgb(227, 237, 247),
                LogSearchBackColor = Color.FromArgb(255, 255, 255),
                LogLatestBackColor = Color.FromArgb(214, 232, 248),
                LogLatestBorderColor = Color.FromArgb(0, 103, 192),
                LogChipAllColor = Color.FromArgb(30, 41, 53),
                LogLevelErrorColor = Color.FromArgb(207, 34, 46),
                LogLevelWarnColor = Color.FromArgb(154, 103, 0),
                LogLevelInfoColor = Color.FromArgb(0, 103, 192),
                LogLevelDebugColor = Color.FromArgb(102, 117, 133),
                LogLevelTraceColor = Color.FromArgb(138, 152, 168),
                LogPlainLevelColor = Color.FromArgb(102, 117, 133),
                LogMessagePlainColor = Color.FromArgb(30, 41, 53),
                LogMessageErrorColor = Color.FromArgb(180, 35, 24),
                LogMessageWarnColor = Color.FromArgb(138, 90, 0),
                LogMessageInfoColor = Color.FromArgb(0, 87, 156),
                LogMessageDebugColor = Color.FromArgb(77, 93, 109),
                LogMessageTraceColor = Color.FromArgb(102, 117, 133),
            };
        }

        public static readonly Color DefaultAccent = Color.FromArgb(0, 103, 192);

        public static ThemePalette CreateDark()
        {
            return CreateDark(DefaultAccent);
        }

        public static ThemePalette CreateLight()
        {
            return CreateLight(DefaultAccent);
        }

        public static ThemePalette CreateDark(Color accent)
        {
            ThemePalette palette = CreateDarkDefault();
            if (accent.ToArgb() != DefaultAccent.ToArgb())
            {
                ApplyAccentDark(palette, accent);
            }

            return palette;
        }

        public static ThemePalette CreateLight(Color accent)
        {
            ThemePalette palette = CreateLightDefault();
            if (accent.ToArgb() != DefaultAccent.ToArgb())
            {
                ApplyAccentLight(palette, accent);
            }

            return palette;
        }

        private static void ApplyAccentLight(ThemePalette palette, Color accent)
        {
            Color raw = accent;
            double brightness = raw.GetBrightness();
            if (brightness > 0.92)
            {
                raw = WithBlack(raw, 0.15);
                brightness = raw.GetBrightness();
            }

            bool lightAccent = brightness > 0.60;
            Color ink = brightness > 0.44
                ? WithBlack(raw, 1.0 - 0.44 / brightness)
                : raw;
            Color tint = ink;

            palette.WindowBackColor = Blend(tint, palette.WindowBackColor, 0.045);
            palette.HeaderTopColor = Blend(tint, palette.HeaderTopColor, 0.03);
            palette.HeaderBottomColor = Blend(tint, palette.HeaderBottomColor, 0.07);
            palette.HeaderBorderColor = Blend(tint, palette.HeaderBorderColor, 0.10);
            palette.HeaderTextColor = Blend(tint, palette.HeaderTextColor, 0.10);
            palette.HeadingColor = Blend(tint, palette.HeadingColor, 0.10);
            palette.TextColor = Blend(tint, palette.TextColor, 0.10);
            palette.MutedColor = Blend(tint, palette.MutedColor, 0.14);
            palette.InputBackColor = Blend(tint, palette.InputBackColor, 0.025);
            palette.FieldBorderColor = Blend(tint, palette.FieldBorderColor, 0.12);

            palette.SecondaryBackColor = Blend(tint, palette.SecondaryBackColor, 0.03);
            palette.SecondaryHoverColor = Blend(tint, palette.SecondaryHoverColor, 0.06);
            palette.SecondaryPressedColor = Blend(tint, palette.SecondaryPressedColor, 0.09);
            palette.SecondaryBorderColor = Blend(tint, palette.SecondaryBorderColor, 0.12);
            palette.SecondaryTextColor = Blend(tint, palette.SecondaryTextColor, 0.10);

            palette.NavInactiveColor = Blend(tint, palette.NavInactiveColor, 0.12);
            palette.CloseIconColor = Blend(tint, palette.CloseIconColor, 0.15);
            palette.CloseDisabledIconColor = Blend(tint, palette.CloseDisabledIconColor, 0.12);

            palette.CheckUncheckedTop = Blend(tint, palette.CheckUncheckedTop, 0.025);
            palette.CheckUncheckedBottom = Blend(tint, palette.CheckUncheckedBottom, 0.06);
            palette.CheckUncheckedBorder = Blend(tint, palette.CheckUncheckedBorder, 0.14);
            palette.CheckUncheckedDisabledTop = Blend(tint, palette.CheckUncheckedDisabledTop, 0.03);
            palette.CheckUncheckedDisabledBottom = Blend(tint, palette.CheckUncheckedDisabledBottom, 0.04);
            palette.CheckUncheckedDisabledBorder = Blend(tint, palette.CheckUncheckedDisabledBorder, 0.08);
            palette.CheckDisabledText = Blend(tint, palette.CheckDisabledText, 0.12);

            palette.ArrowIconColor = Blend(tint, palette.ArrowIconColor, 0.12);
            palette.ArrowDisabledColor = Blend(tint, palette.ArrowDisabledColor, 0.10);
            palette.ScrollThumbColor = Blend(tint, palette.ScrollThumbColor, 0.12);
            palette.ScrollThumbHoverColor = Blend(tint, palette.ScrollThumbHoverColor, 0.14);
            palette.ScrollTrackColor = Blend(tint, palette.ScrollTrackColor, 0.06);
            palette.TrackLineColor = Blend(tint, palette.TrackLineColor, 0.12);
            palette.TrackThumbFill = Blend(tint, palette.TrackThumbFill, 0.03);
            palette.TrackThumbBorder = Blend(tint, palette.TrackThumbBorder, 0.14);

            palette.TipBackColor = Blend(tint, palette.TipBackColor, 0.03);
            palette.TipTextColor = Blend(tint, palette.TipTextColor, 0.10);
            palette.TipBorderColor = Blend(tint, palette.TipBorderColor, 0.12);

            palette.LogBackgroundColor = Blend(tint, palette.LogBackgroundColor, 0.02);
            palette.LogHeaderLineColor = Blend(tint, palette.LogHeaderLineColor, 0.12);
            palette.LogTimeColor = Blend(tint, palette.LogTimeColor, 0.12);
            palette.LogCategoryColor = Blend(tint, palette.LogCategoryColor, 0.14);
            palette.LogHoverColor = Blend(tint, palette.LogHoverColor, 0.06);
            palette.LogChipBackColor = Blend(tint, palette.LogChipBackColor, 0.05);
            palette.LogChipBorderColor = Blend(tint, palette.LogChipBorderColor, 0.12);
            palette.LogSearchBackColor = Blend(tint, palette.LogSearchBackColor, 0.025);
            palette.LogChipAllColor = Blend(tint, palette.LogChipAllColor, 0.10);
            palette.LogLevelDebugColor = Blend(tint, palette.LogLevelDebugColor, 0.12);
            palette.LogLevelTraceColor = Blend(tint, palette.LogLevelTraceColor, 0.12);
            palette.LogPlainLevelColor = Blend(tint, palette.LogPlainLevelColor, 0.12);
            palette.LogMessagePlainColor = Blend(tint, palette.LogMessagePlainColor, 0.10);
            palette.LogMessageDebugColor = Blend(tint, palette.LogMessageDebugColor, 0.12);
            palette.LogMessageTraceColor = Blend(tint, palette.LogMessageTraceColor, 0.12);
            palette.LogHeaderTextColor = palette.MutedColor;

            palette.InfoColor = ink;
            palette.LinkHoverColor = WithBlack(ink, 0.18);
            palette.NavActiveColor = ink;
            palette.NavHoverColor = ink;

            palette.ActionBackColor = raw;
            palette.ActionTextColor = lightAccent ? palette.TextColor : Color.White;
            palette.ActionHoverColor = lightAccent ? WithBlack(raw, 0.06) : WithWhite(raw, 0.10);
            palette.ActionPressedColor = WithBlack(raw, lightAccent ? 0.14 : 0.18);
            palette.ActionBorderColor = WithBlack(raw, lightAccent ? 0.20 : 0.15);

            palette.ToggleBackColor = WithWhite(raw, 0.82);
            palette.ToggleHoverColor = WithWhite(raw, 0.75);
            palette.TogglePressedColor = WithWhite(raw, 0.68);
            palette.ToggleBorderColor = ink;
            palette.ToggleTextColor = ink;

            palette.HeaderButtonHoverBack = Color.FromArgb(18, ink.R, ink.G, ink.B);
            palette.HeaderButtonHoverIcon = ink;

            palette.CheckAccent = ink;
            palette.CheckCheckedTop = WithWhite(raw, 0.28);
            palette.CheckCheckedBottom = raw;
            palette.CheckCheckedHoverTop = WithWhite(raw, 0.38);
            palette.CheckCheckedHoverBottom = WithWhite(raw, 0.08);
            palette.CheckCheckedDisabledTop = Blend(WithWhite(raw, 0.45), palette.WindowBackColor, 0.45);
            palette.CheckCheckedDisabledBottom = Blend(WithWhite(raw, 0.35), palette.WindowBackColor, 0.38);
            palette.CheckCheckedDisabledBorder = Blend(ink, palette.WindowBackColor, 0.45);
            palette.CheckCheckedDisabledTick = Color.FromArgb(240, 244, 248);
            palette.CheckTickColor = lightAccent ? palette.TextColor : Color.White;
            palette.CheckUncheckedHoverBottom = WithWhite(raw, 0.92);

            palette.ArrowAccentColor = ink;
            palette.ArrowHoverBackColor = ink;

            palette.TrackActiveColor = ink;
            palette.TrackFocusColor = ink;

            palette.LogSelectedColor = WithWhite(ink, 0.82);
            palette.LogChipActiveBackColor = WithWhite(ink, 0.82);
            palette.LogChipHoverColor = WithWhite(ink, 0.90);
            palette.LogLatestBackColor = WithWhite(ink, 0.82);
            palette.LogLatestBorderColor = ink;
            palette.LogLevelInfoColor = ink;
            palette.LogMessageInfoColor = WithBlack(ink, 0.15);
        }

        private static void ApplyAccentDark(ThemePalette palette, Color accent)
        {
            Color raw = accent;
            double brightness = raw.GetBrightness();
            Color bright = brightness < 0.68
                ? WithWhite(raw, (0.68 - brightness) / Math.Max(0.01, 1.0 - brightness))
                : raw;
            Color tint = raw;
            Color softText = Blend(bright, Color.White, 0.10);

            palette.WindowBackColor = Blend(tint, palette.WindowBackColor, 0.12);
            palette.HeaderTopColor = Blend(tint, palette.HeaderTopColor, 0.22);
            palette.HeaderBottomColor = Blend(tint, palette.HeaderBottomColor, 0.22);
            palette.HeaderBorderColor = Blend(tint, palette.HeaderBorderColor, 0.16);
            palette.HeaderTextColor = softText;
            palette.HeadingColor = softText;
            palette.TextColor = Blend(bright, palette.TextColor, 0.12);
            palette.MutedColor = Blend(bright, palette.MutedColor, 0.14);
            palette.InputBackColor = Blend(tint, palette.InputBackColor, 0.12);
            palette.FieldBorderColor = Blend(tint, palette.FieldBorderColor, 0.20);

            palette.SecondaryBackColor = Blend(tint, palette.SecondaryBackColor, 0.14);
            palette.SecondaryHoverColor = Blend(tint, palette.SecondaryHoverColor, 0.18);
            palette.SecondaryPressedColor = Blend(tint, palette.SecondaryPressedColor, 0.12);
            palette.SecondaryBorderColor = Blend(tint, palette.SecondaryBorderColor, 0.20);
            palette.SecondaryTextColor = Blend(bright, palette.SecondaryTextColor, 0.12);

            palette.NavActiveColor = softText;
            palette.NavHoverColor = softText;
            palette.LinkHoverColor = softText;
            palette.CloseIconColor = Blend(bright, palette.CloseIconColor, 0.12);
            palette.CloseDisabledIconColor = Blend(bright, palette.CloseDisabledIconColor, 0.10);
            palette.HeaderButtonHoverBack = Color.FromArgb(30, bright.R, bright.G, bright.B);
            palette.HeaderButtonHoverIcon = softText;

            palette.CheckUncheckedTop = Blend(tint, palette.CheckUncheckedTop, 0.18);
            palette.CheckUncheckedBottom = Blend(tint, palette.CheckUncheckedBottom, 0.14);
            palette.CheckUncheckedHoverTop = Blend(tint, palette.CheckUncheckedHoverTop, 0.22);
            palette.CheckUncheckedHoverBottom = Blend(tint, palette.CheckUncheckedHoverBottom, 0.16);
            palette.CheckUncheckedBorder = Blend(tint, palette.CheckUncheckedBorder, 0.22);
            palette.CheckUncheckedDisabledTop = Blend(tint, palette.CheckUncheckedDisabledTop, 0.12);
            palette.CheckUncheckedDisabledBottom = Blend(tint, palette.CheckUncheckedDisabledBottom, 0.10);
            palette.CheckUncheckedDisabledBorder = Blend(tint, palette.CheckUncheckedDisabledBorder, 0.16);
            palette.CheckDisabledText = Blend(bright, palette.CheckDisabledText, 0.12);

            palette.ArrowIconColor = Blend(bright, palette.ArrowIconColor, 0.10);
            palette.ArrowDisabledColor = Blend(bright, palette.ArrowDisabledColor, 0.10);
            palette.ScrollThumbColor = Blend(tint, palette.ScrollThumbColor, 0.25);
            palette.ScrollThumbHoverColor = Blend(tint, palette.ScrollThumbHoverColor, 0.25);
            palette.ScrollTrackColor = Blend(tint, palette.ScrollTrackColor, 0.14);
            palette.TrackLineColor = Blend(tint, palette.TrackLineColor, 0.20);
            palette.TrackThumbFill = Blend(bright, palette.TrackThumbFill, 0.08);

            palette.TipBackColor = Blend(tint, palette.TipBackColor, 0.16);
            palette.TipTextColor = Blend(bright, palette.TipTextColor, 0.10);
            palette.TipBorderColor = Blend(bright, palette.TipBorderColor, 0.25);

            palette.LogBackgroundColor = Blend(tint, palette.LogBackgroundColor, 0.10);
            palette.LogHeaderLineColor = Blend(tint, palette.LogHeaderLineColor, 0.18);
            palette.LogTimeColor = Blend(bright, palette.LogTimeColor, 0.12);
            palette.LogCategoryColor = Blend(bright, palette.LogCategoryColor, 0.12);
            palette.LogHoverColor = Blend(tint, palette.LogHoverColor, 0.14);
            palette.LogChipBackColor = Blend(tint, palette.LogChipBackColor, 0.14);
            palette.LogChipBorderColor = Blend(tint, palette.LogChipBorderColor, 0.20);
            palette.LogChipAllColor = Blend(bright, palette.LogChipAllColor, 0.12);
            palette.LogLevelDebugColor = Blend(bright, palette.LogLevelDebugColor, 0.12);
            palette.LogLevelTraceColor = Blend(bright, palette.LogLevelTraceColor, 0.12);
            palette.LogPlainLevelColor = Blend(bright, palette.LogPlainLevelColor, 0.12);
            palette.LogMessagePlainColor = Blend(bright, palette.LogMessagePlainColor, 0.12);
            palette.LogMessageDebugColor = Blend(bright, palette.LogMessageDebugColor, 0.12);
            palette.LogMessageTraceColor = Blend(bright, palette.LogMessageTraceColor, 0.12);
            palette.LogHeaderTextColor = palette.MutedColor;

            palette.InfoColor = bright;

            palette.ActionBackColor = Blend(bright, Color.FromArgb(30, 42, 54), 0.28);
            palette.ActionHoverColor = Blend(bright, Color.FromArgb(30, 42, 54), 0.42);
            palette.ActionPressedColor = Blend(bright, Color.FromArgb(20, 28, 38), 0.20);
            palette.ActionBorderColor = Blend(bright, Color.FromArgb(20, 28, 38), 0.42);
            palette.ActionTextColor = Color.White;

            palette.ToggleBackColor = Blend(bright, Color.FromArgb(30, 42, 54), 0.35);
            palette.ToggleHoverColor = Blend(bright, Color.FromArgb(30, 42, 54), 0.48);
            palette.TogglePressedColor = Blend(bright, Color.FromArgb(30, 42, 54), 0.28);
            palette.ToggleBorderColor = bright;
            palette.ToggleTextColor = Color.White;

            palette.CheckAccent = bright;
            palette.CheckCheckedTop = Blend(bright, Color.White, 0.82);
            palette.CheckCheckedBottom = Blend(bright, Color.Black, 0.58);
            palette.CheckCheckedHoverTop = WithWhite(palette.CheckCheckedTop, 0.08);
            palette.CheckCheckedHoverBottom = WithWhite(palette.CheckCheckedBottom, 0.08);
            palette.CheckCheckedDisabledTop = Blend(bright, Color.FromArgb(40, 50, 62), 0.32);
            palette.CheckCheckedDisabledBottom = Blend(bright, Color.FromArgb(28, 36, 46), 0.24);
            palette.CheckCheckedDisabledBorder = Blend(bright, Color.FromArgb(40, 50, 62), 0.42);
            palette.CheckCheckedDisabledTick = Color.FromArgb(145, 156, 169);
            palette.CheckTickColor = Color.White;

            palette.ArrowAccentColor = bright;
            palette.ArrowHoverBackColor = bright;

            palette.TrackActiveColor = bright;
            palette.TrackFocusColor = bright;
            palette.TrackThumbBorder = Blend(bright, Color.FromArgb(30, 42, 54), 0.55);

            palette.LogSelectedColor = Blend(bright, Color.FromArgb(26, 32, 40), 0.22);
            palette.LogChipActiveBackColor = Blend(bright, Color.FromArgb(26, 32, 40), 0.24);
            palette.LogChipHoverColor = Blend(bright, Color.FromArgb(26, 32, 40), 0.12);
            palette.LogLatestBackColor = Blend(bright, Color.FromArgb(26, 32, 40), 0.30);
            palette.LogLatestBorderColor = bright;
            palette.LogLevelInfoColor = bright;
            palette.LogMessageInfoColor = WithWhite(bright, 0.35);
        }

        private static Color Blend(Color color, Color background, double amount)
        {
            amount = Math.Max(0.0, Math.Min(1.0, amount));
            return Color.FromArgb(
                (int)Math.Round(color.R * amount + background.R * (1.0 - amount)),
                (int)Math.Round(color.G * amount + background.G * (1.0 - amount)),
                (int)Math.Round(color.B * amount + background.B * (1.0 - amount)));
        }

        private static Color WithWhite(Color color, double amount)
        {
            return Blend(Color.White, color, amount);
        }

        private static Color WithBlack(Color color, double amount)
        {
            return Blend(Color.Black, color, amount);
        }
    }
}
