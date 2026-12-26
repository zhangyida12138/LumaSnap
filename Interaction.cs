using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;

partial class Canvas {
 static readonly int[] order={0,1,14,2,3,13,4,15,5,6,7,8,9,10,11,12};
 static readonly Color[] swatches={
  Color.FromArgb(255,65,89),Color.FromArgb(255,138,38),Color.FromArgb(255,211,42),
  Color.FromArgb(29,186,116),Color.FromArgb(35,129,255),Color.FromArgb(141,84,246),
  Color.FromArgb(29,34,49),Color.White
 };
 bool palette,moving,pending;
 Point initial;
 Halo halo;
 static string glowFile=Path.Combine(Application.LocalUserAppDataPath,"glow.off");
 internal static bool Glow=!File.Exists(glowFile);
 internal static void ConfigureGlow(ContextMenuStrip menu){
  var settings=new ToolStripMenuItem("显示设置");
  var check=new ToolStripMenuItem("选区与贴图柔光"){Checked=Glow};
  check.Click+=delegate{
   try{
    if(Glow)File.WriteAllText(glowFile,"off");else File.Delete(glowFile);
    Glow=check.Checked=!Glow;
    foreach(var c in Application.OpenForms.OfType<Canvas>().ToArray())c.UpdateGlow();
   }catch(Exception ex){MessageBox.Show(ex.Message);}
  };
  settings.DropDownItems.Add(check);menu.Items.Add(settings);
 }
 void UpdateGlow(){
  if(pin){
   if(halo!=null){halo.Dispose();halo=null;}
   if(Glow&&Visible){halo=new Halo();halo.Attach(this);}
  }
  Invalidate();
 }
 protected override void OnShown(EventArgs e){
  base.OnShown(e);
  if(pin){UpdateGlow();ActionAt(4);}
 }
 protected override void OnLocationChanged(EventArgs e){
  base.OnLocationChanged(e);
  if(halo!=null)halo.Location=new Point(Left-Halo.PaddingSize,Top-Halo.PaddingSize);
 }
 Rectangle Palette {
  get{
   int w=unit*swatches.Length+12,h=unit+12;
   return new Rectangle(Bar.X+(Bar.Width-w)/2,Bar.Bottom+h+5<=Height?Bar.Bottom+5:Bar.Y-h-5,w,h);
  }
 }
 int Swatch(Point p){
  if(!palette||!Palette.Contains(p))return -1;
  return Math.Max(0,Math.Min(swatches.Length-1,(p.X-Palette.X-6)/unit));
 }
 void PaintPalette(Graphics g){
  var panel=Palette;
  Round(g,Color.FromArgb(38,19,23,52),Rectangle.Inflate(panel,2,2),24);
  Round(g,Color.White,panel,22);
  for(int i=0;i<swatches.Length;i++){
   var r=new Rectangle(panel.Left+6+i*unit,panel.Top+6,unit,unit);
   r.Inflate(-unit/5,-unit/5);
   using(var b=new SolidBrush(swatches[i]))g.FillEllipse(b,r);
   if(i==7)g.DrawEllipse(Pens.LightGray,r);
   if(ink==swatches[i])using(var pen=new Pen(accent,2))g.DrawEllipse(pen,Rectangle.Inflate(r,3,3));
  }
 }
 bool Border(Point p){
  if(work==null||(!pin&&undo.Count!=0))return false;
  return Rectangle.Inflate(area,5,5).Contains(p)&&!Rectangle.Inflate(area,-4,-4).Contains(p);
 }
 bool TextAt(Point p){
  if(reader==null)return false;
  var local=Local(p);
  return reader.Boxes.Any(r=>!r.IsEmpty&&Rectangle.Inflate(r,2,3).Contains(local));
 }
 bool CanMove(Point p){
  return Border(p)||pin&&(tool==-1||!TextAt(p)||(ModifierKeys&Keys.Alt)!=0);
 }
 void SelectWord(Point point){
  var s=reader.Content;
  if(s.Length==0)return;
  var local=Local(point);
  foreach(var word in reader.Words){
   for(int j=word.X;j<word.Y;j++)if(reader.Boxes[j].Contains(local)){
    from=word.X;to=word.Y;Invalidate();return;
   }
  }
  int i=Math.Min(s.Length-1,reader.At(local));
  if(i>0&&char.IsWhiteSpace(s[i]))i--;
  from=i;to=i+1;
  if(char.IsLetterOrDigit(s[i])||s[i]=='_'){
   while(from>0&&(char.IsLetterOrDigit(s[from-1])||s[from-1]=='_'))from--;
   while(to<s.Length&&(char.IsLetterOrDigit(s[to])||s[to]=='_'))to++;
  }
  Invalidate();
 }
}

// Per-pixel alpha around the pinned image. The transparent center passes input through.
sealed class Halo:Form {
 internal const int PaddingSize=14;
 [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr h);
 [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
 [DllImport("gdi32")] static extern bool DeleteObject(IntPtr obj);
 [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
 [DllImport("user32")] static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr dest,ref Point pt,ref Size size,IntPtr src,ref Point origin,int key,ref uint blend,int flags);
 protected override bool ShowWithoutActivation {get{return true;}}
 protected override CreateParams CreateParams {
  get{var p=base.CreateParams;p.ExStyle|=0x80000|0x20|0x8000000|0x80;return p;}
 }
 public static void PaintRing(Graphics g,Rectangle r){
  for(int k=PaddingSize;k>=1;k--){
   int alpha=(PaddingSize+1-k)*(PaddingSize+1-k)*130/196;
   using(var pen=new Pen(Color.FromArgb(alpha,117,125,255))){
    var edge=Rectangle.Inflate(r,k,k);edge.Width--;edge.Height--;
    g.DrawRectangle(pen,edge);
   }
  }
 }
 public void Attach(Form owner){
  FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
  TopMost=true;Bounds=Rectangle.Inflate(owner.Bounds,PaddingSize,PaddingSize);
  using(var b=new Bitmap(Width,Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb)){
   using(var g=Graphics.FromImage(b))PaintRing(g,new Rectangle(PaddingSize,PaddingSize,owner.Width,owner.Height));
   var dc=CreateCompatibleDC(IntPtr.Zero);var bmp=b.GetHbitmap(Color.FromArgb(0));var old=SelectObject(dc,bmp);
   try{
    Point loc=Location,zero=Point.Empty;Size size=Size;uint blend=0x01ff0000;
    if(UpdateLayeredWindow(Handle,IntPtr.Zero,ref loc,ref size,dc,ref zero,0,ref blend,2))Show(owner);
   }finally{SelectObject(dc,old);DeleteObject(bmp);DeleteDC(dc);}
  }
 }
}
