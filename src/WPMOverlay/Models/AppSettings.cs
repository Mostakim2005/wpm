using System;
using System.Text.RegularExpressions;

namespace WPMOverlay.Models
{
    public class AppSettings
    {
        private static readonly Regex HexColorRegex = new(@"^#([0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$", RegexOptions.Compiled);

        public int SchemaVersion { get; set; } = 2;

        public string ThemePreset { get; set; } = "CyberDark";

        // Color Tokens (aligned with CyberDark preset)
        public string BackgroundHex { get; set; } = "#EE12141A"; // Deep Charcoal with 93% opacity
        public string BorderHex { get; set; } = "#2563EB";       // Vibrant Blue border
        public string AccentHex { get; set; } = "#38BDF8";       // Sky Blue (high contrast accent)
        public string TextPrimaryHex { get; set; } = "#F8FAFC";  // Slate 50
        public string TextSecondaryHex { get; set; } = "#94A3B8";// Slate 400
        public string HighlightHex { get; set; } = "#10B981";    // Emerald Green for high metrics

        // Dimensions and Opacity
        public double WindowOpacity { get; set; } = 0.95;
        public double ScaleFactor { get; set; } = 1.0;
        public double? PositionX { get; set; } = null; // null means default positioning (allows negative multi-monitor coordinates)
        public double? PositionY { get; set; } = null;

        // Auto-Hide & HUD Display Modes
        public bool AutoHideEnabled { get; set; } = true;
        public double AutoHideDelaySeconds { get; set; } = 4.0;
        public bool MinimalMode { get; set; } = false;
        public bool SmoothCounter { get; set; } = true;
        public bool ShowWpmSuffix { get; set; } = true;
        public bool ClickThroughEnabled { get; set; } = false;

        // Metric Toggles
        public bool Show15s { get; set; } = true;
        public bool Show30s { get; set; } = true;
        public bool Show60s { get; set; } = true;
        public bool Show5m { get; set; } = true;
        public bool ShowTop { get; set; } = true;
        public bool ShowAvg { get; set; } = true;
        public bool ShowLast { get; set; } = true;

        // General & Hotkeys
        public bool AlwaysOnTop { get; set; } = true;
        public bool StartWithWindows { get; set; } = false;
        public bool GlobalHotkeyEnabled { get; set; } = true;
        public double ErrorPenaltyMultiplier { get; set; } = 1.0; // Net WPM penalty multiplier

        public static AppSettings CreateDefault()
        {
            return new AppSettings();
        }

        public AppSettings Clone()
        {
            var copy = new AppSettings();
            copy.CopyFrom(this);
            return copy;
        }

        public void CopyFrom(AppSettings source)
        {
            SchemaVersion = source.SchemaVersion;
            ThemePreset = source.ThemePreset;
            BackgroundHex = source.BackgroundHex;
            BorderHex = source.BorderHex;
            AccentHex = source.AccentHex;
            TextPrimaryHex = source.TextPrimaryHex;
            TextSecondaryHex = source.TextSecondaryHex;
            HighlightHex = source.HighlightHex;
            WindowOpacity = source.WindowOpacity;
            ScaleFactor = source.ScaleFactor;
            PositionX = source.PositionX;
            PositionY = source.PositionY;
            AutoHideEnabled = source.AutoHideEnabled;
            AutoHideDelaySeconds = source.AutoHideDelaySeconds;
            MinimalMode = source.MinimalMode;
            SmoothCounter = source.SmoothCounter;
            ShowWpmSuffix = source.ShowWpmSuffix;
            ClickThroughEnabled = source.ClickThroughEnabled;
            Show15s = source.Show15s;
            Show30s = source.Show30s;
            Show60s = source.Show60s;
            Show5m = source.Show5m;
            ShowTop = source.ShowTop;
            ShowAvg = source.ShowAvg;
            ShowLast = source.ShowLast;
            AlwaysOnTop = source.AlwaysOnTop;
            StartWithWindows = source.StartWithWindows;
            GlobalHotkeyEnabled = source.GlobalHotkeyEnabled;
            ErrorPenaltyMultiplier = source.ErrorPenaltyMultiplier;
        }

        public void Sanitize()
        {
            var defaults = CreateDefault();

            if (SchemaVersion < 1)
                SchemaVersion = defaults.SchemaVersion;

            if (string.IsNullOrWhiteSpace(ThemePreset))
                ThemePreset = defaults.ThemePreset;

            BackgroundHex = IsValidHexColor(BackgroundHex) ? BackgroundHex : defaults.BackgroundHex;
            BorderHex = IsValidHexColor(BorderHex) ? BorderHex : defaults.BorderHex;
            AccentHex = IsValidHexColor(AccentHex) ? AccentHex : defaults.AccentHex;
            TextPrimaryHex = IsValidHexColor(TextPrimaryHex) ? TextPrimaryHex : defaults.TextPrimaryHex;
            TextSecondaryHex = IsValidHexColor(TextSecondaryHex) ? TextSecondaryHex : defaults.TextSecondaryHex;
            HighlightHex = IsValidHexColor(HighlightHex) ? HighlightHex : defaults.HighlightHex;

            WindowOpacity = double.IsFinite(WindowOpacity) ? Math.Clamp(WindowOpacity, 0.2, 1.0) : defaults.WindowOpacity;
            ScaleFactor = double.IsFinite(ScaleFactor) ? Math.Clamp(ScaleFactor, 0.5, 2.0) : defaults.ScaleFactor;
            AutoHideDelaySeconds = double.IsFinite(AutoHideDelaySeconds) ? Math.Clamp(AutoHideDelaySeconds, 1.0, 15.0) : defaults.AutoHideDelaySeconds;
            ErrorPenaltyMultiplier = double.IsFinite(ErrorPenaltyMultiplier) ? Math.Clamp(ErrorPenaltyMultiplier, 0.5, 2.0) : defaults.ErrorPenaltyMultiplier;

            if (PositionX.HasValue && !double.IsFinite(PositionX.Value)) PositionX = null;
            if (PositionY.HasValue && !double.IsFinite(PositionY.Value)) PositionY = null;
        }

        public static bool IsValidHexColor(string? value)
        {
            return !string.IsNullOrWhiteSpace(value) && HexColorRegex.IsMatch(value);
        }

        public void ApplyThemePreset(string preset)
        {
            ThemePreset = preset;
            switch (preset)
            {
                case "LightBlue":
                    BackgroundHex = "#F5F0F6FC"; // Crisp Ice Blue
                    BorderHex = "#38BDF8";       // Sky Blue edge
                    AccentHex = "#0369A1";       // WCAG AA Deep Ocean Blue (5.96:1 on white / with white text)
                    TextPrimaryHex = "#0F172A";  // Dark Slate
                    TextSecondaryHex = "#475569";// Medium Slate
                    HighlightHex = "#047857";    // WCAG AA Forest Emerald (5.48:1 with white text)
                    break;

                case "Glassmorphism":
                    BackgroundHex = "#BA1E293B"; // Translucent Frosted Glass (73% alpha)
                    BorderHex = "#60A5FA";       // Radiant Edge Glow
                    AccentHex = "#38BDF8";       // Electric Cyan
                    TextPrimaryHex = "#FFFFFF";  // Pure White
                    TextSecondaryHex = "#CBD5E1";// Frosted Mist
                    HighlightHex = "#4ADE80";    // Bright Lime
                    break;

                case "Obsidian":
                    BackgroundHex = "#F01E1E22"; // Graphite Vault
                    BorderHex = "#3E3E48";       // Cool Zinc
                    AccentHex = "#818CF8";       // Soft Indigo
                    TextPrimaryHex = "#F4F4F5";  // Crisp White
                    TextSecondaryHex = "#A1A1AA";// Muted Zinc
                    HighlightHex = "#A78BFA";    // Violet Glow
                    break;

                case "Material3Cyan":
                    BackgroundHex = "#EE19222E"; // M3 Tonal Surface
                    BorderHex = "#0284C7";       // M3 Primary Container Stroke
                    AccentHex = "#38BDF8";       // M3 Primary Cyan
                    TextPrimaryHex = "#E2E8F0";  // On-Surface White
                    TextSecondaryHex = "#CBD5E1";// WCAG AA On-Surface Variant
                    HighlightHex = "#34D399";    // M3 Tertiary Mint
                    break;

                case "CyberpunkNeon":
                    BackgroundHex = "#EE110E1F"; // Deep Neon Plum
                    BorderHex = "#F43F5E";       // Hot Rose
                    AccentHex = "#FB7185";       // WCAG AA Neon Rose (high contrast with dark text & dark surface)
                    TextPrimaryHex = "#FFF1F2";  // Blush White
                    TextSecondaryHex = "#FDA4AF";// Soft Rose
                    HighlightHex = "#F59E0B";    // Neon Amber
                    break;

                case "OLEDMinimal":
                    BackgroundHex = "#F8000000"; // Absolute Black
                    BorderHex = "#27272A";       // Subtle Zinc Edge
                    AccentHex = "#E4E4E7";       // Platinum
                    TextPrimaryHex = "#FFFFFF";  // Pure White
                    TextSecondaryHex = "#A1A1AA";// WCAG AA Silver-Gray
                    HighlightHex = "#A1A1AA";    // Silver
                    break;

                case "MidnightBlue":
                    BackgroundHex = "#F00F172A"; // Navy Sapphire
                    BorderHex = "#1E293B";       // Slate Blue Edge
                    AccentHex = "#38BDF8";       // Sky Blue
                    TextPrimaryHex = "#F8FAFC";  // Bright Slate
                    TextSecondaryHex = "#94A3B8";// WCAG AA Slate Secondary
                    HighlightHex = "#34D399";    // Mint Green
                    break;

                case "EmeraldTerminal":
                    BackgroundHex = "#F0051B11"; // Hacker Dark Green
                    BorderHex = "#064E3B";       // Deep Pine
                    AccentHex = "#10B981";       // Emerald Mint
                    TextPrimaryHex = "#ECFDF5";  // Phosphor Green
                    TextSecondaryHex = "#6EE7B7";// Soft Matrix
                    HighlightHex = "#34D399";    // Neon Lime
                    break;

                case "CyberDark":
                default:
                    BackgroundHex = "#EE12141A"; // Balanced Slate
                    BorderHex = "#2563EB";       // Vibrant Blue
                    AccentHex = "#38BDF8";       // Cyan
                    TextPrimaryHex = "#F8FAFC";  // Light Gray
                    TextSecondaryHex = "#94A3B8";// Muted Gray
                    HighlightHex = "#10B981";    // Emerald
                    break;
            }
        }
    }
}
