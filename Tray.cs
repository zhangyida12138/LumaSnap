using System;
using System.Drawing;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Diagnostics;
using System.IO;

partial class Host {
 Recording active;
 ToolStripItem stop;
 int fps=15;
 bool exitAfter;
 string videos=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),"LumaSnap");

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
  m.Items.Add("打开录屏目录",null,delegate{
   try{Directory.CreateDirectory(videos);Process.Start("explorer.exe","\""+videos+"\"");}
   catch(Exception ex){MessageBox.Show(ex.Message);}
  });
 }
 void StopVideo(){
  if(active==null)return;
  active.Stop();stop.Enabled=false;tray.Text="LumaSnap · 正在保存";
 }
 async void BeginVideo(Rectangle region,VideoOverlay overlay){
  if(active!=null)return;
  try{active=new Recording(region,fps,overlay);Directory.CreateDirectory(videos);}
  catch(Exception ex){active=null;MessageBox.Show(ex.Message);return;}
  var file=Path.Combine(videos,"LumaSnap-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".mp4");
  bool bound=RegisterHotKey(Handle,42,6|0x4000,(int)Keys.R);
  string hint=bound?"Ctrl+Shift+R 或单击托盘停止":"单击托盘停止";
  var original=tray.Icon;
  stop.Visible=stop.Enabled=true;stop.Text="停止录屏"+(bound?"     Ctrl+Shift+R":"");
  tray.Icon=SystemIcons.Error;
  tray.Text="● 录制中 · "+hint;
  var timer=new Timer{Interval=1000};
  var watch=Stopwatch.StartNew();
  timer.Tick+=delegate{if(stop.Enabled)tray.Text="● "+watch.Elapsed.ToString(@"hh\:mm\:ss")+" · "+hint;};
  timer.Start();
  try{
   await Task.Delay(300);
   if(!stop.Enabled)return;
   await Task.Run(()=>active.Run(file));
   tray.ShowBalloonTip(4000,"录屏已保存",file,ToolTipIcon.Info);
  }catch(Exception ex){
   if(!exitAfter)MessageBox.Show("录制未完成，请检查视频目录。\n"+ex.Message,"LumaSnap");
  }finally{
   timer.Dispose();tray.Icon=original;
   if(bound)UnregisterHotKey(Handle,42);
   stop.Visible=false;active=null;tray.Text="LumaSnap · "+NameOfKey();
   if(exitAfter)Application.ExitThread();
  }
 }
}
