using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

static class RecordingFile {
 public static void Check(string file){
  string folder=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"))).FullName;
  string target=Path.Combine(folder,"测试 录屏.mp4");
  string stale=Path.Combine(folder,"LumaSnap-20000101-120000-000-abcdef01.mp4");
  try{
   var data=Data(file);
   var paths=data.GetFileDropList();
   Tests.Assert(paths.Count==1&&paths[0]==file&&data.GetDataPresent(DataFormats.FileDrop),"clipboard MP4 file drop");
   Save(file,target);
   Tests.Assert(System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(target),File.ReadAllBytes(file)),"save MP4 byte comparison");
   File.WriteAllText(target,"test");
   Save(file,target);
   Tests.Assert(new FileInfo(target).Length==new FileInfo(file).Length&&File.Exists(paths[0]),"replace copy retains paste source");
   File.WriteAllText(stale,"test");
   File.SetLastWriteTimeUtc(stale,DateTime.UtcNow.AddDays(-2));
   CleanExpired(folder,stale);
   Tests.Assert(File.Exists(stale),"preserve active clipboard file");
   CleanExpired(folder,file);
   Tests.Assert(!File.Exists(stale)&&File.Exists(target),"expire only old cache files");
  }finally{
   File.Delete(target);File.Delete(stale);Directory.Delete(folder);
  }
 }
 public static DataObject Data(string file){
  if(!File.Exists(file))throw new FileNotFoundException("录屏缓存已失效。");
  var data=new DataObject();
  data.SetData(DataFormats.FileDrop,false,new[]{Path.GetFullPath(file)});
  return data;
 }
 public static void Save(string source,string target){
  if(!File.Exists(source))throw new FileNotFoundException("录屏缓存已失效。");
  if(string.Equals(Path.GetFullPath(source),Path.GetFullPath(target),StringComparison.OrdinalIgnoreCase))return;
  // Finish the new copy before replacing any file approved in the Save As dialog.
  string temp=Path.Combine(Path.GetDirectoryName(target),Guid.NewGuid().ToString("N")+".part");
  try{
   File.Copy(source,temp,false);
   if(File.Exists(target))File.Replace(temp,target,null);
   else File.Move(temp,target);
  }finally{if(File.Exists(temp))File.Delete(temp);}
 }
 public static void CleanExpired(string folder,string current){
  try{
   var cutoff=DateTime.UtcNow.AddDays(-1);
   foreach(var path in Directory.EnumerateFiles(folder,"LumaSnap-*.mp4")){
    if(string.Equals(path,current,StringComparison.OrdinalIgnoreCase))continue;
    if(!System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(path),@"^LumaSnap-[0-9]{8}-[0-9]{6}-[0-9]{3}-[a-f0-9]{8}\.mp4$"))continue;
    if(File.GetLastWriteTimeUtc(path)<cutoff)File.Delete(path);
   }
  }catch(IOException){}catch(UnauthorizedAccessException){}
 }
}

sealed class RecordingNotice:Form {
 internal static void Check(){
  bool saved=false,retried=false;
  using(var notice=new RecordingNotice(Screen.PrimaryScreen.Bounds,false,()=>saved=true,()=>retried=true)){
   notice.Show();
   ((Button)notice.Controls[1]).PerformClick();
   Tests.Assert(retried&&!notice.Controls[1].Visible,"retry clipboard action");
   ((Button)notice.Controls[2]).PerformClick();
   Tests.Assert(saved&&notice.IsDisposed,"save as action");
  }
 }
 readonly Timer hideTimer=new Timer{Interval=12000};
 protected override bool ShowWithoutActivation {get{return true;}}
 internal RecordingNotice(Rectangle screen,bool copied,Action save,Func<bool> retry){
  FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
  ShowInTaskbar=false;TopMost=true;DoubleBuffered=true;
  BackColor=Color.FromArgb(30,33,51);ForeColor=Color.White;
  float scale;
  using(var g=CreateGraphics())scale=g.DpiX/96f;
  Font=new Font("Microsoft YaHei UI",14*scale,GraphicsUnit.Pixel);
  int w=(int)(398*scale),h=(int)(60*scale);
  Bounds=new Rectangle(screen.Left+(screen.Width-w)/2,screen.Top+12,w,h);
  using(var path=new GraphicsPath()){
   int d=h/2;
   path.AddArc(0,0,d,d,180,90);path.AddArc(w-d,0,d,d,270,90);
   path.AddArc(w-d,h-d,d,d,0,90);path.AddArc(0,h-d,d,d,90,90);
   path.CloseFigure();Region=new Region(path);
  }
  var message=new Label{Bounds=new Rectangle(h/4,0,w-3*h-h/4,h),TextAlign=ContentAlignment.MiddleLeft};
  var retryButton=MakeButton("重试",w-3*h,h,h,BackColor);
  Action<bool> update=ok=>{
   message.Text=ok?"已复制视频文件  ·  Ctrl+V 粘贴":"剪贴板忙，视频已暂存";
   retryButton.Visible=!ok;
   if(ok)hideTimer.Start();
  };
  retryButton.Click+=delegate{update(retry());};
  var saveButton=MakeButton("另存为…",w-2*h,h*3/2,h,Color.FromArgb(99,91,235));
  saveButton.Click+=delegate{Close();save();};
  var closeButton=MakeButton("×",w-h/2,h/2,h,BackColor);
  closeButton.Click+=delegate{Close();};
  Controls.AddRange(new Control[]{message,retryButton,saveButton,closeButton});
  hideTimer.Tick+=delegate{if(!Bounds.Contains(Cursor.Position))Close();};
  update(copied);
 }
 static Button MakeButton(string text,int x,int width,int h,Color color){
  var b=new Button{Text=text,FlatStyle=FlatStyle.Flat,BackColor=color,ForeColor=Color.White,
   Bounds=new Rectangle(x,h/5,width,h*3/5),Cursor=Cursors.Hand};
  b.FlatAppearance.BorderSize=0;return b;
 }
 protected override void Dispose(bool disposing){
  if(disposing)hideTimer.Dispose();
  base.Dispose(disposing);
 }
}
