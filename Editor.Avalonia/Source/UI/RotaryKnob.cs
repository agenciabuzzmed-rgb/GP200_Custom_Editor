using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
namespace Gp200.Replica;
/// <summary>Avalonia port of the presentation-only rotary knob; existing value and live-edit handlers are reused.</summary>
public sealed class RotaryKnob:RangeBase
{
    public double TickFrequency {get;set;}=1;
    public bool IsSnapToTickEnabled {get;set;}=true;
    /// <summary>Value restored by a double click; null disables the gesture.</summary>
    public double? DefaultValue {get;set;}
    Point origin;double initial;bool dragging;
    static readonly IBrush Ring=new SolidColorBrush(Color.FromRgb(55,67,79)),Accent=new SolidColorBrush(Color.FromRgb(49,216,202));
    static RotaryKnob(){AffectsRender<RotaryKnob>(ValueProperty,MinimumProperty,MaximumProperty,IsEnabledProperty,IsFocusedProperty);}
    public RotaryKnob()
    {
        Width=76;Height=76;Focusable=true;Cursor=new Cursor(StandardCursorType.SizeNorthSouth);
    }
    internal double Constrain(double value)
    {
        if(IsSnapToTickEnabled&&TickFrequency>0)value=Minimum+Math.Round((value-Minimum)/TickFrequency)*TickFrequency;
        return Math.Clamp(value,Minimum,Maximum);
    }
    internal void BeginDrag(Point point){origin=point;initial=Value;dragging=true;}
    internal void DragTo(Point point)
    {
        if(dragging)Value=Constrain(initial+(origin.Y-point.Y+(point.X-origin.X)*.25)*(Maximum-Minimum)/180);
    }
    internal void EndDrag()=>dragging=false;
    protected override void OnPointerPressed(PointerPressedEventArgs e){if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed){base.OnPointerPressed(e);return;}Focus();if(e.ClickCount==2&&DefaultValue is double reset){dragging=false;Value=Constrain(reset);e.Handled=true;return;}BeginDrag(e.GetPosition(this));e.Pointer.Capture(this);e.Handled=true;}
    protected override void OnPointerMoved(PointerEventArgs e){if(!dragging){base.OnPointerMoved(e);return;}DragTo(e.GetPosition(this));e.Handled=true;}
    protected override void OnPointerReleased(PointerReleasedEventArgs e){if(!dragging){base.OnPointerReleased(e);return;}EndDrag();e.Pointer.Capture(null);e.Handled=true;}
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e){dragging=false;base.OnPointerCaptureLost(e);}
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e){if(e.Delta.Y==0){base.OnPointerWheelChanged(e);return;}Value=Constrain(Value+Math.Sign(e.Delta.Y)*(TickFrequency>0?TickFrequency:1));e.Handled=true;}
    protected override void OnKeyDown(KeyEventArgs e)
    {
        double step=TickFrequency>0?TickFrequency:1;
        if(e.Key==Key.Home)Value=Minimum;else if(e.Key==Key.End)Value=Maximum;
        else if(e.Key is Key.Up or Key.Right)Value=Constrain(Value+step);else if(e.Key is Key.Down or Key.Left)Value=Constrain(Value-step);else{base.OnKeyDown(e);return;}e.Handled=true;
    }
    public override void Render(DrawingContext dc)
    {
        var center=new Point(Bounds.Width/2,Bounds.Height/2);double r=Math.Min(Bounds.Width,Bounds.Height)*.34;
        dc.DrawRectangle(Brushes.Transparent,null,new Rect(Bounds.Size));
        for(int i=0;i<=10;i++){double a=(135+i*27)*Math.PI/180;dc.DrawLine(new Pen(Ring,1.4),At(r+8,a),At(r+12,a));}
        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(6,10,15)),null,new Point(center.X,center.Y+3),r+4,r+4);
        var gradient=new LinearGradientBrush{StartPoint=new RelativePoint(0,0,RelativeUnit.Relative),EndPoint=new RelativePoint(.8,1,RelativeUnit.Relative),GradientStops={new GradientStop(Color.FromRgb(65,76,89),0),new GradientStop(Color.FromRgb(14,19,26),1)}};dc.DrawEllipse(gradient,new Pen(Ring,1),center,r,r);
        var inner=new LinearGradientBrush{StartPoint=new RelativePoint(0,0,RelativeUnit.Relative),EndPoint=new RelativePoint(0,1,RelativeUnit.Relative),GradientStops={new GradientStop(Color.FromRgb(30,39,49),0),new GradientStop(Color.FromRgb(11,16,23),1)}};
        dc.DrawEllipse(inner,new Pen(new SolidColorBrush(Color.FromRgb(19,27,36)),1),center,r-6,r-6);
        double fraction=Maximum>Minimum?Math.Clamp((Value-Minimum)/(Maximum-Minimum),0,1):0;
        var arc=new StreamGeometry();using(var context=arc.Open()){context.BeginFigure(At(r+4,135*Math.PI/180),false);context.ArcTo(At(r+4,(135+fraction*270)*Math.PI/180),new Size(r+4,r+4),0,fraction*270>180,SweepDirection.Clockwise);context.EndFigure(false);}
        if(fraction>0)dc.DrawGeometry(null,new Pen(IsEnabled?Accent:Ring,2.3),arc);
        double angle=(135+fraction*270)*Math.PI/180;dc.DrawLine(new Pen(IsEnabled?Accent:Ring,3,lineCap:PenLineCap.Round),At(r*.43,angle),At(r*.79,angle));
        if(IsFocused)dc.DrawEllipse(null,new Pen(Accent,1),center,r+16,r+16);
        Point At(double radius,double angle)=>new(center.X+Math.Cos(angle)*radius,center.Y+Math.Sin(angle)*radius);
    }
}
