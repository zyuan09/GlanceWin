using System;
using System.Diagnostics;
using System.Security.Principal;
using System.Security.AccessControl;
using System.Threading;
using System.Windows.Forms;

internal static class RunMode {
    internal static readonly string Sid=WindowsIdentity.GetCurrent().User.Value;
    internal static bool Elevated {
        get {
            using(var id=WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }
    internal const string Guard=@"Local\Glance_8B2F1834";
    const string Transfer=@"Local\Glance_Transfer_";
    internal static bool Accept(string[] args){
        if(args.Length<2||args[1]!="--switch")return true;
        Guid nonce;
        if(args.Length!=5||args[2]!=Sid||!Guid.TryParseExact(args[4],"N",out nonce)||
           args[3]!=(Elevated?"admin":"standard"))return false;
        // Acknowledge only after UAC completed in the original user account.
        using(var ack=new EventWaitHandle(true,EventResetMode.ManualReset,Transfer+args[4])){
            for(int i=0;i<150;i++){
                try{using(Mutex.OpenExisting(Guard,MutexRights.Synchronize)){}}
                catch(WaitHandleCannotBeOpenedException){return true;}
                catch(UnauthorizedAccessException){}
                Thread.Sleep(40);
            }
        }
        return false;
    }
    internal static dynamic DesktopShell(){
        // Ask the interactive desktop to start a new process with the shell's token.
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application",true));
        dynamic windows=shell.Windows();
        object location=0,root=0;
        int hwnd;
        dynamic desktop=windows.FindWindowSW(ref location,ref root,8,out hwnd,1);
        if(desktop==null)throw new InvalidOperationException("无法访问当前桌面。");
        return desktop.Document.Application;
    }
    static void ViaDesktop(string args){
        DesktopShell().ShellExecute(Application.ExecutablePath,args,"","open",1);
    }
    internal static void Switch(Form owner){
        bool admin=!Elevated;
        string nonce=Guid.NewGuid().ToString("N");
        string args="--switch "+Sid+(admin?" admin ":" standard ")+nonce;
        if(MessageBox.Show(owner,"切换权限会重启 Glance。设置已自动保存。登录自启动方式保持不变。继续吗？",
            "Glance",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        try{
            if(!LaunchPeer(admin,args,nonce))throw new InvalidOperationException("新进程未能以当前账户和指定权限启动。");
            owner.BeginInvoke(new Action(Application.ExitThread));
        }catch(System.ComponentModel.Win32Exception e){
            if(e.NativeErrorCode!=1223)MessageBox.Show(owner,e.Message,"Glance");
        }catch(Exception e){
            MessageBox.Show(owner,e.Message+"\n原实例仍在运行。也可退出后"+(admin?"右键选择以管理员身份运行。":"从资源管理器双击程序。"),"Glance");
        }
    }
    internal static bool LaunchPeer(bool admin,string args,string nonce){
            if(admin){
                using(var child=Process.Start(new ProcessStartInfo(Application.ExecutablePath,args){
                    UseShellExecute=true,Verb="runas"})){}
            }else ViaDesktop(args);
            for(int i=0;i<75;i++){
                try{
                    using(var ack=EventWaitHandle.OpenExisting(Transfer+nonce,EventWaitHandleRights.Synchronize)){
                        if(ack.WaitOne(0)){
                            return true;
                        }
                    }
                }catch(WaitHandleCannotBeOpenedException){}
                Thread.Sleep(40);
            }
            return false;
    }
}
