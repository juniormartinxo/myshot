using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace MyShot {
 // Editor: barra de ferramentas flutuante no topo e, logo abaixo, uma linha fixa com as opções da ferramenta ativa
 // (cor, espessura, opacidade, preenchimento, fonte, editar e excluir). A imagem fica abaixo das duas.
 internal sealed class Editor : Form {
  readonly Document doc;readonly Home home;readonly Canvas canvas=new Canvas();
  readonly Label info=new Label{Dock=DockStyle.Bottom,Height=34,Padding=new Padding(16,8,0,0),Font=new Font("Segoe UI",9),ForeColor=Theme.Muted,BackColor=Theme.Surface,AutoEllipsis=true};
  readonly ToolStrip toolbar=new ToolStrip{GripStyle=ToolStripGripStyle.Hidden,Dock=DockStyle.None,AutoSize=true,BackColor=Theme.Surface,Renderer=new ShotStripRenderer(),ImageScalingSize=new Size(Theme.BarIconSize,Theme.BarIconSize),Padding=new Padding(6),Font=new Font("Segoe UI",9)};
  readonly FlowLayoutPanel optionsRow=new FlowLayoutPanel{Dock=DockStyle.None,AutoSize=false,WrapContents=false,BackColor=Theme.Surface,Padding=new Padding(12,8,12,8)};
  readonly ToolStripButton undo,redo,moveButton,layersButton;
  // Painel Camadas à direita (F7): cada objeto é uma camada, na ordem em que é desenhado.
  readonly LayersPanel layers;
  // Estado guardado à parte: Visible do painel é falso enquanto a janela ainda não apareceu.
  bool layersOpen;
  readonly ActionButton colorButton,stepTextButton;
  readonly Label colorLabel=Theme.Label("Cor:",9,true),stepTextLabel=Theme.Label("Fonte:",9,true);
  readonly NumberField widthInput,opacityInput,fontInput;
  readonly CheckBox fillInput;
  readonly Button fontButton,editTextButton,deleteButton;
  internal static readonly string[] ToolNames={"Linha","Retângulo","Elipse","Seta","Desenho","Texto","Desfoque","Etapa","Polígono","Face"};
  InlineTextEditor textEditor;Mark textTarget,textSnapshot;bool textIsNew;
  Mark polygon;
  // Vértices desfeitos do polígono/face em andamento, na ordem para Refazer.
  readonly System.Collections.Generic.Stack<Point> polygonRedo=new System.Collections.Generic.Stack<Point>();
  Tool selectedTool=Tool.Arrow;Mark pending,selectedMark,movePreview;Point moveStart;bool moving,moveMode,dirty=true;bool copied;
  // Alça da imagem colada sendo arrastada: 0 a 3 são os cantos (redimensionar), 4 é a alça de girar, -1 nenhuma.
  int imageGrip=-1;bool altCropped;
  // Teclas modificadoras lidas durante o arraste; os testes trocam por um valor fixo.
  internal static Func<Keys> Modifiers=()=>Control.ModifierKeys;

  // Captura de área livre tem transparência: o salvamento oferece só PNG, porque JPG e BMP não guardam transparência.
  internal bool KeepsTransparency;
  internal Editor(Bitmap source,Home owner) {
   home=owner;doc=new Document(source);UI.Style(this);Text="MyShot · Editor";ClientSize=new Size(1200,760);MinimumSize=new Size(940,560);

   Add("Nova captura",()=>home.BeginCapture(false,false)).Image=Theme.Icon("capture",Theme.Ink);
   toolbar.Items.Add(Gap());
   undo=Add("Desfazer",()=>History(false));undo.Image=Theme.Icon("undo",Theme.Ink);undo.ToolTipText="Desfazer (Ctrl+Z)";
   redo=Add("Refazer",()=>History(true));redo.Image=Theme.Icon("redo",Theme.Ink);redo.ToolTipText="Refazer (Ctrl+Y)";
   toolbar.Items.Add(Gap());
   moveButton=Add("Mover",SelectMove);moveButton.Tag="move";moveButton.Image=Theme.Icon("move",Theme.Ink);moveButton.ToolTipText="Selecionar e mover objetos (V)";
   for(int i=0;i<ToolNames.Length;i++){Tool t=(Tool)i;var b=Add(ToolNames[i],()=>SelectTool(t));b.Tag=t;b.Image=Theme.Icon(t.ToString(),Theme.Ink);b.ToolTipText=ToolNames[i];}
   var paste=Add("Colar imagem",PasteImage);paste.Image=Theme.Icon("clipboard-paste",Theme.Ink);paste.ToolTipText="Colar imagem por cima (Ctrl+V)";
   toolbar.Items.Add(Gap());
   layersButton=Add("Camadas",ToggleLayers);layersButton.Image=Theme.Icon("layers",Theme.Ink);layersButton.ToolTipText="Painel Camadas (F7)";
   toolbar.Items.Add(Gap());
   var copy=Add("Copiar",Copy);copy.Image=Theme.Icon("copy",Theme.Ink);copy.ToolTipText="Copiar imagem (Ctrl+C)";
   var save=Add("Salvar",Save);save.Tag="primary";save.Image=Theme.Icon("save",Theme.OnAccent);save.ToolTipText="Salvar imagem (Ctrl+S)";
   toolbar.Items.Add(Gap());
   var close=Add("Fechar",()=>Close());close.Image=Theme.Icon("close",Theme.Ink);close.ToolTipText="Fechar editor (Esc)";

   colorButton=(ActionButton)UI.Button("",()=>{using(var dialog=new ColorDialog{Color=Color.FromArgb(home.Prefs.Color),FullOpen=true})if(dialog.ShowDialog(this)==DialogResult.OK){home.Prefs.Color=dialog.Color.ToArgb();colorButton.Swatch=dialog.Color;colorButton.Invalidate();Store();}},false);
   colorButton.AccessibleName="Cor";ColorSwatchButton(colorButton,colorLabel);colorButton.Swatch=Color.FromArgb(home.Prefs.Color);optionsRow.Controls.Add(ColorPair(colorLabel,colorButton));
   stepTextButton=(ActionButton)UI.Button("",()=>{using(var dialog=new ColorDialog{Color=Color.FromArgb(home.Prefs.StepTextColor),FullOpen=true})if(dialog.ShowDialog(this)==DialogResult.OK){home.Prefs.StepTextColor=dialog.Color.ToArgb();stepTextButton.Swatch=dialog.Color;stepTextButton.Invalidate();Store();}},false);
   stepTextButton.AccessibleName="Cor da fonte";ColorSwatchButton(stepTextButton,stepTextLabel);stepTextButton.Swatch=Color.FromArgb(home.Prefs.StepTextColor);optionsRow.Controls.Add(ColorPair(stepTextLabel,stepTextButton));
   widthInput=AddNumber("Espessura (px)",1,40,home.Prefs.Thickness,v=>home.Prefs.Thickness=v);
   opacityInput=AddNumber("Opacidade (%)",5,100,home.Prefs.Opacity,v=>home.Prefs.Opacity=v);
   fillInput=new CheckBox{Text="Preencher",AutoSize=true,Checked=home.Prefs.Filled,Margin=new Padding(0,8,14,0)};fillInput.CheckedChanged+=(s,e)=>{home.Prefs.Filled=fillInput.Checked;Store();};optionsRow.Controls.Add(fillInput);
   fontInput=AddNumber("Tamanho do texto (px)",8,120,home.Prefs.FontSize,v=>home.Prefs.FontSize=v);
   fontButton=UI.Button("Escolher fonte",()=>{using(var dialog=new FontDialog{Font=new Font(home.Prefs.FontFamily,home.Prefs.FontSize,GraphicsUnit.Pixel),MinSize=8,MaxSize=120})if(dialog.ShowDialog(this)==DialogResult.OK){home.Prefs.FontFamily=dialog.Font.FontFamily.Name;Store();}},false);fontButton.Margin=new Padding(0,0,14,0);optionsRow.Controls.Add(fontButton);
   editTextButton=UI.Button("Editar texto",EditSelectedText,false);editTextButton.Margin=new Padding(0,0,10,0);optionsRow.Controls.Add(editTextButton);
   deleteButton=UI.Button("Excluir (Del)",DeleteSelected,false);optionsRow.Controls.Add(deleteButton);

   layersOpen=!home.Prefs.LayersHidden;layers=new LayersPanel(doc){Visible=layersOpen};
   layers.Choose=SelectLayer;layers.ToggleHidden=ToggleHidden;layers.ToggleLocked=ToggleLocked;layers.Reorder=ReorderLayer;layers.Arrange=Arrange;layers.Delete=DeleteSelected;
   layers.Duplicate=DuplicateLayer;layers.Rename=RenameLayer;layers.Opacity=SetLayerOpacity;
   layers.HideButton.Click+=(s,e)=>ToggleLayers();
   layersButton.Checked=layersOpen;

   // A imagem é preenchida primeiro; barra, linha de opções e painel Camadas ficam por cima dela.
   Controls.Add(canvas);Controls.Add(info);Controls.Add(toolbar);Controls.Add(optionsRow);Controls.Add(layers);
   canvas.SendToBack();toolbar.BringToFront();optionsRow.BringToFront();layers.BringToFront();
   canvas.MouseDown+=Down;canvas.MouseMove+=MovePointer;canvas.MouseUp+=Up;canvas.MouseDoubleClick+=EditDoubleClick;canvas.MouseCaptureChanged+=(s,e)=>{if(polygon==null&&!canvas.Capture&&(pending!=null||moving||imageGrip>=0))CancelInteraction();};
   FormClosing+=(s,e)=>{if(dirty&&!copied&&MessageBox.Show(this,"Descartar esta captura sem salvar ou copiar?","MyShot",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)e.Cancel=true;};
   Resize+=(s,e)=>LayoutChrome();DpiChanged+=(s,e)=>LayoutChrome();
   canvas.Prepare=PaintDue;
   LayoutChrome();SelectTool(selectedTool);RefreshImage();
  }

  int Dip(int value){return (int)Math.Round(value*DeviceDpi/96f);}
  // Barra no topo, linha de opções logo abaixo (centralizada); a imagem começa abaixo das duas.
  void LayoutChrome(){
   toolbar.Size=toolbar.GetPreferredSize(Size.Empty);
   toolbar.Location=new Point(Math.Max(8,(ClientSize.Width-toolbar.Width)/2),Dip(12));
   // Altura fixa, e o espaço continua reservado mesmo com a linha escondida: trocar a seleção não pode deslocar a imagem.
   optionsRow.Size=new Size(optionsRow.GetPreferredSize(Size.Empty).Width,Dip(56));
   optionsRow.Location=new Point(Math.Max(8,(ClientSize.Width-optionsRow.Width)/2),toolbar.Bottom+Dip(6));
   canvas.TopInset=optionsRow.Bottom+Dip(12);
   // Painel Camadas à direita, da altura da imagem até o rodapé; a imagem se encaixa no espaço que sobra.
   int panelWidth=Dip(264),margin=Dip(12);
   layers.Bounds=new Rectangle(ClientSize.Width-panelWidth-margin,canvas.TopInset,panelWidth,Math.Max(Dip(140),ClientSize.Height-info.Height-canvas.TopInset-margin));
   canvas.RightInset=layersOpen?panelWidth+margin:0;
   canvas.Invalidate();
  }
  void ToggleLayers(){
   layersOpen=!layersOpen;layers.Visible=layersOpen;layersButton.Checked=layersOpen;
   home.Prefs.LayersHidden=!layersOpen;Store();
   LayoutChrome();if(textEditor!=null)PlaceTextEditor();
  }
  // Espaço do tamanho de um botão entre os grupos da barra (no lugar dos traços verticais), para caber um botão novo.
  ToolStripItem Gap(){int pad=Dip(7),side=Theme.BarIconSize+2*pad;return new ToolStripLabel{AutoSize=false,Size=new Size(side,side),Margin=Padding.Empty};}
  ToolStripButton Add(string text,Action action){int pad=Dip(7),side=Theme.BarIconSize+2*pad;var b=new ToolStripButton(text){DisplayStyle=ToolStripItemDisplayStyle.Image,AutoSize=false,Size=new Size(side,side),Padding=new Padding(pad),ImageAlign=ContentAlignment.MiddleCenter,Margin=new Padding(1,0,1,0),AccessibleName=text,ToolTipText=text};b.Click+=(s,e)=>action();toolbar.Items.Add(b);return b;}
  // Rótulo e campo numérico lado a lado na linha de opções; o rótulo some junto com o campo.
  NumberField AddNumber(string text,int min,int max,int value,Action<int> set){
   var label=Theme.Label(text,9,true);label.Margin=new Padding(0,10,6,0);optionsRow.Controls.Add(label);
   var n=new NumberField{Minimum=min,Maximum=max,Value=value,Width=64,Margin=new Padding(0,6,16,0),AccessibleName=text,Tag=label};
   n.ValueChanged+=(s,e)=>{set((int)n.Value);Store();};optionsRow.Controls.Add(n);return n;
  }
  void Store(){try{home.Persist();}catch(Exception e){info.Text="Preferências não salvas: "+e.Message;}}
  // Rótulo e seletor de cor sempre juntos, na ordem rótulo → bolinha, dentro de um grupo próprio da linha de opções.
  static FlowLayoutPanel ColorPair(Label label,ActionButton button){
   var pair=new FlowLayoutPanel{AutoSize=true,WrapContents=false,Margin=Padding.Empty,BackColor=Theme.Surface,Dock=DockStyle.None};
   pair.Controls.Add(label);pair.Controls.Add(button);
   pair.Tag=button;
   return pair;
  }
  // Botão só com a bolinha da cor (sem texto); o rótulo "Fundo:"/"Fonte:"/"Cor:" fica num controle à esquerda.
  static void ColorSwatchButton(ActionButton button,Label label){
   button.AutoSize=false;button.MinimumSize=new Size(40,34);button.Size=new Size(40,34);button.Margin=new Padding(0,4,14,0);button.Tag=label;
   label.Margin=new Padding(0,10,6,0);
  }
  void SelectTool(Tool tool){CancelInteraction();moveMode=false;selectedMark=null;selectedTool=tool;UpdateInspector();canvas.Cursor=Cursors.Cross;RefreshPreview();}
  void SelectMove(){CancelInteraction();moveMode=true;UpdateInspector();canvas.Cursor=Cursors.Default;canvas.Focus();RefreshPreview();}
  // Mostra na linha de opções só o que a ferramenta ativa (ou o objeto selecionado, no modo Mover) usa.
  void UpdateInspector(){
   foreach(ToolStripItem item in toolbar.Items){var button=item as ToolStripButton;if(button!=null&&(button==moveButton||button.Tag is Tool))button.Checked=button==moveButton?moveMode:!moveMode&&(Tool)button.Tag==selectedTool;}
   bool text=selectedTool==Tool.Text||selectedTool==Tool.Step;
   fillInput.Visible=!moveMode&&(selectedTool==Tool.Rectangle||selectedTool==Tool.Ellipse||selectedTool==Tool.Polygon||selectedTool==Tool.Face);
   PropertyVisible(fontInput,!moveMode&&text);fontButton.Visible=!moveMode&&text;
   PropertyVisible(widthInput,!moveMode&&!text);PropertyVisible(opacityInput,!moveMode&&selectedTool!=Tool.Mosaic);PropertyVisible(colorButton,!moveMode&&selectedTool!=Tool.Mosaic);
   PropertyVisible(stepTextButton,!moveMode&&selectedTool==Tool.Step);colorLabel.Text=selectedTool==Tool.Step?"Fundo:":selectedTool==Tool.Text?"Fonte:":"Cor:";
   ((Label)widthInput.Tag).Text=selectedTool==Tool.Mosaic?"Tamanho do desfoque":"Espessura (px)";
   bool canEdit=moveMode&&Editable(selectedMark)&&selectedMark.Tool==Tool.Text,canDelete=moveMode&&selectedMark!=null&&!selectedMark.Locked;
   editTextButton.Visible=canEdit;deleteButton.Visible=canDelete;
   // No modo Mover a linha só tem Editar texto e Excluir: sem nenhum dos dois (nada selecionado ou camada travada),
   // ela some em vez de ficar um retângulo vazio. (Visible dos botões é falso enquanto a linha está escondida.)
   optionsRow.Visible=!moveMode||canEdit||canDelete;
   LayoutChrome();
  }
  // Camada que pode ser movida e editada: visível e destravada.
  static bool Editable(Mark m){return m!=null&&!m.Hidden&&!m.Locked;}
  static void PropertyVisible(Control control,bool visible){control.Visible=visible;var label=control.Tag as Control;if(label!=null)label.Visible=visible;}
  // A imagem da tela fica num bitmap em tamanho real reaproveitado (frame); o Canvas guarda uma cópia já reduzida para a tela.
  // "shown" é a área em que o frame mostra uma prévia ainda não confirmada (texto em edição, desfoque sendo desenhado).
  Bitmap frame;Rectangle shown;bool previewDue;
  // Modo ao vivo: o objeto sendo desenhado, arrastado, redimensionado ou girado (e o que está acima dele) sai do frame e é
  // pintado direto na tela, já na escala da tela, a cada quadro. O frame em tamanho real só é refeito ao começar e ao soltar.
  // Refazer a captura em tamanho real e reduzi-la a cada movimento do mouse deixava o editor pesado com objetos grandes.
  bool live;System.Collections.Generic.List<Mark> liveAbove;Rectangle liveHidden,liveScreen;
  sealed class LivePicture{internal Bitmap Small;internal float Scale;}
  readonly System.Collections.Generic.Dictionary<Bitmap,LivePicture> livePictures=new System.Collections.Generic.Dictionary<Bitmap,LivePicture>();
  Mark LiveObject{get{return movePreview??pending;}}
  void RefreshImage(){Repaint(null);}
  void RefreshPreview(Rectangle extra=default(Rectangle)){
   if(live){
    if(LiveObject!=null&&Empty(extra)&&textEditor==null){InvalidateLive();Decorate();return;}
    EndLive(extra);Decorate();return;
   }
   Repaint(Join(Join(shown,PreviewArea()),extra));
  }
  void Changed(){dirty=true;copied=false;RefreshImage();}
  // Mudança confirmada que só afeta uma área conhecida.
  void ChangedIn(Rectangle area){dirty=true;copied=false;RefreshPreview(area);}
  // Movimento do mouse durante uma interação: ao vivo quando dá; senão (desfoque) a prévia é refeita uma vez por quadro.
  void Live(){if(StartLive()){InvalidateLive();Decorate();}else{previewDue=true;canvas.Redraw();}}
  void PaintDue(){if(previewDue)Repaint(Join(shown,PreviewArea()));}
  Rectangle PreviewArea(){
   var area=Area(pending);
   if(movePreview!=null)area=Join(area,Join(Area(movePreview),Area(selectedMark)));
   if(textEditor!=null)area=Join(area,Area(textTarget));
   return area;
  }
  // Área que um objeto pinta, com folga para traço, antisserrilhado e texto.
  static Rectangle Area(Mark m){return m==null?Rectangle.Empty:Document.Reach(m);}
  static bool Empty(Rectangle r){return r.Width<=0||r.Height<=0;}
  static Rectangle Join(Rectangle a,Rectangle b){if(Empty(a))return b;if(Empty(b))return a;return Rectangle.Union(a,b);}
  void Repaint(Rectangle? area){
   previewDue=false;
   if(live)EndLive(Rectangle.Empty);
   if(frame==null||!area.HasValue){
    if(frame==null){frame=new Bitmap(doc.Original.Width,doc.Original.Height,System.Drawing.Imaging.PixelFormat.Format32bppArgb);canvas.Image=frame;}
    doc.RenderInto(frame,new Rectangle(Point.Empty,frame.Size),pending,selectedMark,movePreview);canvas.ImageChanged(null);
   }else if(!Empty(area.Value))canvas.ImageChanged(doc.RenderInto(frame,area.Value,pending,selectedMark,movePreview));
   // ImageChanged pede a pintura só do trecho refeito, e a moldura de seleção pede a do lugar antigo e do novo.
   shown=PreviewArea();
   Decorate();
  }
  // Seleção, botões de histórico e rodapé; não redesenha a imagem.
  void Decorate(){
   if(selectedMark!=null&&!doc.Marks.Contains(selectedMark)){selectedMark=null;UpdateInspector();}
   bool image=ImageSelected;
   // Camada oculta selecionada não mostra moldura; travada mostra só o contorno, sem alças.
   var framed=moveMode&&selectedMark!=null&&!selectedMark.Hidden?movePreview??selectedMark:null;
   canvas.SelectedBounds=framed!=null&&!image?(RectangleF?)AnnotationGeometry.Bounds(framed):null;
   canvas.Frame=image?PictureGeometry.Corners(framed):null;
   undo.Enabled=polygon!=null||doc.CanUndo;redo.Enabled=polygon!=null?polygonRedo.Count>0:doc.CanRedo;
   string text=doc.Original.Width+" × "+doc.Original.Height+" px  ·  "+doc.Marks.Count+" anotações  ·  "+(image?"Imagem: arraste para mover  ·  cantos e bordas redimensionam (Alt: recorta)  ·  alça de cima gira (Shift: 15°)  ·  Del exclui":
    moveMode&&selectedMark!=null&&selectedMark.Hidden?"Camada oculta: clique no olho do painel Camadas para mostrar":
    moveMode&&selectedMark!=null&&selectedMark.Locked?"Camada travada: clique no cadeado do painel Camadas para destravar":
    moveMode?"Mover: arraste um objeto  ·  Ctrl+] e Ctrl+[ mudam a ordem das camadas  ·  Ctrl+J duplica  ·  Esc cancela":"V: selecionar e mover objetos  ·  Ctrl+V: colar imagem  ·  F7: painel Camadas");
   if(info.Text!=text)info.Text=text;
   layers.Sync(moveMode?selectedMark:null);
  }
  // Entra no modo ao vivo: tira do frame o objeto arrastado e tudo o que está acima dele (e qualquer prévia antiga).
  // Fica de fora quando há desfoque envolvido, porque ele depende dos pixels de baixo em tamanho real.
  bool StartLive(){
   if(live)return true;
   var item=LiveObject;
   if(frame==null||textEditor!=null||item==null||item.Tool==Tool.Mosaic)return false;
   int index=movePreview!=null?doc.Marks.IndexOf(selectedMark):doc.Marks.Count;
   if(index<0)return false;
   var above=new System.Collections.Generic.List<Mark>();
   for(int i=index+1;i<doc.Marks.Count;i++){var m=doc.Marks[i];if(m.Hidden)continue;if(m.Tool==Tool.Mosaic)return false;above.Add(m);}
   var hidden=shown;
   if(movePreview!=null){hidden=Join(hidden,Area(selectedMark));foreach(var m in above)hidden=Join(hidden,Area(m));}
   live=true;liveAbove=above;liveScreen=Rectangle.Empty;shown=Rectangle.Empty;
   float scale=canvas.ImageScale;CachePicture(item,scale);foreach(var m in above)CachePicture(m,scale);
   liveHidden=Empty(hidden)?Rectangle.Empty:doc.RenderInto(frame,hidden,null,null,null,index);
   if(!Empty(liveHidden))canvas.ImageChanged(liveHidden);
   canvas.Overlay=DrawLive;
   return true;
  }
  // Sai do modo ao vivo: o frame volta a mostrar o estado atual onde estava escondido, onde algo mudou e onde houver prévia.
  void EndLive(Rectangle changed){
   if(!live)return;
   live=false;canvas.Overlay=null;liveAbove=null;
   foreach(var picture in livePictures.Values)if(picture.Small!=null)picture.Small.Dispose();
   livePictures.Clear();
   foreach(var area in Merge(liveHidden,changed,PreviewArea()))canvas.ImageChanged(doc.RenderInto(frame,area,pending,selectedMark,movePreview));
   canvas.Redraw(liveScreen);
   liveHidden=Rectangle.Empty;liveScreen=Rectangle.Empty;shown=PreviewArea();
  }
  // Junta áreas que se sobrepõem quando a união não custa mais que redesenhar as duas: ao soltar, o lugar de onde o objeto
  // saiu e o lugar onde ficou costumam se cobrir quase inteiros, e redesenhar duas vezes dobrava o tempo.
  static System.Collections.Generic.List<Rectangle> Merge(params Rectangle[] areas){
   var list=new System.Collections.Generic.List<Rectangle>();
   foreach(var a in areas)if(!Empty(a))list.Add(a);
   for(bool merged=true;merged;){
    merged=false;
    for(int i=0;i<list.Count&&!merged;i++)for(int j=i+1;j<list.Count&&!merged;j++){
     var a=list[i];var b=list[j];var union=Rectangle.Union(a,b);
     if((long)union.Width*union.Height<=(long)a.Width*a.Height+(long)b.Width*b.Height){list[i]=union;list.RemoveAt(j);merged=true;}
    }
   }
   return list;
  }
  // Só a parte da tela por onde o objeto passou é pintada de novo (a moldura e as alças pedem a própria pintura ao mudar).
  void InvalidateLive(){
   var screen=canvas.ToScreen(Area(LiveObject));
   if(!Empty(screen))screen.Inflate(2,2);
   canvas.Redraw(Join(liveScreen,screen));liveScreen=screen;
  }
  void DrawLive(Graphics g){
   if(LiveObject!=null)DrawLiveMark(g,LiveObject);
   if(liveAbove!=null)foreach(var m in liveAbove)DrawLiveMark(g,m);
  }
  void DrawLiveMark(Graphics g,Mark m){
   if(m.Opacity<=0)return;
   if(m.Opacity<100){DrawLiveFaded(g,m);return;}
   DrawLiveSolid(g,m);
  }
  // Camada com opacidade durante o arraste: desenhada na escala da tela numa camada à parte, que entra com a opacidade
  // (como na exportação), só no trecho que está sendo pintado.
  void DrawLiveFaded(Graphics g,Mark m){
   var world=g.Transform;
   var screen=Rectangle.Intersect(Rectangle.Intersect(canvas.ToScreen(Area(m)),canvas.View),canvas.ToScreen(Rectangle.Ceiling(g.VisibleClipBounds)));
   if(screen.Width<=0||screen.Height<=0){world.Dispose();return;}
   using(world)using(var layer=new Bitmap(screen.Width,screen.Height,PixelFormat.Format32bppPArgb)){
    using(var lg=Graphics.FromImage(layer)){lg.Transform=world;lg.TranslateTransform(-screen.X,-screen.Y,MatrixOrder.Append);DrawLiveSolid(lg,m);}
    Document.Fade(layer,m.Opacity/100f);
    var state=g.Save();
    g.ResetTransform();g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;
    g.DrawImage(layer,new Rectangle(screen.X,screen.Y,screen.Width,screen.Height),0,0,screen.Width,screen.Height,GraphicsUnit.Pixel);
    g.Restore(state);
   }
  }
  void DrawLiveSolid(Graphics g,Mark m){
   if(m.Tool==Tool.Image&&m.Picture!=null){LivePicture picture;if(livePictures.TryGetValue(m.Picture,out picture)&&picture.Small!=null)Document.DrawMark(g,m,picture.Small,picture.Scale);else Document.DrawMark(g,m,m.Picture,1);return;}
   Document.DrawMark(g,m);
  }
  // Imagem colada bem maior que o tamanho em que aparece na tela ganha uma cópia reduzida para o arraste.
  void CachePicture(Mark m,float screenScale){
   if(m.Tool!=Tool.Image||m.Picture==null||livePictures.ContainsKey(m.Picture))return;
   float factor=screenScale*m.PictureSize.Width/Math.Max(1,m.Source.Width);
   var picture=new LivePicture();
   if(factor<.9f)picture.Small=Document.ScalePicture(m.Picture,factor,out picture.Scale);
   livePictures[m.Picture]=picture;
  }
  void Down(object s,MouseEventArgs e){
   if(textEditor!=null){textEditor.Confirm();return;}
   // As alças da imagem selecionada vêm antes de tudo; a de girar fica acima da imagem e pode estar fora da área da captura.
   if(moveMode&&e.Button==MouseButtons.Left){int grip=ImageGripAt(e.Location);if(grip>=0){imageGrip=grip;altCropped=false;movePreview=null;canvas.Capture=true;return;}}
   if((selectedTool==Tool.Polygon||selectedTool==Tool.Face)&&!moveMode&&e.Button==MouseButtons.Left&&canvas.View.Contains(e.Location)){AddPolygonPoint(Geometry.ImagePoint(e.Location,canvas.View,doc.Original.Size));return;}
   if(e.Button!=MouseButtons.Left||!canvas.View.Contains(e.Location))return;
   var p=Geometry.ImagePoint(e.Location,canvas.View,doc.Original.Size);var pref=home.Prefs;
   canvas.Focus();
   if(moveMode){selectedMark=doc.HitTest(p,HitTolerance());movePreview=null;moving=selectedMark!=null;moveStart=p;UpdateInspector();if(moving){canvas.Capture=true;canvas.Cursor=Cursors.SizeAll;}RefreshPreview();return;}
   var mark=new Mark{Tool=selectedTool,A=p,B=p,Color=Color.FromArgb((int)(255*pref.Opacity/100.0),Color.FromArgb(pref.Color)),TextColor=Color.FromArgb(pref.StepTextColor),Width=pref.Thickness,Filled=pref.Filled,FontSize=pref.FontSize,FontFamily=pref.FontFamily,Number=doc.NextStep};
   if(selectedTool==Tool.Text){StartTextEdit(mark,true);return;}
   if(selectedTool==Tool.Step){doc.Add(mark);ChangedIn(Area(mark));return;}
   mark.Points.Add(p);pending=mark;canvas.Capture=true;
  }
  float HitTolerance(){return 6f*canvas.DeviceDpi/96*doc.Original.Width/Math.Max(1,canvas.View.Width);}
  void MovePointer(object s,MouseEventArgs e){
   var p=Geometry.ImagePoint(e.Location,canvas.View,doc.Original.Size);
   if(polygon!=null){var preview=OpenPreview(polygon);preview.Points.Add(p);pending=preview;Live();return;}
   if(imageGrip>=0){var keys=Modifiers();bool crop=(keys&Keys.Alt)!=0&&imageGrip!=RotateGrip;altCropped|=crop;movePreview=TransformedImage(selectedMark,imageGrip,ToImage(e.Location),(keys&Keys.Shift)!=0,crop);Live();return;}
   if(moving){var delta=AnnotationGeometry.LimitMove(selectedMark,new Point(p.X-moveStart.X,p.Y-moveStart.Y),doc.Original.Size);movePreview=selectedMark.Translated(delta);Live();return;}
   if(pending==null){if(moveMode){int grip=ImageGripAt(e.Location);canvas.Cursor=grip==RotateGrip?Cursors.Hand:grip==0||grip==2?Cursors.SizeNWSE:grip==1||grip==3?Cursors.SizeNESW:grip==4||grip==6?Cursors.SizeNS:grip==5||grip==7?Cursors.SizeWE:canvas.View.Contains(e.Location)&&doc.HitTest(p,HitTolerance())!=null?Cursors.SizeAll:Cursors.Default;}return;}
   pending.B=p;if(pending.Tool==Tool.Pencil)pending.Points.Add(pending.B);Live();
  }
  void Up(object s,MouseEventArgs e){if(polygon!=null)return;if(e.Button!=MouseButtons.Left||(!moving&&pending==null&&imageGrip<0))return;MovePointer(s,e);CommitInteraction();}
  void CommitInteraction(){
   bool changed=false;var area=Rectangle.Empty;
   if(moving&&movePreview!=null){changed=doc.Move(selectedMark,new Point(movePreview.A.X-selectedMark.A.X,movePreview.A.Y-selectedMark.A.Y));area=Area(selectedMark);}
   if(imageGrip>=0&&movePreview!=null){changed=doc.Place(selectedMark,movePreview.A,movePreview.PictureSize,movePreview.Angle,movePreview.Crop);area=Area(selectedMark);}
   imageGrip=-1;
   if(pending!=null&&(pending.A!=pending.B||pending.Tool==Tool.Pencil)){doc.Add(pending);changed=true;area=Area(pending);}
   moving=false;movePreview=null;pending=null;canvas.Capture=false;if(changed)ChangedIn(area);else RefreshPreview();
  }
  void CancelInteraction(){polygon=null;polygonRedo.Clear();imageGrip=-1;moving=false;movePreview=null;pending=null;canvas.Capture=false;RefreshPreview();}
  void EditDoubleClick(object sender,MouseEventArgs e){
   if(polygon!=null){FinishPolygon();return;}
   if(!moveMode||e.Button!=MouseButtons.Left||!canvas.View.Contains(e.Location))return;
   var mark=doc.HitTest(Geometry.ImagePoint(e.Location,canvas.View,doc.Original.Size),HitTolerance());
   if(mark==null||mark.Tool!=Tool.Text)return;
   CancelInteraction();selectedMark=mark;UpdateInspector();RefreshPreview();EditSelectedText();
  }
  void EditSelectedText(){
   if(!Editable(selectedMark)||selectedMark.Tool!=Tool.Text)return;
   StartTextEdit(selectedMark,false);
  }
  void DeleteSelected(){
   if(selectedMark==null||selectedMark.Locked)return;CancelInteraction();var area=Area(selectedMark);if(doc.Delete(selectedMark))ChangedIn(area);canvas.Focus();canvas.Cursor=Cursors.Default;
  }
  void History(bool forward){if(polygon!=null){StepPolygon(forward);return;}if(textEditor!=null)textEditor.Confirm();CancelInteraction();if(forward)doc.Redo();else doc.Undo();UpdateInspector();Changed();}
  void Save(){if(textEditor!=null)textEditor.Confirm();if(moving||pending!=null||imageGrip>=0)CommitInteraction();using(var dialog=new SaveFileDialog{Filter=KeepsTransparency?"PNG (*.png)|*.png":"PNG (*.png)|*.png|JPEG (*.jpg)|*.jpg|Bitmap (*.bmp)|*.bmp",FilterIndex=KeepsTransparency?1:home.Prefs.Format=="jpg"?2:home.Prefs.Format=="bmp"?3:1,InitialDirectory=home.Prefs.Folder,FileName="MyShot-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"),AddExtension=true,OverwritePrompt=true}){if(dialog.ShowDialog(this)!=DialogResult.OK)return;try{doc.Save(dialog.FileName);dirty=false;Close();}catch(Exception e){UI.Error(this,e);}}}
  void Copy(){if(textEditor!=null)textEditor.Confirm();if(moving||pending!=null||imageGrip>=0)CommitInteraction();try{using(var bitmap=doc.Render(null)){var data=new DataObject();data.SetData(DataFormats.Bitmap,true,bitmap);Clipboard.SetDataObject(data,true,5,100);}copied=true;Close();}catch(Exception e){UI.Error(this,e);}}
  protected override bool ProcessCmdKey(ref Message msg,Keys key){
   if(polygon!=null){if(key==Keys.Enter){FinishPolygon();return true;}if(key==Keys.Escape){CancelPolygon();return true;}}
   if(textEditor!=null){if(key==Keys.Escape){textEditor.Cancel();return true;}if(key==(Keys.Control|Keys.Enter)){textEditor.Confirm();return true;}return base.ProcessCmdKey(ref msg,key);}
   // Renomeando uma camada: as teclas são da caixa de texto (Enter confirma, Esc cancela, Ctrl+Z desfaz a digitação).
   if(layers.Renaming)return base.ProcessCmdKey(ref msg,key);
   if(key==Keys.F7){ToggleLayers();return true;}
   if(key==(Keys.Control|Keys.J)&&!(ActiveControl is TextBoxBase)){DuplicateLayer();return true;}
   if(key==Keys.F2&&layersOpen&&moveMode&&selectedMark!=null){layers.BeginRename(selectedMark);return true;}
   // Ordem das camadas como no Photoshop: Ctrl+] sobe, Ctrl+[ desce, com Shift vai para a frente ou para trás.
   if((key&Keys.Control)!=0&&(key&Keys.Alt)==0&&!(ActiveControl is TextBoxBase)){char c=Layers.KeyChar(key);if(c=='['||c==']'){bool shift=(key&Keys.Shift)!=0;Arrange(c==']'?(shift?2:1):(shift?-2:-1));return true;}}
   if(key==(Keys.Control|Keys.S)){Save();return true;}if(key==(Keys.Control|Keys.C)){Copy();return true;}
   if(key==(Keys.Control|Keys.V)&&!(ActiveControl is TextBoxBase)&&!(ActiveControl is UpDownBase)){PasteImage();return true;}
   if(key==(Keys.Control|Keys.Z)){History(false);return true;}if(key==(Keys.Control|Keys.Y)||key==(Keys.Control|Keys.Shift|Keys.Z)){History(true);return true;}
   if(key==Keys.V&&!(ActiveControl is TextBoxBase)&&!(ActiveControl is UpDownBase)){SelectMove();return true;}
   if(key==Keys.Delete&&moveMode&&selectedMark!=null&&!(ActiveControl is TextBoxBase)&&!(ActiveControl is UpDownBase)&&!(ActiveControl is NumberField)){DeleteSelected();return true;}
   if(moveMode&&selectedMark!=null&&canvas.Focused){Keys code=key&Keys.KeyCode;Keys modifiers=key&Keys.Modifiers;if((modifiers==Keys.None||modifiers==Keys.Shift)&&(code==Keys.Left||code==Keys.Right||code==Keys.Up||code==Keys.Down)){if(!Editable(selectedMark))return true;if(moving)CommitInteraction();int step=modifiers==Keys.Shift?10:1;var delta=new Point(code==Keys.Left?-step:code==Keys.Right?step:0,code==Keys.Up?-step:code==Keys.Down?step:0);var before=Area(selectedMark);if(doc.Move(selectedMark,delta))ChangedIn(Join(before,Area(selectedMark)));return true;}}
   if(key==Keys.Escape){
    if(pending!=null||moving||imageGrip>=0)CancelInteraction();
    else if(selectedMark!=null){selectedMark=null;UpdateInspector();RefreshPreview();}
    else Close();
    return true;
   }
   return base.ProcessCmdKey(ref msg,key);
  }
  // Soltar o Alt depois de recortar abriria o menu da janela (SC_KEYMENU sem tecla); esse caso é ignorado.
  protected override void WndProc(ref Message m){
   if(m.Msg==0x0112&&(m.WParam.ToInt64()&0xFFF0)==0xF100&&m.LParam==IntPtr.Zero&&altCropped){altCropped=false;return;}
   base.WndProc(ref m);
  }
  protected override void Dispose(bool disposing){if(disposing){Theme.DisposeImages(this);doc.Dispose();if(canvas.Image!=null){canvas.Image.Dispose();canvas.Image=null;}}base.Dispose(disposing);}
  // Colar imagem: entra por cima de tudo, centralizada, já selecionada para mover, redimensionar e girar.
  void PasteImage(){
   FinishInteraction();
   var picture=ClipboardPicture.Read();
   if(picture==null){info.Text="Nada para colar: copie uma imagem ou um print e tente de novo.";return;}
   var mark=new Mark{Tool=Tool.Image,Picture=picture,PictureSize=PictureGeometry.Fit(picture.Size,doc.Original.Size),A=new Point(doc.Original.Width/2,doc.Original.Height/2)};mark.B=mark.A;
   doc.Add(mark);
   moveMode=true;selectedMark=mark;movePreview=null;UpdateInspector();canvas.Cursor=Cursors.Default;canvas.Focus();ChangedIn(Area(mark));
  }
  bool ImageSelected{get{return moveMode&&Editable(selectedMark)&&selectedMark.Tool==Tool.Image;}}
  // Termina o que estiver em andamento (texto, polígono, arraste) antes de um comando que muda o documento por fora da imagem.
  void FinishInteraction(){
   if(textEditor!=null)textEditor.Confirm();
   if(polygon!=null)CancelPolygon();
   if(moving||pending!=null||imageGrip>=0)CommitInteraction();
  }
  // Painel Camadas. Escolher uma camada a seleciona na imagem (modo Mover); o Fundo tira a seleção.
  void SelectLayer(Mark mark){
   FinishInteraction();
   if(mark!=null&&!doc.Marks.Contains(mark))return;
   if(mark!=null){moveMode=true;canvas.Cursor=Cursors.Default;}
   selectedMark=mark;movePreview=null;UpdateInspector();canvas.Focus();RefreshPreview();
  }
  void ToggleHidden(Mark mark){
   FinishInteraction();
   if(mark!=null&&doc.SetHidden(mark,!mark.Hidden)){UpdateInspector();ChangedIn(Area(mark));}
  }
  // Travar não muda a imagem: só o que pode ser feito com a camada (e a moldura, que perde as alças).
  void ToggleLocked(Mark mark){
   FinishInteraction();
   if(mark!=null&&doc.SetLocked(mark,!mark.Locked)){UpdateInspector();RefreshPreview();}
  }
  // Só muda o que a camada cobre: a sobreposição com as camadas por onde ela passou.
  void ReorderLayer(Mark mark,int index){
   FinishInteraction();
   if(mark!=null&&doc.Reorder(mark,index))ChangedIn(Area(mark));
  }
  // Ctrl+J: cópia logo acima, no mesmo lugar, já selecionada (para arrastar para o lado).
  void DuplicateLayer(){
   if(!moveMode||selectedMark==null)return;
   FinishInteraction();
   var copy=doc.Duplicate(selectedMark);if(copy==null)return;
   selectedMark=copy;movePreview=null;UpdateInspector();ChangedIn(Area(copy));
  }
  void RenameLayer(Mark mark,string name){
   if(mark!=null&&doc.Rename(mark,name))UpdateInspector();
  }
  void SetLayerOpacity(Mark mark,int opacity){
   if(mark==null||mark.Locked)return;
   FinishInteraction();
   if(doc.SetOpacity(mark,opacity))ChangedIn(Area(mark));
  }
  // +1 sobe, -1 desce, +2 vai para a frente, -2 vai para trás.
  void Arrange(int step){
   if(!moveMode||selectedMark==null)return;
   FinishInteraction();
   int index=doc.Marks.IndexOf(selectedMark);if(index<0)return;
   ReorderLayer(selectedMark,step==2?doc.Marks.Count-1:step==-2?0:index+step);
  }
  // Alças da imagem colada: 0 a 3 cantos, 4 a 7 meio das bordas (cima, direita, baixo, esquerda), RotateGrip a alça de girar.
  const int RotateGrip=8;
  int ImageGripAt(Point location){
   if(!ImageSelected)return -1;
   PointF knob;var handles=canvas.ScreenHandles(out knob);if(handles==null)return -1;
   float radius=Dip(9);
   if(Distance(location,knob)<=radius)return RotateGrip;
   int best=-1;float nearest=radius;
   for(int i=0;i<handles.Length;i++){float d=Distance(location,handles[i]);if(d<=nearest){best=i;nearest=d;}}
   return best;
  }
  static float Distance(Point a,PointF b){float dx=a.X-b.X,dy=a.Y-b.Y;return (float)Math.Sqrt(dx*dx+dy*dy);}
  // Ponto da tela em coordenadas da captura, sem prender à borda (redimensionar e girar podem passar dela).
  PointF ToImage(Point p){var v=canvas.View;return new PointF((p.X-v.X)*(float)doc.Original.Width/Math.Max(1,v.Width),(p.Y-v.Y)*(float)doc.Original.Height/Math.Max(1,v.Height));}
  static Mark TransformedImage(Mark start,int grip,PointF mouse,bool snap,bool crop){
   var preview=start.Translated(Point.Empty);
   if(grip==RotateGrip)preview.Angle=PictureGeometry.Rotation(start.A,mouse,snap);
   else if(crop){Point center;SizeF size;RectangleF area;PictureGeometry.CropTo(start,grip,mouse,8,out center,out size,out area);preview.Translate(new Point(center.X-start.A.X,center.Y-start.A.Y));preview.PictureSize=size;preview.Crop=area;}
   else{Point center;SizeF size;PictureGeometry.Scale(start,grip,mouse,8,out center,out size);preview.Translate(new Point(center.X-start.A.X,center.Y-start.A.Y));preview.PictureSize=size;}
   return preview;
  }
  // Polígono: cada clique coloca um vértice; fecha ao voltar ao primeiro ponto, com duplo clique ou Enter.
  void AddPolygonPoint(Point p){
   if(selectedTool==Tool.Face)p=SnapToFaceVertex(p);
   if(polygon==null){
    var pref=home.Prefs;
    polygon=new Mark{Tool=selectedTool==Tool.Face?Tool.Face:Tool.Polygon,A=p,B=p,Color=Color.FromArgb((int)(255*pref.Opacity/100.0),Color.FromArgb(pref.Color)),Width=pref.Thickness,Filled=pref.Filled};
    polygon.Points.Add(p);pending=OpenPreview(polygon);RefreshPreview();
    return;
   }
   var last=polygon.Points[polygon.Points.Count-1];
   if(Math.Abs(p.X-last.X)<=3&&Math.Abs(p.Y-last.Y)<=3)return;
   var first=polygon.Points[0];
   if(polygon.Points.Count>=3&&Math.Abs(p.X-first.X)<=HitTolerance()&&Math.Abs(p.Y-first.Y)<=HitTolerance()){FinishPolygon();return;}
   polygon.Points.Add(p);polygonRedo.Clear();pending=OpenPreview(polygon);RefreshPreview();
  }
  void FinishPolygon(){
   var done=polygon;polygon=null;polygonRedo.Clear();pending=null;
   if(done!=null&&done.Points.Count>=3){doc.Add(done);ChangedIn(Area(done));}else RefreshPreview();
  }
  void CancelPolygon(){polygon=null;polygonRedo.Clear();pending=null;RefreshPreview();}
  // Desfazer/Refazer com polígono ou face em andamento age só no último vértice, sem tocar nas anotações já concluídas.
  void StepPolygon(bool forward){
   if(forward){if(polygonRedo.Count==0)return;polygon.Points.Add(polygonRedo.Pop());}
   else if(polygon.Points.Count>1){int last=polygon.Points.Count-1;polygonRedo.Push(polygon.Points[last]);polygon.Points.RemoveAt(last);}
   else{CancelPolygon();return;}
   pending=OpenPreview(polygon);RefreshPreview();
  }
  // Face aberta enquanto é desenhada: aparece como linha, sem fechar o contorno.
  static Mark OpenPreview(Mark m){var copy=m.Translated(Point.Empty);if(copy.Tool==Tool.Face)copy.Tool=Tool.Pencil;return copy;}
  // Um vértice novo se encaixa num vértice de face já criada, para as faces formarem um sólido juntas.
  Point SnapToFaceVertex(Point p){
   float tol=HitTolerance();
   foreach(var mark in doc.Marks)if(mark.Tool==Tool.Face&&!mark.Hidden)foreach(var v in mark.Points)if(Math.Abs(p.X-v.X)<=tol&&Math.Abs(p.Y-v.Y)<=tol)return v;
   return p;
  }
  // Edição de texto no lugar: a caixa e a barra flutuante ficam sobre a anotação, com preview ao vivo.
  void StartTextEdit(Mark target,bool isNew){
   CancelInteraction();
   if(textEditor!=null)EndText();
   textTarget=target;textIsNew=isNew;textSnapshot=target.Translated(Point.Empty);
   if(isNew)pending=target;else{selectedMark=target;UpdateInspector();}
   float scale=canvas.View.Width/(float)doc.Original.Width;
   var style=new InlineTextEditor.Style{Text=target.Text,Color=target.Color,Family=target.FontFamily,Size=target.FontSize,Bold=target.Bold};
   textEditor=new InlineTextEditor(style,scale,TextPreview,TextConfirmed,TextCancelled);
   textEditor.DragBegin=BeginTextDrag;textEditor.DragTo=TextDragTo;
   canvas.Controls.Add(textEditor);textEditor.BringToFront();
   PlaceTextEditor();RefreshPreview();
   textEditor.Box.Focus();
  }
  void PlaceTextEditor(){
   var view=canvas.View;float sx=view.Width/(float)doc.Original.Width,sy=view.Height/(float)doc.Original.Height;
   RectangleF r=AnnotationGeometry.Bounds(textTarget);
   int width=Math.Max(Math.Max(300,(int)(r.Width*sx)+40),textEditor.BarWidth+8),height=textEditor.InputTop+Math.Max(64,(int)(r.Height*sy)+12);
   int x=Math.Max(8,Math.Min(view.X+(int)(r.X*sx),canvas.Width-canvas.RightInset-width-8));
   int y=Math.Max(8,view.Y+(int)(r.Y*sy)-textEditor.InputTop);
   textEditor.SetScale(sx);
   textEditor.Bounds=new Rectangle(x,y,width,height);
  }
  void ApplyStyle(InlineTextEditor.Style s){
   textTarget.Text=s.Text;textTarget.Color=Color.FromArgb(textSnapshot.Color.A,s.Color);textTarget.FontFamily=s.Family;textTarget.FontSize=s.Size;textTarget.Bold=s.Bold;
  }
  void ApplySnapshot(){
   textTarget.Translate(new Point(textSnapshot.A.X-textTarget.A.X,textSnapshot.A.Y-textTarget.A.Y));
   textTarget.Text=textSnapshot.Text;textTarget.Color=textSnapshot.Color;textTarget.FontFamily=textSnapshot.FontFamily;textTarget.FontSize=textSnapshot.FontSize;textTarget.Bold=textSnapshot.Bold;
  }
  void TextPreview(InlineTextEditor.Style s){ApplyStyle(s);PlaceTextEditor();RefreshPreview();}
  // Alça de arrasto da barra: move o texto ao vivo, na proporção da tela.
  Point textDragStart,textDragOrigin;
  void BeginTextDrag(){textDragStart=System.Windows.Forms.Cursor.Position;textDragOrigin=textTarget.A;}
  void TextDragTo(Point screen){
   float scale=canvas.View.Width/(float)doc.Original.Width;
   var origin=new Point(textDragOrigin.X+(int)Math.Round((screen.X-textDragStart.X)/scale),textDragOrigin.Y+(int)Math.Round((screen.Y-textDragStart.Y)/scale));
   textTarget.Translate(new Point(origin.X-textTarget.A.X,origin.Y-textTarget.A.Y));
   PlaceTextEditor();RefreshPreview();
  }
  void TextConfirmed(InlineTextEditor.Style s){
   var target=textTarget;bool isNew=textIsNew;
   if(isNew){
    ApplyStyle(s);pending=null;EndText();doc.Add(target);ChangedIn(Area(target));
   }else{
    var origin=target.A;ApplySnapshot();
    bool changed=doc.EditTextStyle(target,s.Text,Color.FromArgb(textSnapshot.Color.A,s.Color),s.Family,s.Size,s.Bold,origin);
    EndText();
    if(changed)ChangedIn(Area(target));else RefreshPreview(Area(target));
   }
  }
  void TextCancelled(){
   if(textIsNew)pending=null;else ApplySnapshot();
   var restored=textIsNew?Rectangle.Empty:Area(textTarget);
   EndText();RefreshPreview(restored);
  }
  void EndText(){
   if(textEditor==null)return;
   var editor=textEditor;textEditor=null;textTarget=null;textSnapshot=null;textIsNew=false;
   canvas.Controls.Remove(editor);BeginInvoke(new Action(editor.Dispose));canvas.Focus();
  }
 }
}
