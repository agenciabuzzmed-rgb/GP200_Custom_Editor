using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Gp200.Replica;

// Avalonia port of Editor/Source/UI/ParallelChainRibbon.cs.
// Presentation and drag preview only. The document is committed once on release by
// EditorWindow.Edit, so preview/cancel never sends MIDI or creates undo entries.
// WPF used OS drag-and-drop; here the ribbon captures the pointer while dragging.
internal sealed class ParallelChainRibbon:Canvas
{
    readonly PresetDocument original;
    readonly Dictionary<byte,Control> tiles=[];
    readonly Rect[] areas=new Rect[4];
    readonly List<(bool ret,Border badge)> endpoints=[];
    internal Action<uint,uint>? MoveEndpoint {get;set;}
    byte? dragged;
    bool? endpointDrag;
    PresetDocument? preview;
    (int group,int rank)? destination;
    bool accepted;
    readonly Action<byte,int,int> commit;
    readonly Backdrop backdrop;
    sealed class Backdrop(ParallelChainRibbon owner):Control
    {
        public override void Render(DrawingContext dc)=>owner.DrawBackdrop(dc);
    }
    internal Func<bool> CanDrag {get;set;}=()=>true;
    internal Action<bool>? Gesture {get;set;}
    static readonly IBrush Teal=Color("#40CEC5"),Purple=Color("#B69AF2"),Muted=Color("#91A1B4");
    static IBrush Color(string value)=>new SolidColorBrush(Avalonia.Media.Color.Parse(value));
    internal Rect Area(int group)=>areas[group];
    internal Rect TileBounds(byte module){var tile=tiles[module];return new Rect(GetLeft(tile),GetTop(tile),tile.Width,tile.Height);}
    internal PresetDocument PreviewDocument=>preview??original;
    internal (int group,int rank)? Destination=>destination;

    internal ParallelChainRibbon(PresetDocument doc,Func<byte,Control> makeTile,Action<byte,int,int> move)
    {
        original=new PresetDocument(doc.ToBytes());commit=move;
        Height=286;Background=Color("#141D26");ClipToBounds=true;Tag="parallel-chain";
        // Avalonia seals Panel.Render, so the lanes and wires are drawn by a backdrop child below the tiles.
        backdrop=new Backdrop(this);Children.Add(backdrop);
        foreach(byte module in doc.Chain)
        {
            var tile=makeTile(module);tiles.Add(module,tile);Children.Add(tile);
            Point? down=null;
            tile.AddHandler(PointerReleasedEvent,(_,_)=>down=null,RoutingStrategies.Tunnel,true);
            tile.PointerExited+=(_,_)=>down=null;
            tile.AddHandler(PointerPressedEvent,(_,e)=>{if(e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed)down=e.GetPosition(tile);},RoutingStrategies.Tunnel,true);
            tile.AddHandler(PointerMovedEvent,(_,e)=>
            {
                if(!e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed||dragged.HasValue||endpointDrag.HasValue||!CanDrag()||IsInteractive(e.Source as Visual))return;
                if(down is Point origin){var delta=e.GetPosition(tile)-origin;if(Math.Sqrt(delta.X*delta.X+delta.Y*delta.Y)>=6){down=null;BeginDrag(module,tile,e);}}
            },RoutingStrategies.Tunnel);
        }
        if(ChainFx.Mode(doc.RoutingWord(1))!=0)foreach(bool ret in new[]{false,true}){
            var badge=new ChainEndpointHandle(ret,28,(_,e)=>{
                if(!CanDrag()||dragged.HasValue||endpointDrag.HasValue)return;
                Gesture?.Invoke(true);endpointDrag=ret;
                ShowGhost(ret?"RETURN":"SEND",new Size(28,32),e.GetPosition(this));
                e.Pointer.Capture(this);
            });
            endpoints.Add((ret,badge));Children.Add(badge);
        }
        Resize(1000);
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if(dragged is byte module){e.Handled=true;PreviewMove(module,e.GetPosition(this));MoveGhost(e.GetPosition(this));ScrollAtEdge(e);}
        else if(endpointDrag.HasValue){e.Handled=true;MoveGhost(e.GetPosition(this));}
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if(dragged is byte module)
        {
            e.Handled=true;PreviewMove(module,e.GetPosition(this));accepted=destination.HasValue;
            var chosen=accepted?destination:null;EndDrag(e.Pointer);
            if(chosen.HasValue)commit(module,chosen.Value.group,chosen.Value.rank);
        }
        else if(endpointDrag is bool ret)
        {
            e.Handled=true;uint? next=endpoints.Count==2?EndpointAt(e.GetPosition(this),ret):null;EndDrag(e.Pointer);
            if(next.HasValue&&next.Value!=original.RoutingWord(1)){
                var desired=next.Value;uint word=original.RoutingWord(1);
                Dispatcher.UIThread.Post(()=>MoveEndpoint?.Invoke(word,desired));
            }
        }
    }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if(dragged.HasValue||endpointDrag.HasValue)EndDrag(null);
    }
    static bool IsInteractive(Visual? node)
    {
        // Leave selectors and bypass switches to their own mouse interactions.
        while(node!=null)
        {
            if(node is ComboBox or CheckBox)return true;
            node=node.GetVisualParent();
        }
        return false;
    }
    internal void Resize(double available)
    {
        var groups=ChainRouting.Groups(original);
        int[] units=[Math.Max(1,groups[0].Length),Math.Max(1,Math.Max(groups[1].Length,groups[2].Length)),Math.Max(1,groups[3].Length)];
        Width=Math.Max(available,units.Sum()*72+116);
        backdrop.Width=Width;backdrop.Height=Height;backdrop.IsHitTestVisible=false;
        double unit=(Width-116)/units.Sum(),split=42+units[0]*unit,merge=split+units[1]*unit+16;
        areas[0]=new Rect(30,82,split-38,120);
        areas[1]=new Rect(split+8,8,merge-split-16,120);
        areas[2]=new Rect(split+8,156,merge-split-16,120);
        areas[3]=new Rect(merge+8,82,Width-merge-38,120);
        LayoutTiles();
    }
    void LayoutTiles()
    {
        var groups=ChainRouting.Groups(PreviewDocument);
        for(int group=0;group<4;group++)
        {
            var area=areas[group];int count=Math.Max(1,groups[group].Length);double step=area.Width/count;
            for(int i=0;i<groups[group].Length;i++)
            {
                byte module=groups[group][i];var tile=tiles[module];tile.Width=Math.Max(28,Math.Min(92,step-5));tile.Height=108;
                SetLeft(tile,area.X+i*step+(step-tile.Width)/2);SetTop(tile,area.Y+6);
                tile.Opacity=dragged==module?0:1;
            }
        }
        uint word=PreviewDocument.RoutingWord(1);
        foreach(var (ret,badge) in endpoints){
            int pt=(byte)(word>>(ret?8:0)),g=pt>>4,n=groups[g].Length;
            var area=areas[g];
            double x=n==0?area.X+area.Width/2:area.X+area.Width*Math.Min(pt&15,n)/n;
            SetLeft(badge,Math.Clamp(x+(ret?1:-badge.Width-1),0,Width-badge.Width));
            SetTop(badge,area.Y+area.Height/2-badge.Height/2);
        }
        backdrop.InvalidateVisual();
    }
    uint? EndpointAt(Point cursor,bool ret){
        uint w=original.RoutingWord(1);
        var groups=ChainRouting.Groups(original);
        for(int g=0;g<4;g++){
            var area=areas[g].Inflate(new Thickness(5,4));
            if(!area.Contains(cursor))continue;
            var lane=areas[g];int n=groups[g].Length;
            int rank=Math.Clamp((int)Math.Round((cursor.X-lane.X)*n/lane.Width),0,n);
            int point=g*16+rank,shift=ret?8:0;
            uint next=(w&~(255u<<shift))|((uint)point<<shift);
            return ChainFx.Mode(next)!=0?next:null;
        }
        return null;
    }
    internal void PreviewMove(byte module,Point point)
    {
        if(!new Rect(0,0,Width,Height).Contains(point)){ClearPreview();return;}
        int group=point.X<areas[1].Left?0:point.X>areas[1].Right?3:point.Y<Height/2?1:2;
        var members=ChainRouting.Groups(original)[group].Where(m=>m!=module).ToArray();
        // Original positions stay the hit-test reference throughout this drag;
        // otherwise animated/reflowed tiles would make the target oscillate.
        var baseGroup=ChainRouting.Groups(original)[group];double step=areas[group].Width/Math.Max(1,baseGroup.Length);
        int rank=members.Count(m=>point.X>=areas[group].X+(Array.IndexOf(baseGroup,m)+.5)*step);
        dragged=module;destination=(group,rank);preview=new PresetDocument(original.ToBytes());
        ChainRouting.MoveToGroup(preview,module,group,rank);LayoutTiles();
    }
    internal void ClearPreview(){preview=null;destination=null;LayoutTiles();}
    internal void CancelPreview(){dragged=null;ClearPreview();}
    long lastScroll;
    void ScrollAtEdge(PointerEventArgs e)
    {
        if(Environment.TickCount64-lastScroll<40)return;
        if(this.FindAncestorOfType<ScrollViewer>() is not ScrollViewer scroll)return;
        double scrollable=scroll.Extent.Width-scroll.Viewport.Width;if(scrollable<=0)return;
        double x=e.GetPosition(scroll).X;
        if(x<28)scroll.Offset=new Vector(Math.Max(0,scroll.Offset.X-16),scroll.Offset.Y);
        else if(x>scroll.Viewport.Width-28)scroll.Offset=new Vector(Math.Min(scrollable,scroll.Offset.X+16),scroll.Offset.Y);
        lastScroll=Environment.TickCount64;
    }
    Border? ghost;
    void ShowGhost(string label,Size size,Point point)
    {
        ghost=new Border{Width=Math.Max(18,size.Width),Height=Math.Max(24,size.Height),Opacity=.8,CornerRadius=new CornerRadius(5),BorderThickness=new Thickness(1),BorderBrush=Teal,Background=Color("#29454B"),IsHitTestVisible=false,ZIndex=1000,
            Child=new TextBlock{Text=label,FontSize=11,FontWeight=FontWeight.SemiBold,Foreground=Brushes.White,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
        Children.Add(ghost);MoveGhost(point);
    }
    void MoveGhost(Point point){if(ghost==null)return;SetLeft(ghost,point.X+12);SetTop(ghost,point.Y-ghost.Height/2);}
    void BeginDrag(byte module,Control tile,PointerEventArgs e)
    {
        dragged=module;accepted=false;tile.Opacity=.35;
        Gesture?.Invoke(true);
        ShowGhost(PresetDocument.Modules[module],tile.Bounds.Size,e.GetPosition(this));
        e.Pointer.Capture(this);
    }
    void EndDrag(IPointer? pointer)
    {
        if(ghost!=null){Children.Remove(ghost);ghost=null;}
        bool wasDragging=dragged.HasValue||endpointDrag.HasValue;
        dragged=null;endpointDrag=null;ClearPreview();
        if(wasDragging)Gesture?.Invoke(false);
        if(pointer?.Captured==this)pointer.Capture(null);
    }
    void DrawBackdrop(DrawingContext dc)
    {
        double split=areas[1].Left-8,merge=areas[1].Right+8,mid=142,top=68,bottom=216;
        var groups=ChainRouting.Groups(PreviewDocument);
        for(int group=0;group<4;group++)
        {
            var area=areas[group];var color=group==1?Teal:group==2?Purple:Muted;
            dc.DrawRectangle(group==destination?.group?Color("#243B47"):Color("#17212B"),new Pen(group==destination?.group?color:Color("#2C3948"),1),area,6,6);
        }
        var wire=new Pen(Color("#526578"),2);
        dc.DrawLine(wire,new Point(16,mid),new Point(split,mid));dc.DrawLine(wire,new Point(split,top),new Point(split,bottom));
        dc.DrawLine(new Pen(Teal,2),new Point(split,top),new Point(merge,top));dc.DrawLine(new Pen(Purple,2),new Point(split,bottom),new Point(merge,bottom));
        dc.DrawLine(wire,new Point(merge,top),new Point(merge,bottom));dc.DrawLine(wire,new Point(merge,mid),new Point(Width-16,mid));
        dc.DrawEllipse(Teal,null,new Point(split,mid),3,3);dc.DrawEllipse(Purple,null,new Point(merge,mid),3,3);
        Label(dc,"IN",3,mid-24,Muted);Label(dc,"OUT",Width-29,mid-24,Muted);
        Label(dc,"SPLIT",split-15,mid-18,Teal);Label(dc,"MIX",merge-11,mid-18,Purple);
        for(int group=0;group<4;group++)
        {
            var area=areas[group];var color=group==1?Teal:group==2?Purple:Muted;
            if(group is 1 or 2)Label(dc,group==1?"A":"B",area.X-5,area.Y+48,color);
            if(groups[group].Length==0)Label(dc,EditorWindow.ChainDropHint,area.X+7,area.Y+50,Muted,9,Math.Max(10,area.Width-14));
        }
        if(dragged.HasValue&&preview!=null)
        {
            var rect=TileBounds(dragged.Value);dc.DrawRectangle(Color("#29454B"),new Pen(Teal,2){DashStyle=DashStyle.Dash},rect,5,5);
            Label(dc,PresetDocument.Modules[dragged.Value],rect.X+5,rect.Y+44,Teal);
        }
    }
    static void Label(DrawingContext dc,string text,double x,double y,IBrush brush,double size=10,double maxWidth=0)
    {
        var formatted=new FormattedText(text,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,Typeface.Default,size,brush);
        if(maxWidth>0){formatted.MaxTextWidth=maxWidth;formatted.Trimming=TextTrimming.CharacterEllipsis;}
        dc.DrawText(formatted,new Point(x,y));
    }
}

public sealed partial class EditorWindow
{
    internal static string ChainDropHint=>ChainText("Drop here","Arrastra aquí");
    ParallelChainRibbon BuildParallelChain(PresetDocument doc,double available)
    {
        ParallelChainRibbon? ribbon=null;var entry=current;var session=live;
        Control Tile(byte module)
        {
            var effect=doc.GetEffect(module);var algorithm=catalog.Find(module,effect.Code);
            var block=new StackPanel{Tag=$"parallel-module-{module}"};
            var bypass=new CheckBox{Classes={"chain-toggle"},Content=EffectLabel(doc,module),FontSize=10,IsChecked=algorithm?.IsNone==true?false:effect.Enabled,IsEnabled=algorithm?.IsNone!=true,Margin=new Thickness(2,0,0,3)};
            bypass.Click+=(_,_)=>Guard(()=>Edit(d=>{var e=d.GetEffect(module);d.SetEffect(module,bypass.IsChecked==true,e.Parameters);}));block.Children.Add(bypass);
            var icon=ChainVisual(doc,module,50);
            if(icon!=null){icon.HorizontalAlignment=HorizontalAlignment.Center;icon.Margin=new Thickness(0);}
            var button=new Button{Content=icon,Height=57,Margin=new Thickness(0),Padding=new Thickness(2),Background=module==selectedModule?Brush("#1A4B4E"):Brush("#151E28"),HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Center};
            ToolTip.SetTip(button,$"{EffectLabel(doc,module)} · {algorithm?.Name}");
            button.Click+=(_,_)=>{selectedModule=module;algorithmFilter="";Render();};block.Children.Add(button);
            var choice=new ComboBox{Tag=$"chain-model-{module}",ItemsSource=catalog.ForEffect(module,effect.Code),ItemTemplate=AlgorithmTemplate(TextWrapping.NoWrap,TextTrimming.CharacterEllipsis),SelectedItem=algorithm,Margin=new Thickness(0,3,0,0),MinHeight=26,HorizontalAlignment=HorizontalAlignment.Stretch};
            ToolTip.SetTip(choice,algorithm?.Name);
            choice.SelectionChanged+=(_,_)=>
            {
                if(ribbon?.Parent!=chain||choice.SelectedItem is not AlgorithmInfo next||current==null)return;
                selectedModule=module;algorithmFilter="";var editable=current==liveEntry&&desiredLive!=null?desiredLive:current.Document;
                if(editable.GetEffect(module).Code!=next.Code)Guard(()=>Edit(d=>d.SetAlgorithm(module,next)));
            };
            block.Children.Add(choice);return block;
        }
        ribbon=new ParallelChainRibbon(entry?.LoopDraft!=null?entry.WorkingCopy():doc,Tile,(m,g,r)=>{if(current==entry&&live==session)MoveParallelBlock(m,g,r);});
        ribbon.CanDrag=()=>!polling&&!sceneStatusPolling&&!liveBusy&&!livePump&&pendingLive==null&&!loadingLibrary&&!devicePanelOpen&&current==entry&&(!entry!.DeviceSlot.HasValue||entry==liveEntry&&live!=null);
        ribbon.MoveEndpoint=(original,desired)=>Guard(()=>{
            if(current!=entry||entry==null||session!=live||!ribbon.CanDrag()||entry.DisplayLoopWord!=original)return;
            if(entry.DeviceSlot==null){Edit(p=>p.SetRoutingWord(1,desired));return;}
            if(entry!=liveEntry||session==null)return;
            entry.StageEndpoint(desired);
            RefreshLibrary();Render();
            status.Text=entry.LoopDraft.HasValue
                ?ChainText("SEND/RETURN moved. Save to apply to the GP-200.","SEND/RETURN movido. Pulsa Guardar para aplicarlo a la GP-200.")
                :ChainText("Routing matches the preset.","El enrutado coincide con el preset.");
        });
        ribbon.Gesture=active=>chainGesture=active;ribbon.Resize(available-16);return ribbon;
    }
    void MoveParallelBlock(byte module,int group,int rank)=>Guard(()=>
    {
        if(current==null||!ChainRouting.Enabled(current.Document.FxLoopMode))return;
        selectedModule=module;Edit(d=>ChainRouting.MoveToGroup(d,module,group,rank));
    });
}
