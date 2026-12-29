#if GLANCE_TEST
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed partial class Overview {
    static void SetMockAppId(Form form,string id){
        WindowProperties store;
        Guid iid=typeof(WindowProperties).GUID;
        Marshal.ThrowExceptionForHR(SHGetPropertyStoreForWindow(form.Handle,ref iid,out store));
        var value=new AppValue();
        try{
            if(id!=null){value.type=31;value.text=Marshal.StringToCoTaskMemUni(id);}
            var key=AppIdKey;store.SetValue(ref key,ref value);
        }finally{PropVariantClear(ref value);Marshal.ReleaseComObject(store);}
    }
    internal void CheckHostedGroups(){
        var forms=new List<Form>();
        try{
            for(int i=0;i<7;i++){
                var f=new Form{Text="Hosted window"};forms.Add(f);
                if(i<6)SetMockAppId(f,i==4?"Glance.Test.Other":"Glance.Test.Editor");
                uint pid;GetWindowThreadProcessId(f.Handle,out pid);
                tiles.Add(new Tile{hwnd=f.Handle,pid=pid,rank=i,
                    policy=i==5?Rule.Separate:0,
                    path=i==1?null:@"C:\Windows\System32\ApplicationFrameHost.exe"});
            }
            groupCount=4;groupStyle=2;
            var sizes=tiles.Select(t=>new Size(500,350)).ToArray();
            var centers=new PointF[tiles.Count];
            VerifyView(GroupLayout(ref sizes,ref centers)&&tiles.Count==4,"group hosted windows by AppUserModelID");
            var head=tiles.Single(t=>t.group!=null);
            VerifyView(head.group.Count==4&&head.group.All(t=>t.rank<4),"hosted apps, unknown identities and rules remain isolated");
            expanded=head.GroupKey;
            VerifyView(allTiles.Count(InExpandedGroup)==4,"expansion uses the same app identity");
            VerifyView(GroupIdentity(head.hwnd,head.pid,"normal.exe")=="normal.exe","preserve normal path grouping");
        }finally{
            foreach(var f in forms){SetMockAppId(f,null);f.Dispose();}
            expanded=null;tiles.Clear();allTiles.Clear();end=0;
        }
    }
    internal void CheckGridRendering(List<Form> forms){
        Bounds=new Rectangle(0,0,1024,768);pad=10;groupStyle=2;
        var members=forms.Take(5).Select(f=>new Tile{hwnd=f.Handle,source=f.Size}).ToList();
        var head=members[0];head.group=members;
        var box=new Rectangle(40,40,640,480);
        head.content=box;
        try{
            // Simulate an unavailable cover with three real DWM sources behind it.
            head.hwnd=IntPtr.Zero;PositionTile(head);PresentPreview(head,box,255);
            VerifyView(head.fallback&&members.Skip(1).Take(3).All(t=>t.submitted&&t.visualAlpha==255),
                "missing grid cover must not suppress other thumbnails");
            VerifyView(members[4].thumb==IntPtr.Zero,"grid registers at most four thumbnails");
            for(int i=1;i<4;i++)VerifyView(GroupPart(box,i,5).Contains(members[i].sentBox),"grid quadrant "+i);
            var second=members[1];
            VerifyView(DwmUnregisterThumbnail(second.thumb)==0,"invalidate a single thumbnail");
            PresentPreview(head,Rectangle.Inflate(box,8,8),220);
            VerifyView(second.thumb==IntPtr.Zero&&second.fallback&&members[2].sentAlpha==220,
                "failed update falls back in that cell only");
            ReleasePreview(head);
            VerifyView(members.All(t=>t.thumb==IntPtr.Zero),"scroll out releases grid even without a cover");
            PositionTile(head);EntryFrame(head,1);
            VerifyView(members[2].submitted&&members[3].submitted,"grid visible again after scroll");
            VerifyView(Marshal.SizeOf(typeof(Props))==45&&Marshal.OffsetOf(typeof(Props),"visible").ToInt32()==37&&
                Marshal.OffsetOf(typeof(Props),"client").ToInt32()==41,"DWM_THUMBNAIL_PROPERTIES layout");
        }finally{foreach(var t in members)t.Release();}
    }
}
#endif
