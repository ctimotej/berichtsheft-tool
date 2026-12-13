using Berichtsheft.Core;
using Berichtsheft.Core.Dtos;
using Berichtsheft.Core.Templating;
using PdfSharp.Pdf;

namespace Berichtsheft.Tests.Hosting;

/// <summary>Import of filled-in forms from .pdf and .doc (next to .docx).</summary>
public class ImportFileTests
{
    private static (ReportOut Expected, byte[] Docx, string Unit) Week(TestHost t, string remarks = "")
    {
        using var s = t.Host.Open();
        var unit = s.Units.List().First();
        var (orig, _) = s.Reports.Generate(new GenerateRequest
        {
            StartDate = new DateOnly(2026, 9, 28), UnitId = unit.Id, DepartmentIds = unit.TopicIds, Seed = 4,
            DayTypes = new() { [new DateOnly(2026, 9, 30)] = "vacation" },
        });
        if (remarks != "")
        {
            // a full Friday with an entry long enough to wrap onto a second line in the form
            var days = s.Reports.ToOut(orig).Days.Select(d => new Berichtsheft.Core.Models.ReportDay { Date = d.Date, Type = d.Type, Entries = d.Entries.Select(e => new Berichtsheft.Core.Models.ReportEntry { Text = e.Text, Hours = e.Hours }).ToList() }).ToList();
            days[4].Entries = new()
            {
                new() { Text = "Störung im Kassensystem der Filiale analysiert, mit dem Hersteller telefoniert und die Konfiguration der Netzwerkschnittstelle gemeinsam korrigiert", Hours = 3 },
                new() { Text = "Ticket dokumentiert", Hours = 1 },
                new() { Text = "Drucker eingerichtet", Hours = 1 },
                new() { Text = "Teambesprechung", Hours = 1 },
                new() { Text = "Inventur der Notebooks", Hours = 2 },
            };
            s.Reports.Update(orig.Id, new ReportUpdate { Remarks = remarks, Days = days });
        }
        s.Reports.Export(orig.Id);
        var (docx, _) = s.Reports.Download(orig.Id);
        return (s.Reports.ToOut(s.Reports.Get(orig.Id)), docx, unit.Name);
    }

    private static void AssertSame(ReportOut expected, string unit, ImportWeek week)
    {
        Assert.Equal(new DateOnly(2026, 9, 28), week.StartDate);
        Assert.Equal(expected.ReportNumber, week.ReportNumber);
        Assert.Equal(unit, week.DepartmentLabel);
        for (var d = 0; d < 5; d++)
        {
            var want = expected.Days[d].Entries;
            Assert.Equal(want.Select(e => e.Text), week.Days[d].Entries.Select(e => e.Text));
            Assert.Equal(want.Select(e => e.Hours), week.Days[d].Entries.Select(e => e.Hours));
        }
        Assert.Equal("vacation", week.Days[2].Type);
    }

    [Fact]
    public void PdfOfTheStandardFormIsReadBack()
    {
        using var t = new TestHost();
        if (!t.Host.Context.Converter.PdfAvailable) return; // needs LibreOffice or Word to make the PDF
        var (expected, docx, unit) = Week(t, "Messe in Halle 3");
        var pdf = t.Host.Context.Converter.ToPdf(docx);

        var week = ReportFileReader.Read(pdf, "KW40.pdf", t.Host.Context.Converter);
        AssertSame(expected, unit, week);
        Assert.Equal("Messe in Halle 3", week.Remarks);
        Assert.Empty(week.Warnings);
    }

    [Fact]
    public void OldWordFileIsConvertedAndReadBack()
    {
        using var t = new TestHost();
        var conv = t.Host.Context.Converter;
        if (conv.LibreOfficePath is not { } soffice) return; // .doc needs Word or LibreOffice
        var (expected, docx, unit) = Week(t);
        var dir = Path.Combine(t.DataDir, "doc");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "KW40.docx"), docx);
        var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(soffice, $"--headless --convert-to doc --outdir \"{dir}\" \"{Path.Combine(dir, "KW40.docx")}\"") { RedirectStandardOutput = true, RedirectStandardError = true })!;
        p.WaitForExit(120_000);
        var doc = File.ReadAllBytes(Path.Combine(dir, "KW40.doc"));

        AssertSame(expected, unit, ReportFileReader.Read(doc, "KW40.doc", conv));
    }

    [Fact]
    public void PdfWithoutTextIsRefusedWithAHint()
    {
        using var ms = new MemoryStream();
        using (var doc = new PdfDocument()) { doc.AddPage(); doc.Save(ms); }
        var err = Assert.Throws<TemplateError>(() => ReportFileReader.Read(ms.ToArray(), "scan.pdf", new OfficeConverter()));
        Assert.Contains("Scan", err.Message);
        Assert.Throws<TemplateError>(() => ReportFileReader.Read(new byte[] { 1, 2, 3 }, "kaputt.pdf", new OfficeConverter()));
        Assert.Throws<TemplateError>(() => ReportFileReader.Read(new byte[] { 1 }, "bild.png", new OfficeConverter()));
    }
}
