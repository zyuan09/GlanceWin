#if GLANCE_TEST
using System;
using System.Windows.Forms;
using System.Linq;
using System.Drawing;
using A=KeyboardHook.AltAction;
using M=KeyboardHook.AltMode;

internal sealed partial class Overview {
    internal static void TestCardOrder(){
        var order=new CardOrder();
        var boxes=new[]{
            new Rectangle(320,130,110,90),new Rectangle(170,20,100,80),
            new Rectangle(10,160,120,60),new Rectangle(10,0,120,100),
            new Rectangle(170,125,100,95),new Rectangle(320,30,110,70)
        };
        foreach(int mode in new[]{Balanced,Natural}){
            order.Update(boxes,mode);
            int[] expected={3,1,5,2,4,0};
            for(int i=0;i<6;i++)
                if(order[i]!=expected[i]||order.Step(expected[i],1)!=expected[(i+1)%6]||
                   order.Step(expected[i],-1)!=expected[(i+5)%6])throw new Exception("visual order");
        }
        order.Update(new[]{boxes[1],new Rectangle(0,10,130,100)},Balanced);
        if(order[0]!=1||order.Step(0,1)!=1)throw new Exception("centered row");
        order.Update(new[]{boxes[3],boxes[1]},Natural);
        order.Update(new[]{boxes[1],boxes[3]},Natural);
        if(order[0]!=1)throw new Exception("restored slots");
        order.Update(new[]{new Rectangle(140,0,90,320),new Rectangle(0,0,90,100),
            new Rectangle(0,125,90,100)},Natural);
        if(order[0]!=1||order[1]!=0||order[2]!=2)throw new Exception("tall card bridging rows");
        order.Update(new Rectangle[0],Grid);
        order.Update(new[]{boxes[0]},Grid);
        if(order.Step(0,-1)!=0||order.Step(0,1)!=0)throw new Exception("single tile");
        Console.WriteLine("Visual order, natural rows, restored slots and wrap passed");
    }
    int[] GridOrder(){
        return Enumerable.Range(0,tiles.Count).OrderBy(i=>tiles[i].slot.Top).ThenBy(i=>tiles[i].slot.Left).ToArray();
    }
    internal void TestSwitch(Form a,Form b,Form c){
        var self=Handle;
        layoutStyle=Grid;
        SetAltMode(M.Glance);
        holdMs=150;ms=exitMs=0;
        c.Activate();b.Activate();a.Activate();HandoffTest.Pump(60);
        if(GetForegroundWindow()!=a.Handle)throw new Exception("AltTest requires the first test window to be foreground before sending Alt+Tab");
        RememberForeground(c.Handle);RememberForeground(b.Handle);RememberForeground(a.Handle);
        AltCommand(A.BeginNext);
        if(Visible||choice!=b.Handle||!holdTimer.Enabled)throw new Exception("tap");
        AltCommand(A.Next);
        if(choice!=c.Handle)throw new Exception("cycle");
        AltCommand(A.Previous);AltCommand(A.Commit);
        if(Visible||holdTimer.Enabled||GetForegroundWindow()!=b.Handle)throw new Exception("commit");
        AltCommand(A.BeginNext);AltCommand(A.Cancel);AltCommand(A.Commit);
        if(Visible||switching||GetForegroundWindow()!=b.Handle)throw new Exception("early cancel");
        HandoffTest.Pump(45);
        AltCommand(A.BeginNext);HandoffTest.Pump(220);
        if(!Visible||!selected||tiles[index].hwnd!=b.Handle||choice!=IntPtr.Zero||switchOrder.Count!=0)throw new Exception("hold");
        var visual=GridOrder();
        int start=Array.IndexOf(visual,index);
        for(int i=1;i<=tiles.Count;i++){
            AltCommand(A.Next);
            if(index!=visual[(start+i)%tiles.Count])throw new Exception("visible forward order");
        }
        AltCommand(A.Previous);
        if(index!=visual[(start+tiles.Count-1)%tiles.Count])throw new Exception("visible backward order");
        Pick(tiles.FindIndex(t=>t.hwnd==c.Handle));AltCommand(A.Commit);
        if(Visible||GetForegroundWindow()!=c.Handle)throw new Exception("hold commit");
        holdMs=0;AltCommand(A.BeginPrevious);
        if(!Visible||!selected||tiles[index].hwnd!=c.Handle)throw new Exception("instant");
        AltCommand(A.Cancel);
        if(Visible||GetForegroundWindow()!=c.Handle)throw new Exception("cancel");
        Toggle();
        if(!selected||tiles[index].hwnd!=c.Handle)throw new Exception("Win default");
        visual=GridOrder();
        var msg=new Message();start=Array.IndexOf(visual,index);
        ProcessCmdKey(ref msg,Keys.Tab);
        if(index!=visual[(start+1)%tiles.Count])throw new Exception("Win Tab");
        ProcessCmdKey(ref msg,Keys.Tab|Keys.Shift);
        if(index!=visual[start])throw new Exception("Win Shift Tab");
        ProcessCmdKey(ref msg,Keys.Home);
        if(index!=visual[0])throw new Exception("Home");
        ProcessCmdKey(ref msg,Keys.End);
        if(index!=visual[visual.Length-1])throw new Exception("End");
        for(int i=0;i<visual.Length;i++)tiles[visual[i]].match=i==0||i==2;
        if(NextMatch(visual[0],1)!=visual[2]||NextMatch(-1,-1)!=visual[2])throw new Exception("filtered order");
        foreach(var t in tiles)t.match=true;
        AltCommand(A.BeginNext);
        if(index!=visual[0])throw new Exception("already visible");
        AltCommand(A.Cancel);
    }
}
class AltTest {
    static void Expect(A result,A want){if(result!=want)throw new Exception(result+" expected "+want);}
    [STAThread]static int Main(){
        try{
            Overview.TestCardOrder();
            var s=new KeyboardHook.AltSequence();
            Expect(s.Step(9,true,true,false,false,M.SystemDefault),A.Pass);
            Expect(s.Step(9,true,true,false,true,M.Glance),A.Pass);
            Expect(s.Step(9,true,false,false,false,M.Glance),A.Pass);
            Expect(s.Step(9,true,true,true,false,M.Block),A.Consume);
            Expect(s.Step(164,false,false,false,false,M.Block),A.Pass);
            Expect(s.Step(9,false,false,false,false,M.SystemDefault),A.Consume);
            Expect(s.Step(9,true,true,false,false,M.Glance),A.BeginNext);
            Expect(s.Step(9,true,true,true,false,M.Glance),A.Previous);
            Expect(s.Step(164,false,true,false,false,M.Glance),A.Pass);
            Expect(s.Step(165,false,false,false,false,M.Glance),A.Commit);
            Expect(s.Step(9,false,false,false,false,M.Glance),A.Consume);
            Expect(s.Step(9,true,true,true,false,M.Glance),A.BeginPrevious);
            Expect(s.Step(27,true,true,false,false,M.Glance),A.Cancel);
            Expect(s.Step(27,false,true,false,false,M.Glance),A.Consume);
            Expect(s.Step(164,false,false,false,false,M.Glance),A.Pass);
            using(var a=new Form{Text="First test"})
            using(var b=new Form{Text="Second test"})
            using(var c=new Form{Text="Third test"})
            using(var o=new Overview()){
                c.Show();b.Show();a.Show();o.TestSwitch(a,b,c);
            }
            Console.WriteLine("Alt switching passed");return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
#endif
