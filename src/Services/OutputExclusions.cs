using System;
using System.Collections.Generic;
using Microsoft.Win32;

internal sealed class OutputExclusions {
    const string Setting="ExcludedAudioDevices";
    readonly Dictionary<string,string> saved=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    internal int Count{get{return saved.Count;}}
    internal OutputExclusions(){
        try{
            var rows=Registry.GetValue(@"HKEY_CURRENT_USER\"+Preferences.Path,Setting,null) as string[];
            if(rows==null)return;
            foreach(string row in rows){
                int split=row.IndexOf('\t');
                if(split>0)saved[row.Substring(0,split)]=row.Substring(split+1);
            }
        }catch(Exception ex){System.Diagnostics.Trace.TraceWarning(ex.Message);}
    }
    internal bool Contains(string key){return saved.ContainsKey(key);}
    internal void Set(string key,string name,bool excluded){
        if(excluded)saved[key]=name;else saved.Remove(key);
        Save();
    }
    internal void Clear(){
        if(saved.Count==0)return;
        saved.Clear();Save();
    }
    void Save(){
        var rows=new List<string>();
        foreach(var pair in saved)rows.Add(pair.Key+"\t"+pair.Value);
        Preferences.Save(Setting,rows.ToArray());
    }
    // Ordinary endpoints may share a sound card. Only Bluetooth rows are
    // stored by container so stereo and hands-free follow the same choice.
    bool Hidden(EdgeDevices.Output d){
        return Contains(d.id)||(d.colorId!=null&&Contains(d.colorId))||
            (d.containerKey!=null&&Contains(d.containerKey));
    }
    internal List<EdgeDevices.Output> Visible(List<EdgeDevices.Output> all){
        if(all==null||saved.Count==0)return all;
        return all.FindAll(d=>!Hidden(d));
    }
    internal sealed class Row{
        internal string key,name,kind,state;
        internal int slot=-1;
    }
    internal List<Row> Catalog(List<EdgeDevices.Output> outputs,List<EdgeDevices.Output> bluetooth){
        var result=new List<Row>();
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var bluetoothEndpoints=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var d in bluetooth){
            bluetoothEndpoints.Add(d.id);
            string id=d.colorId??d.id;
            if(!seen.Add(id))continue;
            result.Add(new Row{key=id,name=d.name,kind="蓝牙音频",state=d.connected?"已连接":"未连接",slot=d.slot});
        }
        foreach(var d in outputs){
            if(bluetoothEndpoints.Contains(d.id))continue;
            // A driver can omit an already known Bluetooth endpoint from a scan.
            // Keep one checked row for the saved device in that case.
            if(d.containerKey!=null&&Contains(d.containerKey)){
                if(seen.Add(d.containerKey))
                    result.Add(new Row{key=d.containerKey,name=d.name,kind="蓝牙音频",state="已连接",slot=d.slot});
                continue;
            }
            if((d.containerKey!=null&&seen.Contains(d.containerKey))||
                (d.colorId!=null&&seen.Contains(d.colorId))||!seen.Add(d.id))continue;
            result.Add(new Row{key=d.id,name=d.name,kind="音频输出",state="可用",slot=d.slot});
        }
        foreach(var p in saved)if(!seen.Contains(p.Key))
            result.Add(new Row{key=p.Key,name=p.Value,kind=p.Key.StartsWith("bluetooth-")?"蓝牙音频":"音频输出",state="暂不可用"});
        return result;
    }
}