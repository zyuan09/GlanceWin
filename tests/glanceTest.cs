using System;
using System.Reflection;
using System.Windows.Forms;
class Test {
 static int count;
 static void Check(bool ok) {if(!ok) throw new Exception("failed "+count); count++;}
 static object Field(string name) {return typeof(KeyboardHook).GetField(name,BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);}
 [STAThread] static void Main(){
 Check((int)Field("size")== (IntPtr.Size==8?40:28));
 foreach(int w in new[]{91,92}) {
 Check(!KeyboardHook.Repeat(w,true,false,false));
 Check(!KeyboardHook.Repeat(w,false,false,true));
 Check(!KeyboardHook.Repeat(w,true,true,true));
 Check(!KeyboardHook.Repeat(w,false,true,true));
 Check(!KeyboardHook.Repeat(w,true,false,true));
 Check(KeyboardHook.Repeat(w,true,false,true));
 Check(!KeyboardHook.Repeat(w,false,true,true));
 Check(KeyboardHook.Repeat(w,true,false,true));
 Check(!KeyboardHook.Repeat(w,false,false,true));
 int p=0;
 Check(!KeyboardHook.Step(ref p,w,true,false,false));
 Check(KeyboardHook.Step(ref p,w,false,false,false));
 Check(!KeyboardHook.Step(ref p,w,false,false,false));
 KeyboardHook.Step(ref p,w,true,false,false);
 KeyboardHook.Step(ref p,w,true,true,false);
 Check(KeyboardHook.Step(ref p,w,false,false,false));
 KeyboardHook.Step(ref p,w,true,false,true);
 Check(!KeyboardHook.Step(ref p,w,false,false,false));
 foreach(int k in new[]{68,76,9,69,82,16,17,18,32,37,83}) {
 KeyboardHook.Step(ref p,w,true,false,false);
 Check(!KeyboardHook.Step(ref p,k,true,false,false));
 KeyboardHook.Step(ref p,k,false,false,false);
 KeyboardHook.Step(ref p,w,true,true,false);
 Check(!KeyboardHook.Step(ref p,w,false,false,false));
 KeyboardHook.Step(ref p,w,true,false,false);
 KeyboardHook.Step(ref p,k,true,false,false);
 Check(!KeyboardHook.Step(ref p,w,false,false,true));
 }
 }
 Console.WriteLine("Checks passed "+count);
 Check(KeyboardHook.Classify(9,false)=="none");
 Check(KeyboardHook.Classify(9,true)=="physical");
 Check(KeyboardHook.Classify(68,true)=="physical");
 Check(KeyboardHook.Classify(17,false)=="modifier");
 Check(KeyboardHook.Classify(1,false)=="mouse");
 KeyboardHook.Track(9,true,true);
 Check(!((bool[])Field("physicalKeys"))[9]);
 KeyboardHook.Track(9,true,false);
 Check(((bool[])Field("physicalKeys"))[9]);
 KeyboardHook.Track(9,false,false);
 Check(!((bool[])Field("physicalKeys"))[9]);
 Console.WriteLine("Key assertions passed: "+count); }}


