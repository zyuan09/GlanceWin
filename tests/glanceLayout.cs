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
        if(item is NumericUpDown||item is ListView){continue;}
        if(item is Button||item is CheckBox||item is RadioButton||item is Label){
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
   var adjust=layout.GetType().GetMethod("BuildLayout",F);
   var select=layout.GetType().GetMethod("SelectPage",F);
   foreach(bool compact in new[]{true,false})
   foreach(int dpi in new[]{96,120,144,168,192}){
      adjust.Invoke(layout,new object[]{dpi,false,new Rectangle(0,0,2500,compact?540:1800)});
      var surface=(Panel)Get(layout,"surface");
      var body=(Panel)Get(layout,"body");
      if((bool)Get(layout,"compact")!=compact)throw new Exception("wrong layout");
      f.ClientSize=surface.Size;
      for(int n=0;n<12;n++){
         select.Invoke(layout,new object[]{n,false});
         Application.DoEvents();Validate(f);
         if(f.ClientSize==surface.Size&&(body.VerticalScroll.Visible||body.HorizontalScroll.Visible))throw new Exception("unexpected scroll at "+dpi);
         if(dpi==96){
           using(var bmp=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(bmp,new Rectangle(0,0,bmp.Width,bmp.Height));bmp.Save("bin/"+(compact?"compact":"page")+n+".png");}
         }
      }
      f.ClientSize=new Size(430,320);Application.DoEvents();
      if(!body.VerticalScroll.Visible||!body.HorizontalScroll.Visible)throw new Exception("scroll missing");
   }
   f.Close();if(errors!=0)Environment.ExitCode=1;Console.WriteLine("Total labels/buttons "+total+" warnings="+errors);
 }
 }catch(Exception e){Console.WriteLine(e.GetBaseException().Message+" "+e.GetBaseException().StackTrace);Environment.ExitCode=1;}
 }
}
