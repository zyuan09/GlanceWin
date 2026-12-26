#if GLANCE_TEST
using System;
using System.Windows.Forms;
using A=KeyboardHook.AltAction;
using M=KeyboardHook.AltMode;

internal sealed partial class Overview {
    internal void TestSwitch(Form a,Form b,Form c){
        var self=Handle;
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
        if(!Visible||!selected||tiles[index].hwnd!=a.Handle)throw new Exception("hold");
        AltCommand(A.Next);AltCommand(A.Commit);
        if(Visible||GetForegroundWindow()!=c.Handle)throw new Exception("hold commit");
        holdMs=0;AltCommand(A.BeginPrevious);
        if(!Visible||!selected)throw new Exception("instant");
        AltCommand(A.Cancel);
        if(Visible||GetForegroundWindow()!=c.Handle)throw new Exception("cancel");
        Toggle();
        if(selected||scrollY!=0)throw new Exception("Win default");
        CancelOverview();
    }
}
class AltTest {
    static void Expect(A result,A want){if(result!=want)throw new Exception(result+" expected "+want);}
    [STAThread]static int Main(){
        try{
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
