using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Imaging;

internal static partial class Program
{
    private static CaptureDocument MaskedDocument()
    {
        var doc=new CaptureDocument(Image(128,128),"合成测试");
        doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(10,10),End=new Point(50,50),Color=Colors.Black});return doc;
    }

    private static void TestEditorCopyState()
    {
        var doc=MaskedDocument();var editor=new EditorWindow(doc);var pending=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            int copies=0,choices=0;BitmapSource? received=null;
            Set(editor,"CopyImage",(Func<BitmapSource,Func<bool>,Task<bool>>)((image,_)=>{copies++;received=image;return pending.Task;}));
            var copying=InvokeTask(editor,"Copy");
            Check(!copying.IsCompleted&&Field<bool>(editor,"copying")&&!((UIElement)editor.Content).IsEnabled&&IsOpaqueBlack(received!,20,20),"Copy freezes editing while the flattened redacted snapshot is being transferred");
            Set(editor,"ChooseSavePath",(Func<string?>)(()=>{choices++;return null;}));Invoke(editor,"Save");Invoke(editor,"SelectTool","箭头");
            var enter=new KeyEventArgs(Keyboard.PrimaryDevice,new SyntheticPresentationSource(),Environment.TickCount,Key.Enter){RoutedEvent=Keyboard.PreviewKeyDownEvent,Source=FieldOrNull(editor,"surface")};Invoke(editor,"OnKey",editor,enter);
            Check(choices==0&&copies==1&&enter.Handled&&Field<string>(editor,"tool")=="选择","Pending copy blocks competing output and editor shortcut actions");
            pending.SetResult(false);AwaitInProcess(copying);
            Check(!Field<bool>(editor,"copying")&&((UIElement)editor.Content).IsEnabled&&!Field<bool>(editor,"closed")&&doc.Annotations.Count==1&&Field<TextBlock>(editor,"status").Text.Contains("重试"),"Clipboard rejection restores editable state and preserves all annotations");
            Set(editor,"CopyImage",(Func<BitmapSource,Func<bool>,Task<bool>>)((_,_)=>Task.FromException<bool>(new IOException("synthetic failure"))));AwaitInProcess(InvokeTask(editor,"Copy"));
            Check(!Field<bool>(editor,"closed")&&((UIElement)editor.Content).IsEnabled&&Field<TextBlock>(editor,"status").Text.Contains("复制失败"),"Copy exception reports failure in the editor without losing the document");
            Set(editor,"CopyImage",(Func<BitmapSource,Func<bool>,Task<bool>>)((_,_)=>Task.FromResult(true)));AwaitInProcess(InvokeTask(editor,"Copy"));
            Check(Field<bool>(editor,"closed"),"Editor closes only after the copy service confirms success");
        }
        finally{pending.TrySetResult(false);editor.Close();}

        var closing=new EditorWindow(MaskedDocument());var finishing=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            Set(closing,"CopyImage",(Func<BitmapSource,Func<bool>,Task<bool>>)((_,_)=>finishing.Task));var copying=InvokeTask(closing,"Copy");
            closing.Close();finishing.SetResult(true);AwaitInProcess(copying);
            Check(Field<bool>(closing,"closed")&&!Field<bool>(closing,"copying"),"Late copy completion after closing does not reopen or leave the editor busy");
        }
        finally{finishing.TrySetResult(false);closing.Close();}
    }

    private static void TestEditorSaveState()
    {
        var doc=MaskedDocument();var editor=new EditorWindow(doc);
        try
        {
            int writes=0;Set(editor,"ChooseSavePath",(Func<string?>)(()=>null));Set(editor,"WriteImage",(Action<BitmapSource,string>)((_,_)=>writes++));Invoke(editor,"Save");
            Check(writes==0&&!Field<bool>(editor,"closed")&&Field<TextBlock>(editor,"status").Text.Contains("取消"),"Cancelling save neither writes pixels nor closes the editor");
            Set(editor,"ChooseSavePath",(Func<string?>)(()=>@"E:\Codex\Temp\synthetic-unused.png"));
            Set(editor,"WriteImage",(Action<BitmapSource,string>)((_,_)=>throw new IOException("synthetic failure")));long revision=doc.Revision;Invoke(editor,"Save");
            Check(!Field<bool>(editor,"closed")&&doc.Revision==revision&&doc.Annotations.Count==1&&Field<TextBlock>(editor,"status").Text.Contains("保存失败"),"Save failure retains the same document revision and annotations for retry");
            BitmapSource? saved=null;Set(editor,"WriteImage",(Action<BitmapSource,string>)((image,_)=>saved=image));Invoke(editor,"Save");
            Check(saved?.PixelWidth==128&&saved.PixelHeight==128&&IsOpaqueBlack(saved,20,20)&&!Field<bool>(editor,"closed")&&Field<TextBlock>(editor,"status").Text.Contains("已保存"),"Save retry receives only full-resolution flattened redacted pixels and keeps editing available");
        }
        finally{editor.Close();}
    }

    private static void TestEditorTextCommit()
    {
        var doc=new CaptureDocument(Image(200,150),"合成测试");
        for(int i=0;i<CaptureDocument.MaxAnnotations-1;i++)doc.Add(new Annotation{Kind=AnnotationKind.Rectangle,Start=new Point(2,2),End=new Point(8,8)});
        var editor=new EditorWindow(doc);
        bool Commit()=>(bool)editor.GetType().GetMethod("CommitText",Private)!.Invoke(editor,null)!;
        try
        {
            var first=new Annotation{Kind=AnnotationKind.Text,Start=new Point(20,20)};var second=new Annotation{Kind=AnnotationKind.Text,Start=new Point(40,40)};
            Invoke(editor,"EditText",first);Field<TextBox>(editor,"editingText").Text="第 1000 项";Invoke(editor,"EditText",second);
            Check(doc.Annotations.Count==CaptureDocument.MaxAnnotations&&doc.Annotations.Last().Text=="第 1000 项"&&FieldOrNull(editor,"editingText")==null&&Field<TextBlock>(editor,"status").Text.Contains("上限"),"Committing the last free text slot prevents opening another over-capacity text editor");
            doc.Delete(doc.Annotations[0].Id);Invoke(editor,"EditText",second);var input=Field<TextBox>(editor,"editingText");input.Text="待保留输入";
            var filler=new Annotation{Kind=AnnotationKind.Number,Start=new Point(100,100)};doc.Add(filler);long revision=doc.Revision;
            Check(!Commit()&&ReferenceEquals(FieldOrNull(editor,"editingText"),input)&&input.Text=="待保留输入"&&doc.Revision==revision,"Failed text commit preserves the input control and adds no undo revision");
            editor.Close();Check(!Field<bool>(editor,"closed")&&ReferenceEquals(FieldOrNull(editor,"editingText"),input),"Closing an editor with uncommittable text preserves the input instead of discarding it");
            int copies=0,choices=0;Set(editor,"CopyImage",(Func<BitmapSource,Func<bool>,Task<bool>>)((_,_)=>{copies++;return Task.FromResult(false);}));Set(editor,"ChooseSavePath",(Func<string?>)(()=>{choices++;return null;}));
            AwaitInProcess(InvokeTask(editor,"Copy"));Invoke(editor,"Save");
            Check(copies==0&&choices==0&&ReferenceEquals(FieldOrNull(editor,"editingText"),input),"Copy and save stop when pending text cannot be committed");
            doc.Delete(filler.Id);Check(Commit()&&FieldOrNull(editor,"editingText")==null&&doc.Annotations.Single(a=>a.Id==second.Id).Text=="待保留输入","Pending text can be retried successfully when document capacity is available");
            var existing=doc.Annotations.Single(a=>a.Id==second.Id);Invoke(editor,"EditText",existing);revision=doc.Revision;
            Check(Commit()&&doc.Revision==revision,"Leaving unchanged text does not create an unnecessary undo step");
            existing=doc.Annotations.Single(a=>a.Id==second.Id);Invoke(editor,"EditText",existing);Field<TextBox>(editor,"editingText").Text="保留当前样式";doc.Replace(existing with{Color=Colors.Lime});
            Check(Commit()&&doc.Annotations.Single(a=>a.Id==second.Id).Color==Colors.Lime,"Text commit preserves the current object style rather than restoring a stale snapshot");
            existing=doc.Annotations.Single(a=>a.Id==second.Id);Invoke(editor,"EditText",existing);Field<TextBox>(editor,"editingText").Text="撤销中的输入";Invoke(editor,"UndoEdit");
            Check(FieldOrNull(editor,"editingText")==null&&doc.Annotations.Single(a=>a.Id==second.Id).Text=="保留当前样式","Undo commits pending text then undoes it without leaving a stale input control");
            Invoke(editor,"RedoEdit");Check(doc.Annotations.Single(a=>a.Id==second.Id).Text=="撤销中的输入","Redo restores the committed text after a pending-input undo");
            existing=doc.Annotations.Single(a=>a.Id==second.Id);var surface=FieldOrNull(editor,"surface")!;surface.GetType().GetProperty("Selected")!.SetValue(surface,existing);
            Invoke(editor,"EditText",existing);Field<TextBox>(editor,"editingText").Text="删除前的输入";Invoke(editor,"DeleteSelected");
            Check(FieldOrNull(editor,"editingText")==null&&Commit()&&doc.Annotations.All(a=>a.Id!=second.Id),"Deleting edited text cannot resurrect it from a pending input control");
        }
        finally{editor.Close();}

        var fresh=new EditorWindow(new CaptureDocument(Image(128,128),"合成测试"));
        try
        {
            var text=new Annotation{Kind=AnnotationKind.Text,Start=new Point(10,10)};Invoke(fresh,"EditText",text);var input=Field<TextBox>(fresh,"editingText");input.Text="新文字颜色";Set(fresh,"color",Colors.Navy);Invoke(fresh,"ApplyStyle");
            fresh.Close();
            Check(Field<bool>(fresh,"closed")&&((SolidColorBrush)input.Foreground).Color==((SolidColorBrush)Application.Current.Resources["Text"]).Color&&fresh.Document.Annotations.Single().Color==Colors.Navy,"Closing commits selected annotation ink while input retains readable theme text");
        }
        finally{fresh.Close();}
    }

    private static void TestEditorUnavailableHistory()
    {
        foreach (bool redo in new[] { false, true })
        {
            var doc = new CaptureDocument(Image(200, 150), "自制测试图");
            if (redo)
                doc.Add(new Annotation { Kind = AnnotationKind.Rectangle, Start = new Point(5, 5), End = new Point(55, 60), Color = Colors.SteelBlue });
            var editor = new EditorWindow(doc);
            try
            {
                Invoke(editor, "EditText", new Annotation { Kind = AnnotationKind.Text, Start = new Point(35, 45) });
                var input = Field<TextBox>(editor, "editingText");
                input.Text = "尚未提交的文字";
                var action = Field<Button>(editor, redo ? "redo" : "undo");
                var prior = doc.Annotations.ToArray();
                var before = Pixels(DocumentRenderer.Render(doc));
                long revision = doc.Revision;
                action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(doc.Revision == revision && doc.Annotations.SequenceEqual(prior) && doc.CanUndo == redo && !doc.CanRedo &&
                    ReferenceEquals(FieldOrNull(editor, "editingText"), input) && input.Text == "尚未提交的文字" &&
                    before.SequenceEqual(Pixels(DocumentRenderer.Render(doc))) &&
                    !action.IsEnabled && ToolTipService.GetShowOnDisabled(action) && AutomationProperties.GetHelpText(action).Contains("保留") &&
                    Field<TextBlock>(editor, "status").Text.Contains("保留") && new WindowInteropHelper(editor).Handle == IntPtr.Zero,
                    redo ? "Redo without a redo step preserves the draft, earlier annotation, history and output pixels"
                         : "Undo on a fresh editor preserves the draft and does not create a redo step");
            }
            finally
            {
                Invoke(editor, "CancelTextInput");
                editor.Close();
            }
        }
    }

    private static void TestEditorUnavailableDelete()
    {
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});
            var doc=new CaptureDocument(Image(200,150),"自制测试图");var editor=new EditorWindow(doc);
            try
            {
                var draft=new Annotation{Kind=AnnotationKind.Text,Start=new Point(20,20)};Invoke(editor,"EditText",draft);var input=Field<TextBox>(editor,"editingText");input.Text="尚未完成的文字";long revision=doc.Revision;Invoke(editor,"DeleteSelected");
                Check(doc.Revision==revision&&doc.Annotations.Count==0&&!doc.CanUndo&&ReferenceEquals(FieldOrNull(editor,"editingText"),input)&&input.Text=="尚未完成的文字",theme+" delete without a selected object does not commit or discard pending text or create history");
                Invoke(editor,"CommitText");var surface=FieldOrNull(editor,"surface")!;surface.GetType().GetProperty("Selected")!.SetValue(surface,doc.Annotations.Single());Invoke(editor,"DeleteSelected");doc.Undo();
                Check(doc.Annotations.Count==1&&doc.Annotations[0].Id==draft.Id&&doc.Annotations[0].Text=="尚未完成的文字"&&FieldOrNull(editor,"editingText")==null,theme+" selecting then deleting the explicitly committed text remains undoable");
            }
            finally{editor.Close();}
        }
    }

    private static void TestEditorTextCancellation()
    {
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});
            var doc=(CaptureDocument)Activator.CreateInstance(typeof(CaptureDocument),Private|System.Reflection.BindingFlags.Public,null,new object[]{Image(200,150),"自制容量边界",1000L,10000L},null)!;
            doc.Add(new Annotation{Kind=AnnotationKind.Rectangle,Start=new Point(20,20),End=new Point(100,80)});var editor=new EditorWindow(doc);
            try
            {
                Invoke(editor,"SelectTool","文字");var draft=new Annotation{Kind=AnnotationKind.Text,Start=new Point(25,25)};Invoke(editor,"EditText",draft);Field<TextBox>(editor,"editingText").Text=new string('字',1000);Invoke(editor,"CommitText");long revision=doc.Revision;Invoke(editor,"CancelTextInput");bool preserved=doc.Revision==revision&&doc.Annotations.Count==1&&FieldOrNull(editor,"editingText")==null;
                Invoke(editor,"SelectTool","选择");var surface=FieldOrNull(editor,"surface")!;surface.GetType().GetProperty("Selected")!.SetValue(surface,doc.Annotations.Single());Invoke(editor,"DeleteSelected");Invoke(editor,"EditText",draft);Field<TextBox>(editor,"editingText").Text="重新输入";Invoke(editor,"CommitText");
                Check(preserved&&doc.Annotations.Count==1&&doc.Annotations[0].Kind==AnnotationKind.Text&&doc.Annotations[0].Text=="重新输入",theme+" explicit text cancellation exits a refused commit without changing the document and restores selection/deletion/retry");
                var committed=doc.Annotations.Single();Invoke(editor,"EditText",committed);Field<TextBox>(editor,"editingText").Text="未提交改动";doc.Replace(committed with{Color=Colors.Green});revision=doc.Revision;Invoke(editor,"CancelTextInput");
                Check(doc.Revision==revision&&doc.Annotations.Single().Text=="重新输入"&&doc.Annotations.Single().Color==Colors.Green&&FieldOrNull(editor,"editingText")==null&&Field<TextBlock>(editor,"status").Text.Contains("取消"),theme+" cancelling text discards only its pending draft and preserves separately committed style changes");
            }
            finally{editor.Close();}
        }
    }
}
