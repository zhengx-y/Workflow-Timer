using System.Windows.Controls;
using System.Windows.Input;

namespace Workflow_Timer.Views.MainWindowControls
{
    public partial class HistoryControl : UserControl
    {
        private void AgeDays_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (sender is TextBox box) box.SelectAll();
        }

        private void AgeDays_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not TextBox box || box.IsKeyboardFocusWithin) return;
            e.Handled = true;
            box.Focus();
            box.SelectAll();
        }

        public HistoryControl()
        {
            InitializeComponent();
        }
    }
}
