using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using JieTuTie;

internal static partial class Program
{
    private static void TestSettingsValidation(App app)
    {
        var original=app.Settings;string path=app.ConfigPath,status=app.ConfigStatus;bool remembered=Field<bool>(app,"configLocationRemembered"),attention=app.ConfigNeedsAttention;
        try
        {
            var a=(KeyGesture)new KeyGestureConverter().ConvertFromInvariantString("Ctrl+Alt+A")!;var b=(KeyGesture)new KeyGestureConverter().ConvertFromInvariantString("Alt+Ctrl+A")!;
            Check(a.Modifiers==b.Modifiers&&a.Key==b.Key&&"Ctrl+Alt+A"!="Alt+Ctrl+A","Modifier order produces the same shortcut despite distinct raw strings (prior guard counterexample)");
            var duplicate=SettingsValidation.Check(new Settings{CaptureKey="Ctrl+Alt+A",PinKey="Alt+Ctrl+A"});
            Check(!duplicate.IsValid&&duplicate.Errors.ContainsKey("capture")&&duplicate.Errors.ContainsKey("pin"),"Equivalent shortcuts are rejected on both affected settings fields");
            string evidence=Path.Combine(AppContext.BaseDirectory,"evidence","equivalent-shortcuts.json");Directory.CreateDirectory(Path.GetDirectoryName(evidence)!);File.WriteAllText(evidence,JsonSerializer.Serialize(new{priorVersion="0.6.0-preview.18",scope="Counterexample to the prior raw-string duplicate guard, using actual WPF gesture parsing only. No prior Save button, real registration, settings file or startup changes.",inputs=new[]{"Ctrl+Alt+A","Alt+Ctrl+A"},rawComparisonSaysDifferent="Ctrl+Alt+A"!="Alt+Ctrl+A",parsedIdentityEqual=a.Modifiers==b.Modifiers&&KeyInterop.VirtualKeyFromKey(a.Key)==KeyInterop.VirtualKeyFromKey(b.Key),newValidatorRejected=!duplicate.IsValid,errors=duplicate.Errors},new JsonSerializerOptions{WriteIndented=true}));
            var lower=SettingsValidation.Check(new Settings{CaptureKey=" ctrl+alt+a ",PinKey="Ctrl+Alt+P"});
            Check(lower.IsValid&&lower.Value!.CaptureKey=="Ctrl+Alt+A","Shortcut casing, outer whitespace and modifier order normalize to a stable persisted form");
            var distinct=SettingsValidation.Check(new Settings{CaptureKey="Ctrl+Alt+A",PinKey="Ctrl+Shift+A",ToggleKey="Alt+Shift+A"});
            Check(distinct.IsValid,"Different modifier sets on the same primary key remain distinct shortcuts");
            foreach(string invalid in new[]{"","A","Ctrl+","Win+Q","Ctrl+LeftShift","not a gesture"})
            {
                var result=SettingsValidation.Check(new Settings{CaptureKey=invalid});Check(!result.IsValid&&result.Errors.ContainsKey("capture"),"Reject invalid shortcut without registration: "+(invalid.Length==0?"empty":invalid));
            }
            Check(SettingsValidation.Check(new Settings{CaptureKey="Shift+F9"}).IsValid,"Modified function keys remain supported");
            var nullable=SettingsValidation.Check(new Settings{Theme=null!,CaptureKey=null!});Check(!nullable.IsValid&&nullable.Errors.ContainsKey("theme")&&nullable.Errors.ContainsKey("capture"),"JSON null fields produce validation errors rather than null-reference failures");
            var all=SettingsValidation.Check(new Settings{CaptureKey="Alt+Ctrl+A",PinKey="Ctrl+Alt+A",ToggleKey="ctrl+alt+a"});Check(all.Errors.Count==3,"Three equivalent actions mark all three shortcut fields");
            var loaded=SettingsValidation.ParseJson("{\"Theme\":\"深色\",\"CaptureKey\":\"Alt+Ctrl+B\"}");Check(loaded.Theme=="深色"&&loaded.CaptureKey=="Ctrl+Alt+B"&&loaded.PinKey=="Ctrl+Alt+P","Configuration loading uses the same normalizer and preserves defaults for omitted properties");
            foreach(string json in new[]{"null","{\"Theme\":null}","{\"Theme\":\"unknown\"}","{\"PinKey\":\"Alt+Ctrl+A\"}"})
            {
                bool rejected=false;try{SettingsValidation.ParseJson(json);}catch(Exception ex)when(ex is JsonException or FormatException){rejected=true;}Check(rejected,"Invalid persisted settings are rejected before startup registration: "+json);
            }
            string root=Path.Combine(AppContext.BaseDirectory,"test-output","settings-draft-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);string target=Path.Combine(root,"settings.json");File.WriteAllText(target,"{\"Theme\":\"浅色\"}");
            bool failed=false;try{app.SaveSettings(target,false,new Settings{PinKey="Alt+Ctrl+A"});}catch(ArgumentException){failed=true;}
            Check(failed&&ReferenceEquals(app.Settings,original)&&app.ConfigPath==path&&File.ReadAllText(target)=="{\"Theme\":\"浅色\"}","Invalid draft is rejected before any settings write or active state change");
            failed=false;using(var file=new FileStream(target,FileMode.Open,FileAccess.Read,FileShare.None))try{app.SaveSettings(target,false,new Settings{Theme="深色",CaptureKey="Alt+Ctrl+B"});}catch(IOException){failed=true;}
            Check(failed&&ReferenceEquals(app.Settings,original)&&app.ConfigPath==path,"Draft write failure leaves the previous settings object and location active");
            app.SaveSettings(target,false,new Settings{Theme="深色",CaptureKey="Alt+Ctrl+B"});var saved=SettingsValidation.ParseJson(File.ReadAllText(target));
            Check(app.Settings.CaptureKey=="Ctrl+Alt+B"&&saved.CaptureKey==app.Settings.CaptureKey&&app.ConfigPath==target,"Successful draft save commits canonical settings only after atomic persistence");
        }
        finally{typeof(App).GetProperty("Settings")!.SetValue(app,original);typeof(App).GetProperty("ConfigPath")!.SetValue(app,path);SetConfigurationFeedback(app,status,attention);Set(app,"configLocationRemembered",remembered);}
        TestSettingsTransaction();TestSettingsForm(app);
    }
    private static void Transaction(bool wanted,Func<bool> read,Action<bool> write,Action save)
    {
        try{typeof(App).Assembly.GetType("JieTuTie.SettingsTransaction")!.GetMethod("Apply")!.Invoke(null,new object[]{wanted,read,write,save});}
        catch(TargetInvocationException ex)when(ex.InnerException!=null){System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();throw;}
    }
    private static void TestSettingsTransaction()
    {
        bool enabled=false;int saves=0;var writes=new List<bool>();
        Transaction(true,()=>enabled,value=>{enabled=value;writes.Add(value);},()=>{Check(enabled,"Startup choice applies before the settings commit callback");saves++;});
        Check(enabled&&saves==1&&writes.SequenceEqual(new[]{true}),"Successful settings transaction writes the requested startup choice once");
        enabled=false;saves=0;writes.Clear();bool failed=false;try{Transaction(true,()=>enabled,value=>{enabled=value;writes.Add(value);},()=>{saves++;throw new IOException("synthetic settings failure");});}catch(IOException){failed=true;}
        Check(failed&&!enabled&&saves==1&&writes.SequenceEqual(new[]{true,false}),"Failed settings commit restores the previous startup choice and preserves the original failure");
        writes.Clear();failed=false;try{Transaction(false,()=>false,writes.Add,()=>throw new IOException("synthetic failure"));}catch(IOException){failed=true;}
        Check(failed&&writes.Count==0,"Unchanged startup choice performs no startup writes, including after save failure");
        saves=0;failed=false;try{Transaction(true,()=>throw new UnauthorizedAccessException(),_=>throw new InvalidOperationException("must not write"),()=>saves++);}catch(UnauthorizedAccessException){failed=true;}
        Check(failed&&saves==0,"Startup read failure prevents settings persistence");
        failed=false;try{Transaction(true,()=>false,_=>throw new UnauthorizedAccessException(),()=>saves++);}catch(UnauthorizedAccessException){failed=true;}
        Check(failed&&saves==0,"Startup write failure prevents settings persistence");
        int attempts=0;Exception? failure=null;try{Transaction(true,()=>false,_=>{if(++attempts==2)throw new UnauthorizedAccessException("synthetic rollback failure");},()=>throw new IOException("synthetic save failure"));}catch(Exception ex){failure=ex;}
        Check(failure is InvalidOperationException{InnerException:AggregateException aggregate}&&aggregate.InnerExceptions.Count==2&&failure.Message.Contains("恢复开机启动"),"Startup rollback failure retains both causes and requests a concrete recovery check");
    }
    private static void TestSettingsForm(App app)
    {
        foreach(string mode in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{mode});var window=new SettingsWindow(false);int calls=0;
            var fields=Field<Dictionary<string,TextBox>>(window,"shortcutFields");var errors=Field<Dictionary<string,TextBlock>>(window,"fieldErrors");var save=Field<Button>(window,"save");
            Set(window,"ApplyChanges",(Action<Settings,string,bool,bool>)((_,_,_,_)=>calls++));
            try
            {
                ArrangeContent(window,460,460);fields["capture"].Text="Alt+Ctrl+A";fields["pin"].Text="Ctrl+Alt+A";save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));ArrangeContent(window,460,460);
                Check(calls==0&&errors["capture"].Visibility==Visibility.Visible&&errors["capture"].ActualHeight>0&&errors["pin"].Visibility==Visibility.Visible&&errors["pin"].ActualHeight>0&&AutomationProperties.GetItemStatus(fields["pin"]).Contains("输入有误"),mode+" duplicate form input lays out both error labels without invoking settings or startup services");
                var scroller=Field<ScrollViewer>(window,"bodyScroll");var errorPosition=errors["capture"].TranslatePoint(new Point(0,0),scroller);Check(errorPosition.Y>=0&&errorPosition.Y+errors["capture"].ActualHeight+8<=scroller.ActualHeight+1,mode+" compact save validation brings the first error into the body viewport with breathing room");
                var root=(FrameworkElement)window.Content;bool VisibleAction(Button button){var p=button.TranslatePoint(new Point(0,0),root);return p.Y>=0&&p.Y+button.ActualHeight<=root.ActualHeight+.1;}
                Check(VisibleAction(save)&&VisibleAction(Field<Button>(window,"cancel"))&&ConfiguredContrast(((SolidColorBrush)Field<TextBlock>(window,"status").Foreground).Color,((SolidColorBrush)Field<Border>(window,"feedback").Background).Color)>=4.5,mode+" compact validation feedback has readable configured contrast and visible footer actions");
                fields["pin"].Text="Ctrl+Alt+P";
                Check(errors.Values.All(t=>t.Visibility==Visibility.Collapsed)&&!AutomationProperties.GetItemStatus(fields["pin"]).Contains("输入有误"),mode+" correcting a shortcut clears stale validation state immediately");
                Set(window,"ApplyChanges",(Action<Settings,string,bool,bool>)((_,_,_,_)=>throw new IOException(new string('X',300)+" 自制只读目标")));save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));ArrangeContent(window,460,460);
                Check(Field<TextBlock>(window,"status").Text.Contains("设置未保存")&&fields["capture"].Text=="Alt+Ctrl+A"&&save.IsEnabled&&VisibleAction(save)&&VisibleAction(Field<Button>(window,"cancel")),mode+" long save failure retains the draft, retry and cancel within compact content");
                string target=Path.Combine(AppContext.BaseDirectory,"test-output","selected-settings.json");Set(window,"ChooseConfigPath",(Func<string?>)(()=>target));Invoke(window,"SelectLocation");Settings? captured=null;string? destination=null;bool remembered=false,startup=true;
                Set(window,"ApplyChanges",(Action<Settings,string,bool,bool>)((draft,path,remember,enabled)=>{captured=draft;destination=path;remembered=remember;startup=enabled;}));save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(captured?.CaptureKey=="Ctrl+Alt+A"&&destination==target&&remembered&&!startup,mode+" settings form submits a canonical detached draft and explicit storage/startup choices");
                Check(new WindowInteropHelper(window).Handle==IntPtr.Zero&&!window.IsVisible,mode+" settings form tests never show windows, open choosers or create a native owner");
            }
            finally{window.Close();}
        }
        typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});
    }
}
