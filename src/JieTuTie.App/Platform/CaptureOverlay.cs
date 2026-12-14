using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Core;
using JieTuTie.Imaging;
using JieTuTie.ScrollCapture;

namespace JieTuTie.Platform;

/// <summary>One top-level WPF surface per monitor; shared selection always remains in physical desktop coordinates.</summary>
public static partial class CaptureOverlay
{
    private static Session? active;
    public static Task<CaptureResult?> CaptureAsync(bool showActions = true, Func<long, bool>? canAdmit = null)
    {
        if (active != null) throw new InvalidOperationException("正在选择截图区域。");
        var session = new Session(showActions) { CanAdmit = canAdmit ?? (_ => true) }; active = session;
        try { session.Start(); }
        catch { active = null; session.CloseWindows(); throw; }
        return session.Completion.Task;
    }

    private sealed class Session
    {
        internal readonly TaskCompletionSource<CaptureResult?> Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly List<OverlayWindow> Windows = new();
        internal CaptureResult Frame = null!;
        internal Int32Rect Selection;
        internal bool HasSelection, Dragging, Done;
        internal bool Busy;
        internal bool DisplayChangedWhileBusy;
        internal CaptureDocument? Document;
        internal Annotation? Draft, Selected;
        internal string Tool = "区域";
        private Annotation? original;
        private bool resizing;
        private bool moved;
        private bool pointLimitNotified;
        private Point annotationStart;
        private Vector resizeOffset;
        private readonly List<Point> annotationPoints = new();
        internal Color AnnotationColor = Color.FromRgb(240, 82, 82);
        internal string? Message;
        internal Func<BitmapSource, Func<bool>, Task<bool>> CopyImage = ClipboardService.TrySetImageAsync;
        internal Func<long, bool> CanAdmit = _ => true;
        internal readonly bool ShowActions;
        internal Session(bool showActions) => ShowActions = showActions;
        private Point origin;
        private Int32Rect selectionBeforeDrag;
        private bool hadSelectionBeforeDrag;
        private bool preserveClickSelection;
        private IReadOnlyList<Int32Rect> candidates = Array.Empty<Int32Rect>();
        internal void Start()
        {
            // Capture before any overlay exists. User-owned app windows are hidden by the coordinator.
            var monitors = DesktopCapture.GetMonitors(); candidates = DesktopCapture.GetVisibleWindowBounds();
            Frame = DesktopCapture.CaptureRegion(DesktopCapture.Union(monitors.Select(m => m.Bounds)));
            foreach (var monitor in monitors) Windows.Add(new OverlayWindow(this, monitor));
            foreach (var window in Windows) window.Show();
            var cursor = DesktopCapture.GetCursorPosition();
            var focused = Windows.FirstOrDefault(w => DesktopCapture.Contains(w.Monitor.Bounds, cursor)) ?? Windows[0];
            focused.Activate(); focused.Focus(); Hover(cursor);
        }
        private Point Clamp(Point p) => new(Math.Clamp(Math.Round(p.X), Frame.Bounds.X, Frame.Bounds.X + Frame.Bounds.Width), Math.Clamp(Math.Round(p.Y), Frame.Bounds.Y, Frame.Bounds.Y + Frame.Bounds.Height));
        internal void Hover(Point point)
        {
            if (Done || HasSelection || Dragging) return;
            var target = Int32Rect.Empty;
            for (int i = 0; i < candidates.Count; i++)
            {
                var candidate = candidates[i];
                if (DesktopCapture.Contains(candidate, point)) { target = candidate; break; }
            }
            if (target.Width == 0)
            {
                if (Windows.Count == 0) return;
                target = Windows[0].Monitor.Bounds;
                foreach (var window in Windows)
                    if (DesktopCapture.Contains(window.Monitor.Bounds, point)) { target = window.Monitor.Bounds; break; }
            }
            if (Selection == target) return;
            Selection = target;
            Refresh();
        }
        internal void Begin(Point point)
        {
            if (Document != null) { try{BeginAnnotation(point);}catch(Exception ex)when(ex is ArgumentException or InvalidOperationException){Message="标注未能提交："+ex.Message;Refresh();} return; }
            if (Done || Busy || Dragging) return;selectionBeforeDrag=Selection;hadSelectionBeforeDrag=HasSelection;preserveClickSelection = HasSelection && DesktopCapture.Contains(Selection, point);
            origin = Clamp(point); Dragging = true; HasSelection = false; Refresh();
        }
        internal void Move(Point point)
        {
            if (Document != null) { MoveAnnotation(point); return; }
            if (!Dragging) { Hover(point); return; }
            var p = Clamp(point);
            if ((p - origin).Length < 3 && !HasSelection) return;
            HasSelection = true;
            Selection = new Int32Rect((int)Math.Min(origin.X, p.X), (int)Math.Min(origin.Y, p.Y), Math.Max(1, (int)Math.Abs(p.X - origin.X)), Math.Max(1, (int)Math.Abs(p.Y - origin.Y)));
            Refresh();
        }
        internal void End(Point point)
        {
            if (Document != null) { EndAnnotation(point); return; }
            if (!Dragging) return; Move(point); Dragging = false;
            if (!HasSelection && !preserveClickSelection) Hover(point);
            HasSelection = true; Refresh();
        }
        internal void CancelGesture()
        {
            if(Done||!Dragging)return;
            Dragging=false;
            if(Document==null){Selection=selectionBeforeDrag;HasSelection=hadSelectionBeforeDrag;}
            else{Draft=null;Selected=original;original=null;annotationPoints.Clear();}
            Message="当前拖动已取消，可继续操作。";Refresh();
        }
        internal bool CanEditSelection => !Done && !Busy && !Dragging && HasSelection;
        internal bool CanApplyHistory(bool redo)
            => CanEditSelection && (redo ? Document?.CanRedo : Document?.CanUndo) == true;

        internal void ApplyHistory(bool redo)
        {
            if (!CanApplyHistory(redo) || !CommitTextEditors()) return;
            if (redo) Document!.Redo();
            else Document!.Undo();
            Selected = null;
            Refresh();
        }

        internal void HandleKey(KeyEventArgs e, ModifierKeys modifiers, IInputElement? focused)
        {
            if (Done || Busy || focused is TextBox) return;
            bool control = (modifiers & ModifierKeys.Control) != 0;
            if (Dragging)
            {
                if (e.Key == Key.Escape && Document != null)
                {
                    e.Handled = true;
                    CancelGesture();
                    foreach (var window in Windows)
                        if (window.IsMouseCaptured) window.ReleaseMouseCapture();
                    return;
                }

                if (e.Key is Key.Enter or Key.Delete or
                    Key.Left or Key.Right or
                    Key.Up or Key.Down ||
                    (control && e.Key is (Key.C or Key.S or
                        Key.T or Key.Z or Key.Y)))
                {
                    e.Handled = true;
                    Message = "请先完成当前拖动，或按 Esc 取消。";
                    Refresh();
                    return;
                }
            }
            if (e.Key is Key.LeftCtrl or Key.RightCtrl) return;
            if (control && e.Key is Key.Z or Key.Y)
            {
                e.Handled = true;
                ApplyHistory(e.Key == Key.Y);
                return;
            }
            if (!CommitTextEditors()) { e.Handled = true; return; }
            if (Document != null && e.Key == Key.Escape && Tool != "选择") { e.Handled = true; SetTool("选择"); return; }
            if (e.Key == Key.Escape) { e.Handled = true; Finish(false); return; }
            if (e.Key == Key.Enter && focused is not Button) { e.Handled = true; if (ShowActions && HasSelection) _ = CopyAsync(); else if (!ShowActions) RequestScroll(); return; }
            if (ShowActions && e.Key == Key.C && control) { e.Handled = true; _ = CopyAsync(); return; }
            if (ShowActions && e.Key == Key.T && control && HasSelection) { e.Handled = true; RequestPin(); return; }
            if (ShowActions && e.Key == Key.S && control && HasSelection) { e.Handled = true; (Window.GetWindow(e.OriginalSource as DependencyObject) as OverlayWindow ?? Windows.FirstOrDefault())?.SaveSelection(); return; }
            if (Document != null && e.Key == Key.Delete && Selected != null) { e.Handled = true; Document.Delete(Selected.Id); Selected = null; Refresh(); return; }
            if (Document != null) return;
            int dx = e.Key == Key.Left ? -1 : e.Key == Key.Right ? 1 : 0;
            int dy = e.Key == Key.Up ? -1 : e.Key == Key.Down ? 1 : 0;
            if (dx == 0 && dy == 0 || Selection.Width <= 0) return;
            HasSelection = true; e.Handled = true;
            var r = Selection;
            if ((modifiers & ModifierKeys.Shift) != 0)
                Selection = new(r.X, r.Y, Math.Clamp(r.Width + dx, 1, Frame.Bounds.X + Frame.Bounds.Width - r.X), Math.Clamp(r.Height + dy, 1, Frame.Bounds.Y + Frame.Bounds.Height - r.Y));
            else
                Selection = new(Math.Clamp(r.X + dx, Frame.Bounds.X, Frame.Bounds.X + Frame.Bounds.Width - r.Width), Math.Clamp(r.Y + dy, Frame.Bounds.Y, Frame.Bounds.Y + Frame.Bounds.Height - r.Height), r.Width, r.Height);
            Refresh();
        }
        private BitmapSource CaptureSource()
        {
            var crop = DesktopCapture.Intersect(Selection, Frame.Bounds);
            if (crop.Width <= 0 || crop.Height <= 0) throw new InvalidOperationException("截图区域为空。");
            // Session.Start receives a metadata-free, independent DIB snapshot from
            // DesktopCapture. Only that complete immutable frame can be shared.
            var source = Frame.Image;
            if (crop == Frame.Bounds && source.IsFrozen && source.Format == PixelFormats.Bgra32 &&
                source.PixelWidth == crop.Width && source.PixelHeight == crop.Height &&
                source.DpiX == 96 && source.DpiY == 96 && source is not (CroppedBitmap or BitmapFrame))
                return source;
            return ImageIO.DetachPixels(source, new Int32Rect(crop.X - Frame.Bounds.X, crop.Y - Frame.Bounds.Y, crop.Width, crop.Height));
        }
        internal CaptureResult Snapshot(CaptureAction action)
        {
            var crop = DesktopCapture.Intersect(Selection, Frame.Bounds);
            var image = Document == null ? CaptureSource() : DocumentRenderer.Render(Document);
            return new CaptureResult(image, crop, action, Document);
        }
        internal void SetTool(string tool)
        {
            if (Done || Busy || !HasSelection) return;
            if(!CommitTextEditors())return;
            Document ??= new CaptureDocument(CaptureSource(), "截图");
            Tool = tool; Draft = null; original = null; Dragging = false; Selected = null;
            Message = tool == "文字" ? "点击选区输入文字；点击工具条提交。" : tool=="画笔"?"点击画点，拖动绘制笔迹；选择可移动或调整标注。":"直接在选区内标注；选择可移动标注，Ctrl+Z / Ctrl+Y 撤销 / 重做。";
            Refresh();
        }
        internal Point DocumentPoint(Point physical) => new(Math.Clamp(physical.X - Selection.X, 0, Selection.Width), Math.Clamp(physical.Y - Selection.Y, 0, Selection.Height));
        internal void SetColor(Color color)
        {
            if (!CanEditSelection || !CommitTextEditors()) return;
            AnnotationColor=color;
            if (Document != null && Selected != null && Document.Annotations.FirstOrDefault(a => a.Id == Selected.Id) is { } current)
            {
                Document.Replace(current with { Color = color });
                Selected = Document.Annotations.FirstOrDefault(a => a.Id == current.Id);
            }
            Refresh();
        }
        internal void CommitText(Point physical, string text, Annotation? existing = null)
        {
            if (Document == null) return;
            if (existing != null)
            {
                if (string.IsNullOrWhiteSpace(text)) Document.Delete(existing.Id);
                else if (Document.Annotations.FirstOrDefault(a => a.Id == existing.Id) is { } current)
                    Document.Replace(current with { Text = text });
                if (Selected?.Id == existing.Id) Selected = Document.Annotations.FirstOrDefault(a => a.Id == existing.Id);
            }
            else if (!string.IsNullOrWhiteSpace(text))
            {
                var p = DocumentPoint(physical);
                Document.Add(new Annotation { Kind = AnnotationKind.Text, Start = p, End = p, Text = text, Color = AnnotationColor, FontSize = 24 });
            }
            Refresh();
        }
        internal bool CommitTextEditors()
        {
            foreach(var window in Windows)if(!window.CommitTextEditor())return false;
            return true;
        }
        private void BeginAnnotation(Point physical)
        {
            if (Done || Busy || Dragging || Document == null || Tool == "文字") return;
            if (Tool != "选择" && Document.Annotations.Count >= CaptureDocument.MaxAnnotations) { Message="已达到 1,000 个标注上限；请先删除部分标注。"; Refresh(); return; }
            annotationStart = DocumentPoint(physical); annotationPoints.Clear(); annotationPoints.Add(annotationStart); Draft = null; original = null; resizing = false; moved = false;pointLimitNotified=false;
            if (Tool == "编号") { int n=Document.Annotations.Where(a=>a.Kind==AnnotationKind.Number).Select(a=>a.Number).DefaultIfEmpty().Max()+1; Document.Add(new Annotation{Kind=AnnotationKind.Number,Start=annotationStart,End=annotationStart,Color=AnnotationColor,Number=n}); Refresh(); return; }
            if (Tool == "选择")
            {
                var monitor=Windows.FirstOrDefault(window=>DesktopCapture.Contains(window.Monitor.Bounds,physical))?.Monitor;
                double sx=1/(monitor?.ScaleX??1),sy=1/(monitor?.ScaleY??1);resizeOffset=default;
                if(Selected!=null){resizing=SelectionChrome.HitHandle(Selected,annotationStart,sx,sy);if(resizing)resizeOffset=Selected.Bounds.BottomRight-annotationStart;}
                if(!resizing)Selected=DocumentRenderer.HitTest(Document,annotationStart,8/Math.Min(sx,sy));original=Selected;
            }
            Dragging = true;if(Tool=="画笔")MoveAnnotation(physical);else Refresh();
        }
        private void MoveAnnotation(Point physical)
        {
            if (!Dragging || Document == null) return;
            var p = DocumentPoint(physical);
            moved |= (p - annotationStart).Length >= 0.5;
            if (!moved && Tool == "选择") return;
            if (Tool == "选择")
            {
                Draft = AnnotationGesture.Transform(original, annotationStart, p, resizing, resizeOffset);
                Selected = Draft ?? original;
            }
            else
            {
                Draft = AnnotationGesture.Shape(Tool, annotationStart, p, AnnotationColor, 3, annotationPoints, Draft, ref pointLimitNotified, out var warning);
                if (warning != null) Message = warning;
            }
            Refresh();
        }
        private void EndAnnotation(Point physical)
        {
            if (!Dragging || Document == null) return;
            try
            {
                MoveAnnotation(physical);Dragging=false;
                if (Draft != null) Selected = AnnotationGesture.Commit(Document, Draft, original != null);
            }
            catch(Exception ex)when(ex is ArgumentException or InvalidOperationException){Selected=original;Message="标注未能提交："+ex.Message;}
            finally{Dragging=false;Draft=null;original=null;annotationPoints.Clear();Refresh();}
        }
        internal async Task CopyAsync()
        {
            if (Done || Busy || !HasSelection) return;
            if (Dragging) { Message="请先松开鼠标完成当前标注，再复制。"; Refresh(); return; }
            if(!CommitTextEditors())return;
            Busy = true; Message = null; Refresh();
            try
            {
                var result = Snapshot(CaptureAction.Copied);
                var document=Document;long revision=document?.Revision??0;
                bool Current()=>!Done&&!DisplayChangedWhileBusy&&ReferenceEquals(Document,document)&&(document?.Revision??0)==revision;
                if (await CopyImage(result.Image,Current)) Finish(true, null, CaptureAction.Copied, result);
                else Message = "未能复制到剪贴板，选区仍保留。请重试或进入标注后保存。";
            }
            catch (Exception ex) { Message = "复制失败：" + ex.Message; }
            finally { Busy = false; if (!Done && DisplayChangedWhileBusy) Finish(false, new InvalidOperationException("显示器布局已改变，请重新截图。")); else if (!Done) Refresh(); }
        }
        internal void RequestPin()
        {
            if (Done || Busy || !HasSelection) return;
            if (Dragging) { Message="请先松开鼠标完成当前标注，再贴图。"; Refresh(); return; }
            if(!CommitTextEditors())return;
            Finish(true, null, CaptureAction.Pin);
        }
        internal void RequestScroll()
        {
            if (Done || Busy || !HasSelection) return;
            if (Dragging) { Message="请先松开鼠标完成当前操作。"; Refresh(); return; }
            if(!CommitTextEditors())return;
            if (Document?.Annotations.Count > 0) { Message="长截图需从未标注的选区开始；请撤销标注或重新选择区域。"; Refresh(); return; }
            try { ScrollStitcher.ValidateInitialSize(Selection.Width, Selection.Height); }
            catch (ArgumentException ex) { Message=ex.Message; Refresh(); return; }
            Finish(true, null, CaptureAction.Scroll);
        }
        internal void Finish(bool accept, Exception? error = null, CaptureAction action = CaptureAction.Edit, CaptureResult? snapshot = null)
        {
            if (Done) return;
            if(accept&&!CommitTextEditors())return;
            if (accept && Dragging) { Message="请先松开鼠标完成当前标注。"; Refresh(); return; }
            if (accept && (action is CaptureAction.Edit or CaptureAction.Pin) && !CanAdmit((long)Selection.Width*Selection.Height*4))
            { Message="当前打开的图片已达到内存预算；选区和标注仍保留，可先复制、保存或关闭部分图片后重试。"; Refresh(); return; }
            CaptureResult? result = null;
            if (accept && Selection.Width > 0 && Selection.Height > 0)
            {
                try { result = snapshot ?? Snapshot(action); }
                catch (Exception ex) { Message="无法完成截图，选区和标注仍保留："+ex.Message; Refresh(); return; }
            }
            Done = true; CloseWindows(); active = null;
            if (error != null) Completion.TrySetException(error); else Completion.TrySetResult(result);
        }
        internal void CloseWindows() { Done = true; foreach (var window in Windows.ToArray()) window.Close(); Windows.Clear(); }
        internal void Refresh() { foreach (var window in Windows) { window.Surface.InvalidateVisual(); window.UpdateToolbar(); } }
    }

    private sealed partial class OverlayWindow : Window
    {
        internal readonly MonitorInfo Monitor;
        internal readonly OverlaySurface Surface;
        private readonly Session session;
        private HwndSource? hwndSource;
        private bool positioned;
        private readonly Canvas toolbarLayer = new();
        private readonly Border toolbar;
        private readonly WrapPanel buttons;
        private readonly Dictionary<string, Button> toolButtons = new();
        private readonly TextBlock selectionSize;
        private TextBox? textEditor;
        private Func<string?> ChooseSavePath;
        private Action<BitmapSource,string> WriteImage=ImageIO.Save;
        internal OverlayWindow(Session session, MonitorInfo monitor)
        {
            this.session = session; Monitor = monitor;ChooseSavePath=ChooseSelectionPath;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual; Left = monitor.Bounds.X / monitor.ScaleX; Top = monitor.Bounds.Y / monitor.ScaleY;
            Width = monitor.Bounds.Width / monitor.ScaleX; Height = monitor.Bounds.Height / monitor.ScaleY;
            Background = Brushes.Black; Cursor = Cursors.Cross; Title = "截图钉 · 选择区域"; Focusable = true;
            var image = new CroppedBitmap(session.Frame.Image, new Int32Rect(monitor.Bounds.X - session.Frame.Bounds.X, monitor.Bounds.Y - session.Frame.Bounds.Y, monitor.Bounds.Width, monitor.Bounds.Height)); image.Freeze();
            Surface = new OverlaySurface(session, monitor, image);
            // The canvas arranges the border at its desired size. Reserve both the
            // padding and border here, so placement and wrapping use the same width.
            double outer = Math.Clamp(monitor.WorkArea.Width / monitor.ScaleX - 16, 100, 664);
            double inner = outer - 14;
            buttons = new WrapPanel { Width = inner };
            actions = new(CreateActions);
            selectionSize = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 2, 0, 2), Foreground = Brushes.DimGray, ToolTip = "所选区域的像素尺寸，预览缩放不改变导出像素。" };
            if (Application.Current?.Resources["Muted"] is Brush) selectionSize.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            toolbar = new Border { Width = outer, Background = Brushes.White, BorderBrush = Brushes.LightGray,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(6),
                Child = buttons, Visibility = Visibility.Collapsed };
            if(Application.Current?.Resources["Card"] is Brush){toolbar.SetResourceReference(Border.BackgroundProperty,"Card");toolbar.SetResourceReference(Border.BorderBrushProperty,"Line");}
            toolbarLayer.Children.Add(toolbar);
            var grid = new Grid(); grid.Children.Add(Surface); grid.Children.Add(toolbarLayer); Content = grid;grid.SizeChanged+=(_,_)=>UpdateTextEditorLayout();
            SourceInitialized += (_, _) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                NativeMethods.SetWindowPos(hwnd, new IntPtr(-1), monitor.Bounds.X, monitor.Bounds.Y, monitor.Bounds.Width, monitor.Bounds.Height, 0x0010);
                hwndSource = HwndSource.FromHwnd(hwnd); hwndSource?.AddHook(WndProc); positioned = true;
            };
            PreviewKeyDown += (_, e) => session.HandleKey(e, Keyboard.Modifiers, Keyboard.FocusedElement);
            MouseLeftButtonDown += (_, e) =>
            {
                if(session.Document != null && !DesktopCapture.Contains(session.Selection,DesktopCapture.GetCursorPosition())) { session.Selected=null;session.Refresh();e.Handled=true;return; }
                if (session.Document != null && session.Tool == "文字") { ShowTextEditor(DesktopCapture.GetCursorPosition()); e.Handled = true; return; }
                if (session.Document != null && session.Tool == "选择" && e.ClickCount > 1) { var existing=DocumentRenderer.HitTest(session.Document,session.DocumentPoint(DesktopCapture.GetCursorPosition()),8); if(existing?.Kind==AnnotationKind.Text) { ShowTextEditor(new Point(session.Selection.X+existing.Start.X,session.Selection.Y+existing.Start.Y), existing);e.Handled=true;return;} }
                if (session.Document == null && e.ClickCount > 1 && session.HasSelection) { if(session.ShowActions)session.Finish(true);else session.RequestScroll(); return; }
                Activate(); Focus(); session.Begin(DesktopCapture.GetCursorPosition()); if(session.Dragging)CaptureMouse(); e.Handled = true;
            };
            MouseMove += (_, _) => session.Move(DesktopCapture.GetCursorPosition());
            MouseLeftButtonUp += (_, e) => { session.End(DesktopCapture.GetCursorPosition()); ReleaseMouseCapture(); e.Handled = true; };
            LostMouseCapture += (_, _) => session.CancelGesture();
            MouseRightButtonDown += (_, _) => session.Finish(false);
            Closed += (_, _) => { RemoveTextEditor();hwndSource?.RemoveHook(WndProc); if (!session.Done) session.Finish(false); };
        }
        private readonly Lazy<(Button Undo, Button Redo, Button Red, Button Dark)> actions;

        private (Button, Button, Button, Button) CreateActions()
        {
            double inner = buttons.Width;
            Button Add(string label, string hint, Action action, bool cancel = false)
            {
                var b = Ui.Button(label, () => { if (cancel || session.CanEditSelection) action(); }, hint, label == "复制");
                Ui.Describe(b, label, hint);
                b.FontSize = 13;
                b.MinHeight = b.Height = 32;
                b.Margin = new Thickness(2);
                b.Padding = new Thickness(4, 1, 4, 1);
                b.MinWidth = Math.Max(38, Math.Floor((inner - 144) / 10) - 4) + 14 * Math.Max(0, label.Length - 2);
                buttons.Children.Add(b);
                return b;
            }
            foreach (string name in new[] { "选择", "矩形", "椭圆", "箭头", "画笔", "文字", "编号", "高亮", "马赛克", "遮挡" })
            {
                var button = toolButtons[name] = Add(name, name == "马赛克" ? "马赛克仅为视觉效果，隐藏敏感内容请使用实色遮挡" : "在选区直接使用" + name, () => session.SetTool(name));
                button.MinWidth = Math.Max(name.Length * 13 + 10, Math.Floor(inner / 10) - 4);
            }
            Button Ink(string label, Color color)
            {
                var button = Add(label, "标注颜色 · " + label + "色", () => session.SetColor(color));
                button.Tag = new SolidColorBrush(color);
                button.SetResourceReference(ContentControl.ContentTemplateProperty, "InkSample");
                return button;
            }
            var redInk = Ink("红", Color.FromRgb(240, 82, 82));
            var darkInk = Ink("黑", Color.FromRgb(23, 35, 61));
            var undoHistory = Add("撤销", "撤销 (Ctrl+Z)", () => session.ApplyHistory(false));
            var redoHistory = Add("重做", "重做 (Ctrl+Y)", () => session.ApplyHistory(true));
            ToolTipService.SetShowOnDisabled(undoHistory,true);ToolTipService.SetShowOnDisabled(redoHistory,true);
            Add("更多编辑", "进入完整编辑器", () => session.Finish(true));
            Add("长截图", "从未标注的选区开始纵向长截图", session.RequestScroll);
            Add("保存", "另存为 (Ctrl+S)", SaveSelection);
            Add("复制", "复制合成选区 (Ctrl+C / Enter)", () => _ = session.CopyAsync());
            Add("贴图", "贴到桌面 (Ctrl+T)", session.RequestPin);
            Add("取消", "取消截图 (Esc)", () => session.Finish(false), cancel: true);
            buttons.Children.Add(selectionSize);
            return (undoHistory, redoHistory, redInk, darkInk);
        }

        private void UpdateHistoryAction(Button button,bool redo)
        {
            bool available=session.CanApplyHistory(redo);button.IsEnabled=available;string action=redo?"重做":"撤销";
            string help=session.Done?"本次截图已结束。":session.Busy?"正在输出，请稍候再操作。":session.Dragging?"请先完成当前拖动，或按 Esc 取消。":available?(redo?"Ctrl+Y · 重做一步；文字输入会先尝试提交。":"Ctrl+Z · 撤销一步；文字输入会先尝试提交。"):"当前没有可"+action+"的标注；未完成文字仍保留，可在输入框中编辑或取消。";
            button.ToolTip=help;Ui.Describe(button,action+"选区标注",help);AutomationProperties.SetItemStatus(button,available?"可"+action+"选区标注":"当前不可"+action+"："+help);
        }
        internal void UpdateToolbar()
        {
            var r = session.Selection;
            OverlayWindow? host = null;
            long largest = 0;
            if (session.ShowActions && session.HasSelection && !session.Dragging)
            {
                foreach (var window in session.Windows)
                {
                    var intersection = DesktopCapture.Intersect(r, window.Monitor.Bounds);
                    long area = (long)intersection.Width * intersection.Height;
                    if (area <= largest) continue;
                    largest = area;
                    host = window;
                }
            }
            // Selection drags and long-capture mode need only the image surface.
            // Retain the actual controls once created so their state survives a cancelled drag.
            if (host != this && !actions.IsValueCreated) { UpdateTextEditorLayout(); return; }
            var (undoHistory, redoHistory, redInk, darkInk) = actions.Value;
            UpdateHistoryAction(undoHistory, false);
            UpdateHistoryAction(redoHistory, true);
            toolbar.Visibility = host == this ? Visibility.Visible : Visibility.Collapsed;
            toolbar.IsEnabled = !session.Busy;
            if (host == this)
            {
                selectionSize.Text = $"{r.Width:N0} × {r.Height:N0} px";
                AutomationProperties.SetName(selectionSize, "选区尺寸 " + selectionSize.Text);
                foreach (var (tool, button) in toolButtons)
                {
                    Ui.Select(button, tool == session.Tool);
                    if (tool != session.Tool) button.BorderBrush = Brushes.Transparent;
                }
                Ui.Select(redInk, ((SolidColorBrush)redInk.Tag).Color == session.AnnotationColor);
                Ui.Select(darkInk, ((SolidColorBrush)darkInk.Tag).Color == session.AnnotationColor);
                toolbar.Measure(new Size(toolbar.Width, double.PositiveInfinity));
                var pos = ToolbarPosition(r, Monitor, toolbar.Width, toolbar.DesiredSize.Height);
                Canvas.SetLeft(toolbar, pos.X);
                Canvas.SetTop(toolbar, pos.Y);
            }
            UpdateTextEditorLayout();
        }
        internal bool ShowsToolbar=>toolbar.Visibility==Visibility.Visible;
        private string? ChooseSelectionPath()
        {
            var dialog=new Microsoft.Win32.SaveFileDialog { DefaultDirectory=Ui.ImageFolder, Title="另存为图像", Filter="PNG 图像|*.png|JPEG 图像|*.jpg", DefaultExt=".png", FileName="截图钉-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".png", OverwritePrompt=true };
            return dialog.ShowDialog(this)==true?dialog.FileName:null;
        }
        internal void SaveSelection()
        {
            if(session.Done||session.Busy)return;
            if(session.Dragging){session.Message="请先松开鼠标完成当前标注，再保存。";session.Refresh();return;}
            if(!CommitTextEditor()||!session.CommitTextEditors())return;
            try { var path=ChooseSavePath();if(path==null){session.Message="保存已取消，选区与标注仍保留。";session.Refresh();return;}var snapshot=session.Snapshot(CaptureAction.Saved); WriteImage(snapshot.Image,path);session.Finish(true,null,CaptureAction.Saved,snapshot); }
            catch(Exception ex) { session.Message="保存失败："+ex.Message;session.Refresh(); }
        }
        private IntPtr WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (positioned && (message == 0x007E || message == 0x02E0))
            {
                if (session.Busy) session.DisplayChangedWhileBusy = true;
                else Dispatcher.BeginInvoke(() => session.Finish(false, new InvalidOperationException("显示器布局已改变，请重新截图。")));
            }
            return IntPtr.Zero;
        }
    }

    /// <summary>Position the toolbar in monitor-local DIPs, clamped to its visible work area.</summary>
    public static Point ToolbarPosition(Int32Rect selection, MonitorInfo monitor, double width, double height)
    {
        double sx = monitor.ScaleX, sy = monitor.ScaleY;
        double minX = (monitor.WorkArea.X - monitor.Bounds.X) / sx, minY = (monitor.WorkArea.Y - monitor.Bounds.Y) / sy;
        double maxX = minX + monitor.WorkArea.Width / sx, maxY = minY + monitor.WorkArea.Height / sy;
        double x = (selection.X - monitor.Bounds.X) / sx;
        double below = (selection.Y + (long)selection.Height - monitor.Bounds.Y) / sy + 8;
        double above = (selection.Y - monitor.Bounds.Y) / sy - height - 8;
        double y = below + height <= maxY ? below : above;
        return new Point(Math.Clamp(x, minX, Math.Max(minX, maxX - width)), Math.Clamp(y, minY, Math.Max(minY, maxY - height)));
    }

    private sealed class OverlaySurface : FrameworkElement
    {
        private readonly Session session; private readonly MonitorInfo monitor; private readonly BitmapSource image;
        internal OverlaySurface(Session session, MonitorInfo monitor, BitmapSource image) { this.session = session; this.monitor = monitor; this.image = image; }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc); if (ActualWidth <= 0 || ActualHeight <= 0) return;
            dc.DrawImage(image, new Rect(0, 0, ActualWidth, ActualHeight));
            double sx = ActualWidth / monitor.Bounds.Width, sy = ActualHeight / monitor.Bounds.Height;
            var selected = DesktopCapture.Intersect(session.Selection, monitor.Bounds);
            var dim = new SolidColorBrush(Color.FromArgb(135, 7, 14, 30));
            if (selected.Width <= 0 || selected.Height <= 0) dc.DrawRectangle(dim, null, new Rect(0, 0, ActualWidth, ActualHeight));
            else
            {
                double x = (selected.X - monitor.Bounds.X) * sx, y = (selected.Y - monitor.Bounds.Y) * sy, w = selected.Width * sx, h = selected.Height * sy;
                dc.DrawRectangle(dim, null, new Rect(0, 0, ActualWidth, y)); dc.DrawRectangle(dim, null, new Rect(0, y + h, ActualWidth, Math.Max(0, ActualHeight - y - h)));
                dc.DrawRectangle(dim, null, new Rect(0, y, x, h)); dc.DrawRectangle(dim, null, new Rect(x + w, y, Math.Max(0, ActualWidth - x - w), h));
                var r = session.Selection;
                if (session.Document != null)
                {
                    dc.PushClip(new RectangleGeometry(new Rect(x,y,w,h)));
                    dc.PushTransform(new MatrixTransform(sx,0,0,sy,(r.X-monitor.Bounds.X)*sx,(r.Y-monitor.Bounds.Y)*sy));
                    DocumentRenderer.Draw(dc,session.Document,session.Draft);
                    if(session.Selected!=null)SelectionChrome.DrawSelection(dc,session.Selected,sx,sy);
                    dc.Pop();dc.Pop();
                }
                dc.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)));
                dc.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromRgb(116, 133, 246)), 2), new Rect((r.X - monitor.Bounds.X) * sx, (r.Y - monitor.Bounds.Y) * sy, r.Width * sx, r.Height * sy)); dc.Pop();
                if(!session.Windows.Any(window=>ReferenceEquals(window.Surface,this)&&window.ShowsToolbar))DrawLabel(dc, $"{r.Width} × {r.Height} px", Math.Clamp(x + 8, 8, Math.Max(8, ActualWidth - 180)), Math.Clamp(y - 34, 8, Math.Max(8, ActualHeight - 40)), 160);
            }
            var hint = session.Message ?? (session.HasSelection ? (session.ShowActions ? "选择标注工具 · Enter 复制 · Ctrl+T 贴图 · 方向键微调 · Esc 取消" : "Enter 开始长截图 · 方向键微调 · Esc 取消") : "拖动选择区域 · 单击选择窗口 · Esc 取消");
            double width = Math.Min(620, Math.Max(240, ActualWidth - 32));
            DrawLabel(dc, hint, Math.Max(8, (ActualWidth - width) / 2), Math.Max(8, ActualHeight - 64), width);
        }
        private void DrawLabel(DrawingContext dc, string text, double x, double y, double width)
        {
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(23, 35, 61)), new Pen(new SolidColorBrush(Color.FromRgb(116, 133, 246)), 1), new Rect(x, y, width, 34), 8, 8);
            var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Microsoft YaHei UI"), 12, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxTextWidth = Math.Max(20, width - 18), MaxTextHeight = 26, Trimming = TextTrimming.CharacterEllipsis };
            dc.DrawText(formatted, new Point(x + 9, y + 8));
        }
    }
}
