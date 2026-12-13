using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class Overview {
    Tile entryWindow;
    Tile entryBackground;
    PointF anchor;
    // A common transform preserves the desktop geometry before the previews separate.
    internal static Rectangle Anchored(Rectangle source,Rectangle target,PointF pivot,double time,bool active,double span=1){
        if(time<=0)return source;
        if(time>=span)return target;
        double zoom=.17*Ease(Math.Min(1,time/.52));
        double delay=active?.08:.18;
        double phase=Math.Max(0,(time-delay)/(span-delay));
        // Shared zoom starts immediately. A softer final approach keeps the lead window moving.
        double travel=active?phase*phase*(3-2*phase):Ease(phase);
        double remaining=1-travel;
        double scale=(1-zoom)*remaining;
        return new Rectangle(
            (int)Math.Round(source.X*scale+pivot.X*zoom*remaining+target.X*travel),
            (int)Math.Round(source.Y*scale+pivot.Y*zoom*remaining+target.Y*travel),
            Math.Max(1,(int)Math.Round(source.Width*scale+target.Width*travel)),
            Math.Max(1,(int)Math.Round(source.Height*scale+target.Height*travel)));
    }
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,uint flags);
    void PrepareEntry(){
        // Register back to front before spatial sorting. The active app is drawn last.
        entryWindow=tiles.Find(delegate(Tile t){return t.hwnd==previous;});
        if(entryWindow==null&&previous!=IntPtr.Zero){
            IntPtr owner=GetAncestor(previous,3);
            entryWindow=tiles.Find(delegate(Tile t){return t.hwnd==owner;});
        }
        entryBackground=null;
        if(entryWindow!=null&&ms>0){
            foreach(Tile t in tiles){
                if(t==entryWindow||t.desktop.IsEmpty)continue;
                if(Covered(t.desktop,entryWindow.desktop,Bounds)&&!Covered(entryWindow.desktop,t.desktop,Bounds)){
                    entryBackground=t;break;
                }
            }
        }
        for(int i=tiles.Count-1;i>=0;i--){
            Tile t=tiles[i];
            if(t!=entryWindow)DwmRegisterThumbnail(Handle,t.hwnd,out t.thumb);
        }
        if(entryWindow!=null)DwmRegisterThumbnail(Handle,entryWindow.hwnd,out entryWindow.thumb);
    }
    internal static int EntryOffset(Rectangle focus,int height,int limit){
        if(focus.IsEmpty)return 0;
        return Math.Max(0,Math.Min(limit,focus.Top+(focus.Height-height)/2));
    }
    bool moving;
    int moveMs;
    void Rearrange(){
        if(tiles.Count==0){ForgetSlots();Dismiss(IntPtr.Zero);return;}
        index=Math.Max(0,Math.Min(index,tiles.Count-1));
        selected=false;
        ArrangePage(false,true);
    }
    double moveGlass;
    void BeginMove(){
        moveGlass=reveal;
        bool changed=false;
        for(int i=first;i<end;i++){
            Tile t=tiles[i];
            if(t.thumb==IntPtr.Zero)continue;
            if(t.current.IsEmpty){
                t.current=t.preview;
                t.current.Inflate(-t.preview.Width/18,-t.preview.Height/18);
                t.alpha=0;
            }
            t.from=t.current;t.startAlpha=t.alpha;
            changed|=t.from!=t.preview||t.alpha!=255;
        }
        if(!changed||moveMs==0){reveal=1;UpdateTiles(1);if(moveGlass<1)Invalidate();return;}
        moving=true;progress=1;
        if(!precision)precision=timeBeginPeriod(1)==0;
        watch.Restart();animation.Start();
        MoveFrame();
    }
    void MoveFrame(){
        double x=Math.Min(1,watch.Elapsed.TotalMilliseconds/Math.Max(moveMs,1));
        double f=Ease(x);
        if(moveGlass<1){reveal=moveGlass+(1-moveGlass)*f;RefreshFrame(x>=1);}
        for(int i=first;i<end;i++){
            var t=tiles[i];if(t.thumb==IntPtr.Zero)continue;
            Rectangle b=Interpolate(t.from,t.preview,f);
            byte a=(byte)Math.Round(t.startAlpha+(255-t.startAlpha)*f);
            if(t.current==b&&t.alpha==a)continue;
            var p=new Props{flags=13,dest=new Rect(b),opacity=a,visible=1};
            t.current=b;t.alpha=a;
            if(DwmUpdateThumbnailProperties(t.thumb,ref p)!=0){t.Release();Invalidate(t.cell);}
        }
        if(x>=1){
            EndMotion();last=Cursor.Position;
            if(selected)InvalidateBorder(Drawn(tiles[index]));
        }
    }

    void ScrollTo(int y){
        if(exiting||scrollLimit==0)return;
        int goal=Math.Max(0,Math.Min(scrollLimit,y));
        if(goal==scrollGoal)return;
        if(moving||entering||reveal<1){EndMotion();reveal=1;UpdateTiles(1);Invalidate();}
        if(selected)InvalidateBorder(Drawn(tiles[index]));ClearHover();HideBadge();scrollStart=scrollY;scrollGoal=goal;scrolling=true;
        if(!precision)precision=timeBeginPeriod(1)==0;
        watch.Restart();animation.Start();
    }
    void ScrollFrame(){
        double x=Math.Min(1,watch.Elapsed.TotalMilliseconds/185.0);
        int y=scrollStart+(int)Math.Round((scrollGoal-scrollStart)*(1-Math.Pow(1-x,3)));
        if(y!=scrollY){
            scrollY=y;
            foreach(Tile t in tiles){
                if(t.thumb==IntPtr.Zero&&t.cell.IntersectsWith(ClientRectangle))Invalidate(t.cell);
                PositionTile(t);
                if(t.thumb==IntPtr.Zero&&t.cell.IntersectsWith(ClientRectangle))Invalidate(t.cell);
            }
            UpdateTiles(1);
        }
        if(x>=1){
            EndMotion();last=Cursor.Position;
            if(selected)InvalidateBorder(Drawn(tiles[index]));
        }
    }
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
    bool precision;
    bool reverse;
    double playhead,tickTime,rate;
    void ResetPlayback(){
        reverse=false;playhead=tickTime=0;rate=1;
    }
    // Integrate a short velocity ramp on direction changes, even on slow frames.
    double Advance(double now,double duration){
        double dt=Math.Max(0,now-tickTime);tickTime=now;
        double goal=reverse?-1:1;
        double ramp=Math.Min(dt,Math.Abs(goal-rate)*Math.Min(18,duration*.1));
        double next=ramp==0?goal:rate+Math.Sign(goal-rate)*ramp/Math.Min(18,duration*.1);
        if(dt==0)return playhead;
        playhead+=ramp*(rate+next)*.5+(dt-ramp)*goal;
        rate=next;
        return playhead;
    }
    bool entering;
    void EndMotion(){ResetPlayback();entering=false;scrolling=false;moving=false;
        animation.Stop();watch.Stop();
        if(precision){timeEndPeriod(1);precision=false;}
    }
    void StartMotion(){
        if(!Visible || reveal>=1)return;
        if(!precision)precision=timeBeginPeriod(1)==0;
        watch.Restart();animation.Start();
    }
    int lastBlend=-1;
    void RefreshFrame(bool finish){
        int blend=(int)(255*reveal);
        if(finish || lastBlend!=blend){Invalidate();lastBlend=blend;}
    }
    void Frame(){
        if(exiting){ExitFrame();return;}if(scrolling){ScrollFrame();return;}if(moving){MoveFrame();return;}
        double span=EntrySpan();
        double elapsed=Advance(watch.Elapsed.TotalMilliseconds,Math.Max(1,ms));
        playhead=Math.Max(0,Math.Min(span*ms,elapsed));
        if(reverse&&elapsed<=0&&rate<=0){Dismiss(previous);return;}
        EntryTick(playhead/Math.Max(1,ms));
    }
    double EntrySpan(){return entryWindow!=null&&entryWindow.thumb!=IntPtr.Zero&&tiles.Count>1?1.2:1;}
    void EntryTick(double elapsed){
        double span=EntrySpan();
        double x=Math.Min(1,elapsed);
        reveal=x*x*(3-2*x);
        UpdateTiles(x,Math.Min(span,elapsed),span);
        RefreshFrame(elapsed>=span);
        if(!reverse&&elapsed>=span){last=Cursor.Position;EndMotion();}
    }
    void UpdateTiles(double time,double lead=-1,double span=1){
        if(lead<0)lead=time;
        progress=Ease(lead/span);
        for(int i=end-1;i>=first;i--){
            Tile t=tiles[i];if(t.thumb==IntPtr.Zero)continue;
            if(t==entryWindow)continue;
            if(time>=1&&lead>=span&&!reverse&&t.enteringOffscreen){
                t.enteringOffscreen=false;t.Release();t.current=Rectangle.Empty;continue;
            }
            EntryFrame(t,time);
        }
        if(entryWindow!=null&&entryWindow.thumb!=IntPtr.Zero)EntryFrame(entryWindow,lead,span);
    }
    void EntryFrame(Tile t,double time,double span=1){
        double fade=t.local?1:Ease(Math.Max(0,(time/span-.18)/.82));
        Rectangle b=time>=span?t.preview:t.local?Anchored(t.origin,t.preview,anchor,time,t==entryWindow,span):
            Interpolate(t.origin,t.preview,fade);
        var p=new Props{flags=13,dest=new Rect(b),opacity=(byte)Math.Round(255*fade),visible=1};
        if(time>0&&t.current==b&&t.alpha==p.opacity)return;
        t.current=b;t.alpha=p.opacity;
        if(DwmUpdateThumbnailProperties(t.thumb,ref p)!=0){t.Release();Invalidate(t.cell);}
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Placement {
        public int length,flags,show;
        public Point min,max;
        public Rect normal;
    }
    [DllImport("user32.dll")]static extern bool GetWindowPlacement(IntPtr hwnd,ref Placement placement);
    int exitMs,exitSpan;
    bool exiting;
    IntPtr destination;
    double initialGlass,progress;
    void SetReturnPosition(Tile t){
        t.minimized=IsIconic(t.hwnd);
        SetOrigin(t);
        if(t.hwnd!=destination||!t.minimized)return;
        var place=new Placement{length=Marshal.SizeOf(typeof(Placement))};
        if(!GetWindowPlacement(t.hwnd,ref place))return;
        var screen=Screen.FromHandle(t.hwnd);
        var r=place.normal;
        var rect=Rectangle.FromLTRB(r.l,r.t,r.r,r.b);
        rect.Offset(screen.WorkingArea.X-screen.Bounds.X,screen.WorkingArea.Y-screen.Bounds.Y);
        if((place.flags&2)!=0)rect=screen.WorkingArea;
        if(rect.Width<=0||rect.Height<=0||!rect.IntersectsWith(Bounds))return;
        rect.Offset(-Left,-Top);t.origin=rect;t.local=true;
    }
    void ReturnTo(IntPtr target){
        if(!Visible||leaving)return;
        if(exiting){
            if(target==destination){reverse=false;return;}
            exiting=false;
        }
        if(entering&&target==previous&&exitMs>0){tickTime=watch.Elapsed.TotalMilliseconds;reverse=true;return;}
        if(exitMs==0||end==first){Dismiss(target);return;}
        ClearHover();entering=false;scrolling=false;moving=false;HideBadge();StopChecking();destination=target;
        exiting=true;selected=false;maintenance.Stop();
        ResetPlayback();initialGlass=reveal;
        exitSpan=Math.Max(1,(int)Math.Round(exitMs*(.4+.6*progress)));
        for(int i=first;i<end;i++){
            Tile t=tiles[i];
            t.from=t.current;t.startAlpha=t.alpha;
            if(t.thumb==IntPtr.Zero)continue;SetReturnPosition(t);
            // Last registered DWM thumbnail stays above the others while they converge.
            if(t.hwnd==target&&t.thumb!=IntPtr.Zero&&end>1){
                IntPtr front;
                if(DwmRegisterThumbnail(Handle,t.hwnd,out front)==0){
                    var p=new Props{flags=13,dest=new Rect(t.from),opacity=t.startAlpha,visible=1};
                    if(DwmUpdateThumbnailProperties(front,ref p)==0){t.Release();t.thumb=front;}
                    else DwmUnregisterThumbnail(front);
                }
            }
        }
        if(!precision)precision=timeBeginPeriod(1)==0;
        Invalidate();watch.Restart();animation.Start();
    }
    void ExitFrame(){
        double elapsed=Advance(watch.Elapsed.TotalMilliseconds,exitSpan);
        playhead=Math.Max(0,Math.Min(exitSpan,elapsed));
        double x=playhead/exitSpan;
        double f=Ease(x);
        reveal=initialGlass*(1-x*x*(3-2*x));
        for(int i=end-1;i>=first;i--){
            var t=tiles[i];if(t.thumb==IntPtr.Zero)continue;
            bool front=t.hwnd==destination;
            double move=front?f:x*x*(3-2*x);
            var b=Interpolate(t.from,t.origin,move);
            double a=t.local?t.startAlpha+(255-t.startAlpha)*f:t.startAlpha*(1-f);
            if(!front&&t.local)a*=1-.4*Math.Sin(x*Math.PI);
            byte nextAlpha=(byte)Math.Max(0,Math.Min(255,a));
            if(t.current==b&&t.alpha==nextAlpha)continue;
            t.current=b;t.alpha=nextAlpha;
            var p=new Props{flags=13,dest=new Rect(b),opacity=t.alpha,visible=1};
            if(DwmUpdateThumbnailProperties(t.thumb,ref p)!=0)t.Release();
        }
        RefreshFrame(x>=1);
        if(reverse&&x<=0&&rate<=0){
            exiting=false;destination=IntPtr.Zero;EndMotion();maintenance.Start();
            last=Cursor.Position;progress=1;Invalidate();
            foreach(Tile t in tiles)if(t.enteringOffscreen){t.enteringOffscreen=false;PositionTile(t);}
            BeginMove();return;
        }
        if(!reverse&&x>=1){Update();Dismiss(destination);}
    }

    internal static Rectangle Interpolate(Rectangle a,Rectangle b,double t){
        return new Rectangle((int)Math.Round(a.X+(b.X-a.X)*t),(int)Math.Round(a.Y+(b.Y-a.Y)*t),
            (int)Math.Round(a.Width+(b.Width-a.Width)*t),(int)Math.Round(a.Height+(b.Height-a.Height)*t));
    }
    internal static double Ease(double t){
        double v=1-t;
        return 1-v*v*v*(1+3*t);
    }

}
