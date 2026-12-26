using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Keep drawing commands independent of the limited bitmap undo history.
partial class Canvas {
 public static VideoOverlay TestOverlay(){
  using(var c=new Canvas(new Bitmap(680,420),false)){
   c.area=new Rectangle(20,20,641,361);
   c.work=new Bitmap(641,361);
   using(var g=Graphics.FromImage(c.work))g.Clear(Color.Black);
   Action<int,int,int,int,int> drag=(tool,x,y,x2,y2)=>{
    c.ActionAt(tool);
    c.OnMouseDown(new System.Windows.Forms.MouseEventArgs(System.Windows.Forms.MouseButtons.Left,1,x+20,y+20,0));
    c.OnMouseUp(new System.Windows.Forms.MouseEventArgs(System.Windows.Forms.MouseButtons.Left,1,x2+20,y2+20,0));
   };
   drag(13,50,60,150,150);
   drag(3,126,90,280,90);
   drag(14,320,100,480,100);
   drag(1,50,180,220,280);
   drag(0,300,240,440,240);
   c.ActionAt(2);
   c.OnMouseDown(new System.Windows.Forms.MouseEventArgs(System.Windows.Forms.MouseButtons.Left,1,100,230,0));
   c.input.Text="Video";c.Commit();
   drag(13,500,60,600,150);
   c.ActionAt(6);
   var overlay=c.BuildOverlay();
   foreach(byte value in new byte[]{100,240}){
    var frame=new byte[640*360*4];
    for(int i=0;i<frame.Length;i++)frame[i]=value;
    frame[(90*640+224)*4]=0;
    overlay.Apply(frame);
    Tests.Assert(frame[(90*640+224)*4]==value&&frame[(90*640+100)*4]==0&&frame[(90*640+530)*4]==value,"live mosaic + mask + undo "+value);
   }
   return overlay;
  }
 }
 readonly List<Edit> edits=new List<Edit>();
 Edit current {get{return edits[edits.Count-1];}}
 sealed class Edit {
  public int Tool;
  public Color Ink;
  public Point Start,End;
  public string Text;
  public List<Point> Stroke;
  public HashSet<Point> Cells;
  public void Render(Graphics g){
   if(Tool==0){
    using(var pen=new Pen(Ink,4){StartCap=LineCap.Round,EndCap=LineCap.Round}){
     g.SmoothingMode=SmoothingMode.AntiAlias;
     for(int i=1;i<Stroke.Count;i++)g.DrawLine(pen,Stroke[i-1],Stroke[i]);
    }
   }else if(Tool==2){
    using(var font=new Font("Microsoft YaHei UI",20,GraphicsUnit.Pixel))
    using(var brush=new SolidBrush(Ink))g.DrawString(Text,font,brush,Start);
   }else DrawMark(g,Start,End,Tool,Ink);
  }
 }
 VideoOverlay BuildOverlay(){
  if(edits.Count==0)return null;
  var cells=new HashSet<Point>();
  var masks=new List<Rectangle>();
  using(var layer=new Bitmap(work.Width&~1,work.Height&~1,PixelFormat.Format32bppPArgb)){
   using(var g=Graphics.FromImage(layer)){
    foreach(var edit in edits){
     var state=g.Save();
     if(edit.Tool==3){
      g.CompositingMode=CompositingMode.SourceCopy;
      foreach(var point in edit.Cells){
       cells.Add(point);
       g.FillRectangle(Brushes.Transparent,point.X,point.Y,12,12);
      }
     }else if(edit.Tool==13){
      var rect=Rectangle.Intersect(BoundsOf(edit.Start,edit.End),new Rectangle(Point.Empty,layer.Size));
      if(rect.Width>0&&rect.Height>0)masks.Add(rect);
     }else edit.Render(g);
     g.Restore(state);
    }
    foreach(var rect in masks)g.FillRectangle(Brushes.Black,rect);
   }
   return new VideoOverlay(layer,cells,masks);
  }
 }
}

// Compile once to nontransparent spans. Never send the unmasked sample to the encoder.
sealed class VideoOverlay {
 readonly int width;
 readonly byte[] pixels;
 readonly List<Rectangle> masks;
 readonly List<Rectangle> tiles=new List<Rectangle>();
 readonly List<Point> runs=new List<Point>();
 public VideoOverlay(Bitmap layer,IEnumerable<Point> cells,List<Rectangle> masks){
  width=layer.Width;this.masks=masks;
  var bounds=new Rectangle(Point.Empty,layer.Size);
  foreach(var p in cells){
   var tile=Rectangle.Intersect(bounds,new Rectangle(p.X,p.Y,12,12));
   if(tile.Width>0&&tile.Height>0)tiles.Add(tile);
  }
  pixels=new byte[width*layer.Height*4];
  var bits=layer.LockBits(bounds,ImageLockMode.ReadOnly,layer.PixelFormat);
  try{Marshal.Copy(bits.Scan0,pixels,0,pixels.Length);}finally{layer.UnlockBits(bits);}
  for(int i=0;i<pixels.Length;){
   if(pixels[i+3]==0){i+=4;continue;}
   int start=i;
   bool opaque=pixels[i+3]==255;
   while(i<pixels.Length&&pixels[i+3]!=0&&(pixels[i+3]==255)==opaque)i+=4;
   runs.Add(new Point(start,i));
  }
 }
 public void Apply(byte[] data){
  if(data.Length!=pixels.Length)throw new InvalidOperationException("录屏与标注尺寸不匹配");
  // A mosaic tile straddling a black mask must never sample a hidden pixel.
  if(tiles.Count>0)foreach(var r in masks)
   for(int y=r.Top;y<r.Bottom;y++)Array.Clear(data,(y*width+r.X)*4,r.Width*4);
  foreach(var t in tiles){
   int src=(t.Top*width+t.Left)*4;
   byte b=data[src],g=data[src+1],r=data[src+2];
   for(int y=t.Top;y<t.Bottom;y++){
    int offset=(y*width+t.Left)*4;
    for(int x=0;x<t.Width;x++,offset+=4){
     data[offset]=b;data[offset+1]=g;data[offset+2]=r;data[offset+3]=255;
    }
   }
  }
  foreach(var run in runs){
   if(pixels[run.X+3]==255){
    Buffer.BlockCopy(pixels,run.X,data,run.X,run.Y-run.X);
    continue;
   }
   for(int i=run.X;i<run.Y;i+=4){
    int inverse=255-pixels[i+3];
    for(int c=i;c<i+3;c++)data[c]=(byte)(pixels[c]+(data[c]*inverse+127)/255);
    data[i+3]=255;
   }
  }
 }
}
