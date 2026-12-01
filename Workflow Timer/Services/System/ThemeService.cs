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
        // The same palette update is used by startup, preview, Save, and Cancel.
        // Temporary applications do not change WPF's native ThemeMode while Settings
        // is open: re-templating a live dialog previously broke ComboBoxes/scrolling.
        // Persistence belongs exclusively to SettingsService, never to this method.
        public static void Apply(AppThemeMode mode, CustomThemeColors? customColors = null,
            bool temporary = false)
        {
            var app = Application.Current;
            if (app == null) return;

            var resources = FindActivePalette(app);
            if (resources == null)
            {
                // First application: register one palette dictionary, then retain it.
                resources = new ResourceDictionary
                {
                    Source = PaletteUri(mode == AppThemeMode.Light)
                };
                app.Resources.MergedDictionaries.Insert(0, resources);
            }

            // Restore every standard color first, then layer Custom overrides on top.
            // Avoid replacing ResourceDictionary or brush instances during a preview.
            foreach (var entry in PaletteColors(mode == AppThemeMode.Light))
                UpdateColor(resources, entry.Key, entry.Value);

            if (mode == AppThemeMode.Custom)
                ApplyCustomColors(resources, customColors ?? new CustomThemeColors());

            if (!temporary)
            {
#pragma warning disable WPF0001
                app.ThemeMode = mode == AppThemeMode.Light
                    ? global::System.Windows.ThemeMode.Light
                    : global::System.Windows.ThemeMode.Dark;
#pragma warning restore WPF0001
            }
        }

        private static readonly global::System.Collections.Generic.Dictionary<bool,
            global::System.Collections.Generic.Dictionary<string, Color>> PaletteCache = new();

        private static Uri PaletteUri(bool light) =>
            new("pack://application:,,,/Resources/Themes/" +
                (light ? "LightTheme.xaml" : "DarkTheme.xaml"), UriKind.Absolute);

        private static ResourceDictionary? FindActivePalette(Application app) =>
            app.Resources.MergedDictionaries.FirstOrDefault(dictionary =>
                dictionary.Source?.OriginalString.EndsWith("/LightTheme.xaml", StringComparison.OrdinalIgnoreCase) == true ||
                dictionary.Source?.OriginalString.EndsWith("/DarkTheme.xaml", StringComparison.OrdinalIgnoreCase) == true);

        private static global::System.Collections.Generic.Dictionary<string, Color> PaletteColors(bool light)
        {
            if (PaletteCache.TryGetValue(light, out var cached)) return cached;
            var source = new ResourceDictionary { Source = PaletteUri(light) };
            var colors = new global::System.Collections.Generic.Dictionary<string, Color>();
            foreach (global::System.Collections.DictionaryEntry entry in source)
            {
                if (entry.Key is not string key) continue;
                if (entry.Value is SolidColorBrush brush) colors[key] = brush.Color;
                else if (entry.Value is Color color) colors[key] = color;
            }
            PaletteCache[light] = colors;
            return colors;
        }

        private static void ApplyCustomColors(ResourceDictionary resources, CustomThemeColors colors)
        {
            UpdateColor(resources, "WorkflowTasksBrush", colors.LeftBackground);
            UpdateColor(resources, "WorkflowPanelBrush", colors.CenterBackground);
            UpdateColor(resources, "WorkflowHistoryBrush", colors.RightBackground);
            UpdateColor(resources, "WorkflowTextBrush", colors.CenterForeground);
            UpdateColor(resources, "WorkflowTasksForegroundColor", colors.LeftForeground);
            UpdateColor(resources, "WorkflowHistoryForegroundColor", colors.RightForeground);
            UpdateColor(resources, "WorkflowHistoryTextBrush", colors.RightForeground);
            UpdateColor(resources, "WorkflowMutedBrush", colors.SecondaryText);
            UpdateColor(resources, "WorkflowSurfaceBrush", colors.SurfaceBackground);
            UpdateColor(resources, "WorkflowAccentBrush", colors.Accent);
            UpdateColor(resources, "WorkflowSettingsBrush", colors.SettingsBackground);
            UpdateColor(resources, "WorkflowWindowBrush", colors.MainBackground);
            UpdateColor(resources, "WorkflowSettingsTextBrush", colors.SettingsForeground);
            UpdateColor(resources, "WorkflowAccentTextBrush", colors.PrimaryButtonText);
            UpdateColor(resources, "WorkflowSecondaryButtonBrush", colors.SecondaryButtonBackground);
            UpdateColor(resources, "WorkflowSecondaryButtonTextBrush", colors.SecondaryButtonText);
            UpdateColor(resources, "WorkflowInputBrush", colors.InputBackground);
            UpdateColor(resources, "WorkflowInputTextBrush", colors.InputText);
            UpdateColor(resources, "WorkflowWarningBrush", colors.WarningText);
            UpdateColor(resources, "WorkflowDangerButtonBrush", colors.DestructiveButtonBackground);
            UpdateColor(resources, "WorkflowDangerButtonTextBrush", colors.DestructiveButtonText);
            // Semantic visual text roles use existing editable custom colors.
            UpdateColor(resources, "WorkflowTimerAccentBrush", colors.CenterForeground);
            UpdateColor(resources, "WorkflowErrorBrush", colors.WarningText);
            UpdateColor(resources, "WorkflowFocusBannerTextBrush", colors.CenterForeground);
            UpdateColor(resources, "WorkflowFocusBannerMutedBrush", colors.SecondaryText);
            UpdateColor(resources, "WorkflowFocusBannerBrush", colors.SurfaceBackground);
            UpdateColor(resources, "WorkflowFocusBannerBlinkBrush", colors.SurfaceBackground);
            UpdateColor(resources, "WorkflowFocusBannerBorderBrush", colors.Accent);
            UpdateColor(resources, "WorkflowFocusBannerBlinkBorderBrush", colors.Accent);
            UpdateColor(resources, "WorkflowSuccessButtonBrush", colors.Accent);
            UpdateColor(resources, "WorkflowOverlayBorderBrush", colors.Accent);
            // Retain the standard translucency of the overlay surface.
            Color overlay = (Color)ColorConverter.ConvertFromString(colors.CenterBackground);
            UpdateColor(resources, "WorkflowOverlayBrush", Color.FromArgb(0xA6, overlay.R, overlay.G, overlay.B));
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

    }
}
