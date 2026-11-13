using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Ocr;

internal static partial class Program
{
    private static void TestPinAndScrollViews(App app)
    {
        var original=app.Ocr;using var service=new OcrService();typeof(App).GetProperty("Ocr")!.SetValue(app,service);
        try
        {
            var tiny=new PinWindow(new CaptureDocument(Image(1,1),"自制测试"));
            try
            {
                ArrangeContent(tiny,tiny.Width,tiny.Height);
                Check(tiny.Width>=64&&tiny.Height>=64&&Field<Border>(tiny,"frame").Background!=null,"Tiny pins retain an opaque, usable 64 DIP window area");
                Check(Field<Grid>(tiny,"imageGrid").Width==1&&Field<double>(tiny,"scale")==1&&((BitmapSource)Field<Image>(tiny,"image").Source).PixelWidth==1,"Tiny pin minimum view size does not upscale or modify source pixels");
                var locked=Field<MenuItem>(tiny,"lockMenu");var opacity=Field<MenuItem>(tiny,"opacityMenu");
                locked.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));opacity.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(Field<bool>(tiny,"locked")&&locked.IsChecked&&opacity.IsChecked&&tiny.Opacity==.6,"Pin lock and opacity actions expose matching checked states");
                locked.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));opacity.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(!Field<bool>(tiny,"locked")&&!locked.IsChecked&&!opacity.IsChecked&&tiny.Opacity==1,"Pin lock and opacity toggles restore unchecked states");
                int writes=0;Set(tiny,"ChooseSavePath",(Func<string?>)(()=>null));Set(tiny,"WriteImage",(Action<BitmapSource,string>)((_,_)=>writes++));Invoke(tiny,"Save");
                Check(writes==0&&!Field<bool>(tiny,"closed"),"Cancelled pin save retains the pin without writing");
                Set(tiny,"ChooseSavePath",(Func<string?>)(()=>"synthetic.png"));Set(tiny,"WriteImage",(Action<BitmapSource,string>)((_,_)=>throw new IOException("synthetic write failure")));Invoke(tiny,"Save");
                Check(!Field<bool>(tiny,"closed")&&tiny.Document.Revision==0,"Pin save exception preserves the document and offers retry");
                BitmapSource? saved=null;Set(tiny,"WriteImage",(Action<BitmapSource,string>)((image,_)=>saved=image));Invoke(tiny,"Save");
                Check(saved?.PixelWidth==1&&saved.PixelHeight==1&&!Field<bool>(tiny,"closed"),"Pin save retry supplies original pixels and keeps the pin");
                Check(new WindowInteropHelper(tiny).Handle==IntPtr.Zero&&!tiny.ContextMenu.IsOpen,"Pin view and menu checks never create a native window or open a popup");
            }
            finally{tiny.Close();}
            TestPinOcrMenu();
            foreach(string theme in new[]{"浅色","深色"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});
                var pin=new PinWindow(new CaptureDocument(Image(120,80),"自制测试"));var scroll=SyntheticLongCapture();
                try
                {
                    var item=Field<MenuItem>(pin,"lockMenu");item.ApplyTemplate();var mark=(System.Windows.Shapes.Path)item.Template.FindName("Mark",item);
                    Check(mark.Visibility==Visibility.Hidden,theme+" pin menu template hides an unchecked mark");item.IsChecked=true;
                    Check(mark.Visibility==Visibility.Visible&&ConfiguredContrast(((SolidColorBrush)item.Foreground).Color,((SolidColorBrush)Application.Current.Resources["Card"]).Color)>=4.5,theme+" pin menu checkmark and configured text contrast follow the theme");
                    ArrangeContent(scroll,380,410);var root=(FrameworkElement)scroll.Content;var actions=Field<Grid>(scroll,"outputActions");
                    bool InBounds(FrameworkElement element){var p=element.TranslatePoint(new Point(0,0),root);return p.X>=-.1&&p.Y>=-.1&&p.X+element.ActualWidth<=root.ActualWidth+.1&&p.Y+element.ActualHeight<=root.ActualHeight+.1;}
                    Check(actions.Children.OfType<Button>().Count()==4&&actions.Children.OfType<Button>().All(InBounds)&&Field<Image>(scroll,"preview").ActualHeight>=30,theme+" compact long capture retains four footer actions and a nonempty preview");
                    Set(scroll,"SaveImage",(Func<BitmapSource,bool>)(_=>throw new IOException("自制写入失败：目标只读，请选择其他位置。")));AwaitInProcess(InvokeTask(scroll,"SaveAsync"));ArrangeContent(scroll,380,410);
                    Check(Field<TextBlock>(scroll,"status").Text.Contains("保存失败")&&Field<Button>(scroll,"save").IsEnabled&&actions.Children.OfType<Button>().All(InBounds),theme+" long-capture failure text leaves every retry action inside the compact window");
                    Check(new WindowInteropHelper(scroll).Handle==IntPtr.Zero&&new WindowInteropHelper(pin).Handle==IntPtr.Zero&&!pin.ContextMenu.IsOpen,theme+" menu and long-capture layout checks keep native handles zero");
                }
                finally{pin.Close();scroll.Close();}
            }
        }
        finally{typeof(App).GetProperty("Ocr")!.SetValue(app,original);typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});}
    }
    private static void TestPinOcrMenu()
    {
        var doc=new CaptureDocument(Image(160,100),"自制测试");var pin=new PinWindow(doc);
        var pending=new TaskCompletionSource<OcrResult>(TaskCreationOptions.RunContinuationsAsynchronously);CancellationToken captured=default;int requests=0;
        Set(pin,"RecognizeImage",(Func<BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,_,token)=>{requests++;captured=token;return pending.Task;}));
        OcrResult Result()=>new(doc.Revision,"covered\nvisible",new[]{new OcrLine("covered",new Rect(10,10,35,20),.95),new OcrLine("visible",new Rect(80,60,50,20),.95)});
        try
        {
            var task=InvokeTask(pin,"ToggleTextSelectionAsync");var item=Field<MenuItem>(pin,"textMenu");Check(!task.IsCompleted&&Field<bool>(pin,"recognizing")&&(string)item.Header=="取消文字识别","Pending pin OCR exposes an explicit cancel menu action");
            AwaitInProcess(InvokeTask(pin,"ToggleTextSelectionAsync"));Check(captured.IsCancellationRequested&&requests==1,"Repeating the pending OCR action cancels one request without queueing another");
            pending.SetResult(Result());AwaitInProcess(task);Check(!Field<bool>(pin,"selecting")&&!Field<bool>(pin,"recognizing")&&FieldOrNull(pin,"cancellation")==null&&(string)item.Header=="选择文字","Late cancelled OCR cannot enter selection and clears the disposed cancellation source");
            pending=new(TaskCreationOptions.RunContinuationsAsynchronously);task=InvokeTask(pin,"ToggleTextSelectionAsync");doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(5,5),End=new Point(55,35),Color=Colors.Black});pending.SetResult(Result());AwaitInProcess(task);
            Check(captured.IsCancellationRequested&&!Field<bool>(pin,"selecting"),"Editing a pin cancels pending OCR and rejects its late result");
            pending=new(TaskCreationOptions.RunContinuationsAsynchronously);task=InvokeTask(pin,"ToggleTextSelectionAsync");pending.SetResult(Result());AwaitInProcess(task);
            Check(Field<bool>(pin,"selecting")&&item.IsChecked&&(string)item.Header=="退出选字"&&Field<OcrResult>(pin,"ocr").Text=="visible","Current OCR enters checked selection mode after removing redacted lines");
            AwaitInProcess(InvokeTask(pin,"ToggleTextSelectionAsync"));Check(!item.IsChecked&&Field<Canvas>(pin,"textOverlay").Children.Count==0,"Exiting text selection clears both menu state and line boxes");
            pending=new(TaskCreationOptions.RunContinuationsAsynchronously);task=InvokeTask(pin,"ToggleTextSelectionAsync");pin.Close();pending.SetResult(Result());AwaitInProcess(task);
            Check(captured.IsCancellationRequested&&!Field<bool>(pin,"selecting")&&FieldOrNull(pin,"cancellation")==null,"Closing a pin cancels pending OCR and rejects a late result");
        }
        finally{pin.Close();}
    }
}
