using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MyShot {
 // Geometria da imagem colada: retângulo centrado em A, com tamanho PictureSize e rotação Angle (graus, sentido horário).
 internal static class PictureGeometry {
  // Cantos em coordenadas da captura, na ordem: superior esquerdo, superior direito, inferior direito, inferior esquerdo.
  internal static PointF[] Corners(Mark m){
   float w=m.PictureSize.Width/2,h=m.PictureSize.Height/2;
   return new[]{ToWorld(m.A,m.Angle,new PointF(-w,-h)),ToWorld(m.A,m.Angle,new PointF(w,-h)),ToWorld(m.A,m.Angle,new PointF(w,h)),ToWorld(m.A,m.Angle,new PointF(-w,h))};
  }
  // Canto superior esquerdo inteiro, usado quando a imagem está no tamanho original e sem rotação.
  internal static Point ExactOrigin(Mark m){return new Point(m.A.X-m.Picture.Width/2,m.A.Y-m.Picture.Height/2);}
  internal static RectangleF Bounds(Mark m){
   var c=Corners(m);float l=c[0].X,t=c[0].Y,r=l,b=t;
   foreach(var p in c){l=Math.Min(l,p.X);t=Math.Min(t,p.Y);r=Math.Max(r,p.X);b=Math.Max(b,p.Y);}
   return RectangleF.FromLTRB(l,t,r,b);
  }
  internal static bool Contains(Mark m,PointF p,float tolerance){
   var local=ToLocal(m.A,m.Angle,p);
   return Math.Abs(local.X)<=m.PictureSize.Width/2+tolerance&&Math.Abs(local.Y)<=m.PictureSize.Height/2+tolerance;
  }
  // Arrastar um canto redimensiona mantendo a proporção, com o canto oposto parado no lugar.
  internal static void Scale(Mark start,int corner,PointF mouse,float minSide,out Point center,out SizeF size){
   float w=start.PictureSize.Width,h=start.PictureSize.Height;
   float sx=corner==1||corner==2?1:-1,sy=corner>=2?1:-1;
   var anchor=new PointF(-sx*w/2,-sy*h/2);var diagonal=new PointF(sx*w,sy*h);
   var m=ToLocal(start.A,start.Angle,mouse);
   double s=((m.X-anchor.X)*diagonal.X+(m.Y-anchor.Y)*diagonal.Y)/(diagonal.X*diagonal.X+diagonal.Y*diagonal.Y);
   s=Math.Max(s,minSide/Math.Min(w,h));
   size=new SizeF((float)(w*s),(float)(h*s));
   var c=ToWorld(start.A,start.Angle,new PointF((float)(anchor.X+diagonal.X*s/2),(float)(anchor.Y+diagonal.Y*s/2)));
   center=new Point((int)Math.Round(c.X),(int)Math.Round(c.Y));
  }
  // A alça de girar fica acima da borda de cima: o ângulo é o que aponta essa alça para o mouse. Com snap, de 15 em 15 graus.
  internal static float Rotation(Point center,PointF mouse,bool snap){
   double a=Math.Atan2(mouse.Y-center.Y,mouse.X-center.X)*180/Math.PI+90;
   if(snap)a=Math.Round(a/15)*15;
   a=((a%360)+360)%360;
   return (float)a;
  }
  // Imagem maior que a captura entra reduzida para caber (90% dela); menor entra no tamanho original.
  internal static SizeF Fit(Size picture,Size target){
   double s=Math.Min(1,Math.Min(target.Width*.9/picture.Width,target.Height*.9/picture.Height));
   return s>=1?new SizeF(picture.Width,picture.Height):new SizeF((float)Math.Max(1,picture.Width*s),(float)Math.Max(1,picture.Height*s));
  }
  internal static PointF ToWorld(Point center,float angle,PointF local){var r=Rotate(local,angle);return new PointF(center.X+r.X,center.Y+r.Y);}
  internal static PointF ToLocal(Point center,float angle,PointF world){return Rotate(new PointF(world.X-center.X,world.Y-center.Y),-angle);}
  static PointF Rotate(PointF p,float degrees){double r=degrees*Math.PI/180,c=Math.Cos(r),s=Math.Sin(r);return new PointF((float)(p.X*c-p.Y*s),(float)(p.X*s+p.Y*c));}
 }
 // Lê a imagem da área de transferência: PNG (mantém transparência), arquivo de imagem copiado no Explorer ou bitmap comum.
 internal static class ClipboardPicture {
  internal static Bitmap Read(){
   try{
    var data=Clipboard.GetDataObject();if(data==null)return null;
    if(data.GetDataPresent("PNG")){var stream=data.GetData("PNG") as Stream;if(stream!=null)using(var image=Image.FromStream(stream))return Copy(image);}
    if(data.GetDataPresent(DataFormats.FileDrop)){
     var files=data.GetData(DataFormats.FileDrop) as string[];
     if(files!=null)foreach(var file in files){try{using(var image=Image.FromFile(file))return Copy(image);}catch(OutOfMemoryException){}catch(IOException){}catch(ArgumentException){}}
    }
    if(Clipboard.ContainsImage())using(var image=Clipboard.GetImage())if(image!=null)return Copy(image);
   }catch(ExternalException){}catch(ArgumentException){}
   return null;
  }
  // Cópia 32 bits em pixels reais (ignora o DPI gravado na imagem de origem).
  internal static Bitmap Copy(Image image){
   var copy=new Bitmap(image.Width,image.Height,PixelFormat.Format32bppArgb);
   using(var g=Graphics.FromImage(copy)){g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;g.DrawImage(image,new Rectangle(0,0,image.Width,image.Height),new Rectangle(0,0,image.Width,image.Height),GraphicsUnit.Pixel);}
   return copy;
  }
 }
}
