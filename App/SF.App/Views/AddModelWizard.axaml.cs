#region Usings
using Avalonia.Controls;
#endregion

namespace SF.App.Views;

internal sealed partial class AddModelWizard : UserControl
{
    public AddModelWizard()
    {
        InitializeComponent();
    }

    /// <summary>
    /// A Ctrl+click on the selected database type clears the list's selection while the type stays: select it again.
    /// </summary>
    private void OnKindChoiceSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var list = (ListBox)sender;
        if(list.SelectedIndex >= 0 || e.RemovedItems.Count == 0)
            return;

        list.SelectedItem = e.RemovedItems[0];
    }
}
