using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

class IconMaker
{
    [STAThread] static void Main(string[] args)
    {
        int[] sizes = {16,24,32,48,64,128,256};
        using (var w = new BinaryWriter(File.Create(args[0])))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
            int offset = 6 + sizes.Length * 16;
            var images = new System.Collections.Generic.List<byte[]>();
            foreach (int size in sizes)
            {
                var v = new DrawingVisual();
                using (var ctx = v.RenderOpen())
                {
                    ctx.PushTransform(new ScaleTransform(size/32.0,size/32.0));
                    ctx.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(98,139,255), Color.FromRgb(47,72,212),65), null, new Rect(0,0,32,32),9,9);
                    ctx.DrawRoundedRectangle(Brushes.White,null,new Rect(6,6,8,8),2,2);
                    ctx.DrawRoundedRectangle(Brushes.White,null,new Rect(6,18,8,8),2,2);
                    ctx.DrawRoundedRectangle(Brushes.White,null,new Rect(18,18,8,8),2,2);
                    ctx.PushTransform(new RotateTransform(18,22,10));
                    ctx.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(112,249,211)),null,new Rect(18,6,8,8),2,2);
                }
                var bmp = new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);
                bmp.Render(v);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bmp));
                var data=new MemoryStream();
                enc.Save(data);
                byte[] bytes=data.ToArray();
                images.Add(bytes);
                w.Write((byte)size); w.Write((byte)size); w.Write((short)0);
                w.Write((short)1); w.Write((short)32);
                w.Write(bytes.Length); w.Write(offset); offset+=bytes.Length;
            }
            foreach (var bytes in images) w.Write(bytes);
        }
    }
}
