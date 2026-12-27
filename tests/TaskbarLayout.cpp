// Synthetic windows only. Never select the live taskbar from this test.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdio.h>
static HWND fake;
#define FindWindowW(a,b) fake
#include "../native/Taskbar.cpp"
#undef FindWindowW
static HWND box(HWND parent,const wchar_t* name,int x,int y,int w,int h){
    WNDCLASSW wc{};
    wc.hInstance=GetModuleHandleW(nullptr);
    wc.lpfnWndProc=DefWindowProcW;wc.lpszClassName=name;
    RegisterClassW(&wc);
    return CreateWindowExW(0,name,L"",parent?WS_CHILD|WS_VISIBLE:WS_POPUP,x,y,w,h,parent,nullptr,wc.hInstance,nullptr);
}
int main(){
    for(int v=0;v<2;v++){
        fake=box(nullptr,L"Glance_Test_Bar",0,0,v?93:900,v?900:93);
        auto part=[&](HWND p,const wchar_t* cls,int x,int n){
            return box(p,cls,v?0:x,v?x:0,v?93:n,v?n:93);
        };
        HWND a=part(fake,L"Start",0,60),b=part(fake,L"ReBarWindow32",58,642);
        HWND t=part(fake,L"TrayNotifyWnd",700,200),c=part(t,L"TrayShowDesktopButtonWClass",192,8);
        if(!a||!b||!c||!t)return 1;
        int cases[]={2,4,6,6,4,2,0};
        for(int mask:cases){
            if(LayoutButtons(mask)!=0)return 2;
            RECT outer{};GetWindowRect(fake,&outer);
            if(outer.right-outer.left!=(v?93:900)||outer.bottom-outer.top!=(v?900:93))return 6;
            auto r=bounds(b);
            int begin=v?r.top:r.left,end=v?r.bottom:r.right;
            if(begin!=((mask&2)?-2:58)||end!=((mask&4)?708:700))return 3;
            if(bool(GetWindowLongW(a,GWL_STYLE)&WS_VISIBLE)==bool(mask&2))return 4;
            if(bool(GetWindowLongW(c,GWL_STYLE)&WS_VISIBLE)==bool(mask&4))return 5;
        }
        DestroyWindow(fake);
    }
    puts("Taskbar layout and restore passed");
}