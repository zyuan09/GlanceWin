using System;
using System.Collections.Generic;
using System.Drawing;

internal sealed partial class Overview {
    readonly CardOrder navigation=new CardOrder();

    // Layout owns the slots. Navigation never reorders tiles or touches thumbnails.
    sealed class CardOrder {
        Rectangle[] slots;
        int style;
        int[] order=new int[0],position=new int[0];
        readonly IComparer<int> horizontal,vertical;
        public CardOrder(){
            horizontal=Comparer<int>.Create(CompareX);
            vertical=Comparer<int>.Create(CompareY);
        }
        int CompareX(int a,int b){
            int dx=slots[a].Left.CompareTo(slots[b].Left);
            return dx!=0?dx:a.CompareTo(b);
        }
        int CompareY(int a,int b){
            int dy=style==Balanced?slots[a].Bottom.CompareTo(slots[b].Bottom):
                slots[a].Top.CompareTo(slots[b].Top);
            return dy!=0?dy:CompareX(a,b);
        }
        public int this[int i]{get{return order[i];}}
        public int Step(int tile,int delta){
            int next=position[tile]+delta;
            return order[next<0?slots.Length-1:next==slots.Length?0:next];
        }
        public void Update(Rectangle[] cells,int mode){
            // Cached layout arrays are immutable. Memory can return an equal copy.
            int n=cells.Length;
            if(style==mode&&slots!=null&&slots.Length==n){
                if(slots==cells)return;
                int i=0;
                while(i<n&&slots[i]==cells[i])i++;
                if(i==n)return;
            }
            slots=cells;style=mode;
            if(order.Length<n){
                int capacity=Math.Max(n,order.Length*2);
                order=new int[capacity];position=new int[capacity];
            }
            for(int i=0;i<n;i++)order[i]=i;
            // A single balanced row is vertically centered, not bottom-aligned.
            if(n>1)Array.Sort(order,0,n,mode==Balanced&&!MultipleRows(cells)?horizontal:vertical);
            if(mode==Natural)SortNaturalRows(n);
            for(int i=0;i<n;i++)position[order[i]]=i;
        }
        void SortNaturalRows(int n){
            // Track the shared vertical band so a tall card cannot bridge two rows.
            for(int start=0;start<n;){
                Rectangle first=slots[order[start]];
                int bottom=first.Bottom,minHeight=first.Height,end=start+1;
                while(end<n){
                    Rectangle next=slots[order[end]];
                    int overlap=Math.Min(bottom,next.Bottom)-next.Top;
                    if(2*overlap<Math.Min(minHeight,next.Height))break;
                    bottom=Math.Min(bottom,next.Bottom);
                    minHeight=Math.Min(minHeight,next.Height);
                    end++;
                }
                if(end-start>1)Array.Sort(order,start,end-start,horizontal);
                start=end;
            }
        }
    }
}
