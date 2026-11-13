using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using JieTuTie;
using JieTuTie.Core;

internal static partial class Program
{
    private static void RunPinInputResource(string path)
    {
        var references=CreateClosedInputPins();DrainAndCollect();
        int pins=references.Pins.Count(r=>r.IsAlive),documents=references.Documents.Count(r=>r.IsAlive);bool passed=pins==0&&documents==0;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,JsonSerializer.Serialize(new{scope="16 own never-shown pins/documents; actual logical Space/Escape route with injected editor callback. ContextIdle dispatcher drain before GC, as in existing resource probes. No App.Start/Run, physical input, editor launch, window placement, clipboard or desktop capture. Constructor reads monitor metadata for layout only. Weak-reference checks are not long-duration, native-memory or peak acceptance.",dispatcherDrainedBeforeCollection=true,pinsCreated=16,pinsAliveAfterRelease=pins,documentsAliveAfterRelease=documents,passed,windowsShown=false,editorWindowOpened=false,physicalInputInjected=false,windowPlacementPerformed=false,clipboardAccessed=false,desktopCapturePerformed=false},new JsonSerializerOptions{WriteIndented=true}));
        if(!passed)throw new InvalidOperationException("Pin input resource probe retained own objects; inspect "+path);Console.WriteLine("RESOURCE PASS: 16 closed input pins and documents have no live weak references.");
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference[] Pins,WeakReference[] Documents) CreateClosedInputPins()
    {
        var pins=new List<WeakReference>();var documents=new List<WeakReference>();var source=new SyntheticPresentationSource();
        for(int i=0;i<16;i++)
        {
            var document=new CaptureDocument(Image(96,64),"自制按键释放检查");var pin=new PinWindow(document);Set(pin,"OpenEditor",(Func<CaptureDocument,bool>)(_=>true));
            try
            {
                pin.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,source,0,Key.Space){RoutedEvent=Keyboard.KeyDownEvent,Source=pin});
                pin.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,source,0,Key.Escape){RoutedEvent=Keyboard.KeyDownEvent,Source=pin});
                if(!Field<bool>(pin,"closed")||new WindowInteropHelper(pin).Handle!=IntPtr.Zero)throw new InvalidOperationException("Input probe did not remain an unshown closed object.");
            }
            finally{pin.Close();}
            pins.Add(new WeakReference(pin));documents.Add(new WeakReference(document));
        }
        return(pins.ToArray(),documents.ToArray());
    }
}
