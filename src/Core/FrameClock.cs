using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed partial class Overview {
    // One outstanding UI callback. Advance the deadline, never queue missed frames.
    sealed class FrameClock:IDisposable {
        [StructLayout(LayoutKind.Explicit,Size=220)]
        struct DisplayMode {
            [FieldOffset(68)]public ushort size;
            [FieldOffset(184)]public int frequency;
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern bool EnumDisplaySettings(string name,int index,ref DisplayMode mode);
        public event EventHandler Tick;
        readonly Control owner;
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr CreateWaitableTimerEx(IntPtr attributes,string name,uint flags,uint access);
        [DllImport("kernel32.dll")]
        static extern bool SetWaitableTimer(IntPtr timer,ref long due,int period,IntPtr callback,IntPtr arg,bool resume);
        [DllImport("kernel32.dll")]static extern uint WaitForSingleObject(IntPtr handle,uint timeout);
        volatile int generation;
        string display;
        public int Hz{get;private set;}
        public FrameClock(Control owner){this.owner=owner;}
        public void ResetDisplay(){display=null;}
        public void Start(){
            Stop();
            string name=Screen.FromControl(owner).DeviceName;
            if(display!=name){
                display=name;
                var mode=new DisplayMode{size=220};
                Hz=EnumDisplaySettings(name,-1,ref mode)&&mode.frequency>=24&&mode.frequency<=500?mode.frequency:60;
            }
            int id=generation;
            double period=1000.0/Hz;
            var clock=Stopwatch.StartNew();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate{Run(id,clock,period);});
        }
        void Run(int id,Stopwatch clock,double period){
            int pending=0;
            MethodInvoker dispatch=delegate{
                try{if(id==generation&&Tick!=null)Tick(this,EventArgs.Empty);}
                finally{System.Threading.Interlocked.Exchange(ref pending,0);}
            };
            // CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_MODIFY_STATE | SYNCHRONIZE.
            // Older Windows builds fall back to a timed sleep.
            IntPtr timer=CreateWaitableTimerEx(IntPtr.Zero,null,2,0x100002);
            try{
                double next=period;
                while(id==generation){
                    double delay=next-clock.Elapsed.TotalMilliseconds;
                    if(delay>0){
                        long due=-Math.Max(1,(long)(delay*10000));
                        if(timer==IntPtr.Zero||!SetWaitableTimer(timer,ref due,0,IntPtr.Zero,IntPtr.Zero,false)||
                           WaitForSingleObject(timer,100)!=0)
                            System.Threading.Thread.Sleep(Math.Max(1,(int)Math.Round(delay)));
                    }
                    if(id!=generation)return;
                    if(System.Threading.Interlocked.Exchange(ref pending,1)==0){
                        try{owner.BeginInvoke(dispatch);}catch(InvalidOperationException){return;}
                    }
                    next=NextDeadline(next,period,clock.Elapsed.TotalMilliseconds);
                }
            }finally{if(timer!=IntPtr.Zero)CloseHandle(timer);}
        }
        public void Stop(){generation++;}
        public void Dispose(){Stop();}
    }
    internal static double NextDeadline(double last,double period,double now){
        double next=last+period;
        if(next<=now)next+=(Math.Floor((now-next)/period)+1)*period;
        return next;
    }
}
