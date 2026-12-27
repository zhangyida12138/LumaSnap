using System;
using System.Drawing;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Diagnostics;
using System.IO;

partial class Host {
 Recording active;
 RecordingBar controls;
 ToolStripItem stop;
 int fps=15;
 bool exitAfter;
 readonly string videos=Path.Combine(Path.GetTempPath(),"LumaSnap","Recordings");
 string latest;
 RecordingNotice notice;
 bool savingCopy;

 void SetupVideo(ContextMenuStrip m){
  stop=m.Items.Add("停止录屏",null,delegate{StopVideo();});
  stop.Visible=false;
  var speed=new ToolStripMenuItem("录屏帧率");
  foreach(int rate in new[]{10,15,30}){
   var choice=new ToolStripMenuItem(rate+" FPS"+(rate==15?" · 推荐":"")){Checked=rate==fps};
   choice.Click+=delegate{
    fps=rate;
    foreach(ToolStripMenuItem item in speed.DropDownItems)item.Checked=item==choice;
   };
   speed.DropDownItems.Add(choice);
  }
  m.Items.Add(speed);
  var copy=m.Items.Add("重新复制上次录屏",null,delegate{
   if(!TryCopy(latest))MessageBox.Show("复制失败，请打开录屏缓存目录查看文件。","LumaSnap");
   else tray.ShowBalloonTip(2000,"已复制视频文件","按 Ctrl+V 粘贴",ToolTipIcon.Info);
  });
  var save=m.Items.Add("上次录屏另存为…",null,delegate{SaveVideo(latest);});
  m.Opening+=delegate{
   copy.Enabled=File.Exists(latest);
   save.Enabled=copy.Enabled&&!savingCopy;
  };
  m.Items.Add("打开录屏缓存目录",null,delegate{
   try{Directory.CreateDirectory(videos);Process.Start("explorer.exe","\""+videos+"\"");}
   catch(Exception ex){MessageBox.Show(ex.Message);}
  });
 }
 void StopVideo(){
  if(active==null)return;
  active.Stop();stop.Enabled=false;tray.Text="LumaSnap · 正在保存";
  if(controls!=null&&!controls.IsDisposed)controls.Saving();
 }
 async void BeginVideo(Rectangle region,VideoOverlay overlay,Rectangle screen){
  if(active!=null)return;
  try{active=new Recording(region,fps,overlay);Directory.CreateDirectory(videos);}
  catch(Exception ex){active=null;MessageBox.Show(ex.Message);return;}
  var file=Path.Combine(videos,"LumaSnap-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".mp4");
  bool bound=RegisterHotKey(Handle,42,6|0x4000,(int)Keys.R);
  string hint=(bound?"Ctrl+Shift+R":NameOfKey())+" 或单击托盘停止";
  var original=tray.Icon;
  stop.Visible=stop.Enabled=true;stop.Text="停止录屏"+(bound?"     Ctrl+Shift+R":"");
  tray.Icon=SystemIcons.Error;
  tray.Text="● 录制中 · "+hint;
  var timer=new Timer{Interval=1000};
  var watch=Stopwatch.StartNew();
  timer.Tick+=delegate{
   if(!stop.Enabled)return;
   string elapsed=watch.Elapsed.ToString(@"hh\:mm\:ss");
   tray.Text="● "+elapsed+" · "+hint;
   if(controls!=null&&!controls.IsDisposed)controls.Tick(elapsed);
  };
  timer.Start();
  bool copied=false;
  try{
   controls=new RecordingBar(screen,StopVideo,hint);
   controls.Show();
   await Task.Delay(300);
   if(!stop.Enabled)return;
   await Task.Run(()=>active.Run(file));
   latest=file;
   copied=TryCopy(file);
  }catch(Exception ex){
   if(!exitAfter)MessageBox.Show("录制未完成，请检查录屏缓存目录。\n"+ex.Message,"LumaSnap");
   return;
  }finally{
   if(controls!=null){controls.Dispose();controls=null;}
   timer.Dispose();tray.Icon=original;
   if(bound)UnregisterHotKey(Handle,42);
   stop.Visible=false;active=null;tray.Text="LumaSnap · "+NameOfKey();
   if(exitAfter)Application.ExitThread();
  }
  if(copied)RecordingFile.CleanExpired(videos,file);
  if(exitAfter)return;
  notice=new RecordingNotice(screen,copied,()=>SaveVideo(file),()=>TryCopy(file));
  notice.Show();
 }
 bool TryCopy(string file){
  try{
   Clipboard.SetDataObject(RecordingFile.Data(file),true,8,75);
   return true;
  }catch(Exception){return false;}
 }
 async void SaveVideo(string file){
  if(savingCopy)return;
  savingCopy=true;
  try{
   using(var dialog=new SaveFileDialog{
    Filter="MP4 视频|*.mp4",DefaultExt="mp4",Title="录屏另存为",
    InitialDirectory=Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
    FileName=Path.GetFileName(file),RestoreDirectory=true
   }){
    if(dialog.ShowDialog()!=DialogResult.OK)return;
    string target=dialog.FileName;
    await Task.Run(()=>RecordingFile.Save(file,target));
    tray.ShowBalloonTip(3000,"视频已保存",target,ToolTipIcon.Info);
   }
  }catch(Exception ex){MessageBox.Show("视频另存失败，可从托盘重试。\n"+ex.Message,"LumaSnap");}
  finally{savingCopy=false;}
 }
}
