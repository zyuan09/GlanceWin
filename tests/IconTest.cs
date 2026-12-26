#if GLANCE_TEST
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Runtime.InteropServices;
internal sealed partial class Overview{
    [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr h,IntPtr dc);
    [DllImport("gdi32.dll")]static extern uint GetPixel(IntPtr dc,int x,int y);
    Color Sample(int x,int y){
        var dc=GetDC(IntPtr.Zero);
        try{return ColorTranslator.FromWin32((int)GetPixel(dc,Left+x,Top+y));}
        finally{ReleaseDC(IntPtr.Zero,dc);}
    }
    internal void ProbeIcons(Form source){
        KeepOpenForTest=true;
        Bounds=new Rectangle(160,150,480,300);
        Show();Update();
        IntPtr thumb;
        if(DwmRegisterThumbnail(Handle,source.Handle,out thumb)!=0)throw new Exception("registration");
        var props=new Props{flags=13,dest=new Rect(ClientRectangle),opacity=255,visible=1};
        DwmUpdateThumbnailProperties(thumb,ref props);
        using(var red=new Bitmap(128,128))
        using(var green=new Bitmap(128,128)){
            using(var g=Graphics.FromImage(red))g.Clear(Color.Red);
            using(var g=Graphics.FromImage(green))g.Clear(Color.Lime);
            var items=new List<Stamp>{new Stamp{sprite=red,box=new Rectangle(60,60,48,48),alpha=255},
                new Stamp{sprite=green,box=new Rectangle(230,60,48,48),alpha=255}};
            using(var layer=new IconLayer(this,true)){
                Console.WriteLine("DComp="+layer.Composed);
                layer.Render(items,Location);
                HandoffTest.Pump(220);
                var a=Sample(85,85);var b=Sample(250,85);var c=Sample(160,85);
                var hit=WindowFromPoint(new Point(Left+85,Top+85))==Handle;
                Console.WriteLine("red {0} green {1} blue {2} pass {3}",a,b,c,hit);
                if(!hit||a.R<190||a.G>50||b.G<190||b.R>50||c.B<180||c.R>50)throw new Exception("composition");
                layer.Conceal();
                if(IsWindowVisible(layer.Handle))throw new Exception("hidden overlay");
                items[0]=new Stamp{sprite=red,box=new Rectangle(98,105,72,72),alpha=128};
                items.RemoveAt(1);
                var swOpen=Stopwatch.StartNew();
                layer.Render(items,Location);swOpen.Stop();
                HandoffTest.Pump(150);
                var mixed=Sample(132,140);
                Console.WriteLine("Reopen {0:F3}ms blend {1}",swOpen.Elapsed.TotalMilliseconds,mixed);
                if(mixed.R<95||mixed.R>165||mixed.B<90||Sample(250,85).B<180)throw new Exception("blend or stale visual");
                items.Add(new Stamp{sprite=green,box=new Rectangle(230,60,48,48),alpha=255});
                layer.Conceal();
            }
            DwmUnregisterThumbnail(thumb);
            Hide();Bounds=new Rectangle(-5000,-5000,2560,1440);scaledIcon=40;
            for(int i=2;i<12;i++)items.Add(new Stamp{sprite=red,box=new Rectangle(i*100,600,40,40),alpha=255});
            foreach(bool gpu in new[]{false,true})using(var layer=new IconLayer(this,gpu)){
                if(layer.Composed!=gpu)throw new Exception("renderer unavailable");
                layer.Render(items,Location);
                for(int mode=0;mode<3;mode++){
                    var times=new double[90];
                    var sw=Stopwatch.StartNew();
                    for(int j=0;j<90;j++){
                        for(int k=0;k<items.Count;k++){
                            var s=items[k];
                            if(mode==0)s.alpha=(byte)(166+j);
                            if(mode==1&&k==0)s.box.Offset(0,j%2==0?2:-2);
                            if(mode==2)s.alpha=(byte)(100-j);
                            items[k]=s;
                        }
                        sw.Restart();layer.Render(items,Location);sw.Stop();times[j]=sw.Elapsed.TotalMilliseconds;
                    }
                    Array.Sort(times);Console.WriteLine("GPU={0} mode {1} median {2:F4} p95 {3:F4}",layer.Composed,mode,times[45],times[85]);
                }
            }
        }
    }
}
class IconTest{
    [STAThread]static int Main(){
        try{
            using(var f=new Form{BackColor=Color.Blue,FormBorderStyle=FormBorderStyle.None,Bounds=new Rectangle(50,50,480,300)})
            using(var o=new Overview()){
                f.Show();HandoffTest.Pump(70);o.ProbeIcons(f);
            }
            return 0;
        }catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
}
#endif
