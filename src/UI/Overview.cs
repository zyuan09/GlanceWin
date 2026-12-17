using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class Overview : Form {
    sealed class Tile {
        public IntPtr hwnd,thumb; public uint pid;
        
        public Rectangle cell,preview,origin,from,current; public byte startAlpha,alpha; public bool local;
        public bool minimized; public Point center; public Rectangle content,desktop; public bool enteringOffscreen; public double lift,liftFrom;
        public Bitmap picture;
        public bool Ready{get{return thumb!=IntPtr.Zero||(fallback&&onscreen);}}
        public bool fallback,onscreen,started,retired,iconLoaded;
        public void Release(){
            retired=true;ReleaseThumb();
            if(picture!=null){picture.Dispose();picture=null;}
        }
        public void ReleaseThumb(){if(thumb!=IntPtr.Zero)DwmUnregisterThumbnail(thumb);thumb=IntPtr.Zero;}
    }
    readonly List<Tile> tiles=new List<Tile>();
    readonly Stopwatch watch=new Stopwatch();
    readonly System.Windows.Forms.Timer animation=new System.Windows.Forms.Timer{Interval=8};
    readonly System.Windows.Forms.Timer maintenance=new System.Windows.Forms.Timer{Interval=600};
    int minPreview=360,scrollY,scrollLimit,scrollGoal,scrollStart;
    bool scrolling;
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);
    int ScaledMinimum(){
        try{return (int)Math.Round(minPreview*Math.Max(96u,GetDpiForWindow(Handle))/96.0);}
        catch(EntryPointNotFoundException){using(var g=CreateGraphics())return (int)Math.Round(minPreview*g.DpiX/96.0);}
    }
    int index,first,end,pad,margin,ms;
    IntPtr previous;
    Point last;
    bool leaving;
    public Overview(){
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;
        StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;
        BackColor=Color.FromArgb(27,23,35);DoubleBuffered=true;
        wallpaperDelay.Tick+=delegate{wallpaperDelay.Stop();LoadWalls(retryLoad);};
        releaseScene.Tick+=delegate{releaseScene.Stop();if(!Visible)DropScene();};
        checkClose.Tick+=delegate{CheckClosed();};
        animation.Tick+=delegate{Frame();};hoverTimer.Tick+=delegate{HoverFrame(hoverClock.Elapsed.TotalMilliseconds);};
        maintenance.Tick+=delegate{
            if(!Visible||TrayHasFocus())return;
            if(GetForegroundWindow()!=Handle){Dismiss(IntPtr.Zero);return;}
            bool removed=false;for(int i=tiles.Count-1;i>=0;i--){
                if(IsWindow(tiles[i].hwnd)&&IsWindowVisible(tiles[i].hwnd))continue;
                tiles[i].Release();tiles.RemoveAt(i);
                if(i<index)index--;removed=true;
            } if(removed)Rearrange();
        };
        ReadDock();remember=Preferences.Read("RememberLayout",1,1)!=0;minPreview=Math.Max(240,Preferences.Read("MinPreviewWidth",360,600));frost=Preferences.Read("Frost26",DefaultFrost,100);shadePercent=Preferences.Read("Shade26",DefaultShade,100);
        moveMs=Preferences.Read("Reflow29",200,3000);ms=Preferences.Read("Motion21",240,3000);exitMs=Preferences.Read("Exit25",220,3000);delay=Preferences.Read("Delay22",0,3000);
        delayTimer.Tick+=delegate{delayTimer.Stop();if(GetForegroundWindow()==requestedFrom)Toggle();};
    }
    protected override CreateParams CreateParams {
        get {var p=base.CreateParams;p.ExStyle|=0x80;return p;}
    }
    readonly System.Windows.Forms.Timer delayTimer=new System.Windows.Forms.Timer();
    int delay;
    bool selected;
    IntPtr requestedFrom;

    public void Request(){
        
        if(delayTimer.Enabled){delayTimer.Stop();return;}
        if(Visible||delay==0){Toggle();return;}
        requestedFrom=GetForegroundWindow();delayTimer.Interval=delay;delayTimer.Start();
    }
    const int DefaultFrost=40,DefaultShade=41;
    int frost,shadePercent;
    public void Toggle(){
        if(DockClicking){Dismiss(IntPtr.Zero);return;}
        if(exiting||(Visible&&entering&&exitMs>0)){
            // Timestamp the direction change at the currently displayed frame.
            tickTime=watch.Elapsed.TotalMilliseconds;
            reverse=!reverse;
            if(entering){HideBadge();StopChecking();selected=false;}
            return;
        }
        if(Visible){ReturnTo(previous);return;}
        previous=GetForegroundWindow();last=Cursor.Position;
        releaseScene.Stop();Bounds=Screen.FromPoint(last).Bounds;
        if(scene!=null && sceneBounds!=Bounds)DropScene();
        int u=Math.Max(10,Math.Min(26,Math.Min(Width/85,Height/50)));
        pad=Math.Max(7,u*2/3);margin=Math.Max(pad*2,Width/22);
        tiles.Clear();Collect();RefreshDock();
        foreach(Tile tile in tiles)tile.center=DesktopCenter(tile);
        PrepareEntry();
        tiles.Sort(delegate(Tile a,Tile b){return CompareDesktop(a.center,a.hwnd,b.center,b.hwnd);});
        index=0;selected=false;
        LayoutPage(true);
        Show();Activate();SetForegroundWindow(Handle);maintenance.Start();DockFrame();Update();StartMotion();
    }
    void Dismiss(IntPtr target){
        if(leaving||!Visible)return;
        leaving=true;ClearDock();ClearHover();HideBadge();StopChecking();exiting=false;destination=IntPtr.Zero;EndMotion();maintenance.Stop();
        if(target!=IntPtr.Zero&&IsWindow(target)){
            if(IsIconic(target))ShowWindowAsync(target,9);
            SetForegroundWindow(target);
        }
        Hide();foreach(Tile t in tiles)t.Release();tiles.Clear();entryWindow=entryBackground=null;first=end=0;
        if(scene!=null)releaseScene.Start();
        leaving=false;
    }
#if GLANCE_TEST
    internal bool KeepOpenForTest;
#endif
    protected override void OnDeactivate(EventArgs e){
        base.OnDeactivate(e);
#if GLANCE_TEST
        if(KeepOpenForTest)return;
#endif
        if(Visible&&!leaving&&!DockClicking&&!TrayHasFocus())Dismiss(IntPtr.Zero);
    }
    protected override void OnFormClosing(FormClosingEventArgs e){
        if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;ReturnTo(previous);return;}
        base.OnFormClosing(e);
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==KeyboardHook.RequestMessage){
            if(!Disposing&&!IsDisposed&&!leaving)Request();
            return;
        }
        base.WndProc(ref m);
        if(IsDisposed||!IsHandleCreated)return;
        if(taskbarCreated!=0&&m.Msg==taskbarCreated){
            trayLayout=null;
            BeginInvoke(new Action(()=>{StopTrayTracking();UpdateTrayTracking();}));
        }else if(m.Msg==0x7e){
            if(Visible)Dismiss(IntPtr.Zero);
            DropScene();foreach(var b in walls.Values)b.Dispose();walls.Clear();Warm();
        }else if(m.Msg==0x031A||m.Msg==0x15||(m.Msg==0x1A&&(m.WParam==IntPtr.Zero||m.WParam.ToInt64()==20)))QueueRefresh();
    }
    protected override void Dispose(bool disposing){
        if(disposing){StopTrayTracking();ClearDock();foreach(var img in icons.Values)img.Dispose();hoverTimer.Dispose();StopWatching();wallpaperDelay.Dispose();checkClose.Dispose();if(badge!=null)badge.Dispose();if(preferences!=null)preferences.Dispose();generation++;EndMotion();DropScene();delayTimer.Dispose();releaseScene.Dispose();foreach(var b in walls.Values)b.Dispose();walls.Clear();animation.Dispose();maintenance.Dispose();foreach(Tile t in tiles)t.Release();}
        base.Dispose(disposing);
    }
}



