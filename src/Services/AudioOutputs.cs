using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32;

[ComVisible(true),Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IOutputEvents {
    void State(IntPtr id,int state);
    void Added(IntPtr id);
    void Removed(IntPtr id);
    void DefaultChanged(int flow,int role,IntPtr id);
    void PropertyChanged(IntPtr id,EdgePropertyKey key);
}
[StructLayout(LayoutKind.Sequential)]
public struct EdgePropertyKey { public Guid format;public uint index; }

internal static partial class EdgeDevices {
    static Enumerator CreateEnumerator(){
        return (Enumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
    }
    [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
    internal sealed class Watcher:IOutputEvents,IDisposable {
        Enumerator devices;
        Action notify;
        public Watcher(Action refresh){
            notify=refresh;
            try{devices=CreateEnumerator();devices.RegisterEndpointNotificationCallback(this);}
            catch(Exception){Dispose();}
        }
        void Changed(){var callback=notify;if(callback!=null)callback();}
        public void State(IntPtr id,int state){Changed();}
        public void Added(IntPtr id){Changed();}
        public void Removed(IntPtr id){Changed();}
        public void DefaultChanged(int flow,int role,IntPtr id){if(flow==0&&role==1)Changed();}
        public void PropertyChanged(IntPtr id,EdgePropertyKey key){}
        public void Dispose(){
            notify=null;
            if(devices==null)return;
            try{devices.UnregisterEndpointNotificationCallback(this);}catch(COMException){}
            finally{Marshal.ReleaseComObject(devices);devices=null;}
        }
    }
    [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Collection {
        void Count(out int count);
        void Item(int index,out Device device);
    }
    [StructLayout(LayoutKind.Explicit,Size=24)]
    struct Variant {
        [FieldOffset(0)]public ushort type;
        [FieldOffset(8)]public IntPtr ptr;
    }
    [DllImport("ole32.dll")]static extern int PropVariantClear(ref Variant value);
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Properties {
        void Count(out int count);
        void KeyAt(int index,out EdgePropertyKey key);
        void Read(ref EdgePropertyKey key,out Variant value);
    }
    [ComImport,Guid("F8679F50-850A-41CF-9C72-430F290290C8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Policy {
        // Unused IPolicyConfig vtable entries preceding SetDefaultEndpoint.
        void GetMixFormat();void GetDeviceFormat();void ResetDeviceFormat();void SetDeviceFormat();
        void GetProcessingPeriod();void SetProcessingPeriod();void GetShareMode();void SetShareMode();
        void GetPropertyValue();void SetPropertyValue();
        void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)]string id,int role);
    }
    internal sealed class Output {
        internal string id,name,filter,colorId,containerKey;
        internal bool connected,headset;
        internal int slot;
    }
    static string Name(Device device,out string container){
        container=null;
        Properties store=null;
        try{
            device.OpenPropertyStore(0,out store);
            container=ContainerId(store);
            var key=new EdgePropertyKey{format=new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),index=14};
            Variant v;store.Read(ref key,out v);
            try{return v.type==31?Marshal.PtrToStringUni(v.ptr):null;}
            finally{PropVariantClear(ref v);}
        }finally{if(store!=null)Marshal.ReleaseComObject(store);}
    }
    internal static List<Output> Outputs(bool bluetooth=false){
#if GLANCE_TEST
        if(bluetooth&&testBluetooth!=null)return testBluetooth;
        if(!bluetooth&&testOutputs!=null)return testOutputs;
#endif
        var result=new List<Output>();
        Enumerator devices=null;Collection collection=null;
        try{
            devices=CreateEnumerator();devices.EnumAudioEndpoints(0,bluetooth?9:1,out collection);
            int count;collection.Count(out count);
            for(int i=0;i<count;i++){
                Device d=null;
                try{
                    collection.Item(i,out d);
                    string id;d.GetId(out id);
                    string filter=bluetooth?BluetoothFilter(d):null;
                    if(bluetooth&&filter==null)continue;
                    string container;
                    var output=new Output{id=id,name=Name(d,out container)??"音频输出设备",filter=filter};
                    output.containerKey=container==null?null:"bluetooth-"+container;
                    if(bluetooth){
                        int state;d.GetState(out state);
                        output.connected=state==1;
                        output.headset=filter.IndexOf("BTHHF",StringComparison.OrdinalIgnoreCase)>=0;
                        output.colorId=output.containerKey;
                    }
                    result.Add(output);
                }catch(COMException){}
                finally{if(d!=null)Marshal.ReleaseComObject(d);}
            }
        }finally{
            if(collection!=null)Marshal.ReleaseComObject(collection);
            if(devices!=null)Marshal.ReleaseComObject(devices);
        }
        if(bluetooth)result=GroupBluetooth(result);
        AssignSlots(result);
        return result;
    }
    // Stable FNV-1a palette seed. Reserve slots for disconnected devices as well.
    static readonly object colorLock=new object();
    internal static void AssignSlots(List<Output> list){
        lock(colorLock)AssignColors(list);
    }
    static void AssignColors(List<Output> list){
        list.Sort((a,b)=>StringComparer.Ordinal.Compare(a.id,b.id));
        var used=new HashSet<int>();
        RegistryKey key=null;
        try{
            try{key=Registry.CurrentUser.CreateSubKey(Preferences.Path+@"\AudioColors");}catch(UnauthorizedAccessException){}
            if(key!=null)foreach(string name in key.GetValueNames()){
                object n=key.GetValue(name);if(n is int&&(int)n>=0)used.Add((int)n);
            }
            foreach(var output in list){
                var identity=output.colorId??output.id;
                object saved=key==null?null:key.GetValue(identity)??key.GetValue(output.id);
                if(saved is int&&(int)saved>=0){output.slot=(int)saved;
                    if(identity!=output.id){
                        if(key.GetValue(identity)==null)key.SetValue(identity,output.slot);
                        if(!Object.Equals(key.GetValue(output.id),saved))key.SetValue(output.id,output.slot);
                    }
                    continue;
                }
                uint hash=2166136261;
                foreach(char c in identity)hash=unchecked((hash^c)*16777619);
                int start=(int)(hash%12),slot=start;
                for(int i=1;!used.Add(slot);i++)slot=i/12*12+(start+i)%12;
                output.slot=slot;
                if(key!=null){key.SetValue(output.id,slot);if(identity!=output.id)key.SetValue(identity,slot);}
            }
        }finally{if(key!=null)key.Dispose();}
        list.Sort((a,b)=>a.slot.CompareTo(b.slot));
    }
    internal static void SelectOutput(string id){
#if GLANCE_TEST
        if(testOutputs!=null)testDefault=id;
#else
        Policy policy=null;
        try{
            policy=(Policy)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")));
            policy.SetDefaultEndpoint(id,1);
            policy.SetDefaultEndpoint(id,0);
        }finally{if(policy!=null)Marshal.ReleaseComObject(policy);}
#endif
    }
#if GLANCE_TEST
    internal static List<Output> testOutputs;
    internal static string testDefault;
#endif
}
