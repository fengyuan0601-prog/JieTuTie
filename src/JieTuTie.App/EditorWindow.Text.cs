using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using JieTuTie.Core;

namespace JieTuTie;

public sealed partial class EditorWindow
{
    private Border? textEditor;
    private TextBlock? textEditError;
    private TextBlock? textEditHint;
    private bool arrangingTextEditor;
    private DispatcherOperation? textEditorReveal;

    private void EditText(Annotation annotation)
    {
        if(!CanRunAction()||!CommitText())return;
        if(!Document.Annotations.Any(existing=>existing.Id==annotation.Id)&&Document.Annotations.Count>=CaptureDocument.MaxAnnotations){SetStatus("已达到 1,000 个标注上限；请先删除部分标注。");return;}
        textAnnotation=annotation;
        editingText=Ui.Describe(new TextBox{Text=annotation.Text,MaxLength=100000,FontSize=16,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(6,3,6,3),Margin=new Thickness(0,4,0,4)},"标注文字","输入文字；Enter 换行，Esc 或完成按钮提交。面板内自动折行不改变文字内容、输出位置或字号。");
        editingText.SetResourceReference(Control.ForegroundProperty,"Text");editingText.SetResourceReference(Control.BackgroundProperty,"Card");
        var content=new Grid();content.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});content.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});content.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});var header=new DockPanel();
        var actions=new StackPanel{Orientation=Orientation.Horizontal};var cancel=Ui.Describe(Ui.Button("取消",CancelTextInput,"取消本次文字输入，保留图片和已提交标注。"),"取消本次文字输入");var done=Ui.Describe(Ui.Button("完成",()=>{if(CanRunAction())CommitText();},"提交当前文字，保留图片上的标注位置",true),"完成文字输入");
        foreach(var button in new[]{cancel,done}){button.Padding=new Thickness(8,2,8,2);button.MinHeight=24;button.FontSize=12;button.Margin=new Thickness(8,0,0,0);actions.Children.Add(button);}DockPanel.SetDock(actions,Dock.Right);header.Children.Add(actions);
        var title=Ui.Text("编辑文字",13);title.FontWeight=FontWeights.SemiBold;title.Margin=new Thickness(0);title.VerticalAlignment=VerticalAlignment.Center;header.Children.Add(title);content.Children.Add(header);Grid.SetRow(editingText,1);content.Children.Add(editingText);
        textEditHint=Ui.Text("Enter 换行 · Esc 提交",12,true);textEditHint.Margin=new Thickness(0);Grid.SetRow(textEditHint,2);content.Children.Add(textEditHint);
        textEditError=Ui.Text("",12);textEditError.Margin=new Thickness(0);textEditError.SetResourceReference(TextBlock.ForegroundProperty,"Error");textEditError.Visibility=Visibility.Collapsed;Grid.SetRow(textEditError,2);content.Children.Add(textEditError);
        textEditor=new Border{Child=content,Padding=new Thickness(8),CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1.5)};textEditor.SetResourceReference(Border.BackgroundProperty,"Card");textEditor.SetResourceReference(Border.BorderBrushProperty,"Accent");
        Panel.SetZIndex(textEditor,10);textEditor.Loaded+=(_,_)=>UpdateTextEditorLayout(true);canvas.Children.Add(textEditor);UpdateTextEditorLayout(true);editingText.Focus();editingText.SelectAll();
        // The box is not loaded yet and the press that opened it may still reach the image viewport, which takes focus; focus again once input settles.
        var box=editingText;Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{if(!closed&&editingText==box&&!box.IsKeyboardFocusWithin){box.Focus();box.SelectAll();}}));
        SetStatus("输入文字（支持中文与换行）；点击“完成”或按 Esc 提交。图片缩放不影响输入字号。");
    }

    private void UpdateTextEditorLayout(bool reveal=false)
    {
        if(closed||textEditor==null||editingText==null||textAnnotation==null||arrangingTextEditor)return;
        arrangingTextEditor=true;
        try
        {
            var presenter=viewport.Template?.FindName("PART_ScrollContentPresenter",viewport) as FrameworkElement;
            double availableWidth=Math.Max(1,presenter?.ActualWidth>0?presenter.ActualWidth:(viewport.ViewportWidth>0?viewport.ViewportWidth:Math.Max(288,viewport.ActualWidth))-viewport.Padding.Left-viewport.Padding.Right);
            double availableHeight=Math.Max(1,presenter?.ActualHeight>0?presenter.ActualHeight:(viewport.ViewportHeight>0?viewport.ViewportHeight:Math.Max(208,viewport.ActualHeight))-viewport.Padding.Top-viewport.Padding.Bottom);
            textEditor.Width=Math.Clamp(availableWidth-16,180,340);textEditor.Height=Math.Clamp(availableHeight-4,88,228);
            if(textEditHint!=null)textEditHint.Visibility=textEditError?.Visibility==Visibility.Visible||availableHeight<120?Visibility.Collapsed:Visibility.Visible;
            // Only the editor card cancels the image zoom. Annotation coordinates/font size remain in source pixels.
            textEditor.LayoutTransform=new ScaleTransform(1/zoom,1/zoom);
            Size size=new(textEditor.Width/zoom,textEditor.Height/zoom);double inset=8/zoom,left=Math.Clamp(textAnnotation.Start.X,0,Math.Max(0,Document.Width-size.Width-inset)),top=Math.Clamp(textAnnotation.Start.Y,0,Math.Max(0,Document.Height-size.Height-inset));
            Canvas.SetLeft(textEditor,left);Canvas.SetTop(textEditor,top);
            // Tiny sources and zoomed-in images still expose the whole card through the viewport's scroll extent.
            canvas.Width=Math.Max(Document.Width,left+size.Width);canvas.Height=Math.Max(Document.Height,top+size.Height);
            if(reveal&&textEditorReveal==null)
            {
                var card=textEditor;textEditorReveal=Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{textEditorReveal=null;if(!closed&&ReferenceEquals(textEditor,card))card.BringIntoView();}));
            }
        }
        finally{arrangingTextEditor=false;}
    }

    private bool CommitText()
    {
        if(editingText==null||textAnnotation==null)return true;
        var updated=textAnnotation with{Text=editingText.Text};
        try
        {
            var existing=Document.Annotations.FirstOrDefault(annotation=>annotation.Id==updated.Id);
            if(!string.IsNullOrWhiteSpace(updated.Text)){if(existing==null)Document.Add(updated);else if(existing.Text!=updated.Text)Document.Replace(existing with{Text=updated.Text});}
            else if(existing!=null)Document.Delete(existing.Id);
        }
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException)
        {
            string message="文字未能提交，输入仍保留："+ex.Message;SetStatus(message);
            if(textEditError!=null){textEditError.Text="提交未完成，输入已保留。";textEditError.ToolTip=message;textEditError.Visibility=Visibility.Visible;}
            if(textEditHint!=null)textEditHint.Visibility=Visibility.Collapsed;
            AutomationProperties.SetItemStatus(editingText,message);UpdateTextEditorLayout(true);return false;
        }
        RemoveTextEditor();SetStatus("文字编辑已完成，可继续标注、复制或保存。");return true;
    }
    private void CancelTextInput()
    {
        if(editingText==null||!CanRunAction())return;RemoveTextEditor();SetStatus("已取消本次文字输入，图片和已提交标注仍保留。");
    }
    private void RemoveTextEditor()
    {
        textEditorReveal?.Abort();textEditorReveal=null;if(textEditor!=null)canvas.Children.Remove(textEditor);editingText=null;textAnnotation=null;textEditor=null;textEditError=null;textEditHint=null;
        canvas.Width=Document.Width;canvas.Height=Document.Height;ApplyAutoFit();surface.Focus();
    }
}
