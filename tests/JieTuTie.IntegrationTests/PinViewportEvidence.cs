using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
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
    private static void RenderPinViewportEvidence(App app,string directory)
    {
        Directory.CreateDirectory(directory);var previous=app.Ocr;using var service=new OcrService();typeof(App).GetProperty("Ocr")!.SetValue(app,service);var samples=new List<object>();
        BitmapSource source;using(var input=File.OpenRead(Path.Combine(AppContext.BaseDirectory,"samples","ocr-pin-light.png"))){if(Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant()!="3ae9cdfe89dd1fce4fe2b72cb084d25117f8fdc4a534febdc12602ba2fd22915")throw new InvalidDataException("Own frozen OCR viewport input changed");input.Position=0;source=BitmapFrame.Create(input,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);source.Freeze();}
        try
        {
            foreach(string theme in new[]{"浅色","深色"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});var doc=new CaptureDocument(source,"自制放大选字视口");doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(20,150),End=new Point(970,270),Color=Colors.Black});var pin=new PinWindow(doc);Set(pin,"Notify",(Action<string>)(_=>{}));Set(pin,"CopyText",(Func<string,Func<bool>,Task<bool>>)((_,current)=>Task.FromResult(current())));
                try
                {
                    AwaitInProcess(InvokeTask(pin,"ToggleTextSelectionAsync"),30);var result=Field<OcrResult>(pin,"ocr");if(result.Lines.Count!=2||result.Text.Contains("SECRET"))throw new InvalidDataException("Unexpected own OCR result");AwaitInProcess(InvokeTaskWithArgument(pin,"CopyLineAsync",result.Lines[^1]));Set(pin,"scale",2.0);Invoke(pin,"ResizePin");var viewport=Field<ScrollViewer>(pin,"viewport");
                    foreach(var state in new[]{(name:"wide",width:420,height:300,x:0.0,y:0.0),(name:"panned",width:420,height:300,x:200.0,y:80.0),(name:"compact",width:300,height:210,x:200.0,y:110.0)})
                    {
                        LayoutPinViewport(pin,state.width,state.height);viewport.ScrollToHorizontalOffset(state.x);viewport.ScrollToVerticalOffset(state.y);LayoutPinViewport(pin,state.width,state.height);var badge=Field<Border>(pin,"copyFeedbackBadge");if(!PinBadgeFits(pin,badge))throw new InvalidOperationException("Own viewport evidence badge was clipped");
                        string name="pin-viewport-"+state.name+"-"+(theme=="浅色"?"light":"dark")+".png";var bitmap=new RenderTargetBitmap(state.width,state.height,96,96,PixelFormats.Pbgra32);bitmap.Render((FrameworkElement)pin.Content);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using(var output=File.Create(Path.Combine(directory,name)))png.Save(output);
                        if(new WindowInteropHelper(pin).Handle!=IntPtr.Zero||pin.ContextMenu.IsOpen)throw new InvalidOperationException("Native pin evidence window must remain absent");var area=PinBadgeInViewport(pin,badge);samples.Add(new{name,theme,state.width,state.height,horizontalOffset=viewport.HorizontalOffset,verticalOffset=viewport.VerticalOffset,badgeX=area.X,badgeY=area.Y,badgeFullyVisible=true,nativeWindowAbsent=true});Console.WriteLine("Rendered own never-shown zoomed pin viewport: "+name);
                    }
                }
                finally{pin.Close();}
            }
        }
        finally{typeof(App).GetProperty("Ocr")!.SetValue(app,previous);typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});}
        File.WriteAllText(Path.Combine(directory,"SCOPE.json"),JsonSerializer.Serialize(new{scope="Actual local OCR on a frozen self-authored input. Own never-shown WPF content at 96 DPI, logical 2x source zoom, programmatic own ScrollViewer offsets and substitute copy callback. No desktop, clipboard, native windows, external input, IME or physical DPI acceptance.",realOfflineProviderUsed=true,clipboardAccessed=false,windowsShown=false,desktopCapturePerformed=false,samples},new JsonSerializerOptions{WriteIndented=true}));
    }
}
