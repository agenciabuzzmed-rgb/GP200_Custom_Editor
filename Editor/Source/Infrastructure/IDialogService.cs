namespace Gp200.Replica;

// UI-neutral message dialogs. Shared code (Model/Services/Transport) must not
// reference WPF or Avalonia, so it asks questions through this interface.
// WPF: WpfDialogService (Editor/Source/UI). Avalonia: AvaloniaDialogService
// (Editor.Avalonia/Source/UI). Implementations translate text with UiText.T.
public enum DialogButtons{Ok,OkCancel,YesNo,YesNoCancel}
public enum DialogIcon{None,Information,Question,Warning,Error}
// Closing a dialog without a button returns the safe choice: Cancel for
// OkCancel/YesNoCancel, No for YesNo, Ok for Ok.
public enum DialogChoice{Ok,Cancel,Yes,No}
public interface IDialogService
{
    Task<DialogChoice> ShowAsync(object? owner,string text,string caption,DialogButtons buttons=DialogButtons.Ok,DialogIcon icon=DialogIcon.None);
}
public static class DialogService
{
    public static IDialogService? Current {get;set;}
    public static DialogChoice SafeDefault(DialogButtons buttons)=>buttons switch{DialogButtons.Ok=>DialogChoice.Ok,DialogButtons.YesNo=>DialogChoice.No,_=>DialogChoice.Cancel};
}
