using System.Windows;

namespace Gp200.Replica;

// WPF implementation of IDialogService. Uses the same MessageBox as UiDialogs.
internal sealed class WpfDialogService:IDialogService
{
    public Task<DialogChoice> ShowAsync(object? owner,string text,string caption,DialogButtons buttons=DialogButtons.Ok,DialogIcon icon=DialogIcon.None)
    {
        var wpfButtons=buttons switch{DialogButtons.OkCancel=>MessageBoxButton.OKCancel,DialogButtons.YesNo=>MessageBoxButton.YesNo,DialogButtons.YesNoCancel=>MessageBoxButton.YesNoCancel,_=>MessageBoxButton.OK};
        var wpfIcon=icon switch{DialogIcon.Information=>MessageBoxImage.Information,DialogIcon.Question=>MessageBoxImage.Question,DialogIcon.Warning=>MessageBoxImage.Warning,DialogIcon.Error=>MessageBoxImage.Error,_=>MessageBoxImage.None};
        var result=owner is Window window?UiDialogs.Show(window,text,caption,wpfButtons,wpfIcon):UiDialogs.Show(text,caption,wpfButtons,wpfIcon);
        return Task.FromResult(result switch{MessageBoxResult.OK=>DialogChoice.Ok,MessageBoxResult.Yes=>DialogChoice.Yes,MessageBoxResult.No=>DialogChoice.No,MessageBoxResult.Cancel=>DialogChoice.Cancel,_=>DialogService.SafeDefault(buttons)});
    }
}
