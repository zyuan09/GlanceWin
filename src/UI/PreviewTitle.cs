using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

internal sealed partial class Overview {
    bool showTitles=Preferences.Read("PreviewTitles",1,1)!=0;
    TitleOverlay titleOverlay;
    Tile titleTarget;
    readonly Timer titleTimer=new Timer();
    readonly Stopwatch titleClock=new Stopwatch();
    bool titleWaiting;
    double fadeFrom;
    void QueueTitle(Tile tile){
        if(!showTitles||tile==null||String.IsNullOrWhiteSpace(tile.caption)){
            HideTitle(false);return;
        }
        if(titleTarget==tile)return;
        HideTitle(true);
        titleTarget=tile;titleWaiting=true;
        titleTimer.Interval=250;titleTimer.Start();
    }
    void HideTitle(bool immediate){
        if(!immediate&&titleTarget==null)return;
        titleTarget=null;titleWaiting=false;
        titleTimer.Stop();
        if(titleOverlay==null||!titleOverlay.Visible)return;
        if(immediate){titleOverlay.Hide();return;}
        fadeFrom=titleOverlay.Opacity;
        titleClock.Restart();titleTimer.Interval=16;titleTimer.Start();
    }
    void TitleTick(){
        if(!Visible||exiting||leaving||!showTitles){HideTitle(true);return;}
        if(titleTarget==null){
            double f=titleClock.Elapsed.TotalMilliseconds/80;
            if(f>=1)HideTitle(true);
            else titleOverlay.Opacity=fadeFrom*(1-f);
            return;
        }
        var t=titleTarget;
        if(!selected||index>=tiles.Count||tiles[index]!=t||!t.match){HideTitle(true);return;}
        if(animationBusy){titleTimer.Interval=60;return;}
        if(titleWaiting){
            titleWaiting=false;
            Rectangle face=t.group==null&&!t.fallback?t.visual:Drawn(t);
            face=Rectangle.Intersect(face,new Rectangle(0,ViewTop,Width,ViewHeight-ViewTop));
            if(!t.onscreen||face.Width<60||face.Height<40){HideTitle(true);return;}
            if(titleOverlay==null)titleOverlay=new TitleOverlay();
            int bottom=face.Bottom;
            if(showPreviewIcons&&!t.fallback){
                var icon=IconPosition(face,(int)Math.Ceiling(scaledIcon*1.065),previewPosition);
                bottom=icon.Top;
            }
            if(!titleOverlay.Place(this,t.caption,face,bottom)){HideTitle(true);return;}
            titleClock.Restart();titleTimer.Interval=16;
        }
        double progress=Math.Min(1,titleClock.Elapsed.TotalMilliseconds/120);
        titleOverlay.Opacity=.88*progress;
        if(progress>=1)titleTimer.Stop();
    }
    void DisposeTitle(){
        titleTimer.Dispose();
        if(titleOverlay!=null){titleOverlay.Dispose();titleOverlay=null;}
    }
    // One click-through owned window above the DWM previews. The main scene is
    // untouched while its opacity changes, and no timer runs at steady state.
    sealed class TitleOverlay:Form {
        Font labelFont;
        int inset;
        string caption;
        const TextFormatFlags MeasureFlags=TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding;
        const TextFormatFlags Flags=MeasureFlags|TextFormatFlags.HorizontalCenter|
            TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis;
        internal static int CaptionWidth(string text,Font font,int available,int padding){
            // Measure the complete line. Ellipsize only when painting the capped box.
            int natural=TextRenderer.MeasureText(text,font,new Size(int.MaxValue,int.MaxValue),MeasureFlags).Width;
            return Math.Min(available*90/100,Math.Max((int)font.Size*3,natural+2*padding));
        }
        public TitleOverlay(){
            ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;
            AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.Manual;
            BackColor=Color.FromArgb(28,31,39);DoubleBuffered=true;
        }
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams{
            get{var cp=base.CreateParams;cp.ExStyle|=0x080800A0;return cp;}
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}
            base.WndProc(ref m);
        }
        internal bool Place(Overview host,string text,Rectangle face,int bottom){
            int px=Math.Max(12,(int)Math.Round(13.0*host.scaledIcon/host.previewPixels));
            if(labelFont==null||labelFont.Size!=px){
                if(labelFont!=null)labelFont.Dispose();
                labelFont=new Font("Microsoft YaHei UI",px,GraphicsUnit.Pixel);
            }
            caption=text.Replace('\r',' ').Replace('\n',' ');
            inset=(int)Math.Round(12.0*host.scaledIcon/host.previewPixels);
            int w=CaptionWidth(caption,labelFont,face.Width,inset);
            int h=labelFont.Height+px;
            int y=bottom-h-px/2;
            if(w<3*px||y<face.Top+px/2)return false;
            Opacity=0;
            Bounds=new Rectangle(host.PointToScreen(new Point(face.Left+(face.Width-w)/2,y)),new Size(w,h));
            using(var shape=Rounded(ClientRectangle,px+3))Region=new Region(shape);
            if(!Visible)Show(host);
            Invalidate();
            return true;
        }
        protected override void OnPaint(PaintEventArgs e){
            var area=ClientRectangle;
            area.Inflate(-inset,0);
            TextRenderer.DrawText(e.Graphics,caption,labelFont,area,Color.White,Flags);
        }
        protected override void Dispose(bool disposing){
            if(disposing&&labelFont!=null){labelFont.Dispose();labelFont=null;}
            base.Dispose(disposing);
        }
    }
}
