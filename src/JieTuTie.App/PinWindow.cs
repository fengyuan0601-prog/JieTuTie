using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Core;
using JieTuTie.Imaging;
using JieTuTie.Ocr;
using JieTuTie.Platform;
using Microsoft.Win32;

namespace JieTuTie;

public sealed partial class PinWindow:Window
{
    public CaptureDocument Document {get;}
    private readonly Image image=new(){Stretch=Stretch.Fill};
    private readonly Grid imageGrid=new();
    private readonly Canvas textOverlay=new(){IsHitTestVisible=false};
    private readonly Border frame;
    private double scale=1;
    private bool locked;
    private bool selecting;
    private bool closed;
    private bool recognizing;
    private long copyGeneration;
    private OcrLine? selectedOcrLine;
    private enum LineCopyState { None, Copying, Copied, Failed }
    private LineCopyState lineCopyState;
    private readonly MenuItem lockMenu,opacityMenu,textMenu;
    private Func<BitmapSource,Func<bool>,Task<bool>> CopyImage=ClipboardService.TrySetImageAsync;
    private Func<string,Func<bool>,Task<bool>> CopyText=ClipboardService.TrySetTextAsync;
    private Func<BitmapSource,long,CancellationToken,Task<OcrResult>> RecognizeImage=(image,revision,token)=>App.Instance.Ocr.RecognizeAsync(image,revision,token);
    private Func<string?> ChooseSavePath;
    private Action<BitmapSource,string> WriteImage=ImageIO.Save;
    private Func<CaptureDocument,bool> OpenEditor=doc=>App.Instance.Edit(doc);
    private OcrResult? ocr;
    private CancellationTokenSource? cancellation;
    private readonly Func<MonitorInfo> currentMonitor;
    public PinWindow(CaptureDocument doc) : this(doc, DesktopCapture.GetCurrentMonitor)
    {
        Loaded += (_, _) =>
        {
            var cursor = DesktopCapture.GetCursorPosition();
            DesktopCapture.PlaceWindowPhysical(this, (int)cursor.X, (int)cursor.Y);
            EnsureVisible();
        };
        SystemEvents.DisplaySettingsChanged += DisplaysChanged;
        Closed += (_, _) => SystemEvents.DisplaySettingsChanged -= DisplaysChanged;
    }

    private PinWindow(CaptureDocument doc, Func<MonitorInfo> currentMonitor)
    {
        this.currentMonitor = currentMonitor;
        ChooseSavePath=ChooseOutputPath;Document=doc;Title="截图钉 · 桌面贴图";WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;Topmost=true;ShowActivated=false;AllowsTransparency=true;Background=Brushes.Transparent;
        imageGrid.Children.Add(image);imageGrid.Children.Add(textOverlay);frame=CreatePreviewFrame();Content=frame;
        ToolTip="拖动移动 · 滚轮缩放 · 右键菜单 · 双击标注";
        Update();scale=Math.Min(1,Math.Min(600.0/Document.CropBounds.Width,500.0/Document.CropBounds.Height));ResizePin();
        AddHandler(MouseLeftButtonDownEvent,new MouseButtonEventHandler(Click),true);PreviewMouseWheel+=(_,e)=>{if(locked||previewFailed)return;scale=Math.Clamp(scale*(e.Delta>0?1.1:1/1.1),Math.Min(.05,500.0/Math.Max(Document.CropBounds.Width,Document.CropBounds.Height)),Math.Min(4,1800.0/Math.Max(Document.CropBounds.Width,Document.CropBounds.Height)));ResizePin();e.Handled=true;};
        KeyDown+=OnKey;
        ContextMenu=Ui.PopupMenu();
        Menu("再次标注",()=>App.Instance.Edit(Document));Menu("复制图片",async()=>await CopyImageAsync());
        Menu("另存为…",Save);MenuSeparator();textMenu=Menu("选择文字",async()=>await ToggleTextSelectionAsync());textMenu.IsCheckable=true;ToolTipService.SetShowOnDisabled(textMenu,true);
        Menu("原始尺寸",()=>{scale=1;ResizePin();});lockMenu=Menu("锁定位置",()=>{locked=!locked;UpdateMenus();App.Instance.Notice(locked?"贴图已锁定，右键菜单可解锁。":"贴图已解锁。");});lockMenu.IsCheckable=true;opacityMenu=Menu("半透明显示（60%）",()=>{Opacity=Opacity<1?1:.6;UpdateMenus();});opacityMenu.IsCheckable=true;MenuSeparator();Menu("关闭贴图",Close);ContextMenu.Opened+=(_,_)=>UpdateMenus();UpdateMenus();
        Document.Changed+=Changed;Closed+=(_,_)=>{closed=true;cancellation?.Cancel();Document.Changed-=Changed;};
    }
    private void OnKey(object sender,KeyEventArgs e)
    {
        if(closed||e.Handled)return;
        if(e.Key==Key.Escape){e.Handled=true;if(selecting)StopSelecting();else Close();return;}
        if(e.Key==Key.Space&&!selecting){e.Handled=true;OpenEditor(Document);}
    }
    private MenuItem Menu(string label,Action action){var m=new MenuItem{Header=label};m.SetResourceReference(FrameworkElement.StyleProperty,"PopupMenuItemStyle");m.Click+=(_,_)=>{try{action();}catch(Exception ex){App.Instance.Notice("操作未完成："+ex.Message);}};ContextMenu.Items.Add(m);return m;}
    private void MenuSeparator()=>ContextMenu.Items.Add(Ui.PopupSeparator());
    private void UpdateMenus(){if(lockMenu!=null)lockMenu.IsChecked=locked;if(opacityMenu!=null)opacityMenu.IsChecked=Opacity<1;UpdateTextMenu();}
    private void Changed(object? s,EventArgs e){cancellation?.Cancel();StopSelecting();SetOcrFeedback("图像已更改，请重新识别文字。",false);Update();ResizePin();}
    private void ResizePin(){var m=currentMonitor();double sx=m.ScaleX>0?m.ScaleX:1,sy=m.ScaleY>0?m.ScaleY:1;
        // Snap the zoomed image to whole device pixels: a fractional size lost a sub-pixel to layout rounding, so a pin that fit on screen showed both scrollbars (VM Q11).
        imageGrid.Width=Math.Max(1,Math.Round(Document.CropBounds.Width*scale*sx))/sx;imageGrid.Height=Math.Max(1,Math.Round(Document.CropBounds.Height*scale*sy))/sy;double maxWidth=Math.Max(160,m.WorkArea.Width/m.ScaleX*.9),maxHeight=Math.Max(120,m.WorkArea.Height/m.ScaleY*.9);Width=Math.Min(Math.Max(previewFailed?320:64,imageGrid.Width+4+(imageGrid.Height>maxHeight?18:0)),maxWidth);Height=Math.Min(Math.Max(previewFailed?210:64,imageGrid.Height+4+(imageGrid.Width>maxWidth?18:0)),maxHeight);DrawLines();}
    private void DisplaysChanged(object? s,EventArgs e)=>Dispatcher.BeginInvoke(EnsureVisible);
    public void EnsureVisible()
    {
        var handle=new WindowInteropHelper(this).Handle;if(handle==IntPtr.Zero)return;
        var origin=PointToScreen(new Point(0,0));var dpi=VisualTreeHelper.GetDpi(this);var rect=new Int32Rect((int)origin.X,(int)origin.Y,Math.Max(1,(int)(ActualWidth*dpi.DpiScaleX)),Math.Max(1,(int)(ActualHeight*dpi.DpiScaleY)));
        var pinBounds=new Rect(rect.X,rect.Y,rect.Width,rect.Height);var monitors=DesktopCapture.GetMonitors();
        bool visible=monitors.Any(m=>Coordinates.HasUsableVisibleArea(pinBounds,new Rect(m.WorkArea.X,m.WorkArea.Y,m.WorkArea.Width,m.WorkArea.Height),m.ScaleX*96,m.ScaleY*96));
        if(!visible){var m=monitors.FirstOrDefault(m=>m.Primary)??monitors[0];var recovered=Coordinates.RecoveryOrigin(pinBounds,new Rect(m.WorkArea.X,m.WorkArea.Y,m.WorkArea.Width,m.WorkArea.Height),m.ScaleX*96,m.ScaleY*96);DesktopCapture.PlaceWindowPhysical(this,(int)Math.Round(recovered.X),(int)Math.Round(recovered.Y));}
    }
    // Pins stay topmost, so they would cover the app's own file dialogs owned by ordinary windows; lower them while a dialog is open.
    public static T LoweredWhile<T>(Func<T> show)
    {
        var pins=new System.Collections.Generic.List<Window>();
        if(Application.Current!=null)foreach(Window w in Application.Current.Windows)if(w is PinWindow&&w.Topmost){w.Topmost=false;pins.Add(w);}
        try{return show();}
        finally{if(Application.Current!=null)foreach(Window w in Application.Current.Windows)if(pins.Contains(w))w.Topmost=true;}
    }
    // The image viewport is a ScrollViewer that marks presses handled when it takes focus, so the pin listens to handled presses too and leaves its own scrollbars and buttons alone.
    public static bool IsOwnControlPress(object? source){for(var d=source as DependencyObject;d!=null;d=d is Visual||d is System.Windows.Media.Media3D.Visual3D?VisualTreeHelper.GetParent(d):LogicalTreeHelper.GetParent(d)){if(d is System.Windows.Controls.Primitives.ScrollBar||d is System.Windows.Controls.Primitives.ButtonBase||d is System.Windows.Controls.Primitives.TextBoxBase)return true;if(d is Window)return false;}return false;}
    private async void Click(object s,MouseButtonEventArgs e)
    {
        if(IsOwnControlPress(e.OriginalSource))return;
        if(selecting&&ocr?.Revision==Document.Revision){Point p=e.GetPosition(image);p=new Point(p.X/scale,p.Y/scale);var line=ocr.Lines.FirstOrDefault(l=>l.Bounds.Contains(p));if(line!=null)await CopyLineAsync(line);return;}
        if(e.ClickCount==2){App.Instance.Edit(Document);return;}if(!locked)try{DragMove();}catch(InvalidOperationException){}
    }
    private async Task CopyImageAsync()
    {
        if (closed) return;
        long revision = Document.Revision, generation = ++copyGeneration;
        var prior = selecting ? ocr : null;
        bool Current() => !closed && Document.Revision == revision && copyGeneration == generation;
        void Report(string message, bool error)
        {
            if (!Current()) return;
            if (prior != null && selecting && ReferenceEquals(ocr, prior)) SetOcrFeedback(message, false);
            if (error) Notify(message);
        }
        selectedOcrLine = null;
        lineCopyState = LineCopyState.None;
        RefreshHighlight();
        Report("正在复制图片…", false);
        try
        {
            bool copied = await CopyImage(DocumentRenderer.Render(Document), Current);
            Report(copied ? "已复制图片。点击文字行可继续复制。" : "未能复制到剪贴板，请重试。", !copied);
        }
        catch (Exception ex) { Report("图片复制失败，请重试：" + ex.Message, true); }
    }
    private async Task CopyLineAsync(OcrLine line)
    {
        var result=ocr;long revision=Document.Revision;
        if (closed || !selecting || result?.Revision != revision || string.IsNullOrWhiteSpace(line.Text)) return;
        int index = 0;
        while (index < result.Lines.Count && !ReferenceEquals(result.Lines[index], line)) index++;
        if (index == result.Lines.Count) return;
        long generation = ++copyGeneration;
        selectedOcrLine = line;
        lineCopyState = LineCopyState.Copying;
        bool Current()=>!closed&&copyGeneration==generation&&selecting&&Document.Revision==revision&&ReferenceEquals(ocr,result)&&result.Revision==revision;
        try
        {
            var write = CopyText(line.Text, Current);
            if (!write.IsCompleted && Current())
            {
                SetOcrFeedback($"正在复制第 {index+1} 行…", false);
                RefreshHighlight(index);
            }
            bool copied = await write;
            if (!Current()) return;
            lineCopyState=copied?LineCopyState.Copied:LineCopyState.Failed;
            SetOcrFeedback(copied?$"已复制第 {index+1} 行文字。":"文字复制失败，点击此行可重试。");
        }
        catch(Exception ex){if(Current()){lineCopyState=LineCopyState.Failed;SetOcrFeedback("文字复制失败，点击此行可重试："+ex.Message);}}
        finally{if(Current())RefreshHighlight(index);}
    }
    private void StopSelecting(){selecting=false;ocr=null;ocrStatus="";selectedOcrLine=null;lineCopyState=LineCopyState.None;Cursor=Cursors.Arrow;frame.BorderBrush=Ui.Brush("#7485F6");DrawLines();UpdateMenus();}
    private string? ChooseOutputPath(){var d=new SaveFileDialog{DefaultDirectory=Ui.ImageFolder,Title="保存贴图",Filter="PNG 图像|*.png|JPEG 图像|*.jpg",FileName="截图钉.png",OverwritePrompt=true};return PinWindow.LoweredWhile(()=>d.ShowDialog(this))==true?d.FileName:null;}
    private void Save(){if(closed)return;try{string? path=ChooseSavePath();if(path==null)return;WriteImage(DocumentRenderer.Render(Document),path);App.Instance.Notice("贴图已保存，仍可继续查看和标注。");}catch(Exception ex){App.Instance.Notice("保存失败，贴图仍保留："+ex.Message);}}
}



