#if GLANCE_TEST
using System;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

internal sealed partial class Overview {
    internal void CheckGroupCounts(){
        var chrome=new Tile{path="chrome.exe",caption="Browser"};
        VerifyView(Score(chrome,"ChRm")<NoMatch&&Score(chrome,"cmrh")==NoMatch,"ordered fuzzy");
        VerifyView(Score(chrome,"chrome")<Score(chrome,"chrm")&&Score(chrome,"ch me")==NoMatch,"literal priority");
        var a=new Tile{hwnd=new IntPtr(1),path="app"};
        var b=new Tile{hwnd=new IntPtr(2),path="APP"};
        var c=new Tile{hwnd=new IntPtr(3)};
        var boxes=new[]{new System.Drawing.Rectangle(0,0,300,200),new System.Drawing.Rectangle(400,0,300,200)};
        var sizes=new[]{boxes[0].Size,boxes[1].Size};
        remember=true;
        a.group=new List<Tile>{a,b};tiles.Add(a);tiles.Add(c);
        RememberSlots(boxes,sizes);
        a.group=null;expanded="app";tiles[1]=b;RememberSlots(boxes,sizes);
        expanded=null;b.group=new List<Tile>{b,a};tiles[0]=c;
        VerifyView(RememberSlots(boxes,sizes)[1]==boxes[0],"group cover memory");
        expanded="APP";b.group=null;tiles[0]=b;tiles[1]=a;
        VerifyView(RememberSlots(boxes,sizes)[1]==boxes[0],"inside group memory");
        remember=false;
        VerifyView(RememberSlots(boxes,sizes)==boxes&&memories.Count==0,"memory disabled");
        remember=true;expanded=null;tiles.Clear();
        memoryArea=new System.Drawing.Rectangle(0,0,1000,600);memoryGap=50;
        var rows=new System.Drawing.Rectangle[6];
        for(int i=0;i<6;i++){
            tiles.Add(new Tile{hwnd=new IntPtr(i+1)});
            rows[i]=new System.Drawing.Rectangle(i%3*350,i/3*300,300,200);
        }
        RememberSlots(rows,rows.Select(r=>r.Size).ToArray());
        var removed=tiles[1];tiles.RemoveAt(1);
        var five=rows.Take(5).ToArray();
        var compact=RememberSlots(five,five.Select(r=>r.Size).ToArray());
        VerifyView(compact[0].Left==175&&compact[1].Left==525&&compact.Skip(2).SequenceEqual(rows.Skip(3)),"local row compaction");
        tiles.Insert(1,removed);
        VerifyView(RememberSlots(rows,rows.Select(r=>r.Size).ToArray()).SequenceEqual(rows),"refill vacancy");
        ForgetSlots();tiles.Clear();
        foreach(int style in new[]{1,2}){
            groupStyle=style;
            CheckCounts(18,0,Enumerable.Repeat(1,18).ToArray());
            CheckCounts(18,0,4,4,4,4,2);
            CheckCounts(1,1,5);
            CheckCounts(6,2,5,6,4);
            groupCount=6;
            CheckCounts(6,1,5,6);
            groupCount=5;
        }
    }
    void CheckCounts(int visible,int groups,params int[] counts){
        tiles.Clear();allTiles.Clear();
        for(int app=0;app<counts.Length;app++)for(int i=0;i<counts[app];i++)
            tiles.Add(new Tile{path="app"+app,rank=tiles.Count});
        var sizes=tiles.Select(t=>new System.Drawing.Size(100+t.rank,80)).ToArray();
        var points=tiles.Select(t=>new System.Drawing.PointF(t.rank,0)).ToArray();
        GroupLayout(ref sizes,ref points);
        VerifyView(tiles.Count==visible&&tiles.Count(t=>t.group!=null)==groups,"group threshold");
        for(int i=0;i<tiles.Count;i++)VerifyView(sizes[i].Width==100+tiles[i].rank&&points[i].X==tiles[i].rank,"group alignment");
        tiles.Clear();allTiles.Clear();end=0;
    }
    static void VerifyView(bool ok,string message){if(!ok)throw new Exception(message);}
    internal void TestExplorer(List<Form> forms){
        ms=exitMs=moveMs=0;minPreview=600;
        rules.Add(new WindowRule{action=Rule.Hide,title=true,pattern="hide-window"});
        rules.Add(new WindowRule{action=Rule.Icon,title=true,pattern="icon-window"});
        rules.Add(new WindowRule{action=Rule.Separate,title=true,pattern="solo-window"});
        rules.Add(new WindowRule{action=Rule.Native,title=false,pattern="ExplorerTest.exe"});
        SaveRules();UpdateBypass(forms[0].Handle);
        VerifyView(KeyboardHook.Bypass==forms[0].Handle,"native rule");
        VerifyView(Initials("微信音乐").StartsWith("WXY"),"initials");
        foreach(int style in new[]{1,2}){
            groupStyle=style;Toggle();HandoffTest.Pump(60);
            VerifyView(Visible&&searchBox.Focused,"search focus");
            VerifyView(tiles.All(t=>t.caption!="hide-window"),"hide");
            VerifyView(tiles.Single(t=>t.caption=="icon-window").fallback,"icon");
            VerifyView(tiles.Single(t=>t.caption=="solo-window").group==null,"solo");
            var head=tiles.First(t=>t.group!=null&&String.Equals(t.path,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase));
            VerifyView(head.group.Count==forms.Count-3,"group size");
            if(style==2)VerifyView(head.group[1].thumb!=IntPtr.Zero,"grid thumbnails");
            else{
                var views=head.group;
                VerifyView(views.Take(3).All(t=>t.thumb!=IntPtr.Zero&&t.visualAlpha>0),"three live cards");
                VerifyView(views.Skip(3).All(t=>t.thumb==IntPtr.Zero),"hidden cards released");
                VerifyView(views[2].visual.Right>views[1].visual.Right&&views[1].visual.Right>head.visual.Right,"visible edges");
                int slot=tiles.IndexOf(head);
                var next=views[1];
                VerifyView(RotateCards(slot,1)&&tiles[slot]==next,"wheel forward");
                VerifyView(RotateCards(slot,-1)&&tiles[slot]==head,"wheel backward");
            }
            ChangeGroup(head);VerifyView(tiles.Count==forms.Count-3,"expand");
            ChangeGroup(null);VerifyView(tiles.Any(t=>t.group!=null),"fold");
            searchBox.Text="WXCS";VerifyView(selected&&tiles[index].caption=="微信测试","pinyin search");
            searchBox.Text="WCS";VerifyView(selected&&tiles[index].caption=="微信测试"&&matchCount>=1,"fuzzy initials");
            VerifyView(searchFrame.Contains(searchBox.Bounds)&&ClientRectangle.Contains(searchFrame),"search bounds");
            searchBox.Text="微信测试";VerifyView(selected&&tiles[index].caption=="微信测试","title search");
            searchBox.Text="not-present-glance-123";VerifyView(!selected,"no match");
            searchBox.Clear();VerifyView(tiles.Any(t=>t.group!=null),"search restore");
            CancelOverview();VerifyView(allTiles.Count==0&&!Visible,"cleanup");
        }
        SetForegroundWindow(forms[0].Handle);HandoffTest.Pump(60);
        groupStyle=1;autoExpand=false;wheelCards=true;Toggle();HandoffTest.Pump(60);
        var wheelHead=tiles.First(t=>t.group!=null&&t.group.Any(m=>m.hwnd==forms[0].Handle));
        int wheelSlot=tiles.IndexOf(wheelHead);
        Pick(wheelSlot);HandoffTest.Pump(250);
        VerifyView(Visible&&wheelHead.group!=null,"wheel needs active overview");
        VerifyView(GetForegroundWindow()==Handle,"wheel test needs foreground");
        var nextCard=wheelHead.group[1];
        var center=new System.Drawing.Point(wheelHead.cell.Left+wheelHead.cell.Width/2,wheelHead.cell.Top+wheelHead.cell.Height/2);
        OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,center.X,center.Y,-120));
        VerifyView(tiles[wheelSlot]==nextCard,"wheel input");
        exitMs=180;
        OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,center.X,center.Y,0));
        VerifyView(exiting&&destination==nextCard.hwnd,"front card click target");
        HandoffTest.Pump(310);exitMs=0;
        VerifyView(!Visible,"front card exit");
        VerifyView(GetForegroundWindow()==nextCard.hwnd,"wheel activation requires foreground");
        wheelCards=false;autoExpand=true;
        groupStyle=0;Toggle();
        VerifyView(tiles.All(t=>t.group==null),"group disabled");
        CancelOverview();
        SetForegroundWindow(forms[0].Handle);HandoffTest.Pump(70);
        ms=210;moveMs=140;groupStyle=2;Toggle();
        HandoffTest.Pump(30);searchBox.Text="WXCS";
        VerifyView(selected&&!entering&&tiles[index].caption=="微信测试","interrupt animation");
        searchBox.Clear();HandoffTest.Pump(220);
        var group=tiles.First(t=>t.group!=null&&t.group.Count>10);
        ChangeGroup(group);HandoffTest.Pump(220);
        for(int wait=0;moving&&wait<20;wait++)HandoffTest.Pump(40);
        VerifyView(!moving&&expanded!=null,"animation completion visible="+Visible+" moving="+moving+" expanded="+(expanded!=null));
        ChangeGroup(null);HandoffTest.Pump(220);
        forms[20].Hide();HandoffTest.Pump(800);
        VerifyView(tiles.Any(t=>t.group!=null&&t.group.Count==forms.Count-4),"hidden group member");
        CancelOverview();
        SetForegroundWindow(forms[0].Handle);HandoffTest.Pump(70);
        groupStyle=1;ms=0;Toggle();HandoffTest.Pump(80);
        var stack=tiles.First(t=>t.group!=null&&t.group.Any(m=>m.hwnd==forms[0].Handle));
        ChangeGroup(stack);HandoffTest.Pump(55);
        VerifyView(cardMotion!=null&&expanded!=null,"opening in progress");
        var pose=stack.visual;
        ChangeGroup(null);
        VerifyView(cardMotion!=null&&stack.visual==pose,"continuous reverse");
        HandoffTest.Pump(275);
        VerifyView(!moving&&expanded==null,"reverse complete");
        ChangeGroup(tiles.First(t=>t.group!=null&&t.group.Any(m=>m.hwnd==forms[0].Handle)));
        HandoffTest.Pump(320);
        VerifyView(allTiles.Any(t=>!tiles.Contains(t)&&t.visualAlpha==25),"dim background");
        var activeGroup=expanded;
        var owned=forms.Where(f=>f.Visible&&tiles.Any(t=>t.hwnd==f.Handle)).ToList();
        VerifyView(owned.Count==tiles.Count&&owned.Count>3,"test group ownership");
        CloseTestMember(owned[0],owned[1]);
        VerifyView(Visible&&expanded==activeGroup&&tiles.Count==owned.Count-1,"close in stack");
        foreach(var f in owned.Skip(3))f.Hide();
        HandoffTest.Pump(850);
        VerifyView(Visible&&expanded==activeGroup&&tiles.Count==2,"external close");
        CloseTestMember(owned[1],null);
        VerifyView(Visible&&expanded==activeGroup&&tiles.Count==1&&tiles[0].hwnd==owned[2].Handle,"keep singleton");
        CloseTestMember(owned[2],null);
        VerifyView(Visible&&expanded==null&&tiles.Any(t=>t.caption=="solo-window"),"return to overview");
        CancelOverview();
    }
    void CloseTestMember(Form target,Form activate){
        int i=tiles.FindIndex(t=>t.hwnd==target.Handle);
        VerifyView(i>=0&&Visible&&expanded!=null,"close target");
        if(activate!=null)target.FormClosed+=delegate{activate.Activate();};
        Pick(i);HandoffTest.Pump(230);CloseOne(target.Handle);HandoffTest.Pump(450);
        VerifyView(target.IsDisposed&&Visible&&GetForegroundWindow()==Handle,"close focus disposed="+target.IsDisposed+" visible="+Visible+" active="+(GetForegroundWindow()==Handle)+" transfer="+(activate!=null));
    }
    internal void TestStackInput(List<Form> forms){
        KeepOpenForTest=true;groupStyle=1;wheelCards=true;autoExpand=false;
        ms=0;exitMs=200;moveMs=160;minPreview=600;
        Toggle();maintenance.Stop();
        var h=tiles.First(t=>t.group!=null&&t.group.Any(m=>m.hwnd==forms[0].Handle));
        int n=tiles.IndexOf(h);
        Pick(n);if(scrolling){watch.Stop();scrollY=scrollGoal;EndMotion();foreach(var t in tiles)PositionTile(t);UpdateTiles(1);}
        for(int k=0;k<40&&!stamps.Any(s=>s.index==n);k++){HandoffTest.Pump(25);RefreshIcons();}
        VerifyView(iconLayer!=null&&IsWindowVisible(iconLayer.Handle),"visible preview icon layer");
        VerifyView((GetWindowLong(iconLayer.Handle,-20)&0x08000020)==0x08000020,"transparent nonactivating layer");
        for(int mode=0;mode<=2;mode++){
            previewPosition=mode;RefreshIcons();
            var marker=stamps.Single(s=>s.index==n);
            VerifyView(marker.box==IconPosition(Drawn(h),scaledIcon,mode),"icon position");
            VerifyView(Hit(new System.Drawing.Point(marker.box.Left+5,marker.box.Bottom-2))==n,"icon click");
        }
        previewPosition=0;
        var rear=h.group[2];
        int edge=rear.visual.Right-h.visual.Right;
        HoverTo(h);HoverFrame(140);
        VerifyView(rear.visual.Right-h.visual.Right>edge,"hover spread");
        var next=h.group[1];
        var b=h.cell;
        OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,b.Left+b.Width/2,b.Top+b.Height/2,-120));
        VerifyView(tiles[n]==next&&cardMotion!=null,"animated wheel");
        HandoffTest.Pump(230);
        VerifyView(cardMotion==null&&next.group.Skip(3).All(t=>t.thumb==IntPtr.Zero),"wheel cleanup");
        var p=next.visual;
        OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,p.Left+p.Width/2,p.Top+p.Height/2,0));
        VerifyView(destination==next.hwnd&&exiting,"wheel target");
        Dismiss(IntPtr.Zero);
        VerifyView(iconLayer==null&&stamps.Count==0,"icon layer cleanup");
    }
    internal int RuleCount{get{return rules.Count;}}
}
class ExplorerTest {
    [STAThread]static int Main(){
        var forms=new List<Form>();
        try{
            using(var o=new Overview())o.CheckGroupCounts();
            Console.WriteLine("Per-application thresholds passed");
            for(int i=0;i<36;i++){
                var f=new Form{Text=i==0?"微信测试":i==1?"hide-window":i==2?"solo-window":i==3?"icon-window":"Test "+i,Width=520,Height=360};
                forms.Add(f);f.Show();
            }
            HandoffTest.Pump(80);
            using(var o=new Overview())o.TestStackInput(forms);
            if(Environment.GetEnvironmentVariable("GLANCE_STACK_ONLY")=="1"){
                Console.WriteLine("Stack hover, animated wheel, thumbnail cleanup and click target passed");return 0;
            }
            using(var o=new Overview())o.TestExplorer(forms);
            using(var o=new Overview())if(o.RuleCount!=4)throw new Exception("rule persistence");
            Console.WriteLine("Grouping, search and exclusions passed");return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
        finally{foreach(var f in forms)f.Dispose();Registry.CurrentUser.DeleteSubKeyTree(Preferences.Path,false);}
    }
}
#endif
