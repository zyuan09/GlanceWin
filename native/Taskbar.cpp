// SPDX-License-Identifier: GPL-3.0-only
// Runs in Glance. Coordinates are relative to the parent, including during auto-hide.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>

namespace {
constexpr int NoStart=2, NoDesktop=4;
constexpr int Failed=8, Retracted=32;
HWND bar;
HWND child(HWND p,const wchar_t* name){return p?FindWindowExW(p,nullptr,name,nullptr):nullptr;}
RECT bounds(HWND w){
    RECT r{};
    if(w&&GetWindowRect(w,&r))MapWindowPoints(nullptr,GetParent(w),(POINT*)&r,2);
    return r;
}
bool moveWindow(HWND w,RECT r){
    return SetWindowPos(w,nullptr,r.left,r.top,r.right-r.left,r.bottom-r.top,
        SWP_NOZORDER|SWP_NOACTIVATE|SWP_NOOWNERZORDER)!=0;
}
struct Slot{
    HWND w;
    RECT before,after;
    bool moved;
    void restore(){
        if(moved&&w&&GetParent(w)==bar){
            RECT now=bounds(w);
            if(EqualRect(&now,&after))moveWindow(w,before);
        }
        moved=false;
    }
    RECT original(HWND h){
        RECT r=bounds(h);
        if(h==w&&moved&&EqualRect(&r,&after))return before;
        moved=false;w=h;
        return r;
    }
    bool apply(RECT base,RECT dest){
        if(!w)return true;
        RECT now=bounds(w);
        if(EqualRect(&base,&dest)){restore();return true;}
        if(!EqualRect(&now,&dest)&&!moveWindow(w,dest))return false;
        before=base;after=dest;moved=true;
        now=bounds(w);
        return EqualRect(&now,&dest)!=0;
    }
};
Slot band,tray,buttons[6];
struct Button{
    HWND h;
    bool hidden;
    bool set(HWND w,bool hide){
        if(h!=w){hidden=false;h=w;}
        if(!w)return !hide;
        bool visible=(GetWindowLongPtrW(w,GWL_STYLE)&WS_VISIBLE)!=0;
        if(hide&&visible){
            if(!SetWindowPos(w,nullptr,0,0,0,0,SWP_NOMOVE|SWP_NOSIZE|SWP_NOACTIVATE|SWP_NOZORDER|SWP_HIDEWINDOW))return false;
            hidden=true;
        }else if(!hide&&hidden){
            if(!SetWindowPos(w,nullptr,0,0,0,0,SWP_NOMOVE|SWP_NOSIZE|SWP_NOACTIVATE|SWP_NOZORDER|SWP_SHOWWINDOW))return false;
            hidden=false;
        }
        return true;
    }
};
Button start,corner;
void restore(){
    if(bar&&bar==FindWindowW(L"Shell_TrayWnd",nullptr)){
        tray.restore();band.restore();
        for(auto& b:buttons)b.restore();
        start.set(child(bar,L"Start"),false);
        corner.set(child(child(bar,L"TrayNotifyWnd"),L"TrayShowDesktopButtonWClass"),false);
    }
    bar=nullptr;band={};tray={};start={};corner={};
    for(auto& b:buttons)b={};
}
int length(RECT r,bool v){return v?r.bottom-r.top:r.right-r.left;}
void shift(RECT& r,int d,bool v){OffsetRect(&r,v?0:d,v?d:0);}
}
extern "C" __declspec(dllexport) int LayoutButtons(int flags){
    flags&=NoStart|NoDesktop;
    HWND h=FindWindowW(L"Shell_TrayWnd",nullptr);
    if(!flags||bar!=h)restore();
    if(!flags)return 0;
    if(!h||IsHungAppWindow(h))return Failed;
    bar=h;
    RECT r{},client{};GetWindowRect(bar,&r);GetClientRect(bar,&client);
    HWND a=child(bar,L"Start"),t=child(bar,L"TrayNotifyWnd"),b=child(bar,L"ReBarWindow32");
    HWND c=child(t,L"TrayShowDesktopButtonWClass");
    if(!b||!t)return Failed;
    bool vertical=client.bottom>client.right;
    int status=0;
    MONITORINFO info{sizeof(info)};
    if(!GetMonitorInfoW(MonitorFromWindow(bar,MONITOR_DEFAULTTOPRIMARY),&info))return Failed;
    auto s=info.rcMonitor;
    bool left=r.left+r.right<s.left+s.right;
    bool retracted=vertical&&(left?r.left<s.left-3:r.right>s.right+3);
    if(retracted)status|=Retracted;
    bool ok=start.set(a,flags&NoStart);
    ok&=corner.set(c,flags&NoDesktop);
    RECT ra=bounds(a),rt=tray.original(t),rb=band.original(b);
    RECT dt=rt,db=rb;
    if(retracted)return status|(ok?0:Failed);
    int gap=(flags&NoStart)&&a?length(ra,vertical):0;
    // The native task band overlaps the Start button by a small border.
    if((vertical?rb.top:rb.left)<gap-5)gap=0;
    int endGap=0;
    if((flags&NoDesktop)&&c){
        auto rc=bounds(c);
        if(length(rc,vertical)>0&&length(rc,vertical)<64)
            endGap=length(rc,vertical);
    }
    if(vertical){db.top-=gap;db.bottom+=endGap;}else{db.left-=gap;db.right+=endGap;}
    shift(dt,endGap,vertical);
    constexpr const wchar_t* controls[]={L"TrayButton",L"TrayDummySearchControl",L"SearchPane",L"CortanaButton",L"TaskViewButton",L"TraySearchControl"};
    int i=0;
    for(auto name:controls){
        HWND w=child(bar,name);
        Slot& slot=buttons[i++];
        auto orig=slot.original(w),dest=orig;
        if(gap&&w&&IsWindowVisible(w)&&length(orig,vertical)>0){

            if((vertical?orig.top:orig.left)>=gap-5&&(vertical?orig.bottom:orig.right)<=
                (vertical?rb.top:rb.left)+5)shift(dest,-gap,vertical);
        }
        ok&=slot.apply(orig,dest);
    }

    ok&=tray.apply(rt,dt);
    ok&=band.apply(rb,db);

    return status|(ok?0:Failed);
}