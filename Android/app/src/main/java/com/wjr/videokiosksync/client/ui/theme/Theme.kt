package com.wjr.videokiosksync.client.ui.theme

import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.Immutable
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.graphics.Color

/**
 * Paleta Notion Document Dark/Light em paridade com Shared/Theme.cs (Windows).
 */
@Immutable
data class VksColors(
    val isDark: Boolean,
    val background: Color,
    val backgroundBottom: Color,
    val panel: Color,
    val panelAlt: Color,
    val heroPanel: Color,
    val heroPanelBottom: Color,
    val heroBorder: Color,
    val border: Color,
    val divider: Color,
    val text: Color,
    val textSecondary: Color,
    val textMuted: Color,
    val neutral: Color,
    val neutralHover: Color,
    val neutralBorder: Color,
    val accent: Color,
    val accentText: Color,
    val danger: Color,
    val dangerButton: Color,
    val dangerTint: Color,
    val success: Color,
    val successTint: Color,
    val warning: Color,
    val warningTint: Color,
    val inputBackground: Color,
    val inputBorder: Color,
    val rowHover: Color,
    val rowSelected: Color,
    val offlineBannerBg: Color,
    val offlineBannerFg: Color,
    val offlineBannerBorder: Color,
    val observerBannerBg: Color,
    val observerBannerFg: Color,
    val observerBannerBorder: Color,
    val favoriteStar: Color
)

val DarkVksPalette = VksColors(
    isDark = true,
    background = Color(0xFF191919),
    backgroundBottom = Color(0xFF191919),
    panel = Color(0xFF202020),
    panelAlt = Color(0xFF272725),
    heroPanel = Color(0xFF222220),
    heroPanelBottom = Color(0xFF222220),
    heroBorder = Color(0xFF4A4844),
    border = Color(0xFF33322F),
    divider = Color(0xFF2F2E2B),
    text = Color(0xFFE6E5E1),
    textSecondary = Color(0xFFB3B1AA),
    textMuted = Color(0xFF827F78),
    neutral = Color(0xFF2A2A28),
    neutralHover = Color(0xFF343330),
    neutralBorder = Color(0xFF4A4844),
    accent = Color(0xFF5CC4E8),
    accentText = Color(0xFF102833),
    danger = Color(0xFFEB5757),
    dangerButton = Color(0xFFB92D2D),
    dangerTint = Color(0x1EEB5757),
    success = Color(0xFF2DA48E),
    successTint = Color(0x1E2DA48E),
    warning = Color(0xFFF2994A),
    warningTint = Color(0x1EF2994A),
    inputBackground = Color(0xFF191919),
    inputBorder = Color(0xFF403E3A),
    rowHover = Color(0x12E6E5E1),
    rowSelected = Color(0x225CC4E8),
    offlineBannerBg = Color(0xFF2A1818),
    offlineBannerFg = Color(0xFFFCD2D2),
    offlineBannerBorder = Color(0x78EB5757),
    observerBannerBg = Color(0xFF2B2112),
    observerBannerFg = Color(0xFFFDE6B4),
    observerBannerBorder = Color(0x78F2994A),
    favoriteStar = Color(0xFFEAB308)
)

val LightVksPalette = VksColors(
    isDark = false,
    background = Color(0xFFF9F8F6),
    backgroundBottom = Color(0xFFF7F6F3),
    panel = Color(0xFFFFFFFF),
    panelAlt = Color(0xFFF7F6F3),
    heroPanel = Color(0xFFFFFFFF),
    heroPanelBottom = Color(0xFFFCFBF9),
    heroBorder = Color(0xFFD4D1CB),
    border = Color(0xFFE9E7E2),
    divider = Color(0xFFE9E7E2),
    text = Color(0xFF37352F),
    textSecondary = Color(0xFF6B6760),
    textMuted = Color(0xFF9B978E),
    neutral = Color(0xFFF7F6F3),
    neutralHover = Color(0xFFEEEEAA),
    neutralBorder = Color(0xFFD4D1CB),
    accent = Color(0xFF2EAADC),
    accentText = Color(0xFFFFFFFF),
    danger = Color(0xFFC93838),
    dangerButton = Color(0xFFC93838),
    dangerTint = Color(0x18E03E3E),
    success = Color(0xFF0F7B6C),
    successTint = Color(0x180F7B6C),
    warning = Color(0xFFB45309),
    warningTint = Color(0x1CD9730D),
    inputBackground = Color(0xFFFFFFFF),
    inputBorder = Color(0xFFD4D1CB),
    rowHover = Color(0x1037352F),
    rowSelected = Color(0x1C2EAADC),
    offlineBannerBg = Color(0xFFFDF2F2),
    offlineBannerFg = Color(0xFF991B1B),
    offlineBannerBorder = Color(0x78C93838),
    observerBannerBg = Color(0xFFFFFBEB),
    observerBannerFg = Color(0xFF78350F),
    observerBannerBorder = Color(0x78B45309),
    favoriteStar = Color(0xFFEAB308)
)

val LocalVksColors = staticCompositionLocalOf { DarkVksPalette }

object VksTheme {
    val colors: VksColors
        @Composable
        get() = LocalVksColors.current
}

@Composable
fun VksTheme(
    darkTheme: Boolean,
    content: @Composable () -> Unit
) {
    val palette = if (darkTheme) DarkVksPalette else LightVksPalette
    val materialScheme = if (darkTheme) {
        darkColorScheme(
            primary = palette.accent,
            onPrimary = palette.accentText,
            background = palette.background,
            onBackground = palette.text,
            surface = palette.panel,
            onSurface = palette.text,
            surfaceVariant = palette.panelAlt,
            onSurfaceVariant = palette.textSecondary,
            outline = palette.border,
            error = palette.dangerButton,
            onError = Color.White
        )
    } else {
        lightColorScheme(
            primary = palette.accent,
            onPrimary = palette.accentText,
            background = palette.background,
            onBackground = palette.text,
            surface = palette.panel,
            onSurface = palette.text,
            surfaceVariant = palette.panelAlt,
            onSurfaceVariant = palette.textSecondary,
            outline = palette.border,
            error = palette.dangerButton,
            onError = Color.White
        )
    }

    CompositionLocalProvider(LocalVksColors provides palette) {
        MaterialTheme(
            colorScheme = materialScheme,
            content = content
        )
    }
}
