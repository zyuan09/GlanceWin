using System;
using System.Drawing;
using System.Runtime.InteropServices;

internal sealed partial class Overview {
    // Use the legacy DirectComposition device ABI. Unused slots preserve SDK order.
    sealed partial class CompositionLayer:IDisposable {
        [ComImport,Guid("C37EA93A-E7AA-450D-B16F-9746CB0407F3"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Device{
            void Commit();void Wait();void Stats();
            void CreateTargetForHwnd(IntPtr window,int top,out Target target);
            void CreateVisual(out Visual visual);
            void Surface();void VirtualSurface();void FromHandle();
            void CreateSurfaceFromHwnd(IntPtr window,out IntPtr content);
            void Translate();void Scale();void Rotate();void Skew();void Matrix();void Group();
            void Translate3();void Scale3();void Rotate3();void Matrix3();void Group3();
            void CreateEffectGroup(out Effect effect);
            void Clip();void Animation();void CheckDeviceState(out int valid);
        }
        [ComImport,Guid("eacdd04c-117e-4e17-88f4-d1b12b0e3d89"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Target{void SetRoot(Visual visual);}
        [ComImport,Guid("4d93059d-097b-4651-9a60-f0f25116e2f3"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Visual{
            void X1();void X2();void Y1();void Y2();void Transform1();void SetMatrix(ref Matrix32 matrix);void Parent();
            void SetEffect(Effect effect);
            void Interpolation();void Border();void Clip1();void SetClip(ref ClipBox clip);
            void SetContent(IntPtr content);
            void Add(Visual child,int above,IntPtr reference);
        }
        [ComImport,Guid("A7929A74-E6B2-4bd6-8B95-4040119CA34D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Effect{void AnimateOpacity();void SetOpacity(float value);}
        [DllImport("dcomp.dll")]static extern int DCompositionCreateDevice(IntPtr dxgi,ref Guid iid,out Device result);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateWindowEx(int style,string cls,string name,int flags,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
        [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr window,int command);
        [DllImport("user32.dll")]static extern bool DestroyWindow(IntPtr window);
        [DllImport("user32.dll")]static extern bool UpdateLayeredWindow(IntPtr h,IntPtr screen,ref Point dst,ref Size size,IntPtr source,ref Point src,uint key,IntPtr blend,uint flags);
        [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int value,int length);
        Device device;Target target;Visual visual;Effect effect;
        IntPtr window,content;
        int alpha=-1;
        public static CompositionLayer Create(IntPtr host,Surface wall,Rectangle bounds,int opacity){
            var layer=new CompositionLayer();
            try{
                layer.Initialize(host,wall,bounds,opacity);
                return layer;
            }catch(Exception e){
#if GLANCE_TEST
                Console.WriteLine("DComp fallback "+e.Message);
#endif
                System.Diagnostics.Trace.TraceWarning(e.Message);
                layer.Dispose();return null;
            }
        }
        void Initialize(IntPtr host,Surface wall,Rectangle bounds,int opacity){
            Guid id=typeof(Device).GUID;
            Marshal.ThrowExceptionForHR(DCompositionCreateDevice(IntPtr.Zero,ref id,out device));
            // A cloaked, non-activating layered window supplies an opaque bitmap once.
            window=CreateWindowEx(0x080800A0,"Static","",unchecked((int)0x80000000),bounds.X,bounds.Y,bounds.Width,bounds.Height,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
            if(window==IntPtr.Zero)throw new COMException("No composition source");
            int cloak=1;
            Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(window,13,ref cloak,4));
            var dst=bounds.Location;var src=Point.Empty;var size=bounds.Size;
            if(!UpdateLayeredWindow(window,IntPtr.Zero,ref dst,ref size,wall.DeviceContext,ref src,0,IntPtr.Zero,4))
                throw new COMException("Cannot upload wallpaper");
            ShowWindow(window,4);
            device.CreateTargetForHwnd(host,0,out target);
            device.CreateVisual(out visual);
            device.CreateSurfaceFromHwnd(window,out content);
            device.CreateEffectGroup(out effect);
            visual.SetContent(content);visual.SetEffect(effect);target.SetRoot(visual);
            SetAlpha(opacity);
        }
        public void SetAlpha(int value){
            if(alpha==value)return;
            if(alpha<0||value==0||value==255){
                int valid;device.CheckDeviceState(out valid);
                if(valid==0)throw new COMException("Display device changed");
            }
            effect.SetOpacity(value/255f);device.Commit();alpha=value;
        }
        public void Dispose(){
            if(target!=null)Marshal.ReleaseComObject(target);
            if(visual!=null)Marshal.ReleaseComObject(visual);
            if(effect!=null)Marshal.ReleaseComObject(effect);
            if(content!=IntPtr.Zero)Marshal.Release(content);
            if(device!=null)Marshal.ReleaseComObject(device);
            if(window!=IntPtr.Zero)DestroyWindow(window);
            window=content=IntPtr.Zero;target=null;visual=null;effect=null;device=null;
        }
    }
}
