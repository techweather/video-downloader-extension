using Dlwithit.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dlwithit.App;

public sealed partial class PickerDialog : ContentDialog
{
    public PickerViewModel ViewModel { get; }

    public PickerDialog(PickerViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    /// <summary>Clicking anywhere on a row toggles it, like the Mac picker.</summary>
    private void OnRowClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is PickRowViewModel row) row.IsSelected = !row.IsSelected;
    }

    private void OnToggleAllClick(object sender, RoutedEventArgs e) => ViewModel.ToggleAll();
}
