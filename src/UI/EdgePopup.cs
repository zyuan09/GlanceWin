using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed partial class Overview {
    sealed partial class EdgePopup:Form {
        readonly EdgeBar bar;
        internal readonly int item;
        readonly Font label;
        int offset;
        bool dragging;
        int P(int value){return bar.Px(value);}
        internal EdgePopup(EdgeBar owner,int kind){
            bar=owner;item=kind;
            ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.Manual;DoubleBuffered=true;
            BackColor=Color.FromArgb(34,39,51);ForeColor=Color.White;
            ClientSize=new Size(P(280),P(item==0?242:126));
            using(var shape=Rounded(ClientRectangle,P(24)))Region=new Region(shape);
            label=new Font("Microsoft YaHei UI",P(14),GraphicsUnit.Pixel);
            if(item!=0)SetupOutputs();
        }
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams{get{var cp=base.CreateParams;cp.ExStyle|=0x08000080;return cp;}}
        protected override void WndProc(ref Message m){
            if(m.Msg==0x21){m.Result=new IntPtr(3);return;}
            base.WndProc(ref m);
        }
        internal void RefreshData(){
            if(item!=0)SyncOutputs();else offset=Math.Min(offset,MaxOffset);
            Invalidate();
        }
        int MaxOffset{get{return bar.wifi==null?0:Math.Max(0,bar.wifi.rows.Count-5);}}
        internal void ScrollPanel(int delta){
            if(item==1){KeepOpen();bar.WheelVolume(delta);return;}
            if(item==2){TurnPage(-Math.Sign(delta));return;}
            offset=Math.Min(MaxOffset,Math.Max(0,offset-Math.Sign(delta)));Invalidate();
        }
        protected override void OnMouseWheel(MouseEventArgs e){ScrollPanel(e.Delta);}
        void Line(Graphics g,string text,int y,Color color,int left=16){
            TextRenderer.DrawText(g,text,label,new Rectangle(P(left),P(y),Width-P(left+16),P(29)),color,
                TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter);
        }
        protected override void OnPaintBackground(PaintEventArgs e){
            var host=Owner as Overview;
            if(host==null||host.scene==null||host.sceneBounds!=host.Bounds){
                base.OnPaintBackground(e);return;
            }
            var clip=Rectangle.Intersect(ClientRectangle,e.ClipRectangle);
            var source=new Rectangle(host.PointToClient(PointToScreen(clip.Location)),clip.Size);
            if(!host.ClientRectangle.Contains(source)){
                base.OnPaintBackground(e);return;
            }
            // Blend only the cached wallpaper into the dark base, never the window previews.
            e.Graphics.Clear(Color.FromArgb(18,23,34));
            host.scene.Copy(e.Graphics,source,clip.Location,85);
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            var accent=Color.FromArgb(142,202,255);
            if(item==0){
                var wifi=bar.wifi;
                Line(g,"Wi-Fi    "+(wifi==null?"正在读取…":wifi.status),8,ForeColor);
                if(wifi!=null){
                    g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    for(int i=0;i<5&&i+offset<wifi.rows.Count;i++){
                        string name=wifi.rows[offset+i];
                        int y=43+i*30;
                        var dot=name==wifi.current?Brushes.MediumSpringGreen:name==wifi.failed?Brushes.Salmon:Brushes.LightSlateGray;
                        g.FillEllipse(dot,P(17),P(y+11),P(8),P(8));
                        Line(g,name,y,ForeColor,36);
                    }
                    if(MaxOffset>0)g.FillRectangle(Brushes.LightGray,Width-P(8),P(43+118*offset/MaxOffset),P(3),P(30));
                }
                Line(g,"在 Windows 中选择或连接网络  ›",201,accent);
            }else{
                DrawAudio(g);
            }
        }
        void AdjustVolume(int x){bar.Audio(Math.Max(0,Math.Min(100,(x-P(52))*100/(Width-P(76)))));}
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Button!=MouseButtons.Left)return;
            if(item==0){
                if(e.Y>=P(193))bar.Launch("ms-availablenetworks:");
            }else ClickAudio(e.Location);
        }
        protected override void OnMouseMove(MouseEventArgs e){
            if(item!=0){MoveAudio(e);return;}
            Cursor=e.Y>=P(item==0?193:40)?Cursors.Hand:Cursors.Default;
        }
        protected override void OnMouseUp(MouseEventArgs e){dragging=false;Capture=false;}
        protected override void Dispose(bool disposing){
            if(disposing){DisposeOutputs();if(label!=null)label.Dispose();}
            base.Dispose(disposing);
        }
    }
}
