using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Core;

internal static partial class Program
{
    private static BitmapSource TextEvidenceSource(int width,int height)
    {
        var visual=new DrawingVisual();using(var dc=visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White,null,new Rect(0,0,width,height));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(232,236,255)),null,new Rect(24,24,width-48,72));
            for(int row=0;row<(height-120)/52;row++)
            {
                string text=row==0?"把屏幕上的信息，标注清楚。":$"第 {row:00} 行   这是自制排版内容 · 图片与文字在本地处理。";
                dc.DrawText(new FormattedText(text,CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,new Typeface("Microsoft YaHei UI"),24,new SolidColorBrush(Color.FromRgb(23,35,61)),1),new Point(36,112+row*52));
            }
            dc.DrawText(new FormattedText("截图贴  /  标注与桌面参考",CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,new Typeface("Microsoft YaHei UI"),28,new SolidColorBrush(Color.FromRgb(72,91,193)),1),new Point(40,42));
        }
        var source=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);source.Render(visual);source.Freeze();return source;
    }
    private static void RenderTextEditorEvidence(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});string suffix=theme=="浅色"?"light":"dark";
            foreach(string state in new[]{"edge","long-compact","failure-compact"})
            {
                bool limited=state=="failure-compact",longImage=state=="long-compact";int width=state=="edge"?1150:760,height=state=="edge"?780:500;
                var source=TextEvidenceSource(1000,longImage?5880:360);
                var doc=limited?(CaptureDocument)Activator.CreateInstance(typeof(CaptureDocument),Private|System.Reflection.BindingFlags.Public,null,new object[]{source,"自制文字排版",1000L,1000L},null)!:new CaptureDocument(source,"自制文字排版");
                var window=new EditorWindow(doc);
                try
                {
                    ArrangeContent(window,width,height);var annotation=new Annotation{Kind=AnnotationKind.Text,Start=new Point(doc.Width-20,doc.Height-20),FontSize=24,Color=Colors.Navy,Text=limited?string.Join(Environment.NewLine,Enumerable.Repeat("这是用于验证提交失败的自制文字，输入应被保留。",80)):"在图片边缘，也能清楚地输入。\n缩放预览，文字位置保持不变。"};
                    Invoke(window,"EditText",annotation);if(limited)Invoke(window,"CommitText");ArrangeContent(window,width,height);DrainTextLayout(window);
                    var root=(FrameworkElement)window.Content;var background=new DrawingVisual();using(var dc=background.RenderOpen())dc.DrawRectangle((Brush)Application.Current.Resources["Page"],null,new Rect(0,0,width,height));var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bitmap.Render(background);bitmap.Render(root);
                    var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));string file="text-"+state+"-"+suffix+".png";using(var stream=File.Create(Path.Combine(directory,file)))encoder.Save(stream);
                    if(new WindowInteropHelper(window).Handle!=IntPtr.Zero)throw new InvalidOperationException("Text evidence unexpectedly created a native window");Console.WriteLine("Rendered own never-shown text content: "+file);
                }
                finally{if(limited&&FieldOrNull(window,"editingText") is TextBox input)input.Text="";window.Close();}
            }
        }
        typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});
        File.WriteAllText(Path.Combine(directory,"RENDER_SCOPE.txt"),"Six own never-shown WPF content images at 96 DPI: edge 1150x780; long/failed entry 760x500, light/dark. Self-authored source text and white pixels, real layout/controller and logical annotation-budget refusal. No native window, App.Start/Run, desktop, input, clipboard, real IME/focus/hover, file chooser, actual memory exhaustion or physical DPI acceptance.\n");
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] CreateTextProbeReferences(int index)
    {
        bool limited=index%2==0;var source=Image(64,80);
        var doc=limited?(CaptureDocument)Activator.CreateInstance(typeof(CaptureDocument),Private|System.Reflection.BindingFlags.Public,null,new object[]{source,"合成资源",1000L,1000L},null)!:new CaptureDocument(source);
        var window=new EditorWindow(doc);ArrangeContent(window,760,500);Invoke(window,"EditText",new Annotation{Kind=AnnotationKind.Text,Start=new Point(60,75),Text=limited?new string('字',2000):"自制输入"});
        foreach(double zoom in new[]{.125,8,1}){Invoke(window,"SetZoom",zoom);ArrangeContent(window,760,500);}
        if(limited)Invoke(window,"CommitText");var card=Field<Border>(window,"textEditor");var input=Field<TextBox>(window,"editingText");
        var references=new[]{new WeakReference(window),new WeakReference(doc),new WeakReference(card),new WeakReference(input)};
        if(new WindowInteropHelper(window).Handle!=IntPtr.Zero)throw new InvalidOperationException("Text resource probe unexpectedly created a native window");if(limited)input.Text="";window.Close();return references;
    }
    private static void RunTextEditorResourceProbe(string path)
    {
        var references=new List<WeakReference[]>();var elapsed=Stopwatch.StartNew();
        for(int i=0;i<80;i++)references.Add(CreateTextProbeReferences(i));
        GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();var beforeDrain=Enumerable.Range(0,4).Select(index=>references.Count(group=>group[index].IsAlive)).ToArray();
        DrainAndCollect();
        elapsed.Stop();var live=Enumerable.Range(0,4).Select(index=>references.Count(group=>group[index].IsAlive)).ToArray();var process=Process.GetCurrentProcess();
        var report=new{scope="80 never-shown own WPF editors with self-authored pixels, inverse-scaled text cards, three image zooms and 40 logical budget refusals. Same-process before/after own dispatcher-drain comparison records normal queued layout/binding cleanup. No native windows, product startup, desktop/input, clipboard, real IME or actual memory exhaustion. Single bounded sample, not long-running pressure acceptance.",editors=80,failedCommits=40,liveBeforeDispatcherDrain=beforeDrain,dispatcherDrainedBeforeCollection=true,liveWindows=live[0],liveDocuments=live[1],liveCards=live[2],liveInputs=live[3],applicationWindowCount=Application.Current.Windows.Count,elapsedMilliseconds=elapsed.ElapsedMilliseconds,privateBytesSample=process.PrivateMemorySize64,passed=live.All(value=>value==0)&&Application.Current.Windows.Count==0};
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));if(!report.passed)throw new InvalidOperationException("Text editor resource references remain alive");Console.WriteLine("PASS: text editor windows/documents/cards/inputs released in bounded synthetic probe.");
    }
}
