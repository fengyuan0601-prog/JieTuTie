// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.ScrollCapture;

namespace JieTuTie.Tests;
internal static partial class Program
{
    static partial void RunScrollTests()
    {
        Test("scroll checks the very last overlapping channel and can retry without losing a row", () =>
        {
            const int w = 97, h = 173, shift = 38;
            var page = Noise(w, h + shift);
            var stitch = new ScrollStitcher(Slice(page, w, 0, h));
            var previous = stitch.Composite;
            for (int channel = 0; channel < 4; channel++)
            {
                var altered = (byte[])page.Clone();
                altered[w * h * 4 - 4 + channel] ^= 1;
                Equal(AppendResult.NoMatch, stitch.TryAppend(Slice(altered, w, shift, h)));
                True(ReferenceEquals(previous, stitch.Composite));
                Equal(0, stitch.LastOffset);
                Equal(0d, stitch.LastConfidence);
            }
            Equal(AppendResult.Appended, stitch.TryAppend(Slice(page, w, shift, h)));
            Equal(shift, stitch.LastOffset);
            Equal(1d, stitch.LastConfidence);
            True(Pixels(stitch.Composite).SequenceEqual(page));
        });
        Test("scroll appends exact pixels without repeated or missing rows",()=>{var all=Noise(96,640);var stitch=new ScrollStitcher(Slice(all,96,0,200));Equal(AppendResult.Appended,stitch.TryAppend(Slice(all,96,73,200)));Equal(AppendResult.Appended,stitch.TryAppend(Slice(all,96,164,200)));Equal(364,stitch.Height);True(Pixels(stitch.Composite).SequenceEqual(all.Take(96*364*4)));});
        Test("scroll preserves one-pixel movement",()=>{var all=Noise(64,300);var stitch=new ScrollStitcher(Slice(all,64,0,200));Equal(AppendResult.Appended,stitch.TryAppend(Slice(all,64,1,200)));Equal(201,stitch.Height);Equal(1,stitch.LastOffset);});
        Test("scroll unchanged frames never append",()=>{var image=Slice(Noise(64,200),64,0,200);var stitch=new ScrollStitcher(image);Equal(AppendResult.Unchanged,stitch.TryAppend(image));Equal(200,stitch.Height);});
        Test("scroll detects a changed pixel between former sample points",()=>{var first=Enumerable.Repeat((byte)255,480*800*4).ToArray();var changed=(byte[])first.Clone();int i=(480+1)*4;changed[i]=changed[i+1]=changed[i+2]=0;var stitch=new ScrollStitcher(Slice(first,480,0,800));Equal(AppendResult.NoMatch,stitch.TryAppend(Slice(changed,480,0,800)));Equal(800,stitch.Height);True(Pixels(stitch.Composite).SequenceEqual(first));});
        Test("scroll detects alpha changes in otherwise identical pixels",()=>{var first=Enumerable.Repeat((byte)255,480*800*4).ToArray();var changed=(byte[])first.Clone();changed[(480+1)*4+3]=0;var stitch=new ScrollStitcher(Slice(first,480,0,800));Equal(AppendResult.NoMatch,stitch.TryAppend(Slice(changed,480,0,800)));Equal(800,stitch.Height);});
        Test("scroll rejects changed overlap pixel between former sample columns",()=>{var all=Noise(480,400);var first=Slice(all,480,0,200);var next=all.Skip(480*60*4).Take(480*200*4).ToArray();int i=(480+1)*4;next[i]=(byte)(255-next[i]);var stitch=new ScrollStitcher(first);Equal(AppendResult.NoMatch,stitch.TryAppend(Slice(next,480,0,200)));Equal(200,stitch.Height);True(Pixels(stitch.Composite).SequenceEqual(all.Take(480*200*4)));});
        Test("cancelled scroll frame preserves valid pixels and can be retried",()=>{var all=Noise(64,400);var stitch=new ScrollStitcher(Slice(all,64,0,200));var frame=Slice(all,64,60,200);var before=Pixels(stitch.Composite);using var cancel=new CancellationTokenSource();cancel.Cancel();Throws<OperationCanceledException>(()=>stitch.TryAppend(frame,cancel.Token));Equal(200,stitch.Height);True(before.SequenceEqual(Pixels(stitch.Composite)));Equal(AppendResult.Appended,stitch.TryAppend(frame));Equal(260,stitch.Height);});
        Test("scroll reverse movement rejects and preserves result",()=>{var all=Noise(64,400);var stitch=new ScrollStitcher(Slice(all,64,80,200));var before=Pixels(stitch.Composite);Equal(AppendResult.NoMatch,stitch.TryAppend(Slice(all,64,0,200)));True(before.SequenceEqual(Pixels(stitch.Composite)));});
        Test("scroll large jump rejects",()=>{var all=Noise(64,500);var stitch=new ScrollStitcher(Slice(all,64,0,200));Equal(AppendResult.NoMatch,stitch.TryAppend(Slice(all,64,170,200)));});
        Test("scroll horizontal shift rejects",()=>{var all=Noise(64,400);var stitch=new ScrollStitcher(Slice(all,64,0,200));var changed=all.Skip(64*60*4).Take(64*200*4).ToArray();for(int y=0;y<200;y++)Array.Copy(changed,y*64*4,changed,y*64*4+4,63*4);Equal(AppendResult.NoMatch,stitch.TryAppend(Slice(changed,64,0,200)));});
        Test("scroll repeated texture rejects ambiguous alignment",()=>{var bytes=Noise(64,20);var repeated=new byte[64*400*4];for(int i=0;i<repeated.Length;i++)repeated[i]=bytes[i%bytes.Length];var stitch=new ScrollStitcher(Slice(repeated,64,0,200));Equal(AppendResult.NoMatch,stitch.TryAppend(Slice(repeated,64,5,200)));});
        Test("scroll weak texture rejects changes",()=>{var stitch=new ScrollStitcher(Solid(64,200,Colors.White));Equal(AppendResult.NoMatch,stitch.TryAppend(Solid(64,200,Color.FromRgb(245,245,245))));});
        Test("scroll fixed header rejects incompatible overlap",()=>{var all=Noise(64,400);var first=all.Take(64*200*4).ToArray();var second=all.Skip(64*60*4).Take(64*200*4).ToArray();Array.Copy(first,0,second,0,64*20*4);var stitch=new ScrollStitcher(Slice(first,64,0,200));Equal(AppendResult.NoMatch,stitch.TryAppend(Slice(second,64,0,200)));});
        Test("scroll limit leaves valid segment unchanged",()=>{var all=Noise(64,400);var stitch=new ScrollStitcher(Slice(all,64,0,200),maxHeight:250);Equal(AppendResult.Limit,stitch.TryAppend(Slice(all,64,60,200)));Equal(200,stitch.Height);True(Pixels(stitch.Composite).SequenceEqual(all.Take(64*200*4)));});
        Test("scroll dimensions change rejects",()=>{var stitch=new ScrollStitcher(Solid(64,200,Colors.White));Equal(AppendResult.NoMatch,stitch.TryAppend(Solid(65,200,Colors.White)));});
        Test("scroll initial memory cap is enforced",()=>Throws<ArgumentException>(()=>new ScrollStitcher(Solid(64,200,Colors.White),memoryBudgetBytes:1000)));
        Test("scroll preflight and constructor agree at the conservative initial budget",()=>{const long limit=64L*200*24;Throws<ArgumentException>(()=>ScrollStitcher.ValidateInitialSize(64,200,memoryBudgetBytes:limit-1));ScrollStitcher.ValidateInitialSize(64,200,memoryBudgetBytes:limit);var first=Solid(64,200,Colors.White);Throws<ArgumentException>(()=>new ScrollStitcher(first,memoryBudgetBytes:limit-1));var stitch=new ScrollStitcher(first,memoryBudgetBytes:limit);Equal(200,stitch.Height);});
        Test("scroll accounts for a previously materialized preview before append",()=>{var all=Noise(64,400);var stitch=new ScrollStitcher(Slice(all,64,0,200),memoryBudgetBytes:330000);var prior=stitch.Composite;var pixels=Pixels(prior);Equal(AppendResult.Limit,stitch.TryAppend(Slice(all,64,60,200)));Equal(200,stitch.Height);True(ReferenceEquals(prior,stitch.Composite));True(pixels.SequenceEqual(Pixels(stitch.Composite)));});
        Test("scroll exact append budget keeps old and new composites independent",()=>{var all=Noise(64,400);var stitch=new ScrollStitcher(Slice(all,64,0,200),memoryBudgetBytes:368640);var prior=stitch.Composite;Equal(AppendResult.Appended,stitch.TryAppend(Slice(all,64,60,200)));var current=stitch.Composite;Equal(260,current.PixelHeight);True(!ReferenceEquals(prior,current));True(Pixels(prior).SequenceEqual(all.Take(64*200*4)));True(Pixels(current).SequenceEqual(all.Take(64*260*4)));});
        Test("scroll memory refusal remains stable across repeated requests",()=>{var all=Noise(16,120);var stitch=new ScrollStitcher(Slice(all,16,0,64),memoryBudgetBytes:28672);Equal(AppendResult.Appended,stitch.TryAppend(Slice(all,16,16,64)));var prior=stitch.Composite;var next=Slice(all,16,32,64);Equal(AppendResult.Limit,stitch.TryAppend(next));Equal(AppendResult.Limit,stitch.TryAppend(next));Equal(80,stitch.Height);True(ReferenceEquals(prior,stitch.Composite));});
        Test("scroll oversized initial selection rejects before allocating a source frame",()=>Throws<ArgumentException>(()=>ScrollStitcher.ValidateInitialSize(5000,2400)));
        Test("scroll rendered Chinese document preserves all lines",()=>{var document=new JieTuTie.Core.CaptureDocument(Solid(720,1800,Colors.White));for(int i=0;i<40;i++)document.Add(new JieTuTie.Core.Annotation{Kind=JieTuTie.Core.AnnotationKind.Text,Start=new System.Windows.Point(25,15+i*42),Text=$"第 {i+1} 行：截图贴本地拼接与中文识别验证 / Record {i*73+19}",FontSize=22,Color=Colors.Black});var all=Pixels(JieTuTie.Imaging.DocumentRenderer.Render(document));var stitch=new ScrollStitcher(Slice(all,720,0,700));Equal(AppendResult.Appended,stitch.TryAppend(Slice(all,720,241,700)));Equal(AppendResult.Appended,stitch.TryAppend(Slice(all,720,529,700)));Equal(1229,stitch.Height);True(Pixels(stitch.Composite).SequenceEqual(all.Take(720*1229*4)));});
        Test("scroll 1080p matching timing sample",()=>{var all=Noise(1920,1400);var stitch=new ScrollStitcher(Slice(all,1920,0,1080));var frame=Slice(all,1920,320,1080);var timer=System.Diagnostics.Stopwatch.StartNew();Equal(AppendResult.Appended,stitch.TryAppend(frame));timer.Stop();Console.WriteLine($"MEASURE 1920x1080 one append: {timer.ElapsedMilliseconds} ms (single synthetic sample, not P95)");});
    }
    private static byte[] Noise(int width,int height){var random=new Random(7241);var result=new byte[width*height*4];random.NextBytes(result);for(int i=3;i<result.Length;i+=4)result[i]=255;return result;}
    private static BitmapSource Slice(byte[] all,int width,int start,int height){var part=all.Skip(width*start*4).Take(width*height*4).ToArray();var bitmap=BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,part,width*4);bitmap.Freeze();return bitmap;}
}
