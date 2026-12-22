using System;
using System.Buffers.Binary;
using System.Linq;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using JieTuTie.Platform;
using JieTuTie.Core;
using JieTuTie.Imaging;
using Microsoft.Win32;
internal static partial class Program {
 [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process,int flags);
 [STAThread] static int Main(string[] args) {
  if (args.SequenceEqual(new[] { "--inline-only" })) {
   bool passed = true;
   InlineTextRegression.Run((ok, name) => { passed &= ok; Console.WriteLine((ok ? "PASS " : "FAIL ") + name); });
   return passed ? 0 : 1;
  }
  if (args.SequenceEqual(new[] { "--clipboard-transfer-only" })) {
   TestClipboardTransfer((value,name)=>{if(!value)throw new Exception(name);Console.WriteLine("PASS "+name);});
   return 0;
  }
  bool syntheticOnly;
  try{syntheticOnly=!TestScope.AllowsDesktop(args);}catch(ArgumentException ex){Console.Error.WriteLine(ex.Message);return 2;}
  Console.WriteLine(syntheticOnly?"MODE synthetic: no real desktop capture or global hotkey registration.":"MODE desktop: explicit real desktop capture and temporary hotkey registration.");
  int tests=0;
  void Check(bool value,string name) { if(!value)throw new Exception(name);Console.WriteLine("PASS "+name);tests++; }
  Check(!TestScope.AllowsDesktop(Array.Empty<string>()),"platform default mode excludes desktop access");
  Check(!TestScope.AllowsDesktop(new[]{"--synthetic"}),"explicit synthetic mode excludes desktop access");
  Check(TestScope.AllowsDesktop(new[]{"--desktop"}),"desktop mode requires the explicit desktop flag (parser only)");
  Check(!TestScope.AllowsDesktop(new[]{"--render=E:\\Codex\\Temp\\synthetic.png"}),"rendering a synthetic fixture does not imply desktop access");
  foreach(var invalid in new[]{new[]{"--desktop","--synthetic"},new[]{"--synthetic","--desktop"},new[]{"--unknown"},new[]{"--render="}}){bool refused=false;try{TestScope.AllowsDesktop(invalid);}catch(ArgumentException){refused=true;}Check(refused,"reject invalid test mode before execution: "+string.Join(' ',invalid));}
  TestClipboardTransfer(Check);
  int writes=0,delays=0;bool current=false;
  Check(!ClipboardService.RetryWriteAsync(()=>current,()=>{writes++;return ClipboardService.WriteOutcome.Written;},_=>{delays++;return Task.CompletedTask;}).GetAwaiter().GetResult()&&writes==0&&delays==0,"stale clipboard request never invokes a writer");
  current=true;writes=0;delays=0;
  Check(!ClipboardService.RetryWriteAsync(()=>current,()=>{writes++;return ClipboardService.WriteOutcome.Busy;},_=>{delays++;current=false;return Task.CompletedTask;}).GetAwaiter().GetResult()&&writes==1&&delays==1,"revision changes during a busy retry prevent the next write attempt");
  writes=0;var waitTimes=new System.Collections.Generic.List<int>();
  Check(ClipboardService.RetryWriteAsync(()=>true,()=>++writes==3?ClipboardService.WriteOutcome.Written:ClipboardService.WriteOutcome.Busy,milliseconds=>{waitTimes.Add(milliseconds);return Task.CompletedTask;}).GetAwaiter().GetResult()&&writes==3&&waitTimes.SequenceEqual(new[]{45,65}),"current clipboard request can retry transient contention and succeed");
  writes=0;delays=0;
  Check(!ClipboardService.RetryWriteAsync(()=>true,()=>{writes++;return ClipboardService.WriteOutcome.Failed;},_=>{delays++;return Task.CompletedTask;}).GetAwaiter().GetResult()&&writes==1&&delays==0,"hard clipboard failure stops without repeated destructive attempts");
  writes=0;delays=0;
  Check(!ClipboardService.RetryWriteAsync(()=>true,()=>{writes++;return ClipboardService.WriteOutcome.Busy;},_=>{delays++;return Task.CompletedTask;}).GetAwaiter().GetResult()&&writes==7&&delays==7,"clipboard contention retry count remains bounded");
  Check(!ClipboardService.TrySetTextAsync("self-authored stale text",()=>false).GetAwaiter().GetResult()&&typeof(ClipboardService).GetField("owner",BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null)==null,"already stale text returns before creating a native clipboard owner");
  current=true;writes=0;var delayedRetry=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
  var delayedWrite=ClipboardService.RetryWriteAsync(()=>current,()=>{writes++;return ClipboardService.WriteOutcome.Busy;},_=>delayedRetry.Task);
  current=false;delayedRetry.SetResult();Check(!delayedWrite.GetAwaiter().GetResult()&&writes==1,"an actual asynchronous retry rechecks revision after its wait completes");
  var firstCopy=ClipboardService.TrackLatestWrite(()=>true);var nextCopy=ClipboardService.TrackLatestWrite(()=>true);
  Check(!firstCopy()&&nextCopy(),"a newer copy supersedes the older request independently of document revision");
  var staleCopy=ClipboardService.TrackLatestWrite(()=>false);
  Check(!staleCopy()&&nextCopy(),"an already stale copy does not cancel the most recent valid request");
  bool nullGuardRejected=false;try{ClipboardService.TrackLatestWrite(null!);}catch(ArgumentNullException){nullGuardRejected=true;}
  Check(nullGuardRejected&&nextCopy(),"invalid copy guard is rejected before superseding valid work");
  bool documentCurrent=true;var trackedRevision=ClipboardService.TrackLatestWrite(()=>documentCurrent);documentCurrent=false;
  Check(!trackedRevision()&&!nextCopy(),"latest-copy protection retains revision invalidation and never revives older requests");
  int oldAttempts=0,newAttempts=0;var busyWait=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var oldGuard=ClipboardService.TrackLatestWrite(()=>true);
  var olderCopy=ClipboardService.RetryWriteAsync(oldGuard,()=>{oldAttempts++;return ClipboardService.WriteOutcome.Busy;},_=>busyWait.Task);var newerGuard=ClipboardService.TrackLatestWrite(()=>true);
  bool latestWritten=ClipboardService.RetryWriteAsync(newerGuard,()=>{newAttempts++;return ClipboardService.WriteOutcome.Written;},_=>Task.CompletedTask).GetAwaiter().GetResult();
  Check(latestWritten&&newAttempts==1&&!oldGuard(),"newer copy can complete while an older request waits on synthetic contention");
  busyWait.SetResult();Check(!olderCopy.GetAwaiter().GetResult()&&oldAttempts==1&&newerGuard(),"a superseded retry cannot overwrite a newer completed copy");
  var guards=new System.Collections.Concurrent.ConcurrentBag<Func<bool>>();System.Threading.Tasks.Parallel.For(0,64,_=>guards.Add(ClipboardService.TrackLatestWrite(()=>true)));
  Check(guards.Count(guard=>guard())==1,"concurrent request reservations leave exactly one latest copy eligible");
  Check(typeof(ClipboardService).GetField("owner",BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null)==null,"latest-copy and retry policy tests create no native clipboard owner");
  string testKey=@"Software\IDEORIN\JieTuTie-Test-"+Guid.NewGuid().ToString("N");
  try {
   using(var key=Registry.CurrentUser.CreateSubKey(testKey)) { }
   var first=new StartupRegistration(@"E:\Codex\Programs\JieTuTie\JieTuTie.exe",Registry.CurrentUser,testKey);
   var other=new StartupRegistration(@"E:\Codex\Programs\Other\JieTuTie.exe",Registry.CurrentUser,testKey);
   Check(!first.IsEnabled,"startup defaults to disabled");
   first.SetEnabled(true);Check(first.IsEnabled&&!other.IsEnabled,"startup opt-in is associated with exact executable");
   bool conflict=false;try{other.SetEnabled(true);}catch(InvalidOperationException){conflict=true;}
   Check(conflict&&first.IsEnabled,"startup preserves another installation entry");
   other.SetEnabled(false);Check(first.IsEnabled,"startup disable cannot remove another installation entry");
   first.SetEnabled(false);Check(!first.IsEnabled,"startup opt-out removes owned entry");
  } finally { Registry.CurrentUser.DeleteSubKeyTree(testKey, false); }
  var r=DesktopCapture.Intersect(new Int32Rect(-100,-100,200,200),new Int32Rect(-50,0,200,200));Check(r==new Int32Rect(-50,0,150,100),"negative-coordinate intersection");
  var left=new MonitorInfo(IntPtr.Zero,new Int32Rect(-1920,0,1920,1080),new Int32Rect(-1920,0,1920,1040),1.5,1.5,false);
  var top=CaptureOverlay.ToolbarPosition(new Int32Rect(-1900,4,40,30),left,280,44);
  Check(top.X>=0&&top.Y>=0&&top.X+280<=1280&&top.Y+44<=1040/1.5,"toolbar fits negative-origin monitor work area");
  var bottom=CaptureOverlay.ToolbarPosition(new Int32Rect(-300,980,280,50),left,280,44);
  Check(bottom.X>=0&&bottom.X+280<=1280&&bottom.Y+44<=(980.0/1.5),"toolbar flips above bottom edge");
  var sessionType=typeof(CaptureOverlay).GetNestedType("Session",BindingFlags.NonPublic)!;
  var overlayType=typeof(CaptureOverlay).GetNestedType("OverlayWindow",BindingFlags.NonPublic)!;
  const BindingFlags hidden=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
  var inline=Activator.CreateInstance(sessionType,hidden,null,new object[]{true},null)!;
  var whitePixels=Enumerable.Repeat((byte)255,800*600*4).ToArray();
  var white=BitmapSource.Create(800,600,96,96,PixelFormats.Bgra32,null,whitePixels,800*4);white.Freeze();
  sessionType.GetField("Frame",hidden)!.SetValue(inline,new CaptureResult(white,new Int32Rect(-400,-300,800,600)));
  sessionType.GetField("Selection",hidden)!.SetValue(inline,new Int32Rect(-300,-200,200,150));
  sessionType.GetField("HasSelection",hidden)!.SetValue(inline,true);
  void Inline(string method,params object?[] values)=>sessionType.GetMethod(method,hidden)!.Invoke(inline,values);
  Inline("SetTool","矩形");Inline("Begin",new Point(-290,-190));Inline("Move",new Point(-250,-160));Inline("End",new Point(-250,-160));
  var document=(CaptureDocument)sessionType.GetField("Document",hidden)!.GetValue(inline)!;
  Check(document.Annotations.Count==1&&document.Annotations[0].Bounds==new Rect(10,10,40,30),"inline annotation uses document pixels with negative desktop origin");
  Inline("SetTool","遮挡");sessionType.GetField("AnnotationColor",hidden)!.SetValue(inline,Colors.Black);
  Inline("Begin",new Point(-280,-180));Inline("Move",new Point(-260,-160));
  bool copyAttempted=false;sessionType.GetField("CopyImage",hidden)!.SetValue(inline,(Func<BitmapSource,Func<bool>,Task<bool>>)((_,_)=>{copyAttempted=true;return Task.FromResult(true);}));
  ((Task)sessionType.GetMethod("CopyAsync",hidden)!.Invoke(inline,null)!).GetAwaiter().GetResult();
  Check(!copyAttempted&&document.Annotations.Count==1&&sessionType.GetField("Draft",hidden)!.GetValue(inline)!=null,"uncommitted redaction cannot be copied before mouse release");
  Inline("RequestPin");
  Check(!(bool)sessionType.GetField("Done",hidden)!.GetValue(inline)!,"uncommitted redaction cannot be pinned before mouse release");
  Inline("Finish",true,null,CaptureAction.Edit,null);
  Check(!(bool)sessionType.GetField("Done",hidden)!.GetValue(inline)!,"uncommitted redaction cannot finish capture before mouse release");
  Inline("End",new Point(-260,-160));
  var snapshot=(CaptureResult)sessionType.GetMethod("Snapshot",hidden)!.Invoke(inline,new object[]{CaptureAction.Pin})!;
  var composite=new FormatConvertedBitmap(snapshot.Image,PixelFormats.Bgra32,null,0);var pixel=new byte[4];composite.CopyPixels(new Int32Rect(25,25,1,1),pixel,4,0);
  var sourcePixel=new byte[4];new FormatConvertedBitmap(document.Source,PixelFormats.Bgra32,null,0).CopyPixels(new Int32Rect(25,25,1,1),sourcePixel,4,0);
  Check(pixel[0]==0&&pixel[1]==0&&pixel[2]==0&&pixel[3]==255&&sourcePixel[0]==255,"inline output contains flattened opaque redaction");
  Check(ReferenceEquals(snapshot.Document,document)&&snapshot.Image.PixelWidth==200&&snapshot.Image.PixelHeight==150,"pin result preserves editable objects and source dimensions");
  BitmapSource? attemptedImage=null;sessionType.GetField("CopyImage",hidden)!.SetValue(inline,(Func<BitmapSource,Func<bool>,Task<bool>>)((image,_)=>{attemptedImage=image;return Task.FromResult(false);}));
  ((Task)sessionType.GetMethod("CopyAsync",hidden)!.Invoke(inline,null)!).GetAwaiter().GetResult();
  var copiedPixel=new byte[4];new FormatConvertedBitmap(attemptedImage!,PixelFormats.Bgra32,null,0).CopyPixels(new Int32Rect(25,25,1,1),copiedPixel,4,0);
  Check(copiedPixel[0]==0&&copiedPixel[1]==0&&copiedPixel[2]==0&&copiedPixel[3]==255&&document.Annotations.Count==2,"clipboard retry receives only the flattened redacted pixels and retains the document");
  Inline("SetTool","选择");long revision=document.Revision;Inline("Begin",new Point(-275,-175));Inline("End",new Point(-275,-175));
  Check(document.Revision==revision&&sessionType.GetField("Selected",hidden)!.GetValue(inline)!=null,"selecting annotation without movement does not add undo state");
  Inline("SetColor",Colors.Navy);Check(document.Annotations.Last().Color==Colors.Navy,"selected inline annotation color can be changed");document.Undo();
  Inline("Begin",new Point(-275,-175));Inline("Move",new Point(-225,-175));Inline("End",new Point(-225,-175));
  Check(document.Annotations.Last().Bounds.X==70,"inline selection moves an existing annotation");
  document.Undo();Check(document.Annotations.Last().Bounds.X==20,"inline movement remains undoable");document.Redo();
  Inline("SetTool","文字");Inline("CommitText",new Point(-290,-100),"中文\nABC",null);
  var textAnnotation=document.Annotations.Last();Check(textAnnotation.Kind==AnnotationKind.Text&&textAnnotation.Text=="中文\nABC","inline text persists Chinese and explicit newline");
  Inline("CommitText",new Point(-290,-100),"修改",textAnnotation);Check(document.Annotations.Last().Text=="修改","inline text can be edited");
  Inline("CommitText",new Point(-290,-100),"",document.Annotations.Last());Check(document.Annotations.All(a=>a.Kind!=AnnotationKind.Text),"clearing existing inline text deletes annotation");
  sessionType.GetField("CanAdmit",hidden)!.SetValue(inline,(Func<long,bool>)(_=>false));Inline("RequestPin");
  Check(!(bool)sessionType.GetField("Done",hidden)!.GetValue(inline)!&&document.Annotations.Count==2&&((string?)sessionType.GetField("Message",hidden)!.GetValue(inline))?.Contains("保留")==true,"pin budget rejection retains selection and annotations");
  Inline("Finish",true,null,CaptureAction.Edit,null);
  Check(!(bool)sessionType.GetField("Done",hidden)!.GetValue(inline)!&&ReferenceEquals(sessionType.GetField("Document",hidden)!.GetValue(inline),document)&&!((TaskCompletionSource<CaptureResult?>)sessionType.GetField("Completion",hidden)!.GetValue(inline)!).Task.IsCompleted,"editor budget rejection retains the same inline document for retry or output");
  var inlineMonitor=new MonitorInfo(IntPtr.Zero,new Int32Rect(-400,-300,800,600),new Int32Rect(-400,-300,800,560),1,1,true);
  var inlineWindow=(Window)Activator.CreateInstance(overlayType,hidden,null,new object[]{inline,inlineMonitor},null)!;
  ((IList)sessionType.GetField("Windows",hidden)!.GetValue(inline)!).Add(inlineWindow);
  overlayType.GetMethod("UpdateToolbar",hidden)!.Invoke(inlineWindow,null);
  var inlineContent=(UIElement)inlineWindow.Content;inlineContent.Measure(new Size(800,600));inlineContent.Arrange(new Rect(0,0,800,600));inlineContent.UpdateLayout();
  var preview=new RenderTargetBitmap(800,600,96,96,PixelFormats.Pbgra32);preview.Render(inlineContent);
  var previewPixel=new byte[4];new FormatConvertedBitmap(preview,PixelFormats.Bgra32,null,0).CopyPixels(new Int32Rect(175,125,1,1),previewPixel,4,0);
  Check(previewPixel[0]==0&&previewPixel[1]==0&&previewPixel[2]==0&&previewPixel[3]==255,"inline overlay preview renders moved redaction at correct document coordinates");
  foreach(var pair in new[]{("椭圆",AnnotationKind.Ellipse),("箭头",AnnotationKind.Arrow),("画笔",AnnotationKind.Freehand)}){Inline("SetTool",pair.Item1);Inline("Begin",new Point(-260,-160));Inline("Move",new Point(-240,-140));Inline("End",new Point(-240,-140));Check(document.Annotations.Last().Kind==pair.Item2,"inline "+pair.Item1+" creates its correct annotation object");}
  Inline("SetColor",Colors.Red);Inline("SetTool","高亮");Inline("Begin",new Point(-290,-120));Inline("Move",new Point(-260,-90));Inline("End",new Point(-260,-90));
  var highlight=document.Annotations.Last();var highlighted=DocumentRenderer.Render(document);var highlightPixel=new byte[4];new FormatConvertedBitmap(highlighted,PixelFormats.Bgra32,null,0).CopyPixels(new Int32Rect(20,90,1,1),highlightPixel,4,0);
  Check(highlight.Kind==AnnotationKind.Highlight&&highlightPixel[2]==255&&highlightPixel[0]<255&&highlightPixel[1]<255,"inline highlight creates a translucent colored output");
  Inline("SetTool","马赛克");Inline("Begin",new Point(-250,-200));Inline("Move",new Point(-200,-150));Inline("End",new Point(-200,-150));
  var mosaic=document.Annotations.Last();var protectedOutput=DocumentRenderer.Render(document);var protectedPixel=new byte[4];new FormatConvertedBitmap(protectedOutput,PixelFormats.Bgra32,null,0).CopyPixels(new Int32Rect(75,25,1,1),protectedPixel,4,0);
  Check(mosaic.Kind==AnnotationKind.Mosaic&&protectedPixel[0]==0&&protectedPixel[1]==0&&protectedPixel[2]==0&&protectedPixel[3]==255,"inline mosaic cannot reveal an earlier solid redaction");
  Inline("SetTool","编号");Inline("Begin",new Point(-260,-100));Inline("Begin",new Point(-220,-100));
  var numbers=document.Annotations.Where(a=>a.Kind==AnnotationKind.Number).Select(a=>a.Number).ToArray();
  Check(numbers.SequenceEqual(new[]{1,2}),"inline numbering is consecutive");
  var outputArg=args.FirstOrDefault(a=>a.StartsWith("--render=",StringComparison.Ordinal));
  if(outputArg!=null){var output=Path.GetFullPath(outputArg.Substring("--render=".Length));Directory.CreateDirectory(Path.GetDirectoryName(output)!);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(preview));using var file=File.Create(output);encoder.Save(file);Console.WriteLine("Rendered synthetic overlay: "+output);}
  sessionType.GetField("CanAdmit",hidden)!.SetValue(inline,(Func<long,bool>)(_=>true));Inline("RequestPin");
  var pinCompletion=(TaskCompletionSource<CaptureResult?>)sessionType.GetField("Completion",hidden)!.GetValue(inline)!;
  Check(pinCompletion.Task.IsCompletedSuccessfully&&pinCompletion.Task.Result?.Action==CaptureAction.Pin&&ReferenceEquals(pinCompletion.Task.Result.Document,document),"successful inline pin transfers the same editable document");
  var cross=Activator.CreateInstance(sessionType,hidden,null,new object[]{true},null)!;
  sessionType.GetField("Frame",hidden)!.SetValue(cross,new CaptureResult(white,new Int32Rect(0,0,800,600)));
  sessionType.GetField("Selection",hidden)!.SetValue(cross,new Int32Rect(300,100,200,150));
  sessionType.GetField("HasSelection",hidden)!.SetValue(cross,true);
  var crossLeft=new MonitorInfo(IntPtr.Zero,new Int32Rect(0,0,400,600),new Int32Rect(0,0,400,600),1,1,true);
  var crossRight=new MonitorInfo(IntPtr.Zero,new Int32Rect(400,0,400,600),new Int32Rect(400,0,400,600),1.5,1.5,false);
  var leftWindow=(Window)Activator.CreateInstance(overlayType,hidden,null,new object[]{cross,crossLeft},null)!;
  var rightWindow=(Window)Activator.CreateInstance(overlayType,hidden,null,new object[]{cross,crossRight},null)!;
  var crossWindows=(IList)sessionType.GetField("Windows",hidden)!.GetValue(cross)!;crossWindows.Add(leftWindow);crossWindows.Add(rightWindow);
  void Cross(string method,params object?[] values)=>sessionType.GetMethod(method,hidden)!.Invoke(cross,values);
  Cross("SetTool","遮挡");sessionType.GetField("AnnotationColor",hidden)!.SetValue(cross,Colors.Black);
  Cross("Begin",new Point(350,110));Cross("Move",new Point(450,130));Cross("End",new Point(450,130));
  BitmapSource RenderOffscreen(Window testWindow,int width,int height){var element=(UIElement)testWindow.Content;element.Measure(new Size(width,height));element.Arrange(new Rect(0,0,width,height));element.UpdateLayout();var render=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);render.Render(element);return render;}
  bool BlackAt(BitmapSource image,int x,int y){var p=new byte[4];new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0).CopyPixels(new Int32Rect(x,y,1,1),p,4,0);return p[0]==0&&p[1]==0&&p[2]==0&&p[3]==255;}
  var leftRender=RenderOffscreen(leftWindow,400,600);var rightRender=RenderOffscreen(rightWindow,267,400);
  Check(BlackAt(leftRender,375,120)&&BlackAt(rightRender,16,80),"cross-monitor inline redaction renders on both synthetic DPI mappings");
  var crossSnapshot=(CaptureResult)sessionType.GetMethod("Snapshot",hidden)!.Invoke(cross,new object[]{CaptureAction.Pin})!;
  Check(BlackAt(crossSnapshot.Image,75,20)&&BlackAt(crossSnapshot.Image,125,20),"cross-monitor inline redaction export uses continuous physical document pixels");
  sessionType.GetField("Done",hidden)!.SetValue(cross,true);leftWindow.Close();rightWindow.Close();
  var scroll=Activator.CreateInstance(sessionType,hidden,null,new object[]{true},null)!;
  sessionType.GetField("Frame",hidden)!.SetValue(scroll,new CaptureResult(white,new Int32Rect(-400,-300,800,600)));
  sessionType.GetField("Selection",hidden)!.SetValue(scroll,new Int32Rect(-300,-200,200,150));sessionType.GetField("HasSelection",hidden)!.SetValue(scroll,true);
  void Scroll(string method,params object?[] values)=>sessionType.GetMethod(method,hidden)!.Invoke(scroll,values);
  Scroll("SetTool","矩形");Scroll("Begin",new Point(-290,-190));Scroll("Move",new Point(-250,-160));
  Scroll("RequestScroll");Check(!(bool)sessionType.GetField("Done",hidden)!.GetValue(scroll)!,"long capture cannot start during an active annotation gesture");
  Scroll("End",new Point(-250,-160));Scroll("RequestScroll");
  Check(!(bool)sessionType.GetField("Done",hidden)!.GetValue(scroll)!&&((string?)sessionType.GetField("Message",hidden)!.GetValue(scroll))?.Contains("未标注")==true,"long capture refuses annotated initial frames and retains the selection");
  ((CaptureDocument)sessionType.GetField("Document",hidden)!.GetValue(scroll)!).Undo();
  sessionType.GetField("Selection",hidden)!.SetValue(scroll,new Int32Rect(-300,-200,15,63));Scroll("RequestScroll");
  Check(!(bool)sessionType.GetField("Done",hidden)!.GetValue(scroll)!&&((string?)sessionType.GetField("Message",hidden)!.GetValue(scroll))?.Contains("16 × 64")==true,"long capture rejects too-small selections without closing");
  sessionType.GetField("Selection",hidden)!.SetValue(scroll,new Int32Rect(-300,-200,20000,1000));Scroll("RequestScroll");
  Check(!(bool)sessionType.GetField("Done",hidden)!.GetValue(scroll)!&&((string?)sessionType.GetField("Message",hidden)!.GetValue(scroll))?.Contains("上限")==true,"long capture rejects an over-budget initial frame without allocating it");
  sessionType.GetField("Selection",hidden)!.SetValue(scroll,new Int32Rect(-300,-200,200,150));Scroll("RequestScroll");
  var scrollCompletion=(TaskCompletionSource<CaptureResult?>)sessionType.GetField("Completion",hidden)!.GetValue(scroll)!;
  Check(scrollCompletion.Task.IsCompletedSuccessfully&&scrollCompletion.Task.Result?.Action==CaptureAction.Scroll&&scrollCompletion.Task.Result.Bounds==new Int32Rect(-300,-200,200,150)&&scrollCompletion.Task.Result.Image.PixelWidth==200,"valid selection returns its original frame for long capture");
  var full=Activator.CreateInstance(sessionType,hidden,null,new object[]{true},null)!;
  sessionType.GetField("Frame",hidden)!.SetValue(full,new CaptureResult(white,new Int32Rect(-400,-300,800,600)));
  sessionType.GetField("Selection",hidden)!.SetValue(full,new Int32Rect(-400,-300,800,600));sessionType.GetField("HasSelection",hidden)!.SetValue(full,true);
  var fullDocument=new CaptureDocument(white,"合成测试");for(int i=0;i<CaptureDocument.MaxAnnotations;i++)fullDocument.Add(new Annotation{Kind=AnnotationKind.Number,Start=new Point(100,100),Number=i+1});
  sessionType.GetField("Document",hidden)!.SetValue(full,fullDocument);
  void Full(string method,params object?[] values)=>sessionType.GetMethod(method,hidden)!.Invoke(full,values);
  Full("SetTool","遮挡");Full("Begin",new Point(-300,-200));
  Check(!(bool)sessionType.GetField("Dragging",hidden)!.GetValue(full)!&&((string?)sessionType.GetField("Message",hidden)!.GetValue(full))?.Contains("上限")==true&&fullDocument.Annotations.Count==CaptureDocument.MaxAnnotations,"inline annotation limit rejects new redaction with guidance");
  Full("SetTool","编号");Full("Begin",new Point(-300,-200));Check(fullDocument.Annotations.Count==CaptureDocument.MaxAnnotations,"inline numbering at capacity does not throw or add an object");
  Full("SetTool","选择");Full("Begin",new Point(-300,-200));Full("Move",new Point(-280,-190));Full("End",new Point(-280,-190));
  Check(fullDocument.Annotations.Last().Start==new Point(120,110),"existing inline objects remain editable at the annotation limit");
  var fullWindow=(Window)Activator.CreateInstance(overlayType,hidden,null,new object[]{full,inlineMonitor},null)!;
  overlayType.GetMethod("ShowTextEditor",hidden)!.Invoke(fullWindow,new object?[]{new Point(-300,-200),null});
  Check(overlayType.GetField("textEditor",hidden)!.GetValue(fullWindow)==null&&((string?)sessionType.GetField("Message",hidden)!.GetValue(full))?.Contains("上限")==true,"inline text editor refuses a new object at capacity");
  sessionType.GetField("Done",hidden)!.SetValue(full,true);fullWindow.Close();
  var failing=Activator.CreateInstance(sessionType,hidden,null,new object[]{true},null)!;
  sessionType.GetField("Frame",hidden)!.SetValue(failing,new CaptureResult(white,new Int32Rect(-400,-300,800,600)));
  sessionType.GetField("Selection",hidden)!.SetValue(failing,new Int32Rect(1000,1000,200,150));sessionType.GetField("HasSelection",hidden)!.SetValue(failing,true);
  sessionType.GetMethod("Finish",hidden)!.Invoke(failing,new object?[]{true,null,CaptureAction.Edit,null});
  var failingCompletion=(TaskCompletionSource<CaptureResult?>)sessionType.GetField("Completion",hidden)!.GetValue(failing)!;
  Check(!(bool)sessionType.GetField("Done",hidden)!.GetValue(failing)!&&!failingCompletion.Task.IsCompleted&&((string?)sessionType.GetField("Message",hidden)!.GetValue(failing))?.Contains("仍保留")==true,"snapshot failure keeps selection active instead of closing it");
  sessionType.GetField("Selection",hidden)!.SetValue(failing,new Int32Rect(-300,-200,200,150));
  sessionType.GetMethod("Finish",hidden)!.Invoke(failing,new object?[]{true,null,CaptureAction.Edit,null});
  Check(failingCompletion.Task.IsCompletedSuccessfully&&failingCompletion.Task.Result?.Image.PixelWidth==200&&failingCompletion.Task.Result.Action==CaptureAction.Edit,"snapshot can be retried successfully after a retained failure");
  var outputOnly=Activator.CreateInstance(sessionType,hidden,null,new object[]{true},null)!;
  sessionType.GetField("Frame",hidden)!.SetValue(outputOnly,new CaptureResult(white,new Int32Rect(-400,-300,800,600)));
  sessionType.GetField("Selection",hidden)!.SetValue(outputOnly,new Int32Rect(-300,-200,200,150));sessionType.GetField("HasSelection",hidden)!.SetValue(outputOnly,true);
  sessionType.GetField("CanAdmit",hidden)!.SetValue(outputOnly,(Func<long,bool>)(_=>false));
  sessionType.GetField("CopyImage",hidden)!.SetValue(outputOnly,(Func<BitmapSource,Func<bool>,Task<bool>>)((_,_)=>Task.FromResult(true)));
  ((Task)sessionType.GetMethod("CopyAsync",hidden)!.Invoke(outputOnly,null)!).GetAwaiter().GetResult();
  var outputCompletion=(TaskCompletionSource<CaptureResult?>)sessionType.GetField("Completion",hidden)!.GetValue(outputOnly)!;
  Check(outputCompletion.Task.IsCompletedSuccessfully&&outputCompletion.Task.Result?.Action==CaptureAction.Copied,"copy remains available when no new active editor or pin fits the budget");
  var session=Activator.CreateInstance(sessionType,hidden,null,new object[]{true},null)!;
  var synthetic=BitmapSource.Create(800,600,96,96,PixelFormats.Bgra32,null,new byte[800*600*4],800*4);synthetic.Freeze();
  sessionType.GetField("Frame",hidden)!.SetValue(session,new CaptureResult(synthetic,new Int32Rect(0,0,800,600)));
  sessionType.GetField("Selection",hidden)!.SetValue(session,new Int32Rect(100,100,200,150));
  sessionType.GetField("HasSelection",hidden)!.SetValue(session,true);
  var monitor=new MonitorInfo(IntPtr.Zero,new Int32Rect(0,0,800,600),new Int32Rect(0,0,800,560),1,1,true);
  var window=(Window)Activator.CreateInstance(overlayType,hidden,null,new object[]{session,monitor},null)!;
  ((IList)sessionType.GetField("Windows",hidden)!.GetValue(session)!).Add(window);
  overlayType.GetMethod("UpdateToolbar",hidden)!.Invoke(window,null);
  var bar=(System.Windows.Controls.Border)overlayType.GetField("toolbar",hidden)!.GetValue(window)!;
  var content=(UIElement)window.Content;content.Measure(new Size(800,600));content.Arrange(new Rect(0,0,800,600));content.UpdateLayout();
  Check(bar.Visibility==Visibility.Visible,"selection toolbar shown after selection");
  var hit=VisualTreeHelper.HitTest(content,new Point(150,150));
  Check(hit!=null&&hit.VisualHit.GetType().Name=="OverlaySurface","toolbar layer passes empty-area pointer input to selection surface");
  sessionType.GetField("CopyImage",hidden)!.SetValue(session,(Func<BitmapSource,Func<bool>,Task<bool>>)((_,_)=>Task.FromResult(false)));
  ((Task)sessionType.GetMethod("CopyAsync",hidden)!.Invoke(session,null)!).GetAwaiter().GetResult();
  Check(!(bool)sessionType.GetField("Done",hidden)!.GetValue(session)! && (bool)sessionType.GetField("HasSelection",hidden)!.GetValue(session)! && ((string?)sessionType.GetField("Message",hidden)!.GetValue(session))?.Contains("重试")==true,"clipboard failure retains selection and displays retry guidance");
  sessionType.GetField("Dragging",hidden)!.SetValue(session,true);overlayType.GetMethod("UpdateToolbar",hidden)!.Invoke(window,null);
  Check(bar.Visibility==Visibility.Collapsed,"selection toolbar hides during drag");
  sessionType.GetField("Dragging",hidden)!.SetValue(session,false);
  sessionType.GetField("DisplayChangedWhileBusy",hidden)!.SetValue(session,true);
  ((Task)sessionType.GetMethod("CopyAsync",hidden)!.Invoke(session,null)!).GetAwaiter().GetResult();
  var completion=(TaskCompletionSource<CaptureResult?>)sessionType.GetField("Completion",hidden)!.GetValue(session)!;
  Check(completion.Task.IsFaulted&&(bool)sessionType.GetField("Done",hidden)!.GetValue(session)!,"failed copy cancels stale selection after display changes");
  Check(DesktopCapture.Contains(new Int32Rect(-100,0,100,100),new Point(-1,99)),"negative-coordinate contains");
  Check(!DesktopCapture.Contains(new Int32Rect(-100,0,100,100),new Point(0,99)),"right edge exclusive");
  bool rejected=false;try { DesktopCapture.CaptureRegion(new Int32Rect(0,0,60000,60000)); }catch(ArgumentOutOfRangeException){rejected=true;} Check(rejected,"pixel cap rejects before allocation");
  DesktopCapture.ValidateBounds(new Int32Rect(-60000,0,60000,1));
  Check(true,"capture-bound validation accepts a thin image at the dimension limit without capturing");
  int excessiveSides=0;foreach(var size in new[]{new Int32Rect(0,0,60001,1),new Int32Rect(0,0,1,60001)})try{DesktopCapture.ValidateBounds(size);}catch(ArgumentOutOfRangeException){excessiveSides++;}
  Check(excessiveSides==2,"capture-bound validation rejects either oversized dimension before native capture");
  if(!syntheticOnly) {
  var monitors=DesktopCapture.GetMonitors(); Check(monitors.Count>0&&monitors.All(x=>x.Bounds.Width>0&&x.ScaleX>0),"real monitor enumeration");
  foreach(var m in monitors)Console.WriteLine($"MONITOR {m.Bounds} scale={m.ScaleX},{m.ScaleY}");
  var region=new Int32Rect(monitors[0].Bounds.X,monitors[0].Bounds.Y,17,23); var result=DesktopCapture.CaptureRegion(region);Check(result.Image.PixelWidth==17&&result.Image.PixelHeight==23&&result.Bounds==region,"GDI capture exact 17x23");
  var bytes=new byte[17*23*4];result.Image.CopyPixels(bytes,17*4,0);Check(Enumerable.Range(0,17*23).All(x=>bytes[x*4+3]==255),"GDI alpha opaque on monitor");
  using var hotkey1=new HotkeyService();using var hotkey2=new HotkeyService();bool registered=hotkey1.Register(70,HotkeyService.Ctrl|HotkeyService.Alt,Key.F24,()=>{}); if(registered) {Check(!hotkey2.Register(70,HotkeyService.Ctrl|HotkeyService.Alt,Key.F24,()=>{}),"hotkey conflict detected");hotkey1.Unregister(70);Check(hotkey2.Register(70,HotkeyService.Ctrl|HotkeyService.Alt,Key.F24,()=>{}),"hotkey released for re-registration");} else Console.WriteLine("SKIP F24 hotkey occupied");
  } else Console.WriteLine("SKIP live monitor capture and global hotkey checks (--synthetic)");
  var source=BitmapSource.Create(2,1,96,96,PixelFormats.Bgra32,null,new byte[]{0,0,255,255,0,0,0,0},8);source.Freeze();
  Check(!ClipboardService.TrySetImageAsync(source,()=>false).GetAwaiter().GetResult()&&typeof(ClipboardService).GetField("owner",BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null)==null,"already stale image returns before encoding or creating a native clipboard owner");
  var encoded=((byte[] Png,byte[] Dib))typeof(ClipboardService).GetMethod("EncodeImage",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,new object[]{source})!;
  BitmapSource detachedPng;using(var input=new MemoryStream(encoded.Png))detachedPng=ClipboardService.DecodePng(input);
  var detachedPixels=new byte[8];detachedPng.CopyPixels(detachedPixels,8,0);
  Check(detachedPng.IsFrozen&&detachedPng.PixelWidth==2&&detachedPixels[2]==255&&detachedPixels[3]==255&&detachedPixels[7]==0,"clipboard PNG decode owns normalized pixels after its stream closes");
  var oversizedPng=encoded.Png.ToArray();BinaryPrimitives.WriteUInt32BigEndian(oversizedPng.AsSpan(16,4),60001);
  uint crc=0xffffffff;for(int i=12;i<29;i++){crc^=oversizedPng[i];for(int bit=0;bit<8;bit++)crc=(crc>>1)^((crc&1)!=0?0xedb88320u:0);}
  BinaryPrimitives.WriteUInt32BigEndian(oversizedPng.AsSpan(29,4),~crc);
  bool oversizedRejected=false;try{using var input=new MemoryStream(oversizedPng);ClipboardService.DecodePng(input);}catch(ArgumentException ex)when(ex.Message.Contains("60,000")){oversizedRejected=true;}
  Check(oversizedRejected,"clipboard PNG dimensions are rejected from the header before decoding oversized pixel data");
  TestPngDecodeBuffer(Check);
  Check(encoded.Dib.Length==48 && BitConverter.ToInt32(encoded.Dib,0)==40 && BitConverter.ToInt32(encoded.Dib,4)==2,"DIB header dimensions and exact pixel data");
  Check(encoded.Dib[42]==255 && encoded.Dib[44]==255 && encoded.Dib[45]==255 && encoded.Dib[46]==255,"DIB opaque red and transparent-to-white conversion");
  using(var pngStream=new MemoryStream(encoded.Png)){var decoded=BitmapFrame.Create(pngStream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);Check(decoded.PixelWidth==2&&decoded.PixelHeight==1,"clean PNG round trip");Check(decoded.Metadata==null||!((BitmapMetadata)decoded.Metadata).ContainsQuery("/tEXt"),"PNG no text metadata");}
  tests+=TestClipboardEncoding();
  TestClipboardAlpha(Check);
  if(!syntheticOnly) {
  var monitors=DesktopCapture.GetMonitors();var region=new Int32Rect(monitors[0].Bounds.X,monitors[0].Bounds.Y,17,23);
  int handlesBefore=GetGuiResources(Process.GetCurrentProcess().Handle,0);for(int i=0;i<100;i++)DesktopCapture.CaptureRegion(region);int handlesAfter=GetGuiResources(Process.GetCurrentProcess().Handle,0);Check(handlesBefore==handlesAfter,"100 captures release all GDI handles");
  var times=new double[10];for(int i=0;i<10;i++){var sw=Stopwatch.StartNew();var frame=DesktopCapture.CaptureDesktop();sw.Stop();times[i]=sw.Elapsed.TotalMilliseconds;}Array.Sort(times);Console.WriteLine($"METRIC desktop GDI capture n=10 median={times[5]:F1}ms max={times[9]:F1}ms (excludes overlay/UI)");
  } else Console.WriteLine("SKIP repeated and full-desktop capture (--synthetic)");
  foreach(string change in new[]{"cancel","display","revision"}) {
   var pendingSession=Activator.CreateInstance(sessionType,hidden,null,new object[]{true},null)!;
   sessionType.GetField("Frame",hidden)!.SetValue(pendingSession,new CaptureResult(white,new Int32Rect(-400,-300,800,600)));
   sessionType.GetField("Selection",hidden)!.SetValue(pendingSession,new Int32Rect(-300,-200,200,150));sessionType.GetField("HasSelection",hidden)!.SetValue(pendingSession,true);
   var pendingDocument=new CaptureDocument(new CroppedBitmap(white,new Int32Rect(0,0,200,150)),"合成测试");sessionType.GetField("Document",hidden)!.SetValue(pendingSession,pendingDocument);
   Func<bool>? writeGuard=null;var waiting=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
   sessionType.GetField("CopyImage",hidden)!.SetValue(pendingSession,(Func<BitmapSource,Func<bool>,Task<bool>>)((_,guard)=>{writeGuard=guard;return waiting.Task;}));
   var copying=(Task)sessionType.GetMethod("CopyAsync",hidden)!.Invoke(pendingSession,null)!;bool initiallyCurrent=writeGuard?.Invoke()==true;
   if(change=="cancel")sessionType.GetMethod("Finish",hidden)!.Invoke(pendingSession,new object?[]{false,null,CaptureAction.Edit,null});
   else if(change=="display")sessionType.GetField("DisplayChangedWhileBusy",hidden)!.SetValue(pendingSession,true);
   else pendingDocument.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(0,0),End=new Point(30,30)});
   Check(initiallyCurrent&&writeGuard?.Invoke()==false,"pending selection copy guard invalidates on "+change);waiting.SetResult(false);copying.GetAwaiter().GetResult();
   var pendingCompletion=sessionType.GetField("Completion",hidden)!.GetValue(pendingSession)!;var pendingCompletionTask=(Task)pendingCompletion.GetType().GetProperty("Task")!.GetValue(pendingCompletion)!;if(pendingCompletionTask.IsFaulted)_=pendingCompletionTask.Exception;
  }
  InlineTextRegression.Run(Check);
  Console.WriteLine($"{tests} tests passed"); return 0;
 }
}


