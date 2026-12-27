using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class Overview {
    [DllImport("user32.dll",SetLastError=true)]static extern bool PostMessage(IntPtr window,int message,IntPtr word,IntPtr param);
    [DllImport("user32.dll")]static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("user32.dll")]static extern IntPtr GetLastActivePopup(IntPtr window);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
    // DWM previews are above the form's painted content. Keep one nonactivating
    // owned button above the hovered preview only.
    sealed class CloseBadge:Form {
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr z,int x,int y,int w,int height,uint flags);
        readonly Overview host;
        public bool Showing {get{return IsHandleCreated&&IsWindowVisible(Handle);}}
        public void Conceal(){armed=false;if(Showing)SetWindowPos(Handle,IntPtr.Zero,0,0,0,0,0x97);}
        public IntPtr target;
        bool hot,armed;
        public CloseBadge(Overview owner){
            host=owner;ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;
            DoubleBuffered=true;Cursor=Cursors.Hand;
            AccessibleName="关闭此窗口";AccessibleRole=AccessibleRole.PushButton;
        }
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams{
            get{var cp=base.CreateParams;cp.ExStyle|=0x08000080;return cp;}
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x21){m.Result=new IntPtr(3);return;}
            base.WndProc(ref m);
        }
        public void Place(IntPtr hwnd,Rectangle bounds){
            armed=false;target=hwnd;
            hot=bounds.Contains(Cursor.Position);
            SetWindowPos(Handle,new IntPtr(-1),bounds.X,bounds.Y,bounds.Width,bounds.Height,0x50);
            Invalidate();
        }
        protected override void OnMouseWheel(MouseEventArgs e){host.OnMouseWheel(e);}
        protected override void OnMouseEnter(EventArgs e){hot=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){hot=false;Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){
            armed=e.Button==MouseButtons.Left&&e.Clicks==1;
            if(armed)Capture=true;
            Invalidate();
        }
        protected override void OnMouseUp(MouseEventArgs e){
            bool fire=armed&&e.Button==MouseButtons.Left&&ClientRectangle.Contains(e.Location);
            armed=false;Capture=false;Invalidate();
            if(fire)host.CloseOne(target);
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            g.Clear(hot?(armed?Color.FromArgb(176,16,28):Color.FromArgb(215,31,46)):Color.FromArgb(43,46,53));
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float midX=(Width-1)/2f,midY=(Height-1)/2f,r=Math.Max(4,Height*.18f);
            using(var p=new Pen(Color.White,Math.Max(1.5f,Height*.055f))){
                g.DrawLine(p,midX-r,midY-r,midX+r,midY+r);
                g.DrawLine(p,midX-r,midY+r,midX+r,midY-r);
            }
        }
    }
    CloseBadge badge;
    IntPtr closingWindow;
    int closeStart;
    readonly System.Windows.Forms.Timer checkClose=new System.Windows.Forms.Timer{Interval=70};
    void HideBadge(){if(badge!=null&&badge.Showing)badge.Conceal();}
    void HoverClose(int n){
        if(n<first||n>=end||tiles[n].group!=null||exiting||reveal<1||closingWindow!=IntPtr.Zero){HideBadge();return;}
        Tile t=tiles[n];
        if(badge!=null&&badge.Showing&&badge.target==t.hwnd)return;
        int h=Math.Max(26,Math.Min(42,pad*3)),w=h*4/3;
        if(badge==null)badge=new CloseBadge(this);
        int y=Math.Max(ViewTop,t.cell.Top);
        if(y+h>Math.Min(Height,t.cell.Bottom)||w>t.cell.Width){HideBadge();return;}
        badge.Place(t.hwnd,new Rectangle(PointToScreen(new Point(t.cell.Right-w,y)),new Size(w,h)));
    }
    void CloseOne(IntPtr hwnd){
        if(!Visible||exiting||closingWindow!=IntPtr.Zero||!selected||index>=tiles.Count)return;
        Tile t=tiles[index];uint pid;
        if(t.hwnd!=hwnd||!IsWindowVisible(hwnd)||GetWindowThreadProcessId(hwnd,out pid)==0||pid!=t.pid)return;
        StopGroupTimer();HideBadge();Pick(-1);
        if(!IsWindowEnabled(hwnd)){Dismiss(GetLastActivePopup(hwnd));return;}
        if(!PostMessage(hwnd,0x112,new IntPtr(0xF060),IntPtr.Zero)){
            Dismiss(hwnd);return;
        }
        closingWindow=hwnd;closeStart=Environment.TickCount;checkClose.Start();
    }
    // Some apps activate another group member while destroying the closed window.
    bool GroupClosePending{
        get{return expanded!=null&&closingWindow!=IntPtr.Zero&&unchecked(Environment.TickCount-closeStart)<350;}
    }
    bool ClosingInGroup(IntPtr foreground){
        return GroupClosePending&&
            (foreground==IntPtr.Zero||tiles.Exists(t=>t.hwnd==foreground&&InExpandedGroup(t)&&SameWindow(t.hwnd,t.pid)));
    }
    void CheckClosed(){
        IntPtr h=closingWindow;
        if(h==IntPtr.Zero||!Visible||exiting){StopChecking();return;}
        var foreground=GetForegroundWindow();
        if(expanded!=null&&foreground!=Handle&&!ClosingInGroup(foreground)){
            Dismiss(IntPtr.Zero);return;
        }
        if(!IsWindow(h)||!IsWindowVisible(h)){
            if(foreground!=Handle&&ClosingInGroup(foreground))SetForegroundWindow(Handle);
            StopChecking();
            int n=tiles.FindIndex(delegate(Tile t){return t.hwnd==h;});
            if(n>=0){
                tiles[n].Release();tiles.RemoveAt(n);
                index=Math.Max(0,Math.Min(first,tiles.Count-1));selected=false;
                Rearrange();
            }
            return;
        }
        if(!IsWindowEnabled(h)){
            IntPtr popup=GetLastActivePopup(h);
            if(popup!=h&&IsWindowVisible(popup)){Dismiss(popup);return;}
        }
        if(unchecked(Environment.TickCount-closeStart)>1200)StopChecking();
    }
    void StopChecking(){checkClose.Stop();closingWindow=IntPtr.Zero;}


}
