using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using JieTuTie.Imaging;
using JieTuTie.Ocr;
using JieTuTie.Core;

namespace JieTuTie;

public sealed partial class EditorWindow
{
    private bool recognizing;
    private long ocrGeneration;
    private long ocrCopyGeneration;
    private bool copyingOcrText;
    private string? ocrCopyText;
    private readonly TextBlock ocrHint=Ui.Text("在本机识别中英文。图像修改后需重新识别。",12,true);
    private readonly Border ocrFeedback=new(){Padding=new Thickness(10,8,10,8),CornerRadius=new CornerRadius(7)};
    private Func<BitmapSource,long,CancellationToken,Task<OcrResult>> RecognizeImage=(image,revision,token)=>App.Instance.Ocr.RecognizeAsync(image,revision,token);
    private Func<CaptureDocument,BitmapSource> RenderOcrImage=DocumentRenderer.Render;

    private Border BuildOcrPanel()
    {
        ocrPanel.Width=274;ocrPanel.Margin=new Thickness(0);ocrPanel.Visibility=Visibility.Collapsed;
        for(int row=0;row<4;row++)ocrPanel.RowDefinitions.Add(new RowDefinition{Height=row==2?new GridLength(1,GridUnitType.Star):GridLength.Auto});
        void Add(UIElement element,int row){Grid.SetRow(element,row);ocrPanel.Children.Add(element);}
        var header=new DockPanel{Margin=new Thickness(0,0,0,6)};var tagText=Ui.Text("本机离线",11);tagText.Margin=new Thickness(0);tagText.SetResourceReference(TextBlock.ForegroundProperty,"SelectedText");var tag=new Border{Child=tagText,Padding=new Thickness(6,3,6,3),CornerRadius=new CornerRadius(4),VerticalAlignment=VerticalAlignment.Center};tag.SetResourceReference(Border.BackgroundProperty,"SelectedFill");DockPanel.SetDock(tag,Dock.Right);header.Children.Add(tag);header.Children.Add(Ui.Text("识别结果",18));Add(header,0);
        ocrHint.Margin=new Thickness(0);ocrFeedback.Child=new ScrollViewer{Content=ocrHint,MaxHeight=44,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false};ocrFeedback.SetResourceReference(Border.BackgroundProperty,"Page");Add(ocrFeedback,1);
        ocrText.Margin=new Thickness(0,10,0,10);Add(ocrText,2);
        var actions=new Grid();actions.ColumnDefinitions.Add(new ColumnDefinition());actions.ColumnDefinitions.Add(new ColumnDefinition());copyOcrButton.Margin=new Thickness(0,0,4,0);actions.Children.Add(copyOcrButton);
        var close=Ui.Describe(Ui.Button("关闭面板",CloseOcrPanel,"关闭面板并取消正在进行的识别"),"关闭文字面板");close.Margin=new Thickness(4,0,0,0);Grid.SetColumn(close,1);actions.Children.Add(close);Add(actions,3);
        var frame=new Border{Child=ocrPanel,Padding=new Thickness(12),CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1),Margin=new Thickness(0,0,16,12)};frame.SetResourceReference(Border.BackgroundProperty,"Card");frame.SetResourceReference(Border.BorderBrushProperty,"Line");frame.SetBinding(VisibilityProperty,new Binding(nameof(Visibility)){Source=ocrPanel});
        ocrText.TextChanged+=(_,_)=>{if(copyingOcrText&&ocrText.Text!=ocrCopyText){InvalidateOcrCopy();OcrStatus("文字已更改，已取消复制等待，可复制当前内容。");}if(!recognizing&&ocrResult?.Revision==Document.Revision)SetOcrHint(ocrText.Text==ocrResult.Text?OcrReadyHint(ocrResult):"文字已编辑 · 复制当前内容。");UpdateOcrControls();};
        ToolTipService.SetShowOnDisabled(copyOcrButton,true);UpdateOcrControls();return frame;
    }
    private void SetOcrHint(string message,bool error=false)
    {
        ocrHint.Text=message;ocrHint.SetResourceReference(TextBlock.ForegroundProperty,error?"Error":"Muted");ocrFeedback.SetResourceReference(Border.BackgroundProperty,error?"ErrorFill":"Page");
    }
    private void OcrStatus(string message){if(!closed&&!copying)SetStatus(message);}
    private static string OcrReadyHint(OcrResult result)=>result.ReadingOrderCorrected?$"已识别 {result.Lines.Count} 行 · 已调整倒置阅读顺序。":$"已识别 {result.Lines.Count} 行 · 可修改后复制。";
    private void UpdateOcrControls()
    {
        bool cancelling=recognizing&&ocrCancel?.IsCancellationRequested==true;
        recognizeButton.Content=recognizing?(cancelling?"正在取消…":"取消识别"):ocrResult!=null?(ocrPanel.Visibility==Visibility.Visible?"重新识别":"查看文字"):"识别文字";
        recognizeButton.IsEnabled=!closed&&!cancelling;
        bool valid=ocrResult?.Revision==Document.Revision;
        ocrText.IsReadOnly=recognizing||!valid;
        copyOcrButton.Content=copyingOcrText?"正在复制…":"复制全文";
        copyOcrButton.IsEnabled=!closed&&!recognizing&&!copyingOcrText&&valid&&!string.IsNullOrWhiteSpace(ocrText.Text);
        copyOcrButton.ToolTip=copyingOcrText?"正在复制；编辑文字或关闭面板可取消等待":recognizing?"识别完成后可复制文字":valid?"复制当前文字；空内容不会改动剪贴板":"请先识别当前图像";
        AutomationProperties.SetItemStatus(copyOcrButton,copyingOcrText?"正在复制当前文字":copyOcrButton.IsEnabled?"可复制当前文字":"当前不可复制");
        AutomationProperties.SetItemStatus(ocrText,recognizing?"正在识别，暂时只读":copyingOcrText?"正在复制，编辑内容可取消等待":valid?(ocrResult!.ReadingOrderCorrected?"可编辑识别结果，已调整倒置阅读顺序":"可编辑识别结果"):"当前没有有效识别结果");
    }
    private void CancelOcrRequest()
    {
        if(!recognizing)return;ocrCancel?.Cancel();SetOcrHint("正在取消识别，请稍候…");OcrStatus("正在取消识别，已修改的有效文字会保留。");UpdateOcrControls();
    }
    private void CloseOcrPanel()
    {
        bool wasCopying=copyingOcrText;InvalidateOcrCopy(true);
        if(recognizing)CancelOcrRequest();else ocrGeneration++;
        if(wasCopying)OcrStatus("已取消复制等待，识别结果仍保留。");
        ocrPanel.Visibility=Visibility.Collapsed;UpdateOcrControls();
    }
    private void InvalidateOcr()
    {
        InvalidateOcrCopy();ocrGeneration++;ocrCancel?.Cancel();ocrResult=null;ocrText.Clear();ResetOcrUndo();
        SetOcrHint("图像已更改，请重新识别文字。");UpdateOcrControls();if(ocrPanel.Visibility==Visibility.Visible)OcrStatus("图像已更改，请重新识别文字。");
    }
    private void ResetOcrUndo(){bool enabled=ocrText.IsUndoEnabled;ocrText.IsUndoEnabled=false;ocrText.IsUndoEnabled=enabled;}
    private void InvalidateOcrCopy(bool restoreHint=false)
    {
        bool wasCopying=copyingOcrText;ocrCopyGeneration++;copyingOcrText=false;ocrCopyText=null;
        if(restoreHint&&wasCopying&&!closed&&ocrResult?.Revision==Document.Revision)
            SetOcrHint(ocrText.Text==ocrResult.Text?OcrReadyHint(ocrResult):"文字已编辑 · 复制当前内容。");
    }
    private void OnTextClipboardCommand(object sender,ExecutedRoutedEventArgs e)
    {
        if(!copyingOcrText||e.Command!=ApplicationCommands.Copy&&e.Command!=ApplicationCommands.Cut)return;
        InvalidateOcrCopy(true);OcrStatus("已取消全文复制等待。");UpdateOcrControls();
        // Continue the original text command; do not replace its selection or clipboard behavior.
    }
    private async Task CopyRecognizedText()
    {
        if(!CanRunAction()||!CommitText()||recognizing||copyingOcrText||ocrResult?.Revision!=Document.Revision||ocrPanel.Visibility!=Visibility.Visible||string.IsNullOrWhiteSpace(ocrText.Text))return;
        long revision=Document.Revision,generation=ocrGeneration,copyGeneration=++ocrCopyGeneration;var result=ocrResult;string text=ocrText.Text;
        copyingOcrText=true;ocrCopyText=text;SetOcrHint("正在复制当前文字…编辑内容或关闭面板可取消等待。");OcrStatus("正在复制文字…");UpdateOcrControls();
        bool Current()=>!closed&&!recognizing&&ocrCopyGeneration==copyGeneration&&ocrGeneration==generation&&ocrPanel.Visibility==Visibility.Visible&&Document.Revision==revision&&ReferenceEquals(ocrResult,result)&&ocrText.Text==text;
        try
        {
            bool copied=await CopyOcrText(text,Current);if(!Current())return;
            SetOcrHint(copied?"文字已复制，可继续编辑或复制。":"复制失败，文字仍保留，可重试。",!copied);OcrStatus(copied?"文字已复制":"复制失败，请重试。");
        }
        catch(Exception ex){if(Current()){SetOcrHint("复制失败，文字仍保留，可重试。",true);OcrStatus("文字复制失败，请重试："+ex.Message);}}
        finally{if(ocrCopyGeneration==copyGeneration){copyingOcrText=false;ocrCopyText=null;if(!closed)UpdateOcrControls();}}
    }
    private async Task Recognize()
    {
        if(closed)return;if(recognizing){CancelOcrRequest();return;}if(!CanRunAction()||!CommitText())return;InvalidateOcrCopy(true);
        bool reveal=ocrPanel.Visibility!=Visibility.Visible&&ocrResult?.Revision==Document.Revision;ocrPanel.Visibility=Visibility.Visible;if(reveal){UpdateOcrControls();return;}
        if(!App.Instance.Ocr.IsAvailable){string error=App.Instance.Ocr.AvailabilityError??"OCR 模型不可用";SetOcrHint("模型未就绪，截图与标注仍可使用。",true);OcrStatus(error);return;}
        try{OcrService.ValidateInputDimensions((int)Document.CropBounds.Width,(int)Document.CropBounds.Height);}
        catch(InvalidOperationException ex){SetOcrHint("图片超过识别上限，请先裁剪后重试。",true);OcrStatus(ex.Message);UpdateOcrControls();return;}
        var prior=ocrResult?.Revision==Document.Revision?ocrResult:null;string priorText=prior==null?"":ocrText.Text;
        long revision=Document.Revision,generation=++ocrGeneration;var request=new CancellationTokenSource();var token=request.Token;ocrCancel=request;recognizing=true;ocrResult=null;
        SetOcrHint(prior==null?"正在本机识别文字…":"正在重新识别，现有文字暂时只读。");OcrStatus("正在本机识别文字，可点击“取消识别”。");UpdateOcrControls();
        bool Relevant()=>!closed&&ocrGeneration==generation&&Document.Revision==revision&&ReferenceEquals(ocrCancel,request);
        bool RestorePrior()
        {
            if(!Relevant()||prior==null)return false;ocrResult=prior;ocrText.Text=priorText;ResetOcrUndo();return true;
        }
        void Cancelled()
        {
            if(!Relevant())return;bool restored=RestorePrior();SetOcrHint(restored?"识别已取消，原文字已保留。":"识别已取消，可重新识别。");OcrStatus(restored?"识别已取消，已修改的文字仍保留。":"识别已取消。");
        }
        try
        {
            var result=await RecognizeImage(RenderOcrImage(Document),revision,token);
            if(!Relevant())return;if(token.IsCancellationRequested){Cancelled();return;}
            if(result.Revision!=revision)throw new InvalidOperationException("返回的识别结果已失效，请重新识别。");
            var filtered=OcrSafety.ExcludeRedactions(Document,result);
            if(filtered.Lines.Count==0&&prior!=null&&!string.IsNullOrWhiteSpace(priorText)){RestorePrior();SetOcrHint("本次未识别到文字，原文字已保留。");OcrStatus("本次未识别到文字，已保留原文字，可调整图片后重试。");return;}
            ocrResult=filtered;ocrText.Text=filtered.Text;ResetOcrUndo();SetOcrHint(filtered.Lines.Count==0?"未识别到文字，可调整图片后重试。":OcrReadyHint(filtered));OcrStatus(filtered.Lines.Count==0?"未识别到文字。":"识别完成，可查看和修改文字。");
        }
        catch(OperationCanceledException)when(token.IsCancellationRequested){Cancelled();}
        catch(Exception ex){if(Relevant()){if(token.IsCancellationRequested)Cancelled();else{bool restored=RestorePrior();SetOcrHint(restored?"识别未完成，原文字已保留。":"识别未完成，可重新识别。",true);OcrStatus("识别未完成"+(restored?"，原文字已保留":"")+"："+ex.Message);}}}
        finally{if(ReferenceEquals(ocrCancel,request)){ocrCancel=null;recognizing=false;if(!closed)UpdateOcrControls();}request.Dispose();}
    }
}
