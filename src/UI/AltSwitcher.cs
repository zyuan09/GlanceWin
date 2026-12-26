using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ActionKey=KeyboardHook.AltAction;
using ModeKey=KeyboardHook.AltMode;

internal sealed partial class Overview {
    delegate void ForegroundEvent(IntPtr hook,uint kind,IntPtr window,int obj,int child,uint thread,uint time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min,uint max,IntPtr module,
        ForegroundEvent callback,uint pid,uint thread,uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    ForegroundEvent foregroundEvent;
    IntPtr foregroundHook;
    readonly List<IntPtr> recent=new List<IntPtr>();
    readonly List<IntPtr> switchOrder=new List<IntPtr>();
    readonly Timer holdTimer=new Timer();
    int holdMs;
    bool switching;
    IntPtr fromWindow,choice;

    void RememberForeground(IntPtr h){
        if(h==IntPtr.Zero||h==Handle)return;
        recent.Remove(h);recent.Insert(0,h);
        if(recent.Count>128)recent.RemoveAt(128);
    }
    void SetAltMode(ModeKey mode){
        StopSwitch();
        KeyboardHook.Mode=mode;
        bool track=mode==ModeKey.Glance||nativeRules;
        if(mode!=ModeKey.Glance)recent.Clear();
        if(track&&foregroundHook==IntPtr.Zero){
            foregroundEvent=delegate(IntPtr hook,uint kind,IntPtr h,int obj,int child,uint thread,uint time){
                if(!Disposing&&!IsDisposed&&hook==foregroundHook){
                    UpdateBypass(h);
                    if(KeyboardHook.Mode==ModeKey.Glance)RememberForeground(h);
                }
            };
            foregroundHook=SetWinEventHook(3,3,IntPtr.Zero,foregroundEvent,0,0,0);
            if(mode==ModeKey.Glance)RememberForeground(GetForegroundWindow());
        }else if(!track){
            if(foregroundHook!=IntPtr.Zero)UnhookWinEvent(foregroundHook);
            foregroundHook=IntPtr.Zero;recent.Clear();
        }
        UpdateBypass(track?GetForegroundWindow():IntPtr.Zero);
    }
    void StopSwitch(){
        switching=false;holdTimer.Stop();switchOrder.Clear();choice=IntPtr.Zero;
    }
    void BuildOrder(List<Tile> windows,IntPtr current){
        // Keep the activation order independent of spatial sorting and layout memory.
        switchOrder.Clear();
        var remaining=new HashSet<IntPtr>();
        foreach(var t in windows)remaining.Add(t.hwnd);
        if(!remaining.Contains(current))current=GetAncestor(current,3);
        choice=remaining.Remove(current)?current:IntPtr.Zero;
        if(choice!=IntPtr.Zero)switchOrder.Add(choice);
        foreach(var h in recent)if(remaining.Remove(h))switchOrder.Add(h);
        foreach(var t in windows)if(remaining.Remove(t.hwnd))switchOrder.Add(t.hwnd);
    }
    void ShowSwitch(){
        holdTimer.Stop();
        if(!switching||Visible)return;
        if(GetForegroundWindow()!=fromWindow){StopSwitch();return;}
        Toggle();
    }
    void AltCommand(ActionKey action){
        if(KeyboardHook.Mode!=ModeKey.Glance)return;
        if(action==ActionKey.Commit||action==ActionKey.Cancel){
            if(!switching)return;
            bool cancel=action==ActionKey.Cancel;
            var target=Visible&&selected&&index<tiles.Count?tiles[index].hwnd:choice;
            StopSwitch();
            if(Visible){
                if(cancel||!IsWindowVisible(target))CancelOverview();
                else ReturnTo(target);
            }else if(!cancel&&GetForegroundWindow()==fromWindow&&IsWindowVisible(target)){
                if(IsIconic(target))ShowWindowAsync(target,9);
                SetForegroundWindow(target);
            }
            return;
        }
        bool begin=action==ActionKey.BeginNext||action==ActionKey.BeginPrevious;
        if(begin){
            StopSwitch();delayTimer.Stop();
            if(DockClicking)return;
            if(exiting)Dismiss(destination);
            if(entering)reverse=false;
            fromWindow=Visible?previous:GetForegroundWindow();
            if(Visible){
                searchBox.Clear();searchBox.Visible=false;browsingAll=true;
                if(allTiles.Count>0){expanded=null;RebuildView();}
                BuildOrder(tiles,fromWindow);
            }
            else{
                var windows=new List<Tile>();
                CollectInto(windows);BuildOrder(windows,fromWindow);
            }
            if(switchOrder.Count==0)return;
            switching=true;
        }
        if(!switching)return;
        int step=action==ActionKey.Previous||action==ActionKey.BeginPrevious?-1:1;
        int count=switchOrder.Count,pos=switchOrder.IndexOf(choice);
        if(pos<0&&step<0)pos=0;
        for(int i=0;i<count;i++){
            pos=(pos+step+count)%count;
            var next=switchOrder[pos];
            if(!IsWindowVisible(next))continue;
            int n=Visible?tiles.FindIndex(t=>t.hwnd==next):-1;
            if(Visible&&n<0)continue;
            choice=next;
            if(Visible)Pick(n);
            else if(holdMs==0)ShowSwitch();
            else if(begin){holdTimer.Interval=holdMs;holdTimer.Start();}
            return;
        }
        StopSwitch();
    }
}
