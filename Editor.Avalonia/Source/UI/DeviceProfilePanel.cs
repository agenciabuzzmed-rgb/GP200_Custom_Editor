using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
namespace Gp200.Replica;

// Avalonia port of the WPF DeviceProfilePanel (Settings > Device profile).
// Same behaviour: the screen shows "Stock" and "Custom"; Custom is stored as "MX42"
// in AppPreferences.DeviceProfile. Saving does NOT reconnect or touch the pedal:
// it only writes the preference and asks the user to restart the editor.
internal sealed class DeviceProfilePanel:StackPanel
{
    static string L(string en,string es)=>UiText.Language=="es"?es:en;
    public DeviceProfilePanel()
    {
        var p=AppPreferences.Load();
        Children.Add(new TextBlock{Text=L("Device profile","Perfil del dispositivo"),FontSize=16,Margin=new Thickness(0,0,0,8)});
        var mode=new ComboBox{ItemsSource=new[]{"Stock","Custom"},SelectedIndex=p.DeviceProfile=="MX42"?1:0,Width=200,HorizontalAlignment=HorizontalAlignment.Left};Children.Add(mode);
        Children.Add(new TextBlock{Text=L("Select the installed firmware. Restart after changing profile.","Selecciona el firmware instalado y reinicia tras cambiar de perfil."),TextWrapping=Avalonia.Media.TextWrapping.Wrap,Margin=new Thickness(0,8,0,8)});
        var save=new Button{Content=L("Save profile","Guardar perfil"),HorizontalAlignment=HorizontalAlignment.Left};Children.Add(save);
        save.Click+=async(_,_)=>
        {
            var owner=TopLevel.GetTopLevel(this) as Window;
            try
            {
                (AppPreferences.Load() with{DeviceProfile=mode.SelectedIndex==1?"MX42":"Stock",NeedsProfileSelection=false}).Save();
                await UiDialogs.Show(owner!,L("Profile saved. Restart the editor to connect.","Perfil guardado. Reinicia el editor para conectar."),L("Device profile","Perfil del dispositivo"));
            }
            catch(Exception e){await UiDialogs.Show(owner!,e.Message,"Device profile");}
        };
    }
}
