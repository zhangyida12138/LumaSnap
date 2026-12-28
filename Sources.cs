using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.Media;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage;

partial class Host {
 int mode;
 bool busy;
 readonly string[] names={"桌面选区","窗口 · 系统选择器","渲染帧 · 本地视频"};
 readonly string sourceFile=Path.Combine(Application.LocalUserAppDataPath,"source.txt");
 void RefreshSource(){
  start.Text=names[mode]+"     "+NameOfKey();
  tray.Text="LumaSnap · "+names[mode]+" · "+NameOfKey();
 }
 void SetupSources(ContextMenuStrip menu){
  try{if(File.Exists(sourceFile))int.TryParse(File.ReadAllText(sourceFile),out mode);}catch(IOException){}
  if(mode<0||mode>=names.Length)mode=0;
  var group=new ToolStripMenuItem("截图来源");
  menu.Items.Add(group);
  foreach(string name in names){
   var item=new ToolStripMenuItem(name){Checked=group.DropDownItems.Count==mode};
   group.DropDownItems.Add(item);
   item.Click+=delegate{
    mode=group.DropDownItems.IndexOf(item);
    foreach(ToolStripMenuItem other in group.DropDownItems)other.Checked=other==item;
    RefreshSource();
    try{File.WriteAllText(sourceFile,mode.ToString());}
    catch(Exception e){MessageBox.Show("已切换，但未能保存设置。"+e.Message);}
   };
  }
  menu.Opening+=delegate{group.Enabled=!busy&&active==null;start.Enabled=!busy;};
 }
 async void ShootSource(int source){
  busy=true;
  try{
   if(source==1){
    using(var image=await Sources.Window(Handle)){
     if(image!=null)using(var preview=new FramePreview(image))preview.ShowDialog();
    }
   }else{
    using(var dialog=new OpenFileDialog{Title="选择要取帧的本地视频",Filter="视频|*.mp4;*.m4v;*.mov;*.wmv;*.avi;*.mkv;*.webm|所有文件|*.*"}){
     if(dialog.ShowDialog()!=DialogResult.OK)return;
     var file=await StorageFile.GetFileFromPathAsync(dialog.FileName);
     using(var preview=new FramePreview(null)){
      preview.Open(file);
      preview.ShowDialog();
     }
    }
   }
  }catch(Exception e){MessageBox.Show(e.Message,"LumaSnap · 捕获失败");}
  finally{busy=false;}
 }
}

static class Sources {
 [ComImport,Guid("3E68D4BD-7135-4D10-8018-9FB6D9F33FA1"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IInitializeWithWindow {void Initialize(IntPtr hwnd);}
 [DllImport("d3d11.dll")]
 static extern int D3D11CreateDevice(IntPtr adapter,int type,IntPtr software,uint flags,IntPtr levels,uint count,uint sdk,out IntPtr device,out uint level,out IntPtr context);
 [DllImport("d3d11.dll")]
 static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi,out IntPtr device);
 static IDirect3DDevice Device(){
  IntPtr d=IntPtr.Zero,c=IntPtr.Zero,x=IntPtr.Zero,w=IntPtr.Zero;
  uint level;
  try{
   Marshal.ThrowExceptionForHR(D3D11CreateDevice(IntPtr.Zero,1,IntPtr.Zero,32,IntPtr.Zero,0,7,out d,out level,out c));
   var id=new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
   Marshal.ThrowExceptionForHR(Marshal.QueryInterface(d,ref id,out x));
   Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(x,out w));
   return (IDirect3DDevice)Marshal.GetObjectForIUnknown(w);
  }finally{foreach(var ptr in new[]{w,x,c,d})if(ptr!=IntPtr.Zero)Marshal.Release(ptr);}
 }
 internal const DirectXPixelFormat Format=DirectXPixelFormat.B8G8R8A8UIntNormalized;
 internal static async Task<Bitmap> Window(IntPtr owner){
  if(!GraphicsCaptureSession.IsSupported())throw new NotSupportedException("此系统不支持 Windows 图形捕获。");
  var picker=new GraphicsCapturePicker();
  ((IInitializeWithWindow)(object)picker).Initialize(owner);
  var item=await picker.PickSingleItemAsync();
  if(item==null)return null;
  return await CaptureItem(item);
 }
 internal static async Task<Bitmap> CaptureItem(GraphicsCaptureItem item){
  var size=item.Size;
  using(var device=Device())
  using(var pool=Direct3D11CaptureFramePool.CreateFreeThreaded(device,Format,2,size))
  using(var session=pool.CreateCaptureSession(item)){
   session.StartCapture();
   for(int n=0;n<250;n++){
    await Task.Delay(20);
    using(var frame=pool.TryGetNextFrame()){
     if(frame==null)continue;
     if(frame.ContentSize.Width!=size.Width||frame.ContentSize.Height!=size.Height)
      throw new InvalidOperationException("窗口大小变化，请重新选择。");
     return await Read(frame.Surface);
    }
   }
   throw new TimeoutException("未收到画面，请还原窗口并重试。");
  }
 }
 internal static async Task<Bitmap> Read(IDirect3DSurface surface){
  using(var pixels=await SoftwareBitmap.CreateCopyFromSurfaceAsync(surface,BitmapAlphaMode.Ignore)){
   int w=pixels.PixelWidth,h=pixels.PixelHeight;
   var bytes=new byte[checked(w*h*4)];
   pixels.CopyToBuffer(bytes.AsBuffer());
   var image=new Bitmap(w,h,PixelFormat.Format32bppRgb);
   try{
    var bits=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,image.PixelFormat);
    try{Marshal.Copy(bytes,0,bits.Scan0,bytes.Length);}
    finally{image.UnlockBits(bits);}
    return image;
   }catch{image.Dispose();throw;}
  }
 }
}

// Only the preview is scaled. Copy and save use the last displayed full-size frame.
sealed class FramePreview:Form {
 readonly PictureBox view=new PictureBox{Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,BackColor=Color.FromArgb(20,23,31)};
 readonly Button pause=new Button{Text="暂停",Width=82,Height=34};
 readonly TrackBar seek=new TrackBar{Dock=DockStyle.Bottom,Maximum=10000,TickStyle=TickStyle.None,Height=30,AutoSize=false};
 readonly Label info=new Label{AutoSize=true,Margin=new Padding(12,11,0,0),Text="正在读取视频…"};
 readonly Timer tick=new Timer{Interval=66};
 MediaPlayer player;
 MediaSource media;
 Bitmap current;
 bool playing=true,reading,closing;
 int revision;
 bool seeking;
 VideoFrame target;
 int width,height;
 readonly System.Diagnostics.Stopwatch elapsed=new System.Diagnostics.Stopwatch();
 volatile bool ready;
 volatile string error;
 public FramePreview(Bitmap image){
  Text=image==null?"LumaSnap  /  视频渲染帧":"LumaSnap  /  窗口捕获";
  StartPosition=FormStartPosition.CenterScreen;MinimumSize=new Size(680,360);
  Size=new Size(940,630);KeyPreview=true;
  var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=56,Padding=new Padding(8,7,0,0),BackColor=Color.White};
  Controls.Add(view);Controls.Add(seek);Controls.Add(bar);
  if(image==null)bar.Controls.Add(pause);
  else{seek.Visible=false;DisplayFrame(new Bitmap(image),"");}
  Add(bar,"复制图片",delegate{Clipboard.SetImage(current);info.Text="已复制原尺寸图片";});
  Add(bar,"保存 PNG",delegate{
   using(var d=new SaveFileDialog{Filter="PNG 图片|*.png",FileName="LumaSnap-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".png"})
    if(d.ShowDialog(this)==DialogResult.OK)current.Save(d.FileName,ImageFormat.Png);
  });
  Add(bar,"贴图",delegate{
   var pin=new Canvas(new Bitmap(current),true){Location=Location};pin.Show();
   Close();
  });
  bar.Controls.Add(info);
  pause.Click+=delegate{SetPlaying(!playing);};
  seek.Scroll+=delegate{
   var p=player.PlaybackSession;
   if(p.CanSeek){
    revision++;seeking=true;ready=false;
    p.Position=TimeSpan.FromTicks((long)(p.NaturalDuration.Ticks*(seek.Value/10000.0)));
   }
  };
  KeyDown+=(s,e)=>{
   if(e.KeyCode==Keys.Escape)Close();
   if(e.KeyCode==Keys.Space&&player!=null){e.SuppressKeyPress=true;SetPlaying(!playing);}
  };
  tick.Tick+=UpdateFrame;
 }
 void Add(Control parent,string label,Action action){
  var button=new Button{Text=label,Width=96,Height=34};
  button.Click+=delegate{
   if(current==null)return;
   try{if(player!=null)SetPlaying(false);action();}
   catch(Exception e){MessageBox.Show(e.Message,"LumaSnap");}
  };
  parent.Controls.Add(button);
 }
 void DisplayFrame(Bitmap b,string position){
  var old=current;view.Image=current=b;
  if(old!=null)old.Dispose();
  info.Text=b.Width+" × "+b.Height+"    "+position;
 }
 void SetPlaying(bool play){
  if(!play&&current!=null){revision++;seeking=false;}
  playing=play;pause.Text=play?"暂停":"播放";
  if(play)player.Play();else player.Pause();
 }
 public void Open(StorageFile file){
  player=new MediaPlayer{IsVideoFrameServerEnabled=true,IsMuted=true,IsLoopingEnabled=true};
  player.VideoFrameAvailable+=(s,e)=>ready=true;
  player.MediaFailed+=(s,e)=>error="视频打开失败。"+e.ErrorMessage;
  media=MediaSource.CreateFromStorageFile(file);
  player.Source=media;player.Play();elapsed.Start();tick.Start();
 }
 async void UpdateFrame(object sender,EventArgs args){
  if(reading||closing)return;
  if(error!=null){tick.Stop();MessageBox.Show(this,error);Close();return;}
  if(current==null&&playing&&elapsed.Elapsed.TotalSeconds>15){error="未收到视频帧，请检查文件和解码器。";return;}
  if(!ready||(!playing&&!seeking&&current!=null))return;
  int version=revision;
  reading=true;
  try{
   var p=player.PlaybackSession;
   int w=(int)p.NaturalVideoWidth,h=(int)p.NaturalVideoHeight;
   if(w==0||h==0)return;
   ready=false;
   var time=p.Position;
   if(target==null||w!=width||h!=height){
    if(target!=null)target.Dispose();
    target=VideoFrame.CreateAsDirect3D11SurfaceBacked(Sources.Format,w,h);
    width=w;height=h;
   }
   {
    player.CopyFrameToVideoSurface(target.Direct3DSurface);
    var b=await Sources.Read(target.Direct3DSurface);
    if(closing||version!=revision){b.Dispose();return;}
    seeking=false;
    DisplayFrame(b,time.ToString(@"hh\:mm\:ss\.fff"));
    if(!seek.Capture&&p.NaturalDuration.Ticks>0)
     seek.Value=(int)Math.Min(10000,Math.Max(0,time.Ticks*10000.0/p.NaturalDuration.Ticks));
   }
  }catch(Exception e){error=e.Message;}
  finally{reading=false;if(closing&&target!=null)target.Dispose();}
 }
 protected override void Dispose(bool disposing){
  if(disposing&&!closing){
   closing=true;tick.Dispose();
   if(!reading&&target!=null)target.Dispose();
   if(player!=null)player.Dispose();
   if(media!=null)media.Dispose();
   if(current!=null)current.Dispose();
  }
  base.Dispose(disposing);
 }
}
