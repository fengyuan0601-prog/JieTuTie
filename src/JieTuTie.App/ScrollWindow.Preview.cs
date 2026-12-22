using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using JieTuTie.ScrollCapture;

namespace JieTuTie;
public sealed partial class ScrollWindow
{
    private Func<BitmapSource> BuildPreview=null!;
    private bool previewRecent;
    private string ConfirmedSize => $"{stitcher.Width} × {stitcher.Height} 像素 · 已确认";
    private Button previewMode=null!,retryPreview=null!;
    private TextBlock previewTitle=null!;
    private Border CreatePreviewFrame()
    {
        var content=new DockPanel();var header=new DockPanel{Margin=new Thickness(0,0,0,6)};DockPanel.SetDock(header,Dock.Top);content.Children.Add(header);
        previewMode=Ui.Describe(Ui.Button("查看最近区域",TogglePreview,"切换预览范围；保存和编辑始终包含全部确认部分。"),"切换长截图预览范围");previewMode.Padding=new Thickness(8,4,8,4);previewMode.FontSize=12;previewMode.MinHeight=28;previewMode.Margin=new Thickness(8,0,0,0);DockPanel.SetDock(previewMode,Dock.Right);header.Children.Add(previewMode);
        previewTitle=Ui.Text("完整概览",12,true);previewTitle.VerticalAlignment=VerticalAlignment.Center;header.Children.Add(previewTitle);
        var imageArea=new Grid();imageArea.Children.Add(preview);retryPreview=Ui.Describe(Ui.Button("重试预览",RetryPreview),"重试长截图预览");retryPreview.Padding=new Thickness(8,4,8,4);retryPreview.MinHeight=28;retryPreview.HorizontalAlignment=HorizontalAlignment.Center;retryPreview.VerticalAlignment=VerticalAlignment.Center;retryPreview.Visibility=Visibility.Collapsed;imageArea.Children.Add(retryPreview);content.Children.Add(imageArea);
        var frame=new Border{Child=content,Padding=new Thickness(10),CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1),Margin=new Thickness(0,6,0,6)};frame.SetResourceReference(Border.BackgroundProperty,"Workspace");frame.SetResourceReference(Border.BorderBrushProperty,"Line");return frame;
    }
    private bool CanPreview => CanAct && !sampling;
    private void UpdatePreviewActions() => previewMode.IsEnabled = retryPreview.IsEnabled = CanPreview;
    private bool RefreshPreview()
    {
        if(closed)return false;preview.Source=null;retryPreview.Visibility=Visibility.Collapsed;
        previewTitle.Text=previewRecent?"最近确认区域":"完整概览";previewTitle.SetResourceReference(TextBlock.ForegroundProperty,"Muted");previewMode.Content=previewRecent?"查看完整概览":"查看最近区域";
        try{preview.Source=BuildPreview();return true;}
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or OutOfMemoryException)
        {
            paused=true;timer.Stop();pause.Content="继续采集";retryPreview.Visibility=Visibility.Visible;previewTitle.Text+=" · 未更新";previewTitle.SetResourceReference(TextBlock.ForegroundProperty,"Error");status.Text="预览暂不可用，已确认图像仍保留。可重试预览或保存确认部分。";return false;
        }
        finally
        {
            System.Windows.Automation.AutomationProperties.SetItemStatus(previewMode, previewTitle.Text + "，保存始终包含全部确认部分。");
        }
    }
    private void TogglePreview()
    {
        if (!CanPreview) return;
        previewRecent = !previewRecent;
        if (RefreshPreview()) status.Text = "预览范围已切换，保存和编辑仍包含全部确认部分。";
    }
    private void RetryPreview()
    {
        if (CanPreview && RefreshConfirmedView(false))
            status.Text = paused ? "预览已更新。采集仍暂停，可继续或保存。" : "预览已更新。正在采集，请回到原窗口缓慢向下滚动。";
    }
    private bool RefreshConfirmedView(bool preserveStatus)
    {
        if(closed)return false;string previous=status.Text;dimensions.Text=ConfirmedSize;bool refreshed=RefreshPreview();if(refreshed&&preserveStatus)status.Text=previous;return refreshed;
    }
    private void CompleteSampleResult(AppendResult result,bool interrupted)
    {
        if(closed)return;
        if(paused||interrupted){if(result==AppendResult.Appended&&!finishing)RefreshConfirmedView(true);return;}
        ApplySampleResult(result);
    }
    private void PauseForSampleFailure(Exception error)
    {
        if(closed)return;paused=true;timer.Stop();pause.Content="继续采集";status.Text="已暂停，确认部分仍保留："+error.Message;RefreshConfirmedView(true);
    }
    private void ApplySampleResult(AppendResult result)
    {
        if(closed||finishing)return;
        dimensions.Text=ConfirmedSize;status.Text=stitcher.LastMessage;
        if(result==AppendResult.Appended)RefreshPreview();
        if(result==AppendResult.NoMatch||result==AppendResult.Limit){paused=true;timer.Stop();pause.Content="继续采集";status.Text+=" 已暂停，可完成并保存当前有效部分。";}
    }
}
