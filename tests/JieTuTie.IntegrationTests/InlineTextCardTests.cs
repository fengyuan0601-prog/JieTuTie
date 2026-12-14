using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Imaging;
using JieTuTie.Platform;

internal static partial class Program
{
    private sealed class InlineTextFixture:IDisposable
    {
        internal readonly object Session;
        internal readonly Window Window;
        internal readonly CaptureDocument Document;
        internal readonly MonitorInfo Monitor;
        internal InlineTextFixture(int width=900,int height=600,double scale=1,bool limited=false)
        {
            var source=TextEvidenceSource(width,height);var bounds=new Int32Rect(-width,-200,width,height);Monitor=new MonitorInfo(IntPtr.Zero,bounds,new Int32Rect(bounds.X,bounds.Y+20,width,height-60),scale,scale,true);
            var sessionType=typeof(CaptureOverlay).GetNestedType("Session",BindingFlags.NonPublic)!;var windowType=typeof(CaptureOverlay).GetNestedType("OverlayWindow",BindingFlags.NonPublic)!;
            Session=Activator.CreateInstance(sessionType,Private|BindingFlags.Public,null,new object[]{true},null)!;Document=limited?(CaptureDocument)Activator.CreateInstance(typeof(CaptureDocument),Private|BindingFlags.Public,null,new object[]{source,"自制选区",1000L,1000L},null)!:new CaptureDocument(source,"自制选区");
            Set(Session,"Frame",new CaptureResult(source,bounds));Set(Session,"Selection",bounds);Set(Session,"HasSelection",true);Set(Session,"Document",Document);Set(Session,"Tool","文字");Window=(Window)Activator.CreateInstance(windowType,Private|BindingFlags.Public,null,new object[]{Session,Monitor},null)!;((IList)FieldOrNull(Session,"Windows")!).Add(Window);ArrangeContent(Window,width/scale,height/scale);Invoke(Session,"Refresh");ArrangeContent(Window,width/scale,height/scale);
        }
        internal Point Physical(Point source)=>source+new Vector(Monitor.Bounds.X,Monitor.Bounds.Y);
        internal void Show(Point point,Annotation? existing=null){Window.GetType().GetMethod("ShowTextEditor",Private)!.Invoke(Window,new object?[]{Physical(point),existing});ArrangeContent(Window,Window.Width,Window.Height);}
        public void Dispose(){Set(Session,"Done",true);((IList)FieldOrNull(Session,"Windows")!).Clear();Window.Close();}
    }
    private static Rect InlineCardBounds(InlineTextFixture fixture)
    {
        var card=Field<Border>(fixture.Window,"textEditorCard");return card.TransformToAncestor((FrameworkElement)fixture.Window.Content).TransformBounds(new Rect(card.RenderSize));
    }
    private static bool InlineCardFits(InlineTextFixture fixture)
    {
        var b=InlineCardBounds(fixture);var m=fixture.Monitor;var root=(FrameworkElement)fixture.Window.Content;double left=(m.WorkArea.X-m.Bounds.X)/m.ScaleX,top=(m.WorkArea.Y-m.Bounds.Y)/m.ScaleY,right=Math.Min(root.ActualWidth,left+m.WorkArea.Width/m.ScaleX),bottom=Math.Min(root.ActualHeight,top+m.WorkArea.Height/m.ScaleY);
        return b.Left>=left-.1&&b.Top>=top-.1&&b.Right<=right+.1&&b.Bottom<=bottom+.1;
    }
    private static void TestInlineTextCard()
    {
        var rows=new List<object>();string longText=string.Join("\n",Enumerable.Range(1,36).Select(i=>"自制多行文字 "+i+"：自动折行只改变输入显示，保留原文字。"));
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});
            foreach(double scale in new[]{1,1.5,2,3})
            {
                using var fixture=new InlineTextFixture(scale:scale);var original=new Annotation{Kind=AnnotationKind.Text,Start=new Point(820,470),End=new Point(820,470),Text="原文字",Color=Colors.White,FontSize=scale==3?8:24};fixture.Document.Add(original);fixture.Show(original.Start,fixture.Document.Annotations.Single());var input=Field<TextBox>(fixture.Window,"textEditor");input.Text=longText;ArrangeContent(fixture.Window,900/scale,600/scale);var card=Field<Border>(fixture.Window,"textEditorCard");var done=LogicalDescendants(card).OfType<Button>().Single(button=>AutomationProperties.GetName(button)=="完成选区文字输入");var bounds=InlineCardBounds(fixture);
                Check(InlineCardFits(fixture)&&input.FontSize==16&&input.TextWrapping==TextWrapping.Wrap&&input.VerticalScrollBarVisibility==ScrollBarVisibility.Auto&&(scale>2||bounds.Bottom<=600/scale-72),theme+$" inline logical {scale} long input stays readable and bounded, reserving bottom hints when space permits");
                Check(AutomationProperties.GetName(done)=="完成选区文字输入"&&AutomationProperties.GetName(input)=="选区标注文字"&&input.MaxLength==100000&&input.AcceptsReturn,theme+$" inline logical {scale} exposes a complete action and preserves multiline/capacity input semantics");
                Check(((SolidColorBrush)input.Foreground).Color==((SolidColorBrush)Application.Current.Resources["Text"]).Color&&((SolidColorBrush)input.Background).Color==((SolidColorBrush)Application.Current.Resources["Card"]).Color,theme+$" inline logical {scale} input colors follow the theme independently of white annotation ink");
                rows.Add(new{theme,syntheticScale=scale,inputFontDip=input.FontSize,cardBounds=new[]{bounds.X,bounds.Y,bounds.Width,bounds.Height},fitsWorkArea=true});
                ArrangeContent(fixture.Window,240,180);Check(InlineCardFits(fixture)&&input.FontSize==16,theme+$" inline logical {scale} card reflows inside a smaller own content viewport");
                done.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));var saved=fixture.Document.Annotations.Single();var output=DocumentRenderer.Render(fixture.Document);
                Check(saved.Start==original.Start&&saved.End==original.End&&saved.FontSize==original.FontSize&&saved.Color==original.Color&&saved.Text==longText&&FieldOrNull(fixture.Window,"textEditorCard")==null&&FieldOrNull(fixture.Window,"textEditor")==null,theme+$" inline logical {scale} completion preserves exact source styling, position and explicit newlines");
                Check(output.PixelWidth==900&&output.PixelHeight==600&&new WindowInteropHelper(fixture.Window).Handle==IntPtr.Zero&&!fixture.Window.IsMouseCaptured,theme+$" inline logical {scale} keeps full output pixels without a native window or mouse capture");
            }
            using(var failed=new InlineTextFixture(limited:true))
            {
                Set(failed.Session,"AnnotationColor",Colors.White);failed.Show(new Point(870,500));var input=Field<TextBox>(failed.Window,"textEditor");input.Text=new string('字',1000);long revision=failed.Document.Revision;bool committed=(bool)failed.Window.GetType().GetMethod("CommitTextEditor",Private)!.Invoke(failed.Window,null)!;ArrangeContent(failed.Window,900,600);var card=Field<Border>(failed.Window,"textEditorCard");
                var error = LogicalDescendants(card).OfType<TextBlock>().Single(t => t.Text.Contains("输入已保留"));
                Check(!committed&&ReferenceEquals(input,FieldOrNull(failed.Window,"textEditor"))&&input.Text.Length==1000&&failed.Document.Revision==revision&&error.Visibility==Visibility.Visible&&InlineCardFits(failed),theme+" inline failed commit retains the same bounded draft and reports a local failure");
                bool hintVisible = LogicalDescendants(card).OfType<TextBlock>().Any(t =>
                    t.Visibility == Visibility.Visible && t.Text.Contains("Enter 换行"));
                Check(AutomationProperties.GetItemStatus(input).Contains("保留") && !hintVisible &&
                    error.ToolTip is string message && message.Contains("容量预算"),
                    theme + " inline error feedback is accessible and explains the actual capacity refusal");
                var done=LogicalDescendants(card).OfType<Button>().Single(button=>AutomationProperties.GetName(button)=="完成选区文字输入");input.Text="可重试\n保留换行";done.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));var saved=failed.Document.Annotations.Single();Check(saved.Text=="可重试\n保留换行"&&saved.FontSize==24&&saved.Color==Colors.White&&FieldOrNull(failed.Window,"textEditorCard")==null,theme+" inline corrected input commits through the same completion action after failure");
                failed.Show(new Point(850,470));var pending=Field<TextBox>(failed.Window,"textEditor");pending.Text="明确取消的草稿";revision=failed.Document.Revision;Set(failed.Session,"Done",true);Invoke(failed.Window,"CommitTextEditor");Check(failed.Document.Revision==revision&&FieldOrNull(failed.Window,"textEditorCard")==null&&FieldOrNull(failed.Window,"textEditor")==null,theme+" cancelled inline capture removes its card without committing the pending draft");
            }
            using(var compact=new InlineTextFixture(scale:1.5))
            {
                compact.Show(new Point(500,200));Invoke(compact.Session,"Refresh");ArrangeContent(compact.Window,600,400);var toolbar=Field<Border>(compact.Window,"toolbar");var tools=toolbar.TransformToAncestor((FrameworkElement)compact.Window.Content).TransformBounds(new Rect(toolbar.RenderSize));var sizeCaption=Field<TextBlock>(compact.Window,"selectionSize");var sizeBounds=sizeCaption.TransformToAncestor(toolbar).TransformBounds(new Rect(sizeCaption.RenderSize));Check(InlineCardFits(compact)&&!tools.IntersectsWith(InlineCardBounds(compact))&&InlineCardBounds(compact).Bottom<=328&&sizeCaption.Text.Contains("900")&&sizeCaption.Text.Contains("600")&&AutomationProperties.GetName(sizeCaption).Contains("选区尺寸")&&sizeBounds.Right<=toolbar.ActualWidth+.1&&sizeBounds.Bottom<=toolbar.ActualHeight+.1,theme+" compact inline completion, toolbar dimensions and bottom hints remain visible and separate when space permits");
                var card=Field<Border>(compact.Window,"textEditorCard");compact.Window.Close();Check(FieldOrNull(compact.Window,"textEditorCard")==null&&FieldOrNull(compact.Window,"textEditor")==null&&!((Canvas)FieldOrNull(compact.Window,"toolbarLayer")!).Children.Contains(card),theme+" closing an inline window detaches the input card and its retained context");
            }
        }
        typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});string path=Path.Combine(AppContext.BaseDirectory,"evidence","inline-text-card.json");Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,JsonSerializer.Serialize(new{scope="Self-authored source/text, own never-shown overlay objects, explicit points, synthetic negative origin/work areas and logical 1/1.5/2/3 scales. No real desktop, clipboard, physical monitor DPI, native windows or IME acceptance.",samples=rows},new JsonSerializerOptions{WriteIndented=true}));
    }

    private static void TestInlineTextCancellation()
    {
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});
            using var fixture=new InlineTextFixture(limited:true);fixture.Document.Add(new Annotation{Kind=AnnotationKind.Rectangle,Start=new Point(20,20),End=new Point(100,80)});fixture.Show(new Point(120,120));Field<TextBox>(fixture.Window,"textEditor").Text=new string('字',1000);Invoke(fixture.Window,"CommitTextEditor");long revision=fixture.Document.Revision;var source=fixture.Document.Source;var card=Field<Border>(fixture.Window,"textEditorCard");var cancel=LogicalDescendants(card).OfType<Button>().Single(button=>AutomationProperties.GetName(button)=="取消本次选区文字输入");cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(fixture.Document.Revision==revision&&fixture.Document.Annotations.Count==1&&FieldOrNull(fixture.Window,"textEditor")==null&&FieldOrNull(fixture.Window,"textEditorCard")==null&&!Field<bool>(fixture.Session,"Done")&&Field<bool>(fixture.Session,"HasSelection")&&ReferenceEquals(fixture.Document.Source,source),theme+" explicit inline text cancellation exits a failed draft without ending capture or changing confirmed pixels/annotations");
            var original=new Annotation{Kind=AnnotationKind.Text,Start=new Point(120,120),Text="已提交文字"};fixture.Document.Add(original);fixture.Show(original.Start,fixture.Document.Annotations.Single(a=>a.Id==original.Id));Field<TextBox>(fixture.Window,"textEditor").Text="未提交输入";revision=fixture.Document.Revision;Invoke(fixture.Window,"CancelTextInput");
            Check(fixture.Document.Revision==revision&&fixture.Document.Annotations.Single(a=>a.Id==original.Id).Text=="已提交文字"&&FieldOrNull(fixture.Window,"textEditor")==null&&new WindowInteropHelper(fixture.Window).Handle==IntPtr.Zero,theme+" cancelling an existing inline text edit preserves its committed content and owns no native window");
        }
    }
}
