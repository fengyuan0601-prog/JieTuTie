using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static partial class Program
{
    private sealed record ExpandedSpec(string Id,string Font,double Size,bool Dark,string[] Lines);
    private static void GenerateExpanded(string root)
    {
        if(!root.StartsWith(@"E:\",StringComparison.OrdinalIgnoreCase)||Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())throw new IOException("Use a new empty E: dataset directory.");Directory.CreateDirectory(root);
        var cases=new[]{
            new ExpandedSpec("small-cn14","Microsoft YaHei",14,false,new[]{"订单编号：JT20261102","请核对数量和交付日期。","保存当前结果，可继续编辑。"}),
            new ExpandedSpec("mixed16","Microsoft YaHei",16,false,new[]{"截图贴 OCR 本地识别","Part A123 / Qty 48 / 2026-11-02","文本可编辑，图像保留原始像素。"}),
            new ExpandedSpec("codes-segoe14","Segoe UI",14,false,new[]{"Serial IL0188 / Lot B5029","Invoice: 2026-11-02","Total 928.50 USD"}),
            new ExpandedSpec("codes-consolas16","Consolas",16,false,new[]{"A0 O0 I1 l1 8B S5","user_id: ITEM-0188","path = source/file_01.cs"}),
            new ExpandedSpec("dark-cn14","Microsoft YaHei",14,true,new[]{"深色界面文字识别","本地运行，无需上传图片。","版本：2026.11.02"}),
            new ExpandedSpec("dark-latin16","Segoe UI",16,true,new[]{"Local OCR - Dark background","Reference: IL0188 / B5029","Save changes and continue"}),
            new ExpandedSpec("table12","Microsoft YaHei",12,false,new[]{"项目 Item     数量 Qty     金额 Amount","轴承 A0188     12           128.50","电机 B5029     04           960.00","合计 Total                 1088.50"}),
            new ExpandedSpec("body24","Microsoft YaHei",24,false,new[]{"修正文字顺序，保留图像位置。","Offline OCR keeps the source pixels.","混合方向需要保守处理。"})};
        var fixtures=new List<object>();var fonts=new Dictionary<string,string>();
        void Render(ExpandedSpec spec,bool inverted,int flippedLine=-1,string suffix="")
        {
            var typeface=new Typeface(spec.Font);if(!typeface.TryGetGlyphTypeface(out var glyph))throw new InvalidOperationException("Missing font "+spec.Font);fonts[spec.Font]=Hash(glyph.FontUri.LocalPath);
            const int width=1000,height=260;var visual=new DrawingVisual();var lines=new List<object>();using(var dc=visual.RenderOpen())
            {
                dc.DrawRectangle(spec.Dark?Brushes.Black:Brushes.White,null,new Rect(0,0,width,height));if(inverted)dc.PushTransform(new RotateTransform(180,width/2.0,height/2.0));
                for(int i=0;i<spec.Lines.Length;i++)
                {
                    var text=new FormattedText(spec.Lines[i],CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,typeface,spec.Size,spec.Dark?Brushes.White:Brushes.Black,1);var bounds=new Rect(28,24+i*(spec.Size*1.8+8),text.Width,text.Height);
                    if(i==flippedLine)dc.PushTransform(new RotateTransform(180,bounds.X+bounds.Width/2,bounds.Y+bounds.Height/2));dc.DrawText(text,bounds.TopLeft);if(i==flippedLine)dc.Pop();
                    var physical=inverted?new Rect(width-bounds.Right,height-bounds.Bottom,bounds.Width,bounds.Height):bounds;lines.Add(new{Text=spec.Lines[i],Bounds=new{physical.X,physical.Y,physical.Width,physical.Height}});
                }
                if(inverted)dc.Pop();
            }
            var image=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);image.Render(visual);image.Freeze();string id=spec.Id+(inverted?"-180":"-upright")+suffix,file=id+".png";var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));using(var output=File.Create(Path.Combine(root,file)))png.Save(output);
            fixtures.Add(new{Id=id,Description="Self-authored "+spec.Id+(flippedLine>=0?" with mixed per-line orientation":""),File=file,Sha256=Hash(Path.Combine(root,file)),Width=width,Height=height,Lines=lines,ExpectedWholeImageInverted=inverted,MixedOrientation=flippedLine>=0});
        }
        foreach(var spec in cases){Render(spec,false);Render(spec,true);}
        Render(cases[^1],false,2,"-mixed-last");Render(cases[^1],false,0,"-mixed-first");var numeric=new ExpandedSpec("numeric","Segoe UI",20,false,new[]{"1234567890","2026.11.02","0188 5029 8080"});Render(numeric,false);Render(numeric,true);
        Render(new ExpandedSpec("blank-light","Segoe UI",16,false,Array.Empty<string>()),false);Render(new ExpandedSpec("blank-dark","Segoe UI",16,true,Array.Empty<string>()),false);
        File.WriteAllText(Path.Combine(root,"dataset.json"),JsonSerializer.Serialize(new{Version="jietutie-self-authored-ocr-v2",Origin="Self-authored frozen pixels for expanded regression/challenge coverage. No user screenshots. No claim of independent real-world accuracy; paired modes inspect every case.",FontFileSha256=fonts,Cases=fixtures},new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine("Generated "+fixtures.Count+" self-authored fixtures: "+root);
    }
}
