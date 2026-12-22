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
    private bool sampling,closed,finishing,paused=true;
    private CancellationTokenSource? activeSample;
    private TaskCompletionSource? sampleCompletion;
    private Func<CaptureDocument,bool> OpenEditor = doc => App.Instance.Edit(doc);
    private Func<BitmapSource,bool> SaveImage;
    public ScrollWindow(CaptureResult first)
    {
        SaveImage=SaveConfirmedImage;
        Ui.StyleWindow(this);Title="截图钉 · 纵向长截图";Width=440;Height=640;MinWidth=380;MinHeight=450;ResizeMode=ResizeMode.CanResize;Topmost=true;ShowActivated=false;bounds=first.Bounds;stitcher=new ScrollStitcher(first.Image);
        Window[] hidden = [];
        SourceInitialized += (_, _) =>
        {
            var mon = DesktopCapture.GetCurrentMonitor();
            DesktopCapture.PlaceWindowPhysical(this, Math.Max(mon.WorkArea.X, mon.WorkArea.X + mon.WorkArea.Width -
                (int)Math.Ceiling(Width * mon.ScaleX) - 24), mon.WorkArea.Y + (int)Math.Ceiling(20 * mon.ScaleY));
            hidden = Application.Current.Windows.Cast<Window>().Where(w => w != this && w.IsVisible).ToArray();
            foreach (var w in hidden) w.Hide();
            timer.Tick += Sample;
        };
        var p=new Grid{Margin=new Thickness(16)};p.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});p.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star),MinHeight=48});p.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});p.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        var header = new DockPanel();
        dimensions = Ui.Text(ConfirmedSize, 13, true);
        dimensions.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(dimensions, Dock.Right);
        header.Children.Add(dimensions);
        var glyph = Ui.Glyph("scroll");
        glyph.Margin = new Thickness(0, 0, 6, 0);
        header.Children.Add(glyph);
        var title = Ui.Text("纵向长截图", 17);
        title.FontWeight = FontWeights.SemiBold;
        header.Children.Add(title);
        var heading = new StackPanel();
        heading.Children.Add(header);
        heading.Children.Add(Ui.Text("避开固定栏，每次向下滚动不超过选区的一半。", 13, true));
        p.Children.Add(heading);
        BuildPreview=()=>stitcher.CreatePreview(720,720,previewRecent?stitcher.FrameHeight:0);var previewFrame=CreatePreviewFrame();Grid.SetRow(previewFrame,1);p.Children.Add(previewFrame);
        status = Ui.Text("已保留首帧。点击开始采集，再回到原窗口向下滚动。", 13);
        var message = new ScrollViewer { Content = status, MaxHeight = 48, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(message, 2);
        p.Children.Add(message);
        outputActions=new Grid{Margin=new Thickness(-3,5,-3,-3)};outputActions.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});outputActions.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});outputActions.ColumnDefinitions.Add(new ColumnDefinition());outputActions.ColumnDefinitions.Add(new ColumnDefinition());Grid.SetRow(outputActions,3);p.Children.Add(outputActions);
        pause=Ui.Button("开始采集",async()=>await ToggleCaptureAsync());outputActions.Children.Add(pause);
        pause.SetBinding(ToolTipProperty, new System.Windows.Data.Binding(nameof(Button.Content)) { Source = pause });
        finish=Ui.Button("完成并编辑",async()=>await FinishAsync(),"停止采集，进入编辑器裁剪、标注和保存",primary:true);Grid.SetColumn(finish,1);outputActions.Children.Add(finish);
        save=Ui.Button("保存确认部分…",async()=>await SaveAsync(),"暂停采集，将已确认图像直接保存；采集窗继续保留");Grid.SetRow(save,1);outputActions.Children.Add(save);
        var cancel=Ui.Button("取消",Close);Grid.SetRow(cancel,1);Grid.SetColumn(cancel,1);outputActions.Children.Add(cancel);Content=p;Closed+=(_,_)=>{closed=true;activeSample?.Cancel();timer.Stop();foreach(var w in hidden)if(w.IsLoaded)Ui.ShowWithoutActivation(w);};
        RefreshPreview();
    }
    private enum StopAction { Pause, Save, Edit }
    private bool CanAct => !closed && !finishing && pause.IsEnabled;

    private Task ToggleCaptureAsync()
    {
        if (!CanAct) return Task.CompletedTask;
        if (!paused) return StopAsync(StopAction.Pause);
        paused = false;
        pause.Content = "暂停采集";
        status.Text = "正在采集，请回到原窗口缓慢向下滚动。";
        timer.Start();
        return Task.CompletedTask;
    }

    private Task FinishAsync() => StopAsync(StopAction.Edit);
    private Task SaveAsync() => StopAsync(StopAction.Save);

    private async Task StopAsync(StopAction action)
    {
        if (!CanAct) return;
        const string waiting = "正在暂停，等待当前采样结束…";
        finishing = action != StopAction.Pause;
        paused = true;
        timer.Stop();
        pause.IsEnabled = false;
        save.IsEnabled = finish.IsEnabled = false;
        pause.Content = "继续采集";
        UpdatePreviewActions();
        status.Text = finishing ? "正在停止采集并准备已确认的图像…" : waiting;
        try
        {
            activeSample?.Cancel();
            if (sampleCompletion is { } pending) await pending.Task;
            if (closed) return;
            if (!finishing)
            {
                if (status.Text == waiting) status.Text = "采集已暂停，确认部分已保留。";
                return;
            }

            RefreshConfirmedView(true);
            var image = stitcher.Composite;
            if (action == StopAction.Save)
            {
                bool saved = SaveImage(image);
                if (!closed) status.Text = saved ? "已保存确认部分。采集已暂停，可继续采集或完成。" : "保存已取消，长截图仍保留。";
            }
            else if (OpenEditor(new CaptureDocument(image, "长截图"))) Close();
            else status.Text = "无法打开编辑器，长截图仍保留。可直接保存，或关闭部分图片后重试完成。";
        }
        catch (Exception ex)
        {
            string operation = action switch { StopAction.Pause => "暂停", StopAction.Save => "保存", _ => "完成" };
            if (!closed) status.Text = operation + "失败，长截图仍保留：" + ex.Message;
        }
        finally
        {
            finishing = false;
            if (!closed)
            {
                pause.IsEnabled = finish.IsEnabled = save.IsEnabled = true;
                UpdatePreviewActions();
            }
        }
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




