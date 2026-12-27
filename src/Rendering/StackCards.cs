using System;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;

internal sealed partial class Overview {
    bool wheelCards=Preferences.Read("WheelCards",0,1)!=0;
    const byte GroupBackdropAlpha=25;
    bool arrangingCards;
    struct Pose {
        public Rectangle box;
        public byte alpha;
        public Pose(Rectangle b,byte a){box=b;alpha=a;}
    }
    sealed class CardMove {
        public Tile tile;
        public Pose from,to;
    }
    List<CardMove> cardMotion;
    int cardDuration;
    long lastLayer;
    bool PaintCard(Tile t,Rectangle b,byte a){
        t.visual=b;t.visualAlpha=a;
        if(arrangingCards||(t.submitted&&t.sentBox==b&&t.sentAlpha==a))return true;
        var p=new Props{flags=13,dest=new Rect(b),opacity=a,visible=1};
        // Scrolling can bring part of a live thumbnail under a horizontal bar.
        // Restore the full source explicitly once the cropped card scrolls back.
        if(edgeBar!=null&&edgeSide<2&&b.Height>0&&t.source.Width>0&&t.source.Height>0){
            int top=Math.Max(b.Top,ViewTop),bottom=Math.Min(b.Bottom,Height-EdgeInset(1));
            if(bottom<=top)p.visible=0;
            else{
                p.flags|=2;
                p.dest.t=top;p.dest.b=bottom;
                p.src.r=t.source.Width;
                p.src.t=(int)((long)(top-b.Top)*t.source.Height/b.Height);
                p.src.b=Math.Max(p.src.t+1,(int)((long)(bottom-b.Top)*t.source.Height/b.Height));
            }
        }
        if(DwmUpdateThumbnailProperties(t.thumb,ref p)!=0){t.submitted=false;return false;}
        t.submitted=true;t.sentBox=b;t.sentAlpha=a;return true;
    }
    bool RegisterCard(Tile t){
        if(t.retired||t.fallback)return false;
        if(t.thumb!=IntPtr.Zero)return true;
        if(DwmRegisterThumbnail(Handle,t.hwnd,out t.thumb)!=0)return false;
        t.layer=++lastLayer;t.submitted=false;return MeasurePreview(t);
    }
    bool Above(Tile t,long layer){
        if(t.thumb!=IntPtr.Zero&&t.layer<=layer)t.ReleaseThumb();
        return RegisterCard(t);
    }
    static Rectangle StackFace(Rectangle b,Size source,int depth,int count,double lift){
        // Reserve the right edge at rest so the fan can open without crossing adjacent cells.
        int layers=Math.Min(2,count-1);
        int gap=Math.Max(2,(int)Math.Round(b.Width*(.044+.042*lift)));
        int width=Math.Max(1,b.Width-(int)(b.Width*.086)*layers);
        int x=b.Left+(b.Width-width-gap*layers)/2;
        double scale=1-.04*depth;
        int h=Math.Max(1,(int)(b.Height*scale));
        var area=new Rectangle(x,b.Y+(b.Height-h)/2,Math.Max(1,(int)(width*scale)),h);
        var face=Fit(area,source);
        face.X=x+width-face.Width+gap*depth;
        face.Y=b.Y+(b.Height-face.Height)/2;
        return face;
    }
    Rectangle StackPreview(Tile head,Rectangle bounds,byte opacity){
        var list=head.group;
        int count=Math.Min(3,list.Count);
        bool reorder=!head.stacked;
        for(int i=count-1;i>0;i--){
            Tile t=list[i];
            if(t.thumb==IntPtr.Zero&&!t.fallback)reorder=true;
        }
        if(reorder){
            // DWM places the most recently registered thumbnail on top.
            long layer=0;
            for(int i=count-1;i>=0;i--){
                var member=list[i];
                if(!Above(member,layer))member.fallback=true;
                else layer=member.layer;
            }
            head.stacked=true;
        }
        bounds.Height=Math.Max(1,bounds.Height-CountBox(bounds).Height-4);
        for(int i=count-1;i>0;i--){
            var t=list[i];
            if(t.thumb==IntPtr.Zero)continue;
            var face=StackFace(bounds,t.source,i,count,head.lift);
            PaintCard(t,face,(byte)(opacity*(5-i)/5));
        }
        return StackFace(bounds,head.source,0,count,head.lift);
    }
    Dictionary<Tile,Pose> CaptureCards(){
        var result=new Dictionary<Tile,Pose>();
        foreach(var t in allTiles.Count>0?allTiles:tiles)
            if(t.thumb!=IntPtr.Zero&&t.visualAlpha>0&&!t.visual.IsEmpty)
                result[t]=new Pose(t.visual,t.visualAlpha);
        return result;
    }
    void StartCards(Dictionary<Tile,Pose> before,int duration,Tile opening,bool cycle){
        HideTitle(true);
        var after=CaptureCards();
        var order=new List<Tile>();
        var active=new HashSet<Tile>();
        foreach(var t in tiles){
            if(!t.onscreen)continue;
            if(t.group!=null){
                for(int i=Math.Min(groupStyle==1?3:4,t.group.Count)-1;i>=0;i--){
                    var member=t.group[i];active.Add(member);order.Add(member);
                }
            }else{active.Add(t);order.Add(t);}
        }
        var behind=new List<Tile>();
        foreach(var pair in before){
            var t=pair.Key;
            if(active.Contains(t)||t.retired||t.fallback)continue;
            var end=pair.Value;end.alpha=0;
            if(opening!=null&&!InExpandedGroup(t))end.alpha=GroupBackdropAlpha;
            else if(cycle)end.box.Offset(-Math.Min(28,end.box.Width/10),0);
            else if(expanded==null){
                var head=tiles.Find(h=>h.group!=null&&h.group.Contains(t));
                if(head!=null&&after.ContainsKey(head))end.box=after[head].box;
            }
            after[t]=end;behind.Add(t);
        }
        long backdrop=0;
        // On collapse the outgoing cards stay in front of the returning background.
        // Only their own stack needs to cover them as they converge.
        if(opening!=null)foreach(var t in behind)backdrop=Math.Max(backdrop,t.layer);
        if(!cycle&&opening==null&&behind.Count>0&&groupStyle==1){
            foreach(var h in tiles){
                if(!h.onscreen||h.group==null)continue;
                long lower=0;
                foreach(var t in behind)if(h.group.Contains(t))lower=Math.Max(lower,t.layer);
                if(lower==0)continue;
                for(int i=Math.Min(3,h.group.Count)-1;i>=0;i--){
                    var member=h.group[i];
                    if(Above(member,lower))lower=member.layer;
                }
            }
        }
        behind.AddRange(order);
        cardMotion=new List<CardMove>();
        foreach(var t in behind){
            Pose to,from;
            if(!after.TryGetValue(t,out to))continue;
            if(!before.TryGetValue(t,out from)){
                var start=to.box;
                if(opening!=null&&before.ContainsKey(opening))start=before[opening].box;
                else if(cycle)start.Offset(18,0);
                from=new Pose(start,0);
            }
            if(from.box==to.box&&from.alpha==to.alpha&&t.submitted&&t.layer>backdrop&&
               t.sentBox==to.box&&t.sentAlpha==to.alpha)continue;
            // Preserve unrelated stacks. Only moving cards must clear the fading background.
            if(!Above(t,active.Contains(t)&&!cycle?backdrop:0))continue;
            cardMotion.Add(new CardMove{tile=t,from=from,to=to});
            PaintCard(t,from.box,from.alpha);
        }
        foreach(var t in tiles)if(t.group!=null&&groupStyle==1&&t.onscreen)t.stacked=true;
        cardDuration=duration;
        if(moveMs==0||cardMotion.Count==0){FinishCards();Invalidate();return;}
        moving=true;progress=1;
        if(!precision)precision=timeBeginPeriod(1)==0;
        watch.Restart();animation.Start();
    }
    void CardFrame(){
        double x=Math.Min(1,watch.Elapsed.TotalMilliseconds/cardDuration);
        double f=x*x*(3-2*x);
        foreach(var m in cardMotion){
            var b=Interpolate(m.from.box,m.to.box,f);
            var a=(byte)Math.Round(m.from.alpha+(m.to.alpha-m.from.alpha)*f);
            PaintCard(m.tile,b,a);
        }
        if(x>=1){EndMotion();last=Cursor.Position;Invalidate();}
    }
    void FinishCards(){
        if(cardMotion==null)return;
        foreach(var m in cardMotion){
            if(m.to.alpha==0)m.tile.ReleaseThumb();
            else if(m.tile.thumb!=IntPtr.Zero)PaintCard(m.tile,m.to.box,m.to.alpha);
        }
        cardMotion=null;
    }
    bool RotateCards(int n,int step){
        if(n<0||n>=tiles.Count||tiles[n].group==null)return false;
        var head=tiles[n];var list=head.group;
        int next=step>0?1:list.Count-1;
        var front=list[next];
        if(front.fallback||!IsWindowVisible(front.hwnd))return false;
        var before=CaptureCards();
        StopGroupTimer();EndMotion();ClearHover();HideBadge();
        if(step>0){list.RemoveAt(0);list.Add(head);}
        else{list.RemoveAt(next);list.Insert(0,front);}
        head.group=null;head.stacked=false;head.onscreen=false;
        front.group=list;front.cell=head.cell;front.preview=head.preview;front.content=head.content;
        front.slot=head.slot;front.alignBottom=head.alignBottom;
        front.onscreen=true;front.stacked=false;tiles[n]=front;
        if(entryWindow==head)entryWindow=null;
        SetOrigin(front);
        arrangingCards=true;
        try{RegisterCard(front);PresentPreview(front,front.preview,255);}
        finally{arrangingCards=false;}
        foreach(var t in tiles)if(t!=front&&t.Ready&&t.alpha!=255)PresentPreview(t,t.preview,255);
        index=n;selected=true;
        StartCards(before,150,null,true);Invalidate();return true;
    }
}
