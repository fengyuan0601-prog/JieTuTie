using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace JieTuTie;

internal static partial class Ui
{
    private static void ApplyCheckBoxes(ResourceDictionary resources)
    {
        resources["CheckGlyph"]=Brush(Dark?"#101A2C":"#FFFFFF");
        const string template="""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="CheckBox">
              <Border x:Name="Focus" BorderBrush="Transparent" BorderThickness="2" CornerRadius="6" Padding="2">
                <Grid Background="Transparent">
                  <Grid.ColumnDefinitions><ColumnDefinition Width="Auto"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
                  <Border x:Name="Square" Width="18" Height="18" CornerRadius="4" BorderThickness="1.2" BorderBrush="{DynamicResource SwatchOutline}" Background="{DynamicResource Card}" VerticalAlignment="Center">
                    <Grid>
                      <Path x:Name="Check" Data="M 1 5 L 4 8 L 10 1" Width="11" Height="10" Stretch="Uniform" Stroke="{DynamicResource CheckGlyph}" StrokeThickness="1.7" StrokeStartLineCap="Round" StrokeEndLineCap="Round" StrokeLineJoin="Round" Visibility="Collapsed" VerticalAlignment="Center" HorizontalAlignment="Center"/>
                      <Border x:Name="Dash" Width="9" Height="2" CornerRadius="1" Background="{DynamicResource CheckGlyph}" Visibility="Collapsed" VerticalAlignment="Center" HorizontalAlignment="Center"/>
                    </Grid>
                  </Border>
                  <ContentPresenter Grid.Column="1" Content="{TemplateBinding Content}" ContentTemplate="{TemplateBinding ContentTemplate}" RecognizesAccessKey="True" Margin="9,0,4,0" VerticalAlignment="Center"/>
                </Grid>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Square" Property="BorderBrush" Value="{DynamicResource ButtonFocus}"/><Setter TargetName="Square" Property="Background" Value="{DynamicResource ButtonHover}"/></Trigger>
                <Trigger Property="IsChecked" Value="True"><Setter TargetName="Square" Property="Background" Value="{DynamicResource Accent}"/><Setter TargetName="Square" Property="BorderBrush" Value="{DynamicResource Accent}"/><Setter TargetName="Check" Property="Visibility" Value="Visible"/></Trigger>
                <Trigger Property="IsChecked" Value="{x:Null}"><Setter TargetName="Square" Property="Background" Value="{DynamicResource Accent}"/><Setter TargetName="Square" Property="BorderBrush" Value="{DynamicResource Accent}"/><Setter TargetName="Dash" Property="Visibility" Value="Visible"/></Trigger>
                <Trigger Property="IsPressed" Value="True"><Setter TargetName="Square" Property="BorderBrush" Value="{DynamicResource ButtonFocus}"/><Setter TargetName="Square" Property="BorderThickness" Value="2"/></Trigger>
                <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Focus" Property="BorderBrush" Value="{DynamicResource ButtonFocus}"/></Trigger>
                <Trigger Property="IsEnabled" Value="False"><Setter Property="Foreground" Value="{DynamicResource Muted}"/><Setter TargetName="Square" Property="Background" Value="{DynamicResource SelectedFill}"/><Setter TargetName="Square" Property="BorderBrush" Value="{DynamicResource Line}"/><Setter TargetName="Check" Property="Stroke" Value="{DynamicResource Muted}"/><Setter TargetName="Dash" Property="Background" Value="{DynamicResource Muted}"/></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
            """;
        var style=new Style(typeof(CheckBox));style.Setters.Add(new Setter(Control.ForegroundProperty,new DynamicResourceExtension("Text")));style.Setters.Add(new Setter(FrameworkElement.MinHeightProperty,28.0));style.Setters.Add(new Setter(Control.TemplateProperty,XamlReader.Parse(template)));resources[typeof(CheckBox)]=style;
    }
}
