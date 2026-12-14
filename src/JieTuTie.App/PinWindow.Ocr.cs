using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Input;
using JieTuTie.Imaging;
using JieTuTie.Core;
using JieTuTie.Ocr;
using System.Windows.Media.Imaging;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace JieTuTie;

public sealed partial class PinWindow
{
    private Action<string> Notify=message=>App.Instance.Notice(message);
    private string ocrStatus="";
    private Border? copyFeedbackBadge;
    private Func<CaptureDocument,BitmapSource> RenderOcrImage=DocumentRenderer.Render;
    private void UpdateTextMenu()
    {
        if(textMenu==null)return;bool cancelling=recognizing&&cancellation?.IsCancellationRequested==true;
        textMenu.IsChecked=selecting;textMenu.Header=recognizing?(cancelling?"正在取消…":"取消文字识别"):selecting?"退出选字":"选择文字";textMenu.IsEnabled=!closed&&!cancelling;
        textMenu.ToolTip=string.IsNullOrEmpty(ocrStatus)?"在本机识别文字行，进入选字后可点击行框复制。":ocrStatus;AutomationProperties.SetItemStatus(textMenu,ocrStatus);
    }
    private void SetOcrFeedback(string message,bool notify=true){ocrStatus=message;UpdateTextMenu();if(notify)Notify(message);}
    private int highlightedRow = -1;

    // Reflow on recognition and zoom. A copy only changes the old and new row
    // and a single feedback badge, leaving every other automation element intact.
    private void DrawLines()
    {
        textOverlay.Children.Clear();
        copyFeedbackBadge = null;
        highlightedRow = -1;
        if (!selecting || ocr == null) return;
        int selected = -1;
        for (int i = 0; i < ocr.Lines.Count; i++)
        {
            var line = ocr.Lines[i];
            if (ReferenceEquals(line, selectedOcrLine)) selected = i;
            var row = new Border
            {
                Width = Math.Max(2, line.Bounds.Width * scale), Height = Math.Max(2, line.Bounds.Height * scale),
                CornerRadius = new CornerRadius(3), BorderBrush = Brushes.White, BorderThickness = new Thickness(.75),
                Child = new Border { CornerRadius = new CornerRadius(2) }
            };
            AutomationProperties.SetName(row, $"第 {i+1} 行文字");
            Canvas.SetLeft(row, line.Bounds.X * scale);
            Canvas.SetTop(row, line.Bounds.Y * scale);
            textOverlay.Children.Add(row);
            StyleLine(i, false);
        }
        RefreshHighlight(selected);
    }

    private void StyleLine(int index, bool active)
    {
        var row = (Border)textOverlay.Children[index];
        var stroke = (Border)row.Child;
        bool error = active && lineCopyState == LineCopyState.Failed;
        stroke.BorderThickness = new Thickness(active ? 2 : 1);
        stroke.Opacity = active && lineCopyState == LineCopyState.Copying ? .7 : 1;
        stroke.SetResourceReference(Border.BorderBrushProperty, error ? "Error" : "Accent");
        stroke.SetResourceReference(Border.BackgroundProperty, error ? "OcrLineErrorFill" : active ? "OcrLineSelectedFill" : "OcrLineFill");
        AutomationProperties.SetItemStatus(row, active ? ocrStatus : "点击复制此行文字");
    }

    private void RefreshHighlight(int index = -1)
    {
        if (index >= 0 && textOverlay.Children.Count == 0)
        {
            DrawLines();
            return;
        }
        if (highlightedRow >= 0 && highlightedRow != index) StyleLine(highlightedRow, false);
        highlightedRow = index;
        if (index >= 0) StyleLine(index, true);
        if (index < 0 || selectedOcrLine == null || selectedOcrLine.Bounds.Width * scale < 100)
        {
            if (copyFeedbackBadge != null) textOverlay.Children.Remove(copyFeedbackBadge);
            copyFeedbackBadge = null;
            return;
        }

        if (copyFeedbackBadge == null)
        {
            var text = new TextBlock { FontSize = 11, FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            copyFeedbackBadge = new Border { Width = 82, Height = 22, CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1), Child = text, Visibility = Visibility.Collapsed };
            textOverlay.Children.Add(copyFeedbackBadge);
        }
        var label = (TextBlock)copyFeedbackBadge.Child;
        bool error = lineCopyState == LineCopyState.Failed;
        label.Text = lineCopyState == LineCopyState.Copying ? "正在复制…" : error ? "复制失败" : "已复制";
        if (copyFeedbackBadge.Tag is not bool previous || previous != error)
        {
            copyFeedbackBadge.Tag = error;
            label.SetResourceReference(TextBlock.ForegroundProperty, error ? "Error" : "SelectedText");
            copyFeedbackBadge.SetResourceReference(Border.BackgroundProperty, error ? "ErrorFill" : "SelectedFill");
            copyFeedbackBadge.SetResourceReference(Border.BorderBrushProperty, error ? "Error" : "Accent");
        }
        UpdateCopyBadgePlacement();
    }
    private void UpdateCopyBadgePlacement()
    {
        var badge=copyFeedbackBadge;if(badge==null)return;badge.Visibility=Visibility.Collapsed;
        if(!selecting||ocr==null||selectedOcrLine is not { } selected)return;
        var visible=new Rect(0,0,imageGrid.Width,imageGrid.Height);
        if(viewport.Template?.FindName("PART_ScrollContentPresenter",viewport) is FrameworkElement presenter&&presenter.ActualWidth>0&&presenter.ActualHeight>0&&presenter.IsAncestorOf(imageGrid))
            visible.Intersect(new Rect(presenter.TranslatePoint(new Point(0,0),imageGrid),new Size(presenter.ActualWidth,presenter.ActualHeight)));
        var row=new Rect(selected.Bounds.X*scale,selected.Bounds.Y*scale,selected.Bounds.Width*scale,selected.Bounds.Height*scale);
        if(visible.IsEmpty||visible.Width<badge.Width+4||!row.IntersectsWith(visible))return;
        double x=Math.Clamp(row.Right-badge.Width,visible.Left+2,visible.Right-badge.Width-2);
        foreach(double y in new[]{row.Top-badge.Height-4,row.Bottom+4})
        {
            var area=new Rect(x,y,badge.Width,badge.Height);
            if(y<visible.Top+2||area.Bottom>visible.Bottom-2||ocr.Lines.Any(line=>new Rect(line.Bounds.X*scale,line.Bounds.Y*scale,line.Bounds.Width*scale,line.Bounds.Height*scale).IntersectsWith(area)))continue;
            Canvas.SetLeft(badge,x);Canvas.SetTop(badge,y);badge.Visibility=Visibility.Visible;return;
        }
    }
    private async Task ToggleTextSelectionAsync()
    {
        if(closed)return;
        if(recognizing){cancellation?.Cancel();SetOcrFeedback("正在取消文字识别，请稍候…",false);return;}
        if(selecting){StopSelecting();SetOcrFeedback("已退出选字，可重新识别。",false);return;}
        if(previewFailed){SetOcrFeedback("预览尚未恢复，请先重试预览。");return;}
        if(!App.Instance.Ocr.IsAvailable){SetOcrFeedback(App.Instance.Ocr.AvailabilityError??"OCR 模型不可用");return;}
        try{OcrService.ValidateInputDimensions((int)Document.CropBounds.Width,(int)Document.CropBounds.Height);}
        catch(InvalidOperationException ex){SetOcrFeedback(ex.Message);return;}
        var request=new CancellationTokenSource();cancellation=request;var token=request.Token;long revision=Document.Revision;recognizing=true;SetOcrFeedback("正在本机识别文字，右键可取消。",false);
        bool Current()=>!closed&&Document.Revision==revision&&ReferenceEquals(cancellation,request);
        void Cancelled(){if(!Current())return;StopSelecting();SetOcrFeedback("识别已取消，可重新识别。");}
        try
        {
            var result=await RecognizeImage(RenderOcrImage(Document),revision,token);
            if(!Current())return;if(token.IsCancellationRequested){Cancelled();return;}
            if(result.Revision!=revision)throw new InvalidOperationException("识别结果已失效，请重新识别。");
            var filtered=OcrSafety.ExcludeRedactions(Document,result);
            if(filtered.Lines.Count==0||string.IsNullOrWhiteSpace(filtered.Text)){StopSelecting();SetOcrFeedback("未识别到可选文字，可调整图片后重试。");return;}
            ocr=filtered;selecting=true;selectedOcrLine=null;lineCopyState=LineCopyState.None;frame.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty,"Accent");Cursor=Cursors.IBeam;DrawLines();SetOcrFeedback($"已识别 {filtered.Lines.Count} 行。"+(filtered.ReadingOrderCorrected?"已调整倒置阅读顺序。":"")+"点击文字行复制；右键可退出。");
        }
        catch(OperationCanceledException)when(token.IsCancellationRequested){Cancelled();}
        catch(Exception ex){if(Current()){if(token.IsCancellationRequested)Cancelled();else{StopSelecting();SetOcrFeedback("识别未完成："+ex.Message);}}}
        finally{if(ReferenceEquals(cancellation,request)){cancellation=null;recognizing=false;if(!closed)UpdateMenus();}request.Dispose();}
    }
}
