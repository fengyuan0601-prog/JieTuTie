using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Imaging;
using JieTuTie.Ocr;
using JieTuTie.Platform;
using JieTuTie.ScrollCapture;

internal static partial class Program
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly List<string> Results = new();

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        App? app = null;
        try
        {
            // Do not invoke App.Start, Run, Show, hotkeys, clipboard or user settings persistence.
            // These are object/event integration tests, not claims of desktop interaction coverage.
            app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null, new object[] { "浅色" });
            if (args.SequenceEqual(new[] { "--shelf-only" }))
            {
                TestCaptureShelf(app);
                Console.WriteLine($"PASS: {Results.Count} offscreen shelf checks");
                return 0;
            }
            if(args.Contains("--settings-read-only")){TestSettingsReadUi(app);Console.WriteLine($"PASS: {Results.Count} own settings read/recovery checks; no desktop interaction.");return 0;}
            if(args.Contains("--scroll-retry-only")){TestScrollRetryFeedback();Console.WriteLine($"PASS: {Results.Count} own long-capture retry feedback checks; no timer or desktop sampling.");return 0;}
            if(args.Contains("--pin-input-only")){TestPinInputState();Console.WriteLine($"PASS: {Results.Count} own pin input-state checks; no physical input or editor window.");return 0;}
            if(args.Contains("--home-shortcuts-only")){TestHomeShortcutLayout(app);Console.WriteLine($"PASS: {Results.Count} own home shortcut-layout checks; no native input or registration.");return 0;}
            if (args.SequenceEqual(new[] { "--home-v2-only" }))
            {
                TestHomeFirstViewport(app);
                TestHomeShortcutLayout(app);
                TestHomeSessions(app);
                TestUiContrast();
                Console.WriteLine($"PASS: {Results.Count} home layout, history and theme checks without native windows.");
                return 0;
            }
            if(args.Contains("--editor-delete-only")){TestEditorUnavailableDelete();TestEditorTextCancellation();Console.WriteLine($"PASS: {Results.Count} own pending-text delete/cancel checks; no native input or clipboard.");return 0;}
            if(args.Contains("--overlay-drag-keys-only")){TestOverlayDragKeys();return 0;}
            if (args.SequenceEqual(new[] { "--text-card-only" }))
            {
                TestTextCardPlacement();
                TestStaleTextCardActions();
                TestEditorTextCommit();
                TestAnnotationTextInputContrast();
                TestTextEditorLayout();
                TestEditorTextCancellation();
                TestEditorUnavailableDelete();
                TestEditorUnavailableHistory();
                TestInlineTextCard();
                TestInlineTextCancellation();
                Console.WriteLine($"PASS: {Results.Count} editor and overlay text checks without native windows.");
                return 0;
            }
            if (args.SequenceEqual(new[] { "--editor-tools-only" }))
            {
                TestEditorTools();
                TestStyledControls();
                TestEditorViewFit();
                TestSelectionInteraction();
                TestEditorTextCommit();
                TestUiContrast();
                Console.WriteLine($"PASS: {Results.Count} editor layout, tool and selection checks.");
                return 0;
            }
            if (args.SequenceEqual(new[] { "--frame-crop-only" }))
            {
                MeasureFrameSelections();
                TestFrameSelection();
                Console.WriteLine($"PASS: {Results.Count} synthetic frame selection checks.");
                return 0;
            }
            if (args.SequenceEqual(new[] { "--overlay-tools-only" }))
            {
                TestOverlayFirstSelection();
                TestOverlayTools();
                TestInlineTextCard();
                TestInlineTextCancellation();
                TestOverlayHistoryActions();
                TestOverlayDragKeys();
                Console.WriteLine($"PASS: {Results.Count} own overlay layout, commands and text checks.");
                return 0;
            }
            if(args.Contains("--overlay-history-only")){TestOverlayHistoryActions();Console.WriteLine($"PASS: {Results.Count} own overlay history/draft checks; no native input or clipboard.");return 0;}
            var homeRenderOnly=args.FirstOrDefault(a=>a.StartsWith("--home-render-only=",StringComparison.Ordinal));if(homeRenderOnly!=null){RenderHomeEvidence(app,Path.GetFullPath(homeRenderOnly.Substring("--home-render-only=".Length)),false);return 0;}
            var pinInputResource=args.FirstOrDefault(a=>a.StartsWith("--pin-input-resource-only=",StringComparison.Ordinal));if(pinInputResource!=null){RunPinInputResource(Path.GetFullPath(pinInputResource.Substring("--pin-input-resource-only=".Length)));return 0;}
            var scrollRetryRender=args.FirstOrDefault(a=>a.StartsWith("--scroll-retry-render-only=",StringComparison.Ordinal));if(scrollRetryRender!=null){RenderScrollRetryEvidence(Path.GetFullPath(scrollRetryRender.Substring("--scroll-retry-render-only=".Length)));return 0;}
            if(args.Contains("--settings-feedback-only")){TestSettingsFeedback(app);Console.WriteLine($"PASS: {Results.Count} own settings feedback checks; no desktop interaction.");return 0;}
            var settingsFeedbackRender=args.FirstOrDefault(a=>a.StartsWith("--settings-feedback-render-only=",StringComparison.Ordinal));if(settingsFeedbackRender!=null){RenderSettingsFeedbackEvidence(app,Path.GetFullPath(settingsFeedbackRender.Substring("--settings-feedback-render-only=".Length)));return 0;}
            var settingsReadResource=args.FirstOrDefault(a=>a.StartsWith("--settings-read-resource-only=",StringComparison.Ordinal));if(settingsReadResource!=null){RunSettingsReadResource(app,Path.GetFullPath(settingsReadResource.Substring("--settings-read-resource-only=".Length)));return 0;}
            var settingsReadRender=args.FirstOrDefault(a=>a.StartsWith("--settings-read-render-only=",StringComparison.Ordinal));if(settingsReadRender!=null){RenderSettingsReadEvidence(app,Path.GetFullPath(settingsReadRender.Substring("--settings-read-render-only=".Length)));return 0;}
            if (args.SequenceEqual(new[] { "--scroll-controls-only" }))
            {
                TestScrollPreview();
                TestScrollRetryFeedback();
                TestScrollFinishRetainsResult();
                TestScrollFinishWaitsForSample();
                TestScrollDirectSave();
                TestScrollPresentation();
                TestPauseBoundary();
                Console.WriteLine($"PASS: {Results.Count} synthetic scroll control checks without native capture or dialogs.");
                return 0;
            }
            if (args.Length == 1 && args[0].StartsWith("--scroll-content-only=", StringComparison.Ordinal))
            {
                RenderScrollEvidence(Path.GetFullPath(args[0].Substring("--scroll-content-only=".Length)));
                return 0;
            }
            if (args.SequenceEqual(new[] { "--pin-copy-order-only" }))
            {
                TestPinCopyOrder();
                TestPinViewport();
                TestPinPreviewFailure();
                TestPendingClipboardRevisions();
                TestPinLineUpdates();
                Console.WriteLine($"PASS: {Results.Count} unshown pin and revision checks using synthetic monitors and copy callbacks.");
                return 0;
            }
            if(args.Contains("--editor-copy-only")){TestEditorOcrCopy(app);Console.WriteLine($"PASS: {Results.Count} own editor copy lifecycle checks; no clipboard or desktop interaction.");return 0;}
            var editorCopyRender=args.FirstOrDefault(a=>a.StartsWith("--editor-copy-render-only=",StringComparison.Ordinal));if(editorCopyRender!=null){RenderEditorOcrCopyEvidence(app,Path.GetFullPath(editorCopyRender.Substring("--editor-copy-render-only=".Length)));return 0;}
            var editorCopyResource=args.FirstOrDefault(a=>a.StartsWith("--editor-copy-resource-only=",StringComparison.Ordinal));if(editorCopyResource!=null){RunEditorCopyResource(Path.GetFullPath(editorCopyResource.Substring("--editor-copy-resource-only=".Length)));return 0;}
            if(args.Contains("--pin-viewport-only")){TestPinViewport();Console.WriteLine($"PASS: {Results.Count} own pin viewport checks; no desktop interaction.");return 0;}
            var pinViewportRender=args.FirstOrDefault(a=>a.StartsWith("--pin-viewport-render-only=",StringComparison.Ordinal));if(pinViewportRender!=null){RenderPinViewportEvidence(app,Path.GetFullPath(pinViewportRender.Substring("--pin-viewport-render-only=".Length)));return 0;}
            var pinCopyRender=args.FirstOrDefault(a=>a.StartsWith("--pin-copy-render-only=",StringComparison.Ordinal));if(pinCopyRender!=null){RenderPinCopyEvidence(app,Path.GetFullPath(pinCopyRender.Substring("--pin-copy-render-only=".Length)));return 0;}
            if(args.Contains("--ocr-layout-only")){TestOcrReadingOrder(app);Console.WriteLine("PASS: selected own OCR layout checks; no desktop interaction.");return 0;}
            var ocrLayoutRender=args.FirstOrDefault(a=>a.StartsWith("--ocr-layout-render-only=",StringComparison.Ordinal));if(ocrLayoutRender!=null){RenderOcrReadingOrderEvidence(app,Path.GetFullPath(ocrLayoutRender.Substring("--ocr-layout-render-only=".Length)));return 0;}
            if(args.Contains("--annotation-detail-only")){TestAnnotationDetails();Console.WriteLine("PASS: selected own annotation detail checks; no desktop interaction.");return 0;}
            if(args.Contains("--annotation-stack-only")){TestAnnotationStack();Console.WriteLine("PASS: selected own annotation stack checks; no desktop interaction.");return 0;}
            var annotationDetailRender=args.FirstOrDefault(a=>a.StartsWith("--annotation-detail-render-only=",StringComparison.Ordinal));if(annotationDetailRender!=null){RenderAnnotationDetailEvidence(Path.GetFullPath(annotationDetailRender.Substring("--annotation-detail-render-only=".Length)));return 0;}
            if(args.Contains("--ocr-preflight-only")){TestOcrPreflight(app);Console.WriteLine("PASS: selected own OCR preflight checks; no desktop interaction.");return 0;}
            if(args.Contains("--inline-text-card-only")){TestInlineTextCard();TestInlineTextCancellation();Console.WriteLine($"PASS: {Results.Count} own inline text card/cancellation checks; no desktop interaction.");return 0;}
            var inlineTextRender=args.FirstOrDefault(a=>a.StartsWith("--inline-text-render-only=",StringComparison.Ordinal));if(inlineTextRender!=null){RenderInlineTextCardEvidence(Path.GetFullPath(inlineTextRender.Substring("--inline-text-render-only=".Length)));return 0;}
            var inlineTextResource=args.FirstOrDefault(a=>a.StartsWith("--inline-text-resource-only=",StringComparison.Ordinal));if(inlineTextResource!=null){RunInlineTextCardResourceProbe(Path.GetFullPath(inlineTextResource.Substring("--inline-text-resource-only=".Length)));return 0;}
            if(args.Contains("--selection-only")){TestSelectionInteraction();Console.WriteLine("PASS: selected own selection checks; no desktop interaction.");return 0;}
            var selectionRender=args.FirstOrDefault(a=>a.StartsWith("--selection-render-only=",StringComparison.Ordinal));if(selectionRender!=null){RenderSelectionEvidence(Path.GetFullPath(selectionRender.Substring("--selection-render-only=".Length)));return 0;}
            if(args.Contains("--gesture-only")){TestGestureCommit();TestEditorGestureRecovery();TestOverlayGestureRecovery();Console.WriteLine($"PASS: {Results.Count} selected own gesture checks; no desktop interaction.");return 0;}
            var gestureProbe=args.FirstOrDefault(a=>a.StartsWith("--gesture-probe-only=",StringComparison.Ordinal));if(gestureProbe!=null){RunGestureAllocationProbe(Path.GetFullPath(gestureProbe.Substring("--gesture-probe-only=".Length)));return 0;}
            var gestureRender=args.FirstOrDefault(a=>a.StartsWith("--gesture-render-only=",StringComparison.Ordinal));if(gestureRender!=null){RenderGestureEvidence(Path.GetFullPath(gestureRender.Substring("--gesture-render-only=".Length)));return 0;}
            if(args.Contains("--text-layout-only")){TestTextEditorLayout();Console.WriteLine("PASS: selected own text layout checks; no desktop interaction.");return 0;}
            if(args.Contains("--pin-ocr-only")){TestPinOcrFeedback(app);Console.WriteLine("PASS: selected own pin OCR feedback checks; no desktop interaction.");return 0;}
            var textRenderOnly=args.FirstOrDefault(a=>a.StartsWith("--text-render-only=",StringComparison.Ordinal));if(textRenderOnly!=null){RenderTextEditorEvidence(Path.GetFullPath(textRenderOnly.Substring("--text-render-only=".Length)));return 0;}
            var textResourceOnly=args.FirstOrDefault(a=>a.StartsWith("--text-resource-only=",StringComparison.Ordinal));if(textResourceOnly!=null){RunTextEditorResourceProbe(Path.GetFullPath(textResourceOnly.Substring("--text-resource-only=".Length)));return 0;}
            if(args.Contains("--scrollbars-only")){TestThemedScrollBars();Console.WriteLine("PASS: selected own-control scrollbar checks only; no desktop interaction.");return 0;}
            var homeProbeOnly=args.FirstOrDefault(a=>a.StartsWith("--home-resource-only=",StringComparison.Ordinal));if(homeProbeOnly!=null){RunHomeResourceProbe(app,Path.GetFullPath(homeProbeOnly.Substring("--home-resource-only=".Length)));Console.WriteLine("PASS: selected own home resource probe only; integration suite not run.");return 0;}
            var controlsOnly=args.FirstOrDefault(a=>a.StartsWith("--controls-only=",StringComparison.Ordinal));if(controlsOnly!=null){RenderControlGallery(Path.GetFullPath(controlsOnly.Substring("--controls-only=".Length)));return 0;}
            TestSettingsSaveFailure(app);
            TestSettingsValidation(app);
            TestSettingsReadUi(app);
            TestSettingsFeedback(app);
            TestSettingsProtectedSelection();
            TestHomeSessions(app);
            TestHomeFirstViewport(app);
            TestHomeShortcutLayout(app);
            TestPinPreviewFailure();
            TestPinInputState();
            TestUiContrast();
            TestAnnotationTextInputContrast();
            TestTextEditorLayout();
            TestTextCardPlacement();
            TestStaleTextCardActions();
            TestAccessibilityNames(app);
            TestEditorTools();
            TestEditorViewFit();
            TestStyledControls();
            TestThemedScrollBars();
            TestControlFinish();
            TestPinAndScrollViews(app);
            TestPinOcrFeedback(app);
            TestOcrPreflight(app);
            TestOcrReadingOrder(app);
            TestPinCopyOrder();
            TestPinLineUpdates();
            TestEditorOcrCopy(app);
            TestPinViewport();
            TestScrollPreview();
            TestCaptureShelf(app);
            TestScrollRetryFeedback();
            TestEditorInvalidation();
            TestEditorGestureRecovery();
            TestGestureCommit();
            TestSelectionInteraction();
            TestAnnotationDetails();
            TestAnnotationStack();
            TestFrameSelection();
            TestOverlayFirstSelection();
            TestOverlayTools();
            TestInlineTextCard();
            TestInlineTextCancellation();
            TestOverlayHistoryActions();
            TestOverlayDragKeys();
            TestOverlayGestureRecovery();
            TestEditorOcrLifecycle(app);
            TestCropRedactions();
            TestPinSourceAndInvalidation();
            TestSelectorDoesNotDraw();
            TestUncommittedEditorRedaction();
            TestEditorAnnotationLimit();
            TestEditorButtonKeys();
            TestEditorCopyState();
            TestEditorSaveState();
            TestEditorTextCommit();
            TestEditorUnavailableHistory();
            TestEditorUnavailableDelete();
            TestEditorTextCancellation();
            TestPendingClipboardRevisions();
            TestScrollPauseCancelsSample();
            TestScrollPresentation();
            TestPauseBoundary();
            TestScrollFinishRetainsResult();
            TestScrollFinishWaitsForSample();
            TestScrollDirectSave();
            var positional=args.Where(a=>!a.StartsWith("--",StringComparison.Ordinal)).ToArray();
            var scrollRender=args.FirstOrDefault(a=>a.StartsWith("--render-scroll=",StringComparison.Ordinal));if(scrollRender!=null)RenderScrollEvidence(Path.GetFullPath(scrollRender.Substring("--render-scroll=".Length)));
            var resourceOption=args.FirstOrDefault(a=>a.StartsWith("--resource-probe=",StringComparison.Ordinal));
            var homeRender=args.FirstOrDefault(a=>a.StartsWith("--render-home=",StringComparison.Ordinal));if(homeRender!=null)RenderHomeEvidence(app,Path.GetFullPath(homeRender.Substring("--render-home=".Length)));
            var homeResource=args.FirstOrDefault(a=>a.StartsWith("--home-resource-probe=",StringComparison.Ordinal));if(homeResource!=null)RunHomeResourceProbe(app,Path.GetFullPath(homeResource.Substring("--home-resource-probe=".Length)));
            if(resourceOption!=null)RunResourceProbe(Path.GetFullPath(resourceOption.Substring("--resource-probe=".Length)));
            var uiRender=args.FirstOrDefault(a=>a.StartsWith("--render-ui=",StringComparison.Ordinal));
            if(uiRender!=null)RenderUiEvidence(app,Path.GetFullPath(uiRender.Substring("--render-ui=".Length)));
            var surfaces=args.FirstOrDefault(a=>a.StartsWith("--render-surfaces=",StringComparison.Ordinal));
            if(surfaces!=null)RenderSurfaceEvidence(Path.GetFullPath(surfaces.Substring("--render-surfaces=".Length)));
            var settingsRender=args.FirstOrDefault(a=>a.StartsWith("--render-settings=",StringComparison.Ordinal));
            if(settingsRender!=null)RenderSettingsEvidence(app,Path.GetFullPath(settingsRender.Substring("--render-settings=".Length)));
            var ocrRender=args.FirstOrDefault(a=>a.StartsWith("--render-ocr=",StringComparison.Ordinal));
            if(ocrRender!=null)RenderOcrEvidence(app,Path.GetFullPath(ocrRender.Substring("--render-ocr=".Length)));
            if (positional.Length > 1) RenderEditorEvidence(Path.GetFullPath(positional[1]));
            Console.WriteLine($"PASS: {Results.Count} integration assertions; no shown windows, injected desktop input, clipboard access or user-image reads.");
            string report = $"{DateTimeOffset.Now:O}\nOS: {Environment.OSVersion}; .NET: {Environment.Version}\n" + string.Join("\n", Results) + $"\nTotal: {Results.Count} passed\nScope: unshown WPF object/event integration; does not verify physical monitor DPI, IME or real clipboard.\n";
            if (positional.Length > 0)
            {
                string path = Path.GetFullPath(positional[0]);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, report);
            }
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e is TargetInvocationException { InnerException: not null } t ? t.InnerException : e);
            return 1;
        }
        finally { app?.Shutdown(); }
    }

    private static void TestEditorInvalidation()
    {
        var doc = new CaptureDocument(Image(640, 480), "合成测试");
        var editor = new EditorWindow(doc);
        try
        {
            var text = Field<TextBox>(editor, "ocrText");
            var panel = Field<FrameworkElement>(editor, "ocrPanel");
            panel.Visibility = Visibility.Visible;
            void Seed(CancellationTokenSource cancellation)
            {
                Set(editor, "ocrCancel", cancellation);
                Set(editor, "ocrResult", new OcrResult(doc.Revision, "old synthetic text", Array.Empty<OcrLine>()));
                text.Text = "old synthetic text";
            }
            using var c1 = new CancellationTokenSource(); Seed(c1);
            doc.Add(new Annotation { Kind = AnnotationKind.SolidRedaction, Start = new Point(10, 10), End = new Point(100, 80), Color = Colors.Black });
            Check(c1.IsCancellationRequested, "Editor mutation cancels pending OCR");
            Check(FieldOrNull(editor, "ocrResult") is null && text.Text.Length == 0, "Editor redaction immediately clears OCR model and editable text");
            using var c2 = new CancellationTokenSource(); Seed(c2); doc.Undo();
            Check(c2.IsCancellationRequested && text.Text.Length == 0 && FieldOrNull(editor, "ocrResult") is null, "Editor undo invalidates OCR");
            using var c3 = new CancellationTokenSource(); Seed(c3); doc.Redo();
            Check(c3.IsCancellationRequested && text.Text.Length == 0, "Editor redo invalidates OCR");
            using var c4 = new CancellationTokenSource(); Seed(c4); doc.SetCrop(new Rect(20, 20, 200, 150));
            Check(c4.IsCancellationRequested && text.Text.Length == 0, "Editor crop invalidates OCR");
            Check(((Button)FieldOrNull(editor, "undo")!).IsEnabled, "Editor command state follows document changes");
        }
        finally { Set(editor, "ocrCancel", null); editor.Close(); }
    }

    private static void TestSettingsSaveFailure(App app)
    {
        string root=Path.Combine(AppContext.BaseDirectory,"test-output","settings-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        string original=Path.Combine(root,"original.json"),marker=Path.Combine(root,"not-a-directory");File.WriteAllText(original,"{\"Theme\":\"浅色\"}");File.WriteAllText(marker,"keep");
        string oldPath=app.ConfigPath,oldStatus=app.ConfigStatus,oldTheme=app.Settings.Theme;bool remembered=Field<bool>(app,"configLocationRemembered"),attention=app.ConfigNeedsAttention;
        try
        {
            typeof(App).GetProperty(nameof(App.ConfigPath))!.SetValue(app,original);app.Settings.Theme="深色";
            bool failed=false;try{app.SaveSettings(Path.Combine(marker,"settings.json"));}catch(IOException){failed=true;}
            Check(failed&&app.ConfigPath==original&&File.ReadAllText(original)=="{\"Theme\":\"浅色\"}","Settings write failure preserves the previous file and active location");
            string selected=Path.Combine(root,"selected.json");app.SaveSettings(selected);
            Check(app.ConfigPath==selected&&File.Exists(selected)&&app.ConfigStatus.Contains("本次进程")&&File.ReadAllText(original)=="{\"Theme\":\"浅色\"}","Explicit settings location switches only after a successful save and reports session-only use");
        }
        finally
        {
            typeof(App).GetProperty(nameof(App.ConfigPath))!.SetValue(app,oldPath);SetConfigurationFeedback(app,oldStatus,attention);app.Settings.Theme=oldTheme;Set(app,"configLocationRemembered",remembered);
        }
    }

    private static void TestCropRedactions()
    {
        var doc = new CaptureDocument(Image(800, 600), "合成测试");
        doc.SetCrop(new Rect(100, 80, 400, 300));
        doc.Add(new Annotation { Kind = AnnotationKind.SolidRedaction, Start = new Point(120, 100), End = new Point(200, 140), Color = Colors.Black });
        var result = new OcrResult(doc.Revision, "covered\nvisible", new[]
        {
            new OcrLine("covered", new Rect(25, 25, 60, 20), 0.95),
            new OcrLine("visible", new Rect(240, 180, 100, 30), 0.95)
        });
        var safety = typeof(EditorWindow).Assembly.GetType("JieTuTie.OcrSafety")!.GetMethod("ExcludeRedactions")!;
        var filtered = (OcrResult)safety.Invoke(null, new object[] { doc, result })!;
        Check(filtered.Text == "visible" && filtered.Lines.Count == 1, "OcrSafety maps cropped image line bounds back to original redaction coordinates");
        Check(filtered.Revision == doc.Revision && filtered.Lines[0].Bounds == result.Lines[1].Bounds, "OcrSafety preserves revision and crop-local output bounds");
        var flattened = DocumentRenderer.Render(doc);
        Check(flattened.PixelWidth == 400 && flattened.PixelHeight == 300, "OCR/export flattened snapshot uses visible crop pixels");
        Check(IsOpaqueBlack(flattened, 35, 35), "Cropped flattened snapshot contains opaque redaction");
    }

    private static void TestPinSourceAndInvalidation()
    {
        var doc = new CaptureDocument(Image(1600, 900), "合成测试");
        var pin = new PinWindow(doc);
        try
        {
            Set(pin, "scale", 0.25); Invoke(pin, "ResizePin");
            var source = (BitmapSource)Field<Image>(pin, "image").Source;
            Check(source.PixelWidth == 1600 && source.PixelHeight == 900, "Pin viewing scale does not resize its source pixels");
            Check(pin.Width == 404 && pin.Height == 229, "Pin scale changes only view dimensions plus border");
            var rendered = DocumentRenderer.Render(doc);
            Check(rendered.PixelWidth == 1600 && rendered.PixelHeight == 900, "Pin document export remains full resolution at quarter scale");
            using var pending = new CancellationTokenSource();
            Set(pin, "cancellation", pending);
            Set(pin, "ocr", new OcrResult(doc.Revision, "old synthetic text", new[] { new OcrLine("old synthetic text", new Rect(20, 20, 100, 30), 0.9) }));
            Set(pin, "selecting", true); Invoke(pin, "DrawLines");
            Check(Field<Canvas>(pin, "textOverlay").Children.Count == 1, "Pin OCR overlay displays recognized line bounds");
            doc.Add(new Annotation { Kind = AnnotationKind.SolidRedaction, Start = new Point(10, 10), End = new Point(150, 70), Color = Colors.Black });
            Check(pending.IsCancellationRequested && FieldOrNull(pin, "ocr") is null, "Pin redaction cancels OCR and invalidates result");
            Check(!Field<bool>(pin, "selecting") && Field<Canvas>(pin, "textOverlay").Children.Count == 0, "Pin redaction exits text selection and removes old line boxes");
            Check(IsOpaqueBlack((BitmapSource)Field<Image>(pin, "image").Source, 30, 30), "Pin rerenders latest flattened redaction pixels");
        }
        finally { Set(pin, "cancellation", null); pin.Close(); }
    }

    private static void TestSelectorDoesNotDraw()
    {
        var doc = new CaptureDocument(Image(200, 150), "合成测试");
        var editor = new EditorWindow(doc);
        try
        {
            var surface = FieldOrNull(editor, "surface")!;
            Set(editor, "tool", "选择");
            Set(surface, "dragging", true);
            Set(surface, "start", new Point(60, 50));
            Set(surface, "original", null);
            Set(surface, "draft", null);
            // Invoke the existing WPF handler with no presentation source: no desktop input injection.
            Invoke(surface, "Move", surface, new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount));
            Check(FieldOrNull(surface, "draft") is null, "Dragging empty selection creates no fallback shape draft");
            Invoke(surface, "Up", surface, new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left));
            Check(doc.Annotations.Count == 0 && doc.Revision == 0, "Empty selector gesture does not create annotations or revisions");
        }
        finally { editor.Close(); }
    }

    private static void TestScrollPauseCancelsSample()
    {
        var image = Image(128, 128);
        var window = new ScrollWindow(new CaptureResult(image, new Int32Rect(0, 0, 128, 128)));
        try
        {
            var button = Field<Button>(window, "pause");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!(bool)FieldOrNull(window, "paused")!, "Scroll start leaves paused state");
            using var sample = new CancellationTokenSource();
            Set(window, "activeSample", sample);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check((bool)FieldOrNull(window, "paused")! && sample.IsCancellationRequested, "Scroll pause cancels in-flight sample");
            Set(window, "activeSample", null);
        }
        finally { window.Close(); }
    }

    private static void TestUncommittedEditorRedaction()
    {
        var doc = new CaptureDocument(Image(200, 150), "合成测试");
        var editor = new EditorWindow(doc);
        try
        {
            var surface = FieldOrNull(editor, "surface")!;
            var text = Field<TextBox>(editor, "ocrText");
            using var pending = new CancellationTokenSource();
            Set(editor, "ocrCancel", pending);
            Set(editor, "ocrResult", new OcrResult(doc.Revision, "old synthetic text", Array.Empty<OcrLine>()));
            text.Text = "old synthetic text";
            Set(editor, "tool", "遮挡"); Set(surface, "dragging", true); Set(surface, "start", new Point(30, 30));
            Invoke(surface, "Move", surface, new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount));
            Check(FieldOrNull(surface, "draft") is Annotation { Kind: AnnotationKind.SolidRedaction } && doc.Annotations.Count == 0, "Editor redaction is still a draft while dragging");
            Check(pending.IsCancellationRequested && FieldOrNull(editor, "ocrResult") is null && text.Text.Length == 0, "Editor invalidates old OCR as soon as redaction preview appears");
            var guard = editor.GetType().GetMethod("CanRunAction", Private)!;
            Check(!(bool)guard.Invoke(editor, null)! && Field<TextBlock>(editor, "status").Text.Contains("松开"), "Editor blocks output actions while an annotation is uncommitted");
            surface.GetType().GetMethod("CancelGesture")!.Invoke(surface, null);
            Check((bool)guard.Invoke(editor, null)! && doc.Annotations.Count == 0 && doc.Revision == 0, "Cancelling editor gesture discards draft and restores action availability");
        }
        finally { Set(editor, "ocrCancel", null); editor.Close(); }
    }

    private static void TestEditorAnnotationLimit()
    {
        var doc = new CaptureDocument(Image(200, 150), "合成测试");
        for (int i = 0; i < CaptureDocument.MaxAnnotations; i++)
            doc.Add(new Annotation { Kind = AnnotationKind.Rectangle, Start = new Point(10, 10), End = new Point(30, 30) });
        var editor = new EditorWindow(doc);
        try
        {
            var surface = FieldOrNull(editor, "surface")!;
            foreach (var tool in new[] { "编号", "文字", "遮挡" })
            {
                Set(editor, "tool", tool);
                Invoke(surface, "Down", surface, new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
                Check(doc.Annotations.Count == CaptureDocument.MaxAnnotations && !Field<bool>(surface, "dragging") && Field<TextBlock>(editor, "status").Text.Contains("上限"), "Editor refuses " + tool + " at capacity without throwing");
            }
            Set(editor, "tool", "选择");
            Set(surface, "dragging", true); Set(surface, "start", new Point(10, 10)); Set(surface, "original", doc.Annotations.Last());
            Invoke(surface, "Move", surface, new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount));
            Invoke(surface, "Up", surface, new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left));
            Check(doc.Annotations.Count == CaptureDocument.MaxAnnotations && doc.Annotations.Last().Start == new Point(0, 0), "Existing editor objects remain editable at the annotation limit");
        }
        finally { editor.Close(); }
        var textEditorWindow = new EditorWindow(new CaptureDocument(Image(200, 150), "合成测试"));
        try
        {
            var surface = FieldOrNull(textEditorWindow, "surface")!;
            Set(textEditorWindow, "tool", "文字");
            var press = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent };
            Invoke(surface, "Down", surface, press);
            Check(press.Handled && FieldOrNull(textEditorWindow, "editingText") is TextBox, "Text-tool press opens the draft and stays handled so the image viewport cannot take its keyboard focus (VM Q5)");
        }
        finally { textEditorWindow.Close(); }
    }

    private static ScrollWindow SyntheticLongCapture()
    {
        var pixels = new byte[128 * 192 * 4]; new Random(37).NextBytes(pixels);
        for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        BitmapSource Frame(int row)
        {
            var bytes = new byte[128 * 128 * 4]; Array.Copy(pixels, row * 128 * 4, bytes, 0, bytes.Length);
            var bitmap = BitmapSource.Create(128, 128, 96, 96, PixelFormats.Bgra32, null, bytes, 128 * 4); bitmap.Freeze(); return bitmap;
        }
        var window = new ScrollWindow(new CaptureResult(Frame(0), new Int32Rect(0, 0, 128, 128)));
        var stitcher = Field<ScrollStitcher>(window, "stitcher");
        if (stitcher.TryAppend(Frame(32)) != AppendResult.Appended) throw new InvalidOperationException("Synthetic long capture setup failed");
        return window;
    }

    private static void TestScrollFinishRetainsResult()
    {
        var window = SyntheticLongCapture();
        try
        {
            var stitcher = Field<ScrollStitcher>(window, "stitcher");
            var retained = stitcher.Composite;
            Set(window, "OpenEditor", (Func<CaptureDocument, bool>)(_ => false));
            AwaitInProcess(InvokeTask(window, "FinishAsync"));
            Check(!Field<bool>(window, "closed") && Field<bool>(window, "paused") && retained.PixelHeight == 160 && ReferenceEquals(stitcher.Composite, retained), "Rejected editor admission preserves every confirmed long-capture segment");
            Check(Field<Button>(window, "finish").IsEnabled && Field<Button>(window, "pause").IsEnabled && Field<TextBlock>(window, "status").Text.Contains("仍保留"), "Failed long-capture completion remains paused and offers retry");
            Set(window, "OpenEditor", (Func<CaptureDocument, bool>)(_ => throw new InvalidOperationException("synthetic failure")));
            AwaitInProcess(InvokeTask(window, "FinishAsync"));
            Check(!Field<bool>(window, "closed") && ReferenceEquals(stitcher.Composite, retained) && Field<Button>(window, "finish").IsEnabled, "Editor-opening exception also retains the long capture");
            CaptureDocument? opened = null;
            Set(window, "OpenEditor", (Func<CaptureDocument, bool>)(doc => { opened = doc; return true; }));
            AwaitInProcess(InvokeTask(window, "FinishAsync"));
            Check(Field<bool>(window, "closed") && opened?.Height == 160 && ReferenceEquals(opened.Source, retained), "Successful retry transfers the full result before closing long capture");
        }
        finally { window.Close(); }
    }

    private static void TestScrollDirectSave()
    {
        var window = SyntheticLongCapture();
        try
        {
            var retained = Field<ScrollStitcher>(window, "stitcher").Composite;
            int opens = 0;
            Set(window, "OpenEditor", (Func<CaptureDocument, bool>)(_ => { opens++; return false; }));
            Set(window, "SaveImage", (Func<BitmapSource, bool>)(_ => false));
            AwaitInProcess(InvokeTask(window, "SaveAsync"));
            Check(!Field<bool>(window, "closed") && Field<bool>(window, "paused") && Field<TextBlock>(window, "status").Text.Contains("取消"), "Cancelling direct long-capture save keeps the paused result");
            Set(window, "SaveImage", (Func<BitmapSource, bool>)(_ => throw new IOException("synthetic failure")));
            AwaitInProcess(InvokeTask(window, "SaveAsync"));
            Check(!Field<bool>(window, "closed") && Field<Button>(window, "save").IsEnabled && ReferenceEquals(Field<ScrollStitcher>(window, "stitcher").Composite, retained), "Direct-save failure retains every confirmed segment and offers retry");
            BitmapSource? saved = null;
            Set(window, "SaveImage", (Func<BitmapSource, bool>)(image => { saved = image; return true; }));
            AwaitInProcess(InvokeTask(window, "SaveAsync"));
            Check(ReferenceEquals(saved, retained) && saved.PixelHeight == 160 && opens == 0, "Direct save passes the full confirmed pixels without opening an editor");
            Check(!Field<bool>(window, "closed") && Field<bool>(window, "paused") && Field<Button>(window, "pause").IsEnabled && Field<Button>(window, "finish").IsEnabled && Field<TextBlock>(window, "status").Text.Contains("已保存"), "Successful direct save leaves a paused capture available to continue or finish");
            var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var cancellation = new CancellationTokenSource();
            Set(window, "sampleCompletion", pending); Set(window, "activeSample", cancellation);
            int saves = 0;
            Set(window, "SaveImage", (Func<BitmapSource, bool>)(_ => { saves++; return true; }));
            var saving = InvokeTask(window, "SaveAsync");
            Check(!saving.IsCompleted && cancellation.IsCancellationRequested && !Field<Button>(window, "save").IsEnabled && saves == 0, "Direct save cancels and awaits the active sample before output");
            AwaitInProcess(InvokeTask(window, "FinishAsync"));
            pending.SetResult(); AwaitInProcess(saving); Set(window, "activeSample", null);
            Check(saves == 1 && opens == 0 && !Field<bool>(window, "closed"), "Concurrent completion cannot open an editor while direct save is stopping sampling");
        }
        finally { Set(window, "activeSample", null); window.Close(); }
    }

    private static void TestEditorButtonKeys()
    {
        var editor = new EditorWindow(new CaptureDocument(Image(128, 128), "合成测试"));
        try
        {
            int copies = 0;
            Set(editor, "CopyImage", (Func<BitmapSource, Func<bool>, Task<bool>>)((_,_) => { copies++; return Task.FromResult(false); }));
            Set(editor, "tool", "箭头");
            var button = Field<Button>(editor, "undo"); var source = new SyntheticPresentationSource();
            KeyEventArgs KeyFor(Key key, object target) => new(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent, Source = target };
            var enter = KeyFor(Key.Enter, button); Invoke(editor, "OnKey", editor, enter);
            Check(!enter.Handled && copies == 0, "Enter on an editor button remains available for that button and does not copy the image");
            var space = KeyFor(Key.Space, button); Invoke(editor, "OnKey", editor, space);
            Check(!space.Handled && Field<string>(editor, "tool") == "箭头", "Space on an editor button does not reset the annotation tool");
            var choiceEnter = KeyFor(Key.Enter, Field<ComboBox>(editor, "widthChoice")); Invoke(editor, "OnKey", editor, choiceEnter);
            Check(!choiceEnter.Handled && copies == 0, "Enter on the line-width choice does not copy the image");
            var surfaceEnter = KeyFor(Key.Enter, FieldOrNull(editor, "surface")!); Invoke(editor, "OnKey", editor, surfaceEnter);
            Check(surfaceEnter.Handled && copies == 1 && Field<TextBlock>(editor, "status").Text.Contains("重试"), "Enter on the image still copies through the output service and preserves the editor on failure");
        }
        finally { editor.Close(); }
    }

    private sealed class SyntheticPresentationSource : PresentationSource
    {
        public override Visual RootVisual { get; set; } = null!;
        public override bool IsDisposed => false;
        protected override CompositionTarget GetCompositionTargetCore() => null!;
    }

    private static void TestScrollFinishWaitsForSample()
    {
        var window = new ScrollWindow(new CaptureResult(Image(128, 128), new Int32Rect(0, 0, 128, 128)));
        using var cancellation = new CancellationTokenSource();
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int opens = 0;
        try
        {
            Set(window, "activeSample", cancellation); Set(window, "sampleCompletion", pending);
            Set(window, "OpenEditor", (Func<CaptureDocument, bool>)(_ => { opens++; return true; }));
            var finishing = InvokeTask(window, "FinishAsync");
            Check(cancellation.IsCancellationRequested && !finishing.IsCompleted && opens == 0 && !Field<Button>(window, "finish").IsEnabled, "Completion cancels and awaits the active sample without opening the editor early");
            AwaitInProcess(InvokeTask(window, "FinishAsync"));
            pending.SetResult(); AwaitInProcess(finishing);
            Check(opens == 1 && Field<bool>(window, "closed"), "Repeated completion while stopping opens one editor after sampling ends");
        }
        finally { Set(window, "activeSample", null); pending.TrySetResult(); window.Close(); }

        var cancelled = new ScrollWindow(new CaptureResult(Image(128, 128), new Int32Rect(0, 0, 128, 128)));
        var closingSample = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int cancelledOpens = 0;
        try
        {
            Set(cancelled, "sampleCompletion", closingSample);
            Set(cancelled, "OpenEditor", (Func<CaptureDocument, bool>)(_ => { cancelledOpens++; return true; }));
            var finishing = InvokeTask(cancelled, "FinishAsync");
            cancelled.Close(); closingSample.SetResult(); AwaitInProcess(finishing);
            Check(cancelledOpens == 0, "Closing while completion waits prevents a later editor from opening");
        }
        finally { closingSample.TrySetResult(); cancelled.Close(); }
    }

    private static Task InvokeTask(object obj, string method)
    {
        // App.Run normally installs this context; these windows are deliberately never shown.
        var previous = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            return (Task)obj.GetType().GetMethod(method, Private)!.Invoke(obj, null)!;
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }
    private static void AwaitInProcess(Task task,int timeoutSeconds=5)
    {
        if (!task.IsCompleted)
        {
            var dispatcher = Dispatcher.CurrentDispatcher; var frame = new DispatcherFrame();
            var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(timeoutSeconds) };
            timeout.Tick += (_, _) => frame.Continue = false;
            task.ContinueWith(_ => dispatcher.BeginInvoke(() => frame.Continue = false), TaskScheduler.Default);
            timeout.Start(); try { Dispatcher.PushFrame(frame); } finally { timeout.Stop(); }
            if (!task.IsCompleted) throw new TimeoutException("In-process completion did not finish");
        }
        task.GetAwaiter().GetResult();
    }

    private static void RenderEditorEvidence(string directory)
    {
        Directory.CreateDirectory(directory);
        var source = new DrawingVisual();
        using (var dc = source.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 1000, 360));
            void Text(string text, int y) => dc.DrawText(new FormattedText(text, CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight, new Typeface("Microsoft YaHei"), 40, Brushes.Black, 1), new Point(40, y));
            Text("截图贴 中文识别测试", 40);
            Text("JieTuTie OCR 2026 A12345", 125);
            Text("SECRET 987654", 220);
        }
        var bitmap = new RenderTargetBitmap(1000, 360, 96, 96, PixelFormats.Pbgra32); bitmap.Render(source); bitmap.Freeze();
        var doc = new CaptureDocument(bitmap, "自制 OCR 测试图");
        doc.Add(new Annotation { Kind = AnnotationKind.SolidRedaction, Start = new Point(20, 205), End = new Point(970, 295), Color = Colors.Black });
        doc.Add(new Annotation { Kind = AnnotationKind.Rectangle, Start = new Point(25, 30), End = new Point(440, 105), Color = Color.FromRgb(240, 82, 82), StrokeWidth = 3 });
        doc.Add(new Annotation { Kind = AnnotationKind.Arrow, Start = new Point(720, 70), End = new Point(465, 70), Color = Color.FromRgb(72, 91, 193), StrokeWidth = 4 });
        using var service = new OcrService();
        var result = service.RecognizeAsync(DocumentRenderer.Render(doc), doc.Revision, CancellationToken.None).GetAwaiter().GetResult();
        result = result.Excluding(new[] { new Rect(20, 205, 950, 90) });
        foreach (string theme in new[] { "浅色", "深色" })
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null, new object[] { theme });
            var editor = new EditorWindow(doc);
            try
            {
                Set(editor, "ocrResult", result);
                Field<TextBox>(editor, "ocrText").Text = result.Text;
                Field<FrameworkElement>(editor, "ocrPanel").Visibility = Visibility.Visible;
                Invoke(editor, "SetStatus", "识别完成，可查看和修改文字。自制测试图，无用户内容。");
                var content = (FrameworkElement)editor.Content;
                content.Measure(new Size(1150, 780));
                content.Arrange(new Rect(0, 0, 1150, 780));
                content.UpdateLayout();
                var drawing = new DrawingVisual();
                using (var dc = drawing.RenderOpen())
                {
                    dc.DrawRectangle((Brush)Application.Current.Resources["Page"], null, new Rect(0, 0, 1150, 780));
                    dc.DrawRectangle(new VisualBrush(content), null, new Rect(0, 0, 1150, 780));
                }
                var render = new RenderTargetBitmap(1150, 780, 96, 96, PixelFormats.Pbgra32); render.Render(drawing);
                string name = theme == "浅色" ? "editor-light.png" : "editor-dark.png";
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(render));
                using var file = File.Create(Path.Combine(directory, name)); encoder.Save(file);
                Console.WriteLine($"Rendered in-process: {name}");
            }
            finally { editor.Close(); }
        }
        File.WriteAllText(Path.Combine(directory, "RENDER_SCOPE.txt"), "In-process WPF content renders, 1150x780 DIP at 96 DPI. Windows were never shown. Source is a generated 1000x360 Chinese/English OCR sample; side panel text is from real offline inference on the annotated/redacted snapshot. These images do not verify title-bar composition, physical DPI, actual monitor colors, focus or IME.\n");
    }

    private static BitmapSource Image(int width, int height)
    {
        var bytes = new byte[width * height * 4];
        Array.Fill(bytes, (byte)255);
        var result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, bytes, width * 4);
        result.Freeze(); return result;
    }
    private static bool IsOpaqueBlack(BitmapSource image, int x, int y)
    {
        var pixel = new byte[4];
        new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return pixel[0] == 0 && pixel[1] == 0 && pixel[2] == 0 && pixel[3] == 255;
    }
    private static object? FieldOrNull(object obj, string name) => obj.GetType().GetField(name, Private)!.GetValue(obj);
    private static T Field<T>(object obj, string name) => (T)FieldOrNull(obj, name)!;
    private static void Set(object obj, string name, object? value) => obj.GetType().GetField(name, Private)!.SetValue(obj, value);
    private static void Invoke(object obj, string name, params object[] args) => obj.GetType().GetMethod(name, Private)!.Invoke(obj, args);
    private static void Check(bool value, string name)
    {
        if (!value) throw new InvalidOperationException("FAIL: " + name);
        Results.Add("PASS: " + name); Console.WriteLine(Results[^1]);
    }
}
