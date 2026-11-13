using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;

namespace JieTuTie;

internal static partial class Ui
{
    private static void ApplyScrollBars(ResourceDictionary resources)
    {
        // The stock ScrollViewer template takes these dimensions from application resources.
        // This changes only our WPF controls, never the Windows system preference.
        resources[SystemParameters.VerticalScrollBarWidthKey]=12.0;
        resources[SystemParameters.HorizontalScrollBarHeightKey]=12.0;
        var viewer=new Style(typeof(ScrollViewer));viewer.Resources[SystemColors.ControlBrushKey]=resources["ScrollTrack"];resources[typeof(ScrollViewer)]=viewer;
        var pageButton=(ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate>");
        var page=new Style(typeof(RepeatButton));page.Setters.Add(new Setter(Control.TemplateProperty,pageButton));page.Setters.Add(new Setter(UIElement.FocusableProperty,false));resources["ScrollPageButton"]=page;
        const string vertical="""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ScrollBar">
              <Border Background="{DynamicResource ScrollTrack}">
                <Track x:Name="PART_Track" Orientation="Vertical" IsDirectionReversed="True" Minimum="{TemplateBinding Minimum}" Maximum="{TemplateBinding Maximum}" ViewportSize="{TemplateBinding ViewportSize}" Value="{Binding Value,RelativeSource={RelativeSource TemplatedParent},Mode=TwoWay}">
                  <Track.DecreaseRepeatButton><RepeatButton Command="{x:Static ScrollBar.PageUpCommand}" Style="{DynamicResource ScrollPageButton}"/></Track.DecreaseRepeatButton>
                  <Track.Thumb><Thumb MinHeight="20"><Thumb.Template><ControlTemplate TargetType="Thumb"><Border x:Name="Grip" Background="{DynamicResource ScrollThumb}" CornerRadius="3" Margin="3,0"/><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Grip" Property="Background" Value="{DynamicResource ScrollThumbHover}"/></Trigger><Trigger Property="IsDragging" Value="True"><Setter TargetName="Grip" Property="Background" Value="{DynamicResource ScrollThumbHover}"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
                  <Track.IncreaseRepeatButton><RepeatButton Command="{x:Static ScrollBar.PageDownCommand}" Style="{DynamicResource ScrollPageButton}"/></Track.IncreaseRepeatButton>
                </Track>
              </Border>
            </ControlTemplate>
            """;
        const string horizontal="""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ScrollBar">
              <Border Background="{DynamicResource ScrollTrack}">
                <Track x:Name="PART_Track" Orientation="Horizontal" IsDirectionReversed="False" Minimum="{TemplateBinding Minimum}" Maximum="{TemplateBinding Maximum}" ViewportSize="{TemplateBinding ViewportSize}" Value="{Binding Value,RelativeSource={RelativeSource TemplatedParent},Mode=TwoWay}">
                  <Track.DecreaseRepeatButton><RepeatButton Command="{x:Static ScrollBar.PageLeftCommand}" Style="{DynamicResource ScrollPageButton}"/></Track.DecreaseRepeatButton>
                  <Track.Thumb><Thumb MinWidth="20"><Thumb.Template><ControlTemplate TargetType="Thumb"><Border x:Name="Grip" Background="{DynamicResource ScrollThumb}" CornerRadius="3" Margin="0,3"/><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Grip" Property="Background" Value="{DynamicResource ScrollThumbHover}"/></Trigger><Trigger Property="IsDragging" Value="True"><Setter TargetName="Grip" Property="Background" Value="{DynamicResource ScrollThumbHover}"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
                  <Track.IncreaseRepeatButton><RepeatButton Command="{x:Static ScrollBar.PageRightCommand}" Style="{DynamicResource ScrollPageButton}"/></Track.IncreaseRepeatButton>
                </Track>
              </Border>
            </ControlTemplate>
            """;
        var style=new Style(typeof(ScrollBar));style.Setters.Add(new Setter(FrameworkElement.WidthProperty,12.0));style.Setters.Add(new Setter(UIElement.FocusableProperty,false));style.Setters.Add(new Setter(Control.TemplateProperty,XamlReader.Parse(vertical)));
        var orientation=new Trigger{Property=ScrollBar.OrientationProperty,Value=Orientation.Horizontal};orientation.Setters.Add(new Setter(FrameworkElement.WidthProperty,double.NaN));orientation.Setters.Add(new Setter(FrameworkElement.HeightProperty,12.0));orientation.Setters.Add(new Setter(Control.TemplateProperty,XamlReader.Parse(horizontal)));style.Triggers.Add(orientation);
        var disabled=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};disabled.Setters.Add(new Setter(UIElement.OpacityProperty,.45));style.Triggers.Add(disabled);resources[typeof(ScrollBar)]=style;
    }
}
