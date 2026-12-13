using System;
using System.Windows.Forms;
using System.Drawing;
using System.Reflection;
using System.Collections;
class CheckLayout{
 const BindingFlags F=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 static object Get(object o,string name){return o.GetType().GetField(name,F).GetValue(o);}
 static int errors,total;
 static void Validate(Control c){
    foreach(Control item in c.Controls){
        if(item is NumericUpDown){continue;}
        if(item is Button||item is CheckBox||item is Label){
            total++;
            var size=TextRenderer.MeasureText(item.Text,item.Font,new Size(item.Width-2,300),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix);
            if(size.Height>item.Height-2||size.Width>item.Width ||item.Left<0||item.Right>c.ClientSize.Width||item.Top<0||item.Bottom>c.ClientSize.Height){
                errors++;Console.WriteLine("clip "+item.Text+" "+size+" in "+item.Bounds+" parent "+c.ClientSize);
            }
        }
        if(item is Panel||item is Label||item is Button||item is TrackBar)
        foreach(Control other in c.Controls){
            if(item!=other && other.Bounds.IntersectsWith(item.Bounds)){errors++;Console.WriteLine("overlap "+item.Text+" "+other.Text);}
        }
        Validate(item);
    }
 }
 [STAThread]static void Main(){
 try{
 Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);Application.EnableVisualStyles();Console.WriteLine("start");
 using(var o=new Overview()){
   var h=o.Handle;
   o.Options();Console.WriteLine("shown");Application.DoEvents();Console.WriteLine("ready");
   var f=(Form)Get(o,"preferences");var layout=f.Tag;
   var adjust=layout.GetType().GetMethod("Adjust",F);
   var start=(Button)Get(layout,"start");
   start.Text=StartupService.Label("other",null,false);
   foreach(int dpi in new[]{96,120,144,168,192}){
      Console.WriteLine(dpi);adjust.Invoke(layout,new object[]{dpi,false});
      foreach(int w in new[]{852,786,685,430}){
         Console.WriteLine(w);f.ClientSize=new Size(w*dpi/96,(w==852?720:500)*dpi/96);Application.DoEvents();Console.WriteLine("resized");Validate(f);
         var body=(Panel)Get(layout,"body");
         if(w==430&&!body.VerticalScroll.Visible)Console.WriteLine("scroll missing "+dpi);
         if((dpi==96||dpi==144)&&(w==852||w==430)){
           using(var bmp=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(bmp,new Rectangle(0,0,bmp.Width,bmp.Height));bmp.Save("bin/glance-ui"+dpi+"-"+w+".png");}
         }
      }
   }
   f.Close();if(errors!=0)Environment.ExitCode=1;Console.WriteLine("Total labels/buttons "+total+" warnings="+errors);
 }
 }catch(Exception e){Console.WriteLine(e.GetBaseException().GetType().Name+" "+e.GetBaseException().Message);Environment.ExitCode=1;}
 }
}









