using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
namespace Gp200.Replica;

// Global EQ part of the Settings window (WPF SettingsWindow "Global EQ" tab, graph only).
// Reading is read-only; dragging a point writes through DeviceSettings.ApplyAsync, which
// reads back and verifies, exactly like the WPF window. No automatic retry.
internal sealed class EqPanel:StackPanel
{
    static string L(string en,string es)=>UiText.Language=="es"?es:en;
    readonly ContentControl host=new();
    readonly TextBlock message=new(){TextWrapping=Avalonia.Media.TextWrapping.Wrap,Margin=new Thickness(0,8,0,0)};
    readonly Button read=new(){HorizontalAlignment=HorizontalAlignment.Left};
    bool busy;
    public EqPanel()
    {
        Children.Add(new TextBlock{Text="Global EQ",FontSize=16,Margin=new Thickness(0,0,0,8)});
        read.Content=L("Read GP-200","Leer GP-200");read.Click+=async(_,_)=>await Work(async()=>{Show(await DeviceSettings.ReadAsync());return L("Settings read.","Ajustes leídos.");});
        Children.Add(read);Children.Add(host);Children.Add(message);
        message.Text=L("Press Read GP-200 to load the current EQ.","Pulsa Leer GP-200 para cargar el EQ actual.");
    }
    void Show(DeviceSettings state)
    {
        var graph=new EqGraph(state);
        graph.Committed+=async changes=>await Work(async()=>
        {
            DeviceSettings latest=state;
            foreach(var change in changes)latest=await DeviceSettings.ApplyAsync(change);
            Show(latest);return L("EQ verified: frequency and gain updated.","EQ verificado: frecuencia y ganancia actualizadas.");
        });
        host.Content=graph;
    }
    async Task Work(Func<Task<string>> action)
    {
        if(busy)return;busy=true;read.IsEnabled=false;message.Text=L("Talking to the GP-200…","Comunicando con GP-200…");
        try{message.Text=await action();}catch(Exception ex){message.Text=ex.Message;host.Content=null;}
        finally{busy=false;read.IsEnabled=true;}
    }
}
