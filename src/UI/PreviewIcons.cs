using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class Overview {
    bool showPreviewIcons=Preferences.Read("PreviewIcons",1,1)!=0;
    int previewPosition=Preferences.Read("PreviewPosition",0,2);
    int previewPixels=Math.Max(24,Preferences.Read("PreviewPixels",40,72));
    int scaledIcon;
    IconLayer iconLayer,parkedIcons;
    readonly Timer iconIdle=new Timer{Interval=8000};
    void DropParkedIcons(){
        iconIdle.Stop();
        if(parkedIcons!=null){parkedIcons.Dispose();parkedIcons=null;}
    }
    void ParkIcons(){
        stamps.Clear();
        if(iconLayer==null)return;
        if(!iconLayer.Composed){ClearIcons();return;}
        DropParkedIcons();
        iconLayer.Conceal();parkedIcons=iconLayer;iconLayer=null;iconIdle.Start();
    }
    readonly Dictionary<string,Bitmap> previewCache=new Dictionary<string,Bitmap>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> pendingIcons=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly List<Stamp> stamps=new List<Stamp>();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern uint PrivateExtractIcons(string file,int index,int w,int h,out IntPtr icon,IntPtr ids,uint count,uint flags);
    [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr icon);

    static Bitmap ReadSprite(Tile t){
        IntPtr h=IntPtr.Zero;
        bool owned=false;
        try{
            if(t.path!=null&&!t.path.StartsWith(@"\\")&&!t.path.EndsWith(@"\ApplicationFrameHost.exe",StringComparison.OrdinalIgnoreCase)){
                owned=PrivateExtractIcons(t.path,0,96,96,out h,IntPtr.Zero,1,0)==1&&h!=IntPtr.Zero;
                if(!owned)h=IntPtr.Zero;
            }
            if(h==IntPtr.Zero&&SameWindow(t.hwnd,t.pid))
                TrayMessage(t.hwnd,0x7f,(IntPtr)1,IntPtr.Zero,2,35,out h);
            if(h!=IntPtr.Zero)using(var source=Icon.FromHandle(h).ToBitmap())return DockStrip.Sprite(source,96);
        }catch(Exception ex){System.Diagnostics.Trace.TraceWarning(ex.Message);}
        finally{if(owned)DestroyIcon(h);}
        using(var fallback=SystemIcons.Application.ToBitmap())return DockStrip.Sprite(fallback,96);
    }
    async void LoadSprite(Tile t,string key){
        Bitmap image=null;
        try{
            image=await Task.Run(()=>ReadSprite(t));
            if(Disposing||IsDisposed)return;
            if(previewCache.Count>=96){
                string oldest=null;
                foreach(var k in previewCache.Keys){oldest=k;break;}
                previewCache[oldest].Dispose();previewCache.Remove(oldest);
            }
            previewCache[key]=image;image=null;
            if(Visible&&!animationBusy)RefreshIcons();
        }catch(Exception ex){System.Diagnostics.Trace.TraceWarning(ex.Message);}
        finally{pendingIcons.Remove(key);if(image!=null)image.Dispose();}
    }
    bool animationBusy{get{return entering||moving||scrolling||exiting;}}
    Bitmap SpriteFor(Tile t){
        if(t.spriteKey==null)t.spriteKey=String.IsNullOrEmpty(t.path)||t.path.EndsWith(@"\ApplicationFrameHost.exe",StringComparison.OrdinalIgnoreCase)
            ?t.pid+"-"+t.hwnd:t.path;
        Bitmap result;
        if(previewCache.TryGetValue(t.spriteKey,out result))return result;
        if(pendingIcons.Add(t.spriteKey))LoadSprite(t,t.spriteKey);
        return null;
    }
    internal static Rectangle IconPosition(Rectangle b,int pixels,int placement){
        int d=Math.Max(1,Math.Min(pixels,Math.Min(b.Width/2,b.Height/2)));
        int inset=Math.Max(3,d/5);
        int x=placement==0?b.X+(b.Width-d)/2:b.X+inset;
        return new Rectangle(x,b.Bottom-(placement==1?d+inset:d/2),d,d);
    }
    struct Stamp {
        public Rectangle box;
        public Bitmap sprite;
        public byte alpha;
        public int index;
    }
    int IconHit(Point p){
        if(iconLayer!=null)for(int j=stamps.Count-1;j>=0;j--){
            var s=stamps[j];
            if(s.index>=0&&s.index<tiles.Count&&tiles[s.index].match&&s.alpha>80&&s.box.Contains(p))return s.index;
        }
        return -1;
    }
    void ClearIcons(){
        stamps.Clear();
        if(iconLayer!=null){iconLayer.Dispose();iconLayer=null;}
    }
    void RefreshIcons(){
        if(!Visible||leaving||(!showPreviewIcons&&!showMarkers)||Disposing||IsDisposed)return;
        stamps.Clear();
        double fade=exiting?Math.Max(0,1-3*playhead/Math.Max(1,exitSpan)):entering?Math.Max(0,Math.Min(1,(reveal-.5)*2)):1;
        for(int i=0;i<tiles.Count;i++){
            var t=tiles[i];
            if(!t.onscreen)continue;
            var face=t.group==null&&!t.fallback?t.visual:Drawn(t);
            if(showMarkers&&t.marker>=0&&fade>0)AddMarker(t,face,(byte)((t.fallback?t.alpha:t.visualAlpha)*fade));
            if(!showPreviewIcons||t.fallback||t.thumb==IntPtr.Zero)continue;
            var sprite=SpriteFor(t);
            if(sprite==null||fade<=0||t.visualAlpha==0)continue;
            int size=(int)Math.Round(scaledIcon*(.84+.16*fade+.065*t.lift));
            var box=IconPosition(face,size,previewPosition);
            if(Searching&&!exiting&&box.IntersectsWith(searchFrame))continue;
            if(box.Bottom>ViewHeight||box.Top<ViewTop||box.Width<10)continue;
            stamps.Add(new Stamp{sprite=sprite,index=i,alpha=(byte)(t.visualAlpha*fade),box=box});
        }
        if(stamps.Count==0&&iconLayer==null)return;
        if(iconLayer==null){
            iconIdle.Stop();
            iconLayer=parkedIcons;parkedIcons=null;
            if(iconLayer==null)iconLayer=new IconLayer(this,true);
        }
        try{iconLayer.Render(stamps,Location);}
        catch(Exception ex){
            if(!iconLayer.Composed)throw;
            System.Diagnostics.Trace.TraceWarning("DComp icons fallback: "+ex.Message);
            iconLayer.Dispose();iconLayer=new IconLayer(this,false);
            iconLayer.Render(stamps,Location);
        }
    }

    sealed class IconLayer:Form {
        [StructLayout(LayoutKind.Sequential)]
        struct Header{
            public uint length;public int width,height;public ushort planes,bits;
            public uint compression,bytes;public int x,y;public uint colors,important;
        }
        [DllImport("gdi32.dll")]static extern IntPtr CreateDIBSection(IntPtr dc,ref Header header,uint usage,out IntPtr bits,IntPtr section,uint offset);
        [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32.dll")]static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr dst,ref Point pos,ref Size size,IntPtr src,ref Point origin,uint key,ref uint blend,uint flags);
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr z,int x,int y,int w,int height,uint flags);
        readonly int stableWidth;
        readonly Dictionary<Bitmap,Bitmap> scaled=new Dictionary<Bitmap,Bitmap>();
        Bitmap FallbackImage(Bitmap sprite,int width){
            // Cache only the stable size, not the intermediate animation scales.
            if(width!=stableWidth)return sprite;
            Bitmap result;
            if(!scaled.TryGetValue(sprite,out result)){
                if(scaled.Count>=96)return sprite;
                result=new Bitmap(width,width,PixelFormat.Format32bppPArgb);
                using(var draw=Graphics.FromImage(result)){
                    draw.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    draw.DrawImage(sprite,new Rectangle(0,0,width,width));
                }
                scaled.Add(sprite,result);
            }
            return result;
        }
        readonly List<Stamp> previous=new List<Stamp>();
        readonly Size extent;
        IntPtr dc,dib,old;
        Bitmap canvas;
        Graphics g;
        bool shown;
        CompositionLayer.IconTree tree;
        internal bool Composed{get{return tree!=null;}}
        internal void Conceal(){
            if(shown)SetWindowPos(Handle,IntPtr.Zero,0,0,0,0,0x97);
            shown=false;
        }
        public IconLayer(Overview owner,bool gpu){
            ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.Manual;Owner=owner;extent=owner.ClientSize;
            stableWidth=Outer(new Rectangle(0,0,owner.scaledIcon,owner.scaledIcon)).Width;
            if(gpu){
                tree=new CompositionLayer.IconTree();
                try{tree.Initialize(Handle);return;}
                catch(Exception ex){
                    System.Diagnostics.Trace.TraceWarning(ex.Message);
                    tree.Dispose();tree=null;
                    if(IsHandleCreated)RecreateHandle();
                }
            }
            dc=CreateCompatibleDC(IntPtr.Zero);
            if(dc==IntPtr.Zero)return;
            var header=new Header{length=40,width=extent.Width,height=-extent.Height,planes=1,bits=32};
            IntPtr pixels;dib=CreateDIBSection(dc,ref header,0,out pixels,IntPtr.Zero,0);
            if(dib==IntPtr.Zero)return;
            old=SelectObject(dc,dib);
            canvas=new Bitmap(extent.Width,extent.Height,extent.Width*4,PixelFormat.Format32bppPArgb,pixels);
            g=Graphics.FromImage(canvas);g.Clear(Color.Transparent);
            g.InterpolationMode=InterpolationMode.Bilinear;
        }
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=Composed?0x082000A0:0x080800A0;return p;}}
        protected override void WndProc(ref Message m){
            if(m.Msg==0x84){m.Result=(IntPtr)(-1);return;}
            base.WndProc(ref m);
        }
        internal static Rectangle Outer(Rectangle box){int pad=(box.Width+5)/6;return Rectangle.Inflate(box,pad,pad);}
        public void Render(List<Stamp> items,Point pos){
            if(tree!=null){
                tree.Render(items,!shown);
                if(!shown&&items.Count>0){
                    var viewport=Owner.ClientSize;
                    shown=SetWindowPos(Handle,new IntPtr(-1),pos.X,pos.Y,viewport.Width,viewport.Height,0x50);
                    if(!shown)throw new COMException("Cannot show icon tree");
                }
                return;
            }
            if(g==null)return;
            if(items.Count==previous.Count){
                int j=0;
                for(;j<items.Count;j++)if(items[j].box!=previous[j].box||items[j].alpha!=previous[j].alpha||items[j].sprite!=previous[j].sprite)break;
                if(j==items.Count)return;
            }
            // Clear only old icon footprints. The premultiplied DIB is reused across frames.
            g.CompositingMode=CompositingMode.SourceCopy;
            foreach(var s in previous)g.FillRectangle(Brushes.Transparent,Outer(s.box));
            g.CompositingMode=CompositingMode.SourceOver;
            previous.Clear();
            foreach(var s in items){
                var r=Outer(s.box);
                var img=FallbackImage(s.sprite,r.Width);
                if(s.alpha==255)g.DrawImage(img,r);
                else using(var attr=new ImageAttributes()){
                    attr.SetColorMatrix(new ColorMatrix{Matrix33=s.alpha/255f});
                    g.DrawImage(img,r,0,0,img.Width,img.Height,GraphicsUnit.Pixel,attr);
                }
            }
            g.Flush(FlushIntention.Sync);
            var origin=Point.Empty;var size=extent;uint blend=0x01ff0000;
            if(!UpdateLayeredWindow(Handle,IntPtr.Zero,ref pos,ref size,dc,ref origin,0,ref blend,2))return;
            previous.AddRange(items);
            if(!shown)shown=SetWindowPos(Handle,new IntPtr(-1),pos.X,pos.Y,size.Width,size.Height,0x50);
        }
        protected override void Dispose(bool disposing){
            if(disposing){
                foreach(var img in scaled.Values)img.Dispose();scaled.Clear();
                if(tree!=null){tree.Dispose();tree=null;}
                if(g!=null){g.Dispose();g=null;}
                if(canvas!=null){canvas.Dispose();canvas=null;}
                if(old!=IntPtr.Zero){SelectObject(dc,old);old=IntPtr.Zero;}
                if(dib!=IntPtr.Zero){DeleteObject(dib);dib=IntPtr.Zero;}
                if(dc!=IntPtr.Zero){DeleteDC(dc);dc=IntPtr.Zero;}
            }
            base.Dispose(disposing);
        }
    }
}
