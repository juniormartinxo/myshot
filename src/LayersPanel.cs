using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text;
using System.Windows.Forms;

namespace MyShot {
 internal static class Layers {
  // Nome no painel: o que o usuário deu; senão, texto pelo conteúdo (primeira linha), etapa pelo número e o resto pelo tipo
  // e pela ordem de criação.
  internal static string Name(Mark m){
   if(!String.IsNullOrEmpty(m.Name))return m.Name;
   if(m.Tool==Tool.Text){
    var line=(m.Text??"").Replace("\r","").Split('\n')[0].Trim();
    if(line.Length==0)return "Texto";
    return line.Length>40?line.Substring(0,40)+"…":line;
   }
   if(m.Tool==Tool.Step)return "Etapa "+m.Number;
   return Kind(m.Tool)+" "+Math.Max(1,m.Serial);
  }
  internal static string Kind(Tool tool){return tool==Tool.Image?"Imagem colada":Editor.ToolNames[(int)tool];}
  // Caractere da tecla no teclado em uso: Ctrl+[ e Ctrl+] seguem os colchetes onde eles estiverem (no ABNT2 ficam em
  // outras teclas que no americano). Zero para teclas mortas e sem caractere.
  internal static char KeyChar(Keys code){
   uint c=Native.MapVirtualKey((uint)(code&Keys.KeyCode),2);
   return (c&0x80000000)!=0?'\0':(char)(c&0xFFFF);
  }
 }

 // Painel Camadas, no molde do Photoshop: uma linha por objeto e a de cima é a que fica na frente; a captura é o Fundo,
 // travado na base. O olho mostra ou oculta, o cadeado trava, arrastar uma linha muda a ordem, clique duplo renomeia,
 // a régua do alto muda a opacidade e os botões de baixo sobem, descem, duplicam e excluem. O painel só mostra o documento e a seleção; quem altera (com desfazer) é o editor, pelas Actions.
 internal sealed class LayersPanel : Panel {
  readonly Document doc;
  readonly LayerList list;
  readonly ToolStripButton toFront,raise,lower,toBack,remove,duplicate;
  // Opacidade da camada selecionada: régua para arrastar e campo para digitar, sempre com o mesmo valor.
  readonly Panel opacityRow;readonly Label opacityLabel,percent;readonly OpacitySlider slider;readonly NumberField opacityField;
  Mark selected;bool syncing;
  // Botão de fechar no cabeçalho (o editor liga ao mesmo comando do F7).
  internal readonly ToolStripButton HideButton;
  internal Action<Mark> Choose{set{list.Choose=value;}}
  internal Action<Mark> ToggleHidden{set{list.ToggleHidden=value;}}
  internal Action<Mark> ToggleLocked{set{list.ToggleLocked=value;}}
  internal Action<Mark,int> Reorder{set{list.Reorder=value;}}
  // +2 para a frente, +1 sobe, -1 desce, -2 para trás.
  internal Action<int> Arrange;
  internal Action Delete,Duplicate;
  internal Action<Mark,string> Rename{set{list.Rename=value;}}
  internal Action<Mark,int> Opacity;
  // Caixa de renomear aberta (o editor deixa as teclas para ela).
  internal bool Renaming{get{return list.Renaming;}}
  internal void BeginRename(Mark m){list.BeginRename(m);}
  internal LayersPanel(Document doc){
   this.doc=doc;BackColor=Theme.Surface;Padding=new Padding(1);AccessibleName="Painel Camadas";
   var header=Strip(DockStyle.Top);
   header.Items.Add(new ToolStripLabel("Camadas"){Font=new Font("Segoe UI",10,FontStyle.Bold),ForeColor=Theme.Ink,Margin=new Padding(6,0,0,0)});
   HideButton=Button(header,"close","Ocultar painel (F7)");HideButton.Alignment=ToolStripItemAlignment.Right;
   var footer=Strip(DockStyle.Bottom);
   toFront=Button(footer,"chevrons-up","Trazer para a frente (Ctrl+Shift+])");toFront.Click+=(s,e)=>Run(2);
   raise=Button(footer,"chevron-up","Subir uma camada (Ctrl+])");raise.Click+=(s,e)=>Run(1);
   lower=Button(footer,"chevron-down","Descer uma camada (Ctrl+[)");lower.Click+=(s,e)=>Run(-1);
   toBack=Button(footer,"chevrons-down","Enviar para trás (Ctrl+Shift+[)");toBack.Click+=(s,e)=>Run(-2);
   remove=Button(footer,"trash-2","Excluir camada (Del)");remove.Alignment=ToolStripItemAlignment.Right;remove.Click+=(s,e)=>{if(Delete!=null)Delete();};
   // Itens à direita vão da borda para dentro: duplicar fica à esquerda da lixeira, como no Photoshop.
   duplicate=Button(footer,"copy","Duplicar camada (Ctrl+J)");duplicate.Alignment=ToolStripItemAlignment.Right;duplicate.Click+=(s,e)=>{if(Duplicate!=null)Duplicate();};
   opacityRow=new Panel{Dock=DockStyle.Top,Height=Dip(40),BackColor=Theme.Surface};
   opacityLabel=new Label{Text="Opacidade",AutoSize=true,ForeColor=Theme.Ink,Font=new Font("Segoe UI",9),BackColor=Color.Transparent};
   slider=new OpacitySlider{AccessibleName="Opacidade da camada"};
   opacityField=new NumberField{Minimum=0,Maximum=100,Value=100,Width=Dip(66),Height=Dip(28),AccessibleName="Opacidade da camada, em porcentagem"};
   percent=new Label{Text="%",AutoSize=true,ForeColor=Theme.Muted,Font=new Font("Segoe UI",9),BackColor=Color.Transparent};
   opacityRow.Controls.AddRange(new Control[]{opacityLabel,slider,opacityField,percent});
   opacityRow.Layout+=(s,e)=>PlaceOpacity();
   slider.ValueChanged+=(s,e)=>ChangeOpacity(slider.Value);
   opacityField.ValueChanged+=(s,e)=>ChangeOpacity((int)opacityField.Value);
   list=new LayerList(doc){Dock=DockStyle.Fill};
   // Encaixe em ordem inversa: o cabeçalho, a opacidade e o rodapé ficam nas bordas e a lista ocupa o resto.
   Controls.Add(list);Controls.Add(footer);Controls.Add(opacityRow);Controls.Add(header);
   Sync(null);
  }
  void Run(int step){if(Arrange!=null)Arrange(step);}
  int Dip(float v){return (int)Math.Round(v*DeviceDpi/96f);}
  void PlaceOpacity(){
   int h=opacityRow.ClientSize.Height,x=Dip(12),right=opacityRow.ClientSize.Width-Dip(10);
   var p=opacityLabel.PreferredSize;opacityLabel.Location=new Point(x,(h-p.Height)/2);
   var q=percent.PreferredSize;percent.Location=new Point(right-q.Width,(h-q.Height)/2);
   opacityField.Location=new Point(percent.Left-Dip(2)-opacityField.Width,(h-opacityField.Height)/2);
   int left=opacityLabel.Right+Dip(10),width=Math.Max(Dip(20),opacityField.Left-Dip(10)-left);
   slider.Bounds=new Rectangle(left,(h-Dip(24))/2,width,Dip(24));
  }
  // Régua e campo mudam juntos; o valor vai para o editor (que registra o Desfazer e redesenha).
  void ChangeOpacity(int value){
   if(syncing)return;
   syncing=true;try{if(slider.Value!=value)slider.Value=value;if(opacityField.Value!=value)opacityField.Value=value;}finally{syncing=false;}
   if(selected!=null&&Opacity!=null)Opacity(selected,value);
  }
  static ToolStrip Strip(DockStyle dock){
   return new ToolStrip{GripStyle=ToolStripGripStyle.Hidden,Dock=dock,BackColor=Theme.Surface,Renderer=new ShotStripRenderer(),ImageScalingSize=new Size(Theme.BarIconSize,Theme.BarIconSize),Padding=new Padding(4),CanOverflow=false,Font=new Font("Segoe UI",9)};
  }
  static ToolStripButton Button(ToolStrip strip,string icon,string text){
   var b=new ToolStripButton(text){DisplayStyle=ToolStripItemDisplayStyle.Image,Image=Theme.Icon(icon,Theme.Ink),AccessibleName=text,ToolTipText=text};
   strip.Items.Add(b);return b;
  }
  // Chamado pelo editor a cada atualização; só redesenha quando o documento ou a seleção mudaram.
  internal void Sync(Mark selected){
   this.selected=selected;
   list.Sync(selected);
   int index=selected==null?-1:doc.Marks.IndexOf(selected),top=doc.Marks.Count-1;
   Enable(toFront,index>=0&&index<top);Enable(raise,index>=0&&index<top);
   Enable(lower,index>0);Enable(toBack,index>0);
   Enable(remove,index>=0&&!selected.Locked);Enable(duplicate,index>=0);
   // Opacidade: da camada selecionada; o Fundo e as camadas travadas não mudam (mostram o valor, sem deixar mexer).
   bool editable=index>=0&&!selected.Locked;int value=index>=0?selected.Opacity:100;
   syncing=true;
   try{
    if(slider.Value!=value)slider.Value=value;
    // Só muda o campo se o valor for outro: atualizar no meio da digitação apagaria o que já foi digitado.
    if(opacityField.Value!=value)opacityField.Value=value;
   }finally{syncing=false;}
   if(slider.Enabled!=editable){slider.Enabled=editable;opacityField.Enabled=editable;opacityField.ForeColor=editable?Theme.Ink:Theme.Muted;opacityLabel.ForeColor=editable?Theme.Ink:Theme.Muted;opacityField.Invalidate();}
  }
  static void Enable(ToolStripItem item,bool enabled){if(item.Enabled!=enabled)item.Enabled=enabled;}
  protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);using(var p=new Pen(Theme.Border))e.Graphics.DrawRectangle(p,0,0,Width-1,Height-1);}

  // Régua de 0 a 100%: clique ou arraste para escolher, roda do mouse e setas em passos de 1 (Shift: 10).
  sealed class OpacitySlider : Control {
   int value=100;bool dragging,hover;
   internal event EventHandler ValueChanged;
   internal OpacitySlider(){
    SetStyle(ControlStyles.Selectable|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);
    BackColor=Theme.Surface;TabStop=true;Cursor=Cursors.Hand;AccessibleRole=AccessibleRole.Slider;
   }
   internal int Value{
    get{return value;}
    set{int v=Math.Max(0,Math.Min(100,value));if(v==this.value)return;this.value=v;AccessibleDescription=v+"%";Invalidate();if(ValueChanged!=null)ValueChanged(this,EventArgs.Empty);}
   }
   int Dip(float v){return (int)Math.Round(v*DeviceDpi/96f);}
   int Edge{get{return Dip(7);}}
   int ValueAt(int x){int w=Math.Max(1,Width-2*Edge);return (int)Math.Round((x-Edge)*100.0/w);}
   protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button!=MouseButtons.Left||!Enabled)return;Focus();dragging=true;Capture=true;Value=ValueAt(e.X);}
   protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(dragging)Value=ValueAt(e.X);else if(!hover){hover=true;Invalidate();}}
   protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);dragging=false;Capture=false;}
   protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
   protected override void OnMouseCaptureChanged(EventArgs e){dragging=false;base.OnMouseCaptureChanged(e);}
   protected override void OnMouseWheel(MouseEventArgs e){base.OnMouseWheel(e);if(Enabled)Value+=e.Delta>0?1:-1;}
   protected override bool IsInputKey(Keys key){Keys k=key&Keys.KeyCode;return k==Keys.Left||k==Keys.Right||k==Keys.Up||k==Keys.Down||k==Keys.Home||k==Keys.End||base.IsInputKey(key);}
   protected override void OnKeyDown(KeyEventArgs e){
    base.OnKeyDown(e);int step=e.Shift?10:1;
    switch(e.KeyCode){
     case Keys.Left:case Keys.Down:Value-=step;e.Handled=true;break;
     case Keys.Right:case Keys.Up:Value+=step;e.Handled=true;break;
     case Keys.Home:Value=0;e.Handled=true;break;
     case Keys.End:Value=100;e.Handled=true;break;
    }
   }
   protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
   protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
   protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);Invalidate();}
   protected override void OnPaint(PaintEventArgs e){
    var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
    float y=Height/2f,left=Edge,right=Width-Edge,x=left+(right-left)*value/100f,track=Dip(4);
    using(var b=new SolidBrush(Theme.Border))using(var path=Theme.Round(new RectangleF(left,y-track/2,right-left,track),track/2))g.FillPath(b,path);
    if(x>left)using(var b=new SolidBrush(Enabled?Theme.Accent:Theme.Muted))using(var path=Theme.Round(new RectangleF(left,y-track/2,x-left,track),track/2))g.FillPath(b,path);
    float r=Dip(hover||dragging||Focused?7:6);
    using(var b=new SolidBrush(Enabled?Theme.Ink:Theme.Muted))g.FillEllipse(b,x-r,y-r,2*r,2*r);
    if(Focused)using(var p=new Pen(Theme.Accent,Dip(2)))g.DrawEllipse(p,x-r-Dip(2),y-r-Dip(2),2*r+Dip(4),2*r+Dip(4));
   }
  }

  // Lista desenhada à mão: olho, miniatura, nome e cadeado em cada linha; a última linha é o Fundo.
  sealed class LayerList : Control {
   readonly Document doc;
   internal Action<Mark> Choose,ToggleHidden,ToggleLocked;
   internal Action<Mark,int> Reorder;
   internal Action<Mark,string> Rename;
   Mark selected;int version=-1,count=-1;
   // Caixa de texto sobre o nome, aberta por duplo clique ou F2.
   TextBox nameBox;Mark naming;
   internal bool Renaming{get{return nameBox!=null;}}
   int scroll;
   enum Part{None,Eye,Lock,Row}
   int hoverRow=-1;Part hoverPart;
   int pressRow=-1;Point pressAt;bool dragging;int dropSlot=-1;
   readonly ToolTip tip=new ToolTip();
   sealed class Thumb{internal int Version;internal string Key;internal Bitmap Image;}
   readonly Dictionary<Mark,Thumb> thumbs=new Dictionary<Mark,Thumb>();
   Bitmap background;

   internal LayerList(Document doc){
    this.doc=doc;DoubleBuffered=true;ResizeRedraw=true;BackColor=Theme.Surface;
    // Não recebe o foco: o teclado continua com a imagem (setas movem, Del exclui).
    SetStyle(ControlStyles.Selectable,false);
    AccessibleName="Camadas";AccessibleRole=AccessibleRole.List;
   }
   int Dip(float v){return (int)Math.Round(v*DeviceDpi/96f);}
   int RowHeight{get{return Dip(44);}}
   int Rows{get{return doc.Marks.Count+1;}}
   int MaxScroll{get{return Math.Max(0,Rows*RowHeight-Height);}}
   // Linha 0 é o topo: a camada da frente. A última linha é o Fundo (null).
   Mark At(int row){int i=doc.Marks.Count-1-row;return i>=0&&i<doc.Marks.Count?doc.Marks[i]:null;}
   int RowOf(Mark m){int i=doc.Marks.IndexOf(m);return i<0?-1:doc.Marks.Count-1-i;}

   internal void Sync(Mark selection){
    // Camada removida (desfazer, excluir) no meio da troca de nome: a caixa fecha sem renomear.
    if(nameBox!=null&&!doc.Marks.Contains(naming))EndRename(false);
    if(selection==selected&&doc.Version==version&&doc.Marks.Count==count)return;
    bool changed=selection!=selected;
    if(doc.Version!=version)Prune();
    selected=selection;version=doc.Version;count=doc.Marks.Count;
    if(changed&&selected!=null)Reveal(RowOf(selected));
    scroll=Math.Max(0,Math.Min(MaxScroll,scroll));
    Invalidate();
   }
   void Prune(){
    var gone=new List<Mark>();
    foreach(var m in thumbs.Keys)if(!doc.Marks.Contains(m))gone.Add(m);
    foreach(var m in gone){var t=thumbs[m];if(t.Image!=null)t.Image.Dispose();thumbs.Remove(m);}
   }
   void Reveal(int row){
    if(row<0)return;
    int top=row*RowHeight,bottom=top+RowHeight;
    if(top<scroll)scroll=top;else if(bottom>scroll+Height)scroll=bottom-Height;
   }
   protected override void OnResize(EventArgs e){scroll=Math.Max(0,Math.Min(MaxScroll,scroll));base.OnResize(e);}

   Rectangle RowBounds(int row){return new Rectangle(0,row*RowHeight-scroll,Width,RowHeight);}
   Rectangle EyeBounds(Rectangle r){int s=Dip(28);return new Rectangle(r.X+Dip(4),r.Y+(r.Height-s)/2,s,s);}
   Rectangle ThumbBounds(Rectangle r){int w=Dip(48),h=Dip(32);return new Rectangle(r.X+Dip(36),r.Y+(r.Height-h)/2,w,h);}
   Rectangle LockBounds(Rectangle r){int s=Dip(28);return new Rectangle(r.Right-s-Dip(8),r.Y+(r.Height-s)/2,s,s);}
   Rectangle NameBounds(Rectangle r){return Rectangle.FromLTRB(ThumbBounds(r).Right+Dip(10),r.Y,LockBounds(r).Left-Dip(4),r.Bottom);}
   int RowAt(int y){if(y<0||y>=Height)return -1;int row=(y+scroll)/RowHeight;return row<Rows?row:-1;}
   Part PartAt(Point p,out int row){
    row=RowAt(p.Y);if(row<0)return Part.None;
    var r=RowBounds(row);
    if(At(row)!=null){if(EyeBounds(r).Contains(p))return Part.Eye;if(LockBounds(r).Contains(p))return Part.Lock;}
    return Part.Row;
   }
   static Rectangle Inset(Rectangle r,int by){r.Inflate(-by,-by);return r;}

   protected override void OnPaint(PaintEventArgs e){
    var g=e.Graphics;g.Clear(Theme.Surface);
    int first=Math.Max(0,scroll/RowHeight),last=Math.Min(Rows-1,(scroll+Height)/RowHeight);
    using(var font=new Font("Segoe UI",9f))using(var line=new Pen(Theme.Border))
    for(int row=first;row<=last;row++){
     var r=RowBounds(row);if(!r.IntersectsWith(e.ClipRectangle))continue;
     var m=At(row);
     bool isSelected=m!=null&&m==selected;
     if(isSelected||row==hoverRow&&!dragging)using(var b=new SolidBrush(isSelected?Theme.Selected:Theme.Raised))g.FillRectangle(b,r);
     if(m!=null)Theme.DrawIcon(g,m.Hidden?"eye-off":"eye",m.Hidden?Theme.Muted:Theme.Ink,Inset(EyeBounds(r),Dip(5)));
     var t=ThumbBounds(r);
     var image=m==null?Background(t.Size):ThumbFor(m,t.Size);
     if(image!=null){g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;g.DrawImage(image,t);g.PixelOffsetMode=PixelOffsetMode.Default;}
     g.DrawRectangle(line,t.X-1,t.Y-1,t.Width+1,t.Height+1);
     var lockArea=LockBounds(r);
     var text=NameBounds(r);
     // Opacidade abaixo de 100% aparece à direita do nome, discreta.
     if(m!=null&&m.Opacity<100){
      string amount=m.Opacity+"%";int w=TextRenderer.MeasureText(g,amount,font,Size.Empty,TextFormatFlags.NoPadding).Width;
      TextRenderer.DrawText(g,amount,font,Rectangle.FromLTRB(text.Right-w,r.Y,text.Right,r.Bottom),Theme.Muted,TextFormatFlags.VerticalCenter|TextFormatFlags.Right|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine);
      text.Width=Math.Max(0,text.Width-w-Dip(6));
     }
     if(m==null||m!=naming)TextRenderer.DrawText(g,m==null?"Fundo":Layers.Name(m),font,text,m!=null&&m.Hidden?Theme.Muted:Theme.Ink,TextFormatFlags.VerticalCenter|TextFormatFlags.Left|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine);
     if(m==null||m.Locked)Theme.DrawIcon(g,"lock",m==null?Theme.Muted:Theme.Ink,Inset(lockArea,Dip(6)));
     else if(row==hoverRow&&!dragging)Theme.DrawIcon(g,"lock-open",Theme.Muted,Inset(lockArea,Dip(6)));
     g.DrawLine(line,r.Left+Dip(8),r.Bottom-1,r.Right-Dip(8),r.Bottom-1);
    }
    if(dragging&&dropSlot>=0){int y=dropSlot*RowHeight-scroll;using(var b=new SolidBrush(Theme.Accent))g.FillRectangle(b,Dip(4),y-Dip(1),Width-Dip(8),Dip(3));}
    if(MaxScroll>0){
     int content=Rows*RowHeight,h=Math.Max(Dip(24),Height*Height/content),y=(int)((long)(Height-h)*scroll/MaxScroll);
     using(var b=new SolidBrush(Theme.Border))g.FillRectangle(b,Width-Dip(4),y,Dip(3),h);
    }
   }

   // Miniatura do objeto recortada nele mesmo, sobre o xadrez da transparência; refeita só quando o objeto muda
   // (mover não muda a miniatura, exceto a do desfoque, que mostra a captura embaixo dele).
   Bitmap ThumbFor(Mark m,Size size){
    Thumb thumb;
    if(thumbs.TryGetValue(m,out thumb)&&thumb.Version==doc.Version&&thumb.Image!=null&&thumb.Image.Size==size)return thumb.Image;
    string key=Signature(m)+"|"+size.Width+"x"+size.Height;
    if(thumb!=null&&thumb.Key==key){thumb.Version=doc.Version;return thumb.Image;}
    if(thumb!=null&&thumb.Image!=null)thumb.Image.Dispose();
    thumb=new Thumb{Version=doc.Version,Key=key,Image=Render(m,size)};
    thumbs[m]=thumb;
    return thumb.Image;
   }
   static string Signature(Mark m){
    var o=m.Tool==Tool.Mosaic?Point.Empty:m.Rect.Location;
    var b=new StringBuilder();
    b.Append((int)m.Tool).Append('|').Append(m.Color.ToArgb()).Append('|').Append(m.Width).Append('|').Append(m.Filled).Append('|').Append(m.Text).Append('|').Append(m.FontFamily).Append('|').Append(m.FontSize).Append('|').Append(m.Bold).Append('|').Append(m.TextColor.ToArgb()).Append('|').Append(m.Number);
    b.Append('|').Append(m.A.X-o.X).Append(',').Append(m.A.Y-o.Y).Append('|').Append(m.B.X-o.X).Append(',').Append(m.B.Y-o.Y);
    foreach(var p in m.Points)b.Append(';').Append(p.X-o.X).Append(',').Append(p.Y-o.Y);
    if(m.Picture!=null)b.Append('|').Append(m.Picture.GetHashCode()).Append('|').Append(m.PictureSize).Append('|').Append(m.Angle).Append('|').Append(m.Crop);
    return b.ToString();
   }
   Bitmap Render(Mark m,Size size){
    var image=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);
    using(var g=Graphics.FromImage(image)){
     // Cor clara some no xadrez branco: objetos claros ganham o xadrez escuro.
     bool light=m.Tool!=Tool.Image&&m.Tool!=Tool.Mosaic&&Luminance(m.Color)>.6;
     Checker(g,size,light);
     if(m.Tool==Tool.Mosaic){DrawMosaic(g,m,size);return image;}
     // Texto reduzido à miniatura vira um borrão: mostra um T na cor do texto, como no Photoshop.
     if(m.Tool==Tool.Text){int side=size.Height*3/4;Theme.DrawIcon(g,"Text",Color.FromArgb(255,m.Color),new Rectangle((size.Width-side)/2,(size.Height-side)/2,side,side));return image;}
     var b=AnnotationGeometry.Bounds(m);b.Inflate(2,2);
     if(b.Width<=0||b.Height<=0)return image;
     float scale=Math.Min(3f,Math.Min((size.Width-4)/b.Width,(size.Height-4)/b.Height));
     g.TranslateTransform(size.Width/2f,size.Height/2f);g.ScaleTransform(scale,scale);g.TranslateTransform(-(b.X+b.Width/2),-(b.Y+b.Height/2));
     g.SmoothingMode=SmoothingMode.AntiAlias;
     if(m.Tool==Tool.Image&&m.Picture!=null){
      float factor=scale*m.PictureSize.Width/Math.Max(1,m.Source.Width);
      if(factor<1){float used;using(var small=Document.ScalePicture(m.Picture,factor,out used))Document.DrawMark(g,m,small,used);}
      else Document.DrawMark(g,m,m.Picture,1);
     }else Document.DrawMark(g,m);
    }
    return image;
   }
   // Desfoque: o trecho da captura embaixo dele, em blocos grandes (como o próprio efeito).
   void DrawMosaic(Graphics g,Mark m,Size size){
    var r=Rectangle.Intersect(new Rectangle(Point.Empty,doc.Original.Size),m.Rect);
    if(r.Width<=0||r.Height<=0)return;
    float scale=Math.Min((size.Width-4f)/r.Width,(size.Height-4f)/r.Height);
    int w=Math.Max(1,(int)(r.Width*scale)),h=Math.Max(1,(int)(r.Height*scale));
    using(var tiny=new Bitmap(Math.Max(1,w/6),Math.Max(1,h/6))){
     using(var tg=Graphics.FromImage(tiny)){tg.InterpolationMode=InterpolationMode.NearestNeighbor;tg.DrawImage(doc.Original,new Rectangle(0,0,tiny.Width,tiny.Height),r,GraphicsUnit.Pixel);}
     g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;
     g.DrawImage(tiny,new Rectangle((size.Width-w)/2,(size.Height-h)/2,w,h));
    }
   }
   // Fundo: a captura inteira reduzida (ela não muda, então é feita uma vez por tamanho).
   Bitmap Background(Size size){
    if(background!=null&&background.Size==size)return background;
    if(background!=null)background.Dispose();
    background=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);
    var original=doc.Original;
    double scale=Math.Min((double)size.Width/original.Width,(double)size.Height/original.Height);
    int w=Math.Max(1,(int)(original.Width*scale)),h=Math.Max(1,(int)(original.Height*scale));
    using(var g=Graphics.FromImage(background)){
     Checker(g,size,false);
     var dest=new Rectangle((size.Width-w)/2,(size.Height-h)/2,w,h);
     if(scale<1)using(var small=new Bitmap(w,h,PixelFormat.Format32bppPArgb)){Downscale.Box(original,small,new Rectangle(0,0,w,h),(double)w/original.Width,(double)h/original.Height);g.DrawImage(small,dest);}
     else{g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;g.DrawImage(original,dest);}
    }
    return background;
   }
   static double Luminance(Color c){return (.2126*c.R+.7152*c.G+.0722*c.B)/255;}
   void Checker(Graphics g,Size size,bool dark){
    int s=Math.Max(3,Dip(4));
    g.Clear(dark?Color.FromArgb(58,58,58):Color.White);
    using(var b=new SolidBrush(dark?Color.FromArgb(82,82,82):Color.FromArgb(214,214,214)))
     for(int y=0;y<size.Height;y+=s)for(int x=(y/s)%2*s;x<size.Width;x+=2*s)g.FillRectangle(b,x,y,s,s);
   }

   // Renomear: a caixa cobre o nome; Enter (ou clicar fora) confirma, Esc cancela, nome vazio volta ao automático.
   internal void BeginRename(Mark m){
    if(m==null||!doc.Marks.Contains(m))return;
    if(nameBox!=null)EndRename(true);
    int row=RowOf(m);Reveal(row);Invalidate();Update();
    var r=NameBounds(RowBounds(row));
    naming=m;
    var box=new TextBox{Text=Layers.Name(m),Font=new Font("Segoe UI",9f),BorderStyle=BorderStyle.FixedSingle,BackColor=Theme.Background,ForeColor=Theme.Ink,AccessibleName="Nome da camada"};
    box.Bounds=new Rectangle(r.X-Dip(3),r.Y+(r.Height-box.PreferredHeight)/2,Math.Max(Dip(40),r.Width+Dip(3)),box.PreferredHeight);
    // A caixa só é removida depois que o evento dela termina (tirar um controle no meio do próprio evento é frágil).
    box.KeyDown+=(s,e)=>{
     if(e.KeyCode==Keys.Enter||e.KeyCode==Keys.Escape){bool keep=e.KeyCode==Keys.Enter;e.SuppressKeyPress=true;Later(()=>{if(nameBox==box)EndRename(keep);});}
    };
    box.LostFocus+=(s,e)=>Later(()=>{if(nameBox==box)EndRename(true);});
    nameBox=box;Controls.Add(box);box.Focus();box.SelectAll();
   }
   void Later(Action action){if(IsHandleCreated&&!IsDisposed)BeginInvoke(action);}
   void EndRename(bool keep){
    var box=nameBox;var m=naming;if(box==null)return;
    nameBox=null;naming=null;
    string text=box.Text;bool hadFocus=box.Focused;
    Controls.Remove(box);box.Dispose();Invalidate();
    // O nome igual ao automático não vira nome próprio (continua acompanhando o texto ou o número da etapa).
    if(keep&&Rename!=null&&doc.Marks.Contains(m)){string name=text.Trim();if(name!=Layers.Name(m))Rename(m,name);}
    if(hadFocus&&Choose!=null&&doc.Marks.Contains(m))Choose(m);
   }

   protected override void OnMouseDoubleClick(MouseEventArgs e){
    base.OnMouseDoubleClick(e);
    if(e.Button!=MouseButtons.Left)return;
    int row;var part=PartAt(e.Location,out row);
    if(part==Part.Row&&At(row)!=null)BeginRename(At(row));
   }
   protected override void OnMouseDown(MouseEventArgs e){
    if(nameBox!=null)EndRename(true);
    if(e.Button!=MouseButtons.Left)return;
    int row;var part=PartAt(e.Location,out row);if(row<0)return;
    var m=At(row);
    if(part==Part.Eye){if(ToggleHidden!=null)ToggleHidden(m);return;}
    if(part==Part.Lock){if(ToggleLocked!=null)ToggleLocked(m);return;}
    pressRow=row;pressAt=e.Location;dragging=false;dropSlot=-1;
    if(Choose!=null)Choose(m);
   }
   protected override void OnMouseMove(MouseEventArgs e){
    if(pressRow>=0&&(e.Button&MouseButtons.Left)!=0){
     if(!dragging&&At(pressRow)!=null&&Math.Abs(e.Y-pressAt.Y)>=Dip(5)){dragging=true;Capture=true;Cursor=Cursors.SizeNS;}
     if(dragging){
      // Perto das bordas a lista rola, para levar a camada além do que está visível.
      if(e.Y<RowHeight/2)scroll=Math.Max(0,scroll-Dip(10));else if(e.Y>Height-RowHeight/2)scroll=Math.Min(MaxScroll,scroll+Dip(10));
      dropSlot=Math.Max(0,Math.Min(doc.Marks.Count,(int)Math.Round((e.Y+scroll)/(double)RowHeight)));
      Invalidate();return;
     }
    }
    int row;var part=PartAt(e.Location,out row);
    if(row!=hoverRow||part!=hoverPart){
     hoverRow=row;hoverPart=part;Invalidate();
     var m=row>=0?At(row):null;
     tip.SetToolTip(this,row<0?null:part==Part.Eye?(m.Hidden?"Mostrar camada":"Ocultar camada"):part==Part.Lock?(m.Locked?"Destravar camada":"Travar camada"):m==null?"Fundo: a captura (travada)":Layers.Name(m)+" · arraste para mudar a ordem, clique duplo renomeia");
    }
   }
   protected override void OnMouseUp(MouseEventArgs e){
    var m=pressRow>=0?At(pressRow):null;int from=pressRow,slot=dropSlot;bool drop=dragging;
    EndDrag();
    if(!drop||m==null||slot<0)return;
    // Posição na lista (de cima para baixo) depois de tirar a camada do lugar de origem → índice no documento.
    int target=slot>from?slot-1:slot;
    if(Reorder!=null)Reorder(m,doc.Marks.Count-1-target);
   }
   protected override void OnMouseCaptureChanged(EventArgs e){if(dragging&&!Capture)EndDrag();base.OnMouseCaptureChanged(e);}
   void EndDrag(){bool was=dragging;dragging=false;dropSlot=-1;pressRow=-1;Cursor=Cursors.Default;if(was){Capture=false;Invalidate();}}
   protected override void OnMouseLeave(EventArgs e){hoverRow=-1;hoverPart=Part.None;Invalidate();base.OnMouseLeave(e);}
   protected override void OnMouseWheel(MouseEventArgs e){if(nameBox!=null)EndRename(true);scroll=Math.Max(0,Math.Min(MaxScroll,scroll-e.Delta*RowHeight/120));Invalidate();base.OnMouseWheel(e);}
   protected override void Dispose(bool disposing){
    if(disposing){foreach(var t in thumbs.Values)if(t.Image!=null)t.Image.Dispose();thumbs.Clear();if(background!=null){background.Dispose();background=null;}tip.Dispose();}
    base.Dispose(disposing);
   }

   // Leitor de tela: cada linha é um item da lista, com o nome, o estado (oculta, travada) e a seleção.
   protected override AccessibleObject CreateAccessibilityInstance(){return new ListAccessible(this);}
   sealed class ListAccessible : ControlAccessibleObject {
    readonly LayerList owner;
    internal ListAccessible(LayerList owner):base(owner){this.owner=owner;}
    public override int GetChildCount(){return owner.Rows;}
    public override AccessibleObject GetChild(int index){return index>=0&&index<owner.Rows?new RowAccessible(owner,index,this):null;}
   }
   sealed class RowAccessible : AccessibleObject {
    readonly LayerList owner;readonly int row;readonly AccessibleObject parent;
    internal RowAccessible(LayerList owner,int row,AccessibleObject parent){this.owner=owner;this.row=row;this.parent=parent;}
    Mark Mark{get{return owner.At(row);}}
    public override string Name{get{var m=Mark;if(m==null)return "Fundo, travado";return Layers.Name(m)+(m.Opacity<100?", opacidade "+m.Opacity+"%":"")+(m.Hidden?", oculta":"")+(m.Locked?", travada":"");}}
    public override AccessibleRole Role{get{return AccessibleRole.ListItem;}}
    public override AccessibleStates State{get{var m=Mark;return AccessibleStates.Selectable|(m!=null&&m==owner.selected?AccessibleStates.Selected:AccessibleStates.None);}}
    public override AccessibleObject Parent{get{return parent;}}
    public override Rectangle Bounds{get{return owner.RectangleToScreen(owner.RowBounds(row));}}
    public override string DefaultAction{get{return "Selecionar";}}
    public override void DoDefaultAction(){if(owner.Choose!=null)owner.Choose(Mark);}
   }
  }
 }
}
