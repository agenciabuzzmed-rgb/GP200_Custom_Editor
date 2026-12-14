using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Gp200.Replica;
// Avalonia port of Editor/Source/UI/EffectArtwork.cs (same paths, cache and cropping).
public static class EffectArtwork
{
    static readonly Dictionary<string,IImage> cache=[];
    public static string Root=>Path.Combine(AppContext.BaseDirectory,"Data","OfficialImages");
    public static string EffectPath(AlgorithmInfo algorithm)=>algorithm.Module=="NAM"
        ?Path.Combine(Root,"effects_bg","NAM","NAM_"+algorithm.ResourceName+".png")
        :Path.Combine(Root,"effects_bg",algorithm.Module,algorithm.ResourceName+".png");
    public static string ChainPath(string module,bool enabled,bool selected)=>Path.Combine(Root,"Background",$"chain_icon_{module}_{(enabled?"on":"off")}{(selected?"_selected":"")}.png");
    public static Image? Load(string path,double height)
    {
        if(!File.Exists(path))return null;
        if(!cache.TryGetValue(path,out var source))
        {
            if(cache.Count>=48)cache.Clear();
            Bitmap bitmap;using(var stream=File.OpenRead(path))bitmap=Bitmap.DecodeToHeight(stream,Math.Max(1,(int)(height*2)));
            source=bitmap;
            if(Path.GetFileName(path).StartsWith("chain_icon_"))
            {
                // Official chain assets include a generous transparent canvas.
                // Fit the artwork itself to the card, preserving aspect ratio.
                int w=bitmap.PixelSize.Width,h=bitmap.PixelSize.Height,stride=w*4;
                byte[] bytes=new byte[stride*h];var handle=GCHandle.Alloc(bytes,GCHandleType.Pinned);
                try{bitmap.CopyPixels(new PixelRect(0,0,w,h),handle.AddrOfPinnedObject(),bytes.Length,stride);}finally{handle.Free();}
                int left=w,top=h,right=-1,bottom=-1;
                // Bgra8888 or Rgba8888: alpha is the fourth byte in both.
                for(int y=0;y<h;y++)for(int x=0;x<w;x++)if(bytes[y*stride+x*4+3]>16){left=Math.Min(left,x);top=Math.Min(top,y);right=Math.Max(right,x);bottom=Math.Max(bottom,y);}
                if(right>=left)source=new CroppedBitmap(bitmap,new PixelRect(left,top,right-left+1,bottom-top+1));
            }
            cache[path]=source;
        }
        return new Image{Source=source,Height=height,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,8)};
    }
}
