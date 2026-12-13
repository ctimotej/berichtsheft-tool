using Berichtsheft.Core.Generation;
using Berichtsheft.Core.Hosting;
using Berichtsheft.Core.Services;

namespace Berichtsheft.Desktop;

/// <summary>Auswertung: days per Abteilung, Berufsschule (with weeks), Urlaub, Krank and Feiertag – for the whole training or
/// one Ausbildungsjahr (toggle at the top). Selecting a row lists its weeks below; a double click opens that Bericht.</summary>
internal sealed class EvaluationForm : Form
{
    private static int? _lastYear; // the toggle stays as it was while the program runs

    private readonly AppHost _host;
    private readonly FlowLayoutPanel _toggle = new() { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(Ui.Gap, Ui.Gap, Ui.Gap, 4) };
    private readonly Label _period = new() { Dock = DockStyle.Top, AutoSize = true, ForeColor = SystemColors.GrayText, Padding = new Padding(Ui.Gap, 0, Ui.Gap, 8) };
    private readonly DataGridView _rows = Ui.Grid();
    private readonly DataGridView _weeks = Ui.Grid();
    private readonly Label _weeksTitle = new() { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 8, 0, 4) };
    private int? _year;

    public EvaluationForm(AppHost host)
    {
        _host = host;
        Ui.Dialog(this, "Auswertung", 640, 560, resizable: true);
        MinimumSize = new Size(520, 420);

        _rows.Columns.Add(Ui.Col("Bereich", 40));
        _rows.Columns.Add(Ui.Col("Wochen", 14));
        _rows.Columns.Add(Ui.Col("Tage", 14));
        _rows.Columns.Add(Ui.Col("Anteil", 14));
        _rows.Columns.Add(Ui.Col("Stunden", 14));
        foreach (var i in new[] { 1, 2, 3, 4 }) _rows.Columns[i].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _rows.Columns[3].ToolTipText = "Anteil an allen Betriebstagen (bei den Abteilungen) bzw. an allen Tagen";
        _rows.SelectionChanged += (_, _) => ShowWeeks();

        _weeks.Columns.Add(Ui.Col("KW", 14));
        _weeks.Columns.Add(Ui.Col("Zeitraum", 40));
        _weeks.Columns.Add(Ui.Col("Tage", 12));
        _weeks.Columns.Add(Ui.Col("Stunden", 14));
        _weeks.Columns.Add(Ui.Col("Status", 20));
        _weeks.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0 && _weeks.Rows[e.RowIndex].Tag is int id) OpenReport(id); };

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, Padding = new Padding(Ui.Gap, 0, Ui.Gap, 0) };
        split.Panel1.Controls.Add(_rows);
        split.Panel2.Controls.Add(_weeks);
        split.Panel2.Controls.Add(_weeksTitle);
        Load += (_, _) => split.SplitterDistance = Math.Max(120, split.Height * 11 / 20);

        var hint = new Label
        {
            Dock = DockStyle.Bottom, AutoSize = true, ForeColor = SystemColors.GrayText, MaximumSize = new Size(600, 0), Padding = new Padding(Ui.Gap, 6, Ui.Gap, 0),
            Text = "Gezählt wird pro Tag: eine Woche mit 3 Betriebstagen und 2 Schultagen zählt 3 Tage für die Abteilung und 2 für die " +
                   "Berufsschule. Alle Berichte zählen, auch Entwürfe. Doppelklick auf eine Woche öffnet den Bericht.",
        };
        Controls.Add(split);
        Controls.Add(hint);
        Controls.Add(Ui.ButtonBar(DockStyle.Bottom, Ui.CancelButton(this, "Schließen")));
        Controls.Add(_period);
        Controls.Add(_toggle);

        _year = _lastYear;
        Reload();
    }

    /// <summary>"Gesamt | 1. Ausbildungsjahr | 2. … | 3. …" as a row of toggle buttons.</summary>
    private string _toggleYears = "-";

    private void BuildToggle(List<int> years)
    {
        var key = string.Join(",", years);
        if (key == _toggleYears) // same Ausbildungsjahre: only update which one is pressed
        {
            foreach (var b in _toggle.Controls.OfType<RadioButton>()) b.Checked = (int?)b.Tag == _year;
            return;
        }
        _toggleYears = key;
        _toggle.SuspendLayout();
        foreach (Control c in _toggle.Controls.Cast<Control>().ToList()) c.Dispose();
        _toggle.Controls.Clear();
        var options = new List<(string Text, int? Year)> { ("Gesamt", null) };
        options.AddRange(years.Select(y => ($"{y}. Ausbildungsjahr", (int?)y)));
        foreach (var (text, year) in options)
        {
            var b = new RadioButton
            {
                Text = text, Appearance = Appearance.Button, AutoSize = true, MinimumSize = new Size(90, Ui.ButtonHeight),
                TextAlign = ContentAlignment.MiddleCenter, Margin = new Padding(0, 0, 4, 0), Checked = year == _year, Tag = year,
            };
            b.CheckedChanged += (_, _) => { if (b.Checked && (int?)b.Tag != _year) { _year = _lastYear = (int?)b.Tag; BeginInvoke(Reload); } };
            _toggle.Controls.Add(b);
        }
        if (years.Count == 0)
            _toggle.Controls.Add(new Label { Text = "Ausbildungsjahre: dafür den Ausbildungsbeginn in den Einstellungen eintragen", AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(8, 8, 0, 0) });
        _toggle.ResumeLayout(true);
    }

    private EvaluationOut? _data;

    private void Reload()
    {
        Ui.Try(() =>
        {
            using var s = _host.Open();
            _data = s.Evaluation.Evaluate(_year);
        });
        if (_data == null) return;
        if (_data.TrainingYear == null) _year = null;
        BuildToggle(_data.Years);

        var range = _data.From is { } f && _data.To is { } t ? $"{Ui.Date(f)} – {Ui.Date(t)} · " : "";
        _period.Text = range + (_data.Reports == 1 ? "1 Bericht" : $"{_data.Reports} Berichte") + (_data.Hint != null ? "\n" + _data.Hint : "");

        _rows.Rows.Clear();
        var workDays = _data.Abteilungen.Sum(a => a.Days);
        var allDays = workDays + _data.Berufsschule.Days + _data.Absences.Sum(a => a.Days);
        foreach (var a in _data.Abteilungen) AddRow(a, a.Weeks.Count.ToString(), Share(a.Days, workDays));
        AddRow(_data.Berufsschule, _data.Berufsschule.Weeks.Count.ToString(), Share(_data.Berufsschule.Days, allDays), bold: true);
        foreach (var a in _data.Absences) AddRow(a, "–", Share(a.Days, allDays));
        var total = _rows.Rows.Add("Alle Tage", "", allDays.ToString(), "", Scheduling.FormatHours(
            _data.Abteilungen.Sum(a => a.Hours) + _data.Berufsschule.Hours + _data.Absences.Sum(a => a.Hours)));
        _rows.Rows[total].DefaultCellStyle.Font = new Font(_rows.Font, FontStyle.Bold);
        if (_rows.Rows.Count > 0) _rows.CurrentCell = _rows.Rows[0].Cells[0];
        ShowWeeks();
    }

    private void AddRow(EvaluationRow r, string weeks, string share, bool bold = false)
    {
        var label = r.Kind == "other" ? r.Label + " (nicht mehr als Abteilung angelegt)" : r.Label;
        var i = _rows.Rows.Add(label, weeks, r.Days.ToString(), share, Scheduling.FormatHours(r.Hours));
        _rows.Rows[i].Tag = r;
        if (bold) _rows.Rows[i].DefaultCellStyle.Font = new Font(_rows.Font, FontStyle.Bold);
        if (r.Days == 0) _rows.Rows[i].DefaultCellStyle.ForeColor = Theme.Hint;
    }

    private static string Share(int part, int whole) => whole > 0 && part > 0 ? $"{Math.Round(100.0 * part / whole)} %" : "";

    private void ShowWeeks()
    {
        _weeks.Rows.Clear();
        if (_rows.CurrentRow?.Tag is not EvaluationRow r) { _weeksTitle.Text = "Eine Zeile oben wählen, um ihre Wochen zu sehen."; return; }
        _weeksTitle.Text = r.Weeks.Count == 0 ? $"„{r.Label}“: keine Tage in diesem Zeitraum." : $"Wochen mit „{r.Label}“:";
        foreach (var w in r.Weeks)
        {
            var i = _weeks.Rows.Add($"{w.CalendarWeek}/{w.Year}", $"{Ui.Date(w.StartDate)} – {Ui.Date(w.EndDate)}", w.Days, Scheduling.FormatHours(w.Hours), Ui.StatusName(w.Status));
            _weeks.Rows[i].Tag = w.ReportId;
        }
    }

    private void OpenReport(int id)
    {
        using (var f = new EditorForm(_host, id)) f.ShowDialog(this);
        Reload(); // the Bericht may have changed
    }
}
