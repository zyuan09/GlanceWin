using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed partial class Overview {
    internal sealed class DockApp {
        public string Name,Exe,Path;
        public int Method=2;
        public TrayIdentity Identity; // Only assigned on a per-click copy.
        public bool TrayAction{get{return Method==2||Method==4;}}
        public DockApp(string path){
            Path=path;Exe=System.IO.Path.GetFileName(path);Name=System.IO.Path.GetFileNameWithoutExtension(path);
        }
        public bool Matches(string path){return String.Equals(Path,path,StringComparison.OrdinalIgnoreCase);}
        public string Encode(){return String.Join("|",Name,Exe,Path,Method.ToString());}
        public static DockApp Decode(string value){
            var parts=value.Split('|');int method;
            if(parts.Length!=4||String.IsNullOrWhiteSpace(parts[0])||!ValidPath(parts[2])||
                !int.TryParse(parts[3],out method)||method<0||method>4)return null;
            var app=new DockApp(parts[2]){Name=parts[0],Method=method};
            // Legacy smart mode used a double click for Weixin. Explicit choices stay stable.
            if(method==0)app.Method=IsWeixin(app)?4:2;
            return app.Exe==parts[1]?app:null;
        }
        public static bool ValidPath(string path){
            return path!=null&&path.Length>6&&Char.IsLetter(path[0])&&path[1]==':'&&path[2]=='\\'&&
                path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)&&path.IndexOfAny(System.IO.Path.GetInvalidPathChars())<0;
        }
    }
    static readonly int[] methodIds={2,4,1,3};
    static readonly string[] methods={"托盘左键单击","托盘左键双击","恢复隐藏窗口","再次运行程序"};
    readonly List<DockApp> apps=new List<DockApp>();
    bool dockEnabled,hoverEnabled;
    int iconSize;
    void ReadDock(){
        hoverEnabled=Preferences.Read("Hover",1,1)!=0;
        dockEnabled=Preferences.Read("DockEnabled",1,1)!=0;
        iconSize=Math.Max(32,Preferences.Read("DockSize",48,72));
        try{
            var values=Registry.GetValue(@"HKEY_CURRENT_USER\"+Preferences.Path,"DockApps",null) as string[];
            if(values!=null)foreach(var value in values){
                var app=DockApp.Decode(value);
                if(app!=null&&!apps.Any(a=>a.Matches(app.Path)))apps.Add(app);
            }
        }catch(Exception e){Trace.TraceWarning(e.Message);}
    }
    event Action AppsChanged;
    void SaveApps(){
        try{Registry.SetValue(@"HKEY_CURRENT_USER\"+Preferences.Path,"DockApps",apps.Select(a=>a.Encode()).ToArray(),RegistryValueKind.MultiString);}
        catch{MessageBox.Show("应用列表未能保存，本次运行仍然生效。","Glance");}
        foreach(string path in icons.Keys.Where(p=>!apps.Any(a=>a.Matches(p))).ToArray()){
            icons[path].Dispose();icons.Remove(path);
        }
        UpdateTrayTracking();
        if(AppsChanged!=null)AppsChanged();
    }
    [DllImport("kernel32.dll")]static extern IntPtr OpenProcess(uint access,bool inherit,int id);
    [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern bool QueryFullProcessImageName(IntPtr process,int flags,StringBuilder path,ref int length);
    [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr handle,out long created,out long exited,out long kernel,out long user);
    struct PathEntry {internal long created;internal string path;}
    static readonly Dictionary<int,PathEntry> imagePaths=new Dictionary<int,PathEntry>();
    // UI lookups only. Tray dispatch and launch validation still read the path directly.
    static string DisplayPath(int id){
        var h=OpenProcess(0x1000,false,id);
        if(h==IntPtr.Zero)return null;
        try{
            long created,exited,kernel,user;
            if(!GetProcessTimes(h,out created,out exited,out kernel,out user)||created==0)return ReadImagePath(h);
            PathEntry entry;
            lock(imagePaths)if(imagePaths.TryGetValue(id,out entry)&&entry.created==created)return entry.path;
            string path=ReadImagePath(h);
            if(path!=null)lock(imagePaths){
                if(imagePaths.Count>=256)imagePaths.Clear();
                imagePaths[id]=new PathEntry{created=created,path=path};
            }
            return path;
        }finally{CloseHandle(h);}
    }
    static string ExePath(int id){
        var h=OpenProcess(0x1000,false,id);
        if(h==IntPtr.Zero)return null;
        try{return ReadImagePath(h);}finally{CloseHandle(h);}
    }
    static string ReadImagePath(IntPtr h){
        int len=512;var buf=new StringBuilder(len);
        if(QueryFullProcessImageName(h,0,buf,ref len))return buf.ToString();
        len=32768;buf.EnsureCapacity(len);
        return QueryFullProcessImageName(h,0,buf,ref len)?buf.ToString():null;
    }
    static readonly int session=Process.GetCurrentProcess().SessionId;
    static Dictionary<string,HashSet<uint>> Processes(IEnumerable<DockApp> filter){
        var names=filter==null?null:new HashSet<string>(filter.Select(a=>Path.GetFileNameWithoutExtension(a.Exe)),StringComparer.OrdinalIgnoreCase);
        var result=new Dictionary<string,HashSet<uint>>(StringComparer.OrdinalIgnoreCase);
        if(names!=null&&names.Count==0)return result;
        var windows=Environment.GetFolderPath(Environment.SpecialFolder.Windows)+@"\";
        foreach(var p in Process.GetProcesses())using(p){
            try{
                if(names!=null&&!names.Contains(p.ProcessName)||p.SessionId!=session)continue;
                string path=ExePath(p.Id);
                if(!DockApp.ValidPath(path)||names==null&&(path.StartsWith(windows,StringComparison.OrdinalIgnoreCase)||
                    path.Equals(Application.ExecutablePath,StringComparison.OrdinalIgnoreCase)))continue;
                HashSet<uint> ids;
                if(!result.TryGetValue(path,out ids))result[path]=ids=new HashSet<uint>();
                ids.Add((uint)p.Id);
            }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        }
        return result;
    }
    static Dictionary<uint,IntPtr> AppWindows(bool hidden){
        var result=new Dictionary<uint,IntPtr>();var text=new StringBuilder(512);
        EnumWindows(delegate(IntPtr h,IntPtr unused){
            if(IsWindowVisible(h)==hidden)return true;
            int ex=GetWindowLong(h,-20);
            if((ex&0x8000000)!=0||((ex&0x40000)==0&&((ex&128)!=0||IsWindowVisible(GetWindow(h,4)))))return true;
            if(hidden){
                Rect r;
                if(GetWindow(h,4)!=IntPtr.Zero||!IsWindowEnabled(h)||!GetWindowRect(h,out r)||r.r-r.l<160||r.b-r.t<90||
                    (GetWindowLong(h,-16)&0xc40000)==0)return true;
            }
            if(GetWindowText(h,text,text.Capacity)==0||String.IsNullOrWhiteSpace(text.ToString()))return true;
            uint id;GetWindowThreadProcessId(h,out id);
            if(!result.ContainsKey(id))result[id]=h;
            else if(hidden)result[id]=IntPtr.Zero;
            return true;
        },IntPtr.Zero);
        return result;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string cls,string title);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
    static bool IsWeixin(DockApp app){
        return String.Equals(app.Exe,"Weixin.exe",StringComparison.OrdinalIgnoreCase)||
            String.Equals(app.Exe,"WeChat.exe",StringComparison.OrdinalIgnoreCase);
    }
    internal static bool TrayName(DockApp app,string title){
        if(String.IsNullOrEmpty(title))return false;
        var label=title.Split('\r','\n')[0].Trim();
        if(app.Identity!=null){
            if(!app.Identity.Live())return false;
            if(!String.IsNullOrWhiteSpace(app.Identity.Label))
                return String.Equals(label,app.Identity.Label.Split('\r','\n')[0].Trim(),StringComparison.OrdinalIgnoreCase);
        }
        if(IsWeixin(app)&&(label=="微信"||label.Equals("WeChat",StringComparison.OrdinalIgnoreCase)||
            label.Equals("Weixin",StringComparison.OrdinalIgnoreCase)))return true;
        return new[]{app.Name,Path.GetFileNameWithoutExtension(app.Exe)}.Any(n=>String.Equals(n,label,StringComparison.OrdinalIgnoreCase));
    }
    [DllImport("user32.dll")]static extern bool ScreenToClient(IntPtr hwnd,ref Point point);
    [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr hwnd,out Rect rect);
    [DllImport("user32.dll",EntryPoint="SendMessageTimeoutW")]
    static extern IntPtr TrayMessage(IntPtr h,int msg,IntPtr wp,IntPtr lp,uint flags,uint timeout,out IntPtr result);
    static bool ClickClassicTray(AutomationElement button,DockApp app,System.Threading.CancellationToken cancel,IntPtr toolbar){
        if(toolbar==IntPtr.Zero){
            var parent=TreeWalker.ControlViewWalker.GetParent(button);
            if(parent==null||parent.Current.ClassName!="ToolbarWindow32")return false;
            toolbar=(IntPtr)parent.Current.NativeWindowHandle;
        }
        var cls=new StringBuilder(64);
        if(GetClassName(toolbar,cls,64)==0||cls.ToString()!="ToolbarWindow32")return false;
        var r=button.Current.BoundingRectangle;
        if(toolbar==IntPtr.Zero||r.IsEmpty||r.Width<1||r.Height<1||!TrayName(app,button.Current.Name))return false;
        Point pt=new Point((int)(r.X+r.Width/2),(int)(r.Y+r.Height/2));
        Rect client;
        if(!ScreenToClient(toolbar,ref pt)||!GetClientRect(toolbar,out client)||
            pt.X<0||pt.Y<0||pt.X>=client.r||pt.Y>=client.b)return false;
        var pos=(IntPtr)((pt.Y<<16)|pt.X);
        // Send left-button events directly to the toolbar without moving the cursor.
        if(cancel.IsCancellationRequested)return false;
        IntPtr result;
        // Keep the pointer over the same toolbar item during the first press.
        // Another move before DBLCLK can start a separate press on the classic toolbar.
        const int move=0x200,down=0x201,up=0x202,dbl=0x203;
        var pressed=(IntPtr)1;
        if(TrayMessage(toolbar,move,IntPtr.Zero,pos,2,150,out result)==IntPtr.Zero||
            cancel.IsCancellationRequested)return false;
        if(TrayMessage(toolbar,down,pressed,pos,2,150,out result)==IntPtr.Zero)return false;
        bool tracked=TrayMessage(toolbar,move,pressed,pos,2,150,out result)!=IntPtr.Zero;
        if(TrayMessage(toolbar,up,IntPtr.Zero,pos,2,150,out result)==IntPtr.Zero||!tracked)return false;
        if(app.Method!=4)return true;
        if(cancel.IsCancellationRequested)return false;
        return TrayMessage(toolbar,dbl,pressed,pos,2,150,out result)!=IntPtr.Zero&&
            TrayMessage(toolbar,up,IntPtr.Zero,pos,2,150,out result)!=IntPtr.Zero;
    }
    static bool InvokeTray(DockApp app,System.Threading.CancellationToken cancel){
        var layout=LocateTray();
        if(layout==null)return false;
        var hit=MatchTray(layout,app,cancel);
        if(hit==null){trayLayout=null;return false;}
#if GLANCE_TEST
        Console.WriteLine("Matched "+hit.Root.Region+" visible="+IsWindowVisible(hit.Root.Handle));
#endif
        if(cancel.IsCancellationRequested||!TrayName(app,hit.Icon.Current.Name)||!hit.Icon.Current.IsEnabled)return false;
        bool classic=hit.Root.Region!=TrayRegion.Modern;
        ClassicTrayRegistration.Registration registration;
        if(classic&&ClassicTrayRegistration.TryGet(layout,hit,app,out registration)){
            if(!TrayName(app,hit.Icon.Current.Name)||!hit.Icon.Current.IsEnabled)return false;
#if GLANCE_TEST
            Console.WriteLine("Direct protocol v"+registration.Version);
#endif
            return ClassicTrayRegistration.Dispatch(registration,app,cancel);
        }
        if(cancel.IsCancellationRequested||!TrayName(app,hit.Icon.Current.Name))return false;
        if(app.Method==4||hit.Root.Region==TrayRegion.Overflow)
            return ClickClassicTray(hit.Icon,app,cancel,classic?hit.Root.Handle:IntPtr.Zero);
        object pattern;
        if(!hit.Icon.TryGetCurrentPattern(InvokePattern.Pattern,out pattern)||cancel.IsCancellationRequested)return false;
        ((InvokePattern)pattern).Invoke();return true;
    }
    static IntPtr WindowFor(DockApp app,HashSet<uint> ids,bool hidden){
        var windows=AppWindows(hidden);IntPtr found=IntPtr.Zero;
        foreach(uint id in ids){
            IntPtr h;
            if(!windows.TryGetValue(id,out h)||!app.Matches(ExePath((int)id)))continue;
            if(!hidden)return h;
            if(found!=IntPtr.Zero||h==IntPtr.Zero)return IntPtr.Zero;
            found=h;
        }
        return found;
    }
    static bool WakeSourceVisible(Control source){
        return !source.IsDisposed&&(source is DockStrip?((DockStrip)source).Showing:source.Visible);
    }
    bool waking,trayPending;
    bool TrayHasFocus(){
        if(!trayPending)return false;
        var fg=GetForegroundWindow();
        return fg==IntPtr.Zero||fg==FindWindow("Shell_TrayWnd",null)||fg==FindWindow("NotifyIconOverflowWindow",null);
    }
    async Task<bool> Wake(DockApp app,Control source){
        if(waking)return false;
        waking=true;
        try{
            HashSet<uint> ids;
            if(!Processes(new[]{app}).TryGetValue(app.Path,out ids))return false;
            app=DockApp.Decode(app.Encode());
            if(!WakeSourceVisible(source))return false;
            if(app.TrayAction){
                if(!BindTray(app,ids))return false;
                // An icon can toggle a setting or show a menu. Never retry based on window state.
                bool sent;
                using(var cancel=new System.Threading.CancellationTokenSource(1800)){
                    var token=cancel.Token;
                    EventHandler stop=delegate{cancel.Cancel();};
                    source.Disposed+=stop;trayPending=source is DockStrip;
                    try{
                        var task=Task.Run(()=>InvokeTray(app,token));
                        sent=await Task.WhenAny(task,Task.Delay(1800))==task&&await task;
                    }finally{
                        trayPending=false;source.Disposed-=stop;cancel.Cancel();
                    }
                }
                if(sent&&source is DockStrip&&!DockClicking&&WakeSourceVisible(source))Dismiss(IntPtr.Zero);
                return sent;
            }
            var target=WindowFor(app,ids,false);
            if(target==IntPtr.Zero){
                if(app.Method==1){
                    var h=WindowFor(app,ids,true);
                    if(h==IntPtr.Zero||!ShowWindowAsync(h,9))return false;
                }else if(app.Method==3){
                    if(!File.Exists(app.Path))return false;
                    RunMode.DesktopShell().ShellExecute(app.Path,"",Path.GetDirectoryName(app.Path),"open",1);
                }else return false;
                for(int i=0;i<15&&target==IntPtr.Zero;i++){
                    await Task.Delay(80);
                    if(IsDisposed)return false;
                    if(i==6||app.Method==3)if(!Processes(new[]{app}).TryGetValue(app.Path,out ids))return false;
                    target=WindowFor(app,ids,false);
                }
            }
            if(target==IntPtr.Zero)return false;
            if(WakeSourceVisible(source)){
                if(IsIconic(target))ShowWindowAsync(target,9);
                SetForegroundWindow(target);
                if(Visible&&!DockClicking)Dismiss(target);
            }
            return true;
        }catch(Exception e){Trace.TraceWarning(e.Message);return false;}
        finally{waking=false;}
    }
}
