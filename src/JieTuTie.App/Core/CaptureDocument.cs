// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace JieTuTie.Core;

public sealed class CaptureDocument
{
    public const long MaxPixels = 80_000_000;
    public const int MaxDimension = 60_000;
    public const int MaxAnnotations = 1_000;
    public const long DefaultAnnotationBudgetBytes=32L*1024*1024;
    public const long DefaultHistoryBudgetBytes=64L*1024*1024;
    private const int HistoryLimit = 100;
    private readonly List<Annotation> _annotations = new();
    private readonly List<State> _undo = new();
    private readonly List<State> _redo = new();
    private readonly ReadOnlyCollection<Annotation> _view;
    private readonly long annotationBudgetBytes,historyBudgetBytes;
    private long annotationBytes,historyBytes;
    private sealed record State(Annotation[] Annotations, Rect Crop,long AnnotationBytes);

    public CaptureDocument(BitmapSource source, string sourceKind = "导入"):this(source,sourceKind,DefaultAnnotationBudgetBytes,DefaultHistoryBudgetBytes){}
    internal CaptureDocument(BitmapSource source,string sourceKind,long annotationBudgetBytes,long historyBudgetBytes)
    {
        if(annotationBudgetBytes<0||historyBudgetBytes<0)throw new ArgumentOutOfRangeException(nameof(annotationBudgetBytes));
        this.annotationBudgetBytes=annotationBudgetBytes;this.historyBudgetBytes=historyBudgetBytes;
        ArgumentNullException.ThrowIfNull(source);
        ValidateDimensions(source.PixelWidth, source.PixelHeight);
        // Freeze a private bitmap when needed; callers cannot later mutate the captured pixels.
        if (!source.IsFrozen) { source = source.Clone(); source.Freeze(); }
        Source = source;
        SourceKind = sourceKind;
        CropBounds = new Rect(0, 0, Width, Height);
        _view = _annotations.AsReadOnly();
    }

    public Guid Id { get; } = Guid.NewGuid();
    public BitmapSource Source { get; }
    public string SourceKind { get; }
    public int Width => Source.PixelWidth;
    public int Height => Source.PixelHeight;
    public long Revision { get; private set; }
    public IReadOnlyList<Annotation> Annotations => _view;
    public Rect CropBounds { get; private set; }
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public long EstimatedSourceBytes => checked((long)Width * Height * 4);
    public long EstimatedAnnotationBytes=>annotationBytes;
    public long EstimatedHistoryBytes=>historyBytes;
    public event EventHandler? Changed;

    public static void ValidateDimensions(int width, int height)
    {
        if (width < 1 || height < 1 || width > MaxDimension || height > MaxDimension || (long)width * height > MaxPixels)
            throw new ArgumentException("图片超过限制：最长边 60,000 像素、总像素 8,000 万。");
    }

    public void Add(Annotation annotation)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        annotation.Validate();
        if (_annotations.Count >= MaxAnnotations) throw new InvalidOperationException("单张图片最多支持 1,000 个标注。");
        if (_annotations.Any(a => a.Id == annotation.Id)) throw new ArgumentException("标注 ID 重复。");
        var snapshot=annotation.Snapshot();long next=annotationBytes+snapshot.EstimatedBytes;ValidateContentBudget(next);
        Remember(); _annotations.Add(snapshot);annotationBytes=next;TrimHistory();Notify();
    }

    public void Replace(Annotation annotation)
    {
        ArgumentNullException.ThrowIfNull(annotation); annotation.Validate();
        int index = _annotations.FindIndex(a => a.Id == annotation.Id);
        if (index < 0) return;
        if(_annotations[index].SameContent(annotation))return;
        var snapshot=annotation.Snapshot();long next=annotationBytes-_annotations[index].EstimatedBytes+snapshot.EstimatedBytes;ValidateContentBudget(next);
        Remember(); _annotations[index] = snapshot;annotationBytes=next;TrimHistory();Notify();
    }

    public void Delete(Guid id)
    {
        int index = _annotations.FindIndex(a => a.Id == id);
        if (index < 0) return;
        Remember();annotationBytes-=_annotations[index].EstimatedBytes; _annotations.RemoveAt(index);TrimHistory(); Notify();
    }

    public void SetCrop(Rect crop)
    {
        if (crop.IsEmpty || !double.IsFinite(crop.X) || !double.IsFinite(crop.Y) || !double.IsFinite(crop.Width) || !double.IsFinite(crop.Height))
            throw new ArgumentException("裁剪区域无效。");
        crop.Intersect(new Rect(0, 0, Width, Height));
        if (crop.IsEmpty || crop.Width < 1 || crop.Height < 1) throw new ArgumentException("裁剪区域须至少为 1 × 1 像素。");
        // Outward rounding preserves boundary pixels and fixes one-pixel inverse-drag selection.
        crop = RectFromPixels(crop);
        if (crop == CropBounds) return;
        Remember(); CropBounds = crop;TrimHistory(); Notify();
    }

    public static Rect RectFromPixels(Rect rect) => new(
        new Point(Math.Floor(rect.Left), Math.Floor(rect.Top)),
        new Point(Math.Ceiling(rect.Right), Math.Ceiling(rect.Bottom)));

    public void Undo()
    {
        if (!CanUndo) return;
        _redo.Add(Current()); var state = _undo[^1]; _undo.RemoveAt(_undo.Count - 1); Restore(state);TrimHistory(); Notify();
    }

    public void Redo()
    {
        if (!CanRedo) return;
        _undo.Add(Current()); var state = _redo[^1]; _redo.RemoveAt(_redo.Count - 1); Restore(state);TrimHistory(); Notify();
    }

    private State Current() => new(_annotations.ToArray(), CropBounds,annotationBytes);
    private void Restore(State state) { _annotations.Clear(); _annotations.AddRange(state.Annotations); CropBounds = state.Crop;annotationBytes=state.AnnotationBytes; }
    private void Remember()
    {
        _undo.Add(Current()); if (_undo.Count > HistoryLimit) _undo.RemoveAt(0); _redo.Clear();
    }
    private void ValidateContentBudget(long bytes)
    {
        if(bytes>annotationBudgetBytes)throw new InvalidOperationException("标注内容已达到容量预算，请先删除部分标注。");
    }
    private void TrimHistory()
    {
        var active=new HashSet<Annotation>(_annotations,ReferenceEqualityComparer.Instance);
        var retained=new Dictionary<Annotation,int>(ReferenceEqualityComparer.Instance);long bytes=0;
        static long StateBytes(State state)=>96L+state.Annotations.Length*8L;
        foreach(var state in _undo.Concat(_redo))
        {
            bytes+=StateBytes(state);
            foreach(var item in state.Annotations)
            {
                if(active.Contains(item))continue;
                if(retained.TryGetValue(item,out int count))retained[item]=count+1;
                else{retained[item]=1;bytes+=item.EstimatedBytes;}
            }
        }
        while(bytes>historyBudgetBytes&&(_undo.Count>0||_redo.Count>0))
        {
            var list=_undo.Count>0?_undo:_redo;var state=list[0];list.RemoveAt(0);bytes-=StateBytes(state);
            foreach(var item in state.Annotations)
            {
                if(!retained.TryGetValue(item,out int count))continue;
                if(count==1){retained.Remove(item);bytes-=item.EstimatedBytes;}else retained[item]=count-1;
            }
        }
        historyBytes=bytes;
    }
    private void Notify() { Revision++; Changed?.Invoke(this, EventArgs.Empty); }
}
