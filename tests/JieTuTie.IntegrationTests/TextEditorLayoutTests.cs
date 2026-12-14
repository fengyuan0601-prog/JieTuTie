using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Imaging;

internal static partial class Program
{
    private static void DrainTextLayout(EditorWindow editor)
    {
        for(int pass=0;pass<2;pass++){var frame=new DispatcherFrame();editor.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(()=>frame.Continue=false));Dispatcher.PushFrame(frame);ArrangeContent(editor,editor.Width,editor.Height);}
    }
    private static bool TextCardFitsExtent(EditorWindow editor)
    {
        var card=Field<Border>(editor,"textEditor");var canvas=Field<Canvas>(editor,"canvas");
        Rect bounds=card.TransformToAncestor(canvas).TransformBounds(new Rect(card.RenderSize));
        bool fits=bounds.Left>=-.1&&bounds.Top>=-.1&&bounds.Right<=canvas.ActualWidth+.1&&bounds.Bottom<=canvas.ActualHeight+.1;
        if(!fits)Console.WriteLine($"LAYOUT extent card={bounds}, canvas={canvas.ActualWidth}x{canvas.ActualHeight}, desired={card.DesiredSize}");return fits;
    }
    private static double EffectiveTextFont(EditorWindow editor)
    {
        var input=Field<TextBox>(editor,"editingText");var transform=input.TransformToAncestor((FrameworkElement)editor.Content);
        return input.FontSize*(transform.Transform(new Point(1,0))-transform.Transform(new Point(0,0))).Length;
    }
    private static bool TextCardFitsVisibleViewport(EditorWindow editor)
    {
        var viewport=Field<ScrollViewer>(editor,"viewport");var presenter=viewport.Template.FindName("PART_ScrollContentPresenter",viewport) as FrameworkElement;
        if(presenter==null)return false;var card=Field<Border>(editor,"textEditor");Rect bounds=card.TransformToAncestor(presenter).TransformBounds(new Rect(card.RenderSize));
        bool fits=bounds.Left>=-.5&&bounds.Top>=-.5&&bounds.Right<=presenter.ActualWidth+.5&&bounds.Bottom<=presenter.ActualHeight+.5;
        if(!fits)Console.WriteLine($"LAYOUT text card={bounds}, visible presenter={presenter.ActualWidth}x{presenter.ActualHeight}, scroll={viewport.HorizontalOffset},{viewport.VerticalOffset}");return fits;
    }
    private static void TestTextEditorLayout()
    {
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});
            foreach(var spec in new[]{(w:16,h:16,z:8.0),(w:1000,h:360,z:1.0),(w:256,h:5880,z:0.0)})
            {
                var doc=new CaptureDocument(Image(spec.w,spec.h));var editor=new EditorWindow(doc);
                try
                {
                    ArrangeContent(editor,760,500);if(spec.z>0)Invoke(editor,"SetZoom",spec.z);else Invoke(editor,"FitView");
                    var annotation=new Annotation{Kind=AnnotationKind.Text,Start=new Point(spec.w-5,spec.h-5),Text="图片边缘的文字\nSecond line",FontSize=24,Color=Colors.Navy};long revision=doc.Revision;
                    Invoke(editor,"EditText",annotation);ArrangeContent(editor,760,500);DrainTextLayout(editor);
                    var input=Field<TextBox>(editor,"editingText");var card=Field<Border>(editor,"textEditor");var done=LogicalDescendants(card).OfType<Button>().Single(button=>System.Windows.Automation.AutomationProperties.GetName(button)=="完成文字输入");
                    Check(TextCardFitsExtent(editor)&&TextCardFitsVisibleViewport(editor)&&EffectiveTextFont(editor)>=14&&EffectiveTextFont(editor)<=20&&new WindowInteropHelper(editor).Handle==IntPtr.Zero,theme+$" {spec.w}x{spec.h} text entry stays readable and wholly visible in the compact viewport");
                    Field<Grid>(editor,"ocrPanel").Visibility=Visibility.Visible;ArrangeContent(editor,1150,780);bool visibleAcrossZooms=true;
                    foreach(double zoom in new[]{.25,8}){Invoke(editor,"SetZoom",zoom);ArrangeContent(editor,760,500);DrainTextLayout(editor);visibleAcrossZooms&=TextCardFitsExtent(editor)&&TextCardFitsVisibleViewport(editor)&&EffectiveTextFont(editor)>=14;}
                    Check(visibleAcrossZooms&&input.Text==annotation.Text&&doc.Revision==revision&&doc.Annotations.Count==0,theme+$" {spec.w}x{spec.h} resizing, OCR layout and image zoom reveal and preserve pending text without editing the document");
                    done.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));var saved=doc.Annotations.Single();var output=DocumentRenderer.Render(doc);var canvas=Field<Canvas>(editor,"canvas");
                    Check(saved.Start==annotation.Start&&saved.FontSize==24&&saved.Color==Colors.Navy&&saved.Text==annotation.Text&&output.PixelWidth==spec.w&&output.PixelHeight==spec.h&&canvas.Width==spec.w&&canvas.Height==spec.h&&FieldOrNull(editor,"textEditor")==null,theme+$" {spec.w}x{spec.h} completing text preserves source coordinates, output size and ink while removing extra extent");
                }finally{editor.Close();}
            }
            var limited=(CaptureDocument)Activator.CreateInstance(typeof(CaptureDocument),Private|System.Reflection.BindingFlags.Public,null,new object[]{Image(32,32),"合成预算",1000L,1000L},null)!;var failed=new EditorWindow(limited);
            try
            {
                ArrangeContent(failed,760,500);var annotation=new Annotation{Kind=AnnotationKind.Text,Start=new Point(30,30),Text=new string('字',2000)};Invoke(failed,"EditText",annotation);var input=Field<TextBox>(failed,"editingText");
                bool committed=(bool)failed.GetType().GetMethod("CommitText",Private)!.Invoke(failed,null)!;ArrangeContent(failed,760,500);DrainTextLayout(failed);
                bool visibleError = LogicalDescendants(Field<Border>(failed, "textEditor")).OfType<TextBlock>()
                    .Any(t => t.Visibility == Visibility.Visible && t.Text.Contains("输入已保留"));
                Check(!committed&&ReferenceEquals(FieldOrNull(failed,"editingText"),input)&&input.Text==annotation.Text&&limited.Revision==0&&visibleError&&AutomationProperties.GetItemStatus(input).Contains("仍保留")&&TextCardFitsExtent(failed)&&TextCardFitsVisibleViewport(failed),theme+" failed text commit keeps the draft and exposes wholly visible inline failure feedback");
                input.Text="可重试";var done=LogicalDescendants(Field<Border>(failed,"textEditor")).OfType<Button>().Single(button=>System.Windows.Automation.AutomationProperties.GetName(button)=="完成文字输入");done.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(limited.Annotations.Single().Text=="可重试"&&FieldOrNull(failed,"editingText")==null&&FieldOrNull(failed,"textEditor")==null,theme+" a corrected draft can commit through the same completion action after failure");
            }
            finally{if(FieldOrNull(failed,"editingText") is TextBox input)input.Text="";failed.Close();}
        }
        typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});
    }
}
