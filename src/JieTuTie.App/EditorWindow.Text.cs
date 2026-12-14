using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using JieTuTie.Core;

namespace JieTuTie;

public sealed partial class EditorWindow
{
    private UiTextCard? textEditor;
    private bool arrangingTextEditor;
    private DispatcherOperation? textEditorReveal;

    private void EditText(Annotation annotation)
    {
        if(!CanRunAction()||!CommitText())return;
        if(!Document.Annotations.Any(existing=>existing.Id==annotation.Id)&&Document.Annotations.Count>=CaptureDocument.MaxAnnotations){SetStatus("已达到 1,000 个标注上限；请先删除部分标注。");return;}
        textAnnotation=annotation;
        textEditor = new UiTextCard(annotation.Text, false, (card, submit) =>
        {
            if (card != textEditor) return;
            if (!submit) CancelTextInput();
            else if (CanRunAction()) CommitText();
        });
        editingText = textEditor.Input;
        textEditor.Loaded += (card, _) => { if (ReferenceEquals(card, textEditor)) UpdateTextEditorLayout(true); };
        canvas.Children.Add(textEditor);
        UpdateTextEditorLayout(true);
        editingText.Focus();
        editingText.SelectAll();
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
            // Place in viewport units first. Keep small images visible beside
            // the card, even when the source is a very tall fitted capture.
            const double gap = 12;
            var image = new Size(Document.Width * zoom, Document.Height * zoom);
            var anchor = new Point(textAnnotation.Start.X * zoom, textAnnotation.Start.Y * zoom);
            double side = availableWidth - image.Width - gap - 4;
            double width = side >= 260 ? Math.Min(340, side) : Math.Clamp(availableWidth - 16, 180, 340);
            double height = Math.Clamp(availableHeight - 4, 88, 228);
            double x = Math.Clamp(anchor.X - width / 2, 0, Math.Max(0, image.Width - width));
            double y = Math.Clamp(anchor.Y - height / 2, 0, Math.Max(0, image.Height - height));
            if (side >= width) x = image.Width + gap;
            else if (image.Height + gap + height + 4 <= availableHeight) y = image.Height + gap;
            else if (anchor.X >= width + gap) x = anchor.X - width - gap;
            else if (image.Width - anchor.X >= width + gap) x = anchor.X + gap;
            else if (anchor.Y >= height + gap) y = anchor.Y - height - gap;
            else if (image.Height - anchor.Y >= height + gap) y = anchor.Y + gap;

            textEditor.Width = width;
            textEditor.Height = height;
            textEditor.ShowHint(availableHeight >= 120);
            textEditor.LayoutTransform = new ScaleTransform(1 / zoom, 1 / zoom);
            Canvas.SetLeft(textEditor, x / zoom);
            Canvas.SetTop(textEditor, y / zoom);
            canvas.Width = Math.Max(Document.Width, (x + width) / zoom);
            canvas.Height = Math.Max(Document.Height, (y + height) / zoom);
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
            textEditor?.ShowFailure(message);
            UpdateTextEditorLayout(true);
            return false;
        }
        RemoveTextEditor();SetStatus("文字编辑已完成，可继续标注、复制或保存。");return true;
    }
    private void CancelTextInput()
    {
        if(editingText==null||!CanRunAction())return;RemoveTextEditor();SetStatus("已取消本次文字输入，图片和已提交标注仍保留。");
    }
    private void RemoveTextEditor()
    {
        textEditorReveal?.Abort();
        textEditorReveal = null;
        if (textEditor != null) canvas.Children.Remove(textEditor);
        editingText = null;
        textAnnotation = null;
        textEditor = null;
        canvas.Width=Document.Width;canvas.Height=Document.Height;ApplyAutoFit();surface.Focus();
    }
}
