using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
namespace Gp200.Replica;

// Avalonia port of Editor/Source/UI/ModernWorkspace.cs. The WPF XAML styles
// (ModernStyles) are rebuilt as Avalonia styles in C# on top of the Fluent dark theme.
public sealed partial class EditorWindow
{
    readonly TextBlock connectionBadge=new(){FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(20,0,0,0)};
    readonly StackPanel patchOverview=new();
    Button? nativeNamButton;
    Action<double>? applyInterfaceScale;
    static Border Card(Control child,int padding=12)=>new(){Child=child,Padding=new Thickness(padding),Background=PanelBrush,BorderBrush=Brush("#2C3744"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(9)};
    // Settings tabs ported so far: Device profile, MIDI ports, Global EQ (other WPF tabs are still missing).
    static Control SettingsTabs()
    {
        Control Tab(Control c)=>new ScrollViewer{Content=c,Padding=new Thickness(12),MaxHeight=420};
        return new TabControl{TabStripPlacement=Dock.Left,ItemsSource=new[]
        {
            new TabItem{Header=UiText.T("Device profile"),Content=Tab(new DeviceProfilePanel())},
            new TabItem{Header="MIDI",Content=Tab(new MidiPortsPanel())},
            new TabItem{Header="Global EQ",Content=Tab(new EqPanel())}
        }};
    }
    Grid BuildModernShell()
    {
        InstallModernStyles();
        var root=new Grid{Margin=new Thickness(16),Background=BackgroundBrush};root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.RowDefinitions.Add(new());root.RowDefinitions.Add(new(){Height=GridLength.Auto});
        var header=new Grid();header.ColumnDefinitions.Add(new(){Width=GridLength.Auto});header.ColumnDefinitions.Add(new());header.ColumnDefinitions.Add(new(){Width=GridLength.Auto});var brand=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};brand.Children.Add(Text("GP-200",27,FontWeight.Bold));brand.Children.Add(connectionBadge);
        var tools=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        tools.Children.Add(Button(UiText.T("Deshacer"),()=>History(false)));tools.Children.Add(Button(UiText.T("Rehacer"),()=>History(true)));
        // These panels are not ported yet (stage 3b): they open an "under construction" window.
        tools.Children.Add(Button("Load IR",()=>OpenDevicePanel(()=>new UnderConstructionWindow("Load IR"))));
        tools.Children.Add(Button("Load SnapTone",()=>OpenDevicePanel(()=>new UnderConstructionWindow("Load SnapTone"))));
        nativeNamButton=Button("Load NAM",()=>{OpenDevicePanel(()=>new UnderConstructionWindow("Load NAM"));});nativeNamButton.Content="Load NAM";nativeNamButton.IsVisible=catalog.IsMx42;tools.Children.Add(nativeNamButton);
        tools.Children.Add(Button("Settings",()=>OpenDevicePanel(()=>new UnderConstructionWindow("Settings",SettingsTabs()))));
        Grid.SetColumn(tools,2);header.Children.Add(tools);header.Children.Add(brand);
        sceneToolbar.Toggle.Classes.Add("chain-toggle");sceneToolbar.Toggle.FontSize=12;
        sceneToolbar.Execute=ExecuteToolbarScene;sceneToolbar.Failed=e=>{status.Text=e.Message;_=UiDialogs.Show(this,e.Message,"Scenes");};
        SetupChainControls();var featureSwitches=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};featureSwitches.Children.Add(sceneToolbar);featureSwitches.Children.Add(enableChain);Grid.SetColumn(featureSwitches,1);header.Children.Add(featureSwitches);sceneToolbar.Session(catalog.IsMx42,false,null);
        var top=Card(header,14);top.Margin=new Thickness(0,0,0,12);root.Children.Add(top);
        var body=new Grid();body.ColumnDefinitions.Add(new(){Width=new GridLength(4,GridUnitType.Star)});body.ColumnDefinitions.Add(new(){Width=new GridLength(12)});body.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star),MinWidth=302});
        details.RowDefinitions.Add(new());details.RowDefinitions.Add(new(){Height=GridLength.Auto});
        var workspace=new Grid();workspace.ColumnDefinitions.Add(new(){Width=new GridLength(2,GridUnitType.Star),MinWidth=300,MaxWidth=510});workspace.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star),MinWidth=180});workspace.ColumnDefinitions.Add(new(){Width=new GridLength(210)});
        // Keep the controls compact; distribute extra width to readable names.
        tabs.Background=PanelBrush;tabs.Foreground=TextBrush;
        var effect=Card(tabs,0);effect.Margin=new Thickness(0,0,10,0);workspace.Children.Add(effect);
        var algorithms=Card(algorithmHost,8);algorithms.Margin=new Thickness(0,0,10,0);Grid.SetColumn(algorithms,1);workspace.Children.Add(algorithms);
        var presetColumn=new DockPanel();var currentInfo=new StackPanel();title.FontSize=17;title.FontWeight=FontWeight.SemiBold;title.TextWrapping=TextWrapping.Wrap;subtitle.FontSize=10;subtitle.Foreground=Muted;subtitle.TextWrapping=TextWrapping.Wrap;subtitle.Margin=new Thickness(0,5,0,10);currentInfo.Children.Add(title);currentInfo.Children.Add(subtitle);currentInfo.Children.Add(presetSummary);
        var infoCard=Card(currentInfo,12);infoCard.Margin=new Thickness(0,0,0,10);DockPanel.SetDock(infoCard,Dock.Top);presetColumn.Children.Add(infoCard);
        var patch=new StackPanel();var patchButton=Button("Patch Setting  ⚙",OpenPatchSettings);patchButton.Margin=new Thickness(0,0,0,12);patch.Children.Add(patchButton);patch.Children.Add(patchOverview);presetColumn.Children.Add(Card(patch,12));Grid.SetColumn(presetColumn,2);workspace.Children.Add(presetColumn);details.Children.Add(workspace);
        // The overlay draws drag feedback above the chain (WPF used an AdornerLayer).
        var chainLayer=new Panel();chainLayer.Children.Add(chain);chainLayer.Children.Add(chainOverlay);
        var chainHost=new ScrollViewer{Content=chainLayer,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};var chainContents=new StackPanel();chainContents.Children.Add(chainOptions);chainContents.Children.Add(chainHost);var chainCard=Card(chainContents,8);chainCard.Margin=new Thickness(0,12,0,0);Grid.SetRow(chainCard,1);details.Children.Add(chainCard);body.Children.Add(details);
        chainHost.SizeChanged+=(_,e)=>ResizeChain(e.NewSize.Width);
        var sidebar=Card(BuildWorkspaceSidebar(),0);Grid.SetColumn(sidebar,2);body.Children.Add(sidebar);Grid.SetRow(body,1);root.Children.Add(body);
        status.Foreground=Muted;status.FontSize=11;status.Margin=new Thickness(4,10,0,0);status.Text=UiText.T("Abre tus presets para explorar bloques, parámetros y asignaciones.");Grid.SetRow(status,2);root.Children.Add(status);UpdateModernConnection();return root;
    }
    void UpdateModernConnection(){connectionBadge.Text=(live!=null?"●  GP-200 USB":"○  GP-200 USB")+" · "+(catalog.IsMx42?"Custom":"Stock")+(catalog.IsMx42&&live!=null?" · live":"");connectionBadge.Foreground=live!=null?Accent:Muted;ToolTip.SetTip(connectionBadge,catalog.ProfileStatus);if(nativeNamButton!=null){nativeNamButton.Content="Load NAM";nativeNamButton.IsVisible=catalog.IsMx42;}UpdateChainInteraction();}
    void ResizeChain(double width)
    {
        foreach(var ribbon in chain.Children.OfType<ParallelChainRibbon>())ribbon.Resize(width);
        double blockWidth=Math.Max(66,(width-12*22-4)/11);
        foreach(var block in chain.Children.OfType<StackPanel>())
        {
            if(!block.Children.OfType<ComboBox>().Any())continue;
            foreach(var selector in block.Children.OfType<ComboBox>())selector.Width=blockWidth;
            foreach(var button in block.Children.OfType<Button>())
            {
                button.Width=blockWidth;
                if(button.Content is StackPanel content)
                    foreach(var icon in content.Children.OfType<Image>())icon.Width=blockWidth-6;
            }
        }
    }
    void ScrollActivePresetToTop()
    {
        var entry=current;
        Dispatcher.UIThread.Post(()=>
        {
            if(entry==null||current!=entry||!LibraryRows().Contains(entry))return;
            library.ScrollIntoView(entry);library.UpdateLayout();
            var viewer=library.FindDescendantOfType<ScrollViewer>();if(viewer==null)return;
            if(library.ContainerFromItem(entry) is Control item&&item.TranslatePoint(new Point(),viewer) is Point offset)
                viewer.Offset=new Vector(viewer.Offset.X,viewer.Offset.Y+offset.Y);
        },DispatcherPriority.Loaded);
    }
    void InstallModernStyles()
    {
        StyleDialog(this);
    }
    internal static void StyleDialog(Window window)
    {
        window.Background=BackgroundBrush;window.Foreground=TextBrush;
        window.Styles.Add(ModernStyles());
        if(window is not EditorWindow)CompactDialogStyles(window);
    }
    static Setter Set(AvaloniaProperty property,object? value)=>new(property,value);
    static Style Rule(Func<Selector?,Selector> selector,params Setter[] setters){var style=new Style(selector);foreach(var setter in setters)style.Setters.Add(setter);return style;}
    // Same colours as the WPF ModernStyles resource dictionary.
    static Styles ModernStyles()=>new()
    {
        Rule(x=>x.OfType<Button>(),Set(Avalonia.Controls.Button.BackgroundProperty,Brush("#263442")),Set(Avalonia.Controls.Button.ForegroundProperty,Brush("#EAF0F7")),Set(Avalonia.Controls.Button.PaddingProperty,new Thickness(13,9)),Set(Avalonia.Controls.Button.MarginProperty,new Thickness(0,0,7,0)),Set(Avalonia.Controls.Button.CursorProperty,new Cursor(StandardCursorType.Hand)),Set(Avalonia.Controls.Button.FontSizeProperty,12d),Set(Avalonia.Controls.Button.CornerRadiusProperty,new CornerRadius(6)),Set(Avalonia.Controls.Button.BorderThicknessProperty,new Thickness(1)),Set(Avalonia.Controls.Button.BorderBrushProperty,Brush("#3A4858"))),
        Rule(x=>x.OfType<Button>().Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),Set(ContentPresenter.BackgroundProperty,Brush("#344858")),Set(ContentPresenter.BorderBrushProperty,Brush("#4A8D91")),Set(ContentPresenter.ForegroundProperty,Brush("#EAF0F7"))),
        Rule(x=>x.OfType<Button>().Class(":pressed").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),Set(ContentPresenter.BackgroundProperty,Brush("#1A5357"))),
        Rule(x=>x.OfType<Button>().Class(":disabled"),Set(Visual.OpacityProperty,.4)),
        Rule(x=>x.OfType<Button>().Class(":disabled").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),Set(ContentPresenter.BackgroundProperty,Brush("#263442")),Set(ContentPresenter.ForegroundProperty,Brush("#EAF0F7"))),
        Rule(x=>x.OfType<TextBox>(),Set(TextBox.ForegroundProperty,Brush("#EAF0F7")),Set(TextBox.BackgroundProperty,Brush("#111923")),Set(TextBox.CaretBrushProperty,Brush("#31D8CA")),Set(TextBox.SelectionBrushProperty,Brush("#2C666B")),Set(TextBox.BorderBrushProperty,Brush("#354252")),Set(TextBox.BorderThicknessProperty,new Thickness(1)),Set(TextBox.PaddingProperty,new Thickness(8,6)),Set(TextBox.FontSizeProperty,12d),Set(TextBox.CornerRadiusProperty,new CornerRadius(5)),Set(TextBox.MinHeightProperty,30d)),
        Rule(x=>x.OfType<TextBox>().Class(":pointerover").Template().OfType<Border>().Name("PART_BorderElement"),Set(Border.BackgroundProperty,Brush("#111923")),Set(Border.BorderBrushProperty,Brush("#4A8D91"))),
        Rule(x=>x.OfType<TextBox>().Class(":focus").Template().OfType<Border>().Name("PART_BorderElement"),Set(Border.BackgroundProperty,Brush("#111923")),Set(Border.BorderBrushProperty,Brush("#31D8CA"))),
        Rule(x=>x.OfType<TextBox>().Class(":focus"),Set(TextBox.ForegroundProperty,Brush("#EAF0F7"))),
        Rule(x=>x.OfType<ComboBox>(),Set(ComboBox.ForegroundProperty,Brush("#EAF0F7")),Set(ComboBox.BackgroundProperty,Brush("#202D3B")),Set(ComboBox.BorderBrushProperty,Brush("#354252")),Set(ComboBox.FontSizeProperty,11d),Set(ComboBox.PaddingProperty,new Thickness(7,5)),Set(ComboBox.MinHeightProperty,29d),Set(ComboBox.CornerRadiusProperty,new CornerRadius(5))),
        Rule(x=>x.OfType<ComboBox>().Class(":disabled"),Set(Visual.OpacityProperty,.4)),
        Rule(x=>x.OfType<ListBox>(),Set(ListBox.BackgroundProperty,Brush("#19212C")),Set(ListBox.ForegroundProperty,Brush("#EAF0F7")),Set(ListBox.BorderBrushProperty,Brush("#354252"))),
        Rule(x=>x.OfType<ListBoxItem>(),Set(ListBoxItem.ForegroundProperty,Brush("#D5E0ED")),Set(ListBoxItem.PaddingProperty,new Thickness(7,5)),Set(ListBoxItem.MarginProperty,new Thickness(0,1)),Set(ListBoxItem.CornerRadiusProperty,new CornerRadius(4)),Set(ListBoxItem.MinHeightProperty,0d)),
        Rule(x=>x.OfType<ListBoxItem>().Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),Set(ContentPresenter.BackgroundProperty,Brush("#283947")),Set(ContentPresenter.ForegroundProperty,Brush("#EAF0F7"))),
        Rule(x=>x.OfType<ListBoxItem>().Class(":selected").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),Set(ContentPresenter.BackgroundProperty,Brush("#195759")),Set(ContentPresenter.BorderBrushProperty,Brush("#30BDB5")),Set(ContentPresenter.BorderThicknessProperty,new Thickness(1)),Set(ContentPresenter.ForegroundProperty,Brush("#F1FFFF"))),
        Rule(x=>x.OfType<CheckBox>().Class("chain-toggle"),Set(CheckBox.ForegroundProperty,Brush("#B7C8D8")),Set(CheckBox.FontSizeProperty,10d),Set(CheckBox.CursorProperty,new Cursor(StandardCursorType.Hand)),Set(CheckBox.MinHeightProperty,0d),Set(CheckBox.PaddingProperty,new Thickness(4,0,0,0))),
        Rule(x=>x.OfType<ContextMenu>(),Set(ContextMenu.BackgroundProperty,Brush("#1C2733")),Set(ContextMenu.ForegroundProperty,Brush("#EAF0F7")),Set(ContextMenu.BorderBrushProperty,Brush("#405568"))),
        Rule(x=>x.OfType<ToolTip>(),Set(ToolTip.MaxWidthProperty,420d)),
    };
}
