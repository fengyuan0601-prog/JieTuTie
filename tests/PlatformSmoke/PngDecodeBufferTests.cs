using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Platform;

internal static partial class Program
{
    private static void TestPngDecodeBuffer(Action<bool,string> check)
    {
        string root=Path.Combine(AppContext.BaseDirectory,"samples","png-decode");
        using var reference=JsonDocument.Parse(File.ReadAllText(Path.Combine(root,"reference.json")));
        var detached=new System.Collections.Generic.List<(BitmapSource Image,string Hash)>();
        static string Hash(byte[] data)=>Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
        static string PixelHash(BitmapSource image){var pixels=new byte[image.PixelWidth*image.PixelHeight*4];image.CopyPixels(pixels,image.PixelWidth*4,0);return Hash(pixels);}
        foreach(var entry in reference.RootElement.GetProperty("fixtures").EnumerateArray())
        {
            string name=entry.GetProperty("name").GetString()!;if(name!=Path.GetFileName(name))throw new InvalidDataException("Unexpected PNG fixture path.");
            byte[] encoded=File.ReadAllBytes(Path.Combine(root,name));BitmapSource image;
            using(var stream=new MemoryStream(encoded,false))image=ClipboardService.DecodePng(stream);
            string expected=entry.GetProperty("pixelSha256").GetString()!;
            check(Hash(encoded)==entry.GetProperty("inputSha256").GetString()&&image.PixelWidth==entry.GetProperty("width").GetInt32()&&image.PixelHeight==entry.GetProperty("height").GetInt32()&&image.IsFrozen&&image.Format==PixelFormats.Bgra32&&image.DpiX==96&&image.DpiY==96&&PixelHash(image)==expected,"pure PNG "+name+" preserves pinned pixels, alpha and dimensions after its input stream closes");
            detached.Add((image,expected));
        }
        check(detached.Count==5&&Task.Run(()=>detached.All(row=>PixelHash(row.Image)==row.Hash)).GetAwaiter().GetResult()&&typeof(ClipboardService).GetField("owner",BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null)==null,"all detached normalized PNG outputs support worker reads without creating a clipboard owner");
    }
}
