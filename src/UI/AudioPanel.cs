using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Windows.Forms;

internal sealed partial class Overview {
    sealed partial class EdgePopup {
        const int PageSize=7;
        EdgeDevices.Watcher watcher;
        Timer settle;
        Timer wheelTimeout;
        readonly Stopwatch wheelIdle=new Stopwatch();
        internal void StartWheelTimeout(){
            wheelTimeout=new Timer();
            wheelTimeout.Tick+=FadeWheelPanel;
            RestartWheelTimeout();
        }
        internal void RestartWheelTimeout(){
            if(wheelTimeout==null)return;
            wheelTimeout.Stop();
            wheelTimeout.Interval=1500;
            wheelIdle.Restart();
            if(Opacity<1)Opacity=1;
            wheelTimeout.Start();
        }
        void FadeWheelPanel(object sender,EventArgs e){
            if(wheelTimeout==null||bar.popup!=this)return;
            long fade=wheelIdle.ElapsedMilliseconds-1500;
            if(fade>=140){bar.HidePanel();return;}
            wheelTimeout.Interval=16;
            if(fade>0)Opacity=1-fade/140.0;
        }
        internal bool KeepOpen(){
            if(wheelTimeout==null)return false;
            wheelTimeout.Dispose();wheelTimeout=null;
            wheelIdle.Stop();
            if(Opacity<1)Opacity=1;
            return true;
        }
        protected override void OnMouseEnter(EventArgs e){
            KeepOpen();
            base.OnMouseEnter(e);
        }
        FrameClock transition;
        Font symbols;
        ToolTip tip;
        int page,hot=-1,active=-1;
        string currentId,tipText;
        float ring,origin;
        Color tint=Color.LightSkyBlue,fromTint,toTint;
        readonly Stopwatch elapsed=new Stopwatch();
        int Count{get{return bar.outputs==null?0:bar.outputs.Count;}}
        int StartIndex{get{return page*PageSize;}}
        int DotX(int i){return Width/2+(2*(i-StartIndex)-Math.Min(PageSize,Count-StartIndex)+1)*P(16);}
        Rectangle Gear{get{return new Rectangle(Width-P(41),P(3),P(36),P(32));}}
        Rectangle Speaker{get{return new Rectangle(P(5),P(34),P(40),P(40));}}
        void SetupOutputs(){
            symbols=new Font("Segoe MDL2 Assets",P(17),GraphicsUnit.Pixel);
            tip=new ToolTip{ShowAlways=true,InitialDelay=180,ReshowDelay=60};
            settle=new Timer{Interval=120};
            settle.Tick+=delegate{settle.Stop();bar.Audio(enumerate:true);};
            transition=new FrameClock(this);
            transition.Tick+=delegate{
                double t=ClickEase(Math.Min(1,elapsed.ElapsedMilliseconds/145.0));
                ring=origin+(DotX(active)-origin)*(float)t;
                tint=Color.FromArgb((int)(fromTint.R+(toTint.R-fromTint.R)*t),
                    (int)(fromTint.G+(toTint.G-fromTint.G)*t),(int)(fromTint.B+(toTint.B-fromTint.B)*t));
                if(t>=1){tint=toTint;transition.Stop();elapsed.Stop();}
                Invalidate();
            };
            Shown+=delegate{
                if(IsDisposed)return;
                watcher=new EdgeDevices.Watcher(delegate{
                    try{BeginInvoke(new Action(delegate{if(!IsDisposed&&!Disposing){settle.Stop();settle.Start();}}));}
                    catch(InvalidOperationException){}
                });
                SyncOutputs();
            };
        }
        void DisposeOutputs(){
            if(wheelTimeout!=null){wheelTimeout.Dispose();wheelTimeout=null;}
            if(watcher!=null){watcher.Dispose();watcher=null;}
            if(settle!=null)settle.Dispose();
            if(transition!=null)transition.Dispose();
            if(tip!=null)tip.Dispose();
            if(symbols!=null)symbols.Dispose();
        }
        void SyncOutputs(){
            int prior=active;
            active=Count==0?-1:bar.outputs.FindIndex(x=>x.id==bar.sound.id);
            if(active<0){
                transition.Stop();elapsed.Stop();currentId=null;page=0;tint=Color.LightSkyBlue;
            }else{
                int oldPage=page;
                bool changed=currentId!=bar.sound.id;
                if(changed||StartIndex>=Count||active!=prior)page=active/PageSize;
                toTint=MarkerColor(bar.outputs[active].slot);
                if(changed&&prior>=0&&oldPage==page&&prior/PageSize==page){
                    origin=ring;fromTint=tint;elapsed.Restart();transition.Start();
                }else if(!elapsed.IsRunning||prior!=active){
                    transition.Stop();elapsed.Stop();ring=DotX(active);tint=toTint;
                }
                currentId=bar.sound.id;
            }
            if(Visible)UpdateTip(PointToClient(Cursor.Position));
        }
        void Glyph(Graphics g,string icon,Rectangle r,Color color){
            TextRenderer.DrawText(g,icon,symbols,r,color,TextFormatFlags.NoPadding|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        }
        void DrawAudio(Graphics g){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var sound=bar.sound;
            Glyph(g,"\ue713",Gear,Color.Gainsboro);
            Glyph(g,sound.muted?"\ue74f":sound.level<34?"\ue993":sound.level<67?"\ue994":"\ue995",Speaker,ForeColor);
            if(bar.switchFailed)Line(g,"切换失败，请使用系统设置",4,Color.Salmon);
            int left=P(52),y=P(54),w=Width-P(76),x=left+sound.level*w/100;
            using(var pen=new Pen(Color.FromArgb(90,100,117),P(4))){
                pen.StartCap=pen.EndCap=LineCap.Round;
                g.DrawLine(pen,left,y,left+w,y);
                var fill=active>=0&&!elapsed.IsRunning?MarkerColor(bar.outputs[active].slot):tint;
                pen.Color=sound.muted?Color.SlateGray:fill;
                if(x>left)g.DrawLine(pen,left,y,x,y);
            }
            g.FillEllipse(Brushes.White,x-P(7),y-P(7),P(14),P(14));
            if(Count==0){Line(g,bar.outputs==null?"正在读取输出设备…":"没有可用的输出设备",82,Color.LightGray);return;}
            if(page>0)Glyph(g,"\ue76b",new Rectangle(0,P(76),P(28),P(40)),ForeColor);
            if(StartIndex+PageSize<Count)Glyph(g,"\ue76c",new Rectangle(Width-P(28),P(76),P(28),P(40)),ForeColor);
            for(int i=StartIndex;i<Math.Min(Count,StartIndex+PageSize);i++){
                int r=P(i==hot?7:6);
                using(var fill=new SolidBrush(MarkerColor(bar.outputs[i].slot)))
                    g.FillEllipse(fill,DotX(i)-r,P(96)-r,2*r,2*r);
            }
            if(active>=0&&active/PageSize==page)
                using(var outline=new Pen(Color.White,P(2)))g.DrawEllipse(outline,ring-P(10),P(96)-P(10),2*P(10),2*P(10));
        }
        int DotAt(Point p){
            if(Math.Abs(p.Y-P(96))<=P(14))
                for(int i=StartIndex;i<Math.Min(Count,StartIndex+PageSize);i++)
                    if(Math.Abs(p.X-DotX(i))<=P(14))return i;
            return -1;
        }
        void UpdateTip(Point p){
            int i=DotAt(p);
            if(i!=hot){hot=i;Invalidate();}
            string text=i>=0?bar.outputs[i].name:Gear.Contains(p)?"声音设置":Speaker.Contains(p)?
                (active>=0?bar.outputs[active].name+" · ":"")+(bar.sound.muted?"取消静音":"静音"):null;
            if(text!=tipText){tipText=text;tip.SetToolTip(this,text);}
        }
        void MoveAudio(MouseEventArgs e){
            if(dragging&&Capture){AdjustVolume(e.X);return;}
            UpdateTip(e.Location);
            Cursor=hot>=0||Gear.Contains(e.Location)||Math.Abs(e.Y-P(54))<P(18)||
                (Count>PageSize&&e.Y>P(76))?Cursors.Hand:Cursors.Default;
        }
        protected override void OnMouseLeave(EventArgs e){
            if(item==1)UpdateTip(new Point(-1,-1));
            base.OnMouseLeave(e);
        }
        internal void ClickAudio(Point p){
            if(Gear.Contains(p)){bar.Launch("ms-settings:sound");return;}
            if(Speaker.Contains(p)){bar.Audio(-1,0,true);return;}
            if(Math.Abs(p.Y-P(54))<=P(16)&&p.X>=P(45)&&bar.sound.available){
                dragging=true;Capture=true;AdjustVolume(p.X);return;
            }
            int i=DotAt(p);
            if(i>=0){if(i!=active)bar.Audio(target:bar.outputs[i].id);return;}
            if(p.Y<P(76))return;
            if(p.X<P(28)&&page>0)page--;
            else if(p.X>Width-P(28)&&StartIndex+PageSize<Count)page++;
            else return;
            UpdateTip(p);Invalidate();
        }
    }
}
