using System;
using System.Drawing;
class SortTest{
 static void Main(){
 var rng=new Random(17);var area=new Rectangle(20,20,1600,900);
 for(int n=1;n<=12;n++)for(int k=0;k<50;k++){
 var ids=new int[n];var centers=new PointF[n];var sizes=new Size[n];
 for(int i=0;i<n;i++){
 ids[i]=n-i;
 centers[i]=new PointF(k==0?.5f:(i+.5f)/n,k==0?.5f:(float)rng.NextDouble());
 sizes[i]=new Size(rng.Next(400,2000),rng.Next(320,1300));
 }
 Array.Sort(ids,(a,b)=>Overview.CompareDesktop(Point.Empty,(IntPtr)a,Point.Empty,(IntPtr)b));
 var cells=Overview.Arrange(area,sizes,centers,20,0);
 for(int i=0;i<n;i++){
 if(ids[i]!=i+1||!area.Contains(cells[i])||cells[i].IsEmpty)throw new Exception();
 for(int j=0;j<i;j++)if(cells[i].IntersectsWith(cells[j]))throw new Exception();
 }
 }
 foreach(bool vertical in new[]{false,true}){
 var points=vertical?new[]{new PointF(.5f,.25f),new PointF(.5f,.75f)}:new[]{new PointF(.25f,.5f),new PointF(.75f,.5f)};
 var c=Overview.Arrange(area,new[]{new Size(800,700),new Size(800,700)},points,20,0);
 if(vertical?c[0].Top>=c[1].Top:c[0].Left>=c[1].Left)throw new Exception("split");
 }
 Console.WriteLine("600 layouts and split checks OK");
 }
}

