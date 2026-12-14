using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
namespace Gp200.Replica;

// Avalonia entry point. Same command line as the WPF Program:
// --english / --spanish and .prst paths; any other "--" option exits with code 2.
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            var unknown=args.FirstOrDefault(a=>a.StartsWith("--",StringComparison.Ordinal)&&a is not ("--english" or "--spanish"));
            if(unknown!=null){Console.Error.WriteLine("Unsupported command-line option.");return 2;}
            UiText.Language = args.Contains("--spanish") ? "es" : args.Contains("--english") ? "en" : AppPreferences.Load().Language;
            DialogService.Current = new AvaloniaDialogService();
            App.Paths = args.Where(p => p.EndsWith(".prst", StringComparison.OrdinalIgnoreCase)).ToArray();
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(UiText.T(e.Message)); return 1; }
    }
    public static AppBuilder BuildAvaloniaApp()=>AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();
}

public sealed class App:Application
{
    internal static string[] Paths=[];
    public override void Initialize()
    {
        Name="GP200 Replica";
        RequestedThemeVariant=ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        // Fluent uses the accent colour for sliders, checkboxes and selections.
        Resources["SystemAccentColor"]=Color.Parse("#2CBFB7");
        Resources["SystemAccentColorDark1"]=Color.Parse("#1A8F89");
        Resources["SystemAccentColorDark2"]=Color.Parse("#195759");
        Resources["SystemAccentColorDark3"]=Color.Parse("#123F41");
        Resources["SystemAccentColorLight1"]=Color.Parse("#40CEC5");
        Resources["SystemAccentColorLight2"]=Color.Parse("#70E0BA");
        Resources["SystemAccentColorLight3"]=Color.Parse("#A8F0E6");
    }
    public override void OnFrameworkInitializationCompleted()
    {
        if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow=new EditorWindow(Paths,!AppPreferences.ProfileSelectionRequired);
        base.OnFrameworkInitializationCompleted();
    }
}
