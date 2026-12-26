#if PERF_TEST
using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Linq;

internal sealed partial class Overview {
    internal void MeasureSceneReuse(){
        if(LowMemory()){Console.WriteLine("Skipping retained scene under memory pressure");return;}
        var h=Handle;
        var area=SceneMonitor();
        var wall=new Surface(area.Size);walls[area]=wall;
        using(var g=wall.GraphicsForDrawing())g.Clear(Color.CadetBlue);
        wall.PrepareGlass(area.Size);
        WarmScene(area,wall,BuildScene(wall,area.Size,frost,shadePercent));
        var saved=scene;var layer=composition;
        if(saved==null||layer==null)throw new Exception("background prewarm");
        Bounds=area;
        using(var target=new Surface(area.Size))
        using(var g=target.GraphicsForDrawing())
        using(var args=new PaintEventArgs(g,ClientRectangle)){
            reveal=1;OnPaint(args);ParkScene();
            HandoffTest.Pump(8300);
            reveal=0;var sw=Stopwatch.StartNew();
            OnPaint(args);sw.Stop();
            if(saved!=scene||layer!=composition)throw new Exception("lost parked scene");
            Console.WriteLine("Background after 8.3s: {0:F3} ms, DComp and scene reused",sw.Elapsed.TotalMilliseconds);
            BackgroundChanged();
            if(scene!=null||composition!=null)throw new Exception("stale background");
            HandoffTest.Pump(500);
            if(scene==null||scene==saved)throw new Exception("background refresh");
        }
    }
    internal void CheckLazyCards(List<Form> windows){
        Bounds=new Rectangle(0,0,1920,1080);pad=13;minPreview=480;ms=240;groupStyle=0;
        uint pid=(uint)Process.GetCurrentProcess().Id;
        foreach(var w in windows)tiles.Add(new Tile{hwnd=w.Handle,pid=pid,rank=tiles.Count,center=new Point(960,540)});
        previous=tiles.Last().hwnd;
        int start=registrations;
        PrepareEntry();
        if(registrations!=start)throw new Exception("eager thumbnails");
        LayoutPage(true);
        int live=tiles.Count(t=>t.onscreen);
        if(live>=tiles.Count||registrations-start!=live+1||!entryWindow.enteringOffscreen||
           entryWindow.layer!=lastLayer)throw new Exception("offscreen entry order");
        UpdateTiles(1);EndMotion();
        if(entryWindow.thumb!=IntPtr.Zero)throw new Exception("offscreen anchor leaked");
        scrollY=scrollLimit;foreach(var t in tiles)PositionTile(t);UpdateTiles(1);
        if(entryWindow.thumb==IntPtr.Zero||tiles.Any(t=>t.onscreen!=(t.thumb!=IntPtr.Zero)))throw new Exception("scroll visibility");
        Console.WriteLine("Lazy registration: {0} visible + 1 entry anchor of {1}, scroll passed",live,tiles.Count);
    }
    internal void MeasureCards(List<Form> windows){
        Bounds=new Rectangle(0,0,1920,1080);pad=13;margin=88;minPreview=360;
        groupStyle=1;groupCount=4;ms=moveMs=0;
        var pid=(uint)Process.GetCurrentProcess().Id;
        int i=0;
        foreach(var w in windows){
            tiles.Add(new Tile{hwnd=w.Handle,pid=pid,rank=i,path="app"+(i/4),center=new Point(960,540)});
            i++;
        }
        PrepareEntry();LayoutPage(false);
        if(registrations-releases!=tiles.Count(t=>t.onscreen)*3)throw new Exception("stack depth");
        Console.WriteLine("open: {0} visible, {1}/{2}/{3}",tiles.Count,registrations,releases,updates);
        int submitted=updates;
        foreach(var t in tiles)if(t.Ready)PresentPreview(t,t.current,t.alpha);
        if(updates!=submitted)throw new Exception("duplicate submission");
        var head=tiles.First(t=>t.group!=null&&t.onscreen);
        var neighbor=tiles.First(t=>t!=head&&t.onscreen);
        var untouched=tiles.First(t=>t!=head&&t!=neighbor&&t.onscreen);
        var stable=untouched.thumb;
        ms=240;entryWindow=head;ShowEntryCue();
        if(selected||!cueTimer.Enabled)throw new Exception("entry cue");
        Pick(tiles.IndexOf(head));
        if(cueTimer.Enabled)throw new Exception("cue did not yield to selection");
        Pick(-1);entryWindow=null;ms=0;
        hoverEnabled=true;HoverTo(head);HoverFrame(140);
        int prior=updates;
        HoverTo(neighbor);HoverFrame(140);
        if(updates-prior>6||updates==prior)throw new Exception("hover scope");
        Console.WriteLine("hover between stacks: {0} updates",updates-prior);
        HoverTo(null);HoverFrame(140);
        int start=registrations,endCount=releases,paint=updates;
        var sw=Stopwatch.StartNew();
        for(int j=0;j<20;j++){ChangeGroup(head);ChangeGroup(null);}
        sw.Stop();
        if(untouched.thumb!=stable)throw new Exception("unrelated stack re-registered");
        Console.WriteLine("20 expand/collapse pairs: {0:F2}ms, {1}/{2}/{3}",sw.Elapsed.TotalMilliseconds,registrations-start,releases-endCount,updates-paint);
        start=registrations;endCount=releases;paint=updates;
        for(int j=0;j<20;j++)RotateCards(tiles.IndexOf(tiles.First(t=>t.group!=null&&t.onscreen)),1);
        Console.WriteLine("20 rotations: {0}/{1}/{2}",registrations-start,releases-endCount,updates-paint);
        foreach(var t in tiles.Where(t=>t.group!=null&&t.onscreen)){
            if(t.layer<=t.group[1].layer||t.group[1].layer<=t.group[2].layer)throw new Exception("stack order");
            if(t.group.Skip(3).Any(m=>m.thumb!=IntPtr.Zero))throw new Exception("hidden handles");
        }
        moveMs=160;
        foreach(int style in new[]{1,2}){
            groupStyle=style;RebuildView();EndMotion();UpdateTiles(1);
            var top=tiles.First(t=>t.onscreen&&t.group!=null);
            ChangeGroup(top);
            if(cardMotion==null||expanded==null)throw new Exception("missing opening animation");
            CardFrame();
            var current=top.visual;
            ChangeGroup(null);
            if(top.visual!=current||expanded!=null)throw new Exception("reverse jump");
            EndMotion();
            foreach(var member in allTiles)if(member.thumb!=IntPtr.Zero&&!member.submitted)
                throw new Exception("unsubmitted thumbnail");
        }
        Dispose();
        if(registrations!=releases)throw new Exception("unbalanced DWM handles");
    }
    internal void MeasureLayout(){
        int pid=Process.GetCurrentProcess().Id;
        string path=ExePath(pid);
        imagePaths[pid]=new PathEntry{created=-1,path="old.exe"};
        if(path==null||DisplayPath(pid)!=path||DisplayPath(pid)!=path)throw new Exception("PID reuse");
        var watch=Stopwatch.StartNew();
        for(int i=0;i<1000;i++)ExePath(pid);
        double cold=watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        for(int i=0;i<1000;i++)DisplayPath(pid);
        Console.WriteLine("1000 path lookups uncached {0:F2}ms cached {1:F2}ms",cold,watch.Elapsed.TotalMilliseconds);
        var area=new Rectangle(88,60,1744,960);minPreview=360;
        var sizes=new List<Size[]>();var centers=new List<PointF[]>();
        foreach(int n in new[]{24,21,18,15,12}){
            sizes.Add(Enumerable.Range(0,n).Select(i=>new Size(960+i%4*180,650+i%5*70)).ToArray());
            centers.Add(Enumerable.Repeat(new PointF(.5f,.5f),n).ToArray());
        }
        var times=new List<double>();
        for(int run=0;run<42;run++){
            var sw=Stopwatch.StartNew();
            for(int j=0;j<sizes.Count;j++)CachedLayout(area,sizes[j],centers[j],26);
            sw.Stop();if(run>0)times.Add(sw.Elapsed.TotalMilliseconds);
        }
        var prior=CachedLayout(area,sizes[0],centers[0],26);
        var changed=(Size[])sizes[0].Clone();changed[0]=new Size(800,600);
        if(prior==CachedLayout(area,changed,centers[0],26)||prior!=CachedLayout(area,sizes[0],centers[0],26))
            throw new Exception("layout key");
        times.Sort();Console.WriteLine("5 layouts warm median {0:F4}ms p95 {1:F4}ms",times[20],times[38]);
    }
}
class PerfTest:Form{
    protected override bool ShowWithoutActivation{get{return true;}}
    [STAThread]static void Main(){
        Console.WriteLine("DWM counts: register / unregister / update");
        var forms=new List<Form>();
        try{
            using(var warm=new Overview())warm.MeasureSceneReuse();
            using(var o=new Overview()){
                o.MeasureLayout();
                for(int i=0;i<24;i++){
                    var w=new PerfTest{ShowInTaskbar=false,Width=960,Height=650,StartPosition=FormStartPosition.Manual,Location=new Point(-5000,-5000)};
                    forms.Add(w);w.Show();
                }
                o.MeasureCards(forms);
                using(var lazy=new Overview())lazy.CheckLazyCards(forms);
            }
        }finally{foreach(var w in forms)w.Dispose();}
    }
}
#endif
