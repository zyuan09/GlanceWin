using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

internal sealed partial class Overview {
    // The overview owns navigation keys.
    sealed class SearchEdit:TextBox {
        protected override bool IsInputKey(Keys k){
            if(k==Keys.Up||k==Keys.Down||k==Keys.Left||k==Keys.Right||k==Keys.Home||k==Keys.End)return false;
            return base.IsInputKey(k);
        }
    }
    readonly SearchEdit searchBox=new SearchEdit{MaxLength=80,BorderStyle=BorderStyle.None,
        AccessibleName="搜索窗口",ImeMode=ImeMode.Disable,TabStop=false,
        BackColor=Color.FromArgb(37,41,50),ForeColor=Color.White};
    Rectangle searchFrame;
    int matchCount;
    Font searchFont;
    void DrawSearch(Graphics g){
        if(!Searching||exiting||!searchBox.Visible)return;
        var b=searchFrame;
        int d=b.Height;
        var state=g.Save();
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using(var shape=Rounded(b,d/2))
        using(var fill=new SolidBrush(searchBox.BackColor))
        using(var line=new Pen(Color.FromArgb(90,Color.White))){
            g.FillPath(fill,shape);g.DrawPath(line,shape);
        }
        using(var pen=new Pen(Color.Gainsboro,Math.Max(1.5f,d/22f))){
            int x=b.Left+d/3,y=b.Top+d/3,r=d/4;
            g.DrawEllipse(pen,x,y,r,r);
            g.DrawLine(pen,x+r*5/6,y+r*5/6,x+r*4/3,y+r*4/3);
        }
        g.Restore(state);
        TextRenderer.DrawText(g,matchCount==0?"无匹配":matchCount.ToString(),Font,
            new Rectangle(searchBox.Right,b.Top,b.Right-searchBox.Right,d),
            matchCount==0?Color.LightSalmon:Color.LightGray,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
    }
    bool Searching{get{return searchBox.TextLength!=0;}}
    bool clearing,inSearch;
    void EndSearchMotion(){
        if(!entering&&!moving&&!scrolling)return;
        EndMotion();scrollGoal=scrollY;progress=reveal=1;DockFrame();
        foreach(var t in tiles)if(t.enteringOffscreen){t.enteringOffscreen=false;PositionTile(t);}
        RefreshFrame(true);
    }
    int searchScroll;
    void SetupExplorer(){
        groupTimer.Tick+=delegate{GroupTick();};
        searchBox.TextChanged+=delegate{if(!clearing&&Visible&&!exiting&&!switching)SearchWindows();};
        Controls.Add(searchBox);
        searchBox.Visible=false;
    }
    void FocusSearch(){
        if(switching)return;
        int px=Math.Max(15,ScaledMinimum()*16/Math.Max(1,minPreview));
        if(searchFont==null||searchFont.Size!=px){
            var old=searchFont;
            searchBox.Font=searchFont=new Font("Segoe UI",px,FontStyle.Regular,GraphicsUnit.Pixel);
            if(old!=null)old.Dispose();
        }
        int h=searchBox.PreferredHeight+px,w=Math.Min(px*26,Width*3/4);
        searchFrame=new Rectangle((Width-w)/2,Searching?ViewTop+px/2:-h-4,w,h);
        searchBox.Width=Math.Max(1,w-h-4*px);
        searchBox.Location=new Point(searchFrame.Left+h,searchFrame.Top+(h-searchBox.Height)/2);
        searchBox.Visible=true;searchBox.Focus();
    }
    void ResetExplorer(){
        ReleaseCatalog();clearing=true;searchBox.Clear();clearing=false;
        searchBox.Visible=false;inSearch=false;searchScroll=0;
    }
    void DisposeExplorer(){ReleaseCatalog();groupTimer.Dispose();if(searchFont!=null)searchFont.Dispose();}
    static readonly int[] thresholds={-20319,-20283,-19775,-19218,-18710,-18526,-18239,-17922,-17417,-16474,-16212,-15640,-15165,-14922,-14914,-14630,-14149,-14090,-13318,-12838,-12556,-11847,-11055};
    internal static string Initials(string value){
        var bytes=Encoding.GetEncoding(936).GetBytes(value);
        var result=new StringBuilder();
        for(int i=0;i<bytes.Length;i++){
            if(bytes[i]<128){if(Char.IsLetterOrDigit((char)bytes[i]))result.Append((char)bytes[i]);continue;}
            if(i+1>=bytes.Length)break;
            int code=bytes[i]*256+bytes[++i]-65536;
            if(code> -10247||code<thresholds[0])continue;
            int k=Array.BinarySearch(thresholds,code);
            result.Append("ABCDEFGHJKLMNOPQRSTWXYZ"[k>=0?k:~k-1]);
        }
        return result.ToString();
    }
    const int NoMatch=int.MaxValue;
    static int Fuzzy(string value,string q){
        if(q.Length<2||value.Length<q.Length)return NoMatch;
        int best=NoMatch;
        for(int start=0;start<=value.Length-q.Length;start++){
            if(Char.ToUpperInvariant(value[start])!=Char.ToUpperInvariant(q[0]))continue;
            int limit=Math.Min(value.Length,start+q.Length+Math.Max(6,3*q.Length));
            int j=1;
            for(int i=start+1;i<limit;i++){
                if(Char.ToUpperInvariant(value[i])!=Char.ToUpperInvariant(q[j]))continue;
                if(++j==q.Length){
                    best=Math.Min(best,100+10*(i-start+1-j)+Math.Min(9,start));
                    break;
                }
            }
        }
        return best;
    }
    static int Score(Tile t,string q){
        string name=Path.GetFileNameWithoutExtension(t.path)??"";
        string title=t.caption??"";
        var comparison=StringComparison.OrdinalIgnoreCase;
        if(name.Equals(q,comparison)||title.Equals(q,comparison))return 0;
        if(title.StartsWith(q,comparison)||name.StartsWith(q,comparison))return 1;
        if(title.IndexOf(q,comparison)>=0||name.IndexOf(q,comparison)>=0)return 2;
        if(t.search==null)t.search=Initials(title);
        if(t.search.IndexOf(q,comparison)>=0)return 3;
        foreach(char c in q)if(!(c>='a'&&c<='z'||c>='A'&&c<='Z'||c>='0'&&c<='9'))return NoMatch;
        return Math.Min(Fuzzy(name,q),Math.Min(Fuzzy(title,q),Fuzzy(t.search,q)));
    }
    void SearchWindows(){
        StopGroupTimer();HideBadge();FocusSearch();
        if(!Searching){
            foreach(var t in tiles)t.match=true;
            inSearch=false;scrollY=searchScroll;RebuildView();return;
        }
        if(!inSearch){searchScroll=expanded==null?scrollY:oldScroll;inSearch=true;}
        if(allTiles.Count>0){expanded=null;RebuildView();}
        EndSearchMotion();
        ClearHover();
        int best=-1,score=NoMatch;matchCount=0;
        string q=searchBox.Text.Trim();
        for(int i=0;i<tiles.Count;i++){
            var t=tiles[i];int s=Score(t,q);t.match=s!=NoMatch;
            if(!t.match)continue;
            matchCount++;
            if(s<score||(s==score&&t.rank<tiles[best].rank)){best=i;score=s;}
        }
        Pick(best);foreach(var t in tiles)if(t.Ready)PresentPreview(t,t.preview,255);Invalidate();
    }
    int NextMatch(int start,int direction){
        for(int i=0;i<tiles.Count;i++){
            start=start<0?navigation[direction<0?tiles.Count-1:0]:navigation.Step(start,direction);
            if(tiles[start].match)return start;
        }
        return -1;
    }
    bool LeaveLayer(){
        if(Searching){searchBox.Clear();return true;}
        if(expanded!=null){ChangeGroup(null);return true;}
        return false;
    }
}
