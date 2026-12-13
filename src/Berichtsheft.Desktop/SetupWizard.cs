using Berichtsheft.Core.Dtos;
using Berichtsheft.Core.Hosting;
using Berichtsheft.Core.Models;
using Berichtsheft.Core.Signature;

namespace Berichtsheft.Desktop;

/// <summary>First start: asks only what is needed, step by step, and leaves everything else at its default (changeable
/// later under Extras > Einstellungen). Also reachable via Hilfe > Einrichtungsassistent. The first page asks who uses the
/// program: an Azubi gets the steps for the first Bericht; an Ausbilder only gives a name and a signature and the program
/// then starts in the Ausbilder mode. Nothing is saved before "Fertig"; "Später" closes it and it comes back at the next
/// start until a name is set.</summary>
internal sealed class SetupWizard : Form
{
    private static readonly string[] States = { "", "BW", "BY", "BE", "BB", "HB", "HH", "HE", "MV", "NI", "NW", "RP", "SL", "SN", "ST", "SH", "TH" };
    private static readonly string[] StateNames =
    {
        "(keins – keine Feiertage)", "Baden-Württemberg", "Bayern", "Berlin", "Brandenburg", "Bremen", "Hamburg", "Hessen",
        "Mecklenburg-Vorpommern", "Niedersachsen", "Nordrhein-Westfalen", "Rheinland-Pfalz", "Saarland", "Sachsen",
        "Sachsen-Anhalt", "Schleswig-Holstein", "Thüringen",
    };
    private static readonly string[] Professions =
    {
        "Fachinformatiker für Systemintegration", "Fachinformatiker für Anwendungsentwicklung",
        "Fachinformatiker für Digitale Vernetzung", "Fachinformatiker für Daten- und Prozessanalyse",
    };

    private readonly AppHost _host;
    private readonly AppSettings _cfg;
    private readonly List<UnitOut> _units;
    private readonly List<DepartmentOut> _topics;
    private readonly bool _hasRotation;
    private byte[]? _signature;

    private readonly Label _title = new() { AutoSize = true, Font = new Font("Segoe UI Semibold", 14f), Margin = new Padding(0) };
    private readonly Label _step = new() { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(0, 4, 0, 0) };
    private readonly Panel _body = new() { Dock = DockStyle.Fill, Padding = new Padding(Ui.Gap, 0, Ui.Gap, 0) };
    private enum For { Both, Azubi, Trainer }
    private readonly List<(string Title, Control Page, Func<bool> Leave, For Who)> _pages = new();
    private List<(string Title, Control Page, Func<bool> Leave, For Who)> Active =>
        _pages.Where(p => p.Who == For.Both || p.Who == (IsTrainer ? For.Trainer : For.Azubi)).ToList();
    private int _index;
    private readonly Button _back, _next, _later;

    // page 1: who uses the program
    private readonly RadioButton _roleAzubi = new() { Text = "Ich bin Azubi – ich schreibe meine Berichte", AutoSize = true, Margin = new Padding(0, 0, 0, 6) };
    private readonly RadioButton _roleTrainer = new() { Text = "Ich bin Ausbilder/in – ich unterschreibe fertige Berichte", AutoSize = true };
    // Ausbilder: name and signature
    private readonly TextBox _trainerName = new() { Width = 260 };
    private readonly Label _trainerSigState = new() { AutoSize = true, Margin = new Padding(6, 8, 0, 0) };
    private byte[]? _trainerSignature;
    // page 2: about you
    private readonly TextBox _name = new(), _company = new();
    private readonly ComboBox _profession = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly DateTimePicker _start = new() { Format = DateTimePickerFormat.Short, Width = 120 };
    private readonly DateTimePicker _end = new() { Format = DateTimePickerFormat.Short, Width = 120, ShowCheckBox = true };
    private readonly ComboBox _state = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    // page 3: Abteilung and working hours
    private readonly ComboBox _unit = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckedListBox _unitTopics = new() { CheckOnClick = true, Height = 150, IntegralHeight = false };
    private readonly CheckBox _plan = new() { Text = "Als Einsatz in die Planung eintragen (ab dieser Woche)", AutoSize = true, Checked = true };
    private readonly NumericUpDown _hours = new() { Minimum = 1, Maximum = 24, DecimalPlaces = 1, Increment = 0.5m, Width = 70 };
    private readonly NumericUpDown _schoolHours = new() { Minimum = 1, Maximum = 24, DecimalPlaces = 1, Increment = 0.5m, Width = 70 };
    // page 4: signature
    private readonly Label _sigState = new() { AutoSize = true, Margin = new Padding(6, 8, 0, 0) };
    // page 5: done
    private readonly Label _summary = new() { AutoSize = true, MaximumSize = new Size(520, 0) };
    private readonly CheckBox _createFirst = new() { Text = "Jetzt den ersten Bericht erstellen", AutoSize = true, Checked = true, Margin = new Padding(0, 12, 0, 0) };

    /// <summary>After "Fertig": open "Neuer Bericht" right away.</summary>
    public bool CreateFirstReport => DialogResult == DialogResult.OK && !IsTrainer && _createFirst.Checked;

    /// <summary>The Ausbilder role was chosen: only name and signature, the program runs in the Ausbilder mode.</summary>
    public bool IsTrainer => _roleTrainer.Checked;

    public SetupWizard(AppHost host)
    {
        _host = host;
        Ui.Dialog(this, "Einrichtung", 600, 540);
        using (var s = _host.Open())
        {
            _cfg = s.Settings.Get();
            _units = s.Units.List(onlyActive: true);
            _topics = s.Catalog.ListDepartments(onlyActive: true, kind: "topic");
            _hasRotation = s.Plan.List().Any(p => p.Kind == "rotation");
            _signature = s.Settings.GetDefaultSignature();
            _trainerSignature = s.Settings.GetTrainerSignature();
        }

        var header = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(Ui.Gap, Ui.Gap, Ui.Gap, 8) };
        header.Controls.AddRange(new Control[] { _title, _step });

        _next = Ui.Primary(Ui.Button("Weiter", (_, _) => Next()));
        _back = Ui.Button("Zurück", (_, _) => ShowPage(_index - 1));
        _later = Ui.Button("Später", (_, _) => { DialogResult = DialogResult.Cancel; });
        CancelButton = _later;
        var bar = Ui.ButtonBar(DockStyle.Bottom, _next, _back, _later);
        bar.FlowDirection = FlowDirection.RightToLeft; // Weiter on the right, as in every Windows wizard

        BuildPages();
        Controls.Add(_body);
        Controls.Add(bar);
        Controls.Add(header);
        ShowPage(0);
    }

    // ------------------------------------------------------------ pages
    private void BuildPages()
    {
        var welcome = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true };
        welcome.Controls.Add(Paragraph(
            "Der Berichtsheft Generator erstellt wöchentliche Ausbildungsnachweise: Er füllt sie aus Textbausteinen, " +
            "rechnet Stunden und Kalenderwochen aus und unterschreibt sie. Ausbilder unterschreiben damit fertige Berichtshefte " +
            "per Drag & Drop.\n\nWer nutzt das Programm?"));
        var roles = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Padding = new Padding(Ui.Gap, 8, Ui.Gap, 8) };
        roles.Controls.AddRange(new Control[] { _roleAzubi, _roleTrainer });
        welcome.Controls.Add(roles);
        welcome.Controls.Add(Paragraph(
            "Danach trägst du nur das Nötigste ein. Alles lässt sich später unter Extras > Einstellungen ändern; diesen Assistenten " +
            $"findest du unter Hilfe.\n\nDie Daten liegen hier:\n{_host.Config.DataDir}"));
        _roleTrainer.Checked = _cfg.IsTrainer;
        _roleAzubi.Checked = !_cfg.IsTrainer;
        _roleAzubi.CheckedChanged += (_, _) => ShowPage(_index); // step count changes with the role
        _pages.Add(("Willkommen", welcome, () => true, For.Both));

        _trainerName.Text = _cfg.TrainerName;
        var trainerSig = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
        trainerSig.Controls.Add(Ui.Button("Unterschrift festlegen…", (_, _) => SetTrainerSignature(), 170));
        trainerSig.Controls.Add(_trainerSigState);
        UpdateSignatureState();
        var trainer = Page(
            Ui.Form(("Dein Name:", _trainerName), ("Unterschrift:", trainerSig)),
            Hint("Mehr brauchst du nicht: Deine Unterschrift wird einmal gespeichert und in das Ausbilder-Feld jedes Berichtshefts " +
                 "gesetzt, das du ins Fenster ziehst (PDF oder Word)."));
        _pages.Add(("Name und Unterschrift", trainer, LeaveTrainer, For.Trainer));

        _profession.Items.AddRange(Professions);
        if (_cfg.Profession.Length > 0 && !Professions.Contains(_cfg.Profession)) _profession.Items.Add(_cfg.Profession);
        _profession.SelectedIndex = _cfg.Profession.Length == 0 ? -1 : _profession.Items.IndexOf(_cfg.Profession);
        _state.Items.AddRange(StateNames);
        _state.SelectedIndex = Math.Max(0, Array.IndexOf(States, _cfg.FederalState));
        _name.Text = _cfg.TraineeName;
        _company.Text = _cfg.Company;
        _start.Value = (_cfg.TrainingStartDate ?? DateOnly.FromDateTime(DateTime.Today)).ToDateTime(TimeOnly.MinValue);
        _end.Checked = _cfg.TrainingEndDate != null;
        if (_cfg.TrainingEndDate is { } end) _end.Value = end.ToDateTime(TimeOnly.MinValue);
        else _end.Value = _start.Value.AddYears(3);
        var about = Page(
            Ui.Form(("Dein Name:", _name), ("Ausbildungsbetrieb:", _company), ("Beruf / Fachrichtung:", _profession),
                ("Ausbildungsbeginn:", _start), ("Ausbildungsende:", _end), ("Bundesland:", _state)),
            Hint("Name und Betrieb stehen im Kopf jedes Berichts. Beruf und Ausbildungsbeginn bestimmen die Lernfelder der Berufsschule " +
                 "und die Nummer des Berichts. Das Bundesland trägt die Feiertage ein."));
        _pages.Add(("Über dich", about, LeaveAbout, For.Azubi));

        _unit.Items.Add("(später wählen)");
        _unit.Items.AddRange(_units.Select(u => (object)u.Name).ToArray());
        foreach (var t in _topics) _unitTopics.Items.Add(t.Name);
        _unit.SelectedIndexChanged += (_, _) =>
        {
            var ids = (_units.ElementAtOrDefault(_unit.SelectedIndex - 1)?.TopicIds ?? new()).ToHashSet();
            for (var i = 0; i < _topics.Count; i++) _unitTopics.SetItemChecked(i, ids.Contains(_topics[i].Id));
            _unitTopics.Enabled = _plan.Enabled = _unit.SelectedIndex > 0;
        };
        _unit.SelectedIndex = _units.Count == 1 ? 1 : 0;
        _plan.Checked = !_hasRotation; // an existing Planung is not overwritten
        _plan.Visible = !_hasRotation;
        _hours.Value = Math.Clamp((decimal)_cfg.HoursPerDay, _hours.Minimum, _hours.Maximum);
        _schoolHours.Value = Math.Clamp((decimal)_cfg.SchoolHoursPerDay, _schoolHours.Minimum, _schoolHours.Maximum);
        var work = Page(
            Ui.Form(("Abteilung:", _unit), ("Themen:", _unitTopics), ("", _plan),
                ("Stunden pro Arbeitstag:", _hours), ("Stunden pro Schultag:", _schoolHours)),
            Hint("Die Abteilung ist, wo du gerade eingesetzt bist; ihre Themen sind vorausgewählt. Aus deren Textbausteinen entstehen " +
                 "die Einträge der Betriebstage. Berufsschultage wählst du pro Woche im Bericht oder als Zeitraum in der Planung."));
        _pages.Add(("Wo du gerade arbeitest", work, () => true, For.Azubi));

        var sigRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(Ui.Gap) };
        sigRow.Controls.Add(Ui.Button("Unterschrift festlegen…", (_, _) => SetSignature(), 170));
        sigRow.Controls.Add(_sigState);
        UpdateSignatureState();
        var sign = Page(sigRow, Hint("Optional: Zeichne deine Unterschrift einmal mit Maus oder Stift (oder wähle ein Bild). Sie wird als " +
                                     "Standard-Unterschrift gespeichert und beim Unterschreiben vorgeschlagen. Du kannst das auch überspringen."));
        _pages.Add(("Deine Unterschrift", sign, () => true, For.Azubi));

        var done = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(Ui.Gap) };
        done.Controls.Add(_summary);
        done.Controls.Add(_createFirst);
        _pages.Add(("Fertig", done, () => true, For.Both));

        foreach (var (_, page, _, _) in _pages) { page.Dock = DockStyle.Fill; page.Visible = false; _body.Controls.Add(page); }
    }

    private static Control Page(Control content, Label hint)
    {
        var p = new Panel { Dock = DockStyle.Fill };
        content.Dock = DockStyle.Top;
        hint.Dock = DockStyle.Top;
        p.Controls.Add(content);
        p.Controls.Add(hint); // docked top, added last = shown first
        return p;
    }

    private static Label Hint(string text) =>
        new() { Text = text, AutoSize = true, MaximumSize = new Size(540, 0), ForeColor = SystemColors.GrayText, Padding = new Padding(Ui.Gap, 0, Ui.Gap, 0) };

    private static Control Paragraph(string text) =>
        new Label { Text = text, AutoSize = true, MaximumSize = new Size(540, 0), Padding = new Padding(Ui.Gap, 4, Ui.Gap, 0) };

    // ------------------------------------------------------------ navigation
    private void ShowPage(int index)
    {
        var pages = Active;
        _index = Math.Clamp(index, 0, pages.Count - 1);
        foreach (var p in _pages) p.Page.Visible = p.Page == pages[_index].Page;
        _title.Text = pages[_index].Title;
        _step.Text = $"Schritt {_index + 1} von {pages.Count}";
        _back.Visible = _index > 0;
        var last = _index == pages.Count - 1;
        _next.Text = last ? "Fertig" : "Weiter";
        AcceptButton = _next;
        _createFirst.Visible = !IsTrainer;
        if (last) _summary.Text = IsTrainer ? TrainerSummary() : Summary();
    }

    private void Next()
    {
        var pages = Active;
        if (!pages[_index].Leave()) return;
        if (_index < pages.Count - 1) { ShowPage(_index + 1); return; }
        if (Save()) DialogResult = DialogResult.OK;
    }

    private bool LeaveAbout()
    {
        if (_name.Text.Trim().Length == 0) { Ui.Info("Bitte deinen Namen eintragen – er steht im Kopf jedes Berichts."); _name.Focus(); return false; }
        if (_profession.SelectedIndex < 0) { Ui.Info("Bitte deinen Beruf bzw. deine Fachrichtung wählen."); _profession.Focus(); return false; }
        if (_end.Checked && _end.Value.Date <= _start.Value.Date) { Ui.Info("Das Ausbildungsende muss nach dem Ausbildungsbeginn liegen."); return false; }
        return true;
    }

    private bool LeaveTrainer()
    {
        if (_trainerName.Text.Trim().Length == 0) { Ui.Info("Bitte deinen Namen eintragen."); _trainerName.Focus(); return false; }
        if (_trainerSignature == null) { Ui.Info("Bitte deine Unterschrift festlegen – sie wird in jedes Berichtsheft gesetzt, das du unterschreibst."); return false; }
        return true;
    }

    private string TrainerSummary() =>
        "Das wird gespeichert:\n\n" +
        $"• Name: {_trainerName.Text.Trim()}\n• Unterschrift: gespeichert\n\n" +
        "Das Programm startet ab jetzt im Ausbilder-Modus. Ziehe fertige Berichtshefte (PDF oder Word, auch ganze Ordner) ins " +
        "Fenster: Sie werden unterschrieben und in einem Unterordner neben den Dateien gespeichert – die Originale bleiben unverändert.";

    private UnitOut? SelectedUnit => _units.ElementAtOrDefault(_unit.SelectedIndex - 1);
    private List<int> CheckedTopics => _unitTopics.CheckedIndices.Cast<int>().Select(i => _topics[i].Id).ToList();

    private string Summary()
    {
        var lines = new List<string>
        {
            $"Name: {_name.Text.Trim()}" + (_company.Text.Trim().Length > 0 ? $", {_company.Text.Trim()}" : ""),
            $"Beruf: {_profession.SelectedItem}",
            $"Ausbildung: ab {Ui.Date(DateOnly.FromDateTime(_start.Value))}" + (_end.Checked ? $" bis {Ui.Date(DateOnly.FromDateTime(_end.Value))}" : ""),
            $"Feiertage: {StateNames[Math.Max(0, _state.SelectedIndex)]}",
            SelectedUnit is { } u ? $"Abteilung: {u.Name} ({CheckedTopics.Count} Themen)" + (_plan.Visible && _plan.Checked ? ", in der Planung eingetragen" : "") : "Abteilung: später wählen",
            $"Arbeitszeit: {_hours.Value:0.#} Std. pro Arbeitstag, {_schoolHours.Value:0.#} Std. pro Schultag",
            $"Unterschrift: {(_signature != null ? "gespeichert" : "noch keine")}",
        };
        return "Das wird gespeichert:\n\n" + string.Join("\n", lines.Select(l => "• " + l)) +
               "\n\nDanach erstellst du Berichte über „Neuer Bericht…“ im Hauptfenster. Die Woche, die Abteilung und die Tage sind dort schon vorausgefüllt.";
    }

    // ------------------------------------------------------------ signature and saving
    private void SetSignature()
    {
        using var f = new SignForm(hasDefault: false, "Deine Unterschrift:", showSaveDefault: false);
        if (f.ShowDialog(this) != DialogResult.OK || f.Result?.Image == null) return;
        Ui.Try(() => _signature = ImageSignature.NormalizeSignatureImage(ImageSignature.DecodeDataUrl(f.Result.Image)));
        UpdateSignatureState();
    }

    private void SetTrainerSignature()
    {
        using var f = new SignForm(hasDefault: false, "Deine Unterschrift:", showSaveDefault: false);
        if (f.ShowDialog(this) != DialogResult.OK || f.Result?.Image == null) return;
        Ui.Try(() => _trainerSignature = ImageSignature.NormalizeSignatureImage(ImageSignature.DecodeDataUrl(f.Result.Image)));
        UpdateSignatureState();
    }

    private void UpdateSignatureState()
    {
        _sigState.Text = _signature != null ? "✓ gespeichert" : "noch keine";
        _trainerSigState.Text = _trainerSignature != null ? "✓ festgelegt" : "noch keine";
    }

    private bool Save() => IsTrainer ? SaveTrainer() : SaveAzubi();

    /// <summary>Ausbilder: only name, signature and the mode; the Azubi settings keep their values.</summary>
    private bool SaveTrainer() => Ui.Try(() =>
    {
        _cfg.Role = "ausbilder";
        _cfg.TrainerName = _trainerName.Text.Trim();
        _cfg.TrainerModeEnabled = true;
        _cfg.Validate();
        using var s = _host.Open();
        s.Settings.Update(_cfg);
        s.Settings.SetTrainerSignature(_trainerSignature);
    });

    private bool SaveAzubi() => Ui.Try(() =>
    {
        _cfg.Role = "azubi";
        _cfg.TraineeName = _name.Text.Trim();
        _cfg.Company = _company.Text.Trim();
        _cfg.Profession = _profession.SelectedItem as string ?? "";
        _cfg.TrainingStartDate = DateOnly.FromDateTime(_start.Value);
        _cfg.TrainingEndDate = _end.Checked ? DateOnly.FromDateTime(_end.Value) : null;
        _cfg.FederalState = States[Math.Max(0, _state.SelectedIndex)];
        _cfg.HoursPerDay = (double)_hours.Value;
        _cfg.SchoolHoursPerDay = (double)_schoolHours.Value;
        _cfg.Validate();
        using var s = _host.Open();
        s.Settings.Update(_cfg);
        if (_signature != null) s.Settings.SetDefaultSignature(_signature);
        if (SelectedUnit is { } unit)
        {
            var topics = CheckedTopics;
            if (topics.Count > 0 && !topics.ToHashSet().SetEquals(unit.TopicIds)) // the Themen chosen here become the Abteilung's
            {
                s.Units.Update(unit.Id, new UnitIn { Name = unit.Name, Description = unit.Description, Active = unit.Active, SortOrder = unit.SortOrder, TopicIds = topics });
            }
            if (_plan.Visible && _plan.Checked)
            {
                var monday = Berichtsheft.Core.Generation.Scheduling.WeekBounds(DateOnly.FromDateTime(DateTime.Today)).Monday;
                var from = _cfg.TrainingStartDate is { } st && st > monday ? st : monday;
                var to = _cfg.TrainingEndDate ?? from.AddYears(3);
                if (to > from)
                {
                    var period = new PlanPeriodIn { Kind = "rotation", StartDate = from, EndDate = to, UnitId = unit.Id, DepartmentIds = topics };
                    period.Validate();
                    s.Plan.Create(period);
                }
            }
        }
    });
}
