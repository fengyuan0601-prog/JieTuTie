using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Core;
using JieTuTie.Imaging;

namespace JieTuTie;
public sealed partial class PinWindow
{
    private Func<CaptureDocument,BitmapSource> RenderImage=DocumentRenderer.Render;
    private ScrollViewer viewport=null!;
    private Border previewFailure=null!;
    private bool previewFailed;
    private Border CreatePreviewFrame()
    {
        viewport=new ScrollViewer{Content=imageGrid,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center};
        viewport.ScrollChanged+=(_,_)=>UpdateCopyBadgePlacement();viewport.SizeChanged+=(_,_)=>UpdateCopyBadgePlacement();
        var content=new DockPanel();var retry=Ui.Describe(Ui.Button("重试预览",RefreshPreview,primary:true),"重试贴图预览");retry.Margin=new Thickness(0,0,8,0);var close=Ui.Describe(Ui.Button("关闭贴图",Close),"关闭此贴图");close.Margin=new Thickness(0);var actions=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,12,0,0)};actions.Children.Add(retry);actions.Children.Add(close);DockPanel.SetDock(actions,Dock.Bottom);content.Children.Add(actions);
        var text=new StackPanel();var title=Ui.Text("预览暂不可用",16);title.FontWeight=FontWeights.SemiBold;text.Children.Add(title);text.Children.Add(Ui.Text("原图与标注仍在。可重试预览，或从右键菜单保存图片。",12,true));content.Children.Add(new ScrollViewer{Content=text,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        previewFailure=new Border{Child=content,Padding=new Thickness(18),Visibility=Visibility.Collapsed};previewFailure.SetResourceReference(Border.BackgroundProperty,"Workspace");
        var root=new Grid();root.Children.Add(viewport);root.Children.Add(previewFailure);var border=new Border{Child=root,BorderBrush=Ui.Brush("#7485F6"),BorderThickness=new Thickness(2),CornerRadius=new CornerRadius(3)};border.SetResourceReference(Border.BackgroundProperty,"Workspace");return border;
    }
    private void Update()
    {
        // A failed redaction refresh must never leave the older unredacted bitmap visible.
        image.Source=null;
        try{image.Source=RenderImage(Document);previewFailed=false;viewport.Visibility=Visibility.Visible;previewFailure.Visibility=Visibility.Collapsed;}
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or OutOfMemoryException)
        {previewFailed=true;viewport.Visibility=Visibility.Collapsed;previewFailure.Visibility=Visibility.Visible;}
    }
    private void RefreshPreview(){if(closed)return;cancellation?.Cancel();StopSelecting();Update();ResizePin();}
}
