using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using FAForever.MapEditor.App.ViewModels;

namespace FAForever.MapEditor.App.Views;

/// <summary>
/// The progress of a render over the 3D view; Escape cancels it, and the Cancel button has the keyboard while it shows.
/// </summary>
public sealed partial class RenderProgressOverlay : UserControl
{
    public RenderProgressOverlay()
    {
        InitializeComponent();
        PropertyChanged += (_, change) =>
        {
            if (change.Property == IsVisibleProperty && IsVisible)
            {
                Dispatcher.UIThread.Post(() => CancelButton.Focus(), DispatcherPriority.Loaded);
            }
        };
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape && DataContext is MainViewModel model && model.CancelRender())
        {
            e.Handled = true;
        }
    }
}
