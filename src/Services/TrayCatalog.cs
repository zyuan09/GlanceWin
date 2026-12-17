using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

// Optional Explorer interface. Only use its subscription methods on the UI STA.
[ComImport,Guid("D133CE13-3537-48BA-93A7-AFCD5D2053B4"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface ITrayCatalog {
    void RegisterCallback([MarshalAs(UnmanagedType.Interface)] ITrayListener sink,out ulong cookie);
    void UnregisterCallback(ulong cookie);
}
[ComVisible(true),Guid("D782CCBA-AFB0-43F1-94DB-FDA3779EACCB"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ITrayListener { void Notify(uint kind,IntPtr data); }

[ComVisible(true),ClassInterface(ClassInterfaceType.None)]
public sealed class TrayListener:ITrayListener {
    internal Action<uint,IntPtr> Receive;
    public void Notify(uint kind,IntPtr data){
        try{if(Receive!=null&&data!=IntPtr.Zero)Receive(kind,data);}
        catch(Exception){ /* Never propagate callback errors into Explorer. */ }
    }
}

internal sealed partial class Overview {
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern int RegisterWindowMessage(string name);
    static readonly int taskbarCreated=RegisterWindowMessage("TaskbarCreated");
    [StructLayout(LayoutKind.Sequential)]
    struct TrayItem {
        public IntPtr Path,Title,Icon,Window;
        public uint Preference,Id;
        public Guid Guid;
    }
    internal sealed class TrayIdentity {
        public IntPtr Window;
        public uint Id,Pid;
        public Guid Guid;
        public string Label;
        public volatile bool Removed;
        public bool Live(){
            uint pid;
            return !Removed&&GetWindowThreadProcessId(Window,out pid)!=0&&pid==Pid;
        }
    }
    readonly List<TrayIdentity> liveIcons=new List<TrayIdentity>();
    ITrayCatalog catalog;
    TrayListener listener;
    ulong subscription;
    bool subscribed;

    void TrayChanged(uint kind,IntPtr data){
        if(kind>2)return;
        var item=(TrayItem)Marshal.PtrToStructure(data,typeof(TrayItem));
        if(item.Window==IntPtr.Zero&&item.Guid==Guid.Empty)return;
        int index=liveIcons.FindIndex(i=>item.Guid!=Guid.Empty?i.Guid==item.Guid:
            i.Window==item.Window&&i.Id==item.Id);
        uint pid=0;
        bool live=kind!=2&&GetWindowThreadProcessId(item.Window,out pid)!=0;
        string label=live&&item.Title!=IntPtr.Zero?Marshal.PtrToStringUni(item.Title):null;
        if(index>=0){
            var old=liveIcons[index];
            if(kind==1&&live&&old.Window==item.Window&&old.Pid==pid&&old.Id==item.Id&&old.Guid==item.Guid&&old.Label==label)return;
            old.Removed=true;
            liveIcons.RemoveAt(index);
        }
        if(live)liveIcons.Add(new TrayIdentity{Window=item.Window,Id=item.Id,Guid=item.Guid,Pid=pid,Label=label});
    }
    // Processes() has already verified these PIDs against the configured full path.
    bool BindTray(DockApp app,HashSet<uint> ids){
        liveIcons.RemoveAll(i=>{if(i.Live())return false;i.Removed=true;return true;});
        foreach(var icon in liveIcons){
            if(!ids.Contains(icon.Pid)||!icon.Live())continue;
            if(app.Identity!=null)return false;
            app.Identity=icon;
        }
        // Never use a fallback label that belongs to a different live process.
        if(app.Identity==null||String.IsNullOrWhiteSpace(app.Identity.Label)){
            foreach(var icon in liveIcons)
                if(!ids.Contains(icon.Pid)&&TrayName(app,icon.Label)&&icon.Live())return false;
        }
        return true;
    }
    internal void UpdateTrayTracking(){
        if(Disposing||IsDisposed||!dockEnabled||!apps.Exists(a=>a.TrayAction)){
            StopTrayTracking();return;
        }
        if(catalog!=null)return;
        try{
            var layout=LocateTray();
            if(layout==null||!layout.Roots.Exists(r=>r.Region!=TrayRegion.Modern))return;
            catalog=(ITrayCatalog)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("25DEAD04-1EAC-4911-9E3A-AD0A4AB560FD")));
            listener=new TrayListener{Receive=TrayChanged};
            catalog.RegisterCallback(listener,out subscription);
            subscribed=true;
        }catch(Exception){StopTrayTracking();}
    }
    void StopTrayTracking(){
        if(listener!=null)listener.Receive=null;
        if(catalog!=null){
            try{if(subscribed)catalog.UnregisterCallback(subscription);}
            catch(COMException){}
            finally{Marshal.ReleaseComObject(catalog);}
        }
        subscribed=false;catalog=null;listener=null;
        foreach(var icon in liveIcons)icon.Removed=true;
        liveIcons.Clear();
    }
}
