#if GLANCE_TEST
using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;

internal sealed partial class Overview {
    internal void TestRotation(){
        var handle=Handle;
        ScheduleRotation();
        if(rotationTimer!=null||rotationMinutes!=30)throw new Exception("default rotation");
        string root=Path.Combine(Path.GetTempPath(),"Glance-轮换-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            File.WriteAllText(Path.Combine(root,"bad.png"),"invalid");
            ConfigureRotation(true,root,2);
            if(rotationTimer.Interval!=300000)throw new Exception("minimum");
            RotateWallpaper();WaitBackground(()=>!rotating,"empty");
            if(appliedDesktop!=null||!rotationTimer.Enabled)throw new Exception("empty retry");
            string png=Path.Combine(root,"1.PNG"),gif=Path.Combine(root,"2.gif");
            using(var bmp=new Bitmap(64,64)){bmp.Save(png,ImageFormat.Png);bmp.Save(gif,ImageFormat.Gif);}
            ConfigureRotation(true,root,800);
            if(rotationTimer.Interval!=43200000)throw new Exception("maximum");
            backgroundPath=png;
            for(int i=0;i<6;i++){
                string previous=lastSource;
                RotateWallpaper();WaitBackground(()=>!rotating,"rotation");
                if(previous==lastSource||backgroundPath!=png)throw new Exception("repeat or custom");
                using(var image=Image.FromFile(appliedDesktop))if(image.Width!=64)throw new Exception("decode");
            }
            string before=appliedDesktop;
            // A header-only scan may finish before cancellation. Hold the worker
            // until the UI has disabled rotation to exercise the in-flight case.
            using(testScanGate=new System.Threading.ManualResetEventSlim(false)){
                try{RotateWallpaper();ConfigureRotation(false,root,7);}
                finally{testScanGate.Set();}
                WaitBackground(()=>!rotating,"cancel");
            }
            testScanGate=null;
            if(appliedDesktop!=before||rotationTimer!=null||Preferences.Read("RotationMinutes",30,720)!=7)throw new Exception("cancel or persistence");
            string direct=Directory.CreateDirectory(Path.Combine(root,"direct")).FullName;
            using(var bmp=new Bitmap(64,64)){
                bmp.Save(Path.Combine(direct,"1.jpeg"),ImageFormat.Jpeg);
                bmp.Save(Path.Combine(direct,"2.bmp"),ImageFormat.Bmp);
                bmp.Save(Path.Combine(direct,"3.png"),ImageFormat.Png);
            }
            File.WriteAllBytes(Path.Combine(direct,"fake.jpg"),new byte[128]);
            var paths=WallpaperChoices(direct,"",rotationVersion).ToList();
            if(paths.Count!=3||paths.Any(p=>p.Item1!=p.Item2))throw new Exception("direct path");
            ConfigureRotation(true,direct,5);
            testRejectCount=1;
            RotateWallpaper();WaitBackground(()=>!rotating,"desktop retry");
            if(testRejectCount!=0||!lastSource.StartsWith(direct))throw new Exception("COM retry");
            for(int i=0;i<100;i++)File.WriteAllText(Path.Combine(direct,i+"-invalid.bmp"),"invalid");
            var candidates=WallpaperCandidates(direct,lastSource,rotationVersion).ToList();
            if(candidates.Distinct().Count()!=104||candidates.Count!=104||candidates.Last()!=lastSource)
                throw new Exception("reservoir fallback order");
            if(WallpaperChoices(direct,lastSource,rotationVersion).Count()!=3)throw new Exception("fallback scan");
            using(var locked=File.Open(gif,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){}
            Console.WriteLine("Direct headers, rejected image retry, reservoir and file release passed");
            if(File.Exists(AvifDecoder)){
                File.Delete(png);File.Delete(gif);
                // Solid red 64x64 AVIF generated with libaom.
                File.WriteAllBytes(Path.Combine(root,"测试 sample.avif"),Convert.FromBase64String("AAAAIGZ0eXBhdmlmAAAAAGF2aWZtaWYxbWlhZk1BMUIAAAD5bWV0YQAAAAAAAAAvaGRscgAAAAAAAAAAcGljdAAAAAAAAAAAAAAAAFBpY3R1cmVIYW5kbGVyAAAAAA5waXRtAAAAAAABAAAAHmlsb2MAAAAARAAAAQABAAAAAQAAASEAAAAdAAAAKGlpbmYAAAAAAAEAAAAaaW5mZQIAAAAAAQAAYXYwMUNvbG9yAAAAAGppcHJwAAAAS2lwY28AAAAUaXNwZQAAAAAAAABAAAAAQAAAABBwaXhpAAAAAAMICAgAAAAMYXYxQ4EADAAAAAATY29scm5jbHgAAgACAAIAAAAAF2lwbWEAAAAAAAAAAQABBAECgwQAAAAlbWRhdAoGGBV//bAIMhMYAAAAUAAAAAoFeVJuQ9k6RgIo"));
                ConfigureRotation(true,root,7);
                RotateWallpaper();WaitBackground(()=>!rotating,"avif");
                if(!lastSource.EndsWith(".avif"))throw new Exception("AVIF failed "+rotationStatus);
                using(var image=new Bitmap(appliedDesktop))if(image.GetPixel(1,1).R<200)throw new Exception("AVIF color");
                Console.WriteLine("AVIF passed");
            }
            Console.WriteLine("Wallpaper rotation passed");
        }finally{
            StopRotation();
            Directory.Delete(root,true);
            if(Directory.Exists(rotationCache))Directory.Delete(rotationCache,true);
        }
    }
}
#endif
