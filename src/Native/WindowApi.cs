using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class Overview {
    [StructLayout(LayoutKind.Sequential)]
    struct Rect {
        public int l,t,r,b;
        public Rect(Rectangle q){l=q.Left;t=q.Top;r=q.Right;b=q.Bottom;}
    }
    // dwmapi.h uses pshpack1.h. BOOL fVisible follows BYTE opacity at offset 37.
    [StructLayout(LayoutKind.Sequential,Pack=1)]
    struct Props {
        public uint flags;
        public Rect dest,src;
        public byte opacity;
        public int visible,client;
    }
    delegate bool Visitor(IntPtr h, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(Visitor visitor, IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,int cmd);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int n);
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int n);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder s,int n);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder s,int n);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int value,int n);
#if PERF_TEST
    static int registrations,releases,updates;
    [DllImport("dwmapi.dll",EntryPoint="DwmRegisterThumbnail")] static extern int NativeRegister(IntPtr target,IntPtr source,out IntPtr id);
    [DllImport("dwmapi.dll",EntryPoint="DwmUpdateThumbnailProperties")] static extern int NativeUpdate(IntPtr id,ref Props props);
    [DllImport("dwmapi.dll",EntryPoint="DwmUnregisterThumbnail")] static extern int NativeRelease(IntPtr id);
    static int DwmRegisterThumbnail(IntPtr target,IntPtr source,out IntPtr id){
        int hr=NativeRegister(target,source,out id);if(hr==0)registrations++;return hr;
    }
    static int DwmUpdateThumbnailProperties(IntPtr id,ref Props props){updates++;return NativeUpdate(id,ref props);}
    static int DwmUnregisterThumbnail(IntPtr id){releases++;return NativeRelease(id);}
#else
    [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr target,IntPtr source,out IntPtr id);
    [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr id,ref Props props);
    [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr id);
#endif
    [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr id,out Size s);
}
