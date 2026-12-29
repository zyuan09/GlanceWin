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
        // Resolve the two desktop anchors before spatial sorting. Register after layout.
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
    }
    bool moving;
    int moveMs;
    void Rearrange(){
        StopGroupTimer();RestoreCatalog();last=Cursor.Position;
        RefreshDock();DockFrame();
        if(tiles.Count==0&&strip==null){ForgetSlots();Dismiss(IntPtr.Zero);return;}
        index=Math.Max(0,Math.Min(index,tiles.Count-1));
        selected=false;
        ArrangePage(false,true);
    }
    double moveGlass;
    void BeginMove(){
        if(arrangingCards){foreach(var t in tiles)if(t.Ready)PresentPreview(t,t.preview,255);return;}
        moveGlass=reveal;
        bool changed=false;
        for(int i=first;i<end;i++){
            Tile t=tiles[i];
            if(!t.Ready)continue;
            if(t.current.IsEmpty){
                t.current=t.preview;
                t.current.Inflate(-t.preview.Width/18,-t.preview.Height/18);
                t.alpha=0;
            }
            t.from=t.current;t.startAlpha=t.alpha;
            changed|=t.from!=t.preview||t.alpha!=255;
        }
        if(!changed||moveMs==0){reveal=1;DockFrame();UpdateTiles(1);if(moveGlass<1)Invalidate();return;}
        moving=true;progress=1;
        if(!precision)precision=timeBeginPeriod(1)==0;
        watch.Restart();animation.Start();
        MoveFrame();
    }
    void MoveFrame(){
        if(cardMotion!=null){CardFrame();return;}
        double x=Math.Min(1,watch.Elapsed.TotalMilliseconds/Math.Max(moveMs,1));
        double f=Ease(x);
        if(moveGlass<1){reveal=moveGlass+(1-moveGlass)*f;RefreshFrame(x>=1);}
        for(int i=first;i<end;i++){
            var t=tiles[i];if(!t.Ready)continue;
            Rectangle b=Interpolate(t.from,t.preview,f);
            byte a=(byte)Math.Round(t.startAlpha+(255-t.startAlpha)*f);
            if(t.current==b&&t.alpha==a&&t.submitted)continue;
            PresentPreview(t,b,a);
        }
        if(x>=1){
            EndMotion();last=Cursor.Position;if(allTiles.Count>0)Invalidate();
            if(selected)InvalidateBorder(Drawn(tiles[index]));
        }
    }

    void ScrollTo(int y){
        if(exiting||scrollLimit==0)return;
        int goal=Math.Max(0,Math.Min(scrollLimit,y));
        if(goal==scrollGoal)return;
        if(moving||entering||reveal<1){EndMotion();reveal=1;DockFrame();UpdateTiles(1);Invalidate();}
        if(selected)InvalidateBorder(Drawn(tiles[index]));ClearHover();HideBadge();scrollStart=scrollY;scrollGoal=goal;scrolling=true;
        if(!precision)precision=timeBeginPeriod(1)==0;
        watch.Restart();animation.Start();
    }
    void ScrollFrame(){
        double x=Math.Min(1,watch.Elapsed.TotalMilliseconds/185.0);
        int y=scrollStart+(int)Math.Round((scrollGoal-scrollStart)*(1-Math.Pow(1-x,3)));
        if(y!=scrollY){
            if(allTiles.Count>0){cluster.Offset(0,scrollY-y);Invalidate();}
            scrollY=y;
            foreach(Tile t in tiles){
                if(t.thumb==IntPtr.Zero&&t.cell.IntersectsWith(ClientRectangle))Invalidate(t.cell);
                PositionTile(t);
                if(t.thumb==IntPtr.Zero&&t.cell.IntersectsWith(ClientRectangle))Invalidate(t.cell);
            }
            UpdateTiles(1);
        }
        if(x>=1){
            EndMotion();last=Cursor.Position;if(allTiles.Count>0)Invalidate();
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
    void EndMotion(){FinishCards();ResetPlayback();entering=false;scrolling=false;moving=false;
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
        DockFrame();int blend=(int)(255*reveal);
        if(finish||lastBlend!=blend){
            if(!BlendWallpaper(blend)||finish)Invalidate();
            else if(edgeBar!=null)Invalidate(edgeBar.bounds);
            lastBlend=blend;
        }
    }
    void Frame(){
        if(exiting){ExitFrame();return;}if(scrolling){ScrollFrame();return;}if(moving){MoveFrame();return;}
        double span=EntrySpan();
        double elapsed=Advance(watch.Elapsed.TotalMilliseconds,Math.Max(1,ms));
        playhead=Math.Max(0,Math.Min(span*ms,elapsed));
        if(reverse&&elapsed<=0&&rate<=0){Dismiss(previous);return;}
        EntryTick(playhead/Math.Max(1,ms));
    }
    double EntrySpan(){return entryWindow!=null&&entryWindow.Ready&&tiles.Count>1?1.2:1;}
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
            Tile t=tiles[i];if(!t.Ready)continue;
            if(time>=1&&lead>=span&&!reverse&&t.enteringOffscreen){
                t.enteringOffscreen=false;ReleasePreview(t);continue;
            }
            if(t!=entryWindow)EntryFrame(t,time);
        }
        if(entryWindow!=null&&entryWindow.Ready)EntryFrame(entryWindow,lead,span);
    }
    // Cancellation follows the same curve back from the actual on-screen rectangle.
    Rectangle EntryPose(Tile t,Rectangle preview,byte opacity,double time,double span,out byte alpha){
        double fade=t.local?1:Ease(Math.Max(0,(time/span-.18)/.82));
        alpha=(byte)Math.Round(opacity*fade);
        return time>=span?preview:t.local?Anchored(t.origin,preview,anchor,time,t==entryWindow,span):
            Interpolate(t.origin,preview,fade);
    }
    void EntryFrame(Tile t,double time,double span=1){
        byte alpha;
        Rectangle b=EntryPose(t,t.preview,255,time,span,out alpha);
        if(time>0&&t.current==b&&t.alpha==alpha&&t.submitted)return;
        PresentPreview(t,b,alpha);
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
    enum ExitKind { Select, Cancel, Dock }
    ExitKind exitKind;
    Rectangle targetBounds;
    bool targetLocal;
    // Background windows keep their centres and disappear early. Dock launches
    // have no target in the grid, so all previews fade without changing size.
    internal static Rectangle BackgroundExit(Rectangle start,byte alpha,double x,int duration,bool dock,out byte opacity){
        double phase=dock?x:Math.Min(1,x*duration/Math.Max(.45,Math.Min(120,duration*.45)));
        double fade=phase*phase*(3-2*phase);
        opacity=(byte)Math.Round(alpha*(1-fade));
        if(dock)return start;
        int dx=(int)Math.Round(start.Width*.025*fade);
        int dy=(int)Math.Round(start.Height*.025*fade);
        return Rectangle.Inflate(start,-dx,-dy);
    }
    void CancelOverview(){ReturnTo(previous,ExitKind.Cancel);}
    void ReturnTo(IntPtr target,ExitKind kind=ExitKind.Select){
        if(!Visible||leaving)return;
        if(cardMotion!=null){
            foreach(var m in cardMotion){
                if(tiles.Contains(m.tile)){m.tile.current=m.tile.visual;m.tile.alpha=m.tile.visualAlpha;}
                else m.tile.ReleaseThumb();
            }
            cardMotion=null;
        }
        if(expanded!=null)foreach(var t in allTiles)if(!InExpandedGroup(t))t.ReleaseThumb();
        if(edgeBar!=null)edgeBar.HidePanel();
        StopSwitch();StopGroupTimer();searchBox.Visible=false;
        foreach(var tile in tiles)tile.match=true;
        foreach(var head in tiles)if(head.group!=null)for(int i=1;i<head.group.Count;i++)head.group[i].ReleaseThumb();
        if(exiting){
            if(target==destination&&kind==exitKind){reverse=false;return;}
            ResetHandoff(true);exiting=false;
        }
        if(kind==ExitKind.Cancel&&entering&&exitMs>0){tickTime=watch.Elapsed.TotalMilliseconds;reverse=true;return;}
        if(exitMs==0||(end==first&&!DockClicking)){Dismiss(target);return;}
        ClearHover();entering=false;scrolling=false;moving=false;HideBadge();StopChecking();destination=target;
        exitKind=kind;exiting=true;selected=false;maintenance.Stop();
        ResetPlayback();initialGlass=reveal;
        exitSpan=DockClicking?Math.Min(220,exitMs):Math.Max(1,(int)Math.Round(exitMs*(.4+.6*progress)));
        for(int i=first;i<end;i++){
            Tile t=tiles[i];
            t.from=t.group!=null&&!t.visual.IsEmpty?t.visual:t.current;t.startAlpha=t.alpha;
            if(!t.Ready)continue;
            if(kind==ExitKind.Cancel){
                if(t.origin.IsEmpty)SetOrigin(t);
                else if(!t.local)PreviewOrigin(t);
            }
            if(kind!=ExitKind.Select||t.hwnd!=target)continue;
            // Keep the entry trajectory intact if this exit is reversed.
            var origin=t.origin;bool local=t.local;
            SetReturnPosition(t);targetBounds=t.origin;targetLocal=t.local;
            t.origin=origin;t.local=local;
            PlanHandoff(t);
            // The last registered DWM thumbnail stays above the fading previews.
            if(t.thumb!=IntPtr.Zero&&end>1){
                IntPtr front;
                if(DwmRegisterThumbnail(Handle,t.hwnd,out front)==0){
                    var p=new Props{flags=13,dest=new Rect(t.from),opacity=t.startAlpha,visible=1};
                    if(DwmUpdateThumbnailProperties(front,ref p)==0){t.ReleaseThumb();t.thumb=front;t.layer=++lastLayer;}
                    else DwmUnregisterThumbnail(front);
                }
            }
        }
        if(!precision)precision=timeBeginPeriod(1)==0;
        Invalidate();watch.Restart();animation.Start();
    }
    void ExitFrame(){
        if(DockClicking&&strip.Pending&&!reverse&&playhead>=exitSpan*.29){
            tickTime=watch.Elapsed.TotalMilliseconds;
            return;
        }
        double elapsed=Advance(watch.Elapsed.TotalMilliseconds,exitSpan);
        playhead=Math.Max(0,Math.Min(exitSpan,elapsed));
        // Keep the action reversible while waiting for the tray or hidden window.
        if(DockClicking&&strip.Pending&&!reverse)playhead=Math.Min(playhead,exitSpan*.29);
        double x=playhead/exitSpan;
        if(DockClicking)strip.SetClickTime(x);
        bool aligned=AdvanceHandoff(x);
        if(!exiting)return;
        double f=Ease(handoff==null?x:Math.Min(1,x/AlignedAt));
        double span=EntrySpan(),remaining=(1-x)*span;
        double glass=exitKind==ExitKind.Cancel?Math.Min(1,remaining):1-x;
        reveal=initialGlass*glass*glass*(3-2*glass);
        for(int i=end-1;i>=first;i--){
            var t=tiles[i];if(!t.Ready)continue;
            Rectangle b;byte nextAlpha;
            if(exitKind==ExitKind.Cancel){
                double length=t==entryWindow?span:1;
                b=EntryPose(t,t.from,t.startAlpha,Math.Min(length,remaining),length,out nextAlpha);
            }else if(exitKind==ExitKind.Select&&t.hwnd==destination){
                b=Interpolate(t.from,targetBounds,f);
                nextAlpha=(byte)Math.Round(t.startAlpha*(1-f)+(targetLocal?255:0)*f);
            }else{
                b=BackgroundExit(t.from,t.startAlpha,x,exitSpan,exitKind==ExitKind.Dock,out nextAlpha);
            }
            if(t.current==b&&t.alpha==nextAlpha)continue;
            PresentPreview(t,b,nextAlpha);
        }
        RefreshFrame(x>=1);
        if(handoff!=null){
            double cover=aligned?DesktopCover(x):1;
            if(Opacity!=cover)Opacity=cover;
        }

        if(reverse&&x<=0&&rate<=0){
            if(DockClicking)strip.RestoreClick();
            ResetHandoff(true);
            exiting=false;destination=IntPtr.Zero;EndMotion();maintenance.Start();
            last=Cursor.Position;progress=1;Invalidate();
            foreach(Tile t in tiles)if(t.enteringOffscreen){t.enteringOffscreen=false;PositionTile(t);}
            if(Searching)SearchWindows();else BeginMove();return;
        }
        if(!reverse&&x>=1){Update();Dismiss(aligned?IntPtr.Zero:destination);}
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
