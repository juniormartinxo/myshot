using System;
using System.Drawing;
using System.Drawing.Imaging;

namespace MyShot {
 // Redução por média de área: cada pixel de destino é a média dos pixels de origem que ele cobre, ponderada pela fração coberta.
 // Para reduzir, a qualidade é a de um filtro de caixa exato (sem serrilhado nem halo) e custa uma fração da bicúbica do GDI+.
 // Cada pixel de destino depende só da sua própria área, então atualizar um trecho dá o mesmo resultado que refazer tudo.
 // Duas passadas (horizontal, depois vertical), lendo e escrevendo direto na memória das imagens, em faixas paralelas (Workers).
 internal static class Downscale {
  const int Band=24;
  // source em qualquer formato 32 bits (lido como ARGB); target em 32bppPArgb. dest em coordenadas do target;
  // scaleX/scaleY = tamanho do target / tamanho da origem, ambos até 1.
  internal static unsafe void Box(Bitmap source,Bitmap target,Rectangle dest,double scaleX,double scaleY){
   dest=Rectangle.Intersect(dest,new Rectangle(Point.Empty,target.Size));
   if(dest.Width<=0||dest.Height<=0)return;
   double ix=1/scaleX,iy=1/scaleY;
   int left=Math.Max(0,(int)Math.Floor(dest.Left*ix)),right=Math.Min(source.Width,(int)Math.Ceiling(dest.Right*ix));
   int top=Math.Max(0,(int)Math.Floor(dest.Top*iy)),bottom=Math.Min(source.Height,(int)Math.Ceiling(dest.Bottom*iy));
   if(right<=left||bottom<=top)return;
   int w=dest.Width,h=dest.Height,spanX=(int)Math.Ceiling(ix)+2,spanY=(int)Math.Ceiling(iy)+2;
   var colFirst=new int[w];var colCount=new int[w];var colWeight=new float[w*spanX];var colSum=new float[w];
   Weights(dest.Left,w,ix,left,right,spanX,colFirst,colCount,colWeight,colSum);
   var rowFirst=new int[h];var rowCount=new int[h];var rowWeight=new float[h*spanY];var rowSum=new float[h];
   Weights(dest.Top,h,iy,top,bottom,spanY,rowFirst,rowCount,rowWeight,rowSum);
   var region=Rectangle.FromLTRB(left,top,right,bottom);
   var read=source.LockBits(region,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
   try{
    var write=target.LockBits(dest,ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
    try{
     IntPtr srcScan=read.Scan0,dstScan=write.Scan0;int srcStride=read.Stride,dstStride=write.Stride;
     Workers.For((h+Band-1)/Band,band=>{
      var line=new float[w*4];var acc=new float[w*4];int cached=-1;
      int y1=Math.Min(h,(band+1)*Band);
      for(int y=band*Band;y<y1;y++){
       Array.Clear(acc,0,acc.Length);
       for(int k=0;k<rowCount[y];k++){
        float wy=rowWeight[y*spanY+k];if(wy<=0)continue;
        int row=rowFirst[y]+k;
        if(row!=cached){
         // Passada horizontal de uma linha de origem: canais pré-multiplicados pelo alfa, ponderados pela cobertura.
         int* pixels=(int*)((byte*)srcScan+(long)row*srcStride);
         for(int x=0;x<w;x++){
          float a=0,r=0,g=0,b=0;int* p=pixels+colFirst[x];int weights=x*spanX,n=colCount[x];
          for(int j=0;j<n;j++){int c=p[j];float alpha=((c>>24)&255)*colWeight[weights+j];a+=alpha;r+=((c>>16)&255)*alpha;g+=((c>>8)&255)*alpha;b+=(c&255)*alpha;}
          int o=x*4;line[o]=a;line[o+1]=r;line[o+2]=g;line[o+3]=b;
         }
         cached=row;
        }
        for(int i=0;i<acc.Length;i++)acc[i]+=line[i]*wy;
       }
       int* output=(int*)((byte*)dstScan+(long)y*dstStride);float rs=rowSum[y];
       for(int x=0;x<w;x++){
        float area=colSum[x]*rs;if(area<=0){output[x]=0;continue;}
        int o=x*4;float inverse=1/(area*255);
        int A=Clamp(acc[o]/area),R=Math.Min(A,Clamp(acc[o+1]*inverse)),G=Math.Min(A,Clamp(acc[o+2]*inverse)),B=Math.Min(A,Clamp(acc[o+3]*inverse));
        output[x]=(A<<24)|(R<<16)|(G<<8)|B;
       }
      }
     });
    }finally{target.UnlockBits(write);}
   }finally{source.UnlockBits(read);}
  }
  // Para cada pixel de destino: primeiro pixel de origem (relativo a origin), quantos cobre e a fração de cada um.
  static void Weights(int destStart,int count,double inverse,int origin,int limit,int span,int[] first,int[] counts,float[] weights,float[] sums){
   for(int i=0;i<count;i++){
    double a=Math.Max(origin,(destStart+i)*inverse),b=Math.Min(limit,(destStart+i+1)*inverse);
    int c0=(int)Math.Floor(a),c1=Math.Min(limit,(int)Math.Ceiling(b));
    first[i]=c0-origin;int n=Math.Max(0,Math.Min(span,c1-c0));counts[i]=n;float sum=0;
    for(int k=0;k<n;k++){float part=(float)(Math.Min(b,c0+k+1)-Math.Max(a,c0+k));if(part<0)part=0;weights[i*span+k]=part;sum+=part;}
    sums[i]=sum;
   }
  }
  static int Clamp(float v){int i=(int)(v+.5f);return i<0?0:i>255?255:i;}
 }
}
