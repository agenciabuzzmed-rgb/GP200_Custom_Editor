using System.Windows;

namespace Gp200.Replica;

public static class UiDialogs
{
    public static MessageBoxResult Show(string text,string caption,MessageBoxButton buttons=MessageBoxButton.OK,MessageBoxImage icon=MessageBoxImage.None)=>MessageBox.Show(UiText.T(text),UiText.T(caption),buttons,icon);
    public static MessageBoxResult Show(Window owner,string text,string caption,MessageBoxButton buttons=MessageBoxButton.OK,MessageBoxImage icon=MessageBoxImage.None)=>MessageBox.Show(owner,UiText.T(text),UiText.T(caption),buttons,icon);
}
