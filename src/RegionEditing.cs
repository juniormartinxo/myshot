using System;
using System.Drawing;
using System.Windows.Forms;

namespace MyShot {
 // Ajuste da região antes de capturar: arrastar por dentro move, arrastar bordas e cantos redimensiona.
 internal static class RegionEditing {
  [Flags] internal enum Grip { None=0, Left=1, Top=2, Right=4, Bottom=8, Move=16 }
  // Bordas têm uma faixa de tolerância para fora e para dentro; em regiões pequenas a faixa interna encolhe para ainda sobrar área de mover.
  internal static Grip HitTest(Rectangle r,Point p,int tolerance){
   if(r.Width<=0||r.Height<=0)return Grip.None;
   if(p.X<r.Left-tolerance||p.X>r.Right+tolerance||p.Y<r.Top-tolerance||p.Y>r.Bottom+tolerance)return Grip.None;
   int inX=Math.Min(tolerance,Math.Max(1,r.Width/4)),inY=Math.Min(tolerance,Math.Max(1,r.Height/4));
   Grip g=Grip.None;
   if(p.X<=r.Left+inX)g|=Grip.Left;else if(p.X>=r.Right-inX)g|=Grip.Right;
   if(p.Y<=r.Top+inY)g|=Grip.Top;else if(p.Y>=r.Bottom-inY)g|=Grip.Bottom;
   return g==Grip.None?Grip.Move:g;
  }
  // Move as bordas escolhidas a partir da região inicial; passar da borda oposta inverte a região em vez de travar.
  internal static Rectangle Resize(Rectangle start,Grip grip,Point delta,Rectangle limit){
   int l=start.Left,t=start.Top,r=start.Right,b=start.Bottom;
   if((grip&Grip.Left)!=0)l=Clamp(l+delta.X,limit.Left,limit.Right);
   if((grip&Grip.Right)!=0)r=Clamp(r+delta.X,limit.Left,limit.Right);
   if((grip&Grip.Top)!=0)t=Clamp(t+delta.Y,limit.Top,limit.Bottom);
   if((grip&Grip.Bottom)!=0)b=Clamp(b+delta.Y,limit.Top,limit.Bottom);
   return Rectangle.FromLTRB(Math.Min(l,r),Math.Min(t,b),Math.Max(l,r),Math.Max(t,b));
  }
  internal static Rectangle Move(Rectangle start,Point delta,Rectangle limit){
   int x=Clamp(start.X+delta.X,limit.Left,Math.Max(limit.Left,limit.Right-start.Width));
   int y=Clamp(start.Y+delta.Y,limit.Top,Math.Max(limit.Top,limit.Bottom-start.Height));
   return new Rectangle(x,y,start.Width,start.Height);
  }
  internal static Cursor CursorFor(Grip g){
   switch(g){
    case Grip.Move:return Cursors.SizeAll;
    case Grip.Left:case Grip.Right:return Cursors.SizeWE;
    case Grip.Top:case Grip.Bottom:return Cursors.SizeNS;
    case Grip.Left|Grip.Top:case Grip.Right|Grip.Bottom:return Cursors.SizeNWSE;
    case Grip.Right|Grip.Top:case Grip.Left|Grip.Bottom:return Cursors.SizeNESW;
    default:return Cursors.Cross;
   }
  }
  // Pontos das 8 alças (cantos e meio das bordas), para desenhar.
  internal static Point[] Handles(Rectangle r){
   int cx=r.Left+r.Width/2,cy=r.Top+r.Height/2;
   return new[]{new Point(r.Left,r.Top),new Point(cx,r.Top),new Point(r.Right,r.Top),new Point(r.Right,cy),new Point(r.Right,r.Bottom),new Point(cx,r.Bottom),new Point(r.Left,r.Bottom),new Point(r.Left,cy)};
  }
  static int Clamp(int v,int min,int max){return Math.Max(min,Math.Min(max,v));}
 }
}
