# HaulCue: Konfiguration (Schema 1)

## Einstellungen im Fenster

Alle Einstellungen stehen im HaulCue-Fenster unter „Einstellungen“: Sprache,
Einheiten, automatische Ansagen, Tastenkürzel, die Pfade zur NVDA-Kopie und zum
Kartenimportprogramm sowie die Optionen der Diagnoseaufzeichnung. Die Datei muss
dafür nicht bearbeitet werden.

- „Speichern und neu starten“ schreibt die Datei und startet HaulCue neu.
  „Nur speichern“ schreibt sie; die Änderungen gelten dann ab dem nächsten Start.
- Ein doppeltes oder schon belegtes Kürzel und ein Pfad ohne vorbereitete
  NVDA-Kopie werden vor dem Speichern gemeldet. Die Datei bleibt dann unverändert.
- Die vorherige Datei bleibt als `config.json.bak` erhalten. Jedes Speichern
  ersetzt diese Sicherung.
- Wurde die Datei inzwischen außerhalb geändert, speichert HaulCue nicht. Dann
  HaulCue neu starten und die Änderung erneut vornehmen.
- Kann HaulCue wegen einer Einstellung oder der NVDA-Kopie nicht starten, öffnet
  sich ein Fenster nur mit den Einstellungen und dem Grund. Nach der Korrektur
  „Speichern und starten“ wählen. Ist ETS2 im Vordergrund, bleibt es zu.

## Die Datei

Die Datei `config.json` liegt standardmäßig unter `%LOCALAPPDATA%\HaulCue`.
Mit `portable.flag` neben HaulCue liegt sie stattdessen unter `data` neben der EXE.
Beim ersten Start wird eine vollständige Standarddatei angelegt und ihr Pfad
gesprochen. Änderungen gelten erst nach einem HaulCue-Neustart, nicht während
einer Fahrt. NVDA muss dafür nicht neu gestartet werden.

```json
{
  "schemaVersion": 1,
  "language": "auto",
  "units": "metric",
  "openWindowAtStart": true,
  "nvdaPortablePath": "NVDA/nvda.exe",
  "mapImportPath": "MapImport/HaulCue.MapImport.exe",
  "hotkeys": {
    "shortStatus": "Ctrl+Shift+Windows+S",
    "fullStatus": "Ctrl+Shift+Windows+U",
    "speed": "Ctrl+Shift+Windows+G",
    "navigation": "Ctrl+Shift+Windows+N",
    "job": "Ctrl+Shift+Windows+J",
    "fuel": "Ctrl+Shift+Windows+F",
    "damage": "Ctrl+Shift+Windows+D",
    "vehicle": "Ctrl+Shift+Windows+V",
    "trailers": "Ctrl+Shift+Windows+A",
    "distance": "Ctrl+Shift+Windows+K",
    "servicesAhead": "Ctrl+Shift+Windows+R",
    "nearestRoad": "Ctrl+Shift+Windows+Z"
  },
  "diagnostics": { "includeNames": false, "includePosition": false },
  "serviceAnnouncements": { "fuel": "always", "rest": "always" },
  "thresholds": { "fuelPercent": [20, 10, 5], "wearPercent": [5, 10, 25, 50] }
}
```

- Sprache: `auto` verwendet die Windows-Oberflächensprache (Englisch bei `en`,
  Deutsch bei `de` und als Fallback für andere Sprachen); `de` und `en` überschreiben sie ausdrücklich.
- Einheiten: `metric` oder `imperial`, unabhängig von der Sprache. Imperiale
  Kraftstoffmengen sind US-Gallonen.
- `openWindowAtStart`: `true` (Standard) öffnet das HaulCue-Fenster beim Start,
  außer ETS2 ist im Vordergrund. `false` startet nur in den Infobereich.
- `mapImportPath`: Pfad zum getrennten Kartenimportprogramm für die Schaltfläche
  „Karte importieren“. Relative Pfade beziehen sich auf den Ordner von
  HaulCue.exe. HaulCue liefert das Programm nicht mit und startet es nur auf Klick.
- Hotkeys: siehe [Tastenkombinationen](hotkeys.de.md). Strg allein stoppt die
  Sprache; dafür existiert kein konfigurierbarer Hotkey.
- `diagnostics.includeNames`: nur ausdrücklich `true` erlaubt vollständige
  Namen in einer vom Nutzer gestarteten Aufzeichnung. Diese Option startet keine
  Aufzeichnung; sie wird im Fenster oder im Tray gestartet. `false` ist der sichere Standard.
- `diagnostics.includePosition`: nur ausdrücklich `true` schreibt die Position
  des LKW in der Spielwelt in eine vom Nutzer gestartete Aufzeichnung. Die
  Option ist unabhängig von `includeNames`. `false` ist der sichere Standard.
- `serviceAnnouncements.fuel` und `serviceAnnouncements.rest`: wann Tankstellen
  beziehungsweise Schlafplätze voraus von selbst angesagt werden. `always`
  (Standard) sagt jeden erreichbaren Ort an. `whenNeeded` sagt Tankstellen ab
  höchstens 25 Prozent Tankfüllung oder unbekanntem Füllstand an und
  Schlafplätze, sobald die nächste Pause in höchstens 120 Spielminuten fällig
  ist. `off` schaltet die Ansage ab; die Abfrage R bleibt verfügbar. Ein
  unbekannter Wert wird gemeldet und lässt diese Ansage aus. Die Funktion
  braucht den lokalen Kartenindex, siehe [Tastenkombinationen](hotkeys.de.md).
- Die bestätigten Prozentschwellen sind in 0.1 fest. Andere Werte führen zu einer
  Meldung und den oben angegebenen Standards, nicht zu veränderten Warnregeln.
- Es gibt keinen `speech.provider`: HaulCue verwendet ausschließlich NVDA.

## Automatischer Start der portablen NVDA-Kopie

HaulCue verwendet die vorbereitete portable Kopie mit der Fahrtastenerweiterung.
`nvdaPortablePath` ist deren lokaler EXE-Pfad; relative Pfade beziehen sich auf
den Ordner von HaulCue.exe, nicht auf das Arbeitsverzeichnis oder den config-Ordner.
Standard ist `NVDA/nvda.exe` neben HaulCue. Ein anderer lokaler Installationsort
kann einmalig als absoluter Pfad hinterlegt werden. Keine Laufwerkssuche,
Downloads oder automatische Installation von NVDA/Add-ons.

Beim HaulCue-Start wird eine bereits laufende ausgewählte Kopie weiterverwendet.
Andernfalls startet HaulCue sie automatisch, auch anstelle von Desktop-NVDA.
Dieser ausdrücklich gewählte Wechsel beendet das bisherige NVDA und unterbricht
Sprache kurz. Vorher müssen EXE und die Dateien der Fahrtastenerweiterung im
benachbarten `userConfig` vorhanden sein. Das beweist noch nicht, dass ein Add-on
im NVDA-Profil aktiviert ist; deaktivierte Add-ons werden nicht eigenmächtig aktiviert.
Der Start erfolgt ohne erhöhte Rechte, mit `--minimal` und diesem `userConfig`.
HaulCue wartet bis zu 20 Sekunden auf den passenden Prozess, das lokale
Bereitschaftssignal der Erweiterung ab `0.1.0-dev.2` und die Controller-API.
Das Signal wird erst nach NVDAs Startabschluss gesetzt; es enthält keine Fahrdaten.
Nach Installation, Aktualisierung oder Neuladen der Erweiterung NVDA vollständig
neu starten, bevor HaulCue gestartet wird. Eine deaktivierte Erweiterung liefert
kein Signal und führt zum verständlichen Startfehler, nicht zu vorzeitiger Sprache.
Fehler brechen HaulCue ab; bei ETS2-Vordergrund oder gesperrtem Desktop wird kein
Fehlerdialog geöffnet. Auf dem sicheren Desktop wird auch kein NVDA gestartet.
HaulCue beendet NVDA weder beim eigenen Ende noch zum automatischen Zurückwechseln.
Die EXE allein reicht nicht: Die vollständige portable Kopie muss vorbereitet sein.

UTF-8-JSON ist strikt: keine Kommentare oder abschließenden Kommas. Eine einzelne
UTF-8-BOM ist erlaubt; andere Kodierungen nicht. Die Datei darf höchstens 1 MB
groß sein. Fehlende Felder erhalten Standards. Gültige bisherige Teilkonfigurationen
ohne `schemaVersion` werden im Speicher auf Schema 1 migriert, vollständig validiert
und ohne Überschreiben konkurrierender Editoränderungen installiert. Das unveränderte Original bleibt als `config.json.<Kennung>.bak`
im selben Ordner erhalten. Schema 1 wird nicht erneut umgeschrieben. Sobald ein
Feld ungültig, doppelt oder unbekannt ist, erfolgt keine Migration auf der Festplatte.
Fehlende Schreib-/Sicherungsrechte brechen eine erforderliche Migration sicher ab.
Andere Versionsnummern werden nicht als erfundene Altform interpretiert.
Wird die Übergabe unterbrochen, bleibt `config.json.migration-original` erhalten
und der Start wird sicher abgebrochen. Beide Dateien zunächst separat sichern;
HaulCue schließen und die gewünschte Konfiguration bewusst wiederherstellen.
Die Recovery-Datei erst nach gesicherter Wiederherstellung aus dem Datenordner
verschieben. Es werden nicht einfach neue Defaults über den Altstand geschrieben.

Ungültige normale Felder erhalten Standards; gültige Nachbarfelder bleiben aktiv.
Doppelte bekannte Felder sind mehrdeutig und erhalten Standards. Unbekannte Felder
werden gemeldet und ignoriert. Fehler werden gesammelt mit Datei, Feld, Zeile und
Grund gesprochen und außerhalb des ETS2-Vordergrunds angezeigt. Bei sehr langen
Listen nennt NVDA zusätzlich die vollständige lokale Fehlerdatei
`pending-hotkey-error.txt`. Am gesperrten Bildschirm bleibt jede Ausgabe still;
zurückgestellte Fehler erscheinen beim nächsten sicheren Start.

Ausnahme: Ungültige, doppelte oder belegte Hotkeys und nicht unterstützte
Schema-Versionen brechen den Start ab. Syntaxfehler oder ungültiges UTF-8 verwenden
vollständige Defaults; eine unlesbare Datei oder fehlende Schreibrechte beim
ersten Anlegen sind Startfehler. Beschädigte Dateien werden nie automatisch ersetzt.

## Sicherer Test

### Speicherorte und Prozesskontrolle

Im Standardbetrieb ist der Datenordner `%LOCALAPPDATA%\HaulCue`; mit `portable.flag`
ist es `data` neben `HaulCue.exe`. Die Schreibbarkeit wird vor NVDA-/Hotkey-Start
geprüft, auch bei vorhandener Konfiguration. Kein stilles Ausweichen auf einen
anderen Ordner. Unterordner: `logs` für neue Pluginfehlerlogs, `crashes` für den
letzten technischen Fehlerbericht und `diagnostics` für ausdrücklich gestartete Aufzeichnungen.
Vorhandene ältere Logs/Pending-Dateien im Datenordner werden nicht gelöscht.
Crashberichte enthalten Zeitpunkt, Fehlertyp und Fehlernummer, keine Fahrdaten
oder Exception-Nachricht. Ein unbeschreibbarer Ordner kann keinen Bericht erhalten.

Über Windows+B, die Pfeiltasten zum HaulCue-Symbol und die Kontextmenütaste oder
Umschalt+F10 erreichen Sie das native Tray-Menü; seine Einträge und das
Hauptfenster beschreibt die [Diagnose](diagnostics.de.md). Öffnen der Konfiguration zeigt zunächst
die Neustarterinnerung; diese bewusst gewählte Aktion darf den Fokus wechseln.
Von einem geöffneten Unterordner führt Alt+Pfeil hoch zum gemeinsamen Datenordner.

„HaulCue neu starten“ beendet Leser, Sprachausgabe und Hotkeys und gibt den
Benutzer-Mutex frei, bevor genau eine Ersatzinstanz startet. NVDA bleibt dabei
laufen. Ein weiterer Doppelklick auf die EXE meldet über die bestehende Instanz
„HaulCue läuft bereits“; es gibt keinen zweiten NVDA-Start. Der Schutz gilt auch
zwischen Windows-Sitzungen desselben Benutzers. Bei gesperrtem Bildschirm bleibt
die Meldung unterdrückt. Es gibt keinen automatischen Neustart nach einem Fehler.

Ein unerwarteter Fehler wird lokal festgehalten. Bei fokussiertem ETS2 oder
geschütztem Desktop bleibt der Dialog aus; die Erklärung folgt beim nächsten
sicheren Start. Harte Prozessabbrüche oder ein Betriebssystemabsturz können keinen
verlässlichen Bericht garantieren.

### Prüfung im Stand

1. EXE bei laufendem HaulCue erneut starten: einmal „HaulCue läuft bereits“;
   G funktioniert weiterhin, kein Spielmenü oder automatischer Fokuswechsel.
2. Tray öffnen und „HaulCue neu starten“ wählen; nach dem Start G prüfen.
   NVDA soll weiterlaufen, keine Meldung über belegte Hotkeys.
3. Konfiguration und Logordner im Tray öffnen, Beschriftung und Bedienung mit
   NVDA prüfen. Keine beschädigten Dateien während einer Fahrt testen.

### Sprache und Konfigurationsfehler

HaulCue beenden und die eigene Datei sichern. `language` auf `en` und `units` auf
`imperial` setzen, HaulCue starten und G/F prüfen. Danach HaulCue beenden, nur
`units` auf `ungueltig` setzen und erneut starten: englische Fehlermeldung mit
Datei/Feld/Zeile, weiterhin Englisch und metrische Einheiten. Die Datei muss
unverändert bleiben. Anschließend die gesicherte Konfiguration wiederherstellen.
Keine Tests mit beschädigten Dateien während einer laufenden Fahrt durchführen.
