// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using JieTuTie.Core;
using JieTuTie.Imaging;

namespace JieTuTie.Tests;

internal static partial class Program
{
    static void RunHistorySequenceTests()
    {
        Test("history restores paint order, crop and pixels after an interleaved delete and edit", () =>
        {
            var doc = new CaptureDocument(Solid(24,24,Colors.White));
            var a = Cover(4);
            var b = Cover(4) with { Color = Colors.Green };
            var c = Cover(8) with { Color = Colors.Blue };
            doc.Add(a); doc.Add(b); doc.Add(c);
            var original = Pixels(DocumentRenderer.Render(doc));
            doc.Delete(b.Id);
            doc.Replace(c with { Color = Colors.Red });
            doc.SetCrop(new Rect(1,2,20,20));
            var edited = Pixels(DocumentRenderer.Render(doc));
            doc.Undo(); doc.Undo(); doc.Undo();
            True(doc.Annotations.Select(x => x.Id).SequenceEqual(new[] { a.Id, b.Id, c.Id }));
            True(Pixels(DocumentRenderer.Render(doc)).SequenceEqual(original));
            doc.Redo(); doc.Redo(); doc.Redo();
            True(Pixels(DocumentRenderer.Render(doc)).SequenceEqual(edited));
        });
        Test("history budget follows unique inactive snapshots across both sides of a branch", () =>
        {
            var doc = new CaptureDocument(Solid(12,12,Colors.White));
            var single = Cover(3);
            doc.Add(single);
            Equal(96L, doc.EstimatedHistoryBytes);
            doc.SetCrop(new Rect(0,0,9,9));
            Equal(200L, doc.EstimatedHistoryBytes);
            doc.Replace(single with { Color = Colors.Red });
            Equal(496L, doc.EstimatedHistoryBytes);
            doc.Delete(single.Id);
            Equal(792L, doc.EstimatedHistoryBytes);
            doc.Undo();
            Equal(592L, doc.EstimatedHistoryBytes);
            doc.Undo();
            Equal(592L, doc.EstimatedHistoryBytes);
            doc.SetCrop(new Rect(1,1,10,10));
            True(!doc.CanRedo);
            Equal(304L, doc.EstimatedHistoryBytes);
        });
        Test("trimming history after undo respects the budget and never silently rewrites a replacement", () =>
        {
            var doc = new CaptureDocument(Solid(24,24,Colors.White), "test", 8192, 500);
            var a = Cover(2);
            doc.Add(a);
            doc.Replace(a with { Color = Colors.Blue });
            doc.Delete(a.Id);
            var reused = a with { Color = Colors.Green };
            doc.Add(reused);
            doc.Undo();
            True(doc.CanRedo);
            doc.Redo();
            Equal(Colors.Green, doc.Annotations.Single().Color);
            True(doc.EstimatedHistoryBytes <= 500);
        });
        Test("change listeners always observe the final history and revision", () =>
        {
            var doc = new CaptureDocument(Solid(24,24,Colors.White));
            var a = Cover(2);
            int changes = 0;
            doc.Changed += (_, _) =>
            {
                changes++;
                Equal((long)changes, doc.Revision);
                Equal(doc.Annotations.Count * 192L, doc.EstimatedAnnotationBytes);
                True(doc.CanUndo || doc.CanRedo);
            };
            doc.Add(a); doc.Delete(a.Id); doc.Undo(); doc.Undo(); doc.Redo(); doc.Replace(a);
            Equal(5, changes);
        });
    }
}
