using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class Overview {
    sealed class ToggleSwitch:CheckBox {
        public ToggleSwitch(){
            AutoSize=false;Cursor=Cursors.Hand;DoubleBuffered=true;
            SetStyle(ControlStyles.UserPaint|ControlStyles.ResizeRedraw,true);
            UseVisualStyleBackColor=false;BackColor=Color.White;AccessibleName="窗口空间记忆";
        }
        protected override void OnCheckedChanged(EventArgs e){
            base.OnCheckedChanged(e);Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            g.Clear(BackColor);
            int h=Math.Max(12,Height*2/3),w=h*2,y=(Height-h)/2,x=Width-w-3;
            Color track=Checked?blue:Color.FromArgb(112,125,144);
            var state=g.Save();
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using(var brush=new SolidBrush(track)){
                g.FillEllipse(brush,x,y,h,h);
                g.FillRectangle(brush,x+h/2,y,w-h,h);
                g.FillEllipse(brush,x+w-h,y,h,h);
            }
            int d=Math.Max(2,h/8);
            g.FillEllipse(Brushes.White,x+d+(Checked?w-h:0),y+d,h-2*d,h-2*d);
            g.Restore(state);
            var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding;
            TextRenderer.DrawText(g,Text,Font,new Rectangle(0,0,x-4,Height),sub,flags);
            TextRenderer.DrawText(g,Checked?"已开启":"已关闭",Font,new Rectangle(0,0,x-h/2,Height),Checked?blue:sub,flags|TextFormatFlags.Right);
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-1,-1));
        }
    }
    sealed class Swatch:Panel {
        public Swatch(){DoubleBuffered=true;ResizeRedraw=true;}
    }
    Form preferences;
    Swatch previewBox;
    static readonly Color ink=Color.FromArgb(30,43,64),sub=Color.FromArgb(90,106,128),blue=Color.FromArgb(35,99,207);
    static Label Caption(Control p,string text,int x,int y,int w,int h,bool bold=false){
        var l=new Label{Text=text,Bounds=new Rectangle(x,y,w,h),ForeColor=bold?ink:sub,TextAlign=ContentAlignment.MiddleLeft};

        p.Controls.Add(l);return l;
    }
    static Button ActionButton(Control p,string text,int x,int y,int w,bool primary=false){
        var b=new Button{Text=text,Bounds=new Rectangle(x,y,w,34),FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,
            BackColor=primary?blue:Color.White,ForeColor=primary?Color.White:blue,Cursor=Cursors.Hand};
        b.FlatAppearance.BorderSize=primary?0:1;b.FlatAppearance.BorderColor=Color.FromArgb(214,222,235);
        p.Controls.Add(b);return b;
    }
    static NumericUpDown Millis(Control p,string text,int y,int value,string unit="ms"){
        Caption(p,text,20,y,145,28);
        var v=new NumericUpDown{Minimum=0,Maximum=3000,Value=value,Bounds=new Rectangle(167,y+1,84,28),TextAlign=HorizontalAlignment.Right,AccessibleName=text};
        p.Controls.Add(v);Caption(p,unit,258,y,35,28);return v;
    }
    // Explicit device-pixel layout keeps .NET Framework controls and native
    // controls on the same scale, including when crossing monitor boundaries.
    sealed class SettingsWindow:Form {
        [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr window);
        public Action<int> ScaleChanged;
        public int CurrentDpi(){
            try{var n=GetDpiForWindow(Handle);if(n>=96)return (int)n;}catch(EntryPointNotFoundException){}
            using(var g=CreateGraphics())return Math.Max(96,(int)Math.Round(g.DpiX));
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x02E0 && ScaleChanged!=null){
                int dpi=m.WParam.ToInt32()&0xffff;
                var rc=(Rect)Marshal.PtrToStructure(m.LParam,typeof(Rect));
                MinimumSize=Size.Empty;
                Bounds=Rectangle.FromLTRB(rc.l,rc.t,rc.r,rc.b);
                ScaleChanged(dpi);
                m.Result=IntPtr.Zero;return;
            }
            base.WndProc(ref m);
        }
    }
    sealed class SettingsLayout:IDisposable {
        readonly SettingsWindow form;
        readonly Panel body=new Panel{AutoScroll=true}, content=new Panel();
        readonly Panel left,right,login,management;
        readonly PictureBox logo;
        readonly Label brand,version,status;
        readonly Button exit,reset,cancel,save,refresh,start;
        readonly Label[] leftText,rightText,loginText,manageText;
        readonly NumericUpDown[] fields;
        readonly TrackBar blur,dark;
        readonly Swatch preview;
        Font normal,medium,section,title;
        bool busy;
        int dpi;
        public SettingsLayout(SettingsWindow f,Panel l,Panel r,Panel a,Panel manage,PictureBox image,Label name,Label release,Label state,
            Button quit,Button defaults,Button back,Button apply,Button reload,Button launch,Swatch swatch,TrackBar frost,TrackBar shade){
            form=f;left=l;right=r;login=a;management=manage;logo=image;brand=name;version=release;status=state;
            exit=quit;reset=defaults;cancel=back;save=apply;refresh=reload;start=launch;
            preview=swatch;blur=frost;dark=shade;
            leftText=Collect<Label>(left);rightText=Collect<Label>(right);loginText=Collect<Label>(login);
            fields=Collect<NumericUpDown>(right);manageText=Collect<Label>(management);
            body.Controls.Add(content);form.Controls.Add(body);
            content.Controls.AddRange(new Control[]{left,right,management,login});
            foreach(var t in new[]{blur,dark}){t.AutoSize=false;t.TickStyle=TickStyle.None;}
            form.ScaleChanged=delegate(int n){Adjust(n,false);};
            form.ClientSizeChanged+=delegate{Layout();};
            Adjust(form.CurrentDpi(),true);
        }
        static T[] Collect<T>(Control owner) where T:Control{
            var list=new List<T>();
            foreach(Control c in owner.Controls)if(c is T)list.Add((T)c);
            return list.ToArray();
        }
        int P(int value){return (int)Math.Round(value*dpi/96.0);}
        static int Measure(string s,Font font){
            return TextRenderer.MeasureText(s,font,Size.Empty,TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine).Width;
        }
        static void Put(Control c,int x,int y,int w,int h){c.SetBounds(x,y,Math.Max(1,w),Math.Max(1,h));}
        public void Adjust(int n,bool initial){
            if(dpi==Math.Max(96,n))return;busy=true;dpi=Math.Max(96,n);
            var prior=new[]{normal,medium,section,title};
            normal=new Font("Microsoft YaHei UI",P(14),FontStyle.Regular,GraphicsUnit.Pixel);
            medium=new Font("Microsoft YaHei UI",P(14),FontStyle.Bold,GraphicsUnit.Pixel);
            section=new Font("Microsoft YaHei UI",P(16),FontStyle.Bold,GraphicsUnit.Pixel);
            title=new Font("Segoe UI",P(24),FontStyle.Bold,GraphicsUnit.Pixel);
            form.Font=normal;brand.Font=title;status.Font=medium;
            foreach(var labels in new[]{leftText,rightText,loginText,manageText})labels[0].Font=section;
            leftText[3].Font=leftText[4].Font=medium;
            foreach(var v in fields){v.Font=normal;v.ThousandsSeparator=false;}
            foreach(var old in prior)if(old!=null)old.Dispose();
            var screen=initial?Screen.FromPoint(Cursor.Position):Screen.FromControl(form);
            var area=screen.WorkingArea;
            int frameW=form.Width-form.ClientSize.Width,frameH=form.Height-form.ClientSize.Height;
            form.MinimumSize=new Size(Math.Min(area.Width,P(430)+frameW),Math.Min(area.Height,P(380)+frameH));
            if(initial){
                int w=Math.Min(P(852)+frameW,area.Width-P(24)),h=Math.Min(P(740)+frameH,area.Height-P(28));
                form.Bounds=new Rectangle(area.X+(area.Width-w)/2,area.Y+(area.Height-h)/2,w,h);
            }
            busy=false;Layout();
        }
        public void Layout(){
            if(busy||form.IsDisposed||dpi==0||form.WindowState==FormWindowState.Minimized)return;
            busy=true;
            try{
                int w=form.ClientSize.Width,h=form.ClientSize.Height;
                int pad=P(w<P(650)?16:24),gap=P(16),head=P(76);
                int btnH=Math.Max(P(38),normal.Height+P(16));
                int[] widths={Math.Max(P(126),Measure(exit.Text,normal)+P(28)),Math.Max(P(106),Measure(reset.Text,normal)+P(24)),P(92),Math.Max(P(116),Measure(save.Text,normal)+P(32))};
                bool wrap=w<2*pad+widths[0]+widths[1]+widths[2]+widths[3]+P(48);
                int foot=btnH+P(36)+(wrap?btnH+P(10):0);
                int y=h-P(18)-btnH;
                Put(exit,pad,wrap?y-btnH-P(10):y,widths[0],btnH);
                Put(save,w-pad-widths[3],y,widths[3],btnH);
                Put(cancel,save.Left-P(10)-widths[2],y,widths[2],btnH);
                Put(reset,wrap?w-pad-widths[1]:cancel.Left-P(10)-widths[1],wrap?exit.Top:y,widths[1],btnH);
                Put(logo,pad,P(19),P(38),P(38));
                int nameW=Measure(brand.Text,title)+P(5);
                Put(brand,logo.Right+P(9),0,nameW,head);
                Put(version,brand.Right+P(2),P(3),P(66),head-P(3));
                Put(status,w-pad-P(100),0,P(100),head);
                int available=Math.Max(1,h-head-foot);
                Put(body,0,head,w,available);
                int row=Math.Max(P(43),fields[0].PreferredHeight+P(12));
                int timingH=P(96)+row*fields.Length,loginH=P(90)+2*btnH;
                int minLeft=P(384),manageH=P(218);
                bool stack=w<P(786);
                int needed=stack?minLeft+timingH+manageH+loginH+3*gap:
                    Math.Max(minLeft+gap+loginH,timingH+gap+manageH);
                int height=Math.Max(available,needed);
                int viewport=w-(height>available?Math.Max(P(21),SystemInformation.VerticalScrollBarWidth+2):0);
                int inner=Math.Max(P(360),viewport-2*pad);
                int leftW=stack?inner:(inner-gap)*52/100;
                int rightW=stack?inner:inner-leftW-gap;
                int lx=pad,rx=stack?pad:pad+leftW+gap;
                int lh=stack?minLeft:height-gap-loginH,ry=stack?lh+gap:0;
                int extra=stack?0:(height-timingH-gap-manageH)*2/3,th=timingH+extra;
                int my=ry+th+gap,mh=stack?manageH:height-my;
                body.SuspendLayout();content.SuspendLayout();
                try{
                    content.Size=new Size(viewport,height);
                    Put(left,lx,0,leftW,lh);Put(right,rx,ry,rightW,th);
                    Put(management,rx,my,rightW,mh);
                    Put(login,lx,stack?my+mh+gap:lh+gap,leftW,loginH);
                    int x=P(20),cap=P(36),line=Math.Max(P(28),normal.Height+P(6));
                    Put(refresh,leftW-x-P(112),P(14),P(112),btnH);
                    Put(leftText[0],x,refresh.Top,refresh.Left-x-P(8),btnH);
                    int track=P(36),block=line+track+P(12);
                    int y1=lh-2*block-P(10);
                    Put(preview,x,refresh.Bottom+P(14),leftW-2*x,y1-refresh.Bottom-P(30));
                    for(int i=0;i<2;i++){
                        int top=y1+i*block;
                        Put(leftText[i+1],x,top,leftW-2*x-P(90),line);
                        Put(leftText[i+3],leftW-x-P(84),top,P(84),line);
                        Put(i==0?blur:dark,x-P(8),top+line+P(3),leftW-2*x+P(16),track);
                    }
                    Put(rightText[0],x,P(12),rightW-2*x,cap);
                    int fieldWidth=Math.Max(P(105),Measure("3000",normal)+P(50));
                    int unitWidth=Math.Max(Measure("ms",normal),Measure("px",normal))+P(6);
                    for(int i=0;i<fields.Length;i++){
                        int center=P(51)+row*i+row/2+extra*(i+1)/(fields.Length+1);
                        int fx=rightW-x-unitWidth-P(9)-fieldWidth;
                        Put(rightText[1+i*2],x,center-line/2,fx-x-P(8),line);
                        var v=fields[i];Put(v,fx,center-v.PreferredHeight/2,fieldWidth,v.PreferredHeight);
                        Put(rightText[2+i*2],v.Right+P(9),center-line/2,unitWidth,line);
                    }
                    Put(rightText[9],x,th-P(42),rightW-2*x,P(34));
                    Put(manageText[0],x,P(12),rightW-2*x,cap);
                    Put(management.Controls["remember"],x,P(54),rightW-2*x,P(34));
                    Put(manageText[1],x,P(89),rightW-2*x,P(32));
                    int split=P(126)+(mh-manageH)/2;
                    Put(management.Controls["rule"],x,split,rightW-2*x,Math.Max(1,P(1)));
                    var minimum=management.Controls["minimum"];
                    int fxMin=rightW-x-unitWidth-P(9)-fieldWidth,cy=split+P(32);
                    Put(manageText[2],x,cy-line/2,fxMin-x-P(8),line);
                    Put(minimum,fxMin,cy-minimum.PreferredSize.Height/2,fieldWidth,minimum.PreferredSize.Height);
                    Put(manageText[3],minimum.Right+P(9),cy-line/2,unitWidth,line);
                    Put(manageText[4],x,cy+P(20),rightW-2*x,P(32));
                    Put(loginText[0],x,P(7),leftW-2*x,cap);
                    Put(start,x,P(46),leftW-2*x,btnH);
                    Put(login.Controls["mode"],x,start.Bottom+P(6),leftW-2*x,btnH);
                    Put(loginText[1],x,login.Controls["mode"].Bottom+P(4),leftW-2*x,P(28));
                }finally{content.ResumeLayout(true);body.ResumeLayout(true);}
            }finally{busy=false;}
        }
        public void Dispose(){foreach(var font in new[]{normal,medium,section,title})if(font!=null)font.Dispose();}
    }


    public void Options(){
        if(preferences!=null&&!preferences.IsDisposed){
            if(preferences.WindowState==FormWindowState.Minimized)preferences.WindowState=FormWindowState.Normal;
            preferences.Show();preferences.Activate();SetForegroundWindow(preferences.Handle);return;
        }
        if(Visible)Dismiss(IntPtr.Zero);
        delayTimer.Stop();
        var f=new SettingsWindow{Text="Glance 设置",FormBorderStyle=FormBorderStyle.Sizable,
            StartPosition=FormStartPosition.Manual,MaximizeBox=true,BackColor=Color.FromArgb(241,245,250),
            ClientSize=new Size(748,540),AutoScaleMode=AutoScaleMode.None};
        preferences=f;
        f.SuspendLayout();

        var icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);f.Icon=icon;
        var logo=new PictureBox{Image=icon.ToBitmap(),Bounds=new Rectangle(24,20,34,34),SizeMode=PictureBoxSizeMode.Zoom};
        f.Controls.Add(logo);
        var brand=Caption(f,"Glance",69,13,135,44);
        var version=Caption(f,Glance.Version,179,20,60,34);
        var status=Caption(f,"●  运行中",574,18,149,34,true);status.TextAlign=ContentAlignment.MiddleRight;status.ForeColor=Color.FromArgb(15,127,90);
        var left=new Panel{Bounds=new Rectangle(24,74,380,388),BackColor=Color.White};
        var right=new Panel{Bounds=new Rectangle(420,74,304,230),BackColor=Color.White};
        var management=new Panel{BackColor=Color.White};
        var login=new Panel{Bounds=new Rectangle(420,320,304,142),BackColor=Color.White};
        f.Controls.AddRange(new Control[]{left,right,management,login});
        Caption(left,"概览背景",18,12,178,32,true);
        var refresh=ActionButton(left,"刷新壁纸",264,12,98);
        refresh.Click+=delegate{Warm();};
        var preview=new Swatch{Bounds=new Rectangle(18,58,344,148),BackColor=BackColor};
        left.Controls.Add(preview);previewBox=preview;
        Caption(left,"毛玻璃强度",18,220,190,26);
        Caption(left,"背景暗度",18,298,190,26);
        var av=Caption(left,"",270,220,92,26,true);var bv=Caption(left,"",270,298,92,26,true);
        av.TextAlign=bv.TextAlign=ContentAlignment.MiddleRight;
        var blur=new TrackBar{AccessibleName="毛玻璃强度",Minimum=0,Maximum=100,TickFrequency=10,LargeChange=5,Value=frost,Bounds=new Rectangle(10,249,360,42)};
        var darkness=new TrackBar{AccessibleName="背景暗度",Minimum=0,Maximum=100,TickFrequency=10,LargeChange=5,Value=shadePercent,Bounds=new Rectangle(10,327,360,42)};
        left.Controls.AddRange(new Control[]{blur,darkness});
        EventHandler change=delegate{av.Text=blur.Value+"%";bv.Text=darkness.Value+"%";preview.Invalidate();};
        blur.ValueChanged+=change;darkness.ValueChanged+=change;
        preview.Paint+=delegate(object sender,PaintEventArgs e){
            Rectangle area=Screen.FromControl(f).Bounds;
            Surface wall;
            if(!walls.TryGetValue(area,out wall)){
                TextRenderer.DrawText(e.Graphics,"壁纸加载中，可点击刷新",f.Font,preview.ClientRectangle,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);return;
            }
            var box=Fit(preview.ClientRectangle,area.Size);
            e.Graphics.Clear(Color.FromArgb(235,240,247));
            PaintGlass(e.Graphics,wall,area.Size,new Rectangle(Point.Empty,area.Size),box.Location,blur.Value,darkness.Value,box.Size);
        };
        f.Move+=delegate{preview.Invalidate();};
        Caption(right,"切换动画",20,12,254,32,true);
        var wait=Millis(right,"松键后等待",46,delay);
        var duration=Millis(right,"切入时长",84,ms);
        var outgoing=Millis(right,"切出时长",122,exitMs);
        var moveTime=Millis(right,"关闭后重排",160,moveMs);
        Caption(right,"0–3000 ms，填 0 关闭对应效果",20,206,290,30);
        Caption(management,"窗口管理",20,12,254,32,true);
        var memory=new ToggleSwitch{Name="remember",Text="窗口空间记忆",Checked=remember};
        management.Controls.Add(memory);
        Caption(management,"增减窗口时，尽量保留其他窗口的位置。",20,90,300,32);
        management.Controls.Add(new Panel{Name="rule",BackColor=Color.FromArgb(225,231,239)});
        var minimum=Millis(management,"最小预览宽度",142,minPreview,"px");
        minimum.Name="minimum";minimum.Minimum=240;minimum.Maximum=600;minimum.Increment=10;
        Caption(management,"240–600 px，超出一屏时可上下滚动。",20,180,276,32);
        Caption(login,"启动与运行",20,12,260,32,true);
        var start=ActionButton(login,"读取自启动状态…",20,50,264);start.Enabled=false;
        bool elevated=RunMode.Elevated;
        var mode=ActionButton(login,elevated?"切换到普通模式":"切换到增强模式（管理员）",20,92,264);
        mode.Name="mode";
        Caption(login,elevated?"增强模式 · 切换权限不改变自启动":"普通模式 · 切换权限不改变自启动",20,138,276,42);
        mode.Click+=delegate{RunMode.Switch(f);};
        start.Click+=delegate{StartupService.ToggleStartup(start);};
        f.Shown+=delegate{f.BeginInvoke(new Action(delegate{if(!f.IsDisposed)StartupService.RefreshStartup(start);}));};
        var exit=ActionButton(f,"退出 Glance",24,483,128);
        exit.ForeColor=sub;
        var reset=ActionButton(f,"恢复默认",394,483,100);
        reset.Click+=delegate{memory.Checked=true;minimum.Value=360;wait.Value=0;duration.Value=240;outgoing.Value=220;moveTime.Value=200;blur.Value=DefaultFrost;darkness.Value=DefaultShade;};
        var cancel=ActionButton(f,"取消",504,483,92);
        var save=ActionButton(f,"保存设置",606,483,118,true);
        save.Click+=delegate{
            if(remember!=memory.Checked||minPreview!=(int)minimum.Value)ForgetSlots();
            remember=memory.Checked;Preferences.Save("RememberLayout",remember?1:0);
            minPreview=(int)minimum.Value;Preferences.Save("MinPreviewWidth",minPreview);delay=(int)wait.Value;ms=(int)duration.Value;exitMs=(int)outgoing.Value;moveMs=(int)moveTime.Value;Preferences.Save("Reflow29",moveMs);
            frost=blur.Value;shadePercent=darkness.Value;
            Preferences.Save("Delay22",delay);Preferences.Save("Motion21",ms);Preferences.Save("Exit25",exitMs);
            Preferences.Save("Frost26",frost);Preferences.Save("Shade26",shadePercent);
            DropScene();f.Close();
        };
        exit.Click+=delegate{f.Close();Application.ExitThread();};
        cancel.Click+=delegate{f.Close();};f.CancelButton=cancel;f.AcceptButton=save;
        var layout=new SettingsLayout(f,left,right,login,management,logo,brand,version,status,exit,reset,cancel,save,refresh,start,preview,blur,darkness);
        f.Tag=layout;
        f.Disposed+=delegate{layout.Dispose();};
        f.FormClosed+=delegate{previewBox=null;preferences=null;logo.Image.Dispose();icon.Dispose();};
        change(null,EventArgs.Empty);
        f.ResumeLayout(true);f.Show();f.Activate();
    }

}





