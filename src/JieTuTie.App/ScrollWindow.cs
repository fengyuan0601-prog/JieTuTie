using System;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using JieTuTie.Core;
using JieTuTie.Imaging;
using JieTuTie.Platform;
using JieTuTie.ScrollCapture;

namespace JieTuTie;

public sealed partial class ScrollWindow:Window
{
    private readonly ScrollStitcher stitcher;
    private readonly Int32Rect bounds;
    private readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(650)};
    private readonly Image preview=new(){Stretch=Stretch.Uniform};
    private readonly TextBlock status;
    private readonly TextBlock dimensions;
    private readonly Grid outputActions;
    private readonly Button pause;
    private readonly Button finish;
    private readonly Button save;
    private readonly Window[] hidden;
    private bool sampling,closed,finishing,paused=true;
    private CancellationTokenSource? activeSample;
    private TaskCompletionSource? sampleCompletion;
    private Func<CaptureDocument,bool> OpenEditor = doc => App.Instance.Edit(doc);
    private Func<BitmapSource,bool> SaveImage;
    public ScrollWindow(CaptureResult first)
    {
        SaveImage=SaveConfirmedImage;
        Ui.StyleWindow(this);Title="截图钉 · 纵向长截图";Width=440;Height=640;MinWidth=380;MinHeight=450;ResizeMode=ResizeMode.CanResize;Topmost=true;ShowActivated=false;bounds=first.Bounds;stitcher=new ScrollStitcher(first.Image);
        hidden=Application.Current.Windows.Cast<Window>().Where(w=>w!=this&&w.IsVisible).ToArray();foreach(var w in hidden)w.Hide();
        var mon=DesktopCapture.GetCurrentMonitor();
        SourceInitialized+=(_,_)=>DesktopCapture.PlaceWindowPhysical(this,Math.Max(mon.WorkArea.X,mon.WorkArea.X+mon.WorkArea.Width-(int)Math.Ceiling(Width*mon.ScaleX)-24),mon.WorkArea.Y+(int)Math.Ceiling(20*mon.ScaleY));
        var p=new Grid{Margin=new Thickness(20)};p.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});p.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star),MinHeight=48});p.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});p.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        var heading=new StackPanel();var title=Ui.Text("向下滚动，接成一张",22);title.FontWeight=FontWeights.SemiBold;heading.Children.Add(title);heading.Children.Add(Ui.Text("避开固定标题和侧栏，每次滚动不超过选区的一半。",13,true));p.Children.Add(heading);
        BuildPreview=()=>stitcher.CreatePreview(720,720,previewRecent?stitcher.FrameHeight:0);var previewFrame=CreatePreviewFrame();Grid.SetRow(previewFrame,1);p.Children.Add(previewFrame);
        var info=new StackPanel();dimensions=Ui.Text($"{stitcher.Width} × {stitcher.Height} 像素 · 已确认",13);dimensions.FontWeight=FontWeights.SemiBold;info.Children.Add(dimensions);status=Ui.Text("已保留首帧。点击开始，然后回到原窗口手动向下滚动。",13,true);info.Children.Add(new ScrollViewer{Content=status,MaxHeight=48,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});var infoFrame=new Border{Child=info,Padding=new Thickness(12,8,12,8),CornerRadius=new CornerRadius(8)};infoFrame.SetResourceReference(Border.BackgroundProperty,"Card");Grid.SetRow(infoFrame,2);p.Children.Add(infoFrame);
        outputActions=new Grid{Margin=new Thickness(-3,10,-3,-3)};outputActions.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});outputActions.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});outputActions.ColumnDefinitions.Add(new ColumnDefinition());outputActions.ColumnDefinitions.Add(new ColumnDefinition());Grid.SetRow(outputActions,3);p.Children.Add(outputActions);
        pause=Ui.Button("开始采集",async()=>await ToggleCaptureAsync());outputActions.Children.Add(pause);
        finish=Ui.Button("完成并编辑",async()=>await FinishAsync(),"停止采集，进入编辑器裁剪、标注和保存",primary:true);Grid.SetColumn(finish,1);outputActions.Children.Add(finish);
        save=Ui.Button("保存确认部分…",async()=>await SaveAsync(),"暂停采集，将已确认图像直接保存；采集窗继续保留");Grid.SetRow(save,1);outputActions.Children.Add(save);
        var cancel=Ui.Button("取消",Close);Grid.SetRow(cancel,1);Grid.SetColumn(cancel,1);outputActions.Children.Add(cancel);Content=p;timer.Tick+=Sample;Closed+=(_,_)=>{closed=true;activeSample?.Cancel();timer.Stop();foreach(var w in hidden)if(w.IsLoaded)Ui.ShowWithoutActivation(w);};
        RefreshPreview();
    }
    private async Task ToggleCaptureAsync()
    {
        if (finishing || closed || !pause.IsEnabled) return;
        if (paused)
        {
            paused = false;
            pause.Content = "暂停采集";
            status.Text = "正在采集，请回到原窗口缓慢向下滚动。";
            timer.Start();
            return;
        }

        paused = true;
        timer.Stop();
        pause.Content = "继续采集";
        pause.IsEnabled = false;
        finish.IsEnabled = false;
        save.IsEnabled = false;
        status.Text = "正在暂停，等待当前采样结束…";
        try
        {
            activeSample?.Cancel();
            if (sampleCompletion is { } pending) await pending.Task;
            if (!closed && status.Text.StartsWith("正在暂停", StringComparison.Ordinal))
                status.Text = "采集已暂停，确认部分已保留。";
        }
        finally
        {
            if (!closed)
            {
                pause.IsEnabled = true;
                finish.IsEnabled = true;
                save.IsEnabled = true;
                UpdatePreviewActions();
            }
        }
    }

    private Task FinishAsync()=>OutputAsync(false);
    private Task SaveAsync()=>OutputAsync(true);
    private async Task OutputAsync(bool saveOnly)
    {
        if(finishing||closed)return;
        finishing=true;paused=true;timer.Stop();pause.IsEnabled=false;finish.IsEnabled=false;save.IsEnabled=false;pause.Content="继续采集";
        UpdatePreviewActions();
        status.Text="正在停止采集并准备已确认的图像…";
        try
        {
            activeSample?.Cancel();
            if(sampleCompletion is { } pending)await pending.Task;
            if(closed)return;
            RefreshConfirmedView(true);
            var image=stitcher.Composite;
            if(saveOnly)
            {
                bool saved=SaveImage(image);
                if(!closed)status.Text=saved?"已保存确认部分。采集已暂停，可继续采集或完成。":"保存已取消，长截图仍保留。";
            }
            else if(OpenEditor(new CaptureDocument(image,"长截图")))Close();
            else status.Text="无法打开编辑器，长截图仍保留。可直接保存，或关闭部分图片后重试完成。";
        }
        catch(Exception ex){if(!closed)status.Text=(saveOnly?"保存失败，长截图仍保留：":"完成失败，长截图仍保留：")+ex.Message;}
        finally{finishing=false;if(!closed){pause.IsEnabled=true;finish.IsEnabled=true;save.IsEnabled=true;UpdatePreviewActions();}}
    }
    private bool SaveConfirmedImage(BitmapSource image)
    {
        var dialog=new Microsoft.Win32.SaveFileDialog{DefaultDirectory=Ui.ImageFolder,Title="保存长截图已确认部分",Filter="PNG 图像|*.png|JPEG 图像|*.jpg",DefaultExt=".png",FileName="截图钉-长截图-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".png",OverwritePrompt=true};
        if(PinWindow.LoweredWhile(()=>dialog.ShowDialog(this))!=true)return false;
        ImageIO.Save(image,dialog.FileName);return true;
    }
    private async void Sample(object? s,EventArgs e)
    {
        if(paused||sampling||closed||finishing)return;sampling=true;UpdatePreviewActions();using var source=new CancellationTokenSource();activeSample=source;var token=source.Token;
        var completion=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);sampleCompletion=completion;
        try
        {
            Hide();await Task.Delay(70,token);if(closed||paused)return;var frame=DesktopCapture.CaptureRegion(bounds).Image;Show();
            var result=await Task.Run(()=>stitcher.TryAppend(frame,token),token);
            CompleteSampleResult(result,token.IsCancellationRequested);
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested){}
        catch(Exception ex){PauseForSampleFailure(ex);}
        finally{if(ReferenceEquals(activeSample,source))activeSample=null;sampling=false;if(!closed)UpdatePreviewActions();try{if(!closed&&!IsVisible)Show();}finally{if(ReferenceEquals(sampleCompletion,completion))sampleCompletion=null;completion.TrySetResult();}}
    }
}




