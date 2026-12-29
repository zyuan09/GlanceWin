using System;
using System.Runtime.InteropServices;

internal sealed partial class Overview {
    // Keep the real top-level HWND, owner PID and executable for activation,
    // rules and Dock. Only grouping may use an identity supplied by the host.
    static string GroupIdentity(IntPtr window,uint pid,string path){
        bool frame=IsFrameHost(path);
        if(!frame&&!String.IsNullOrEmpty(path))return path;
        if(window==IntPtr.Zero||!SameWindow(window,pid))return "";
        string app=WindowAppId(window);
        if(!String.IsNullOrWhiteSpace(app))return "app:"+app;
        // Some hosted windows expose only the process behind their CoreWindow.
        IntPtr child=FindWindowEx(window,IntPtr.Zero,"Windows.UI.Core.CoreWindow",null);
        uint owner;
        if(child!=IntPtr.Zero&&GetWindowThreadProcessId(child,out owner)!=0&&owner!=0&&owner!=pid){
            string actual=DisplayPath((int)owner);
            if(!String.IsNullOrEmpty(actual)&&!IsFrameHost(actual))return actual;
        }
        // Do not group unrelated apps by the host process or by window caption.
        return "";
    }
    static bool IsFrameHost(string path){
        return path!=null&&path.EndsWith(@"\ApplicationFrameHost.exe",StringComparison.OrdinalIgnoreCase);
    }
    [StructLayout(LayoutKind.Sequential)]
    struct AppKey {
        public Guid format;
        public uint index;
    }
    [StructLayout(LayoutKind.Explicit,Size=24)]
    struct AppValue {
        [FieldOffset(0)]public ushort type;
        [FieldOffset(8)]public IntPtr text;
    }
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface WindowProperties {
        void GetCount(out uint count);
        void GetAt(uint index,out AppKey key);
        void GetValue(ref AppKey key,out AppValue value);
#if GLANCE_TEST
        void SetValue(ref AppKey key,ref AppValue value);
#endif
    }
    [DllImport("shell32.dll",ExactSpelling=true)]
    static extern int SHGetPropertyStoreForWindow(IntPtr hwnd,ref Guid iid,out WindowProperties properties);
    [DllImport("ole32.dll")]static extern int PropVariantClear(ref AppValue value);
    static readonly AppKey AppIdKey=new AppKey{format=new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),index=5};
    static string WindowAppId(IntPtr hwnd){
        WindowProperties properties=null;
        try{
            Guid iid=typeof(WindowProperties).GUID;
            if(SHGetPropertyStoreForWindow(hwnd,ref iid,out properties)!=0||properties==null)return null;
            var key=AppIdKey;
            AppValue value;properties.GetValue(ref key,out value);
            try{return value.type==31?Marshal.PtrToStringUni(value.text):null;}
            finally{PropVariantClear(ref value);}
        }catch(COMException){return null;}
        finally{if(properties!=null)Marshal.ReleaseComObject(properties);}
    }
}
