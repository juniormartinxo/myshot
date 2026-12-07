using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MyShot {
 internal static class Tests {
  static int count;
  static void Check(bool value,string name){if(!value)throw new Exception(name);Console.WriteLine("PASS "+name);count++;}
  static bool Same(Bitmap a,Bitmap b){if(a.Size!=b.Size)return false;for(int y=0;y<a.Height;y++)for(int x=0;x<a.Width;x++)if(a.GetPixel(x,y)!=b.GetPixel(x,y))return false;return true;}
  static void Mouse(Control control,string eventName,Point point){typeof(Control).GetMethod("OnMouse"+eventName,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(control,new object[]{new MouseEventArgs(MouseButtons.Left,1,point.X,point.Y,0)});}
  static void Key(Form form,Keys key){form.GetType().GetMethod("ProcessCmdKey",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(form,new object[]{Message.Create(form.Handle,0,IntPtr.Zero,IntPtr.Zero),key});}
  static ToolStripButton StripButton(Control root,string text){foreach(Control control in root.Controls){var strip=control as ToolStrip;if(strip!=null)foreach(ToolStripItem item in strip.Items){var button=item as ToolStripButton;if(button!=null&&button.Text==text)return button;}var nested=StripButton(control,text);if(nested!=null)return nested;}return null;}
  static void ToolButton(Editor editor,string text){var button=StripButton(editor,text);if(button==null)throw new Exception("Tool not found: "+text);button.PerformClick();}
  static Point OnCanvas(Canvas canvas,Point pixel){var view=canvas.View;return new Point(view.X+(int)Math.Round(pixel.X*(double)view.Width/canvas.Image.Width),view.Y+(int)Math.Round(pixel.Y*(double)view.Height/canvas.Image.Height));}
  static T Find<T>(Control root,string text=null) where T:Control {foreach(Control child in root.Controls){if(child is T&&(text==null||child.Text==text))return (T)child;var nested=Find<T>(child,text);if(nested!=null)return nested;}return null;}
  // Abre a edição inline da anotação e entrega a caixa ao teste (o editor é o último formulário aberto).
  static void TextModal(Action open,Action<InlineTextEditor> interact){
   open();
   Editor editor=null;foreach(Form form in Application.OpenForms)if(form is Editor)editor=(Editor)form;
   var inline=editor==null?null:Find<InlineTextEditor>(editor);
   Check(inline!=null,"inline text editor opened");
   interact(inline);
  }
  // Imagem colada nos testes por ferramenta: 140×80 centrada em A, com pixels diferentes da captura.
  static Bitmap TestPicture(int width,int height){var p=new Bitmap(width,height,System.Drawing.Imaging.PixelFormat.Format32bppArgb);for(int y=0;y<height;y++)for(int x=0;x<width;x++)p.SetPixel(x,y,Color.FromArgb(255,(x*7)%256,30,200-(y%100)));return p;}
  static void Dress(Mark m){if(m.Tool!=Tool.Image)return;m.Picture=TestPicture(140,80);m.PictureSize=new SizeF(140,80);}
  static void ImagePaste(Bitmap source,string output){
   var m=new Mark{Tool=Tool.Image,A=new Point(200,100),PictureSize=new SizeF(100,50)};Point center;SizeF size;
   PictureGeometry.Scale(m,2,new PointF(350,175),8,out center,out size);
   Check(size==new SizeF(200,100)&&center==new Point(250,125),"corner drag scales the pasted image keeping proportion and the opposite corner");
   PictureGeometry.Scale(m,2,new PointF(150,75),8,out center,out size);Check(size.Height==8&&size.Width==16,"pasted image cannot shrink below the minimum side");
   Check(PictureGeometry.Rotation(Point.Empty,new PointF(10,0),false)==90&&PictureGeometry.Rotation(Point.Empty,new PointF(0,-10),false)==0&&PictureGeometry.Rotation(Point.Empty,new PointF(10,1),true)==90,"rotation handle angle follows the mouse and snaps to 15 degrees");
   m.Angle=90;Check(PictureGeometry.Contains(m,new PointF(200,140),0)&&!PictureGeometry.Contains(m,new PointF(240,100),0),"rotated pasted image is hit by its rotated shape");
   using(var picture=TestPicture(100,50)){
    var c=new Mark{Tool=Tool.Image,Picture=picture,A=new Point(200,100),PictureSize=new SizeF(100,50)};RectangleF area;
    PictureGeometry.CropTo(c,2,new PointF(230,115),8,out center,out size,out area);
    Check(size==new SizeF(80,40)&&area==new RectangleF(0,0,80,40)&&center==new Point(190,95),"Alt + bottom-right corner crops right and bottom keeping the top-left in place");
    PictureGeometry.CropTo(c,0,new PointF(170,85),8,out center,out size,out area);
    Check(size==new SizeF(80,40)&&area==new RectangleF(20,10,80,40)&&center==new Point(210,105),"Alt + top-left corner crops left and top keeping the bottom-right in place");
    PictureGeometry.CropTo(c,2,new PointF(1000,1000),8,out center,out size,out area);Check(size==new SizeF(100,50)&&area==new RectangleF(0,0,100,50),"crop cannot grow beyond the original picture");
    PictureGeometry.CropTo(c,5,new PointF(230,140),8,out center,out size,out area);
    Check(size==new SizeF(80,50)&&area==new RectangleF(0,0,80,50)&&center==new Point(190,100),"Alt + right edge handle crops only the right side");
    PictureGeometry.CropTo(c,4,new PointF(0,85),8,out center,out size,out area);
    Check(size==new SizeF(100,40)&&area==new RectangleF(0,10,100,40)&&center==new Point(200,105),"Alt + top edge handle crops only the top side");
    PictureGeometry.Scale(c,6,new PointF(500,175),8,out center,out size);
    Check(size==new SizeF(200,100)&&center==new Point(200,125),"bottom edge handle scales proportionally keeping the top edge in place");
    c.PictureSize=new SizeF(200,100);PictureGeometry.CropTo(c,2,new PointF(200,100),8,out center,out size,out area);Check(size==new SizeF(100,50)&&area==new RectangleF(0,0,50,25),"crop of a scaled image keeps its scale");
   }
   var fit=PictureGeometry.Fit(new Size(2000,1000),new Size(640,400));Check(fit.Width<=576&&Math.Abs(fit.Width/fit.Height-2)<.01&&PictureGeometry.Fit(new Size(80,60),new Size(640,400))==new SizeF(80,60),"large pasted images shrink to fit, small ones keep their size");
   using(var doc=new Document(source)){
    var picture=TestPicture(61,41);var mark=new Mark{Tool=Tool.Image,Picture=picture,PictureSize=new SizeF(61,41),A=new Point(320,200)};mark.B=mark.A;
    using(var empty=doc.Render(null)){
     doc.Add(mark);
     using(var placed=doc.Render(null)){
      var origin=PictureGeometry.ExactOrigin(mark);bool exact=true;for(int y=0;y<41;y++)for(int x=0;x<61;x++)if(placed.GetPixel(origin.X+x,origin.Y+y)!=picture.GetPixel(x,y))exact=false;
      Check(exact,"pasted image at original size keeps every pixel");
      Check(doc.Place(mark,new Point(300,180),new SizeF(122,82),30)&&mark.A==new Point(300,180)&&mark.Angle==30,"pasted image can be moved, resized and rotated");
      using(var transformed=doc.Render(null))Check(!Same(placed,transformed),"transformed pasted image changes exported pixels");
      doc.Undo();using(var undone=doc.Render(null))Check(mark.A==new Point(320,200)&&mark.PictureSize==new SizeF(61,41)&&mark.Angle==0&&Same(placed,undone),"one undo restores position, size and rotation");
      Check(!doc.Place(mark,mark.A,mark.PictureSize,mark.Angle)&&doc.CanRedo,"unchanged placement keeps redo");
      doc.Redo();Check(mark.Angle==30&&mark.PictureSize==new SizeF(122,82),"redo reapplies the transformation");
      doc.Undo();
      Check(doc.Place(mark,mark.A,new SizeF(40,21),0,new RectangleF(10,10,40,21)),"pasted image can be cropped");
      using(var cropped=doc.Render(null)){
       var cropOrigin=PictureGeometry.ExactOrigin(mark);bool cropExact=true;for(int y=0;y<21;y++)for(int x=0;x<40;x++)if(cropped.GetPixel(cropOrigin.X+x,cropOrigin.Y+y)!=picture.GetPixel(10+x,10+y))cropExact=false;
       Check(cropExact&&cropped.GetPixel(cropOrigin.X-1,cropOrigin.Y+5)==empty.GetPixel(cropOrigin.X-1,cropOrigin.Y+5),"cropped image shows only the kept area, pixel for pixel");
      }
      doc.Undo();using(var uncropped=doc.Render(null))Check(mark.Crop.IsEmpty&&Same(placed,uncropped),"undo restores the uncropped image");
      doc.Undo();using(var removed=doc.Render(null))Check(doc.Marks.Count==0&&Same(empty,removed),"undoing the paste removes the image");
     }
    }
   }
   using(var home=new Home())using(var editor=new Editor(source,home)){
    editor.Show();editor.Size=editor.MinimumSize;Application.DoEvents();var canvas=Find<Canvas>(editor);
    var doc=(Document)typeof(Editor).GetField("doc",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(editor);
    using(var clip=TestPicture(80,60))Clipboard.SetImage(clip);
    Key(editor,Keys.Control|Keys.V);
    Check(doc.Marks.Count==1&&doc.Marks[0].Tool==Tool.Image&&doc.Marks[0].PictureSize==new SizeF(80,60),"Ctrl+V pastes the clipboard image over the capture at original size");
    Check(canvas.Frame!=null&&canvas.SelectedBounds==null,"pasted image is selected with resize and rotate handles");
    var mark=doc.Marks[0];PointF knob;var frame=canvas.ScreenFrame(out knob);
    Editor.Modifiers=()=>Keys.Alt;
    try{var bottomRight=Point.Round(frame[2]);var inward=new Point(bottomRight.X-20,bottomRight.Y-15);Mouse(canvas,"Down",bottomRight);Mouse(canvas,"Move",inward);Mouse(canvas,"Up",inward);}
    finally{Editor.Modifiers=()=>Control.ModifierKeys;}
    Check(mark.PictureSize.Width<80&&mark.PictureSize.Height<60&&mark.Crop.X==0&&mark.Crop.Y==0&&Math.Abs(mark.Crop.Width-mark.PictureSize.Width)<.01,"Alt + corner drag crops the pasted image without scaling it");
    Key(editor,Keys.Control|Keys.Z);Check(mark.PictureSize==new SizeF(80,60)&&mark.Crop.IsEmpty,"undo restores the uncropped pasted image");
    var handles=canvas.ScreenHandles(out knob);Check(handles.Length==8,"pasted image shows handles on corners and on the middle of each edge");
    Editor.Modifiers=()=>Keys.Alt;
    try{var rightEdge=Point.Round(handles[5]);var inward=new Point(rightEdge.X-25,rightEdge.Y+40);Mouse(canvas,"Down",rightEdge);Mouse(canvas,"Move",inward);Mouse(canvas,"Up",inward);}
    finally{Editor.Modifiers=()=>Control.ModifierKeys;}
    Check(mark.PictureSize.Width<80&&mark.PictureSize.Height==60&&mark.Crop.Height==60&&mark.Crop.X==0,"Alt + right edge handle crops only the right side in the editor");
    Key(editor,Keys.Control|Keys.Z);
    frame=canvas.ScreenFrame(out knob);
    var corner=Point.Round(frame[2]);var outward=new Point(corner.X+40,corner.Y+30);
    Mouse(canvas,"Down",corner);Mouse(canvas,"Move",outward);Check(mark.PictureSize==new SizeF(80,60),"resize preview does not commit before release");Mouse(canvas,"Up",outward);
    Check(mark.PictureSize.Width>80&&Math.Abs(mark.PictureSize.Width/mark.PictureSize.Height-80f/60)<.01,"dragging a corner enlarges the pasted image keeping proportion");
    frame=canvas.ScreenFrame(out knob);var middle=new PointF((frame[0].X+frame[2].X)/2,(frame[0].Y+frame[2].Y)/2);var right=new Point((int)middle.X+200,(int)Math.Round(middle.Y));
    Mouse(canvas,"Down",Point.Round(knob));Mouse(canvas,"Move",right);Mouse(canvas,"Up",right);
    Check(Math.Abs(mark.Angle-90)<1.5,"rotation handle turns the pasted image");Snapshot(editor,output,"editor-pasted-image.png");
    var before=mark.A;var inside=Point.Round(middle);var dragged=new Point(inside.X-30,inside.Y-20);
    Mouse(canvas,"Down",inside);Mouse(canvas,"Move",dragged);Mouse(canvas,"Up",dragged);
    Check(mark.A!=before,"dragging inside moves the pasted image");
    using(var full=doc.Render(null))Check(Same(full,canvas.Image),"partial repaints keep the editor image identical to a full render");
    Key(editor,Keys.Control|Keys.Z);Check(mark.A==before&&Math.Abs(mark.Angle-90)<1.5,"undo reverts only the move");
    Key(editor,Keys.Control|Keys.Z);Check(mark.Angle==0&&mark.PictureSize.Width>80,"undo reverts only the rotation");
    Key(editor,Keys.Control|Keys.Z);Check(mark.PictureSize==new SizeF(80,60),"undo reverts only the resize");
    Key(editor,Keys.Control|Keys.Z);Check(doc.Marks.Count==0,"undo removes the pasted image");
    Clipboard.Clear();
   }
  }
  // O editor redesenha só a área que muda; o resultado tem de ser idêntico a redesenhar tudo, inclusive com desfoque por cima.
  static void PartialRendering(Bitmap source){
   using(var doc=new Document(source)){
    var box=new Mark{Tool=Tool.Rectangle,A=new Point(60,60),B=new Point(200,160),Color=Color.Orange,Width=6,Filled=true};
    var blur=new Mark{Tool=Tool.Mosaic,A=new Point(150,100),B=new Point(330,260),Width=6};
    var text=new Mark{Tool=Tool.Text,A=new Point(90,200),B=new Point(90,200),Text="Prévia parcial",FontSize=28,Color=Color.Blue};
    doc.Add(box);doc.Add(blur);doc.Add(text);
    using(var frame=doc.Render(null)){
     var before=Rectangle.Inflate(Rectangle.Round(AnnotationGeometry.Bounds(box)),8,8);doc.Move(box,new Point(70,50));var after=Rectangle.Inflate(Rectangle.Round(AnnotationGeometry.Bounds(box)),8,8);
     var drawn=doc.RenderInto(frame,Rectangle.Union(before,after),null);
     using(var full=doc.Render(null))Check(Same(full,frame)&&drawn.Contains(Rectangle.FromLTRB(150,100,331,261)),"rendering only the changed region matches a full render, blur included");
    }
   }
  }
  // Imagem colada girada e redimensionada: desenho próprio, idêntico em trechos e inteiro, com cor e transparência corretas.
  static void PictureResampling(Bitmap source){
   foreach(var size in new[]{new SizeF(61,37),new SizeF(140,80),new SizeF(310,170)})
   using(var doc=new Document(source)){
    var picture=new Bitmap(140,80,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
    using(var g=Graphics.FromImage(picture))g.Clear(Color.FromArgb(255,20,120,220));
    for(int y=0;y<80;y++)for(int x=0;x<20;x++)picture.SetPixel(x,y,Color.FromArgb(0,0,0,0));
    var m=new Mark{Tool=Tool.Image,Picture=picture,A=new Point(200,150),PictureSize=size,Angle=23};
    doc.Add(m);
    using(var whole=doc.Render(null))using(var pieces=new Bitmap(source.Width,source.Height,System.Drawing.Imaging.PixelFormat.Format32bppArgb)){
     for(int y=0;y<source.Height;y+=37)for(int x=0;x<source.Width;x+=53)doc.RenderInto(pieces,new Rectangle(x,y,53,37),null);
     Check(Same(whole,pieces),"rotated and resized pasted image renders the same in pieces and whole ("+size.Width+"x"+size.Height+")");
     // Ponto à direita do centro, dentro da parte opaca da imagem; e ponto na faixa transparente, onde a captura aparece.
     var inside=PictureGeometry.ToWorld(m.A,m.Angle,new PointF(size.Width*.25f,0));var clear=PictureGeometry.ToWorld(m.A,m.Angle,new PointF(-size.Width*.45f,0));
     var c=whole.GetPixel((int)inside.X,(int)inside.Y);var under=source.GetPixel((int)clear.X,(int)clear.Y);var shown=whole.GetPixel((int)clear.X,(int)clear.Y);
     Check(Math.Abs(c.R-20)<=2&&Math.Abs(c.G-120)<=2&&Math.Abs(c.B-220)<=2&&c.A==255&&under.ToArgb()==shown.ToArgb(),"resampled pasted image keeps its color and its transparent parts ("+size.Width+"x"+size.Height+")");
    }
   }
  }
  // O trabalho dividido entre núcleos não pode deixar uma pintura entrar no meio (com bitmaps travados por LockBits).
  static void WorkersDoNotPump(){
   using(var form=new Form{ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new Point(-2000,-2000)}){
    form.Show();Application.DoEvents();
    int during=0;bool inside=false;form.Paint+=(s,e)=>{if(inside)during++;};
    int ui=System.Threading.Thread.CurrentThread.ManagedThreadId,total=0;
    for(int round=0;round<20;round++){
     form.Invalidate();inside=true;
     Workers.For(64,i=>{int ms=System.Threading.Thread.CurrentThread.ManagedThreadId==ui?1:15;var start=DateTime.UtcNow;while((DateTime.UtcNow-start).TotalMilliseconds<ms){}System.Threading.Interlocked.Increment(ref total);});
     inside=false;Application.DoEvents();
    }
    Check(during==0&&total==20*64,"work split across cores runs every item without letting a paint in mid-drawing");
   }
   bool thrown=false;
   try{Workers.For(100,i=>{if(i==57)throw new InvalidOperationException("falha");});}catch(InvalidOperationException e){thrown=e.Message=="falha";}
   Check(thrown,"an error inside split work reaches the caller");
  }
  static void BoxDownscale(){
   using(var source=new Bitmap(4,2,System.Drawing.Imaging.PixelFormat.Format32bppArgb))using(var target=new Bitmap(2,1,System.Drawing.Imaging.PixelFormat.Format32bppPArgb)){
    for(int y=0;y<2;y++){source.SetPixel(0,y,Color.Red);source.SetPixel(1,y,Color.Red);source.SetPixel(2,y,Color.White);source.SetPixel(3,y,Color.FromArgb(0,0,0,0));}
    Downscale.Box(source,target,new Rectangle(0,0,2,1),.5,.5);
    var red=target.GetPixel(0,0);var half=target.GetPixel(1,0);
    Check(red.ToArgb()==Color.Red.ToArgb()&&half.A>=127&&half.A<=128&&half.R>=254,"area-average downscale averages colors and keeps transparency");
   }
   using(var source=TestPicture(301,203))using(var whole=new Bitmap(111,75,System.Drawing.Imaging.PixelFormat.Format32bppPArgb))using(var pieces=new Bitmap(111,75,System.Drawing.Imaging.PixelFormat.Format32bppPArgb)){
    double sx=111/301.0,sy=75/203.0;
    Downscale.Box(source,whole,new Rectangle(0,0,111,75),sx,sy);
    Downscale.Box(source,pieces,new Rectangle(0,0,50,40),sx,sy);Downscale.Box(source,pieces,new Rectangle(50,0,61,40),sx,sy);Downscale.Box(source,pieces,new Rectangle(0,40,111,35),sx,sy);
    Check(Same(whole,pieces),"downscaling in pieces matches downscaling the whole image, without seams");
   }
  }
  static void DragSpeed(string output){
   using(var big=new Bitmap(5360,1440,System.Drawing.Imaging.PixelFormat.Format32bppArgb)){
    using(var g=Graphics.FromImage(big))using(var brush=new System.Drawing.Drawing2D.LinearGradientBrush(new Point(0,0),new Point(700,500),Color.SteelBlue,Color.Wheat))g.FillRectangle(brush,0,0,big.Width,big.Height);
    using(var home=new Home())using(var editor=new Editor(big,home)){
     editor.Show();editor.Size=new Size(1400,800);Application.DoEvents();var canvas=Find<Canvas>(editor);canvas.Refresh();
     ToolButton(editor,"Retângulo");Mouse(canvas,"Down",OnCanvas(canvas,new Point(800,300)));
     var clock=System.Diagnostics.Stopwatch.StartNew();
     for(int i=1;i<=30;i++){Mouse(canvas,"Move",OnCanvas(canvas,new Point(800+i*40,300+i*20)));canvas.Refresh();}
     double perFrame=clock.Elapsed.TotalMilliseconds/30;
     Mouse(canvas,"Up",OnCanvas(canvas,new Point(2000,900)));
     Console.WriteLine("OBSERVED drag frame on 5360x1440 capture: "+perFrame.ToString("0.0")+" ms");
     Check(perFrame<60,"dragging on a large capture repaints quickly");
     // Arrastar o objeto de baixo de uma pilha: ao soltar, a imagem da tela tem de ser igual à exportada (ordem das camadas inclusive).
     var doc=(Document)typeof(Editor).GetField("doc",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(editor);
     ToolButton(editor,"Elipse");Mouse(canvas,"Down",OnCanvas(canvas,new Point(1500,600)));Mouse(canvas,"Move",OnCanvas(canvas,new Point(2600,1200)));Mouse(canvas,"Up",OnCanvas(canvas,new Point(2600,1200)));
     Key(editor,Keys.V);var grab=OnCanvas(canvas,new Point(1000,400));Mouse(canvas,"Down",grab);
     clock.Restart();
     for(int i=1;i<=30;i++){Mouse(canvas,"Move",new Point(grab.X+i*8,grab.Y+i*4));canvas.Refresh();}
     double movePerFrame=clock.Elapsed.TotalMilliseconds/30;
     Mouse(canvas,"Up",new Point(grab.X+240,grab.Y+120));
     Console.WriteLine("OBSERVED move frame on 5360x1440 capture: "+movePerFrame.ToString("0.0")+" ms");
     Check(doc.Marks.Count==2&&doc.Marks[0].A!=new Point(800,300),"the bottom object of a stack can be dragged");
     using(var full=doc.Render(null))Check(Same(full,canvas.Image),"after a live drag the editor image matches the export, layer order included");
     Check(movePerFrame<60,"moving a large object on a large capture repaints quickly");
    }
   }
  }
  static void Editing(Bitmap source,string output){
   foreach(Tool tool in Enum.GetValues(typeof(Tool)))using(var doc=new Document(source)){
    var bottom=new Mark{Tool=Tool.Rectangle,A=new Point(70,70),B=new Point(270,220),Color=Color.Green,Width=4,Filled=true};
    var mark=new Mark{Tool=tool,A=new Point(100,100),B=new Point(240,180),Color=Color.Red,Width=5,Text="Anotação",FontSize=24,Number=1};mark.Points.Add(mark.A);mark.Points.Add(mark.B);Dress(mark);
    var top=new Mark{Tool=Tool.Ellipse,A=new Point(170,110),B=new Point(260,190),Color=Color.Blue,Width=4,Filled=true};doc.Add(bottom);doc.Add(top);
    using(var without=doc.Render(null)){
     doc.Undo();doc.Add(mark);doc.Add(top);
     using(var before=doc.Render(null)){
      Check(doc.Delete(mark)&&doc.Marks.Count==2,tool+" selected deletion removes only one annotation");
      using(var after=doc.Render(null))Check(Same(without,after),tool+" deletion restores pixels beneath object");
      doc.Undo();using(var undone=doc.Render(null))Check(doc.Marks[1]==mark&&Same(before,undone),tool+" deletion undo restores exact pixels and layer order");
      doc.Redo();using(var redone=doc.Render(null))Check(Same(without,redone),tool+" deletion redo restores pixels");
      doc.Undo();Check(!doc.Delete(new Mark())&&doc.CanRedo,tool+" missing-object deletion preserves redo");
     }
    }
   }
   using(var doc=new Document(source)){
    var mark=new Mark{Tool=Tool.Text,A=new Point(50,60),B=new Point(50,60),Text="Original",FontSize=24,Color=Color.Red};doc.Add(mark);
    using(var original=doc.Render(null)){
     doc.Move(mark,new Point(30,20));Point position=mark.A;
     Check(doc.EditText(mark,"Texto editado\nsegunda linha çã"),"text content can be edited with Unicode and line breaks");
     using(var edited=doc.Render(null)){
      Check(mark.A==position&&mark.FontSize==24&&mark.Color==Color.Red&&!Same(original,edited),"editing preserves text position and style");
      doc.Delete(mark);doc.Undo();using(var restored=doc.Render(null))Check(Same(edited,restored),"deletion undo restores edited text");
      doc.Undo();Check(mark.Text=="Original"&&mark.A==position,"text edit undo is separate from movement");
      Check(!doc.EditText(mark,"Original")&&!doc.EditText(mark," \r\n ")&&!doc.EditText(new Mark{Tool=Tool.Text},"absent")&&doc.CanRedo,"unchanged, blank and missing-object edits preserve redo");
      doc.Undo();using(var restored=doc.Render(null))Check(Same(original,restored),"mixed edit and move undo restores original text pixels");
      doc.Undo();Check(doc.Marks.Count==0,"mixed history can undo text creation");
      doc.Redo();doc.Redo();doc.Redo();using(var restored=doc.Render(null))Check(Same(edited,restored),"mixed history redo restores edited and moved text pixels");
      doc.EditText(mark,"Nova edição");Check(!doc.CanRedo,"new text edit invalidates deletion redo");
     }
    }
    var shape=new Mark{Tool=Tool.Rectangle};doc.Add(shape);Check(!doc.EditText(shape,"invalid"),"text editing rejects shapes");doc.Undo();doc.Delete(mark);Check(!doc.CanRedo,"new deletion invalidates redo branch");
    var styled=new Mark{Tool=Tool.Text,Text="a",A=new Point(5,5),Color=Color.Black,FontFamily="Segoe UI",FontSize=20};doc.Add(styled);Check(doc.EditTextStyle(styled,"b",Color.Red,"Arial",32,true,styled.A)&&styled.Text=="b"&&styled.Color==Color.Red&&styled.FontFamily=="Arial"&&styled.FontSize==32&&styled.Bold,"text style (color, font, size, bold) is editable");doc.Undo();Check(styled.Text=="a"&&styled.Color==Color.Black&&styled.FontFamily=="Segoe UI"&&styled.FontSize==20&&!styled.Bold,"single undo restores the whole text style");doc.Undo();
   }
   using(var home=new Home())using(var editor=new Editor(source,home)){
    editor.Show();Application.DoEvents();var canvas=Find<Canvas>(editor);
    var doc=(Document)typeof(Editor).GetField("doc",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(editor);
    ToolButton(editor,"Texto");
    TextModal(()=>Mouse(canvas,"Down",OnCanvas(canvas,new Point(100,100))),dialog=>{dialog.Box.Text="Texto original";dialog.Confirm();});
    Check(doc.Marks.Count==1,"text creation still works through dialog");var mark=doc.Marks[0];Point position=mark.A;
    Key(editor,Keys.V);Point hit=OnCanvas(canvas,new Point(110,110));Mouse(canvas,"Down",hit);Mouse(canvas,"Up",hit);
    var editButton=Find<Button>(editor,"Editar texto");Check(editButton.Visible&&Find<Button>(editor,"Excluir (Del)").Visible,"text selection exposes edit and delete actions");
    Mouse(canvas,"Down",hit);
    TextModal(()=>Mouse(canvas,"DoubleClick",hit),dialog=>{
     Check(dialog.Value=="Texto original"&&!canvas.Capture,"double click prefills text and releases mouse capture");
     dialog.Box.Text="Texto editado\r\ncom duas linhas";Check(mark.Text=="Texto editado\r\ncom duas linhas","edits show live on the annotation while typing");
     using(var image=new Bitmap(dialog.Width,dialog.Height)){dialog.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));image.Save(Path.Combine(output,"text-edit-dialog.png"));}
     dialog.Confirm();
    });Mouse(canvas,"Up",hit);
    Check(doc.Marks.Count==1&&mark.Text=="Texto editado\r\ncom duas linhas"&&mark.A==position,"double click edits in place without duplicate object or movement");
    Check(canvas.SelectedBounds.HasValue&&canvas.Focused,"editing preserves selection and returns keyboard focus to canvas");
    string path=Path.Combine(output,"edited-text-export.png");doc.Save(path);using(var saved=new Bitmap(path))Check(Same(saved,canvas.Image),"edited text export matches preview without selection decoration");
    Key(editor,Keys.Control|Keys.Z);Check(mark.Text=="Texto original","editor Ctrl+Z restores previous text");
    TextModal(()=>editButton.PerformClick(),dialog=>{dialog.Box.Text="cancelar esta alteração";dialog.Cancel();});
    Check(mark.Text=="Texto original"&&doc.CanRedo,"canceling text edit changes neither object nor redo history");
    TextModal(()=>editButton.PerformClick(),dialog=>{dialog.Confirm();});
    Check(doc.CanRedo,"saving unchanged text preserves redo history");
    TextModal(()=>editButton.PerformClick(),dialog=>{dialog.Box.Text=" \r\n ";Check(!dialog.CanConfirm,"blank text disables save instead of deleting object");dialog.Cancel();});
    Key(editor,Keys.Control|Keys.Y);Check(mark.Text.StartsWith("Texto editado"),"editor redo restores edited text after canceled dialogs");
    editor.Size=editor.MinimumSize;Application.DoEvents();using(var image=new Bitmap(editor.Width,editor.Height)){editor.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));image.Save(Path.Combine(output,"editor-text-selected.png"));}
    using(var input=new TextBox{Text="123",Location=new Point(220,100)}){editor.Controls.Add(input);input.BringToFront();input.Focus();Key(editor,Keys.Delete);Check(doc.Marks.Count==1,"Delete does not remove annotation while a text input has focus");editor.Controls.Remove(input);}
    canvas.Focus();hit=OnCanvas(canvas,new Point(110,110));Mouse(canvas,"Down",hit);Mouse(canvas,"Move",OnCanvas(canvas,new Point(150,140)));Key(editor,Keys.Delete);
    Check(doc.Marks.Count==0&&!canvas.SelectedBounds.HasValue&&!canvas.Capture&&Same(source,canvas.Image),"Del cancels drag and removes selected text and selection contour");
    Check(!editButton.Visible&&!Find<Button>(editor,"Excluir (Del)").Visible,"deletion clears contextual object actions");
    Key(editor,Keys.Delete);Key(editor,Keys.Control|Keys.Z);Check(doc.Marks.Count==1&&mark.A==position&&mark.Text.StartsWith("Texto editado"),"single undo restores deleted text without committing pending drag");
    Key(editor,Keys.Control|Keys.Y);Check(doc.Marks.Count==0,"editor redo repeats deletion");
    ToolButton(editor,"Retângulo");Mouse(canvas,"Down",OnCanvas(canvas,new Point(80,80)));Mouse(canvas,"Up",OnCanvas(canvas,new Point(220,180)));Key(editor,Keys.V);hit=OnCanvas(canvas,new Point(110,110));Mouse(canvas,"Down",hit);Mouse(canvas,"Up",hit);
    Check(!editButton.Visible,"shape selection hides text editing action");Find<Button>(editor,"Excluir (Del)").PerformClick();Check(doc.Marks.Count==0,"delete button removes selected shape");Key(editor,Keys.Control|Keys.Z);
    Mouse(canvas,"Down",hit);Mouse(canvas,"Up",hit);Key(editor,Keys.Delete);Check(doc.Marks.Count==0,"Del also removes selected non-text object");
   }
  }
  static void SidebarFlow(Bitmap source,string output){
   using(var home=new Home())using(var editor=new Editor(source,home)){
    editor.Show();editor.Size=editor.MinimumSize;Application.DoEvents();var canvas=Find<Canvas>(editor);
    ToolButton(editor,"Linha");Mouse(canvas,"Down",OnCanvas(canvas,new Point(80,100)));Mouse(canvas,"Up",OnCanvas(canvas,new Point(280,240)));
    var doc=(Document)typeof(Editor).GetField("doc",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(editor);var mark=doc.Marks[0];var original=mark.A;
    using(var before=doc.Render(null)){
     Snapshot(editor,output,"editor-toolbar-only.png");Snapshot(editor,output,"editor-style-popover.png");
     using(var after=doc.Render(null))Check(Same(before,after)&&mark.A==original,"style popover toggles preserve annotations and exported pixels");
    }
    Check(Find<NumberField>(editor).Visible,"style popover shows numeric inputs for the active tool");
    var row=(Control)typeof(Editor).GetField("optionsRow",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(editor);int imageTop=canvas.View.Top;
    Check(row.Visible,"options bar shows while a drawing tool is active");
    Key(editor,Keys.V);Check(!row.Visible&&canvas.View.Top==imageTop,"options bar hides in move mode with nothing selected, without shifting the image");
    Point hit=OnCanvas(canvas,new Point(180,170));Mouse(canvas,"Down",hit);Mouse(canvas,"Up",hit);Check(canvas.SelectedBounds.HasValue,"object remains selectable after repeated panel layout changes");
    Check(row.Visible&&canvas.View.Top==imageTop,"options bar returns when an object is selected");
    Find<Button>(editor,"Excluir (Del)").PerformClick();Check(doc.Marks.Count==0,"style popover deletes the selected object");Check(!row.Visible,"options bar hides again after the selected object is deleted");Key(editor,Keys.Control|Keys.Z);Check(doc.Marks.Count==1,"collapsed-rail deletion can be undone");
    ToolButton(editor,"Texto");TextModal(()=>Mouse(canvas,"Down",OnCanvas(canvas,new Point(350,80))),dialog=>{dialog.Box.Text="Texto";dialog.Confirm();});Key(editor,Keys.V);
    hit=OnCanvas(canvas,new Point(360,90));Mouse(canvas,"Down",hit);Mouse(canvas,"Up",hit);
    TextModal(()=>Find<Button>(editor,"Editar texto").PerformClick(),dialog=>{dialog.Box.Text="Texto atualizado";dialog.Confirm();});
    Check(doc.Marks[1].Text=="Texto atualizado"&&canvas.SelectedBounds.HasValue,"collapsed property rail edits text while preserving selection");Snapshot(editor,output,"editor-panels-text-selected.png");
   }
  }
  // Camadas no documento: nomes, ordem, ocultar e travar, com desfazer; o desfoque age só no que está abaixo dele.
  static void LayerChecks(Bitmap source){
   using(var doc=new Document(source)){
    var a=new Mark{Tool=Tool.Rectangle,A=new Point(60,60),B=new Point(220,180),Color=Color.Orange,Width=6,Filled=true};
    var b=new Mark{Tool=Tool.Ellipse,A=new Point(140,100),B=new Point(300,240),Color=Color.FromArgb(255,30,90,200),Width=6,Filled=true};
    var c=new Mark{Tool=Tool.Rectangle,A=new Point(400,60),B=new Point(500,160),Color=Color.Green,Width=4};
    var t=new Mark{Tool=Tool.Text,A=new Point(20,300),B=new Point(20,300),Text="Olá camadas\nsegunda linha",FontSize=24,Color=Color.Blue};
    doc.Add(a);doc.Add(b);doc.Add(c);doc.Add(t);
    Check(Layers.Name(a)=="Retângulo 1"&&Layers.Name(b)=="Elipse 1"&&Layers.Name(c)=="Retângulo 2"&&Layers.Name(t)=="Olá camadas","layers are named by kind and creation order, text by its first line");
    var overlap=new Point(180,140);
    using(var before=doc.Render(null)){
     Check(before.GetPixel(overlap.X,overlap.Y).ToArgb()==b.Color.ToArgb(),"the newer layer covers the older one");
     Check(doc.Reorder(a,doc.Marks.Count-1)&&doc.Marks[doc.Marks.Count-1]==a,"a layer can be brought to the front");
     using(var front=doc.Render(null))Check(front.GetPixel(overlap.X,overlap.Y).ToArgb()==Color.Orange.ToArgb(),"the layer brought to the front covers the others");
     doc.Undo();using(var undone=doc.Render(null))Check(doc.Marks[0]==a&&Same(before,undone),"undo restores the layer order and the exact pixels");
     doc.Redo();Check(doc.Marks[3]==a,"redo repeats the new order");doc.Undo();
     Check(!doc.Reorder(a,0)&&!doc.Reorder(a,-5),"moving a layer to where it already is records nothing");
    }
    using(var withAll=doc.Render(null)){
     Check(doc.SetHidden(c,true),"a layer can be hidden");
     using(var hidden=doc.Render(null)){doc.Delete(c);using(var without=doc.Render(null))Check(Same(hidden,without),"a hidden layer is left out of the image as if deleted");doc.Undo();}
     Check(doc.HitTest(new Point(400,100),2)==null,"a hidden layer cannot be clicked");
     doc.Undo();using(var shown=doc.Render(null))Check(!c.Hidden&&Same(withAll,shown),"undo shows the layer again with the exact pixels");
    }
    var inside=new Point(280,200);
    Check(doc.HitTest(inside,2)==b&&doc.SetLocked(b,true)&&doc.HitTest(inside,2)==null,"a click passes through a locked layer");
    doc.Undo();Check(!b.Locked&&doc.HitTest(inside,2)==b,"undo unlocks the layer");
   }
   using(var doc=new Document(source)){
    var line=new Mark{Tool=Tool.Line,A=new Point(310,262),B=new Point(470,262),Color=Color.Black,Width=2};
    var blur=new Mark{Tool=Tool.Mosaic,A=new Point(300,250),B=new Point(480,380),Width=6};
    doc.Add(line);doc.Add(blur);
    using(var above=doc.Render(null)){
     doc.Reorder(blur,0);
     using(var below=doc.Render(null))Check(above.GetPixel(400,262).ToArgb()!=Color.Black.ToArgb()&&below.GetPixel(400,262).ToArgb()==Color.Black.ToArgb(),"blur affects only the layers below it");
    }
   }
   LayerOptionChecks(source);
  }
  // Cor esperada de uma camada com opacidade sobre o que está embaixo, com folga de arredondamento.
  static bool Blend(Color actual,Color under,Color over,double opacity,int tolerance){
   Func<int,int,int> mix=(u,o)=>(int)Math.Round(u+(o-u)*opacity);
   return Math.Abs(actual.R-mix(under.R,over.R))<=tolerance&&Math.Abs(actual.G-mix(under.G,over.G))<=tolerance&&Math.Abs(actual.B-mix(under.B,over.B))<=tolerance;
  }
  // Etapa 2 das camadas: opacidade, nome próprio e cópia (Ctrl+J).
  static void LayerOptionChecks(Bitmap source){
   using(var doc=new Document(source)){
    var a=new Mark{Tool=Tool.Rectangle,A=new Point(60,60),B=new Point(220,180),Color=Color.FromArgb(255,200,40,40),Width=6,Filled=true};
    doc.Add(a);
    var spot=new Point(140,120);var under=source.GetPixel(spot.X,spot.Y);
    using(var full=doc.Render(null)){
     Check(a.Opacity==100&&full.GetPixel(spot.X,spot.Y).ToArgb()==a.Color.ToArgb(),"a new layer starts at 100% opacity");
     Check(doc.SetOpacity(a,50),"the opacity of a layer can be changed");
     using(var half=doc.Render(null))Check(Blend(half.GetPixel(spot.X,spot.Y),under,a.Color,.5,2),"a layer at 50% shows half of what is below it, in the export too");
     Check(doc.SetOpacity(a,40)&&a.Opacity==40,"opacity changes in a row are applied");
     doc.Undo();using(var undone=doc.Render(null))Check(a.Opacity==100&&Same(full,undone),"one undo reverts a run of opacity changes on the same layer");
     doc.Redo();Check(a.Opacity==40,"redo reapplies the last opacity of the run");
     int merge=Document.MergeMilliseconds;Document.MergeMilliseconds=0;
     try{doc.SetOpacity(a,30);doc.Undo();Check(a.Opacity==40,"a later opacity change has its own undo");}finally{Document.MergeMilliseconds=merge;}
     Check(!doc.SetOpacity(a,40),"setting the same opacity records nothing");
     doc.SetOpacity(a,0);
     using(var none=doc.Render(null))Check(Same(none,source)&&doc.HitTest(spot,2)==null,"a layer at 0% leaves the image untouched and cannot be clicked");
     doc.SetOpacity(a,100);
    }
    // Etapa: o número continua cobrindo o círculo (a camada inteira fica translúcida, não cada parte dela).
    var step=new Mark{Tool=Tool.Step,A=new Point(420,140),B=new Point(420,140),Number=doc.NextStep,FontSize=40,Color=Color.Crimson,TextColor=Color.White};
    doc.Add(step);
    Point digit=Point.Empty;
    using(var solid=doc.Render(null))for(int y=110;y<170&&digit==Point.Empty;y++)for(int x=400;x<440;x++){var c=solid.GetPixel(x,y);if(c.R==255&&c.G==255&&c.B==255){digit=new Point(x,y);break;}}
    doc.SetOpacity(step,50);
    using(var faded=doc.Render(null))Check(digit!=Point.Empty&&Blend(faded.GetPixel(digit.X,digit.Y),source.GetPixel(digit.X,digit.Y),Color.White,.5,3),"a translucent step keeps its number over the circle");
    // Imagem colada no tamanho original e redimensionada.
    using(var picture=TestPicture(80,60)){
     var exact=new Mark{Tool=Tool.Image,Picture=(Bitmap)picture.Clone(),A=new Point(120,300),B=new Point(120,300),PictureSize=new SizeF(80,60),Opacity=50};
     var scaled=new Mark{Tool=Tool.Image,Picture=(Bitmap)picture.Clone(),A=new Point(320,300),B=new Point(320,300),PictureSize=new SizeF(160,120),Opacity=50};
     doc.Add(exact);doc.Add(scaled);
     using(var image=doc.Render(null)){
      var origin=PictureGeometry.ExactOrigin(exact);
      Check(Blend(image.GetPixel(origin.X+40,origin.Y+30),source.GetPixel(origin.X+40,origin.Y+30),picture.GetPixel(40,30),.5,2),"a pasted image at 50% blends with what is below");
      Check(Blend(image.GetPixel(320,300),source.GetPixel(320,300),picture.GetPixel(40,30),.5,10),"a resized pasted image at 50% blends with what is below");
     }
    }
    // Nome próprio, com desfazer; vazio volta ao automático.
    Check(doc.Rename(a,"Cartão de destaque")&&Layers.Name(a)=="Cartão de destaque","a layer can be renamed");
    doc.Undo();Check(Layers.Name(a)=="Retângulo 1","undo restores the automatic name");
    doc.Redo();Check(!doc.Rename(a,"  Cartão de destaque  ")&&doc.Rename(a,"   ")&&Layers.Name(a)=="Retângulo 1","an empty name brings back the automatic one");
    // Cópia logo acima, no mesmo lugar e com as mesmas propriedades.
    doc.SetOpacity(a,70);int index=doc.Marks.IndexOf(a),before=doc.Marks.Count;
    var copy=doc.Duplicate(a);
    Check(copy!=null&&copy!=a&&doc.Marks.IndexOf(copy)==index+1&&copy.A==a.A&&copy.B==a.B&&copy.Opacity==70&&Layers.Name(copy)=="Retângulo 1 cópia","duplicating puts an identical copy right above the layer");
    copy.Translate(new Point(5,5));Check(a.A==new Point(60,60),"the copy moves on its own");
    doc.Undo();Check(doc.Marks.Count==before&&!doc.Marks.Contains(copy),"undo removes the copy");
    var second=doc.Duplicate(step);Check(second.Number==step.Number+1&&Layers.Name(second)=="Etapa "+second.Number,"a duplicated step takes the next number");
    var image2=doc.Marks[doc.Marks.Count-2];var picCopy=doc.Duplicate(image2);
    Check(picCopy.Picture==image2.Picture&&Layers.Name(picCopy)=="Imagem colada 1 cópia","a duplicated pasted image shares the picture");
   }
  }
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern short VkKeyScan(char ch);
  static object Private(object target,string name){return target.GetType().GetField(name,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(target);}
  // Painel Camadas no editor: seleção nos dois sentidos, olho, cadeado, arrastar para reordenar, atalhos e F7.
  static void LayersFlow(Bitmap source,string output){
   using(var home=new Home())using(var editor=new Editor(source,home)){
    editor.Show();Application.DoEvents();
    var canvas=Find<Canvas>(editor);var panel=Find<LayersPanel>(editor);var doc=(Document)Private(editor,"doc");
    bool startedHidden=!panel.Visible;
    if(startedHidden)Key(editor,Keys.F7);
    Application.DoEvents();
    Check(panel.Visible&&canvas.RightInset>0&&canvas.View.Right<=panel.Left,"layers panel sits to the right of the image without covering it");
    ToolButton(editor,"Retângulo");Mouse(canvas,"Down",OnCanvas(canvas,new Point(60,60)));Mouse(canvas,"Up",OnCanvas(canvas,new Point(220,180)));
    ToolButton(editor,"Elipse");Mouse(canvas,"Down",OnCanvas(canvas,new Point(140,100)));Mouse(canvas,"Up",OnCanvas(canvas,new Point(300,240)));
    var rect=doc.Marks[0];var ellipse=doc.Marks[1];
    var list=(Control)Private(panel,"list");
    int rowHeight=(int)Math.Round(44*list.DeviceDpi/96f);
    Func<int,int> rowY=row=>row*rowHeight+rowHeight/2;
    Func<Mark,int> rowOf=m=>doc.Marks.Count-1-doc.Marks.IndexOf(m);
    int eyeX=(int)Math.Round(18*list.DeviceDpi/96f),lockX=list.Width-(int)Math.Round(22*list.DeviceDpi/96f),nameX=list.Width/2;
    Mouse(list,"Down",new Point(nameX,rowY(rowOf(rect))));Mouse(list,"Up",new Point(nameX,rowY(rowOf(rect))));
    Check(Private(editor,"selectedMark")==rect&&canvas.SelectedBounds.HasValue,"clicking a layer selects its object in the image");
    var hit=OnCanvas(canvas,new Point(280,200));Mouse(canvas,"Down",hit);Mouse(canvas,"Up",hit);
    Check(Private(list,"selected")==ellipse,"selecting an object in the image highlights its layer");
    Mouse(list,"Down",new Point(eyeX,rowY(rowOf(ellipse))));
    using(var export=doc.Render(null))Check(ellipse.Hidden&&Same(export,canvas.Image)&&!canvas.SelectedBounds.HasValue,"the eye hides the layer in the editor and in the export");
    Mouse(canvas,"Down",hit);Mouse(canvas,"Up",hit);Check(Private(editor,"selectedMark")!=ellipse,"a hidden layer cannot be picked in the image");
    Key(editor,Keys.Control|Keys.Z);
    using(var export=doc.Render(null))Check(!ellipse.Hidden&&Same(export,canvas.Image),"undo shows the hidden layer again");
    Mouse(list,"Down",new Point(lockX,rowY(rowOf(rect))));
    Mouse(list,"Down",new Point(nameX,rowY(rowOf(rect))));Mouse(list,"Up",new Point(nameX,rowY(rowOf(rect))));
    var where=rect.A;Key(editor,Keys.Right);Key(editor,Keys.Delete);
    var options=(Control)Private(editor,"optionsRow");
    Check(rect.Locked&&doc.Marks.Contains(rect)&&rect.A==where&&canvas.SelectedBounds.HasValue&&!options.Visible,"a locked layer stays selectable but cannot be moved or deleted, and the empty options bar hides");
    Mouse(list,"Down",new Point(lockX,rowY(rowOf(rect))));Check(!rect.Locked,"the padlock unlocks the layer");
    int top=rowY(0);Mouse(list,"Down",new Point(nameX,top));Mouse(list,"Move",new Point(nameX,top+rowHeight/2));Mouse(list,"Move",new Point(nameX,2*rowHeight));Mouse(list,"Up",new Point(nameX,2*rowHeight));
    using(var export=doc.Render(null))Check(doc.Marks[0]==ellipse&&doc.Marks[1]==rect&&Same(export,canvas.Image),"dragging a layer in the panel changes the order in the image");
    Key(editor,Keys.Control|Keys.Z);Check(doc.Marks[0]==rect,"undo restores the order changed by dragging");
    short scan=VkKeyScan(']');
    if(scan!=-1&&(scan&0xFF00)==0){
     Keys close=(Keys)(scan&0xFF);
     Mouse(list,"Down",new Point(nameX,rowY(rowOf(rect))));Mouse(list,"Up",new Point(nameX,rowY(rowOf(rect))));
     Key(editor,Keys.Control|close);Check(doc.Marks[1]==rect,"Ctrl+] brings the selected layer up");
     Key(editor,Keys.Control|Keys.Z);Check(doc.Marks[0]==rect,"undo restores the order changed by the shortcut");
    }else Console.WriteLine("SKIPPED Ctrl+] shortcut: the keyboard layout needs Shift for ]");
    LayerOptionsFlow(output,editor,doc,canvas,panel,list,rect,nameX,lockX,rowY,rowOf);
    // Painel com várias camadas, uma oculta e uma travada (o DrawToBitmap do editor inteiro não desenha o que fica por cima da imagem).
    doc.Add(new Mark{Tool=Tool.Text,A=new Point(330,40),B=new Point(330,40),Text="Título da composição",FontSize=26,Color=Color.White});
    doc.Add(new Mark{Tool=Tool.Step,A=new Point(420,200),B=new Point(420,200),Number=doc.NextStep,FontSize=20,Color=Color.Crimson,TextColor=Color.White,Opacity=60});
    doc.Add(new Mark{Tool=Tool.Mosaic,A=new Point(480,260),B=new Point(600,360),Width=6});
    using(var picture=TestPicture(160,90))doc.Add(new Mark{Tool=Tool.Image,Picture=(Bitmap)picture.Clone(),A=new Point(520,120),B=new Point(520,120),PictureSize=new SizeF(160,90),Angle=-8,Name="Logo do cliente"});
    doc.SetHidden(ellipse,true);doc.SetLocked(rect,true);
    typeof(Editor).GetMethod("Changed",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(editor,null);
    Mouse(list,"Down",new Point(nameX,rowY(2)));Mouse(list,"Up",new Point(nameX,rowY(2)));
    Application.DoEvents();
    using(var image=new Bitmap(panel.Width,panel.Height)){panel.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));image.Save(Path.Combine(output,"editor-layers-panel.png"));}
    Snapshot(editor,output,"editor-layers.png");
    int narrow=canvas.View.Width;Key(editor,Keys.F7);Application.DoEvents();
    Check(!panel.Visible&&canvas.RightInset==0&&canvas.View.Width>=narrow,"F7 hides the layers panel and the image takes the space");
    Key(editor,Keys.F7);Application.DoEvents();Check(panel.Visible,"F7 shows the layers panel again");
    if(startedHidden)Key(editor,Keys.F7);
   }
  }
  static void Invoke(Control target,string method,object argument){target.GetType().GetMethod(method,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.FlattenHierarchy).Invoke(target,new[]{argument});}
  static Bitmap Frame(Control control){var image=new Bitmap(control.Width,control.Height);control.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));return image;}
  // Etapa 2 no editor: régua e campo de opacidade, renomear (duplo clique, F2), duplicar (Ctrl+J e botão) e arraste translúcido.
  static void LayerOptionsFlow(string output,Editor editor,Document doc,Canvas canvas,LayersPanel panel,Control list,Mark rect,int nameX,int lockX,Func<int,int> rowY,Func<Mark,int> rowOf){
   Mouse(list,"Down",new Point(nameX,rowY(rowOf(rect))));Mouse(list,"Up",new Point(nameX,rowY(rowOf(rect))));
   var slider=(Control)Private(panel,"slider");var field=(NumberField)Private(panel,"opacityField");
   Check(slider.Enabled&&field.Enabled&&field.Value==100,"the opacity of the selected layer shows in the panel");
   field.Value=40;Application.DoEvents();
   using(var export=doc.Render(null))Check(rect.Opacity==40&&(int)slider.GetType().GetProperty("Value",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(slider)==40&&Same(export,canvas.Image),"typing an opacity changes the layer in the image and moves the slider");
   Mouse(slider,"Down",new Point(slider.Width/2,slider.Height/2));Mouse(slider,"Up",new Point(slider.Width/2,slider.Height/2));
   Check(rect.Opacity>=45&&rect.Opacity<=55&&field.Value==rect.Opacity,"clicking the middle of the slider sets about 50% and updates the field");
   Key(editor,Keys.Control|Keys.Z);Check(rect.Opacity==100&&field.Value==100,"one undo reverts the opacity adjustments");
   Mouse(list,"Down",new Point(lockX,rowY(rowOf(rect))));Application.DoEvents();
   Check(!slider.Enabled&&!field.Enabled,"a locked layer cannot change opacity");
   Mouse(list,"Down",new Point(lockX,rowY(rowOf(rect))));
   // Arraste de uma camada translúcida: o quadro ao vivo já mostra a transparência, igual ao resultado final.
   field.Value=50;
   Point grab=OnCanvas(canvas,new Point(80,70)),probe=OnCanvas(canvas,new Point(100,90));
   Mouse(canvas,"Down",grab);Mouse(canvas,"Move",new Point(grab.X+4,grab.Y+3));Mouse(canvas,"Move",new Point(grab.X+8,grab.Y+6));
   Color live;using(var frame=Frame(canvas))live=frame.GetPixel(probe.X,probe.Y);
   Mouse(canvas,"Up",new Point(grab.X+8,grab.Y+6));Application.DoEvents();
   Color done;using(var frame=Frame(canvas))done=frame.GetPixel(probe.X,probe.Y);
   Check(Math.Abs(live.R-done.R)<=12&&Math.Abs(live.G-done.G)<=12&&Math.Abs(live.B-done.B)<=12&&rect.Opacity==50,"a translucent layer looks the same while dragged and after");
   Key(editor,Keys.Control|Keys.Z);Key(editor,Keys.Control|Keys.Z);
   // Renomear com duplo clique: Enter confirma.
   int count=doc.Marks.Count;
   Mouse(list,"Down",new Point(nameX,rowY(rowOf(rect))));Mouse(list,"DoubleClick",new Point(nameX,rowY(rowOf(rect))));
   var box=Private(list,"nameBox") as TextBox;
   Check(box!=null&&box.Text=="Retângulo 1"&&panel.Renaming,"double-clicking a layer opens its name for editing");
   Key(editor,Keys.Control|Keys.Z);Check(doc.Marks.Count==count&&panel.Renaming,"while renaming, the editor shortcuts stay out of the way");
   using(var image=Frame(panel))image.Save(Path.Combine(output,"editor-layers-rename.png"));
   box.Text="Cartão";Invoke(box,"OnKeyDown",new KeyEventArgs(Keys.Enter));Application.DoEvents();
   Check(Layers.Name(rect)=="Cartão"&&!panel.Renaming,"Enter gives the layer the typed name");
   Key(editor,Keys.F2);box=Private(list,"nameBox") as TextBox;
   Check(box!=null&&box.Text=="Cartão","F2 renames the selected layer");
   box.Text="Outro";Invoke(box,"OnKeyDown",new KeyEventArgs(Keys.Escape));Application.DoEvents();
   Check(Layers.Name(rect)=="Cartão"&&!panel.Renaming,"Esc keeps the previous name");
   Key(editor,Keys.Control|Keys.Z);Check(Layers.Name(rect)=="Retângulo 1","undo restores the name");
   // Duplicar: Ctrl+J e o botão do painel.
   int index=doc.Marks.IndexOf(rect);
   Key(editor,Keys.Control|Keys.J);
   var copy=(Mark)Private(editor,"selectedMark");
   using(var export=doc.Render(null))Check(doc.Marks.Count==count+1&&copy!=rect&&doc.Marks.IndexOf(copy)==index+1&&copy.A==rect.A&&Layers.Name(copy)=="Retângulo 1 cópia"&&Same(export,canvas.Image),"Ctrl+J duplicates the layer right above it and selects the copy");
   StripButton(panel,"Duplicar camada (Ctrl+J)").PerformClick();
   Check(doc.Marks.Count==count+2&&Layers.Name((Mark)Private(editor,"selectedMark"))=="Retângulo 1 cópia cópia","the panel button duplicates too");
   Key(editor,Keys.Control|Keys.Z);Key(editor,Keys.Control|Keys.Z);
   using(var export=doc.Render(null))Check(doc.Marks.Count==count&&Same(export,canvas.Image),"undo removes the copies");
  }
  // DrawToBitmap da janela desenha a imagem por cima da barra, das opções e do painel Camadas; eles são desenhados depois, cada um no seu lugar.
  static void Snapshot(Editor editor,string output,string name){
   Application.DoEvents();
   using(var image=new Bitmap(editor.Width,editor.Height)){
    editor.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));
    var client=editor.PointToScreen(Point.Empty);var offset=new Point(client.X-editor.Left,client.Y-editor.Top);
    for(int i=editor.Controls.Count-1;i>=0;i--){var c=editor.Controls[i];if(c is Canvas||!c.Visible||c.Width<1||c.Height<1)continue;c.DrawToBitmap(image,new Rectangle(c.Left+offset.X,c.Top+offset.Y,c.Width,c.Height));}
    image.Save(Path.Combine(output,name));
   }
  }
  static void Movement(Bitmap source,string output){
   foreach(Tool tool in Enum.GetValues(typeof(Tool)))using(var doc=new Document(source)){
    var mark=new Mark{Tool=tool,A=new Point(100,100),B=new Point(240,180),Color=Color.FromArgb(200,230,50,70),Width=5,Text="Texto\nem duas linhas",FontSize=24,Number=1};mark.Points.Add(mark.A);mark.Points.Add(new Point(160,140));mark.Points.Add(mark.B);Dress(mark);doc.Add(mark);
    Point hit=tool==Tool.Text?new Point(110,110):tool==Tool.Step?mark.A:new Point(170,140);
    Check(doc.HitTest(hit,6)==mark,tool+" can be selected");
    var delta=new Point(35,25);var moved=mark.Translated(delta);
    using(var original=doc.Render(null))using(var preview=doc.Render(null,mark,moved)){
     Check(mark.A==new Point(100,100)&&mark.Points[0]==mark.A,tool+" drag preview does not mutate committed geometry");
     Check(doc.Move(mark,delta),tool+" move commits");
     using(var committed=doc.Render(null)){
      Check(!Same(original,committed)&&Same(preview,committed),tool+" committed pixels match drag preview");
      doc.Undo();using(var undone=doc.Render(null))Check(Same(original,undone),tool+" undo restores position and pixels");
      Check(!doc.Move(mark,Point.Empty)&&doc.CanRedo,tool+" zero movement preserves redo");
      doc.Redo();using(var redone=doc.Render(null))Check(Same(committed,redone),tool+" redo restores moved pixels");
      doc.Undo();doc.Undo();Check(doc.Marks.Count==0,tool+" move and creation undo independently");doc.Redo();doc.Redo();using(var restored=doc.Render(null))Check(Same(committed,restored),tool+" mixed creation/movement redo restores image");
     }
    }
    doc.Move(mark,new Point(10000,10000));RectangleF bounds=AnnotationGeometry.Bounds(mark);Check(bounds.Right<=source.Width&&bounds.Bottom<=source.Height,tool+" cannot be dragged beyond right/bottom bounds");
    doc.Move(mark,new Point(-10000,-10000));bounds=AnnotationGeometry.Bounds(mark);Check(bounds.Left>=0&&bounds.Top>=0,tool+" cannot be dragged beyond left/top bounds");
   }
   using(var doc=new Document(source)){
    var bottom=new Mark{Tool=Tool.Rectangle,A=new Point(80,80),B=new Point(200,200),Color=Color.Red,Width=4,Filled=true};var top=new Mark{Tool=Tool.Rectangle,A=new Point(120,100),B=new Point(260,240),Color=Color.Blue,Width=4,Filled=true};doc.Add(bottom);doc.Add(top);
    Check(doc.HitTest(new Point(150,150),4)==top,"overlapping objects select the topmost annotation");doc.Move(bottom,new Point(20,20));using(var b=doc.Render(null))Check(b.GetPixel(150,150).ToArgb()==Color.Blue.ToArgb(),"moving preserves layer order");
    doc.Undo();doc.Move(bottom,new Point(10,10));Check(!doc.CanRedo,"new move invalidates redo branch");
    var line=new Mark{Tool=Tool.Line,A=new Point(20,20),B=new Point(80,80),Width=2};Check(!AnnotationGeometry.Hit(line,new Point(20,80),3),"line hit test excludes empty corners of bounding box");
   }
   using(var home=new Home())using(var editor=new Editor(source,home)){
    editor.Show();Application.DoEvents();Canvas canvas=null;foreach(Control c in editor.Controls)if(c is Canvas)canvas=(Canvas)c;
    var doc=(Document)typeof(Editor).GetField("doc",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(editor);
    ToolButton(editor,"Retângulo");Mouse(canvas,"Down",OnCanvas(canvas,new Point(80,80)));Mouse(canvas,"Move",OnCanvas(canvas,new Point(220,160)));Mouse(canvas,"Up",OnCanvas(canvas,new Point(220,160)));
    Check(doc.Marks.Count==1,"editor pointer events create an annotation");var mark=doc.Marks[0];Point original=mark.A;
    Key(editor,Keys.V);Point start=OnCanvas(canvas,new Point(140,120)),end=OnCanvas(canvas,new Point(190,150));Point startImage=Geometry.ImagePoint(start,canvas.View,source.Size),endImage=Geometry.ImagePoint(end,canvas.View,source.Size);var delta=new Point(endImage.X-startImage.X,endImage.Y-startImage.Y);
    Mouse(canvas,"Down",start);Mouse(canvas,"Move",OnCanvas(canvas,new Point(160,130)));Mouse(canvas,"Move",end);
    Check(mark.A==original&&canvas.SelectedBounds.HasValue,"editor drag renders selection without prematurely committing");Mouse(canvas,"Up",end);Point moved=mark.A;Check(moved==new Point(original.X+delta.X,original.Y+delta.Y),"editor drag maps scaled preview to original pixels");
    Key(editor,Keys.Control|Keys.Z);Check(mark.A==original,"one undo reverses an entire multi-event drag");Key(editor,Keys.Control|Keys.Y);Check(mark.A==moved,"editor redo restores drag");
    Key(editor,Keys.Shift|Keys.Right);Check(mark.A.X==moved.X+10,"Shift+arrow nudges selected object ten pixels");Key(editor,Keys.Control|Keys.Z);
    start=OnCanvas(canvas,new Point(190,150));Mouse(canvas,"Down",start);Mouse(canvas,"Move",OnCanvas(canvas,new Point(240,180)));Key(editor,Keys.Escape);Check(mark.A==moved&&!canvas.Capture,"Escape cancels a drag without moving the object");
    Mouse(canvas,"Down",start);Mouse(canvas,"Move",OnCanvas(canvas,new Point(230,180)));canvas.Capture=false;Check(mark.A==moved,"capture loss cancels a drag");
    string path=Path.Combine(output,"moved-export.png");doc.Save(path);using(var saved=new Bitmap(path))using(var rendered=doc.Render(null))Check(Same(saved,rendered),"selected object exports without selection decorations");
    using(var image=new Bitmap(editor.Width,editor.Height)){editor.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));image.Save(Path.Combine(output,"editor-move.png"));}
    Key(editor,Keys.Escape);Check(!canvas.SelectedBounds.HasValue,"Escape clears selection without closing the editor");
    ToolButton(editor,"Mover");Mouse(canvas,"Down",OnCanvas(canvas,new Point(20,20)));Mouse(canvas,"Up",OnCanvas(canvas,new Point(20,20)));Check(doc.Marks.Count==1&&!canvas.SelectedBounds.HasValue,"clicking empty space in move mode adds no annotation");
   }
  }
  static void UpdateChecks(){
   Check(Updates.IsNewer("v0.2.0")&&Updates.IsNewer("0.0.13")&&!Updates.IsNewer("v0.0.12")&&!Updates.IsNewer("v0.0.11")&&!Updates.IsNewer("v0.0.10")&&!Updates.IsNewer("v0.0.9")&&!Updates.IsNewer("v0.0.8")&&!Updates.IsNewer("v0.0.7")&&!Updates.IsNewer("v0.0.5")&&!Updates.IsNewer("v0.0.4")&&!Updates.IsNewer("v0.0.3")&&!Updates.IsNewer("v0.0.2")&&!Updates.IsNewer("v0.0.1")&&!Updates.IsNewer("nao-e-versao"),"update compares semantic versions");
   Check(Updates.IsTrusted("https://github.com/juniormartinxo/myshot/releases/download/v0.2.0/MyShot.exe")&&!Updates.IsTrusted("http://github.com/x")&&!Updates.IsTrusted("https://evil.example/MyShot.exe")&&Updates.IsTrusted("https://release-assets.githubusercontent.com/github-production-release-asset/x/MyShot.manifest")&&!Updates.IsTrusted("https://release-assets.githubusercontent.com.evil.example/MyShot.manifest"),"update accepts only HTTPS GitHub hosts");
   string sum="ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad  MyShot.exe\n";
   Check(Updates.ExpectedHash(sum,"MyShot.exe")=="ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"&&Updates.ExpectedHash(sum,"Other.exe")==null,"checksum file selects the MyShot.exe entry");
   Check(Updates.HashMatches(System.Text.Encoding.ASCII.GetBytes("abc"),"ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")&&!Updates.HashMatches(System.Text.Encoding.ASCII.GetBytes("abd"),"ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"),"SHA-256 verification rejects altered bytes");
  }
  static void LightSnapshots(string output){
   Theme.Apply(false);
   try{
    using(var home=new Home())using(var fixture=new Bitmap(640,400)){
     using(var g=Graphics.FromImage(fixture))g.Clear(Color.White);
     using(var editor=new Editor(fixture,home)){editor.Show();Application.DoEvents();using(var preview=new Bitmap(editor.Width,editor.Height)){editor.DrawToBitmap(preview,new Rectangle(Point.Empty,preview.Size));preview.Save(Path.Combine(output,"editor-light.png"));}}
     home.ShowBar();Application.DoEvents();
     using(var preview=new Bitmap(home.Bar.Width,home.Bar.Height)){home.Bar.DrawToBitmap(preview,new Rectangle(Point.Empty,preview.Size));preview.Save(Path.Combine(output,"home-light.png"));}
    }
   }finally{Theme.Apply(true);}
  }
  // Captura da tela real: mostra a ordem de empilhamento que o usuário vê, o que DrawToBitmap não garante.
  static void ScreenSnapshot(string output){
   using(var home=new Home())using(var fixture=new Bitmap(640,400)){
    using(var g=Graphics.FromImage(fixture))g.Clear(Color.SteelBlue);
    using(var editor=new Editor(fixture,home)){
     editor.Show();editor.Activate();Application.DoEvents();
     Application.DoEvents();System.Threading.Thread.Sleep(400);Application.DoEvents();
     using(var image=new Bitmap(editor.Width,editor.Height))using(var g=Graphics.FromImage(image)){g.CopyFromScreen(editor.Location,Point.Empty,image.Size);image.Save(Path.Combine(output,"editor-screen-popover.png"));}
    }
   }
  }
  // Barra de captura na tela real (inclui a alça de arrasto e a ordem de empilhamento de verdade).
  static void BarScreenSnapshot(string output){
   using(var home=new Home()){
    home.ShowBar();Application.DoEvents();System.Threading.Thread.Sleep(400);Application.DoEvents();
    var bar=home.Bar;
    using(var image=new Bitmap(bar.Width,bar.Height))using(var g=Graphics.FromImage(image)){g.CopyFromScreen(bar.Location,Point.Empty,image.Size);image.Save(Path.Combine(output,"bar-screen.png"));}
    bar.Hide();
   }
  }
  // Polígono: três cliques em volta e clique de volta no primeiro vértice fecham um triângulo; Enter também fecha; Esc cancela.
  static void PolygonChecks(){
   using(var home=new Home())using(var fixture=new Bitmap(300,200))using(var editor=new Editor(fixture,home)){
    editor.Show();Application.DoEvents();ToolButton(editor,"Polígono");var canvas=Find<Canvas>(editor);
    var doc=(Document)typeof(Editor).GetField("doc",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(editor);
    Mouse(canvas,"Down",OnCanvas(canvas,new Point(20,20)));Mouse(canvas,"Down",OnCanvas(canvas,new Point(120,20)));Mouse(canvas,"Down",OnCanvas(canvas,new Point(70,100)));
    Check(doc.Marks.Count==0,"polygon stays in progress until it is closed");
    typeof(Control).GetMethod("OnMouseCaptureChanged",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(canvas,new object[]{EventArgs.Empty});
    Mouse(canvas,"Down",OnCanvas(canvas,new Point(20,20)));
    Check(doc.Marks.Count==1&&doc.Marks[0].Tool==Tool.Polygon&&doc.Marks[0].Points.Count==3,"clicking the first vertex closes a triangle");
    doc.Undo();Check(doc.Marks.Count==0,"closing a polygon is undoable");
    Mouse(canvas,"Down",OnCanvas(canvas,new Point(20,20)));Mouse(canvas,"Down",OnCanvas(canvas,new Point(120,20)));Mouse(canvas,"Down",OnCanvas(canvas,new Point(120,100)));
    Key(editor,Keys.Enter);
    Check(doc.Marks.Count==1&&doc.Marks[0].Points.Count==3,"Enter closes the polygon");
    Mouse(canvas,"Down",OnCanvas(canvas,new Point(10,150)));Mouse(canvas,"Down",OnCanvas(canvas,new Point(60,150)));Key(editor,Keys.Escape);
    Check(doc.Marks.Count==1,"Esc cancels an unfinished polygon");
   }
  }
  // Face: fica aberta até ser confirmada (Enter), e a face seguinte se encaixa nos vértices já criados.
  static void FaceChecks(){
   using(var home=new Home())using(var fixture=new Bitmap(300,200))using(var editor=new Editor(fixture,home)){
    editor.Show();Application.DoEvents();ToolButton(editor,"Face");var canvas=Find<Canvas>(editor);
    var doc=(Document)typeof(Editor).GetField("doc",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(editor);
    Mouse(canvas,"Down",OnCanvas(canvas,new Point(20,20)));Mouse(canvas,"Down",OnCanvas(canvas,new Point(120,20)));Mouse(canvas,"Down",OnCanvas(canvas,new Point(70,100)));
    Check(doc.Marks.Count==0,"face stays open after three vertices");
    Key(editor,Keys.Enter);
    Check(doc.Marks.Count==1&&doc.Marks[0].Tool==Tool.Face&&doc.Marks[0].Points.Count==3,"Enter finishes a face");
    Mouse(canvas,"Down",OnCanvas(canvas,new Point(121,21)));Mouse(canvas,"Down",OnCanvas(canvas,new Point(200,150)));Mouse(canvas,"Down",OnCanvas(canvas,new Point(200,60)));
    Key(editor,Keys.Enter);
    Check(doc.Marks.Count==2&&doc.Marks[1].Points[0]==doc.Marks[0].Points[1],"next face snaps its vertex to an existing face vertex");
   }
  }
  // Etapa: cor do fundo e cor da fonte são independentes; a fonte é usada pelas etapas novas.
  static void StepTextChecks(){
   using(var home=new Home())using(var fixture=new Bitmap(300,200))using(var editor=new Editor(fixture,home)){
    editor.Show();Application.DoEvents();
    home.Prefs.StepTextColor=Color.Yellow.ToArgb();
    ToolButton(editor,"Etapa");var canvas=Find<Canvas>(editor);
    var doc=(Document)typeof(Editor).GetField("doc",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(editor);
    Check(Find<Label>(editor,"Fonte:").Visible,"step shows a font color option");
    Mouse(canvas,"Down",OnCanvas(canvas,new Point(50,50)));
    Check(doc.Marks.Count==1&&doc.Marks[0].Tool==Tool.Step&&doc.Marks[0].TextColor.ToArgb()==Color.Yellow.ToArgb(),"new step uses the chosen font color");
   }
   // Número da etapa grande continua centralizado no ponto da etapa (centro do contorno dos dígitos).
   using(var source=new Bitmap(400,400))using(var doc=new Document(source)){
    var step=new Mark{Tool=Tool.Step,A=new Point(200,200),B=new Point(200,200),Color=Color.Red,TextColor=Color.White,FontSize=80,FontFamily="Segoe UI",Number=7};
    doc.Add(step);
    using(var rendered=doc.Render(null)){
     int minX=int.MaxValue,minY=int.MaxValue,maxX=-1,maxY=-1;
     for(int y=0;y<rendered.Height;y++)for(int x=0;x<rendered.Width;x++){var c=rendered.GetPixel(x,y);if(c.R>240&&c.G>240&&c.B>240){minX=Math.Min(minX,x);minY=Math.Min(minY,y);maxX=Math.Max(maxX,x);maxY=Math.Max(maxY,y);}}
     Check(maxX>=0&&Math.Abs((minX+maxX)/2-200)<=2&&Math.Abs((minY+maxY)/2-200)<=2,"big step number is centered on the step point");
    }
   }
  }
  static void NumberFieldSnapshot(string output){
   using(var field=new NumberField{Maximum=200,Minimum=0,Value=100,Size=new Size(120,36)}){
    field.DrawToBitmap(new Bitmap(120,36),new Rectangle(0,0,120,36));
    using(var image=new Bitmap(120,36)){field.DrawToBitmap(image,new Rectangle(0,0,120,36));image.Save(Path.Combine(output,"number-field.png"));}
   }
  }
  // Mosaico cobre a última linha e coluna: o pixel de canto (azul) deixa de ser o original.
  static void MosaicEdgeChecks(){
   using(var source=new Bitmap(100,60))using(var doc=new Document(source)){
    using(var g=Graphics.FromImage(source))g.Clear(Color.Gray);
    source.SetPixel(99,59,Color.Blue);
    var mosaic=new Mark{Tool=Tool.Mosaic,A=new Point(0,0),B=new Point(99,59),Width=1};
    doc.Add(mosaic);
    using(var rendered=doc.Render(null))Check(rendered.GetPixel(99,59)!=Color.Blue,"mosaic covers the last row and column");
   }
  }
  // Assinatura do manifesto: aceita o original e recusa qualquer alteração ou assinatura de outra chave.
  static void SignatureChecks(){
   using(var signer=new System.Security.Cryptography.RSACryptoServiceProvider(2048))using(var other=new System.Security.Cryptography.RSACryptoServiceProvider(2048)){
    string publicXml=signer.ToXmlString(false);
    byte[] manifest=System.Text.Encoding.UTF8.GetBytes("version=0.0.2\nsha256="+new string('a',64)+"\nsize=123\n");
    byte[] signature=signer.SignData(manifest,"SHA256");
    Check(Updates.VerifySignature(manifest,signature,publicXml),"signed manifest verifies with its public key");
    byte[] altered=(byte[])manifest.Clone();altered[9]^=1;
    Check(!Updates.VerifySignature(altered,signature,publicXml),"altered manifest is rejected");
    Check(!Updates.VerifySignature(manifest,other.SignData(manifest,"SHA256"),publicXml),"signature from another key is rejected");
    var parsed=Updates.ParseManifest("version=0.0.2\nsha256="+new string('A',64)+"\nsize=123\n");
    Check(parsed.Version=="0.0.2"&&parsed.Size==123&&parsed.Sha256==new string('a',64),"manifest parses version, size and lowercase sha256");
    bool rejected=false;try{Updates.ParseManifest("version=0.0.2\nsize=0\n");}catch(Exception){rejected=true;}
    Check(rejected,"incomplete or invalid manifest is rejected");
   }
  }
  // Região de captura: depois de soltar o arraste ela continua ajustável e só é capturada ao confirmar.
  static void RegionAdjustment(){
   var limit=new Rectangle(0,0,1000,800);var r=new Rectangle(100,100,200,100);
   Check(RegionEditing.HitTest(r,new Point(150,150),6)==RegionEditing.Grip.Move,"region interior grabs for moving");
   Check(RegionEditing.HitTest(r,new Point(97,150),6)==RegionEditing.Grip.Left,"region edge grabs from just outside");
   Check(RegionEditing.HitTest(r,new Point(302,203),6)==(RegionEditing.Grip.Right|RegionEditing.Grip.Bottom),"region corner grabs two edges");
   Check(RegionEditing.HitTest(r,new Point(90,150),6)==RegionEditing.Grip.None,"far outside region starts a new selection");
   Check(RegionEditing.HitTest(new Rectangle(10,10,8,8),new Point(14,14),6)==RegionEditing.Grip.Move,"tiny region keeps a move area");
   Check(RegionEditing.Resize(r,RegionEditing.Grip.Right,new Point(3,0),limit)==new Rectangle(100,100,203,100),"pushing the right edge grows the region");
   Check(RegionEditing.Resize(r,RegionEditing.Grip.Left|RegionEditing.Grip.Top,new Point(-10,-5),limit)==new Rectangle(90,95,210,105),"corner drag grows two sides");
   Check(RegionEditing.Resize(r,RegionEditing.Grip.Left,new Point(250,0),limit)==Rectangle.FromLTRB(300,100,350,200),"dragging past the opposite edge flips the region");
   Check(RegionEditing.Resize(r,RegionEditing.Grip.Right,new Point(5000,0),limit).Right==1000,"resizing stays inside the screen");
   Check(RegionEditing.Move(r,new Point(-500,10),limit)==new Rectangle(0,110,200,100)&&RegionEditing.Move(r,new Point(5000,5000),limit)==new Rectangle(800,700,200,100),"moving stays inside the screen and keeps the size");
   var bounds=new Rectangle(0,0,400,300);
   using(var desktop=new Bitmap(400,300)){
    using(var selection=new Selection(desktop,bounds,null)){
     var handle=selection.Handle;
     Mouse(selection,"Down",new Point(50,50));Mouse(selection,"Move",new Point(150,120));Mouse(selection,"Up",new Point(150,120));
     Check(selection.DialogResult==DialogResult.None,"releasing the drag keeps the region open for adjustment");
     Mouse(selection,"Down",new Point(100,85));Mouse(selection,"Move",new Point(110,95));Mouse(selection,"Up",new Point(110,95));
     Mouse(selection,"Down",new Point(160,100));Mouse(selection,"Move",new Point(180,100));Mouse(selection,"Up",new Point(180,100));
     Key(selection,Keys.Right);Key(selection,Keys.Control|Keys.Down);
     Check(selection.DialogResult==DialogResult.None,"adjusting never captures by itself");
     Key(selection,Keys.Enter);
     Check(selection.DialogResult==DialogResult.OK&&selection.Selected==new Rectangle(61,60,120,71),"moved, resized and keyboard-adjusted region is captured on Enter");
    }
    using(var selection=new Selection(desktop,bounds,new Rectangle(20,20,50,40))){
     var handle=selection.Handle;
     Mouse(selection,"Down",new Point(70,40));Mouse(selection,"Move",new Point(90,40));Mouse(selection,"Up",new Point(90,40));
     Mouse(selection,"Down",new Point(200,200));Mouse(selection,"Up",new Point(200,200));
     Key(selection,Keys.Enter);
     Check(selection.DialogResult==DialogResult.OK&&selection.Selected==new Rectangle(20,20,70,40),"last region can be adjusted and a stray click keeps it");
    }
   }
  }
  [STAThread] static int Main(string[] args){
   string output=args.Length>0?args[0]:Path.GetFullPath("research/private/validation");Directory.CreateDirectory(output);
   Home.Quiet=true;
   try{
    Native.SetProcessDpiAwarenessContext(new IntPtr(-4));Application.EnableVisualStyles();
    Check(Geometry.Between(new Point(300,200),new Point(20,30))==new Rectangle(20,30,280,170),"reverse drag bounds");
    Rectangle virtualRect=new Rectangle(-1920,0,5360,1440);var physical=new Point(-1800,220);var local=new Point(physical.X-virtualRect.X,physical.Y-virtualRect.Y);
    Check(local==new Point(120,220),"negative monitor origin mapping");
    var view=Geometry.Fit(new Size(1600,1000),new Rectangle(0,0,800,600));Check(Geometry.ImagePoint(new Point(400,300),view,new Size(1600,1000))==new Point(800,500),"scaled preview maps to source pixels");
    RegionAdjustment();
    using(var source=new Bitmap(640,400)){
     for(int y=0;y<source.Height;y++)for(int x=0;x<source.Width;x++)source.SetPixel(x,y,Color.FromArgb(x%256,y%256,(x+y)%256));
     source.Save(Path.Combine(output,"fixture.png"));
     Movement(source,output);
     ImagePaste(source,output);
     PartialRendering(source);
     PictureResampling(source);
     WorkersDoNotPump();
     BoxDownscale();
     DragSpeed(output);
     Editing(source,output);
     SidebarFlow(source,output);
     LayerChecks(source);
     LayersFlow(source,output);
     using(var doc=new Document(source)){
      using(var b=doc.Render(null))Check(Same(source,b),"unannotated image preserves every pixel");
      foreach(Tool t in Enum.GetValues(typeof(Tool))){
       var m=new Mark{Tool=t,A=new Point(100,100),B=new Point(240,180),Color=Color.FromArgb(200,240,30,50),Width=5,Text="MyShot 123",Number=doc.NextStep,FontSize=24};m.Points.Add(m.A);m.Points.Add(new Point(150,150));m.Points.Add(m.B);Dress(m);
       using(var before=doc.Render(null)){
        doc.Add(m);using(var after=doc.Render(null)){Check(!Same(before,after),t+" changes exported pixels");doc.Undo();using(var undone=doc.Render(null))Check(Same(before,undone),t+" undo restores exact pixels");doc.Redo();using(var redone=doc.Render(null))Check(Same(after,redone),t+" redo restores exact pixels");}
       }
      }
      doc.Save(Path.Combine(output,"annotated.png"));
      using(var saved=new Bitmap(Path.Combine(output,"annotated.png")))using(var preview=doc.Render(null))Check(Same(saved,preview),"PNG export equals editor rendering pixel-for-pixel");
      doc.Save(Path.Combine(output,"annotated.jpg"));doc.Save(Path.Combine(output,"annotated.bmp"));
      using(var jpg=new Bitmap(Path.Combine(output,"annotated.jpg")))using(var bmp=new Bitmap(Path.Combine(output,"annotated.bmp")))Check(jpg.Size==source.Size&&bmp.Size==source.Size,"JPEG and BMP decode at original dimensions");
      doc.Undo();doc.Add(new Mark{Tool=Tool.Line,A=new Point(5,5),B=new Point(50,50),Color=Color.Black,Width=2});Check(!doc.CanRedo,"new edit invalidates redo branch");
      using(var crop=source.Clone(new Rectangle(40,60,220,140),source.PixelFormat))using(var cropped=new Document(crop))using(var image=cropped.Render(null))Check(image.Size==new Size(220,140)&&image.GetPixel(0,0)==source.GetPixel(40,60),"region crop retains source coordinates");
      using(var canvas=new Canvas{Size=new Size(800,560)})using(var rendered=doc.Render(null))using(var preview=new Bitmap(800,560)){canvas.Image=rendered;canvas.DrawToBitmap(preview,new Rectangle(0,0,800,560));preview.Save(Path.Combine(output,"canvas-preview.png"));canvas.Image=null;Check(File.Exists(Path.Combine(output,"canvas-preview.png")),"WinForms canvas renders offline");}
     }
    }
    var p=new Preferences{Folder=output,Format="bmp",ShiftInsteadOfAlt=true,Color=Color.Blue.ToArgb(),FontSize=31,Filled=true,Opacity=60,Thickness=7};string prefPath=Path.Combine(output,"preferences-test.json");p.Save(prefPath);p.Format="jpg";p.Save(prefPath);string warning;var loaded=Preferences.Load(prefPath,out warning);
    Check(warning==null&&loaded.Format=="jpg"&&loaded.ShiftInsteadOfAlt&&loaded.Thickness==7&&loaded.Filled&&loaded.Opacity==60&&loaded.FontSize==31,"preferences persist and atomically replace");
    Check(new Preferences().LastRegion==null&&new Preferences{RegionWidth=1,RegionHeight=50}.LastRegion==null,"no last region unless width and height are at least 2");
    p.SetLastRegion(new Rectangle(-1280,40,800,600));p.Save(prefPath);loaded=Preferences.Load(prefPath,out warning);
    Check(warning==null&&loaded.LastRegion==new Rectangle(-1280,40,800,600),"last region persists across restarts");
    using(var source=new Bitmap(100,100,System.Drawing.Imaging.PixelFormat.Format32bppArgb)){
     using(var sg=Graphics.FromImage(source))sg.Clear(Color.Red);
     using(var cut=PolygonCapture.Crop(source,new[]{new Point(10,10),new Point(60,10),new Point(10,60)})){
      Check(cut!=null&&cut.Width==51&&cut.Height==51&&cut.GetPixel(5,5).A==255&&cut.GetPixel(50,50).A==0,"free-form capture keeps the polygon and makes the outside transparent");
     }
     using(var none=PolygonCapture.Crop(source,new[]{new Point(1,1),new Point(1,1),new Point(1,1)}))Check(none==null,"degenerate free-form selection is rejected");
    }
    Check(Preferences.ModifierText(Preferences.ModCtrl|Preferences.ModWin)=="Ctrl+Win"&&new Preferences{Modifiers=Preferences.ModAlt|Preferences.ModShift}.HotkeyModifiers==(Preferences.ModAlt|Preferences.ModShift)&&new Preferences().HotkeyModifiers==(Preferences.ModCtrl|Preferences.ModAlt),"hotkey modifiers accept any combination and keep the old default");
    File.WriteAllText(prefPath,"corrupt");loaded=Preferences.Load(prefPath,out warning);Check(warning!=null&&loaded.Format=="png","corrupt preferences fall back with warning");
    Check(WindowsStartup.Command(@"C:\Pasta com espaço\ação\MyShot.exe")=="\"C:\\Pasta com espaço\\ação\\MyShot.exe\" --startup","startup command quotes spaces and Unicode correctly");
    string isolatedRegistryPath=@"Software\MyShotTests\"+Guid.NewGuid().ToString("N");bool registryCreated=false;
    try{
     using(var isolated=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(isolatedRegistryPath)){registryCreated=true;isolated.SetValue("OtherApp","preserve-me");}
     var startup=new WindowsStartup(Microsoft.Win32.Registry.CurrentUser,isolatedRegistryPath,@"C:\Pasta com espaço\MyShot.exe");
     Check(!startup.IsEnabled(),"startup disabled when no registration exists");startup.SetEnabled(true);
     Check(startup.IsEnabled()&&startup.RegisteredCommand()=="\"C:\\Pasta com espaço\\MyShot.exe\" --startup","startup registration round-trip uses tray argument");
     startup.SetEnabled(false);startup.SetEnabled(false);Check(!startup.IsEnabled(),"startup unregister is idempotent");
     using(var isolated=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(isolatedRegistryPath))Check((string)isolated.GetValue("OtherApp")=="preserve-me","startup changes preserve other registry values");
    }catch(System.Security.SecurityException e){Console.WriteLine("BLOCKED isolated registry test: "+e.Message);}catch(UnauthorizedAccessException e){Console.WriteLine("BLOCKED isolated registry test: "+e.Message);}
    finally{if(registryCreated)Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(isolatedRegistryPath,false);}
    using(var startupHome=new Home(true)){Application.DoEvents();Check(!startupHome.BarVisible&&startupHome.IsHandleCreated,"startup keeps only tray and hotkeys");startupHome.ShowBar();Application.DoEvents();Check(startupHome.BarVisible,"capture bar opens from tray after startup");}
    using(var first=new Form())using(var second=new Form()){
     bool acquired=Native.RegisterHotKey(first.Handle,91,0x4006,0x4a);
     if(acquired){try{bool duplicate=Native.RegisterHotKey(second.Handle,92,0x4006,0x4a);Check(!duplicate,"Win32 rejects conflicting hotkey");if(duplicate)Native.UnregisterHotKey(second.Handle,92);}finally{Native.UnregisterHotKey(first.Handle,91);}bool again=Native.RegisterHotKey(second.Handle,92,0x4006,0x4a);Check(again,"Win32 hotkey can be registered after release");Native.UnregisterHotKey(second.Handle,92);}
     else Console.WriteLine("UNVERIFIED hotkey registration: "+Marshal.GetLastWin32Error());
    }
    foreach(var screen in Screen.AllScreens)Console.WriteLine("MONITOR "+screen.DeviceName+" "+screen.Bounds);
    using(var home=new Home())using(var fixture=new Bitmap(640,400))using(var g=Graphics.FromImage(fixture)) {
     home.ShowBar();Application.DoEvents();
     g.Clear(Color.White);using(var font=new Font("Segoe UI",28))g.DrawString("MyShot — teste de edição",font,Brushes.Black,20,70);
     using(var editor=new Editor(fixture,home))using(var preview=new Bitmap(editor.Width,editor.Height)){
      editor.Show();Application.DoEvents();editor.DrawToBitmap(preview,new Rectangle(Point.Empty,preview.Size));preview.Save(Path.Combine(output,"editor-window.png"));
      editor.Size=editor.MinimumSize;Application.DoEvents();using(var compact=new Bitmap(editor.Width,editor.Height)){editor.DrawToBitmap(compact,new Rectangle(Point.Empty,compact.Size));compact.Save(Path.Combine(output,"editor-compact.png"));}
      foreach(Control control in editor.Controls){var strip=control as ToolStrip;if(strip!=null)foreach(ToolStripItem item in strip.Items){var button=item as ToolStripButton;if(button!=null&&button.Text=="Texto")button.PerformClick();}}
      Application.DoEvents();using(var textTool=new Bitmap(editor.Width,editor.Height)){editor.DrawToBitmap(textTool,new Rectangle(Point.Empty,textTool.Size));textTool.Save(Path.Combine(output,"editor-text.png"));}
     }
     using(var preview=new Bitmap(home.Bar.Width,home.Bar.Height)){home.Bar.DrawToBitmap(preview,new Rectangle(Point.Empty,preview.Size));preview.Save(Path.Combine(output,"home-window.png"));}
     using(var settings=new SettingsDialog(home.Prefs))using(var preview=new Bitmap(settings.Width,settings.Height)){settings.Show();Application.DoEvents();settings.DrawToBitmap(preview,new Rectangle(Point.Empty,preview.Size));preview.Save(Path.Combine(output,"settings-window.png"));}
     Console.WriteLine("OBSERVED home/editor/settings DrawToBitmap completed; inspect PNGs for layout.");
    }
    try{using(var desktop=DesktopCapture.Take(SystemInformation.VirtualScreen)){desktop.Save(Path.Combine(output,"desktop.png"));Console.WriteLine("PASS desktop acquisition (not interactive workflow)");}}catch(Exception e){Console.WriteLine("BLOCKED desktop acquisition: "+e.GetType().Name+": "+e.Message);}
    UpdateChecks();
    LightSnapshots(output);
    ScreenSnapshot(output);
    BarScreenSnapshot(output);
    NumberFieldSnapshot(output);
    PolygonChecks();
    FaceChecks();
    StepTextChecks();
    SignatureChecks();
    MosaicEdgeChecks();
    Console.WriteLine("RESULT "+count+" assertions passed; interactive workflow is a separate required check.");return 0;
   }catch(Exception e){Console.Error.WriteLine(e);return 1;}
  }
 }
}
