using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Diagnostics;

using System.Threading;
internal sealed partial class Overview {
 class TrayTestWindow:Form {
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
 struct Data{
 public int size;public IntPtr hwnd;public uint id,flags,msg;public IntPtr icon;
 [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string tip;
 public uint state,mask;
 [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)]public string info;
 public uint version;
 [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)]public string title;
 public uint infoFlags;public Guid guid;public IntPtr balloon;
 }
 [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern bool Shell_NotifyIcon(uint op,ref Data data);
 uint expected,version;List<string> events=new List<string>();
 protected override void WndProc(ref Message m){
 if(m.Msg==0x8123||m.Msg==0x8124){
 int ev=(int)(m.LParam.ToInt64()&65535);
 if(ev==513||ev==514||ev==515||ev==1024||ev==1025){
 long uid=version==4?(m.LParam.ToInt64()>>16)&65535:m.WParam.ToInt64();
 events.Add(uid==73&&m.Msg==expected?ev.ToString("X"):"bad");
 }
 return;
 }
 base.WndProc(ref m);
 }
 static void Pump(int ms){var sw=Stopwatch.StartNew();do{Application.DoEvents();Thread.Sleep(4);}while(sw.ElapsedMilliseconds<ms);}
 void Test(){
 Opacity=0;ShowInTaskbar=false;Show();
 string title="Glance-"+Guid.NewGuid().ToString("N");
 var d=new Data{size=Marshal.SizeOf(typeof(Data)),hwnd=Handle,id=73,flags=7,msg=0x8123,tip=title,icon=System.Drawing.SystemIcons.Application.Handle};
 if(!Shell_NotifyIcon(0,ref d))throw new Exception("add");
 try{
 using(var host=new Overview()){
 var app=new DockApp(Application.ExecutablePath){Name=title};
 host.apps.Add(app);host.dockEnabled=true;host.UpdateTrayTracking();
 Pump(600);
 foreach(uint ver in new uint[]{0,3,4}){
 d.version=ver;d.flags=0;
 if(ver!=0&&!Shell_NotifyIcon(4,ref d))throw new Exception("version");
 Pump(80);
 var copy=DockApp.Decode(app.Encode());
 if(!host.BindTray(copy,new HashSet<uint>{(uint)Process.GetCurrentProcess().Id})||copy.Identity==null)throw new Exception("binding");
 var layout=LocateTray();var hit=MatchTray(layout,copy,CancellationToken.None);
 if(hit==null)throw new Exception("match");
 ClassicTrayRegistration.Registration rec;
 bool ok=ClassicTrayRegistration.TryGet(layout,hit,copy,out rec);
 Console.WriteLine("region="+hit.Root.Region+" requested="+ver+" match="+ok+" callback="+(rec.Message==d.msg)+" version="+(rec.Version==ver));
 if(!ok||rec.Message!=d.msg||rec.Version!=ver)throw new Exception("registration");
 var invalid=rec;invalid.Version=5;
 if(invalid.Matches(copy.Identity))throw new Exception("unsupported protocol");
 invalid=rec;invalid.Id++;
 if(invalid.Matches(copy.Identity))throw new Exception("wrong identity");
 if(ClassicTrayRegistration.Dispatch(rec,copy,new CancellationToken(true)))throw new Exception("cancel");
 version=ver;
 foreach(int method in new[]{2,4}){
 if(method==4){
 d.flags=1;d.msg=d.msg==0x8123?0x8124u:0x8123u;
 if(!Shell_NotifyIcon(1,ref d))throw new Exception("modify");Pump(120);
 }
 expected=d.msg;events.Clear();app.Method=method;
 var result=host.Wake(app,this);
 for(int j=0;j<200&&!result.IsCompleted;j++)Pump(10);
 Pump(250);
 string want=ver==0?"201,202":"201,202,400";
 if(method==4)want+=ver==0?",203,202":",203,202,400";
 Console.WriteLine("method="+method+" events="+String.Join(",",events));
 if(!result.IsCompleted||!result.Result||String.Join(",",events)!=want)throw new Exception("event sequence");
 }
 }
 }
 }finally{Shell_NotifyIcon(2,ref d);}
 }
 [STAThread]public static int Main(){try{using(var w=new TrayTestWindow())w.Test();return 0;}catch(Exception e){Console.WriteLine(e.Message);return 1;}}
 }
}
