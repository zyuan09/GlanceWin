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
    sealed class SlotMap {
        public readonly Dictionary<IntPtr,Slot> windows=new Dictionary<IntPtr,Slot>();
        public readonly Dictionary<string,Slot> groups=new Dictionary<string,Slot>(StringComparer.OrdinalIgnoreCase);
        public readonly List<Rectangle> vacancies=new List<Rectangle>();
    }
    readonly Dictionary<string,SlotMap> memories=new Dictionary<string,SlotMap>(StringComparer.OrdinalIgnoreCase);
    readonly List<string> recentMaps=new List<string>();
    Rectangle rememberedScreen;
    int rememberedMin;
    Rectangle memoryArea;
    int memoryGap,memoryRowGap,memoryStyle;
    void ForgetSlots(){memories.Clear();recentMaps.Clear();}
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
        string scope=expanded??"";
        SlotMap map;
        if(!memories.TryGetValue(scope,out map)){
            if(recentMaps.Count==16){memories.Remove(recentMaps[0]);recentMaps.RemoveAt(0);}
            memories[scope]=map=new SlotMap();
        }else recentMaps.RemoveAll(s=>String.Equals(s,scope,StringComparison.OrdinalIgnoreCase));
        recentMaps.Add(scope);
        var slots=map.windows;
        var vacancies=map.vacancies;
        int n=tiles.Count,matched=0;
        var old=new Rectangle[n];
        var free=new List<Rectangle>(vacancies);
        foreach(var slot in slots.Values)free.Add(slot.box);
        foreach(var slot in map.groups.Values)free.Add(slot.box);
        bool reuse=free.Count>=n&&free.Count*3<=n*4;
        for(int i=0;i<n;i++){
            Tile t=tiles[i];Slot slot;
            if(t.group!=null){
                if(!map.groups.TryGetValue(t.GroupKey,out slot))continue;
            }else{
                if(!slots.TryGetValue(t.hwnd,out slot)||slot.pid!=t.pid)continue;
                if(!t.minimized&&(Math.Abs(slot.center.X-t.center.X)>Width/12||Math.Abs(slot.center.Y-t.center.Y)>Height/12)){
                    reuse=false;continue;
                }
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
            if(reuse&&(layoutStyle!=Grid||free.Count==0))result=exact;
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
        slots.Clear();map.groups.Clear();
        for(int i=0;i<n;i++){
            Tile t=tiles[i];
            var saved=new Slot{pid=t.pid,center=t.center,box=result[i]};
            if(t.group!=null)map.groups[t.GroupKey]=saved;
            else if(t.hwnd!=IntPtr.Zero)slots[t.hwnd]=saved;
        }
        if(layoutStyle==Balanced&&vacancies.Count>0&&!memoryArea.IsEmpty)
            return CloseRowGaps(result,memoryArea,memoryGap);
        return result;
    }
}
