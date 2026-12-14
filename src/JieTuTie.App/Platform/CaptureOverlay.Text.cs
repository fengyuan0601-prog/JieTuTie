// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using JieTuTie.Core;

namespace JieTuTie.Platform;

public static partial class CaptureOverlay
{
    private sealed partial class OverlayWindow
    {
        private UiTextCard? textEditorCard;
        private Point textEditorAnchor;
        private bool arrangingTextEditor;

        private void ShowTextEditor(Point physical,Annotation? existing=null)
        {
            if (!session.CanEditSelection || !CommitTextEditor() || !session.CommitTextEditors()) return;
            if(existing==null&&session.Document?.Annotations.Count>=CaptureDocument.MaxAnnotations){session.Message="已达到 1,000 个标注上限；请先删除部分标注。";session.Refresh();return;}
            textEditorAnchor=physical;
            textEditorCard = new UiTextCard(existing?.Text ?? "", true, (card, submit) =>
            {
                if (card != textEditorCard || !session.CanEditSelection) return;
                if (!submit) CancelTextInput();
                else if (CommitTextEditor()) Surface.Focus();
            });
            var current = textEditor = textEditorCard.Input;
            current.Tag = (physical, existing);
            toolbarLayer.Children.Add(textEditorCard);
            UpdateTextEditorLayout();
            current.LostKeyboardFocus += (_, e) =>
            {
                if (current != textEditor || !session.CanEditSelection) return;
                if (e.NewFocus is Visual next && textEditorCard?.IsAncestorOf(next) == true) return;
                CommitTextEditor();
            };
            current.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape || current != textEditor || !session.CanEditSelection) return;
                if (CommitTextEditor()) Surface.Focus();
                e.Handled = true;
            };
            current.Focus();
            if (existing != null) current.SelectAll();
        }

        private void UpdateTextEditorLayout()
        {
            if(textEditorCard==null||textEditor==null||arrangingTextEditor)return;
            arrangingTextEditor=true;
            try
            {
                var root=Content as FrameworkElement;double width=root?.ActualWidth>0?root.ActualWidth:Monitor.Bounds.Width/Monitor.ScaleX,height=root?.ActualHeight>0?root.ActualHeight:Monitor.Bounds.Height/Monitor.ScaleY;
                double left=Math.Clamp((Monitor.WorkArea.X-Monitor.Bounds.X)/Monitor.ScaleX,0,width),top=Math.Clamp((Monitor.WorkArea.Y-Monitor.Bounds.Y)/Monitor.ScaleY,0,height);
                double right=Math.Clamp((Monitor.WorkArea.X+(long)Monitor.WorkArea.Width-Monitor.Bounds.X)/Monitor.ScaleX,left,width),bottom=Math.Clamp((Monitor.WorkArea.Y+(long)Monitor.WorkArea.Height-Monitor.Bounds.Y)/Monitor.ScaleY,top,height);
                // Keep the overlay's bottom instructions visible whenever the viewport has room.
                if(height-64-top>=160)bottom=Math.Min(bottom,height-72);
                double availableWidth=Math.Max(1,right-left),availableHeight=Math.Max(1,bottom-top);textEditorCard.Width=Math.Min(340,Math.Max(1,availableWidth-16));textEditorCard.Height=Math.Min(228,Math.Max(1,availableHeight-16));
                double x=(textEditorAnchor.X-Monitor.Bounds.X)/Monitor.ScaleX+12,y=(textEditorAnchor.Y-Monitor.Bounds.Y)/Monitor.ScaleY+12;
                x=Math.Clamp(x,left+8,Math.Max(left+8,right-textEditorCard.Width-8));y=Math.Clamp(y,top+8,Math.Max(top+8,bottom-textEditorCard.Height-8));
                if(toolbar.Visibility==Visibility.Visible&&toolbar.DesiredSize.Width>0)
                {
                    var tools=new Rect(Canvas.GetLeft(toolbar),Canvas.GetTop(toolbar),toolbar.DesiredSize.Width,toolbar.DesiredSize.Height);
                    if(!double.IsNaN(tools.X)&&!double.IsNaN(tools.Y)&&tools.IntersectsWith(new Rect(x,y,textEditorCard.Width,textEditorCard.Height)))
                    {
                        double above=tools.Top-top-16,below=bottom-tools.Bottom-16;
                        if(Math.Max(above,below)>=128){textEditorCard.Height=Math.Min(textEditorCard.Height,Math.Max(above,below));y=below>=above?tools.Bottom+8:tools.Top-textEditorCard.Height-8;}
                    }
                }
                Canvas.SetLeft(textEditorCard,x);Canvas.SetTop(textEditorCard,y);textEditorCard.IsEnabled=!session.Busy&&!session.Done;
            }
            finally{arrangingTextEditor=false;}
        }

        private void CancelTextInput()
        {
            if (!session.CanEditSelection || textEditor == null) return;
            RemoveTextEditor();
            session.Message = "已取消本次文字输入，选区和已提交标注仍保留。";
            session.Refresh();
            Surface.Focus();
        }
        private void RemoveTextEditor()
        {
            var input = textEditor;
            var card = textEditorCard;
            textEditor = null;
            textEditorCard = null;
            if(card!=null)toolbarLayer.Children.Remove(card);else if(input!=null)toolbarLayer.Children.Remove(input);if(input!=null)input.Tag=null;
        }
        internal bool CommitTextEditor()
        {
            var editor=textEditor;if(editor==null)return true;if(session.Done){RemoveTextEditor();return true;}
            var context=((Point physical,Annotation? existing))editor.Tag;
            try{session.CommitText(context.physical,editor.Text,context.existing);}
            catch(Exception ex)when(ex is ArgumentException or InvalidOperationException)
            {
                session.Message = "文字未能提交，输入仍保留：" + ex.Message;
                textEditorCard?.ShowFailure(session.Message);
                session.Refresh();
                return false;
            }
            RemoveTextEditor();return true;
        }
    }
}
