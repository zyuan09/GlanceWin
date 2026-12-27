using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class Overview {
    [ComImport,Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWallpaper {
        void SetWallpaper(IntPtr id,[MarshalAs(UnmanagedType.LPWStr)]string path);
        void GetWallpaper([MarshalAs(UnmanagedType.LPWStr)]string id,[MarshalAs(UnmanagedType.LPWStr)]out string path);
        void GetMonitorDevicePathAt(uint n,[MarshalAs(UnmanagedType.LPWStr)]out string id);
        void GetMonitorDevicePathCount(out uint n);
        void GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)]string id,out Rect rc);
        void SetBackgroundColor(uint color);
        void GetBackgroundColor(out uint color);
        void SetPosition(int pos);
        void GetPosition(out int pos);
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool SystemParametersInfo(int n,int len,StringBuilder path,int flags);
    static string WallpaperFile(Rectangle screen,out int style,out Color background){
        style=4;background=SystemColors.Desktop;
        IWallpaper shell=null;
        try{
            shell=(IWallpaper)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD")));
            uint n,rgb;shell.GetPosition(out style);shell.GetBackgroundColor(out rgb);
            background=ColorTranslator.FromWin32((int)rgb);
            shell.GetMonitorDevicePathCount(out n);
            for(uint i=0;i<n;i++){
                string id,path;Rect r;
                shell.GetMonitorDevicePathAt(i,out id);shell.GetMonitorRECT(id,out r);
                if(r.l==screen.Left && r.t==screen.Top){shell.GetWallpaper(id,out path);return path;}
            }
        }catch(COMException){}catch(InvalidCastException){}
        finally{if(shell!=null)Marshal.ReleaseComObject(shell);}
        var file=new StringBuilder(32768);
        return SystemParametersInfo(0x73,file.Capacity,file,0)?file.ToString():null;
    }
    internal static Rectangle Crop(Size img,Rectangle target,int style){
        if(style==2)return target;
        double sx=target.Width/(double)img.Width,sy=target.Height/(double)img.Height;
        double scale=style==0?1:style==3?Math.Min(sx,sy):Math.Max(sx,sy);
        int w=Math.Max(1,(int)Math.Round(img.Width*scale)),h=Math.Max(1,(int)Math.Round(img.Height*scale));
        int top=style==4&&h>target.Height?(target.Height-h)/3:(target.Height-h)/2;
        return new Rectangle(target.X+(target.Width-w)/2,target.Y+top,w,h);
    }
    // Windows can frame a tall image above its midpoint. Prefer the shell's
    // own screen-sized image only if it matches the active monitor's source.
    internal static bool SameFrame(Bitmap original,Bitmap cache,Rectangle dest){
        if(dest.Width<=0||dest.Height<=0)return false;
        int delta=0,good=0;
        for(int j=0;j<9;j++)for(int i=0;i<13;i++){
            int x=(2*i+1)*cache.Width/26,y=(2*j+1)*cache.Height/18;
            int u=(int)((x-dest.Left+.5)*original.Width/dest.Width);
            int v=(int)((y-dest.Top+.5)*original.Height/dest.Height);
            if(u<0||v<0||u>=original.Width||v>=original.Height)return false;
            Color a=original.GetPixel(u,v),b=cache.GetPixel(x,y);
            int error=Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B);
            delta+=error;
            if(error<42)good++;
        }
        return good>=86 && delta<117*45;
    }
    static bool TryCached(Graphics g,Bitmap original,Rectangle area,Rectangle placement,string source){
        if(original==null)return false;
        string dir=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"Microsoft\Windows\Themes\CachedFiles");
        try{
            if(!System.IO.Directory.Exists(dir))return false;
            foreach(var file in System.IO.Directory.GetFiles(dir,"CachedImage_"+area.Width+"_"+area.Height+"_*.jpg")){
                if(System.IO.File.GetLastWriteTimeUtc(file).AddSeconds(2)<System.IO.File.GetLastWriteTimeUtc(source))continue;
                using(var stream=new System.IO.FileStream(file,System.IO.FileMode.Open,System.IO.FileAccess.Read,System.IO.FileShare.ReadWrite|System.IO.FileShare.Delete))
                using(var cached=new Bitmap(stream)){
                    if(cached.Size!=area.Size)continue;
                    var center=placement;center.Y=(area.Height-center.Height)/2;
                    if(!SameFrame(original,cached,placement)&&!SameFrame(original,cached,center))continue;
                    g.DrawImageUnscaled(cached,0,0);
                    return true;
                }
            }
        }catch(System.IO.IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(ExternalException){}catch(OutOfMemoryException){}
        return false;
    }

    // Metadata only. An unrelated settings broadcast must not decode the same images again.
    static string WallpaperKey(string source,Rectangle screen,Rectangle desktop,int style,Color background){
        var key=new StringBuilder(256);
        key.Append(style).Append('|').Append(background.ToArgb()).Append('|').Append(desktop).Append('|');
        AddFileKey(key,source);
        if(style==4){
            string dir=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"Microsoft\Windows\Themes\CachedFiles");
            if(System.IO.Directory.Exists(dir)){
                foreach(string f in System.IO.Directory.GetFiles(dir,"CachedImage_"+screen.Width+"_"+screen.Height+"_*.jpg"))AddFileKey(key,f);
            }
        }
        return key.ToString();
    }
    static void AddFileKey(StringBuilder key,string path){
        if(String.IsNullOrEmpty(path))return;
        var file=new System.IO.FileInfo(path);
        key.Append(path).Append('|');
        if(file.Exists)key.Append(file.Length).Append('|').Append(file.LastWriteTimeUtc.Ticks).Append('|');
    }
    static Surface LoadWallpaper(Rectangle screen,Rectangle desktop){
        return ReadWallpaper(screen,desktop,null);
    }
    static Surface ReadWallpaper(Rectangle screen,Rectangle desktop,string oldKey){
        int style;Color color;
        string path=WallpaperFile(screen,out style,out color);
        if(!String.IsNullOrEmpty(path)&&!System.IO.File.Exists(path))path=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"Microsoft\Windows\Themes\TranscodedWallpaper");
        string key=null;
        try{key=WallpaperKey(path,screen,desktop,style,color);}catch(System.IO.IOException){}catch(UnauthorizedAccessException){}
        if(key!=null && key==oldKey)return null;
        var result=new Surface(screen.Size);
        result.key=key;

        try{
            using(var g=result.GraphicsForDrawing()){
                g.Clear(color);
                if(!String.IsNullOrEmpty(path)){

                    using(var image=Image.FromFile(path)){
                        if(style==1){
                            using(var tex=new TextureBrush(image)){
                                tex.TranslateTransform(-screen.X,-screen.Y);
                                g.FillRectangle(tex,new Rectangle(Point.Empty,screen.Size));
                            }
                        }else{
                            Rectangle area=style==5?new Rectangle(desktop.X-screen.X,desktop.Y-screen.Y,desktop.Width,desktop.Height):new Rectangle(Point.Empty,screen.Size);
                            g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                            var placement=Crop(image.Size,area,style);
                            if(style!=4 || !TryCached(g,image as Bitmap,area,placement,path))g.DrawImage(image,placement);
                        }
                    }
                }
            }
            try{result.PrepareGlass(screen.Size);}catch(OutOfMemoryException){}catch(ExternalException){} return result;
        }catch{result.Dispose();throw;}
    }
    string backgroundPath=Preferences.BackgroundPath();
    int pictureMode=Preferences.Read("BackgroundImageMode",0,1);
    bool pictureUnavailable;
    event Action PictureChanged;
    void NotifyPicture(){
        if(PictureChanged!=null)PictureChanged();
    }
    void ChooseBackground(string path){
        backgroundPath=path;
        Preferences.Save("BackgroundImagePath",path);
        Warm();
    }
    static void OrientPicture(Image image){
        if(Array.IndexOf(image.PropertyIdList,0x112)<0)return;
        var data=image.GetPropertyItem(0x112).Value;
        if(data.Length<2)return;
        int orientation=BitConverter.ToUInt16(data,0);
        var modes=new[]{RotateFlipType.RotateNoneFlipNone,RotateFlipType.RotateNoneFlipX,
            RotateFlipType.Rotate180FlipNone,RotateFlipType.Rotate180FlipX,RotateFlipType.Rotate90FlipX,
            RotateFlipType.Rotate90FlipNone,RotateFlipType.Rotate270FlipX,RotateFlipType.Rotate270FlipNone};
        if(orientation>=2&&orientation<=8)image.RotateFlip(modes[orientation-1]);
    }
    internal static Rectangle PictureBounds(Size image,Size screen,int mode){
        var area=new Rectangle(Point.Empty,screen);
        if(mode==0)return Fit(area,image);
        double scale=Math.Max(screen.Width/(double)image.Width,screen.Height/(double)image.Height);
        int w=(int)Math.Ceiling(image.Width*scale),h=(int)Math.Ceiling(image.Height*scale);
        return new Rectangle((screen.Width-w)/2,(screen.Height-h)/2,w,h);
    }
    static Surface ReadPicture(string path,Size size,int mode){
        using(var image=Image.FromFile(path)){
            OrientPicture(image);
            var result=new Surface(size);
            try{
                using(var g=result.GraphicsForDrawing()){
                    g.Clear(Color.FromArgb(26,30,38));
                    g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
                    using(var attr=new System.Drawing.Imaging.ImageAttributes()){
                        attr.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);
                        g.DrawImage(image,PictureBounds(image.Size,size,mode),0,0,image.Width,image.Height,GraphicsUnit.Pixel,attr);
                    }
                }
                result.PrepareGlass(size);
                return result;
            }catch{result.Dispose();throw;}
        }
    }
    readonly Dictionary<Rectangle,Surface> walls=new Dictionary<Rectangle,Surface>();
    volatile int generation;
    Surface scene;
    Rectangle sceneBounds;
    readonly System.Windows.Forms.Timer checkScene=new System.Windows.Forms.Timer{Interval=30000};
    readonly System.Windows.Forms.Timer refreshScene=new System.Windows.Forms.Timer{Interval=250};
    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatus {
        public uint length,load;
        public ulong total,available,totalPage,availablePage,totalVirtual,availableVirtual,extended;
    }
    [DllImport("kernel32.dll")]static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    static bool LowMemory(){
        var info=new MemoryStatus{length=(uint)Marshal.SizeOf(typeof(MemoryStatus))};
        return GlobalMemoryStatusEx(ref info)&&(info.load>=90||info.available<512UL*1024*1024);
    }
    void ParkScene(){
        if(scene==null)return;
        if(LowMemory()){DropScene();return;}
        if(composition==null)triedComposition=false;
        checkScene.Start();
    }
    void BackgroundChanged(){
        DropScene();
        refreshScene.Stop();refreshScene.Start();
    }
    Rectangle SceneMonitor(){
        return Visible?Bounds:Screen.FromPoint(Cursor.Position).Bounds;
    }
    void WarmScene(Rectangle area,Surface wall,Surface prepared){
        if(Visible||area!=SceneMonitor()||LowMemory()){
            if(prepared!=null)prepared.Dispose();
            return;
        }
        DropScene();
        sceneBounds=area;
        try{
            scene=prepared??BuildScene(wall,area.Size,frost,shadePercent);
            composition=CompositionLayer.Create(Handle,wall,area,ms>0?255:0);
            triedComposition=composition!=null;
            ParkScene();
        }catch(OutOfMemoryException){DropScene();}
        catch(ExternalException){DropScene();}
    }
    double reveal=1;
    // Shell setting broadcasts and theme cache writes often arrive in a burst.
    readonly System.Windows.Forms.Timer wallpaperDelay=new System.Windows.Forms.Timer{Interval=450};
    System.IO.FileSystemWatcher themeFiles;
    bool retryLoad;
    void WatchTheme(string folder){
        if(themeFiles!=null||!System.IO.Directory.Exists(folder))return;
        var watcher=new System.IO.FileSystemWatcher(folder,"*"){IncludeSubdirectories=true};
        try{
            watcher.NotifyFilter=System.IO.NotifyFilters.LastWrite|System.IO.NotifyFilters.FileName|System.IO.NotifyFilters.Size;
            watcher.SynchronizingObject=this;
            watcher.Changed+=OnWallpaperWrite;
            watcher.Created+=OnWallpaperWrite;
            watcher.Renamed+=OnWallpaperWrite;
            watcher.Deleted+=OnWallpaperWrite;
            watcher.Error+=delegate{if(!Disposing&&!IsDisposed){StopWatching();QueueRefresh();}};
            watcher.EnableRaisingEvents=true;themeFiles=watcher;
        }catch{watcher.Dispose();}
    }
    void OnWallpaperWrite(object owner,System.IO.FileSystemEventArgs e){
        string n=System.IO.Path.GetFileName(e.Name);
        if(n.StartsWith("Transcoded",StringComparison.OrdinalIgnoreCase)||n.StartsWith("CachedImage_",StringComparison.OrdinalIgnoreCase))QueueRefresh();
    }
    void StopWatching(){
        if(themeFiles!=null){themeFiles.Dispose();themeFiles=null;}
    }
    void QueueRefresh(){
        if(Disposing||IsDisposed||!IsHandleCreated||(backgroundPath.Length>0&&!pictureUnavailable))return;
        wallpaperDelay.Stop();retryLoad=false;wallpaperDelay.Start();
    }
    public void Warm(){
        if(Disposing||IsDisposed)return;
        pictureUnavailable=false;NotifyPicture();
        wallpaperDelay.Stop();retryLoad=false;LoadWalls(false,true);
    }
    void LoadWalls(bool retry,bool force=false){
        string folder=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"Microsoft\Windows\Themes");
        string picture=pictureUnavailable?"":backgroundPath;
        int mode=pictureMode;
        if(picture.Length>0)StopWatching();
        else try{WatchTheme(folder);}catch(System.IO.IOException){}catch(UnauthorizedAccessException){}
        int token=++generation;
        Rectangle desktop=SystemInformation.VirtualScreen;
        Rectangle warmArea=SceneMonitor();
        int amount=frost,dim=shadePercent;
        foreach(var screen in Screen.AllScreens){
            Rectangle area=screen.Bounds;
            Surface cached;
            string known=!force&&walls.TryGetValue(area,out cached)?cached.key:null;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate{
                Surface next=null,prepared=null;
                try{
                    if(token!=generation)return;
                    if(picture.Length==0)next=ReadWallpaper(area,desktop,known);
                    else try{next=ReadPicture(picture,area.Size,mode);}
                    catch(Exception ex){
                        Trace.TraceWarning("Custom background: {0}",ex.GetType().Name);
                        BeginInvoke(new Action(delegate{
                            if(token!=generation||IsDisposed||Disposing)return;
                            pictureUnavailable=true;NotifyPicture();
                            LoadWalls(false,true);
                        }));
                        return;
                    }
                    if(next==null)return;
                    // The worker owns both surfaces until publication on the UI thread.
                    if(area==warmArea&&token==generation&&!LowMemory()){
                        try{prepared=BuildScene(next,area.Size,amount,dim);}
                        catch(OutOfMemoryException){}catch(ExternalException){}
                    }
                    BeginInvoke(new Action(delegate{
                        if(token!=generation||IsDisposed||Disposing){
                            if(prepared!=null)prepared.Dispose();
                            next.Dispose();return;
                        }
                        Surface old;
                        if(walls.TryGetValue(area,out old))old.Dispose();
                        walls[area]=next;
                        if(previewBox!=null&&!previewBox.IsDisposed)previewBox.Invalidate();
                        if(sceneBounds==area)DropScene();
                        if(prepared!=null&&(amount!=frost||dim!=shadePercent)){
                            prepared.Dispose();prepared=null;
                        }
                        if(Visible&&Bounds==area){
                            sceneBounds=area;scene=prepared;Invalidate();
                        }else WarmScene(area,next,prepared);
                    }));
                }catch{
                    if(prepared!=null)prepared.Dispose();
                    if(next!=null)next.Dispose();
                    if(!retry)try{BeginInvoke(new Action(delegate{
                        if(token==generation&&!IsDisposed&&!Disposing&&!wallpaperDelay.Enabled){
                            retryLoad=true;wallpaperDelay.Start();
                        }
                    }));}catch(InvalidOperationException){}
                }
            });
        }
    }

}
