using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;

internal sealed partial class Overview {
    bool groupEnabled;
    int groupStyle;
    void ReadGrouping(){
        // Older releases used style 0 for disabled.
        int saved=Preferences.Read("GroupStyle",1,2);
        groupEnabled=Preferences.Read("GroupEnabled",saved==0?0:1,1)!=0;
        groupStyle=saved==2?2:1;
    }
    const int DefaultGroupCount=5;
    int groupCount=Math.Max(2,Preferences.Read("GroupCount",DefaultGroupCount,99));
    int groupDelay=Preferences.Read("GroupDelay",300,3000);
    int foldDelay=Preferences.Read("FoldDelay",350,3000);
    bool autoExpand=Preferences.Read("GroupHover",1,1)!=0;
    readonly Timer groupTimer=new Timer();
    readonly List<Tile> allTiles=new List<Tile>();
    Tile waitingGroup;
    string expanded;
    int oldScroll;
    Rectangle cluster;
    void StopGroupTimer(){groupTimer.Stop();waitingGroup=null;}
    void GroupHover(int n){
        if(switching||Searching||exiting||closingWindow!=IntPtr.Zero)return;
        Tile target=n>=0&&tiles[n].group!=null&&autoExpand?tiles[n]:null;
        bool fold=expanded!=null&&!cluster.Contains(PointToClient(Cursor.Position));
        if(!fold&&target==null){StopGroupTimer();return;}
        if(groupTimer.Enabled&&waitingGroup==target)return;
        waitingGroup=target;groupTimer.Interval=Math.Max(1,fold?foldDelay:groupDelay);groupTimer.Start();
    }
    void GroupTick(){
        var t=waitingGroup;StopGroupTimer();
        if(!Visible||exiting||switching||moving||entering||scrolling)return;
        var p=PointToClient(Cursor.Position);
        if(t!=null&&t.group!=null&&tiles.Contains(t)&&t.cell.Contains(p))ChangeGroup(t);
        else if(expanded!=null&&!cluster.Contains(p))ChangeGroup(null);
    }
    void ChangeGroup(Tile t){
        StopGroupTimer();
        var before=CaptureCards();
        if(t!=null){
            oldScroll=scrollY;expanded=t.GroupKey;scrollY=0;
        }
        else{expanded=null;scrollY=oldScroll;}
        arrangingCards=true;
        try{RebuildView();}finally{arrangingCards=false;}
        StartCards(before,t!=null?240:200,t,false);
    }
    static bool Groupable(Tile t){
        return (t.policy&(Rule.Icon|Rule.Separate))==0&&t.GroupKey.Length!=0;
    }
    bool InExpandedGroup(Tile t){
        return expanded!=null&&Groupable(t)&&String.Equals(t.GroupKey,expanded,StringComparison.OrdinalIgnoreCase);
    }
    void RestoreCatalog(){
        if(allTiles.Count==0)return;
        tiles.Clear();
        foreach(var t in allTiles){
            // The outer bounds can stay unchanged while the grid membership changes.
            if(t.group!=null&&groupStyle==2)t.submitted=false;
            t.group=null;
            if(!t.retired&&IsWindowVisible(t.hwnd)&&SameWindow(t.hwnd,t.pid))tiles.Add(t);
            else t.Release();
        }
        allTiles.Clear();
        if(expanded!=null&&!tiles.Exists(InExpandedGroup)){
            expanded=null;scrollY=oldScroll;
        }
    }
    void RebuildView(){
        StopGroupTimer();selected=false;index=0;RestoreCatalog();
        ArrangePage(false,true);Invalidate();
    }
    void ReleaseCatalog(){
        StopGroupTimer();FinishCards();
        foreach(var t in allTiles)if(!tiles.Contains(t))t.Release();
        allTiles.Clear();expanded=null;
    }
    bool GroupLayout(ref Size[] sizes,ref PointF[] centers){
        bool focus=expanded!=null;
        if(!groupEnabled||groupStyle==0||switching||Searching||(!focus&&tiles.Count<groupCount))return false;
        var hidden=new HashSet<Tile>();
        if(focus){
            // Keep the expanded view open even when closing windows drops it below the threshold.
            foreach(var t in tiles)if(!InExpandedGroup(t))hidden.Add(t);
        }else{
            foreach(var bucket in tiles.Where(Groupable).GroupBy(t=>t.GroupKey,StringComparer.OrdinalIgnoreCase)){
                if(bucket.Count()<groupCount)continue;
                var members=bucket.OrderBy(t=>t==entryWindow||t.hwnd==previous?-1:t.rank).ToList();
                members[0].group=members;
                if(groupStyle==2)members[0].submitted=false;
                for(int i=1;i<members.Count;i++)hidden.Add(members[i]);
            }
            if(hidden.Count==0)return false;
        }
        allTiles.AddRange(tiles);
        int visible=0;
        for(int i=0;i<tiles.Count;i++){
            var t=tiles[i];t.source=sizes[i];
            if(hidden.Contains(t))continue;
            sizes[visible]=sizes[i];centers[visible]=centers[i];visible++;
        }
        tiles.RemoveAll(hidden.Contains);end=visible;
        Array.Resize(ref sizes,visible);Array.Resize(ref centers,visible);
        var retained=new HashSet<Tile>();
        foreach(var h in tiles)if(h.group!=null)
            for(int i=1;i<Math.Min(groupStyle==1?3:4,h.group.Count);i++)retained.Add(h.group[i]);
        foreach(var t in hidden){
            if(retained.Contains(t)){t.onscreen=false;continue;}
            bool transitioning=arrangingCards&&t.visualAlpha>0;
            if(!transitioning&&(!focus||t.visualAlpha!=GroupBackdropAlpha))t.ReleaseThumb();
            t.onscreen=false;
        }
        return true;
    }
    Rectangle CountBox(Rectangle b){
        int h=Math.Min(Math.Max(22,pad*2),b.Height/3);
        return new Rectangle(b.Right-2*h,b.Bottom-h,2*h,h);
    }
    Rectangle GroupPart(Rectangle b,int i,int count){
        b.Height=Math.Max(1,b.Height-CountBox(b).Height-3);
        int rows=count>2?2:1;
        return new Rectangle(b.X+i%2*(b.Width/2),b.Y+i/2*(b.Height/rows),
            Math.Max(1,b.Width/2-3),Math.Max(1,b.Height/rows-3));
    }
    void GridPreview(Tile head,Rectangle b,byte opacity){
        for(int i=1;i<Math.Min(4,head.group.Count);i++){
            var t=head.group[i];
            if(t.fallback)continue;
            if(!RegisterCard(t)||!PaintCard(t,Fit(GroupPart(b,i,head.group.Count),t.source),opacity)){
                // A dead DWM handle must not leave an empty quadrant or retry every frame.
                t.ReleaseThumb();t.fallback=true;
                Invalidate(GroupPart(b,i,head.group.Count));
            }
        }
    }
    void DrawGroups(Graphics g){
        if(expanded!=null&&!exiting){
            using(var tint=new SolidBrush(Color.FromArgb(35,9,14,23)))g.FillRectangle(tint,g.VisibleClipBounds);
        }
        if(exiting||entering||moving||allTiles.Count==0)return;
        foreach(var t in tiles){
            if(t.group==null||!t.onscreen)continue;
            var b=t.cell;
            if(!g.IsVisible(Rectangle.Inflate(b,12,12)))continue;
            if(groupStyle==1){
                for(int i=Math.Min(3,t.group.Count)-1;i>=0;i--){
                    var face=t.group[i].visual;
                    if(face.IsEmpty||t.group[i].thumb==IntPtr.Zero)continue;
                    face.Offset(0,3);
                    for(int d=5;d>=0;d--)using(var brush=new SolidBrush(Color.FromArgb(12+(int)(5*t.lift),0,0,0)))
                        g.FillRectangle(brush,Rectangle.Inflate(face,d,d));
                }
            }else for(int i=1;i<Math.Min(4,t.group.Count);i++){
                var member=t.group[i];
                if(member.thumb!=IntPtr.Zero)continue;
                var icon=IconBounds(GroupPart(Drawn(t),i,t.group.Count));
                var picture=member.picture??t.picture;
                if(picture!=null)g.DrawImage(picture,icon);
                else g.DrawIcon(SystemIcons.Application,icon);
            }
            var box=CountBox(b);
            if(box.Height<2)continue;
            using(var shape=Rounded(box,box.Height))
            using(var brush=new SolidBrush(Color.FromArgb(185,20,26,38)))g.FillPath(brush,shape);
            TextRenderer.DrawText(g,t.group.Count.ToString(),Font,box,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        }
    }
}
