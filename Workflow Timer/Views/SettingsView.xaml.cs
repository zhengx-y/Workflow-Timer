using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Linq;
using System.ComponentModel;
using System.Globalization;
using Workflow_Timer.Commands;
using Workflow_Timer.Enums;
using Workflow_Timer.Models;
using Workflow_Timer.Services.Storage;
using Workflow_Timer.Helpers;
using AppThemeMode = Workflow_Timer.Enums.ThemeMode;

namespace Workflow_Timer.Views
{
    public partial class SettingsView : Window
    {
        private readonly Action<Settings> _saveSettings;
        private readonly Settings _savedSettings;
        private bool _populating;
        private bool _dirtyRefreshQueued;
        private Settings _draft = new();
        private readonly List<RgbRow> _customRows = new();
        private readonly List<RgbGroup> _customGroups = new();
        private bool _previewQueued;
        private bool _committed;
        public bool ResetDataRequested { get; private set; }

        public HotkeyModifier[] FirstModifiers { get; } =
            new[] { HotkeyModifier.Ctrl, HotkeyModifier.Alt, HotkeyModifier.Shift, HotkeyModifier.Win };

        public HotkeyModifier[] SecondModifiers { get; } =
            new[] { HotkeyModifier.None, HotkeyModifier.Ctrl, HotkeyModifier.Alt, HotkeyModifier.Shift, HotkeyModifier.Win };

        public SettingsView(Settings currentSettings, Action<Settings> saveSettings)
        {
            InitializeComponent();
            _saveSettings = saveSettings;
            _savedSettings = currentSettings.Copy();
            if (_savedSettings.OverlayPosition != OverlayPosition.FreeDrag)
                _savedSettings.OverlayFixedPosition = _savedSettings.OverlayPosition;
            ThemeBox.ItemsSource = Enum.GetValues<AppThemeMode>();
            PositionBox.ItemsSource = new Dictionary<OverlayPosition, string>
            {
                [OverlayPosition.TopLeft] = "Top left",
                [OverlayPosition.TopCenter] = "Top center",
                [OverlayPosition.TopRight] = "Top right",
                [OverlayPosition.CenterLeft] = "Center left",
                [OverlayPosition.Center] = "Center",
                [OverlayPosition.CenterRight] = "Center right",
                [OverlayPosition.BottomLeft] = "Bottom left",
                [OverlayPosition.BottomCenter] = "Bottom center",
                [OverlayPosition.BottomRight] = "Bottom right",
                [OverlayPosition.LastFreeDrag] = "Last free drag position"
            };
            DataContext = new SettingsCommands(Save, () => DialogResult = false,
                () => Populate(new Settings
                {
                    FirstLaunchSetupCompleted = _savedSettings.FirstLaunchSetupCompleted,
                    NeverShowTutorial = _draft.NeverShowTutorial
                }));
            Populate(currentSettings);
            FreeDragCheck.Checked += (_, _) => PositionBox.IsEnabled = false;
            FreeDragCheck.Unchecked += (_, _) => PositionBox.IsEnabled = true;
            ThemeBox.SelectionChanged += (_, _) =>
            {
                if (!_populating) { UpdateCustomEditorVisibility(); PreviewTheme(); }
            };
            AddHandler(global::System.Windows.Controls.Primitives.Selector.SelectionChangedEvent,
                new SelectionChangedEventHandler((_, _) => QueueDirtyRefresh()));
            AddHandler(global::System.Windows.Controls.Primitives.ToggleButton.CheckedEvent,
                new RoutedEventHandler((_, _) => QueueDirtyRefresh()));
            AddHandler(global::System.Windows.Controls.Primitives.ToggleButton.UncheckedEvent,
                new RoutedEventHandler((_, _) => QueueDirtyRefresh()));
            AddHandler(TextBox.TextChangedEvent, new TextChangedEventHandler((_, e) =>
            {
                QueueDirtyRefresh();
                if (CustomThemeEditor.IsVisible && IsDescendantOf(e.OriginalSource as DependencyObject, CustomColorsList))
                    QueueCustomPreview();
            }));
            WidgetOpacitySlider.ValueChanged += (_, _) => QueueDirtyRefresh();
            InputLanguageManager.Current.InputLanguageChanged += InputLanguageChanged;
            Activated += (_, _) => RefreshKeyLabels(HotkeysList);
            Closed += (_, _) =>
            {
                InputLanguageManager.Current.InputLanguageChanged -= InputLanguageChanged;
                // Cancel or window close restores exactly the previously saved palette.
                if (!_committed)
                    Workflow_Timer.Services.System.ThemeService.Apply(_savedSettings.Theme, _savedSettings.CustomColors);
            };
        }

        private void InputLanguageChanged(object sender, InputLanguageEventArgs e)
        {
            // Refresh after Windows has switched the active input layout.
            Dispatcher.BeginInvoke(new Action(() => RefreshKeyLabels(HotkeysList)));
        }

        private static void RefreshKeyLabels(DependencyObject parent)
        {
            if (parent is TextBox box && box.Name == "HotkeyKeyBox")
                box.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
                RefreshKeyLabels(VisualTreeHelper.GetChild(parent, i));
        }

        private void Populate(Settings settings)
        {
            _populating = true;
            try
            {
                _draft = settings.Copy();
                HotkeysList.ItemsSource = _draft.Hotkeys.OrderBy(binding => binding.Action).ToList();
                StartupCheck.IsChecked = settings.StartWithWindows;
                TrayCheck.IsChecked = settings.MinimizeToTray;
                ThemeBox.SelectedItem = settings.Theme;
                PopulateCustomRows(settings.CustomColors);
                UpdateCustomEditorVisibility();
                VisualGuidanceCheck.IsChecked = settings.VisualGuidanceEnabled;
                HideWidgetCheck.IsChecked = settings.HideWidget;
                FreeDragCheck.IsChecked = settings.OverlayPosition == OverlayPosition.FreeDrag;
                PositionBox.SelectedValue = settings.OverlayPosition == OverlayPosition.FreeDrag
                    ? settings.OverlayFixedPosition : settings.OverlayPosition;
                PositionBox.IsEnabled = FreeDragCheck.IsChecked != true;
                WidgetOpacitySlider.Value = settings.WidgetOpacity;
                FocusCheck.IsChecked = settings.FocusGrabberEnabled;
                IntervalBox.Text = settings.FocusGrabberIntervalMinutes.ToString();
                SnoozeBox.Text = settings.SnoozeMinutes.ToString();
                WorkSoundCheck.IsChecked = settings.WorkCompletionSoundEnabled;
                BreakSoundCheck.IsChecked = settings.BreakCompletionSoundEnabled;
                ReminderSoundCheck.IsChecked = settings.FocusReminderSoundEnabled;
                ErrorText.Text = string.Empty;
            }
            finally { _populating = false; }
            PreviewTheme();
            RefreshDirtyIndicator();
        }

        // Apply the draft visually through the same theme engine as Save/Cancel.
        // Do not change native WPF ThemeMode while this dialog remains open.
        private void PreviewTheme()
        {
            if (_populating || ThemeBox.SelectedItem is not AppThemeMode theme)
                return;
            bool valid = TryReadCustomColors(out var colors);
            CustomColorError.Text = theme == AppThemeMode.Custom && !valid
                ? "Enter whole RGB values from 0 to 255 for every field."
                : string.Empty;
            if (valid) UpdateContrastPreview(colors);
            else ContrastWarningText.Text = string.Empty;
            // An invalid partial RGB edit does not disturb the last valid preview.
            if (theme != AppThemeMode.Custom || valid)
                Workflow_Timer.Services.System.ThemeService.Apply(theme, colors, temporary: true);
        }

        // A grouped preview is updated locally, without re-templating open controls.
        private void UpdateContrastPreview(CustomThemeColors colors)
        {
            var warnings = new List<string>();
            CheckContrast("To-Do panel text", colors.LeftForeground, colors.LeftBackground, warnings);
            CheckContrast("Timer/scheduler text", colors.CenterForeground, colors.CenterBackground, warnings);
            CheckContrast("History/motivation text", colors.RightForeground, colors.RightBackground, warnings);
            CheckContrast("Input text", colors.InputText, colors.InputBackground, warnings);
            CheckContrast("Settings text", colors.SettingsForeground, colors.SettingsBackground, warnings);
            CheckContrast("Primary button text", colors.PrimaryButtonText, colors.Accent, warnings);
            CheckContrast("Secondary button text", colors.SecondaryButtonText, colors.SecondaryButtonBackground, warnings);
            CheckContrast("Secondary text on cards", colors.SecondaryText, colors.SurfaceBackground, warnings);
            CheckContrast("Warning text on scheduled action surface", colors.WarningText, colors.SurfaceBackground, warnings);
            CheckContrast("Warning text in Settings", colors.WarningText, colors.SettingsBackground, warnings);
            CheckContrast("Delete button text", colors.DestructiveButtonText, colors.DestructiveButtonBackground, warnings);
            ContrastWarningText.Text = warnings.Count == 0
                ? "Contrast checks passed (4.5:1 minimum for normal text)."
                : "Potential low contrast: " + string.Join(", ", warnings) + ". Colors are not changed automatically.";
            foreach (var group in _customGroups) group.RefreshPreview(colors);
        }

        private static SolidColorBrush HexBrush(string hex) =>
            new((Color)ColorConverter.ConvertFromString(hex));

        private static void CheckContrast(string label, string foreground, string background, List<string> warnings)
        {
            static double Luminance(string hex)
            {
                var c = (Color)ColorConverter.ConvertFromString(hex);
                static double Linear(byte x)
                {
                    double v = x / 255.0;
                    return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
                }
                return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
            }
            double a = Luminance(foreground), b = Luminance(background);
            double ratio = (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
            if (ratio < 4.5) warnings.Add(label + $" ({ratio:F1}:1)");
        }

        private static bool IsDescendantOf(DependencyObject? element, DependencyObject ancestor)
        {
            for (var node = element; node != null; node = VisualTreeHelper.GetParent(node))
                if (node == ancestor) return true;
            return false;
        }

        private void QueueCustomPreview()
        {
            if (_populating || _previewQueued) return;
            _previewQueued = true;
            Dispatcher.BeginInvoke(global::System.Windows.Threading.DispatcherPriority.Background,
                new Action(() => { _previewQueued = false; PreviewTheme(); }));
        }

        private void UpdateCustomEditorVisibility() => CustomThemeEditor.Visibility =
            ThemeBox.SelectedItem is AppThemeMode.Custom ? Visibility.Visible : Visibility.Collapsed;

        // Row order is also the persisted field order; keep it stable for existing settings files.
        private void PopulateCustomRows(CustomThemeColors colors)
        {
            _customRows.Clear();
            _customGroups.Clear();
            AddGroup("Main Window", "App background and the toolbar surroundings", colors,
                ("Window background", "Behind the main application panels and toolbar", colors.MainBackground));
            AddGroup("Left Panel — To-Do", "Task list color preview", colors,
                ("Panel background", "To-Do panel background", colors.LeftBackground),
                ("Panel text", "Task titles, headings and ordinary text", colors.LeftForeground));
            AddGroup("Center Panel — Timer & Scheduler", "Timer and schedule text preview", colors,
                ("Panel background", "Timer, presets, scheduler background", colors.CenterBackground),
                ("Panel text", "Timer countdown, labels, overlay timer, scheduler, and preset text", colors.CenterForeground));
            AddGroup("Right Panel — History & Motivation", "History preview", colors,
                ("Panel background", "History and motivation panel background", colors.RightBackground),
                ("Panel text", "History numbers, recent sessions and motivation text", colors.RightForeground));
            AddGroup("Buttons & Inputs", "Buttons, dropdowns and editable fields", colors,
                ("Primary button background", "Start, Add Task, Add Action and other primary actions", colors.Accent),
                ("Primary button text", "Labels on the primary accent buttons", colors.PrimaryButtonText),
                ("Secondary button background", "Hide tasks/history, theme toggle, Browse and Clear", colors.SecondaryButtonBackground),
                ("Secondary button text", "Labels on secondary buttons", colors.SecondaryButtonText),
                ("Input background", "Text fields, numeric boxes, dropdown entries", colors.InputBackground),
                ("Input text", "Text entered in fields and selected preset labels", colors.InputText));
            AddGroup("Shared UI", "Cards, hints, and reusable surfaces", colors,
                ("Secondary text", "Descriptions, timestamps, hints and reminder secondary text", colors.SecondaryText),
                ("Card / list background", "Task cards, history entries, scheduler rows and reminder backgrounds", colors.SurfaceBackground));
            AddGroup("Settings Window", "Settings dialog background and all standard labels", colors,
                ("Settings background", "Settings window background", colors.SettingsBackground),
                ("Settings text", "Settings labels, headings, checkbox labels and descriptions", colors.SettingsForeground));
            AddGroup("Warnings & Destructive Actions", "Validation messages and delete buttons", colors,
                ("Warning text", "Validation errors, path/URL warnings and Settings warnings", colors.WarningText),
                ("Delete button background", "Delete preset and Delete Data buttons", colors.DestructiveButtonBackground),
                ("Delete button text", "Text on Delete preset and Delete Data buttons", colors.DestructiveButtonText));
            CustomColorsList.ItemsSource = null;
            CustomColorsList.ItemsSource = _customGroups;
        }

        private void AddGroup(string label, string description, CustomThemeColors colors,
            params (string Title, string Description, string Hex)[] entries)
        {
            var group = new RgbGroup(label, description);
            foreach (var entry in entries)
            {
                var row = new RgbRow(entry.Title, entry.Description, entry.Hex);
                row.PropertyChanged += (_, _) => { QueueDirtyRefresh(); QueueCustomPreview(); };
                group.Rows.Add(row);
                _customRows.Add(row);
            }
            _customGroups.Add(group);
            group.RefreshPreview(colors);
        }

        private bool TryReadCustomColors(out CustomThemeColors colors)
        {
            colors = new CustomThemeColors();
            if (_customRows.Count != 20) return false;
            var values = new string[20];
            for (int i = 0; i < values.Length; i++)
                if (!_customRows[i].TryHex(out values[i])) return false;
            colors.MainBackground = values[0];
            colors.LeftBackground = values[1]; colors.LeftForeground = values[2];
            colors.CenterBackground = values[3]; colors.CenterForeground = values[4];
            colors.RightBackground = values[5]; colors.RightForeground = values[6];
            colors.Accent = values[7]; colors.PrimaryButtonText = values[8];
            colors.SecondaryButtonBackground = values[9]; colors.SecondaryButtonText = values[10];
            colors.InputBackground = values[11]; colors.InputText = values[12];
            colors.SecondaryText = values[13]; colors.SurfaceBackground = values[14];
            colors.SettingsBackground = values[15]; colors.SettingsForeground = values[16];
            colors.WarningText = values[17]; colors.DestructiveButtonBackground = values[18];
            colors.DestructiveButtonText = values[19];
            return true;
        }

        private sealed class RgbGroup : INotifyPropertyChanged
        {
            public string Label { get; }
            public string PreviewTitle { get; }
            public string PreviewDescription { get; }
            public List<RgbRow> Rows { get; } = new();
            private Brush _previewBackground = Brushes.Transparent;
            private Brush _previewForeground = Brushes.White;
            public Brush PreviewBackground { get => _previewBackground; private set { _previewBackground = value; Changed(nameof(PreviewBackground)); } }
            public Brush PreviewForeground { get => _previewForeground; private set { _previewForeground = value; Changed(nameof(PreviewForeground)); } }
            public RgbGroup(string label, string description)
            {
                Label = label;
                PreviewTitle = label + " preview";
                PreviewDescription = description;
            }
            public void RefreshPreview(CustomThemeColors colors)
            {
                switch (Label)
                {
                    case "Main Window": PreviewBackground = HexBrush(colors.MainBackground); PreviewForeground = HexBrush(colors.CenterForeground); break;
                    case "Left Panel — To-Do": PreviewBackground = HexBrush(colors.LeftBackground); PreviewForeground = HexBrush(colors.LeftForeground); break;
                    case "Center Panel — Timer & Scheduler": PreviewBackground = HexBrush(colors.CenterBackground); PreviewForeground = HexBrush(colors.CenterForeground); break;
                    case "Right Panel — History & Motivation": PreviewBackground = HexBrush(colors.RightBackground); PreviewForeground = HexBrush(colors.RightForeground); break;
                    case "Buttons & Inputs": PreviewBackground = HexBrush(colors.Accent); PreviewForeground = HexBrush(colors.PrimaryButtonText); break;
                    case "Shared UI": PreviewBackground = HexBrush(colors.SurfaceBackground); PreviewForeground = HexBrush(colors.SecondaryText); break;
                    case "Settings Window": PreviewBackground = HexBrush(colors.SettingsBackground); PreviewForeground = HexBrush(colors.SettingsForeground); break;
                    case "Warnings & Destructive Actions": PreviewBackground = HexBrush(colors.DestructiveButtonBackground); PreviewForeground = HexBrush(colors.DestructiveButtonText); break;
                    default: PreviewBackground = HexBrush(colors.SettingsBackground); PreviewForeground = HexBrush(colors.SettingsForeground); break;
                }
            }
            private void Changed(string key) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(key));
            public event PropertyChangedEventHandler? PropertyChanged;
        }

        private void ResetCustomColors_Click(object sender, RoutedEventArgs e)
        {
            PopulateCustomRows(new CustomThemeColors());
            QueueDirtyRefresh();
            PreviewTheme();
        }

        private void RgbInput_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (sender is TextBox box) box.SelectAll();
        }

        private void RgbInput_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is TextBox box && !box.IsKeyboardFocusWithin)
            {
                e.Handled = true;
                box.Focus();
                box.SelectAll();
            }
        }

        private sealed class RgbRow : INotifyPropertyChanged
        {
            private string _r, _g, _b;
            public string Label { get; }
            public string Description { get; }
            public string R { get => _r; set { if (_r == value) return; _r = value; Changed(nameof(R), nameof(RValue)); } }
            public string G { get => _g; set { if (_g == value) return; _g = value; Changed(nameof(G), nameof(GValue)); } }
            public string B { get => _b; set { if (_b == value) return; _b = value; Changed(nameof(B), nameof(BValue)); } }
            // Numeric sliders and text fields share one source of truth. Invalid partial
            // text remains editable and is rejected by the existing Save validation.
            public double RValue { get => byte.TryParse(R, out var v) ? v : 0; set => R = ((int)Math.Clamp(Math.Round(value), 0, 255)).ToString(CultureInfo.InvariantCulture); }
            public double GValue { get => byte.TryParse(G, out var v) ? v : 0; set => G = ((int)Math.Clamp(Math.Round(value), 0, 255)).ToString(CultureInfo.InvariantCulture); }
            public double BValue { get => byte.TryParse(B, out var v) ? v : 0; set => B = ((int)Math.Clamp(Math.Round(value), 0, 255)).ToString(CultureInfo.InvariantCulture); }
            public global::System.Windows.Media.Brush PreviewBrush
            {
                get
                {
                    if (!TryHex(out string hex)) return global::System.Windows.Media.Brushes.Transparent;
                    return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
                }
            }
            public RgbRow(string label, string description, string hex)
            {
                Label = label;
                Description = description;
                var color = (Color)ColorConverter.ConvertFromString(hex);
                _r = color.R.ToString(CultureInfo.InvariantCulture);
                _g = color.G.ToString(CultureInfo.InvariantCulture);
                _b = color.B.ToString(CultureInfo.InvariantCulture);
            }
            public bool TryHex(out string result)
            {
                result = string.Empty;
                if (!byte.TryParse(R, NumberStyles.None, CultureInfo.InvariantCulture, out var r) ||
                    !byte.TryParse(G, NumberStyles.None, CultureInfo.InvariantCulture, out var g) ||
                    !byte.TryParse(B, NumberStyles.None, CultureInfo.InvariantCulture, out var b)) return false;
                result = $"#{r:X2}{g:X2}{b:X2}";
                return true;
            }
            private void Changed(string field, string slider)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(field));
                if (byte.TryParse(field == nameof(R) ? R : field == nameof(G) ? G : B,
                    NumberStyles.None, CultureInfo.InvariantCulture, out _))
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(slider));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PreviewBrush)));
            }
            public event PropertyChangedEventHandler? PropertyChanged;
        }

        private void QueueDirtyRefresh()
        {
            if (_populating || _dirtyRefreshQueued) return;
            _dirtyRefreshQueued = true;
            Dispatcher.BeginInvoke(global::System.Windows.Threading.DispatcherPriority.Background,
                new Action(() =>
                {
                    _dirtyRefreshQueued = false;
                    RefreshDirtyIndicator();
                }));
        }

        private void RefreshDirtyIndicator()
        {
            bool dirty = !TryReadCandidate(out var candidate) || !SameSettings(candidate, _savedSettings);
            UnsavedSettingsText.Visibility = dirty ? Visibility.Visible : Visibility.Collapsed;
        }

        private static bool SameSettings(Settings a, Settings b) =>
            a.NeverShowTutorial == b.NeverShowTutorial &&
            a.FirstLaunchSetupCompleted == b.FirstLaunchSetupCompleted &&
            a.StartWithWindows == b.StartWithWindows && a.MinimizeToTray == b.MinimizeToTray &&
            a.Theme == b.Theme && SameCustomColors(a.CustomColors, b.CustomColors) && a.OverlayPosition == b.OverlayPosition &&
            a.VisualGuidanceEnabled == b.VisualGuidanceEnabled &&
            a.OverlayFixedPosition == b.OverlayFixedPosition && a.HideWidget == b.HideWidget &&
            a.OverlayCompact == b.OverlayCompact && a.WidgetOpacity == b.WidgetOpacity &&
            a.OverlayLeft == b.OverlayLeft && a.OverlayTop == b.OverlayTop &&
            a.FocusGrabberEnabled == b.FocusGrabberEnabled &&
            a.FocusGrabberIntervalMinutes == b.FocusGrabberIntervalMinutes && a.SnoozeMinutes == b.SnoozeMinutes &&
            a.WorkCompletionSoundEnabled == b.WorkCompletionSoundEnabled &&
            a.BreakCompletionSoundEnabled == b.BreakCompletionSoundEnabled &&
            a.FocusReminderSoundEnabled == b.FocusReminderSoundEnabled &&
            a.Hotkeys.OrderBy(h => h.Action).Select(h => (h.Action, h.Modifier1, h.Modifier2, h.Key))
                .SequenceEqual(b.Hotkeys.OrderBy(h => h.Action).Select(h => (h.Action, h.Modifier1, h.Modifier2, h.Key)));

        private static bool SameCustomColors(CustomThemeColors a, CustomThemeColors b) =>
            a.LeftBackground == b.LeftBackground && a.LeftForeground == b.LeftForeground &&
            a.CenterBackground == b.CenterBackground && a.CenterForeground == b.CenterForeground &&
            a.RightBackground == b.RightBackground && a.RightForeground == b.RightForeground &&
            a.SettingsBackground == b.SettingsBackground && a.MainBackground == b.MainBackground &&
            a.SecondaryText == b.SecondaryText && a.SurfaceBackground == b.SurfaceBackground &&
            a.Accent == b.Accent && a.PrimaryButtonText == b.PrimaryButtonText &&
            a.SecondaryButtonBackground == b.SecondaryButtonBackground &&
            a.SecondaryButtonText == b.SecondaryButtonText &&
            a.InputBackground == b.InputBackground && a.InputText == b.InputText &&
            a.SettingsForeground == b.SettingsForeground &&
            a.WarningText == b.WarningText &&
            a.DestructiveButtonBackground == b.DestructiveButtonBackground &&
            a.DestructiveButtonText == b.DestructiveButtonText;

        private bool TryReadCandidate(out Settings candidate)
        {
            candidate = _draft.Copy();
            if (PositionBox.SelectedValue is not OverlayPosition position ||
                ThemeBox.SelectedItem is not AppThemeMode theme ||
                !int.TryParse(IntervalBox.Text, out int interval) ||
                !int.TryParse(SnoozeBox.Text, out int snooze))
                return false;

            // Preserve saved drag coordinates when changing unrelated preferences.
            candidate.StartWithWindows = StartupCheck.IsChecked == true;
            candidate.MinimizeToTray = TrayCheck.IsChecked == true;
            candidate.Theme = theme;
            if (!TryReadCustomColors(out var custom)) return false;
            candidate.CustomColors = custom;
            candidate.VisualGuidanceEnabled = VisualGuidanceCheck.IsChecked == true;
            candidate.HideWidget = HideWidgetCheck.IsChecked == true;
            candidate.WidgetOpacity = Math.Round(WidgetOpacitySlider.Value * 20, MidpointRounding.AwayFromZero) / 20.0;
            candidate.OverlayFixedPosition = position;
            candidate.OverlayPosition = FreeDragCheck.IsChecked == true ? OverlayPosition.FreeDrag : position;
            candidate.FocusGrabberEnabled = FocusCheck.IsChecked == true;
            candidate.FocusGrabberIntervalMinutes = interval;
            candidate.SnoozeMinutes = snooze;
            candidate.WorkCompletionSoundEnabled = WorkSoundCheck.IsChecked == true;
            candidate.BreakCompletionSoundEnabled = BreakSoundCheck.IsChecked == true;
            candidate.FocusReminderSoundEnabled = ReminderSoundCheck.IsChecked == true;
            return true;
        }

        private void Save()
        {
            if (!TryReadCandidate(out var candidate))
            {
                ErrorText.Text = "Check the theme RGB fields (0–255), widget position, and reminder duration values.";
                return;
            }

            try
            {
                SettingsService.Validate(candidate);
                _saveSettings(candidate);
            }
            catch (Exception ex)
            {
                ErrorText.Text = "Could not save settings: " + ex.Message;
                return;
            }

            _committed = true;
            DialogResult = true;
        }

        private void OpenTutorial_Click(object sender, RoutedEventArgs e)
        {
            var tutorial = new TutorialView(_draft.NeverShowTutorial, neverShow =>
            {
                _draft.NeverShowTutorial = neverShow;
                RefreshDirtyIndicator();
            }) { Owner = this };
            tutorial.ShowDialog();
        }

        private void CreateDesktopShortcut_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Workflow_Timer.Services.System.ShortcutService.CreateDesktopShortcut();
                MessageBox.Show(this, "Desktop shortcut created or updated.", "Workflow Timer",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                ErrorText.Text = "Could not create desktop shortcut: " + ex.Message;
            }
        }

        private void OpenDataFolder_Click(object sender, RoutedEventArgs e)
        {
            try { DataManagementService.OpenFolder(); }
            catch (Exception ex) { ErrorText.Text = "Could not open data folder: " + ex.Message; }
        }

        private void DeleteData_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(this,
                "Permanently delete all saved presets, tasks, history, records and settings?\n\n" +
                "Unsaved edits will also be discarded. Workflow Timer will restart with factory defaults. " +
                "Back up your data first if needed.",
                "Delete all application data", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            ResetDataRequested = true;
            DialogResult = false;
        }

        private void HotkeyKey_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (sender is not TextBox box || box.DataContext is not HotkeyBinding binding ||
                Keyboard.Modifiers != ModifierKeys.None)
                return;

            Key key = e.Key == Key.DeadCharProcessed ? e.DeadCharProcessedKey : e.Key;

            // Leave normal dialog navigation (Tab, Enter, Escape) untouched.
            if (key == Key.Tab || key == Key.Enter || key == Key.Escape)
                return;

            string name;
            if (key == Key.Back)
                name = string.Empty;
            else if (!HotkeyKeyHelper.TryGetName(key, out name))
            {
                e.Handled = true;
                return;
            }

            e.Handled = true;
            binding.Key = name;
            box.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
            QueueDirtyRefresh();
        }

        private void ClearHotkeys_Click(object sender, RoutedEventArgs e)
        {
            foreach (var binding in _draft.Hotkeys)
            {
                binding.Key = string.Empty;
                binding.Modifier1 = HotkeyModifier.Ctrl;
                binding.Modifier2 = HotkeyModifier.None;
            }
            HotkeysList.ItemsSource = null;
            HotkeysList.ItemsSource = _draft.Hotkeys.OrderBy(binding => binding.Action).ToList();
            QueueDirtyRefresh();
        }
    }
}
