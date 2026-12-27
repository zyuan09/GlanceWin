using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal static class Preferences {
    #if GLANCE_TEST
    internal static readonly string Path=@"Software\GlanceTest-"+Guid.NewGuid().ToString("N");
    #else
    internal const string Path=@"Software\Glance";
    #endif
    internal static readonly string[] Keys={
        "RememberLayout","MinPreviewWidth","Frost26","Shade26","Reflow29","Motion21","Exit25","Delay22"
    };
    internal static void CopyMissing(Microsoft.Win32.RegistryKey source,Microsoft.Win32.RegistryKey target){
        foreach(string name in Keys){
            object value=source.GetValue(name);
            if(value is int&&target.GetValue(name)==null)target.SetValue(name,value);
        }
        target.SetValue("MigratedWinView",1);
    }
    internal static void Migrate(){
        try{
            using(var target=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Path)){
                if(Object.Equals(target.GetValue("MigratedWinView"),1))return;
                using(var source=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\WinView")){
                    if(source!=null)CopyMissing(source,target);
                    else target.SetValue("MigratedWinView",1);
                }
            }
        }catch(Exception e){Trace.TraceWarning("Settings migration: {0}",e.GetType().Name);}
    }
    internal static int Read(string key,int fallback,int max){
        try{
            object value=Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\"+Path,key,null);
            if(value is int&&(int)value>=0&&(int)value<=max)return (int)value;
        }catch(Exception e){Trace.TraceWarning("Settings read: {0}",e.GetType().Name);}
        return fallback;
    }
    internal static string BackgroundPath(){return ReadString("BackgroundImagePath");}
    internal static string ReadString(string name){
        try{
            return Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\"+Path,name,"") as string??"";
        }catch(Exception e){Trace.TraceWarning("Background path: {0}",e.GetType().Name);return "";}
    }
    internal static void Save(string key,object value){
        try{Microsoft.Win32.Registry.SetValue(@"HKEY_CURRENT_USER\"+Path,key,value);}
        catch{MessageBox.Show("未能保存偏好设置，本次运行仍然生效。","Glance");}
    }
}
