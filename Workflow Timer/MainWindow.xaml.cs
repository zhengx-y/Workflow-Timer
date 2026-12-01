using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using Workflow_Timer.Viewmodels;
using Workflow_Timer.Views;
using Workflow_Timer.Enums;
using Workflow_Timer.Models;
using Workflow_Timer.Services.Storage;
using Workflow_Timer.Services.System;
using System;
using System.Windows.Interop;

namespace Workflow_Timer
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private HotkeyService? _hotkeyService;
        private TrayService? _trayService;
        private bool _restoringFromTray;
        private WindowState _lastRestorableState = WindowState.Normal;
        private bool _onboardingChecked;
        private bool _settingsOpen;
        private bool _dispatchingHotkey;
        private bool _reminderFocusDeferred;
        private bool _closing;
        private const double LeftPanelMin = 220;
        private const double LeftPanelMax = 480;
        private const double RightPanelMin = 320;
        private const double RightPanelMax = 550;
        private const double CenterPanelMin = 500;
        private const double SplitterWidth = 8;
        // These are actual independent layout values, not snapshots of the same Grid columns.
        private double _normalLeftWidth = LeftPanelMin;
        private double _normalRightWidth = RightPanelMin;
        private double _maximizedLeftWidth = LeftPanelMin;
        private double _maximizedRightWidth = RightPanelMin;
        private bool _restoringLayout;
        private bool _fittingSidePanels;
        private bool _leftCollapsed;
        private bool _rightCollapsed;
        private int _layoutVersion;

        private void ToggleLeftPanel_Click(object sender, RoutedEventArgs e)
        {
            if (!_leftCollapsed)
            {
                RememberCurrentPanelWidth(left: true);
                _leftCollapsed = true;
                HidePanel(LeftPanelColumn, LeftSplitterColumn, LeftPanel, LeftSplitter);
                LeftPanelButton.Content = "Show tasks";
            }
            else
            {
                _leftCollapsed = false;
                ShowPanel(LeftPanelColumn, LeftSplitterColumn, LeftPanel, LeftSplitter,
                    LeftPanelMin, LeftPanelMax, WindowState == WindowState.Maximized ? _maximizedLeftWidth : _normalLeftWidth);
                LeftPanelButton.Content = "Hide tasks";
                if (WindowState == WindowState.Normal) FitSidePanels(preferRight: false);
            }
            RememberPanelVisibility();
        }

        private void ToggleRightPanel_Click(object sender, RoutedEventArgs e)
        {
            if (!_rightCollapsed)
            {
                RememberCurrentPanelWidth(left: false);
                _rightCollapsed = true;
                HidePanel(RightPanelColumn, RightSplitterColumn, RightPanel, RightSplitter);
                RightPanelButton.Content = "Show history / motivation";
            }
            else
            {
                _rightCollapsed = false;
                ShowPanel(RightPanelColumn, RightSplitterColumn, RightPanel, RightSplitter,
                    RightPanelMin, RightPanelMax, WindowState == WindowState.Maximized ? _maximizedRightWidth : _normalRightWidth);
                RightPanelButton.Content = "Hide history / motivation";
                if (WindowState == WindowState.Normal) FitSidePanels(preferRight: true);
            }
            RememberPanelVisibility();
        }

        private void RememberPanelVisibility()
        {
            if (DataContext is not MainViewModel vm) return;
            try { vm.SavePanelVisibility(!_leftCollapsed, !_rightCollapsed); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not remember panel visibility: " + ex.Message,
                    "Workflow Timer", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void RestorePanelVisibility(Settings settings)
        {
            if (!settings.LeftPanelVisible)
            {
                _leftCollapsed = true;
                HidePanel(LeftPanelColumn, LeftSplitterColumn, LeftPanel, LeftSplitter);
                LeftPanelButton.Content = "Show tasks";
            }
            if (!settings.RightPanelVisible)
            {
                _rightCollapsed = true;
                HidePanel(RightPanelColumn, RightSplitterColumn, RightPanel, RightSplitter);
                RightPanelButton.Content = "Show history / motivation";
            }
        }

        private void Scheduler_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            // Keep the spinner's own wheel interaction, but route other wheel input
            // to the central scroll surface instead of the nested horizontal viewer.
            for (DependencyObject? element = e.OriginalSource as DependencyObject;
                 element is Visual; element = VisualTreeHelper.GetParent(element))
            {
                if (element is Workflow_Timer.Views.Controls.TimeSpinnerControl) return;
                if (ReferenceEquals(element, sender)) break;
            }
            CenterScrollViewer.ScrollToVerticalOffset(CenterScrollViewer.VerticalOffset - e.Delta / 3.0);
            e.Handled = true;
        }

        private static void HidePanel(ColumnDefinition column, ColumnDefinition divider,
            FrameworkElement panel, GridSplitter splitter)
        {
            panel.Visibility = Visibility.Collapsed;
            splitter.Visibility = Visibility.Collapsed;
            column.MinWidth = 0;
            column.MaxWidth = 0;
            column.Width = new GridLength(0);
            divider.Width = new GridLength(0);
        }

        private static void ShowPanel(ColumnDefinition column, ColumnDefinition divider,
            FrameworkElement panel, GridSplitter splitter, double minimum, double maximum, double width)
        {
            column.MaxWidth = maximum;
            column.MinWidth = minimum;
            column.Width = new GridLength(Math.Clamp(width, minimum, maximum));
            divider.Width = new GridLength(SplitterWidth);
            panel.Visibility = Visibility.Visible;
            splitter.Visibility = Visibility.Visible;
        }

        private void PanelGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (e.WidthChanged && WindowState == WindowState.Normal && !_restoringLayout)
                FitSidePanels(preferRight: true);
        }

        private void MainWindow_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (e.WidthChanged && WindowState == WindowState.Normal && !_restoringLayout)
                FitSidePanels(preferRight: true);
        }

        private static double SafePanelWidth(double? saved, double minimum, double maximum)
            => saved is double width && double.IsFinite(width)
                ? Math.Clamp(width, minimum, maximum) : minimum;

        private void RememberCurrentPanelWidth(bool left)
        {
            if (_restoringLayout) return;
            bool maximized = WindowState == WindowState.Maximized;
            if (!maximized && WindowState != WindowState.Normal) return;
            double width = left ? LeftPanelColumn.ActualWidth : RightPanelColumn.ActualWidth;
            if (width <= 0) return;
            width = Math.Clamp(width, left ? LeftPanelMin : RightPanelMin, left ? LeftPanelMax : RightPanelMax);
            if (maximized)
            {
                if (left) _maximizedLeftWidth = width;
                else _maximizedRightWidth = width;
            }
            else
            {
                if (left) _normalLeftWidth = width;
                else _normalRightWidth = width;
            }
            PersistPanelWidth(maximized, left, width);
        }

        private void PersistPanelWidth(bool maximized, bool left, double width)
        {
            if (DataContext is not MainViewModel vm) return;
            try { vm.SavePanelWidth(maximized, left, width); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not remember panel width: " + ex.Message,
                    "Workflow Timer", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void PanelSplitter_DragCompleted(object sender,
            global::System.Windows.Controls.Primitives.DragCompletedEventArgs e)
        {
            // ShowsPreview=True means WPF may commit the previewed GridLength AFTER
            // this routed event. Reading ActualWidth synchronously can save the
            // PRE-DRAG width, making later state restoration appear to do nothing.
            bool left = sender == LeftSplitter;
            if (!left && sender != RightSplitter) return;
            WindowState dragState = WindowState;
            int dragVersion = _layoutVersion;
            TracePanelLayout(left ? "drag completed (left)" : "drag completed (right)");
            Dispatcher.BeginInvoke(global::System.Windows.Threading.DispatcherPriority.ContextIdle,
                new Action(() =>
                {
                    if (!IsLoaded || WindowState != dragState || dragVersion != _layoutVersion ||
                        _restoringLayout || (left ? _leftCollapsed : _rightCollapsed)) return;
                    // Read the committed pixel ColumnDefinition width, not the
                    // preview adorner or a stale Width.Value from another layout.
                    RememberCurrentPanelWidth(left);
                    TracePanelLayout(left ? "drag saved (left)" : "drag saved (right)");
                }));
        }

        // Small, opt-in-by-running diagnostic for distinguishing persistence errors
        // from WPF layout overwrites. Inspect %TEMP%\WorkflowTimer-panel-layout.log.
        private void TracePanelLayout(string action)
        {
            try
            {
                string path = global::System.IO.Path.Combine(
                    global::System.IO.Path.GetTempPath(), "WorkflowTimer-panel-layout.log");
                string message = $"{DateTime.Now:O} | {action} | state={WindowState} " +
                    $"saved N=({_normalLeftWidth:F1},{_normalRightWidth:F1}) " +
                    $"M=({_maximizedLeftWidth:F1},{_maximizedRightWidth:F1}) " +
                    $"columns=({LeftPanelColumn.Width},{RightPanelColumn.Width}) " +
                    $"actual=({LeftPanelColumn.ActualWidth:F1},{RightPanelColumn.ActualWidth:F1}) " +
                    $"window={ActualWidth:F1} restoring={_restoringLayout}";
                global::System.IO.File.AppendAllText(path, message + Environment.NewLine);
            }
            catch (Exception) { /* Diagnostics must never affect resizing. */ }
        }

        // Set BOTH side columns from a dedicated per-state layout. A state change
        // does not read or overwrite the other state's saved dimensions.
        private void RestorePanelLayout(WindowState targetState, int version)
        {
            if (version != _layoutVersion || WindowState != targetState) return;
            try
            {
                TracePanelLayout("before restore");
                // Writing GridLength directly is supported; force a layout pass so
                // WPF calculates the new widths before normal-mode fitting runs.
                if (!_leftCollapsed)
                    LeftPanelColumn.Width = new GridLength(targetState == WindowState.Maximized
                        ? _maximizedLeftWidth : _normalLeftWidth, GridUnitType.Pixel);
                if (!_rightCollapsed)
                    RightPanelColumn.Width = new GridLength(targetState == WindowState.Maximized
                        ? _maximizedRightWidth : _normalRightWidth, GridUnitType.Pixel);
                PanelGrid.UpdateLayout();
                TracePanelLayout("after restore");
            }
            finally { _restoringLayout = false; }
            if (targetState == WindowState.Normal) FitSidePanels(preferRight: true);
        }

        private void QueuePanelLayoutRestore(WindowState state)
        {
            if (state == WindowState.Minimized) return;
            _restoringLayout = true;
            int version = ++_layoutVersion;
            TracePanelLayout("queued restore " + state);
            // Apply the target state's widths immediately so drag-to-restore does
            // not display the maximized panel layout in the normal-sized window.
            // The later pass remains necessary: Windows may resize/re-measure the
            // Grid again while the native title-bar drag completes.
            if (!_leftCollapsed)
                LeftPanelColumn.Width = new GridLength(state == WindowState.Maximized
                    ? _maximizedLeftWidth : _normalLeftWidth, GridUnitType.Pixel);
            if (!_rightCollapsed)
                RightPanelColumn.Width = new GridLength(state == WindowState.Maximized
                    ? _maximizedRightWidth : _normalRightWidth, GridUnitType.Pixel);
            TracePanelLayout("immediate restore " + state);
            // Confirm the same values after Windows finishes native repositioning;
            // the version guard prevents a stale callback touching a later state.
            Dispatcher.BeginInvoke(global::System.Windows.Threading.DispatcherPriority.ContextIdle,
                new Action(() => RestorePanelLayout(state, version)));
        }

        // Only normal mode automatically reduces widths. This reduction becomes
        // the new normal-mode preference; maximizing never affects it.
        private void FitSidePanels(bool preferRight)
        {
            if (_fittingSidePanels || _restoringLayout || WindowState != WindowState.Normal ||
                PanelGrid == null || !IsLoaded) return;

            double viewport = PanelGrid.ActualWidth;
            if (Content is FrameworkElement content && content.ActualWidth > 0)
                viewport = Math.Min(viewport,
                    content.ActualWidth - PanelGrid.Margin.Left - PanelGrid.Margin.Right);
            if (viewport <= 0) return;

            _fittingSidePanels = true;
            try
            {
                double left = _leftCollapsed ? 0 : LeftPanelColumn.ActualWidth;
                double right = _rightCollapsed ? 0 : RightPanelColumn.ActualWidth;
                if (!_leftCollapsed && left <= 0) left = LeftPanelColumn.Width.Value;
                if (!_rightCollapsed && right <= 0) right = RightPanelColumn.Width.Value;
                double available = Math.Max(0, viewport - CenterPanelMin -
                    (_leftCollapsed ? 0 : SplitterWidth) - (_rightCollapsed ? 0 : SplitterWidth));
                double excess = Math.Max(0, left + right - available);
                if (excess < 0.5) return;

                void Shrink(double minimum, ref double width)
                {
                    double reduction = Math.Min(excess, Math.Max(0, width - minimum));
                    width -= reduction;
                    excess -= reduction;
                }
                if (preferRight)
                {
                    if (!_rightCollapsed) Shrink(RightPanelMin, ref right);
                    if (!_leftCollapsed) Shrink(LeftPanelMin, ref left);
                }
                else
                {
                    if (!_leftCollapsed) Shrink(LeftPanelMin, ref left);
                    if (!_rightCollapsed) Shrink(RightPanelMin, ref right);
                }
                if (!_leftCollapsed && Math.Abs(LeftPanelColumn.Width.Value - left) > 0.5)
                {
                    LeftPanelColumn.Width = new GridLength(left);
                    _normalLeftWidth = left;
                    PersistPanelWidth(maximized: false, left: true, width: left);
                    TracePanelLayout("normal auto-shrink left");
                }
                if (!_rightCollapsed && Math.Abs(RightPanelColumn.Width.Value - right) > 0.5)
                {
                    RightPanelColumn.Width = new GridLength(right);
                    _normalRightWidth = right;
                    PersistPanelWidth(maximized: false, left: false, width: right);
                    TracePanelLayout("normal auto-shrink right");
                }
            }
            finally { _fittingSidePanels = false; }
        }

        public MainWindow()
        {
            InitializeComponent();
            CenterStartupWindow();

            var viewModel = new MainViewModel();
            DataContext = viewModel;
            _normalLeftWidth = SafePanelWidth(viewModel.CurrentSettings.NormalLeftPanelWidth, LeftPanelMin, LeftPanelMax);
            _normalRightWidth = SafePanelWidth(viewModel.CurrentSettings.NormalRightPanelWidth, RightPanelMin, RightPanelMax);
            _maximizedLeftWidth = SafePanelWidth(viewModel.CurrentSettings.MaximizedLeftPanelWidth, LeftPanelMin, LeftPanelMax);
            _maximizedRightWidth = SafePanelWidth(viewModel.CurrentSettings.MaximizedRightPanelWidth, RightPanelMin, RightPanelMax);
            RestorePanelVisibility(viewModel.CurrentSettings);
            _lastRestorableState = viewModel.CurrentSettings.MainWindowMaximized
                ? WindowState.Maximized : WindowState.Normal;
            WindowState = _lastRestorableState;
            viewModel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.CurrentSettings))
                    UpdateTray(viewModel);
            };
            viewModel.FocusReminderRequested += (_, _) => FocusReminderRequested();
            SourceInitialized += (_, _) => InitializeHotkeys();
            Loaded += (_, _) =>
            {
                QueuePanelLayoutRestore(WindowState);
                UpdateTray(viewModel);
                if (DataContext is MainViewModel vm && vm.SettingsLoadWarning is string warning)
                    MessageBox.Show(this, warning, "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
                ShowOnboarding(viewModel);
            };
        }

        private void CenterStartupWindow()
        {
            // WorkArea excludes the Windows taskbar and is in WPF device-independent units.
            // Set normal bounds before applying the saved maximized state.
            Rect area = SystemParameters.WorkArea;
            if (area.Width <= 0 || area.Height <= 0) return;

            const double margin = 12;
            MinWidth = Math.Min(MinWidth, area.Width);
            MinHeight = Math.Min(MinHeight, area.Height);
            Width = Math.Min(Width, Math.Max(MinWidth, area.Width - 2 * margin));
            Height = Math.Min(Height, Math.Max(MinHeight, area.Height - 2 * margin));
            Left = area.Left + (area.Width - Width) / 2;
            Top = area.Top + (area.Height - Height) / 2;
        }

        private void ShowOnboarding(MainViewModel vm)
        {
            if (_onboardingChecked || _closing || vm.SettingsLoadWarning != null) return;
            _onboardingChecked = true;
            _settingsOpen = true;
            try
            {
                if (!vm.CurrentSettings.NeverShowTutorial)
                {
                    var tutorial = new TutorialView(false, vm.SaveTutorialPreference) { Owner = this };
                    if (tutorial.ShowDialog() != true) return;
                }

                // The old shortcut prompt marker identifies installations that already completed setup.
                if (vm.CurrentSettings.FirstLaunchSetupCompleted || ShortcutService.HasPrompted) return;
                var setup = new FirstLaunchSetupView(vm.CurrentSettings.StartWithWindows, (shortcut, autostart) =>
                {
                    if (shortcut) ShortcutService.CreateDesktopShortcut();
                    var candidate = vm.CurrentSettings.Copy();
                    candidate.StartWithWindows = autostart;
                    candidate.FirstLaunchSetupCompleted = true;
                    vm.SaveSettings(candidate);
                }) { Owner = this };
                setup.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "First-launch setup could not be completed. You can try again in Settings.\n\n" +
                    ex.Message, "Workflow Timer", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally { _settingsOpen = false; }
        }

        protected override void OnClosing(global::System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
            if (DataManagementService.ResetInProgress) e.Cancel = false;
            if (!e.Cancel && !DataManagementService.ResetInProgress && DataContext is MainViewModel pending &&
                !pending.ResolvePendingEdits())
                e.Cancel = true;
            if (!e.Cancel && !DataManagementService.ResetInProgress && DataContext is MainViewModel tasks && !tasks.Todo.TrySave())
            {
                MessageBox.Show(this, "Task changes could not be saved. Retry saving before closing.",
                    "Unsaved tasks", MessageBoxButton.OK, MessageBoxImage.Warning);
                e.Cancel = true;
            }
            if (!e.Cancel)
            {
                _closing = true;
                if (DataContext is MainViewModel vm)
                {
                    if (!DataManagementService.ResetInProgress)
                    {
                        try
                        {
                            vm.SaveMainWindowState(_lastRestorableState == WindowState.Maximized);
                            vm.SavePanelVisibility(!_leftCollapsed, !_rightCollapsed);
                        }
                        catch (Exception ex)
                        {
                            MessageBox.Show(this, "Could not remember the window state: " + ex.Message,
                                "Workflow Timer", MessageBoxButton.OK, MessageBoxImage.Warning);
                        }
                    }
                    vm.ShutdownFocusReminders();
                }
                _hotkeyService?.Dispose();
                _trayService?.Dispose();
            }
        }

        private void FocusReminderRequested()
        {
            if (_closing)
                return;
            if (_settingsOpen || !IsEnabled)
            {
                _reminderFocusDeferred = true;
                return;
            }
            _reminderFocusDeferred = false;
            RestoreMainWindow();
        }

        private void RestoreMainWindow()
        {
            if (_closing || _restoringFromTray) return;
            _restoringFromTray = true;
            try
            {
                var restoreState = _lastRestorableState;
                bool needsRestore = !IsVisible || WindowState == WindowState.Minimized;
                WindowFocusService.BringIntoFocus(this);
                if (needsRestore && WindowState != restoreState)
                    WindowState = restoreState;
            }
            finally
            {
                _restoringFromTray = false;
            }
        }

        private void UpdateTray(MainViewModel vm)
        {
            if (_closing) return;
            try
            {
                if (vm.CurrentSettings.MinimizeToTray && _trayService == null)
                    _trayService = new TrayService(this, vm,
                        () => !_closing && !_settingsOpen && IsEnabled, RestoreMainWindow);
                _trayService?.SetEnabled(vm.CurrentSettings.MinimizeToTray);
                if (!vm.CurrentSettings.MinimizeToTray && !IsVisible && IsLoaded)
                    RestoreMainWindow();
            }
            catch (Exception ex)
            {
                _trayService?.Dispose();
                _trayService = null;
                MessageBox.Show(this, "System tray is unavailable. Normal minimizing remains active.\n\n" + ex.Message,
                    "Workflow Timer", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            if (PanelGrid != null) TracePanelLayout("state changed");
            if (PanelGrid != null && WindowState != WindowState.Minimized)
                QueuePanelLayoutRestore(WindowState);
            if (!_closing && !_restoringFromTray && IsVisible && WindowState != WindowState.Minimized)
                _lastRestorableState = WindowState;
            if (!_closing && !_restoringFromTray && WindowState == WindowState.Minimized && _trayService != null &&
                DataContext is MainViewModel vm && vm.CurrentSettings.MinimizeToTray)
                Hide();
        }

        private void InitializeHotkeys()
        {
            if (DataContext is not MainViewModel vm)
                return;
            try
            {
                var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
                if (source == null) return;
                _hotkeyService = new HotkeyService(source);
                _hotkeyService.HotkeyPressed += (_, action) => DispatchHotkey(action);
                _hotkeyService.RegisterInitial(vm.CurrentSettings.Hotkeys);
            }
            catch (Exception ex)
            {
                global::System.Diagnostics.Trace.TraceWarning("Hotkey initialization: {0}", ex.Message);
            }
        }

        private void DispatchHotkey(HotkeyAction action)
        {
            if (_settingsOpen || _dispatchingHotkey || !IsEnabled ||
                DataContext is not MainViewModel vm)
                return;
            _dispatchingHotkey = true;
            try
            {
                if (action == HotkeyAction.ShowMainWindow)
                {
                    RestoreMainWindow();
                }
                else
                    vm.ExecuteHotkey(action);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Keyboard shortcut",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                _dispatchingHotkey = false;
            }
        }

        private void SaveSettingsWithHotkeys(MainViewModel vm, Settings settings)
        {
            SettingsService.Validate(settings);
            // Persist first. A Windows registration failure must not block saving preferences.
            vm.SaveSettings(settings);
            try
            {
                if (_hotkeyService == null) InitializeHotkeys();
                else _hotkeyService.Apply(settings.Hotkeys);
            }
            catch (Exception ex)
            {
                global::System.Diagnostics.Trace.TraceWarning("Hotkey update: {0}", ex.Message);
            }
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is not MainViewModel vm || !vm.CanEditSettings)
                return;

            var settings = new SettingsView(vm.CurrentSettings.Copy(),
                candidate => SaveSettingsWithHotkeys(vm, candidate))
            {
                Owner = this
            };
            _settingsOpen = true;
            try
            {
                settings.ShowDialog();
            }
            finally
            {
                _settingsOpen = false;
                if (_reminderFocusDeferred)
                {
                    _reminderFocusDeferred = false;
                    if (vm.IsFocusReminderAttentionActive)
                        FocusReminderRequested();
                }
            }
            if (settings.ResetDataRequested && vm.CanEditSettings)
            {
                try
                {
                    DataManagementService.PrepareReset();
                    Close();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Could not reset data: " + ex.Message,
                        "Workflow Timer", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }
}
