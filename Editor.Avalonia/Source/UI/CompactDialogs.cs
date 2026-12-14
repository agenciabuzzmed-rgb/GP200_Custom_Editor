using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
namespace Gp200.Replica;

// Avalonia counterpart of Editor/Source/UI/CompactDialogs.cs: smaller controls in dialogs.
public sealed partial class EditorWindow
{
    static void CompactDialogStyles(Window window)
    {
        window.Styles.Add(new Styles
        {
            Rule(x=>x.OfType<Button>(),Set(Avalonia.Controls.Button.FontSizeProperty,11d),Set(Avalonia.Controls.Button.PaddingProperty,new Thickness(7,4,7,4)),Set(Avalonia.Controls.Button.MinHeightProperty,26d)),
            Rule(x=>x.OfType<TextBox>(),Set(TextBox.FontSizeProperty,11d),Set(TextBox.PaddingProperty,new Thickness(7,4,7,4)),Set(TextBox.MinHeightProperty,26d)),
            Rule(x=>x.OfType<ComboBox>(),Set(ComboBox.FontSizeProperty,11d),Set(ComboBox.PaddingProperty,new Thickness(7,4,7,4)),Set(ComboBox.MinHeightProperty,26d)),
            Rule(x=>x.OfType<TabItem>(),Set(TabItem.FontSizeProperty,11d),Set(TabItem.PaddingProperty,new Thickness(9,6,9,6)),Set(TabItem.MinWidthProperty,105d)),
        });
    }
}
