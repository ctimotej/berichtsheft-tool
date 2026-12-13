using System.Globalization;
using Berichtsheft.Core.Data;
using Berichtsheft.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace Berichtsheft.Core.Services;

/// <summary>One week that counts towards a row of the Auswertung.</summary>
public sealed class EvaluationWeek
{
    public int ReportId { get; set; }
    public int Year { get; set; }
    public int CalendarWeek { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public int Days { get; set; }
    public double Hours { get; set; }
    public string Status { get; set; } = "";
}

/// <summary>A row of the Auswertung: an Abteilung, the Berufsschule or a kind of absence.</summary>
public sealed class EvaluationRow
{
    /// <summary>unit | other | school | vacation | sick | holiday</summary>
    public string Kind { get; set; } = "";
    public string Label { get; set; } = "";
    public int? UnitId { get; set; }
    public int Days { get; set; }
    public double Hours { get; set; }
    public List<EvaluationWeek> Weeks { get; set; } = new();
}

public sealed class EvaluationOut
{
    /// <summary>The Ausbildungsjahr shown; null = whole training.</summary>
    public int? TrainingYear { get; set; }
    /// <summary>The Ausbildungsjahre that can be chosen (1–3, more for an extended training); empty without a training start.</summary>
    public List<int> Years { get; set; } = new();
    /// <summary>Every Abteilung (also with 0 days), then reports whose Abteilung no longer exists.</summary>
    public List<EvaluationRow> Abteilungen { get; set; } = new();
    public EvaluationRow Berufsschule { get; set; } = new();
    /// <summary>Urlaub, Krank, Feiertag.</summary>
    public List<EvaluationRow> Absences { get; set; } = new();
    public int Reports { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public string? Hint { get; set; }
}

/// <summary>Auswertung: days (and weeks, hours) per Abteilung, Berufsschule, Urlaub, Krank and Feiertag – for the whole training or
/// one Ausbildungsjahr. Counted per day, so a week with 3 Betriebstage and 2 Schultage gives 3 days to its Abteilung and 2 to
/// the Berufsschule. A report belongs to the Ausbildungsjahr of its Monday (as printed on it). All reports count, drafts too.</summary>
public sealed class EvaluationService
{
    private readonly BerichtsheftDbContext _db;
    private readonly SettingsService _settings;

    public EvaluationService(BerichtsheftDbContext db) { _db = db; _settings = new SettingsService(db); }

    public EvaluationOut Evaluate(int? trainingYear = null)
    {
        var cfg = _settings.Get();
        var reports = _db.Reports.AsNoTracking().AsEnumerable().OrderBy(r => r.StartDate).ToList();
        var units = _db.Units.AsNoTracking().Where(u => !u.IsSchool).AsEnumerable()
            .OrderBy(u => u.SortOrder).ThenBy(u => u.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var outp = new EvaluationOut { TrainingYear = trainingYear, Years = Years(cfg, reports) };
        if (cfg.TrainingStartDate is not { } start)
        {
            outp.TrainingYear = null;
            if (trainingYear != null) outp.Hint = "Ohne Ausbildungsbeginn (Einstellungen) gibt es keine Ausbildungsjahre – es wird die ganze Ausbildung gezeigt.";
            trainingYear = null;
        }
        else if (trainingYear is { } y)
        {
            reports = reports.Where(r => CoverageService.TrainingYearNumber(start, Monday(r)) == y).ToList();
            outp.From = start.AddYears(y - 1);
            outp.To = start.AddYears(y).AddDays(-1);
        }

        var byUnit = units.Select(u => new EvaluationRow { Kind = "unit", Label = u.Name, UnitId = u.Id }).ToList();
        var other = new Dictionary<string, EvaluationRow>(StringComparer.OrdinalIgnoreCase);
        var school = new EvaluationRow { Kind = "school", Label = "Berufsschule" };
        var absences = new[] { ("vacation", "Urlaub"), ("sick", "Krank"), ("holiday", "Feiertag") }
            .Select(a => new EvaluationRow { Kind = a.Item1, Label = a.Item2 }).ToList();

        foreach (var r in reports)
        {
            var days = ReportService.DaysOf(r);
            var unitRow = byUnit.FirstOrDefault(x => x.UnitId == r.UnitId)
                ?? byUnit.FirstOrDefault(x => x.Label.Equals(r.DepartmentLabel.Trim(), StringComparison.OrdinalIgnoreCase));
            if (unitRow == null && days.Any(d => d.Type == "work"))
            {
                var label = r.DepartmentLabel.Trim().Length > 0 ? r.DepartmentLabel.Trim() : "(ohne Abteilung)";
                if (!other.TryGetValue(label, out unitRow)) other[label] = unitRow = new EvaluationRow { Kind = "other", Label = label };
            }
            if (unitRow != null) Add(unitRow, r, days.Where(d => d.Type == "work"));
            Add(school, r, days.Where(d => d.Type == "school"));
            foreach (var a in absences) Add(a, r, days.Where(d => d.Type == a.Kind));
        }

        outp.Abteilungen = byUnit.Concat(other.Values.OrderBy(o => o.Label, StringComparer.OrdinalIgnoreCase)).ToList();
        outp.Berufsschule = school;
        outp.Absences = absences;
        outp.Reports = reports.Count;
        if (trainingYear == null && reports.Count > 0) { outp.From = reports[0].StartDate; outp.To = reports[^1].EndDate; }
        return outp;
    }

    private static void Add(EvaluationRow row, ReportEntity r, IEnumerable<ReportDay> days)
    {
        var list = days.ToList();
        if (list.Count == 0) return;
        var hours = list.SelectMany(d => d.Entries).Sum(e => e.Hours ?? 0);
        var monday = Monday(r);
        row.Days += list.Count;
        row.Hours += hours;
        row.Weeks.Add(new EvaluationWeek
        {
            ReportId = r.Id, Year = ISOWeek.GetYear(monday.ToDateTime(TimeOnly.MinValue)), CalendarWeek = ISOWeek.GetWeekOfYear(monday.ToDateTime(TimeOnly.MinValue)),
            StartDate = r.StartDate, EndDate = r.EndDate, Days = list.Count, Hours = hours, Status = r.Status,
        });
    }

    private static DateOnly Monday(ReportEntity r) => Generation.Scheduling.WeekBounds(r.StartDate).Monday;

    /// <summary>1–3, or more when the training (end date or existing reports) goes beyond three years.</summary>
    private static List<int> Years(AppSettings cfg, List<ReportEntity> reports)
    {
        if (cfg.TrainingStartDate is not { } start) return new();
        var last = 3;
        if (cfg.TrainingEndDate is { } end) last = Math.Max(last, CoverageService.TrainingYearNumber(start, end));
        if (reports.Count > 0) last = Math.Max(last, reports.Max(r => CoverageService.TrainingYearNumber(start, Monday(r))));
        return Enumerable.Range(1, last).ToList();
    }
}
