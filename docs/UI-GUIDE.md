# UI guide: words and look

The same thing has the same name everywhere – in windows, buttons, messages and the docs.

## Words

| Term | Means | Not |
|---|---|---|
| **Bericht** | one weekly Ausbildungsnachweis | Nachweis, Woche (as an object) |
| **Abteilung** | where the trainee works in that period; printed in the header and suggests its Themen | Bereich, Einsatzort |
| **Thema** | what the work in the company is about (e.g. Netzwerkverwaltung); holds Textbausteine | Fach, Kategorie |
| **Lernfeld** | a subject of the Berufsschule (LF1–LF12); holds Textbausteine | Fach, Schulfach |
| **Textbaustein** | one line that can go into a Bericht | Baustein, Snippet |
| **Eintrag** | a line in a Bericht (from a Textbaustein or typed) | Tätigkeit (only as column header) |
| **Tagesart** | Betrieb, Berufsschule, Urlaub, Feiertag, Krank, Frei | Art, Typ |
| **Berufsschule** | a Tagesart and a kind of period in the Planung – **never an Abteilung** | |
| **Planung** | Einsatz (Abteilung per period), Berufsschule blocks, Urlaub | Plan, Rotation |
| **Standard-Unterschrift** | the saved signature used for signing | gespeicherte Unterschrift |
| **Ausbildungsjahr** | 1st, 2nd, 3rd year of the training, counted from the Ausbildungsbeginn | Lehrjahr |
| **Auswertung** | days per Abteilung, Berufsschule and absences | Statistik |
| **Sollarbeitszeit** | hours a day must add up to (Stunden pro Arbeitstag / Schultag) | Sollzeit |
| **Infobereich** | the notification area of the Windows taskbar | Systray, Tray |
| **schon** | „Für diese Woche gibt es schon einen Bericht“ | bereits |

Dialog titles and buttons: *… hinzufügen*, *… bearbeiten*, *Löschen*. A button or menu item that opens another
window ends with „…“ (*Neuer Bericht…*, *Bearbeiten…*); one that acts at once does not (*Speichern*, *Löschen*).

## Look

- All layout helpers are in `src/Berichtsheft.Desktop/Ui.cs`: `Ui.Form` (label/field rows), `Ui.ButtonBar`,
  `Ui.Button`, `Ui.OkButton`/`Ui.CancelButton`, `Ui.Grid`, `Ui.Dialog`. New windows use them instead of own sizes.
- Spacing: 12 px around the content (`Ui.Gap`); buttons are 30 px high and at least 90 px wide.
- **One primary button per window** (`Ui.Primary`, accent blue): the action the window is for – *Neuer Bericht…* in the
  main window, *Speichern* in the editor, the OK button of dialogs.
- Hints are gray (`Theme.Hint`), problems red (`Theme.Error`) – never fixed colors, so dark mode keeps working.
