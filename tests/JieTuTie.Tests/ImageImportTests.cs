// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Imaging;

namespace JieTuTie.Tests;
internal static partial class Program
{
    static partial void RunImageImportTests()
    {
        // Explicit visual goldens: source cells are AB / CD / EF, independent of the transform code.
        // EXIF orientation values: https://developer.android.com/reference/androidx/exifinterface/media/ExifInterface
        var colors=new[]{Colors.Red,Colors.Lime,Colors.Blue,Colors.Yellow,Colors.Magenta,Colors.Cyan};
        var bytes=new byte[80*120*4];
        for(int y=0;y<120;y++)for(int x=0;x<80;x++){var color=colors[(y/40)*2+x/40];int p=(y*80+x)*4;bytes[p]=color.B;bytes[p+1]=color.G;bytes[p+2]=color.R;bytes[p+3]=255;}
        var source=BitmapSource.Create(80,120,96,96,PixelFormats.Bgra32,null,bytes,320);source.Freeze();
        var goldens=new[]{new[]{0,1,2,3,4,5},new[]{1,0,3,2,5,4},new[]{5,4,3,2,1,0},new[]{4,5,2,3,0,1},new[]{0,2,4,1,3,5},new[]{4,2,0,5,3,1},new[]{5,3,1,4,2,0},new[]{1,3,5,0,2,4}};
        for(ushort orientation=1;orientation<=8;orientation++)
        {
            ushort tag=orientation;
            Test("EXIF orientation "+tag+" imports the correct asymmetric pixel layout",()=>{
                string path=Path.Combine(_scratch,"orientation-grid-"+tag+".jpg");
                var metadata=new BitmapMetadata("jpg");metadata.SetQuery("/app1/ifd/{ushort=274}",tag);
                var encoder=new JpegBitmapEncoder{QualityLevel=100};encoder.Frames.Add(BitmapFrame.Create(source,null,metadata,null));
                using(var stream=File.Create(path))encoder.Save(stream);
                var imported=ImageIO.Import(path);int columns=tag>=5?3:2,rows=tag>=5?2:3;
                Equal(columns*40,imported.PixelWidth);Equal(rows*40,imported.PixelHeight);
                for(int i=0;i<6;i++)
                {
                    var expected=colors[goldens[tag-1][i]];var actual=Pixel(imported,(i%columns)*40+20,(i/columns)*40+20);
                    True(Math.Abs(expected.R-actual.R)<=8&&Math.Abs(expected.G-actual.G)<=8&&Math.Abs(expected.B-actual.B)<=8);
                }
                Equal(96.0,imported.DpiX);True(imported.IsFrozen);
            });
        }
    }
}
