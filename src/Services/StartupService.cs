using System.Collections.Generic;
using Microsoft.Win32;
using System.Diagnostics;
using System.Text;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal static class StartupService {
    const string Marker="Glance / Task View / user logon v1";
    static readonly string Sid=RunMode.Sid;
    static readonly string TaskName="Glance-"+Sid;
    // Keep the dynamic binder off the ordinary settings startup path.
    static object ReadCom(object target,string member,params object[] values){
        return target.GetType().InvokeMember(member,System.Reflection.BindingFlags.GetProperty|
            System.Reflection.BindingFlags.InvokeMethod,null,target,values);
    }
    static string ReadStartup(){
        var refs=new List<object>();
        try{
            object service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));refs.Add(service);
            ReadCom(service,"Connect");
            object folder=ReadCom(service,"GetFolder",@"\");refs.Add(folder);
            object task;
            try{task=ReadCom(folder,"GetTask",TaskName);}
            catch(Exception ex){if(ex.GetBaseException().HResult==unchecked((int)0x80070002))return null;throw;}
            refs.Add(task);
            object def=ReadCom(task,"Definition");refs.Add(def);
            object info=ReadCom(def,"RegistrationInfo");refs.Add(info);
            object actions=ReadCom(def,"Actions");refs.Add(actions);
            if((string)ReadCom(info,"Description")!=Marker||(int)ReadCom(actions,"Count")!=1)throw new InvalidOperationException();
            object action=ReadCom(actions,"Item",1);refs.Add(action);
            if((int)ReadCom(action,"Type")!=0||(string)ReadCom(action,"Arguments")!="--background")throw new InvalidOperationException();
            return (bool)ReadCom(task,"Enabled")?(string)ReadCom(action,"Path"):"";
        }finally{for(int i=refs.Count-1;i>=0;i--)if(Marshal.IsComObject(refs[i]))Marshal.ReleaseComObject(refs[i]);}
    }
    static dynamic Scheduler(){
        dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
        service.Connect();
        return service;
    }
    static string RegisteredPath(dynamic folder){
        dynamic task;
        try {task=folder.GetTask(TaskName);}
        catch(Exception ex){if(ex.HResult==unchecked((int)0x80070002))return null;throw;}
        dynamic def=task.Definition;
        if(def.RegistrationInfo.Description!=Marker || def.Actions.Count!=1 || def.Actions[1].Type!=0 || def.Actions[1].Arguments!="--background")
            throw new InvalidOperationException("检测到其他同名任务，未作更改。");
        return task.Enabled ? (string)def.Actions[1].Path : "";
    }
    static bool Current(string path){
        return String.Equals(path,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase);
    }
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName="Glance.Overview";
    const string Suffix="\" --background --standard";
    internal static string StandardCommand(string path){
        if(String.IsNullOrEmpty(path)||path.IndexOf('"')>=0)throw new InvalidOperationException("路径无效。");
        string command="\""+path+Suffix;
        if(command.Length>260)throw new InvalidOperationException("程序路径过长，请移到更短的路径。");
        return command;
    }
    internal static string ParseStandard(string command){
        if(command==null)return null;
        if(command.StartsWith("\"")&&command.EndsWith(Suffix,StringComparison.Ordinal)&&command.Length>1+Suffix.Length){
            string path=command.Substring(1,command.Length-1-Suffix.Length);
            if(path.IndexOf('"')<0&&System.IO.Path.IsPathRooted(path))return path;
        }
        throw new InvalidOperationException("同名启动项由其他程序使用，未更改。");
    }
    static string ReadStandard(){
        using(var key=Registry.CurrentUser.OpenSubKey(RunKey)){
            if(key==null)return null;
            object raw=key.GetValue(RunName,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
            if(raw!=null&&!(raw is string))throw new InvalidOperationException("启动项类型不匹配。");
            return ParseStandard((string)raw);
        }
    }
    static void Standard(bool enable){
        using(var key=Registry.CurrentUser.CreateSubKey(RunKey)){
            if(enable)key.SetValue(RunName,StandardCommand(Application.ExecutablePath),RegistryValueKind.String);
            else key.DeleteValue(RunName,false);
        }
        string after=ReadStandard();
        if(enable?!Current(after):after!=null)throw new InvalidOperationException("未能核验普通自启动。");
    }
    static void Enhanced(bool enable){
        if(!RunMode.Elevated)throw new InvalidOperationException("请切到增强模式后管理此项。");
        dynamic service=Scheduler();
        dynamic folder=service.GetFolder(@"\");
        string path=RegisteredPath(folder);
        if(!enable){
            if(path!=null)folder.DeleteTask(TaskName,0);
        }else{
            string issue=StartupSafety.Problem(Application.ExecutablePath);
            if(issue!=null)throw new InvalidOperationException(issue+
                "\n建议由管理员安装到 Program Files 下的受保护目录，或使用普通模式。");
            dynamic def=service.NewTask(0);
            def.RegistrationInfo.Description=Marker;
            def.Principal.UserId=Sid;
            def.Principal.LogonType=3;
            def.Principal.RunLevel=1;
            def.Settings.DisallowStartIfOnBatteries=false;
            def.Settings.StopIfGoingOnBatteries=false;
            def.Settings.ExecutionTimeLimit="PT0S";
            dynamic trigger=def.Triggers.Create(9);
            trigger.UserId=Sid;
            dynamic action=def.Actions.Create(0);
            action.Path=Application.ExecutablePath;action.Arguments="--background";
            folder.RegisterTaskDefinition(TaskName,def,path==null?2:4,Sid,null,3);
        }
        string after=RegisteredPath(folder);
        if(enable?!Current(after):after!=null)throw new InvalidOperationException("未能核验增强自启动。");
    }
    internal static string Label(string high,string basic,bool admin){
        if(high!=null&&basic!=null)return "清理重复的普通启动项";
        if(high!=null&&!admin)return "管理增强自启动（需增强模式）";
        string path=high??basic;
        string mode=(high!=null||(basic==null&&admin))?"增强":"普通";
        if(path==null)return "开启登录自启动 · "+mode;
        return Current(path)?"关闭登录自启动 · "+mode:"更新登录自启动 · "+mode;
    }
    internal static void RefreshStartup(Button button){
        try{button.Text=Label(ReadStartup(),ReadStandard(),RunMode.Elevated);}
        catch{button.Text="检查登录自启动状态…";}
        button.Enabled=true;
    }
    internal static void ToggleStartup(Button button){
        try{
            string high=ReadStartup(),basic=ReadStandard();
            bool admin=RunMode.Elevated;
            if(high!=null&&basic==null&&!admin){
                MessageBox.Show("当前已存在增强启动任务，请先切换至增强模式进行管理。","Glance");return;
            }
            bool both=high!=null&&basic!=null;
            bool privileged=!both&&(high!=null||(basic==null&&admin));
            bool enable=!both&&!Current(high??basic);
            string label=Label(high,basic,admin);
            string msg=label+"？"+(enable?"\n\n"+Application.ExecutablePath:"");
            if(privileged&&!enable&&Current(high)&&StartupSafety.Problem(high)!=null)
                msg+="\n当前路径不满足新的保护要求。关闭后，需要先移到受保护目录才能重新开启增强自启动。";
            if(MessageBox.Show(msg,"Glance",MessageBoxButtons.YesNo,MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            if(high!=ReadStartup()||basic!=ReadStandard())throw new InvalidOperationException("启动状态已改变，请重试。");
            if(privileged)Enhanced(enable);else Standard(enable);
        }catch(Exception e){MessageBox.Show("无法修改登录启动项。\n"+e.GetBaseException().Message,"Glance");}
        finally{RefreshStartup(button);}
    }
}

