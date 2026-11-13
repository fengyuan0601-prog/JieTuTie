// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Ocr;

internal static partial class Program
{
    private const string DatasetVersion="jietutie-synthetic-ocr-v1";
    private static readonly JsonSerializerOptions Json=new(){WriteIndented=true};
    private sealed record CaseSpec(string Id,string Description,int Width,int Height,double FontSize,bool Dark,int Rotation,int JpegQuality,string[] Lines);
    private sealed record Box(double X,double Y,double Width,double Height);
    private sealed record TruthLine(string Text,Box Bounds);
    private sealed record Fixture(string Id,string Description,string File,string Sha256,int Width,int Height,TruthLine[] Lines);
    private sealed record Dataset(string Version,string Origin,string? Font,JsonElement FontFileSha256,string? Normalization,Fixture[] Cases);
    private sealed record EditCounts(int Substitutions,int Deletions,int Insertions){public int Distance=>Substitutions+Deletions+Insertions;}
    private static readonly CaseSpec[] Cases={
        new("mixed-40","大字号中英文基线",1000,360,40,false,0,0,new[]{"截图贴 中文识别测试","JieTuTie OCR 2026 A12345","SECRET 987654"}),
        new("chinese-24","普通字号中文及标点",1040,260,24,false,0,0,new[]{"截图、标注，随手贴。","文字识别在本机完成，不需要账号。","保存失败后保留图像，可以重试。"}),
        new("latin-16","小字号英文、日期、小数和易混淆字符",900,230,16,false,0,0,new[]{"Invoice 2026-10-30","Total 1234.56 USD","A0 O0 I1 l1 8B S5"}),
        new("dense-20","密集中文多行",1100,360,20,false,0,0,new[]{"第一行：打开截图工具，选择需要保存的区域。","第二行：添加矩形、箭头、文字与不透明遮挡。","第三行：撤销和重做应保持可编辑对象的顺序。","第四行：缩放贴图不会改变导出图片的像素。","第五行：图像更改后，旧的文字识别结果失效。","第六行：这里只使用自制内容，不读取用户图片。"}),
        new("dark-28","深色背景白色文字",1000,230,28,true,0,0,new[]{"深色背景 中文测试","Dark mode: JieTuTie 2026"}),
        new("rotated-180","整图倒置，记录方向处理和阅读顺序",1000,230,32,false,180,0,new[]{"倒置文字识别测试","JieTuTie upside down 180"}),
        new("jpeg-40","质量 40 的有损 JPEG",1040,260,24,false,0,40,new[]{"压缩图片 中文与英文混排","JPEG quality 40: ABC 123456","重复压缩可能造成文字细节损失。"}),
        new("blank","空白输入，观察误检",640,240,28,false,0,0,Array.Empty<string>())
    };

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            Process.GetCurrentProcess().PriorityClass=ProcessPriorityClass.BelowNormal;
            SelfCheckMetrics();
            if(args.Length!=2||args[0] is not ("--generate" or "--generate-v2" or "--evaluate"))throw new ArgumentException("Usage: OcrCorpus --generate|--generate-v2|--evaluate <E:\\...\\dataset-directory>");
            string root=Path.GetFullPath(args[1]);
            if(!root.StartsWith(@"E:\",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Generated data and reports must remain on E:.");
            if(args[0]=="--generate")Generate(root);else if(args[0]=="--generate-v2")GenerateExpanded(root);else Evaluate(root);
            return 0;
        }
        catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
    private static string Hash(string file){using var stream=File.OpenRead(file);return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();}
    private static void Generate(string root)
    {
        if(Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())throw new IOException("Refusing to overwrite an existing corpus; choose a new versioned directory.");
        Directory.CreateDirectory(root);var fixtures=new List<Fixture>();var typeface=new Typeface("Microsoft YaHei");
        if(!typeface.TryGetGlyphTypeface(out var glyph))throw new InvalidOperationException("Required Microsoft YaHei font is unavailable.");
        foreach(var spec in Cases)
        {
            var visual=new DrawingVisual();var truth=new List<TruthLine>();
            using(var dc=visual.RenderOpen())
            {
                dc.DrawRectangle(spec.Dark?Brushes.Black:Brushes.White,null,new Rect(0,0,spec.Width,spec.Height));
                if(spec.Rotation==180)dc.PushTransform(new RotateTransform(180,spec.Width/2.0,spec.Height/2.0));
                for(int i=0;i<spec.Lines.Length;i++)
                {
                    double y=24+i*(spec.FontSize*1.7);var text=new FormattedText(spec.Lines[i],CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,typeface,spec.FontSize,spec.Dark?Brushes.White:Brushes.Black,1);
                    dc.DrawText(text,new Point(28,y));var r=new Rect(28,y,text.Width,text.Height);
                    if(spec.Rotation==180)r=new Rect(spec.Width-r.Right,spec.Height-r.Bottom,r.Width,r.Height);
                    truth.Add(new TruthLine(spec.Lines[i],new Box(r.X,r.Y,r.Width,r.Height)));
                }
                if(spec.Rotation==180)dc.Pop();
            }
            var image=new RenderTargetBitmap(spec.Width,spec.Height,96,96,PixelFormats.Pbgra32);image.Render(visual);image.Freeze();
            string file=spec.Id+(spec.JpegQuality>0?".jpg":".png");BitmapEncoder encoder=spec.JpegQuality>0?new JpegBitmapEncoder{QualityLevel=spec.JpegQuality}:new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
            using(var output=File.Create(Path.Combine(root,file)))encoder.Save(output);
            fixtures.Add(new Fixture(spec.Id,spec.Description,file,Hash(Path.Combine(root,file)),spec.Width,spec.Height,truth.ToArray()));
        }
        var dataset=new Dataset(DatasetVersion,"Self-authored text rendered in-process; no user images or desktop capture.","Microsoft YaHei",JsonSerializer.SerializeToElement(Hash(glyph.FontUri.LocalPath)),"Unicode NFC, remove Unicode whitespace, preserve case/punctuation; Unicode scalar Levenshtein; CER can exceed 1.",fixtures.ToArray());
        File.WriteAllText(Path.Combine(root,"dataset.json"),JsonSerializer.Serialize(dataset,Json));Console.WriteLine($"Generated {fixtures.Count} immutable fixtures at {root}");
    }
    private static void Evaluate(string root)
    {
        string manifest=Path.Combine(root,"dataset.json");var data=JsonSerializer.Deserialize<Dataset>(File.ReadAllText(manifest))??throw new InvalidDataException("Missing manifest");
        int expectedCount=data.Version==DatasetVersion?Cases.Length:data.Version=="jietutie-self-authored-ocr-v2"?22:0;
        if(expectedCount==0||data.Cases.Length!=expectedCount||data.Cases.Select(c=>c.Id).Distinct().Count()!=expectedCount)throw new InvalidDataException("Unexpected dataset version or duplicate/missing cases");
        // Validate every fixture before starting inference; evaluation never rewrites fixtures.
        foreach(var item in data.Cases){if(Path.GetFileName(item.File)!=item.File||Hash(Path.Combine(root,item.File))!=item.Sha256)throw new InvalidDataException("Fixture hash mismatch: "+item.Id);}
        string run=Path.Combine(root,"runs",DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ",CultureInfo.InvariantCulture));Directory.CreateDirectory(run);
        using var ocr=new OcrService();if(!ocr.IsAvailable)throw new InvalidOperationException(ocr.AvailabilityError);
        var reports=new List<object>();var summary=new StringBuilder("# 固定 OCR 合成测试集评估\n\n只使用自制固定图片和本地模型；未显示窗口、访问剪贴板、采集桌面或断开网卡。CER 按 NFC、去空白后的 Unicode 标量编辑距离计算，保留大小写和标点；这组结果不能代表真实截图总体识别率。\n\n| 样本 | 期望字符 | 错字 | 漏字 | 多字 | CER | 行框匹配 | ms |\n| --- | ---: | ---: | ---: | ---: | ---: | --- | ---: |\n");
        int totalExpected=0,totalDistance=0,errors=0;long revision=1;
        foreach(var item in data.Cases)
        {
            BitmapSource image;using(var stream=File.OpenRead(Path.Combine(root,item.File))){image=BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);image.Freeze();}
            if(image.PixelWidth!=item.Width||image.PixelHeight!=item.Height)throw new InvalidDataException("Fixture dimensions changed: "+item.Id);
            var timer=Stopwatch.StartNew();var result=ocr.RecognizeAsync(image,revision++,CancellationToken.None).GetAwaiter().GetResult();timer.Stop();
            bool valid=result.Lines.All(l=>double.IsFinite(l.Confidence)&&l.Confidence>=0&&l.Confidence<=1&&double.IsFinite(l.Bounds.X)&&double.IsFinite(l.Bounds.Y)&&l.Bounds.Width>0&&l.Bounds.Height>0&&l.Bounds.Left>=0&&l.Bounds.Top>=0&&l.Bounds.Right<=item.Width&&l.Bounds.Bottom<=item.Height);
            if(!valid)throw new InvalidDataException("Invalid source-pixel box or confidence: "+item.Id);
            string expected=string.Join("\n",item.Lines.Select(l=>l.Text));var edits=Compare(expected,result.Text);int expectedLength=Normalize(expected).Length;double cer=(double)edits.Distance/Math.Max(1,expectedLength);
            int matched=item.Lines.Count(truth=>result.Lines.Any(line=>Overlaps(truth.Bounds,line.Bounds)));
            var expectedLines=item.Lines.Select(l=>new string(l.Text.Normalize(NormalizationForm.FormC).Where(c=>!char.IsWhiteSpace(c)).ToArray())).ToArray();
            var recognizedLines=result.Lines.Select(l=>new string(l.Text.Normalize(NormalizationForm.FormC).Where(c=>!char.IsWhiteSpace(c)).ToArray())).ToArray();
            bool lineOrderOnly=!expectedLines.SequenceEqual(recognizedLines)&&expectedLines.OrderBy(l=>l,StringComparer.Ordinal).SequenceEqual(recognizedLines.OrderBy(l=>l,StringComparer.Ordinal));
            totalExpected+=expectedLength;totalDistance+=edits.Distance;if(edits.Distance>0)errors++;
            reports.Add(new{item.Id,item.Description,item.Sha256,expected,actual=result.Text,expectedCharacters=expectedLength,edits,cer,lineOrderOnly,result.ReadingOrderCorrected,expectedLineRegions=item.Lines.Length,matchedLineRegions=matched,detectedLines=result.Lines.Count,sourcePixelBoundsValid=valid,elapsedMilliseconds=timer.ElapsedMilliseconds,lines=result.Lines.Select(l=>new{l.Text,bounds=new Box(l.Bounds.X,l.Bounds.Y,l.Bounds.Width,l.Bounds.Height),l.Confidence})});
            summary.AppendLine($"| {item.Id} | {expectedLength} | {edits.Substitutions} | {edits.Deletions} | {edits.Insertions} | {cer:F4} | {matched}/{item.Lines.Length} | {timer.ElapsedMilliseconds} |");
            Console.WriteLine($"{item.Id}: CER={cer:F4}, S/D/I={edits.Substitutions}/{edits.Deletions}/{edits.Insertions}, regions={matched}/{item.Lines.Length}");
        }
        var models=Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory,"models","ch-v5")).Where(f=>f.EndsWith(".onnx",StringComparison.OrdinalIgnoreCase)||f.EndsWith(".txt",StringComparison.OrdinalIgnoreCase)).OrderBy(f=>f,StringComparer.Ordinal).Select(f=>new{file=Path.GetFileName(f),sha256=Hash(f)}).ToArray();
        var report=new{datasetVersion=data.Version,datasetManifestSha256=Hash(manifest),scope=data.Origin,normalization=data.Normalization??"Unicode NFC, remove Unicode whitespace, preserve case/punctuation; Unicode scalar Levenshtein; CER can exceed 1.",ocrSourceSha256=Hash(Path.Combine(AppContext.BaseDirectory,"reference","OcrService.cs.txt")),ocrAssemblySha256=Hash(typeof(OcrService).Assembly.Location),ocrAssemblyProductVersion=FileVersionInfo.GetVersionInfo(typeof(OcrService).Assembly.Location).ProductVersion,processPriority=Process.GetCurrentProcess().PriorityClass.ToString(),models,runtime=Environment.Version.ToString(),os=Environment.OSVersion.ToString(),logicalProcessors=Environment.ProcessorCount,fontSha256=data.FontFileSha256,physicalNetworkDisconnectionTested=false,desktopCapturePerformed=false,clipboardAccessed=false,windowsShown=false,metricSelfChecksPassed=true,fixtureCount=data.Cases.Length,casesWithTextDifferences=errors,totalExpectedCharacters=totalExpected,totalCharacterEdits=totalDistance,aggregateCer=(double)totalDistance/Math.Max(1,totalExpected),cases=reports};
        summary.AppendLine($"\n共 {data.Cases.Length} 个固定样本，{errors} 个存在文字差异；{totalExpected} 个期望字符、{totalDistance} 次编辑，合计 CER={(double)totalDistance/Math.Max(1,totalExpected):F4}。空白样本单独观察误检；首个样本耗时包含模型加载，其余耗时不能作为完整应用性能门槛。\n\n行框匹配仅指检测框与期望行区域重叠达到较小区域面积的 50%，不等于正确识别、字符框或点击复制已验收。倒置样本的期望顺序仍按原文顺序，阅读顺序变化也会计入 CER。JSON 保留每个样本的实际文字、像素框、置信值、错误类型和输入哈希，不能仅挑选成功样本报告。\n");
        File.WriteAllText(Path.Combine(run,"report.json"),JsonSerializer.Serialize(report,Json));File.WriteAllText(Path.Combine(run,"REPORT.md"),summary.ToString());Console.WriteLine("Report: "+run);
    }
    private static bool Overlaps(Box expected,Rect actual){var r=new Rect(expected.X,expected.Y,expected.Width,expected.Height);var intersect=Rect.Intersect(r,actual);return !intersect.IsEmpty&&intersect.Width*intersect.Height>=Math.Min(r.Width*r.Height,actual.Width*actual.Height)*.5;}
    private static Rune[] Normalize(string text)=>text.Normalize(NormalizationForm.FormC).EnumerateRunes().Where(r=>!Rune.IsWhiteSpace(r)).ToArray();
    private static EditCounts Compare(string expected,string actual)
    {
        var a=Normalize(expected);var b=Normalize(actual);var matrix=new int[a.Length+1,b.Length+1];
        for(int i=0;i<=a.Length;i++)matrix[i,0]=i;for(int j=0;j<=b.Length;j++)matrix[0,j]=j;
        for(int i=1;i<=a.Length;i++)for(int j=1;j<=b.Length;j++)matrix[i,j]=Math.Min(matrix[i-1,j-1]+(a[i-1]==b[j-1]?0:1),Math.Min(matrix[i-1,j]+1,matrix[i,j-1]+1));
        int x=a.Length,y=b.Length,s=0,d=0,n=0;
        while(x>0||y>0){if(x>0&&y>0&&a[x-1]==b[y-1]&&matrix[x,y]==matrix[x-1,y-1]){x--;y--;}else if(x>0&&y>0&&matrix[x,y]==matrix[x-1,y-1]+1){s++;x--;y--;}else if(x>0&&matrix[x,y]==matrix[x-1,y]+1){d++;x--;}else{n++;y--;}}
        return new EditCounts(s,d,n);
    }
    private static void SelfCheckMetrics()
    {
        if(Compare("abc","axc")!=new EditCounts(1,0,0)||Compare("abc","ac")!=new EditCounts(0,1,0)||Compare("ab","abc")!=new EditCounts(0,0,1)||Compare("","abc")!=new EditCounts(0,0,3)||Compare("中😀","中😁")!=new EditCounts(1,0,0)||Compare("e\u0301 \n中","é中").Distance!=0)throw new InvalidOperationException("Metric self-check failed");
    }
}
