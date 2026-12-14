using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Gp200.Replica;

// Avalonia port of Editor/Source/UI/EditorWindow.cs. The editing, live and save
// logic is the same line by line; only the WPF calls changed. Differences:
// - dialogs are awaited (Avalonia has no blocking MessageBox);
// - the effect panel is a ContentControl (the WPF TabControl had one hidden tab);
// - the unused General/Expressions/Controls/Comparison/Info builders were not ported.
public sealed partial class EditorWindow:Window
{
    static readonly IBrush BackgroundBrush=Brush("#10151C"),PanelBrush=Brush("#19212C"),TextBrush=Brush("#EAF0F7"),Muted=Brush("#91A1B4"),Accent=Brush("#70E0BA");
    readonly Catalog catalog=CatalogRuntime.Current;
    readonly List<LibraryEntry> entries=[];
    readonly ListBox library=new();
    readonly TextBox search=new();
    readonly TextBlock title=new(),subtitle=new(),status=new();
    readonly StackPanel chain=new(){Orientation=Orientation.Horizontal};
    readonly StackPanel parameterPanel=new();
    readonly ContentControl tabs=new();
    readonly Grid details=new();
    readonly ContentControl presetSummary=new();
    readonly TextBox name=new(),volume=new(),tempo=new();
    LibraryEntry? current;
    int selectedModule=3;
    bool updating;
    LiveEditing? live;
    LibraryEntry? liveEntry;
    bool liveBusy;
    readonly LiveEditCoordinator liveEdits=new();
    PresetDocument? pendingLive {get=>liveEdits.Pending;set=>liveEdits.Pending=value;}
    PresetDocument? desiredLive {get=>liveEdits.Desired;set=>liveEdits.Desired=value;}
    bool livePump=>liveEdits.Running;
    bool polling;
    DateTime nextStoredCheck;
    readonly DevicePollSchedule devicePollSchedule=new();
    bool sliderGesture;
    bool chainGesture;
    bool renderQueued;
    readonly DispatcherTimer refreshTimer=new(){Interval=TimeSpan.FromMilliseconds(150)};
    readonly Button liveButton=new(){Content=UiText.T("Conectar · edición en vivo")};

    bool autoConnect;
    bool devicePanelOpen;
    DateTime nextConnect;
    bool closeConfirmed;
    public EditorWindow():this([],false){}
    public EditorWindow(string[] paths,bool autoConnect=true)
    {
        this.autoConnect=autoConnect;
        Opened+=async(_,_)=>{if(AppPreferences.ProfileSelectionRequired){status.Text=AppPreferences.LoadWarning??"Select device profile.";await UiDialogs.Show(this,status.Text,"Device profile");}else await TryAutoConnect();};
        Title=UiText.T("GP200 Replica · Editor local");Width=1380;Height=930;MinWidth=1080;MinHeight=760;
        Background=BackgroundBrush;Foreground=TextBrush;FontSize=14;
        var root=BuildModernShell();
        var scaleHost=new LayoutTransformControl{Child=root};
        Content=scaleHost;
        void ApplyScale(double scale)
        {
            scaleHost.LayoutTransform=new ScaleTransform(scale,scale);
            var area=WorkArea();Width=Math.Min(1380*scale,area.Width);Height=Math.Min(930*scale,area.Height);
        }
        applyInterfaceScale=ApplyScale;
        ApplyScale(AppPreferences.Load().ScalePercent/100.0);
        refreshTimer.Tick+=async(_,_)=>{if(live==null)await TryAutoConnect();else await PollDevice();UpdateModernConnection();await RefreshSceneToolbar();if(renderQueued&&!sliderGesture&&!liveBusy&&!livePump)Render();};refreshTimer.Start();Closed+=(_,_)=>refreshTimer.Stop();
        Closing+=(_,eventArgs)=>
        {
            if(liveBusy||loadingLibrary){eventArgs.Cancel=true;return;}
            if(closeConfirmed||!entries.Any(e=>e.Dirty))return;
            // Avalonia cannot block here for an answer: cancel, ask, then close again.
            eventArgs.Cancel=true;
            Dispatcher.UIThread.Post(async()=>
            {
                if(await UiDialogs.Show(this,UiText.T("Hay cambios locales sin exportar. ¿Cerrar?"),UiText.T("Cambios locales"),DialogButtons.YesNo,DialogIcon.Question)!=DialogChoice.Yes)return;
                if(liveBusy||loadingLibrary)return;
                closeConfirmed=true;Close();
            });
        };
        foreach(string path in paths)Load(path);
        RefreshLibrary();if(entries.Count>0){library.SelectedItem=entries[0];status.Text=UiText.T($"{entries.Count} presets abiertos. Los originales se conservan.");}else RenderEmpty();
    }
    // Replaces SystemParameters.WorkArea: usable area of the screen showing this window.
    Size WorkArea()
    {
        try
        {
            var screen=Screens.ScreenFromWindow(this)??Screens.Primary;
            if(screen!=null)return new Size(screen.WorkingArea.Width/screen.Scaling,screen.WorkingArea.Height/screen.Scaling);
        }
        catch(Exception e) when(e is InvalidOperationException or NullReferenceException){}
        return new Size(double.PositiveInfinity,double.PositiveInfinity);
    }
    static IBrush Brush(string color)=>new SolidColorBrush(Color.Parse(color));
    static TextBlock Text(string value,double size=14,FontWeight? weight=null,IBrush? brush=null)=>new(){Text=value,FontSize=size,FontWeight=weight??FontWeight.Normal,Foreground=brush??TextBrush,TextWrapping=TextWrapping.Wrap};
    Button Button(string label,Action action)
    {
        var button=new Button{Content=label};button.Click+=(_,_)=>Guard(action);return button;
    }
    void Guard(Action action)
    {
        try{action();}catch(Exception error){status.Text=error.Message;_=UiDialogs.Show(this,error.Message,UiText.T("GP200 Replica"),DialogButtons.Ok,DialogIcon.Warning);}
    }
    async Task Open()
    {
        var files=await FileDialogs.OpenAsync(this,UiText.Filter("GP-200 preset (*.prst)|*.prst"),true);
        if(files.Length==0)return;
        var failures=new List<string>();
        foreach(string path in files){try{Load(path);}catch(Exception e){failures.Add($"{Path.GetFileName(path)}: {e.Message}");}}
        librarySource.SelectedIndex=0;RefreshLibrary();if(entries.Any(e=>!e.DeviceSlot.HasValue))library.SelectedItem=entries.Last(e=>!e.DeviceSlot.HasValue);
        status.Text=failures.Count==0?UiText.T($"{entries.Count} presets abiertos. Sin cambios en el equipo."):string.Join(" | ",failures);
    }
    void Load(string path)
    {
        path=Path.GetFullPath(path);if(entries.Any(e=>StringComparer.OrdinalIgnoreCase.Equals(e.Path,path)))return;
        byte[] data=File.ReadAllBytes(path);entries.Add(new(){Path=path,Original=data,Document=new(data)});
    }
    void OpenSnapshot(PresetDocument document)
    {
        var entry=entries.FirstOrDefault(e=>e.DeviceSlot==document.Index);
        if(entry==null){entry=new LibraryEntry{Path=$"GP-200 · {BankService.Position(document.Index)}",Original=document.ToBytes(),Document=document,DeviceSnapshot=true,DeviceSlot=document.Index};entries.Add(entry);}else entry.Document=document;
        if(librarySource.ItemCount>0)librarySource.SelectedIndex=1;
        entry.EditingBaseline??=document.ToBytes();current=entry;RefreshLibrary();library.SelectedItem=entry;Render();
    }
    void OpenDevicePanel(Func<Window> create)
    {
        if(liveBusy||livePump)throw new InvalidOperationException(UiText.T("Espera a que se confirme la edición pendiente."));
        live=null;liveEntry=null;liveButton.Content=UiText.T("Conectar · edición en vivo");Title=UiText.T("GP200 Replica · Editor local");
        devicePanelOpen=true;
        _=ShowDevicePanel(create);
    }
    async Task ShowDevicePanel(Func<Window> create)
    {
        bool patchRequested=false;
        try{var window=create();if(window is SettingsWindow settings)settings.PatchSettingsRequested+=()=>patchRequested=true;await window.ShowDialog(this);}
        catch(Exception error){status.Text=error.Message;}
        finally{devicePanelOpen=false;}
        Render();
        if(patchRequested)_=OpenPatchAfterSettings();else if(autoConnect)_=TryAutoConnect();
    }
    async Task SaveDevice(int? destination=null)
    {
        var entry=current;
        if(liveBusy||livePump){status.Text=UiText.T("Espera a que termine la edición pendiente.");return;}
        if(live==null||entry==null||entry!=liveEntry){status.Text=UiText.T("Conecta primero la edición en vivo del preset activo. Para importar una copia local usa Importar.");return;}
        liveBusy=true;IsEnabled=false;
        try
        {
            int target=destination??entry.Document.Index;
            var service=new BankService();var saved=await service.SaveActiveAsync(target,entry.DeviceSlot,entry.LoopDraft);
            if(target==entry.Document.Index)
            {entry.ConfirmSceneStore();entry.Original=saved.ToBytes();entry.EditingBaseline=saved.ToBytes();entry.Document=saved;live?.AcceptSnapshot(saved);}
            else
            {
                var stored=entries.FirstOrDefault(e=>e.DeviceSlot==target);
                if(stored==null){stored=new LibraryEntry{Path=$"GP-200 · {BankService.Position(target)}",Original=saved.ToBytes(),Document=saved,DeviceSnapshot=true,DeviceSlot=target};entries.Add(stored);}
                stored.Original=saved.ToBytes();stored.EditingBaseline=saved.ToBytes();stored.Document=saved;stored.Undo.Clear();stored.Redo.Clear();stored.ConfirmSceneStore();
            }
            RefreshLibrary();Render();status.Text=UiText.T("Guardado y verificado en GP-200. ")+BankService.Position(target)+UiText.T(". Copia anterior: ")+service.LastBackupDirectory;
        }
        catch(Exception error){status.Text=error.Message;await UiDialogs.Show(this,error.Message,UiText.T("Guardar GP-200"));}
        finally{liveBusy=false;IsEnabled=true;}
    }
    async Task PollDevice()
    {
        if(polling||sceneStatusPolling||liveBusy||livePump||loadingLibrary||sliderGesture||chainGesture||devicePanelOpen||live==null||liveEntry==null||!devicePollSchedule.Due(DateTime.UtcNow))return;
        polling=true;bool changed=false;var session=live;var entry=liveEntry;
        try
        {
            var actual=await session.ReadCurrentAsync();
            BranchPan? pan=null;
            if(ChainRouting.Enabled(actual.FxLoopMode)&&Mx42Integration.Supports(Mx42Capability.BranchPan)){
                pan=await session.ReadBranchPanAsync();
                if(pan!=null&&pan.Slot!=actual.Index)return;
            }
            if(live!=session||liveEntry!=entry||liveBusy||livePump||pendingLive!=null||sliderGesture)return;
            bool panChanged=pan!=branchPan||panSession!=session;
            branchPan=pan;panSession=session;
            session.AcceptSnapshot(actual);lastPolledSnapshotUtc=DateTime.UtcNow;
            if(entry.Document.Index!=actual.Index||!PresetComparison.EquivalentFunctional(actual,entry.Document,catalog))
            {
                changed=true;
                session.AcceptSnapshot(actual);
                if(entry.Document.Index!=actual.Index)
                {
                    if(entry.Dirty)
                    {
                        string backup=Path.Combine(AppPaths.Backups,"departed-working");Directory.CreateDirectory(backup);
                        File.WriteAllBytes(Path.Combine(backup,$"{BankService.Position(entry.Document.Index)}-{DateTime.UtcNow:yyyyMMdd-HHmmssfff}.prst"),entry.WorkingCopy().ToBytes());
                    }
                    entry.DiscardSceneChanges();entry.Document=new PresetDocument(entry.Original);entry.EditingBaseline=null;entry.Undo.Clear();entry.Redo.Clear();
                    OpenSnapshot(actual);liveEntry=current;liveEntry!.Undo.Clear();liveEntry.Redo.Clear();Render();
                }
                else{entry.Document=actual;RefreshLibrary();if(current==entry)Render();}
                status.Text=UiText.T("GP-200 · Estado actualizado desde la pedalera.");
            }
            else if(panChanged&&current==entry)RenderChainControls();
            // A physical STORE does not change the active sound, so comparing
            // active snapshots alone can never acknowledge that save.
            if(live==session&&liveEntry==entry&&entry.Dirty&&DateTime.UtcNow>=nextStoredCheck)
            {
                nextStoredCheck=DateTime.UtcNow.AddSeconds(2);
                PresetDocument stored;
                await DeviceMidi.OperationGate.WaitAsync();
                try{stored=await new BankService().ReadAsync(entry.Document.Index);}
                finally{DeviceMidi.OperationGate.Release();}
                if(live==session&&liveEntry==entry&&!liveBusy&&!livePump&&pendingLive==null&&
                    entry.AcceptStoredSnapshot(stored,catalog))
                {
                    RefreshLibrary();if(current==entry)Render();
                    status.Text=UiText.T("Guardado y verificado en GP-200.");
                }
                else if(live==session&&liveEntry==entry&&entry.ScenesDirty&&
                    PresetComparison.EquivalentFunctional(entry.Document,stored,catalog))
                    status.Text=UiText.T("PRST guardado; persistencia de Scenes sin verificar. La captura sigue pendiente.");
            }
        }
        catch(Exception error){if(live==session){DeviceSession.Current.Reset();live=null;liveEntry=null;liveButton.Content=UiText.T("Conectar · edición en vivo");Title=UiText.T("GP200 Replica · Editor local");status.Text=UiText.T("Conexión interrumpida: ")+error.Message;}}
        finally{devicePollSchedule.Complete(DateTime.UtcNow,changed);polling=false;}
    }
    void RefreshLibrary()
    {
        if(pressedDevicePreset!=null)return;
        updating=true;
        try
        {
            var rows=VisibleEntries().ToList();foreach(var row in rows)row.RefreshDisplayLabel();
            rows=rows.Where(e=>e.DisplayLabel.Contains(search.Text??"",StringComparison.OrdinalIgnoreCase)).ToList();
            library.DisplayMemberBinding??=new Binding(nameof(LibraryEntry.DisplayLabel));
            if(library.ItemsSource is not List<LibraryEntry> old||!old.SequenceEqual(rows))library.ItemsSource=rows;
            if(current!=null&&LibraryRows().Contains(current))library.SelectedItem=current;
        }
        finally{updating=false;}
    }
    List<LibraryEntry> LibraryRows()=>library.ItemsSource as List<LibraryEntry>??[];
    void SelectEntry(){if(updating)return;var selected=library.SelectedItem as LibraryEntry;if(selected==null)return;if(selected.DeviceSlot.HasValue)return;current=selected;Render();}
    void RenderEmpty(){title.Text=UiText.T("Un espacio para tu sonido");subtitle.Text=UiText.T("Abre tus presets para explorar bloques, parámetros y asignaciones.");tabs.Content=null;ClearChain();RenderChainControls();}
    void Render()
    {
        if(chainGesture){renderQueued=true;return;}
        if(current==null)return;renderQueued=false;
        var doc=current.Document;title.Text=doc.Name+(current.Dirty?"  •":"");
        subtitle.Text=UiText.T($"{(current==liveEntry&&live!=null?UiText.T("EN VIVO · "):"LOCAL · ")}{doc.Index/4+1:00}-{(char)('A'+doc.Index%4)}    ·    {doc.Tempo} BPM    ·    {Path.GetFileName(current.Path)}");
        ClearChain();
        double available=details.Bounds.Width>0?details.Bounds.Width:Bounds.Width-410;
        double blockWidth=Math.Max(66,(available-12*22-20)/11);
        int chainPosition=0;
        bool parallel=catalog.IsMx42&&ChainRouting.Enabled(doc.FxLoopMode);
        if(parallel)chain.Children.Add(BuildParallelChain(doc,available));
        foreach(byte module in parallel?Array.Empty<byte>():doc.Chain)
        {
            AddGap(chainPosition++);
            if(module>=11){chain.Children.Add(Text(UiText.T($"Módulo {module}")));continue;}
            var effect=doc.GetEffect(module);var algorithm=catalog.Find(module,effect.Code);
            var text=new StackPanel();var icon=ChainVisual(doc,module,68);
            if(icon!=null){icon.HorizontalAlignment=HorizontalAlignment.Stretch;icon.Width=blockWidth-6;icon.Margin=new Thickness(0);text.Children.Add(icon);}else text.Children.Add(Text(EffectLabel(doc,module),12,FontWeight.Bold,effect.Enabled?Accent:Muted));
            var button=new Button{Content=text,Width=blockWidth,Height=82,Margin=new Thickness(0),Background=module==selectedModule?Brush("#1A4B4E"):Brush("#151E28"),Padding=new Thickness(2),HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Center};
            ToolTip.SetTip(button,UiText.T($"{EffectLabel(doc,module)} · {algorithm?.Name}\nArrastra el bloque a otra posición."));
            Point? dragStart=null;
            button.PointerCaptureLost+=(_,_)=>dragStart=null;
            button.AddHandler(PointerReleasedEvent,(_,_)=>dragStart=null,RoutingStrategies.Tunnel,true);
            button.AddHandler(PointerPressedEvent,(_,args)=>{if(args.GetCurrentPoint(button).Properties.IsLeftButtonPressed)dragStart=args.GetPosition(button);},RoutingStrategies.Tunnel,true);
            button.AddHandler(PointerMovedEvent,(_,args)=>
            {
                if(dragStart is not Point origin||!args.GetCurrentPoint(button).Properties.IsLeftButtonPressed)return;
                var point=args.GetPosition(button);if(Math.Abs(point.X-origin.X)+Math.Abs(point.Y-origin.Y)<8)return;
                dragStart=null;
                StartChainDrag(button,args,new ChainDragData(ChainDragData.Module,module));
            },RoutingStrategies.Tunnel);
            int blockPosition=chainPosition-1;
            ConfigureChainDrop(button,point=>blockPosition+(point.X>button.Bounds.Width/2?1:0));
            button.Click+=(_,_)=>{selectedModule=module;algorithmFilter="";Render();};
            var block=new StackPanel{Tag=$"chain-module-{module}"};var bypass=new CheckBox{Classes={"chain-toggle"},Content=EffectLabel(doc,module),IsChecked=algorithm?.IsNone==true?false:effect.Enabled,IsEnabled=algorithm?.IsNone!=true,Foreground=TextBrush,Margin=new Thickness(5,2,0,5)};
            if(catalog.IsMx42&&ChainRouting.Enabled(doc.FxLoopMode)){string group=blockPosition<doc.RoutingRaw[0]?"IN":blockPosition<ChainRouting.Boundary(doc)?"A":blockPosition<doc.RoutingRaw[1]?"B":"OUT";block.Children.Add(Text(group,10,FontWeight.Bold,group=="A"?Accent:group=="B"?Brush("#BD9EFF"):Muted));}
            bypass.Click+=(_,_)=>Guard(()=>Edit(d=>{var e=d.GetEffect(module);d.SetEffect(module,bypass.IsChecked==true,e.Parameters);}));block.Children.Add(bypass);block.Children.Add(button);
            var choices=new ComboBox{Tag=$"chain-model-{module}",ItemsSource=catalog.ForEffect(module,effect.Code),ItemTemplate=AlgorithmTemplate(TextWrapping.NoWrap,TextTrimming.CharacterEllipsis),SelectedItem=algorithm,Width=blockWidth,MinHeight=43,Margin=new Thickness(0,5,0,0),Padding=new Thickness(6,3,2,3),FontSize=10};
            ToolTip.SetTip(choices,algorithm?.Name);
            choices.SelectionChanged+=(_,_)=>{if(ReferenceEquals(block.Parent,chain)&&choices.SelectedItem is AlgorithmInfo choice&&current!=null){selectedModule=module;algorithmFilter="";var editable=current==liveEntry&&desiredLive!=null?desiredLive:current.Document;if(editable.GetEffect(module).Code!=choice.Code)Guard(()=>Edit(d=>d.SetAlgorithm(module,choice)));if(!sliderGesture)Render();else renderQueued=true;}};block.Children.Add(choices);chain.Children.Add(block);
        }
        if(!parallel)AddGap(chainPosition);
        void AddGap(int position)
        {
            var gap=new StackPanel{Tag=$"chain-gap-{position}",MinWidth=22,MinHeight=96,VerticalAlignment=VerticalAlignment.Center,Background=Brushes.Transparent};
            foreach(bool returnNode in new[]{false,true})
                if(doc.RoutingRaw[returnNode?1:0]==position)
                {
                    var node=new ChainEndpointHandle(returnNode,22,(source,args)=>StartChainDrag(source,args,new ChainDragData(ChainDragData.Loop,returnNode)));
                    gap.Children.Add(node);
                }
            if(catalog.IsMx42&&ChainRouting.Enabled(doc.FxLoopMode)&&ChainRouting.Boundary(doc)==position)
            {
                var split=new Border{Tag="chain-split",Width=18,Height=22,CornerRadius=new CornerRadius(5),Background=Brush("#137F77"),Cursor=new Cursor(StandardCursorType.SizeAll),Child=new TextBlock{Text="◆",Foreground=TextBrush,HorizontalAlignment=HorizontalAlignment.Center}};
                ToolTip.SetTip(split,"Split A/B · drag between Send and Return");Point start=default;
                split.AddHandler(PointerPressedEvent,(_,e)=>start=e.GetPosition(split),RoutingStrategies.Tunnel);
                split.PointerMoved+=(_,e)=>{var delta=e.GetPosition(split)-start;if(chainDrag==null&&e.GetCurrentPoint(split).Properties.IsLeftButtonPressed&&Math.Sqrt(delta.X*delta.X+delta.Y*delta.Y)>5)StartChainDrag(split,e,new ChainDragData(ChainDragData.Split,true));};gap.Children.Add(split);
            }
            ConfigureChainDrop(gap,_=>position);chain.Children.Add(gap);
        }
        UpdateModernConnection();
        tabs.Content=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=EffectPanel(),Padding=new Thickness(16)};
        RenderWorkspacePanels();
        RenderChainControls();
    }
    static Avalonia.Controls.Templates.FuncDataTemplate<AlgorithmInfo> AlgorithmTemplate(TextWrapping wrapping,TextTrimming trimming)=>
        new((algorithm,_)=>new TextBlock{Text=algorithm?.Name,TextWrapping=wrapping,TextTrimming=trimming});
    UniformGrid? parameterGrid;
    Control EffectPanel()
    {
        var effect=current!.Document.GetEffect(selectedModule);var algorithm=catalog.Find(selectedModule,effect.Code);
        var p=new StackPanel();p.Children.Add(Text($"{EffectLabel(current.Document,selectedModule)} / {algorithm?.Name??UiText.T("Algoritmo desconocido")}",21,FontWeight.SemiBold));
        if(catalog.IsMx42&&algorithm?.ParametersKnown!=true)p.Children.Add(Text("Custom: import matching parameter metadata in Settings > Device profile.",12,FontWeight.Normal,Muted));
        if(algorithm?.IsNone==true)
        {
            var empty=ChainVisual(current.Document,selectedModule,120);empty.Margin=new Thickness(0,18,0,18);p.Children.Add(empty);
            p.Children.Add(Text("Choose a family and effect to add this block.",12,FontWeight.Normal,Muted));
        }
        else if(algorithm!=null&&EffectArtwork.Load(EffectArtwork.EffectPath(algorithm),190) is Image artwork)
        {
            artwork.Width=double.NaN;artwork.MaxWidth=330;artwork.Height=155;artwork.Stretch=Stretch.Uniform;artwork.HorizontalAlignment=HorizontalAlignment.Center;artwork.Margin=new Thickness(0,12,0,14);ToolTip.SetTip(artwork,algorithm.Name);p.Children.Add(artwork);
        }
        int module=selectedModule;
        var inputs=new TextBox[15];var visible=new UniformGrid{Columns=parameterGrid?.Columns>0?parameterGrid.Columns:3};parameterGrid=visible;
        visible.SizeChanged+=(_,e)=>visible.Columns=e.NewSize.Width<240?1:e.NewSize.Width<360?2:3;
        for(int i=0;i<15;i++)
        {
            var parameter=algorithm?.Parameters.FirstOrDefault(x=>x.Slot==i);
            inputs[i]=new TextBox{Text=effect.Parameters[i].ToString("R",CultureInfo.InvariantCulture),Tag=$"parameter-{i}"};
            ToolTip.SetTip(inputs[i],parameter==null?UiText.T("Parámetro conservado sin etiqueta"):UiText.T($"{parameter.Kind} · rango visual: {parameter.Range} {parameter.Unit}"));
            if(parameter==null)continue; // Preserve unknown values in the document without exposing internal controls.
            var card=new StackPanel{Margin=new Thickness(4,0,4,9),IsEnabled=!(catalog.IsMx42&&current==liveEntry&&live!=null&&module==10&&i==12),Background=Brushes.Transparent};
            var label=Text(parameter.Name,12);label.TextAlignment=TextAlignment.Center;label.Margin=new Thickness(0,0,0,2);card.Children.Add(label);
            int slot=i;
            ToolTip.SetTip(card,card.IsEnabled?"Double-click to restore the default value.":"MX42 legacy USB receiver reserves this word in slot 11. Read-only control.");
            card.AddHandler(PointerPressedEvent,(_,args)=>
            {
                if(args.ClickCount!=2||!args.GetCurrentPoint(card).Properties.IsLeftButtonPressed)return;
                args.Handled=true;
                Guard(()=>Edit(d=>
                {
                    var active=d.GetEffect(module);
                    float value=!parameter.Power&&parameter.Bind>=0&&parameter.Bind<15&&active.Parameters[parameter.Bind]>0?4:Catalog.DefaultValue(parameter.Default);
                    d.SetParameter(module,slot,value,catalog);
                }));
            },RoutingStrategies.Tunnel);
            if(parameter.Kind=="Switch")
            {
                var toggle=new CheckBox{Content=parameter.Name,IsChecked=effect.Parameters[i]>0,Foreground=TextBrush,Margin=new Thickness(0,6,0,8)};
                toggle.Click+=(_,_)=>Guard(()=>Edit(d=>d.SetParameter(module,slot,toggle.IsChecked==true?1:0,catalog)));card.Children.Add(toggle);
            }
            else if(parameter.Kind=="Combox"&&parameter.Menus.Count>0)
            {
                var menu=new ComboBox{ItemsSource=parameter.Menus,DisplayMemberBinding=new Binding(nameof(ParameterMenu.Name)),SelectedItem=parameter.Menus.FirstOrDefault(m=>m.Value==effect.Parameters[slot]),Margin=new Thickness(0,4,0,8),HorizontalAlignment=HorizontalAlignment.Stretch};
                menu.SelectionChanged+=(_,_)=>{if(menu.SelectedItem is ParameterMenu choice)Guard(()=>Edit(d=>d.SetParameter(module,slot,choice.Value,catalog)));};card.Children.Add(menu);
            }
            else
            {
                var (low,high)=parameter.Bounds(effect);
                if(float.IsFinite(effect.Parameters[i])&&high>low&&effect.Parameters[i]>=low&&effect.Parameters[i]<=high)
                {
                    double step=parameter.Bind>=0&&parameter.Bind<15&&effect.Parameters[parameter.Bind]>0?1:Math.Max(parameter.Number("step",1),.0001f);
                    var slider=new RotaryKnob{Tag=$"knob-{module}-{slot}",Minimum=low,Maximum=high,Value=effect.Parameters[i],TickFrequency=step,IsSnapToTickEnabled=true,Margin=new Thickness(0,0,0,1),HorizontalAlignment=HorizontalAlignment.Center};
                    ToolTip.SetTip(slider,parameter.Name+" · "+UiText.T("Arrastra verticalmente o usa la rueda; también puedes escribir el valor."));
                    slider.ValueChanged+=(_,args)=>inputs[slot].Text=((float)args.NewValue).ToString("R",CultureInfo.InvariantCulture);
                    AddDelayedSlider(slider,value=>Edit(d=>d.SetParameter(module,slot,(float)value,catalog)));card.Children.Add(slider);
                }
            }
            inputs[i].Width=56;inputs[i].Height=25;inputs[i].MinHeight=0;inputs[i].Padding=new Thickness(4,2,4,2);inputs[i].FontSize=11;inputs[i].VerticalContentAlignment=VerticalAlignment.Center;inputs[i].HorizontalAlignment=HorizontalAlignment.Center;inputs[i].TextAlignment=TextAlignment.Center;
            AutoText(inputs[i],()=>Edit(d=>d.SetParameter(module,slot,ParseNumber(inputs[slot].Text??""),catalog)));card.Children.Add(inputs[i]);visible.Children.Add(card);
        }
        p.Children.Add(visible);
        return p;
    }
    void AutoText(TextBox box,Action commit,bool reusable=false,Func<bool>? suppress=null)
    {
        // Text commits on Enter or leaving the field; sliders and choices send
        // immediately. Never send an incomplete number on each keystroke.
        bool changed=false;var entry=current;
        box.TextChanged+=(_,_)=>{if(suppress?.Invoke()==true){changed=false;return;}if(box.IsKeyboardFocusWithin){changed=true;if(reusable)entry=current;}};
        void Apply(){if(!changed||current!=entry)return;changed=false;Guard(commit);}
        box.AddHandler(KeyDownEvent,(_,e)=>{if(e.Key==Key.Enter){Apply();e.Handled=true;}},RoutingStrategies.Tunnel);
        box.LostFocus+=(_,_)=>{if(box.IsLoaded)Apply();};
    }
    static float ParseNumber(string text)=>float.Parse(text.Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture);
    void AddDelayedSlider(RangeBase slider,Action<double> change,bool reusable=false,Func<bool>? suppress=null)
    {
        CancellationTokenSource? pending=null;var entry=current;bool hasPending=false,gesture=false;double latest=slider.Value;
        void Flush()
        {
            pending?.Cancel();if(!hasPending)return;hasPending=false;
            if(current==entry)Guard(()=>change(latest));
        }
        void FinishGesture()
        {
            if(!gesture)return;gesture=false;sliderGesture=false;Flush();
            // A stationary first click must keep the same knob alive so the
            // second click can be recognized as a double-click.
            if(current==entry&&renderQueued){if(!livePump&&!liveBusy)Render();else renderQueued=true;}
        }
        slider.AddHandler(PointerPressedEvent,(_,args)=>{if(args.GetCurrentPoint(slider).Properties.IsLeftButtonPressed){gesture=true;sliderGesture=true;}},RoutingStrategies.Tunnel,true);
        slider.AddHandler(PointerReleasedEvent,(_,_)=>FinishGesture(),RoutingStrategies.Tunnel,true);
        slider.PointerCaptureLost+=(_,_)=>FinishGesture();
        slider.Unloaded+=(_,_)=>{pending?.Cancel();hasPending=false;if(gesture){gesture=false;sliderGesture=false;renderQueued=true;}};
        slider.ValueChanged+=async(_,args)=>
        {
            if(suppress?.Invoke()==true){pending?.Cancel();hasPending=false;return;}
            if(reusable)entry=current;var pendingEntry=entry;
            pending?.Cancel();pending=new();var token=pending.Token;latest=args.NewValue;hasPending=true;
            try
            {
                await Task.Delay(45,token);
                if(!token.IsCancellationRequested&&current==pendingEntry&&entry==pendingEntry){hasPending=false;Guard(()=>change(latest));}
            }
            catch(OperationCanceledException){}
        };
    }
    void Edit(Action<PresetDocument> action)
    {
        if(current==null||loadingLibrary)return;byte[] before=(current==liveEntry&&desiredLive!=null?desiredLive:current.Document).ToBytes();var candidate=new PresetDocument(before);action(candidate);Mx42NamLimit.Validate(candidate);if(catalog.IsMx42&&current==liveEntry&&live!=null)Mx42Policy.RequireTransition(new PresetDocument(before),candidate);
        if(candidate.ToBytes().SequenceEqual(before))return;
        if(current==liveEntry&&live!=null){QueueLive(candidate);return;}
        current.Undo.Push(before);current.Redo.Clear();current.Document=candidate;RefreshLibrary();if(!sliderGesture)Render();else renderQueued=true;status.Text=UiText.T("Cambio aplicado a la copia local. Puedes deshacerlo o exportar otro archivo.");
    }
    void History(bool redo)
    {
        if(current==null)return;var from=redo?current.Redo:current.Undo;var to=redo?current.Undo:current.Redo;if(from.Count==0)return;
        if(current==liveEntry&&live!=null){_=CommitLive(current,new PresetDocument(from.Peek()),redo);return;}
        Mx42NamLimit.Validate(new PresetDocument(from.Peek()));
        to.Push(current.Document.ToBytes());current.Document=new(from.Pop());RefreshLibrary();Render();status.Text=redo?UiText.T("Cambio rehecho."):UiText.T("Cambio deshecho.");
    }
    async Task TryAutoConnect()
    {
        if(AppPreferences.ProfileSelectionRequired||!autoConnect||devicePanelOpen||live!=null||liveBusy||livePump||DateTime.UtcNow<nextConnect)return;
        nextConnect=DateTime.UtcNow.AddSeconds(3);
        if(ReadOnlyMidi.IsDeviceAvailable())await ToggleLive(true);
    }
    async Task ToggleLive(bool automatic=false)
    {
        if(liveBusy)return;
        if(live!=null){autoConnect=false;DeviceSession.Current.Reset();live=null;liveEntry=null;liveButton.Content=UiText.T("Conectar · edición en vivo");Title=UiText.T("GP200 Replica · Editor local");status.Text=UiText.T("Edición en vivo desconectada. Los cambios del preset activo permanecen en la pedalera; no se han guardado en memoria.");return;}
        liveBusy=true;IsEnabled=false;status.Text=UiText.T("Conectando y leyendo el preset activo…");
        try
        {
            live=await LiveEditing.ConnectAsync();autoConnect=true;OpenSnapshot(live.Baseline);liveEntry=current;liveEntry!.Undo.Clear();liveEntry.Redo.Clear();
            catalog.UpdateUserIrNames(IrService.Catalog(await DeviceMidi.ReadCatalogAsync(0x1009)));
            catalog.UpdateSnapToneNames(SnapToneSlots.Catalog(await DeviceMidi.ReadCatalogAsync(0x1012)));
            Render();
            liveButton.Content=UiText.T("Desconectar edición en vivo");Title=UiText.T("GP200 Replica · GP-200 conectada");
            await LoadDeviceLibrary();
            ScrollActivePresetToTop();
            status.Text=catalog.IsMx42?"MX42 · Live edits use negotiated USB capabilities and readback. Local inventory alone does not identify installed models. STORE is separate.":UiText.T("EN VIVO · Parámetros, bloques, cadena y asignaciones se envían y se verifican. Guardar en GP-200 es una acción separada.");
        }
        catch(Exception error){live=null;liveEntry=null;status.Text=error.Message;if(!automatic)await UiDialogs.Show(this,error.Message,UiText.T("Conexión GP-200"));}
        finally{liveBusy=false;IsEnabled=true;}
    }
    void QueueLive(PresetDocument candidate)
    {
        devicePollSchedule.Activity(DateTime.UtcNow);
        liveEdits.Validate(live!,candidate);liveEdits.Queue(candidate);if(!livePump)_=PumpLive();
    }
    async Task PumpLive()
    {
        liveBusy=true;var entry=liveEntry!;
        try
        {
            await liveEdits.RunAsync(live!,entry,
                ()=>status.Text=UiText.T("Enviando edición en tiempo real…"),
                ()=>status.Text=UiText.T("GP-200 · Edición confirmada por lectura. Pendiente de guardar en memoria."));
            desiredLive=null;RefreshLibrary();if(current==entry){if(!sliderGesture)Render();else renderQueued=true;}
        }
        catch(Exception error){pendingLive=desiredLive=null;live=null;liveEntry=null;liveButton.Content=UiText.T("Conectar · edición en vivo");Title=UiText.T("GP200 Replica · Editor local");status.Text=error.Message;await UiDialogs.Show(this,error.Message,UiText.T("Edición interrumpida · vuelve a conectar"));}
        finally{liveBusy=false;}
    }
    async Task CommitLive(LibraryEntry entry,PresetDocument candidate,bool? redo)
    {
        if(liveBusy)return;
        // Validate the whole change before disabling the UI or sending anything.
        try{liveEdits.Validate(live!,candidate);}catch(Exception e){status.Text=e.Message;await UiDialogs.Show(this,e.Message,UiText.T("Edición en vivo"));return;}
        liveBusy=true;IsEnabled=false;status.Text=UiText.T("Enviando y verificando edición en GP-200…");
        try
        {
            await liveEdits.CommitAsync(live!,entry,candidate,redo);RefreshLibrary();Render();status.Text=UiText.T("GP-200 · Edición confirmada por lectura del preset activo. Sin guardar en memoria.");
        }
        catch(Exception error)
        {
            live=null;liveEntry=null;liveButton.Content=UiText.T("Conectar · edición en vivo");Title=UiText.T("GP200 Replica · Editor local");
            status.Text=error.Message;await UiDialogs.Show(this,error.Message,UiText.T("Edición interrumpida · vuelve a conectar"));
        }
        finally{liveBusy=false;IsEnabled=true;}
    }
    async void Export()
    {
        if(current==null)return;
        try
        {
            try{Mx42NamLimit.Validate(current.Document);}catch(Exception e){await UiDialogs.Show(this,e.Message,"Export");return;}
            if(CatalogRuntime.Current.IsMx42&&(!catalog.IsMx42||Mx42Integration.Supports(Mx42Capability.SceneSnapshot|Mx42Capability.SceneRestore|Mx42Capability.PresetAdmission))&&current.DeviceSlot is int slot)
            {
                if(liveBusy||livePump||loadingLibrary)return;
                var sceneFile=await FileDialogs.SaveAsync(this,"Custom preset with Scenes|*.gpscene",BankService.Position(slot)+".gpscene");
                if(sceneFile==null)return;
                if(liveBusy||livePump||loadingLibrary)return;
                liveBusy=true;IsEnabled=false;
                try{var bundle=await new Mx42PresetTransactions("export").ExportAsync(slot,true);bundle.Save(sceneFile);status.Text="Preset and Scenes exported: "+sceneFile;}
                catch(Exception e){status.Text=e.Message;await UiDialogs.Show(this,e.Message,"Export Scenes");}
                finally{liveBusy=false;IsEnabled=true;}return;
            }
            var entry=current;
            string baseName=entry.DeviceSnapshot?string.Concat(entry.Document.Name.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c)):Path.GetFileNameWithoutExtension(entry.Path);
            var file=await FileDialogs.SaveAsync(this,UiText.Filter("GP-200 preset (*.prst)|*.prst"),baseName+"-replica.prst");
            if(file==null)return;
            if(File.Exists(file))throw new IOException(UiText.T("Elige un nombre nuevo para conservar los archivos existentes."));
            byte[] bytes=entry.Document.ToBytes();using(var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))stream.Write(bytes);
            status.Text=catalog.IsMx42?"MX42 current snapshot exported WITHOUT SC10/Scenes/BASE bank: "+file:UiText.T($"Copia exportada: {file}");
        }
        catch(Exception error){status.Text=error.Message;await UiDialogs.Show(this,error.Message,UiText.T("GP200 Replica"),DialogButtons.Ok,DialogIcon.Warning);}
    }
}
