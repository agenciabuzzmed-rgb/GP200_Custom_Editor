using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
namespace Gp200.Replica;

// Avalonia implementation of IDialogService (the WPF one is WpfDialogService).
// Avalonia dialogs are asynchronous: callers must await the answer.
internal sealed class AvaloniaDialogService:IDialogService
{
    public async Task<DialogChoice> ShowAsync(object? owner,string text,string caption,DialogButtons buttons=DialogButtons.Ok,DialogIcon icon=DialogIcon.None)
    {
        var window=new MessageWindow(UiText.T(text),UiText.T(caption),buttons,icon);
        var parent=owner as Window??(Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if(parent!=null&&parent.IsVisible)await window.ShowDialog(parent);
        else
        {
            var closed=new TaskCompletionSource();window.Closed+=(_,_)=>closed.TrySetResult();window.Show();await closed.Task;
        }
        return window.Choice;
    }
}

// Message box. Closing it without a button keeps the safe default
// (Cancel / No), exactly like the WPF MessageBox.
internal sealed class MessageWindow:Window
{
    internal DialogChoice Choice {get;private set;}
    static string L(string en,string es)=>UiText.Language=="es"?es:en;
    internal MessageWindow(string text,string caption,DialogButtons buttons,DialogIcon icon)
    {
        Choice=DialogService.SafeDefault(buttons);
        EditorWindow.StyleDialog(this);
        Title=caption;SizeToContent=SizeToContent.WidthAndHeight;CanResize=false;WindowStartupLocation=WindowStartupLocation.CenterOwner;MinWidth=320;MaxWidth=620;
        var panel=new DockPanel{Margin=new Thickness(20)};Content=panel;
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,16,0,0)};DockPanel.SetDock(row,Dock.Bottom);panel.Children.Add(row);
        string mark=icon switch{DialogIcon.Warning=>"⚠",DialogIcon.Error=>"⛔",DialogIcon.Question=>"?",DialogIcon.Information=>"ℹ",_=>""};
        var body=new StackPanel{Orientation=Orientation.Horizontal};
        if(mark.Length>0)body.Children.Add(new TextBlock{Text=mark,FontSize=26,Margin=new Thickness(0,0,14,0),VerticalAlignment=VerticalAlignment.Top,Foreground=new SolidColorBrush(Color.Parse(icon==DialogIcon.Question||icon==DialogIcon.Information?"#70E0BA":"#F2B66D"))});
        body.Children.Add(new SelectableTextBlock{Text=text,TextWrapping=TextWrapping.Wrap,MaxWidth=520,FontSize=13,VerticalAlignment=VerticalAlignment.Center});
        panel.Children.Add(body);
        void Add(string label,DialogChoice choice,bool isDefault=false,bool isCancel=false)
        {
            var button=new Button{Content=label,MinWidth=88,IsDefault=isDefault,IsCancel=isCancel,Margin=new Thickness(8,0,0,0),HorizontalContentAlignment=HorizontalAlignment.Center};
            button.Click+=(_,_)=>{Choice=choice;Close();};row.Children.Add(button);
        }
        switch(buttons)
        {
            case DialogButtons.OkCancel:Add("OK",DialogChoice.Ok,true);Add(L("Cancel","Cancelar"),DialogChoice.Cancel,isCancel:true);break;
            case DialogButtons.YesNo:Add(L("Yes","Sí"),DialogChoice.Yes,true);Add("No",DialogChoice.No,isCancel:true);break;
            case DialogButtons.YesNoCancel:Add(L("Yes","Sí"),DialogChoice.Yes,true);Add("No",DialogChoice.No);Add(L("Cancel","Cancelar"),DialogChoice.Cancel,isCancel:true);break;
            default:Add("OK",DialogChoice.Ok,true,true);break;
        }
        KeyDown+=(_,e)=>{if(e.Key==Key.Escape){Choice=DialogService.SafeDefault(buttons);Close();}};
    }
}

// Same entry points as the WPF UiDialogs, but awaitable.
public static class UiDialogs
{
    public static Task<DialogChoice> Show(string text,string caption,DialogButtons buttons=DialogButtons.Ok,DialogIcon icon=DialogIcon.None)=>DialogService.Current!.ShowAsync(null,text,caption,buttons,icon);
    public static Task<DialogChoice> Show(Window owner,string text,string caption,DialogButtons buttons=DialogButtons.Ok,DialogIcon icon=DialogIcon.None)=>DialogService.Current!.ShowAsync(owner,text,caption,buttons,icon);
}
