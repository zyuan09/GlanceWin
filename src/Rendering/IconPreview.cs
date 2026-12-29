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
        if(!t.match&&!exiting)opacity=(byte)(opacity/5);
        var old=t.current;t.current=bounds;t.alpha=opacity;
        // The first member owns the layout, not the other DWM relationships.
        bool grid=t.group!=null&&groupStyle==2&&!exiting;
        if(grid)GridPreview(t,bounds,opacity);
        if(t.thumb!=IntPtr.Zero){
            var dest=bounds;
            if(Searching&&!exiting&&bounds.Top<searchFrame.Bottom+4&&bounds.Bottom>0){
                int top=searchFrame.Bottom+4;
                dest=Fit(new Rectangle(bounds.Left,top,bounds.Width,Math.Max(1,bounds.Bottom-top)),bounds.Size);
                if(bounds.Bottom<=top)opacity=0;
            }
            if(grid)dest=Fit(GroupPart(bounds,0,t.group.Count),t.source);
            else if(t.group!=null&&!exiting)dest=StackPreview(t,bounds,opacity);
            if(PaintCard(t,dest,opacity))return;
            StartFallback(t);
        }
        if(grid){
            if(!old.IsEmpty&&old!=bounds)Invalidate(IconBounds(GroupPart(old,0,t.group.Count)));
            Invalidate(IconBounds(GroupPart(bounds,0,t.group.Count)));return;
        }
        if(!old.IsEmpty&&old!=bounds)Invalidate(IconBounds(old));
        Invalidate(IconBounds(bounds));
    }
    struct PreviewMeasurement {
        public uint pid;
        public Size bounds,source;
        public bool minimized;
    }
    readonly System.Collections.Generic.Dictionary<IntPtr,PreviewMeasurement> previewSizes=
        new System.Collections.Generic.Dictionary<IntPtr,PreviewMeasurement>();
    Size PreviewSize(Tile t){
        if(!t.source.IsEmpty)return t.source;
        Size actual=t.desktop.Size;
        if(t.minimized){
            var placement=new Placement{length=Marshal.SizeOf(typeof(Placement))};
            if(GetWindowPlacement(t.hwnd,ref placement)){
                var r=placement.normal;
                actual=new Size(r.r-r.l,r.b-r.t);
            }
        }
        if(actual.Width<=0||actual.Height<=0){
            Rect r;
            if(!t.minimized&&GetWindowRect(t.hwnd,out r))actual=new Size(r.r-r.l,r.b-r.t);
        }
        t.measuredBounds=actual;
        PreviewMeasurement prior;
        if(previewSizes.TryGetValue(t.hwnd,out prior)&&prior.pid==t.pid&&prior.bounds==actual&&prior.minimized==t.minimized)
            return t.source=prior.source;
        return t.source=actual.Width>0&&actual.Height>0?actual:new Size(960,600);
    }
    bool MeasurePreview(Tile t){
        Size s;
        if(DwmQueryThumbnailSourceSize(t.thumb,out s)!=0||BadPreview(s,t.measuredBounds)){
            previewSizes.Remove(t.hwnd);t.ReleaseThumb();t.fallback=true;return false;
        }
        if(previewSizes.Count>=256&&!previewSizes.ContainsKey(t.hwnd))previewSizes.Clear();
        previewSizes[t.hwnd]=new PreviewMeasurement{pid=t.pid,bounds=t.measuredBounds,minimized=t.minimized,source=s};
        t.source=s;
        return true;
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
        Invalidate(t.group!=null&&groupStyle==2?Drawn(t):IconBounds(Drawn(t)));
    }
}
