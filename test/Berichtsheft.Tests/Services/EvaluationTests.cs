using Berichtsheft.Core.Dtos;
using Berichtsheft.Core.Models;
using Berichtsheft.Core.Services;
using Berichtsheft.Tests.Hosting;

namespace Berichtsheft.Tests.Services;

public class EvaluationTests
{
    [Fact]
    public void CountsDaysPerAbteilung_Berufsschule_andAbsences_perAusbildungsjahr()
    {
        using var t = new TestHost();
        using var s = t.Host.Open();
        s.Settings.Update(new AppSettings { TraineeName = "Max", TrainingStartDate = new DateOnly(2026, 8, 1), Profession = "Fachinformatiker für Systemintegration", FederalState = "" });
        var units = s.Units.List();
        Assert.Equal(new[] { "Global Operations", "Service", "RSDE" }.OrderBy(x => x), units.Select(u => u.Name).OrderBy(x => x));
        var service = units.Single(u => u.Name == "Service");
        var rsde = units.Single(u => u.Name == "RSDE");

        // 1st year: Service 3 Betriebstage + 2 Schultage; RSDE with Urlaub and Krank
        var w1 = new DateOnly(2026, 10, 5);
        s.Reports.Generate(new GenerateRequest { StartDate = w1, UnitId = service.Id, DepartmentIds = service.TopicIds, Seed = 1,
            DayTypes = new() { [w1.AddDays(3)] = "school", [w1.AddDays(4)] = "school" } });
        var w2 = new DateOnly(2026, 10, 12);
        s.Reports.Generate(new GenerateRequest { StartDate = w2, UnitId = rsde.Id, DepartmentIds = rsde.TopicIds, Seed = 2,
            DayTypes = new() { [w2] = "vacation", [w2.AddDays(1)] = "sick" } });
        // 2nd year: a whole Berufsschule week
        var w3 = new DateOnly(2027, 9, 6);
        var req = new GenerateRequest { StartDate = w3, Seed = 3 };
        for (var i = 0; i < 5; i++) req.DayTypes[w3.AddDays(i)] = "school";
        s.Reports.Generate(req);

        var all = s.Evaluation.Evaluate();
        Assert.Equal(new[] { 1, 2, 3 }, all.Years);
        Assert.Equal(3, all.Reports);
        Assert.Equal(3, all.Abteilungen.Count);                         // no extra row for the pure school week
        Assert.Equal((3, 1), Row(all, "Service"));
        Assert.Equal((3, 1), Row(all, "RSDE"));
        Assert.Equal((0, 0), Row(all, "Global Operations"));            // listed with 0 days
        Assert.Equal((7, 2), (all.Berufsschule.Days, all.Berufsschule.Weeks.Count));
        Assert.Equal(1, all.Absences.Single(a => a.Kind == "vacation").Days);
        Assert.Equal(8, all.Absences.Single(a => a.Kind == "vacation").Hours);
        Assert.Equal(1, all.Absences.Single(a => a.Kind == "sick").Days);
        Assert.Equal(24, all.Abteilungen.Single(a => a.Label == "Service").Hours); // 3 days × 8 h

        var year1 = s.Evaluation.Evaluate(1);
        Assert.Equal(2, year1.Reports);
        Assert.Equal((2, 1), (year1.Berufsschule.Days, year1.Berufsschule.Weeks.Count));
        Assert.Equal(new DateOnly(2026, 8, 1), year1.From);
        var year2 = s.Evaluation.Evaluate(2);
        Assert.Equal((5, 1), (year2.Berufsschule.Days, year2.Berufsschule.Weeks.Count));
        Assert.All(year2.Abteilungen, a => Assert.Equal(0, a.Days));
        Assert.Equal(0, s.Evaluation.Evaluate(3).Reports);
    }

    [Fact]
    public void WithoutTrainingStart_onlyTheWholeTraining()
    {
        using var t = new TestHost();
        using var s = t.Host.Open();
        var e = s.Evaluation.Evaluate(2);
        Assert.Empty(e.Years);
        Assert.Null(e.TrainingYear);
        Assert.NotNull(e.Hint);
    }

    private static (int Days, int Weeks) Row(EvaluationOut e, string label)
    {
        var r = e.Abteilungen.Single(a => a.Label == label);
        return (r.Days, r.Weeks.Count);
    }
}
