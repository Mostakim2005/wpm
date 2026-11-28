using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using WpfButton = System.Windows.Controls.Button;
using WpfColor = System.Windows.Media.Color;
using WpfColorConverter = System.Windows.Media.ColorConverter;
using Forms = System.Windows.Forms;
using WPMOverlay.Models;
using WPMOverlay.Services;

namespace WPMOverlay.Views
{
    public partial class SettingsWindow : Window
    {
        private readonly SettingsService _settingsService;
        private readonly AppSettings _tempSettings;
        private bool _isInitializing = true;

        /// <summary>
        /// Raised when the user previews settings via "Apply Now" or reverts on cancel/close.
        /// Never persists to config.json or Windows Registry until Save &amp; Close.
        /// </summary>
        public event Action<AppSettings>? PreviewSettingsRequested;

        public SettingsWindow(SettingsService settingsService)
        {
            _settingsService = settingsService;

            // TRAP 1: Clone settings to temp BEFORE calling InitializeComponent()
            // to prevent NullReferenceException during XAML slider ValueChanged deserialization
            _tempSettings = _settingsService.CurrentSettings.Clone();

            InitializeComponent();
            _isInitializing = false;

            Loaded += SettingsWindow_Loaded;
            Closing += SettingsWindow_Closing;
        }

        private void SettingsWindow_Loaded(object sender, RoutedEventArgs e)
        {
            _tempSettings.StartWithWindows = StartupManager.IsStartupEnabled();
            PopulateUiFromSettings();
        }

        private void SettingsWindow_Closing(object? sender, CancelEventArgs e)
        {
            if (DialogResult != true)
            {
                // Revert any unconfirmed live theme/overlay preview when closing via Cancel, Escape, X, or Alt+F4
                ThemeManager.ApplyTheme(_settingsService.CurrentSettings);
                PreviewSettingsRequested?.Invoke(_settingsService.CurrentSettings);
            }
        }

        private void PopulateUiFromSettings()
        {
            _isInitializing = true;
            try
            {
                foreach (ComboBoxItem item in CmbPreset.Items)
                {
                    if ((string)item.Tag == _tempSettings.ThemePreset)
                    {
                        CmbPreset.SelectedItem = item;
                        break;
                    }
                }

                PopulateHexBoxes();

                SliderOpacity.Value = _tempSettings.WindowOpacity;
                TxtOpacityVal.Text = $"{Math.Round(_tempSettings.WindowOpacity * 100)}%";

                SliderScale.Value = _tempSettings.ScaleFactor;
                TxtScaleVal.Text = $"{_tempSettings.ScaleFactor:F1}x";

                ChkMiniMode.IsChecked = _tempSettings.MinimalMode;
                ChkSmoothCounter.IsChecked = _tempSettings.SmoothCounter;
                ChkShowWpmSuffix.IsChecked = _tempSettings.ShowWpmSuffix;
                ChkClickThrough.IsChecked = _tempSettings.ClickThroughEnabled;

                ChkAutoHide.IsChecked = _tempSettings.AutoHideEnabled;
                SliderHideDelay.Value = Math.Round(_tempSettings.AutoHideDelaySeconds);
                TxtDelayVal.Text = $"{Math.Round(_tempSettings.AutoHideDelaySeconds)}s";

                Chk15s.IsChecked = _tempSettings.Show15s;
                Chk30s.IsChecked = _tempSettings.Show30s;
                Chk60s.IsChecked = _tempSettings.Show60s;
                Chk5m.IsChecked = _tempSettings.Show5m;
                ChkTop.IsChecked = _tempSettings.ShowTop;
                ChkAvg.IsChecked = _tempSettings.ShowAvg;
                ChkLast.IsChecked = _tempSettings.ShowLast;

                ChkAlwaysOnTop.IsChecked = _tempSettings.AlwaysOnTop;
                ChkStartWindows.IsChecked = _tempSettings.StartWithWindows;
                ChkGlobalHotkeys.IsChecked = _tempSettings.GlobalHotkeyEnabled;

                SliderPenalty.Value = _tempSettings.ErrorPenaltyMultiplier;
                TxtPenaltyVal.Text = $"{_tempSettings.ErrorPenaltyMultiplier:F1}x";

                ThemeManager.ApplyTheme(_tempSettings);
            }
            finally
            {
                _isInitializing = false;
            }
        }

        private void PopulateHexBoxes()
        {
            TxtBgHex.Text = _tempSettings.BackgroundHex;
            TxtBorderHex.Text = _tempSettings.BorderHex;
            TxtAccentHex.Text = _tempSettings.AccentHex;
            TxtHighlightHex.Text = _tempSettings.HighlightHex;
            TxtPrimaryHex.Text = _tempSettings.TextPrimaryHex;
            TxtSecondaryHex.Text = _tempSettings.TextSecondaryHex;
        }

        private void CmbPreset_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing || _tempSettings == null) return;

            if (CmbPreset.SelectedItem is ComboBoxItem selected)
            {
                string preset = (string)selected.Tag;
                _tempSettings.ApplyThemePreset(preset);
                _isInitializing = true;
                try
                {
                    PopulateHexBoxes();
                }
                finally
                {
                    _isInitializing = false;
                }
                ThemeManager.ApplyTheme(_tempSettings);
            }
        }

        private void HexColorBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_isInitializing || _tempSettings == null) return;

            ApplyHexBoxesToTemp();
            ThemeManager.ApplyTheme(_tempSettings);
        }

        private void ApplyHexBoxesToTemp()
        {
            if (AppSettings.IsValidHexColor(TxtBgHex.Text)) _tempSettings.BackgroundHex = TxtBgHex.Text.Trim();
            if (AppSettings.IsValidHexColor(TxtBorderHex.Text)) _tempSettings.BorderHex = TxtBorderHex.Text.Trim();
            if (AppSettings.IsValidHexColor(TxtAccentHex.Text)) _tempSettings.AccentHex = TxtAccentHex.Text.Trim();
            if (AppSettings.IsValidHexColor(TxtHighlightHex.Text)) _tempSettings.HighlightHex = TxtHighlightHex.Text.Trim();
            if (AppSettings.IsValidHexColor(TxtPrimaryHex.Text)) _tempSettings.TextPrimaryHex = TxtPrimaryHex.Text.Trim();
            if (AppSettings.IsValidHexColor(TxtSecondaryHex.Text)) _tempSettings.TextSecondaryHex = TxtSecondaryHex.Text.Trim();
        }

        private void PickColor_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not WpfButton btn || btn.Tag is not string slot) return;

            string currentHex = slot switch
            {
                "Background" => _tempSettings.BackgroundHex,
                "Border" => _tempSettings.BorderHex,
                "Accent" => _tempSettings.AccentHex,
                "Highlight" => _tempSettings.HighlightHex,
                "TextPrimary" => _tempSettings.TextPrimaryHex,
                "TextSecondary" => _tempSettings.TextSecondaryHex,
                _ => _tempSettings.AccentHex
            };

            byte preserveAlpha = 255;
            var initialDrawingColor = System.Drawing.Color.CornflowerBlue;
            try
            {
                var c = (WpfColor)WpfColorConverter.ConvertFromString(currentHex);
                preserveAlpha = c.A;
                initialDrawingColor = System.Drawing.Color.FromArgb(c.R, c.G, c.B);
            }
            catch
            {
            }

            using var dlg = new Forms.ColorDialog
            {
                Color = initialDrawingColor,
                FullOpen = true
            };

            if (dlg.ShowDialog() == Forms.DialogResult.OK)
            {
                var picked = dlg.Color;
                string newHex = slot == "Background" && preserveAlpha < 255
                    ? $"#{preserveAlpha:X2}{picked.R:X2}{picked.G:X2}{picked.B:X2}"
                    : $"#{picked.R:X2}{picked.G:X2}{picked.B:X2}";

                switch (slot)
                {
                    case "Background": TxtBgHex.Text = newHex; break;
                    case "Border": TxtBorderHex.Text = newHex; break;
                    case "Accent": TxtAccentHex.Text = newHex; break;
                    case "Highlight": TxtHighlightHex.Text = newHex; break;
                    case "TextPrimary": TxtPrimaryHex.Text = newHex; break;
                    case "TextSecondary": TxtSecondaryHex.Text = newHex; break;
                }
            }
        }

        private void BtnToggleCustomColors_Click(object sender, RoutedEventArgs e)
        {
            CustomColorsGrid.Visibility = CustomColorsGrid.Visibility == Visibility.Visible
                ? Visibility.Collapsed
                : Visibility.Visible;
        }

        private void BtnPenaltyHelp_Click(object sender, RoutedEventArgs e)
        {
            PenaltyHelpBox.Visibility = PenaltyHelpBox.Visibility == Visibility.Visible
                ? Visibility.Collapsed
                : Visibility.Visible;
        }

        private void SliderOpacity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (TxtOpacityVal != null)
                TxtOpacityVal.Text = $"{Math.Round(e.NewValue * 100)}%";

            if (_isInitializing || _tempSettings == null) return;
            _tempSettings.WindowOpacity = e.NewValue;
        }

        private void SliderScale_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (TxtScaleVal != null)
                TxtScaleVal.Text = $"{e.NewValue:F1}x";

            if (_isInitializing || _tempSettings == null) return;
            _tempSettings.ScaleFactor = e.NewValue;
        }

        private void SliderHideDelay_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (TxtDelayVal != null)
                TxtDelayVal.Text = $"{Math.Round(e.NewValue)}s";

            if (_isInitializing || _tempSettings == null) return;
            _tempSettings.AutoHideDelaySeconds = Math.Round(e.NewValue);
        }

        private void SliderPenalty_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (TxtPenaltyVal != null)
                TxtPenaltyVal.Text = $"{e.NewValue:F1}x";

            if (_isInitializing || _tempSettings == null) return;
            _tempSettings.ErrorPenaltyMultiplier = e.NewValue;
        }

        private void CommitToSettings(AppSettings s)
        {
            ApplyHexBoxesToTemp();

            if (CmbPreset.SelectedItem is ComboBoxItem item)
            {
                s.ThemePreset = (string)item.Tag;
            }

            // Preserve custom hex edits in addition to preset choice (prevents wiping custom hex on save)
            s.BackgroundHex = _tempSettings.BackgroundHex;
            s.BorderHex = _tempSettings.BorderHex;
            s.AccentHex = _tempSettings.AccentHex;
            s.TextPrimaryHex = _tempSettings.TextPrimaryHex;
            s.TextSecondaryHex = _tempSettings.TextSecondaryHex;
            s.HighlightHex = _tempSettings.HighlightHex;

            s.WindowOpacity = SliderOpacity.Value;
            s.ScaleFactor = SliderScale.Value;

            s.MinimalMode = ChkMiniMode.IsChecked == true;
            s.SmoothCounter = ChkSmoothCounter.IsChecked == true;
            s.ShowWpmSuffix = ChkShowWpmSuffix.IsChecked == true;
            s.ClickThroughEnabled = ChkClickThrough.IsChecked == true;

            s.AutoHideEnabled = ChkAutoHide.IsChecked == true;
            s.AutoHideDelaySeconds = Math.Round(SliderHideDelay.Value);

            s.Show15s = Chk15s.IsChecked == true;
            s.Show30s = Chk30s.IsChecked == true;
            s.Show60s = Chk60s.IsChecked == true;
            s.Show5m = Chk5m.IsChecked == true;
            s.ShowTop = ChkTop.IsChecked == true;
            s.ShowAvg = ChkAvg.IsChecked == true;
            s.ShowLast = ChkLast.IsChecked == true;

            s.AlwaysOnTop = ChkAlwaysOnTop.IsChecked == true;
            s.StartWithWindows = ChkStartWindows.IsChecked == true;
            s.GlobalHotkeyEnabled = ChkGlobalHotkeys.IsChecked == true;
            s.ErrorPenaltyMultiplier = SliderPenalty.Value;
        }

        private void Apply_Click(object sender, RoutedEventArgs e)
        {
            CommitToSettings(_tempSettings);
            ThemeManager.ApplyTheme(_tempSettings);
            PreviewSettingsRequested?.Invoke(_tempSettings);
        }

        private void SaveClose_Click(object sender, RoutedEventArgs e)
        {
            _settingsService.UpdateSettings(CommitToSettings);
            ThemeManager.ApplyTheme(_settingsService.CurrentSettings);
            StartupManager.SetStartup(_settingsService.CurrentSettings.StartWithWindows);

            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void ResetDefaults_Click(object sender, RoutedEventArgs e)
        {
            var def = AppSettings.CreateDefault();
            // Preserve existing overlay screen position when resetting appearance/behavior defaults
            def.PositionX = _tempSettings.PositionX;
            def.PositionY = _tempSettings.PositionY;
            _tempSettings.CopyFrom(def);

            PopulateUiFromSettings();
            PreviewSettingsRequested?.Invoke(_tempSettings);
        }
    }
}
