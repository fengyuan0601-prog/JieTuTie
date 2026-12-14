using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Core;
using JieTuTie.Imaging;
using JieTuTie.Ocr;
using JieTuTie.Platform;

namespace JieTuTie;

public sealed partial class EditorWindow:Window
{
    public CaptureDocument Document {get;}
    private readonly EditorSurface surface;
    private readonly Canvas canvas=new();
    private readonly TextBlock status;
    private readonly Grid ocrPanel=new(){Width=300,Margin=new Thickness(12)};
    private readonly TextBox ocrText=new(){AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MinHeight=32};
    private CancellationTokenSource? ocrCancel;
    private OcrResult? ocrResult;
    private TextBox? editingText;
    private Annotation? textAnnotation;
    private string tool="选择";
    private Color color=Color.FromRgb(240,82,82);
    private double strokeWidth=3;
    private double zoom=1;
    private bool copying,closed,syncingSelectionStyle;
    private readonly Dictionary<string,Button> toolButtons=new();
    private readonly Dictionary<Color,Button> colorButtons=new();
    private readonly Button undo,redo;
    private readonly Button deleteSelection,resetCrop;
    private readonly ComboBox widthChoice;
    private readonly ScrollViewer viewport;
    private readonly TextBlock zoomLabel=Ui.Text("100%",12,true);
    private readonly Button fitButton;
    private readonly Button recognizeButton,copyOcrButton;
    private bool autoFit=true;
    private Func<BitmapSource,Func<bool>,Task<bool>> CopyImage=ClipboardService.TrySetImageAsync;
    private Func<string,Func<bool>,Task<bool>> CopyOcrText=ClipboardService.TrySetTextAsync;
    private Func<string?> ChooseSavePath;
    private Action<BitmapSource,string> WriteImage=ImageIO.Save;
    public EditorWindow(CaptureDocument document)
    {
        ChooseSavePath=ChooseOutputPath;
        Ui.StyleWindow(this);Document=document;Title=$"截图钉 · 标注  {document.Width} × {document.Height}";Width=1150;Height=780;MinWidth=760;MinHeight=500;WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Ui.Describe(ocrText,"识别结果","可编辑识别文字；图像变更后需要重新识别。");
        var root=new DockPanel{LastChildFill=true};Content=root;
        var top = new StackPanel { Margin = new Thickness(16, 9, 16, 6) };
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);
        var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(actions, Dock.Right);
        actions.Children.Add(Ui.Button("另存为…", Save, "Ctrl+S"));
        actions.Children.Add(Ui.Button("贴到桌面", Pin, "Ctrl+T"));
        recognizeButton = Ui.Button("识别文字", async () => await Recognize(), "在本机识别中英文");
        actions.Children.Add(recognizeButton);
        actions.Children.Add(Ui.Button("复制并完成", async () => await Copy(), "Ctrl+C / Enter", true));
        heading.Children.Add(actions);
        var info = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var title = Ui.Text("标注图片", 19);
        title.FontWeight = FontWeights.SemiBold;
        info.Children.Add(title);
        var size = Ui.Text($"{document.Width:N0} × {document.Height:N0} 像素", 12, true);
        size.Margin = new Thickness(14, 2, 0, 0);
        size.VerticalAlignment = VerticalAlignment.Center;
        info.Children.Add(size);
        heading.Children.Add(info);
        top.Children.Add(heading);

        var toolbar = new StackPanel();
        toolbar.Children.Add(BuildTools());
        var style=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        var colorCaption=Ui.Text("颜色",12,true);colorCaption.Margin=new Thickness(4,8,6,4);style.Children.Add(colorCaption);
        foreach(var choice in new[]{(Hex:"#F05252",Name:"红色"),(Hex:"#F5A623",Name:"橙色"),(Hex:"#39A96B",Name:"绿色"),(Hex:"#485BC1",Name:"蓝色"),(Hex:"#FFFFFF",Name:"白色"),(Hex:"#17233D",Name:"深色")}){string c=choice.Hex;var b=Ui.Describe(Ui.Button("",()=>{if(!CanRunAction())return;color=(Color)ColorConverter.ConvertFromString(c);ApplyStyle();},"标注颜色："+choice.Name+"（"+c+"）"),"标注颜色："+choice.Name);var swatch=new System.Windows.Shapes.Ellipse{Width=15,Height=15,Fill=Ui.Brush(c),StrokeThickness=1.2};swatch.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"SwatchOutline");colorButtons[(Color)ColorConverter.ConvertFromString(c)]=b;b.Content=swatch;b.Width=34;b.Padding=new Thickness(6);style.Children.Add(b);}
        var widthCaption=Ui.Text("线宽",12,true);widthCaption.Margin=new Thickness(12,8,4,4);style.Children.Add(widthCaption);widthChoice=Ui.Describe(new ComboBox{ItemsSource=new double[]{2,3,5,8,12},SelectedItem=3.0,Width=76,Margin=new Thickness(4,3,4,3)},"标注线宽","选择当前或后续标注的线宽。");widthChoice.SelectionChanged+=(_,_)=>{if(!syncingSelectionStyle && widthChoice.SelectedItem is double v && CanRunAction()){strokeWidth=v;ApplyStyle();}};style.Children.Add(widthChoice);
        undo = Ui.Button("撤销", UndoEdit);
        redo = Ui.Button("重做", RedoEdit);
        deleteSelection = Ui.Button("删除选中", DeleteSelected, "Delete");
        resetCrop = Ui.Button("取消裁剪", () =>
        {
            if (CanRunAction()) Document.SetCrop(new Rect(0, 0, Document.Width, Document.Height));
        });
        var commands = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var action in new[] { undo, redo, deleteSelection, resetCrop })
        {
            ToolTipService.SetShowOnDisabled(action, true);
            action.Padding = new Thickness(8, 6, 8, 6);
            commands.Children.Add(action);
        }
        var options = new DockPanel();
        options.Children.Add(style);
        options.Children.Add(commands);
        toolbar.Children.Add(options);
        var toolbarCard = Ui.Card(toolbar);
        toolbarCard.Padding = new Thickness(10, 6, 10, 6);
        toolbarCard.Margin = new Thickness(0);
        top.Children.Add(toolbarCard);
        status=Ui.Text("",12,true);status.Margin=new Thickness(18,8,18,10);var statusHost=new ScrollViewer{Content=status,MaxHeight=68,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false};DockPanel.SetDock(statusHost,Dock.Bottom);root.Children.Add(statusHost);
        copyOcrButton=Ui.Button("复制全文",async()=>await CopyRecognizedText(),primary:true);var ocrFrame=BuildOcrPanel();DockPanel.SetDock(ocrFrame,Dock.Right);root.Children.Add(ocrFrame);
        var workspace=new DockPanel{Margin=new Thickness(16,0,16,12)};var viewBar=new DockPanel{Margin=new Thickness(0,0,0,6)};DockPanel.SetDock(viewBar,Dock.Top);var zoomActions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};DockPanel.SetDock(zoomActions,Dock.Right);zoomActions.Children.Add(Ui.Describe(Ui.Button("−",()=>SetZoom(zoom/1.2),"缩小视图"),"缩小视图"));zoomActions.Children.Add(Ui.Describe(Ui.Button("100%",()=>SetZoom(1),"恢复 100% 视图"),"恢复 100% 视图"));zoomActions.Children.Add(Ui.Describe(Ui.Button("+",()=>SetZoom(zoom*1.2),"放大视图"),"放大视图"));fitButton=Ui.Button("适应窗口",FitView,"随窗口和文字面板自动调整预览");zoomActions.Children.Add(fitButton);viewBar.Children.Add(zoomActions);zoomLabel.VerticalAlignment=VerticalAlignment.Center;viewBar.Children.Add(zoomLabel);workspace.Children.Add(viewBar);
        surface=new EditorSurface(Document,()=>tool,()=>color,()=>strokeWidth,EditText,SetStatus,InvalidateOcr,()=>zoom);surface.SelectionChanged+=SyncSelectionStyle;canvas.Width=Document.Width;canvas.Height=Document.Height;canvas.Children.Add(surface);surface.Width=Document.Width;surface.Height=Document.Height;
        viewport=new ScrollViewer{Content=canvas,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(24),HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center};viewport.SizeChanged+=(_,_)=>{ApplyAutoFit();UpdateTextEditorLayout(true);};viewport.ScrollChanged+=(_,e)=>{if(e.ViewportWidthChange!=0||e.ViewportHeightChange!=0)UpdateTextEditorLayout(true);};var paper=new Border{Child=viewport,CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1)};paper.SetResourceReference(Border.BackgroundProperty,"Workspace");paper.SetResourceReference(Border.BorderBrushProperty,"Line");workspace.Children.Add(paper);root.Children.Add(workspace);
        Document.Changed+=OnChanged;Closing+=(_,e)=>{if(!App.Instance.Quitting&&!CommitText())e.Cancel=true;};Closed+=(_,_)=>{closed=true;InvalidateOcrCopy();ocrCancel?.Cancel();Document.Changed-=OnChanged;};PreviewKeyDown+=OnKey;CommandManager.AddPreviewExecutedHandler(this,OnTextClipboardCommand);
        SelectTool("选择");UpdateColorButtons();Ui.Select(fitButton,true);OnChanged(this,EventArgs.Empty);
    }
    private bool CanRunAction(){if(closed)return false;if(copying){SetStatus("正在复制，请稍候；完成后可继续操作。");return false;}if(surface?.HasActiveGesture==true){SetStatus("请先松开鼠标完成当前操作，或按 Esc 取消。");return false;}return true;}
    private UniformGrid BuildTools()
    {
        var row = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, 0, 4) };
        foreach (var (label, help, path) in new[]
        {
            ("选择", "拖动标注移动位置，拖动右下角手柄调整大小，双击文字可修改。", "M4 3L20 13L13 14L9 21Z"),
            ("矩形", "拖动绘制矩形框。", "M3 5H21V19H3Z"),
            ("椭圆", "拖动绘制椭圆框。", "M2.5 12A9.5 7.5 0 1 0 21.5 12A9.5 7.5 0 1 0 2.5 12Z"),
            ("箭头", "从起点拖到要指向的位置。", "M4 20L20 4M8 4H20V16"),
            ("文字", "点击图片添加文字，双击已有文字可修改。", "M4 8V4H20V8M12 4V20M8 20H16"),
            ("编号", "点击图片添加下一个序号。", "M4 9H21M3 15H20M10 4L7 20M17 4L14 20"),
            ("画笔", "点击画点，拖动绘制笔迹，按 Esc 取消当前笔迹。", "M3 21L4 16L17 3L21 7L8 20ZM14 6L18 10"),
            ("遮挡", "拖动添加不透明色块。复制、保存和识别使用遮挡后的图像。", "M3 7H21V17H3ZM6 10H18M6 12H18M6 14H18"),
            ("高亮", "拖动绘制半透明色块，突出显示重点。", "M4 14L15 3L21 9L10 20ZM6 16L3 19H9M14 21H21"),
            ("马赛克", "马赛克仅作视觉效果，敏感内容请用实色遮挡。", "M4 4H10V10H4ZM14 4H20V10H14ZM4 14H10V20H4ZM14 14H20V20H14Z"),
            ("裁剪", "拖动框选保留区域，可用撤销或取消裁剪恢复。", "M6 2V18H22M2 6H18V22")
        })
        {
            var button = Ui.Describe(Ui.Button(label, () => SelectTool(label), help), label, help);
            button.Padding = new Thickness(3, 5, 3, 5);
            button.Tag = Geometry.Parse(path);
            toolButtons.Add(label, button);
            row.Children.Add(button);
        }
        // Keep text labels visible at the minimum window width, even with OCR open.
        DataTemplate? icons = null;
        row.SizeChanged += (_, e) =>
        {
            if ((e.NewSize.Width >= 940) == (e.PreviousSize.Width >= 940)) return;
            if (e.NewSize.Width >= 940)
                icons ??= (DataTemplate)System.Windows.Markup.XamlReader.Parse("""
                    <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
                      <StackPanel Orientation="Horizontal">
                        <Viewbox Width="18" Height="18" Margin="0,0,6,0">
                          <Path Width="24" Height="24" StrokeThickness="1.8" StrokeLineJoin="Round"
                                StrokeStartLineCap="Round" StrokeEndLineCap="Round"
                                Data="{Binding Tag, RelativeSource={RelativeSource AncestorType=Button}}"
                                Stroke="{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}"/>
                        </Viewbox>
                        <TextBlock Text="{Binding}" VerticalAlignment="Center"/>
                      </StackPanel>
                    </DataTemplate>
                    """);
            foreach (var b in toolButtons.Values) b.ContentTemplate = e.NewSize.Width >= 940 ? icons : null;
        };
        return row;
    }

    private void SelectTool(string value)
    {
        if (!CanRunAction() || !CommitText()) return;
        tool = value;
        surface.ClearSelection();
        Ui.SelectGroup(toolButtons, value);
        SetStatus(AutomationProperties.GetHelpText(toolButtons[value]));
    }
    private void SetZoom(double v){if(!CanRunAction())return;autoFit=false;Ui.Select(fitButton,false);SetViewScale(Math.Clamp(v,.05,8));}
    private void SetViewScale(double value){if(Math.Abs(zoom-value)>1e-7){zoom=value;canvas.LayoutTransform=new ScaleTransform(zoom,zoom);surface.InvalidateVisual();}zoomLabel.Text=$"预览 {zoom*100:0.#}%";UpdateTextEditorLayout(true);}
    private void FitView(){if(!CanRunAction())return;autoFit=true;Ui.Select(fitButton,true);ApplyAutoFit();}
    private void ApplyAutoFit(){if(!autoFit||viewport==null||surface.HasActiveGesture||viewport.ActualWidth<=0||viewport.ActualHeight<=0)return;double width=Math.Max(1,viewport.ActualWidth-viewport.Padding.Left-viewport.Padding.Right-24),height=Math.Max(1,viewport.ActualHeight-viewport.Padding.Top-viewport.Padding.Bottom-24);SetViewScale(Math.Min(1,Math.Min(width/Document.Width,height/Document.Height)));}
    private void SetStatus(string text)=>status.Text=text;
    private void UpdateColorButtons() => Ui.SelectGroup(colorButtons, color);
    private void SyncSelectionStyle(Annotation? selected)
    {
        UpdateEditingActions();
        if(selected==null)return;
        syncingSelectionStyle=true;
        try
        {
            color=selected.Color;strokeWidth=selected.StrokeWidth;
            if(!widthChoice.Items.Cast<double>().Contains(strokeWidth))widthChoice.ItemsSource=new double[]{2,3,5,8,12,strokeWidth}.Distinct().OrderBy(value=>value).ToArray();
            widthChoice.SelectedItem=strokeWidth;UpdateColorButtons();
        }
        finally{syncingSelectionStyle=false;}
    }
    private void ApplyStyle()
    {
        if(!CanRunAction())return;
        UpdateColorButtons();
        if(editingText!=null&&textAnnotation!=null)
        {
            textAnnotation=textAnnotation with{Color=color,StrokeWidth=strokeWidth};
            Guid id=textAnnotation.Id;var existing=Document.Annotations.FirstOrDefault(item=>item.Id==id);
            if(existing!=null){var updated=existing with{Color=color,StrokeWidth=strokeWidth};Document.Replace(updated);surface.Selected=updated;surface.InvalidateVisual();}
            return;
        }
        if(surface?.Selected is Annotation a){var updated=a with {Color=color,StrokeWidth=strokeWidth};Document.Replace(updated);surface.Selected=updated;surface.InvalidateVisual();}
    }
    private void UpdateEditingActions()
    {
        bool selected=surface.Selected is Annotation annotation&&Document.Annotations.Any(item=>item.Id==annotation.Id);
        bool cropped=Document.CropBounds!=new Rect(0,0,Document.Width,Document.Height);
        deleteSelection.IsEnabled=selected;resetCrop.IsEnabled=cropped;
        string deleteHelp=selected?"Delete · 删除当前选中标注，可撤销。":"先选择图片上的标注，再删除；未完成的文字仍保留。";
        string cropHelp=cropped?"恢复完整图片范围，保留源图和标注，可撤销。":"当前已显示完整图片，没有需要取消的裁剪。";
        deleteSelection.ToolTip=deleteHelp;resetCrop.ToolTip=cropHelp;Ui.Describe(deleteSelection,"删除选中标注",deleteHelp);Ui.Describe(resetCrop,"取消图片裁剪",cropHelp);
        System.Windows.Automation.AutomationProperties.SetItemStatus(deleteSelection,selected?"已有选中标注":"尚未选中标注");
        System.Windows.Automation.AutomationProperties.SetItemStatus(resetCrop,cropped?"已裁剪，可恢复完整范围":"当前为完整图片");
    }
    private void DeleteSelected()
    {
        // An unavailable delete must not commit an unrelated pending text annotation.
        if(surface.Selected is not Annotation selected||!Document.Annotations.Any(item=>item.Id==selected.Id))return;
        if(!CanRunAction()||!CommitText())return;Document.Delete(selected.Id);surface.ClearSelection();
    }
    private void UndoEdit() => ApplyHistory(redoing: false);
    private void RedoEdit() => ApplyHistory(redoing: true);

    private void ApplyHistory(bool redoing)
    {
        if (!CanRunAction()) return;
        bool available = redoing ? Document.CanRedo : Document.CanUndo;
        if (!available)
        {
            string action = redoing ? "重做" : "撤销";
            SetStatus(editingText != null ? $"没有可{action}的编辑，文字草稿仍保留。" : $"没有可{action}的编辑。");
            return;
        }
        if (!CommitText()) return;
        if (redoing) Document.Redo();
        else Document.Undo();
    }

    private static void UpdateHistoryAction(Button button, string action, bool available, string shortcutHint)
    {
        string help = available ? shortcutHint : $"没有可{action}的编辑，未提交的文字草稿会保留。";
        button.IsEnabled = available;
        button.ToolTip = help;
        Ui.Describe(button, action + "图片编辑", help);
        AutomationProperties.SetItemStatus(button, available ? $"可以{action}" : $"没有可{action}的编辑");
    }

    private void OnChanged(object? sender, EventArgs e)
    {
        if (surface.HasActiveGesture) surface.CancelGesture();
        InvalidateOcr();
        if (surface.Selected != null) surface.Selected = Document.Annotations.FirstOrDefault(a => a.Id == surface.Selected.Id);
        surface.InvalidateVisual();
        UpdateHistoryAction(undo, "撤销", Document.CanUndo, "Ctrl+Z · 最多保留 100 步；大内容会提前清理较早记录");
        UpdateHistoryAction(redo, "重做", Document.CanRedo, "Ctrl+Y");
        UpdateEditingActions();
        ApplyAutoFit();
    }
    private async Task Copy()
    {
        if(!CanRunAction()||!CommitText())return;
        InvalidateOcrCopy(true);UpdateOcrControls();
        copying=true;var content=(UIElement)Content;bool enabled=content.IsEnabled;content.IsEnabled=false;SetStatus("正在复制，请稍候…");
        long revision=Document.Revision;
        try{if(await CopyImage(DocumentRenderer.Render(Document),()=>!closed&&Document.Revision==revision)){if(!closed)Close();}else if(!closed)SetStatus(Document.Revision==revision?"未能复制到剪贴板，图像仍保留，请重试或另存为。":"图像已更改，本次旧图像未复制，请重试。");}
        catch(Exception ex){if(!closed)SetStatus("复制失败，图像与标注仍保留："+ex.Message);}
        finally{copying=false;if(!closed)content.IsEnabled=enabled;}
    }
    private void Pin(){if(!CanRunAction()||!CommitText())return;if(App.Instance.Pin(Document))Close();}
    private string? ChooseOutputPath(){var dialog=new Microsoft.Win32.SaveFileDialog{DefaultDirectory=Ui.ImageFolder,Title="另存为图像",Filter="PNG 图像|*.png|JPEG 图像|*.jpg",DefaultExt=".png",FileName="截图钉-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".png",OverwritePrompt=true};return PinWindow.LoweredWhile(()=>dialog.ShowDialog(this))==true?dialog.FileName:null;}
    private void Save()
    {
        if(!CanRunAction()||!CommitText())return;
        try{var path=ChooseSavePath();if(path==null){SetStatus("保存已取消，图像与标注仍保留。");return;}WriteImage(DocumentRenderer.Render(Document),path);SetStatus("已保存图像。输出保留源图像素，不包含编辑记录。");}
        catch(Exception ex){SetStatus("保存失败，图像与标注仍保留："+ex.Message);}
    }
    private void OnKey(object sender,KeyEventArgs e)
    {
        if(copying){e.Handled=true;return;}
        if(Keyboard.FocusedElement is TextBox){if(e.Key==Key.Escape){CommitText();e.Handled=true;}return;}
        if(surface.HasActiveGesture){if(e.Key==Key.Escape){surface.CancelGesture();SetStatus("已取消当前操作。");}else CanRunAction();e.Handled=true;return;}
        if((e.Key==Key.Enter||e.Key==Key.Space)&&(Keyboard.FocusedElement is ButtonBase or ComboBox or ComboBoxItem||e.OriginalSource is ButtonBase or ComboBox or ComboBoxItem))return;
        bool ctrl=Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if(ctrl&&e.Key==Key.C||e.Key==Key.Enter){_ = Copy();e.Handled=true;}else if(ctrl&&e.Key==Key.S){Save();e.Handled=true;}else if(ctrl&&e.Key==Key.T){Pin();e.Handled=true;}else if(ctrl&&e.Key==Key.Z){UndoEdit();e.Handled=true;}else if(ctrl&&e.Key==Key.Y){RedoEdit();e.Handled=true;}else if(e.Key==Key.Delete&&surface.Selected!=null){DeleteSelected();e.Handled=true;}else if(e.Key==Key.Escape){if(surface.Selected!=null)surface.ClearSelection();else Close();e.Handled=true;}else if(e.Key==Key.Space){SelectTool("选择");e.Handled=true;}
    }
}

internal sealed class EditorSurface:FrameworkElement
{
    private readonly CaptureDocument doc;private readonly Func<string> tool;private readonly Func<Color> color;private readonly Func<double> width,viewScale;private readonly Action<Annotation> editText;private readonly Action<string> status;private readonly Action invalidateOcr;
    private Point start;private Vector resizeOffset;private Annotation? draft,original;private bool dragging,resizing,redactionNotified,pointLimitNotified;private List<Point> points=new();
    private Annotation? selected;
    public event Action<Annotation?>? SelectionChanged;
    public Annotation? Selected {get=>selected;set{if(ReferenceEquals(selected,value))return;selected=value;SelectionChanged?.Invoke(value);}}
    public EditorSurface(CaptureDocument d,Func<string> t,Func<Color> c,Func<double> w,Action<Annotation> edit,Action<string> s,Action invalidate,Func<double> scale){doc=d;tool=t;color=c;width=w;viewScale=scale;editText=edit;status=s;invalidateOcr=invalidate;Focusable=true;Cursor=Cursors.Cross;MouseLeftButtonDown+=Down;MouseMove+=Move;MouseLeftButtonUp+=Up;LostMouseCapture+=(_,_)=>{if(dragging){CancelGesture();status("当前拖动已取消，可继续标注。");}};}
    public bool HasActiveGesture=>dragging;
    public void CancelGesture(){if(!dragging)return;dragging=false;if(IsMouseCaptured)ReleaseMouseCapture();Selected=original;draft=null;original=null;points.Clear();InvalidateVisual();}
    public void ClearSelection(){Selected=null;InvalidateVisual();}
    private double InteractionScale=>Math.Max(.000001,viewScale());
    protected override void OnRender(DrawingContext dc)
    {
        DocumentRenderer.Draw(dc,doc,draft);double scale=InteractionScale;
        if(doc.CropBounds!=new Rect(0,0,doc.Width,doc.Height))SelectionChrome.DrawCrop(dc,doc.CropBounds,scale,scale,false);
        if(Selected!=null&&doc.Annotations.Any(a=>a.Id==Selected.Id))SelectionChrome.DrawSelection(dc,Selected,scale,scale);
        if(dragging&&tool()=="裁剪")SelectionChrome.DrawCrop(dc,new Rect(start,points.Last()),scale,scale,true);
    }
    private bool BeginSelection(Point point,int clickCount)
    {
        resizing=false;resizeOffset=default;
        if(Selected!=null){resizing=SelectionChrome.HitHandle(Selected,point,InteractionScale,InteractionScale);if(resizing)resizeOffset=Selected.Bounds.BottomRight-point;}
        if(!resizing)Selected=DocumentRenderer.HitTest(doc,point,8/InteractionScale);
        if(Selected!=null&&clickCount==2&&Selected.Kind==AnnotationKind.Text){editText(Selected);return true;}
        original=Selected;InvalidateVisual();return false;
    }
    private Point Clamp(Point p)=>new(Math.Clamp(p.X,0,doc.Width),Math.Clamp(p.Y,0,doc.Height));
    private void Down(object sender,MouseButtonEventArgs e)
    {
        if(tool()!="选择"&&tool()!="裁剪"&&doc.Annotations.Count>=CaptureDocument.MaxAnnotations){status("已达到 1,000 个标注上限；请先删除部分标注。");e.Handled=true;return;}
        Focus();start=Clamp(e.GetPosition(this));points=new(){start};draft=null;original=null;resizing=false;redactionNotified=false;pointLimitNotified=false;
        if(tool()=="选择")
        {
            if(BeginSelection(start,e.ClickCount))return;
        }
        else if(tool()=="文字"){editText(new Annotation{Kind=AnnotationKind.Text,Start=start,End=new Point(start.X+220,start.Y+60),Color=color(),FontSize=24});e.Handled=true;return;}
        else if(tool()=="编号"){AddNumber(start);return;}
        dragging=true;if(tool()=="画笔")UpdateDraft(start);CaptureMouse();e.Handled=true;
    }
    private void AddNumber(Point point)
    {
        try{doc.Add(new Annotation{Kind=AnnotationKind.Number,Start=point,End=point+new Vector(30,30),Color=color(),StrokeWidth=width(),Number=doc.Annotations.Where(a=>a.Kind==AnnotationKind.Number).Select(a=>a.Number).DefaultIfEmpty().Max()+1});}
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException){status("标注未能提交："+ex.Message);}
    }
    private void Move(object sender,MouseEventArgs e)
        {if(dragging)UpdateDraft(e.GetPosition(this));}
    private void UpdateDraft(Point point)
    {
        if (!dragging) return;
        var p = Clamp(point);
        var current = tool();
        if (current == "选择")
        {
            draft = AnnotationGesture.Transform(original, start, p, resizing, resizeOffset);
            Selected = draft ?? original;
        }
        else if (current == "裁剪")
        {
            if (points.Count == 0) points.Add(p);
            else points[^1] = p;
        }
        else
        {
            draft = AnnotationGesture.Shape(current, start, p, color(), width(), points, draft, ref pointLimitNotified, out var warning);
            if (warning != null) status(warning);
        }
        if(draft?.Kind==AnnotationKind.SolidRedaction&&!redactionNotified){redactionNotified=true;invalidateOcr();}InvalidateVisual();
    }
    private void Up(object sender,MouseButtonEventArgs e){if(!dragging)return;try{CompleteGesture(e.GetPosition(this));}finally{if(IsMouseCaptured)ReleaseMouseCapture();}}
    private void CompleteGesture(Point point)
    {
        if(!dragging)return;
        try
        {
            Point p=Clamp(point);UpdateDraft(p);dragging=false;
            if(tool()=="裁剪"){Rect r=new(start,p);if(r.Width>=1&&r.Height>=1)doc.SetCrop(r);}
            else if (draft != null)
            {
                var committed = AnnotationGesture.Commit(doc, draft, original != null);
                if (original != null) Selected = committed;
            }
        }
        catch(Exception ex){Selected=original;status(ex.Message);}
        finally{dragging=false;draft=null;original=null;points.Clear();InvalidateVisual();}
    }
}

internal static class OcrSafety
{
    public static OcrResult ExcludeRedactions(CaptureDocument doc,OcrResult result)
    {var offset=new Vector(doc.CropBounds.X,doc.CropBounds.Y);var lines=result.Lines.Where(l=>!doc.Annotations.Any(a=>a.Kind==AnnotationKind.SolidRedaction&&CaptureDocument.RectFromPixels(a.Bounds).IntersectsWith(new Rect(l.Bounds.TopLeft+offset,l.Bounds.Size)))).ToArray();return result with{Text=string.Join(Environment.NewLine,lines.Select(l=>l.Text)),Lines=Array.AsReadOnly(lines)};}
}




