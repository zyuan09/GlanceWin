using System;
using System.Drawing;
using System.Collections.Generic;

internal sealed partial class Overview {
    const int Natural=0,Balanced=1,Grid=2;
    int layoutStyle=Preferences.Read("LayoutStyle",Balanced,Grid);
    int density=Preferences.Read("LayoutDensity",50,100);
    int RowGap(int horizontal){
        int icon=showPreviewIcons&&previewPosition!=1?(scaledIcon+1)/2:0;
        return horizontal+icon+4;
    }
    static int PreviewHeight(Size s,int width,int limit){
        return Math.Min(limit,(int)Math.Ceiling(width*(double)s.Height/Math.Max(1,s.Width)));
    }
    // Rows are built in desktop Y order, then ordered left to right within each row.
    // Keep the output indexed by the original tiles so keyboard and MRU order survive.
    internal static Rectangle[] Rows(Rectangle area,Size[] sizes,PointF[] centers,int dx,int dy,int min,bool grid){
        int n=sizes.Length;
        if(n==0)return new Rectangle[0];
        min=Math.Min(min,area.Width);
        int maxCols=Math.Min(n,Math.Max(1,(area.Width+dx)/(min+dx)));
        var sorted=new int[n];
        var weights=new double[n];
        int minHeight=1;
        for(int i=0;i<n;i++){
            sorted[i]=i;
            weights[i]=Math.Sqrt(Math.Max(.45,Math.Min(3,sizes[i].Width/(double)Math.Max(1,sizes[i].Height))));
            minHeight=Math.Max(minHeight,PreviewHeight(sizes[i],min,area.Height));
        }
        Array.Sort(sorted,delegate(int a,int b){
            int v=centers[a].Y.CompareTo(centers[b].Y);
            return v!=0?v:a.CompareTo(b);
        });
        var horizontal=Comparer<int>.Create(delegate(int a,int b){
            int v=centers[a].X.CompareTo(centers[b].X);
            return v!=0?v:a.CompareTo(b);
        });
        Rectangle[] best=null;
        double bestScore=double.NegativeInfinity;
        var order=new int[n];var widths=new int[n];var heights=new int[n];
        for(int cols=maxCols;cols>=1;cols--){
            int rows=(n+cols-1)/cols;
            if(!grid&&cols!=(n+rows-1)/rows)continue;
            if(bestScore>=0&&rows*(long)(dy+1)-dy>area.Height)break;
            Array.Copy(sorted,order,n);
            int pitch=(area.Width+dx)/cols-dx;
            int gridH=Math.Max(minHeight,(area.Height+dy)/rows-dy);
            int total=(rows-1)*dy;
            for(int r=0;r<rows;r++){
                int start=grid?r*cols:(r*n+rows/2)/rows;
                int end=grid?Math.Min(n,start+cols):((r+1)*n+rows/2)/rows;
                Array.Sort(order,start,end-start,horizontal);
                double sum=0;
                for(int j=start;j<end;j++)sum+=weights[order[j]];
                int extra=area.Width-(end-start)*min-(end-start-1)*dx;
                for(int j=start;j<end;j++){
                    int i=order[j];
                    widths[i]=grid?pitch:min+(int)(extra*weights[i]/sum);
                    if(n==1)widths[i]=Math.Min(widths[i],Math.Max(min,area.Width*3/4));
                }
                heights[r]=grid?gridH:RowHeight(order,start,end,sizes,widths,min,0,area.Height);
                total+=heights[r];
            }
            // Spend remaining height proportionally. Never shrink below the minimum.
            double scale=1;
            if(!grid){
                double lo=0,hi=1;
                for(int pass=0;pass<11;pass++){
                    double mid=pass==0?1:(lo+hi)/2;
                    int used=(rows-1)*dy;
                    for(int r=0;r<rows;r++)
                        used+=RowHeight(order,(r*n+rows/2)/rows,((r+1)*n+rows/2)/rows,sizes,widths,min,mid,area.Height);
                    if(used<=area.Height){lo=mid;if(mid==1)break;}else hi=mid;
                    if(total>=area.Height)break;
                }
                scale=lo;total=(rows-1)*dy;
                for(int r=0;r<rows;r++){
                    heights[r]=RowHeight(order,(r*n+rows/2)/rows,((r+1)*n+rows/2)/rows,sizes,widths,min,scale,area.Height);
                    total+=heights[r];
                }
            }
            var result=new Rectangle[n];
            int y=area.Top+Math.Max(0,(area.Height-total)/2);
            double score=0;
            for(int r=0;r<rows;r++){
                int start=grid?r*cols:(r*n+rows/2)/rows;
                int end=grid?Math.Min(n,start+cols):((r+1)*n+rows/2)/rows;
                int used=(end-start-1)*dx;
                for(int j=start;j<end;j++){
                    int i=order[j];
                    widths[i]=min+(int)((widths[i]-min)*scale);
                    used+=widths[i];
                }
                int x=area.Left+(area.Width-(grid?cols*(pitch+dx)-dx:used))/2;
                for(int j=start;j<end;j++){
                    int i=order[j],w=widths[i];
                    int h=grid?gridH:PreviewHeight(sizes[i],w,area.Height);
                    result[i]=new Rectangle(x,y+(rows==1?(heights[r]-h)/2:heights[r]-h),w,h);
                    var fit=Fit(result[i],sizes[i]);
                    score+=Math.Sqrt((double)fit.Width*fit.Height);
                    x+=w+dx;
                }
                y+=heights[r]+dy;
            }
            if(total>area.Height)score=-total;
            if(score>bestScore){bestScore=score;best=result;}
        }
        return best;
    }
    static int RowHeight(int[] order,int start,int end,Size[] sizes,int[] widths,int min,double scale,int limit){
        int height=1;
        for(int j=start;j<end;j++){
            int i=order[j];
            height=Math.Max(height,PreviewHeight(sizes[i],min+(int)((widths[i]-min)*scale),limit));
        }
        return height;
    }
    static bool MultipleRows(Rectangle[] boxes){
        for(int i=1;i<boxes.Length;i++)
            if(boxes[i].Top>=boxes[0].Bottom||boxes[i].Bottom<=boxes[0].Top)return true;
        return false;
    }
    // Compact only rows with holes. Keep the original slots for future insertions.
    static Rectangle[] CloseRowGaps(Rectangle[] boxes,Rectangle area,int gap){
        var ids=new int[boxes.Length];
        for(int i=0;i<ids.Length;i++)ids[i]=i;
        bool multi=MultipleRows(boxes);
        Array.Sort(ids,delegate(int i,int j){
            int v=multi?boxes[i].Bottom.CompareTo(boxes[j].Bottom):0;
            return v==0?boxes[i].Left.CompareTo(boxes[j].Left):v;
        });
        var compact=(Rectangle[])boxes.Clone();
        for(int a=0;a<ids.Length;){
            int b=a,width=-gap;
            while(b<ids.Length&&(!multi||boxes[ids[b]].Bottom==boxes[ids[a]].Bottom))
                width+=gap+boxes[ids[b++]].Width;
            int x=area.Left+(area.Width-width)/2;
            for(int j=a;j<b;j++){
                int i=ids[j];compact[i].X=x;x+=compact[i].Width+gap;
            }
            a=b;
        }
        return compact;
    }
}
