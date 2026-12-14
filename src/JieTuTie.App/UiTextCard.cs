// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace JieTuTie;

internal sealed class UiTextCard : Border
{
    internal TextBox Input { get; }
    private readonly TextBlock footer = Ui.Text("Enter 换行 · Esc 提交", 12, true);
    private bool failed;

    internal UiTextCard(string text, bool inline, Action<UiTextCard, bool> respond)
    {
        string scope = inline ? "选区" : "";
        var title = Ui.Text("编辑文字", 13);
        title.FontWeight = FontWeights.SemiBold;
        title.VerticalAlignment = VerticalAlignment.Center;
        title.Margin = footer.Margin = new Thickness(0);
        var header = new DockPanel();
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        void Add(string label, string name, string help, bool submit)
        {
            var action = Ui.Button(label, () => respond(this, submit), help, submit);
            Ui.Describe(action, name, help);
            action.Padding = new Thickness(8, 2, 8, 2);
            action.Margin = new Thickness(8, 0, 0, 0);
            action.MinHeight = 24;
            action.FontSize = 12;
            actions.Children.Add(action);
        }
        Add("取消", $"取消本次{scope}文字输入", "放弃这次输入，保留已提交的标注。", false);
        Add("完成", $"完成{scope}文字输入", "提交文字，保留原图上的位置和字号。", true);
        DockPanel.SetDock(actions, Dock.Right);
        header.Children.Add(actions);
        header.Children.Add(title);
        Input = Ui.Describe(new TextBox
        {
            Text = text, MaxLength = 100000, FontSize = 16, MinHeight = inline ? 32 : 0,
            AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(6, 3, 6, 3), Margin = new Thickness(0, 4, 0, 4),
            Foreground = Brushes.Black, Background = Brushes.White
        }, scope + "标注文字", "Enter 换行，Esc 或完成按钮提交。自动折行不改变原图上的文字、位置或字号。");

        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        Child = new DockPanel { Children = { header, footer, Input } };
        Padding = new Thickness(8);
        CornerRadius = new CornerRadius(10);
        BorderThickness = new Thickness(1.5);
        Panel.SetZIndex(this, 10);
        if (Application.Current?.Resources["Card"] is Brush)
        {
            Input.SetResourceReference(Control.ForegroundProperty, "Text");
            Input.SetResourceReference(Control.BackgroundProperty, "Card");
            SetResourceReference(BackgroundProperty, "Card");
            SetResourceReference(BorderBrushProperty, "Accent");
        }
        else { Background = Brushes.White; BorderBrush = Brushes.RoyalBlue; }
    }

    internal void ShowHint(bool visible) =>
        footer.Visibility = visible || failed ? Visibility.Visible : Visibility.Collapsed;

    internal void ShowFailure(string message)
    {
        failed = true;
        footer.Text = "提交未完成，输入已保留。";
        footer.ToolTip = message;
        footer.Visibility = Visibility.Visible;
        if (Application.Current?.Resources["Error"] is Brush) footer.SetResourceReference(TextBlock.ForegroundProperty, "Error");
        else footer.Foreground = Brushes.Maroon;
        AutomationProperties.SetItemStatus(Input, message);
    }
}
