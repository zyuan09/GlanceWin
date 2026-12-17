using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Linq;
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
        var l=new Label{UseMnemonic=false,Text=text,Bounds=new Rectangle(x,y,w,h),ForeColor=bold?ink:sub,TextAlign=ContentAlignment.MiddleLeft};

        p.Controls.Add(l);return l;
    }
    static Button ActionButton(Control p,string text,int x,int y,int w,bool primary=false){
        var b=new Button{Text=text,Bounds=new Rectangle(x,y,w,34),FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,
            BackColor=primary?blue:Color.White,ForeColor=primary?Color.White:blue,Cursor=Cursors.Hand};
        b.FlatAppearance.BorderSize=primary?0:1;b.FlatAppearance.BorderColor=Color.FromArgb(214,222,235);
        p.Controls.Add(b);return b;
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

    sealed partial class SettingsLayout:IDisposable {
        readonly SettingsWindow f;
        readonly Overview o;
        readonly Panel body=new Panel{AutoScroll=true},surface=new Panel(),nav=new Panel{BackColor=Color.White};
        readonly Swatch page=new Swatch();
        readonly Button[] links=new Button[6];
        readonly string[] names={"概览背景","切换动画","窗口管理","后台应用","启动与运行","关于"};
        readonly string[] glyphs={"\ue91b","\ue7c1","\ue8a7","\ue71d","\ue7e8","\ue946"};
        readonly Timer slide=new Timer{Interval=15};
        readonly Stopwatch clock=new Stopwatch();
        readonly List<Font> fonts=new List<Font>();
        int dpi,current;
        Font normal,title,symbol;
        int P(int n){return (int)Math.Round(n*dpi/96.0);}
        Rectangle Box(int x,int y,int w,int h){return new Rectangle(P(x),P(y),P(w),P(h));}
        Label TextAt(Control c,string text,int x,int y,int w,int h,bool strong=false){
            return Caption(c,text,P(x),P(y),P(w),P(h),strong);
        }
        Button ButtonAt(Control c,string text,int x,int y,int w,bool main=false){
            var b=ActionButton(c,text,P(x),P(y),P(w),main);b.Height=P(36);return b;
        }
        Panel Card(int y,int h){
            var panel=new Panel{Bounds=Box(0,y,530,h),BackColor=Color.White};
            using(var path=Rounded(panel.ClientRectangle,P(20)))panel.Region=new Region(path);
            page.Controls.Add(panel);return panel;
        }
        public SettingsLayout(Overview owner,SettingsWindow form){
            o=owner;f=form;current=Preferences.Read("SettingsPage",0,5);
            f.Controls.Add(body);body.Dock=DockStyle.Fill;
            body.Controls.Add(surface);surface.Controls.AddRange(new Control[]{nav,page});
            f.ScaleChanged=n=>Adjust(n,false);
            f.Resize+=delegate{Center();};
            f.Move+=delegate{if(o.previewBox!=null)o.previewBox.Invalidate();};
            slide.Tick+=delegate{
                double t=Math.Min(1,clock.Elapsed.TotalMilliseconds/120);
                page.Top=P(22+(int)(8*(1-t)*(1-t)));if(t>=1)slide.Stop();
            };
            o.AppsChanged+=ReloadList;
            Adjust(f.CurrentDpi(),true);
        }
        void Center(){
            surface.Location=new Point(Math.Max(0,(body.ClientSize.Width-surface.Width)/2)+body.AutoScrollPosition.X,
                Math.Max(0,(body.ClientSize.Height-surface.Height)/2)+body.AutoScrollPosition.Y);
        }
        static void Clear(Control c){while(c.Controls.Count>0)c.Controls[0].Dispose();}
        public void Adjust(int scale,bool initial){
            dpi=scale;slide.Stop();
            body.SuspendLayout();Clear(nav);Clear(page);surface.Font=null;
            foreach(var font in fonts)font.Dispose();fonts.Clear();
            normal=new Font("Microsoft YaHei UI",P(14),GraphicsUnit.Pixel);
            title=new Font("Microsoft YaHei UI",P(21),FontStyle.Bold,GraphicsUnit.Pixel);
            symbol=new Font("Segoe MDL2 Assets",P(17),GraphicsUnit.Pixel);
            fonts.AddRange(new[]{normal,title,symbol});
            surface.Font=normal;surface.Size=new Size(P(774),P(542));
            if(initial){
                var area=Screen.FromPoint(Cursor.Position).WorkingArea;
                f.ClientSize=surface.Size;
                f.Size=new Size(Math.Min(area.Width,f.Width),Math.Min(area.Height,f.Height));
                f.Location=new Point(area.Left+(area.Width-f.Width)/2,area.Top+(area.Height-f.Height)/2);
            }
            nav.Bounds=Box(0,0,190,542);page.Bounds=Box(216,22,532,506);
            var logo=new Swatch{Bounds=Box(20,27,31,31)};
            logo.Paint+=delegate(object sender,PaintEventArgs e){e.Graphics.DrawIcon(f.Icon,logo.ClientRectangle);};nav.Controls.Add(logo);
            TextAt(nav,"Glance",59,18,120,46,true).Font=title;
            for(int i=0;i<links.Length;i++){
                int n=i;
                var b=links[i]=ButtonAt(nav,names[i],12,87+i*49,166);
                b.Height=P(42);b.FlatAppearance.BorderSize=0;b.TextAlign=ContentAlignment.MiddleLeft;
                b.Padding=new Padding(P(40),0,0,0);
                b.Paint+=delegate(object sender,PaintEventArgs e){
                    TextRenderer.DrawText(e.Graphics,glyphs[n],symbol,new Rectangle(P(12),0,P(25),b.Height),b.ForeColor,
                        TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
                };
                b.Click+=delegate{if(current!=n)SelectPage(n,true);};
            }
            TextAt(nav,"●  运行中",23,435,145,30).ForeColor=Color.SeaGreen;
            ButtonAt(nav,"退出 Glance",18,477,152).Click+=delegate{f.Close();Application.ExitThread();};
            SelectPage(current,false);body.ResumeLayout(true);Center();
        }
        public void SelectPage(int n,bool save){
            slide.Stop();current=n;
            if(save)Preferences.Save("SettingsPage",n);
            for(int i=0;i<links.Length;i++){
                links[i].BackColor=n==i?Color.FromArgb(227,239,255):Color.White;
                links[i].ForeColor=n==i?blue:ink;
            }
            page.SuspendLayout();o.previewBox=null;list=null;Clear(page);
            TextAt(page,names[n],0,0,210,40,true).Font=title;
            if(n<4){
                TextAt(page,"更改自动保存",292,3,115,34);
                ButtonAt(page,"恢复本页默认",410,2,120).Click+=delegate{ResetPage();};
            }
            switch(n){
                case 0:Background();break;
                case 1:
                    Number(60,"松键后等待",o.delay,"Delay22",v=>o.delay=v);
                    Number(144,"切入时长",o.ms,"Motion21",v=>o.ms=v);
                    Number(228,"切出时长",o.exitMs,"Exit25",v=>o.exitMs=v);
                    Number(312,"关闭后重排",o.moveMs,"Reflow29",v=>o.moveMs=v);
                    TextAt(page,"范围为 0–3000 毫秒，设为 0 可关闭对应效果。",4,411,510,40);break;
                case 2:
                    Switch(Card(60,90),"窗口空间记忆","增减窗口时尽量保留其他窗口的位置。",o.remember,"RememberLayout",v=>{o.remember=v;o.ForgetSlots();});
                    Switch(Card(164,90),"悬停微动效","指针移到窗口上时轻微放大预览。",o.hoverEnabled,"Hover",v=>o.hoverEnabled=v);
                    Number(268,"最小预览宽度",o.minPreview,"MinPreviewWidth",v=>{o.minPreview=v;o.ForgetSlots();},true);
                    TextAt(page,"范围为 240–600 像素，超出一屏时可上下滚动。",4,356,522,40);break;
                case 3:DockPage();break;
                case 4:
                    var login=Card(60,130);
                    TextAt(login,"登录自启动",18,12,470,36,true);
                    var start=ButtonAt(login,"读取自启动状态…",18,64,494);
                    start.Click+=delegate{StartupService.ToggleStartup(start);};
                    StartupService.RefreshStartup(start);
                    var mode=Card(206,162);
                    TextAt(mode,RunMode.Elevated?"增强模式 · 管理员":"普通模式",18,10,470,36,true);
                    TextAt(mode,"切换权限会重启 Glance，保留原有自启动方式。",18,50,490,32);
                    ButtonAt(mode,RunMode.Elevated?"切换到普通模式":"切换到增强模式（管理员）",18,100,494).Click+=delegate{RunMode.Switch(f);};break;
                case 5:
                    var about=Card(60,230);
                    TextAt(about,"Glance  "+Glance.Version,20,18,465,45,true).Font=title;
                    TextAt(about,"单按 Win 打开概览，按 Esc 返回原窗口。",20,75,485,38);
                    TextAt(about,"开源许可  ·  0BSD",20,115,485,38);
                    ButtonAt(about,"GitHub 项目",20,168,155,true).Click+=delegate{Browse("");};
                    ButtonAt(about,"问题反馈",190,168,135).Click+=delegate{Browse("/issues");};break;
            }
            page.ResumeLayout(true);page.Top=P(save?30:22);
            if(save){clock.Restart();slide.Start();}
        }
        void Browse(string path){
            var url="https://github.com/zyuan09/GlanceWin"+path;
            try{RunMode.DesktopShell().ShellExecute(url,"","","open",1);}catch{MessageBox.Show(f,url);}
        }
        void Switch(Panel card,string name,string hint,bool on,string key,Action<bool> update){
            var toggle=new ToggleSwitch{Text=name,AccessibleName=name,Checked=on,Bounds=Box(18,10,494,34)};
            toggle.CheckedChanged+=delegate{update(toggle.Checked);Preferences.Save(key,toggle.Checked?1:0);};
            card.Controls.Add(toggle);TextAt(card,hint,18,46,495,32);
        }
        void Number(int y,string name,int value,string key,Action<int> update,bool width=false){
            var panel=Card(y,70);TextAt(panel,name,18,16,290,38,true);
            var v=new NumericUpDown{AccessibleName=name,Minimum=width?240:0,Maximum=width?600:3000,Value=value,
                Increment=width?10:5,TextAlign=HorizontalAlignment.Right,Bounds=Box(329,21,120,32)};
            panel.Controls.Add(v);TextAt(panel,width?"px":"ms",463,15,50,38);
            v.ValueChanged+=delegate{update((int)v.Value);Preferences.Save(key,(int)v.Value);};
            v.TextChanged+=delegate{
                int k;
                if(int.TryParse(v.Text,out k)&&k>=v.Minimum&&k<=v.Maximum){
                    update(k);Preferences.Save(key,k);
                }
            };
        }
        void Slider(Panel card,int y,string title,int val,string key,Action<int> update,bool size=false){
            TextAt(card,title,18,y,270,30,true);
            string suffix=size?" px":"%";
            var label=TextAt(card,val+suffix,420,y,90,30);label.TextAlign=ContentAlignment.MiddleRight;
            var bar=new TrackBar{AccessibleName=title,AutoSize=false,Minimum=size?32:0,Maximum=size?72:100,Value=val,
                TickStyle=TickStyle.None,Bounds=Box(10,y+33,510,32)};
            card.Controls.Add(bar);
            bar.ValueChanged+=delegate{label.Text=bar.Value+suffix;update(bar.Value);Preferences.Save(key,bar.Value);};
        }
        void Background(){
            var card=Card(58,435);
            TextAt(card,"当前壁纸",18,10,240,38,true);
            ButtonAt(card,"刷新壁纸",400,10,112).Click+=delegate{o.Warm();};
            var preview=o.previewBox=new Swatch{Bounds=Box(18,57,494,207),BackColor=o.BackColor};
            card.Controls.Add(preview);
            preview.Paint+=delegate(object sender,PaintEventArgs e){
                var area=Screen.FromControl(f).Bounds;Surface wall;
                if(!o.walls.TryGetValue(area,out wall)){
                    TextRenderer.DrawText(e.Graphics,"壁纸加载中，可点击刷新",normal,preview.ClientRectangle,Color.White,
                        TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);return;
                }
                var box=Fit(preview.ClientRectangle,area.Size);
                e.Graphics.Clear(Color.FromArgb(235,240,247));
                PaintGlass(e.Graphics,wall,area.Size,new Rectangle(Point.Empty,area.Size),box.Location,o.frost,o.shadePercent,box.Size);
            };
            Slider(card,277,"毛玻璃强度",o.frost,"Frost26",v=>{o.frost=v;o.DropScene();preview.Invalidate();});
            Slider(card,352,"背景暗度",o.shadePercent,"Shade26",v=>{o.shadePercent=v;o.DropScene();preview.Invalidate();});
        }
        void ResetPage(){
            foreach(Control panel in page.Controls)foreach(Control c in panel.Controls){
                var bar=c as TrackBar;var number=c as NumericUpDown;var toggle=c as ToggleSwitch;
                if(toggle!=null)toggle.Checked=true;
                if(bar!=null)bar.Value=current==3?48:bar.AccessibleName=="毛玻璃强度"?DefaultFrost:DefaultShade;
                if(number!=null)number.Value=current==2?360:number.AccessibleName=="松键后等待"?0:number.AccessibleName=="切入时长"?240:number.AccessibleName=="切出时长"?220:200;
            }
        }
        public void Dispose(){o.AppsChanged-=ReloadList;slide.Dispose();foreach(var font in fonts)font.Dispose();}
    }
    public void Options(){
        if(preferences!=null&&!preferences.IsDisposed){
            if(preferences.WindowState==FormWindowState.Minimized)preferences.WindowState=FormWindowState.Normal;
            preferences.Show();preferences.Activate();SetForegroundWindow(preferences.Handle);return;
        }
        if(Visible)Dismiss(IntPtr.Zero);
        delayTimer.Stop();
        var f=new SettingsWindow{Text="Glance 设置",StartPosition=FormStartPosition.Manual,
            BackColor=Color.FromArgb(242,246,251),AutoScaleMode=AutoScaleMode.None,KeyPreview=true};
        preferences=f;
        var icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);f.Icon=icon;
        var layout=new SettingsLayout(this,f);f.Tag=layout;
        f.KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Escape)f.Close();};
        f.Disposed+=delegate{layout.Dispose();previewBox=null;preferences=null;icon.Dispose();};
        f.Show();f.Activate();
    }
}
