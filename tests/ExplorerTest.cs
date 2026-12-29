#if GLANCE_TEST
using System;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

internal sealed partial class Overview {
    internal void CheckGroupCounts(){
        foreach(int scale in new[]{100,125,150,175,200}){
            int padding=(int)Math.Round(12*scale/100.0);
            using(var font=new System.Drawing.Font("Microsoft YaHei UI",(int)Math.Round(13*scale/100.0),System.Drawing.GraphicsUnit.Pixel)){
                int width=6*scale;
                int small=TitleOverlay.CaptionWidth("Glance 设置",font,width,padding);
                int mixed=TitleOverlay.CaptionWidth("GlanceWin - 仓库 & Issues - Google Chrome",font,width,padding);
                int huge=TitleOverlay.CaptionWidth(new string('窗',150),font,width,padding);
                VerifyView(small>2*padding+3*font.Size&&mixed>small&&mixed<huge&&huge==width*9/10,"title width at "+scale);
                VerifyView(TitleOverlay.CaptionWidth("i",font,width,padding)>=3*font.Size,"one-character title");
                if(scale==100)Console.WriteLine("600px card title widths: {0}, {1}, {2}",small,mixed,huge);
            }
        }
        var chrome=new Tile{path="chrome.exe",caption="Browser"};
        VerifyView(Score(chrome,"ChRm")<NoMatch&&Score(chrome,"cmrh")==NoMatch,"ordered fuzzy");
        VerifyView(Score(chrome,"chrome")<Score(chrome,"chrm")&&Score(chrome,"ch me")==NoMatch,"literal priority");
        var a=new Tile{hwnd=new IntPtr(1),path="app"};
        var b=new Tile{hwnd=new IntPtr(2),path="APP"};
        var c=new Tile{hwnd=new IntPtr(3)};
        c.path="other";tiles.AddRange(new[]{a,b,c});AssignMarkers();
        VerifyView(a.marker>=0&&b.marker>=0&&a.marker!=b.marker&&c.marker<0,"duplicate colors");
        int old=a.marker;
        tiles.Reverse();a.caption="changed";AssignMarkers();
        VerifyView(a.marker==old,"stable after reorder");
        tiles.Remove(b);AssignMarkers();
        VerifyView(a.marker<0&&c.marker<0&&!markerIds.ContainsKey(b.hwnd),"remove last duplicate");
        tiles.Add(b);AssignMarkers();
        VerifyView(a.marker==old&&a.marker!=b.marker,"restore color");
        tiles.Clear();markerIds.Clear();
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
            if(style==2){
                for(int i=0;i<4;i++){
                    var cell=head.group[i];
                    VerifyView(cell.submitted&&cell.sentAlpha==255&&GroupPart(head.cell,i,head.group.Count).Contains(cell.sentBox),"live quadrant "+i);
                }
                VerifyView(head.group.Skip(4).All(t=>t.thumb==IntPtr.Zero),"only four live grid windows");
            }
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
            if(style==2){
                var grid=tiles.First(t=>t.group!=null&&t.group.Contains(head));
                VerifyView(grid.group.Take(4).All(t=>t.submitted&&t.sentAlpha==255),"restore live grid after search");
                var target=grid.group[3];
                var rect=target.sentBox;
                exitMs=150;
                OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,rect.Left+rect.Width/2,rect.Top+rect.Height/2,0));
                VerifyView(exiting&&destination==target.hwnd,"click bottom-right grid member");
                HandoffTest.Pump(360);exitMs=0;
                VerifyView(!Visible&&allTiles.Count==0,"grid click cleanup");
                continue;
            }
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
        VerifyView(titleTarget==null&&!titleTimer.Enabled,"no title on entry");
        TestEdge();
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
        showPreviewIcons=false;RefreshIcons();
        VerifyView(stamps.Count>0&&stamps.All(s=>s.index<0),"markers independent from icons");
        showPreviewIcons=true;showMarkers=false;RefreshIcons();
        VerifyView(stamps.Count>0&&stamps.All(s=>s.index>=0),"icons independent from markers");
        showMarkers=true;
        Pick(-1);Pick(n,false);
        VerifyView(titleWaiting,"title delay");
        HandoffTest.Pump(520);
        VerifyView(titleOverlay!=null&&titleOverlay.Visible&&!titleTimer.Enabled,"title steady");
        VerifyView((GetWindowLong(titleOverlay.Handle,-20)&0x08000020)==0x08000020,"transparent title");
        VerifyView(RectangleToScreen(Drawn(h)).Contains(titleOverlay.Bounds),"title inside card");
        Pick(-1);HandoffTest.Pump(150);
        VerifyView(!titleOverlay.Visible&&!titleTimer.Enabled,"fade out");
        showTitles=false;Pick(n);
        VerifyView(!titleTimer.Enabled,"disabled title");
        showTitles=true;Pick(n);HandoffTest.Pump(500);
        VerifyView(titleOverlay.Visible&&!titleTimer.Enabled,"keyboard title");
        Console.WriteLine("Marker stability, independent switches, pointer and keyboard titles passed");
        var rear=h.group[2];
        int edge=rear.visual.Right-h.visual.Right;
        HoverTo(h);HoverFrame(140);
        VerifyView(rear.visual.Right-h.visual.Right>edge,"hover spread");
        var next=h.group[1];
        var b=h.cell;
        OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,b.Left+b.Width/2,b.Top+b.Height/2,-120));
        VerifyView(tiles[n]==next&&cardMotion!=null,"animated wheel");
        VerifyView(!titleOverlay.Visible,"hidden while animating");
        HandoffTest.Pump(230);
        VerifyView(cardMotion==null&&next.group.Skip(3).All(t=>t.thumb==IntPtr.Zero),"wheel cleanup");
        var p=next.visual;
        OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,p.Left+p.Width/2,p.Top+p.Height/2,0));
        VerifyView(destination==next.hwnd&&exiting,"wheel target");
        Dismiss(IntPtr.Zero);
        VerifyView(iconLayer==null&&stamps.Count==0,"icon layer cleanup");
    }
    void CheckEdgeBackground(EdgePopup panel){
        var original=scene;
        var bounds=sceneBounds;
        using(var sample=new Surface(ClientSize))
        using(var image=new System.Drawing.Bitmap(panel.Width,panel.Height)){
            try{
                scene=sample;sceneBounds=Bounds;
                int x=panel.Width/2,y=panel.Height-6;
                var p=PointToClient(panel.PointToScreen(new System.Drawing.Point(x,y)));
                using(var g=sample.GraphicsForDrawing()){
                    g.Clear(System.Drawing.Color.Black);
                    g.FillRectangle(System.Drawing.Brushes.Red,p.X-2,p.Y-2,5,5);
                }
                panel.DrawToBitmap(image,panel.ClientRectangle);
                int contrast=image.GetPixel(x,y).R-image.GetPixel(x+10,y).R;
                VerifyView(Math.Abs(contrast-85)<=2,"positioned wallpaper tint "+contrast);
            }finally{scene=original;sceneBounds=bounds;}
        }
    }
    void TestBluetooth(EdgeBar bar,System.Drawing.Point point){
        var stereo=new EdgeDevices.Output{id="wireless-1",colorId="device-1",name="蓝牙耳机"};
        var headset=new EdgeDevices.Output{id="handsfree",colorId="device-1",headset=true,name="免提"};
        var speaker=new EdgeDevices.Output{id="wireless-2",colorId="device-2",name="蓝牙音箱",connected=true};
        var pair=EdgeDevices.GroupBluetooth(new List<EdgeDevices.Output>{headset,speaker,stereo});
        VerifyView(pair.Count==2&&pair.Contains(stereo)&&!pair.Contains(headset),"one dot per Bluetooth device");
        EdgeDevices.AssignSlots(pair);
        int saved=stereo.slot;
        stereo.id="new-endpoint-id";
        pair.Reverse();EdgeDevices.AssignSlots(pair);
        VerifyView(saved==stereo.slot&&saved!=speaker.slot,"stable Bluetooth slots");
        var mirror=new EdgeDevices.Output{id=stereo.id};
        EdgeDevices.AssignSlots(new List<EdgeDevices.Output>{mirror});
        VerifyView(mirror.slot==saved,"same color in volume panel");
        EdgeDevices.testBluetooth=pair;
        EdgeDevices.testOutputs=pair;EdgeDevices.testDefault="local";
        int requests=0;
        try{
            EdgeDevices.testConnect=d=>{requests++;d.connected=true;};
            bar.Click(new MouseEventArgs(MouseButtons.Left,1,point.X,point.Y,0));
            HandoffTest.Pump(180);
            VerifyView(bar.popup.item==2&&bar.bluetooth==pair,"Bluetooth panel opened");
            var dot=new System.Drawing.Point(bar.Px(pair.IndexOf(stereo)==0?124:156),bar.Px(96));
            bar.popup.ClickAudio(dot);bar.popup.ClickAudio(dot);
            HandoffTest.Pump(360);
            VerifyView(requests==1&&bar.sound.id==stereo.id&&bar.connecting==null,"connect once then switch");
            using(var image=new System.Drawing.Bitmap(bar.popup.Width,bar.popup.Height)){
                bar.popup.DrawToBitmap(image,bar.popup.ClientRectangle);image.Save("bin/bluetooth-preview.png");
                VerifyView(image.GetPixel(dot.X,dot.Y).ToArgb()==MarkerColor(saved).ToArgb(),"Bluetooth dot color");
            }
            bar.ChooseBluetooth(speaker);HandoffTest.Pump(240);
            VerifyView(requests==1&&bar.sound.id==speaker.id,"connected speaker skips reconnect");
            stereo.connected=false;
            EdgeDevices.testConnect=d=>{throw new InvalidOperationException();};
            bar.ChooseBluetooth(stereo);HandoffTest.Pump(260);
            VerifyView(bar.bluetoothError!=null&&bar.sound.id==speaker.id,"failed connection retains previous output");
            EdgeDevices.testConnect=d=>{};
            bar.ChooseBluetooth(stereo);HandoffTest.Pump(60);bar.HidePanel();
            stereo.connected=true;HandoffTest.Pump(300);
            VerifyView(EdgeDevices.testDefault==speaker.id,"closing panel cancels pending switch");
            excludedOutputs.Set(speaker.colorId,speaker.name,true);
            bar.Click(new MouseEventArgs(MouseButtons.Left,1,point.X,point.Y,0));
            bar.Audio(enumerate:true);HandoffTest.Pump(260);
            VerifyView(bar.bluetooth.Single()==stereo&&bar.outputs.Single()==stereo,"excluded in both panels");
            excludedOutputs.Set(stereo.colorId,stereo.name,true);
            bar.ReadBluetooth();bar.Audio(enumerate:true);HandoffTest.Pump(260);
            VerifyView(bar.bluetoothHidden&&bar.outputsHidden&&bar.bluetooth.Count==0&&bar.outputs.Count==0&&
                EdgeDevices.testDefault==speaker.id,"all excluded without switching");
            Console.WriteLine("Bluetooth grouping, colors, connect, switch, failure, cancellation and exclusions passed");
        }finally{
            bar.HidePanel();excludedOutputs.Clear();
            EdgeDevices.testBluetooth=EdgeDevices.testOutputs=null;EdgeDevices.testConnect=null;
        }
    }
    void TestEdge(){
        for(int side=0;side<4;side++)for(int align=0;align<3;align++){
            var b=EdgeBar.Position(ClientSize,32,side,align,2);
            VerifyView(ClientRectangle.Contains(b)&&b.Width*b.Height==2048,"edge bounds");
            var single=EdgeBar.Position(ClientSize,32,side,align,1);
            VerifyView(ClientRectangle.Contains(single)&&single.Width==32&&single.Height==32,"single edge bounds");
        }
        var bar=edgeBar;
        VerifyView(bar!=null&&tiles.All(t=>t.content.Top>=bar.thickness),"edge reserved");
        int clicks=0;
        var button=new EdgeButton{left=()=>clicks++,right=()=>clicks+=2,leftDouble=()=>clicks+=4,rightDouble=()=>clicks+=8};
        button.Dispatch(MouseButtons.Left,1);button.Dispatch(MouseButtons.Right,1);
        button.Dispatch(MouseButtons.Left,2);button.Dispatch(MouseButtons.Right,2);
        VerifyView(clicks==12,"double click suppresses single");
        button.Dispose();
        var immediate=new EdgeButton{left=()=>clicks++,right=()=>clicks+=2};
        immediate.Dispatch(MouseButtons.Left,1);immediate.Dispatch(MouseButtons.Right,1);
        VerifyView(clicks==15,"immediate single click");
        immediate.Dispose();
        var point=bar.bounds.Location;point.Offset(10,10);
        int goal=scrollGoal;
        bar.Click(new MouseEventArgs(MouseButtons.Left,1,point.X,point.Y,0));
        HandoffTest.Pump(150);
        VerifyView(bar.popup!=null&&bar.popup.Visible&&bar.popup.item==0&&bar.Wheel(point,-120)&&goal==scrollGoal,"wifi popup");
        CheckEdgeBackground(bar.popup);
        point.X+=bar.thickness;
        bar.Click(new MouseEventArgs(MouseButtons.Left,1,point.X,point.Y,0));
        HandoffTest.Pump(150);
        VerifyView(bar.popup.Visible&&bar.popup.item==1&&bar.Wheel(point,120)&&goal==scrollGoal,"volume popup");
        CheckEdgeBackground(bar.popup);
        for(int i=0;i<50&&bar.outputs==null;i++)HandoffTest.Pump(40);
        VerifyView(bar.outputs!=null&&(!bar.sound.available||bar.outputs.Any(d=>d.id==bar.sound.id&&!String.IsNullOrEmpty(d.name))),"active endpoint enumeration");
        Console.WriteLine("Real outputs enumerated: "+bar.outputs.Count);
        var fake=new List<EdgeDevices.Output>();
        for(int j=0;j<4;j++)fake.Add(new EdgeDevices.Output{id="test-"+j,name="Device "+j});
        EdgeDevices.AssignSlots(fake);
        var keys=fake.Select(x=>x.id+":"+x.slot).ToArray();
        var firstDevice=fake[0];fake.RemoveAt(0);fake.Reverse();EdgeDevices.AssignSlots(fake);
        fake.Add(firstDevice);EdgeDevices.AssignSlots(fake);
        VerifyView(fake.Select(x=>x.slot).Distinct().Count()==4&&keys.SequenceEqual(fake.Select(x=>x.id+":"+x.slot)),"stable device colors");
        try{
            fake[0].id="a";EdgeDevices.testOutputs=fake;EdgeDevices.testDefault="a";
            bar.Audio(enumerate:true);HandoffTest.Pump(320);
            VerifyView(bar.sound.id=="a"&&bar.sound.level==35,"initial output");
            bar.popup.ClickAudio(new System.Drawing.Point(bar.Px(124),bar.Px(96)));
            HandoffTest.Pump(350);
            VerifyView(bar.sound.id==fake[1].id&&bar.sound.level==72&&!bar.switchFailed,"switch output");
            using(var image=new System.Drawing.Bitmap(bar.popup.Width,bar.popup.Height)){
                bar.popup.DrawToBitmap(image,bar.popup.ClientRectangle);image.Save("bin/audio-preview.png");
                var fill=image.GetPixel(bar.Px(80),bar.Px(54));
                var dot=image.GetPixel(image.Width/2-bar.Px(16),bar.Px(96));
                VerifyView(fill.ToArgb()==dot.ToArgb(),"slider and dot tint "+fill+" "+dot);
            }
            bar.popup.ClickAudio(new System.Drawing.Point(bar.Px(25),bar.Px(54)));
            HandoffTest.Pump(150);
            VerifyView(bar.sound.muted,"speaker mute");
            VerifyView(!bar.popup.KeepOpen(),"manual audio stays open");
            bar.HidePanel();
            bar.Wheel(point,60);
            VerifyView(bar.popup==null,"partial wheel step");
            bar.Wheel(point,60);
            var preview=bar.popup;
            HandoffTest.Pump(900);
            VerifyView(preview!=null&&preview.Visible&&bar.sound.level==74,"wheel preview and volume");
            bar.Wheel(point,-120);
            HandoffTest.Pump(900);
            VerifyView(bar.popup==preview&&preview.Visible&&bar.sound.level==70,"wheel preview extended");
            HandoffTest.Pump(950);
            VerifyView(bar.popup==null&&preview.IsDisposed,"wheel preview faded");
            bar.Wheel(point,120);
            typeof(EdgePopup).GetMethod("OnMouseEnter",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
                .Invoke(bar.popup,new object[]{EventArgs.Empty});
            VerifyView(!bar.popup.KeepOpen(),"pointer entered audio preview");
            Console.WriteLine("Wheel preview, extension, auto-hide and hover passed");
            Console.WriteLine("Output persistence, selection, level and mute passed");
        }finally{EdgeDevices.testOutputs=null;}
        var message=new Message();ProcessCmdKey(ref message,Keys.Escape);
        VerifyView(bar.popup==null&&Visible,"edge escape");
        try{
            point.X+=bar.thickness;TestBluetooth(bar,point);
            edgeWifi=edgeVolume=edgeBluetooth=false;
            VerifyView(!ShowEdge,"empty edge hidden");
            for(int i=0;i<3;i++){
                edgeWifi=i==0;edgeVolume=i==1;edgeBluetooth=i==2;
                using(var single=new EdgeBar(this)){
                    var b=single.bounds;
                    single.Click(new MouseEventArgs(MouseButtons.Left,1,b.Left+5,b.Top+5,0));
                    VerifyView(ShowEdge&&single.popup!=null&&single.popup.item==i,"single edge click");
                }
            }
        }finally{edgeWifi=edgeVolume=edgeBluetooth=true;}
        Console.WriteLine("Edge placement, dispatch, panels and wheel passed. Audio available: "+bar.sound.available+", WLAN available: "+(bar.wifi!=null&&bar.wifi.available));
    }
    internal int RuleCount{get{return rules.Count;}}
}
class ExplorerTest {
    [STAThread]static int Main(){
        var forms=new List<Form>();
        try{
            using(var o=new Overview())o.CheckGroupCounts();
            using(var o=new Overview())o.CheckHostedGroups();
            Console.WriteLine("Per-application thresholds and hosted app identities passed");
            for(int i=0;i<36;i++){
                var f=new Form{Text=i==0?"微信测试":i==1?"hide-window":i==2?"solo-window":i==3?"icon-window":"Test "+i,Width=520,Height=360};
                forms.Add(f);f.Show();
            }
            HandoffTest.Pump(80);
            using(var o=new Overview())o.CheckGridRendering(forms);
            Console.WriteLine("Grid fallback, DWM layout and scroll recovery passed");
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
