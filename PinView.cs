using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

partial class Canvas {
 bool controlsVisible, resizing, closeHot;
 double zoom=1;
 int wheel;
 Timer zoomTimer;
 Rectangle CloseBox {
  get {
   if(work==null || !controlsVisible || area.Width<48 || area.Height<42)return Rectangle.Empty;
   return new Rectangle(area.Right-32,area.Top+6,26,26);
  }
 }
 Rectangle Grip {
  get {
   if(!pin || !controlsVisible || Width<48 || Height<42)return Rectangle.Empty;
   return new Rectangle(Width-19,Height-19,19,19);
  }
 }
 protected override void OnMouseEnter(EventArgs e){
  base.OnMouseEnter(e);
  if(pin){controlsVisible=true;Invalidate();}
 }
 protected override void OnMouseLeave(EventArgs e){
  base.OnMouseLeave(e);
  if(pin&&!Capture){controlsVisible=closeHot=false;Invalidate();}
 }
 protected override void OnActivated(EventArgs e){
  base.OnActivated(e);
  if(pin){controlsVisible=true;Invalidate();}
 }
 protected override void OnDeactivate(EventArgs e){
  base.OnDeactivate(e);
  if(pin){controlsVisible=false;Invalidate();}
 }
 void PaintControls(Graphics g){
  var box=CloseBox;
  if(!box.IsEmpty){
   using(var bg=new SolidBrush(Color.FromArgb(closeHot?215:135,22,27,43)))g.FillEllipse(bg,box);
   using(var line=new Pen(Color.White,1.8f){StartCap=LineCap.Round,EndCap=LineCap.Round}){
    g.DrawLine(line,box.X+9,box.Y+9,box.X+17,box.Y+17);
    g.DrawLine(line,box.X+17,box.Y+9,box.X+9,box.Y+17);
   }
  }
  if(!Grip.IsEmpty){
   using(var bg=new SolidBrush(accent)){
    g.FillEllipse(bg,Width-14,Height-14,10,10);
    g.DrawEllipse(Pens.White,Width-14,Height-14,10,10);
   }
  }
  if(pin&&zoomTimer!=null&&zoomTimer.Enabled&&Width>=70&&Height>=60){
   var badge=new Rectangle((Width-60)/2,Height-33,60,25);
   Round(g,Color.FromArgb(180,23,28,44),badge,14);
   TextRenderer.DrawText(g,Math.Round(zoom*100)+"%",SystemFonts.MessageBoxFont,badge,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
  }
 }
 Point CenterPoint {get{return new Point(Width/2,Height/2);}}
 void ResizePin(double scale,Point pivot){
  if(!pin||dragging)return;
  // Bound the size of the double buffer, including on very large virtual desktops.
  double limit=Math.Max(1,Math.Min(5,Math.Sqrt(12000000.0/work.Width/work.Height)));
  double min=Math.Min(1,Math.Max(.1,Math.Max(48.0/work.Width,42.0/work.Height)));
  zoom=Math.Max(min,Math.Min(limit,scale));
  int w=(int)Math.Round(work.Width*zoom),h=(int)Math.Round(work.Height*zoom);
  int x=Left+pivot.X-(int)Math.Round(pivot.X*(double)w/Width);
  int y=Top+pivot.Y-(int)Math.Round(pivot.Y*(double)h/Height);
  if(halo!=null){halo.Dispose();halo=null;}
  Bounds=new Rectangle(x,y,w,h);
  area=ClientRectangle;
  if(zoomTimer==null){
   zoomTimer=new Timer{Interval=500};
   zoomTimer.Tick+=delegate{zoomTimer.Stop();UpdateGlow();};
  }
  zoomTimer.Stop();zoomTimer.Start();Invalidate();
 }
 protected override void OnMouseWheel(MouseEventArgs e){
  if(!pin||resizing||dragging)return;
  wheel+=e.Delta;
  int steps=wheel/120;wheel%=120;
  if(steps!=0)ResizePin(zoom*Math.Pow(1.15,steps),e.Location);
 }
 bool PinKey(KeyEventArgs e){
  if(!pin||!e.Control)return false;
  switch(e.KeyCode){
   case Keys.Oemplus:case Keys.Add:ResizePin(zoom*1.15,CenterPoint);break;
   case Keys.OemMinus:case Keys.Subtract:ResizePin(zoom/1.15,CenterPoint);break;
   case Keys.D0:case Keys.NumPad0:ResizePin(1,CenterPoint);break;
   default:return false;
  }
  e.SuppressKeyPress=true;return true;
 }
 void PaintPin(Graphics g){
  if(ClientSize==work.Size){g.DrawImageUnscaled(work,0,0);return;}
  g.InterpolationMode=InterpolationMode.HighQualityBilinear;
  g.PixelOffsetMode=PixelOffsetMode.Half;
  g.DrawImage(work,ClientRectangle,0,0,work.Width,work.Height,GraphicsUnit.Pixel);
 }
 Rectangle DisplayBox(Rectangle r){
  if(!pin){r.Offset(area.Location);return r;}
  return Rectangle.FromLTRB(r.Left*Width/work.Width,r.Top*Height/work.Height,
    r.Right*Width/work.Width,r.Bottom*Height/work.Height);
 }
}
