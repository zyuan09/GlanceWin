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
            Color track=!Enabled?Color.FromArgb(192,200,211):Checked?blue:Color.FromArgb(112,125,144);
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
            TextRenderer.DrawText(g,Text,Font,new Rectangle(0,0,x-4*h,Height),Enabled?ink:SystemColors.GrayText,flags|TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g,Checked?"已开启":"已关闭",Font,new Rectangle(0,0,x-h/2,Height),!Enabled?SystemColors.GrayText:Checked?blue:sub,flags|TextFormatFlags.Right);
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
        readonly Button[] links=new Button[13];
        readonly string[] names={"概览背景","切换动画","窗口管理","后台应用","启动与运行","快捷键","关于","窗口分组","智能排除","窗口预览","壁纸轮换","状态栏","任务栏定制"};
        readonly string[] glyphs={"\ueb9f","\ue7c1","\ue8a7","\ue71d","\ue7e8","\ue765","\ue946","\ue8a9","\ue711","\ue91b","\ue895","\ue9e9","\ue9a6"};
        readonly string[] summaries={
            "只改变概览画面，不修改 Windows 桌面。","设置打开、退出概览和关闭窗口时的动画时长。",
            "调整窗口排列、间距和悬停效果。","管理概览底部 Dock 中的常驻应用。",
            "设置登录自启动和运行权限。","默认用 Win 打开概览。想用 Alt + Tab 打开时，请在下方选择 Glance。",
            "版本信息、项目主页和问题反馈。","为同一应用的多个窗口设置分组条件。",
            "按程序或窗口标题指定处理方式。","调整缩略图上的应用图标、标题和颜色标记。",
            "从指定文件夹定时更换 Windows 桌面壁纸。","在概览边缘查看 Wi-Fi、调节音量和切换蓝牙音频设备。","选择要隐藏的 Windows 任务栏按钮。"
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
            o=owner;f=form;current=Preferences.Read("SettingsPage",0,12);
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
            int y=compact?54:58,step=compact?27:30;
            // Page IDs are persisted. Reorder the navigation without renumbering pages.
            int[] order={2,9,7,8,1,0,5,11,3,4,12,10,6};
            foreach(int n in order){
                string group=n==2?"窗口与切换":n==11?"应用与系统":n==12?"扩展功能":null;
                if(group!=null){
                    if(n!=2)y+=compact?4:5;
                    TextAt(nav,group,20,y,150,23).Font=small;
                    y+=24;
                }else if(n==6){
                    nav.Controls.Add(new Panel{Bounds=Box(20,y+(compact?2:3),150,1),BackColor=Color.FromArgb(223,229,238)});
                    y+=compact?7:9;
                }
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
            if(n<4||n==5||n==7||n==9||n==10||n==11||n==12){
                var saved=TextAt(page,"更改自动保存",282,3,115,34);
                saved.Font=small;saved.TextAlign=ContentAlignment.MiddleRight;
                var reset=ButtonAt(page,"恢复本页默认",410,2,120);
                reset.Name="ResetPage";reset.Click+=delegate{ResetPage();};
            }
            switch(n){
                case 0:Background();break;
                case 10:RotationPage();break;
                case 11:EdgePage();break;
                case 12:TaskbarPage();break;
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
                    TextAt(about,"开源许可  ·  GPLv3",20,115,485,38);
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
            card.Controls.Add(toggle);if(hint!=null)TextAt(card,hint,18,45,495,25).Font=small;
        }
        void Number(int y,string name,int value,string key,Action<int> update,bool width=false,string hint=null){
            var panel=Card(y,hint==null?70:78);
            TextAt(panel,name,18,hint==null?16:6,300,34,true);
            if(hint!=null)TextAt(panel,hint,18,40,300,30).Font=small;
            NumberInput(panel,Box(329,hint==null?21:25,120,32),name,value,key,update,width);
            TextAt(panel,width?"px":"毫秒",463,hint==null?15:19,55,38);
        }
        NumericUpDown NumberInput(Panel panel,Rectangle bounds,string name,int value,string key,Action<int> update,bool width){
            var v=new NumericUpDown{AccessibleName=name,Minimum=width?240:0,Maximum=width?600:3000,Value=value,
                Increment=width?10:5,TextAlign=HorizontalAlignment.Right,Bounds=bounds};
            panel.Controls.Add(v);
            v.ValueChanged+=delegate{update((int)v.Value);Preferences.Save(key,(int)v.Value);};
            v.TextChanged+=delegate{
                int k;
                if(int.TryParse(v.Text,out k)&&k>=v.Minimum&&k<=v.Maximum){
                    update(k);Preferences.Save(key,k);
                }
            };
            return v;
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
            var system=ButtonAt(card,"跟随系统壁纸",18,12,150);
            var fixedImage=ButtonAt(card,"固定图片",176,12,122);
            var select=ButtonAt(card,"更换图片…",308,12,106);
            ButtonAt(card,"刷新",424,12,88).Click+=delegate{o.Warm();};
            var source=TextAt(card,"",18,54,318,34);
            source.Name="BackgroundSource";source.AutoEllipsis=true;
            system.Name="SystemWallpaper";fixedImage.Name="FixedImage";
            Action<Button,bool> mark=delegate(Button button,bool active){
                button.BackColor=active?blue:Color.White;
                button.ForeColor=active?Color.White:blue;
                button.FlatAppearance.BorderSize=active?0:1;
                button.FlatAppearance.MouseOverBackColor=active?blue:Color.FromArgb(239,245,254);
                button.FlatAppearance.MouseDownBackColor=active?blue:Color.FromArgb(218,233,254);
                button.AccessibleName=button.Text+(active?"，已选中":"");
            };
            var mode=Choices(card,346,58,166,o.pictureMode,"完整显示","铺满屏幕");
            mode.Name="PictureMode";mode.AccessibleName="图片显示方式";
            Action sync=delegate{
                bool custom=o.backgroundPath.Length>0;
                mark(system,!custom);mark(fixedImage,custom);
                select.Visible=custom;
                mode.Visible=mode.Enabled=custom;

                source.Text=o.pictureUnavailable?"固定图片不可用，当前显示系统壁纸":custom?
                    "当前图片  ·  "+System.IO.Path.GetFileName(o.backgroundPath):"当前跟随系统壁纸，桌面更换时同步更新。";
                source.ForeColor=o.pictureUnavailable?Color.FromArgb(163,82,5):sub;
            };
            o.PictureChanged+=sync;
            card.Disposed+=delegate{o.PictureChanged-=sync;};
            sync();
            system.Click+=delegate{if(o.backgroundPath.Length>0)o.ChooseBackground("");};
            mode.SelectedIndexChanged+=delegate{
                o.pictureMode=mode.SelectedIndex;
                Preferences.Save("BackgroundImageMode",o.pictureMode);
                if(o.backgroundPath.Length>0)o.Warm();
            };
            EventHandler chooseImage=delegate{
                using(var picker=new OpenFileDialog{Title="选择 Glance 概览背景",
                    Filter="图片文件 (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp",
                    CheckFileExists=true,RestoreDirectory=true}){
                    if(picker.ShowDialog(f)==DialogResult.OK)o.ChooseBackground(picker.FileName);
                }
            };
            select.Click+=chooseImage;
            fixedImage.Click+=delegate(object sender,EventArgs e){
                if(o.backgroundPath.Length==0)chooseImage(sender,e);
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
            var win=Card(54,85);
            var key=TextAt(win,"Win",18,18,76,48,true);
            key.Font=title;key.ForeColor=blue;key.BackColor=Color.FromArgb(228,239,255);
            key.TextAlign=ContentAlignment.MiddleCenter;
            TextAt(win,"单按左侧或右侧 Win 键打开概览，再按一次收起。",110,9,407,32,true);
            TextAt(win,"Win + D 显示桌面、Win + L 锁屏等组合键仍然有效。",110,42,407,30).Font=small;

            var card=Card(149,244);
            TextAt(card,"按下 Alt + Tab 时",18,6,490,31,true);
            var labels=new[]{"使用 Windows 自带的窗口切换器（默认）","用 Alt + Tab 打开 Glance 概览","禁用 Alt + Tab 和 Alt + Shift + Tab"};
            var quick=TextAt(card,"",42,104,474,26);
            quick.Name="AltShortcutHint";quick.Font=small;
            TextAt(card,"概览打开后，按 Tab 选择窗口，松开 Alt 确认，按 Esc 取消。",42,130,474,26).Font=small;
            var delay=TextAt(card,"按住 Alt 多久后显示概览",42,158,244,32,true);
            var wait=new NumericUpDown{AccessibleName=delay.Text,Minimum=0,Maximum=3000,Value=o.holdMs,
                Increment=5,TextAlign=HorizontalAlignment.Right,Bounds=Box(296,161,99,30)};
            card.Controls.Add(wait);
            var unit=TextAt(card,"毫秒",404,158,92,32);
            Action sync=delegate{
                bool enabled=KeyboardHook.Mode==KeyboardHook.AltMode.Glance;
                wait.Enabled=delay.Enabled=unit.Enabled=enabled;
                quick.Text=o.holdMs==0?"设为 0 毫秒时，按下 Alt + Tab 立即展开概览。":
                    "快速松开 Alt 切回上个窗口，继续按住 Alt 展开概览。";
            };
            Action<int> change=delegate(int ms){
                if(o.holdMs==ms)return;
                o.holdMs=ms;Preferences.Save("AltHold",ms);sync();
            };
            wait.ValueChanged+=delegate{change((int)wait.Value);};
            wait.TextChanged+=delegate{
                int ms;if(int.TryParse(wait.Text,out ms)&&ms>=0&&ms<=3000)change(ms);
            };
            int[] positions={38,71,201};
            for(int i=0;i<labels.Length;i++){
                int value=i;
                var radio=new RadioButton{Text=labels[i],Checked=(int)KeyboardHook.Mode==i,
                    Bounds=Box(20,positions[i],490,32),Tag=i,TabIndex=i};
                radio.CheckedChanged+=delegate{
                    if(!radio.Checked)return;
                    o.SetAltMode((KeyboardHook.AltMode)value);
                    Preferences.Save("AltMode",value);
                    sync();
                };
                card.Controls.Add(radio);
            }
            sync();
            var guide=Card(403,95);
            TextAt(guide,"在概览中选择窗口",18,4,490,27,true);
            TextAt(guide,"方向键选择窗口，Tab 选下一个，Shift + Tab 选上一个。",18,33,495,25).Font=small;
            TextAt(guide,"按 Enter 或点击预览切换到该窗口，按 Esc 返回。",18,61,495,25).Font=small;
        }
        void ResetPage(){
            if(current==12){o.ResetTaskbar();SelectPage(12,false);return;}
            if(current==11){o.excludedOutputs.Clear();o.edgeEnabled=o.edgeWifi=o.edgeVolume=o.edgeBluetooth=true;o.edgeSide=0;o.edgeAlign=2;SaveEdge();SelectPage(11,false);return;}
            if(current==10){o.ConfigureRotation(false,"",30);SelectPage(10,false);return;}
            if(current==0&&o.backgroundPath.Length>0)o.ChooseBackground("");
            foreach(Control panel in page.Controls)foreach(Control c in panel.Controls){
                var bar=c as TrackBar;var number=c as NumericUpDown;var toggle=c as ToggleSwitch;
                if(toggle!=null)toggle.Checked=toggle.AccessibleName!="滚轮轮换卡片";
                if((current==0||current==9)&&c is ComboBox)((ComboBox)c).SelectedIndex=0;
                if(current==2&&c is RadioButton&&(int)c.Tag==Balanced)((RadioButton)c).Checked=true;
                if(bar!=null)bar.Value=current==2?50:current==9?40:current==3?48:bar.AccessibleName=="毛玻璃强度"?DefaultFrost:DefaultShade;
                if(current==5&&c is RadioButton&&(int)c.Tag==0)((RadioButton)c).Checked=true;
                if(current==7&&c is RadioButton&&(int)c.Tag==1)((RadioButton)c).Checked=true;
                if(number!=null&&number.AccessibleName=="分组窗口数"){number.Value=DefaultGroupCount;continue;}
                if(number!=null)number.Value=current==7?(number.AccessibleName=="悬停后等待展开"?300:350):current==5?150:current==2?360:number.AccessibleName=="松键后等待"?0:number.AccessibleName=="切入时长"?240:number.AccessibleName=="切出时长"?220:200;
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
