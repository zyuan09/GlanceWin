using System;
using System.Drawing;
using System.Runtime.InteropServices;

internal sealed partial class Overview {
    // Only transition into a window on the covered monitor. The overview stays
    // topmost and opaque while the target is being restored underneath it.
    Tile handoff;
    bool requestedFocus,restoredForExit;
    const double AlignedAt=.72;
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")]
    static extern int ReadFrameBounds(IntPtr window,int attribute,out Rect frame,int bytes);

    bool SameTarget(Tile t){
        uint pid;
        return t!=null&&IsWindowVisible(t.hwnd)&&GetWindowThreadProcessId(t.hwnd,out pid)!=0&&pid==t.pid;
    }
    internal static double DesktopCover(double x){
        double u=Math.Max(0,Math.Min(1,(x-AlignedAt)/(1-AlignedAt)));
        return 1-u*u*(3-2*u);
    }
    void PlanHandoff(Tile t){
        if(!targetLocal||exitSpan<80||!SameTarget(t)||!IsWindowEnabled(t.hwnd)||
           (GetWindowLong(t.hwnd,-20)&8)!=0)return;
        handoff=t;
    }
    bool MeasureTarget(Tile t){
        Rect raw;
        if(IsIconic(t.hwnd)||!GetWindowRect(t.hwnd,out raw))return false;
        var bounds=Rectangle.FromLTRB(raw.l,raw.t,raw.r,raw.b);
        // DWM can omit the invisible resize margins. Use the frame matching
        // the actual thumbnail dimensions instead of assuming a border width.
        Rect frame;Size source;
        if(t.thumb!=IntPtr.Zero&&DwmQueryThumbnailSourceSize(t.thumb,out source)==0&&
           source!=bounds.Size&&ReadFrameBounds(t.hwnd,9,out frame,16)==0){
            var visible=Rectangle.FromLTRB(frame.l,frame.t,frame.r,frame.b);
            if(source==visible.Size)bounds=visible;
        }
        if(bounds.Width<=0||bounds.Height<=0||!bounds.IntersectsWith(Bounds))return false;
        bounds.Offset(-Left,-Top);targetBounds=bounds;
        return true;
    }
    bool AdvanceHandoff(double x){
        if(handoff==null)return false;
        if(!SameTarget(handoff)){Dismiss(IntPtr.Zero);return false;}
        var h=handoff.hwnd;
        double prepareAt=handoff.minimized ? .05 : .45;
        if(!requestedFocus&&!reverse&&x>=prepareAt){
            requestedFocus=true;
            if(IsIconic(h))restoredForExit=ShowWindowAsync(h,9);
            if(GetForegroundWindow()==Handle)SetForegroundWindow(h);
        }
        if(!requestedFocus)return false;
        var fg=GetForegroundWindow();
        if(fg!=IntPtr.Zero&&fg!=Handle&&fg!=h){
            // A different application has taken focus; don't steal it back.
            Dismiss(IntPtr.Zero);return false;
        }
        return fg==h&&MeasureTarget(handoff);
    }
    void ResetHandoff(bool undo){
        var t=handoff;
        bool minimize=restoredForExit;
        handoff=null;requestedFocus=restoredForExit=false;
        if(Opacity<1)Opacity=1;
        if(!undo||!SameTarget(t))return;
        if(GetForegroundWindow()==t.hwnd)SetForegroundWindow(Handle);
        if(minimize)ShowWindowAsync(t.hwnd,7);
    }
}
