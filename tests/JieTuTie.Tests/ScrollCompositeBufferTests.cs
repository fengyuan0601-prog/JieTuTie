// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.ScrollCapture;

namespace JieTuTie.Tests;
internal static partial class Program
{
    private static void RunScrollCompositeBufferTests()
    {
        var cases=new[]{
            (Name:"odd-bgra",Width:37,FrameHeight:128,Shifts:new[]{31,18,37},Alpha:false,Format:PixelFormats.Bgra32,Hash:"2baae0c853c943d004322159d12c719f66e0f9a5902d476b0a08e123292600d6"),
            (Name:"odd-alpha",Width:35,FrameHeight:160,Shifts:new[]{47,53,19},Alpha:true,Format:PixelFormats.Bgra32,Hash:"aea895f0b5cbe2116f25ff20a13c7613aa65a0dd4141e17c1a15f8e2963c4720"),
            (Name:"odd-rgb24",Width:31,FrameHeight:96,Shifts:new[]{23,17,19},Alpha:false,Format:PixelFormats.Bgr24,Hash:"1f0503ccfd35245b627940ac57ede7cfbb99a30a064a78af20783ec64f40e702"),
            (Name:"odd-bgr32",Width:33,FrameHeight:128,Shifts:new[]{28,34,22},Alpha:false,Format:PixelFormats.Bgr32,Hash:"0f6d1807409f33be5dacb72815c52ad0759167370684bfde1d32a575ba758fcf")};
        foreach(var item in cases)Test("composite "+item.Name+" preserves pinned segmented pixels, alpha and frozen output",()=>
        {
            int height=item.FrameHeight+item.Shifts.Sum();var canvas=CompositeRows(item.Width,height,item.Alpha);var stitcher=new ScrollStitcher(CompositeFrame(canvas,item.Width,0,item.FrameHeight,item.Format));int top=0;
            foreach(int shift in item.Shifts){top+=shift;Equal(AppendResult.Appended,stitcher.TryAppend(CompositeFrame(canvas,item.Width,top,item.FrameHeight,item.Format)));}
            var image=stitcher.Composite;Equal(item.Hash,CompositeHash(Pixels(image)));Equal(item.Width,image.PixelWidth);Equal(height,image.PixelHeight);Equal(PixelFormats.Bgra32,image.Format);Equal(96.0,image.DpiX);Equal(96.0,image.DpiY);True(image.IsFrozen);True(ReferenceEquals(image,stitcher.Composite));
        });
        Test("composite cache keeps old snapshots and survives mismatch, cancellation and limit",()=>
        {
            var canvas=CompositeRows(37,320,true);var stitcher=new ScrollStitcher(CompositeFrame(canvas,37,0,128,PixelFormats.Bgra32),maxHeight:160);var original=stitcher.Composite;var originalPixels=Pixels(original);
            Equal(AppendResult.Appended,stitcher.TryAppend(CompositeFrame(canvas,37,31,128,PixelFormats.Bgra32)));var accepted=stitcher.Composite;True(!ReferenceEquals(original,accepted));True(originalPixels.SequenceEqual(Pixels(original)));True(Pixels(accepted).SequenceEqual(canvas.Take(37*159*4)));
            var changed=Pixels(CompositeFrame(canvas,37,31,128,PixelFormats.Bgra32));changed[0]^=63;var mismatch=BitmapSource.Create(37,128,96,96,PixelFormats.Bgra32,null,changed,37*4);mismatch.Freeze();Equal(AppendResult.NoMatch,stitcher.TryAppend(mismatch));True(ReferenceEquals(accepted,stitcher.Composite));
            using var cancellation=new CancellationTokenSource();cancellation.Cancel();Throws<OperationCanceledException>(()=>stitcher.TryAppend(CompositeFrame(canvas,37,62,128,PixelFormats.Bgra32),cancellation.Token));True(ReferenceEquals(accepted,stitcher.Composite));
            Equal(AppendResult.Limit,stitcher.TryAppend(CompositeFrame(canvas,37,62,128,PixelFormats.Bgra32)));True(ReferenceEquals(accepted,stitcher.Composite));True(Pixels(accepted).SequenceEqual(canvas.Take(37*159*4)));
        });
        Test("composite owns immutable pixels after mutable first-frame input changes",()=>
        {
            var canvas=CompositeRows(37,128,true);var source=new WriteableBitmap(CompositeFrame(canvas,37,0,128,PixelFormats.Bgra32));var stitcher=new ScrollStitcher(source);source.WritePixels(new Int32Rect(0,0,37,128),new byte[canvas.Length],37*4,0);var image=stitcher.Composite;True(Pixels(image).SequenceEqual(canvas));True(image.IsFrozen);True(Task.Run(()=>Pixels(image).SequenceEqual(canvas)).GetAwaiter().GetResult());
        });
        Test("concurrent first composite materialization returns one frozen shared snapshot",()=>
        {
            var canvas=CompositeRows(35,180,true);var stitcher=new ScrollStitcher(CompositeFrame(canvas,35,0,180,PixelFormats.Bgra32));var tasks=Enumerable.Range(0,4).Select(_=>Task.Run(()=>stitcher.Composite)).ToArray();Task.WaitAll(tasks);var image=tasks[0].Result;True(tasks.All(task=>ReferenceEquals(image,task.Result)&&task.Result.IsFrozen));True(Pixels(image).SequenceEqual(canvas));True(Application.Current==null);
        });
    }
    private static byte[] CompositeRows(int width,int height,bool alpha)
    {
        var data=new byte[checked(width*height*4)];for(int y=0;y<height;y++)for(int x=0;x<width;x++){uint value=unchecked((uint)(x+41)*747796405u+(uint)(y+73)*2891336453u);value^=value>>16;value*=2246822519u;value^=value>>13;int i=(y*width+x)*4;data[i]=(byte)value;data[i+1]=(byte)(value>>8);data[i+2]=(byte)(value>>16);data[i+3]=alpha?(byte)(value>>24):(byte)255;}return data;
    }
    private static BitmapSource CompositeFrame(byte[] canvas,int width,int top,int height,PixelFormat format)
    {
        int channels=format==PixelFormats.Bgr24?3:4;var data=new byte[width*height*channels];for(int y=0;y<height;y++)for(int x=0;x<width;x++){int source=((y+top)*width+x)*4,target=(y*width+x)*channels;for(int channel=0;channel<channels;channel++)data[target+channel]=canvas[source+channel];}var image=BitmapSource.Create(width,height,96,96,format,null,data,width*channels);image.Freeze();return image;
    }
    private static string CompositeHash(byte[] data)=>Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
}
