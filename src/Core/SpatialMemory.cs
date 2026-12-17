using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class Overview {
    bool remember=true;
    struct Slot {
        public uint pid;
        public Point center;
        public Rectangle box;
    }
    readonly Dictionary<IntPtr,Slot> slots=new Dictionary<IntPtr,Slot>();
    readonly List<Rectangle> vacancies=new List<Rectangle>();
    Rectangle rememberedScreen;
    int rememberedMin;
    void ForgetSlots(){slots.Clear();vacancies.Clear();}
    static double SlotCost(Rectangle old,Rectangle box,Size source){
        double x=old.Left+old.Width*.5-box.Left-box.Width*.5;
        double y=old.Top+old.Height*.5-box.Top-box.Height*.5;
        Rectangle fit=Fit(box,source);
        return x*x+y*y+.3*(box.Width*(double)box.Height-fit.Width*(double)fit.Height);
    }
    bool FitsSlot(Rectangle box,Size source,Rectangle normal){
        return Fit(box,source).Width>=Math.Min(layoutMin,Fit(normal,source).Width);
    }
    Rectangle[] RememberSlots(Rectangle[] normal,Size[] sizes){
        if(!remember||tiles.Count==0){ForgetSlots();return normal;}
        var viewport=new Rectangle(Left,Top,Width,ViewHeight);
        if(rememberedScreen!=viewport||rememberedMin!=layoutMin)ForgetSlots();
        rememberedScreen=viewport;rememberedMin=layoutMin;
        int n=tiles.Count,matched=0;
        var old=new Rectangle[n];
        var free=new List<Rectangle>(vacancies);
        foreach(var slot in slots.Values)free.Add(slot.box);
        bool reuse=free.Count>=n&&free.Count*3<=n*4;
        for(int i=0;i<n;i++){
            Tile t=tiles[i];Slot slot;
            if(!slots.TryGetValue(t.hwnd,out slot)||slot.pid!=t.pid)continue;
            if(!t.minimized&&(Math.Abs(slot.center.X-t.center.X)>Width/12||Math.Abs(slot.center.Y-t.center.Y)>Height/12)){
                ForgetSlots();matched=0;break;
            }
            old[i]=slot.box;matched++;free.Remove(slot.box);
            if(!FitsSlot(slot.box,sizes[i],normal[i]))reuse=false;
        }
        var result=normal;
        if(matched>0&&reuse){
            var exact=(Rectangle[])old.Clone();
            for(int i=0;i<n;i++)if(exact[i].IsEmpty){
                int pick=-1;double best=double.MaxValue;
                for(int j=0;j<free.Count;j++){
                    if(!FitsSlot(free[j],sizes[i],normal[i]))continue;
                    double cost=SlotCost(normal[i],free[j],sizes[i]);
                    if(cost<best){best=cost;pick=j;}
                }
                if(pick<0){reuse=false;break;}
                exact[i]=free[pick];free.RemoveAt(pick);
            }
            if(reuse)result=exact;
        }
        vacancies.Clear();
        if(result!=normal)vacancies.AddRange(free);
        else if(matched>0&&n<=128){
            // Swap disjoint boxes only when both previews still fit and travel decreases.
            result=(Rectangle[])normal.Clone();
            for(int pass=0;pass<3;pass++){
                bool changed=false;
                for(int i=0;i<n;i++)for(int j=i+1;j<n;j++){
                    if(old[i].IsEmpty&&old[j].IsEmpty)continue;
                    Rectangle a=result[i],b=result[j];
                    if(!FitsSlot(b,sizes[i],normal[i])||!FitsSlot(a,sizes[j],normal[j]))continue;
                    double gain=old[i].IsEmpty?0:SlotCost(old[i],a,sizes[i])-SlotCost(old[i],b,sizes[i]);
                    if(!old[j].IsEmpty)gain+=SlotCost(old[j],b,sizes[j])-SlotCost(old[j],a,sizes[j]);
                    if(gain>16){result[i]=b;result[j]=a;changed=true;}
                }
                if(!changed)break;
            }
        }
        slots.Clear();
        for(int i=0;i<n;i++){
            Tile t=tiles[i];
            if(t.hwnd!=IntPtr.Zero)slots[t.hwnd]=new Slot{pid=t.pid,center=t.center,box=result[i]};
        }
        return result;
    }
}
