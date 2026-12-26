using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class Overview {
    // Keep the backdrop in a native device bitmap. No desktop capture or disk copy.
    sealed class Surface : IDisposable {
        [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr w);
        [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr w,IntPtr dc);
        [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleBitmap(IntPtr dc,int w,int h);
        [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")]static extern bool BitBlt(IntPtr dest,int x,int y,int w,int h,IntPtr src,int u,int v,int rop);
        [DllImport("msimg32.dll")]static extern bool AlphaBlend(IntPtr dest,int x,int y,int w,int h,IntPtr src,int u,int v,int sw,int sh,uint blend);
        [DllImport("gdi32.dll")]static extern int SetStretchBltMode(IntPtr h,int mode);
        [DllImport("gdi32.dll")]static extern bool StretchBlt(IntPtr dst,int x,int y,int w,int h,IntPtr src,int sx,int sy,int sw,int sh,int op);
        public Bitmap glass; public string key;
        // Bake the tint at blur resolution, then blend the original wallpaper once.
        // (1-d)*((1-f)*original+f*blur)+d*tint
        public bool Composite(Graphics g,Size size,int frost,int shade){
            if(glass==null||frost==0)return false;
            int sharp=(int)Math.Round(255*(1-frost*.01)*(1-shade*.01));
            float tint=(float)(shade*.01/(1-(1-frost*.01)*(1-shade*.01)));
            using(var small=new Bitmap(glass.Width,glass.Height,System.Drawing.Imaging.PixelFormat.Format32bppRgb)){
                using(var stage=Graphics.FromImage(small))
                using(var attr=new System.Drawing.Imaging.ImageAttributes()){
                    var c=new System.Drawing.Imaging.ColorMatrix();
                    c.Matrix00=c.Matrix11=c.Matrix22=1-tint;
                    c.Matrix40=tint*18/255;c.Matrix41=tint*24/255;c.Matrix42=tint*34/255;
                    attr.SetColorMatrix(c);
                    stage.DrawImage(glass,new Rectangle(Point.Empty,glass.Size),0,0,glass.Width,glass.Height,GraphicsUnit.Pixel,attr);
                }
                var b=small.GetHbitmap();
                try{
                    var dst=g.GetHdc();
                    try{
                        IntPtr source=CreateCompatibleDC(dst);
                        if(source==IntPtr.Zero)return false;
                        IntPtr save=SelectObject(source,b);
                        int mode=SetStretchBltMode(dst,4);
                        try{
                            if(!StretchBlt(dst,0,0,size.Width,size.Height,source,0,0,small.Width,small.Height,0x00CC0020))return false;
                            return sharp==0||AlphaBlend(dst,0,0,size.Width,size.Height,dc,0,0,size.Width,size.Height,(uint)(sharp<<16));
                        }finally{SetStretchBltMode(dst,mode);SelectObject(source,save);DeleteDC(source);}
                    }finally{g.ReleaseHdc(dst);}
                }finally{DeleteObject(b);}
            }
        }

        public void PrepareGlass(Size size){
            // Sample only the wallpaper held in this offscreen bitmap.
            int w=(size.Width+5)/6,h=(size.Height+5)/6;
            var format=System.Drawing.Imaging.PixelFormat.Format32bppRgb;
            var image=new Bitmap(w,h,format);
            try{
                using(var g=Graphics.FromImage(image)){
                    IntPtr target=g.GetHdc();
                    try{
                        SetStretchBltMode(target,4);
                        if(!StretchBlt(target,0,0,w,h,dc,0,0,size.Width,size.Height,0x00CC0020))return;
                    }finally{g.ReleaseHdc(target);}
                }
                var bits=image.LockBits(new Rectangle(0,0,w,h),System.Drawing.Imaging.ImageLockMode.ReadWrite,format);
                try{
                    int[] a=new int[w*h],b=new int[a.Length];
                    Marshal.Copy(bits.Scan0,a,0,a.Length);
                    int radius=Math.Max(3,Math.Min(10,Math.Min(w,h)/36));
                    int span=radius*2+1;
                    var quotients=new byte[span*255+1];
                    for(int j=0;j<quotients.Length;j++)quotients[j]=(byte)(j/span);
                    for(int i=0;i<3;i++){
                        Blur(a,b,w,h,1,w,radius,quotients);
                        Blur(b,a,h,w,w,1,radius,quotients);
                    }
                    Marshal.Copy(a,0,bits.Scan0,a.Length);
                }finally{image.UnlockBits(bits);}
                glass=image;image=null;
            }finally{if(image!=null)image.Dispose();}
        }
        static void Blur(int[] src,int[] dst,int length,int rows,int step,int pitch,int radius,byte[] avg){

            for(int row=0;row<rows;row++){
                int start=row*pitch,r=0,g=0,b=0;
                for(int j=-radius;j<=radius;j++){
                    int p=src[start+Math.Min(length-1,Math.Max(0,j))*step];
                    r+=p>>16&255;g+=p>>8&255;b+=p&255;
                }
                for(int x=0;x<length;x++){
                    dst[start+x*step]=(avg[r]<<16)|(avg[g]<<8)|avg[b];
                    int head=src[start+Math.Min(length-1,x+radius+1)*step];
                    int tail=src[start+Math.Max(0,x-radius)*step];
                    r+=(head>>16&255)-(tail>>16&255);
                    g+=(head>>8&255)-(tail>>8&255);
                    b+=(head&255)-(tail&255);
                }
            }
        }

        IntPtr dc,bmp,old;
        public Surface(Size size){
            var display=GetDC(IntPtr.Zero);
            try{
                dc=CreateCompatibleDC(display);
                bmp=CreateCompatibleBitmap(display,size.Width,size.Height);
                if(bmp==IntPtr.Zero||dc==IntPtr.Zero){Dispose();throw new OutOfMemoryException();}
                old=SelectObject(dc,bmp);
            }finally{ReleaseDC(IntPtr.Zero,display);}
        }
        public IntPtr DeviceContext{get{return dc;}}
        public Graphics GraphicsForDrawing(){return Graphics.FromHdc(dc);}
        public void ScaleTo(Graphics g,Rectangle src,Rectangle dest){
            var target=g.GetHdc();
            try{
                int mode=SetStretchBltMode(target,4);
                try{StretchBlt(target,dest.X,dest.Y,dest.Width,dest.Height,dc,src.X,src.Y,src.Width,src.Height,0x00CC0020);}
                finally{SetStretchBltMode(target,mode);}
            }finally{g.ReleaseHdc(target);}
        }
        public void Blit(Graphics g,Rectangle region,int alpha){Copy(g,region,region.Location,alpha);}
        public void Copy(Graphics g,Rectangle region,Point dest,int alpha){
            if(alpha<1||region.Width<1||region.Height<1)return;
            IntPtr target=g.GetHdc();
            int x=region.X,y=region.Y,w=region.Width,h=region.Height;
            try{
                if(alpha>=255)BitBlt(target,dest.X,dest.Y,w,h,dc,x,y,0x00CC0020);
                else AlphaBlend(target,dest.X,dest.Y,w,h,dc,x,y,w,h,(uint)(alpha<<16));
            }finally{g.ReleaseHdc(target);}
        }
        public void Dispose(){
            if(glass!=null){glass.Dispose();glass=null;} if(old!=IntPtr.Zero)SelectObject(dc,old);
            if(bmp!=IntPtr.Zero)DeleteObject(bmp);
            if(dc!=IntPtr.Zero)DeleteDC(dc);
            old=bmp=dc=IntPtr.Zero;
        }
    }
}
