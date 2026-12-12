using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
class IconBuilder {
    static GraphicsPath Round(float x,float r) {
        var p=new GraphicsPath();float d=2*r,e=256-x-d;
        p.AddArc(x,x,d,d,180,90);p.AddArc(e,x,d,d,270,90);p.AddArc(e,e,d,d,0,90);p.AddArc(x,e,d,d,90,90);p.CloseFigure();return p;
    }
    static byte[] Draw(int size) {
        using(var b=new Bitmap(size*4,size*4,PixelFormat.Format32bppArgb))
        using(var g=Graphics.FromImage(b)) {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.ScaleTransform(size/64f,size/64f);
            g.FillPath(Brushes.Black,Round(3,55));
            g.DrawPath(new Pen(Color.White,size<=24?12:8),Round(11,47));
            var star=new GraphicsPath();
            star.AddBezier(124,36,125,30,131,30,132,36);
            star.AddBezier(132,36,140,68,146,73,179,81);
            star.AddBezier(179,81,185,82,185,88,179,89);
            star.AddBezier(179,89,146,97,140,102,132,134);
            star.AddBezier(132,134,131,140,125,140,124,134);
            star.AddBezier(124,134,116,102,110,97,77,89);
            star.AddBezier(77,89,71,88,71,82,77,81);
            star.AddBezier(77,81,110,73,116,68,124,36);
            star.CloseFigure();g.FillPath(Brushes.White,star);
            var m=new[]{new Point(48,213),new Point(48,149),new Point(68,149),new Point(85,184),new Point(102,149),new Point(122,149),new Point(122,213),new Point(106,213),new Point(106,175),new Point(91,206),new Point(79,206),new Point(64,175),new Point(64,213)};
            g.FillPolygon(Brushes.White,m);
            var d=new GraphicsPath(FillMode.Alternate);d.AddLine(136,149,168,149);d.AddBezier(168,149,217,149,217,213,168,213);
            d.AddLine(168,213,136,213);d.CloseFigure();d.AddLine(153,163,166,163);d.AddBezier(166,163,194,163,194,199,166,199);d.AddLine(166,199,153,199);d.CloseFigure();
            g.FillPath(Brushes.White,d);
            using(var down=new Bitmap(size,size,PixelFormat.Format32bppArgb))
            using(var ctx=Graphics.FromImage(down))
            using(var stream=new MemoryStream()) {
                ctx.InterpolationMode=InterpolationMode.HighQualityBicubic;ctx.PixelOffsetMode=PixelOffsetMode.HighQuality;ctx.DrawImage(b,0,0,size,size);
                down.Save(stream,ImageFormat.Png);return stream.ToArray();
            }
        }
    }
    static void Main() {
        int[] sizes={16,20,24,32,40,48,64,96,128,256};var imgs=Array.ConvertAll(sizes,Draw);
        File.WriteAllBytes("build/icon.png",imgs[imgs.Length-1]);
        using(var w=new BinaryWriter(File.Create("build/StarMD.ico"))) {
            w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)sizes.Length);
            int offset=6+16*sizes.Length;
            for(int i=0;i<sizes.Length;i++) {
                w.Write((byte)sizes[i]);w.Write((byte)sizes[i]);w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)32);
                w.Write(imgs[i].Length);w.Write(offset);offset+=imgs[i].Length;
            }
            foreach(var data in imgs)w.Write(data);
        }
    }
}
