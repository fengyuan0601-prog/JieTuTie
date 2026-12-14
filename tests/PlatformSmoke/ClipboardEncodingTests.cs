using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using JieTuTie.Core;
using JieTuTie.Imaging;
using JieTuTie.Platform;

internal static partial class Program
{
    private static int TestClipboardEncoding()
    {
        int checks=0;void Check(bool result,string name){if(!result)throw new InvalidOperationException(name);checks++;Console.WriteLine("PASS "+name);}
        TestProtectedImageFormats(Check);
        string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        using var reference=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"samples","clipboard-encoding-v1.json")));
        Check(reference.RootElement.GetProperty("version").GetString()=="jietutie-clipboard-encoding-v1"&&reference.RootElement.GetProperty("componentSha256").GetString()=="9f0969f477ccc2e4933b0b929a7b620ae4818d8d73d7c984d8dc63e71e3ec685"&&reference.RootElement.GetProperty("cases").GetArrayLength()==4,"clipboard reference identifies all four actual frozen .33 cases");
        foreach(var item in reference.RootElement.GetProperty("cases").EnumerateArray())
        {
            var pixels=Convert.FromBase64String(item.GetProperty("bgraBase64").GetString()!);int width=item.GetProperty("width").GetInt32(),height=item.GetProperty("height").GetInt32();
            if(Hash(pixels)!=item.GetProperty("inputSha256").GetString())throw new InvalidDataException("Frozen clipboard source changed");
            var source=BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,pixels,width*4);source.Freeze();var encoded=((byte[] Png,byte[] Dib))typeof(ClipboardService).GetMethod("EncodeImage",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,new object[]{source})!;
            Check(Hash(encoded.Png)==item.GetProperty("pngSha256").GetString()&&Hash(encoded.Dib)==item.GetProperty("dibSha256").GetString()&&encoded.Dib.Length==item.GetProperty("dibBytes").GetInt32(),"PNG and DIB bytes retain frozen .33 semantics: "+item.GetProperty("id").GetString());
        }
        bool invalid=false;try{ClipboardService.EncodeDib(new byte[4],0,1,()=>true);}catch(ArgumentException){invalid=true;}Check(invalid,"DIB preparation rejects nonpositive dimensions");
        invalid=false;try{ClipboardService.EncodeDib(new byte[4],60001,1,()=>true);}catch(ArgumentException){invalid=true;}Check(invalid,"DIB preparation rejects an oversized side before allocation");
        int guards=0;invalid=false;try{ClipboardService.EncodeDib(new byte[7],2,1,()=>{guards++;return true;});}catch(ArgumentException){invalid=true;}Check(invalid&&guards==0,"DIB preparation rejects a malformed pixel span before running its request guard");
        invalid=false;try{ClipboardService.EncodeDib(new byte[4],1,1,null!);}catch(ArgumentNullException){invalid=true;}Check(invalid,"DIB preparation requires an explicit request guard");
        bool cancelled=false;try{ClipboardService.EncodeDib(new byte[4],1,1,()=>false);}catch(OperationCanceledException){cancelled=true;}Check(cancelled,"superseded DIB work stops before preparing output pixels");
        var input=new byte[64*64*4];for(int i=0;i<input.Length;i++)input[i]=(byte)(i*17);var original=input.ToArray();guards=0;cancelled=false;
        try{ClipboardService.EncodeDib(input,64,64,()=>++guards<4);}catch(OperationCanceledException){cancelled=true;}
        Check(cancelled&&guards==4&&input.SequenceEqual(original),"in-flight DIB preparation checks supersession between rows and preserves its source span");
        var small=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{0,0,0,255},4);small.Freeze();guards=0;cancelled=false;
        try{typeof(ClipboardService).GetMethod("EncodeImageForRequest",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,new object[]{small,(Func<bool>)(()=>++guards<2)});}catch(TargetInvocationException ex)when(ex.InnerException is OperationCanceledException){cancelled=true;}
        Check(cancelled&&guards==2,"image encoding rechecks the request after copying source pixels");
        var previous=SynchronizationContext.Current;Task<bool> copying;Func<bool> latest;int sourceGuardCalls=0;var dispatcher=Dispatcher.CurrentDispatcher;
        try
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            // Never allow a native write, even if the tiny encode completes before the newer
            // reservation. Dispatcher affinity is checked on every caller-predicate invocation.
            copying=ClipboardService.TrySetImageAsync(small,()=>{dispatcher.VerifyAccess();return ++sourceGuardCalls<=2;});
            latest=ClipboardService.TrackLatestWrite(()=>true);
        }
        finally{SynchronizationContext.SetSynchronizationContext(previous);}
        if(!copying.IsCompleted)
        {
            var frame=new DispatcherFrame();var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(5)};timer.Tick+=(_,_)=>frame.Continue=false;
            copying.ContinueWith(_=>dispatcher.BeginInvoke(()=>frame.Continue=false),TaskScheduler.Default);timer.Start();try{Dispatcher.PushFrame(frame);}finally{timer.Stop();}
        }
        if(!copying.IsCompleted)throw new TimeoutException("Own superseded encoding did not finish");
        Check(!copying.GetAwaiter().GetResult()&&latest()&&sourceGuardCalls>=2&&sourceGuardCalls<=3,"actual image pipeline rejects obsolete output and keeps its caller predicate on the dispatcher");
        Check(typeof(ClipboardService).GetField("owner",BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null)==null,"image encoding and supersession checks never create a native clipboard owner");
        return checks;
    }

    private static void TestProtectedImageFormats(Action<bool, string> check)
    {
        // Directly exercise the encoders. No write request, native owner, or OS data.
        var encode = typeof(ClipboardService).GetMethod("EncodeImage", BindingFlags.NonPublic | BindingFlags.Static)!
            .CreateDelegate<Func<BitmapSource, (byte[] Png, byte[] Dib)>>();
        (byte[] Png, byte[] Dib) Render(byte value, bool crop)
        {
            var data = Enumerable.Repeat((byte)255, 18 * 18 * 4).ToArray();
            data[(4 * 18 + 4) * 4 + 1] = value;
            var source = BitmapSource.Create(18, 18, 96, 96, PixelFormats.Bgra32, null, data, 72);
            source.Freeze();
            var doc = new CaptureDocument(source);
            doc.Add(new Annotation { Kind = AnnotationKind.Mosaic, End = new(18,18), StrokeWidth = 3 });
            if (crop) doc.SetCrop(new(5,0,13,18));
            else doc.Add(new Annotation { Kind = AnnotationKind.SolidRedaction, Start = new(4,4), End = new(5,5), Color = Colors.Black });
            var flat = new FormatConvertedBitmap(DocumentRenderer.Render(doc), PixelFormats.Bgra32, null, 0);
            flat.Freeze();
            return encode(flat);
        }
        foreach (bool crop in new[] { false, true })
        {
            var first = Render(0, crop);
            var second = Render(255, crop);
            string boundary = crop ? "cropped" : "redacted";
            check(first.Png.Length > 8 && first.Png.SequenceEqual(second.Png), $"PNG payload independent of {boundary} mosaic sample");
            check(first.Dib.Length > 40 && first.Dib.SequenceEqual(second.Dib), $"DIB payload independent of {boundary} mosaic sample");
        }
    }
}
