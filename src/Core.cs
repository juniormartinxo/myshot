using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Windows.Forms;

namespace MyShot {
 internal static class Native {
  [DllImport("user32.dll", SetLastError=true)] internal static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint key);
  [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr h, int id);
  [DllImport("user32.dll")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);
  [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("dwmapi.dll")] internal static extern int DwmFlush();
  [DllImport("user32.dll")] internal static extern uint MapVirtualKey(uint code,uint mapType);
 }
 [DataContract] internal sealed class Preferences {
  [DataMember] public string Folder = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
  [DataMember] public string Format = "png";
  [DataMember] public bool Sound;
  // "dark" (padrão) ou "light". Aplicado na próxima abertura do app.
  [DataMember] public string Appearance = "dark";
  [DataMember] public int CaptureKey = (int)Keys.S;
  [DataMember] public int FileKey = (int)Keys.F;
  [DataMember] public int FreeKey = (int)Keys.A;
  [DataMember] public bool ShiftInsteadOfAlt {get;set;}
  // Modificadores do atalho em bits (Alt=1, Ctrl=2, Shift=4, Win=8). Zero = arquivo antigo: usa ShiftInsteadOfAlt.
  [DataMember] public int Modifiers;
  internal const int ModAlt=1,ModCtrl=2,ModShift=4,ModWin=8;
  internal int HotkeyModifiers{get{if(Modifiers!=0)return Modifiers;return ShiftInsteadOfAlt?(ModCtrl|ModShift):(ModCtrl|ModAlt);}}
  internal static string ModifierText(int mask){var parts=new System.Collections.Generic.List<string>();if((mask&ModCtrl)!=0)parts.Add("Ctrl");if((mask&ModAlt)!=0)parts.Add("Alt");if((mask&ModShift)!=0)parts.Add("Shift");if((mask&ModWin)!=0)parts.Add("Win");return String.Join("+",parts);}
  [DataMember] public int Color = System.Drawing.Color.FromArgb(239,68,68).ToArgb();
  [DataMember] public int Thickness = 4;
  [DataMember] public int Opacity = 100;
  [DataMember] public int StepTextColor = -1;
  // Opacidade da barra de captura, em porcentagem (30 a 100).
  [DataMember] public int BarOpacity = 86;
  [DataMember] public int FontSize = 16;
  [DataMember] public string FontFamily = "Segoe UI";
  [DataMember] public bool Filled;
  // Painel Camadas do editor escondido (F7). Falso, o padrão, mostra o painel.
  [DataMember] public bool LayersHidden;
  // Última região capturada, em coordenadas da tela virtual. Largura ou altura menor que 2 = nenhuma.
  [DataMember] public int RegionX, RegionY, RegionWidth, RegionHeight;
  internal Rectangle? LastRegion { get { return RegionWidth>1 && RegionHeight>1 ? new Rectangle(RegionX,RegionY,RegionWidth,RegionHeight) : (Rectangle?)null; } }
  internal void SetLastRegion(Rectangle? region) { var r=region.HasValue?region.Value:Rectangle.Empty; RegionX=r.X; RegionY=r.Y; RegionWidth=r.Width; RegionHeight=r.Height; }
  internal static string PathName { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MyShot","preferences.json"); } }
  internal static Preferences Load(string path, out string warning) {
   warning=null;
   try {
    if(!File.Exists(path))return new Preferences();
    using(var stream=File.OpenRead(path)) {
     var p=(Preferences)new DataContractJsonSerializer(typeof(Preferences)).ReadObject(stream);
     if(p==null || String.IsNullOrWhiteSpace(p.Folder) || !Path.IsPathRooted(p.Folder))throw new InvalidDataException("Pasta inválida");
     if(p.Format!="png" && p.Format!="jpg" && p.Format!="bmp")p.Format="png";
     p.Thickness=Math.Max(1,Math.Min(40,p.Thickness)); p.Opacity=Math.Max(5,Math.Min(100,p.Opacity));
     p.BarOpacity=Math.Max(30,Math.Min(100,p.BarOpacity)); p.FontSize=Math.Max(8,Math.Min(120,p.FontSize));
     if(String.IsNullOrWhiteSpace(p.FontFamily))p.FontFamily="Segoe UI";
     if(p.CaptureKey<65||p.CaptureKey>90)p.CaptureKey=83;
     if(p.FileKey<65||p.FileKey>90)p.FileKey=70;
     if(p.FreeKey<65||p.FreeKey>90)p.FreeKey=65;
     return p;
    }
   }catch(Exception e) { warning="Preferências não carregadas: "+e.Message; return new Preferences(); }
  }
  internal void Save(string path) {
   Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
   var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   try { using(var stream=File.Create(temp))new DataContractJsonSerializer(typeof(Preferences)).WriteObject(stream,this);
    if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
   } finally { if(File.Exists(temp))File.Delete(temp); }
  }
 }
 // Image não é ferramenta da barra: é a imagem colada por cima (Ctrl+V ou "Colar imagem").
 internal enum Tool { Line, Rectangle, Ellipse, Arrow, Pencil, Text, Mosaic, Step, Polygon, Face, Image }
 internal sealed class Mark {
  internal Tool Tool;
  internal Point A,B;
  internal List<Point> Points = new List<Point>();
  internal Color Color;
  internal float Width;
  internal bool Filled;
  internal string Text="";
  internal string FontFamily="Segoe UI";
  internal float FontSize=16;
  internal bool Bold;
  internal Color TextColor=Color.White;
  internal int Number;
  // Imagem colada: A é o centro; PictureSize é o tamanho exibido (em pixels da captura) e Angle a rotação em graus.
  internal Bitmap Picture;
  internal SizeF PictureSize;
  internal float Angle;
  // Recorte da imagem colada, em pixels da imagem de origem. Vazio = imagem inteira.
  internal RectangleF Crop;
  internal RectangleF Source {get{return Crop.IsEmpty&&Picture!=null?new RectangleF(0,0,Picture.Width,Picture.Height):Crop;}}
  // Camada: oculta não aparece nem é exportada; travada não pode ser movida, editada nem excluída.
  // Serial numera os objetos de cada tipo na ordem de criação, para o nome no painel ("Retângulo 2").
  internal bool Hidden,Locked;
  internal int Serial;
  // Opacidade da camada inteira (0 a 100), aplicada sobre a cor do objeto. Nome dado pelo usuário; nulo = nome automático.
  internal int Opacity=100;
  internal string Name;
  internal Rectangle Rect { get { return Geometry.Between(A,B); } }
  internal Mark Translated(Point delta){var copy=(Mark)MemberwiseClone();copy.Points=new List<Point>(Points);copy.Translate(delta);return copy;}
  internal void Translate(Point delta){A.Offset(delta);B.Offset(delta);for(int i=0;i<Points.Count;i++){var p=Points[i];p.Offset(delta);Points[i]=p;}}
 }
 internal static class Geometry {
  internal static Rectangle Between(Point a,Point b) { return Rectangle.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X),Math.Max(a.Y,b.Y)); }
  internal static Rectangle Fit(Size image,Rectangle target) {
   double scale=Math.Min((double)target.Width/image.Width,(double)target.Height/image.Height);
   int w=Math.Max(1,(int)(image.Width*scale)),h=Math.Max(1,(int)(image.Height*scale));
   return new Rectangle(target.X+(target.Width-w)/2,target.Y+(target.Height-h)/2,w,h);
  }
  internal static Point ImagePoint(Point p,Rectangle view,Size image) {
   return new Point(Math.Max(0,Math.Min(image.Width-1,(int)((p.X-view.X)*(double)image.Width/view.Width))),Math.Max(0,Math.Min(image.Height-1,(int)((p.Y-view.Y)*(double)image.Height/view.Height))));
  }
 }
 internal sealed class Document : IDisposable {
  internal readonly Bitmap Original;
  internal readonly List<Mark> Marks=new List<Mark>();
  sealed class Edit {internal Action Undo,Redo;}
  readonly Stack<Edit> undo=new Stack<Edit>(),redo=new Stack<Edit>();
  internal bool CanUndo {get{return undo.Count>0;}}
  internal bool CanRedo {get{return redo.Count>0;}}
  internal int NextStep {get {int n=1;foreach(var m in Marks)if(m.Tool==Tool.Step)n=Math.Max(n,m.Number+1);return n;}}
  // Muda a cada alteração registrada, desfeita ou refeita: o painel Camadas só se redesenha quando ela muda.
  internal int Version {get;private set;}
  readonly Dictionary<Tool,int> serials=new Dictionary<Tool,int>();
  internal Document(Bitmap source) {Original=(Bitmap)source.Clone();}
  // Imagens coladas pertencem ao documento (inclusive as que só existem no histórico) e são liberadas com ele.
  readonly HashSet<Bitmap> pictures=new HashSet<Bitmap>();
  internal void Add(Mark mark) {Insert(mark,Marks.Count);}
  internal void Insert(Mark mark,int index) {
   if(mark.Picture!=null)pictures.Add(mark.Picture);
   if(mark.Serial==0){int last;serials.TryGetValue(mark.Tool,out last);mark.Serial=last+1;serials[mark.Tool]=last+1;}
   index=Math.Max(0,Math.Min(Marks.Count,index));
   Marks.Insert(index,mark);Record(new Edit{Undo=()=>Marks.Remove(mark),Redo=()=>Marks.Insert(index,mark)});
  }
  // Cópia logo acima da original e no mesmo lugar, como o Ctrl+J do Photoshop. A etapa copiada ganha o próximo número;
  // as outras ficam com o nome da original + " cópia". A imagem colada é compartilhada (nunca é alterada).
  internal Mark Duplicate(Mark mark){
   int index=Marks.IndexOf(mark);if(index<0)return null;
   var copy=mark.Translated(Point.Empty);copy.Serial=0;
   if(copy.Tool==Tool.Step){copy.Number=NextStep;copy.Name=null;}else copy.Name=Layers.Name(mark)+" cópia";
   Insert(copy,index+1);
   return copy;
  }
  // Nome vazio volta ao nome automático.
  internal bool Rename(Mark mark,string name){
   name=name==null?null:name.Trim();if(String.IsNullOrEmpty(name))name=null;
   if(!Marks.Contains(mark)||mark.Name==name)return false;
   string previous=mark.Name;mark.Name=name;
   Record(new Edit{Undo=()=>mark.Name=previous,Redo=()=>mark.Name=name});
   return true;
  }
  // Ajustes seguidos de opacidade na mesma camada (setas, roda do mouse) viram um único Desfazer.
  internal static int MergeMilliseconds=1500;
  Edit lastOpacity;Mark lastOpacityMark;DateTime lastOpacityTime;
  internal bool SetOpacity(Mark mark,int opacity){
   opacity=Math.Max(0,Math.Min(100,opacity));
   if(!Marks.Contains(mark)||mark.Opacity==opacity)return false;
   int previous=mark.Opacity;mark.Opacity=opacity;
   var now=DateTime.UtcNow;
   if(lastOpacity!=null&&undo.Count>0&&undo.Peek()==lastOpacity&&lastOpacityMark==mark&&(now-lastOpacityTime).TotalMilliseconds<MergeMilliseconds){
    lastOpacity.Redo=()=>mark.Opacity=opacity;Version++;
   }else{
    lastOpacity=new Edit{Undo=()=>mark.Opacity=previous,Redo=()=>mark.Opacity=opacity};lastOpacityMark=mark;Record(lastOpacity);
   }
   lastOpacityTime=now;
   return true;
  }
  void Record(Edit edit){undo.Push(edit);redo.Clear();Version++;}
  // Ordem das camadas: índice 0 é a mais ao fundo (logo acima da captura); a última da lista fica na frente.
  internal bool Reorder(Mark mark,int index){
   int from=Marks.IndexOf(mark);if(from<0)return false;
   index=Math.Max(0,Math.Min(Marks.Count-1,index));if(index==from)return false;
   Action<int> place=i=>{Marks.Remove(mark);Marks.Insert(i,mark);};
   place(index);
   Record(new Edit{Undo=()=>place(from),Redo=()=>place(index)});
   return true;
  }
  internal bool SetHidden(Mark mark,bool hidden){
   if(!Marks.Contains(mark)||mark.Hidden==hidden)return false;
   mark.Hidden=hidden;Record(new Edit{Undo=()=>mark.Hidden=!hidden,Redo=()=>mark.Hidden=hidden});return true;
  }
  internal bool SetLocked(Mark mark,bool locked){
   if(!Marks.Contains(mark)||mark.Locked==locked)return false;
   mark.Locked=locked;Record(new Edit{Undo=()=>mark.Locked=!locked,Redo=()=>mark.Locked=locked});return true;
  }
  internal bool Move(Mark mark,Point delta){
   if(!Marks.Contains(mark))return false;delta=AnnotationGeometry.LimitMove(mark,delta,Original.Size);if(delta==Point.Empty)return false;
   mark.Translate(delta);Point inverse=new Point(-delta.X,-delta.Y);Record(new Edit{Undo=()=>mark.Translate(inverse),Redo=()=>mark.Translate(delta)});return true;
  }
  internal bool Delete(Mark mark){
   int index=Marks.IndexOf(mark);if(index<0)return false;
   Marks.RemoveAt(index);Record(new Edit{Undo=()=>Marks.Insert(index,mark),Redo=()=>Marks.Remove(mark)});return true;
  }
  internal bool EditText(Mark mark,string text){return EditTextStyle(mark,text,mark.Color,mark.FontFamily,mark.FontSize,mark.Bold,mark.A);}
  // Texto, estilo (cor, fonte, tamanho, negrito) e posição mudam juntos e voltam com um único Desfazer.
  internal bool EditTextStyle(Mark mark,string text,Color color,string family,float size,bool bold,Point origin){
   if(!Marks.Contains(mark)||mark.Tool!=Tool.Text||String.IsNullOrWhiteSpace(text))return false;
   string previousText=mark.Text,previousFamily=mark.FontFamily;Color previousColor=mark.Color;float previousSize=mark.FontSize;bool previousBold=mark.Bold;Point previousOrigin=mark.A;
   if(previousText==text&&previousColor==color&&previousFamily==family&&previousSize==size&&previousBold==bold&&previousOrigin==origin)return false;
   Action<string,Color,string,float,bool,Point> apply=(t,c,f,s,b,o)=>{
    mark.Text=t;mark.Color=c;mark.FontFamily=f;mark.FontSize=s;mark.Bold=b;
    mark.Translate(new Point(o.X-mark.A.X,o.Y-mark.A.Y));
   };
   apply(text,color,family,size,bold,origin);
   Record(new Edit{
    Undo=()=>apply(previousText,previousColor,previousFamily,previousSize,previousBold,previousOrigin),
    Redo=()=>apply(text,color,family,size,bold,origin)});
   return true;
  }
  // Posição, tamanho, rotação e recorte de uma imagem colada mudam juntos e voltam com um único Desfazer.
  internal bool Place(Mark mark,Point center,SizeF size,float angle){return Place(mark,center,size,angle,mark.Crop);}
  internal bool Place(Mark mark,Point center,SizeF size,float angle,RectangleF crop){
   if(!Marks.Contains(mark)||mark.Tool!=Tool.Image||size.Width<1||size.Height<1)return false;
   Point previousCenter=mark.A;SizeF previousSize=mark.PictureSize;float previousAngle=mark.Angle;RectangleF previousCrop=mark.Crop;
   if(previousCenter==center&&previousSize==size&&previousAngle==angle&&previousCrop==crop)return false;
   Action<Point,SizeF,float,RectangleF> apply=(c,z,a,r)=>{mark.Translate(new Point(c.X-mark.A.X,c.Y-mark.A.Y));mark.PictureSize=z;mark.Angle=a;mark.Crop=r;};
   apply(center,size,angle,crop);
   Record(new Edit{Undo=()=>apply(previousCenter,previousSize,previousAngle,previousCrop),Redo=()=>apply(center,size,angle,crop)});
   return true;
  }
  // Clique na imagem: camadas ocultas e travadas ficam de fora (o clique passa para a de baixo).
  internal Mark HitTest(Point point,float tolerance){for(int i=Marks.Count-1;i>=0;i--){var m=Marks[i];if(!m.Hidden&&!m.Locked&&m.Opacity>0&&AnnotationGeometry.Hit(m,point,tolerance))return m;}return null;}
  internal void Undo(){if(CanUndo){var edit=undo.Pop();edit.Undo();redo.Push(edit);Version++;}}
  internal void Redo(){if(CanRedo){var edit=redo.Pop();edit.Redo();undo.Push(edit);Version++;}}
  internal Bitmap Render(Mark pending,Mark replacing=null,Mark replacement=null) {
   var b=new Bitmap(Original.Width,Original.Height,PixelFormat.Format32bppArgb);
   RenderInto(b,new Rectangle(Point.Empty,Original.Size),pending,replacing,replacement);
   return b;
  }
  // Redesenha só uma região de um bitmap do tamanho da captura (o editor reaproveita o mesmo bitmap).
  // Dentro da região o resultado é idêntico ao de Render; mosaicos que tocam a região entram inteiros nela, porque amostram o que está embaixo.
  // layerCount limita as camadas às primeiras N (o editor esconde assim o objeto arrastado e o que está acima dele).
  internal Rectangle RenderInto(Bitmap target,Rectangle region,Mark pending,Mark replacing=null,Mark replacement=null,int layerCount=-1) {
   int count=layerCount<0?Marks.Count:Math.Min(layerCount,Marks.Count);
   var layers=new List<Mark>(count+1);
   for(int i=0;i<count;i++){var m=Marks[i];if(m.Hidden)continue;layers.Add(m==replacing&&replacement!=null?replacement:m);}
   if(pending!=null)layers.Add(pending);
   var all=new Rectangle(Point.Empty,Original.Size);
   region=Rectangle.Intersect(all,region);
   for(bool grew=region.Width>0&&region.Height>0;grew;){
    grew=false;
    foreach(var m in layers)if(m.Tool==Tool.Mosaic){var r=Rectangle.Intersect(all,MosaicArea(m));if(r.Width>0&&r.Height>0&&r.IntersectsWith(region)&&!region.Contains(r)){region=Rectangle.Union(region,r);grew=true;}}
   }
   if(region.Width<=0||region.Height<=0)return Rectangle.Empty;
   CopyPixels(Original,target,region);
   foreach(var m in layers)Draw(target,m,region);
   return region;
  }
  // Copia um trecho da captura para o mesmo lugar do destino. No mesmo formato, cópia direta de memória (o DrawImage do GDI+
  // levava sete vezes mais); em formatos diferentes, o GDI+ converte.
  static unsafe void CopyPixels(Bitmap from,Bitmap to,Rectangle region){
   if(from.PixelFormat!=to.PixelFormat||Image.GetPixelFormatSize(from.PixelFormat)!=32){
    using(var g=Graphics.FromImage(to)){g.CompositingMode=CompositingMode.SourceCopy;g.DrawImage(from,region,region,GraphicsUnit.Pixel);}
    return;
   }
   var read=from.LockBits(region,ImageLockMode.ReadOnly,from.PixelFormat);
   try{
    var write=to.LockBits(region,ImageLockMode.WriteOnly,to.PixelFormat);
    try{long bytes=region.Width*4L;for(int y=0;y<region.Height;y++)Buffer.MemoryCopy((byte*)read.Scan0+(long)y*read.Stride,(byte*)write.Scan0+(long)y*write.Stride,bytes,bytes);}
    finally{to.UnlockBits(write);}
   }finally{from.UnlockBits(read);}
  }
  // Rect exclui a última linha e coluna (FromLTRB); o +1 garante que o mosaico cubra até a borda da imagem.
  static Rectangle MosaicArea(Mark m){return Rectangle.FromLTRB(m.Rect.Left,m.Rect.Top,m.Rect.Right+1,m.Rect.Bottom+1);}
  static void Draw(Bitmap b,Mark m,Rectangle clip) {
   float opacity=Math.Max(0,Math.Min(100,m.Opacity))/100f;
   if(opacity<=0)return;
   if(m.Tool==Tool.Mosaic) {
    Rectangle r=Rectangle.Intersect(new Rectangle(Point.Empty,b.Size),MosaicArea(m));
    if(r.Width==0||r.Height==0||!r.IntersectsWith(clip))return;
    int block=Math.Max(4,(int)m.Width*3);
    // Every block samples existing pixels before painting. No source image is embedded in exports.
    using(var sample=b.Clone(r,PixelFormat.Format32bppArgb))using(var g=Graphics.FromImage(b))
     for(int y=r.Top;y<r.Bottom;y+=block)for(int x=r.Left;x<r.Right;x+=block) {
      int w=Math.Min(block,r.Right-x),h=Math.Min(block,r.Bottom-y); Color c=sample.GetPixel(x-r.X+w/2,y-r.Y+h/2);
      // Com opacidade, cada bloco entra misturado ao que já está embaixo.
      if(opacity<1)c=Color.FromArgb((int)Math.Round(c.A*opacity),c);
      using(var brush=new SolidBrush(c))g.FillRectangle(brush,x,y,w,h);
     }
    return;
   }
   // Imagem colada girada ou redimensionada: reamostragem própria, direto nos pixels (o GDI+ levava centenas de ms).
   if(m.Tool==Tool.Image&&!Exact(m)){PictureRaster.Draw(b,clip,m);return;}
   if(opacity<1){DrawFaded(b,m,clip,opacity);return;}
   using(var g=Graphics.FromImage(b)){g.SetClip(clip);DrawMark(g,m);}
  }
  // Camada com opacidade: o objeto é desenhado sozinho numa camada transparente, que entra na imagem com a opacidade.
  // Assim as partes do próprio objeto não ficam transparentes entre si (o número da etapa continua cobrindo o círculo).
  static void DrawFaded(Bitmap target,Mark m,Rectangle clip,float opacity){
   var area=Rectangle.Intersect(Rectangle.Intersect(clip,new Rectangle(Point.Empty,target.Size)),Reach(m));
   if(area.Width<=0||area.Height<=0)return;
   using(var layer=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppPArgb)){
    using(var g=Graphics.FromImage(layer)){g.TranslateTransform(-area.X,-area.Y);DrawMark(g,m);}
    Fade(layer,opacity);
    using(var g=Graphics.FromImage(target)){g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;g.DrawImage(layer,area,0,0,area.Width,area.Height,GraphicsUnit.Pixel);}
   }
  }
  // Multiplica uma imagem em alfa pré-multiplicado pela opacidade (todos os canais, o que mantém as cores).
  internal static unsafe void Fade(Bitmap layer,float opacity){
   if(opacity>=1)return;
   int scale=(int)Math.Round(Math.Max(0,opacity)*65536);
   var data=layer.LockBits(new Rectangle(Point.Empty,layer.Size),ImageLockMode.ReadWrite,PixelFormat.Format32bppPArgb);
   try{
    IntPtr scan=data.Scan0;int stride=data.Stride,width=layer.Width;
    Workers.For(layer.Height,y=>{
     uint* p=(uint*)((byte*)scan+(long)y*stride);
     for(int x=0;x<width;x++){
      uint c=p[x];if(c==0)continue;
      uint a=(uint)(((c>>24)*scale+32768)>>16),r=(uint)((((c>>16)&255)*scale+32768)>>16),g=(uint)((((c>>8)&255)*scale+32768)>>16),b=(uint)(((c&255)*scale+32768)>>16);
      p[x]=(a<<24)|(r<<16)|(g<<8)|b;
     }
    });
   }finally{layer.UnlockBits(data);}
  }
  // Área que um objeto pinta, com folga para traço, antisserrilhado e texto.
  internal static Rectangle Reach(Mark m){
   var b=AnnotationGeometry.Bounds(m);float pad=4+(m.Tool==Tool.Text||m.Tool==Tool.Step?m.FontSize/2:m.Width);
   return Rectangle.FromLTRB((int)Math.Floor(b.Left-pad),(int)Math.Floor(b.Top-pad),(int)Math.Ceiling(b.Right+pad),(int)Math.Ceiling(b.Bottom+pad));
  }
  // No tamanho original e sem rotação, a imagem colada (ou o recorte dela) entra pixel a pixel, sem reamostragem.
  static bool Exact(Mark m){var source=m.Source;var whole=Rectangle.Round(source);return m.Angle==0&&(RectangleF)whole==source&&m.PictureSize==(SizeF)whole.Size;}
  // Desenha um objeto (menos o desfoque, que depende dos pixels de baixo) em qualquer Graphics: na imagem em tamanho real
  // ou direto na tela, com a escala já aplicada. Com preview, a imagem colada usa uma cópia reduzida e reamostragem rápida.
  internal static void DrawMark(Graphics g,Mark m,Bitmap preview=null,float previewScale=1) {
   if(m.Tool==Tool.Mosaic)return;
   if(m.Tool==Tool.Image){if(preview!=null)DrawPicturePreview(g,m,preview,previewScale);else DrawPicture(g,m);return;}
   using(var pen=new Pen(m.Color,m.Width))using(var brush=new SolidBrush(m.Color)) {
    g.SmoothingMode=SmoothingMode.AntiAlias; g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
    pen.StartCap=LineCap.Round;pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
    Rectangle r=m.Rect;
    switch(m.Tool) {
     case Tool.Line:g.DrawLine(pen,m.A,m.B);break;
     case Tool.Arrow:
      if(m.A!=m.B)using(var cap=new AdjustableArrowCap(4,5,true)){pen.CustomEndCap=cap;g.DrawLine(pen,m.A,m.B);}break;
     case Tool.Rectangle:if(r.Width>0&&r.Height>0){if(m.Filled)g.FillRectangle(brush,r);else g.DrawRectangle(pen,r);}break;
     case Tool.Ellipse:if(r.Width>0&&r.Height>0){if(m.Filled)g.FillEllipse(brush,r);else g.DrawEllipse(pen,r);}break;
     case Tool.Pencil:if(m.Points.Count>1)g.DrawLines(pen,m.Points.ToArray());else g.FillEllipse(brush,m.A.X-m.Width/2,m.A.Y-m.Width/2,m.Width,m.Width);break;
     case Tool.Polygon:case Tool.Face:if(m.Points.Count>1){var pts=m.Points.ToArray();if(m.Filled&&pts.Length>2)g.FillPolygon(brush,pts);g.DrawPolygon(pen,pts);}break;
     case Tool.Text:using(var font=new Font(m.FontFamily,m.FontSize,m.Bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))g.DrawString(m.Text,font,brush,m.A);break;
     case Tool.Step:
      float d=m.FontSize*1.7f;g.FillEllipse(brush,m.A.X-d/2,m.A.Y-d/2,d,d);
      // Número centralizado pelo contorno real dos dígitos (não pela linha de texto, que tem espaço de ascendente/descendente).
      using(var path=new GraphicsPath()){
       using(var font=new Font(m.FontFamily,m.FontSize,FontStyle.Bold,GraphicsUnit.Pixel))path.AddString(m.Number.ToString(),font.FontFamily,(int)FontStyle.Bold,m.FontSize,PointF.Empty,StringFormat.GenericTypographic);
       var ink=path.GetBounds();
       using(var shift=new Matrix()){shift.Translate(m.A.X-(ink.X+ink.Width/2),m.A.Y-(ink.Y+ink.Height/2));path.Transform(shift);}
       using(var white=new SolidBrush(Color.FromArgb(m.Color.A,m.TextColor)))g.FillPath(white,path);
      }break;
    }
   }
  }
  static void DrawPicture(Graphics g,Mark m){
   if(m.Picture==null||m.PictureSize.Width<1||m.PictureSize.Height<1)return;
   var source=m.Source;
   var whole=Rectangle.Round(source);
   if(Exact(m)){
    g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;g.CompositingMode=CompositingMode.SourceOver;
    g.DrawImage(m.Picture,new Rectangle(PictureGeometry.ExactOrigin(m),whole.Size),whole,GraphicsUnit.Pixel);return;
   }
   var corners=PictureGeometry.Corners(m);
   g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.HighQuality;g.SmoothingMode=SmoothingMode.AntiAlias;
   // TileFlipXY evita a borda escurecida que a reamostragem puxa de fora da imagem.
   using(var attributes=new ImageAttributes()){attributes.SetWrapMode(WrapMode.TileFlipXY);g.DrawImage(m.Picture,new[]{corners[0],corners[1],corners[3]},source,GraphicsUnit.Pixel,attributes);}
  }
  static void DrawPicturePreview(Graphics g,Mark m,Bitmap preview,float scale){
   if(m.PictureSize.Width<1||m.PictureSize.Height<1)return;
   var s=m.Source;var corners=PictureGeometry.Corners(m);
   // Vizinho mais próximo: a cópia já está na escala da tela, e os filtros do GDI+ custam de 20 a 30 vezes mais por quadro.
   // Ao soltar, a imagem volta a ser desenhada em alta qualidade.
   g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;
   g.DrawImage(preview,new[]{corners[0],corners[1],corners[3]},new RectangleF(s.X*scale,s.Y*scale,s.Width*scale,s.Height*scale),GraphicsUnit.Pixel);
  }
  // Cópia reduzida da imagem colada, em alta qualidade, para desenhar rápido na tela durante um arraste.
  internal static Bitmap ScalePicture(Bitmap picture,float scale,out float used){
   int w=Math.Max(1,(int)Math.Ceiling(picture.Width*scale)),h=Math.Max(1,(int)Math.Ceiling(picture.Height*scale));
   used=w/(float)picture.Width;
   var small=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
   if(w<=picture.Width&&h<=picture.Height){Downscale.Box(picture,small,new Rectangle(0,0,w,h),w/(double)picture.Width,h/(double)picture.Height);return small;}
   using(var g=Graphics.FromImage(small))using(var attributes=new ImageAttributes()){
    attributes.SetWrapMode(WrapMode.TileFlipXY);g.CompositingMode=CompositingMode.SourceCopy;g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
    g.DrawImage(picture,new Rectangle(0,0,w,h),0,0,picture.Width,picture.Height,GraphicsUnit.Pixel,attributes);
   }
   return small;
  }
  internal void Save(string path) {using(var b=Render(null)) ImageOutput.Save(b,path);}
  public void Dispose(){Original.Dispose();foreach(var picture in pictures){PictureRaster.Forget(picture);picture.Dispose();}pictures.Clear();}
 }
 internal static class ImageOutput {
  internal static void Save(Bitmap bitmap,string path) {
   string ext=Path.GetExtension(path).ToLowerInvariant();
   var format=ext==".png"?ImageFormat.Png:ext==".jpg"||ext==".jpeg"?ImageFormat.Jpeg:ext==".bmp"?ImageFormat.Bmp:null;
   if(format==null)throw new ArgumentException("Use PNG, JPG ou BMP.");
   string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{bitmap.Save(temp,format);if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);}finally{if(File.Exists(temp))File.Delete(temp);}
  }
 }
 internal static class DesktopCapture {
  internal static Bitmap Take(Rectangle bounds) {
   var image=new Bitmap(bounds.Width,bounds.Height,PixelFormat.Format32bppArgb);
   try{using(var g=Graphics.FromImage(image))g.CopyFromScreen(bounds.Location,Point.Empty,bounds.Size,CopyPixelOperation.SourceCopy);return image;}
   catch{image.Dispose();throw;}
  }
 }
}

