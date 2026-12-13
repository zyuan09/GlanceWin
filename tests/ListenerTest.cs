using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
class ListenerTest {
    static object Read(string field){
        return typeof(KeyboardHook).GetField(field,BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);
    }
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [STAThread] static int Main(){
        using(var host=new Overview()){
            for(int i=0;i<5;i++){
                try{
                    int result=KeyboardHook.Start(host);
                    if(result!=0){Console.WriteLine("Hook error "+result);return 1;}
                    if((uint)Read("threadId")==GetCurrentThreadId())return 2;
#if LISTENER_TEST
                    for(int j=0;j<20;j++)if(!KeyboardHook.Ping()||!KeyboardHook.Probe.WaitOne(500))return 5;
#endif
                    Thread.Sleep(75);
                    if(!((Thread)Read("worker")).IsAlive)return 3;
                }finally{KeyboardHook.Stop();}
                if(Read("worker")!=null||(IntPtr)Read("keyboard")!=IntPtr.Zero)return 4;
            }
        }
        Console.WriteLine("5 listener start / blocked UI / stop cycles passed");
        return 0;
    }
}

