using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class Canvas {
 bool videoMode;
 Rectangle tabScreen;
 internal void SetTabScreen(Rectangle screen){
  screen.Offset(-Left,-Top);tabScreen=screen;
 }
 int tabHover=-1;
 internal static void CheckTabs(){
  using(var c=new Canvas(new Bitmap(900,470),false)){
   int calls=0;
   c.Record=(r,layer)=>{calls++;Tests.Assert(r.Size==new Size(640,300)&&layer!=null,"tab records annotated crop");};
   Action<int> click=i=>c.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,c.Tabs.Left+6+i*c.TabWidth+c.TabWidth/2,c.Tabs.Top+16,0));
   click(1);click(2);
   Tests.Assert(c.videoMode&&calls==0&&!c.dragging,"video before selection");
   c.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,100,90,0));
   c.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,740,390,0));
   c.ActionAt(13);
   c.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,180,150,0));
   c.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,230,190,0));
   click(0);
   Tests.Assert(!c.videoMode&&c.edits.Count==1,"switch retains edits");
   Message msg=new Message();
   c.ProcessCmdKey(ref msg,Keys.Tab);
   Tests.Assert(c.videoMode,"Tab key switches mode");
   click(2);
   Tests.Assert(calls==1&&c.IsDisposed,"top start button");
  }
 }
 int TabWidth {get{return Math.Max(78,unit*5/2);}}
 Rectangle Tabs {
  get {
   if(pin)return Rectangle.Empty;
   var screen=tabScreen.IsEmpty?ClientRectangle:tabScreen;
   int w=TabWidth*(videoMode?3:2)+10;
   int left=screen.Left+screen.Width/2-TabWidth-5;
   return new Rectangle(Math.Min(left,screen.Right-w),screen.Top+12,w,unit+9);
  }
 }
 int TabAt(Point p){
  var r=Tabs;
  if(!r.Contains(p)||palette&&Palette.Contains(p))return -1;
  return Math.Max(0,Math.Min(videoMode?2:1,(p.X-r.Left-5)/TabWidth));
 }
 void SwitchMode(bool video){
  videoMode=video;palette=false;hover=-1;tabHover=-1;
  tip.SetToolTip(this,"");Invalidate();
 }
 void PaintTabs(Graphics g){
  if(pin||dragging)return;
  var panel=Tabs;
  Round(g,Color.FromArgb(206,25,29,46),panel,26);
  using(var label=new Font("Microsoft YaHei UI",unit*.37f,GraphicsUnit.Pixel))
  using(var icon=new Font("Segoe MDL2 Assets",unit*.42f,GraphicsUnit.Pixel)){
   for(int i=0;i<(videoMode?3:2);i++){
    var cell=new Rectangle(panel.Left+5+i*TabWidth,panel.Top+5,TabWidth,unit-1);
    bool selected=i==(videoMode?1:0);
    Color fg=selected?Color.FromArgb(84,76,230):Color.White;
    if(selected)Round(g,Color.FromArgb(245,250,250,255),cell,18);
    else if(i==2){
     cell.X+=4;cell.Width-=4;
     Round(g,work==null?Color.FromArgb(45,255,255,255):Color.FromArgb(238,62,85),cell,18);
     if(work==null)fg=Color.Silver;
    }else if(tabHover==i)Round(g,Color.FromArgb(42,255,255,255),cell,18);
    var flags=TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter;
    if(i<2){
     var glyph=new Rectangle(cell.Left+unit/3,cell.Top,unit*2/3,cell.Height);
     TextRenderer.DrawText(g,i==0?"\uE722":"\uE714",icon,glyph,fg,flags);
     cell.X+=unit*3/4;cell.Width-=unit*3/4;
    }
    TextRenderer.DrawText(g,i==0?"截图":i==1?"录屏":"开始录制",label,cell,fg,flags);
   }
  }
 }
 protected override bool ProcessCmdKey(ref Message msg,Keys keyData){
  if(!pin&&!dragging&&input==null&&keyData==Keys.Tab){SwitchMode(!videoMode);return true;}
  return base.ProcessCmdKey(ref msg,keyData);
 }
}

sealed class RecordingBar:Form {
 internal static void CheckStop(Rectangle region,Action capture){
  int stopped=0;
  using(var bar=new RecordingBar(region,()=>stopped++,"Ctrl+Shift+R")){
   bar.Show();bar.Tick("00:00:01");bar.Refresh();
   Application.DoEvents();System.Threading.Thread.Sleep(150);
   capture();
   bar.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,10,15,0));
   Tests.Assert(stopped==0,"timer does not stop recording");
   for(int i=0;i<2;i++)bar.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,bar.Width-20,20,0));
   Tests.Assert(stopped==1,"top stop button fires once");
  }
 }
 readonly Action stop;
 readonly ToolTip hint=new ToolTip();
 bool hot,finishing;
 string elapsed="00:00:00";
 [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr window,uint affinity);
 protected override bool ShowWithoutActivation {get{return true;}}
 Rectangle StopBox {get{return new Rectangle(Width*3/5,5,Width*2/5-5,Height-10);}}
 internal RecordingBar(Rectangle screen,Action onStop,string shortcut){
  stop=onStop;
  FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
  ShowInTaskbar=false;TopMost=true;DoubleBuffered=true;Opacity=.91;
  BackColor=Color.FromArgb(25,29,46);
  int h;
  using(var g=CreateGraphics())h=(int)(44*g.DpiX/96);
  Bounds=new Rectangle(screen.Left+screen.Width/2-h*2,screen.Top+12,h*9/2,h);
  using(var path=new GraphicsPath()){
   int d=h*3/5;
   path.AddArc(0,0,d,d,180,90);path.AddArc(Width-d,0,d,d,270,90);
   path.AddArc(Width-d,Height-d,d,d,0,90);path.AddArc(0,Height-d,d,d,90,90);
   path.CloseFigure();Region=new Region(path);
  }
  hint.SetToolTip(this,shortcut);
 }
 protected override void OnShown(EventArgs e){
  base.OnShown(e);
  // Exclude only our own recording controls from the capture on supported desktops.
  SetWindowDisplayAffinity(Handle,0x11);
 }
 internal void Tick(string time){elapsed=time;Invalidate();}
 internal void Saving(){finishing=true;Invalidate();}
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
  int u=Height;
  g.FillEllipse(Brushes.Tomato,u/3,u*2/5,u/5,u/5);
  var r=StopBox;
  using(var brush=new SolidBrush(Color.FromArgb(hot?85:40,255,255,255)))g.FillRectangle(brush,r);
  using(var brush=new SolidBrush(Color.FromArgb(255,80,100)))g.FillRectangle(brush,r.X+u/4,r.Y+(r.Height-u/4)/2,u/4,u/4);
  var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.NoPadding;
  using(var f=new Font("Consolas",u*.35f,FontStyle.Bold,GraphicsUnit.Pixel))
   TextRenderer.DrawText(g,elapsed,f,new Rectangle(u*3/5,0,r.X-u*3/5,u),Color.White,flags);
  using(var f=new Font("Microsoft YaHei UI",u*.29f,GraphicsUnit.Pixel))
   TextRenderer.DrawText(g,finishing?"保存中":"停止",f,new Rectangle(r.X+u/2,0,r.Width-u/2,u),Color.White,flags);
 }
 protected override void OnMouseMove(MouseEventArgs e){
  bool over=StopBox.Contains(e.Location);
  if(over!=hot){hot=over;Cursor=hot?Cursors.Hand:Cursors.Default;Invalidate();}
 }
 protected override void OnMouseLeave(EventArgs e){hot=false;Invalidate();}
 protected override void OnMouseDown(MouseEventArgs e){
  if(!finishing&&e.Button==MouseButtons.Left&&StopBox.Contains(e.Location)){Saving();stop();}
 }
 protected override void OnFormClosing(FormClosingEventArgs e){
  if(e.CloseReason==CloseReason.UserClosing&&!finishing){Saving();stop();}
  base.OnFormClosing(e);
 }
 protected override void Dispose(bool disposing){if(disposing)hint.Dispose();base.Dispose(disposing);}
}
