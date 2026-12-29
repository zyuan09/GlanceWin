using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

internal static partial class EdgeDevices {
    [ComImport,Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Topology {
        void Count(out uint count);
        void GetConnector(uint index,out Connector connector);
    }
    [ComImport,Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Connector {
        void GetTypeId();void GetDataFlow();void ConnectTo();void Disconnect();
        void IsConnected();void GetConnectedTo();void GetConnectorIdConnectedTo();
        void GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)]out string id);
    }
    [StructLayout(LayoutKind.Sequential)]
    struct KsProperty {public Guid set;public uint id,flags;}
    [ComImport,Guid("28F54685-06FD-11D2-B27A-00A0C9223196"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface KsControl {
        void KsProperty(ref KsProperty property,uint length,IntPtr data,uint size,out uint returned);
    }
    static string ContainerId(Properties store){
        var key=new EdgePropertyKey{format=new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"),index=2};
        Variant v;
        try{store.Read(ref key,out v);}catch(COMException){return null;}
        try{
            if(v.type!=72||v.ptr==IntPtr.Zero)return null;
            Guid g=(Guid)Marshal.PtrToStructure(v.ptr,typeof(Guid));
            return g==Guid.Empty?null:g.ToString("N");
        }finally{PropVariantClear(ref v);}
    }
    // The audio endpoint itself has a generic MMDevice ID. Its adapter identifies
    // the Bluetooth transport even when the headset is currently unplugged.
    static string BluetoothFilter(Device d){
        Guid iid=typeof(Topology).GUID;
        object graph=null;Connector plug=null;
        try{
            d.Activate(ref iid,23,IntPtr.Zero,out graph);
            ((Topology)graph).GetConnector(0,out plug);
            string id;plug.GetDeviceIdConnectedTo(out id);
            if(String.IsNullOrEmpty(id))return null;
            foreach(string prefix in new[]{"BTHENUM","BTHHFENUM","BTHA2DP","BTHLEAUDIO"})
                if(id.IndexOf(prefix,StringComparison.OrdinalIgnoreCase)>=0)return id;
            return null;
        }finally{
            if(plug!=null)Marshal.ReleaseComObject(plug);
            if(graph!=null)Marshal.ReleaseComObject(graph);
        }
    }
    internal static List<Output> GroupBluetooth(List<Output> devices){
        var groups=new Dictionary<string,Output>(StringComparer.OrdinalIgnoreCase);
        foreach(var d in devices){
            var id=d.colorId??d.id;
            Output prior;
            // Prefer stereo music over the hands-free call endpoint.
            if(!groups.TryGetValue(id,out prior)||(prior.headset&&!d.headset)||
                (prior.headset==d.headset&&!prior.connected&&d.connected))groups[id]=d;
        }
        return new List<Output>(groups.Values);
    }
#if GLANCE_TEST
    internal static List<Output> testBluetooth;
    internal static Action<Output> testConnect;
#endif
    static void Reconnect(Output target){
#if GLANCE_TEST
        if(testConnect==null)throw new InvalidOperationException();
        testConnect(target);
#else
        Enumerator devices=null;Device adapter=null;object control=null;
        try{
            devices=CreateEnumerator();devices.GetDevice(target.filter,out adapter);
            var iid=typeof(KsControl).GUID;
            adapter.Activate(ref iid,23,IntPtr.Zero,out control);
            // KSPROPSETID_BtAudio / KSPROPERTY_ONESHOT_RECONNECT / KSPROPERTY_TYPE_GET
            var property=new KsProperty{set=new Guid("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D"),id=0,flags=1};
            uint returned;
            ((KsControl)control).KsProperty(ref property,(uint)Marshal.SizeOf(typeof(KsProperty)),IntPtr.Zero,0,out returned);
        }finally{
            if(control!=null)Marshal.ReleaseComObject(control);
            if(adapter!=null)Marshal.ReleaseComObject(adapter);
            if(devices!=null)Marshal.ReleaseComObject(devices);
        }
#endif
    }
    static bool Ready(Output target){
#if GLANCE_TEST
        return target.connected;
#else
        Enumerator devices=null;Device device=null;
        try{
            devices=CreateEnumerator();devices.GetDevice(target.id,out device);
            int state;device.GetState(out state);return state==1;
        }catch(COMException){return false;}
        finally{
            if(device!=null)Marshal.ReleaseComObject(device);
            if(devices!=null)Marshal.ReleaseComObject(devices);
        }
#endif
    }
    internal static async Task<bool> ConnectBluetooth(Output target,CancellationToken cancel){
        cancel.ThrowIfCancellationRequested();
        if(!Ready(target)){
            Reconnect(target);
            for(int i=0;i<40&&!Ready(target);i++)await Task.Delay(250,cancel).ConfigureAwait(false);
        }
        cancel.ThrowIfCancellationRequested();
        return Ready(target);
    }
}