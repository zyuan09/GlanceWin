using System;
using System.Collections.Generic;

using System.Threading;
using System.Windows.Automation;

internal sealed partial class Overview {
    enum TrayRegion { Pinned, Temporary, Overflow, Modern }
    sealed class TrayRoot {
        public IntPtr Handle;
        public TrayRegion Region;
        public TrayRoot(IntPtr handle,TrayRegion region){Handle=handle;Region=region;}
    }
    // Cache only the shell hierarchy. Icon indices, positions and names can change independently.
    sealed class TrayLayout {
        public IntPtr Bar,Area,Overflow,Modern;
        public uint Pid;
        public int Created;
        public readonly List<TrayRoot> Roots=new List<TrayRoot>();
        public bool Valid(IntPtr bar,uint pid,IntPtr overflow,IntPtr modern){
            return bar==Bar&&pid==Pid&&Overflow==overflow&&Modern==modern&&
                unchecked((uint)(Environment.TickCount-Created))<3000&&
                (Area==IntPtr.Zero||IsWindow(Area))&&Roots.TrueForAll(r=>IsWindow(r.Handle));
        }
        public void Add(IntPtr h,TrayRegion region){
            if(h!=IntPtr.Zero&&!Roots.Exists(r=>r.Handle==h))Roots.Add(new TrayRoot(h,region));
        }
        public void AddToolbars(IntPtr parent,TrayRegion region){
            if(parent==IntPtr.Zero)return;
            IntPtr h=IntPtr.Zero;
            while((h=FindWindowEx(parent,h,"ToolbarWindow32",null))!=IntPtr.Zero)Add(h,region);
        }
    }
    static volatile TrayLayout trayLayout;
    static TrayLayout LocateTray(){
        var bar=FindWindow("Shell_TrayWnd",null);
        uint pid;
        if(bar==IntPtr.Zero||GetWindowThreadProcessId(bar,out pid)==0)return null;
        var overflow=FindWindow("NotifyIconOverflowWindow",null);
        var modern=FindWindow("TopLevelWindowForOverflowXamlIsland",null);
        var cached=trayLayout;
        if(cached!=null&&cached.Valid(bar,pid,overflow,modern))return cached;
        var layout=new TrayLayout{Bar=bar,Pid=pid,Overflow=overflow,Modern=modern,Created=Environment.TickCount};
        var area=layout.Area=FindWindowEx(bar,IntPtr.Zero,"TrayNotifyWnd",null);
        if(area!=IntPtr.Zero){
            layout.AddToolbars(FindWindowEx(area,IntPtr.Zero,"SysPager",null),TrayRegion.Pinned);
            layout.AddToolbars(area,TrayRegion.Temporary);
            if(layout.Roots.Count==0)layout.Add(area,TrayRegion.Modern);
        }else layout.Add(bar,TrayRegion.Modern);
        int before=layout.Roots.Count;
        layout.AddToolbars(overflow,TrayRegion.Overflow);
        if(before==layout.Roots.Count)layout.Add(overflow,TrayRegion.Overflow);
        layout.Add(modern,TrayRegion.Modern);
        return trayLayout=layout;
    }
    sealed class TrayMatch {
        public TrayRoot Root;
        public AutomationElement Icon;
        public int Index;
    }
    static TrayMatch MatchTray(TrayLayout layout,DockApp app,CancellationToken cancel){
        TrayMatch result=null;
        var request=new CacheRequest();
        request.Add(AutomationElement.NameProperty);
        using(request.Activate()){
            foreach(var root in layout.Roots){
                if(cancel.IsCancellationRequested)return null;
                var condition=root.Handle==layout.Bar?
                    new PropertyCondition(AutomationElement.ClassNameProperty,"SystemTray.NotifyIconView"):
                    new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button);
                var buttons=AutomationElement.FromHandle(root.Handle).FindAll(TreeScope.Descendants,condition);
                for(int i=0;i<buttons.Count;i++){
                    var button=buttons[i];
                    if(!TrayName(app,button.Cached.Name))continue;
                    if(result!=null)return null;
                    result=new TrayMatch{Root=root,Icon=button,Index=i};
                }
            }
        }
        return result;
    }
}
