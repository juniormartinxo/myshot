using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MyShot {
 // Desenha a imagem colada girada ou redimensionada direto nos pixels da captura.
 // O DrawImage do GDI+ com bicúbica levava de 100 a 450 ms por imagem grande, e isso travava o editor ao soltar.
 // Ampliando: bicúbica. Reduzindo: versões da imagem com metade do tamanho a cada nível (mipmaps, em alfa pré-multiplicado)
 // e, no nível com o dobro da resolução necessária, uma grade de 2×2 a 4×4 amostras bilineares por pixel (filtro de área).
 // A borda é suavizada pela fração do pixel coberta. As linhas são calculadas em paralelo.
 internal static class PictureRaster {
  sealed class Level{internal int Width,Height;internal int[] Pixels;}
  static readonly ConditionalWeakTable<Bitmap,List<Level>> cache=new ConditionalWeakTable<Bitmap,List<Level>>();
  internal static void Forget(Bitmap picture){cache.Remove(picture);}

  internal static unsafe void Draw(Bitmap target,Rectangle clip,Mark m){
   if(m.Picture==null||m.PictureSize.Width<1||m.PictureSize.Height<1)return;
   var b=PictureGeometry.Bounds(m);
   var area=Rectangle.Intersect(Rectangle.Intersect(clip,new Rectangle(Point.Empty,target.Size)),Rectangle.FromLTRB((int)Math.Floor(b.Left)-1,(int)Math.Floor(b.Top)-1,(int)Math.Ceiling(b.Right)+1,(int)Math.Ceiling(b.Bottom)+1));
   if(area.Width<=0||area.Height<=0)return;
   var source=m.Source;
   // Pixels da imagem por pixel da captura, em cada eixo da imagem.
   double kx=source.Width/m.PictureSize.Width,ky=source.Height/m.PictureSize.Height,k=Math.Max(kx,ky);
   var levels=Levels(m.Picture);
   int index=k>=2?Math.Min(levels.Count-1,(int)Math.Floor(Math.Log(k,2)+1e-9)-1):0;
   var level=levels[index];
   double lx=level.Width/(double)m.Picture.Width,ly=level.Height/(double)m.Picture.Height;
   // Amostras por eixo: quantos pixels do nível cabem num pixel da captura (nada além de 1 ao ampliar).
   int n=k>1?Math.Max(2,Math.Min(4,(int)Math.Ceiling(Math.Max(kx*lx,ky*ly)-1e-9))):1;
   bool cubic=n==1;
   // Limites do recorte no nível, em coordenadas de índice (centro do pixel = índice).
   double minU=source.Left*lx,maxU=Math.Max(minU,source.Right*lx-1),minV=source.Top*ly,maxV=Math.Max(minV,source.Bottom*ly-1);
   int loX=Math.Max(0,(int)Math.Floor(minU)),hiX=Math.Min(level.Width-1,(int)Math.Ceiling(maxU)),loY=Math.Max(0,(int)Math.Floor(minV)),hiY=Math.Min(level.Height-1,(int)Math.Ceiling(maxV));
   double radians=m.Angle*Math.PI/180,cos=Math.Cos(radians),sin=Math.Sin(radians);
   double halfW=m.PictureSize.Width/2.0,halfH=m.PictureSize.Height/2.0,cx=m.A.X,cy=m.A.Y;
   // Opacidade da camada: a imagem é uma camada só, então basta multiplicar a cobertura de cada pixel.
   double fade=Math.Max(0,Math.Min(100,m.Opacity))/100.0;
   if(fade<=0)return;
   // Derivadas: quanto u e v (no nível) andam quando o pixel da captura anda 1 em x ou em y.
   double dux=cos*kx*lx,duy=sin*kx*lx,dvx=-sin*ky*ly,dvy=cos*ky*ly;
   var offsets=new double[n];for(int i=0;i<n;i++)offsets[i]=(i+.5)/n-.5;
   double share=1.0/(n*n);
   int[] pixels=level.Pixels;int lw=level.Width;
   var data=target.LockBits(area,ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
   try{
    IntPtr scan=data.Scan0;int stride=data.Stride;
    Workers.For(area.Height,row=>{
     int* line=(int*)((byte*)scan+(long)row*stride);
     double py=area.Top+row+.5-cy;
     for(int column=0;column<area.Width;column++){
      double px=area.Left+column+.5-cx;
      double localX=px*cos+py*sin,localY=-px*sin+py*cos;
      double coverX=halfW-Math.Abs(localX)+.5,coverY=halfH-Math.Abs(localY)+.5;
      if(coverX<=0||coverY<=0)continue;
      double cover=(coverX>1?1:coverX)*(coverY>1?1:coverY)*fade;
      double u=(source.Left+(localX+halfW)*kx)*lx-.5,v=(source.Top+(localY+halfH)*ky)*ly-.5;
      double a=0,r=0,g=0,bl=0,a1,r1,g1,b1;
      if(cubic)Bicubic(pixels,lw,loX,hiX,loY,hiY,Clamp(u,minU,maxU),Clamp(v,minV,maxV),out a,out r,out g,out bl);
      else{
       for(int sy=0;sy<n;sy++)for(int sx=0;sx<n;sx++){
        double ox=offsets[sx],oy=offsets[sy];
        Bilinear(pixels,lw,loX,hiX,loY,hiY,Clamp(u+ox*dux+oy*duy,minU,maxU),Clamp(v+ox*dvx+oy*dvy,minV,maxV),out a1,out r1,out g1,out b1);
        a+=a1;r+=r1;g+=g1;bl+=b1;
       }
       a*=share;r*=share;g*=share;bl*=share;
      }
      a*=cover;r*=cover;g*=cover;bl*=cover;
      if(a<=0)continue;
      // Por cima do que já está na captura (ARGB não pré-multiplicado).
      int d=line[column];double da=(d>>24)&255,keep=1-a/255,outA=a+da*keep;
      if(outA<=0){line[column]=0;continue;}
      double f=da/255*keep,scale=255/outA;
      int A=Round(outA),R=Round((r+((d>>16)&255)*f)*scale),G=Round((g+((d>>8)&255)*f)*scale),B=Round((bl+(d&255)*f)*scale);
      line[column]=(A<<24)|(R<<16)|(G<<8)|B;
     }
    });
   }finally{target.UnlockBits(data);}
  }
  // Bilinear num nível em alfa pré-multiplicado; devolve canais pré-multiplicados (0 a 255).
  static void Bilinear(int[] pixels,int w,int loX,int hiX,int loY,int hiY,double u,double v,out double a,out double r,out double g,out double b){
   int x0=(int)Math.Floor(u),y0=(int)Math.Floor(v);double fx=u-x0,fy=v-y0;
   int x1=Math.Min(hiX,Math.Max(loX,x0+1)),y1=Math.Min(hiY,Math.Max(loY,y0+1));x0=Math.Min(hiX,Math.Max(loX,x0));y0=Math.Min(hiY,Math.Max(loY,y0));
   int p00=pixels[y0*w+x0],p10=pixels[y0*w+x1],p01=pixels[y1*w+x0],p11=pixels[y1*w+x1];
   double w00=(1-fx)*(1-fy),w10=fx*(1-fy),w01=(1-fx)*fy,w11=fx*fy;
   a=((p00>>24)&255)*w00+((p10>>24)&255)*w10+((p01>>24)&255)*w01+((p11>>24)&255)*w11;
   r=((p00>>16)&255)*w00+((p10>>16)&255)*w10+((p01>>16)&255)*w01+((p11>>16)&255)*w11;
   g=((p00>>8)&255)*w00+((p10>>8)&255)*w10+((p01>>8)&255)*w01+((p11>>8)&255)*w11;
   b=(p00&255)*w00+(p10&255)*w10+(p01&255)*w01+(p11&255)*w11;
  }
  // Bicúbica (convolução cúbica, a = -0,5) em alfa pré-multiplicado; o resultado é limitado para não passar do alfa.
  static void Bicubic(int[] pixels,int w,int loX,int hiX,int loY,int hiY,double u,double v,out double a,out double r,out double g,out double b){
   int x0=(int)Math.Floor(u),y0=(int)Math.Floor(v);double tx=u-x0,ty=v-y0;
   double wx0=Cubic(1+tx),wx1=Cubic(tx),wx2=Cubic(1-tx),wx3=Cubic(2-tx);
   double wy0=Cubic(1+ty),wy1=Cubic(ty),wy2=Cubic(1-ty),wy3=Cubic(2-ty);
   int c0=Math.Min(hiX,Math.Max(loX,x0-1)),c1=Math.Min(hiX,Math.Max(loX,x0)),c2=Math.Min(hiX,Math.Max(loX,x0+1)),c3=Math.Min(hiX,Math.Max(loX,x0+2));
   a=r=g=b=0;
   for(int j=0;j<4;j++){
    int y=Math.Min(hiY,Math.Max(loY,y0-1+j));double wy=j==0?wy0:j==1?wy1:j==2?wy2:wy3;int at=y*w;
    int p0=pixels[at+c0],p1=pixels[at+c1],p2=pixels[at+c2],p3=pixels[at+c3];
    a+=wy*(((p0>>24)&255)*wx0+((p1>>24)&255)*wx1+((p2>>24)&255)*wx2+((p3>>24)&255)*wx3);
    r+=wy*(((p0>>16)&255)*wx0+((p1>>16)&255)*wx1+((p2>>16)&255)*wx2+((p3>>16)&255)*wx3);
    g+=wy*(((p0>>8)&255)*wx0+((p1>>8)&255)*wx1+((p2>>8)&255)*wx2+((p3>>8)&255)*wx3);
    b+=wy*((p0&255)*wx0+(p1&255)*wx1+(p2&255)*wx2+(p3&255)*wx3);
   }
   a=Clamp(a,0,255);r=Clamp(r,0,a);g=Clamp(g,0,a);b=Clamp(b,0,a);
  }
  static double Cubic(double x){x=Math.Abs(x);return x<=1?(1.5*x-2.5)*x*x+1:x<2?((-.5*x+2.5)*x-4)*x+2:0;}
  static double Clamp(double v,double min,double max){return v<min?min:v>max?max:v;}
  static int Round(double v){int i=(int)(v+.5);return i<0?0:i>255?255:i;}
  // Nível 0 é a própria imagem em alfa pré-multiplicado; cada nível seguinte tem metade do tamanho (média de 2×2).
  static List<Level> Levels(Bitmap picture){
   List<Level> levels;
   if(cache.TryGetValue(picture,out levels))return levels;
   levels=new List<Level>();
   var first=new Level{Width=picture.Width,Height=picture.Height,Pixels=new int[picture.Width*picture.Height]};
   var data=picture.LockBits(new Rectangle(Point.Empty,picture.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
   try{for(int y=0;y<picture.Height;y++)Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),first.Pixels,y*picture.Width,picture.Width);}
   finally{picture.UnlockBits(data);}
   levels.Add(first);
   while(levels[levels.Count-1].Width>1||levels[levels.Count-1].Height>1)levels.Add(Half(levels[levels.Count-1]));
   cache.Add(picture,levels);
   return levels;
  }
  static Level Half(Level from){
   int w=Math.Max(1,(from.Width+1)/2),h=Math.Max(1,(from.Height+1)/2);
   var to=new Level{Width=w,Height=h,Pixels=new int[w*h]};
   int[] src=from.Pixels,dst=to.Pixels;int fw=from.Width,fh=from.Height;
   Workers.For(h,y=>{
    int y0=Math.Min(fh-1,y*2),y1=Math.Min(fh-1,y*2+1);
    for(int x=0;x<w;x++){
     int x0=Math.Min(fw-1,x*2),x1=Math.Min(fw-1,x*2+1);
     int p00=src[y0*fw+x0],p10=src[y0*fw+x1],p01=src[y1*fw+x0],p11=src[y1*fw+x1];
     int a=(((p00>>24)&255)+((p10>>24)&255)+((p01>>24)&255)+((p11>>24)&255)+2)>>2;
     int r=(((p00>>16)&255)+((p10>>16)&255)+((p01>>16)&255)+((p11>>16)&255)+2)>>2;
     int g=(((p00>>8)&255)+((p10>>8)&255)+((p01>>8)&255)+((p11>>8)&255)+2)>>2;
     int b=((p00&255)+(p10&255)+(p01&255)+(p11&255)+2)>>2;
     dst[y*w+x]=(a<<24)|(r<<16)|(g<<8)|b;
    }
   });
   return to;
  }
 }
}
