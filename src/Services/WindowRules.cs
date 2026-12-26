using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed partial class Overview {
    [Flags] internal enum Rule { Hide=1, Native=2, Icon=4, Separate=8 }
    internal sealed class WindowRule {
        internal Rule action;
        internal bool title;
        internal string pattern;
        internal static readonly string[] Names={"隐藏窗口","保留系统快捷键","仅显示图标","不参与分组"};
        internal bool Matches(string path,string caption){
            if(title)return caption.IndexOf(pattern,StringComparison.OrdinalIgnoreCase)>=0;
            return String.Equals(pattern,path,StringComparison.OrdinalIgnoreCase)||
                String.Equals(pattern,Path.GetFileName(path),StringComparison.OrdinalIgnoreCase);
        }
        public override string ToString(){
            return Names[Array.IndexOf(new[]{Rule.Hide,Rule.Native,Rule.Icon,Rule.Separate},action)]
                +(title?"  ·  标题包含  ":"  ·  ")+pattern;
        }
    }
    readonly List<WindowRule> rules=new List<WindowRule>();
    bool nativeRules;
    void LoadRules(){
        try{
            var lines=Registry.GetValue(@"HKEY_CURRENT_USER\"+Preferences.Path,"WindowRules",null) as string[];
            if(lines==null)return;
            foreach(string line in lines){
                if(line.Length<3||"1248".IndexOf(line[0])<0||String.IsNullOrWhiteSpace(line.Substring(2)))continue;
                var r=new WindowRule{action=(Rule)(line[0]-'0'),title=line[1]=='T',pattern=line.Substring(2)};
                rules.Add(r);nativeRules|=r.action==Rule.Native;
            }
        }catch(Exception e){System.Diagnostics.Trace.TraceWarning(e.Message);}
    }
    void SaveRules(){
        var lines=rules.ConvertAll(r=>((int)r.action).ToString()+(r.title?"T":"P")+r.pattern);
        try{Registry.SetValue(@"HKEY_CURRENT_USER\"+Preferences.Path,"WindowRules",lines.ToArray(),RegistryValueKind.MultiString);}
        catch{MessageBox.Show("规则仅在本次运行期间生效，未能保存。","Glance");}
        nativeRules=rules.Exists(r=>r.action==Rule.Native);
        SetAltMode(KeyboardHook.Mode);ForgetSlots();
    }
    Rule MatchRules(string path,string caption){
        Rule result=0;
        foreach(var r in rules)if(r.Matches(path,caption))result|=r.action;
        return result;
    }
    void UpdateBypass(IntPtr h){
        KeyboardHook.Bypass=IntPtr.Zero;
        if(!nativeRules||h==IntPtr.Zero||h==Handle)return;
        uint pid;GetWindowThreadProcessId(h,out pid);
        var text=new StringBuilder(512);GetWindowText(h,text,text.Capacity);
        if((MatchRules(DisplayPath((int)pid),text.ToString())&Rule.Native)!=0)KeyboardHook.Bypass=h;
    }
}
