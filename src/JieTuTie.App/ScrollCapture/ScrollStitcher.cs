// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Core;

namespace JieTuTie.ScrollCapture;

public enum AppendResult { Unchanged, Appended, NoMatch, Limit }

/// <summary>
/// Bounded, conservative stitching of a single vertically scrolling static region.
/// Screens must exclude fixed headers, footers, scrollbars and animated content.
/// A failure never modifies the previously accepted pixels.
/// </summary>
public sealed class ScrollStitcher
{
    private readonly object _gate = new();
    private readonly List<byte[]> _segments = new();
    private readonly long _memoryBudget, _maxPixels;
    private readonly int _maxHeight;
    private byte[] _last;
    private BitmapSource? _composite;

    public ScrollStitcher(BitmapSource first, long memoryBudgetBytes = 256L * 1024 * 1024, long maxPixels = 80_000_000, int maxHeight = 60_000)
    {
        ArgumentNullException.ThrowIfNull(first);
        ValidateInitialSize(first.PixelWidth, first.PixelHeight, memoryBudgetBytes, maxPixels, maxHeight);
        Width = first.PixelWidth; FrameHeight = first.PixelHeight; Height = FrameHeight;
        _memoryBudget = memoryBudgetBytes; _maxPixels = Math.Min(maxPixels, CaptureDocument.MaxPixels); _maxHeight = Math.Min(maxHeight, CaptureDocument.MaxDimension);
        if (!Fits(Height)) throw new ArgumentException("初始截图超过长截图内存或尺寸上限，请缩小选区。");
        _last = Read(first); _segments.Add(_last); LastMessage = "已捕获首帧。请缓慢向下滚动，保持至少 28% 的重叠区域。";
    }

    /// <summary>Check a proposed first frame without allocating pixels or closing the selection UI.</summary>
    public static void ValidateInitialSize(int width, int height, long memoryBudgetBytes = 256L * 1024 * 1024, long maxPixels = 80_000_000, int maxHeight = 60_000)
    {
        CaptureDocument.ValidateDimensions(width, height);
        if (width < 16 || height < 64) throw new ArgumentException("长截图区域至少为 16 × 64 像素。");
        if (memoryBudgetBytes < 1 || maxPixels < 1 || maxHeight < 1) throw new ArgumentOutOfRangeException(nameof(memoryBudgetBytes));
        long pixels = (long)width * height;
        if (height > Math.Min(maxHeight, CaptureDocument.MaxDimension) || pixels > Math.Min(maxPixels, CaptureDocument.MaxPixels) || pixels * 24 > memoryBudgetBytes)
            throw new ArgumentException("初始截图超过长截图内存或尺寸上限，请缩小选区。");
    }

    public int Width { get; }
    public int FrameHeight { get; }
    public int Height { get; private set; }
    public int LastOffset { get; private set; }
    public double LastConfidence { get; private set; }
    public string LastMessage { get; private set; }

    public BitmapSource Composite
    {
        get
        {
            lock (_gate)
            {
                if (_composite != null) return _composite;
                var image = new WriteableBitmap(Width, Height, 96, 96, PixelFormats.Bgra32, null);
                int stride = checked(Width * 4), targetRow = 0;
                image.Lock();
                try
                {
                    // The confirmed segments already own their bytes. Copy directly to private pixels,
                    // retaining the conservative admission budget without another full managed image.
                    foreach (var part in _segments)
                    {
                        int rows = part.Length / stride;
                        if (part.Length % stride != 0 || rows > Height - targetRow)
                            throw new InvalidOperationException("长截图确认分段尺寸不一致，已保留原有效部分。");
                        if (image.BackBufferStride == stride)
                            Marshal.Copy(part, 0, IntPtr.Add(image.BackBuffer, checked(targetRow * image.BackBufferStride)), part.Length);
                        else
                            for (int row = 0; row < rows; row++)
                                Marshal.Copy(part, row * stride, IntPtr.Add(image.BackBuffer, checked((targetRow + row) * image.BackBufferStride)), stride);
                        targetRow += rows;
                    }
                    if (targetRow != Height) throw new InvalidOperationException("长截图确认分段尺寸不一致，已保留原有效部分。");
                    image.AddDirtyRect(new System.Windows.Int32Rect(0, 0, Width, Height));
                }
                finally { image.Unlock(); }
                image.Freeze(); _composite = image; return image;
            }
        }
    }

    /// <summary>Bounded overview or trailing-region pixels, without materializing/caching the full composite.</summary>
    public BitmapSource CreatePreview(int maxWidth=720,int maxHeight=720,int recentRows=0,CancellationToken cancellationToken=default)
    {
        if(maxWidth<1||maxHeight<1||maxWidth>1024||maxHeight>1024||recentRows<0)throw new ArgumentOutOfRangeException(nameof(maxWidth));
        lock(_gate)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int regionHeight=recentRows==0?Height:Math.Min(recentRows,Height),top=Height-regionHeight;
            double scale=Math.Min(1,Math.Min((double)maxWidth/Width,(double)maxHeight/regionHeight));
            int width=Math.Clamp((int)Math.Round(Width*scale),1,maxWidth),height=Math.Clamp((int)Math.Round(regionHeight*scale),1,maxHeight);
            var pixels=new byte[checked(width*height*4)];int stride=Width*4,segmentIndex=0,segmentStart=0;
            (byte[] Data,int Offset) Row(int row)
            {
                while(row>=segmentStart+_segments[segmentIndex].Length/stride){segmentStart+=_segments[segmentIndex].Length/stride;segmentIndex++;}
                return(_segments[segmentIndex],(row-segmentStart)*stride);
            }
            var left=new int[width];var right=new int[width];var fraction=new double[width];
            for(int x=0;x<width;x++){double sourceX=Math.Clamp((x+.5)*Width/width-.5,0,Width-1);left[x]=(int)sourceX*4;right[x]=Math.Min((int)sourceX+1,Width-1)*4;fraction[x]=sourceX-(int)sourceX;}
            for(int y=0;y<height;y++)
            {
                if((y&15)==0)cancellationToken.ThrowIfCancellationRequested();
                double sourceY=Math.Clamp((y+.5)*regionHeight/height-.5,0,regionHeight-1);int row=(int)sourceY;double fy=sourceY-row;
                var a=Row(top+row);var b=Row(top+Math.Min(row+1,regionHeight-1));
                for(int x=0;x<width;x++)
                {
                    int a0=a.Offset+left[x],a1=a.Offset+right[x],b0=b.Offset+left[x],b1=b.Offset+right[x],target=(y*width+x)*4;double fx=fraction[x];
                    double w0=(1-fx)*(1-fy)*a.Data[a0+3],w1=fx*(1-fy)*a.Data[a1+3],w2=(1-fx)*fy*b.Data[b0+3],w3=fx*fy*b.Data[b1+3];
                    byte alpha=(byte)Math.Clamp(Math.Round(w0+w1+w2+w3),0,255);pixels[target+3]=alpha;
                    for(int channel=0;channel<3;channel++)pixels[target+channel]=(byte)Math.Clamp(Math.Round((w0*a.Data[a0+channel]+w1*a.Data[a1+channel]+w2*b.Data[b0+channel]+w3*b.Data[b1+channel])/255),0,alpha);
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
            var result=BitmapSource.Create(width,height,96,96,PixelFormats.Pbgra32,null,pixels,width*4);result.Freeze();return result;
        }
    }

    public AppendResult TryAppend(BitmapSource frame, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LastOffset = 0; LastConfidence = 0;
            if (frame.PixelWidth != Width || frame.PixelHeight != FrameHeight)
                return NoMatch("选区尺寸发生变化，已暂停。可保存当前有效部分。");
            byte[] next = Read(frame);
            var unchanged = ComparePixels(_last, next, 0, cancellationToken);
            if (unchanged.Mean == 0)
            {
                LastConfidence = 1; LastMessage = "画面未变化，等待继续滚动。"; return AppendResult.Unchanged;
            }
            int columns = Math.Min(32, Width);
            var previousSignature = Signature(_last, columns); var nextSignature = Signature(next, columns);
            if (Texture(previousSignature, columns) < 2.0 || Texture(nextSignature, columns) < 2.0)
                return NoMatch("画面缺少可区分的细节，无法可靠拼接。已暂停。");
            int maxOffset = Math.Min((int)(FrameHeight * .72), FrameHeight - 32);
            double best = double.MaxValue; int bestOffset = 0;
            var scores = new double[maxOffset + 1];
            for (int shift = 1; shift <= maxOffset; shift++)
            {
                if ((shift & 7) == 0) cancellationToken.ThrowIfCancellationRequested();
                double error = 0; int count = 0;
                // Sample each row's horizontal fingerprint; work is bounded by the captured frame height.
                int rowStep = Math.Max(1, FrameHeight / 220);
                for (int y = 0; y < FrameHeight - shift; y += rowStep)
                for (int x = 0; x < columns; x++)
                {
                    error += Math.Abs(previousSignature[(y + shift) * columns + x] - nextSignature[y * columns + x]); count++;
                }
                scores[shift] = error / count;
                if (scores[shift] < best) { best = scores[shift]; bestOffset = shift; }
            }
            if (bestOffset == 0 || best > 2.5) return NoMatch("找不到可靠重叠。请避免大幅跳动、横移、向上滚动或动态内容。");
            double alternative = double.MaxValue;
            for (int shift = 1; shift <= maxOffset; shift++) if (Math.Abs(shift - bestOffset) > 2) alternative = Math.Min(alternative, scores[shift]);
            if (alternative <= best + .8 || (best > .2 && alternative < best * 1.8))
                return NoMatch("存在多个相似位置，可能是重复纹理。已暂停，未追加不确定内容。");
            var check = ComparePixels(_last, next, bestOffset, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            // Candidate discovery is sampled, but acceptance must check every pixel: otherwise
            // small changed regions between sample points can be silently lost in the overlap.
            if (check.Mean != 0)
                return NoMatch("重叠区域发生变化。请排除固定栏、鼠标提示和动画后重新开始。");
            int newHeight = checked(Height + bestOffset);
            if (!Fits(newHeight)) { LastMessage = "已达到内存或长度上限，请保存当前有效部分。"; return AppendResult.Limit; }
            int bytes = checked(bestOffset * Width * 4);
            var addition = new byte[bytes];
            Buffer.BlockCopy(next, next.Length - bytes, addition, 0, bytes);
            cancellationToken.ThrowIfCancellationRequested();
            _segments.Add(addition); _last = next; _composite = null; Height = newHeight;
            LastOffset = bestOffset; LastConfidence = Math.Clamp(1 - check.Mean / 20, 0, 1);
            LastMessage = $"已追加 {bestOffset} 行，当前 {Width} × {Height} 像素。";
            return AppendResult.Appended;
        }
    }

    private AppendResult NoMatch(string message) { LastMessage = message; return AppendResult.NoMatch; }
    private bool Fits(int height)
    {
        long pixels = (long)Width * height;
        // Retained segments + materialization + WPF copy + a previous composite still held by the view,
        // plus current/next frame buffers. This is conservative pixel accounting, not a process peak guarantee.
        long peak = pixels * 16 + (long)Width * FrameHeight * 8;
        return height <= _maxHeight && pixels <= _maxPixels && peak <= _memoryBudget;
    }

    private static byte[] Read(BitmapSource frame)
    {
        BitmapSource source = frame.Format == PixelFormats.Bgra32 ? frame : new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[checked(frame.PixelWidth * frame.PixelHeight * 4)]; source.CopyPixels(pixels, frame.PixelWidth * 4, 0); return pixels;
    }
    private double[] Signature(byte[] data, int columns)
    {
        var result = new double[FrameHeight * columns];
        for (int y = 0; y < FrameHeight; y++)
        for (int x = 0; x < columns; x++)
        {
            int px = (int)((x + .5) * Width / columns); px = Math.Min(px, Width - 1);
            int i = (y * Width + px) * 4;
            result[y * columns + x] = (data[i] * 29 + data[i + 1] * 150 + data[i + 2] * 77) / 256.0;
        }
        return result;
    }
    private static double Texture(double[] signature, int columns)
    {
        double delta = 0;
        for (int i = columns; i < signature.Length; i++) delta += Math.Abs(signature[i] - signature[i - columns]);
        return delta / Math.Max(1, signature.Length - columns);
    }
    private (double Mean, double BadFraction, double WorstRow) ComparePixels(byte[] previous, byte[] next, int shift, CancellationToken cancellationToken)
    {
        double error = 0, worst = 0; long count = 0, bad = 0;
        for (int y = 0; y < FrameHeight - shift; y++)
        {
            if ((y & 31) == 0) cancellationToken.ThrowIfCancellationRequested();
            double rowError = 0; int rowCount = 0;
            for (int x = 0; x < Width; x++)
            {
                int a = ((y + shift) * Width + x) * 4, b = (y * Width + x) * 4;
                int d = Math.Max(Math.Abs(previous[a + 3] - next[b + 3]), Math.Max(Math.Abs(previous[a] - next[b]), Math.Max(Math.Abs(previous[a + 1] - next[b + 1]), Math.Abs(previous[a + 2] - next[b + 2]))));
                error += d; rowError += d; count++; rowCount++; if (d > 24) bad++;
            }
            worst = Math.Max(worst, rowError / Math.Max(1, rowCount));
        }
        return (error / Math.Max(1, count), (double)bad / Math.Max(1, count), worst);
    }
}
