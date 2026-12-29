using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyInformationalVersion("1.2.32")]
[assembly: System.Reflection.AssemblyTitle("Glance")]
[assembly: System.Reflection.AssemblyProduct("Glance")]
[assembly: System.Reflection.AssemblyVersion("1.2.32.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.2.32.0")]

internal static class Glance {
    internal static readonly string Version=typeof(Glance).Assembly.GetName().Version.ToString(3);
    static Overview overview;
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    static extern uint ExtractIconEx(string path,int index,IntPtr large,out IntPtr small,uint count);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    static Icon TrayIcon() {
        IntPtr h;
        ExtractIconEx(Application.ExecutablePath,0,IntPtr.Zero,out h,1);
        if(h==IntPtr.Zero) return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        try { using(var icon=Icon.FromHandle(h)) return (Icon)icon.Clone(); }
        finally { DestroyIcon(h); }
    }
    [STAThread]
    static void Main() {
        if(!RunMode.Accept(Environment.GetCommandLineArgs()))return;
        try{Run();}
        catch(UnauthorizedAccessException){
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--background")<0)
                MessageBox.Show("权限不足。若 Glance 已在运行，请从托盘打开设置。","Glance");
        }
    }
    static void Run(){
        bool first;bool background=Array.IndexOf(Environment.GetCommandLineArgs(),"--background")>=0;
        const string signalName=@"Local\Glance_Settings26_8B2F1834";
        using(var guard=new Mutex(false,RunMode.Guard,out first)) {
            if(!first) {
                if(background)return;
                try{using(var wake=EventWaitHandle.OpenExisting(signalName)){wake.Set();}}
                catch(WaitHandleCannotBeOpenedException){MessageBox.Show("请先从托盘退出旧版程序，再启动 Glance。","Glance");}
                return;
            }
            // Keep the legacy guard for older builds that can still be launched.
            bool legacyFree;
            using(var legacy=new Mutex(false,@"Local\WinView_8B2F1834",out legacyFree)){
                if(!legacyFree){
                    if(!background)MessageBox.Show("请先退出旧版 Glance 或 WinView。","Glance");
                    return;
                }
                RunTray(background,signalName);
            }
        }
    }

    static void RunTray(bool background,string signalName){
        Preferences.Migrate();
        Application.EnableVisualStyles();
        using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,signalName)) using(overview=new Overview()) using(var art=TrayIcon())
        using(var tray=new NotifyIcon())
        using(var menu=new ContextMenu()) {
            
            string mode=RunMode.Elevated?"管理员权限":"普通权限";
            menu.MenuItems.Add("Glance "+Version+" · "+mode).Enabled=false;
            var windowHandle=overview.Handle;overview.UpdateTrayTracking();overview.Warm();overview.ScheduleRotation();
            menu.MenuItems.Add("打开设置",delegate{overview.Options();});
            var listener=ThreadPool.RegisterWaitForSingleObject(signal,delegate(object state,bool timedOut){
                try{overview.BeginInvoke(new Action(overview.Options));}catch(InvalidOperationException){}
            },null,Timeout.Infinite,false);
            menu.MenuItems.Add("-");
            menu.MenuItems.Add("退出并恢复系统快捷键",delegate { Application.ExitThread(); });
            tray.Icon=art;
            tray.Text="Glance "+Version+" · "+mode+" · 单按 Win 打开窗口概览";
            tray.ContextMenu=menu;
            tray.DoubleClick+=delegate { overview.Options(); };
            try {
                int error=KeyboardHook.Start(overview);
                if(error!=0) {
                    MessageBox.Show("无法启用 Win 键映射，错误码 "+error,"Glance");
                    return;
                }
                if(overview.taskbar.Choices!=0)overview.taskbar.Apply();
                tray.Visible=true; if(!background)overview.BeginInvoke(new Action(overview.Options));
                Application.Run();
            } finally {

                KeyboardHook.Stop();

                listener.Unregister(null);tray.Visible=false;
            }
        }
    }
}

