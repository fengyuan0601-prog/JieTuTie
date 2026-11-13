using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using JieTuTie;
using JieTuTie.Core;

internal static partial class Program
{
    private sealed record ClosedCopyEditor(CaptureDocument Document,WeakReference Editor);
    private static void RunEditorCopyResource(string path)
    {
        var views=new List<ClosedCopyEditor>();int baseline=Application.Current.Windows.Count;CreateCopyEditors(views);DrainAndCollect();int aliveEditors=views.Count(view=>view.Editor.IsAlive);var documents=ReleaseCopyEditors(views);DrainAndCollect();int aliveDocuments=documents.Count(reference=>reference.IsAlive);
        bool passed=aliveEditors==0&&aliveDocuments==0&&Application.Current.Windows.Count==baseline;
        File.WriteAllText(path,JsonSerializer.Serialize(new{scope="Forty own never-shown editors closed while substitute text copy callbacks wait, then completed with own errors and drained. Documents deliberately held until closed-editor collection. No desktop, clipboard, native windows, model inference or long-running stress acceptance.",editorsCreated=40,closedEditorsAliveWithDocumentsHeld=aliveEditors,documentsAliveAfterRelease=aliveDocuments,passed,clipboardAccessed=false,windowsShown=false,desktopCapturePerformed=false},new JsonSerializerOptions{WriteIndented=true}));
        if(!passed)throw new InvalidOperationException("Own closed copy editor references remain alive");Console.WriteLine("RESOURCE PASS: 40 closed pending-copy editors and their released documents have no live weak references.");
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CreateCopyEditors(List<ClosedCopyEditor> views){for(int i=0;i<40;i++)views.Add(CreateClosedCopyEditor());}
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ClosedCopyEditor CreateClosedCopyEditor()
    {
        var document=new CaptureDocument(Image(320,180),"自制复制释放检查");var editor=new EditorWindow(document);SeedEditorOcr(editor,new string('字',2048));var pending=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);Set(editor,"CopyOcrText",(Func<string,Func<bool>,Task<bool>>)((_,_)=>pending.Task));var copying=InvokeTask(editor,"CopyRecognizedText");
        if(new WindowInteropHelper(editor).Handle!=IntPtr.Zero)throw new InvalidOperationException("Own resource editor created a native window");editor.Close();pending.SetException(new InvalidOperationException("自制关闭后复制故障"));AwaitInProcess(copying);return new(document,new WeakReference(editor));
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] ReleaseCopyEditors(List<ClosedCopyEditor> views){var references=views.Select(view=>new WeakReference(view.Document)).ToArray();views.Clear();return references;}
}
