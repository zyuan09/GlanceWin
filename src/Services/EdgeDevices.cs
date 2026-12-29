using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Diagnostics.Eventing.Reader;

internal static partial class EdgeDevices {
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Enumerator {
        void EnumAudioEndpoints(int flow,int mask,out Collection devices);
        void GetDefaultAudioEndpoint(int flow,int role,out Device device);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)]string id,out Device device);
        void RegisterEndpointNotificationCallback(IOutputEvents callback);
        void UnregisterEndpointNotificationCallback(IOutputEvents callback);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Device {
        void Activate(ref Guid iid,uint context,IntPtr args,[MarshalAs(UnmanagedType.IUnknown)]out object instance);
        void OpenPropertyStore(int mode,out Properties properties);
        void GetId([MarshalAs(UnmanagedType.LPWStr)]out string id);
        void GetState(out int state);
    }
    [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Endpoint {
        void Register(IntPtr callback);
        void Unregister(IntPtr callback);
        void Count(out uint count);
        void SetDb(float value,IntPtr context);
        void SetScalar(float value,IntPtr context);
        void GetDb(out float value);
        void GetScalar(out float value);
        void SetChannelDb(uint index,float value,IntPtr context);
        void SetChannelScalar(uint index,float value,IntPtr context);
        void GetChannelDb(uint index,out float value);
        void GetChannelScalar(uint index,out float value);
        void SetMute(int mute,IntPtr context);
        void GetMute(out int mute);
    }
    internal struct Sound {
        internal string id;
        internal int level;
        internal bool muted,available;
    }
    internal static Sound Volume(int value,int delta,bool toggle){
#if GLANCE_TEST
        if(testOutputs!=null)return new Sound{id=testDefault,available=true,level=(testDefault=="a"?35:72)+delta,muted=toggle};
#endif
        Enumerator devices=null;Device device=null;Endpoint endpoint=null;
        try{
            devices=CreateEnumerator();
            devices.GetDefaultAudioEndpoint(0,1,out device);
            Guid iid=typeof(Endpoint).GUID;
            object instance;device.Activate(ref iid,23,IntPtr.Zero,out instance);endpoint=(Endpoint)instance;
            float level;int mute;
            endpoint.GetScalar(out level);endpoint.GetMute(out mute);
#if !GLANCE_TEST
            if(value>=0||delta!=0){
                endpoint.SetScalar(Math.Min(100,Math.Max(0,(value>=0?value:(int)Math.Round(level*100))+delta))/100f,IntPtr.Zero);
                endpoint.GetScalar(out level);
            }
            if(toggle){endpoint.SetMute(mute==0?1:0,IntPtr.Zero);endpoint.GetMute(out mute);}
#endif
            string id;device.GetId(out id);
            return new Sound{id=id,level=(int)Math.Round(level*100),muted=mute!=0,available=true};
        }catch(COMException){return new Sound();}
        finally{
            if(endpoint!=null)Marshal.ReleaseComObject(endpoint);
            if(device!=null)Marshal.ReleaseComObject(device);
            if(devices!=null)Marshal.ReleaseComObject(devices);
        }
    }

    [DllImport("wlanapi.dll")]static extern uint WlanOpenHandle(uint version,IntPtr reserved,out uint negotiated,out IntPtr client);
    [DllImport("wlanapi.dll")]static extern uint WlanCloseHandle(IntPtr client,IntPtr reserved);
    [DllImport("wlanapi.dll")]static extern uint WlanEnumInterfaces(IntPtr client,IntPtr reserved,out IntPtr list);
    [DllImport("wlanapi.dll")]static extern uint WlanGetAvailableNetworkList(IntPtr client,ref Guid id,uint flags,IntPtr reserved,out IntPtr list);
    [DllImport("wlanapi.dll")]static extern void WlanFreeMemory(IntPtr memory);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Adapter {
        internal Guid id;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)]public string description;
        internal int state;
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Network {
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)]public string profile;
        internal int length;
        [MarshalAs(UnmanagedType.ByValArray,SizeConst=32)]public byte[] ssid;
        internal int type,count,connectable,reason,phyCount;
        [MarshalAs(UnmanagedType.ByValArray,SizeConst=8)]public int[] phy;
        internal int more,signal,security,auth,cipher,flags,reserved;
    }
    // Both WLAN lists start with a DWORD count and current index.
    static IEnumerable<T> Items<T>(IntPtr list) where T:struct{
        int size=Marshal.SizeOf(typeof(T)),count=Marshal.ReadInt32(list);
        for(int i=0;i<count;i++)yield return (T)Marshal.PtrToStructure(IntPtr.Add(list,8+i*size),typeof(T));
    }
    internal sealed class Wifi {
        internal bool connected,available;
        internal string status="未检测到无线网卡";
        internal string current,failed;
        internal readonly List<string> rows=new List<string>();
    }
    static string RecentFailure(){
        try{
            var query=new EventLogQuery("Microsoft-Windows-WLAN-AutoConfig/Operational",PathType.LogName,
                "*[System[(EventID=8001 or EventID=8002) and TimeCreated[timediff(@SystemTime)<=300000]]]"){
                ReverseDirection=true};
            using(var reader=new EventLogReader(query))
            using(var record=reader.ReadEvent()){
                if(record==null||record.Id!=8002)return null;
                using(var selector=new EventLogPropertySelector(new[]{"Event/EventData/Data[@Name='SSID']"})){
                    return ((EventLogRecord)record).GetPropertyValues(selector)[0] as string;
                }
            }
        }catch(Exception){return null;}
    }
    internal static Wifi ReadWifi(bool details){
        var result=new Wifi();
        IntPtr client=IntPtr.Zero,list=IntPtr.Zero;
        try{
            uint version;
            if(WlanOpenHandle(2,IntPtr.Zero,out version,out client)!=0||
                WlanEnumInterfaces(client,IntPtr.Zero,out list)!=0){result.status="无线网络服务不可用";return result;}
            var networks=new List<Network>();
            bool denied=false;
            foreach(var adapter in Items<Adapter>(list)){
                result.available=true;result.connected|=adapter.state==1;
                if(!details)continue;
                Guid id=adapter.id;IntPtr items;
                if(WlanGetAvailableNetworkList(client,ref id,0,IntPtr.Zero,out items)!=0){denied=true;continue;}
                try{networks.AddRange(Items<Network>(items));}finally{WlanFreeMemory(items);}
            }
            if(result.available)result.status=result.connected?"已连接":"未连接";
            networks.Sort((a,b)=>((b.flags&1)*101+b.signal).CompareTo((a.flags&1)*101+a.signal));
            var seen=new HashSet<string>();
            foreach(var n in networks){
                if(n.length<1||n.length>32)continue;
                string name=Encoding.UTF8.GetString(n.ssid,0,n.length).Replace('\n',' ').Replace('\r',' ');
                if((n.flags&1)!=0)result.current=name;
                if(seen.Add(name))result.rows.Add(name);
            }
            if(details&&result.rows.Count>0)result.failed=RecentFailure();
            if(details&&result.available&&result.rows.Count==0)
                result.rows.Add(denied?"请在 Windows 中查看可用网络":"未发现可用网络");
        }catch(DllNotFoundException){result.status="系统未提供无线网络服务";}
        finally{
            if(list!=IntPtr.Zero)WlanFreeMemory(list);
            if(client!=IntPtr.Zero)WlanCloseHandle(client,IntPtr.Zero);
        }
        return result;
    }
}
