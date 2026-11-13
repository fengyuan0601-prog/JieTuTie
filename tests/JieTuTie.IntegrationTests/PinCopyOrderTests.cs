using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Imaging;
using JieTuTie.Ocr;

internal static partial class Program
{
    private static void TestPinCopyOrder()
    {
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});
            var doc=new CaptureDocument(Image(400,240),"自制复制顺序");doc.SetCrop(new Rect(20,10,320,210));var pin=new PinWindow(doc);var notices=new List<string>();Set(pin,"Notify",(Action<string>)notices.Add);
            var a=new OcrLine("第一行自制文字",new Rect(20,30,200,26),.99);var b=new OcrLine("Second own line",new Rect(20,100,200,26),.99);var empty=new OcrLine("  ",new Rect(20,160,80,20),.99);
            void Seed(){Set(pin,"ocr",new OcrResult(doc.Revision,a.Text+"\n"+b.Text,new[]{a,b,empty}));Set(pin,"selecting",true);Invoke(pin,"DrawLines");}
            Task Line(OcrLine line)=>InvokeTaskWithArgument(pin,"CopyLineAsync",line);
            string State()=>FieldOrNull(pin,"lineCopyState")!.ToString()!;
            byte[] Pixels(){var image=DocumentRenderer.Render(doc);var bytes=new byte[image.PixelWidth*image.PixelHeight*4];image.CopyPixels(bytes,image.PixelWidth*4,0);return bytes;}
            var originalPixels=Pixels();var pending=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);Func<bool>? first=null,second=null;int calls=0;
            try
            {
                Seed();Set(pin,"CopyText",(Func<string,Func<bool>,Task<bool>>)((_,guard)=>{if(++calls==1){first=guard;return pending.Task;}second=guard;return Task.FromResult(true);}));var older=Line(a);
                Check(first?.Invoke()==true&&ReferenceEquals(FieldOrNull(pin,"selectedOcrLine"),a)&&State()=="Copying"&&Field<string>(pin,"ocrStatus").Contains("第 1 行"),theme+" pin marks the requested row and exposes pending-copy feedback");
                Check(Field<Canvas>(pin,"textOverlay").Children.OfType<Border>().Any(border=>border.Child is TextBlock label&&label.Text=="正在复制…"),theme+" pending copy has a visible compact status badge when space is available");
                AwaitInProcess(Line(b));
                Check(first?.Invoke()==false&&second?.Invoke()==true&&ReferenceEquals(FieldOrNull(pin,"selectedOcrLine"),b),theme+" a newer row invalidates the older same-revision copy guard");
                Check(State()=="Copied"&&notices.Last().Contains("第 2 行")&&AutomationProperties.GetItemStatus(Field<MenuItem>(pin,"textMenu")).Contains("第 2 行"),theme+" successful row copy exposes the actual latest row index");
                var badge=Field<Canvas>(pin,"textOverlay").Children.OfType<Border>().Single(border=>border.Child is TextBlock label&&label.Text=="已复制");var badgeArea=new Rect(Canvas.GetLeft(badge),Canvas.GetTop(badge),badge.Width,badge.Height);
                Check(new Rect(0,0,320,210).Contains(badgeArea)&&new[]{a,b,empty}.All(line=>!line.Bounds.IntersectsWith(badgeArea)),theme+" copy feedback stays within the source view and avoids every recognized row");
                int count=notices.Count;pending.SetResult(false);AwaitInProcess(older);
                Check(notices.Count==count&&State()=="Copied"&&ReferenceEquals(FieldOrNull(pin,"selectedOcrLine"),b),theme+" a late failure cannot replace newer success feedback or row emphasis");
                pending=new(TaskCreationOptions.RunContinuationsAsynchronously);Set(pin,"CopyText",(Func<string,Func<bool>,Task<bool>>)((_,guard)=>{first=guard;return pending.Task;}));older=Line(a);Set(pin,"CopyText",(Func<string,Func<bool>,Task<bool>>)((_,_)=>Task.FromResult(true)));AwaitInProcess(Line(b));count=notices.Count;pending.SetException(new InvalidOperationException("迟到的自制复制故障"));AwaitInProcess(older);
                Check(notices.Count==count&&State()=="Copied"&&Field<string>(pin,"ocrStatus").Contains("第 2 行"),theme+" a superseded exception cannot announce stale copy errors");
                pending=new(TaskCreationOptions.RunContinuationsAsynchronously);Func<bool>? imageGuard=null;Set(pin,"CopyImage",(Func<BitmapSource,Func<bool>,Task<bool>>)((_,guard)=>{imageGuard=guard;return pending.Task;}));older=InvokeTask(pin,"CopyImageAsync");AwaitInProcess(Line(b));
                Check(imageGuard?.Invoke()==false&&State()=="Copied",theme+" a newer text copy supersedes pending image output in the same pin");count=notices.Count;pending.SetResult(false);AwaitInProcess(older);
                Check(notices.Count==count,theme+" a superseded image failure stays silent after a newer line copy");
                pending=new(TaskCreationOptions.RunContinuationsAsynchronously);Set(pin,"CopyText",(Func<string,Func<bool>,Task<bool>>)((_,guard)=>{first=guard;return pending.Task;}));older=Line(a);Set(pin,"CopyImage",(Func<BitmapSource,Func<bool>,Task<bool>>)((_,_)=>Task.FromResult(true)));AwaitInProcess(InvokeTask(pin,"CopyImageAsync"));
                Check(first?.Invoke()==false&&FieldOrNull(pin,"selectedOcrLine")==null&&State()=="None",theme+" a newer image copy cancels pending row output and clears stale row emphasis");pending.SetResult(false);AwaitInProcess(older);
                pending=new(TaskCreationOptions.RunContinuationsAsynchronously);int emptyCaseWrites=0;Set(pin,"CopyText",(Func<string,Func<bool>,Task<bool>>)((_,guard)=>{emptyCaseWrites++;first=guard;return pending.Task;}));older=Line(a);var validGuard=first;bool validBefore=validGuard?.Invoke()==true;AwaitInProcess(Line(empty));
                Check(validBefore&&validGuard?.Invoke()==true&&State()=="Copying"&&emptyCaseWrites==1,theme+" empty line requests neither write nor supersede a valid pending copy");pending.SetResult(true);AwaitInProcess(older);
                Set(pin,"CopyText",(Func<string,Func<bool>,Task<bool>>)((_,_)=>Task.FromException<bool>(new InvalidOperationException("自制复制失败"))));AwaitInProcess(Line(b));
                var row=(Border)Field<Canvas>(pin,"textOverlay").Children[1];var stroke=(Border)row.Child;
                Check(State()=="Failed"&&ReferenceEquals(FieldOrNull(pin,"selectedOcrLine"),b)&&Field<string>(pin,"ocrStatus").Contains("重试")&&Equals(stroke.BorderBrush,Application.Current.Resources["Error"]),theme+" current copy failure keeps the requested row with themed error and retry feedback");
                badge=Field<Canvas>(pin,"textOverlay").Children.OfType<Border>().Single(border=>border.Child is TextBlock label&&label.Text=="复制失败");
                Check(ConfiguredContrast(((SolidColorBrush)((TextBlock)badge.Child).Foreground).Color,((SolidColorBrush)badge.Background).Color)>=4.5,theme+" failure badge text has readable configured contrast in the active theme");
                Set(pin,"CopyText",(Func<string,Func<bool>,Task<bool>>)((_,_)=>Task.FromResult(false)));AwaitInProcess(Line(b));
                Check(State()=="Failed"&&Field<bool>(pin,"selecting"),theme+" transient write failure keeps OCR selection available for another retry");
                Set(pin,"CopyText",(Func<string,Func<bool>,Task<bool>>)((_,_)=>Task.FromResult(true)));AwaitInProcess(Line(b));row=(Border)Field<Canvas>(pin,"textOverlay").Children[1];stroke=(Border)row.Child;
                Check(State()=="Copied"&&stroke.BorderThickness==new Thickness(2)&&Equals(stroke.Background,Application.Current.Resources["OcrLineSelectedFill"]),theme+" retry success replaces the error appearance with current-row emphasis");
                string other=theme=="浅色"?"深色":"浅色";typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{other});
                Check(Equals(stroke.BorderBrush,Application.Current.Resources["Accent"])&&Equals(stroke.Background,Application.Current.Resources["OcrLineSelectedFill"]),theme+" existing OCR row resources follow a theme change without rerunning recognition");
                Set(pin,"scale",.5);Invoke(pin,"ResizePin");row=(Border)Field<Canvas>(pin,"textOverlay").Children[1];
                Check(row.Width==b.Bounds.Width*.5&&row.Height==b.Bounds.Height*.5&&Canvas.GetLeft(row)==b.Bounds.X*.5&&Canvas.GetTop(row)==b.Bounds.Y*.5&&ReferenceEquals(FieldOrNull(pin,"selectedOcrLine"),b),theme+" pin scaling preserves crop-local row positions and the selected source line");
                Set(pin,"scale",.1);Invoke(pin,"ResizePin");
                Check(Field<Canvas>(pin,"textOverlay").Children.OfType<Border>().All(border=>border.Child is not TextBlock)&&State()=="Copied"&&ReferenceEquals(FieldOrNull(pin,"selectedOcrLine"),b),theme+" tiny row views keep selection but omit a badge that would cover the source");
                Check(originalPixels.SequenceEqual(Pixels())&&doc.Revision==1,theme+" recognition emphasis and copy feedback never change flattened output pixels or document revision");
                pending=new(TaskCreationOptions.RunContinuationsAsynchronously);Set(pin,"CopyText",(Func<string,Func<bool>,Task<bool>>)((_,guard)=>{first=guard;return pending.Task;}));older=Line(a);doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(25,35),End=new Point(250,100)});count=notices.Count;pending.SetException(new InvalidOperationException("迟到的遮挡前复制故障"));AwaitInProcess(older);
                Check(first?.Invoke()==false&&notices.Count==count&&FieldOrNull(pin,"selectedOcrLine")==null&&Field<string>(pin,"ocrStatus").Contains("图像已更改"),theme+" adding a redaction clears pending row output and preserves newer invalidation feedback");
                Seed();pending=new(TaskCreationOptions.RunContinuationsAsynchronously);older=Line(b);Invoke(pin,"StopSelecting");count=notices.Count;pending.SetResult(true);AwaitInProcess(older);
                Check(first?.Invoke()==false&&notices.Count==count&&Field<Canvas>(pin,"textOverlay").Children.Count==0&&State()=="None",theme+" exiting selection rejects late success and removes row feedback");
                Seed();pending=new(TaskCreationOptions.RunContinuationsAsynchronously);older=Line(a);count=notices.Count;pin.Close();pending.SetException(new InvalidOperationException("关闭后的自制复制故障"));AwaitInProcess(older);
                Check(first?.Invoke()==false&&notices.Count==count&&new WindowInteropHelper(pin).Handle==IntPtr.Zero&&!pin.ContextMenu.IsOpen,theme+" closing suppresses pending-copy errors without creating native windows or popups");
            }
            finally{pending.TrySetResult(false);pin.Close();}
        }
        typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});
    }
}
