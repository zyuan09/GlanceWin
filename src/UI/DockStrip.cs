using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed partial class Overview {
    readonly Dictionary<string,Bitmap> icons=new Dictionary<string,Bitmap>(StringComparer.OrdinalIgnoreCase);
    Bitmap AppIcon(DockApp a){
        Bitmap icon;
        if(!icons.TryGetValue(a.Path,out icon)){
            try{using(var image=Icon.ExtractAssociatedIcon(a.Path))icon=image.ToBitmap();}
            catch{icon=SystemIcons.Application.ToBitmap();}
            icons[a.Path]=icon;
        }
        return icon;
    }
    [DllImport("user32.dll")]static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool AppendMenu(IntPtr menu,uint flags,UIntPtr id,string text);
    [DllImport("user32.dll")]static extern int TrackPopupMenu(IntPtr menu,uint flags,int x,int y,int reserved,IntPtr owner,IntPtr rect);
    [DllImport("user32.dll")]static extern bool DestroyMenu(IntPtr menu);
    void AppMenu(Tile tile){
        string path=ExePath((int)tile.pid);
        if(!DockApp.ValidPath(path)||String.Equals(path,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase))return;
        var existing=apps.Find(a=>a.Matches(path));
        var menu=CreatePopupMenu();
        try{
            HideBadge();
            AppendMenu(menu,0,(UIntPtr)1,existing==null?"添加到后台应用":"从后台应用移除");
            var p=Cursor.Position;
            if(TrackPopupMenu(menu,258,p.X,p.Y,0,Handle,IntPtr.Zero)!=1)return;
            if(existing==null)apps.Add(new DockApp(path));else apps.Remove(existing);
            SaveApps();
        }finally{DestroyMenu(menu);}
    }
    DockStrip strip;
    bool DockClicking{get{return strip!=null&&strip.Clicking;}}
    internal static double ClickEase(double x){
        x=Math.Max(0,Math.Min(1,x));return x*x*(3-2*x);
    }
    internal static void DockPose(double t,double hover,out double scale,out double rise,out double opacity){
        double press=ClickEase(t/.29),bounce=ClickEase((t-.29)/.39),settle=ClickEase((t-.68)/.32);
        scale=(1+.15*hover)*(1-press)+.85*press+.30*bounce-.15*settle;
        rise=hover*(1-press)-.5*press+2.5*bounce-2*settle;
        opacity=1-settle;
    }
    int ViewHeight{get{return Height-EdgeInset(1)-(strip==null?0:strip.Height+strip.Gap);}}
    void ClearDock(){if(strip!=null){strip.Dispose();strip=null;}}
    void RefreshDock(){
        ClearDock();
        if(!dockEnabled||apps.Count==0)return;
        var running=Processes(apps);
        var windows=AppWindows(false);
        var active=apps.Where(a=>running.ContainsKey(a.Path)&&!running[a.Path].Any(windows.ContainsKey)).ToArray();
        if(active.Length>0)strip=new DockStrip(this,active,Math.Max(24,iconSize*ScaledMinimum()/minPreview));
    }
    void DockFrame(){
        if(strip==null||!Visible)return;
        strip.Present(reveal);
    }
    static GraphicsPath Rounded(Rectangle box,int d){
        var path=new GraphicsPath();
        path.AddArc(box.Left,box.Top,d,d,180,90);
        path.AddArc(box.Right-d,box.Top,d,d,270,90);
        path.AddArc(box.Right-d,box.Bottom-d,d,d,0,90);
        path.AddArc(box.Left,box.Bottom-d,d,d,90,90);path.CloseFigure();return path;
    }
    sealed class DockStrip:Form{
        readonly Overview host;
        readonly DockApp[] items;
        // Per-pixel alpha keeps the original overview visible between icons, even over DWM thumbnails.
        [DllImport("user32.dll",SetLastError=true)]
        static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr dst,ref Point pos,ref Size size,IntPtr src,
            ref Point origin,uint key,ref uint blend,uint flags);
        [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
        readonly int step,size,capacity,lift,inset;
        public readonly int Gap;
        int hot=-1,offset,pressed=-1;
        double clickTime;
        public bool Clicking{get{return pressed>=0;}}
        public bool Pending{get;private set;}
        public void SetClickTime(double t){
            if(t==clickTime)return;
            clickTime=t;
            if(layer!=IntPtr.Zero){DeleteObject(layer);layer=IntPtr.Zero;}
        }
        public void RestoreClick(){
            SetClickTime(0);pressed=-1;Pending=false;hot=-2;
            Highlight(ClientRectangle.Contains(PointToClient(Cursor.Position))?At(PointToClient(Cursor.Position).X):-1);
        }
        readonly ToolTip tip=new ToolTip();
        readonly FrameClock pulse;
        readonly Stopwatch clock=new Stopwatch();
        readonly float[] zoom,initial;
        readonly Bitmap[] sprites;
        IntPtr layer;
        public DockStrip(Overview owner,DockApp[] apps,int pixels){
            host=owner;items=apps;size=pixels;pulse=new FrameClock(owner);
            double scale=pixels/(double)host.iconSize;
            step=size+(int)Math.Round(20*scale);
            lift=(int)Math.Round(4*scale);
            inset=(int)Math.Round(16*scale);
            Gap=(int)Math.Round(32*scale)-inset;
            capacity=Math.Max(1,(host.Width-host.EdgeInset(2)-host.EdgeInset(3)-2*host.pad-2*inset)/step);
            zoom=new float[items.Length];initial=new float[items.Length];
            sprites=new Bitmap[items.Length];
            ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;
            ClientSize=new Size(step*Math.Min(capacity,items.Length)+2*inset,size+2*inset);
            pulse.Tick+=delegate{
                double t=Math.Min(1,clock.Elapsed.TotalMilliseconds/150);
                float eased=(float)(t*t*(3-2*t));
                for(int i=0;i<items.Length;i++)zoom[i]=initial[i]+((hot==i?1:0)-initial[i])*eased;
                if(t>=1)pulse.Stop();
                Render();
            };
        }
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams{get{var cp=base.CreateParams;cp.ExStyle|=0x08080080;return cp;}}
        protected override void WndProc(ref Message m){
            if(m.Msg==0x21){m.Result=(IntPtr)3;return;}
            base.WndProc(ref m);
        }
        int At(int x){int i=offset+(x-inset)/step;return x<inset||i>=items.Length||i>=offset+capacity?-1:i;}
        void Highlight(int i){
            if(Clicking||i==hot)return;
            hot=i;Array.Copy(zoom,initial,zoom.Length);
            Cursor=i<0?Cursors.Default:Cursors.Hand;clock.Restart();pulse.Start();
        }
        protected override void OnMouseLeave(EventArgs e){Highlight(-1);}
        protected override void OnMouseMove(MouseEventArgs e){if(Clicking)return;host.Pick(-1,false);Highlight(At(e.X));}
        public bool ScrollDock(int delta){
            if(Clicking)return true;
            if(items.Length<=capacity)return false;
            offset=Math.Max(0,Math.Min(items.Length-capacity,offset-Math.Sign(delta)));
            Highlight(At(PointToClient(Cursor.Position).X));Render();return true;
        }
        protected override void OnMouseWheel(MouseEventArgs e){if(!ScrollDock(e.Delta))host.OnMouseWheel(e);}
        protected override async void OnMouseClick(MouseEventArgs e){
            int i=At(e.X);
            if(i<0||e.Button!=MouseButtons.Left||host.waking||host.exiting||Clicking)return;
            var app=items[i];
            if(host.exitMs>0&&host.reveal>0){
                pulse.Stop();pressed=i;Pending=true;
                host.ReturnTo(IntPtr.Zero,ExitKind.Dock);
            }
            bool ok=await host.Wake(app,this);
            if(IsDisposed)return;
            Pending=false;
            if(!ok){
                if(Clicking)host.reverse=true;
                if(Showing)tip.Show(app.TrayAction?"未发送点击，请检查托盘图标名称或点击行为":"未能打开窗口，请检查点击行为",this,e.X,-24,2400);
            }
        }
        // Bake the shadow once from the icon silhouette, leaving the icon colours unchanged.
        internal static Bitmap Sprite(Bitmap icon,int pixels=48){
            int side=pixels*4/3;
            var sprite=new Bitmap(side,side,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(sprite))
            using(var attr=new ImageAttributes()){
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.ScaleTransform(pixels/48f,pixels/48f);
                var matrix=new ColorMatrix{Matrix00=0,Matrix11=0,Matrix22=0,Matrix33=.022f};
                attr.SetColorMatrix(matrix);
                for(int y=-4;y<=4;y+=2)for(int x=-4;x<=4;x+=2){
                    if(x*x+y*y>20)continue;
                    g.DrawImage(icon,new Rectangle(8+x,10+y,48,48),0,0,icon.Width,icon.Height,GraphicsUnit.Pixel,attr);
                }
                g.DrawImage(icon,8,8,48,48);
            }
            return sprite;
        }
        Bitmap Compose(){
            var frame=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(frame))
            using(var hit=new SolidBrush(Color.FromArgb(1,0,0,0))){
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                for(int i=offset;i<Math.Min(offset+capacity,items.Length);i++){
                    int x=inset+step*(i-offset)+step/2;
                    double scale=1+.15*zoom[i],rise=zoom[i],opacity=1;
                    if(i==pressed)DockPose(clickTime,zoom[i],out scale,out rise,out opacity);
                    else if(Clicking)opacity=1-ClickEase(clickTime/.74);
                    if(opacity<=0)continue;
                    int y=Height/2-(int)Math.Round(lift*rise);
                    int d=(int)Math.Round(size*scale*4/3);
                    // A stable click target also covers transparent holes in the original icon.
                    g.FillRectangle(hit,x-size/2,inset,size,size);
                    if(sprites[i]==null)sprites[i]=Sprite(host.AppIcon(items[i]));
                    var sprite=sprites[i];
                    var dest=new Rectangle(x-d/2,y-d/2,d,d);
                    if(opacity>=1)g.DrawImage(sprite,dest);
                    else using(var attr=new ImageAttributes()){
                        attr.SetColorMatrix(new ColorMatrix{Matrix33=(float)opacity});
                        g.DrawImage(sprite,dest,0,0,sprite.Width,sprite.Height,GraphicsUnit.Pixel,attr);
                    }
                }
            }
            return frame;
        }
        void Render(){
            if(layer!=IntPtr.Zero){DeleteObject(layer);layer=IntPtr.Zero;}
            Present(host.reveal);
        }
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr hwnd,IntPtr z,int x,int y,int w,int h,uint flags);
        public bool Showing{get{return IsHandleCreated&&IsWindowVisible(Handle);}}
        public void Present(double progress){
            if(Owner==null)Owner=host;
            if(layer==IntPtr.Zero)using(var frame=Compose())layer=frame.GetHbitmap(Color.FromArgb(0));
            double t=Clicking?host.initialGlass:Math.Min(1,Math.Max(0,progress));
            var pos=new Point(host.Left+(host.Width+host.EdgeInset(2)-host.EdgeInset(3)-Width)/2,host.Bottom-host.EdgeInset(1)-Gap-Height+(int)((1-t)*inset));
            var bounds=ClientSize;var origin=Point.Empty;
            uint blend=0x01000000u|((uint)Math.Round(255*t)<<16);
            IntPtr dc=CreateCompatibleDC(IntPtr.Zero);
            if(dc==IntPtr.Zero)return;
            var old=SelectObject(dc,layer);
            try{
                if(!UpdateLayeredWindow(Handle,IntPtr.Zero,ref pos,ref bounds,dc,ref origin,0,ref blend,2)){
                    Trace.TraceWarning("Dock rendering failed: {0}",Marshal.GetLastWin32Error());return;
                }
            }finally{SelectObject(dc,old);DeleteDC(dc);}
            if(!Showing)SetWindowPos(Handle,new IntPtr(-1),pos.X,pos.Y,bounds.Width,bounds.Height,0x50);

        }
        protected override void Dispose(bool disposing){
            if(disposing){
                pulse.Dispose();tip.Dispose();
                if(layer!=IntPtr.Zero){DeleteObject(layer);layer=IntPtr.Zero;}
                foreach(var sprite in sprites)if(sprite!=null)sprite.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
