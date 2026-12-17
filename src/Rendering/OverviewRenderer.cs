using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class Overview {
    static void PaintGlass(Graphics g,Surface wall,Size full,Rectangle src,Point dest,int amount,int dim,Size? scaled=null){
        Rectangle output=new Rectangle(dest,scaled??src.Size);
        var state=g.Save();
        if(wall.glass==null||amount<100){
            if(scaled.HasValue)wall.ScaleTo(g,src,output);
            else wall.Copy(g,src,dest,255);
        }
        if(wall.glass!=null&&amount>0){
            using(var attr=new System.Drawing.Imaging.ImageAttributes()){
                attr.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);
                if(amount<100){var mix=new System.Drawing.Imaging.ColorMatrix();mix.Matrix33=amount/100f;attr.SetColorMatrix(mix);}
                g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.Bilinear;
                g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
                float sx=wall.glass.Width/(float)full.Width,sy=wall.glass.Height/(float)full.Height;
                g.DrawImage(wall.glass,output,src.X*sx,src.Y*sy,src.Width*sx,src.Height*sy,GraphicsUnit.Pixel,attr);
            }
            
        }
        g.Restore(state);
        if(dim>0)using(var shade=new SolidBrush(Color.FromArgb((dim*255+50)/100,18,24,34)))g.FillRectangle(shade,output);
    }

    void DropScene(){releaseScene.Stop();if(scene!=null){scene.Dispose();scene=null;}}
    void PaintWall(Graphics g,Rectangle r){
        Surface wall;
        if(walls.TryGetValue(Bounds,out wall))wall.Blit(g,r,255);
        else g.Clear(BackColor);
    }
    void PaintScene(Graphics g,Rectangle r){
        Surface wall;
        if(walls.TryGetValue(Bounds,out wall)){
            if(!wall.Composite(g,ClientSize,frost,shadePercent))
                PaintGlass(g,wall,ClientSize,r,r.Location,frost,shadePercent);
        }else PaintWall(g,r);
    }
    void DrawUnavailable(Graphics g,Rectangle r){
        for(int i=first;i<end;i++){
            Tile t=tiles[i];
            if(!t.fallback||!t.onscreen||t.alpha==0)continue;
            var rect=Drawn(t);
            if(!r.IntersectsWith(rect))continue;
            var box=IconBounds(rect);
            if(t.picture==null){
                if(t.iconLoaded&&t.alpha==255&&reveal>=1)g.DrawIcon(SystemIcons.Application,box);
                continue;
            }

            if(t.alpha==255)g.DrawImage(t.picture,box);
            else using(var attrs=new System.Drawing.Imaging.ImageAttributes()){
                attrs.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix{Matrix33=t.alpha/255f});
                g.DrawImage(t.picture,box,0,0,t.picture.Width,t.picture.Height,GraphicsUnit.Pixel,attrs);
            }
        }
    }
    int BorderWidth {get{return Math.Max(2,pad/5);}}
    Rectangle Outline(Rectangle b){int d=BorderWidth+2;return Rectangle.Inflate(b,d,d);}
    void DrawSelection(Graphics g){
        if(entering||scrolling||moving||!selected||index<first||index>=end||reveal<1)return;
        Rectangle b=Drawn(tiles[index]);
        var outline=Outline(b);
        var state=g.Save();
        g.ExcludeClip(b);
        if(tiles[index].lift>0){
            for(int i=4;i>0;i--)using(var layer=new SolidBrush(Color.FromArgb((int)(18*tiles[index].lift),0,0,0)))
                g.FillRectangle(layer,Rectangle.Inflate(outline,i,i));
        }
        using(var shadow=new SolidBrush(Color.FromArgb(115,0,0,0)))
            g.FillRectangle(shadow,Rectangle.Inflate(outline,1,1));
        g.FillRectangle(Brushes.White,outline);
        using(var inset=new SolidBrush(Color.FromArgb(39,43,49)))
            g.FillRectangle(inset,Rectangle.Inflate(b,2,2));
        g.Restore(state);
    }
    protected override void OnPaint(PaintEventArgs e){
        var r=e.ClipRectangle;
        if(reveal<1)PaintWall(e.Graphics,r);
        
        if(scene==null){
            try{
                sceneBounds=Bounds;scene=new Surface(ClientSize);
                using(var g=scene.GraphicsForDrawing())PaintScene(g,ClientRectangle);
            }catch(OutOfMemoryException){DropScene();PaintScene(e.Graphics,r);DrawUnavailable(e.Graphics,r);DrawSelection(e.Graphics);return;}
        }
        scene.Blit(e.Graphics,r,(int)(255*reveal));DrawUnavailable(e.Graphics,r);DrawSelection(e.Graphics);
    }
}
