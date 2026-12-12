using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Ocr;

internal static partial class Program
{
    private static int _passed;
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            var preparationProbe=args.FirstOrDefault(a=>a.StartsWith("--pixel-preparation-probe=",StringComparison.Ordinal));if(preparationProbe!=null){RunPreparationProbe(Path.GetFullPath(preparationProbe.Substring("--pixel-preparation-probe=".Length)));return 0;}
            string evidence = args.Length > 0 ? Path.GetFullPath(args[0]) : Path.Combine(AppContext.BaseDirectory, "evidence");
            Directory.CreateDirectory(evidence);
            TestOcrLayoutAndPixels();
            using var ocr = new OcrService();
            OcrService.ValidateInputDimensions(1,1);OcrService.ValidateInputDimensions(20000,1000);OcrService.ValidateInputDimensions(4000,5000);Check(true,"OCR dimension preflight accepts exact supported boundaries without image allocation");
            foreach(var invalid in new[]{(w:20001,h:1,label:"width"),(w:1,h:20001,label:"height"),(w:5001,h:4000,label:"pixel area"),(w:int.MaxValue,h:int.MaxValue,label:"large integer dimensions")})
            {bool rejected=false;try{OcrService.ValidateInputDimensions(invalid.w,invalid.h);}catch(InvalidOperationException){rejected=true;}Check(rejected,"OCR dimension preflight rejects unsupported "+invalid.label+" without image allocation");}
            bool invalidSize=false;try{OcrService.ValidateInputDimensions(0,1);}catch(ArgumentOutOfRangeException){invalidSize=true;}Check(invalidSize,"OCR dimension preflight rejects nonpositive dimensions");
            Check(ocr.IsAvailable, "Model presence and SHA256", ocr.AvailabilityError);
            var image = Sample(false);
            Save(image, Path.Combine(evidence, "ocr-synthetic-input.png"));
            var timer = Stopwatch.StartNew();
            var result = ocr.RecognizeAsync(image, 42, CancellationToken.None).GetAwaiter().GetResult();
            timer.Stop();
            string invertedPath=Path.Combine(AppContext.BaseDirectory,"samples","ocr-rotated-180.png");
            using(var input=File.OpenRead(invertedPath)){if(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input)).ToLowerInvariant()!="a7b4b5d5c0a698f7ff129550b7f2cc0fb7067afccd95596a53d2d0e035ddd2cb")throw new InvalidDataException("Frozen inverted sample changed.");}
            BitmapSource inverted;using(var input=File.OpenRead(invertedPath)){inverted=BitmapDecoder.Create(input,BitmapCreateOptions.None,BitmapCacheOption.OnLoad).Frames[0];inverted.Freeze();}
            var invertedResult=ocr.RecognizeAsync(inverted,54,CancellationToken.None).GetAwaiter().GetResult();
            Check(invertedResult.ReadingOrderCorrected&&invertedResult.Lines.Count==2&&invertedResult.Lines[0].Text.Contains("倒置文字识别测试")&&invertedResult.Lines[1].Text.Contains("JieTuTie upside down 180"),"Real inverted OCR returns the intended text line order");
            Check(invertedResult.Revision==54&&invertedResult.Lines[0].Bounds.Top>invertedResult.Lines[1].Bounds.Top&&invertedResult.Lines.All(line=>line.Bounds.Left>=0&&line.Bounds.Right<=inverted.PixelWidth&&line.Bounds.Bottom<=inverted.PixelHeight),"Real inverted OCR retains original-image line positions after ordering");
            Check(result.Text.Contains("截图贴") && result.Text.Contains("中文识别测试"), "Real Chinese OCR", result.Text);
            Check(result.Text.Contains("JieTuTie") && result.Text.Contains("A12345") && result.Text.Contains("2026"), "Real English/numeral OCR", result.Text);
            Check(result.Revision == 42, "Revision association");
            Check(result.Lines.Count >= 3 && result.Lines.All(l => l.Bounds.Left >= 0 && l.Bounds.Right <= 1000 && l.Bounds.Top >= 0 && l.Bounds.Bottom <= 360 && l.Confidence >= 0 && l.Confidence <= 1), "Original pixel box bounds");
            Check(result.Lines.Any(l => l.Text.Contains("截图贴") && l.Bounds.Top >= 20 && l.Bounds.Bottom < 110), "Chinese line position after resize/padding");
            var mask = new Rect(20, 205, 950, 90);
            var filtered = result.Excluding(new[] { mask });
            Check(!filtered.Text.Contains("SECRET") && filtered.Text.Contains("截图贴"), "Redaction intersection removes whole OCR lines");
            var redacted = Sample(true);
            Save(redacted, Path.Combine(evidence, "ocr-synthetic-redacted.png"));
            var redactedResult = ocr.RecognizeAsync(redacted, 43, CancellationToken.None).GetAwaiter().GetResult();
            Check(!redactedResult.Text.Contains("SECRET") && !redactedResult.Text.Contains("987654"), "Actual redacted pixels reveal no hidden text", redactedResult.Text);
            var transparentPixels=new byte[1000*360*4];new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0).CopyPixels(transparentPixels,4000,0);
            for(int y=205;y<295;y++)for(int x=0;x<1000;x++)transparentPixels[(y*1000+x)*4+3]=0;
            var transparent=BitmapSource.Create(1000,360,96,96,PixelFormats.Bgra32,null,transparentPixels,4000);transparent.Freeze();
            var transparentResult=ocr.RecognizeAsync(transparent,50,CancellationToken.None).GetAwaiter().GetResult();
            Check(transparentResult.Text.Contains("截图贴")&&!transparentResult.Text.Contains("SECRET")&&!transparentResult.Text.Contains("987654"),"Transparent pixels cannot expose their hidden RGB text to real OCR",transparentResult.Text);
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            try { ocr.RecognizeAsync(image, 44, cancelled.Token).GetAwaiter().GetResult(); throw new Exception("Cancellation ignored"); }
            catch (OperationCanceledException) { Check(true, "Cancellation"); }
            // A fixed 30 ms delay raced a warm engine on the small sample (VM acceptance build, 2 of 5 runs).
            // Cancel at a quarter of a measured uncancelled run on a busier sample so the token always lands mid-inference.
            var busy = BusySample();
            var baselineClock = Stopwatch.StartNew();
            ocr.RecognizeAsync(busy, 45, CancellationToken.None).GetAwaiter().GetResult();
            double baselineMs = baselineClock.Elapsed.TotalMilliseconds;
            Check(baselineMs >= 40, "Running-cancellation sample keeps real inference busy long enough to cancel mid-run", $"{baselineMs:F0} ms");
            using var runningCancellation = new CancellationTokenSource();
            var running = ocr.RecognizeAsync(busy, 45, runningCancellation.Token);
            runningCancellation.CancelAfter(TimeSpan.FromMilliseconds(Math.Max(5, baselineMs / 4)));
            try { running.GetAwaiter().GetResult(); throw new Exception("Running cancellation ignored"); }
            catch (OperationCanceledException) { Check(true, "Cancellation during real inference"); }
            var gate = (SemaphoreSlim)typeof(OcrService).GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(ocr)!;
            using var queuedCancellation = new CancellationTokenSource();
            gate.Wait();
            try
            {
                var queued = ocr.RecognizeAsync(image, 46, queuedCancellation.Token);
                queuedCancellation.Cancel();
                try { queued.GetAwaiter().GetResult(); throw new Exception("Queued cancellation ignored"); }
                catch (OperationCanceledException) { Check(true, "Queued inference cancels before acquiring the engine"); }
            }
            finally { gate.Release(); }
            var afterCancellation = ocr.RecognizeAsync(image, 47, CancellationToken.None).GetAwaiter().GetResult();
            Check(afterCancellation.Revision == 47 && afterCancellation.Text.Contains("截图贴"), "Real inference remains usable after queued and running cancellation");
            using var disposing = new OcrService();
            var disposingGate = (SemaphoreSlim)typeof(OcrService).GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(disposing)!;
            disposingGate.Wait();
            var waitingForDisposed = disposing.RecognizeAsync(image, 48, CancellationToken.None);
            try { disposing.Dispose(); }
            finally { disposingGate.Release(); }
            try { waitingForDisposed.GetAwaiter().GetResult(); throw new Exception("Disposed service returned a queued result"); }
            catch (ObjectDisposedException) { Check(true, "Disposing a service prevents queued work from returning OCR text"); }
            try { disposing.RecognizeAsync(image, 49, CancellationToken.None).GetAwaiter().GetResult(); throw new Exception("Disposed service accepted new work"); }
            catch (ObjectDisposedException) { Check(!disposing.IsAvailable, "Disposed service rejects new work and reports unavailable"); }
            var tooWide = BitmapSource.Create(20_001, 1, 96, 96, PixelFormats.Bgra32, null, new byte[20_001 * 4], 20_001 * 4);
            try { ocr.RecognizeAsync(tooWide, 45, CancellationToken.None).GetAwaiter().GetResult(); throw new Exception("Input limit ignored"); }
            catch (InvalidOperationException e) when (e.Message.Contains("上限")) { Check(true, "Input size bound"); }
            using var missing = new OcrService(Path.Combine(evidence, "missing-model-directory"));
            Check(!missing.IsAvailable && missing.AvailabilityError!.Contains("缺失"), "Missing model fails safely");
            var corrupt = Path.Combine(evidence, "corrupt-model-test");
            Directory.CreateDirectory(corrupt);
            File.WriteAllText(Path.Combine(corrupt, "ch_PP-OCRv5_det_mobile.onnx"), "test corruption");
            using var bad = new OcrService(corrupt);
            Check(!bad.IsAvailable && bad.AvailabilityError!.Contains("校验"), "Corrupt model rejected");
            File.Delete(Path.Combine(corrupt, "ch_PP-OCRv5_det_mobile.onnx"));
            Directory.Delete(corrupt);
            var report = $"OCR smoke: {_passed} passed. First inference including model load: {timer.ElapsedMilliseconds} ms.\nRuntime: {Environment.Version}; OS: {Environment.OSVersion}; CPU logical threads: {Environment.ProcessorCount}.\nSynthetic expected: 截图贴 中文识别测试 | JieTuTie OCR 2026 A12345 | SECRET 987654\nActual:\n{result.Text}\nRedacted actual:\n{redactedResult.Text}\nBoxes:\n{string.Join("\n", result.Lines.Select(l => $"{l.Text}: {l.Bounds} ({l.Confidence:F4})"))}\nNetwork: models are local; smoke run does not download data. Physical adapter disconnection was not performed.\n";
            File.WriteAllText(Path.Combine(evidence, "ocr-smoke.txt"), report);
            Console.WriteLine(report);
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
    private static void Check(bool value, string name, string? detail = null)
    {
        if (!value) throw new Exception($"FAIL: {name}: {detail}");
        _passed++; Console.WriteLine($"PASS: {name}");
    }
    private static BitmapSource Sample(bool redact)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 1000, 360));
            Text(dc, "截图贴 中文识别测试", 40, 40);
            Text(dc, "JieTuTie OCR 2026 A12345", 40, 125);
            Text(dc, "SECRET 987654", 40, 220);
            if (redact) dc.DrawRectangle(Brushes.Black, null, new Rect(20, 205, 950, 90));
        }
        var bitmap = new RenderTargetBitmap(1000, 360, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual); bitmap.Freeze(); return bitmap;
    }
    private static BitmapSource BusySample()
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 1600, 1200));
            for (int row = 0; row < 12; row++) Text(dc, $"第{row + 1}行 中文识别测试 JieTuTie OCR {row:D2}", 40, 30 + row * 95);
        }
        var bitmap = new RenderTargetBitmap(1600, 1200, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual); bitmap.Freeze(); return bitmap;
    }
    private static void Text(DrawingContext dc, string text, double x, double y) => dc.DrawText(new FormattedText(text, CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight, new Typeface("Microsoft YaHei"), 40, Brushes.Black, 1), new Point(x, y));
    private static void Save(BitmapSource image, string path)
    {
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(path); encoder.Save(stream);
    }
}
