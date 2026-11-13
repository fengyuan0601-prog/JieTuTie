using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using JieTuTie.Core;
using JieTuTie.Imaging;

namespace JieTuTie;

/// <summary>One live in-memory session row. Its owner disposes subscriptions when removed or closed.</summary>
internal sealed class SessionHistoryItem:IDisposable
{
    private readonly CaptureDocument document;
    private readonly Image preview=new(){Width=96,Height=64,Stretch=Stretch.Uniform};
    private readonly TextBlock title=Ui.Text("",14),detail=Ui.Text("",12,true);
    private readonly Button open,pin;
    private Func<CaptureDocument, System.Windows.Media.Imaging.BitmapSource> RenderThumbnail=doc=>DocumentRenderer.RenderPreview(doc);
    private bool disposed;
    private bool previewUnavailable;
    private int ordinal;
    public Border View{get;}

    internal SessionHistoryItem(CaptureDocument document,int ordinal)
    {
        this.document=document;this.ordinal=ordinal;
        var previewFrame=new Border{Child=preview,Width=98,Height=66,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6)};previewFrame.SetResourceReference(Border.BackgroundProperty,"Workspace");previewFrame.SetResourceReference(Border.BorderBrushProperty,"Line");
        var content=new Grid();content.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});content.ColumnDefinitions.Add(new ColumnDefinition());content.Children.Add(previewFrame);
        var labels=new StackPanel{Margin=new Thickness(14,0,0,0),VerticalAlignment=VerticalAlignment.Center};title.FontWeight=FontWeights.SemiBold;title.Margin=new Thickness(0,0,0,6);labels.Children.Add(title);detail.Margin=new Thickness(0);labels.Children.Add(detail);Grid.SetColumn(labels,1);content.Children.Add(labels);
        open=Ui.Button("",()=>App.Instance.Edit(document),"打开图片，继续标注或保存");open.Content=content;open.HorizontalContentAlignment=HorizontalAlignment.Stretch;open.Padding=new Thickness(6);open.BorderThickness=new Thickness(0);open.Margin=new Thickness(0);open.SetResourceReference(Control.BackgroundProperty,"Card");
        var row=new DockPanel();pin=Ui.Button("贴图",()=>App.Instance.Pin(document),"贴到桌面");pin.VerticalAlignment=VerticalAlignment.Center;pin.Margin=new Thickness(10,3,3,3);DockPanel.SetDock(pin,Dock.Right);row.Children.Add(pin);row.Children.Add(open);
        View=Ui.Card(row);View.Padding=new Thickness(8);View.Margin=new Thickness(0,4,0,4);document.Changed+=Changed;Refresh();
    }
    internal void SetOrdinal(int value){ordinal=value;RefreshLabels();}
    private void RefreshLabels()
    {
        bool cropped=document.CropBounds!=new Rect(0,0,document.Width,document.Height);title.Text="图片 "+ordinal.ToString("00")+(cropped?"  ·  已裁剪":"");
        detail.Text=$"{document.CropBounds.Width:N0} × {document.CropBounds.Height:N0} 像素  ·  {document.Annotations.Count} 个标注";Ui.Describe(open,"打开会话"+title.Text,"继续标注或保存；"+detail.Text);
        Ui.Describe(pin,"贴出会话图片 "+ordinal.ToString("00"));
        if(previewUnavailable)detail.Text+="\n预览暂不可用，可继续打开图片。";
        System.Windows.Automation.AutomationProperties.SetItemStatus(open,previewUnavailable?"预览暂不可用，可继续打开图片。":"");
    }
    private void Changed(object? sender,EventArgs e)=>Refresh();
    private void Refresh()
    {
        if(disposed)return;
        // Clear first: a failed refresh must not leave an older, possibly unredacted preview visible.
        preview.Source=null;previewUnavailable=false;RefreshLabels();
        try{preview.Source=RenderThumbnail(document);}
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or OutOfMemoryException){previewUnavailable=true;RefreshLabels();}
    }
    public void Dispose(){if(disposed)return;disposed=true;document.Changed-=Changed;preview.Source=null;}
}
