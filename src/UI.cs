using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace MyShot {
 internal static class Program {
  [STAThread] static void Main(string[] args) {
   bool startup=Array.IndexOf(args,"--startup")>=0,updated=Array.IndexOf(args,"--updated")>=0;
   try{Native.SetProcessDpiAwarenessContext(new IntPtr(-4));}catch(EntryPointNotFoundException){}
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   Updates.CleanupPrevious();
   using(var screen=Graphics.FromHwnd(IntPtr.Zero))Theme.Scale=screen.DpiX/96f;
   string appearanceWarning;Theme.Apply(Preferences.Load(Preferences.PathName,out appearanceWarning).Appearance!="light");
   using(var mutex=new Mutex(false,"Local\\MyShot.Desktop.v1")) {
    // Depois de atualizar, a instância anterior ainda pode estar encerrando: espera a vez em vez de falhar.
    bool owned;
    try{owned=updated?mutex.WaitOne(TimeSpan.FromSeconds(20)):mutex.WaitOne(0);}catch(AbandonedMutexException){owned=true;}
    if(!owned){if(!startup)MessageBox.Show("O MyShot já está aberto. Use o ícone na bandeja.","MyShot");return;}
    Application.ThreadException+=(s,e)=>MessageBox.Show(e.Exception.Message,"MyShot · Erro",MessageBoxButtons.OK,MessageBoxIcon.Error);
    Application.Run(new Home(startup));
   }
  }
 }
 internal static class UI {
  [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
  // Barra de título escura combina com o grafite do app (atributo 20; 19 em builds anteriores do Windows 10).
  internal static void DarkTitleBar(IntPtr handle,bool dark) {int on=dark?1:0;try{if(DwmSetWindowAttribute(handle,20,ref on,4)!=0)DwmSetWindowAttribute(handle,19,ref on,4);}catch(Exception){}}
  internal static void Style(Form f) {f.Font=new Font("Segoe UI",10);f.BackColor=Theme.Background;f.ForeColor=Theme.Ink;f.Icon=Theme.AppIcon;f.StartPosition=FormStartPosition.CenterScreen;f.AutoScaleDimensions=new SizeF(96,96);f.AutoScaleMode=AutoScaleMode.Dpi;f.HandleCreated+=(s,e)=>DarkTitleBar(f.Handle,Theme.IsDark);}
  internal static Button Button(string text,Action action,bool primary) {
   var b=new ActionButton{Text=text,AutoSize=true,MinimumSize=new Size(100,40),Padding=new Padding(14,5,14,5),Primary=primary,BackColor=Theme.Background,ForeColor=primary?Theme.OnAccent:Theme.Ink,Margin=new Padding(4),AccessibleName=text};
   b.Click+=(s,e)=>action();return b;
  }
  internal static void Error(IWin32Window owner,Exception e) {MessageBox.Show(owner,e.Message,"MyShot",MessageBoxButtons.OK,MessageBoxIcon.Error);}
 }
 // Seleção de região: ao soltar o mouse a região fica na tela para ajuste (mover, puxar bordas e cantos)
 // e só é capturada com Enter, duplo clique dentro dela ou o botão Capturar.
 internal sealed class Selection : Form {
  readonly Bitmap desktop;
  Point origin,current;bool drawing;
  // Região ajustável, em coordenadas do desktop. Começa com a última região usada, se houver.
  Rectangle? region;
  RegionEditing.Grip grip;Point gripStart;Rectangle gripFrom;
  internal Rectangle Selected;
  internal Selection(Bitmap image,Rectangle bounds,Rectangle? remembered) {
   desktop=image;AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;MaximumSize=bounds.Size;MinimumSize=bounds.Size;Bounds=bounds;TopMost=true;ShowInTaskbar=false;Cursor=Cursors.Cross;DoubleBuffered=true;KeyPreview=true;
   if(remembered.HasValue){var r=Rectangle.Intersect(Limit,remembered.Value);if(r.Width>=2&&r.Height>=2)region=r;}
   Shown+=(s,e)=>{Bounds=bounds;Activate();Native.SetForegroundWindow(Handle);};
  }
  Rectangle Limit{get{return new Rectangle(Point.Empty,desktop.Size);}}
  bool Adjusting{get{return region.HasValue&&!drawing;}}
  int Tolerance{get{return Math.Max(4,(int)Math.Round(6*Theme.Scale));}}
  static Font LabelFont{get{return SystemFonts.MessageBoxFont;}}
  string HintText(Rectangle? shown){
   if(drawing&&shown.HasValue)return shown.Value.Width+" × "+shown.Value.Height+" px   ·   Esc cancela";
   if(Adjusting)return region.Value.Width+" × "+region.Value.Height+" px   ·   Arraste bordas e cantos para ajustar   ·   Enter captura   ·   Esc cancela";
   return "Arraste para selecionar uma região   ·   Esc cancela";
  }
  // Barra junto da região: informação + botão Capturar. Fica abaixo; sem espaço, acima; sem espaço, por dentro.
  void BarLayout(Rectangle r,out Rectangle info,out Rectangle button){
   int pad=(int)Math.Round(10*Theme.Scale),h=(int)Math.Round(32*Theme.Scale),gap=(int)Math.Round(6*Theme.Scale),margin=8;
   int infoW=TextRenderer.MeasureText(HintText(r),LabelFont).Width+2*pad,buttonW=TextRenderer.MeasureText("Capturar",LabelFont).Width+2*pad+gap;
   int rowW=infoW+gap+buttonW;
   int y=r.Bottom+margin;if(y+h>ClientSize.Height-margin)y=r.Top-margin-h;if(y<margin)y=Math.Max(margin,r.Bottom-margin-h);
   int x=Math.Max(margin,Math.Min(ClientSize.Width-margin-rowW,r.Right-rowW));
   info=new Rectangle(x,y,infoW,h);button=new Rectangle(x+infoW+gap,y,buttonW,h);
  }
  Rectangle CaptureButton{get{if(!Adjusting||grip!=RegionEditing.Grip.None)return Rectangle.Empty;Rectangle info,button;BarLayout(region.Value,out info,out button);return button;}}
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;
   g.DrawImageUnscaled(desktop,0,0);
   Point mouse=PointToClient(Cursor.Position);
   using(var shade=new SolidBrush(Color.FromArgb(128,Color.Black)))g.FillRectangle(shade,ClientRectangle);
   Rectangle? shown=drawing?Geometry.Between(origin,current):region;
   // Guias de cursor atravessam a tela inteira enquanto ainda não há região.
   if(!shown.HasValue)using(var guide=new Pen(Color.FromArgb(120,Color.White),1)){g.DrawLine(guide,0,mouse.Y,ClientSize.Width,mouse.Y);g.DrawLine(guide,mouse.X,0,mouse.X,ClientSize.Height);}
   if(shown.HasValue&&shown.Value.Width>0&&shown.Value.Height>0){
    var r=shown.Value;g.DrawImage(desktop,r,r,GraphicsUnit.Pixel);using(var pen=new Pen(Color.White,1))g.DrawRectangle(pen,r);
    if(!drawing){int s=Math.Max(6,(int)Math.Round(7*Theme.Scale));using(var fill=new SolidBrush(Theme.Accent))using(var edge=new Pen(Color.White,1))foreach(var h in RegionEditing.Handles(r)){var box=new Rectangle(h.X-s/2,h.Y-s/2,s,s);g.FillRectangle(fill,box);g.DrawRectangle(edge,box);}}
   }
   g.SmoothingMode=SmoothingMode.AntiAlias;
   int pad=(int)Math.Round(10*Theme.Scale);
   if(Adjusting){
    Rectangle info,button;BarLayout(region.Value,out info,out button);
    DrawPill(g,info,Color.FromArgb(235,Theme.Canvas));TextRenderer.DrawText(g,HintText(region),LabelFont,info,Theme.Ink,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
    if(grip==RegionEditing.Grip.None){bool hover=button.Contains(mouse);DrawPill(g,button,hover?Theme.AccentHover:Theme.Accent);TextRenderer.DrawText(g,"Capturar",LabelFont,button,Theme.OnAccent,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);}
   }
   else{
    string label=HintText(shown);var size=TextRenderer.MeasureText(label,LabelFont);int w=size.Width+2*pad,h=(int)Math.Round(32*Theme.Scale);
    int x=Math.Max(8,Math.Min(ClientSize.Width-w-8,mouse.X+18)),y=Math.Max(8,Math.Min(ClientSize.Height-h-8,mouse.Y+22));
    var box=new Rectangle(x,y,w,h);DrawPill(g,box,Color.FromArgb(235,Theme.Canvas));TextRenderer.DrawText(g,label,LabelFont,box,Theme.Ink,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
   }
  }
  static void DrawPill(Graphics g,Rectangle r,Color color){using(var bg=new SolidBrush(color))using(var shape=Theme.Round(r,6))g.FillPath(bg,shape);}
  protected override void OnMouseDown(MouseEventArgs e){
   if(e.Button==MouseButtons.Right){DialogResult=DialogResult.Cancel;Close();return;}
   if(e.Button!=MouseButtons.Left)return;
   if(CaptureButton.Contains(e.Location)){Confirm();return;}
   var hit=Adjusting?RegionEditing.HitTest(region.Value,e.Location,Tolerance):RegionEditing.Grip.None;
   if(hit!=RegionEditing.Grip.None){grip=hit;gripStart=e.Location;gripFrom=region.Value;}
   else{origin=current=Clamp(e.Location);drawing=true;}
   Capture=true;Invalidate();
  }
  protected override void OnMouseMove(MouseEventArgs e){
   if(drawing)current=Clamp(e.Location);
   else if(grip!=RegionEditing.Grip.None){
    var delta=new Point(e.X-gripStart.X,e.Y-gripStart.Y);
    region=grip==RegionEditing.Grip.Move?RegionEditing.Move(gripFrom,delta,Limit):RegionEditing.Resize(gripFrom,grip,delta,Limit);
   }
   else Cursor=CaptureButton.Contains(e.Location)?Cursors.Hand:Adjusting?RegionEditing.CursorFor(RegionEditing.HitTest(region.Value,e.Location,Tolerance)):Cursors.Cross;
   Invalidate();
  }
  protected override void OnMouseUp(MouseEventArgs e){
   if(e.Button!=MouseButtons.Left)return;
   Capture=false;
   if(drawing){
    drawing=false;var r=Rectangle.Intersect(Limit,Geometry.Between(origin,current));
    // Um clique sem arrastar não apaga a região que já estava na tela.
    if(r.Width>=2&&r.Height>=2)region=r;
   }
   else if(grip!=RegionEditing.Grip.None){
    grip=RegionEditing.Grip.None;
    if(region.Value.Width<2||region.Value.Height<2)region=gripFrom;
   }
   Invalidate();
  }
  protected override void OnMouseDoubleClick(MouseEventArgs e){if(e.Button==MouseButtons.Left&&region.HasValue&&!drawing&&region.Value.Contains(e.Location))Confirm();}
  Point Clamp(Point p){return new Point(Math.Max(0,Math.Min(ClientSize.Width,p.X)),Math.Max(0,Math.Min(ClientSize.Height,p.Y)));}
  void Confirm(){
   if(!region.HasValue)return;var r=Rectangle.Intersect(Limit,region.Value);if(r.Width<2||r.Height<2)return;
   Selected=r;DialogResult=DialogResult.OK;Close();
  }
  protected override bool ProcessCmdKey(ref Message msg,Keys key){
   if(key==Keys.Escape){DialogResult=DialogResult.Cancel;Close();return true;}
   if(key==Keys.Enter){if(Adjusting&&grip==RegionEditing.Grip.None)Confirm();return true;}
   // Setas movem a região 1 px (Shift: 10 px); com Ctrl, mudam a largura e a altura pelas bordas direita e inferior.
   Keys code=key&Keys.KeyCode,mods=key&Keys.Modifiers;
   if(Adjusting&&grip==RegionEditing.Grip.None&&(code==Keys.Left||code==Keys.Right||code==Keys.Up||code==Keys.Down)&&(mods&~(Keys.Shift|Keys.Control))==Keys.None){
    int step=(mods&Keys.Shift)!=0?10:1;var delta=new Point(code==Keys.Left?-step:code==Keys.Right?step:0,code==Keys.Up?-step:code==Keys.Down?step:0);
    var now=region.Value;bool resize=(mods&Keys.Control)!=0;
    Rectangle next=resize?RegionEditing.Resize(now,RegionEditing.Grip.Right|RegionEditing.Grip.Bottom,delta,Limit):RegionEditing.Move(now,delta,Limit);
    // Pelo teclado a região só encolhe até 2 px, sem inverter por cima da borda oposta.
    if(!resize||(next.Location==now.Location&&next.Width>=2&&next.Height>=2))region=next;
    Invalidate();return true;
   }
   return base.ProcessCmdKey(ref msg,key);
  }
  protected override void WndProc(ref Message m){if(m.Msg==0x02E0)return;base.WndProc(ref m);}
 }
 internal sealed class Canvas : Control {
  Bitmap image;
  // Imagem em tamanho real. O que aparece na tela é uma cópia já reduzida para a área visível (display), feita uma vez
  // e atualizada só no trecho que muda: reduzir a captura inteira a cada movimento do mouse deixava o editor pesado.
  internal Bitmap Image {get{return image;}set{image=value;DropDisplay();Invalidate();}}
  Bitmap display;bool displayStale=true;
  // Prepare roda no começo de cada pintura (o editor junta ali o trabalho de vários movimentos do mouse num só quadro).
  // Overlay desenha por cima da imagem, em coordenadas da captura, o que está sendo arrastado ao vivo.
  internal Action Prepare;internal Action<Graphics> Overlay;bool preparing;
  // Pedir nova pintura durante o Prepare seria redundante (a pintura já está em curso) e geraria outra em seguida.
  internal void Redraw(){if(!preparing)Invalidate();}
  internal void Redraw(Rectangle screen){if(!preparing&&screen.Width>0&&screen.Height>0)Invalidate(screen);}
  internal float ImageScale{get{return image==null?1:View.Width/(float)image.Width;}}
  // Área da captura convertida para a tela, arredondada para fora.
  internal Rectangle ToScreen(RectangleF area){
   var v=View;if(image==null)return Rectangle.Empty;float sx=(float)v.Width/image.Width,sy=(float)v.Height/image.Height;
   return Rectangle.FromLTRB((int)Math.Floor(v.X+area.Left*sx),(int)Math.Floor(v.Y+area.Top*sy),(int)Math.Ceiling(v.X+area.Right*sx),(int)Math.Ceiling(v.Y+area.Bottom*sy));
  }
  // Moldura do objeto selecionado (coordenadas da captura). Ao mudar, só o trecho da tela da moldura antiga e da nova é pintado de novo.
  internal RectangleF? SelectedBounds {get{return selectedBounds;}set{if(selectedBounds==value)return;Redraw(Decoration());selectedBounds=value;Redraw(Decoration());}}
  RectangleF? selectedBounds;
  // Cantos da imagem colada selecionada (coordenadas da captura): desenha moldura girada, alças de canto e alça de girar.
  internal PointF[] Frame {get{return frame;}set{if(SamePoints(frame,value))return;Redraw(Decoration());frame=value;Redraw(Decoration());}}
  PointF[] frame;
  static bool SamePoints(PointF[] a,PointF[] b){if(a==null||b==null)return a==b;if(a.Length!=b.Length)return false;for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;return true;}
  // Trecho da tela ocupado pela moldura, alças e alça de girar.
  Rectangle Decoration(){
   if(image==null)return Rectangle.Empty;
   var area=Rectangle.Empty;
   if(selectedBounds.HasValue){area=ToScreen(selectedBounds.Value);area.Inflate(6,6);}
   PointF knob;var f=ScreenFrame(out knob);
   if(f!=null){
    float left=knob.X,top=knob.Y,right=knob.X,bottom=knob.Y;
    foreach(var p in f){left=Math.Min(left,p.X);top=Math.Min(top,p.Y);right=Math.Max(right,p.X);bottom=Math.Max(bottom,p.Y);}
    int pad=(int)Math.Ceiling(8f*DeviceDpi/96)+4;
    var box=Rectangle.FromLTRB((int)Math.Floor(left)-pad,(int)Math.Floor(top)-pad,(int)Math.Ceiling(right)+pad,(int)Math.Ceiling(bottom)+pad);
    area=area.Width>0&&area.Height>0?Rectangle.Union(area,box):box;
   }
   return area;
  }
  // Alças na tela: 0 a 3 cantos, 4 a 7 meio das bordas (cima, direita, baixo, esquerda).
  internal PointF[] ScreenHandles(out PointF knob){
   var f=ScreenFrame(out knob);if(f==null)return null;
   var h=new PointF[8];
   for(int i=0;i<4;i++){h[i]=f[i];var next=f[(i+1)%4];h[4+i]=new PointF((f[i].X+next.X)/2,(f[i].Y+next.Y)/2);}
   return h;
  }
  internal PointF[] ScreenFrame(out PointF knob){
   knob=PointF.Empty;if(Frame==null||Image==null)return null;
   var v=View;float sx=(float)v.Width/Image.Width,sy=(float)v.Height/Image.Height;
   var f=Array.ConvertAll(Frame,p=>new PointF(v.X+p.X*sx,v.Y+p.Y*sy));
   var top=new PointF((f[0].X+f[1].X)/2,(f[0].Y+f[1].Y)/2);var center=new PointF((f[0].X+f[2].X)/2,(f[0].Y+f[2].Y)/2);
   float dx=top.X-center.X,dy=top.Y-center.Y,length=(float)Math.Sqrt(dx*dx+dy*dy);if(length<1){dx=0;dy=-1;length=1;}
   float gap=28f*DeviceDpi/96;knob=new PointF(top.X+dx/length*gap,top.Y+dy/length*gap);
   return f;
  }
  // Espaço reservado no topo para a barra flutuante do editor, sem cobrir a imagem.
  internal int TopInset=16;
  // Espaço reservado à direita para o painel Camadas do editor (zero com o painel escondido).
  internal int RightInset;
  internal Rectangle View {get{return Image==null?Rectangle.Empty:Geometry.Fit(Image.Size,Rectangle.FromLTRB(16,TopInset,Math.Max(17,ClientRectangle.Width-16-RightInset),ClientRectangle.Height-16));}}
  internal Canvas(){DoubleBuffered=true;BackColor=Theme.Canvas;Dock=DockStyle.Fill;Cursor=Cursors.Cross;ResizeRedraw=true;TabStop=true;AccessibleName="Imagem capturada, área de anotação";AccessibleRole=AccessibleRole.Graphic;}
  void DropDisplay(){if(display!=null){display.Dispose();display=null;}displayStale=true;}
  // A imagem real mudou: sem área, refaz a cópia reduzida inteira; com área (coordenadas da imagem), só aquele trecho.
  internal void ImageChanged(Rectangle? area){
   if(area.HasValue&&display!=null&&!displayStale&&display.Size==View.Size){
    Rescale(area.Value);
    var screen=ToScreen(area.Value);screen.Inflate(3,3);Redraw(screen);
   }else{displayStale=true;Redraw();}
  }
  void Rescale(Rectangle area){
   var v=View;float sx=(float)v.Width/image.Width,sy=(float)v.Height/image.Height;
   var target=Rectangle.Intersect(new Rectangle(Point.Empty,display.Size),Rectangle.FromLTRB((int)Math.Floor(area.Left*sx)-2,(int)Math.Floor(area.Top*sy)-2,(int)Math.Ceiling(area.Right*sx)+2,(int)Math.Ceiling(area.Bottom*sy)+2));
   if(target.Width<=0||target.Height<=0)return;
   // Reduzindo (o caso comum): média de área, rápida e sem emendas entre trechos.
   if(sx<=1&&sy<=1){Downscale.Box(image,display,target,(double)v.Width/image.Width,(double)v.Height/image.Height);return;}
   // Ampliando (captura menor que a área visível): bicúbica do GDI+. A origem pega uma margem além do trecho e o recorte
   // limita a escrita, para as emendas ficarem iguais à ampliação da imagem inteira.
   var source=RectangleF.Intersect(new RectangleF(0,0,image.Width,image.Height),RectangleF.FromLTRB((target.Left-4)/sx,(target.Top-4)/sy,(target.Right+4)/sx,(target.Bottom+4)/sy));
   using(var g=Graphics.FromImage(display))using(var attributes=new ImageAttributes()){
    attributes.SetWrapMode(WrapMode.TileFlipXY);
    g.SetClip(target);g.CompositingMode=CompositingMode.SourceCopy;g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
    var points=new[]{new PointF(source.Left*sx,source.Top*sy),new PointF(source.Right*sx,source.Top*sy),new PointF(source.Left*sx,source.Bottom*sy)};
    g.DrawImage(image,points,source,GraphicsUnit.Pixel,attributes);
   }
  }
  void EnsureDisplay(){
   var size=View.Size;if(size.Width<1||size.Height<1)return;
   if(display==null||display.Size!=size){DropDisplay();display=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);}
   if(displayStale){Rescale(new Rectangle(Point.Empty,image.Size));displayStale=false;}
  }
  protected override void OnResize(EventArgs e){displayStale=true;base.OnResize(e);}
  protected override void Dispose(bool disposing){if(disposing)DropDisplay();base.Dispose(disposing);}
  protected override void OnPaint(PaintEventArgs e){
   if(Prepare!=null){preparing=true;try{Prepare();}finally{preparing=false;}}
   base.OnPaint(e);if(Image==null||ClientSize.Width<35||ClientSize.Height<35)return;var viewArea=View;
   // Sombra só nas faixas que ficam de fora da imagem (a imagem cobre o resto; pintar a sombra inteira com transparência custava caro).
   using(var b=new SolidBrush(Color.FromArgb(110,Color.Black))){e.Graphics.FillRectangle(b,viewArea.Right,viewArea.Top+3,2,viewArea.Height);e.Graphics.FillRectangle(b,viewArea.Left+2,viewArea.Bottom,viewArea.Width-2,3);}
   EnsureDisplay();
   if(display!=null){e.Graphics.InterpolationMode=InterpolationMode.NearestNeighbor;e.Graphics.PixelOffsetMode=PixelOffsetMode.Half;e.Graphics.DrawImage(display,View,new Rectangle(Point.Empty,display.Size),GraphicsUnit.Pixel);e.Graphics.PixelOffsetMode=PixelOffsetMode.Default;}
   using(var p=new Pen(Theme.Border))e.Graphics.DrawRectangle(p,View);
   if(Overlay!=null){
    var v=View;var state=e.Graphics.Save();
    e.Graphics.SetClip(v,CombineMode.Intersect);e.Graphics.TranslateTransform(v.X,v.Y);e.Graphics.ScaleTransform((float)v.Width/image.Width,(float)v.Height/image.Height);
    Overlay(e.Graphics);
    e.Graphics.Restore(state);
   }
   if(SelectedBounds.HasValue){var bounds=SelectedBounds.Value;var view=View;float sx=(float)view.Width/Image.Width,sy=(float)view.Height/Image.Height;var r=new RectangleF(view.X+bounds.X*sx,view.Y+bounds.Y*sy,Math.Max(1,bounds.Width*sx),Math.Max(1,bounds.Height*sy));r.Inflate(3,3);var state=e.Graphics.Save();e.Graphics.SetClip(Rectangle.Inflate(view,5,5));using(var backdrop=new Pen(Theme.Canvas,3))e.Graphics.DrawRectangle(backdrop,r.X,r.Y,r.Width,r.Height);using(var pen=new Pen(Theme.Accent,1.5f)){pen.DashStyle=DashStyle.Dash;e.Graphics.DrawRectangle(pen,r.X,r.Y,r.Width,r.Height);}e.Graphics.Restore(state);}
   PointF knob;var frame=ScreenFrame(out knob);var handles=ScreenHandles(out knob);
   if(frame!=null){
    var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;float s=8f*DeviceDpi/96;
    var top=new PointF((frame[0].X+frame[1].X)/2,(frame[0].Y+frame[1].Y)/2);
    using(var backdrop=new Pen(Theme.Canvas,3)){g.DrawPolygon(backdrop,frame);g.DrawLine(backdrop,top,knob);}
    using(var pen=new Pen(Theme.Accent,1.5f)){g.DrawLine(pen,top,knob);pen.DashStyle=DashStyle.Dash;g.DrawPolygon(pen,frame);}
    using(var fill=new SolidBrush(Color.White))using(var edge=new Pen(Theme.Accent,1.5f)){
     foreach(var c in handles){g.FillRectangle(fill,c.X-s/2,c.Y-s/2,s,s);g.DrawRectangle(edge,c.X-s/2,c.Y-s/2,s,s);}
     g.FillEllipse(fill,knob.X-s*.7f,knob.Y-s*.7f,s*1.4f,s*1.4f);g.DrawEllipse(edge,knob.X-s*.7f,knob.Y-s*.7f,s*1.4f,s*1.4f);
    }
   }
  }
 }
 internal sealed class SettingsDialog : Form {
  internal Preferences Value;
  readonly WindowsStartup startup=new WindowsStartup(Application.ExecutablePath);
  readonly ToggleBox startWithWindows=new ToggleBox{Text="Iniciar com o Windows",AutoSize=true,AccessibleName="Iniciar com o Windows"};
  bool canConfigureStartup;
  string initialStartupCommand;
  internal void ApplyStartup(){if(!canConfigureStartup)return;if(startWithWindows.Checked){if(!String.Equals(initialStartupCommand,WindowsStartup.Command(Application.ExecutablePath),StringComparison.Ordinal))startup.SetEnabled(true);}else if(!String.IsNullOrWhiteSpace(initialStartupCommand))startup.SetEnabled(false);}
  internal SettingsDialog(Preferences current){
   UI.Style(this);Text="MyShot · Preferências";FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;MinimizeBox=false;
   var panel=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(32,26,32,26),ColumnCount=2,AutoSize=true};
   panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,176));panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   int row=0;
   // Cada linha ocupa a próxima linha da tabela: rótulo à esquerda e controle à direita (ou um item que ocupa as duas colunas).
   Action<Control,Control> put=(a,b)=>{
    panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
    if(a==null){panel.Controls.Add(b,0,row);panel.SetColumnSpan(b,2);}
    else{panel.Controls.Add(a,0,row);panel.Controls.Add(b,1,row);}
    row++;
   };
   Func<string,Label> label=t=>new Label{Text=t,AutoSize=true,Font=new Font("Segoe UI",10f),ForeColor=Theme.Ink,Margin=new Padding(0,10,0,0)};
   Func<Control[],FlowLayoutPanel> inline=items=>{var f=new FlowLayoutPanel{AutoSize=true,WrapContents=false,Margin=Padding.Empty};f.Controls.AddRange(items);return f;};
   Action<string,int> section=(t,top)=>{var h=Theme.Label(t,11,true);h.Margin=new Padding(0,top,0,2);put(null,h);};

   // Cabeçalho com a marca do app.
   var brand=new PictureBox{Image=HelpWindow.Logo(),SizeMode=PictureBoxSizeMode.Zoom,Size=new Size(44,44),Margin=new Padding(0,0,14,0)};
   var title=Theme.Label("Preferências",20,true);title.Margin=new Padding(0,6,0,0);
   put(null,inline(new Control[]{brand,title}));
   var subtitle=Theme.Label("Escolha onde salvar, como o app se comporta e quais atalhos usar.",10,false);subtitle.Margin=new Padding(0,0,0,4);
   put(null,subtitle);

   // Saída
   section("Saída",22);
   var folder=new TextBox{Text=current.Folder,AccessibleName="Pasta de saída"};
   var browse=(ActionButton)UI.Button("",()=>{using(var d=new FolderBrowserDialog{SelectedPath=folder.Text})if(d.ShowDialog(this)==DialogResult.OK)folder.Text=d.SelectedPath;},false);browse.Icon="folder";browse.AccessibleName="Escolher pasta";browse.AutoSize=false;browse.MinimumSize=new Size(40,40);browse.Size=new Size(40,40);browse.Margin=new Padding(8,0,0,0);
   var folderRow=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty,Height=48};folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,48));folderRow.RowStyles.Add(new RowStyle(SizeType.Percent,100));folderRow.Controls.Add(ThemedFrame.Wrap(folder),0,0);folderRow.Controls.Add(browse,1,0);
   put(label("Pasta"),folderRow);
   var format=new ChoiceBox{Width=140,AccessibleName="Formato da imagem"};format.Items.AddRange(new object[]{"png","jpg","bmp"});format.SelectedItem=current.Format;format.Margin=new Padding(0,4,0,4);
   put(label("Formato"),format);

   // Aparência e comportamento
   section("Aparência e comportamento",24);
   var appearance=new ChoiceBox{Width=140,AccessibleName="Aparência"};appearance.Items.AddRange(new object[]{"Escuro","Claro"});appearance.SelectedIndex=current.Appearance=="light"?1:0;appearance.Margin=new Padding(0,4,0,4);
   put(label("Tema"),appearance);
   var sound=new ToggleBox{Text="Reproduzir som após capturar",Checked=current.Sound,AutoSize=true,Margin=new Padding(0,6,0,6)};
   put(new Label(),sound);
   var barOpacity=new NumberField{Minimum=30,Maximum=100,Value=current.BarOpacity,Width=72,AccessibleName="Opacidade da barra"};
   var opacityRow=inline(new Control[]{barOpacity,new Label{Text="%",AutoSize=true,Font=new Font("Segoe UI",10f),ForeColor=Theme.Muted,Margin=new Padding(8,10,0,0)}});
   put(label("Opacidade da barra"),opacityRow);
   var startupHint=Theme.Label("Abre na bandeja ao entrar na sua conta.",9,false);startupHint.Margin=new Padding(0,0,0,4);
   try{initialStartupCommand=startup.RegisteredCommand();startWithWindows.Checked=!String.IsNullOrWhiteSpace(initialStartupCommand);canConfigureStartup=true;}catch(Exception){startWithWindows.Enabled=false;startupHint.Text="Não foi possível consultar a inicialização nesta sessão.";startupHint.ForeColor=Theme.WarningInk;}
   put(label("Inicialização"),startWithWindows);
   put(new Label(),startupHint);

   // Atalhos globais
   section("Atalhos globais",24);
   var modFlags=new[]{Preferences.ModCtrl,Preferences.ModAlt,Preferences.ModShift,Preferences.ModWin};var modNames=new[]{"Ctrl","Alt","Shift","Win"};
   var modRow=new FlowLayoutPanel{AutoSize=true,WrapContents=false,Margin=new Padding(0,4,0,4)};var modBoxes=new ToggleBox[4];
   for(int i=0;i<4;i++){modBoxes[i]=new ToggleBox{Text=modNames[i],AccessibleName="Modificador "+modNames[i],Checked=(current.HotkeyModifiers&modFlags[i])!=0,Margin=new Padding(0,0,16,0)};modRow.Controls.Add(modBoxes[i]);}
   Func<int> selectedMods=()=>{int m=0;for(int i=0;i<4;i++)if(modBoxes[i].Checked)m|=modFlags[i];return m;};
   put(label("Modificadores"),modRow);
   var capture=new ChoiceBox{Width=72,AccessibleName="Letra do atalho de capturar região"};var file=new ChoiceBox{Width=72,AccessibleName="Letra do atalho de salvar desktop"};var freeKey=new ChoiceBox{Width=72,AccessibleName="Letra do atalho de área livre"};
   for(char c='A';c<='Z';c++){capture.Items.Add(c.ToString());file.Items.Add(c.ToString());freeKey.Items.Add(c.ToString());}
   capture.SelectedItem=((char)current.CaptureKey).ToString();file.SelectedItem=((char)current.FileKey).ToString();freeKey.SelectedItem=((char)current.FreeKey).ToString();
   Func<string> prefixText=()=>Preferences.ModifierText(selectedMods())+"+";
   var capturePrefix=Theme.Label(prefixText(),10,false);var filePrefix=Theme.Label(prefixText(),10,false);var freePrefix=Theme.Label(prefixText(),10,false);
   capturePrefix.Margin=new Padding(0,10,6,0);filePrefix.Margin=new Padding(0,10,6,0);freePrefix.Margin=new Padding(0,10,6,0);
   foreach(var box in modBoxes)box.CheckedChanged+=(s,e)=>{capturePrefix.Text=filePrefix.Text=freePrefix.Text=prefixText();};
   put(label("Capturar região"),inline(new Control[]{capturePrefix,capture}));
   put(label("Salvar desktop"),inline(new Control[]{filePrefix,file}));
   put(label("Área livre"),inline(new Control[]{freePrefix,freeKey}));

   // Rodapé: separador e ações.
   var rule=new Panel{BackColor=Theme.Border,Dock=DockStyle.Fill,Height=1,Margin=new Padding(0,22,0,18)};
   put(null,rule);
   var save=UI.Button("Salvar preferências",()=>{
    if(selectedMods()==0){MessageBox.Show(this,"Escolha pelo menos um modificador (Ctrl, Alt, Shift ou Win).");return;}
    if(!Path.IsPathRooted(folder.Text)||capture.SelectedItem==null||file.SelectedItem==null||freeKey.SelectedItem==null){MessageBox.Show(this,"Informe uma pasta absoluta e os atalhos.");return;}
    if(capture.SelectedItem.ToString()==file.SelectedItem.ToString()||capture.SelectedItem.ToString()==freeKey.SelectedItem.ToString()||file.SelectedItem.ToString()==freeKey.SelectedItem.ToString()){MessageBox.Show(this,"Os três atalhos devem ser diferentes.");return;}
    // Clone through data contract so cancel never mutates live preferences.
    using(var ms=new MemoryStream()){var ser=new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(Preferences));ser.WriteObject(ms,current);ms.Position=0;Value=(Preferences)ser.ReadObject(ms);}
    Value.Folder=folder.Text;Value.Format=(string)format.SelectedItem;Value.Appearance=appearance.SelectedIndex==1?"light":"dark";Value.Modifiers=selectedMods();Value.CaptureKey=capture.SelectedItem.ToString()[0];Value.FileKey=file.SelectedItem.ToString()[0];Value.FreeKey=freeKey.SelectedItem.ToString()[0];Value.Sound=sound.Checked;Value.BarOpacity=(int)barOpacity.Value;DialogResult=DialogResult.OK;Close();
   },true);
   var cancel=UI.Button("Cancelar",()=>Close(),false);cancel.DialogResult=DialogResult.Cancel;
   var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,AutoSize=true};actions.Controls.Add(save);actions.Controls.Add(cancel);
   put(null,actions);

   Controls.Add(panel);AcceptButton=save;CancelButton=cancel;
   ClientSize=new Size(640,panel.GetPreferredSize(new Size(640,0)).Height);
  }
 }
}
