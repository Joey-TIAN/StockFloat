using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

class BrandIcon
{
    static byte[] Draw(int size)
    {
        using(var image=new Bitmap(size,size,PixelFormat.Format32bppArgb))
        using(var g=Graphics.FromImage(image))
        using(var path=new GraphicsPath())
        using(var fill=new LinearGradientBrush(new Point(0,0),new Point(60,60),Color.FromArgb(27,58,66),Color.FromArgb(12,22,31)))
        using(var line=new Pen(Color.FromArgb(98,230,217),6))
        using(var dot=new SolidBrush(Color.FromArgb(255,191,104)))
        using(var data=new MemoryStream())
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.ScaleTransform(size/64f,size/64f);
            path.AddArc(2,2,28,28,180,90);
            path.AddArc(34,2,28,28,270,90);
            path.AddArc(34,34,28,28,0,90);
            path.AddArc(2,34,28,28,90,90);
            path.CloseFigure();
            g.FillPath(fill,path);
            line.StartCap=line.EndCap=LineCap.Round;
            line.LineJoin=LineJoin.Round;
            g.DrawLines(line,new[]{new Point(13,42),new Point(25,26),new Point(35,38),new Point(44,26)});
            g.FillEllipse(dot,44,12,11,11);
            image.Save(data,ImageFormat.Png);
            return data.ToArray();
        }
    }
    static void Main(string[] args)
    {
        int[] sizes={16,20,24,32,48,64,128,256};
        var frames=sizes.Select(Draw).ToArray();
        using(var w=new BinaryWriter(File.Create(args[0])))
        {
            w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)frames.Length);
            int start=6+16*frames.Length;
            for(int i=0;i<sizes.Length;i++)
            {
                w.Write((byte)sizes[i]); w.Write((byte)sizes[i]); w.Write((ushort)0);
                w.Write((ushort)1); w.Write((ushort)32); w.Write(frames[i].Length);
                w.Write(start); start+=frames[i].Length;
            }
            foreach(var frame in frames) w.Write(frame);
        }
    }
}
