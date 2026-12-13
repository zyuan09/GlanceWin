using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class Overview {
    internal static int Columns(int total,int width,int height){
        int best=1;double score=0;
        for(int c=1;c<=Math.Min(total,6);c++){
            int rows=(total+c-1)/c;
            double factor=Math.Min(width/(1.65*c),height/(double)rows);
            if(factor>score){score=factor;best=c;}
        }
        return best;
    }
    internal static Rectangle Fit(Rectangle box,Size source){
        double ratio=Math.Min(box.Width/(double)Math.Max(1,source.Width),box.Height/(double)Math.Max(1,source.Height));
        int w=Math.Max(1,(int)(source.Width*ratio)),h=Math.Max(1,(int)(source.Height*ratio));
        return new Rectangle(box.X+(box.Width-w)/2,box.Y+(box.Height-h)/2,w,h);
    }
    // Pack true-aspect previews near their original centers. Search the free edges
    // of already placed rectangles, keeping the same result for identical input.
    internal static Rectangle[] Arrange(Rectangle area,Size[] sizes,PointF[] centers,int gap,int bar){
        int n=sizes.Length;
        var best=new Rectangle[n];if(n==0)return best;
        var weights=new double[n];var ratios=new double[n];
        double largest=1;
        for(int i=0;i<n;i++)largest=Math.Max(largest,(double)sizes[i].Width*sizes[i].Height);
        for(int i=0;i<n;i++){
            ratios[i]=Math.Max(.56,Math.Min(2.55,(double)sizes[i].Width/Math.Max(1,sizes[i].Height)));
            weights[i]=(.76+.24*Math.Sqrt(sizes[i].Width*(double)sizes[i].Height/largest));
        }
        double lo=0,hi=Math.Sqrt(area.Width*(double)area.Height/n)*1.6;
        var trial=new Rectangle[n];var xs=new int[2*n+3];var ys=new int[2*n+3];
        for(int pass=0;pass<13;pass++){
            double scale=(lo+hi)*.5;
            bool ok=true;
            for(int i=0;i<n;i++){
                int w=Math.Max(36,(int)(scale*weights[i]*Math.Sqrt(ratios[i])))+gap;
                int h=Math.Max(22,(int)(scale*weights[i]/Math.Sqrt(ratios[i])))+gap+bar;
                if(w>area.Width||h>area.Height){ok=false;break;}
                int x0=area.Left,x1=area.Right-w,y0=area.Top,y1=area.Bottom-h;
                double u=centers[i].X,v=centers[i].Y;
                // Spread overlapping windows without depending on foreground order.
                if(n>1){
                    u+=.44*(i/(double)(n-1)-.5);
                    v+=.09*Math.Sin(i*2.4);
                }
                int x=Math.Max(x0,Math.Min(x1,area.X+(int)(u*area.Width)-w/2));
                int y=Math.Max(y0,Math.Min(y1,area.Y+(int)(v*area.Height)-h/2));
                xs[0]=x;xs[1]=x0;xs[2]=x1;ys[0]=y;ys[1]=y0;ys[2]=y1;
                for(int j=0;j<i;j++){
                    int z=3+2*j;xs[z]=trial[j].Right;xs[z+1]=trial[j].Left-w;
                    ys[z]=trial[j].Bottom;ys[z+1]=trial[j].Top-h;
                }
                int count=3+2*i;
                double bestCost=double.MaxValue;
                for(int u1=0;u1<count;u1++)for(int v1=0;v1<count;v1++){
                    int px=xs[u1],py=ys[v1];
                    if(px<x0||px>x1||py<y0||py>y1)continue;
                    double cost=(px-x)*(double)(px-x)+(py-y)*(double)(py-y);
                    if(cost>=bestCost)continue;
                    var b=new Rectangle(px,py,w,h);bool free=true;
                    for(int j=0;j<i;j++)if(trial[j].IntersectsWith(b)){free=false;break;}
                    if(free){trial[i]=b;bestCost=cost;if(cost==0){u1=count;break;}}
                }
                if(bestCost==double.MaxValue){ok=false;break;}
            }
            if(!ok){hi=scale;continue;}
            var prior=best;best=trial;trial=prior;lo=scale;
        }
        if(best[0].IsEmpty){
            int c=Columns(n,area.Width,area.Height),rows=(n+c-1)/c;
            for(int i=0;i<n;i++)best[i]=new Rectangle(area.Left+i%c*(area.Width/c),area.Top+i/c*(area.Height/rows),area.Width/c,area.Height/rows);
        }
        Rectangle union=best[0];foreach(var b in best)union=Rectangle.Union(union,b);
        for(int i=0;i<n;i++){
            var b=best[i];b.Offset(area.Left-union.Left+(area.Width-union.Width)/2,area.Top-union.Top+(area.Height-union.Height)/2);
            int inset=Math.Min(gap/2,Math.Min(b.Width,b.Height)/5);b.Inflate(-inset,-inset);
            if(n==1){int cutX=Math.Max(0,(b.Width-area.Width*3/4)/2),cutY=Math.Max(0,(b.Height-area.Height*4/5)/2);b.Inflate(-cutX,-cutY);}
            best[i]=b;
        }
        return best;
    }
    void LayoutPage(bool animate){ArrangePage(animate,false);}
    Rectangle layoutArea;
    int layoutGap,layoutMin;
    Size[] layoutSizes;
    PointF[] layoutCenters;
    Rectangle[] layoutCells;
    internal static Rectangle[] Flow(Rectangle area,Size[] sizes,PointF[] centers,int gap,int min){
        int n=sizes.Length;
        min=Math.Min(area.Width,min);
        if(n==0)return new Rectangle[0];
        if(n<=24){
            var packed=Arrange(area,sizes,centers,gap,0);
            bool fits=true;
            for(int i=0;i<n;i++){
                if(Fit(packed[i],sizes[i]).Width<min){fits=false;break;}
            }
            if(fits)return packed;
        }
        // Balance columns by height, retaining the desktop order for ties.
        int cols=Math.Min(n,Math.Max(1,(area.Width+gap)/(min+gap)));
        int pitch=(area.Width+gap)/cols;
        int largest=pitch-gap,lower=min;
        Rectangle[] best;
        if(PackColumns(area,sizes,gap,cols,pitch,min,largest,out best)<=area.Height||largest==min)return best;
        // Only scroll when shrinking down to the preference still overflows.
        Rectangle[] test;
        if(PackColumns(area,sizes,gap,cols,pitch,min,min,out test)>area.Height)return best;
        best=test;
        while(largest-lower>1){
            int mid=(lower+largest)/2;
            if(PackColumns(area,sizes,gap,cols,pitch,min,mid,out test)<=area.Height){lower=mid;best=test;}
            else largest=mid;
        }
        return best;
    }
    static int PackColumns(Rectangle area,Size[] sizes,int gap,int cols,int pitch,int min,int maxWidth,out Rectangle[] cells){
        int n=sizes.Length;
        var bottom=new int[cols];
        cells=new Rectangle[n];
        int maxY=0;
        for(int i=0;i<n;i++){
            int col=0;
            for(int j=1;j<cols;j++)if(bottom[j]<bottom[col])col=j;
            int width=maxWidth;
            int slack=Math.Min(width-min,width/10);
            width-=slack*((i*7+3)%11)/10;
            int height=Math.Max(1,Math.Min(area.Height,(int)Math.Ceiling(width*(double)sizes[i].Height/sizes[i].Width)));
            cells[i]=new Rectangle(area.Left+col*pitch+(pitch-gap-width)/2,area.Top+bottom[col],width,height);
            maxY=Math.Max(maxY,bottom[col]+height);
            bottom[col]+=height+gap;
        }
        if(maxY<area.Height)for(int i=0;i<n;i++)cells[i].Offset(0,(area.Height-maxY)/2);
        return maxY;
    }
    Rectangle[] CachedLayout(Rectangle area,Size[] sizes,PointF[] centers,int gap){
        int min=ScaledMinimum();
        if(layoutCells!=null && area==layoutArea && min==layoutMin && gap==layoutGap && sizes.Length==layoutSizes.Length){
            int i=0;
            for(;i<sizes.Length;i++)if(sizes[i]!=layoutSizes[i]||centers[i]!=layoutCenters[i])break;
            if(i==sizes.Length)return layoutCells;
        }
        layoutMin=min;layoutArea=area;layoutGap=gap;layoutSizes=sizes;layoutCenters=centers;
        return layoutCells=Flow(area,sizes,centers,gap,min);
    }
    void ArrangePage(bool animate,bool reflow){
        ClearHover();HideBadge();EndMotion();
        first=0;end=tiles.Count;
        Size[] sizes=new Size[end];PointF[] centers=new PointF[end];
        for(int i=end-1;i>=0;i--){
            Tile t=tiles[i];Size s;
            if((t.thumb==IntPtr.Zero&&DwmRegisterThumbnail(Handle,t.hwnd,out t.thumb)!=0)||DwmQueryThumbnailSourceSize(t.thumb,out s)!=0||s.Width<=0||s.Height<=0){
                t.Release();s=new Size(960,600);
            }
            sizes[i]=s;
            centers[i]=new PointF(Math.Max(0,Math.Min(1,(t.center.X-Left)/(float)Width)),
                                  Math.Max(0,Math.Min(1,(t.center.Y-Top)/(float)Height)));
        }
        int top=Math.Max(2*pad,Height/18);
        var cells=CachedLayout(new Rectangle(margin,top,Width-2*margin,Height-2*top),sizes,centers,2*pad);
        cells=RememberSlots(cells,sizes);
        scrollLimit=0;
        for(int i=0;i<end;i++){
            Tile t=tiles[i];t.content=Fit(cells[i],sizes[i]);
            scrollLimit=Math.Max(scrollLimit,t.content.Bottom+top-Height);
        }
        if(!tiles.Contains(entryWindow))entryWindow=null;
        scrollY=scrollGoal=reflow?Math.Min(scrollY,scrollLimit):
            EntryOffset(entryWindow==null?Rectangle.Empty:entryWindow.content,Height,scrollLimit);
        foreach(Tile t in tiles){
            t.enteringOffscreen=animate&&ms>0&&t==entryBackground&&t.thumb!=IntPtr.Zero&&
                (t.content.Bottom<=scrollY||t.content.Top>=scrollY+Height);
            if(t.enteringOffscreen){
                t.cell=t.content;t.cell.Offset(0,-scrollY);
                t.preview=t.cell;
                t.preview.Y=t.cell.Top<0?-t.cell.Height:Height;
            }else PositionTile(t);
            if(t.thumb!=IntPtr.Zero)SetOrigin(t);
        }
        Rectangle focus=entryWindow!=null&&entryWindow.local&&entryWindow.thumb!=IntPtr.Zero?
            Rectangle.Intersect(entryWindow.origin,ClientRectangle):ClientRectangle;
        anchor=new PointF(focus.Left+focus.Width*.5f,focus.Top+focus.Height*.5f);
        // A hidden window should emerge at its preview, not expand from behind the active one.
        if(!reflow&&entryWindow!=null&&entryWindow.local&&entryWindow.thumb!=IntPtr.Zero){
            foreach(Tile t in tiles){
                if(t==entryWindow||!t.local||t.thumb==IntPtr.Zero)continue;
                if(Covered(entryWindow.origin,t.origin,ClientRectangle))PreviewOrigin(t);
            }
        }
        lastBlend=-1;Invalidate();reveal=1;
        if(reflow){BeginMove();return;}
        if(animate&&ms>0){entering=true;reveal=0;UpdateTiles(0);}else UpdateTiles(1);
    }
    void PositionTile(Tile t){
        t.cell=t.content;t.cell.Offset(0,-scrollY);t.preview=t.cell;
        if(t.cell.Bottom<=0||t.cell.Top>=Height){
            t.Release();t.current=Rectangle.Empty;
        }else if(t.thumb==IntPtr.Zero){
            DwmRegisterThumbnail(Handle,t.hwnd,out t.thumb);
        }
    }
}
