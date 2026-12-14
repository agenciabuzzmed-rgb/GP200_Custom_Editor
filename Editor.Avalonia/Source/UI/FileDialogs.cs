using Avalonia.Controls;
using Avalonia.Platform.Storage;
namespace Gp200.Replica;

// Replaces Microsoft.Win32 OpenFileDialog/SaveFileDialog with Avalonia's StorageProvider.
// Filters use the WPF syntax ("Name|*.a;*.b|Other|*.c") so the strings stay the same.
internal static class FileDialogs
{
    internal static List<FilePickerFileType> Types(string filter)
    {
        var parts=filter.Split('|');var result=new List<FilePickerFileType>();
        for(int i=0;i+1<parts.Length;i+=2)result.Add(new FilePickerFileType(parts[i]){Patterns=parts[i+1].Split(';',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)});
        return result;
    }
    internal static async Task<string[]> OpenAsync(Window owner,string filter,bool multiple)
    {
        var files=await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions{AllowMultiple=multiple,FileTypeFilter=Types(filter)});
        return files.Select(f=>f.TryGetLocalPath()).Where(p=>p!=null).Select(p=>p!).ToArray();
    }
    internal static async Task<string?> SaveAsync(Window owner,string filter,string fileName)
    {
        var types=Types(filter);
        var file=await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions{SuggestedFileName=fileName,FileTypeChoices=types,DefaultExtension=Path.GetExtension(fileName).TrimStart('.'),ShowOverwritePrompt=true});
        return file?.TryGetLocalPath();
    }
}
