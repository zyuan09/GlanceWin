using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Diagnostics;

internal sealed partial class Overview {
    readonly OutputExclusions excludedOutputs=new OutputExclusions();
    bool edgeEnabled=Preferences.Read("EdgeEnabled",1,1)!=0;
    bool edgeWifi=Preferences.Read("EdgeWifi",1,1)!=0;
    bool edgeVolume=Preferences.Read("EdgeVolume",1,1)!=0;
    bool edgeBluetooth=Preferences.Read("EdgeBluetooth",1,1)!=0;
    bool ShowEdge{get{return edgeEnabled&&(edgeWifi||edgeVolume||edgeBluetooth);}}
    int edgeSide=Preferences.Read("EdgeSide",0,3),edgeAlign=Preferences.Read("EdgeAlign",2,2);
    EdgeBar edgeBar;
    int EdgeInset(int side){return edgeBar!=null&&edgeSide==side?edgeBar.thickness:0;}
    int ViewTop{get{return EdgeInset(0);}}
    void CloseEdge(){
        if(edgeBar!=null){edgeBar.Dispose();edgeBar=null;}
    }
    sealed class EdgeButton:IDisposable {
        internal Action left,right,middle;
        internal Action leftDouble{get;set;}
        internal Action rightDouble{get;set;}
        internal Action enter{get;set;}
        internal Action leave{get;set;}
        internal Action<int> wheel;
        Timer pendingLeft,pendingRight;
        // WinForms supplies the OS double-click time/distance decision. Delay a
        // single only on a button that has a competing double-click binding.
        static void DispatchPair(Action single,Action twice,int clicks,ref Timer pending){
            if(twice==null){if(single!=null)single();return;}
            if(pending!=null&&pending.Enabled){
                pending.Stop();
                if(clicks>1){twice();return;}
                if(single!=null)single();
            }
            if(pending==null){
                var timer=new Timer{Interval=SystemInformation.DoubleClickTime};
                timer.Tick+=delegate{timer.Stop();if(single!=null)single();};
                pending=timer;
            }
            pending.Start();
        }
        internal void Dispatch(MouseButtons button,int clicks){
            if(button==MouseButtons.Left)DispatchPair(left,leftDouble,clicks,ref pendingLeft);
            if(button==MouseButtons.Right)DispatchPair(right,rightDouble,clicks,ref pendingRight);
            if(button==MouseButtons.Middle&&middle!=null)middle();
        }
        public void Dispose(){
            if(pendingLeft!=null)pendingLeft.Dispose();
            if(pendingRight!=null)pendingRight.Dispose();
        }
    }
    sealed partial class EdgeBar:IDisposable {
        readonly Overview host;
        internal readonly int thickness;
        internal readonly Rectangle bounds;
        readonly bool vertical;
        readonly int[] items=new int[3];
        readonly int itemCount;
        readonly EdgeButton[] buttons;
        readonly Font symbols;
        int hot=-1;
        bool disposed;
        internal EdgeDevices.Sound sound;
        internal EdgeDevices.Wifi wifi;
        internal EdgePopup popup;
        int wifiVersion;
        internal int Px(int n){return (int)Math.Round(n*thickness/32.0);}
        internal static Rectangle Position(Size screen,int size,int side,int align,int count){
            bool v=side>=2;
            int length=size*count;
            int span=(v?screen.Height:screen.Width)-length;
            int start=align==0?size/4:align==1?span/2:span-size/4;
            return v?new Rectangle(side==2?0:screen.Width-size,start,size,length):
                new Rectangle(start,side==0?0:screen.Height-size,length,size);
        }
        internal EdgeBar(Overview owner){
            host=owner;vertical=host.edgeSide>=2;
            thickness=Math.Max(32,32*host.ScaledMinimum()/host.minPreview);
            if(host.edgeWifi)items[itemCount++]=0;
            if(host.edgeVolume)items[itemCount++]=1;
            if(host.edgeBluetooth)items[itemCount++]=2;
            bounds=Position(host.ClientSize,thickness,host.edgeSide,host.edgeAlign,itemCount);
            symbols=new Font("Segoe MDL2 Assets",Px(16),GraphicsUnit.Pixel);
            buttons=new[]{
                new EdgeButton{left=()=>Open(0),right=()=>Launch("ms-settings:network-wifi"),
                    enter=()=>{if(popup==null)Network(false);}},
                new EdgeButton{left=()=>Open(1),right=()=>Launch("ms-settings:sound"),
                    enter=()=>Audio(),middle=()=>Audio(-1,0,true),wheel=WheelVolume},
                new EdgeButton{left=()=>Open(2),right=()=>Launch("ms-settings:bluetooth")}
            };
        }
        internal void Start(){
            if(host.edgeVolume)Audio();
            if(host.edgeWifi)Network(false);
        }
        bool audioBusy,pendingMute,refresh,readOutputs;
        string pendingOutput;
        internal bool switchFailed,outputsHidden,bluetoothHidden;
        internal System.Collections.Generic.List<EdgeDevices.Output> outputs;
        int pendingLevel=-1,pendingDelta,wheelDelta;
        internal async void Audio(int level=-1,int delta=0,bool mute=false,string target=null,bool enumerate=false){
            if(disposed)return;
            if(target!=null){pendingOutput=target;switchFailed=false;}
            readOutputs|=enumerate;
            if(level>=0){pendingLevel=level;pendingDelta=0;}
            pendingDelta+=delta;pendingMute^=mute;refresh=true;
            if(audioBusy)return;
            audioBusy=true;
            try{
                while(refresh&&!disposed){
                    int value=pendingLevel,step=pendingDelta;bool toggle=pendingMute;
                    pendingLevel=-1;pendingDelta=0;pendingMute=refresh=false;
                    string id=pendingOutput;pendingOutput=null;
                    bool list=readOutputs;readOutputs=false;
                    var available=outputs;
                    try{
                        sound=await Task.Run(()=>{
                            if(id!=null){
                                try{EdgeDevices.SelectOutput(id);}catch(Exception ex){Trace.TraceWarning(ex.Message);}
                            }
                            if(list){
                                try{available=EdgeDevices.Outputs();}
                                catch(Exception){available=new System.Collections.Generic.List<EdgeDevices.Output>();}
                            }
                            return EdgeDevices.Volume(value,step,toggle);
                        });
                        if(list){
                            outputs=host.excludedOutputs.Visible(available);
                            outputsHidden=available.Count>0&&outputs.Count==0;
                        }
                        if(id!=null)switchFailed=sound.id!=id;
                    }
                    catch(Exception){sound=new EdgeDevices.Sound();}
                    Update();
                }
            }finally{audioBusy=false;}
        }
        internal void WheelVolume(int delta){
            if(disposed||host.exiting||host.reverse||delta==0)return;
            wheelDelta+=delta;
            int ticks=wheelDelta/120;wheelDelta%=120;
            if(popup!=null&&popup.item==1){
                popup.RestartWheelTimeout();
                if(ticks!=0)Audio(-1,ticks*2);
            }else if(ticks!=0)Open(1,ticks*2);
        }
        internal async void Network(bool details){
            int request=++wifiVersion;
            EdgeDevices.Wifi status;
            try{status=await Task.Run(()=>EdgeDevices.ReadWifi(details));}
            catch(Exception){status=new EdgeDevices.Wifi{status="无法读取无线网络"};}
            if(disposed||request!=wifiVersion)return;
            wifi=status;Update();
        }
        void Update(){
            if(disposed)return;
            host.Invalidate(bounds);
            if(popup!=null)popup.RefreshData();
        }
        internal void Launch(string uri){
#if !GLANCE_TEST
            host.Dismiss(IntPtr.Zero);
            try{Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});}
            catch(Exception){MessageBox.Show("无法打开 Windows 网络或声音设置。","Glance");}
#endif
        }
        internal bool HidePanel(){
            if(popup==null)return false;
            CancelBluetooth();popup.Dispose();popup=null;return true;
        }
        void Open(int item,int wheelStep=0){
            bool same=popup!=null&&popup.item==item;
            if(same&&popup.KeepOpen())return;
            HidePanel();if(same)return;
            popup=new EdgePopup(this,item);
            var pos=host.PointToScreen(bounds.Location);
            int x=pos.X+(bounds.Width-popup.Width)/2,y=pos.Y+(bounds.Height-popup.Height)/2;
            int gap=Px(6);
            if(vertical)x=host.edgeSide==2?pos.X+thickness+gap:pos.X-popup.Width-gap;
            else y=host.edgeSide==0?pos.Y+thickness+gap:pos.Y-popup.Height-gap;
            popup.Location=new Point(Math.Max(host.Left+gap,Math.Min(x,host.Right-popup.Width-gap)),
                Math.Max(host.Top+gap,Math.Min(y,host.Bottom-popup.Height-gap)));
            if(wheelStep!=0)popup.StartWheelTimeout();
            popup.Show(host);
            if(item==0)Network(true);
            else if(item==2){bluetoothError=null;ReadBluetooth();}
            else{switchFailed=false;Audio(delta:wheelStep,enumerate:true);}
        }
        int At(Point p){
            if(!bounds.Contains(p))return -1;
            return items[(vertical?p.Y-bounds.Top:p.X-bounds.Left)/thickness];
        }
        internal bool Hover(Point p){
            int i=At(p);
            if(hot!=i){
                if(hot>=0&&buttons[hot].leave!=null)buttons[hot].leave();
                hot=i;host.Invalidate(bounds);
                if(i>=0){
                    host.StopGroupTimer();host.HideBadge();host.HideTitle(true);host.HoverTo(null);
                    if(buttons[i].enter!=null)buttons[i].enter();
                }
                host.Cursor=i>=0?Cursors.Hand:Cursors.Default;
            }
            return i>=0;
        }
        internal bool Wheel(Point p,int delta){
            if(popup!=null&&popup.Bounds.Contains(host.PointToScreen(p))){popup.ScrollPanel(delta);return true;}
            int i=At(p);if(i<0)return false;
            if(buttons[i].wheel!=null)buttons[i].wheel(delta);
            return true;
        }
        internal bool Click(MouseEventArgs e){
            int i=At(e.Location);
            if(i<0)return HidePanel();
            if(!host.exiting)buttons[i].Dispatch(e.Button,e.Clicks);
            return true;
        }
        internal void Draw(Graphics g){
            if(host.reveal<=0||!g.IsVisible(bounds))return;
            var state=g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias;
            int opacity=(int)(255*Math.Min(1,host.reveal));
            for(int slot=0;slot<itemCount;slot++){
                int i=items[slot];
                var b=new Rectangle(bounds.Left+(vertical?0:slot*thickness),bounds.Top+(vertical?slot*thickness:0),thickness,thickness);
                if(hot==i){
                    var r=Rectangle.Inflate(b,-Px(2),-Px(2));
                    using(var shape=Rounded(r,Px(12)))using(var fill=new SolidBrush(Color.FromArgb(opacity/5,Color.White)))g.FillPath(fill,shape);
                }
                string glyph=i==2?"\ue702":sound.muted?"\ue74f":sound.level==0?"\ue992":sound.level<34?"\ue993":sound.level<67?"\ue994":"\ue995";
                bool dim=i==0?wifi==null||!wifi.connected:i==1&&!sound.available;
                using(var fg=new SolidBrush(Color.FromArgb(dim?opacity*2/3:opacity,Color.White)))
                using(var shadow=new SolidBrush(Color.FromArgb(opacity/2,Color.Black))){
                    if(i==0){
                        int cx=b.Left+thickness/2,cy=b.Top+Px(21);
                        DrawWifi(g,shadow,cx,cy+1,dim);
                        DrawWifi(g,fg,cx,cy,dim);
                        continue;
                    }
                    var rect=new RectangleF(b.X,b.Y+1,b.Width,b.Height);
                    using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center}){
                        g.DrawString(glyph,symbols,shadow,rect,format);
                        rect.Y--;g.DrawString(glyph,symbols,fg,rect,format);
                    }
                }
            }
            g.Restore(state);
        }
        void DrawWifi(Graphics g,Brush brush,int x,int y,bool disconnected){
            using(var pen=new Pen(brush,thickness/24f)){
                pen.StartCap=pen.EndCap=LineCap.Round;
                for(int i=1;i<=3;i++){
                    int r=Px(i*4);
                    g.DrawArc(pen,x-r,y-r,2*r,2*r,228,84);
                }
                if(disconnected)g.DrawLine(pen,x-Px(7),y-Px(12),x+Px(7),y);
            }
            float d=thickness/12f;
            g.FillEllipse(brush,x-d/2,y-d/2,d,d);
        }
        public void Dispose(){
            disposed=true;HidePanel();symbols.Dispose();host.Cursor=Cursors.Default;
            foreach(var button in buttons)button.Dispose();
        }
    }
}
