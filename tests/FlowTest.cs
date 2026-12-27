using System;
using System.Drawing;
using System.Collections;
using System.Reflection;
using System.Windows.Forms;
class FlowTest{
 const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
 static Overview o;
 static object Get(object t,string key){return t.GetType().GetField(key,flags).GetValue(t);}
 static void Set(object t,string key,object val){t.GetType().GetField(key,flags).SetValue(t,val);}
 static object Call(string key,params object[] args){return typeof(Overview).GetMethod(key,flags).Invoke(o,args);}
 static void Check(bool pass,string msg){if(!pass)throw new Exception(msg);}
 static void Frame(){System.Threading.Thread.Sleep(205);Call("Frame");}
 static void Wheel(int delta){Call("OnMouseWheel",new MouseEventArgs(MouseButtons.None,0,0,0,delta));}
 [STAThread]static void Main(){
 foreach(int hz in new[]{60,90,120,144,165,180,240}){
     double period=1000.0/hz;
     Check(Math.Abs(Overview.NextDeadline(period,period,period+.1)-2*period)<.001,"frame cadence");
     Check(Math.Abs(Overview.NextDeadline(period,period,period*5.5)-period*6)<.001,"skip backlog");
 }
 var window=new Size(1574,1035);
 Check(Overview.BadPreview(new Size(106,106),window),"icon-sized DWM");
 Check(Overview.BadPreview(Size.Empty,window),"missing DWM");
 Check(!Overview.BadPreview(window,window)&&!Overview.BadPreview(new Size(106,106),new Size(120,120)),"keep real previews");
 Check(Overview.IconBounds(new Rectangle(10,20,480,320))==new Rectangle(226,156,48,48),"centered icon");
 Check(Overview.IconBounds(new Rectangle(0,0,20,30))==new Rectangle(0,5,20,20),"icon fits small tile");
 Console.WriteLine("DWM and icon fallback checks passed");
 var start=new Rectangle(80,40,400,200);
 foreach(int duration in new[]{1,100,220,280,3000}){
     byte opacity,prior=255;
     for(int frame=0;frame<=100;frame++){
         double x=frame/100.0;
         var b=Overview.BackgroundExit(start,230,x,duration,false,out opacity);
         Check(b.Left+b.Right==start.Left+start.Right&&b.Top+b.Bottom==start.Top+start.Bottom,"fixed centre");
         Check(opacity<=prior&&opacity<=230,"exit fade");
         if(frame==0)Check(b==start&&opacity==230,"exit starts at current frame");
         if(frame>=45||duration*x>=120)Check(opacity==0&&b.Size==new Size(380,190),"early fade");
         prior=opacity;
         Check(Overview.BackgroundExit(start,230,x,duration,true,out opacity)==start,"stationary Dock exit");
         if(frame==100)Check(opacity==0,"Dock fade complete");
     }
 }
 Console.WriteLine("Focused and Dock exit animation checks passed");
 int runs=0;
 var rng=new Random(122);
 foreach(int n in new[]{0,1,2,3,6,10,12,13,16,20,24,25,32,54,100})
 foreach(int width in new[]{768,1280,1920,2560,3840})
 foreach(int min in new[]{240,360,600,900,1200}){
 var area=new Rectangle(35,30,width-70,width*9/16-60);
 var centers=new PointF[n];var sizes=new Size[n];
 for(int i=0;i<n;i++){sizes[i]=new Size(rng.Next(300,2100),rng.Next(400,1100));centers[i]=new PointF(.5f,.5f);}
 var cells=Overview.Flow(area,sizes,centers,20,min);Check(cells.Length==n,"length");
 foreach(bool grid in new[]{false,true}){
     var rows=Overview.Rows(area,sizes,centers,48,72,min,grid);
     Check(rows.Length==n,"row count");
     for(int i=0;i<n;i++){
         var box=rows[i];var fit=Overview.Fit(box,sizes[i]);
         Check(box.Left>=area.Left&&box.Right<=area.Right&&box.Top>=area.Top&&box.Height<=area.Height,"row bounds");
         Check(fit.Width+1>=Math.Min(min,Math.Min(area.Width,area.Height*(double)sizes[i].Width/sizes[i].Height)),"row minimum");
         if(grid)Check(box.Size==rows[0].Size,"uniform grid");
         for(int j=0;j<i;j++){
             var other=rows[j];
             Check(box.Right+48<=other.Left||other.Right+48<=box.Left||box.Bottom+72<=other.Top||other.Bottom+72<=box.Top,"row gap");
         }
     }
 }
 for(int i=0;i<n;i++){
 var r=Overview.Fit(cells[i],sizes[i]);
 Check(r.Width+1>=Math.Min(min,Math.Min(area.Width,area.Height*(double)sizes[i].Width/sizes[i].Height)),"width");
 Check(area.Left<=r.Left&&area.Right>=r.Right&&r.Top>=area.Top,"bounds");
 for(int j=0;j<i;j++)Check(!cells[j].IntersectsWith(cells[i]),"collision");
 }
 runs++;
 }
 Console.WriteLine(runs+" natural, balanced and grid layout sets passed");
 using(o=new Overview()){
 var handle=o.Handle;o.Bounds=new Rectangle(0,0,1100,680);
 Set(o,"pad",12);Set(o,"margin",42);Set(o,"ms",0);Set(o,"moveMs",0);Set(o,"minPreview",360);
 IList tiles=(IList)Get(o,"tiles");
 var tile=typeof(Overview).GetNestedType("Tile",BindingFlags.NonPublic);
 for(int i=0;i<35;i++){
 tiles.Add(Activator.CreateInstance(tile,true));
 if(i==0){Call("ArrangePage",false,false);Call("Pick",0,true);Wheel(-120);Check((bool)Get(o,"selected")&&(int)Get(o,"scrollGoal")==0,"single");}
 }
 Set(o,"selected",false);Call("ArrangePage",false,false);
 Check((int)Get(o,"scrollLimit")>0,"overflow");Wheel(-120);Frame();
 Check((int)Get(o,"scrollY")>0&&!(bool)Get(o,"selected"),"wheel");
 Wheel(-24000);Frame();
 Check((int)Get(o,"scrollY")==(int)Get(o,"scrollLimit"),"bottom");
 var rect=(Rectangle)Get(tiles[34],"cell");
 Check((int)Call("Hit",new Point(rect.X+4,rect.Y+4))==34,"hit");
 Set(o,"entryWindow",tiles[34]);
 Check(((Rectangle)Get(tiles[34],"content")).Top>=o.Height,"focus below first screen");
 foreach(int duration in new[]{0,240}){
     Set(o,"ms",duration);Call("LayoutPage",true);
     Check((bool)Get(o,"selected")&&(int)Get(o,"index")==34,"active index below first screen");
     var active=(Rectangle)Get(tiles[34],"cell");
     Check(active.Top>=0&&active.Bottom<=o.Height,"active card visible on entry");
     Call("EndMotion");Set(o,"entryWindow",null);Call("LayoutPage",false);
     Check(!(bool)Get(o,"selected")&&(int)Get(o,"scrollY")==0,"no active card opens at top");
     Set(o,"entryWindow",tiles[34]);
     Wheel(-24000);Frame();
 }
 int oldY=(int)Get(o,"scrollY");
 tiles.RemoveAt(34);Call("Rearrange");Check((int)Get(o,"scrollY")==Math.Min(oldY,(int)Get(o,"scrollLimit")),"reflow");
 Call("Pick",0,true);Frame();Check((int)Get(o,"scrollY")<100,"keyboard up");
 Call("Pick",33,true);Frame();Check(((Rectangle)Get(tiles[33],"cell")).Bottom<=o.Height,"keyboard down");
 Wheel(24000);Frame();Check((int)Get(o,"scrollY")==0,"top");
 Console.WriteLine("wheel, hit, reflow, keyboard passed");
 // Compare entry and cancellation at the same point on both timelines.
 Set(o,"entryWindow",tiles[0]);Set(o,"anchor",new PointF(580,315));
 Set(o,"exitKind",Enum.Parse(Get(o,"exitKind").GetType(),"Cancel"));
 Set(o,"exiting",true);Set(o,"exitSpan",1000);Set(o,"initialGlass",1.0);Set(o,"reverse",false);
 Set(o,"end",2);
 for(int j=0;j<2;j++){
     var t=tiles[j];Set(t,"local",j==0);Set(t,"onscreen",true);
     Set(t,"origin",new Rectangle(100,40,810,490));
     var preview=new Rectangle(140+410*j,210,400,240);
     Set(t,"preview",preview);Set(t,"from",preview);Set(t,"startAlpha",(byte)255);
 }
 foreach(double x in new[]{.1,.3,.65,.9}){
     double time=(1-x)*1.2;
     Call("UpdateTiles",Math.Min(1,time),time,1.2);
     var a=Get(tiles[0],"current");var b=Get(tiles[1],"current");var alpha=Get(tiles[1],"alpha");
     Call("UpdateTiles",1.0,1.2,1.2);
     Set(o,"playhead",1000*x);Set(o,"tickTime",Double.MaxValue);
     Call("ExitFrame");
     Check(a.Equals(Get(tiles[0],"current"))&&b.Equals(Get(tiles[1],"current"))&&alpha.Equals(Get(tiles[1],"alpha")),"reverse entry path");
 }
 Console.WriteLine("Cancel matches entry trajectory");
 }
 }
}

