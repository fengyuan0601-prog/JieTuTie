using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading.Tasks;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Imaging;
using JieTuTie.Ocr;

internal static partial class Program
{
    private static void LayoutPinViewport(PinWindow pin,double width,double height)
    {
        ArrangeContent(pin,width,height);pin.Dispatcher.Invoke(()=>{},DispatcherPriority.ContextIdle);ArrangeContent(pin,width,height);
    }
    private static Rect PinBadgeInViewport(PinWindow pin,Border badge)
    {
        var viewport=Field<ScrollViewer>(pin,"viewport");var presenter=(FrameworkElement)viewport.Template.FindName("PART_ScrollContentPresenter",viewport)!;
        return new Rect(badge.TranslatePoint(new Point(0,0),presenter),new Size(badge.ActualWidth,badge.ActualHeight));
    }
    private static bool PinBadgeFits(PinWindow pin,Border badge)
    {
        var viewport=Field<ScrollViewer>(pin,"viewport");var presenter=(FrameworkElement)viewport.Template.FindName("PART_ScrollContentPresenter",viewport)!;
        return badge.Visibility==Visibility.Visible&&badge.ActualWidth>0&&new Rect(0,0,presenter.ActualWidth,presenter.ActualHeight).Contains(PinBadgeInViewport(pin,badge));
    }
    private static void TestPinViewport()
    {
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});
            var doc=new CaptureDocument(Image(800,360),"自制视口检查");doc.SetCrop(new Rect(100,40,600,280));var pin=new PinWindow(doc);Set(pin,"Notify",(Action<string>)(_=>{}));Set(pin,"CopyText",(Func<string,Func<bool>,Task<bool>>)((_,current)=>Task.FromResult(current())));
            var selected=new OcrLine("Own wide selected row",new Rect(20,60,540,28),.99);var other=new OcrLine("Other own row",new Rect(20,10,540,24),.99);var result=new OcrResult(doc.Revision,other.Text+"\n"+selected.Text,new[]{other,selected});
            byte[] Pixels(){var source=DocumentRenderer.Render(doc);var bytes=new byte[source.PixelWidth*source.PixelHeight*4];source.CopyPixels(bytes,source.PixelWidth*4,0);return bytes;}
            var originalPixels=Pixels();
            try
            {
                Set(pin,"ocr",result);Set(pin,"selecting",true);Set(pin,"scale",2.0);Invoke(pin,"ResizePin");LayoutPinViewport(pin,420,260);AwaitInProcess(InvokeTaskWithArgument(pin,"CopyLineAsync",selected));LayoutPinViewport(pin,420,260);
                var badge=Field<Border>(pin,"copyFeedbackBadge");var viewport=Field<ScrollViewer>(pin,"viewport");var layer=Field<Canvas>(pin,"textOverlay");var rows=layer.Children.OfType<Border>().Where(row=>row.Child is Border).ToArray();var bitmap=Field<Image>(pin,"image").Source;
                Check(PinBadgeFits(pin,badge)&&PinBadgeInViewport(pin,badge).Right<=404,theme+" zoomed wide-row feedback stays inside the actual viewport instead of the distant source edge");
                var badgeArea=new Rect(Canvas.GetLeft(badge),Canvas.GetTop(badge),badge.Width,badge.Height);
                Check(result.Lines.All(line=>!new Rect(line.Bounds.X*2,line.Bounds.Y*2,line.Bounds.Width*2,line.Bounds.Height*2).IntersectsWith(badgeArea)),theme+" viewport-bounded copy feedback still avoids every OCR row");
                viewport.ScrollToHorizontalOffset(220);LayoutPinViewport(pin,420,260);
                Check(viewport.HorizontalOffset>=200&&PinBadgeFits(pin,badge)&&ReferenceEquals(badge,FieldOrNull(pin,"copyFeedbackBadge")),theme+" horizontal scrolling repositions the same feedback element in view");
                Check(rows.SequenceEqual(layer.Children.OfType<Border>().Where(row=>row.Child is Border))&&ReferenceEquals(bitmap,Field<Image>(pin,"image").Source),theme+" feedback scrolling does not rebuild row controls or render a new source image");
                viewport.ScrollToVerticalOffset(110);LayoutPinViewport(pin,420,260);
                Check(viewport.VerticalOffset>=100&&PinBadgeFits(pin,badge)&&Canvas.GetTop(badge)>=selected.Bounds.Bottom*2+4,theme+" vertical scrolling moves feedback below the row when the space above is clipped");
                viewport.ScrollToVerticalOffset(240);LayoutPinViewport(pin,420,260);
                Check(badge.Visibility==Visibility.Collapsed&&ReferenceEquals(selected,FieldOrNull(pin,"selectedOcrLine"))&&ReferenceEquals(result,FieldOrNull(pin,"ocr")),theme+" scrolling the selected row out of view hides feedback without discarding OCR");
                viewport.ScrollToVerticalOffset(0);LayoutPinViewport(pin,420,260);
                Check(PinBadgeFits(pin,badge)&&ReferenceEquals(badge,FieldOrNull(pin,"copyFeedbackBadge")),theme+" scrolling back restores the existing copy feedback automatically");
                LayoutPinViewport(pin,300,240);
                Check(PinBadgeFits(pin,badge)&&PinBadgeInViewport(pin,badge).Right<=284&&ReferenceEquals(badge,FieldOrNull(pin,"copyFeedbackBadge")),theme+" resizing a scrolled pin keeps feedback within the narrower viewport");
                LayoutPinViewport(pin,80,220);bool hidden=badge.Visibility==Visibility.Collapsed;LayoutPinViewport(pin,420,260);
                Check(hidden&&PinBadgeFits(pin,badge)&&((TextBlock)badge.Child).Text=="已复制",theme+" very narrow view hides an oversized badge and restores its state when space returns");
                Check(originalPixels.SequenceEqual(Pixels())&&doc.Revision==1&&selected.Bounds==new Rect(20,60,540,28),theme+" viewport movement preserves source pixels, crop-local OCR coordinates and revision");
                Invoke(pin,"StopSelecting");
                Check(FieldOrNull(pin,"copyFeedbackBadge")==null&&layer.Children.Count==0&&new WindowInteropHelper(pin).Handle==IntPtr.Zero&&!pin.ContextMenu.IsOpen,theme+" exiting clears the feedback reference without native windows or popups");
            }
            finally{pin.Close();}
        }
        typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});
    }
}
