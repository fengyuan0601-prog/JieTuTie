using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.ScrollCapture;
namespace JieTuTie.Tests;
internal static partial class Program
{
    static partial void RunScrollPreviewTests()
    {
        Test("scroll preview stays bounded without allocating the full composite cache",()=>{var stitch=new ScrollStitcher(Solid(600,2400,Colors.Blue));var cache=typeof(ScrollStitcher).GetField("_composite",BindingFlags.NonPublic|BindingFlags.Instance)!;True(cache.GetValue(stitch)==null);var preview=stitch.CreatePreview(200,300);True(preview.PixelWidth<=200&&preview.PixelHeight==300&&preview.IsFrozen);True(cache.GetValue(stitch)==null);Equal(Colors.Blue,Pixel(preview,preview.PixelWidth/2,150));Equal(2400,stitch.Height);});
        Test("scroll full and recent previews select the correct confirmed rows",()=>{var all=Noise(64,400);var stitch=new ScrollStitcher(Slice(all,64,0,200));Equal(AppendResult.Appended,stitch.TryAppend(Slice(all,64,60,200)));True(Pixels(stitch.CreatePreview(64,400)).SequenceEqual(all.Take(64*260*4)));True(Pixels(stitch.CreatePreview(64,200,200)).SequenceEqual(all.Skip(64*60*4).Take(64*200*4)));Equal(260,stitch.Composite.PixelHeight);});
        Test("scroll preview at segment boundaries never repeats or drops confirmed rows",()=>{var all=Noise(16,220);var stitch=new ScrollStitcher(Slice(all,16,0,64));for(int start=1;start<=12;start++)Equal(AppendResult.Appended,stitch.TryAppend(Slice(all,16,start,64)));True(Pixels(stitch.CreatePreview(16,100)).SequenceEqual(all.Take(16*76*4)));True(Pixels(stitch.CreatePreview(16,9,9)).SequenceEqual(all.Skip(16*67*4).Take(16*9*4)));});
        Test("scroll preview cancellation leaves output and cache intact",()=>{var stitch=new ScrollStitcher(Solid(64,200,Colors.Red));var composite=stitch.Composite;using var cancel=new CancellationTokenSource();cancel.Cancel();Throws<OperationCanceledException>(()=>stitch.CreatePreview(cancellationToken:cancel.Token));True(ReferenceEquals(composite,stitch.Composite));Equal(200,stitch.Height);});
        Test("scroll preview rejects unbounded dimensions and invalid recent range",()=>{var stitch=new ScrollStitcher(Solid(16,64,Colors.White));Throws<ArgumentOutOfRangeException>(()=>stitch.CreatePreview(0,20));Throws<ArgumentOutOfRangeException>(()=>stitch.CreatePreview(1025,20));Throws<ArgumentOutOfRangeException>(()=>stitch.CreatePreview(recentRows:-1));});
        Test("scroll preview excludes hidden RGB when interpolating transparency",()=>{var data=new byte[16*64*4];for(int y=0;y<64;y++)for(int x=0;x<16;x++){int i=(y*16+x)*4;if(x<8){data[i]=255;data[i+3]=0;}else{data[i+2]=255;data[i+3]=255;}}var source=BitmapSource.Create(16,64,96,96,PixelFormats.Bgra32,null,data,64);source.Freeze();var preview=new ScrollStitcher(source).CreatePreview(1,4);var sample=new byte[4];preview.CopyPixels(new System.Windows.Int32Rect(0,0,1,1),sample,4,0);Equal((byte)0,sample[0]);Equal((byte)128,sample[2]);Equal((byte)128,sample[3]);});
        Test("scroll rejected append retains the same preview pixels and full output",()=>{var all=Noise(64,400);var stitch=new ScrollStitcher(Slice(all,64,0,200),maxHeight:220);var before=Pixels(stitch.CreatePreview(32,100));Equal(AppendResult.Limit,stitch.TryAppend(Slice(all,64,60,200)));True(before.SequenceEqual(Pixels(stitch.CreatePreview(32,100))));True(Pixels(stitch.Composite).SequenceEqual(all.Take(64*200*4)));});
    }
}
