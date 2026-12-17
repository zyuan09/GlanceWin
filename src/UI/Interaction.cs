using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class Overview {

    readonly System.Windows.Forms.Timer hoverTimer=new System.Windows.Forms.Timer{Interval=12};
    readonly Stopwatch hoverClock=new Stopwatch();
    Tile hovered;
    double shade,shadeFrom;
    void ClearHover(){
        hoverTimer.Stop();hoverClock.Reset();hovered=null;shade=shadeFrom=0;
        foreach(Tile t in tiles)t.lift=t.liftFrom=0;
    }
    void HoverTo(Tile target){
        if(!hoverEnabled)target=null;if(target==hovered)return;
        hovered=target;shadeFrom=shade;
        foreach(Tile t in tiles)t.liftFrom=t.lift;
        hoverClock.Restart();hoverTimer.Start();
    }
    Rectangle Drawn(Tile t){return t.Ready&&!t.current.IsEmpty?t.current:t.cell;}
    void HoverFrame(double elapsed){
        if(entering||exiting||moving||scrolling||leaving){ClearHover();return;}
        double x=Math.Min(1,elapsed/120);
        double f=x*x*(3-2*x);
        shade=shadeFrom+((hovered==null?0:1)-shadeFrom)*f;
        foreach(Tile t in tiles){
            if(!t.Ready)continue;
            t.lift=t.liftFrom+((t==hovered?1:0)-t.liftFrom)*f;
            Rectangle b=t.preview;
            double scale=Math.Min(.013,Math.Max(1,pad-4)/(double)Math.Max(1,Math.Max(b.Width,b.Height)));
            b.Inflate((int)Math.Round(b.Width*scale*t.lift),(int)Math.Round(b.Height*scale*t.lift));
            byte opacity=(byte)Math.Round(255-18*shade*(1-t.lift));
            if(t.current==b&&t.alpha==opacity)continue;
            if(t.current!=b){InvalidateBorder(t.current);InvalidateBorder(b);}
            PresentPreview(t,b,opacity);
        }
        if(x>=1){hoverTimer.Stop();hoverClock.Stop();}
    }
    void InvalidateBorder(Rectangle rect){
        using(var ring=new Region(Rectangle.Inflate(Outline(rect),5,5))){
            ring.Exclude(rect);Invalidate(ring);
        }
    }
    int FirstVisible(){
        for(int i=0;i<tiles.Count;i++)if(tiles[i].cell.Top>=0&&tiles[i].cell.Top<ViewHeight)return i;
        return 0;
    }
    void Pick(int n,bool keyboard=true){
        if(exiting||n>=tiles.Count)return;
        bool active=n>=0;
        if(active&&keyboard){
            Rectangle c=tiles[n].content;
            int edge=Math.Min(pad,(ViewHeight-c.Height)/2);
            if(c.Top<scrollGoal+edge)ScrollTo(c.Top-edge);
            else if(c.Bottom>scrollGoal+ViewHeight-edge)ScrollTo(c.Bottom-ViewHeight+edge);
        }
        if(!entering&&!exiting&&!scrolling&&!moving)HoverTo(active&&!keyboard?tiles[n]:null);
        if(active==selected && (!active||index==n))return;
        HideBadge();int old=selected?index:-1;selected=active;
        if(active)index=n;

        if(old>=first&&old<end)InvalidateBorder(Drawn(tiles[old]));
        if(active)InvalidateBorder(Drawn(tiles[index]));
        
    }
    void MoveTo(int dx,int dy){
        if(!selected){Pick(FirstVisible());return;}
        int closest=-1;double score=double.MaxValue;
        Rectangle a=tiles[index].cell;
        for(int i=first;i<end;i++){
            if(i==index)continue;
            var b=tiles[i].cell;
            double x=(b.Left+b.Right-a.Left-a.Right)*.5,y=(b.Top+b.Bottom-a.Top-a.Bottom)*.5;
            double ahead=x*dx+y*dy,offset=Math.Abs(x*dy-y*dx);
            if(ahead<=0)continue;
            double cost=ahead+offset*1.7+offset*offset/ahead;
            if(cost<score){score=cost;closest=i;}
        }
        if(closest>=0)Pick(closest);


    }

    int Hit(Point p){
        if(exiting){
            for(int i=first;i<end;i++)if(tiles[i].hwnd==destination&&Drawn(tiles[i]).Contains(p))return i;
        }
        if(entering&&entryWindow!=null&&Drawn(entryWindow).Contains(p))return tiles.IndexOf(entryWindow);
        for(int i=first;i<end;i++)if(Drawn(tiles[i]).Contains(p))return i;
        return -1;
    }
    protected override void OnMouseMove(MouseEventArgs e){
        if(exiting||moving||scrolling||entering||reveal<1)return;
        Point now=Cursor.Position;int dx=now.X-last.X,dy=now.Y-last.Y;
        if(now==last||(!selected && Math.Abs(dx)<4 && Math.Abs(dy)<4))return;
        last=now;int hover=Hit(e.Location);Pick(hover,false);HoverClose(hover);
    }
    protected override void OnMouseDown(MouseEventArgs e){
        if(DockClicking)return;
        int n=Hit(e.Location);if(n>=0&&e.Button==MouseButtons.Right){AppMenu(tiles[n]);return;}
        ReturnTo(n>=0&&e.Button==MouseButtons.Left?tiles[n].hwnd:previous);
    }
    protected override void OnMouseWheel(MouseEventArgs e){
        if(strip!=null&&strip.RectangleToScreen(strip.ClientRectangle).Contains(Cursor.Position)&&strip.ScrollDock(e.Delta))return;
        if(exiting||reverse||scrollLimit==0||e.Delta==0)return;
        Pick(-1);HideBadge();
        ScrollTo(scrollGoal-(int)Math.Round(e.Delta*Height/480.0));
    }
    protected override bool ProcessCmdKey(ref Message m,Keys key){
        if(DockClicking){if(key==Keys.Escape)Dismiss(IntPtr.Zero);return true;}
        int n=tiles.Count;
        if(exiting){if(key==Keys.Escape){reverse=false;destination=previous;}return true;}
        if(key==Keys.Escape){ReturnTo(previous);return true;}
        if(n==0)return base.ProcessCmdKey(ref m,key);
        switch(key){
            case Keys.Enter:case Keys.Space:if(selected)ReturnTo(tiles[index].hwnd);else {int under=Hit(PointToClient(Cursor.Position));if(under>=0)ReturnTo(tiles[under].hwnd);else Pick(FirstVisible());}break;
            case Keys.Shift|Keys.Tab:Pick(selected?(index+n-1)%n:end-1);break;
            case Keys.Tab:Pick(selected?(index+1)%n:FirstVisible());break;
            case Keys.Left:MoveTo(-1,0);break;
            case Keys.Right:MoveTo(1,0);break;
            case Keys.Up:MoveTo(0,-1);break;
            case Keys.Down:MoveTo(0,1);break;
            case Keys.Home:Pick(0);break;
            case Keys.End:Pick(n-1);break;
            case Keys.PageUp:if(scrollLimit>0){Pick(-1);ScrollTo(scrollGoal-ViewHeight*4/5);}break;
            case Keys.PageDown:if(scrollLimit>0){Pick(-1);ScrollTo(scrollGoal+ViewHeight*4/5);}break;
            default:return base.ProcessCmdKey(ref m,key);
        }
        return true;
    }
    protected override void OnPaintBackground(PaintEventArgs e){}
}
