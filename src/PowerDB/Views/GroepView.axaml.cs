using Avalonia.Controls;
using Avalonia.Input;
using PowerDB.ViewModels;

namespace PowerDB.Views;

public partial class GroepView : UserControl
{
    public GroepView()
    {
        InitializeComponent();
    }

    void OpDubbel(object? sender, TappedEventArgs e)
    {
        if (DataContext is not GroepPaginaViewModel model || model.Rijen.Count == 0)
            return;
        model.Acties.Afspelen(model.Rijen.ToList(), model.Rijen[0]);
    }
}
