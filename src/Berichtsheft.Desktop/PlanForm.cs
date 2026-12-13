using Berichtsheft.Core.Dtos;
using Berichtsheft.Core.Hosting;
using Berichtsheft.Core.Services;

namespace Berichtsheft.Desktop;

/// <summary>Rotation (Abteilung per period), Berufsschule blocks and vacation. New reports take day types,
/// Abteilung and Themen from here.</summary>
internal sealed class PlanForm : Form
{
    private static readonly string[] Kinds = { "rotation", "school", "vacation" };
    private static readonly string[] KindNames = { "Einsatz in Abteilung", "Berufsschule", "Urlaub" };
    private readonly AppHost _host;
    private readonly DataGridView _grid = Ui.Grid();

    public PlanForm(AppHost host)
    {
        _host = host;
        Ui.Dialog(this, "Planung", 720, 440, resizable: true);
        _grid.Columns.Add(Ui.Col("Art", 20));
        _grid.Columns.Add(Ui.Col("Von", 12));
        _grid.Columns.Add(Ui.Col("Bis", 12));
        _grid.Columns.Add(Ui.Col("Abteilung / Themen / Lernfelder", 40));
        _grid.Columns.Add(Ui.Col("Notiz", 20));
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) Edit(); };
        Controls.Add(_grid);
        Controls.Add(Ui.ButtonBar(DockStyle.Bottom, Ui.Primary(Ui.Button("Hinzufügen…", (_, _) => AddOrEdit(null), 100)), Ui.Button("Bearbeiten…", (_, _) => Edit()),
            Ui.Button("Löschen", (_, _) => Delete()), Ui.CancelButton(this, "Schließen")));
        Reload();
    }

    private void Reload()
    {
        _grid.Rows.Clear();
        Ui.Try(() =>
        {
            using var s = _host.Open();
            foreach (var p in s.Plan.List())
            {
                var what = string.Join(", ", new[] { p.UnitName }.Concat(p.Labels).Where(x => x.Length > 0));
                if (what.Length == 0 && p.Kind == "school") what = "(Lernfelder nach Datum)";
                var i = _grid.Rows.Add(KindNames[Array.IndexOf(Kinds, p.Kind)], Ui.Date(p.StartDate), Ui.Date(p.EndDate), what, p.Note);
                _grid.Rows[i].Tag = p;
            }
        });
    }

    private void Edit() { if (_grid.CurrentRow?.Tag is PlanPeriodOut p) AddOrEdit(p); }

    private void Delete()
    {
        if (_grid.CurrentRow?.Tag is not PlanPeriodOut p || !Ui.Confirm("Diesen Zeitraum löschen?")) return;
        Ui.Try(() => { using var s = _host.Open(); s.Plan.Delete(p.Id); });
        Reload();
    }

    private void AddOrEdit(PlanPeriodOut? existing)
    {
        List<UnitOut> units = new(); List<DepartmentOut> topics = new(), subjects = new();
        Ui.Try(() =>
        {
            using var s = _host.Open();
            units = s.Units.List(onlyActive: true);
            topics = s.Catalog.ListDepartments(onlyActive: true, kind: "topic");
            subjects = s.Catalog.ListDepartments(onlyActive: true, kind: "school");
        });
        var kind = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        kind.Items.AddRange(KindNames);
        var from = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 110 };
        var to = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 110 };
        var unit = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        unit.Items.Add("(keine)");
        unit.Items.AddRange(units.Select(u => (object)u.Name).ToArray());
        var list = new CheckedListBox { CheckOnClick = true, Height = 130, IntegralHeight = false };
        var listLabel = new Label { AutoSize = true, Margin = new Padding(0, 6, 6, 6) };
        var note = new TextBox();
        var hint = new Label { AutoSize = true, ForeColor = SystemColors.GrayText, MaximumSize = new Size(360, 0) };
        List<DepartmentOut> shown = topics;
        // the list follows Abteilung (its Themen) or dates (the Lernfelder taught then) until it is changed by hand
        var touched = false;
        var filling = false;
        list.ItemCheck += (_, _) => { if (!filling) touched = true; };
        string Kind() => Kinds[Math.Max(0, kind.SelectedIndex)];

        void CheckOnly(IEnumerable<int> ids)
        {
            var set = ids.ToHashSet();
            filling = true;
            for (var i = 0; i < shown.Count; i++) list.SetItemChecked(i, set.Contains(shown[i].Id));
            filling = false;
        }

        void Auto()
        {
            if (touched) return;
            var k = Kind();
            if (k == "rotation") CheckOnly(units.ElementAtOrDefault(unit.SelectedIndex - 1)?.TopicIds ?? new());
            else if (k == "school")
                Ui.Try(() =>
                {
                    using var s = _host.Open();
                    CheckOnly(s.Reports.SchoolSubjectsBetween(DateOnly.FromDateTime(from.Value), DateOnly.FromDateTime(to.Value)));
                });
        }

        void Fill()
        {
            var k = Kind();
            shown = k == "school" ? subjects : topics;
            filling = true;
            list.Items.Clear();
            foreach (var d in shown) list.Items.Add(d.Kind == "school" ? Curriculum.Label(d) : d.Code.Length > 0 ? $"{d.Code}: {d.Name}" : d.Name);
            filling = false;
            list.Enabled = k != "vacation";
            unit.Enabled = k == "rotation";
            hint.Text = k switch
            {
                "rotation" => "Die Themen der Abteilung sind vorausgewählt und lassen sich anpassen.",
                "school" => "Vorausgewählt sind die Lernfelder, die in diesem Zeitraum dran sind (nach Ausbildungsjahr und Datum). Sie lassen sich anpassen.",
                _ => "Urlaubstage werden als „Urlaub“ mit einem vollen Arbeitstag eingetragen.",
            };
            // a saved period keeps its own choice; everything else is preselected
            touched = false;
            if (existing != null && existing.Kind == k && existing.DepartmentIds.Count > 0) { CheckOnly(existing.DepartmentIds); touched = true; }
            else Auto();
        }

        if (existing != null)
        {
            from.Value = existing.StartDate.ToDateTime(TimeOnly.MinValue); to.Value = existing.EndDate.ToDateTime(TimeOnly.MinValue);
            unit.SelectedIndex = Math.Max(0, units.FindIndex(u => u.Id == existing.UnitId) + 1);
            note.Text = existing.Note;
        }
        else unit.SelectedIndex = 0;
        kind.SelectedIndexChanged += (_, _) => Fill();
        kind.SelectedIndex = existing != null ? Array.IndexOf(Kinds, existing.Kind) : 0;
        unit.SelectedIndexChanged += (_, _) => { touched = false; Auto(); };
        from.ValueChanged += (_, _) => { if (Kind() == "school") Auto(); };
        to.ValueChanged += (_, _) => { if (Kind() == "school") Auto(); };

        var content = Ui.Form(("Art:", kind), ("Von:", from), ("Bis:", to), ("Abteilung:", unit), ("Themen / Lernfelder:", list), ("", hint), ("Notiz:", note));
        using var dlg = new EditDialog(existing == null ? "Zeitraum hinzufügen" : "Zeitraum bearbeiten", 480, content, () =>
        {
            var k = Kinds[Math.Max(0, kind.SelectedIndex)];
            var data = new PlanPeriodIn
            {
                Kind = k, StartDate = DateOnly.FromDateTime(from.Value), EndDate = DateOnly.FromDateTime(to.Value),
                UnitId = k == "rotation" ? units.ElementAtOrDefault(unit.SelectedIndex - 1)?.Id : null,
                DepartmentIds = k == "vacation" ? new() : list.CheckedIndices.Cast<int>().Select(i => shown[i].Id).ToList(), Note = note.Text.Trim(),
            };
            return Ui.Try(() =>
            {
                data.Validate();
                using var s = _host.Open();
                if (existing == null) s.Plan.Create(data); else s.Plan.Update(existing.Id, data);
            });
        });
        if (dlg.ShowDialog(this) == DialogResult.OK) Reload();
    }
}
