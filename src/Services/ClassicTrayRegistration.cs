using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class Overview {
    // Explorer's classic toolbar exposes the tray record through TBBUTTON.dwData.
    // Only consult the already matched button, never persist private shell data.
    static class ClassicTrayRegistration {
        [StructLayout(LayoutKind.Sequential)]
        struct Button {
            public int Bitmap,Command;
            public IntPtr StateAndStyle,Data,Text;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Registration {
            public IntPtr Window;
            public uint Id,Message,State,Version;
            public bool Matches(TrayIdentity icon){
                return Window==icon.Window&&Id==icon.Id&&Message>=0x400&&Message<=0xffff&&
                    (Version==0||Version==3||Version==4)&&(Version!=4||Id<=0xffff);
            }
        }
        [DllImport("kernel32.dll")]static extern IntPtr VirtualAllocEx(IntPtr process,IntPtr address,UIntPtr size,uint type,uint protect);
        [DllImport("kernel32.dll")]static extern bool VirtualFreeEx(IntPtr process,IntPtr address,UIntPtr size,uint type);
        [DllImport("kernel32.dll",EntryPoint="ReadProcessMemory")]static extern bool ReadButton(IntPtr process,IntPtr address,out Button button,UIntPtr size,out UIntPtr read);
        [DllImport("kernel32.dll",EntryPoint="ReadProcessMemory")]static extern bool ReadRegistration(IntPtr process,IntPtr address,out Registration item,UIntPtr size,out UIntPtr read);
        [DllImport("user32.dll",EntryPoint="SendMessageW")]static extern IntPtr GetButton(IntPtr toolbar,int message,IntPtr index,IntPtr output);
        [DllImport("user32.dll")]static extern bool AllowSetForegroundWindow(uint pid);
        [DllImport("user32.dll",EntryPoint="SendNotifyMessageW")]
        static extern bool Notify(IntPtr window,uint message,UIntPtr wp,IntPtr lp);

        // One complete sequence per Dock action. Never fall through to a second
        // dispatcher after the first notification, including partial failure.
        internal static bool Dispatch(Registration item,DockApp app,CancellationToken cancel){
            var icon=app.Identity;
            if(icon==null||!item.Matches(icon)||!icon.Live()||!app.TrayAction||
               !app.Matches(ExePath((int)icon.Pid))||cancel.IsCancellationRequested)return false;
            var point=Cursor.Position;
            uint location=unchecked((uint)((point.X&65535)|(point.Y<<16)));
            bool modern=item.Version==4;
            UIntPtr wp=(UIntPtr)(modern?location:item.Id);
            uint high=modern?item.Id<<16:0;
            AllowSetForegroundWindow(icon.Pid);
            int presses=app.Method==4?2:1;
            for(int i=0;i<presses;i++){
                if(cancel.IsCancellationRequested||!icon.Live())return false;
                uint down=i==0?0x201u:0x203u;
                if(!Notify(item.Window,item.Message,wp,new IntPtr(unchecked((int)(high|down)))))return false;
                if(!icon.Live()||!Notify(item.Window,item.Message,wp,new IntPtr(unchecked((int)(high|0x202)))))return false;
                if(item.Version>=3&&(!icon.Live()||!Notify(item.Window,item.Message,wp,new IntPtr(unchecked((int)(high|0x400))))))return false;
            }
            return true;
        }
        static int ShellBuild(){
            try{return ReadBuild();}catch(Exception){return 0;}
        }
        static int ReadBuild(){
            int build;
            var value=Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion","CurrentBuildNumber",null) as string;
            return int.TryParse(value,out build)?build:0;
        }
        static readonly int build=ShellBuild();
        static int busy;
        internal static bool TryGet(TrayLayout layout,TrayMatch match,DockApp app,out Registration item){
            item=new Registration();
            var icon=app.Identity;
            if(icon==null||!icon.Live()||match.Root.Region==TrayRegion.Modern||
               IntPtr.Size!=8||build<19041||
               build>19045)return false;
            uint shell,owner;
            var bar=match.Root.Handle;
            if(GetWindowThreadProcessId(GetShellWindow(),out shell)==0||shell!=layout.Pid||
               GetWindowThreadProcessId(bar,out owner)==0||owner!=shell||!app.Matches(ExePath((int)icon.Pid)))return false;
            if(Interlocked.Exchange(ref busy,1)!=0)return false;
            IntPtr process=IntPtr.Zero,buffer=IntPtr.Zero;
            try{
                // TB_GETBUTTON needs an output buffer in the toolbar's address space.
                // VM_OPERATION | VM_READ only. Synchronous call keeps it valid until return.
                process=OpenProcess(0x18,false,(int)shell);
                if(process==IntPtr.Zero)return false;
                var bytes=(UIntPtr)Marshal.SizeOf(typeof(Button));
                buffer=VirtualAllocEx(process,IntPtr.Zero,bytes,0x3000,4);
                if(buffer==IntPtr.Zero||GetButton(bar,0x417,(IntPtr)match.Index,buffer)==IntPtr.Zero)return false;
                Button b;UIntPtr read;
                if(!ReadButton(process,buffer,out b,bytes,out read)||read!=bytes||b.Data==IntPtr.Zero)return false;
                bytes=(UIntPtr)Marshal.SizeOf(typeof(Registration));
                return ReadRegistration(process,b.Data,out item,bytes,out read)&&read==bytes&&item.Matches(icon)&&icon.Live();
            }finally{
                if(buffer!=IntPtr.Zero)VirtualFreeEx(process,buffer,UIntPtr.Zero,0x8000);
                if(process!=IntPtr.Zero)CloseHandle(process);
                Interlocked.Exchange(ref busy,0);
            }
        }
    }
}
