using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Only the Glance process loads the native layout module.
internal sealed class TaskbarExtension:IDisposable {
    internal const int Start=2,Desktop=4;
    // Bit 0 belonged to the retired width option. Keep the remaining bit assignments.
    const int Buttons=Start|Desktop;
    internal int Choices=Preferences.Read("TaskbarExtensions",0,7)&Buttons;
    internal Action Changed;
    internal string Status="未启用";
    static readonly IntPtr Zero=IntPtr.Zero;
    delegate void EventProc(IntPtr hook,uint evt,IntPtr h,int obj,int child,uint thread,uint time);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string cls,string title);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
    [DllImport("user32.dll")]static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,EventProc proc,uint pid,uint thread,uint flags);
    [DllImport("user32.dll")]static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("Glance.Taskbar.dll",CallingConvention=CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
    static extern int LayoutButtons(int flags);
    internal static bool Supported(){
        int n;
        var build=Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion","CurrentBuildNumber",null) as string;
        return Environment.Is64BitProcess&&int.TryParse(build,out n)&&n>=19041&&n<=19045;
    }
    IntPtr bar,band,tray,events;
    readonly EventProc handler;
    Timer settle;
    int burst,epoch;
    bool loaded,paused;
    internal TaskbarExtension(){handler=OnEvent;}
    internal bool Failed{get{return Status.StartsWith("应用失败",StringComparison.Ordinal);}}
    void Fail(string reason){Report("应用失败 · "+reason);}
    void Report(string value){
        if(value==Status)return;
        Status=value;if(Changed!=null)Changed();
    }
    internal void Set(int flags){
        Choices=flags&Buttons;Preferences.Save("TaskbarExtensions",Choices);Apply();
    }
    internal void Apply(){
#if GLANCE_TEST
        Report(Choices==0?"未启用":"已启用");
#else
        if(Choices==0){Dispose();Report("未启用");return;}
        if(!Supported()){Fail("仅支持 Windows 10 x64 19041–19045");return;}
        if(FindWindow("7+ Taskbar Tweaker",null)!=Zero){
            Dispose();Fail("请先退出 7+");return;
        }
        var h=FindWindow("Shell_TrayWnd",null);
        if(h!=bar)Dispose();
        if(h==Zero){Fail("未找到任务栏");return;}
        if(bar==Zero){
            uint pid;uint tid=GetWindowThreadProcessId(h,out pid);
            if(tid==0||pid==0){Fail("任务栏不可用");return;}
            bar=h;
            band=FindWindowEx(h,Zero,"ReBarWindow32",null);
            tray=FindWindowEx(h,Zero,"TrayNotifyWnd",null);
            settle=new Timer{Interval=45};
            settle.Tick+=delegate{settle.Stop();Update();};
            events=SetWinEventHook(0x8002,0x800B,Zero,handler,pid,tid,0);
            if(events==Zero){Dispose();Fail("未能监听任务栏变化");return;}
        }
        paused=false;burst=0;
        Update();
#endif
    }
    void OnEvent(IntPtr hook,uint evt,IntPtr h,int obj,int child,uint thread,uint time){
        if(settle==null||paused||h==Zero)return;
        if(obj!=0||child!=0||!(evt==0x800B&&(h==bar||h==band||h==tray)||evt==0x8002))return;
        settle.Stop();settle.Start();
    }
    void Update(){
        if(paused)return;
        if(bar==Zero||bar!=FindWindow("Shell_TrayWnd",null)){Dispose();Fail("未找到任务栏");return;}
        int now=Environment.TickCount;
        if(unchecked((uint)(now-epoch))>1500){epoch=now;burst=0;}
        if(++burst>14){paused=true;if(loaded)LayoutButtons(0);Fail("系统反复恢复布局，已暂停");return;}
        try{
            int result=LayoutButtons(Choices);loaded=true;
            if((result&8)!=0)Fail("系统未接受部分调整");
            else Report("已启用");
        }catch(Exception e){
            if(!(e is DllNotFoundException||e is BadImageFormatException||e is EntryPointNotFoundException))throw;
            Dispose();Fail("请重新安装任务栏模块");
        }
    }
    public void Dispose(){
        if(events!=Zero)UnhookWinEvent(events);
        events=Zero;
        if(settle!=null){settle.Dispose();settle=null;}
        if(loaded)LayoutButtons(0);
        loaded=false;bar=band=tray=Zero;
        GC.KeepAlive(handler);
    }
}