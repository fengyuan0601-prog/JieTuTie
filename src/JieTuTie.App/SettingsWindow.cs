using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using JieTuTie.Platform;
using JieTuTie.Core;

namespace JieTuTie;

public sealed class SettingsWindow:Window
{
    private readonly ComboBox theme;
    private readonly Dictionary<string,TextBox> shortcutFields=new();
    private readonly Dictionary<string,TextBlock> fieldErrors=new();
    private readonly CheckBox startupChoice,rememberLocation;
    private readonly TextBlock locationText,status;
    private readonly Border feedback;
    private readonly Button save,cancel;
    private readonly ScrollViewer bodyScroll;
    private string selectedPath;
    private bool locationChosen,validationAttempted,saving;
    private Func<string?> ChooseConfigPath;
    private Action<Settings,string,bool,bool> ApplyChanges=CommitChanges;
    public event Action? Saved;

    public SettingsWindow(bool? initialStartupState=null)
    {
        ChooseConfigPath=ChooseLocation;
        Ui.StyleWindow(this);Title="截图钉 · 设置";Width=560;Height=780;MinWidth=460;MinHeight=500;ResizeMode=ResizeMode.CanResize;
        selectedPath=App.Instance.ConfigPath;
        var body=new StackPanel{Margin=new Thickness(24,0,24,16)};
        var header=new StackPanel{Margin=new Thickness(24,22,24,0)};var heading=Ui.Text("按你的习惯使用",23);heading.FontWeight=FontWeights.SemiBold;header.Children.Add(heading);header.Children.Add(Ui.Text("调整外观、快捷键和本机保存位置。",13,true));
        var appearance=new StackPanel();appearance.Children.Add(SectionTitle("外观"));appearance.Children.Add(Ui.Text("深浅主题，保持舒适阅读。",12,true));
        theme=Ui.Describe(new ComboBox{ItemsSource=new[]{"跟随系统","浅色","深色"},SelectedItem=App.Instance.Settings.Theme,Margin=new Thickness(0,6,0,0)},"外观主题");KeyboardNavigation.SetTabIndex(theme,0);appearance.Children.Add(theme);AddError(appearance,"theme");body.Children.Add(SectionCard(appearance));
        var shortcuts=new StackPanel();shortcuts.Children.Add(SectionTitle("全局快捷键"));shortcuts.Children.Add(Ui.Text("使用 Ctrl、Alt 或 Shift 组合，三个动作各不相同。",12,true));
        AddShortcut(shortcuts,"capture","截图快捷键",App.Instance.Settings.CaptureKey);
        AddShortcut(shortcuts,"pin","贴出图片快捷键",App.Instance.Settings.PinKey);
        AddShortcut(shortcuts,"toggle","隐藏 / 显示贴图快捷键",App.Instance.Settings.ToggleKey);
        body.Children.Add(SectionCard(shortcuts));
        var storage=new StackPanel();storage.Children.Add(SectionTitle("启动与存储"));
        startupChoice=new CheckBox{Content="登录 Windows 时启动截图钉",IsChecked=initialStartupState??CreateStartup().IsEnabled,Margin=new Thickness(0,10,0,14)};KeyboardNavigation.SetTabIndex(startupChoice,4);storage.Children.Add(startupChoice);
        storage.Children.Add(Ui.Text("设置保存位置",13));locationText=Ui.Text(selectedPath,12,true);storage.Children.Add(new ScrollViewer{Content=locationText,MaxHeight=70,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        var choose=Ui.Button("选择设置文件位置…",SelectLocation);KeyboardNavigation.SetTabIndex(choose,5);choose.HorizontalAlignment=HorizontalAlignment.Left;choose.Margin=new Thickness(0,8,0,4);storage.Children.Add(choose);
        rememberLocation=new CheckBox{Content="记住新位置（需程序目录可写）",IsChecked=true,IsEnabled=false,Margin=new Thickness(0,6,0,6)};KeyboardNavigation.SetTabIndex(rememberLocation,6);storage.Children.Add(rememberLocation);
        storage.Children.Add(Ui.Text("保存时才写入设置。未记住的新位置仅本次使用；图片仍只保留在本次会话。",12,true));body.Children.Add(SectionCard(storage));
        status=Ui.Text("保存后应用外观和快捷键。",12,true);status.Margin=new Thickness(0);
        feedback=new Border{Child=new ScrollViewer{Content=status,MaxHeight=62,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},Padding=new Thickness(10),CornerRadius=new CornerRadius(7),BorderThickness=new Thickness(1),Margin=new Thickness(0,0,0,10)};
        SetFeedback(status.Text,false);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};cancel=Ui.Button("取消",Close);cancel.MinWidth=90;cancel.IsCancel=true;KeyboardNavigation.SetTabIndex(cancel,7);save=Ui.Button("保存设置",Save,primary:true);save.MinWidth=132;save.IsDefault=true;KeyboardNavigation.SetTabIndex(save,8);actions.Children.Add(cancel);actions.Children.Add(save);
        var footerContent=new StackPanel{Margin=new Thickness(21,14,21,16)};footerContent.Children.Add(feedback);footerContent.Children.Add(actions);
        var footer=new Border{Child=footerContent,BorderThickness=new Thickness(0,1,0,0)};footer.SetResourceReference(Border.BackgroundProperty,"Card");footer.SetResourceReference(Border.BorderBrushProperty,"Line");
        var root=new DockPanel();KeyboardNavigation.SetTabNavigation(root,KeyboardNavigationMode.Cycle);DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);bodyScroll=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};root.Children.Add(bodyScroll);Content=root;
        theme.SelectionChanged+=(_,_)=>Recheck();
    }
    private static TextBlock SectionTitle(string text){var title=Ui.Text(text,15);title.FontWeight=FontWeights.SemiBold;return title;}
    private static Border SectionCard(UIElement child){var card=Ui.Card(child);card.Padding=new Thickness(16,12,16,14);return card;}
    private void AddError(Panel panel,string id)
    {
        var error=Ui.Text("",12);error.Visibility=Visibility.Collapsed;error.SetResourceReference(TextBlock.ForegroundProperty,"Error");fieldErrors[id]=error;panel.Children.Add(error);
    }
    private void AddShortcut(Panel parent,string id,string label,string value)
    {
        var row=new Grid{Margin=new Thickness(0,10,0,0)};row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.2,GridUnitType.Star),MinWidth=120});
        var name=Ui.Text(label,13);name.VerticalAlignment=VerticalAlignment.Center;name.Margin=new Thickness(0,0,12,0);row.Children.Add(name);
        var input=Ui.Describe(new TextBox{Text=value,MaxLength=SettingsValidation.MaxGestureLength,VerticalContentAlignment=VerticalAlignment.Center},label,"输入如 Ctrl+Alt+A 的组合键，最多 128 个字符。");KeyboardNavigation.SetTabIndex(input,shortcutFields.Count+1);Grid.SetColumn(input,1);row.Children.Add(input);shortcutFields[id]=input;parent.Children.Add(row);AddError(parent,id);
        input.TextChanged+=(_,_)=>Recheck();
    }
    private Settings Draft()=>new(){Theme=theme.SelectedItem as string??"",CaptureKey=shortcutFields["capture"].Text,PinKey=shortcutFields["pin"].Text,ToggleKey=shortcutFields["toggle"].Text};
    private SettingsCheck ValidateDraft()
    {
        var result=SettingsValidation.Check(Draft());
        foreach(var pair in fieldErrors)
        {
            result.Errors.TryGetValue(pair.Key,out var message);pair.Value.Text=message??"";pair.Value.Visibility=message==null?Visibility.Collapsed:Visibility.Visible;
            var control=pair.Key=="theme"?(Control)theme:shortcutFields[pair.Key];
            if(message==null)control.ClearValue(Control.BorderBrushProperty);else control.SetResourceReference(Control.BorderBrushProperty,"Error");
            AutomationProperties.SetItemStatus(control,message==null?"":"输入有误："+message);
            AutomationProperties.SetHelpText(control,(pair.Key=="theme"?"选择跟随系统、浅色或深色。":"输入如 Ctrl+Alt+A 的组合键。")+(message==null?"":" "+message));
        }
        return result;
    }
    private void Recheck()
    {
        if(!validationAttempted||saving)return;var result=ValidateDraft();SetFeedback(result.IsValid?"格式已检查，点击保存设置应用更改。":"请先修正标出的设置，尚未保存。",!result.IsValid);
    }
    private void SetFeedback(string text,bool error)
    {
        status.Text=text;status.SetResourceReference(TextBlock.ForegroundProperty,error?"Error":"Muted");feedback.SetResourceReference(Border.BackgroundProperty,error?"ErrorFill":"Page");feedback.SetResourceReference(Border.BorderBrushProperty,error?"Error":"Line");
    }
    private void SelectLocation()
    {
        try{string? path=ChooseConfigPath();if(path==null)return;path=SettingsStorage.ValidateConfigPath(path,AppContext.BaseDirectory);selectedPath=path;locationChosen=true;locationText.Text=path;rememberLocation.IsEnabled=true;SetFeedback("位置已选择，点击保存设置后写入。",false);}
        catch(Exception ex){SetFeedback("无法选择位置："+ex.Message,true);}
    }
    private void Save()
    {
        if(saving)return;validationAttempted=true;var result=ValidateDraft();if(!result.IsValid){SetFeedback("请先修正标出的设置，尚未保存。",true);bodyScroll.UpdateLayout();foreach(var error in result.Errors){var label=fieldErrors[error.Key];label.BringIntoView(new Rect(0,0,label.ActualWidth,label.ActualHeight+12));if(IsLoaded)(error.Key=="theme"?(Control)theme:shortcutFields[error.Key]).Focus();break;}return;}
        saving=true;save.IsEnabled=false;cancel.IsEnabled=false;
        try
        {
            ApplyChanges(result.Value!,selectedPath,locationChosen&&rememberLocation.IsChecked==true,startupChoice.IsChecked==true);
        }
        catch(Exception ex){SetFeedback("设置未保存："+ex.Message,true);return;}
        finally{saving=false;save.IsEnabled=true;cancel.IsEnabled=true;}
        try{Ui.ApplyTheme(result.Value!.Theme);}catch(Exception){SetFeedback("设置已保存，外观刷新未完成。重新打开截图钉后生效。",true);return;}
        Close();Saved?.Invoke();
    }
    private string? ChooseLocation()
    {
        var dialog=new Microsoft.Win32.SaveFileDialog{Title="选择设置保存位置",Filter="JSON 设置|*.json",DefaultExt=".json",FileName="settings.json",OverwritePrompt=true};return PinWindow.LoweredWhile(()=>dialog.ShowDialog(this))==true?dialog.FileName:null;
    }
    private static StartupRegistration CreateStartup()=>new(Environment.ProcessPath??throw new InvalidOperationException("无法获取程序路径。"));
    private static void CommitChanges(Settings draft,string path,bool remember,bool startup)
    {
        var registration=CreateStartup();SettingsTransaction.Apply(startup,()=>registration.IsEnabled,registration.SetEnabled,()=>App.Instance.SaveSettings(path,remember,draft));
    }
}
