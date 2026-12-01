using System.Windows.Controls;

namespace Workflow_Timer.Views.MainWindowControls
{
    public partial class ScheduledActionControl : UserControl
    {
        // Prevent cosmetic row selection while preserving inline editors and action buttons.
        private void ActionList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ListBox list && list.SelectedItems.Count > 0)
                list.UnselectAll();
        }

        public ScheduledActionControl()
        {
            InitializeComponent();
        }
    }
}