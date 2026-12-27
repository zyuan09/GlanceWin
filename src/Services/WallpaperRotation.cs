using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Media.Imaging;

internal sealed partial class Overview {
    string rotationFolder=Preferences.ReadString("RotationFolder");
    string lastSource=Preferences.ReadString("RotationLast");
    bool rotationEnabled=Preferences.Read("RotationEnabled",0,1)==1;
    int rotationMinutes=Math.Max(5,Preferences.Read("RotationMinutes",30,720));
    Timer rotationTimer;
    volatile int rotationVersion;
    bool rotating;
    string rotationStatus="";
    event Action RotationChanged;

    void StopRotation(){
        rotationVersion++;
        if(rotationTimer!=null){rotationTimer.Dispose();rotationTimer=null;}
    }
    void ConfigureRotation(bool enabled,string folder,int minutes){
        rotationFolder=folder;rotationEnabled=enabled&&folder.Length>0;
        rotationMinutes=Math.Max(5,Math.Min(720,minutes));
        Preferences.Save("RotationFolder",folder);
        Preferences.Save("RotationMinutes",rotationMinutes);
        Preferences.Save("RotationEnabled",rotationEnabled?1:0);
        ScheduleRotation();
    }
    internal void ScheduleRotation(){
        StopRotation();
        rotationStatus="";
        if(rotationEnabled&&rotationFolder.Length>0){
            rotationTimer=new Timer{Interval=rotationMinutes*60000};
            rotationTimer.Tick+=delegate{RotateWallpaper();};
            rotationTimer.Start();
            rotationStatus="下次更换  "+DateTime.Now.AddMinutes(rotationMinutes).ToString("HH:mm");
        }
        if(RotationChanged!=null)RotationChanged();
    }
    async void RotateWallpaper(){
        if(rotating||rotationTimer==null)return;
        rotating=true;rotationTimer.Stop();
        int version=rotationVersion;
        string folder=rotationFolder,previous=lastSource;
        rotationStatus="正在选取图片…";
        if(RotationChanged!=null)RotationChanged();
        string result="";
        try{
            // Keep the enumerator on the worker side. If Windows rejects a file
            // after the header check, continue without rescanning for each error.
            using(var choices=WallpaperChoices(folder,previous,version).GetEnumerator()){
              int rejected=0;
              while(version==rotationVersion){
                bool found=await Task.Run(()=>choices.MoveNext());
                if(version!=rotationVersion)return;
                if(!found){
                    if(result.Length==0)result="没有可用图片，请检查格式或解码器";
                    break;
                }
                var choice=choices.Current;
                try{ApplyDesktop(choice.Item2);}
                catch(COMException ex){
                    result="Windows 无法应用所选图片";
                    Trace.TraceWarning("Wallpaper rejected: {0}",ex.ErrorCode);
                    // A system-wide failure must not trigger thousands of COM calls.
                    if(++rejected>=8)break;
                    continue;
                }
                result="";
                if(choice.Item1!=choice.Item2)Preferences.Save("RotationSlot",choice.Item2.EndsWith("1.png")?1:0);
                lastSource=choice.Item1;
                Preferences.Save("RotationLast",lastSource);
                QueueRefresh();
                break;
              }
            }
        }catch(UnauthorizedAccessException){result="无法访问文件夹，请检查权限";}
        catch(IOException){result="无法读取图片或写入缓存";}
        catch(Exception){result="更换失败，请检查桌面设置";}
        finally{
            rotating=false;
            if(version==rotationVersion){
                ScheduleRotation();
                if(result.Length>0)rotationStatus=result;
            }
            if(RotationChanged!=null)RotationChanged();
        }
    }

    static readonly HashSet<string> extensions=new HashSet<string>(StringComparer.OrdinalIgnoreCase){
        ".jpg",".jpeg",".jfif",".jpe",".png",".bmp",".gif",".tif",".tiff",".ico",
        ".webp",".heic",".heif",".avif",".jxr",".wdp",".hdp",".dng"
    };
    IEnumerable<string> WallpaperCandidates(string folder,string previous,int version){
        // A uniform reservoir keeps the first choices random with bounded storage.
        const int capacity=8;
        var files=new List<string>(capacity);
        var random=new Random();
        int count=0;
        string fallback=null;
        foreach(string file in Directory.EnumerateFiles(folder)){
            if(version!=rotationVersion)yield break;
            if(!extensions.Contains(Path.GetExtension(file)))continue;
            if(String.Equals(file,previous,StringComparison.OrdinalIgnoreCase)){fallback=file;continue;}
            count++;
            if(count<=capacity)files.Add(file);
            else{
                int j=random.Next(count);
                if(j<capacity)files[j]=file;
            }
        }
        for(int i=files.Count-1;i>0;i--){
            int j=random.Next(i+1);
            string tmp=files[i];files[i]=files[j];files[j]=tmp;
        }
        foreach(string file in files)yield return file;
        // Only reopen the directory if every sampled candidate failed.
        if(count>capacity){
            var tried=new HashSet<string>(files,StringComparer.OrdinalIgnoreCase);
            tried.Add(previous);
            foreach(string file in Directory.EnumerateFiles(folder)){
                if(version!=rotationVersion)yield break;
                if(!tried.Contains(file)&&extensions.Contains(Path.GetExtension(file)))yield return file;
            }
        }
        if(fallback!=null)yield return fallback;
    }
    IEnumerable<Tuple<string,string>> WallpaperChoices(string folder,string previous,int version){
#if GLANCE_TEST
        if(testScanGate!=null)testScanGate.Wait();
#endif
        var header=new byte[32];
        foreach(string file in WallpaperCandidates(folder,previous,version)){
            if(version!=rotationVersion)yield break;
            string path;
            try{
                string ext=Path.GetExtension(file).ToLowerInvariant();
                if(ext==".jpg"||ext==".jpeg"||ext==".png"||ext==".bmp"){
                    if(!ValidHeader(file,ext,header))continue;
                    path=file;
                }else path=CacheFrame(file,ext==".avif"&&File.Exists(AvifDecoder));
            }catch(Exception ex){
                System.Diagnostics.Trace.TraceWarning("Skipped wallpaper: {0}",ex.GetType().Name);
                continue;
            }
            yield return Tuple.Create(file,path);
        }
    }
    static bool ValidHeader(string file,string ext,byte[] h){
        using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read,128)){
            if(stream.Read(h,0,h.Length)!=h.Length)return false;
            if(ext==".png")
                return stream.Length>=57&&BitConverter.ToUInt64(h,0)==0x0a1a0a0d474e5089UL&&
                    BitConverter.ToUInt32(h,8)==0x0d000000&&BitConverter.ToUInt32(h,12)==0x52444849&&
                    BitConverter.ToUInt32(h,16)!=0&&BitConverter.ToUInt32(h,20)!=0;
            if(ext==".bmp"){
                uint offset=BitConverter.ToUInt32(h,10),dib=BitConverter.ToUInt32(h,14);
                return h[0]=='B'&&h[1]=='M'&&dib>=12&&offset>=14L+dib&&offset<stream.Length;
            }
            if(h[0]!=0xff||h[1]!=0xd8||h[2]!=0xff)return false;
            int marker=3;
            while(marker<h.Length-2&&h[marker]==0xff)marker++;
            if(marker>=h.Length-2||h[marker]<0xc0||h[marker]==0xd9)return false;
            int size=(h[marker+1]<<8)|h[marker+2];
            return size>=2&&size<=stream.Length-marker-1;
        }
    }
#if GLANCE_TEST
    string rotationCache=Path.Combine(Path.GetTempPath(),"Glance-cache-"+Guid.NewGuid().ToString("N"));
    string appliedDesktop;
    int testRejectCount;
    System.Threading.ManualResetEventSlim testScanGate;
    void ApplyDesktop(string path){
        if(testRejectCount>0){testRejectCount--;throw new COMException();}
        appliedDesktop=path;
    }
#else
    string rotationCache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Glance","WallpaperCache");
    void ApplyDesktop(string path){
        var desktop=(IWallpaper)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD")));
        try{desktop.SetWallpaper(IntPtr.Zero,path);}
        finally{Marshal.ReleaseComObject(desktop);}
    }
#endif
    static readonly string AvifDecoder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"avifdec.exe");
    static void DecodeAvif(string file,string tmp){
        var start=new ProcessStartInfo(AvifDecoder,
            "-j 2 -d 8 --size-limit 67108864 \""+file+"\" \""+tmp+"\""){
            WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory,UseShellExecute=false,CreateNoWindow=true
        };
        using(var process=Process.Start(start)){
            if(!process.WaitForExit(30000)){
                process.Kill();process.WaitForExit();
                throw new TimeoutException();
            }
            if(process.ExitCode!=0)throw new InvalidDataException();
        }
    }
    string CacheFrame(string file,bool avif){
        Directory.CreateDirectory(rotationCache);
        int slot=1-Preferences.Read("RotationSlot",0,1);
        string path=Path.Combine(rotationCache,"desktop"+slot+".png");
        string tmp=Path.Combine(rotationCache,Guid.NewGuid().ToString("N")+".png");
        try{
            if(avif)DecodeAvif(file,tmp);
            else ConvertFrame(file,tmp);
            if(File.Exists(path))File.Replace(tmp,path,null);
            else File.Move(tmp,path);
            return path;
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    // Keep WPF off the direct path and stream the first frame without a pixel cache.
    static void ConvertFrame(string file,string tmp){
        using(var input=File.OpenRead(file))
        using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write)){
            var frame=BitmapFrame.Create(input,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(frame,System.Windows.Media.PixelFormats.Bgra32,null,0)));
            encoder.Save(output);
        }
    }
}
