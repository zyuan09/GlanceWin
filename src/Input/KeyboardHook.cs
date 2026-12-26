using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal static class KeyboardHook {
    const int Left=0x5B, Right=0x5C, Tab=9;
    static int physical;
    internal static bool Repeat(int vk,bool down,bool injected,bool asyncHeld) {
        if(injected) return false;
        int bit=vk==Left ? 1 : 2;
        bool seen=(physical & bit)!=0;
        if(down) physical|=bit;
        else physical&=~bit;
        // Async state alone can be stale. A real release always ends a press.
        return down && seen && asyncHeld;
    }
    internal static IntPtr Bypass;
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    static bool Native(){var h=Interlocked.CompareExchange(ref Bypass,IntPtr.Zero,IntPtr.Zero);return h!=IntPtr.Zero&&GetForegroundWindow()==h;}
    static int candidate;
    static IntPtr keyboard, mouse;
    static readonly Hook keyProc=Keyboard, mouseProc=Mouse;
    delegate IntPtr Hook(int code, IntPtr message, IntPtr data);

    [StructLayout(LayoutKind.Sequential)]
    struct Key {
        public ushort vk, scan;
        public uint flags, time;
        public UIntPtr extra;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct MouseData {
        public int x,y;
        public uint data,flags,time;
        public UIntPtr extra;
    }
    [StructLayout(LayoutKind.Explicit)]
    struct Payload {
        [FieldOffset(0)] public Key key;
        [FieldOffset(0)] public MouseData mouse;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Input {
        public uint type;
        public Payload payload;
        public Input(int vk, uint flags) {
            this=default(Input);
            type=1;
            payload.key.vk=(ushort)vk;
            payload.key.flags=flags;
            payload.key.scan=(ushort)(vk==Tab ? 15 : vk);
        }
    }
    static readonly int size=Marshal.SizeOf(typeof(Input));
    [DllImport("user32.dll",SetLastError=true)]
    static extern IntPtr SetWindowsHookEx(int id, Hook handler, IntPtr module, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h,int code,IntPtr msg,IntPtr data);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint count,Input[] inputs,int length);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
    static readonly IntPtr module=GetModuleHandle(null);

    // The low-level hook runs before Windows updates the asynchronous key state.
 static readonly bool[] physicalKeys=new bool[256];
 static readonly byte[] pendingKeys=new byte[256];
 static readonly int[] checkKeys={1,2,4,5,6,16,17,18,Left,Right,160,161,162,163,164,165};
 static int heldCount;
 internal static void Track(int k,bool down,bool injected){
     if(injected||k<=0||k>=255||k==Left||k==Right||physicalKeys[k]==down)return;
     physicalKeys[k]=down;
     if(down)pendingKeys[heldCount++]=(byte)k;
     else for(int j=heldCount-1;j>=0;j--)if(pendingKeys[j]==k){pendingKeys[j]=pendingKeys[--heldCount];break;}
 }
 internal static string Classify(int k,bool observed){
     if(k==1||k==2||k==4||k==5||k==6)return "mouse";
     if(k==16||k==17||k==18||k==91||k==92||k>=160&&k<=165)return "modifier";
     return observed?"physical":"none";
 }
 static bool OtherHeld(int win){
     foreach(int k in checkKeys)if(k!=win && GetAsyncKeyState(k)<0)return true;
     for(int j=heldCount-1;j>=0;j--){
         int k=pendingKeys[j];
         if(GetAsyncKeyState(k)<0)return true;
         physicalKeys[k]=false;pendingKeys[j]=pendingKeys[--heldCount];
     }
     return false;
 }
    internal static bool Step(ref int pending,int key,bool down,bool repeat,bool blocked) {
        if(key!=Left && key!=Right) { pending=0; return false; }
        if(down) {
            if(!repeat) pending=blocked ? 0 : key;
            else if(pending!=key || blocked) pending=0;
            return false;
        }
        bool fire=pending==key && !blocked;
        pending=0;
        return fire;
    }
    static void StopMouse() {
        if(mouse!=IntPtr.Zero) {
            UnhookWindowsHookEx(mouse);
            mouse=IntPtr.Zero;
        }
    }
    static IntPtr Mouse(int code,IntPtr msg,IntPtr data) {
        if(code>=0 && msg.ToInt32()!=0x200) {
            candidate=0;
            StopMouse();
        }
        return CallNextHookEx(IntPtr.Zero,code,msg,data);
    }
    static IntPtr hostWindow;
    static Input[] Mask(int win){
        var down=new Input(0xE8,0);var up=new Input(0xE8,2);
        down.payload.key.scan=up.payload.key.scan=0;
        return new Input[]{down,up,new Input(win,3)};
    }
    static readonly Input[] leftMask=Mask(Left),rightMask=Mask(Right);
    static bool Finish(int win) {
        Input[] keys=win==Left ? leftMask : rightMask;
        uint sent=SendInput(3,keys,size);
        if(sent==1) SendInput(1,new Input[]{keys[1]},size);
        if(sent!=3)return false;
        if(!stopping)PostMessage(hostWindow,RequestMessage,IntPtr.Zero,IntPtr.Zero);
        return true;
    }
    internal enum AltMode { SystemDefault, Glance, Block }
    internal enum AltAction { Pass, Consume, BeginNext, BeginPrevious, Next, Previous, Commit, Cancel }
    internal static volatile AltMode Mode;
    internal const int AltMessage=RequestMessage+1;
    internal sealed class AltSequence {
        bool tab,escape,active;
        internal AltAction Step(int key,bool down,bool alt,bool shift,bool excluded,AltMode mode){
            if(key==Tab){
                if(!down){
                    if(!tab)return AltAction.Pass;
                    tab=false;return AltAction.Consume;
                }
                if(tab&&!alt)return AltAction.Consume;
                if(!alt||excluded||mode==AltMode.SystemDefault)
                    return tab?AltAction.Consume:AltAction.Pass;
                tab=true;
                if(mode==AltMode.Block)return AltAction.Consume;
                if(active)return shift?AltAction.Previous:AltAction.Next;
                active=true;return shift?AltAction.BeginPrevious:AltAction.BeginNext;
            }
            if(key==27){
                if(escape){escape=down;return AltAction.Consume;}
                if(active&&down){active=false;escape=true;return AltAction.Cancel;}
            }
            if(active&&!down&&(key==18||key==164||key==165)&&!alt){
                active=false;return AltAction.Commit;
            }
            return AltAction.Pass;
        }
    }
    static AltSequence sequence=new AltSequence();
    static bool HandleAlt(int vk,bool down,int flags){
        if(vk!=Tab&&vk!=27&&vk!=18&&vk!=164&&vk!=165)return false;
        bool alt=vk==Tab?(flags&32)!=0:
            !down&&((vk==164&&GetAsyncKeyState(165)<0)||(vk==165&&GetAsyncKeyState(164)<0));
        bool chord=vk==Tab&&down&&alt;
        var action=sequence.Step(vk,down,alt,chord&&GetAsyncKeyState(16)<0,
            chord&&(Native()||GetAsyncKeyState(17)<0||GetAsyncKeyState(Left)<0||GetAsyncKeyState(Right)<0),Mode);
        if(action==AltAction.Pass)return false;
        // Alt itself always reaches the foreground app. Mask its menu accelerator.
        if(chord&&action!=AltAction.Next&&action!=AltAction.Previous){
            if(SendInput(2,leftMask,size)==1)SendInput(1,new Input[]{leftMask[1]},size);
        }
        if(action!=AltAction.Consume)PostMessage(hostWindow,AltMessage,(IntPtr)(int)action,IntPtr.Zero);
        return action!=AltAction.Commit;
    }
    static IntPtr Keyboard(int code,IntPtr msg,IntPtr data) {
        if(code>=0&&!stopping) {
            int vk=Marshal.ReadInt32(data);
            int flags=Marshal.ReadInt32(data,8);
            bool win=vk==Left || vk==Right;
            bool down=(flags&128)==0;
            Track(vk,down,(flags&16)!=0);
            if((flags&16)==0&&HandleAlt(vk,down,flags)){
                candidate=0;StopMouse();return new IntPtr(1);
            }
            if(!win && candidate==0)return CallNextHookEx(IntPtr.Zero,code,msg,data);
            bool repeat=win && Repeat(vk,down,(flags&16)!=0,down && GetAsyncKeyState(vk)<0);
            bool blocked=win && ((flags&16)!=0 || Native() || OtherHeld(vk));
            bool fire=Step(ref candidate,vk,down,repeat,blocked);
            if(candidate==0) StopMouse();
            else if(mouse==IntPtr.Zero) {
                // Observe clicks and wheel only during a possible solo press.
                mouse=SetWindowsHookEx(14,mouseProc,module,0);
                if(mouse==IntPtr.Zero) {candidate=0;}
            }
            if(fire && Finish(vk)) return new IntPtr(1);
        }
        return CallNextHookEx(IntPtr.Zero,code,msg,data);
    }
    internal const int RequestMessage=0x8000+0x426;
    const int Quit=0x12;
    static Thread worker;
    static volatile bool stopping;
    static uint threadId;
    static int error;
    [StructLayout(LayoutKind.Sequential)]
    struct MessageData {
        public IntPtr hwnd;
        public uint msg;
        public UIntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public Point pt;
        public uint reserved;
    }
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll",EntryPoint="PeekMessageW")] static extern bool PeekMessage(out MessageData m,IntPtr h,uint a,uint b,uint flags);
    [DllImport("user32.dll",EntryPoint="GetMessageW")] static extern int GetMessage(out MessageData m,IntPtr h,uint a,uint b);
    [DllImport("user32.dll",EntryPoint="PostThreadMessageW")] static extern bool PostThreadMessage(uint id,int msg,IntPtr w,IntPtr l);
    [DllImport("user32.dll",EntryPoint="PostMessageW")] static extern bool PostMessage(IntPtr h,int msg,IntPtr w,IntPtr l);

    internal static int Start(Overview host){
        if(worker!=null)throw new InvalidOperationException("Listener already active");
        hostWindow=host.Handle;
        stopping=false;error=0;
        using(var ready=new ManualResetEvent(false)){
            worker=new Thread(new ThreadStart(delegate{Listen(ready);}));
            worker.Name="Glance input";worker.IsBackground=true;
            worker.Start();ready.WaitOne();
        }
        return error;
    }
    static void Listen(ManualResetEvent ready){
        MessageData msg;
        try{
            try{
                threadId=GetCurrentThreadId();
                // Create the queue before publishing readiness. The UI never waits for key events.
                PeekMessage(out msg,IntPtr.Zero,0,0,0);
                keyboard=SetWindowsHookEx(13,keyProc,module,0);
                if(keyboard==IntPtr.Zero)error=Math.Max(1,Marshal.GetLastWin32Error());
            }catch(Exception ex){error=ex.HResult;}
            finally{ready.Set();}
            if(error!=0)return;
            // Low-level hook callbacks are delivered by GetMessage on this thread.
            while(!stopping&&GetMessage(out msg,IntPtr.Zero,0,0)>0){
#if LISTENER_TEST
                if(msg.msg==RequestMessage)Probe.Set();
#endif
            }
        }finally{
            if(keyboard!=IntPtr.Zero)UnhookWindowsHookEx(keyboard);
            keyboard=IntPtr.Zero;StopMouse();
            physical=candidate=heldCount=0;sequence=new AltSequence();
            Array.Clear(physicalKeys,0,physicalKeys.Length);
            Array.Clear(pendingKeys,0,pendingKeys.Length);
        }
    }
#if LISTENER_TEST
    internal static readonly AutoResetEvent Probe=new AutoResetEvent(false);
    internal static bool Ping(){return PostThreadMessage(threadId,RequestMessage,IntPtr.Zero,IntPtr.Zero);}
#endif
    internal static void Stop(){
        if(worker==null)return;
        stopping=true;
        if(worker.IsAlive)PostThreadMessage(threadId,Quit,IntPtr.Zero,IntPtr.Zero);
        if(!worker.Join(2000)){Trace.TraceWarning("Listener shutdown timed out");return;}
        worker=null;hostWindow=IntPtr.Zero;threadId=0;
    }
}

