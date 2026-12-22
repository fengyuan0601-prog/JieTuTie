using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Core;
using JieTuTie.Imaging;

namespace JieTuTie.Platform;

/// <summary>Only user-triggered reads; writes contain independent flattened pixels or explicit plain text.</summary>
public static class ClipboardService
{
    private static HwndSource? owner;
    private static long writeGeneration;
    private static IntPtr Owner => (owner ??= new HwndSource(new HwndSourceParameters("JieTuTie.Clipboard") { Width = 0, Height = 0, WindowStyle = 0 })).Handle;

    public static Task<bool> TrySetImageAsync(BitmapSource flattenedImage)
        => TrySetImageAsync(flattenedImage,static()=>true);

    public static async Task<bool> TrySetImageAsync(BitmapSource flattenedImage,Func<bool> isCurrent)
    {
        ArgumentNullException.ThrowIfNull(flattenedImage);
        ArgumentNullException.ThrowIfNull(isCurrent);
        var request=ReserveWrite(isCurrent);
        if(!request.IsCurrent())return false;
        // Copying a frame strips metadata and all editor-owned state before either format is encoded.
        var normalized = new FormatConvertedBitmap(flattenedImage, PixelFormats.Bgra32, null, 0); normalized.Freeze();
        (byte[] Png,byte[] Dib) data;
        try{data=await Task.Run(()=>EncodeImageForRequest(normalized,request.IsLatest));}
        catch(OperationCanceledException)when(!request.IsLatest()){return false;}
        try
        {
            if(!request.IsCurrent())return false;
            uint pngFormat=NativeMethods.RegisterClipboardFormat("PNG");
            return await SetAsync(new[]{(pngFormat,data.Png),(8u,data.Dib)},request.IsCurrent);
        }
        finally{Array.Clear(data.Png);Array.Clear(data.Dib);}
    }

    public static Task<bool> TrySetTextAsync(string text) => TrySetTextAsync(text,static()=>true);
    public static Task<bool> TrySetTextAsync(string text,Func<bool> isCurrent)
    {
        ArgumentNullException.ThrowIfNull(isCurrent);
        isCurrent=TrackLatestWrite(isCurrent);
        if(!isCurrent())return Task.FromResult(false);
        return SetAsync(new[] { (13u, Encoding.Unicode.GetBytes((text ?? string.Empty) + '\0')) },isCurrent);
    }

    public static BitmapSource? TryGetImage()
    {
        try
        {
            if (Clipboard.ContainsData("PNG") && Clipboard.GetData("PNG") is MemoryStream stream)
            {
                if (stream.CanSeek) stream.Position = 0;
                return DecodePng(stream);
            }
            var image = Clipboard.GetImage();
            if (image != null) CaptureDocument.ValidateDimensions(image.PixelWidth, image.PixelHeight);
            if (image == null) return null;
            image = RepairAlpha(image);
            if (image.CanFreeze) image.Freeze();
            return image;
        }
        catch (ExternalException) { return null; }
        catch (IOException) { return null; }
        catch (NotSupportedException) { return null; }
    }

    // GDI programs often leave the fourth byte of a 32-bit bitmap at zero. WPF reads that as
    // fully transparent, which would make every pasted pixel invisible.
    internal static BitmapSource RepairAlpha(BitmapSource image)
    {
        if (image.Format != PixelFormats.Bgra32) return image;
        var row = new uint[image.PixelWidth];
        for (int y = 0; y < image.PixelHeight; y++)
        {
            image.CopyPixels(new Int32Rect(0, y, row.Length, 1), row, row.Length * 4, 0);
            foreach (uint pixel in row) if (pixel >> 24 != 0) return image;
        }
        return ImageIO.DetachPixels(new FormatConvertedBitmap(image, PixelFormats.Bgr32, null, 0));
    }

    internal static BitmapSource DecodePng(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        // Inspect the PNG header before requesting decoded pixels. The returned source owns its pixels.
        var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnDemand);
        return ImageIO.DetachPixels(decoder.Frames[0]);
    }

    private static (byte[] Png,byte[] Dib) EncodeImage(BitmapSource source)
        =>EncodeImageForRequest(source,static()=>true);

    private static void CheckEncodingCurrent(Func<bool> isLatest)
    {
        if(!isLatest())throw new OperationCanceledException("复制请求已被更新的操作替代。");
    }

    private static (byte[] Png,byte[] Dib) EncodeImageForRequest(BitmapSource source,Func<bool> isLatest)
    {
        ArgumentNullException.ThrowIfNull(source);ArgumentNullException.ThrowIfNull(isLatest);CheckEncodingCurrent(isLatest);
        int width = source.PixelWidth, height = source.PixelHeight, stride = checked(width * 4);
        CaptureDocument.ValidateDimensions(width,height);
        byte[] pixels=new byte[checked(stride*height)];byte[]? dib=null,pngBytes=null;
        try
        {
            source.CopyPixels(pixels,stride,0);CheckEncodingCurrent(isLatest);
            dib=EncodeDib(pixels,width,height,isLatest);
            // A new metadata-free frame preserves the PNG output contract. WIC's Save is synchronous;
            // supersession is checked around it, while managed pixel preparation checks every row.
            var clean=BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,pixels,stride);clean.Freeze();
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(clean));CheckEncodingCurrent(isLatest);
            using var stream=new MemoryStream();png.Save(stream);CheckEncodingCurrent(isLatest);
            pngBytes=stream.ToArray();CheckEncodingCurrent(isLatest);return(pngBytes,dib);
        }
        catch{if(dib!=null)Array.Clear(dib);if(pngBytes!=null)Array.Clear(pngBytes);throw;}
        finally{Array.Clear(pixels);}
    }

    internal static byte[] EncodeDib(ReadOnlySpan<byte> pixels,int width,int height,Func<bool> isLatest)
    {
        ArgumentNullException.ThrowIfNull(isLatest);CaptureDocument.ValidateDimensions(width,height);int stride=checked(width*4);
        if(pixels.Length!=checked(stride*height))throw new ArgumentException("BGRA 像素长度与图片尺寸不一致。",nameof(pixels));
        CheckEncodingCurrent(isLatest);var dib=new byte[checked(40+pixels.Length)];
        try
        {
            BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(0,4),40);BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(4,4),width);BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(8,4),height);
            BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(12,2),1);BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(14,2),32);BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(20,4),(uint)pixels.Length);
            // Fill one final buffer directly, retaining bottom-up rows and the previous white blend.
            for(int y=0;y<height;y++)
            {
                CheckEncodingCurrent(isLatest);int source=y*stride,target=40+(height-1-y)*stride;
                for(int x=0;x<stride;x+=4)
                {
                    int p=source+x,t=target+x,alpha=pixels[p+3];
                    if(alpha==255){dib[t]=pixels[p];dib[t+1]=pixels[p+1];dib[t+2]=pixels[p+2];}
                    else if(alpha==0){dib[t]=255;dib[t+1]=255;dib[t+2]=255;}
                    else{int white=255*(255-alpha)+127;dib[t]=(byte)((pixels[p]*alpha+white)/255);dib[t+1]=(byte)((pixels[p+1]*alpha+white)/255);dib[t+2]=(byte)((pixels[p+2]*alpha+white)/255);}
                    dib[t+3]=255;
                }
            }
            CheckEncodingCurrent(isLatest);return dib;
        }
        catch{Array.Clear(dib);throw;}
    }

    internal enum WriteOutcome{Busy,Failed,Written,Partial}
    // A later explicit copy supersedes older encoding/retries, including requests from another window.
    // Only an integer is retained globally; no document, image or text is held by this policy.
    internal static Func<bool> TrackLatestWrite(Func<bool> isCurrent)
    {
        var request=ReserveWrite(isCurrent);return request.IsCurrent;
    }
    private readonly record struct WriteRequest(long Generation,Func<bool>? SourceCurrent)
    {
        // This check is safe on the encoding worker. The caller predicate may access WPF controls.
        public bool IsLatest()=>SourceCurrent!=null&&Volatile.Read(ref writeGeneration)==Generation;
        public bool IsCurrent()=>IsLatest()&&SourceCurrent!();
    }
    private static WriteRequest ReserveWrite(Func<bool> isCurrent)
    {
        ArgumentNullException.ThrowIfNull(isCurrent);
        if(!isCurrent())return default;
        long generation=Interlocked.Increment(ref writeGeneration);
        return new WriteRequest(generation,isCurrent);
    }
    // The real writer and synthetic tests share this retry policy. No native APIs are called here.
    internal static async Task<bool> RetryWriteAsync(Func<bool> isCurrent,Func<WriteOutcome> attemptWrite,Func<int,Task> delay)
    {
        for(int attempt=0;attempt<7;attempt++)
        {
            if(!isCurrent())return false;
            var result=attemptWrite();
            if (result == WriteOutcome.Partial)
                throw new InvalidOperationException("剪贴板只收到部分图片格式。部分应用可能无法粘贴，请重试或另存为。");
            if(result!=WriteOutcome.Busy)return result==WriteOutcome.Written;
            await delay(45+attempt*20);
        }
        return false;
    }

    // Run only after the caller has opened and cleared the clipboard.
    internal static WriteOutcome TransferFormats(IReadOnlyList<(uint Format, byte[] Bytes)> items,
        IntPtr[] allocations, Func<uint, IntPtr, IntPtr> transfer)
    {
        int written = 0;
        for (int i = 0; i < items.Count; i++)
        {
            if (transfer(items[i].Format, allocations[i]) == IntPtr.Zero) continue;
            allocations[i] = IntPtr.Zero; // The receiving clipboard owns this handle.
            written++;
        }
        if (written == 0) return WriteOutcome.Failed;
        return written == items.Count ? WriteOutcome.Written : WriteOutcome.Partial;
    }

    private static async Task<bool> SetAsync(IReadOnlyList<(uint Format, byte[] Bytes)> items,Func<bool> isCurrent)
    {
        var allocations = new IntPtr[items.Count];
        try
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Format == 0) return false;
                allocations[i] = NativeMethods.GlobalAlloc(0x0042, (UIntPtr)items[i].Bytes.Length);
                if (allocations[i] == IntPtr.Zero) return false;
                IntPtr pointer = NativeMethods.GlobalLock(allocations[i]); if (pointer == IntPtr.Zero) return false;
                try { Marshal.Copy(items[i].Bytes, 0, pointer, items[i].Bytes.Length); } finally { NativeMethods.GlobalUnlock(allocations[i]); }
            }
            return await RetryWriteAsync(isCurrent,()=>
            {
                if (!NativeMethods.OpenClipboard(Owner)) return WriteOutcome.Busy;
                try
                {
                    // Recheck after acquiring the clipboard, before removing any previous contents.
                    if(!isCurrent()||!NativeMethods.EmptyClipboard())return WriteOutcome.Failed;
                    return TransferFormats(items, allocations, NativeMethods.SetClipboardData);
                }
                finally { NativeMethods.CloseClipboard(); }
            },milliseconds=>Task.Delay(milliseconds));
        }
        finally { foreach (var allocation in allocations) if (allocation != IntPtr.Zero) NativeMethods.GlobalFree(allocation); }
    }
}
