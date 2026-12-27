using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Media.Ocr;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Rect=System.Drawing.Rectangle;
using Point=System.Drawing.Point;

class Reader {
 public string Content="";
 public List<Point> Words=new List<Point>();
 public List<Rect> Boxes=new List<Rect>();
 public async Task Read(Bitmap b){
  var engine=OcrEngine.TryCreateFromUserProfileLanguages();
  if(engine==null) throw new Exception("请先安装 Windows 语言 OCR 组件");
  using(var stream=new InMemoryRandomAccessStream()){
   using(var s=stream.AsStreamForWrite()){b.Save(s,ImageFormat.Png);s.Flush();
    stream.Seek(0);
    var decoder=await BitmapDecoder.CreateAsync(stream);
    using(var pixels=await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Ignore)){
     var result=await engine.RecognizeAsync(pixels);
     foreach(var line in result.Lines){
      if(Content.Length>0)Add("\r\n",Rect.Empty);
      string last="";
      foreach(var word in line.Words){
       var r=word.BoundingRect;
       if(last.Length>0 && word.Text.Length>0 && last.Last()<256 && word.Text[0]<256) Add(" ",Rect.Empty);
       Words.Add(new Point(Content.Length,Content.Length+word.Text.Length));
       Add(word.Text,new Rect((int)r.X,(int)r.Y,(int)r.Width,(int)r.Height));
       last=word.Text;
      }
     }
    }
   }
  }
 }
 public void Add(string s,Rect r){
  Content+=s;
  for(int i=0;i<s.Length;i++) Boxes.Add(new Rect(r.X+i*r.Width/s.Length,r.Y,(i+1)*r.Width/s.Length-i*r.Width/s.Length,r.Height));
 }
 public int At(Point p){
  double best=double.MaxValue; int index=0;
  for(int i=0;i<Boxes.Count;i++){
   Rect r=Boxes[i]; if(r.IsEmpty)continue;
   double d=Math.Pow(Math.Max(0,Math.Abs(p.Y-r.Y-r.Height/2)-r.Height/2)*4,2)+Math.Pow(p.X-r.X-r.Width/2,2);
   if(d<best){best=d;index=i+(p.X>r.X+r.Width/2?1:0);}
  }
  return index;
 }
}

partial class Host:Form {
 [DllImport("user32")] static extern bool RegisterHotKey(IntPtr h,int id,int mods,int key);
 [DllImport("user32")] static extern bool UnregisterHotKey(IntPtr h,int id);
 [DllImport("user32")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
 [DllImport("user32")] static extern bool DestroyIcon(IntPtr icon);
 [STAThread] static void Main(string[] args){
  SetProcessDpiAwarenessContext(new IntPtr(-4));
  Application.EnableVisualStyles();
  if(args.Contains("--test")){Tests.Run();return;}
  bool atLogin=args.Contains("--startup");
  bool first;
  using(var mutex=new System.Threading.Mutex(true,"LumaSnap.Tray.v1",out first)){
   if(!first){if(!atLogin)MessageBox.Show("LumaSnap 已运行，请查看系统托盘");return;}
   using(var host=new Host(atLogin)){Application.Run();}
  }
 }
 NotifyIcon tray=new NotifyIcon();
 string path=Path.Combine(Application.LocalUserAppDataPath,"key.txt");
 int id;
 Keys key;
 Canvas editor;
 ToolStripItem start;
 string NameOfKey(){return new KeysConverter().ConvertToString(key);}
 bool Bind(Keys k){
  int next=id==1?2:1;
  int mods=((k&Keys.Control)!=0?2:0)|((k&Keys.Shift)!=0?4:0)|((k&Keys.Alt)!=0?1:0);
  if(k==key && id!=0)return true;
  if(mods==0 || !RegisterHotKey(Handle,next,mods|0x4000,(int)(k&Keys.KeyCode)))return false;
  if(id!=0)UnregisterHotKey(Handle,id);
  id=next;key=k;
  start.Text="区域截图     "+NameOfKey();
  tray.Text="LumaSnap · "+NameOfKey();
  return true;
 }
 public static void CheckKeys(){
  using(var a=new Form())using(var b=new Form()){
   Tests.Assert(RegisterHotKey(a.Handle,31,7,122),"hotkey registration");
   try{Tests.Assert(!RegisterHotKey(b.Handle,32,7,122),"hotkey collision");}
   finally{UnregisterHotKey(a.Handle,31);}
   Tests.Assert(RegisterHotKey(b.Handle,32,7,122),"hotkey release");
   UnregisterHotKey(b.Handle,32);
  }
 }
 const string LoginKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
 static string LoginCommand(string exe){return "\""+exe+"\" --startup";}
 static bool StartsAtLogin(string keyPath,string exe){
  using(var k=Registry.CurrentUser.OpenSubKey(keyPath)){
   return k!=null&&string.Equals(k.GetValue("LumaSnap") as string,LoginCommand(exe),StringComparison.OrdinalIgnoreCase);
  }
 }
 static void SetLogin(string keyPath,string exe,bool enabled){
  using(var k=Registry.CurrentUser.CreateSubKey(keyPath)){
   if(enabled)k.SetValue("LumaSnap",LoginCommand(exe),RegistryValueKind.String);
   else k.DeleteValue("LumaSnap",false);
  }
 }
 static void AddLoginOption(ContextMenuStrip menu,string keyPath,string exe){
  var option=new ToolStripMenuItem("开机自启动");
  menu.Items.Add(option);
  Action refresh=delegate{
   try{
    option.Checked=StartsAtLogin(keyPath,exe);
    option.Enabled=true;option.Text="开机自启动";
   }catch(Exception){
    option.Enabled=false;option.Text="开机自启动（无法读取）";
   }
  };
  menu.Opening+=delegate{refresh();};
  option.Click+=delegate{
   try{
    bool enable=!option.Checked;
    SetLogin(keyPath,exe,enable);
    if(StartsAtLogin(keyPath,exe)!=enable)throw new IOException("设置未保存");
   }catch(Exception ex){MessageBox.Show("无法更改开机自启动。\n"+ex.Message,"LumaSnap");}
   refresh();
  };
  refresh();
 }
 public static void CheckLogin(){
  string testKey=@"Software\LumaSnap.Tests-"+Guid.NewGuid().ToString("N");
  string exe=@"C:\程序 测试\LumaSnap.exe";
  using(var menu=new ContextMenuStrip()){
   try{
    AddLoginOption(menu,testKey,exe);
    var item=(ToolStripMenuItem)menu.Items[0];
    Tests.Assert(item.Enabled&&!item.Checked,"startup off by default");
    item.PerformClick();
    using(var key=Registry.CurrentUser.OpenSubKey(testKey))
     Tests.Assert(item.Checked&&(string)key.GetValue("LumaSnap")=="\""+exe+"\" --startup","startup enable quoted path");
    using(var reopened=new ContextMenuStrip()){
     AddLoginOption(reopened,testKey,exe);
     var saved=(ToolStripMenuItem)reopened.Items[0];
     Tests.Assert(saved.Checked,"startup persisted");
     saved.PerformClick();
     Tests.Assert(!saved.Checked&&!StartsAtLogin(testKey,exe),"startup disable");
    }
   }finally{Registry.CurrentUser.DeleteSubKey(testKey,false);}
  }
 }
 public Host(bool atLogin){
  using(var b=new Bitmap(32,32)){
   using(var g=Graphics.FromImage(b)){
    g.Clear(Color.FromArgb(81,78,234));
    g.DrawLines(new Pen(Color.White,4),new[]{new Point(9,6),new Point(9,23),new Point(26,23)});
    g.FillEllipse(Brushes.Aquamarine,16,6,10,10);
   }
   var ptr=b.GetHicon();tray.Icon=(Icon)Icon.FromHandle(ptr).Clone();DestroyIcon(ptr);
  }
  var m=tray.ContextMenuStrip=new ContextMenuStrip();
  start=m.Items.Add("区域截图",null,async delegate{await Task.Delay(220);Shoot();});
  SetupVideo(m);Canvas.ConfigureGlow(m);m.Items.Add("设置快捷键…",null,delegate{Settings();});
  AddLoginOption(m,LoginKey,Application.ExecutablePath);
  m.Items.Add("退出",null,delegate{
   if(savingCopy){MessageBox.Show("视频正在另存，请完成后再退出。","LumaSnap");return;}
   if(active!=null){exitAfter=true;StopVideo();}else Application.ExitThread();
  });
  tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)Shoot();};
  tray.Visible=true;
  int n=0;
  if(File.Exists(path))int.TryParse(File.ReadAllText(path),out n);
  if(!Bind(n==0?Keys.Control|Keys.Shift|Keys.A:(Keys)n))Settings();
  else if(!atLogin)tray.ShowBalloonTip(3000,"LumaSnap",NameOfKey()+" 截图 · 右键托盘图标修改快捷键",ToolTipIcon.Info);
 }
 void Settings(){
  using(var f=new Form{Text="LumaSnap  /  快捷键",ClientSize=new Size(360,144),BackColor=Color.White,StartPosition=FormStartPosition.CenterScreen,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,TopMost=true,KeyPreview=true}){
   var label=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,Font=new Font("Microsoft YaHei UI",11),ForeColor=Color.MidnightBlue,Text=(id==0?"快捷键被占用":NameOfKey())+"\n\n请按下新组合键 · Esc 取消"};
   f.Controls.Add(label);
   f.KeyDown+=(s,e)=>{
    e.SuppressKeyPress=true;
    if(e.KeyCode==Keys.Escape){f.Close();return;}
    if(e.KeyCode<Keys.A || e.KeyCode>Keys.Z && (e.KeyCode<Keys.F1 || e.KeyCode>Keys.F24)){
     label.Text="Ctrl / Alt / Shift + 字母或功能键";return;
    }
    if(!Bind(e.KeyData)){label.Text="请加入修饰键或换一个组合";return;}
    try{File.WriteAllText(path,((int)key).ToString());}catch(Exception ex){MessageBox.Show(ex.Message);}
    f.Close();
   };
   f.ShowDialog();
  }
 }
 protected override void WndProc(ref Message m){if(m.Msg==0x312){if(m.WParam.ToInt32()==42)StopVideo();else Shoot();}base.WndProc(ref m);}
 void Shoot(){
  if(active!=null){StopVideo();return;}if(editor!=null&&!editor.IsDisposed)return;
  if(notice!=null&&!notice.IsDisposed)notice.Close();
  var r=SystemInformation.VirtualScreen;
  try{
   var b=new Bitmap(r.Width,r.Height);
   using(var g=Graphics.FromImage(b))g.CopyFromScreen(r.Location,Point.Empty,r.Size);
   var screen=Screen.FromPoint(Cursor.Position).Bounds;
   editor=new Canvas(b,false){Location=r.Location,Record=(region,layer)=>BeginVideo(region,layer,screen)};
   editor.SetTabScreen(screen);
   editor.Show();editor.Activate();
  }catch(Exception ex){MessageBox.Show(ex.Message);}
 }
 protected override void Dispose(bool disposing){
  if(disposing){if(notice!=null)notice.Dispose();if(id!=0)UnregisterHotKey(Handle,id);tray.Dispose();}
  base.Dispose(disposing);
 }
}

partial class Canvas:Form {
 Bitmap source,work;
 Rect area;
 Point anchor,prev;
 bool dragging,pin;
 int tool=-1,hover=-1,from,to;
 Reader reader;
 string status="";
 TextBox input;
 Stack<Bitmap> undo=new Stack<Bitmap>();
 Color ink=Color.FromArgb(255,65,89);
 Color accent=Color.FromArgb(98,94,250);
 static string[] labels={"画笔","矩形","文字","马赛克","选字","颜色","撤销","贴图","保存","复制","取消","录屏 · R","更多工具","实心遮挡 · B","箭头 · A","取色复制 HEX · I"};
 static string[] icons={"\uE70F","\uE739","\uE8D2","\uE80A","\uE8C1","","\uE7A7","\uE718","\uE74E","\uE8C8","\uE711","\uE714","\uE712"};
 ToolTip tip=new ToolTip();
 int unit;
 public Canvas(Bitmap b,bool pinned){
  source=b;pin=pinned;
  AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;
  StartPosition=FormStartPosition.Manual;ClientSize=b.Size;
  TopMost=true;ShowInTaskbar=false;KeyPreview=true;DoubleBuffered=true;
  Cursor=pin?Cursors.SizeAll:Cursors.Cross;
  using(var g=CreateGraphics())unit=Math.Min(Math.Max(30,(int)(35*g.DpiX/96)),Math.Max(1,(b.Width-20)/order.Length));
  if(pin){
   area=ClientRectangle;work=b;
   var menu=ContextMenuStrip=new ContextMenuStrip();
   menu.Items.Add("选取文字",null,delegate{ActionAt(4);});
   menu.Items.Add("移动贴图",null,delegate{tool=-1;status="";Invalidate();});
   menu.Items.Add("放大     Ctrl++",null,delegate{ResizePin(zoom*1.15,CenterPoint);});
   menu.Items.Add("缩小     Ctrl+-",null,delegate{ResizePin(zoom/1.15,CenterPoint);});
   menu.Items.Add("原始尺寸     Ctrl+0",null,delegate{ResizePin(1,CenterPoint);});
   menu.Items.Add("复制图片",null,delegate{ActionAt(9);});
   menu.Items.Add("保存",null,delegate{ActionAt(8);});
   menu.Items.Add("关闭     Backspace",null,delegate{BeginInvoke((MethodInvoker)Close);});
  }
 }
 Rect Bar {
  get{
   int w=unit*order.Length+12,h=unit+12;
   int y=area.Bottom+10;
   if(y+h>Height)y=area.Top>=h+10?area.Top-h-10:Height-h-6;
   var bar=new Rect(Math.Max(0,Math.Min(Width-w-4,area.Right-w)),y,w,h);
   if(bar.IntersectsWith(Tabs))bar.Y=Math.Min(Height-h-6,Tabs.Bottom+8);
   return bar;
  }
 }
 int Hit(Point p){
  if(pin||work==null||!Bar.Contains(p))return -1;
  return order[Math.Min(order.Length-1,Math.Max(0,(p.X-Bar.X-6)/unit))];
 }
 static void Round(Graphics g,Color color,Rect r,int d){
  using(var path=new GraphicsPath())using(var brush=new SolidBrush(color)){
   path.AddArc(r.X,r.Y,d,d,180,90);path.AddArc(r.Right-d,r.Y,d,d,270,90);
   path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.X,r.Bottom-d,d,d,90,90);
   path.CloseFigure();g.FillPath(brush,path);
  }
 }
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
  if(pin)PaintPin(g);else g.DrawImageUnscaled(source,0,0);
  if(!pin){
   using(var shade=new SolidBrush(Color.FromArgb(105,10,15,30))){
    g.ExcludeClip(area);g.FillRectangle(shade,ClientRectangle);g.ResetClip();
   }
  }
  if(!pin&&work!=null)g.DrawImageUnscaled(work,area.Location);
  if(dragging&&(tool==1||tool==13||tool==14)&&work!=null)Mark(g,anchor,prev);
  if(tool==4&&reader!=null){
   using(var blue=new SolidBrush(Color.FromArgb(110,60,130,255)))
    for(int i=Math.Min(from,to);i<Math.Max(from,to);i++){
     g.FillRectangle(blue,DisplayBox(reader.Boxes[i]));
    }
  }
  if(!pin&&Glow&&!area.IsEmpty)Halo.PaintRing(g,area);
  if(!pin&&!area.IsEmpty)using(var pen=new Pen(accent,2))g.DrawRectangle(pen,area);
  if(!pin&&work!=null){
   Rect bar=Bar;
   for(int k=5;k>0;k--)
    Round(g,Color.FromArgb(8,9,13,36),new Rect(bar.X-k,bar.Y+2-k,bar.Width+2*k,bar.Height+2*k),24+2*k);
   Round(g,Color.White,bar,24);
   using(var font=new Font("Segoe MDL2 Assets",unit*.44f,GraphicsUnit.Pixel))
   for(int slot=0;slot<order.Length;slot++){ int i=order[slot];
    var r=new Rect(bar.X+6+slot*unit,bar.Y+6,unit,unit);r.Inflate(-2,-2);
    bool active=i==tool||i==9;
    if(i==6||i==7||i==11)using(var line=new Pen(Color.FromArgb(224,227,238)))g.DrawLine(line,r.Left-2,r.Top+7,r.Left-2,r.Bottom-7);
    if(active||hover==i&&!(i==6&&undo.Count==0))Round(g,i==9?accent:Color.FromArgb(235,236,255),r,14);
    if(i==13){
     int w=unit/2,h=unit/3;
     Round(g,active?accent:Color.FromArgb(33,38,53),new Rect(r.X+(r.Width-w)/2,r.Y+(r.Height-h)/2,w,h),4);
    }else if(i==15){
     var state=g.Save();
     g.TranslateTransform(r.X+r.Width/2f,r.Y+r.Height/2f);
     g.RotateTransform(45);
     g.ScaleTransform(unit/35f,unit/35f);
     Color color=active?accent:Color.FromArgb(43,49,69);
     using(var pen=new Pen(color,1.6f){StartCap=LineCap.Round,EndCap=LineCap.Round}){
      g.DrawLines(pen,new[]{new Point(-2,-3),new Point(-2,5),new Point(0,8),new Point(2,5),new Point(2,-3)});
      g.DrawLine(pen,-4,-3,4,-3);
      pen.Width=5;g.DrawLine(pen,0,-8,0,-5);
     }
     g.Restore(state);
    }else if(i==14){
     using(var pen=new Pen(active?accent:Color.FromArgb(43,49,69),2))
     using(var cap=new AdjustableArrowCap(4,4)){
      pen.CustomEndCap=cap;g.DrawLine(pen,r.Left+unit/4,r.Bottom-unit/4,r.Right-unit/4,r.Top+unit/4);
     }
    }else if(i==3){
     int cell=unit/6;
     for(int x=0;x<3;x++)for(int y=0;y<3;y++)
      using(var pixel=new SolidBrush((x+y)%2==0?(active?accent:Color.FromArgb(51,59,81)):Color.FromArgb(180,188,210)))
       g.FillRectangle(pixel,r.X+(r.Width-3*cell)/2+x*cell,r.Y+(r.Height-3*cell)/2+y*cell,cell,cell);
    }else if(i==4){
     Color color=active?accent:Color.FromArgb(43,49,69);
     int cx=r.X+r.Width/2,cy=r.Y+r.Height/2,d=unit/4;
     using(var pen=new Pen(color,1.5f))
      foreach(int x in new[]{-1,1})foreach(int y in new[]{-1,1})
       g.DrawLines(pen,new[]{new Point(cx+x*d,cy+y*d/2),new Point(cx+x*d,cy+y*d),new Point(cx+x*d/2,cy+y*d)});
     using(var f=new Font("Microsoft YaHei UI",unit*.34f,GraphicsUnit.Pixel))
      TextRenderer.DrawText(g,"文",f,r,color,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
    }else if(i==5){
     var dot=new Rect(r.X+r.Width/4,r.Y+r.Height/4,r.Width/2,r.Height/2);
     using(var brush=new SolidBrush(ink))g.FillEllipse(brush,dot);
     if(ink==Color.White)g.DrawEllipse(Pens.LightGray,dot);
    }
    else TextRenderer.DrawText(g,icons[i],font,r,i==6&&undo.Count==0?Color.Silver:i==9?Color.White:active?accent:Color.FromArgb(43,49,69),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
   }
  }
  string msg=pin&&tool==4?"":status;
  if(msg==""&&!pin)msg=area.IsEmpty?(videoMode?"拖动选择录屏范围   ·   Esc 退出":"拖动选择区域   ·   Esc 退出"):area.Width+" × "+area.Height;
  if(msg!=""){
   using(var f=new Font("Microsoft YaHei UI",13,GraphicsUnit.Pixel)){
    var size=TextRenderer.MeasureText(msg,f);
    Rect badge=new Rect(Math.Max(0,Math.Min(Width-size.Width-20,area.IsEmpty?Tabs.Left+TabWidth-size.Width/2:area.X)),area.IsEmpty?Tabs.Bottom+9:Math.Max(0,area.Y-36),size.Width+18,28);
    if(!pin&&work!=null&&badge.IntersectsWith(Bar))badge.Y=Math.Max(0,Bar.Y-34);
    if(pin||!badge.IntersectsWith(Tabs)||dragging){
     Round(g,Color.FromArgb(232,27,32,53),badge,14);
     TextRenderer.DrawText(g,msg,f,badge,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
    }
   }
  }
  PaintControls(g);
  PaintTabs(g);
  if(palette)PaintPalette(g);
 }
 static Rect BoundsOf(Point a,Point b){return Rect.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X),Math.Max(a.Y,b.Y));}
 Point Local(Point p){
  if(pin)return new Point((int)(p.X*(double)work.Width/Width),(int)(p.Y*(double)work.Height/Height));
  return new Point(p.X-area.X,p.Y-area.Y);
 }
 void Remember(){
  var edit=new Edit{Tool=tool,Ink=ink,Start=Local(anchor)};
  if(tool==0)edit.Stroke=new List<Point>{edit.Start};
  if(tool==3)edit.Cells=new HashSet<Point>();
  edits.Add(edit);
  generation++;undo.Push((Bitmap)work.Clone());
  if(undo.Count>Math.Min(15,120000000L/(4L*work.Width*work.Height)+1)){
   var all=undo.ToArray();all.Last().Dispose();undo=new Stack<Bitmap>(all.Take(all.Length-1).Reverse());
  }
  reader=null;
 }
 void Commit(){
  if(input==null)return;
  if(input.Text.Length>0){
   Remember();
   current.Text=input.Text;current.Start=Local(input.Location);
   using(var g=Graphics.FromImage(work))current.Render(g);
  }
  input.Dispose();input=null;Invalidate();
 }


 protected override void OnMouseDown(MouseEventArgs e){
  if(dragging)return;
  if(e.Button!=MouseButtons.Left){if(!pin)Close();return;}
  if(pin){Activate();controlsVisible=true;Invalidate();}
  int tab=TabAt(e.Location);
  if(tab>=0){
   Commit();
   if(tab<2)SwitchMode(tab==1);
   else if(work!=null)ActionAt(11);
   return;
  }
  if(CloseBox.Contains(e.Location)&&Swatch(e.Location)<0){Close();return;}
  if(Grip.Contains(e.Location)){resizing=Capture=true;return;}
  Commit();
  if(palette){
   int index=Swatch(e.Location);palette=false;Invalidate();
   if(index>=0){ink=swatches[index];return;}
   if(Hit(e.Location)==5||Hit(e.Location)<0)return;
  }
  int i=Hit(e.Location);
  if(i>=0){ActionAt(i);return;}
  if(CanMove(e.Location)){
   anchor=prev=e.Location;initial=area.Location;moving=dragging=Capture=true;
   if(!pin){generation++;reader=null;from=to=0;status="";pending=false;}
   return;
  }
  if(work!=null&&!area.Contains(e.Location))return;
  anchor=prev=e.Location;
  if(tool==15){try{var p=Local(anchor);status=String.Format("#{0:X6}",work.GetPixel(p.X,p.Y).ToArgb()&0xffffff);Clipboard.SetText(status);status+=" 已复制";}catch(Exception ex){status=ex.Message;}Invalidate();return;}if(tool==2){
   input=new TextBox{Location=anchor,Width=Math.Max(30,Math.Min(280,area.Right-anchor.X)),Font=new Font("Microsoft YaHei UI",20,GraphicsUnit.Pixel),ForeColor=ink};
   Controls.Add(input);input.Focus();return;
  }
  if(tool==4){
   if(reader==null){pending=dragging=Capture=true;return;}
   if(e.Clicks>=2){SelectWord(anchor);return;}
   from=to=reader.At(Local(anchor));
  }else if(tool>=0)Remember();
  dragging=Capture=true;
 }
 protected override void OnMouseMove(MouseEventArgs e){
  Point p=e.Location;
  if(resizing){
   double w=work.Width,h=work.Height;
   ResizePin(((p.X+9)*w+(p.Y+9)*h)/(w*w+h*h),Point.Empty);
   return;
  }
  if(!dragging){
   int tab=TabAt(p);
   if(tab!=tabHover){tabHover=tab;tip.SetToolTip(this,"");hover=-1;Invalidate();}
   if(tab>=0){Cursor=tab==2&&work==null?Cursors.Default:Cursors.Hand;return;}
   bool hot=CloseBox.Contains(p);
   if(hot!=closeHot){closeHot=hot;Invalidate();}
   if(hot||Grip.Contains(p)){Cursor=hot?Cursors.Hand:Cursors.SizeNWSE;return;}
   int i=Hit(p);
   if(i!=hover){hover=i;tip.SetToolTip(this,i<0?"":labels[i]);Invalidate();}
   Cursor=i>=0||Swatch(p)>=0?Cursors.Hand:CanMove(p)?Cursors.SizeAll:tool==4&&area.Contains(p)?Cursors.IBeam:Cursors.Cross;
   return;
  }
  if(work==null)area=Rect.Intersect(ClientRectangle,BoundsOf(anchor,p));
  else if(moving){
   if(pin)Location=new Point(Left+p.X-anchor.X,Top+p.Y-anchor.Y);
   else {
    area.Location=new Point(Math.Max(0,Math.Min(Width-area.Width,initial.X+p.X-anchor.X)),Math.Max(0,Math.Min(Height-area.Height,initial.Y+p.Y-anchor.Y)));
    work.Dispose();work=source.Clone(area,PixelFormat.Format32bppArgb);
   }
  }
  else if(tool==4&&reader!=null)to=reader.At(Local(p));
  else if(tool==0){
   current.Stroke.Add(Local(p));
   using(var g=Graphics.FromImage(work))using(var pen=new Pen(ink,4){StartCap=LineCap.Round,EndCap=LineCap.Round}){
    g.SmoothingMode=SmoothingMode.AntiAlias;g.DrawLine(pen,Local(prev),Local(p));
   }
  }else if(tool==3){
   Point a=Local(prev),b=Local(p);
   int n=Math.Max(Math.Abs(a.X-b.X),Math.Abs(a.Y-b.Y))/6+1;
   using(var g=Graphics.FromImage(work))
   for(int j=0;j<=n;j++){
    int x=(a.X+(b.X-a.X)*j/n)/12*12,y=(a.Y+(b.Y-a.Y)*j/n)/12*12;
    for(int u=x-12;u<=x+12;u+=12)for(int v=y-12;v<=y+12;v+=12)
     if(u>=0&&v>=0&&u<work.Width&&v<work.Height&&current.Cells.Add(new Point(u,v))){
      using(var brush=new SolidBrush(undo.Peek().GetPixel(u,v)))g.FillRectangle(brush,u,v,12,12);
     }
   }
  }
  prev=p;Invalidate();
 }
 protected override void OnMouseUp(MouseEventArgs e){
  if(resizing){resizing=Capture=false;return;}
  if(!dragging)return;
  OnMouseMove(e);dragging=Capture=false;
  if(moving){moving=false;if(!pin)ActionAt(4);return;}
  if(work==null){
   if(area.Width<4||area.Height<4)area=Rect.Empty;
   else {work=source.Clone(area,PixelFormat.Format32bppArgb);controlsVisible=true;ActionAt(4);}
  }else if(tool==1||tool==13||tool==14){
   current.End=Local(prev);
   using(var g=Graphics.FromImage(work))current.Render(g);
  }
  Invalidate();
 }
 int generation;
 async void ActionAt(int i){
  Commit();
  try{
   if(i!=5)palette=false;
   if(i==11){Video();return;}if(i==12){Extra();return;}if(i<=4||i>=13){
    pending=false;tool=i;status=i==13?"实心遮挡 · 拖动覆盖敏感信息":i==14?"箭头 · 拖动绘制":i==15?"点击复制 HEX":"";from=to=0;
    int version=++generation;
    if(i==4){
     status="正在本地识别…";Invalidate();
     var result=new Reader();
     using(var copy=(Bitmap)work.Clone())await Task.Run(()=>result.Read(copy));
     if(IsDisposed||version!=generation||tool!=4)return;
     reader=result;
     if(pending){from=result.At(Local(anchor));to=result.At(Local(prev));pending=false;}
     status=pin?"":undo.Count==0?"选区内选字  ·  拖边框移动":"拖选文字  ·  Ctrl+C 复制";
    }
   }else if(i==5){
    palette=!palette;
   }else if(i==6&&undo.Count>0){
    edits.RemoveAt(edits.Count-1);
    generation++;reader=null;work.Dispose();work=undo.Pop();status="";
    if(tool==4||tool==15)tool=0;
   }else if(i==7){
    var window=new Canvas((Bitmap)work.Clone(),true){Location=PointToScreen(area.Location)};
    Close();window.Show();
   }else if(i==8){
    using(var d=new SaveFileDialog{Filter="PNG 图片|*.png",FileName="LumaSnap-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".png"}){
     if(d.ShowDialog(this)==DialogResult.OK){work.Save(d.FileName,ImageFormat.Png);if(!pin)Close();}
    }
   }else if(i==9){
    Clipboard.SetImage(work);if(!pin)Close();
   }else if(i==10)Close();
  }catch(Exception ex){status=ex.Message;}
  if(!IsDisposed)Invalidate();
 }
 protected override void OnKeyDown(KeyEventArgs e){
  if(input==null&&work!=null&&e.KeyData==Keys.Back){e.SuppressKeyPress=true;Close();return;}
  if(PinKey(e))return;
  if(dragging){if(e.KeyCode==Keys.Escape)Close();return;}
  if(e.KeyCode==Keys.Escape){
   if(palette){palette=false;Invalidate();}
   else if(input!=null){input.Dispose();input=null;}
   else if(tool==4&&from!=to){from=to=0;Invalidate();}
   else if(pin&&tool==4){generation++;tool=-1;status="";Invalidate();}
   else Close();
   return;
  }
  if(input!=null){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;Commit();}return;}
  if(work==null||dragging)return;
  if(e.Control&&e.KeyCode==Keys.J){ExportText(true);return;}
  if(e.Control&&e.KeyCode==Keys.M){ExportText(false);return;}
  if(!pin&&e.Modifiers==Keys.None){
   if(e.KeyCode==Keys.R){ActionAt(11);return;}
   if(e.KeyCode==Keys.A)ActionAt(14);
   if(e.KeyCode==Keys.B)ActionAt(13);
   if(e.KeyCode==Keys.I)ActionAt(15);
  }
  if(e.Control&&e.KeyCode==Keys.Z&&!pin)ActionAt(6);
  if(e.Control&&e.KeyCode==Keys.S)ActionAt(8);
  if(e.KeyCode==Keys.Enter){ActionAt(videoMode?11:9);return;}
  if(tool==4&&reader!=null){
   if(e.Control&&e.KeyCode==Keys.A){from=0;to=reader.Content.Length;Invalidate();}
   if(e.Control&&e.KeyCode==Keys.C&&from!=to){
    try{Clipboard.SetText(reader.Content.Substring(Math.Min(from,to),Math.Abs(to-from)));status=pin?"":"文字已复制";}catch(Exception ex){status=ex.Message;}
    Invalidate();
   }
  }
  if(e.Control&&e.KeyCode==Keys.C&&(tool!=4||from==to))ActionAt(9);
 }
 protected override void Dispose(bool disposing){
  if(disposing){
   if(halo!=null){halo.Dispose();halo=null;}
   if(extraMenu!=null)extraMenu.Dispose();
   if(zoomTimer!=null)zoomTimer.Dispose();
   tip.Dispose();source.Dispose();if(work!=null&&work!=source)work.Dispose();
   foreach(var b in undo)b.Dispose();
  }
  base.Dispose(disposing);
 }
 public static void Check(Bitmap b){
  CheckTabs();
  CheckExtra(b);
  using(var c=new Canvas((Bitmap)b.Clone(),false)){
   Action<int,int> drag=(x,y)=>{
    c.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,100,100,0));
    c.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,x,y,0));
   };
   c.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,800,320,0));
   c.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,60,60,0));
   Tests.Assert(((Rect)c.area).Size==new Size(740,260),"reverse crop");
   Tests.Assert(c.tool==4,"automatic OCR mode");
   for(int n=0;n<150&&c.reader==null;n++){Application.DoEvents();System.Threading.Thread.Sleep(20);}
   Tests.Assert(c.reader!=null&&c.reader.Content.Contains("2026"),"automatic OCR result");
   c.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,110,140,0));
   c.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,560,140,0));
   Tests.Assert(c.from!=c.to&&c.area==new Rect(60,60,740,260),"select without moving");
   c.OnMouseDown(new MouseEventArgs(MouseButtons.Left,2,150,140,0));
   Tests.Assert(c.to-c.from>1,"double click word");
   c.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,60,180,0));
   c.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,70,190,0));
   Tests.Assert(c.area==new Rect(70,70,740,260),"border move");
   c.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,70,190,0));
   c.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,60,180,0));
   c.ActionAt(5);
   c.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,c.Palette.Left+6+4*c.unit+10,c.Palette.Top+10,0));
   Tests.Assert(c.ink==swatches[4]&&!c.palette,"quick palette");
   c.ink=swatches[0];
   Tests.Assert(c.Hit(new Point(c.Bar.X+10+2*c.unit,c.Bar.Y+12))==14,"arrow button");
   foreach(int id in new[]{13,15,14}){
    int x=c.Bar.X+6+Array.IndexOf(order,id)*c.unit+c.unit/2;
    var click=new MouseEventArgs(MouseButtons.Left,1,x,c.Bar.Y+6+c.unit/2,0);
    c.OnMouseMove(click);c.OnMouseDown(click);c.OnMouseUp(click);
    Tests.Assert(c.tool==id&&c.hover==id&&order.Count(t=>t==id)==1,"toolbar "+labels[id]);
   }
   c.hover=-1;
   foreach(int i in new[]{0,1,2,3,13,14}){
    c.ActionAt(i);
    if(i==2){
     c.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,100,100,0));
     c.input.Text="Test";
     var back=new KeyEventArgs(Keys.Back);c.OnKeyDown(back);
     Tests.Assert(!c.IsDisposed&&!back.SuppressKeyPress,"Backspace reserved for text input");
     c.Commit();
    }
    else drag(400,200);
    Tests.Assert(c.undo.Count==1 && Tests.Hash(c.work)!=Tests.Hash(c.undo.Peek()),"edit "+i);
    var testFrame=new byte[c.work.Width*c.work.Height*4];
    for(int k=0;k<testFrame.Length;k++)testFrame[k]=(byte)(k%251);
    var beforeEdit=(byte[])testFrame.Clone();
    c.BuildOverlay().Apply(testFrame);
    Tests.Assert(!testFrame.SequenceEqual(beforeEdit),"video edit "+i);
    var hash=Tests.Hash(c.undo.Peek());c.ActionAt(6);Tests.Assert(hash==Tests.Hash(c.work)&&c.BuildOverlay()==null,"undo");
   }
   Tests.Assert(Wrap("~~~",true).Contains("~~~~text"),"AI prompt fence");c.reader=new Reader();c.reader.Add("secret",new Rect(10,10,72,20));
   c.tool=4;
   c.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,130,80,0));
   c.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,82,80,0));
   Tests.Assert(c.from==5&&c.to==1,"backward partial selection");
   c.OnKeyDown(new KeyEventArgs(Keys.Control|Keys.A));
   Tests.Assert(c.from==0&&c.to==6,"select all");
   c.ActionAt(3);drag(600,155);
   Tests.Assert(c.reader==null,"invalidate OCR on mosaic");
   c.ActionAt(6);
   c.ActionAt(1);drag(560,215);
   c.ActionAt(14);
   c.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,685,110,0));
   c.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,575,157,0));
   c.SwitchMode(true);
   c.ActionAt(5);
   using(var preview=new Bitmap(b.Width,b.Height)){c.DrawToBitmap(preview,c.ClientRectangle);preview.Save("preview.png");}
   c.palette=false;c.ActionAt(7);
   var p=Application.OpenForms.OfType<Canvas>().First();
   Tests.Assert(p.pin&&p.TopMost&&p.Width==740,"pin");
   Application.DoEvents();
   bool savedGlow=Glow;
   Glow=true;p.UpdateGlow();Tests.Assert(p.halo!=null&&p.halo.Visible,"pin halo");
   Glow=false;p.UpdateGlow();Tests.Assert(p.halo==null,"disable halo");
   Glow=savedGlow;p.UpdateGlow();
   var before=p.Location;
   p.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,30,30,0));
   p.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,50,60,0));
   Tests.Assert(p.Left==before.X+20&&p.Top==before.Y+30,"move pin");
   var original=Tests.Hash(p.work);
   var pivot=new Point(200,100);
   var fixedPoint=p.PointToScreen(pivot);
   p.OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,200,100,120));
   Tests.Assert(p.Width>740&&p.PointToScreen(new Point(230,115))==fixedPoint,"wheel anchor");
   p.generation++;p.tool=4;p.reader=new Reader();p.reader.Add("sample",new Rect(100,80,120,30));
   p.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,116,110,0));
   p.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,251,110,0));
   Tests.Assert(p.from==0&&p.to==6&&p.DisplayBox(p.reader.Boxes[0]).Left==115,"zoomed OCR selection");
   p.OnKeyDown(new KeyEventArgs(Keys.Control|Keys.D0));
   Tests.Assert(p.ClientSize==p.work.Size,"reset zoom");
   p.OnMouseEnter(EventArgs.Empty);
   p.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,731,251,0));
   p.OnMouseMove(new MouseEventArgs(MouseButtons.Left,1,361,121,0));
   p.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,361,121,0));
   Tests.Assert(p.ClientSize==new Size(370,130)&&Tests.Hash(p.work)==original,"resize grip keeps source");
   p.OnKeyDown(new KeyEventArgs(Keys.Back));
   Tests.Assert(p.IsDisposed,"Backspace closes pin");
   using(var second=new Canvas((Bitmap)b.Clone(),true)){
    second.Show();second.OnMouseEnter(EventArgs.Empty);
    second.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,second.Width-18,18,0));
    Tests.Assert(second.IsDisposed,"close overlay click");
   }
  }
 }
}
class Tests{
 public static string Hash(Bitmap b){using(var s=new MemoryStream()){b.Save(s,ImageFormat.Png);return Convert.ToBase64String(s.ToArray());}}
 public static void Assert(bool ok,string name){if(!ok)throw new Exception(name);File.AppendAllText("test.log",name+" OK\n");}
 public static void Run(){
  File.WriteAllText("test.log","");
  try{
   using(var b=new Bitmap(900,470)){
    using(var g=Graphics.FromImage(b)){
     g.Clear(Color.WhiteSmoke);g.FillRectangle(Brushes.White,60,60,740,260);
     g.DrawString("LumaSnap 2026",new Font("Segoe UI",36),Brushes.MidnightBlue,115,110);
     g.DrawString("截图测试   /   Hello World",new Font("Microsoft YaHei UI",20),Brushes.SlateGray,115,232);
    }
    var overlay=Canvas.TestOverlay();
    Host.CheckLogin();
    RecordingNotice.Check();
    Task.Run(()=>Recording.Test(overlay)).GetAwaiter().GetResult();Host.CheckKeys();Recording.CheckCapture();Canvas.Check(b);
    var r=new Reader();Task.Run(()=>r.Read(b)).GetAwaiter().GetResult();
    Assert(r.Content.Contains("2026")&&r.Content.Length==r.Boxes.Count,"OCR "+r.Content);
    Assert(r.At(new Point(110,140))==0&&r.At(new Point(680,250))==r.Content.Length,"text range");
   }
   Assert(true,"PASS");
  }catch(Exception ex){File.AppendAllText("test.log",ex.ToString());Environment.ExitCode=1;}
 }
}
