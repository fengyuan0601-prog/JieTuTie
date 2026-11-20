using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Ocr;
using SkiaSharp;

internal static partial class Program
{
    private static void TestOcrLayoutAndPixels()
    {
        var a=new OcrLine("第一行",new Rect(30,90,180,24),.99);var b=new OcrLine("Second line",new Rect(30,30,180,24),.99);
        var result=OcrService.ArrangeLines(123,new[]{(b,1,.999),(a,1,.999)});
        Check(result.ReadingOrderCorrected&&result.Text=="第一行"+Environment.NewLine+"Second line"&&result.Revision==123&&ReferenceEquals(result.Lines[0],a)&&result.Lines[0].Bounds==a.Bounds,"Confident inverted reading order preserves original source boxes and revision");
        var upright=OcrService.ArrangeLines(1,new[]{(b,0,.999),(a,0,.999)});Check(!upright.ReadingOrderCorrected&&ReferenceEquals(upright.Lines[0],b),"Upright lines retain detector ordering");
        var mixed=OcrService.ArrangeLines(1,new[]{(b,0,.999),(a,1,.999)});Check(!mixed.ReadingOrderCorrected&&ReferenceEquals(mixed.Lines[0],b),"Mixed orientation is not globally reordered");
        var uncertain=OcrService.ArrangeLines(1,new[]{(b,1,.979999),(a,1,.999)});Check(!uncertain.ReadingOrderCorrected&&ReferenceEquals(uncertain.Lines[0],b),"Uncertain direction preserves detector order");
        Check(OcrService.ArrangeLines(1,new[]{(b,1,.98),(a,1,.98)}).ReadingOrderCorrected,"Direction confidence threshold accepts its exact boundary");
        Check(!OcrService.ArrangeLines(1,new[]{(a,1,.999)}).ReadingOrderCorrected,"Single text line needs no reading-order reversal");
        var tall=a with{Bounds=new Rect(30,90,20,90)};Check(!OcrService.ArrangeLines(1,new[]{(b,1,.999),(tall,1,.999)}).ReadingOrderCorrected,"Vertical or narrow line geometry suppresses whole-page reversal");
        Check(new[]{double.NaN,double.PositiveInfinity,-1,1.1}.All(score=>!OcrService.ArrangeLines(1,new[]{(b,1,score),(a,1,.999)}).ReadingOrderCorrected),"Invalid orientation confidence cannot trigger reversal");
        var empty=OcrService.ArrangeLines(9,Array.Empty<(OcrLine,int,double)>());Check(!empty.ReadingOrderCorrected&&empty.Lines.Count==0&&empty.Text==""&&empty.Revision==9,"Empty recognition retains an empty valid result");
        bool immutable=false;try{((IList<OcrLine>)result.Lines)[0]=b;}catch(NotSupportedException){immutable=true;}Check(immutable&&ReferenceEquals(result.Lines[0],a),"Service reading-order results expose an immutable line list");
        var filtered=result.Excluding(new[]{new Rect(0,80,250,80)});Check(filtered.ReadingOrderCorrected&&filtered.Lines.Count==1&&ReferenceEquals(filtered.Lines[0],b)&&filtered.Text==b.Text,"Redaction exclusion preserves reading-order metadata and remaining source boxes");
        var opaque=new byte[]{1,2,3,255,254,128,64,255};var before=opaque.ToArray();OcrService.CompositeOverWhite(opaque,CancellationToken.None);Check(before.SequenceEqual(opaque),"Opaque OCR pixels pass through without changing channel values");
        var allAlpha=new byte[256*4];for(int i=0;i<256;i++){allAlpha[i*4]=(byte)i;allAlpha[i*4+1]=(byte)(255-i);allAlpha[i*4+2]=73;allAlpha[i*4+3]=(byte)i;}var expected=allAlpha.ToArray();BaselineComposite(expected);OcrService.CompositeOverWhite(allAlpha,CancellationToken.None);Check(expected.SequenceEqual(allAlpha),"All 256 alpha values retain exact previous white-composite rounding");
        var hidden=new byte[]{11,128,249,0};OcrService.CompositeOverWhite(hidden,CancellationToken.None);Check(hidden.All(value=>value==255),"Fully transparent hidden RGB is replaced with opaque white");
        using var cancellation=new CancellationTokenSource();cancellation.Cancel();var cancelled=new byte[32768];var snapshot=cancelled.ToArray();bool stopped=false;try{OcrService.CompositeOverWhite(cancelled,cancellation.Token);}catch(OperationCanceledException){stopped=true;}Check(stopped&&cancelled.SequenceEqual(snapshot),"Cancelled pixel preparation stops before touching its buffer");
        var invalid=new byte[]{1,2,3};bool refused=false;try{OcrService.CompositeOverWhite(invalid,CancellationToken.None);}catch(ArgumentException){refused=true;}Check(refused&&invalid.SequenceEqual(new byte[]{1,2,3}),"Malformed BGRA length is rejected without buffer mutation");
        TestNativeInput();
    }

    private static void TestNativeInput()
    {
        const int width = 257;
        const int height = 3;
        foreach (var format in new[] { PixelFormats.Bgra32, PixelFormats.Pbgra32, PixelFormats.Bgr24, PixelFormats.Gray8 })
        {
            int channels = format.BitsPerPixel / 8;
            int rowBytes = width * channels;
            int sourceStride = (rowBytes + 3) & ~3;
            byte[] sourcePixels = new byte[sourceStride * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int offset = y * sourceStride + x * channels;
                    byte alpha = (byte)(x + 31 * y);
                    for (int channel = 0; channel < Math.Min(channels, 3); channel++)
                    {
                        int value = (61 * channel + 13 * x + 17 * y) & 255;
                        sourcePixels[offset + channel] = (byte)(format == PixelFormats.Pbgra32 ? value * alpha / 255 : value);
                    }
                    if (channels == 4) sourcePixels[offset + 3] = alpha;
                }
            }
            var source = BitmapSource.Create(width, height, 96, 96, format, null, sourcePixels, sourceStride);
            source.Freeze();
            int bgraStride = width * 4;
            byte[] expected = new byte[bgraStride * height];
            new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0).CopyPixels(expected, bgraStride, 0);
            BaselineComposite(expected);

            using var prepared = OcrService.PrepareBitmap(source, CancellationToken.None);
            Check(prepared.Width == width && prepared.Height == height && prepared.RowBytes == bgraStride &&
                prepared.ColorType == SKColorType.Bgra8888 && prepared.AlphaType == SKAlphaType.Opaque &&
                prepared.GetPixelSpan().SequenceEqual(expected),
                $"Native OCR bitmap matches the old white composite byte for byte for {format}, including odd-width rows");
        }
    }

    private static void BaselineComposite(byte[] pixels)
    {
        // Frozen .31 algorithm retained as the paired reference, not used by the product.
        for(int i=0;i<pixels.Length;i+=4){int alpha=pixels[i+3];for(int c=0;c<3;c++)pixels[i+c]=(byte)((pixels[i+c]*alpha+255*(255-alpha)+127)/255);pixels[i+3]=255;}
    }
    private static void RunPreparationProbe(string path)
    {
        Process.GetCurrentProcess().PriorityClass=ProcessPriorityClass.BelowNormal;var rows=new List<object>();
        foreach(string scenario in new[]{"opaque","mixed-alpha"})
        {
            var input=new byte[2_000_000*4];for(int i=0;i<input.Length;i+=4){input[i]=27;input[i+1]=135;input[i+2]=219;input[i+3]=scenario=="opaque"?(byte)255:(byte)(i/4%256);}
            var baseline=new byte[input.Length];var optimized=new byte[input.Length];var oldTimes=new List<double>();var newTimes=new List<double>();
            for(int round=0;round<4;round++){input.CopyTo(baseline,0);input.CopyTo(optimized,0);var watch=Stopwatch.StartNew();BaselineComposite(baseline);watch.Stop();if(round>0)oldTimes.Add(watch.Elapsed.TotalMilliseconds);watch.Restart();OcrService.CompositeOverWhite(optimized,CancellationToken.None);watch.Stop();if(round>0)newTimes.Add(watch.Elapsed.TotalMilliseconds);if(!baseline.SequenceEqual(optimized))throw new InvalidOperationException("Pixel preparation differs from frozen reference.");}
            rows.Add(new{scenario,pixels=2_000_000,measuredRuns=3,referenceMedianMilliseconds=oldTimes.OrderBy(v=>v).ElementAt(1),optimizedMedianMilliseconds=newTimes.OrderBy(v=>v).ElementAt(1),allOutputBytesIdentical=true});
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,JsonSerializer.Serialize(new{scope="Paired pure managed BGRA-to-white loops on self-authored 2M-pixel arrays, own process BelowNormal. Three post-warmup runs. Excludes WPF conversion, image capture, native/model inference, app latency, P95 and peak-memory acceptance.",cancellationCheckedEveryBytes=16384,scenarios=rows,passed=true},new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine("PASS pixel preparation probe: identical bytes in both scenarios; timings cover these loops only.");
    }
}
