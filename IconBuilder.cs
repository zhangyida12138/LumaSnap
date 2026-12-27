using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

class IconBuilder {
 static byte[] Render(int n){
  using(var image=new Bitmap(n,n))
  using(var g=Graphics.FromImage(image))
  using(var shape=new GraphicsPath())
  using(var fill=new LinearGradientBrush(new Rectangle(0,0,n,n),Color.FromArgb(122,102,255),Color.FromArgb(64,58,216),58f))
  using(var dot=new SolidBrush(Color.FromArgb(110,255,213)))
  using(var line=new Pen(Color.White,n*0.142f))
  using(var output=new MemoryStream()){
   g.SmoothingMode=SmoothingMode.AntiAlias;
   g.PixelOffsetMode=PixelOffsetMode.Half;
   float margin=n*.03125f,diameter=n*.45f,end=n-margin-diameter;
   shape.AddArc(margin,margin,diameter,diameter,180,90);
   shape.AddArc(end,margin,diameter,diameter,270,90);
   shape.AddArc(end,end,diameter,diameter,0,90);
   shape.AddArc(margin,end,diameter,diameter,90,90);
   shape.CloseFigure();
   g.FillPath(fill,shape);
   line.StartCap=line.EndCap=LineCap.Round;
   line.LineJoin=LineJoin.Round;
   g.DrawLines(line,new[]{new PointF(n*.305f,n*.273f),new PointF(n*.305f,n*.704f),new PointF(n*.73f,n*.704f)});
   g.FillEllipse(dot,n*.53f,n*.198f,n*.278f,n*.278f);
   if(n==256)image.Save("icon-preview.png",ImageFormat.Png);
   if(n>32)image.Save(output,ImageFormat.Png);
   else{
    var w=new BinaryWriter(output);
    w.Write(40);w.Write(n);w.Write(n*2);w.Write((ushort)1);w.Write((ushort)32);
    w.Write(0);w.Write(n*n*4);w.Write(new byte[16]);
    for(int y=n-1;y>=0;y--)for(int x=0;x<n;x++)w.Write(image.GetPixel(x,y).ToArgb());
    w.Write(new byte[4*n]);
   }
   return output.ToArray();
  }
 }
 static void Main(){
  int[] sizes={16,20,24,32,40,48,64,96,128,256};
  using(var w=new BinaryWriter(File.Create("LumaSnap.ico"))){
   w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)sizes.Length);
   int pos=6+16*sizes.Length;
   foreach(var n in sizes){
    var data=Render(n);
    w.Write((byte)n);w.Write((byte)n);w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)32);
    w.Write(data.Length);w.Write(pos);
    long next=w.BaseStream.Position;
    w.BaseStream.Position=pos;w.Write(data);pos+=data.Length;
    w.BaseStream.Position=next;
   }
  }
 }
}
