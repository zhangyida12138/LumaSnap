using System;
using System.Diagnostics;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;

// The media pipeline pulls frames. No unbounded queue of desktop images.
internal sealed class Recording {
 readonly Rectangle region;
 readonly int fps;
 readonly ConcurrentBag<byte[]> pool=new ConcurrentBag<byte[]>();
 readonly Stopwatch clock=new Stopwatch();
 volatile bool stopped;
 Exception failure;
 long next;
 public int Frames {get; private set;}
 public void Stop(){stopped=true;}
 readonly VideoOverlay overlay;
 public Recording(Rectangle rect,int rate,VideoOverlay overlay=null){
  this.overlay=overlay;
  rect.Width&=~1;rect.Height&=~1;
  if(rect.Width<64||rect.Height<64||rect.Width>3840||rect.Height>2160)
   throw new ArgumentException("录制范围需在 64 × 64 至 3840 × 2160 之间");
  region=rect;fps=rate;
 }
 public async Task Encode(string path,Action<Graphics,int> draw){
  uint w=(uint)region.Width,h=(uint)region.Height;
  var raw=VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8,w,h);
  // MF_MT_DEFAULT_STRIDE: the captured BGRA rows are top-down.
  raw.Properties[new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6")]=w*4;
  raw.FrameRate.Numerator=(uint)fps;raw.FrameRate.Denominator=1;
  var source=new MediaStreamSource(new VideoStreamDescriptor(raw)){BufferTime=TimeSpan.Zero,CanSeek=false};
  source.Starting+=(s,e)=>e.Request.SetActualStartPosition(TimeSpan.Zero);
  var profile=MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p);
  profile.Audio=null;profile.Video.Width=w;profile.Video.Height=h;
  profile.Video.FrameRate.Numerator=(uint)fps;profile.Video.FrameRate.Denominator=1;
  profile.Video.Bitrate=(uint)Math.Min(22000000,Math.Max(800000,(long)w*h*fps/6));
  var encoder=new MediaTranscoder{HardwareAccelerationEnabled=true};
  using(var frame=new Bitmap((int)w,(int)h,PixelFormat.Format32bppArgb))
  using(var graphics=Graphics.FromImage(frame))
  using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.Read))
  using(var output=stream.AsRandomAccessStream()){
   source.SampleRequested+=(s,e)=>{
    try{
     if(stopped)return;
     if(!clock.IsRunning)clock.Start();
     long wait=next-clock.Elapsed.Ticks;
     if(wait>0)Thread.Sleep(TimeSpan.FromTicks(wait));
     if(stopped)return;
     long time=clock.Elapsed.Ticks;
     next=Math.Max(next+10000000/fps,time+5000000/fps);
     draw(graphics,Frames);
     byte[] data;
     if(!pool.TryTake(out data))data=new byte[w*h*4];
     var bits=frame.LockBits(new Rectangle(Point.Empty,frame.Size),ImageLockMode.ReadOnly,frame.PixelFormat);
     try{Marshal.Copy(bits.Scan0,data,0,data.Length);}finally{frame.UnlockBits(bits);}
     if(overlay!=null)overlay.Apply(data);
     var sample=MediaStreamSample.CreateFromBuffer(data.AsBuffer(),TimeSpan.FromTicks(time));
     sample.Duration=TimeSpan.FromSeconds(1.0/fps);
     sample.Processed+=(sampleSender,args)=>pool.Add(data);
     e.Request.Sample=sample;Frames++;
    }catch(Exception err){failure=err;Stop();}
   };
   var task=await encoder.PrepareMediaStreamSourceTranscodeAsync(source,output,profile);
   if(!task.CanTranscode)throw new Exception("系统无法编码 H.264，请缩小选区或检查媒体组件。"+task.FailureReason);
   await task.TranscodeAsync();
   if(failure!=null)throw failure;
   if(Frames==0)throw new Exception("未录制到画面");
  }
 }
 [StructLayout(LayoutKind.Sequential)]
 struct CursorInfo {public int size,flags;public IntPtr handle;public Point position;}
 [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorInfo info);
 [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc,int x,int y,IntPtr icon,int w,int h,int step,IntPtr brush,int flags);
 void Capture(Graphics g,int index){
  g.CopyFromScreen(region.Location,Point.Empty,region.Size);
  var pointer=new CursorInfo{size=Marshal.SizeOf(typeof(CursorInfo))};
  if(GetCursorInfo(ref pointer)&&pointer.flags==1&&region.Contains(pointer.position)){
   using(var cursor=new System.Windows.Forms.Cursor(pointer.handle)){
    var hot=cursor.HotSpot;
    var dc=g.GetHdc();
    try{DrawIconEx(dc,pointer.position.X-region.X-hot.X,pointer.position.Y-region.Y-hot.Y,pointer.handle,0,0,0,IntPtr.Zero,3);}
    finally{g.ReleaseHdc(dc);}
   }
  }
 }
 public Task Run(string path){
  return Encode(path,Capture);
 }
 public static void CheckCapture(){
  using(var panel=new System.Windows.Forms.Form{TopMost=true,ShowInTaskbar=false,BackColor=Color.MediumBlue,ClientSize=new Size(360,220),FormBorderStyle=System.Windows.Forms.FormBorderStyle.None,StartPosition=System.Windows.Forms.FormStartPosition.CenterScreen})
  using(var frame=new Bitmap(320,180))
  using(var g=Graphics.FromImage(frame)){
   panel.Show();panel.Refresh();
   var region=new Rectangle(panel.PointToScreen(new Point(20,20)),frame.Size);
   var rec=new Recording(region,15);
   bool matched=false;
   for(int n=0;n<10&&!matched;n++){
    System.Windows.Forms.Application.DoEvents();Thread.Sleep(65);
    rec.Capture(g,0);
    matched=frame.GetPixel(20,20).B>160&&frame.GetPixel(20,20).R<30&&frame.GetPixel(280,150).B>160;
   }
   Tests.Assert(matched,"live capture of test panel");
   RecordingBar.CheckStop(region,delegate{
    rec.Capture(g,1);
    int clear=0;
    for(int x=115;x<205;x++)if(frame.GetPixel(x,30).B>160&&frame.GetPixel(x,30).R<30)clear++;
    Tests.Assert(clear>=80,"control bar absent from capture");
   });
  }
 }
 public static async Task Test(VideoOverlay overlay){
  await Benchmark(641,361,30,overlay);
  await Benchmark(1920,1080,60,null);
 }
 static async Task Benchmark(int width,int height,int count,VideoOverlay overlay){
  var rec=new Recording(new Rectangle(0,0,width,height),15,overlay);
  var process=Process.GetCurrentProcess();
  var initial=process.TotalProcessorTime;
  var elapsed=Stopwatch.StartNew();
  var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".mp4");
  try{
   await rec.Encode(path,(g,i)=>{
    g.Clear(i<count/2?Color.White:Color.LightGreen);
    g.FillRectangle(Brushes.Blue,10+i*10,20,64,64);
    g.FillRectangle(Brushes.Black,222,88,5,6);
    if(i==count-1)rec.Stop();
   });
   var file=await StorageFile.GetFileFromPathAsync(path);
   var info=await file.Properties.GetVideoPropertiesAsync();
   if(overlay!=null){
    RecordingFile.Check(path);
    await CheckOutput(file);
   }
   Tests.Assert(info.Width==(width&~1)&&info.Height==(height&~1)&&info.Duration.TotalSeconds>count/15.0-0.3&&rec.Frames==count,
    "H264 "+info.Width+"x"+info.Height+" "+info.Duration+" CPU ms "+(process.TotalProcessorTime-initial).TotalMilliseconds+" wall ms "+elapsed.ElapsedMilliseconds);
  }finally{if(File.Exists(path))File.Delete(path);}
 }
 static async Task CheckOutput(StorageFile file){
  var movie=new Windows.Media.Editing.MediaComposition();
  movie.Clips.Add(await Windows.Media.Editing.MediaClip.CreateFromFileAsync(file));
  try{
   foreach(int ms in new[]{0,1000,1850}){
    using(var still=await movie.GetThumbnailAsync(TimeSpan.FromMilliseconds(ms),640,360,Windows.Media.Editing.VideoFramePrecision.NearestFrame))
    using(var stream=still.AsStreamForRead())
    using(var b=new Bitmap(stream)){
     var mask=b.GetPixel(90,110);var arrow=b.GetPixel(400,100);
     int letters=0;
     for(int y=209;y<245;y++)for(int x=80;x<170;x++){
      var pixel=b.GetPixel(x,y);if(pixel.R>pixel.G+50)letters++;
     }
     Tests.Assert(letters>30&&b.GetPixel(50,200).G<140&&b.GetPixel(350,240).G<140,
      "decoded text, box and pen "+ms+"ms");
     var mosaic=b.GetPixel(224,90);var live=b.GetPixel(530,100);
     Tests.Assert(mask.R<25&&mask.G<25&&mask.B<25&&arrow.R>160&&arrow.G<140&&
      mosaic.G>170&&live.G>170&&(ms==1000||(ms==0?live.R>215:live.R<185)),"decoded mask, mosaic and arrow "+ms+"ms");
    }
   }
  }finally{movie.Clips.Clear();}
 }
}
