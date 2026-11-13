// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using JieTuTie.Core;

namespace JieTuTie.Platform;

public static partial class CaptureOverlay
{
    private sealed partial class OverlayWindow
    {
        private Border? textEditorCard;
        private TextBlock? textEditorError,textEditorHint;
        private Point textEditorAnchor;
        private bool arrangingTextEditor;

        private void ShowTextEditor(Point physical,Annotation? existing=null)
        {
            if(session.Done||session.Busy||!CommitTextEditor()||!session.CommitTextEditors())return;
            if(existing==null&&session.Document?.Annotations.Count>=CaptureDocument.MaxAnnotations){session.Message="已达到 1,000 个标注上限；请先删除部分标注。";session.Refresh();return;}
            textEditorAnchor=physical;
            textEditor=new TextBox{Text=existing?.Text??"",Tag=(physical,existing),MaxLength=100000,AcceptsReturn=true,MinHeight=32,FontSize=16,TextWrapping=TextWrapping.Wrap,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(6,3,6,3),Margin=new Thickness(0,4,0,4),Foreground=Brushes.Black,Background=Brushes.White};
            AutomationProperties.SetName(textEditor,"选区标注文字");AutomationProperties.SetHelpText(textEditor,"输入文字；Enter 换行，Esc 或完成按钮提交。自动折行不改变源图文字、位置或字号。");
            var body=new Grid();body.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});body.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});body.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            var header=new DockPanel();var actions=new StackPanel{Orientation=Orientation.Horizontal};var cancel=Ui.Describe(Ui.Button("取消",CancelTextInput,"取消本次文字输入，保留选区和已提交标注。"),"取消本次选区文字输入");var done=Ui.Describe(Ui.Button("完成",()=>{if(!session.Done&&!session.Busy&&CommitTextEditor())Surface.Focus();},"提交文字，保留源图上的位置和字号",true),"完成选区文字输入");foreach(var button in new[]{cancel,done}){button.MinHeight=24;button.FontSize=12;button.Padding=new Thickness(8,2,8,2);button.Margin=new Thickness(8,0,0,0);actions.Children.Add(button);}DockPanel.SetDock(actions,Dock.Right);header.Children.Add(actions);var title=Ui.Text("编辑文字",13);title.FontWeight=FontWeights.SemiBold;title.Margin=new Thickness(0);title.VerticalAlignment=VerticalAlignment.Center;header.Children.Add(title);body.Children.Add(header);
            Grid.SetRow(textEditor,1);body.Children.Add(textEditor);textEditorHint=Ui.Text("Enter 换行 · Esc 提交",12,true);textEditorHint.Margin=new Thickness(0);Grid.SetRow(textEditorHint,2);body.Children.Add(textEditorHint);
            textEditorError=Ui.Text("提交未完成，输入已保留。",12);textEditorError.Margin=new Thickness(0);textEditorError.Foreground=Brushes.Maroon;textEditorError.Visibility=Visibility.Collapsed;Grid.SetRow(textEditorError,2);body.Children.Add(textEditorError);
            textEditorCard=new Border{Child=body,Padding=new Thickness(8),CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1.5),Background=Brushes.White,BorderBrush=new SolidColorBrush(Color.FromRgb(72,91,193))};
            if(Application.Current?.Resources["Card"] is Brush)
            {
                textEditor.SetResourceReference(Control.ForegroundProperty,"Text");textEditor.SetResourceReference(Control.BackgroundProperty,"Card");textEditorError.SetResourceReference(TextBlock.ForegroundProperty,"Error");textEditorCard.SetResourceReference(Border.BackgroundProperty,"Card");textEditorCard.SetResourceReference(Border.BorderBrushProperty,"Accent");
            }
            Panel.SetZIndex(textEditorCard,10);toolbarLayer.Children.Add(textEditorCard);UpdateTextEditorLayout();var current=textEditor;
            current.LostKeyboardFocus+=(_,e)=>{if(!ReferenceEquals(textEditor,current))return;if(textEditorCard!=null&&e.NewFocus is Visual next&&textEditorCard.IsAncestorOf(next))return;CommitTextEditor();};
            current.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){if(CommitTextEditor())Surface.Focus();e.Handled=true;}};
            current.Focus();if(existing!=null)current.SelectAll();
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
            if(session.Done||session.Busy||textEditor==null)return;RemoveTextEditor();session.Message="已取消本次文字输入，选区和已提交标注仍保留。";session.Refresh();Surface.Focus();
        }
        private void RemoveTextEditor()
        {
            var input=textEditor;var card=textEditorCard;textEditor=null;textEditorCard=null;textEditorError=null;textEditorHint=null;
            if(card!=null)toolbarLayer.Children.Remove(card);else if(input!=null)toolbarLayer.Children.Remove(input);if(input!=null)input.Tag=null;
        }
        internal bool CommitTextEditor()
        {
            var editor=textEditor;if(editor==null)return true;if(session.Done){RemoveTextEditor();return true;}
            var context=((Point physical,Annotation? existing))editor.Tag;
            try{session.CommitText(context.physical,editor.Text,context.existing);}
            catch(Exception ex)when(ex is ArgumentException or InvalidOperationException)
            {
                session.Message="文字未能提交，输入仍保留："+ex.Message;if(textEditorError!=null){textEditorError.ToolTip=session.Message;textEditorError.Visibility=Visibility.Visible;}if(textEditorHint!=null)textEditorHint.Visibility=Visibility.Collapsed;AutomationProperties.SetItemStatus(editor,session.Message);session.Refresh();return false;
            }
            RemoveTextEditor();return true;
        }
    }
}
