#if GLANCE_TEST
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using System.Diagnostics;
using System.Linq;
using Microsoft.Win32;

internal sealed partial class Overview {
    static void WaitBackground(Func<bool> done,string name){
        var clock=Stopwatch.StartNew();
        while(!done()&&clock.ElapsedMilliseconds<5000)HandoffTest.Pump(20);
        if(!done())throw new Exception(name);
    }
    internal void TestBackground(string path){
        var area=new Size(320,180);
        if(PictureBounds(new Size(100,200),area,0)!=new Rectangle(115,0,90,180)||
           PictureBounds(new Size(100,200),area,1)!=new Rectangle(0,-230,320,640)||
           PictureBounds(new Size(400,100),area,0)!=new Rectangle(0,50,320,80)||
           PictureBounds(new Size(400,100),area,1)!=new Rectangle(-200,0,720,180))
            throw new Exception("picture placement");
        using(var sample=new Bitmap(100,200)){
            using(var g=Graphics.FromImage(sample))g.Clear(Color.Crimson);
            foreach(var format in new[]{ImageFormat.Bmp,ImageFormat.Jpeg,ImageFormat.Png}){
                sample.Save(path,format);
                using(var picture=ReadPicture(path,area,0)){
                    if(picture.glass==null||picture.glass.GetPixel(25,15).R<150||
                       picture.glass.GetPixel(0,15).R>80)throw new Exception("fit and glass");
                }
            }
        }
        var handle=Handle;
        var screen=Screen.FromPoint(Cursor.Position).Bounds;
        ChooseBackground(path);
        WaitBackground(()=>walls.ContainsKey(screen),"async picture");
        if(pictureUnavailable||themeFiles!=null)throw new Exception("custom watcher");
        Options();
        var layout=(SettingsLayout)preferences.Tag;
        layout.SelectPage(0,false);
        var mode=preferences.Controls.Find("PictureMode",true).OfType<ComboBox>().Single();
        var system=(Button)preferences.Controls.Find("SystemWallpaper",true).Single();
        var fixedImage=(Button)preferences.Controls.Find("FixedImage",true).Single();
        var source=(Label)preferences.Controls.Find("BackgroundSource",true).Single();
        if(system.BackColor!=Color.White||fixedImage.BackColor!=blue||!source.Text.Contains(Path.GetFileName(path)))
            throw new Exception("fixed image indicator");
        var first=walls[screen];
        mode.SelectedIndex=1;
        WaitBackground(()=>walls[screen]!=first,"mode reload");
        using(var copy=new Overview()){
            if(copy.backgroundPath!=path||copy.pictureMode!=1)throw new Exception("picture persistence");
        }
        File.Delete(path);
        var prior=walls[screen];Warm();
        WaitBackground(()=>pictureUnavailable&&walls[screen]!=prior,"system fallback");
        if(!source.Text.Contains("当前显示系统壁纸")||fixedImage.BackColor!=blue)
            throw new Exception("fallback indicator");
        using(var sample=new Bitmap(50,50))sample.Save(path,ImageFormat.Png);
        prior=walls[screen];Warm();
        WaitBackground(()=>!pictureUnavailable&&walls[screen]!=prior,"manual recovery");
        prior=walls[screen];
        preferences.Controls.Find("ResetPage",true).OfType<Button>().Single().PerformClick();
        WaitBackground(()=>backgroundPath==""&&pictureMode==0&&walls[screen]!=prior,"system reset");
        if(system.BackColor!=blue||fixedImage.BackColor!=Color.White||!source.Text.Contains("跟随系统壁纸"))
            throw new Exception("system wallpaper indicator");
        if(Preferences.BackgroundPath()!=""||mode.Enabled)throw new Exception("reset persistence");
        preferences.Close();
    }
}
class BackgroundTest {
    [STAThread]static int Main(){
        string path=Path.Combine(Path.GetTempPath(),"Glance-背景-"+Guid.NewGuid().ToString("N")+".png");
        try{
            Application.EnableVisualStyles();
            using(var o=new Overview())o.TestBackground(path);
            using(var o=new Overview())o.TestRotation();
            Console.WriteLine("Custom picture, fit/fill, persistence, missing image, recovery and reset passed");return 0;
        }catch(Exception ex){Console.WriteLine(ex);return 1;}
        finally{if(File.Exists(path))File.Delete(path);Registry.CurrentUser.DeleteSubKeyTree(Preferences.Path,false);}
    }
}
#endif
