using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using JieTuTie;

internal static partial class Program
{
    private static void RenderInlineTextCardEvidence(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});
            foreach(var spec in new[]{(scale:1.0,label:"standard",failed:false),(scale:1.5,label:"compact",failed:false),(scale:1.5,label:"failure-compact",failed:true)})
            {
                using var fixture=new InlineTextFixture(scale:spec.scale,limited:spec.failed);fixture.Show(new Point(850,460));var input=Field<TextBox>(fixture.Window,"textEditor");input.Text=spec.failed?string.Join("\n",Enumerable.Repeat("这段自制文字超过本次逻辑标注预算，输入仍会保留。",40)):"把想说的话，完整写下来。\n\n输入保持清晰，图片保留原像素。\n可以换行，也可以继续写很长的内容。\n\n点击完成，回到选区继续标注。\n\n自制文字示例\n第 1 行 · 信息清楚\n第 2 行 · 操作自然\n第 3 行 · 细节一致\n第 4 行 · 继续记录";
                if(spec.failed)Invoke(fixture.Window,"CommitTextEditor");int width=(int)(900/spec.scale),height=(int)(600/spec.scale);ArrangeContent(fixture.Window,width,height);Invoke(fixture.Session,"Refresh");ArrangeContent(fixture.Window,width,height);
                var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bitmap.Render((FrameworkElement)fixture.Window.Content);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));string file="inline-text-"+spec.label+"-"+(theme=="浅色"?"light":"dark")+".png";using(var stream=File.Create(Path.Combine(directory,file)))png.Save(stream);if(!InlineCardFits(fixture)||new WindowInteropHelper(fixture.Window).Handle!=IntPtr.Zero)throw new InvalidOperationException("Inline evidence scope/layout mismatch");Console.WriteLine("Rendered own inline text card: "+file);
            }
        }
        typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});File.WriteAllText(Path.Combine(directory,"RENDER_SCOPE.txt"),"Six own never-shown overlay content renders at 96 DPI, 900x600 and 600x400, light/dark, synthetic negative origin/work-area and 1/1.5 logical scale metadata. Self-authored source image/text, bounded long input and actual logical annotation-budget refusal. No App.Start/Run, shown/native window, actual mouse/keyboard/cursor, desktop frames, clipboard, IME or physical DPI acceptance. These are offscreen WPF content, not real running screenshots.\n");
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] MakeInlineTextCardReferences(bool fail)
    {
        using var fixture=new InlineTextFixture(limited:fail);fixture.Show(new Point(820,480));var input=Field<TextBox>(fixture.Window,"textEditor");input.Text=fail?new string('字',1000):"自制窗口释放\n保留源图坐标";if(fail)Invoke(fixture.Window,"CommitTextEditor");ArrangeContent(fixture.Window,900,600);var card=Field<Border>(fixture.Window,"textEditorCard");if(new WindowInteropHelper(fixture.Window).Handle!=IntPtr.Zero||fixture.Window.IsMouseCaptured)throw new InvalidOperationException("Unexpected native window/capture");return new[]{new WeakReference(fixture.Window),new WeakReference(fixture.Document),new WeakReference(card),new WeakReference(input)};
    }
    private static void RunInlineTextCardResourceProbe(string path)
    {
        var references=new List<WeakReference[]>();for(int i=0;i<40;i++)references.Add(MakeInlineTextCardReferences(i%2==0));
        for(int i=0;i<2;i++){var frame=new DispatcherFrame();Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(()=>frame.Continue=false));Dispatcher.PushFrame(frame);}GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();int[] alive=Enumerable.Range(0,4).Select(index=>references.Count(group=>group[index].IsAlive)).ToArray();bool passed=alive.All(count=>count==0);var report=new{scope="40 own never-shown overlay windows/cards and documents, self-authored source/text and 20 logical budget refusals. Own dispatcher drained before collection. No native windows/capture, actual input, desktop, clipboard, physical DPI, IME, real memory exhaustion or long-running pressure acceptance.",windows=40,logicalFailures=20,dispatcherDrainedBeforeCollection=true,liveWindows=alive[0],liveDocuments=alive[1],liveCards=alive[2],liveInputs=alive[3],passed};Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));if(!passed)throw new InvalidOperationException("Inline text card resource probe failed; report preserved.");Console.WriteLine("PASS: 40 own closed inline text windows/cards and documents released.");
    }
}
