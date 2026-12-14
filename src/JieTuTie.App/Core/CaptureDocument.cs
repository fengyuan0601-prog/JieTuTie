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
    private readonly List<Edit> _undo = new();
    private readonly List<Edit> _redo = new();
    // The default ReadOnlyCollection exposes its writable backing list via SyncRoot.
    private sealed class View(List<Annotation> items) : ReadOnlyCollection<Annotation>(items), System.Collections.ICollection
    {
        object System.Collections.ICollection.SyncRoot => this;
    }
    private readonly long annotationBudgetBytes,historyBudgetBytes;
    private long annotationBytes,historyBytes;
    private readonly record struct Edit(int Index, Annotation? Before, Annotation? After, Rect Crop, long Charge = 0)
    {
        public long Delta => (After?.EstimatedBytes ?? 0) - (Before?.EstimatedBytes ?? 0);
    }

    public CaptureDocument(BitmapSource source, string sourceKind = "导入"):this(source,sourceKind,DefaultAnnotationBudgetBytes,DefaultHistoryBudgetBytes){}
    internal CaptureDocument(BitmapSource source,string sourceKind,long annotationBudgetBytes,long historyBudgetBytes)
    {
        if(annotationBudgetBytes<0||historyBudgetBytes<0)throw new ArgumentOutOfRangeException(nameof(annotationBudgetBytes));
        this.annotationBudgetBytes=annotationBudgetBytes;this.historyBudgetBytes=historyBudgetBytes;
        ArgumentNullException.ThrowIfNull(source);
        ValidateDimensions(source.PixelWidth, source.PixelHeight);
        // Even a frozen RenderTargetBitmap can be cleared, including through a
        // chain of frozen views. Detach those pixels before taking ownership.
        if (!source.IsFrozen || source is RenderTargetBitmap or CroppedBitmap or TransformedBitmap
            or FormatConvertedBitmap or ColorConvertedBitmap or BitmapFrame)
        {
            source = new WriteableBitmap(source);
            source.Freeze();
        }
        Source = source;
        SourceKind = sourceKind;
        CropBounds = new Rect(0, 0, Width, Height);
        Annotations = new View(_annotations);
    }

    public Guid Id { get; } = Guid.NewGuid();
    public BitmapSource Source { get; }
    public string SourceKind { get; }
    public int Width => Source.PixelWidth;
    public int Height => Source.PixelHeight;
    public long Revision { get; private set; }
    public IReadOnlyList<Annotation> Annotations { get; }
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
        Commit(new Edit(_annotations.Count, null, annotation.Snapshot(), CropBounds));
    }

    public void Replace(Annotation annotation)
    {
        ArgumentNullException.ThrowIfNull(annotation); annotation.Validate();
        int index = _annotations.FindIndex(a => a.Id == annotation.Id);
        if (index < 0) return;
        if(_annotations[index].SameContent(annotation))return;
        Commit(new Edit(index, _annotations[index], annotation.Snapshot(), CropBounds));
    }

    public void Delete(Guid id)
    {
        int index = _annotations.FindIndex(a => a.Id == id);
        if (index < 0) return;
        Commit(new Edit(index, _annotations[index], null, CropBounds));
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
        Commit(new Edit(-1, null, null, crop));
    }

    public static Rect RectFromPixels(Rect rect) => new(
        new Point(Math.Floor(rect.Left), Math.Floor(rect.Top)),
        new Point(Math.Ceiling(rect.Right), Math.Ceiling(rect.Bottom)));

    public void Undo() => Replay(_undo, _redo);
    public void Redo() => Replay(_redo, _undo);

    private void Commit(Edit edit)
    {
        if (annotationBytes + edit.Delta > annotationBudgetBytes)
            throw new InvalidOperationException("标注内容已达到容量预算，请先删除部分标注。");
        foreach (var pending in _redo) historyBytes -= pending.Charge;
        _redo.Clear();
        Apply(edit, _undo);
    }

    private void Replay(List<Edit> from, List<Edit> to)
    {
        if (from.Count != 0) Apply(Take(from, from.Count - 1), to);
    }

    private Edit Take(List<Edit> stack, int index)
    {
        var edit = stack[index];
        stack.RemoveAt(index);
        historyBytes -= edit.Charge;
        return edit;
    }

    private void Apply(Edit edit, List<Edit> reverse)
    {
        // Preserve the original snapshot budget. Each immutable annotation occurs
        // in one continuous history interval. Charge it once, when it leaves the
        // active state, plus the previous state header and reference slots.
        long charge = 96L + _annotations.Count * 8L + (edit.Before?.EstimatedBytes ?? 0);
        reverse.Add(new Edit(edit.Index, edit.After, edit.Before, CropBounds, charge));
        historyBytes += charge;
        if (edit.After != null)
        {
            if (edit.Before == null) _annotations.Insert(edit.Index, edit.After);
            else _annotations[edit.Index] = edit.After;
        }
        else if (edit.Before != null) _annotations.RemoveAt(edit.Index);
        annotationBytes += edit.Delta;
        CropBounds = edit.Crop;
        while (_undo.Count > HistoryLimit || historyBytes > historyBudgetBytes)
            Take(CanUndo ? _undo : _redo, 0);
        Notify();
    }
    private void Notify() { Revision++; Changed?.Invoke(this, EventArgs.Empty); }
}
