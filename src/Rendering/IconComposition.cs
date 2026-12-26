using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal sealed partial class Overview {
    sealed partial class CompositionLayer {
        [StructLayout(LayoutKind.Sequential)]
        struct Matrix32 {
            public float xx,xy,yx,yy,x,y;
            public Matrix32(float scale,float left,float top){xx=yy=scale;xy=yx=0;x=left;y=top;}
        }
        [StructLayout(LayoutKind.Sequential)]
        struct ClipBox {public float left,top,right,bottom;}

        // A small cloaked source per 16 sprites. A shared surface stays resident
        // across animation frames; moving a visual never rewrites the atlas.
        public sealed class IconTree:IDisposable {
            const int Edge=128,Side=4,Capacity=Side*Side;
            [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr dc);
            [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
            [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
            [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
            [DllImport("user32.dll",EntryPoint="UpdateLayeredWindow")]
            static extern bool Upload(IntPtr hwnd,IntPtr dst,ref Point pos,ref Size size,IntPtr dc,ref Point origin,uint key,ref uint blend,uint flags);
            sealed class Page:IDisposable {
                internal IntPtr hwnd,surface;
                internal Bitmap image=new Bitmap(Side*Edge,Side*Edge,PixelFormat.Format32bppPArgb);
                internal bool dirty;
                internal void Put(Bitmap sprite,int slot){
                    using(var g=Graphics.FromImage(image))g.DrawImageUnscaled(sprite,slot%Side*Edge,slot/Side*Edge);
                    dirty=true;
                }
                internal void Flush(Device device){
                    if(!dirty)return;
                    if(hwnd==IntPtr.Zero){
                        hwnd=CreateWindowEx(0x080800A0,"Static","",unchecked((int)0x80000000),0,0,image.Width,image.Height,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
                        if(hwnd==IntPtr.Zero)throw new COMException("Icon surface window");
                        int cloak=1;
                        Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(hwnd,13,ref cloak,4));
                    }
                    IntPtr bitmap=image.GetHbitmap(Color.FromArgb(0)),dc=CreateCompatibleDC(IntPtr.Zero);
                    var old=SelectObject(dc,bitmap);
                    try{
                        var pos=Point.Empty;var src=Point.Empty;var size=image.Size;uint blend=0x01ff0000;
                        if(!Upload(hwnd,IntPtr.Zero,ref pos,ref size,dc,ref src,0,ref blend,2))throw new COMException("Icon upload");
                    }finally{SelectObject(dc,old);DeleteDC(dc);DeleteObject(bitmap);}
                    if(surface==IntPtr.Zero){
                        ShowWindow(hwnd,4);
                        device.CreateSurfaceFromHwnd(hwnd,out surface);
                    }
                    dirty=false;
                }
                public void Dispose(){
                    if(surface!=IntPtr.Zero)Marshal.Release(surface);
                    if(hwnd!=IntPtr.Zero)DestroyWindow(hwnd);
                    image.Dispose();
                }
            }
            sealed class Node:IDisposable {
                internal Visual outer,clip,source;
                internal Effect opacity;
                internal int index=-1,alpha=-1;
                internal Rectangle bounds;
                internal void Build(Device device,Visual root){
                    device.CreateVisual(out outer);device.CreateVisual(out clip);device.CreateVisual(out source);
                    device.CreateEffectGroup(out opacity);
                    var rect=new ClipBox{right=Edge,bottom=Edge};
                    clip.SetClip(ref rect);clip.Add(source,1,IntPtr.Zero);
                    outer.Add(clip,1,IntPtr.Zero);outer.SetEffect(opacity);root.Add(outer,1,IntPtr.Zero);
                }
                internal bool Apply(int id,IntPtr texture,Rectangle box,int a){
                    bool changed=false;
                    if(index!=id){
                        int slot=id%Capacity;
                        var shift=new Matrix32(1,-(slot%Side)*Edge,-(slot/Side)*Edge);
                        source.SetContent(texture);source.SetMatrix(ref shift);index=id;changed=true;
                    }
                    if(bounds!=box){
                        var matrix=new Matrix32(box.Width/(float)Edge,box.Left,box.Top);
                        outer.SetMatrix(ref matrix);bounds=box;changed=true;
                    }
                    return Fade(a)||changed;
                }
                internal bool Fade(int a){
                    if(a==alpha)return false;
                    opacity.SetOpacity(a/255f);alpha=a;return true;
                }
                public void Dispose(){
                    if(source!=null)Marshal.ReleaseComObject(source);
                    if(clip!=null)Marshal.ReleaseComObject(clip);
                    if(outer!=null)Marshal.ReleaseComObject(outer);
                    if(opacity!=null)Marshal.ReleaseComObject(opacity);
                }
            }
            readonly CompositionLayer tree=new CompositionLayer();
            readonly Dictionary<Bitmap,int> slots=new Dictionary<Bitmap,int>();
            readonly List<Page> pages=new List<Page>();
            readonly List<Node> nodes=new List<Node>();
            int active;
            public void Initialize(IntPtr host){
                var id=typeof(Device).GUID;
                Marshal.ThrowExceptionForHR(DCompositionCreateDevice(IntPtr.Zero,ref id,out tree.device));
                tree.device.CreateTargetForHwnd(host,1,out tree.target);
                tree.device.CreateVisual(out tree.visual);tree.target.SetRoot(tree.visual);
            }
            public void Render(List<Stamp> items,bool reopening){
                if((reopening||active==0)&&items.Count>0){
                    int valid;tree.device.CheckDeviceState(out valid);
                    if(valid==0)throw new COMException("Icon device lost");
                }
                foreach(var item in items){
                    if(slots.ContainsKey(item.sprite))continue;
                    int id=slots.Count;
                    if(id>=128)throw new COMException("Icon atlas capacity");
                    if(id%Capacity==0)pages.Add(new Page());
                    pages[id/Capacity].Put(item.sprite,id%Capacity);
                    slots.Add(item.sprite,id);
                }
                foreach(var p in pages)p.Flush(tree.device);
                bool changed=false;
                for(int i=0;i<items.Count;i++){
                    if(i==nodes.Count){
                        var node=new Node();nodes.Add(node);node.Build(tree.device,tree.visual);
                    }
                    var s=items[i];int id=slots[s.sprite];
                    changed|=nodes[i].Apply(id,pages[id/Capacity].surface,IconLayer.Outer(s.box),s.alpha);
                }
                for(int i=items.Count;i<active;i++)changed|=nodes[i].Fade(0);
                active=items.Count;
                if(changed)tree.device.Commit();
            }
            public void Dispose(){
                foreach(var n in nodes)n.Dispose();
                tree.Dispose();
                foreach(var p in pages)p.Dispose();
            }
        }
    }
}
