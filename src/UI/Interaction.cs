using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class Overview {

    readonly FrameClock hoverTimer;
    readonly Stopwatch hoverClock=new Stopwatch();
    Tile hovered;
    double shade,shadeFrom;
    void ClearHover(){
        HideTitle(true);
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
        double x=Math.Min(1,elapsed/140);
        double f=x*x*(3-2*x);
        double priorShade=shade;
        shade=shadeFrom+((hovered==null?0:1)-shadeFrom)*f;
        foreach(Tile t in tiles){
            if(!t.Ready)continue;
            if(t!=hovered&&t.lift==0&&priorShade==shade)continue;
            double priorLift=t.lift;
            t.lift=t.liftFrom+((t==hovered?1:0)-t.liftFrom)*f;
            Rectangle b=t.preview;
            double scale=Math.Min(t.group!=null&&groupStyle==1?.01:.013,Math.Max(1,pad-4)/(double)Math.Max(1,Math.Max(b.Width,b.Height)));
            b.Inflate((int)Math.Round(b.Width*scale*t.lift),(int)Math.Round(b.Height*scale*t.lift));
            byte opacity=(byte)Math.Round(255-18*shade*(1-t.lift));
            bool fan=t.group!=null&&groupStyle==1&&priorLift!=t.lift;
            if(fan)Invalidate(Rectangle.Inflate(t.cell,12,12));
            else if(t.current==b&&t.alpha==(t.match?opacity:opacity/5))continue;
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
        for(int i=0;i<tiles.Count;i++){
            int n=navigation[i];
            if(tiles[n].cell.Top>=ViewTop&&tiles[n].cell.Top<ViewHeight)return n;
        }
        return tiles.Count>0?navigation[0]:-1;
    }
    void Pick(int n,bool keyboard=true){
        if(exiting||n>=tiles.Count)return;
        bool active=n>=0;
        if(active&&keyboard){
            Rectangle c=tiles[n].content;
            int edge=Math.Min(pad,(ViewHeight-ViewTop-c.Height)/2);
            if(c.Top<scrollGoal+edge+ViewTop)ScrollTo(c.Top-edge-ViewTop);
            else if(c.Bottom>scrollGoal+ViewHeight-edge)ScrollTo(c.Bottom-ViewHeight+edge);
        }
        if(!entering&&!exiting&&!scrolling&&!moving)HoverTo(active&&!keyboard?tiles[n]:null);
        QueueTitle(active?tiles[n]:null);
        if(active==selected && (!active||index==n))return;
        HideBadge();int old=selected?index:-1;selected=active;
        if(active)index=n;

        if(old>=first&&old<end)InvalidateBorder(Drawn(tiles[old]));
        if(active)InvalidateBorder(Drawn(tiles[index]));
        
    }
    void StepCard(int step){
        int count=tiles.Count;
        if(count==0)return;
        if(Searching)Pick(NextMatch(selected?index:-1,step));
        else if(selected)Pick(navigation.Step(index,step));
        else Pick(step<0?navigation[count-1]:FirstVisible());
    }
    void MoveTo(int dx,int dy){
        if(!selected){Pick(Searching?NextMatch(-1,1):FirstVisible());return;}
        int closest=-1;double score=double.MaxValue;
        Rectangle a=tiles[index].cell;
        for(int i=first;i<end;i++){
            if(i==index||!tiles[i].match)continue;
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
        int icon=IconHit(p);if(icon>=0)return icon;
        if(cardMotion!=null&&expanded!=null){
            for(int i=end-1;i>=first;i--)if(tiles[i].visualAlpha>0&&tiles[i].visual.Contains(p))return i;
            return -1;
        }
        if(entering&&entryWindow!=null&&entryWindow.match&&Drawn(entryWindow).Contains(p))return tiles.IndexOf(entryWindow);
        for(int i=first;i<end;i++)if(tiles[i].match&&Drawn(tiles[i]).Contains(p))return i;
        return -1;
    }
    protected override void OnMouseMove(MouseEventArgs e){
        if(exiting||moving||scrolling||entering||reveal<1)return;
        if(edgeBar!=null&&edgeBar.Hover(e.Location))return;
        Point now=Cursor.Position;int dx=now.X-last.X,dy=now.Y-last.Y;
        if(now==last||(!selected && Math.Abs(dx)<4 && Math.Abs(dy)<4))return;
        last=now;int hover=Hit(e.Location);GroupHover(hover);
        if(!Searching||hover>=0)Pick(hover,false);else HideTitle(false);
        HoverClose(hover);
    }
    protected override void OnMouseDown(MouseEventArgs e){
        if(DockClicking)return;
        if(edgeBar!=null&&edgeBar.Click(e))return;
        if(Searching&&searchFrame.Contains(e.Location)){searchBox.Focus();return;}
        int n=Hit(e.Location);if(n>=0&&e.Button==MouseButtons.Right){AppMenu(tiles[n]);return;}
        if(n>=0&&e.Button==MouseButtons.Left){
            var t=tiles[n];
            if(t.group!=null&&(CountBox(t.cell).Contains(e.Location)||e.Clicks>1)){ChangeGroup(t);return;}
            if(t.group!=null&&groupStyle==1){
                for(int i=0;i<Math.Min(3,t.group.Count);i++){
                    var member=t.group[i];
                    if(member.thumb==IntPtr.Zero||!member.visual.Contains(e.Location))continue;
                    if(i>0){ChangeGroup(t);ReturnTo(member.hwnd);return;}
                    break;
                }
            }
            if(t.group!=null&&groupStyle==2){
                for(int i=0;i<Math.Min(4,t.group.Count);i++)if(GroupPart(Drawn(t),i,t.group.Count).Contains(e.Location)){
                    var member=t.group[i];
                    if(i!=0){ChangeGroup(t);ReturnTo(member.hwnd);return;}
                    break;
                }
            }
            ReturnTo(t.hwnd);
        }else if(!LeaveLayer())CancelOverview();
    }
    protected override void OnMouseWheel(MouseEventArgs e){
        if(edgeBar!=null&&edgeBar.Wheel(PointToClient(Cursor.Position),e.Delta))return;
        if(strip!=null&&strip.RectangleToScreen(strip.ClientRectangle).Contains(Cursor.Position)&&strip.ScrollDock(e.Delta))return;
        if(exiting||reverse||e.Delta==0)return;
        if(wheelCards&&groupStyle==1&&!entering&&!scrolling&&(!moving||cardMotion!=null)&&
            RotateCards(Hit(e.Location),e.Delta<0?1:-1))return;
        if(scrollLimit==0)return;
        StopGroupTimer();Pick(-1);HideBadge();
        ScrollTo(scrollGoal-(int)Math.Round(e.Delta*Height/480.0));
    }
    protected override bool ProcessCmdKey(ref Message m,Keys key){
        if(DockClicking){if(key==Keys.Escape)Dismiss(IntPtr.Zero);return true;}
        int n=tiles.Count;
        if(edgeBar!=null&&edgeBar.popup!=null){
            edgeBar.HidePanel();
            if(key==Keys.Escape)return true;
        }
        if(key==Keys.Escape){if(!LeaveLayer())CancelOverview();return true;}
        if(exiting)return true;
        if(Searching){
            if(key==Keys.Space)return false;
            if(key==Keys.Enter){if(selected&&index<n&&tiles[index].match)ReturnTo(tiles[index].hwnd);return true;}
            if(key==Keys.Home||key==Keys.End){
                Pick(NextMatch(-1,key==Keys.End?-1:1));return true;
            }
        }
        if(n==0)return base.ProcessCmdKey(ref m,key);
        if(key==Keys.Space&&selected&&tiles[index].group!=null){ChangeGroup(tiles[index]);return true;}
        switch(key){
            case Keys.Enter:case Keys.Space:if(selected)ReturnTo(tiles[index].hwnd);else {int under=Hit(PointToClient(Cursor.Position));if(under>=0)ReturnTo(tiles[under].hwnd);else Pick(FirstVisible());}break;
            case Keys.Shift|Keys.Tab:StepCard(-1);break;
            case Keys.Tab:StepCard(1);break;
            case Keys.Left:MoveTo(-1,0);break;
            case Keys.Right:MoveTo(1,0);break;
            case Keys.Up:MoveTo(0,-1);break;
            case Keys.Down:MoveTo(0,1);break;
            case Keys.Home:Pick(navigation[0]);break;
            case Keys.End:Pick(navigation[n-1]);break;
            case Keys.PageUp:if(scrollLimit>0){Pick(-1);ScrollTo(scrollGoal-ViewHeight*4/5);}break;
            case Keys.PageDown:if(scrollLimit>0){Pick(-1);ScrollTo(scrollGoal+ViewHeight*4/5);}break;
            default:return base.ProcessCmdKey(ref m,key);
        }
        return true;
    }
    protected override void OnPaintBackground(PaintEventArgs e){}
}
