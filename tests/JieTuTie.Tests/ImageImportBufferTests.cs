// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Imaging;

namespace JieTuTie.Tests;
internal static partial class Program
{
    static void RunImageImportBufferTests()
    {
        foreach(bool alpha in new[]{false,true})
        {
            bool current=alpha;
            Test("image import retains frozen .37 pixels with bounded temporary managed allocation: "+(alpha?"alpha":"opaque"),()=>
            {
                int w=2000,h=1000;var data=new byte[w*h*4];for(int i=0;i<data.Length;i+=4){data[i]=(byte)(i/4%251);data[i+1]=(byte)(i/12%241);data[i+2]=(byte)(i/28%239);data[i+3]=current?(byte)(i/4%256):(byte)255;}
                var source=BitmapSource.Create(w,h,144,144,PixelFormats.Bgra32,null,data,w*4);source.Freeze();string path=Path.Combine(_scratch,current?"buffer-alpha.png":"buffer-opaque.png");ImageIO.Save(source,path);_=ImageIO.Import(path);
                long start=GC.GetAllocatedBytesForCurrentThread();var image=ImageIO.Import(path);long allocated=GC.GetAllocatedBytesForCurrentThread()-start;
                // A generous resource guard: the old .37 full pixel array alone needs 8 MB.
                True(allocated<1_000_000);True(image.IsFrozen);Equal(PixelFormats.Bgra32,image.Format);Equal(96.0,image.DpiX);Equal(96.0,image.DpiY);
                string expected=current?"d5825118fef5d5b2d0e075c2dc50367518967f859d039dfee7d241ccff07c112":"1958ce59d7f1abdada572539e5406c447c31a49c93965a6a43c79abe8b1b3df3";
                Equal(expected,Convert.ToHexString(SHA256.HashData(Pixels(image))).ToLowerInvariant());
            });
        }
        Test("indexed PNG import retains the frozen .37 Bgra32 pixel reference",()=>
        {
            var indexed=BitmapSource.Create(31,19,300,150,PixelFormats.Indexed8,BitmapPalettes.Gray256,Enumerable.Range(0,32*19).Select(i=>(byte)(i*17)).ToArray(),32);string path=Path.Combine(_scratch,"buffer-indexed.png");var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(indexed));using(var file=File.Create(path))encoder.Save(file);var image=ImageIO.Import(path);Equal("41c58bea052b89a06f1dbd013637688beda9088d321c8b1e0e0f50a48f95678e",Convert.ToHexString(SHA256.HashData(Pixels(image))).ToLowerInvariant());
        });
        Test("imported pixels stay independent after the original file is exclusively opened and overwritten",()=>
        {
            string path=Path.Combine(_scratch,"buffer-independent.png");ImageIO.Save(Solid(16,16,Colors.Red),path);var image=ImageIO.Import(path);using(var held=new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){}ImageIO.Save(Solid(16,16,Colors.Blue),path);Equal(Colors.Red,Pixel(image,8,8));Equal(Colors.Blue,Pixel(ImageIO.Import(path),8,8));
        });
        Test("frozen imported pixels can be read from an independent worker thread",()=>
        {
            string path=Path.Combine(_scratch,"buffer-worker.png");ImageIO.Save(Solid(48,32,Colors.Orange),path);var image=ImageIO.Import(path);byte[] expected=Pixels(image),actual=Task.Run(()=>Pixels(image)).GetAwaiter().GetResult();True(expected.SequenceEqual(actual));
        });
        Test("native import buffer supports a narrow 60000-pixel image without cropping its last row",()=>
        {
            string path=Path.Combine(_scratch,"buffer-tall.png");ImageIO.Save(Solid(16,60000,Colors.Teal),path);var image=ImageIO.Import(path);Equal(16,image.PixelWidth);Equal(60000,image.PixelHeight);Equal(Colors.Teal,Pixel(image,15,59999));True(image.IsFrozen);
        });
        Test("failed image decoding closes its file and does not replace the malformed input",()=>
        {
            string path=Path.Combine(_scratch,"buffer-bad.png");byte[] invalid={137,80,78,71,13,10,26,10,0,0,0,0};File.WriteAllBytes(path,invalid);Throws<Exception>(()=>ImageIO.Import(path));using(var held=new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None))Equal((long)invalid.Length,held.Length);True(invalid.SequenceEqual(File.ReadAllBytes(path)));
        });
    }
}
