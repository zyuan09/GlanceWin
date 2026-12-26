#if GLANCE_TEST
using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;

internal sealed partial class Overview {
    internal void TestClock(){
        var h=Handle;
        int ticks=0;
        using(var timer=new FrameClock(this)){
            timer.Tick+=delegate{ticks++;};
            timer.Start();HandoffTest.Pump(180);timer.Stop();
            if(ticks==0)throw new Exception("no animation ticks");
            int count=ticks;HandoffTest.Pump(70);
            if(ticks!=count)throw new Exception("late callback after stop");
            Console.WriteLine("Frame clock "+timer.Hz+"Hz, stop passed");
        }
    }
    internal void TestHandoff(Form window,bool undo){
        Bounds=Screen.FromHandle(window.Handle).Bounds;
        exitMs=280;progress=reveal=1;
        var backdrop=new Surface(ClientSize);
        using(var g=backdrop.GraphicsForDrawing())g.Clear(Color.DarkSlateBlue);
        walls[Bounds]=backdrop;
        var t=new Tile{hwnd=window.Handle,pid=(uint)Process.GetCurrentProcess().Id};
        tiles.Add(t);first=0;end=1;
        t.preview=t.current=t.cell=new Rectangle(120,120,350,240);
        t.alpha=255;previous=t.hwnd;
        Show();Activate();SetForegroundWindow(Handle);
        HandoffTest.Pump(45);
        if(GetForegroundWindow()!=Handle)throw new Exception("test requires foreground");
        if(DwmRegisterThumbnail(Handle,t.hwnd,out t.thumb)!=0)throw new Exception("no thumbnail");
        ReturnTo(t.hwnd);
        animation.Stop();
        if(handoff!=t)throw new Exception("no handoff");
        Console.WriteLine("DirectComposition active: "+(composition!=null));
        StepExit(.1);HandoffTest.Pump(70);
        StepExit(.55);
        HandoffTest.Pump(100);
        if(!Visible||Opacity<1)throw new Exception("uncovered early "+Visible+" opacity="+Opacity+" fgTarget="+(GetForegroundWindow()==t.hwnd)+" requested="+requestedFocus);
        StepExit(.87);
        if(!Visible||Opacity<=0||Opacity>=1||IsIconic(t.hwnd)||GetForegroundWindow()!=t.hwnd)
            throw new Exception("focus or fade "+Visible+" "+Opacity+" "+IsIconic(t.hwnd));
        if(t.current!=targetBounds||t.thumb==IntPtr.Zero)throw new Exception("alignment");
        if(undo){
            Toggle();rate=-1;StepExit(0);
            HandoffTest.Pump(60);
            if(!Visible||Opacity!=1||handoff!=null||!IsIconic(t.hwnd))throw new Exception("reverse");
            Dismiss(IntPtr.Zero);
        }else{
            StepExit(1);
            if(Visible||Opacity!=1||handoff!=null||GetForegroundWindow()!=t.hwnd)throw new Exception("completion");
        }
    }
    void StepExit(double x){
        playhead=exitSpan*x;tickTime=double.MaxValue;ExitFrame();
    }
}
class HandoffTest {
    internal static void Pump(int ms){
        var sw=Stopwatch.StartNew();
        while(sw.ElapsedMilliseconds<ms){Application.DoEvents();Thread.Sleep(4);}
    }
    [STAThread]static int Main(){
        try{
            using(var clockTest=new Overview())clockTest.TestClock();
            using(var desktop=new Form{Text="Glance background",Size=new Size(440,300)}){
                desktop.Show();Pump(70);
                for(int i=0;i<4;i++){
                    desktop.Activate();
                    using(var window=new Form{Text="Glance test",Size=new Size(720,450),StartPosition=FormStartPosition.CenterScreen})
                    using(var host=new Overview()){
                        window.Show();Pump(80);
                        if(i==1)window.WindowState=FormWindowState.Maximized;
                        if(i>=2)window.WindowState=FormWindowState.Minimized;
                        Pump(160);
                        host.TestHandoff(window,i==3);
                        Console.WriteLine("handoff passed "+i);
                    }
                }
            }
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
#endif
