// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RapidOcrNet;
using SkiaSharp;

namespace JieTuTie.Ocr;

public sealed record OcrLine(string Text, Rect Bounds, double Confidence);

/// <summary>Line boxes are in the supplied flattened image's original pixel coordinates.</summary>
public sealed record OcrResult(long Revision, string Text, IReadOnlyList<OcrLine> Lines)
{
    /// <summary>All retained horizontal lines confidently indicated a 180-degree flip.</summary>
    public bool ReadingOrderCorrected { get; init; }
    /// <summary>Discard whole lines touching a redaction; never return hidden text fragments.</summary>
    public OcrResult Excluding(IEnumerable<Rect> regions)
    {
        var excluded = regions.ToArray();
        var lines = Lines.Where(line => !excluded.Any(r => r.IntersectsWith(line.Bounds))).ToArray();
        return this with { Text = string.Join(Environment.NewLine, lines.Select(l => l.Text)), Lines = Array.AsReadOnly(lines) };
    }
}

/// <summary>Offline, serialized CPU inference. No network calls, image files, or content logs.</summary>
public sealed class OcrService : IDisposable
{
    public const long MaximumInputPixels = 20_000_000;
    public const int MaximumInputSide = 20_000;
    private readonly string _directory;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private RapidOcr? _engine;
    private volatile bool _disposed;

    // These hashes are from RapidAI's versioned registry. Dictionary hash is pinned after download.
    private static readonly (string Name, string Sha256)[] Files =
    {
        ("ch_PP-OCRv5_det_mobile.onnx", "4d97c44a20d30a81aad087d6a396b08f786c4635742afc391f6621f5c6ae78ae"),
        ("ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx", "54379ae5174d026780215fc748a7f31910dee36818e63d49e17dc598ecc82df7"),
        ("ch_PP-OCRv5_rec_mobile.onnx", "5825fc7ebf84ae7a412be049820b4d86d77620f204a041697b0494669b1742c5"),
        ("ppocrv5_dict.txt", "d1979e9f794c464c0d2e0b70a7fe14dd978e9dc644c0e71f14158cdf8342af1b")
    };

    public bool IsAvailable => !_disposed && AvailabilityError is null;
    public string? AvailabilityError { get; private set; }

    public OcrService(string? modelDirectory = null)
    {
        _directory = modelDirectory ?? Path.Combine(AppContext.BaseDirectory, "models", "ch-v5");
        AvailabilityError = ValidateModels() ?? ValidateRuntime();
    }

    public const string MissingRuntimeMessage = "缺少 Microsoft Visual C++ 运行库，离线文字识别暂不可用。请重新解压完整离线包或重新安装截图钉；截图和标注仍可使用。";
    // onnxruntime.dll links the Visual C++ runtime dynamically; a clean Windows has none (VM Q10). Probe the small runtime DLLs
    // at startup instead of the 16 MB engine, so the home page never reports OCR as ready when inference cannot load.
    internal static readonly string[] RuntimeLibraries = { "vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll", "msvcp140_1.dll" };
    internal static Func<string, bool> RuntimeProbe = name =>
    {
        if (!NativeLibrary.TryLoad(name, typeof(OcrService).Assembly, DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.System32, out var handle)) return false;
        NativeLibrary.Free(handle); return true;
    };
    internal static string? ValidateRuntime() => RuntimeLibraries.All(name => RuntimeProbe(name)) ? null : MissingRuntimeMessage;

    private string? ValidateModels()
    {
        try
        {
            foreach (var file in Files)
            {
                var path = Path.Combine(_directory, file.Name);
                if (!File.Exists(path)) return "离线文字识别模型缺失，请使用完整离线包。截图和标注仍可使用。";
                using var stream = File.OpenRead(path);
                var actual = Convert.ToHexString(SHA256.HashData(stream));
                if (!actual.Equals(file.Sha256, StringComparison.OrdinalIgnoreCase))
                    return "离线文字识别模型校验失败，请重新解压完整离线包。";
            }
            return null;
        }
        catch (IOException) { return "无法读取离线文字识别模型，请检查文件访问权限。"; }
        catch (UnauthorizedAccessException) { return "没有权限读取离线文字识别模型。"; }
    }

    /// <summary>Check source pixel dimensions before a caller allocates a flattened OCR snapshot.</summary>
    public static void ValidateInputDimensions(int width,int height)
    {
        if(width<1||height<1)throw new ArgumentOutOfRangeException(nameof(width),"图片宽高须为正数。");
        if((long)width*height>MaximumInputPixels||width>MaximumInputSide||height>MaximumInputSide)
            throw new InvalidOperationException($"图片超过单次识别上限（当前 {width:N0} × {height:N0} 像素；最多 2000 万像素、单边 20000 像素）。请裁剪后识别，可继续复制和保存原图。");
    }

    internal static OcrResult ArrangeLines(long revision,IEnumerable<(OcrLine Line,int Orientation,double OrientationScore)> candidates)
    {
        var recognized=candidates.ToArray();
        // The library has already corrected each crop. Only a confident, uniformly inverted
        // horizontal page also needs the detected source-position order reversed.
        bool reverse=recognized.Length>=2&&recognized.All(item=>item.Orientation==1&&item.OrientationScore>=.98&&item.OrientationScore<=1&&item.Line.Bounds.Width>=item.Line.Bounds.Height*1.5);
        var lines=recognized.Select(item=>item.Line).ToArray();if(reverse)Array.Reverse(lines);
        return new OcrResult(revision,string.Join(Environment.NewLine,lines.Select(line=>line.Text)),Array.AsReadOnly(lines)){ReadingOrderCorrected=reverse};
    }

    internal static void CompositeOverWhite(Span<byte> pixels,CancellationToken token)
    {
        if(pixels.Length%4!=0)throw new ArgumentException("BGRA 像素长度无效。",nameof(pixels));
        const int chunkBytes=16*1024;
        for(int offset=0;offset<pixels.Length;)
        {
            token.ThrowIfCancellationRequested();int end=offset+Math.Min(chunkBytes,pixels.Length-offset);
            for(int i=offset;i<end;i+=4)
            {
                int alpha=pixels[i+3];if(alpha==255)continue;
                if(alpha==0){pixels[i]=255;pixels[i+1]=255;pixels[i+2]=255;}
                else
                {
                    int white=255*(255-alpha)+127;
                    pixels[i]=(byte)((pixels[i]*alpha+white)/255);
                    pixels[i+1]=(byte)((pixels[i+1]*alpha+white)/255);
                    pixels[i+2]=(byte)((pixels[i+2]*alpha+white)/255);
                }
                pixels[i+3]=255;
            }
            offset=end;
        }
        token.ThrowIfCancellationRequested();
    }

    internal static SKBitmap PrepareBitmap(BitmapSource source, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var info = new SKImageInfo(source.PixelWidth, source.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Opaque);
        int stride = checked(info.Width * 4);
        int byteCount = checked(stride * info.Height);
        var bitmap = new SKBitmap();
        try
        {
            if (!bitmap.TryAllocPixels(info, stride))
                throw new OutOfMemoryException("无法为离线文字识别分配图像内存。请裁剪后重试。");

            // Copy into the bitmap that inference will read instead of staging a full managed array.
            converted.CopyPixels(Int32Rect.Empty, bitmap.GetPixels(), byteCount, stride);
            CompositeOverWhite(bitmap.GetPixelSpan(), token);
            bitmap.NotifyPixelsChanged();
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    public async Task<OcrResult> RecognizeAsync(BitmapSource flattened, long revision, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        token.ThrowIfCancellationRequested();
        if (!IsAvailable) throw new InvalidOperationException(AvailabilityError);
        int width = flattened.PixelWidth, height = flattened.PixelHeight;
        ValidateInputDimensions(width,height);

        // Freeze on the source's owning Dispatcher, then copy only after obtaining the engine gate.
        // Multiple waiting documents therefore do not each allocate another full BGRA buffer.
        var frozen = flattened.IsFrozen ? flattened : flattened.Clone();
        if (!frozen.IsFrozen) frozen.Freeze();
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            return await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (_engine is null)
                {
                    // Recheck immediately before loading; corrupt files fail safely.
                    AvailabilityError = ValidateModels() ?? ValidateRuntime();
                    if (AvailabilityError is not null) throw new InvalidOperationException(AvailabilityError);
                    var engine = new RapidOcr();
                    try
                    {
                        engine.InitModels(Path.Combine(_directory, Files[0].Name),
                            Path.Combine(_directory, Files[1].Name), Path.Combine(_directory, Files[2].Name),
                            Path.Combine(_directory, Files[3].Name), numThread: Math.Clamp(Environment.ProcessorCount / 2, 1, 4));
                        _engine = engine;
                    }
                    catch (Exception ex) when (ex is TypeInitializationException or DllNotFoundException or BadImageFormatException)
                    {
                        engine.Dispose(); AvailabilityError = MissingRuntimeMessage;
                        throw new InvalidOperationException(MissingRuntimeMessage, ex);
                    }
                    catch { engine.Dispose(); throw; }
                }
                using var bitmap = PrepareBitmap(frozen, token);
                // RapidOcrNet maps padding and detector resizing back to source-image pixels.
                var result = _engine.Detect(bitmap, RapidOcrOptions.Default with
                {
                    ImgResize = 2048, TextScore = 0.5f, ReturnWordBox = false,
                    DoAngle = true, MostAngle = false
                }, token);
                token.ThrowIfCancellationRequested();
                var lines = new List<(OcrLine Line,int Orientation,double OrientationScore)>();
                foreach (var block in result.TextBlocks)
                {
                    if (string.IsNullOrWhiteSpace(block.Text) || block.BoxPoints.Length == 0) continue;
                    double left = Math.Clamp(block.BoxPoints.Min(p => p.X), 0, width);
                    double top = Math.Clamp(block.BoxPoints.Min(p => p.Y), 0, height);
                    double right = Math.Clamp(block.BoxPoints.Max(p => p.X), 0, width);
                    double bottom = Math.Clamp(block.BoxPoints.Max(p => p.Y), 0, height);
                    if (right <= left || bottom <= top) continue;
                    double confidence = block.CharScores is { Length: > 0 } ? block.CharScores.Average() : 0;
                    lines.Add((new OcrLine(block.Text, new Rect(left, top, right - left, bottom - top), confidence),block.AngleIndex,block.AngleScore));
                }
                return ArrangeLines(revision,lines);
            }, token).ConfigureAwait(false);
        }
        finally
        {
            if (_disposed) { _engine?.Dispose(); _engine = null; }
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _disposed = true;
        // Do not tear down native sessions while they are in use. The running operation owns cleanup.
        if (_gate.Wait(0))
        {
            try { _engine?.Dispose(); _engine = null; }
            finally { _gate.Release(); }
        }
    }
}
