using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class Overview {
    static Point DesktopCenter(Tile t){
        Rect r;
        if(!t.minimized && GetWindowRect(t.hwnd,out r)){t.desktop=Rectangle.FromLTRB(r.l,r.t,r.r,r.b);
            return new Point(r.l+(r.r-r.l)/2,r.t+(r.b-r.t)/2);}
        var placement=new Placement{length=Marshal.SizeOf(typeof(Placement))};
        var screen=Screen.FromHandle(t.hwnd);
        var area=screen.WorkingArea;
        if(GetWindowPlacement(t.hwnd,ref placement)&&(placement.flags&2)==0){
            r=placement.normal;
            return new Point(r.l+(r.r-r.l)/2+area.Left-screen.Bounds.Left,
                             r.t+(r.b-r.t)/2+area.Top-screen.Bounds.Top);
        }
        return new Point(area.Left+area.Width/2,area.Top+area.Height/2);
    }
    internal static int CompareDesktop(Point a,IntPtr ah,Point b,IntPtr bh){
        int x=a.X.CompareTo(b.X);
        if(x!=0)return x;
        int y=a.Y.CompareTo(b.Y);
        return y!=0?y:ah.ToInt64().CompareTo(bh.ToInt64());
    }
    void Collect(){CollectInto(tiles);}
    void CollectInto(List<Tile> result){
        IntPtr self=Handle,shell=GetShellWindow();
        var text=new StringBuilder(512);
        var paths=new Dictionary<uint,string>();
        EnumWindows(delegate(IntPtr h,IntPtr state){
            if(h==self||h==shell||!IsWindowVisible(h))return true;
            int ex=GetWindowLong(h,-20),cloaked;
            if((ex&0x08000000)!=0)return true;
            if((ex&0x40000)==0 && ((ex&0x80)!=0 || IsWindowVisible(GetWindow(h,4))))return true;
            if(DwmGetWindowAttribute(h,14,out cloaked,4)==0&&cloaked!=0)return true;
            GetClassName(h,text,text.Capacity);
            string cls=text.ToString();
            if(cls=="Progman"||cls=="WorkerW"||cls=="Shell_TrayWnd"||cls=="Shell_SecondaryTrayWnd"||cls=="Windows.UI.Core.CoreWindow"||cls=="MultitaskingViewFrame")return true;
            if(GetWindowText(h,text,text.Capacity)==0)return true;
            int length=text.Length;while(length>0&&Char.IsWhiteSpace(text[length-1]))length--;
            uint pid;GetWindowThreadProcessId(h,out pid);if(length==0)return true;
            string path=null,caption=text.ToString();
            if((result==tiles||rules.Count!=0)&&!paths.TryGetValue(pid,out path))paths[pid]=path=DisplayPath((int)pid);
            var policy=MatchRules(path,caption);
            if((policy&Rule.Hide)==0)result.Add(new Tile{hwnd=h,pid=pid,minimized=IsIconic(h),rank=result.Count,
                caption=caption,path=path,policy=policy,fallback=(policy&Rule.Icon)!=0});
            return true;
        },IntPtr.Zero);
    }
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out Rect rectangle);
    void SetOrigin(Tile tile){
        Rect r;
        if(!tile.minimized&&GetWindowRect(tile.hwnd,out r)){
            var bounds=Rectangle.FromLTRB(r.l,r.t,r.r,r.b);
            if(bounds.IntersectsWith(Bounds)&&bounds.Width>0&&bounds.Height>0){
                bounds.Offset(-Left,-Top);tile.origin=bounds;tile.local=true;return;
            }
        }
        PreviewOrigin(tile);
    }
    internal static bool Covered(Rectangle front,Rectangle behind,Rectangle screen){
        Rectangle visible=Rectangle.Intersect(behind,screen);
        Rectangle overlap=Rectangle.Intersect(front,visible);
        return visible.Width>0&&visible.Height>0&&
            (double)overlap.Width*overlap.Height>=.85*visible.Width*visible.Height;
    }
    void PreviewOrigin(Tile tile){
        tile.local=false;
        var b=tile.preview;
        b.Inflate(-b.Width/9,-b.Height/9);b.Offset(0,Math.Min(72,Height/13));tile.origin=b;
    }
}
