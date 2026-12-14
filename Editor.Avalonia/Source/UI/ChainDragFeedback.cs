using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
namespace Gp200.Replica;

// Avalonia port of Editor/Source/UI/ChainDragFeedback.cs.
// WPF used OS drag-and-drop (DragDrop.DoDragDrop) and an Adorner. Here the drag
// is a pointer capture inside the window, with the feedback drawn on an overlay
// canvas. As in WPF, previewing never edits the document: the single edit happens
// on release (ApplyChainDrop), so a cancelled drag sends nothing to the GP-200.

// What is being dragged: same three formats as the WPF DataObject.
internal sealed record ChainDragData(string Format,object Value)
{
    internal const string Module="GP200.Module",Loop="GP200.Loop",Split="GP200.Split";
}

internal sealed class ChainEndpointHandle:Border
{
    // WPF SystemParameters.MinimumHorizontalDragDistance/VerticalDragDistance default to 4 px.
    const double MinimumDragDistance=4;
    internal ChainEndpointHandle(bool ret,double width,Action<Control,PointerEventArgs> startDrag)
    {
        Tag=ret?"chain-return":"chain-send";Width=width;Height=32;
        Background=Brushes.Transparent;Cursor=new Cursor(StandardCursorType.Hand);ToolTip.SetTip(this,ret?"RETURN":"SEND");
        var face=new Border{Width=20,Height=24,CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1),BorderBrush=Brushes.Transparent,
            Background=new SolidColorBrush(ret?Color.FromRgb(135,80,217):Color.FromRgb(49,119,220)),
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
            Child=new TextBlock{Text=ret?"↓":"↑",FontSize=16,FontWeight=FontWeight.Bold,Foreground=Brushes.White,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
        Child=face;
        bool captured=false;
        void Highlight(bool on){
            face.BorderBrush=on?Brushes.White:Brushes.Transparent;
            face.Width=on?Math.Min(width,26):20;face.Height=on?30:24;
        }
        PointerEntered+=(_,_)=>Highlight(true);
        PointerExited+=(_,_)=>Highlight(captured);
        Point down=default;
        AddHandler(PointerPressedEvent,(_,e)=>{if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)return;down=e.GetPosition(this);e.Pointer.Capture(this);captured=true;e.Handled=true;},RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent,(_,e)=>{if(captured){captured=false;e.Pointer.Capture(null);e.Handled=true;}},RoutingStrategies.Tunnel);
        PointerCaptureLost+=(_,_)=>{captured=false;Highlight(IsPointerOver);};
        AddHandler(PointerMovedEvent,(_,e)=>{
            if(!captured||!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)return;
            var delta=e.GetPosition(this)-down;
            if(Math.Abs(delta.X)<MinimumDragDistance&&Math.Abs(delta.Y)<MinimumDragDistance)return;
            e.Handled=true;captured=false;e.Pointer.Capture(null);startDrag(this,e);
        },RoutingStrategies.Tunnel);
    }
}

// Ghost of the dragged item and the dashed insertion box, drawn on an overlay canvas.
internal sealed class ChainDragFeedback
{
    readonly Canvas layer;readonly Border ghost;readonly Rectangle insertion;readonly Size size;
    internal ChainDragFeedback(Canvas layer,Size source,string label)
    {
        this.layer=layer;size=new Size(Math.Max(18,source.Width),Math.Max(24,source.Height));
        ghost=new Border{Width=size.Width,Height=size.Height,Opacity=.8,CornerRadius=new CornerRadius(5),BorderThickness=new Thickness(1),
            BorderBrush=new SolidColorBrush(Color.Parse("#40CEC5")),Background=new SolidColorBrush(Color.Parse("#29454B")),IsHitTestVisible=false,
            Child=new TextBlock{Text=label,FontSize=11,FontWeight=FontWeight.SemiBold,Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
        insertion=new Rectangle{Fill=new SolidColorBrush(Color.FromArgb(60,64,206,197)),Stroke=Brushes.Turquoise,StrokeThickness=2,StrokeDashArray=[3,2],RadiusX=5,RadiusY=5,IsVisible=false,IsHitTestVisible=false};
        layer.Children.Add(insertion);layer.Children.Add(ghost);ghost.IsVisible=false;
    }
    internal void Update(Point point,Rect? destination)
    {
        ghost.IsVisible=true;Canvas.SetLeft(ghost,point.X+12);Canvas.SetTop(ghost,point.Y-size.Height/2);
        if(destination is Rect rect){insertion.IsVisible=true;insertion.Width=rect.Width;insertion.Height=rect.Height;Canvas.SetLeft(insertion,rect.X);Canvas.SetTop(insertion,rect.Y);}
    }
    internal void Remove(){layer.Children.Remove(ghost);layer.Children.Remove(insertion);}
}

internal sealed class LinearChainPreview
{
    readonly Control[] tiles;
    readonly Rect[] slots;
    readonly ITransform?[] transforms;
    readonly double[] opacity;
    readonly int source;
    internal int Destination {get;private set;}
    internal Rect Placeholder {get;private set;}
    internal LinearChainPreview(StackPanel chain,Control dragged)
    {
        tiles=chain.Children.OfType<Control>().Where(t=>t.Tag is string tag&&tag.StartsWith("chain-module-",StringComparison.Ordinal)).ToArray();
        source=Array.IndexOf(tiles,dragged);if(source<0)throw new InvalidOperationException("Missing chain tile.");
        slots=tiles.Select(t=>new Rect(t.TranslatePoint(new Point(),chain)??default,t.Bounds.Size)).ToArray();transforms=tiles.Select(t=>t.RenderTransform).ToArray();opacity=tiles.Select(t=>t.Opacity).ToArray();
    }
    internal void Update(Point point)
    {
        int rank=Enumerable.Range(0,tiles.Length).Count(i=>i!=source&&point.X>=slots[i].X+slots[i].Width/2);
        Destination=rank+(rank>source?1:0);Placeholder=slots[rank];
        var order=Enumerable.Range(0,tiles.Length).Where(i=>i!=source).ToList();order.Insert(rank,source);
        for(int i=0;i<order.Count;i++)
        {
            int index=order[i];var transform=new TransformGroup();if(transforms[index] is Transform original)transform.Children.Add(original);transform.Children.Add(new TranslateTransform(slots[i].X-slots[index].X,0));tiles[index].RenderTransform=transform;
            tiles[index].Opacity=index==source?0:opacity[index];
        }
    }
    internal void Restore(){for(int i=0;i<tiles.Length;i++){tiles[i].RenderTransform=transforms[i];tiles[i].Opacity=opacity[i];}}
}

public sealed partial class EditorWindow
{
    readonly Canvas chainOverlay=new(){IsHitTestVisible=false};
    readonly List<(Control Target,Func<Point,int> Position)> chainDropTargets=[];
    ChainDragFeedback? chainFeedback;
    LinearChainPreview? linearChainPreview;
    int? chainDropDestination;
    (Control Source,ChainDragData Data,double Opacity)? chainDrag;
    bool chainDragEventsInstalled;
    void ClearChain(){chain.Children.Clear();chainDropTargets.Clear();}
    void StartChainDrag(Control source,PointerEventArgs e,ChainDragData data)
    {
        if(chainDrag!=null||polling||sceneStatusPolling||liveBusy||livePump||pendingLive!=null||loadingLibrary||devicePanelOpen)return;
        InstallChainDragEvents();
        Control previewSource=data.Format==ChainDragData.Module&&source.Parent is Control parent?parent:source;
        string label=data.Value switch{byte module when current!=null=>EffectLabel(current.Document,module),bool ret when data.Format==ChainDragData.Loop=>ret?"RETURN":"SEND",_=>"◆"};
        var feedback=new ChainDragFeedback(chainOverlay,previewSource.Bounds.Size,label);chainFeedback=feedback;
        feedback.Update(e.GetPosition(chain),null);
        if(data.Format==ChainDragData.Module&&source.Parent is Control block)linearChainPreview=new LinearChainPreview(chain,block);
        chainDrag=(source,data,source.Opacity);source.Opacity=.4;chainGesture=true;chainDropDestination=null;
        // Losing the capture without a release (e.g. window switch) cancels the drag.
        void Lost(object? sender,PointerCaptureLostEventArgs args){source.PointerCaptureLost-=Lost;if(chainDrag?.Source==source){chainDropDestination=null;FinishChainDrag();}}
        e.Pointer.Capture(source);source.PointerCaptureLost+=Lost;
    }
    // The captured source receives the pointer events; they bubble up to the chain.
    void InstallChainDragEvents()
    {
        if(chainDragEventsInstalled)return;chainDragEventsInstalled=true;
        chain.AddHandler(PointerMovedEvent,(_,e)=>{if(chainDrag==null)return;e.Handled=true;ChainDragOver(e.GetPosition(chain));},RoutingStrategies.Tunnel);
        chain.AddHandler(PointerReleasedEvent,(_,e)=>
        {
            if(chainDrag==null)return;
            // Handled: the button under the pointer must not also "click".
            e.Handled=true;
            var point=e.GetPosition(chain);var target=DropTargetAt(point);
            if(target!=null&&chainFeedback!=null)
            {
                if(linearChainPreview!=null)linearChainPreview.Update(point);
                chainDropDestination=linearChainPreview?.Destination??target.Value.Position(chain.TranslatePoint(point,target.Value.Target)??default);
            }
            // Finish first, then release: the release must not look like a cancel.
            var pointer=e.Pointer;FinishChainDrag();pointer.Capture(null);
        },RoutingStrategies.Tunnel);
    }
    (Control Target,Func<Point,int> Position)? DropTargetAt(Point point)
    {
        foreach(var item in chainDropTargets)
            if(item.Target.IsVisible&&chain.TranslatePoint(point,item.Target) is Point local&&new Rect(item.Target.Bounds.Size).Contains(local))return item;
        return null;
    }
    void ChainDragOver(Point point)
    {
        Rect? destination=null;
        if(DropTargetAt(point) is var (target,_))
        {
            if(linearChainPreview!=null){linearChainPreview.Update(point);destination=linearChainPreview.Placeholder;}
            else {var origin=target.TranslatePoint(new Point(),chain)??default;destination=new Rect(origin,new Size(Math.Max(18,target.Bounds.Width),Math.Max(24,target.Bounds.Height)));}
        }
        chainFeedback?.Update(point,destination);
    }
    void FinishChainDrag()
    {
        if(chainDrag is not var (source,data,opacity))return;
        int? destination=chainDropDestination;
        source.Opacity=opacity;linearChainPreview?.Restore();linearChainPreview=null;chainFeedback?.Remove();chainFeedback=null;chainGesture=false;chainDropDestination=null;chainDrag=null;
        if(destination.HasValue)Guard(()=>ApplyChainDrop(data,destination.Value));
        else if(renderQueued&&!liveBusy&&!livePump)Render();
    }
    void ConfigureChainDrop(Control target,Func<Point,int> position)
    {
        chainDropTargets.Add((target,position));
    }
    internal void ApplyChainDrop(ChainDragData data,int destination)
    {
            if(data.Format==ChainDragData.Module&&data.Value is byte source)
            {
                selectedModule=source;
                Edit(d=>{if(catalog.IsMx42&&ChainRouting.Enabled(d.FxLoopMode)){ChainRouting.MoveBlock(d,source,destination);return;}var order=d.Chain.ToList();int from=order.IndexOf(source);if(from<0)return;order.RemoveAt(from);order.Insert(Math.Clamp(destination-(from<destination?1:0),0,order.Count),source);d.SetChain(order);});
            }
            else if(data.Format==ChainDragData.Loop&&data.Value is bool returnNode)Edit(d=>d.SetLoopNode(returnNode,destination));
            else if(data.Format==ChainDragData.Split&&data.Value is bool)Edit(d=>d.SetCustomRouting(d.FxLoopMode,d.RoutingRaw[0],Math.Clamp(destination,d.RoutingRaw[0],d.RoutingRaw[1]),d.RoutingRaw[1]));
    }
}
