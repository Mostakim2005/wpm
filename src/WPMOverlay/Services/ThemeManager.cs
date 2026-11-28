using System;
using System.Windows.Media;
using WpfApplication = System.Windows.Application;
using WpfColor = System.Windows.Media.Color;
using WpfColorConverter = System.Windows.Media.ColorConverter;
using WPMOverlay.Models;

namespace WPMOverlay.Services
{
    public readonly record struct ThemeTokens(
        WpfColor Background,
        WpfColor WindowBackground,
        WpfColor Border,
        WpfColor Accent,
        WpfColor Highlight,
        WpfColor Danger,
        WpfColor TextPrimary,
        WpfColor TextSecondary,
        WpfColor Surface,
        WpfColor SurfaceElevated,
        WpfColor InputBackground,
        WpfColor TextOnAccent,
        WpfColor TextOnHighlight,
        WpfColor Divider);

    public static class ThemeManager
    {
        private static readonly WpfColor DarkInk = WpfColor.FromRgb(15, 23, 42);    // #0F172A
        private static readonly WpfColor LightInk = WpfColor.FromRgb(255, 255, 255); // #FFFFFF

        private static SolidColorBrush CreateFrozenBrush(WpfColor color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private static double ChannelToLinear(byte channel)
        {
            double s = channel / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        public static double GetRelativeLuminance(WpfColor c)
        {
            return (0.2126 * ChannelToLinear(c.R))
                 + (0.7152 * ChannelToLinear(c.G))
                 + (0.0722 * ChannelToLinear(c.B));
        }

        public static double ComputeContrastRatio(WpfColor a, WpfColor b)
        {
            double l1 = GetRelativeLuminance(a);
            double l2 = GetRelativeLuminance(b);
            double lighter = Math.Max(l1, l2);
            double darker = Math.Min(l1, l2);
            return (lighter + 0.05) / (darker + 0.05);
        }

        public static WpfColor PickBestForeground(WpfColor background)
        {
            WpfColor opaqueBg = WpfColor.FromRgb(background.R, background.G, background.B);
            return ComputeContrastRatio(DarkInk, opaqueBg) >= ComputeContrastRatio(LightInk, opaqueBg)
                ? DarkInk
                : LightInk;
        }

        public static WpfColor EnsureContrast(WpfColor foreground, WpfColor background, double minRatio = 4.5)
        {
            WpfColor opaqueBg = WpfColor.FromRgb(background.R, background.G, background.B);
            WpfColor opaqueFg = WpfColor.FromRgb(foreground.R, foreground.G, foreground.B);
            if (ComputeContrastRatio(opaqueFg, opaqueBg) >= minRatio)
            {
                return foreground;
            }

            WpfColor target = GetRelativeLuminance(opaqueBg) > 0.179 ? DarkInk : LightInk;
            for (int step = 1; step <= 20; step++)
            {
                double t = step / 20.0;
                WpfColor candidate = WpfColor.FromArgb(
                    foreground.A,
                    (byte)Math.Round(opaqueFg.R + (target.R - opaqueFg.R) * t),
                    (byte)Math.Round(opaqueFg.G + (target.G - opaqueFg.G) * t),
                    (byte)Math.Round(opaqueFg.B + (target.B - opaqueFg.B) * t));
                if (ComputeContrastRatio(WpfColor.FromRgb(candidate.R, candidate.G, candidate.B), opaqueBg) >= minRatio)
                {
                    return candidate;
                }
            }

            return target;
        }

        public static ThemeTokens ComputeTokens(AppSettings settings)
        {
            var bg = (WpfColor)WpfColorConverter.ConvertFromString(settings.BackgroundHex);
            var border = (WpfColor)WpfColorConverter.ConvertFromString(settings.BorderHex);
            var accent = (WpfColor)WpfColorConverter.ConvertFromString(settings.AccentHex);
            var textPrimary = (WpfColor)WpfColorConverter.ConvertFromString(settings.TextPrimaryHex);
            var textSecondary = (WpfColor)WpfColorConverter.ConvertFromString(settings.TextSecondaryHex);
            var highlight = (WpfColor)WpfColorConverter.ConvertFromString(settings.HighlightHex);

            WpfColor opaqueWindowBg = WpfColor.FromRgb(bg.R, bg.G, bg.B);
            bool isLightMode = GetRelativeLuminance(opaqueWindowBg) > 0.179;

            WpfColor surface;
            WpfColor surfaceElevated;
            WpfColor inputBg;
            WpfColor divider;

            if (isLightMode)
            {
                surface = WpfColor.FromRgb(255, 255, 255);
                surfaceElevated = WpfColor.FromRgb(226, 232, 240);
                inputBg = WpfColor.FromRgb(255, 255, 255);
                divider = WpfColor.FromArgb(140, 148, 163, 184);
            }
            else
            {
                surface = WpfColor.FromRgb(
                    (byte)Math.Min(255, bg.R + 10),
                    (byte)Math.Min(255, bg.G + 12),
                    (byte)Math.Min(255, bg.B + 16));
                surfaceElevated = WpfColor.FromRgb(
                    (byte)Math.Min(255, bg.R + 20),
                    (byte)Math.Min(255, bg.G + 24),
                    (byte)Math.Min(255, bg.B + 32));
                inputBg = surface;
                divider = WpfColor.FromArgb(110, border.R, border.G, border.B);
            }

            textPrimary = EnsureContrast(textPrimary, surfaceElevated, 4.5);
            textPrimary = EnsureContrast(textPrimary, opaqueWindowBg, 4.5);
            textSecondary = EnsureContrast(textSecondary, surfaceElevated, 4.5);
            textSecondary = EnsureContrast(textSecondary, opaqueWindowBg, 4.5);

            WpfColor textOnAccent = PickBestForeground(accent);
            WpfColor textOnHighlight = PickBestForeground(highlight);

            WpfColor danger = isLightMode
                ? WpfColor.FromRgb(185, 28, 28)
                : WpfColor.FromRgb(248, 113, 113);
            danger = EnsureContrast(danger, surfaceElevated, 4.5);

            return new ThemeTokens(
                bg, opaqueWindowBg, border, accent, highlight, danger,
                textPrimary, textSecondary, surface, surfaceElevated, inputBg,
                textOnAccent, textOnHighlight, divider);
        }

        public static void ApplyTheme(AppSettings settings)
        {
            if (WpfApplication.Current == null) return;

            try
            {
                var tokens = ComputeTokens(settings);
                var res = WpfApplication.Current.Resources;
                res["AppBackgroundBrush"] = CreateFrozenBrush(tokens.Background);
                res["AppWindowBackgroundBrush"] = CreateFrozenBrush(tokens.WindowBackground);
                res["AppBorderBrush"] = CreateFrozenBrush(tokens.Border);
                res["AppAccentBrush"] = CreateFrozenBrush(tokens.Accent);
                res["AppHighlightBrush"] = CreateFrozenBrush(tokens.Highlight);
                res["AppDangerBrush"] = CreateFrozenBrush(tokens.Danger);
                res["AppTextPrimaryBrush"] = CreateFrozenBrush(tokens.TextPrimary);
                res["AppTextSecondaryBrush"] = CreateFrozenBrush(tokens.TextSecondary);
                res["AppSurfaceBrush"] = CreateFrozenBrush(tokens.Surface);
                res["AppSurfaceElevatedBrush"] = CreateFrozenBrush(tokens.SurfaceElevated);
                res["AppInputBackgroundBrush"] = CreateFrozenBrush(tokens.InputBackground);
                res["AppTextOnAccentBrush"] = CreateFrozenBrush(tokens.TextOnAccent);
                res["AppTextOnHighlightBrush"] = CreateFrozenBrush(tokens.TextOnHighlight);
                res["AppDividerBrush"] = CreateFrozenBrush(tokens.Divider);
            }
            catch (Exception ex)
            {
                AppLogger.LogError("ThemeManager.ApplyTheme", ex);
            }
        }
    }
}
