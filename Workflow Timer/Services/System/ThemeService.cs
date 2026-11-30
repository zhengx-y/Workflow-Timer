using global::System;
using global::System.Linq;
using global::System.Windows;
using global::System.Windows.Media;
using Workflow_Timer.Models;
using AppThemeMode = Workflow_Timer.Enums.ThemeMode;

namespace Workflow_Timer.Services.System
{
    public static class ThemeService
    {
        // Existing light and dark palettes are left untouched. Custom inherits the
        // standard dark controls and changes only the three panel color pairs.
        public static void Apply(AppThemeMode mode, CustomThemeColors? customColors = null)
        {
            var app = Application.Current;
            if (app == null) return;

            bool darkBase = mode != AppThemeMode.Light;
            string file = darkBase ? "DarkTheme.xaml" : "LightTheme.xaml";
            var palette = new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/Resources/Themes/" + file, UriKind.Absolute)
            };
            if (mode == AppThemeMode.Custom)
            {
                var colors = customColors ?? new CustomThemeColors();
                SetColor(palette, "WorkflowTasksBrush", colors.LeftBackground);
                SetColor(palette, "WorkflowPanelBrush", colors.CenterBackground);
                SetColor(palette, "WorkflowHistoryBrush", colors.RightBackground);
                SetColor(palette, "WorkflowTextBrush", colors.CenterForeground);
                SetColor(palette, "WorkflowTasksForegroundColor", colors.LeftForeground);
                SetColor(palette, "WorkflowHistoryForegroundColor", colors.RightForeground);
                // Keep accent buttons and warning colors semantic, but default body text follows the panel.
                
                SetColor(palette, "WorkflowMutedBrush", colors.SecondaryText);
                SetColor(palette, "WorkflowSurfaceBrush", colors.SurfaceBackground);
                SetColor(palette, "WorkflowAccentBrush", colors.Accent);
                SetColor(palette, "WorkflowSettingsBrush", colors.SettingsBackground);
                SetColor(palette, "WorkflowWindowBrush", colors.MainBackground);
                SetColor(palette, "WorkflowSettingsTextBrush", colors.SettingsForeground);
                SetColor(palette, "WorkflowAccentTextBrush", colors.PrimaryButtonText);
                SetColor(palette, "WorkflowSecondaryButtonBrush", colors.SecondaryButtonBackground);
                SetColor(palette, "WorkflowSecondaryButtonTextBrush", colors.SecondaryButtonText);
                SetColor(palette, "WorkflowInputBrush", colors.InputBackground);
                SetColor(palette, "WorkflowInputTextBrush", colors.InputText);
                SetColor(palette, "WorkflowWarningBrush", colors.WarningText);
                SetColor(palette, "WorkflowDangerButtonBrush", colors.DestructiveButtonBackground);
                SetColor(palette, "WorkflowDangerButtonTextBrush", colors.DestructiveButtonText);
                SetColor(palette, "WorkflowHistoryTextBrush", colors.RightForeground);
            }

#pragma warning disable WPF0001
            app.ThemeMode = darkBase ? global::System.Windows.ThemeMode.Dark : global::System.Windows.ThemeMode.Light;
#pragma warning restore WPF0001

            var dictionaries = app.Resources.MergedDictionaries;
            var previous = dictionaries.FirstOrDefault(dictionary =>
                dictionary.Source?.OriginalString.EndsWith("/LightTheme.xaml", StringComparison.OrdinalIgnoreCase) == true ||
                dictionary.Source?.OriginalString.EndsWith("/DarkTheme.xaml", StringComparison.OrdinalIgnoreCase) == true);
            if (previous != null) dictionaries[dictionaries.IndexOf(previous)] = palette;
            else dictionaries.Insert(0, palette);
        }

        // Live preview only touches color resources in the existing palette. Importantly,
        // no ThemeMode switch and no replacement of MergedDictionaries: re-templating
        // the open Settings window previously broke scrolling and ComboBox interaction.
        public static void Preview(AppThemeMode mode, CustomThemeColors? customColors = null)
        {
            var app = Application.Current;
            if (app == null) return;
            var dictionaries = app.Resources.MergedDictionaries;
            var active = dictionaries.FirstOrDefault(dictionary =>
                dictionary.Source?.OriginalString.EndsWith("/LightTheme.xaml", StringComparison.OrdinalIgnoreCase) == true ||
                dictionary.Source?.OriginalString.EndsWith("/DarkTheme.xaml", StringComparison.OrdinalIgnoreCase) == true);
            if (active == null) return;

            var source = new ResourceDictionary {
                Source = new Uri("pack://application:,,,/Resources/Themes/" +
                    (mode == AppThemeMode.Light ? "LightTheme.xaml" : "DarkTheme.xaml"), UriKind.Absolute)
            };
            // Restore standard palette values before applying custom overrides. Keep
            // non-color templates/styles untouched until Save commits the actual mode.
            foreach (global::System.Collections.DictionaryEntry entry in source)
            {
                if (entry.Key is not string key) continue;
                if (entry.Value is SolidColorBrush brush)
                    UpdateColor(active, key, brush.Color);
                else if (entry.Value is Color color)
                    UpdateColor(active, key, color);
            }
            if (mode == AppThemeMode.Custom)
            {
                var colors = customColors ?? new CustomThemeColors();
                UpdateColor(active, "WorkflowTasksBrush", colors.LeftBackground);
                UpdateColor(active, "WorkflowPanelBrush", colors.CenterBackground);
                UpdateColor(active, "WorkflowHistoryBrush", colors.RightBackground);
                UpdateColor(active, "WorkflowTextBrush", colors.CenterForeground);
                UpdateColor(active, "WorkflowTasksForegroundColor", colors.LeftForeground);
                UpdateColor(active, "WorkflowHistoryForegroundColor", colors.RightForeground);
                UpdateColor(active, "WorkflowMutedBrush", colors.SecondaryText);
                UpdateColor(active, "WorkflowSurfaceBrush", colors.SurfaceBackground);
                UpdateColor(active, "WorkflowAccentBrush", colors.Accent);
                UpdateColor(active, "WorkflowSettingsBrush", colors.SettingsBackground);
                UpdateColor(active, "WorkflowWindowBrush", colors.MainBackground);
                UpdateColor(active, "WorkflowSettingsTextBrush", colors.SettingsForeground);
                UpdateColor(active, "WorkflowAccentTextBrush", colors.PrimaryButtonText);
                UpdateColor(active, "WorkflowSecondaryButtonBrush", colors.SecondaryButtonBackground);
                UpdateColor(active, "WorkflowSecondaryButtonTextBrush", colors.SecondaryButtonText);
                UpdateColor(active, "WorkflowInputBrush", colors.InputBackground);
                UpdateColor(active, "WorkflowInputTextBrush", colors.InputText);
                UpdateColor(active, "WorkflowWarningBrush", colors.WarningText);
                UpdateColor(active, "WorkflowDangerButtonBrush", colors.DestructiveButtonBackground);
                UpdateColor(active, "WorkflowDangerButtonTextBrush", colors.DestructiveButtonText);
                UpdateColor(active, "WorkflowHistoryTextBrush", colors.RightForeground);
            }
        }

        // The Settings editor remains legible even with a user-selected light background.
        private static string ContrastText(string hex)
        {
            Color c = (Color)ColorConverter.ConvertFromString(hex);
            double l = (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
            return l > 0.53 ? "#171D27" : "#F1F1F1";
        }

        // Mutate existing palette brushes wherever possible. This updates both DynamicResource
        // consumers and controls that hold a reference obtained by StaticResource, without
        // rebuilding the open Settings window's templates or losing scroll/focus state.
        private static void UpdateColor(ResourceDictionary resources, string key, string hex) =>
            UpdateColor(resources, key, (Color)ColorConverter.ConvertFromString(hex));

        private static void UpdateColor(ResourceDictionary resources, string key, Color color)
        {
            if (resources[key] is SolidColorBrush brush && !brush.IsFrozen)
                brush.Color = color;
            else if (resources[key] is Color)
                resources[key] = color;
            else
                resources[key] = new SolidColorBrush(color);
        }

        private static void SetColor(ResourceDictionary resources, string key, string value)
        {
            var color = (Color)ColorConverter.ConvertFromString(value);
            if (key.EndsWith("Color", StringComparison.Ordinal))
                resources[key] = color;
            else
                resources[key] = new SolidColorBrush(color);
        }
    }
}
