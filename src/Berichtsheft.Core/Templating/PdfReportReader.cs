using System.Text.RegularExpressions;
using Berichtsheft.Core.Dtos;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Berichtsheft.Core.Templating;

/// <summary>Reads a filled-in Ausbildungsnachweis from a PDF (exported by this program, by Word or by LibreOffice). A PDF has
/// no table, only words at positions: words on the same height become a line, and the columns of the form are found from
/// the weekday labels (column "Tag"), the text column and the hours column. The rebuilt rows go through the same logic as
/// Word files (<see cref="DocxReportReader.FromRows"/>). Scanned PDFs (images without text) cannot be read.</summary>
public static class PdfReportReader
{
    private static readonly string[] WeekdayNames = { "montag", "dienstag", "mittwoch", "donnerstag", "freitag" };

    private sealed record Word(string Text, double Left, double Right, double Top, double Height);

    public static ImportWeek Read(byte[] pdf, string sourceName)
    {
        List<List<Word>> lines;
        try { lines = Lines(pdf); }
        catch (Exception exc) when (exc is not OutOfMemoryException)
        {
            throw new TemplateError("Die PDF-Datei kann nicht gelesen werden (beschädigt oder geschützt).", exc);
        }
        if (lines.Count == 0)
            throw new TemplateError("Die PDF-Datei enthält keinen Text – vermutlich ein Scan. Bitte die Woche mit „Woche eintippen…“ erfassen.");

        var rows = Rows(lines, out var footer, out var textX);
        var week = DocxReportReader.FromRows(rows, sourceName);
        week.Remarks = Remarks(lines, footer, textX);
        return week;
    }

    /// <summary>All words of all pages, grouped into lines from top to bottom (pages one after another).</summary>
    private static List<List<Word>> Lines(byte[] pdf)
    {
        var words = new List<Word>();
        using (var doc = PdfDocument.Open(pdf))
        {
            double offset = 0;
            foreach (var page in doc.GetPages())
            {
                foreach (var w in Vertical(page.Letters, offset + page.Height)) words.Add(w);
                foreach (var w in page.GetWords())
                {
                    if (w.TextOrientation is TextOrientation.Rotate90 or TextOrientation.Rotate270) continue;
                    var text = w.Text.Trim();
                    if (text.Length == 0) continue;
                    var b = w.BoundingBox;
                    words.Add(new Word(text, b.Left, b.Right, offset + page.Height - b.Top, Math.Max(1, b.Height)));
                }
                offset += page.Height + 50;
            }
        }
        var lines = new List<List<Word>>();
        foreach (var w in words.OrderBy(w => w.Top + w.Height / 2))
        {
            var mid = w.Top + w.Height / 2;
            var line = lines.LastOrDefault();
            if (line != null && Math.Abs(line.Average(x => x.Top + x.Height / 2) - mid) <= Math.Max(2.5, w.Height * 0.4)) line.Add(w);
            else lines.Add(new List<Word> { w });
        }
        foreach (var l in lines) l.Sort((a, b) => a.Left.CompareTo(b.Left));
        return lines;
    }

    /// <summary>Text turned by 90° (Word and LibreOffice write the weekday in the "Tag" column upwards): the letters of
    /// one column are put back together into words, placed at their vertical middle like a normal word of that line.</summary>
    private static IEnumerable<Word> Vertical(IEnumerable<Letter> letters, double pageBottom)
    {
        var turned = letters.Where(l => l.TextOrientation is TextOrientation.Rotate90 or TextOrientation.Rotate270);
        foreach (var column in turned.GroupBy(l => (l.TextOrientation, X: Math.Round(l.StartBaseLine.X / 2))))
        {
            var up = column.Key.TextOrientation == TextOrientation.Rotate270; // reads from bottom to top
            var ordered = (up ? column.OrderBy(l => l.StartBaseLine.Y) : column.OrderByDescending(l => l.StartBaseLine.Y)).ToList();
            var current = new List<Letter>();
            IEnumerable<Word> Flush()
            {
                if (current.Count == 0) yield break;
                var text = string.Concat(current.Select(l => l.Value)).Trim();
                var left = current.Min(l => l.GlyphRectangle.Left);
                var right = current.Max(l => l.GlyphRectangle.Right);
                var mid = pageBottom - current.Average(l => (l.GlyphRectangle.Top + l.GlyphRectangle.Bottom) / 2);
                var size = Math.Max(4, right - left);
                current = new List<Letter>();
                if (text.Length > 0) yield return new Word(text, left, right, mid - size / 2, size);
            }
            foreach (var l in ordered)
            {
                var prev = current.LastOrDefault();
                var gap = prev == null ? 0 : Math.Abs(l.StartBaseLine.Y - prev.EndBaseLine.Y);
                if (string.IsNullOrWhiteSpace(l.Value) || (prev != null && gap > l.FontSize * 0.3))
                    foreach (var w in Flush()) yield return w;
                if (!string.IsNullOrWhiteSpace(l.Value)) current.Add(l);
            }
            foreach (var w in Flush()) yield return w;
        }
    }

    /// <summary>Words of a line split into cells where the gap is wider than a space.</summary>
    private static List<string> Cells(List<Word> line)
    {
        var cells = new List<string>();
        var current = new List<string>();
        Word? prev = null;
        foreach (var w in line)
        {
            if (prev != null && w.Left - prev.Right > Math.Max(8, prev.Height * 0.9)) { cells.Add(string.Join(" ", current)); current.Clear(); }
            current.Add(w.Text);
            prev = w;
        }
        if (current.Count > 0) cells.Add(string.Join(" ", current));
        return cells;
    }

    private static bool IsWeekday(string s)
    {
        var t = s.ToLowerInvariant().TrimEnd(':', '.');
        return WeekdayNames.Any(n => t == n || t.StartsWith(n));
    }

    private static double Mid(List<Word> l) => l.Average(w => w.Top + w.Height / 2);

    /// <summary>Header lines as they are (cells by gaps). The day part is rebuilt as rows: one row per weekday label,
    /// then every line of that day as [date or "", text column, hours column]. A day is the band between the weekday
    /// labels; the labels may sit at the top of their cell or in its middle (Word/LibreOffice center merged cells),
    /// so the bands are shifted by how far the first label sits below the column header.</summary>
    private static List<List<string>> Rows(List<List<Word>> lines, out int footerAt, out double textXAt)
    {
        footerAt = lines.Count;
        textXAt = 0;
        var anchors = lines.Select((l, i) => (Line: l, Index: i)).Where(x => IsWeekday(x.Line[0].Text)).ToList();
        if (anchors.Count == 0) return lines.Select(Cells).ToList(); // not the usual form: let the header logic find what it can

        var labelRight = anchors.Max(a => a.Line[0].Right);
        // the column header row ("Tag | Ausgeführte Arbeiten… | Einzelstunden") ends the header
        var headerEnd = lines.FindLastIndex(anchors[0].Index, l => l.Any(w => w.Text.StartsWith("Ausgeführte", StringComparison.OrdinalIgnoreCase) || w.Text == "Tag"));
        // a column title on two lines ("Einzel-" / "stunden") may end just below that line
        while (headerEnd >= 0 && headerEnd + 1 < anchors[0].Index && lines[headerEnd + 1].All(w => HeaderWordRx.IsMatch(w.Text))) headerEnd++;
        var headerBottom = headerEnd >= 0 ? lines.Take(headerEnd + 1).Skip(Math.Max(0, headerEnd - 1)).SelectMany(l => l).Max(w => w.Top + w.Height) : anchors[0].Line[0].Top;
        var heading = headerEnd >= 0 ? lines.Skip(Math.Max(0, headerEnd - 2)).Take(3).SelectMany(l => l).FirstOrDefault(w => w.Text.StartsWith("Ausgeführte", StringComparison.OrdinalIgnoreCase)) : null;

        // footer: the first line below the last label with signature underscores or "Unterschrift"
        var bodyStart = headerEnd + 1;
        var footer = lines.FindIndex(anchors[^1].Index, l => l.Any(w => w.Text.StartsWith("___") || w.Text.StartsWith("Unterschrift", StringComparison.OrdinalIgnoreCase)));
        if (footer < 0) footer = lines.Count;
        // the remarks are written above the signature lines, in their own column right of the day text
        if (RemarksColumn(lines) is { } remarks)
        {
            var first = lines.FindIndex(anchors[^1].Index + 1, l => l[0].Left >= remarks.Left && !(l.Count == 1 && DocxReportReader.ParseHours(l[0].Text) != null));
            if (first >= 0 && first < footer) footer = first;
        }
        var body = lines.Skip(bodyStart).Take(footer - bodyStart).ToList();

        var textX = (heading?.Left ?? body.SelectMany(l => l).Where(w => w.Left > labelRight).Select(w => w.Left).DefaultIfEmpty(labelRight + 10).Min());
        textX = Math.Max(textX, labelRight + 1) - 3;
        // the hours column: its header ("Einzelstunden", "Stunden") or the leftmost number at the right end of the day lines
        var hoursHead = lines.Take(bodyStart).SelectMany(l => l)
            .FirstOrDefault(w => Regex.IsMatch(w.Text, "^(einzel|stunden|std)", RegexOptions.IgnoreCase) && w.Left > textX + 100);
        var pageRight = body.SelectMany(l => l).Max(w => w.Right);
        var numbers = body.Select(l => l[^1])
            .Where(w => w.Left > textX + (pageRight - textX) * 0.6 && DocxReportReader.ParseHours(w.Text) != null).Select(w => w.Left).ToList();
        var hoursX = hoursHead != null ? hoursHead.Left - 3 : numbers.Count > 0 ? numbers.Min() - 3 : double.MaxValue;

        // day bands
        var mids = anchors.Select(a => Mid(a.Line)).ToList();
        var step = mids.Count > 1 ? (mids[^1] - mids[0]) / (mids.Count - 1) : double.MaxValue;
        var shift = Math.Clamp(mids[0] - headerBottom, 0, step == double.MaxValue ? mids[0] - headerBottom : step * 0.6);
        int DayOf(List<Word> l)
        {
            var y = Mid(l) + shift; // where its label would be if labels were on the first line of the day
            var day = -1;
            for (var i = 0; i < mids.Count; i++) if (y >= mids[i] - 2) day = i;
            return day < 0 ? 0 : day;
        }

        var rows = lines.Take(bodyStart).Select(Cells).ToList();
        var byDay = anchors.Select(_ => new List<List<string>>()).ToList();
        foreach (var l in body)
        {
            var anchor = anchors.FindIndex(a => ReferenceEquals(a.Line, l));
            var words = anchor >= 0 ? l.Skip(1).ToList() : l; // the weekday label itself becomes the day's first row
            string Join(Func<Word, bool> f) => string.Join(" ", words.Where(f).Select(w => w.Text));
            var row = new List<string> { Join(w => w.Left < textX), Join(w => w.Left >= textX && w.Left < hoursX), Join(w => w.Left >= hoursX) };
            if (row.Any(c => c.Length > 0)) byDay[anchor >= 0 ? anchor : DayOf(l)].Add(row);
        }
        for (var i = 0; i < anchors.Count; i++)
        {
            rows.Add(new List<string> { anchors[i].Line[0].Text, "", "" });
            rows.AddRange(byDay[i]);
        }
        rows.AddRange(lines.Skip(footer).Select(Cells));
        footerAt = footer;
        textXAt = textX;
        return rows;
    }

    /// <summary>The remarks field: the text in the column of the label "Bemerkungen", from the end of the day
    /// lines down to the label (signature underscores left out).</summary>
    private static readonly Regex HeaderWordRx = new(@"^(einzel-?|stunden|std\.?|usw\.?)$", RegexOptions.IgnoreCase);

    private static bool Line(Word w) => w.Text.All(c => c == '_');

    /// <summary>Line of the label "Bemerkungen" and the left edge of its column: the signature line above the label
    /// (or a bit left of the centered label).</summary>
    private static (int LabelLine, double Left)? RemarksColumn(List<List<Word>> lines)
    {
        var labelLine = lines.FindLastIndex(l => l.Any(w => w.Text == "Bemerkungen"));
        if (labelLine < 0) return null;
        var label = lines[labelLine].First(w => w.Text == "Bemerkungen");
        var ruleLine = lines.Take(labelLine).LastOrDefault(l => l.Any(w => Line(w) && w.Left <= label.Right && w.Right >= label.Left));
        if (ruleLine == null) return (labelLine, label.Left - 45);
        // the signature line may come as several pieces of underscores: walk to its left end
        var i = ruleLine.FindLastIndex(w => Line(w) && w.Left <= label.Right && w.Right >= label.Left);
        while (i > 0 && Line(ruleLine[i - 1]) && ruleLine[i].Left - ruleLine[i - 1].Right < 8) i--;
        return (labelLine, ruleLine[i].Left - 5);
    }

    private static string Remarks(List<List<Word>> lines, int footer, double textX)
    {
        if (RemarksColumn(lines) is not var (labelLine, colLeft)) return "";
        // remarks start below the last day line (a line with day text left of the remarks column)
        var start = 0;
        for (var i = 0; i < Math.Min(footer, labelLine); i++)
            if (lines[i].Any(w => !Line(w) && w.Left >= textX && w.Left < colLeft)) start = i + 1;
        var texts = new List<string>();
        for (var i = start; i < labelLine; i++)
        {
            var words = lines[i].Where(w => w.Left >= colLeft && !Line(w)).Select(w => w.Text).ToList();
            if (words.Count > 0) texts.Add(string.Join(" ", words));
        }
        return string.Join("\n", texts);
    }
}
