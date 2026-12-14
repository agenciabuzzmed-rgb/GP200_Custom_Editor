using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
namespace Gp200.Replica;

// Placeholder for windows that are not ported to Avalonia yet (stage 3b).
// It never talks to the GP-200. "extra" shows an already ported panel.
internal sealed class UnderConstructionWindow:Window
{
    static string L(string en,string es)=>UiText.Language=="es"?es:en;
    internal UnderConstructionWindow(string title,Control? extra=null)
    {
        EditorWindow.StyleDialog(this);
        Title="GP-200 · "+title;Width=extra==null?460:640;SizeToContent=SizeToContent.Height;CanResize=false;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var panel=new StackPanel{Margin=new Thickness(22)};Content=panel;
        panel.Children.Add(new TextBlock{Text=title,FontSize=18,FontWeight=FontWeight.SemiBold});
        panel.Children.Add(new TextBlock{Text=L("🚧 Under construction · this window is not available in the macOS version yet.","🚧 En construcción · esta ventana todavía no está disponible en la versión para macOS."),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,16),Foreground=new SolidColorBrush(Color.Parse("#F2B66D"))});
        if(extra!=null)panel.Children.Add(new Border{Child=extra,Padding=new Thickness(14),Margin=new Thickness(0,0,0,16),Background=new SolidColorBrush(Color.Parse("#19212C")),CornerRadius=new CornerRadius(8)});
        var close=new Button{Content=L("Close","Cerrar"),IsDefault=true,IsCancel=true,HorizontalAlignment=HorizontalAlignment.Right};close.Click+=(_,_)=>Close();panel.Children.Add(close);
    }
}
