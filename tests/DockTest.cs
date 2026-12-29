#if GLANCE_TEST
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

class DockTest {
    const BindingFlags F=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static object Field(object o,string name){return o.GetType().GetField(name,F).GetValue(o);}
    static object Call(object o,string name,params object[] args){return o.GetType().GetMethod(name,F).Invoke(o,args);}
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);}
    static IEnumerable<Control> Walk(Control c){
        foreach(Control child in c.Controls){
            yield return child;
            foreach(var nested in Walk(child))yield return nested;
        }
    }
    static void Pump(int ms){
        var elapsed=Stopwatch.StartNew();
        do{Application.DoEvents();Thread.Sleep(5);}while(elapsed.ElapsedMilliseconds<ms);
    }
    static void TestExclusions(Button button){
        var bt=new EdgeDevices.Output{id="stereo",colorId="bluetooth-a",containerKey="bluetooth-a",name="蓝牙耳机",connected=true,slot=3};
        EdgeDevices.testBluetooth=new List<EdgeDevices.Output>{bt,
            new EdgeDevices.Output{id="wireless",colorId="bluetooth-b",name="蓝牙音箱",slot=6}};
        EdgeDevices.testOutputs=new List<EdgeDevices.Output>{
            new EdgeDevices.Output{id="s1",name="扬声器",slot=1},new EdgeDevices.Output{id="s2",name="扬声器",slot=4},
            new EdgeDevices.Output{id="stereo",name=bt.name,containerKey=bt.colorId},
            new EdgeDevices.Output{id="handsfree",name="耳机免提",containerKey=bt.colorId}};
        Exception error=null;
        try{
            using(var timer=new System.Windows.Forms.Timer{Interval=50}){
                int ticks=0;
                timer.Tick+=delegate{
                    var d=Application.OpenForms.Cast<Form>().FirstOrDefault(x=>x.Text=="排除音频设备");
                    if(d==null)return;
                    var list=Walk(d).OfType<ListView>().Single();
                    if(!list.Enabled&&++ticks<100)return;
                    timer.Stop();
                    try{
                        Check(list.Enabled&&list.Items.Count==4,"one row per physical Bluetooth device");
                        list.Items[0].Checked=list.Items[2].Checked=true;
                        var saved=new OutputExclusions();
                        var remaining=saved.Visible(EdgeDevices.testOutputs);
                        Check(saved.Count==2&&remaining.Count==1&&remaining[0].id=="s2","independent same-name speakers and shared Bluetooth exclusion");
                        bt.id="reconnected";
                        Check(saved.Visible(EdgeDevices.testBluetooth).Single().id=="wireless","persist through endpoint change");
                        var empty=new List<EdgeDevices.Output>();
                        Check(saved.Catalog(empty,empty).Count==2,"offline exclusions kept");
                        Check(saved.Catalog(EdgeDevices.testOutputs,empty).Count==3,"saved Bluetooth device when scan unavailable");
                        using(var bmp=new System.Drawing.Bitmap(d.Width,d.Height)){
                            d.DrawToBitmap(bmp,new System.Drawing.Rectangle(0,0,bmp.Width,bmp.Height));
                            bmp.Save("bin/exclude-preview.png");
                        }
                        list.Items[0].Checked=false;
                        Check(new OutputExclusions().Count==1,"restore single");
                        Walk(d).OfType<Button>().Single(b=>b.Text=="全部恢复").PerformClick();
                        Check(new OutputExclusions().Count==0&&list.CheckedItems.Count==0,"restore all");
                        list.Items[2].Checked=true;
                    }catch(Exception ex){error=ex;}
                    finally{d.Close();}
                };
                timer.Start();button.PerformClick();
                if(error!=null)throw error;
                Check(button.Text.Contains("(1)"),"exclusion count");
            }
        }finally{EdgeDevices.testOutputs=EdgeDevices.testBluetooth=null;}
    }
    [STAThread]static int Main(){
        try{
            Application.EnableVisualStyles();
            double scale,rise,alpha;
            Overview.DockPose(0,.4,out scale,out rise,out alpha);
            Check(Math.Abs(scale-1.06)<.001&&rise==.4&&alpha==1,"no hover jump");
            Overview.DockPose(.29,1,out scale,out rise,out alpha);
            Check(Math.Abs(scale-.85)<.001&&rise<0,"press");
            Overview.DockPose(.68,1,out scale,out rise,out alpha);
            Check(Math.Abs(scale-1.15)<.001&&rise==2&&alpha==1,"bounce");
            Overview.DockPose(1,1,out scale,out rise,out alpha);
            Check(Math.Abs(scale-1)<.001&&Math.Abs(rise)<.001&&alpha<.001,"settle");
            var a=new Overview.DockApp(Application.ExecutablePath){Name="测试应用",Method=1};
            Check(Overview.DockApp.Decode(a.Encode()).Encode()==a.Encode(),"round trip");
            Check(Overview.DockApp.Decode("bad|entry")==null&&!a.Matches(@"D:\Other\DockTest.exe"),"path isolation");
            Check(Overview.TrayName(a,"测试应用\nonline")&&!Overview.TrayName(a,"测试应用2"),"tray label");
            Check(new Overview.DockApp(Application.ExecutablePath).Method==2,"default left click");
            foreach(int method in new[]{0,1,2,3,4}){
                var entry=new Overview.DockApp(Application.ExecutablePath){Method=method};
                Check(Overview.DockApp.Decode(entry.Encode()).Method==(method==0?2:method),"migration");
            }
            foreach(var exe in new[]{"Weixin.exe","WeChat.exe"}){
                var wx=new Overview.DockApp(@"C:\Apps\"+exe);
                wx.Method=0;Check(Overview.DockApp.Decode(wx.Encode()).Method==4,"legacy Weixin double click");
                Check(Overview.TrayName(wx,"微信")&&Overview.TrayName(wx,"WeChat"),"Weixin tray aliases");
                Check(!Overview.TrayName(wx,"企业微信")&&!Overview.TrayName(wx,"微信开发者工具"),"avoid other apps");
            }
            Check(!Overview.TrayName(a,"微信"),"aliases limited to Weixin");
            using(var o=new Overview()){
                o.Options();var f=(Form)Field(o,"preferences");
                for(int old=0;old<=7;old++){
                    Preferences.Save("TaskbarExtensions",old);
                    using(var saved=new TaskbarExtension())Check(saved.Choices==(old&6),"legacy taskbar options");
                }
                Preferences.Save("TaskbarExtensions",0);
                Call(f.Tag,"SelectPage",12,true);
                Check(Walk(f).OfType<CheckBox>().Count()==2,"only taskbar button switches");
                foreach(var t in Walk(f).OfType<CheckBox>())t.Checked=true;
                Check(o.taskbar.Status=="已启用"&&o.taskbar.Choices==6&&Preferences.Read("TaskbarExtensions",0,7)==6,"taskbar options");
                Call(f.Tag,"ResetPage");
                Check(o.taskbar.Status=="未启用"&&o.taskbar.Choices==0&&Preferences.Read("TaskbarExtensions",7,7)==0,"reset taskbar");
                Call(f.Tag,"SelectPage",11,true);
                var exclude=Walk(f).OfType<Button>().Single(b=>b.AccessibleName=="排除音频设备");
                TestExclusions(exclude);
                var placement=Walk(f).OfType<ComboBox>().ToArray();
                placement[0].SelectedIndex=3;placement[1].SelectedIndex=0;
                var edgeToggles=Walk(f).OfType<CheckBox>().ToDictionary(t=>t.AccessibleName);
                edgeToggles["Wi-Fi"].Checked=false;
                Check(Preferences.Read("EdgeWifi",1,1)==0&&(bool)Field(o,"edgeVolume"),"wifi independent");
                edgeToggles["显示边缘状态栏"].Checked=false;
                Check(placement.All(c=>!c.Enabled)&&!edgeToggles["Wi-Fi"].Enabled&&!edgeToggles["音量"].Enabled&&!edgeToggles["蓝牙音频"].Enabled&&
                    !exclude.Enabled&&edgeToggles["显示边缘状态栏"].Enabled,"edge controls disabled");
                Call(f.Tag,"SelectPage",11,false);
                placement=Walk(f).OfType<ComboBox>().ToArray();
                edgeToggles=Walk(f).OfType<CheckBox>().ToDictionary(t=>t.AccessibleName);
                Check(placement.All(c=>!c.Enabled)&&!edgeToggles["Wi-Fi"].Enabled&&!edgeToggles["音量"].Enabled&&!edgeToggles["蓝牙音频"].Enabled,"edge disabled after reopen");
                edgeToggles["显示边缘状态栏"].Checked=true;
                Check(placement.All(c=>c.Enabled)&&placement[0].SelectedIndex==3&&placement[1].SelectedIndex==0&&
                    edgeToggles["Wi-Fi"].Enabled&&!edgeToggles["Wi-Fi"].Checked&&edgeToggles["音量"].Enabled&&edgeToggles["音量"].Checked,
                    "edge options restored");
                Check(edgeToggles["蓝牙音频"].Enabled&&edgeToggles["蓝牙音频"].Checked,"bluetooth enabled");
                edgeToggles["蓝牙音频"].Checked=false;
                Check(Preferences.Read("EdgeBluetooth",1,1)==0&&(bool)Field(o,"edgeVolume"),"bluetooth independent");
                edgeToggles["音量"].Checked=false;
                edgeToggles["显示边缘状态栏"].Checked=false;
                Check(Preferences.Read("EdgeVolume",1,1)==0,"volume saved");
                Check(Preferences.Read("EdgeSide",0,3)==3&&Preferences.Read("EdgeAlign",2,2)==0&&
                    Preferences.Read("EdgeEnabled",1,1)==0,"edge settings");
                Call(f.Tag,"ResetPage");
                Check(new OutputExclusions().Count==0,"edge reset clears excluded devices");
                Check((bool)Field(o,"edgeBluetooth")&&Preferences.Read("EdgeBluetooth",0,1)==1&&(bool)Field(o,"edgeWifi")&&(bool)Field(o,"edgeVolume")&&Preferences.Read("EdgeWifi",0,1)==1&&Preferences.Read("EdgeVolume",0,1)==1,"edge item defaults");
                Check((bool)Field(o,"edgeEnabled")&&(int)Field(o,"edgeSide")==0&&(int)Field(o,"edgeAlign")==2,"edge defaults");
                Preferences.Save("GroupStyle",0);
                using(var legacy=new Overview()){
                    Check(!(bool)Field(legacy,"groupEnabled")&&(int)Field(legacy,"groupStyle")==1,"legacy grouping off");
                }
                Preferences.Save("GroupStyle",1);
                Call(f.Tag,"SelectPage",7,true);
                var count=Walk(f).OfType<NumericUpDown>().Single(c=>c.AccessibleName=="分组窗口数");
                count.Value=7;
                var grouping=Walk(f).OfType<CheckBox>().Single(c=>c.Text=="启用窗口分组");
                var cycle=Walk(f).OfType<CheckBox>().Single(c=>c.Text=="滚轮轮换卡片");
                var grid=Walk(f).OfType<RadioButton>().Single(c=>c.Text=="宫格组合");
                grid.Checked=true;
                Check(grouping.Checked&&!cycle.Enabled&&Preferences.Read("GroupStyle",0,2)==2,"independent grid style");
                grouping.Checked=false;
                Check(!count.Enabled&&!grid.Enabled&&grid.Checked,"group options disabled");
                using(var saved=new Overview()){
                    Check(!(bool)Field(saved,"groupEnabled")&&(int)Field(saved,"groupStyle")==2&&(int)Field(saved,"groupCount")==7,"group settings retained");
                }
                grouping.Checked=true;
                Check(count.Enabled&&grid.Enabled&&grid.Checked&&!cycle.Enabled,"group options restored");
                Check((int)Field(o,"groupCount")==7&&Preferences.Read("GroupCount",0,99)==7,"group count saved");
                Call(f.Tag,"ResetPage");
                Check(grouping.Checked&&!grid.Checked&&cycle.Enabled&&(int)Field(o,"groupStyle")==1,"group defaults");
                Check(count.Value==5&&(int)Field(o,"groupCount")==5,"group count default");
                Call(f.Tag,"SelectPage",9,true);
                Walk(f).OfType<ComboBox>().Single().SelectedIndex=2;
                Walk(f).OfType<TrackBar>().Single().Value=72;
                var toggles=Walk(f).OfType<CheckBox>().ToArray();
                toggles.Single(t=>t.Text.Contains("标题")).Checked=false;
                Check(!(bool)Field(o,"showTitles")&&(bool)Field(o,"showMarkers")&&Preferences.Read("PreviewTitles",1,1)==0,"title switch");
                toggles.Single(t=>t.Text.Contains("色条")).Checked=false;
                Check(!(bool)Field(o,"showMarkers")&&(bool)Field(o,"showPreviewIcons")&&Preferences.Read("WindowMarkers",1,1)==0,"color switch");
                toggles.Single(t=>t.Text.Contains("图标")).Checked=false;
                Check(Preferences.Read("PreviewPosition",0,2)==2&&Preferences.Read("PreviewPixels",0,72)==72&&
                    Preferences.Read("PreviewIcons",1,1)==0,"preview settings");
                Call(f.Tag,"ResetPage");
                Check((int)Field(o,"previewPosition")==0&&(int)Field(o,"previewPixels")==40&&(bool)Field(o,"showPreviewIcons"),"preview defaults");
                Check((bool)Field(o,"showTitles")&&(bool)Field(o,"showMarkers"),"title and marker defaults");
                Call(f.Tag,"SelectPage",5,true);
                var wait=Walk(f).OfType<NumericUpDown>().Single();
                var modes=Walk(f).OfType<RadioButton>().ToArray();
                Check(!wait.Enabled&&modes[0].Checked,"system default");
                var hint=Walk(f).Single(c=>c.Name=="AltShortcutHint");
                modes[1].Checked=true;wait.Value=0;
                Check(wait.Enabled&&hint.Text.Contains("立即展开")&&Preferences.Read("AltHold",150,3000)==0,"immediate overview hint");
                wait.Value=245;
                Check(hint.Text.Contains("切回上个窗口"),"quick switch hint");
                Check(wait.Enabled&&Preferences.Read("AltHold",0,3000)==245&&KeyboardHook.Mode==KeyboardHook.AltMode.Glance,"alt live options");
                modes[2].Checked=true;
                Check(!wait.Enabled&&Preferences.Read("AltMode",0,2)==2,"disable shortcut");
                Call(f.Tag,"ResetPage");
                Check(wait.Value==150&&modes[0].Checked&&KeyboardHook.Mode==KeyboardHook.AltMode.SystemDefault,"reset shortcuts");
                Call(f.Tag,"SelectPage",2,true);
                var styles=Walk(f).OfType<RadioButton>().ToArray();
                var density=Walk(f).OfType<TrackBar>().Single();
                Check(styles.Length==3&&styles[1].Checked&&density.Value==50,"balanced default");
                styles[2].Checked=true;density.Value=78;
                Check(Preferences.Read("LayoutStyle",0,2)==2&&Preferences.Read("LayoutDensity",0,100)==78,"layout saved");
                Call(f.Tag,"ResetPage");
                Check(styles[1].Checked&&density.Value==50&&(int)Field(o,"layoutStyle")==1,"layout reset");
                Walk(f).OfType<CheckBox>().First().Checked=false;
                Walk(f).OfType<NumericUpDown>().Single().Value=330;
                Check(!(bool)Field(o,"remember")&&(int)Field(o,"minPreview")==330,"live options");
                Call(f.Tag,"SelectPage",3,true);
                Walk(f).OfType<TrackBar>().Single().Value=60;
                ((List<Overview.DockApp>)Field(o,"apps")).Add(a);Call(o,"SaveApps");
                Call(f.Tag,"ResetPage");
                Check((int)Field(o,"iconSize")==48&&(int)Field(o,"minPreview")==330,"reset page");
                f.Close();
            }
            using(var o=new Overview())using(var target=new Form{Text="Glance hidden test",Width=480,Height=300}){
                Check(Preferences.Read("SettingsPage",0,5)==3&&!(bool)Field(o,"remember")&&(int)Field(o,"minPreview")==330,"saved options");
                Check(((List<Overview.DockApp>)Field(o,"apps")).Single().Encode()==a.Encode(),"saved app");
                target.Show();Pump(50);Call(o,"RefreshDock");Check(Field(o,"strip")==null,"visible");
                target.WindowState=FormWindowState.Minimized;Pump(50);Call(o,"RefreshDock");Check(Field(o,"strip")==null,"minimized");
                target.WindowState=FormWindowState.Normal;target.Hide();Pump(50);
                Call(o,"RefreshDock");Check(Field(o,"strip")!=null,"hidden");
                o.GetType().GetField("reveal",F).SetValue(o,1.0);
                // The runner can lose foreground while the test window is visible.
                o.KeepOpenForTest=true;
                o.Show();Call(o,"DockFrame");Pump(40);
                var strip=(Form)Field(o,"strip");
                Check((bool)strip.GetType().GetProperty("Showing").GetValue(strip,null)&&
                    strip.PointToScreen(System.Drawing.Point.Empty).Y+strip.Height==o.Bottom-(int)Field(strip,"Gap"),"layer visibility and position");
                using(var frame=(System.Drawing.Bitmap)Call(strip,"Compose")){
                    Check(frame.GetPixel(0,0).A==0&&frame.GetPixel(frame.Width/2,frame.Height/2).A>1,"transparent dock");
                    frame.Save("bin/dock-rest.png");
                }
                Call(strip,"Highlight",0);Pump(225);
                Check(((float[])Field(strip,"zoom"))[0]==1,"hover animation");
                Check(((ToolTip)Field(strip,"tip")).GetToolTip(strip)=="","no name tooltip");
                using(var frame=(System.Drawing.Bitmap)Call(strip,"Compose"))frame.Save("bin/dock-hover.png");
                Call(strip,"Highlight",-1);Pump(225);
                Check(((float[])Field(strip,"zoom"))[0]==0,"hover reset");
                var entry=((List<Overview.DockApp>)Field(o,"apps")).Single();
                var click=new MouseEventArgs(MouseButtons.Left,1,strip.Width/2,strip.Height/2,0);
                var original=entry.Path;
                entry.Path=@"C:\GlanceMissingTest\DockTest.exe";
                Call(strip,"OnMouseClick",click);Pump(380);
                Check(o.Visible&&!(bool)Field(o,"exiting")&&(int)Field(strip,"pressed")==-1,"failed click rolls back");
                entry.Path=original;
                Call(strip,"Highlight",0);Pump(70);
                o.KeepOpenForTest=false;
                Call(strip,"OnMouseClick",click);
                Check((bool)Field(o,"exiting")&&(int)Field(strip,"pressed")==0,"click begins exit");
                Pump(750);
                Check(!o.Visible&&strip.IsDisposed&&!(bool)Field(o,"waking"),"dock exit after wake");
                Call(o,"RefreshDock");Check(Field(o,"strip")==null,"hide after wake");
                target.Hide();Pump(60);
                typeof(Overview).GetField("exitMs",F).SetValue(o,0);
                typeof(Overview).GetField("reveal",F).SetValue(o,1.0);
                o.KeepOpenForTest=true;Call(o,"RefreshDock");o.Show();Call(o,"DockFrame");
                strip=(Form)Field(o,"strip");Call(strip,"OnMouseClick",click);
                Check(!(bool)Field(o,"exiting"),"disabled click animation");
                Pump(450);Check(!o.Visible,"instant exit after wake");
                Console.WriteLine("Dock click motion, rollback, zero duration passed");
            }
            if(new[]{"1","classic"}.Contains(Environment.GetEnvironmentVariable("GLANCE_TRAY_TEST"))){
                using(var icon=new NotifyIcon()){
                    string unique="GlanceTest-"+Guid.NewGuid().ToString("N");
                    int clicks=0,doubles=0,downs=0,ups=0;
                    icon.Text=unique;icon.Icon=System.Drawing.SystemIcons.Application;
                    icon.MouseDown+=delegate(object sender,MouseEventArgs e){downs++;};
                    icon.MouseUp+=delegate(object sender,MouseEventArgs e){ups++;};
                    icon.MouseClick+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left)clicks++;};
                    icon.MouseDoubleClick+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left)doubles++;};
                    using(var host=new Overview())using(var source=new Form{Text="Glance tray test"}){
                        source.Show();icon.Visible=true;Pump(Environment.GetEnvironmentVariable("GLANCE_WAIT_TRAY")=="1"?70000:700);
                        var test=new Overview.DockApp(Application.ExecutablePath){Name=unique};
                        var single=(Task<bool>)Call(host,"Wake",test,source);Pump(2300);
                        Console.WriteLine("Single: clicks="+clicks+" doubles="+doubles);
                        Check(single.IsCompleted&&single.Result&&clicks==1&&doubles==0&&downs==1&&ups==1,"single click exactly once");
                        if(Environment.GetEnvironmentVariable("GLANCE_TRAY_TEST")=="classic"){
                            // Exercise production registration tracking for double clicks.
                            ((List<Overview.DockApp>)Field(host,"apps")).Add(test);
                            typeof(Overview).GetField("dockEnabled",F).SetValue(host,true);
                            host.UpdateTrayTracking();
                            test.Method=4;
                            var twice=(Task<bool>)Call(host,"Wake",test,source);Pump(2300);
                            Console.WriteLine("Double: doubles="+doubles+" cumulative downs="+downs+" ups="+ups);
                            Check(twice.IsCompleted&&twice.Result&&doubles==1&&downs==3&&ups==3,"one double click");
                            for(int i=0;i<6;i++){
                                test.Method=i%2==0?2:4;
                                int count=test.Method==2?1:2;
                                int oldDown=downs,oldUp=ups,oldDouble=doubles;
                                var repeat=(Task<bool>)Call(host,"Wake",test,source);Pump(600);
                                Check(repeat.IsCompleted&&repeat.Result&&downs-oldDown==count&&ups-oldUp==count&&
                                    doubles-oldDouble==count-1,"alternating click "+i);
                            }
                        }
                        // Name-only fallback must still reject ambiguous and stale labels.
                        ((List<Overview.DockApp>)Field(host,"apps")).Remove(test);
                        host.UpdateTrayTracking();
                        int before=clicks;
                        test.Method=2;
                        using(var duplicate=new NotifyIcon{Icon=System.Drawing.SystemIcons.Application,Text=unique,Visible=true}){
                            duplicate.MouseClick+=delegate{clicks++;};Pump(300);
                            var ambiguous=(Task<bool>)Call(host,"Wake",test,source);Pump(650);
                            Check(ambiguous.IsCompleted&&!ambiguous.Result&&clicks==before,"ambiguous tray icon");
                        }
                        icon.Text=unique+"-new";Pump(120);
                        var stale=(Task<bool>)Call(host,"Wake",test,source);Pump(650);
                        Check(stale.IsCompleted&&!stale.Result&&clicks==before,"renamed icon");
                        test.Name=icon.Text;
                        var renamed=(Task<bool>)Call(host,"Wake",test,source);Pump(1200);
                        Console.WriteLine("Rename task="+renamed.Status+" sent="+(renamed.IsCompleted&&renamed.Result)+" before="+before+" now="+clicks);
                        Check(renamed.IsCompleted&&renamed.Result&&clicks==before+1,"new name");
                        Console.WriteLine("Duplicate and renamed icons passed");
                        if(Environment.GetEnvironmentVariable("GLANCE_TRAY_TEST")=="classic"){
                            test.Name="Custom Dock label";
                            ((List<Overview.DockApp>)Field(host,"apps")).Add(test);
                            typeof(Overview).GetField("dockEnabled",F).SetValue(host,true);
                            host.UpdateTrayTracking();
                            Check((bool)Field(host,"subscribed"),"tray subscription");
                            var other=new Overview.DockApp(@"C:\Other.exe"){Name=icon.Text};
                            Check(!(bool)Call(host,"BindTray",other,new HashSet<uint>{0}),"reject foreign tray label");
                            for(int step=0;step<3;step++){
                                if(step==1){icon.Text=unique+"-updated";Pump(150);}
                                if(step==2){
                                    icon.Visible=false;Pump(150);
                                    var copy=Overview.DockApp.Decode(test.Encode());
                                    var ids=new HashSet<uint>{(uint)Process.GetCurrentProcess().Id};
                                    Check((bool)Call(host,"BindTray",copy,ids)&&copy.Identity==null,"icon removed");
                                    icon.Visible=true;Pump(200);
                                }
                                int initial=clicks;
                                var action=(Task<bool>)Call(host,"Wake",test,source);Pump(900);
                                Check(action.IsCompleted&&action.Result&&clicks==initial+1,"catalog click "+step);
                            }
                            typeof(Overview).GetField("dockEnabled",F).SetValue(host,false);
                            host.UpdateTrayTracking();
                            Check(!(bool)Field(host,"subscribed"),"tray unsubscribe");
                            Console.WriteLine("Tray catalog snapshot, rename, remove, add and unsubscribe passed");
                        }
                        icon.Visible=false;
                    }
                }
            }
            Console.WriteLine("Dock and live preferences passed");return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
        finally{Registry.CurrentUser.DeleteSubKeyTree(Preferences.Path,false);}
    }
}
#endif
