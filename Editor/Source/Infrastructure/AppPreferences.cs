using System.Text.Json;

namespace Gp200.Replica;

public sealed record AppPreferences
{
    public string Language {get;init;}="en";
    public string DeviceProfile {get;init;}="MX42";
    public string MidiInputName {get;init;}="";
    public string MidiOutputName {get;init;}="";
    public bool NeedsProfileSelection {get;init;}
    public static bool ProfileSelectionRequired {get;private set;}
    public static string? LoadWarning {get;private set;}
    public int ScalePercent {get;init;}=100;
    public string SnapToneLibraryPath {get;init;}=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"GP200 Replica","SnapTone Library");
    public string ManualPath {get;init;}=Path.Combine(AppContext.BaseDirectory,"Documentation","GP200-Manual.pdf");
    public string AnalysisPath {get;init;}=Path.Combine(AppContext.BaseDirectory,"Documentation");
    public string FirmwarePath {get;init;}=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"GP200","firmware.bin");
    public static string FilePath=>AppPaths.Preferences;
    public static AppPreferences Load()
    {
        string source=File.Exists(FilePath)?FilePath:AppPaths.LegacyPreferences;
        if(!File.Exists(source))return new();
        try{
            var value=JsonSerializer.Deserialize<AppPreferences>(File.ReadAllText(source))??new();
            if(value.DeviceProfile is "Custom" or "Custom5") {ProfileSelectionRequired=true;LoadWarning="Custom5 is no longer supported. Select Stock or Custom in Settings > Device profile, then restart.";return value with{DeviceProfile="Stock",NeedsProfileSelection=true};}
            value=Validate(value);
            if(value.NeedsProfileSelection){ProfileSelectionRequired=true;LoadWarning="Select Stock or Custom in Settings > Device profile, then restart.";}
            if(source!=FilePath)value.Save(); // atomic copy; legacy file is kept
            return value;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException or ArgumentException){ProfileSelectionRequired=true;LoadWarning="Preferences could not be loaded: "+e.Message;return new(){NeedsProfileSelection=true};}
    }
    public static AppPreferences Validate(AppPreferences value)
    {
        if(value.Language is not ("es" or "en"))throw new ArgumentException(UiText.T("Unsupported language."));
        if(value.DeviceProfile is not ("Stock" or "MX42"))throw new ArgumentException("Unknown device profile.");
        if(value.ScalePercent is not (100 or 110 or 120))throw new ArgumentException(UiText.T("La escala debe ser 100, 110 o 120 %."));
        foreach(string path in new[]{value.ManualPath,value.AnalysisPath,value.FirmwarePath,value.SnapToneLibraryPath})
            if(string.IsNullOrWhiteSpace(path)||!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\",StringComparison.Ordinal)||Uri.TryCreate(path,UriKind.Absolute,out var uri)&&(uri.Scheme is not "file"||uri.IsUnc))throw new ArgumentException(UiText.T("Las preferencias solo admiten rutas locales absolutas."));
        return value;
    }
    public void Save()
    {
        Validate(this);string folder=Path.GetDirectoryName(FilePath)!;Directory.CreateDirectory(folder);
        string temporary=Path.Combine(folder,$"preferences-{Guid.NewGuid():N}.tmp");
        try{File.WriteAllText(temporary,JsonSerializer.Serialize(this,new JsonSerializerOptions{WriteIndented=true}));File.Move(temporary,FilePath,true);}
        finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
}
