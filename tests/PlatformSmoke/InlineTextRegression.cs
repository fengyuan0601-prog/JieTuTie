using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Core;
using JieTuTie.Platform;

internal static class InlineTextRegression
{
    internal static void Run(Action<bool,string> check)
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        var type=typeof(CaptureOverlay).GetNestedType("Session",BindingFlags.NonPublic)!;var windowType=typeof(CaptureOverlay).GetNestedType("OverlayWindow",BindingFlags.NonPublic)!;
        var session=Activator.CreateInstance(type,Hidden,null,new object[]{true},null)!;
        var bytes=Enumerable.Repeat((byte)255,400*300*4).ToArray();var white=BitmapSource.Create(400,300,96,96,PixelFormats.Bgra32,null,bytes,1600);white.Freeze();
        var doc=new CaptureDocument(new CroppedBitmap(white,new Int32Rect(0,0,200,150)),"合成测试");
        for(int i=0;i<CaptureDocument.MaxAnnotations-1;i++)doc.Add(new Annotation{Kind=AnnotationKind.Number,Start=new Point(10,10),Number=i+1});
        void Set(object target,string name,object? value)=>target.GetType().GetField(name,Hidden)!.SetValue(target,value);
        object? Get(object target,string name)=>target.GetType().GetField(name,Hidden)!.GetValue(target);
        object? Call(object target,string name,params object?[] args)=>target.GetType().GetMethod(name,Hidden)!.Invoke(target,args);
        Set(session,"Frame",new CaptureResult(white,new Int32Rect(0,0,400,300)));Set(session,"Selection",new Int32Rect(0,0,200,150));Set(session,"HasSelection",true);Set(session,"Document",doc);Set(session,"Tool","文字");
        var monitor=new MonitorInfo(IntPtr.Zero,new Int32Rect(0,0,400,300),new Int32Rect(0,0,400,300),1,1,true);
        var first=(Window)Activator.CreateInstance(windowType,Hidden,null,new object[]{session,monitor},null)!;var second=(Window)Activator.CreateInstance(windowType,Hidden,null,new object[]{session,monitor},null)!;
        var windows=(IList)Get(session,"Windows")!;
        // Have the second surface host the actions first, then move them to
        // the first. Exercise a real retired toolbar with a pending edit.
        windows.Add(second);
        try
        {
            Call(session,"Refresh");
            windows.Insert(0,first);
            Call(session,"Refresh");
            check(((Border)Get(second,"toolbar")!).Visibility == Visibility.Collapsed &&
                ((Border)Get(first,"toolbar")!).Visibility == Visibility.Visible,"the former selection toolbar is now hidden");
            Set(session,"AnnotationColor",Colors.White);Call(first,"ShowTextEditor",new Point(30,30),null);var input=(TextBox)Get(first,"textEditor")!;input.Text="必须保留的输入";
            check(((SolidColorBrush)input.Foreground).Color==Colors.Black&&((SolidColorBrush)input.Background).Color==Colors.White,"inline text input remains readable even when annotation ink is white");
            var peer=UIElementAutomationPeer.CreatePeerForElement(input)!;check(peer.GetName()=="选区标注文字"&&peer.GetHelpText().Contains("Enter"),"inline text input exposes a field name and editing instructions");
            var filler=new Annotation{Kind=AnnotationKind.Number,Start=new Point(20,20),Number=1000};doc.Add(filler);long revision=doc.Revision;
            bool committed=(bool)Call(first,"CommitTextEditor")!;
            check(!committed&&ReferenceEquals(Get(first,"textEditor"),input)&&input.Text=="必须保留的输入"&&doc.Revision==revision,"inline failed commit preserves the same text control and document revision");
            int copies=0,choices=0;Set(session,"CopyImage",(Func<BitmapSource,Func<bool>,Task<bool>>)((_,_)=>{copies++;return Task.FromResult(false);}));Set(first,"ChooseSavePath",(Func<string?>)(()=>{choices++;return null;}));
            ((Task)Call(session,"CopyAsync")!).GetAwaiter().GetResult();Call(first,"SaveSelection");Call(session,"RequestPin");Call(session,"Finish",true,null,CaptureAction.Edit,null);Call(session,"RequestScroll");
            check(copies==0&&choices==0&&!(bool)Get(session,"Done")!&&ReferenceEquals(Get(first,"textEditor"),input),"uncommittable inline text blocks every output and editor handoff");
            Call(first,"ShowTextEditor",new Point(60,60),null);
            check(ReferenceEquals(Get(first,"textEditor"),input),"opening another inline text editor cannot discard failed input");
            var toolbar=(WrapPanel)Get(second,"buttons")!;var rectangle=toolbar.Children.OfType<Button>().Single(b=>Equals(b.Content,"矩形"));rectangle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check((string)Get(session,"Tool")! == "文字"&&ReferenceEquals(Get(first,"textEditor"),input),"another hidden overlay toolbar also stops when pending text cannot commit");
            doc.Delete(filler.Id);check((bool)Call(first,"CommitTextEditor")!&&Get(first,"textEditor")==null&&doc.Annotations.Last().Text=="必须保留的输入"&&doc.Annotations.Last().Color==Colors.White,"inline text commits with the chosen ink after capacity becomes available");
            var existing=doc.Annotations.Last();Call(first,"ShowTextEditor",new Point(30,30),existing);revision=doc.Revision;
            check((bool)Call(first,"CommitTextEditor")!&&doc.Revision==revision,"unchanged inline text adds no unnecessary undo revision");
            Call(first,"ShowTextEditor",new Point(30,30),existing);((TextBox)Get(first,"textEditor")!).Text="更新文字保留样式";doc.Replace(existing with{Color=Colors.Navy});Call(first,"CommitTextEditor");
            check(doc.Annotations.Single(a=>a.Id==existing.Id).Text=="更新文字保留样式"&&doc.Annotations.Single(a=>a.Id==existing.Id).Color==Colors.Navy,"inline text replacement retains the current object style");
            Call(session,"SetTool","选择");
            var inside = new Point(39, 40);
            Call(session,"Begin", inside);
            Call(session,"End", inside);
            var selected = doc.Annotations.Single(a=>a.Id==existing.Id);
            check(Equals(Get(session,"Selected"), selected), "inline text selected before editing");
            Call(first,"ShowTextEditor", selected.Start, selected);
            ((TextBox)Get(first,"textEditor")!).Text="保留新文字";
            toolbar.Children.OfType<Button>().Single(b=>Equals(b.Content,"黑"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var recolored = doc.Annotations.Single(a=>a.Id==existing.Id);
            check(recolored.Text=="保留新文字" && recolored.Color==Color.FromRgb(23,35,61),
                $"changing ink after editing selected text preserves the edit (got {recolored.Text})");
            check(ReferenceEquals(recolored, Get(session, "Selected")), "selection follows the latest stored text");
            doc.Undo();
            var beforeColor = doc.Annotations.Single(a => a.Id == existing.Id);
            check(beforeColor.Text == "保留新文字" && beforeColor.Color == Colors.Navy,
                "undoing the color alone leaves the new text intact");
            doc.Undo();
            check(doc.Annotations.Single(a => a.Id == existing.Id).Text == selected.Text, "second undo restores the old text");
            doc.Redo();
            doc.Redo();
            check(doc.Annotations.Single(a => a.Id == existing.Id) == recolored, "two redos restore both text and color");
            Call(first,"ShowTextEditor", recolored.Start, recolored);
            ((TextBox)Get(first,"textEditor")!).Text=" ";
            Call(first, "CommitTextEditor");
            check(Get(session,"Selected") == null && doc.Annotations.All(a => a.Id != existing.Id),
                "emptying selected text clears the obsolete selection");
            doc.Undo();
            check(new System.Windows.Interop.WindowInteropHelper(first).Handle == IntPtr.Zero &&
                new System.Windows.Interop.WindowInteropHelper(second).Handle == IntPtr.Zero,
                "neither synthetic overlay acquired a native window");
            Call(session,"SetTool","文字");
            Call(first,"SaveSelection");check(!(bool)Get(session,"Done")!&&((string)Get(session,"Message")!).Contains("取消"),"inline save cancellation preserves the active selection and document");
            Set(first,"ChooseSavePath",(Func<string?>)(()=>@"E:\Codex\Temp\synthetic-unused.png"));Set(first,"WriteImage",(Action<BitmapSource,string>)((_,_)=>throw new IOException("synthetic failure")));revision=doc.Revision;Call(first,"SaveSelection");
            check(!(bool)Get(session,"Done")!&&doc.Revision==revision&&((string)Get(session,"Message")!).Contains("保存失败"),"inline save writer failure keeps the same document for retry");
            Set(first,"ChooseSavePath",(Func<string?>)(()=>throw new IOException("synthetic chooser failure")));Call(first,"SaveSelection");
            check(!(bool)Get(session,"Done")!&&((string)Get(session,"Message")!).Contains("保存失败"),"inline path chooser failure is reported without escaping the toolbar action");
            doc.Delete(doc.Annotations.First(a=>a.Kind==AnnotationKind.Number).Id);Call(first,"ShowTextEditor",new Point(50,50),null);((TextBox)Get(first,"textEditor")!).Text="最后一个名额";Call(first,"ShowTextEditor",new Point(80,80),null);
            check(Get(first,"textEditor")==null&&doc.Annotations.Count==CaptureDocument.MaxAnnotations&&doc.Annotations.Last().Text=="最后一个名额","inline editor rechecks capacity after committing the last free text slot");
            doc.Delete(doc.Annotations.First(a=>a.Kind==AnnotationKind.Number).Id);Call(first,"ShowTextEditor",new Point(60,60),null);((TextBox)Get(first,"textEditor")!).Text="明确取消的内容";doc.Add(new Annotation{Kind=AnnotationKind.Number,Start=new Point(10,10),Number=1000});revision=doc.Revision;
            var cancel=toolbar.Children.OfType<Button>().Single(b=>Equals(b.Content,"取消"));cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check((bool)Get(session,"Done")!&&doc.Revision==revision&&doc.Annotations.All(a=>a.Text!="明确取消的内容"),"explicit capture cancellation still works and discards pending input after a commit failure");
        }
        finally{Set(session,"Done",true);first.Close();second.Close();}
    }
}
