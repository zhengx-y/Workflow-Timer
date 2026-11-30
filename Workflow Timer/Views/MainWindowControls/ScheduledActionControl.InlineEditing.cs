using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Threading;
using Workflow_Timer.Viewmodels;
using Workflow_Timer.Views.Controls;

namespace Workflow_Timer.Views.MainWindowControls
{
    public partial class ScheduledActionControl
    {
        private void ActionName_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (sender is TextBox box) box.SelectAll();
        }

        private void ActionName_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is TextBox box && !box.IsKeyboardFocusWithin)
            {
                e.Handled = true;
                box.Focus();
                box.SelectAll();
            }
        }

        private void ActionOffsetLostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            // Defer reordering until the focus transition has finished.
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new global::System.Action(() =>
            {
                // Moving between hours, minutes and seconds is still editing the same offset.
                if (sender is TimeSpinnerControl spinner && spinner.IsKeyboardFocusWithin)
                    return;
                if (DataContext is MainViewModel vm)
                    vm.SortActionRows();
            }));
        }
    }
}
