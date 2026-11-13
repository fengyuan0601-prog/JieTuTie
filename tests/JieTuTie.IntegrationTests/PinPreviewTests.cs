using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Imaging;

internal static partial class Program
{
    private static void TestPinPreviewFailure()
    {
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});var doc=new CaptureDocument(Image(160,100),"自制预览失败");var pin=new PinWindow(doc);
            try
            {
                var image=Field<Image>(pin,"image");var prior=image.Source;Set(pin,"RenderImage",(Func<CaptureDocument,BitmapSource>)(_=>throw new OutOfMemoryException("Self-authored preview allocation failure")));doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(0,0),End=new Point(160,100),Color=Colors.Black});
                Check(prior!=null&&image.Source==null&&Field<bool>(pin,"previewFailed")&&Field<ScrollViewer>(pin,"viewport").Visibility==Visibility.Collapsed,theme+" a failed pin refresh drops the prior image and hides its viewport after document redaction");
                Check(doc.Revision==1&&doc.Annotations.Count==1&&Field<Border>(pin,"previewFailure").Visibility==Visibility.Visible&&!Field<bool>(pin,"selecting"),theme+" preview failure preserves the committed document and offers recovery without stale text boxes");
                ArrangeContent(pin,320,210);var retry=LogicalDescendants((DependencyObject)pin.Content).OfType<Button>().Single(b=>Equals(b.Content,"重试预览"));var root=(FrameworkElement)pin.Content;var point=retry.TranslatePoint(new Point(0,0),root);Check(retry.IsEnabled&&point.Y>=0&&point.Y+retry.ActualHeight<=root.ActualHeight+.1,theme+" own compact preview failure keeps its retry action inside the pin");
                Set(pin,"RenderImage",(Func<CaptureDocument,BitmapSource>)DocumentRenderer.Render);retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));var rendered=image.Source as BitmapSource??throw new InvalidOperationException("Retry returned no preview");var pixel=new byte[4];rendered.CopyPixels(new Int32Rect(80,50,1,1),pixel,4,0);
                Check(!Field<bool>(pin,"previewFailed")&&Field<Border>(pin,"previewFailure").Visibility==Visibility.Collapsed&&pixel[0]==0&&pixel[1]==0&&pixel[2]==0&&pixel[3]==255,theme+" retry renders the latest redacted pixels and removes the fallback");
                Check(new WindowInteropHelper(pin).Handle==IntPtr.Zero&&!pin.ContextMenu.IsOpen,theme+" pin preview failure and retry use own never-shown controls with no native popup");
            }
            finally{pin.Close();}
        }
        typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});
    }
}
