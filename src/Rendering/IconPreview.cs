using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

internal sealed partial class Overview {
    internal static Rectangle IconBounds(Rectangle rect){
        int d=Math.Min(48,Math.Min(rect.Width,rect.Height));
        return new Rectangle(rect.X+(rect.Width-d)/2,rect.Y+(rect.Height-d)/2,d,d);
    }
    internal static bool BadPreview(Size source,Size actual){
        if(source.Width<=0||source.Height<=0)return true;
        // Some custom taskbar previews are icon-sized even for a full player window.
        return Math.Max(source.Width,source.Height)<=256&&
            actual.Width>=3L*source.Width&&actual.Height>=3L*source.Height;
    }
    void PresentPreview(Tile t,Rectangle bounds,byte opacity){
        var old=t.current;t.current=bounds;t.alpha=opacity;
        if(t.thumb!=IntPtr.Zero){
            var p=new Props{flags=13,dest=new Rect(bounds),opacity=opacity,visible=1};
            if(DwmUpdateThumbnailProperties(t.thumb,ref p)==0)return;
            StartFallback(t);
        }
        if(!old.IsEmpty&&old!=bounds)Invalidate(IconBounds(old));
        Invalidate(IconBounds(bounds));
    }
    Size PreviewSize(Tile t){
        Size s,actual=t.desktop.Size;
        if(t.minimized){
            var placement=new Placement{length=Marshal.SizeOf(typeof(Placement))};
            if(GetWindowPlacement(t.hwnd,ref placement)){
                var r=placement.normal;
                actual=new Size(r.r-r.l,r.b-r.t);
            }
        }
        if(!t.fallback&&(t.thumb!=IntPtr.Zero||DwmRegisterThumbnail(Handle,t.hwnd,out t.thumb)==0)&&
           DwmQueryThumbnailSourceSize(t.thumb,out s)==0&&!BadPreview(s,actual))return s;
        t.ReleaseThumb();t.fallback=true;
        return actual.Width>0&&actual.Height>0?actual:new Size(960,600);
    }
    static bool SameWindow(IntPtr h,uint pid){
        uint current;
        return pid!=0&&GetWindowThreadProcessId(h,out current)!=0&&current==pid;
    }
    static Bitmap ProcessIcon(IntPtr h,uint pid){
        try{
            if(!SameWindow(h,pid))return null;
            string path=ExePath((int)pid);
            if(path!=null)using(var icon=Icon.ExtractAssociatedIcon(path))
                if(icon!=null)return icon.ToBitmap();
        }catch(Exception){}
        return null;
    }
    async void StartFallback(Tile t){
        t.ReleaseThumb();t.fallback=true;
        if(t.started||t.hwnd==IntPtr.Zero||t.cell.IsEmpty)return;
        t.started=true;
        IntPtr h=t.hwnd;uint pid=t.pid;
        var image=await Task.Run(()=>ProcessIcon(h,pid));
        if(t.retired||IsDisposed||!SameWindow(h,pid)){
            if(image!=null)image.Dispose();
            return;
        }
        t.picture=image;t.iconLoaded=true;
        Invalidate(IconBounds(Drawn(t)));
    }
}
