using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using JieTuTie.Core;
using JieTuTie.Imaging;
using JieTuTie.Ocr;
using JieTuTie.Platform;
using Forms = System.Windows.Forms;
using Microsoft.Win32;

namespace JieTuTie;

public sealed class Settings
{
    public string Theme {get;set;}="跟随系统";
    public string CaptureKey {get;set;}="Ctrl+Alt+A";
    public string PinKey {get;set;}="Ctrl+Alt+P";
    public string ToggleKey {get;set;}="Ctrl+Alt+H";
}

public sealed class App : Application
{
    public static string DisplayVersion=>(typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion??"未知版本").Split('+')[0];
    public static App Instance => (App)Current;
    public Settings Settings {get;private set;}=new();
    public string ConfigPath {get;private set;}="";
    public string ConfigStatus {get;private set;}="";
    public bool ConfigNeedsAttention {get;private set;}
    private string? configLocationWarning;
    private bool configLocationRemembered=true;
    public OcrService Ocr {get;private set;}=null!;
    public List<CaptureDocument> History {get;}=new();
    public List<PinWindow> Pins {get;}=new();
    private readonly List<EditorWindow> editors=new();
    private Forms.NotifyIcon? tray;
    private HotkeyService? hotkeys;
    private HomeWindow? home;
    private CaptureShelfWindow? captureShelf;
    private bool capturing;
    private bool quitting;
    private Mutex? mutex;
    private EventWaitHandle? activation;
    private RegisteredWaitHandle? activationWait;
    public string HotkeyStatus {get;private set;}="";
    public event Action? HistoryChanged;

    [STAThread] public static void Main(string[] args)
    {
        var app=new App{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        app.DispatcherUnhandledException+=(_,e)=>{Ui.Error(e.Exception);e.Handled=true;};
        app.Startup+=(_,_)=>app.Start(args); app.Exit+=(_,_)=>app.Cleanup(); app.Run();
    }
    private void Start(string[] args)
    {
        try
        {
            bool portable=File.Exists(Path.Combine(AppContext.BaseDirectory,"portable.mode"));
            string instance=portable?Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(AppContext.BaseDirectory.ToUpperInvariant())))[..16]:Environment.UserName;
            mutex=new Mutex(true,@"Local\JieTuTie-"+instance,out bool created);
            activation=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\JieTuTie-Activate-"+instance);
            if(!created){activation.Set();Shutdown();return;}
            activationWait=ThreadPool.RegisterWaitForSingleObject(activation,(_,_)=>Dispatcher.BeginInvoke(ShowHome),null,Timeout.Infinite,false);
            string defaultConfig=Path.Combine(portable?Path.Combine(AppContext.BaseDirectory,"data"):Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"JieTuTie"),"settings.json");
            var location=SettingsStorage.ResolveLocation(AppContext.BaseDirectory,defaultConfig);
            ConfigPath=location.Path;configLocationWarning=location.Warning;ConfigStatus=location.Warning??"";
            var loadedSettings=SettingsValidation.LoadFile(ConfigPath);Settings=loadedSettings.Value;
            if(loadedSettings.Warning!=null)ConfigStatus=loadedSettings.Warning;
            ConfigNeedsAttention=location.Warning!=null||loadedSettings.Warning!=null;
            Ui.ApplyTheme(Settings.Theme); SystemEvents.UserPreferenceChanged+=SystemPreferenceChanged; Ocr=new OcrService(); hotkeys=new HotkeyService(); RegisterHotkeys();
            tray=new Forms.NotifyIcon{Icon=new System.Drawing.Icon(Path.Combine(AppContext.BaseDirectory,"jietutie.ico")),Text="截图钉 · 截图、标注，随手贴。",Visible=true};
            var menu=new Forms.ContextMenuStrip();
            menu.Items.Add("区域 / 窗口截图",null,(_,_)=>Dispatcher.InvokeAsync(()=>Capture("region")));
            menu.Items.Add("当前显示器截图",null,(_,_)=>Dispatcher.InvokeAsync(()=>Capture("monitor")));
            menu.Items.Add("全桌面截图",null,(_,_)=>Dispatcher.InvokeAsync(()=>Capture("desktop")));
            menu.Items.Add("纵向长截图",null,(_,_)=>Dispatcher.InvokeAsync(()=>Capture("scroll")));
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("贴出剪贴板图片",null,(_,_)=>Dispatcher.Invoke(PinClipboard));
            menu.Items.Add("隐藏 / 显示全部贴图",null,(_,_)=>Dispatcher.Invoke(TogglePins));
            menu.Items.Add("找回屏幕外贴图",null,(_,_)=>Dispatcher.Invoke(()=>{foreach(var p in Pins)p.EnsureVisible();}));
            menu.Items.Add("截图挂架",null,(_,_)=>Dispatcher.Invoke(ToggleCaptureShelf));
            menu.Items.Add("打开截图钉",null,(_,_)=>Dispatcher.Invoke(ShowHome));
            menu.Items.Add("退出截图钉",null,(_,_)=>Dispatcher.Invoke(Quit)); tray.ContextMenuStrip=menu;tray.DoubleClick+=(_,_)=>Dispatcher.Invoke(ShowHome);
            ShowHome();
            if(args.Length>0 && File.Exists(args[0]))Import(args[0]);
        }catch(Exception ex){Ui.Error(ex);Shutdown(1);}
    }
    public void RegisterHotkeys()
    {
        if(hotkeys==null)return;
        var errors=new List<string>(); int id=0;
        // Release the whole old set before registering the new one, allowing keys to be swapped.
        for(int oldId=1;oldId<=3;oldId++)hotkeys.Unregister(oldId);
        foreach(var item in new[]{(Settings.CaptureKey,(Action)(()=>Capture("region"))),(Settings.PinKey,(Action)PinClipboard),(Settings.ToggleKey,(Action)TogglePins)})
        {
            id++;
            try {var gesture=SettingsValidation.ParseGesture(item.Item1); uint mods=0;if(gesture.Modifiers.HasFlag(ModifierKeys.Control))mods|=2;if(gesture.Modifiers.HasFlag(ModifierKeys.Alt))mods|=1;if(gesture.Modifiers.HasFlag(ModifierKeys.Shift))mods|=4;if(!hotkeys.Register(id,mods,gesture.Key,item.Item2))errors.Add(item.Item1);}
            catch{errors.Add(item.Item1);}
        }
        HotkeyStatus=errors.Count==0?"快捷键已就绪":"快捷键不可用："+string.Join("、",errors)+"。请在设置中修改；托盘仍可使用。";
    }
    public void SaveSettings(string? newPath=null,bool rememberLocation=false,Settings? draft=null)
    {
        var validated=SettingsValidation.Require(draft??Settings);
        var saved=SettingsStorage.Save(validated,newPath??ConfigPath,AppContext.BaseDirectory,rememberLocation);
        Settings=validated;
        if(!saved.Path.Equals(ConfigPath,StringComparison.OrdinalIgnoreCase))configLocationRemembered=saved.Remembered;
        else if(saved.Remembered)configLocationRemembered=true;
        if(saved.Remembered)configLocationWarning=null;
        else if(saved.Warning!=null)configLocationWarning=saved.Warning;
        ConfigPath=saved.Path;
        ConfigStatus=configLocationWarning??(configLocationRemembered?"设置已保存在当前配置位置。":"设置已保存；本次进程使用所选位置，重启后仍使用原位置。");
        ConfigNeedsAttention=configLocationWarning!=null;
        RegisterHotkeys();
    }
    private bool CaptureOwnsDesktop => capturing || Windows.OfType<ScrollWindow>().Any();
    public void ShowHome(){if(CaptureOwnsDesktop)return;if(home==null){home=new HomeWindow();home.Closed+=(_,_)=>home=null;}home.Show();home.WindowState=WindowState.Normal;home.Activate();}
    internal void ToggleCaptureShelf()
    {
        if (CaptureOwnsDesktop) return;
        if (captureShelf != null)
        {
            captureShelf.Close();
            return;
        }
        var shelf = new CaptureShelfWindow(this);
        captureShelf = shelf;
        shelf.Closed += (_, _) => captureShelf = null;
        shelf.Show();
    }

    public async void Capture(string mode)
    {
        if(capturing||Windows.OfType<ScrollWindow>().Any())return;capturing=true;
        Window[] visible=Windows.Cast<Window>().Where(w=>w.IsVisible).ToArray();
        CaptureResult? result=null;IntPtr[] handles=[];bool cloaked=false;
        try
        {
            if(visible.Length>0)
            {
                // Cloak first: it removes the app's windows from the next frame without the hide animation; fall back to hiding when DWM refuses.
                handles=visible.Select(w=>new System.Windows.Interop.WindowInteropHelper(w).Handle).ToArray();
                cloaked=handles.All(h=>DesktopCapture.SetCloaked(h,true));
                if(cloaked)DesktopCapture.WaitForComposition();
                else{foreach(var h in handles)DesktopCapture.SetCloaked(h,false);foreach(var w in visible)w.Hide();await Task.Delay(160);}
            }
            result=mode switch {"desktop"=>DesktopCapture.CaptureDesktop(),"monitor"=>DesktopCapture.CaptureCurrentMonitor(),_=>await CaptureOverlay.CaptureAsync(mode!="scroll",CanAdmitNew)};
        }
        catch(Exception ex){Ui.Error(ex);}
        finally{if(cloaked)foreach(var h in handles)DesktopCapture.SetCloaked(h,false);else foreach(var w in visible)if(w.IsLoaded)Ui.ShowWithoutActivation(w);capturing=false;}
        if(result==null)return;
        if(mode=="scroll"||result.Action==CaptureAction.Scroll)new ScrollWindow(result).Show();else if(result.Action==CaptureAction.Pin)Pin(result.Document??new CaptureDocument(result.Image,"截图"));else if(result.Action==CaptureAction.Edit)Edit(result.Document??new CaptureDocument(result.Image,"截图"));else Remember(result.Document??new CaptureDocument(result.Image,"截图"));
    }
    public void Import(string? path=null)
    {
        try{if(path==null){var d=new Microsoft.Win32.OpenFileDialog{DefaultDirectory=Ui.ImageFolder,Filter="图片|*.png;*.jpg;*.jpeg",Title="导入图片进行标注"};if(PinWindow.LoweredWhile(()=>d.ShowDialog())!=true)return;path=d.FileName;}Edit(new CaptureDocument(ImageIO.Import(path),"导入"));}catch(Exception ex){Ui.Error(ex);}
    }
    public void Paste(){try{var image=ClipboardService.TryGetImage();if(image==null){Notice("剪贴板中没有图片");return;}Edit(new CaptureDocument(image,"剪贴板"));}catch(Exception ex){Ui.Error(ex);}}
    public void PinClipboard(){if(CaptureOwnsDesktop)return;try{var image=ClipboardService.TryGetImage();if(image==null){Notice("剪贴板中没有图片");return;}Pin(new CaptureDocument(image,"剪贴板"));}catch(Exception ex){Ui.Error(ex);}}
    public bool Edit(CaptureDocument doc){var existing=editors.FirstOrDefault(e=>e.Document==doc);if(existing!=null){existing.Show();existing.Activate();return true;}if(!Admit(doc))return false;var w=new EditorWindow(doc);editors.Add(w);w.Closed+=(_,_)=>{editors.Remove(w);Prune();};w.Show();Remember(doc);return true;}
    public bool Pin(CaptureDocument doc){if(!Admit(doc))return false;var p=new PinWindow(doc);Pins.Add(p);p.Closed+=(_,_)=>{Pins.Remove(p);Prune();};p.Show();Remember(doc);return true;}
    private bool CanAdmitNew(long bytes)=>editors.Select(e=>e.Document).Concat(Pins.Select(p=>p.Document)).Distinct().Sum(d=>(long)d.Width*d.Height*4)+bytes<=512L*1024*1024;
    private bool Admit(CaptureDocument doc){long bytes=editors.Select(e=>e.Document).Concat(Pins.Select(p=>p.Document)).Append(doc).Distinct().Sum(d=>(long)d.Width*d.Height*4);if(bytes>512L*1024*1024){Notice("当前打开的图片已达到 512 MiB 源图预算，请先关闭部分图片。");return false;}return true;}
    private void Remember(CaptureDocument doc){History.Remove(doc);History.Insert(0,doc);Prune();}
    private void Prune(){while(History.Count>10||History.Sum(d=>(long)d.Width*d.Height*4)>256L*1024*1024)History.RemoveAt(History.Count-1);HistoryChanged?.Invoke();}
    public void ClearHistory(){History.Clear();HistoryChanged?.Invoke();Notice("会话记录已清空。正在查看的图片仍保留；关闭后释放。");}
    public void TogglePins(){if(CaptureOwnsDesktop)return;bool any=Pins.Any(p=>p.IsVisible);foreach(var p in Pins){if(any)p.Hide();else{p.EnsureVisible();p.Show();}}}
    public void Notice(string text){if(tray!=null){tray.BalloonTipTitle="截图钉";tray.BalloonTipText=text;tray.ShowBalloonTip(3000);}}
    public void Quit(){quitting=true;foreach(var w in Windows.Cast<Window>().ToArray())w.Close();History.Clear();Shutdown();}
    public bool Quitting=>quitting;
    private void SystemPreferenceChanged(object sender, UserPreferenceChangedEventArgs e){if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(()=>{if(Settings.Theme=="跟随系统")Ui.ApplyTheme(Settings.Theme);});}
    private void Cleanup(){SystemEvents.UserPreferenceChanged-=SystemPreferenceChanged;activationWait?.Unregister(null);hotkeys?.Dispose();tray?.Dispose();Ocr?.Dispose();activation?.Dispose();mutex?.Dispose();}
}


