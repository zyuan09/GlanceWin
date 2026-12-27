using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal sealed partial class Overview {
    bool showMarkers=Preferences.Read("WindowMarkers",1,1)!=0;
    static readonly int[] markerPalette={
        0x75baff,0xffae76,0x66d7ad,0xc4a0ff,0xff8498,0xffdb69,
        0x61d6e5,0xe892d4,0xb6db70,0x919eff,0xe5b69b,0x9ccfc4
    };
    struct MarkerId {
        internal uint pid;
        internal string path;
        internal int slot;
    }
    sealed class AppColors {
        internal int count,next;
        internal readonly HashSet<int> used=new HashSet<int>();
    }
    Dictionary<IntPtr,MarkerId> markerIds=new Dictionary<IntPtr,MarkerId>();
    readonly Dictionary<int,Bitmap> markerImages=new Dictionary<int,Bitmap>();
    int markerWidth;
    void AssignMarkers(){
        // Run before grouping so expanding a stack never changes a window's color.
        if(!showMarkers)return;
        markerWidth=Math.Max(12,(int)Math.Round(24.0*scaledIcon/previewPixels));
        var apps=new Dictionary<string,AppColors>(StringComparer.OrdinalIgnoreCase);
        var live=new Dictionary<IntPtr,MarkerId>(tiles.Count);
        foreach(var t in tiles){
            t.marker=-1;
            if(String.IsNullOrEmpty(t.path)||t.path.EndsWith(@"\ApplicationFrameHost.exe",StringComparison.OrdinalIgnoreCase))continue;
            AppColors app;
            if(!apps.TryGetValue(t.path,out app))apps.Add(t.path,app=new AppColors());
            app.count++;
            MarkerId old;
            if(markerIds.TryGetValue(t.hwnd,out old)&&old.pid==t.pid&&
                String.Equals(old.path,t.path,StringComparison.OrdinalIgnoreCase)&&app.used.Add(old.slot))
                live[t.hwnd]=old;
        }
        foreach(var t in tiles){
            AppColors app;
            if(t.path==null||!apps.TryGetValue(t.path,out app)||app.count<2)continue;
            MarkerId id;
            if(!live.TryGetValue(t.hwnd,out id)){
                while(!app.used.Add(app.next))app.next++;
                id=new MarkerId{path=t.path,pid=t.pid,slot=app.next++};
                live[t.hwnd]=id;
            }
            t.marker=id.slot;
        }
        markerIds=live;
    }
    static Color MarkerColor(int slot){
        var color=Color.FromArgb(markerPalette[slot%markerPalette.Length]|unchecked((int)0xff000000));
        int tone=slot/markerPalette.Length%3;
        return tone==0?color:tone==1?System.Windows.Forms.ControlPaint.Dark(color,.12f):
            System.Windows.Forms.ControlPaint.Light(color,.4f);
    }
    Bitmap MarkerSprite(int slot){
        int key=slot%(markerPalette.Length*3);
        Bitmap image;
        if(markerImages.TryGetValue(key,out image))return image;
        // Match the padded 128px icon atlas cell. Only the top strip is painted.
        image=new Bitmap(128,128,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(image))
        using(var path=Rounded(new Rectangle(16,16,96,20),20))
        using(var outline=new Pen(Color.FromArgb(130,25,28,37),6))
        using(var fill=new SolidBrush(MarkerColor(key))){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.DrawPath(outline,path);g.FillPath(fill,path);
        }
        markerImages.Add(key,image);
        return image;
    }
    void AddMarker(Tile t,Rectangle face,byte alpha){
        int w=Math.Min(markerWidth,face.Width/3),inset=w/2;
        if(w<10||face.Height<w||alpha==0)return;
        var box=new Rectangle(face.Left+inset,face.Top+inset,w,w);
        if(box.Top<ViewTop||box.Top+w/4>ViewHeight||(Searching&&box.IntersectsWith(searchFrame)))return;
        stamps.Add(new Stamp{sprite=MarkerSprite(t.marker),index=-1,alpha=alpha,box=box});
    }
}
