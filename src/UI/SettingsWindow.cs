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
            int h=Math.Max(12,Height*3/5),w=h*2,y=(Height-h)/2,x=Width-w-3;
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
            TextRenderer.DrawText(g,Text,Font,new Rectangle(0,0,x-4*h,Height),ink,flags|TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g,Checked?"已开启":"已关闭",Font,new Rectangle(0,0,x-h/2,Height),Checked?blue:sub,flags|TextFormatFlags.Right);
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-1,-1));
        }
    }
    sealed class Swatch:Panel {
        public Swatch(){DoubleBuffered=true;ResizeRedraw=true;}
    }
    Form preferences;
    Swatch previewBox;
    static readonly Color ink=Color.FromArgb(27,39,57),sub=Color.FromArgb(85,99,120),blue=Color.FromArgb(32,94,196);
    static Label Caption(Control p,string text,int x,int y,int w,int h,bool bold=false){
        var l=new Label{UseMnemonic=false,Text=text,Bounds=new Rectangle(x,y,w,h),ForeColor=bold?ink:sub,TextAlign=ContentAlignment.MiddleLeft};

        p.Controls.Add(l);return l;
    }
    static Button ActionButton(Control p,string text,int x,int y,int w,bool primary=false){
        var b=new Button{Text=text,Bounds=new Rectangle(x,y,w,34),FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,
            BackColor=primary?blue:Color.White,ForeColor=primary?Color.White:blue,Cursor=Cursors.Hand};
        b.FlatAppearance.BorderSize=primary?0:1;b.FlatAppearance.BorderColor=Color.FromArgb(214,222,235);
        b.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(26,79,169):Color.FromArgb(239,245,254);
        b.FlatAppearance.MouseDownBackColor=primary?Color.FromArgb(20,66,146):Color.FromArgb(218,233,254);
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
        readonly Button[] links=new Button[12];
        readonly string[] names={"概览背景","切换动画","窗口管理","后台应用","启动与运行","快捷键","关于","窗口分组","智能排除","窗口预览","壁纸轮换","状态栏"};
        readonly string[] glyphs={"\ueb9f","\ue7c1","\ue8a7","\ue71d","\ue7e8","\ue765","\ue946","\ue8a9","\ue711","\ue91b","\ue895","\ue9e9"};
        readonly string[] summaries={
            "只改变概览画面，不修改 Windows 桌面。","设置打开、退出概览和关闭窗口时的动画时长。",
            "调整窗口排列、间距和悬停效果。","管理概览底部 Dock 中的常驻应用。",
            "设置登录自启动和运行权限。","选择如何处理 Alt + Tab 组合键。",
            "版本信息、项目主页和问题反馈。","为同一应用的多个窗口设置分组条件。",
            "按程序或窗口标题指定处理方式。","调整缩略图上的应用图标、标题和颜色标记。",
            "从指定文件夹定时更换 Windows 桌面壁纸。","在概览边缘查看 Wi-Fi 和调节音量。"
        };
        readonly Timer slide=new Timer{Interval=15};
        readonly Stopwatch clock=new Stopwatch();
        readonly List<Font> fonts=new List<Font>();
        int dpi,current;
        Font normal,title,symbol,small;
        bool compact;
        int P(int n){return (int)Math.Round(n*dpi/96.0);}
        Rectangle Box(int x,int y,int w,int h){return new Rectangle(P(x),P(y),P(w),P(h));}
        Label TextAt(Control c,string text,int x,int y,int w,int h,bool strong=false){
            return Caption(c,text,P(x),P(y),P(w),P(h),strong);
        }
        Button ButtonAt(Control c,string text,int x,int y,int w,bool main=false){
            var b=ActionButton(c,text,P(x),P(y),P(w),main);b.Height=P(36);return b;
        }
        Panel Card(int y,int h){
            var panel=new Swatch{Bounds=Box(0,y,530,h),BackColor=Color.White};
            using(var path=Rounded(panel.ClientRectangle,P(20)))panel.Region=new Region(path);
            panel.Paint+=delegate(object sender,PaintEventArgs e){
                var bounds=panel.ClientRectangle;bounds.Width--;bounds.Height--;
                using(var path=Rounded(bounds,P(20)))
                using(var pen=new Pen(Color.FromArgb(223,229,238))){
                    e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    e.Graphics.DrawPath(pen,path);
                }
            };
            page.Controls.Add(panel);return panel;
        }
        public SettingsLayout(Overview owner,SettingsWindow form){
            o=owner;f=form;current=Preferences.Read("SettingsPage",0,11);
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
            var area=initial?Screen.FromPoint(Cursor.Position).WorkingArea:Screen.FromControl(f).WorkingArea;
            BuildLayout(scale,initial,area);
        }
        void BuildLayout(int scale,bool initial,Rectangle area){
            dpi=scale;slide.Stop();
            body.SuspendLayout();Clear(nav);Clear(page);surface.Font=null;
            foreach(var font in fonts)font.Dispose();fonts.Clear();
            normal=new Font("Microsoft YaHei UI",P(14),GraphicsUnit.Pixel);
            title=new Font("Microsoft YaHei UI",P(21),FontStyle.Bold,GraphicsUnit.Pixel);
            symbol=new Font("Segoe MDL2 Assets",P(17),GraphicsUnit.Pixel);
            small=new Font("Microsoft YaHei UI",P(13),GraphicsUnit.Pixel);
            fonts.AddRange(new[]{normal,title,symbol,small});
            compact=area.Height<P(590)+f.Height-f.ClientSize.Height;
            int height=compact?542:590;
            surface.Font=normal;surface.Size=new Size(P(774),P(height));
            if(initial){
                f.ClientSize=surface.Size;
                f.Size=new Size(Math.Min(area.Width,f.Width),Math.Min(area.Height,f.Height));
                f.Location=new Point(area.Left+(area.Width-f.Width)/2,area.Top+(area.Height-f.Height)/2);
            }
            nav.Bounds=Box(0,0,190,height);page.Bounds=Box(216,22,532,compact?506:546);
            var logo=new Swatch{Bounds=Box(19,16,32,32)};
            logo.Paint+=delegate(object sender,PaintEventArgs e){e.Graphics.DrawIcon(f.Icon,logo.ClientRectangle);};nav.Controls.Add(logo);
            TextAt(nav,"Glance",60,9,118,44,true).Font=title;
            int y=58,step=compact?29:33;
            int[] order={2,9,7,8,1,5,0,10,11,3,4,6};
            for(int i=0;i<links.Length;i++){
                if(i==0||i==6||i==8){
                    if(i!=0)y+=5;
                    TextAt(nav,i==0?"窗口与切换":i==6?"背景与壁纸":"应用与系统",20,y,150,23).Font=small;
                    y+=24;
                }
                int n=order[i];
                var b=links[n]=ButtonAt(nav,names[n],10,y,170);
                b.Height=P(step-2);y+=step;
                b.FlatAppearance.BorderSize=0;b.TextAlign=ContentAlignment.MiddleLeft;
                b.Padding=new Padding(P(43),0,0,0);
                using(var path=Rounded(b.ClientRectangle,P(12)))b.Region=new Region(path);
                b.Paint+=delegate(object sender,PaintEventArgs e){
                    if(n==current)using(var accent=new SolidBrush(blue))
                        e.Graphics.FillRectangle(accent,P(2),(b.Height-P(16))/2,P(3),P(16));
                    TextRenderer.DrawText(e.Graphics,glyphs[n],symbol,new Rectangle(P(12),0,P(25),b.Height),b.ForeColor,
                        TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
                };
                b.Click+=delegate{if(current!=n)SelectPage(n,true);};
            }
            var state=TextAt(nav,"● 运行中",15,height-49,72,36);
            state.Font=small;state.ForeColor=Color.FromArgb(28,119,89);
            var quit=ButtonAt(nav,"退出",98,height-49,78);
            quit.AccessibleName="退出 Glance";quit.ForeColor=sub;
            quit.Click+=delegate{f.Close();Application.ExitThread();};
            SelectPage(current,false);body.ResumeLayout(true);Center();
        }
        public void SelectPage(int n,bool save){
            slide.Stop();current=n;
            if(save)Preferences.Save("SettingsPage",n);
            for(int i=0;i<links.Length;i++){
                links[i].BackColor=n==i?Color.FromArgb(228,239,255):Color.White;
                links[i].ForeColor=n==i?blue:ink;
            }
            page.SuspendLayout();o.previewBox=null;list=null;Clear(page);
            TextAt(page,names[n],0,0,210,40,true).Font=title;
            if(n<4||n==5||n==7||n==9||n==10||n==11){
                var saved=TextAt(page,"更改自动保存",282,3,115,34);
                saved.Font=small;saved.TextAlign=ContentAlignment.MiddleRight;
                var reset=ButtonAt(page,"恢复本页默认",410,2,120);
                reset.Name="ResetPage";reset.Click+=delegate{ResetPage();};
            }
            switch(n){
                case 0:Background();break;
                case 10:RotationPage();break;
                case 11:EdgePage();break;
                case 1:
                    Number(56,"松开 Win 后的等待时间",o.delay,"Delay22",v=>o.delay=v,false,"等待结束后才会打开概览。");
                    Number(144,"进入概览",o.ms,"Motion21",v=>o.ms=v,false,"窗口缩小并排列成卡片的时间。");
                    Number(232,"退出概览",o.exitMs,"Exit25",v=>o.exitMs=v,false,"从卡片切换到目标窗口的时间。");
                    Number(320,"关闭窗口后重新排列",o.moveMs,"Reflow29",v=>o.moveMs=v,false,"其余卡片移动到新位置的时间。");
                    TextAt(page,"可设置 0–3000 毫秒。设为 0 可跳过对应的等待或动画。",4,406,522,50);break;
                case 2:WindowLayout();break;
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
                case 7:Grouping();break;
                case 8:Exclusions();break;
                case 9:PreviewIcons();break;
                case 5:Shortcuts();break;
                case 6:
                    var about=Card(60,230);
                    TextAt(about,"Glance  "+Glance.Version,20,18,465,45,true).Font=title;
                    TextAt(about,"单按 Win 打开概览，按 Esc 返回原窗口。",20,75,485,38);
                    TextAt(about,"开源许可  ·  0BSD",20,115,485,38);
                    ButtonAt(about,"GitHub 项目",20,168,155,true).Click+=delegate{Browse("");};
                    ButtonAt(about,"问题反馈",190,168,135).Click+=delegate{Browse("/issues");};break;
            }
            if(!compact){
                foreach(Control c in page.Controls)if(c.Top>=P(48))c.Top+=P(33);
                TextAt(page,summaries[n],0,43,528,31).Font=small;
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
            card.Controls.Add(toggle);TextAt(card,hint,18,46,495,30).Font=small;
        }
        void Number(int y,string name,int value,string key,Action<int> update,bool width=false,string hint=null){
            var panel=Card(y,hint==null?70:78);
            TextAt(panel,name,18,hint==null?16:6,300,34,true);
            if(hint!=null)TextAt(panel,hint,18,40,300,30).Font=small;
            var v=new NumericUpDown{AccessibleName=name,Minimum=width?240:0,Maximum=width?600:3000,Value=value,
                Increment=width?10:5,TextAlign=HorizontalAlignment.Right,Bounds=Box(329,hint==null?21:25,120,32)};
            panel.Controls.Add(v);TextAt(panel,width?"px":"毫秒",463,hint==null?15:19,55,38);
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
            var bar=new TrackBar{AccessibleName=title,AutoSize=false,Minimum=size?(key=="PreviewPixels"?24:32):0,Maximum=size?72:100,Value=val,
                TickStyle=TickStyle.None,Bounds=Box(10,y+33,510,32)};
            card.Controls.Add(bar);
            bar.ValueChanged+=delegate{label.Text=bar.Value+suffix;update(bar.Value);Preferences.Save(key,bar.Value);};
        }
        void WindowLayout(){
            var card=Card(52,182);
            TextAt(card,"排列方式",18,6,200,30,true);
            var names=new[]{"自然","均衡","网格"};
            var hints=new[]{"尽量靠近窗口原位","分行居中，底部对齐","固定行列，保留比例"};
            var explanation=TextAt(card,hints[o.layoutStyle],218,6,294,30);
            explanation.TextAlign=ContentAlignment.MiddleRight;explanation.Font=small;
            for(int i=0;i<3;i++){
                int mode=i;
                var choice=new RadioButton{Appearance=Appearance.Button,FlatStyle=FlatStyle.Flat,
                    Bounds=Box(18+i*168,41,158,62),Cursor=Cursors.Hand,Tag=i,
                    AccessibleName=names[i],AccessibleDescription=hints[i],Checked=o.layoutStyle==i};
                choice.FlatAppearance.CheckedBackColor=Color.FromArgb(233,242,255);
                choice.FlatAppearance.MouseOverBackColor=Color.FromArgb(242,247,254);
                choice.FlatAppearance.BorderColor=choice.Checked?blue:Color.FromArgb(218,225,235);
                choice.Paint+=delegate(object sender,PaintEventArgs e){
                    Color color=choice.Checked?blue:sub;
                    DrawLayoutGlyph(e.Graphics,mode,color);
                    TextRenderer.DrawText(e.Graphics,names[mode],normal,Box(85,10,66,42),color,
                        TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
                };
                choice.CheckedChanged+=delegate{
                    choice.FlatAppearance.BorderColor=choice.Checked?blue:Color.FromArgb(218,225,235);
                    if(!choice.Checked)return;
                    explanation.Text=hints[mode];
                    o.layoutStyle=mode;o.ForgetSlots();Preferences.Save("LayoutStyle",mode);
                };
                card.Controls.Add(choice);
            }
            TextAt(card,"布局密度",18,111,200,30,true);
            var densityText=TextAt(card,o.density+"%",365,111,144,30);
            densityText.TextAlign=ContentAlignment.MiddleRight;
            TextAt(card,"紧凑",18,142,49,30);
            TextAt(card,"舒适",478,142,48,30);
            var bar=new TrackBar{AccessibleName="布局密度",Minimum=0,Maximum=100,Value=o.density,
                TickStyle=TickStyle.None,AutoSize=false,Bounds=Box(69,142,400,32)};
            bar.ValueChanged+=delegate{o.density=bar.Value;densityText.Text=o.density+"%";o.ForgetSlots();Preferences.Save("LayoutDensity",o.density);};
            card.Controls.Add(bar);
            Number(243,"最小预览宽度（240–600）",o.minPreview,"MinPreviewWidth",v=>{o.minPreview=v;o.ForgetSlots();},true);
            Switch(Card(322,83),"窗口空间记忆","增减窗口时尽量保留其他窗口的位置。",o.remember,"RememberLayout",v=>{o.remember=v;o.ForgetSlots();});
            Switch(Card(414,83),"悬停微动效","指针移到窗口上时轻微放大预览。",o.hoverEnabled,"Hover",v=>o.hoverEnabled=v);
        }
        void DrawLayoutGlyph(Graphics g,int style,Color color){
            using(var brush=new SolidBrush(color)){
                if(style==Natural){
                    g.FillRectangle(brush,Box(15,13,24,14));g.FillRectangle(brush,Box(45,19,27,16));
                    g.FillRectangle(brush,Box(19,32,20,16));g.FillRectangle(brush,Box(48,40,18,10));
                }else if(style==Balanced){
                    g.FillRectangle(brush,Box(16,17,23,11));g.FillRectangle(brush,Box(44,11,28,17));
                    g.FillRectangle(brush,Box(20,34,30,15));g.FillRectangle(brush,Box(55,37,13,12));
                }else for(int k=0;k<6;k++)g.FillRectangle(brush,Box(14+k%3*21,14+k/3*19,17,14));
            }
        }
        void Background(){
            var card=Card(54,443);
            var select=ButtonAt(card,"选择图片…",18,12,134,true);
            var system=ButtonAt(card,"跟随系统壁纸",164,12,150);
            ButtonAt(card,"刷新",424,12,88).Click+=delegate{o.Warm();};
            var source=TextAt(card,"",18,54,318,34);
            source.AutoEllipsis=true;
            var mode=Choices(card,346,58,166,o.pictureMode,"完整显示","铺满屏幕");
            mode.Name="PictureMode";mode.AccessibleName="图片显示方式";
            Action sync=delegate{
                bool custom=o.backgroundPath.Length>0;
                system.Enabled=custom;
                mode.Enabled=custom;
                source.Text=o.pictureUnavailable?"原图不可用，暂用系统壁纸":custom?
                    System.IO.Path.GetFileName(o.backgroundPath):"当前跟随系统壁纸";
                source.ForeColor=o.pictureUnavailable?Color.DarkOrange:sub;
            };
            o.PictureChanged+=sync;
            card.Disposed+=delegate{o.PictureChanged-=sync;};
            sync();
            system.Click+=delegate{o.ChooseBackground("");};
            mode.SelectedIndexChanged+=delegate{
                o.pictureMode=mode.SelectedIndex;
                Preferences.Save("BackgroundImageMode",o.pictureMode);
                if(o.backgroundPath.Length>0)o.Warm();
            };
            select.Click+=delegate{
                using(var picker=new OpenFileDialog{Title="选择 Glance 概览背景",
                    Filter="图片文件 (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp",
                    CheckFileExists=true,RestoreDirectory=true}){
                    if(picker.ShowDialog(f)==DialogResult.OK)o.ChooseBackground(picker.FileName);
                }
            };
            var preview=o.previewBox=new Swatch{Bounds=Box(18,95,494,184),BackColor=o.BackColor};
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
            Slider(card,292,"毛玻璃强度",o.frost,"Frost26",v=>{o.frost=v;o.BackgroundChanged();preview.Invalidate();});
            Slider(card,366,"背景暗度",o.shadePercent,"Shade26",v=>{o.shadePercent=v;o.BackgroundChanged();preview.Invalidate();});
        }
        void Shortcuts(){
            var card=Card(60,205);
            TextAt(card,"Alt + Tab",18,10,470,36,true);
            var labels=new[]{"使用系统任务切换器（默认）","使用 Glance 切换窗口","屏蔽 Alt + Tab 和 Alt + Shift + Tab"};
            for(int i=0;i<labels.Length;i++){
                int value=i;
                var radio=new RadioButton{Text=labels[i],Checked=(int)KeyboardHook.Mode==i,
                    Bounds=Box(20,51+i*47,482,38),Tag=i};
                radio.CheckedChanged+=delegate{
                    if(!radio.Checked)return;
                    o.SetAltMode((KeyboardHook.AltMode)value);
                    Preferences.Save("AltMode",value);
                    UpdateHold();
                };
                card.Controls.Add(radio);
            }
            Number(279,"按住 Alt 显示概览的延迟",o.holdMs,"AltHold",v=>o.holdMs=v,false,"仅使用 Glance 时生效，设为 0 立即显示。");
            UpdateHold();
            var guide=Card(369,129);
            TextAt(guide,"使用 Glance 切换时",18,8,490,28,true);
            TextAt(guide,"轻按切到上个窗口，长按打开概览并选中当前窗口。",18,40,495,26).Font=small;
            TextAt(guide,"Tab 逐行向右切换，Shift + Tab 反向切换。",18,68,495,26).Font=small;
            TextAt(guide,"松开 Alt 确认，按 Esc 取消。",18,96,495,26).Font=small;
        }
        void UpdateHold(){
            foreach(Control panel in page.Controls)foreach(Control c in panel.Controls)
                if(c is NumericUpDown)panel.Enabled=KeyboardHook.Mode==KeyboardHook.AltMode.Glance;
        }
        void ResetPage(){
            if(current==11){o.edgeEnabled=o.edgeWifi=o.edgeVolume=true;o.edgeSide=0;o.edgeAlign=2;SaveEdge();SelectPage(11,false);return;}
            if(current==10){o.ConfigureRotation(false,"",30);SelectPage(10,false);return;}
            if(current==0&&o.backgroundPath.Length>0)o.ChooseBackground("");
            foreach(Control panel in page.Controls)foreach(Control c in panel.Controls){
                var bar=c as TrackBar;var number=c as NumericUpDown;var toggle=c as ToggleSwitch;
                if(toggle!=null)toggle.Checked=toggle.AccessibleName!="滚轮轮换卡片";
                if((current==0||current==9)&&c is ComboBox)((ComboBox)c).SelectedIndex=0;
                if(current==2&&c is RadioButton&&(int)c.Tag==Balanced)((RadioButton)c).Checked=true;
                if(bar!=null)bar.Value=current==2?50:current==9?40:current==3?48:bar.AccessibleName=="毛玻璃强度"?DefaultFrost:DefaultShade;
                if(current==5&&c is RadioButton&&(int)c.Tag==0)((RadioButton)c).Checked=true;
                if(current==7&&c is ComboBox)((ComboBox)c).SelectedIndex=1;
                if(number!=null&&number.AccessibleName=="分组窗口数"){number.Value=DefaultGroupCount;continue;}
                if(number!=null)number.Value=current==7?(number.AccessibleName=="展开等待"?300:350):current==5?150:current==2?360:number.AccessibleName=="松键后等待"?0:number.AccessibleName=="切入时长"?240:number.AccessibleName=="切出时长"?220:200;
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
