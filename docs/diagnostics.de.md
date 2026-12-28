# Hauptfenster, Tray-Menü und lokale Diagnose

## Hauptfenster

HaulCue öffnet beim Start ein Fenster mit fünf Bereichen. Steht ETS2 im
Vordergrund, bleibt es zu. Die Liste links wechselt den Bereich mit den
Pfeiltasten oder per Klick, von überall mit Strg+Tab und Strg+Umschalt+Tab.

- **Übersicht:** Zustand von Telemetrie, NVDA, Kartendaten und
  Diagnoseaufzeichnung, jeweils mit der passenden Schaltfläche. Außerdem
  HaulCue neu starten und beenden.
- **Abfragen:** alle zwölf Abfragen als Schaltflächen mit ihrem Kürzel, darunter
  die letzte Meldung als Text und „Sprache stoppen“.
- **Meldungen:** die letzten bis zu 100 Meldungen zum Nachlesen.
- **Einstellungen:** siehe [Konfiguration](configuration.de.md).
- **Hilfe:** Anleitungen, Aufzeichnungs- und Logordner, Konfigurationsdatei und
  die Version.

Schließen oder Escape versteckt das Fenster nur; Kürzel und Ansagen laufen
weiter. Wieder öffnen: HaulCue.exe noch einmal starten, auf das Symbol im
Infobereich klicken oder dort „HaulCue öffnen“ wählen. Automatische Meldungen
öffnen das Fenster nie.

„Karte importieren“ startet das getrennte Kartenimportprogramm, das noch nicht
veröffentlicht ist. Der Pfad dazu
steht in den Einstellungen unter „Programme“. Der Import dauert etwa eine
Minute; danach HaulCue neu starten.

## Tray-Menü

Drücken Sie Windows+B, wählen Sie das
HaulCue-Symbol und öffnen Sie das Menü mit der Kontextmenütaste oder
Umschalt+F10. Gegebenenfalls zuerst die ausgeblendeten Symbole öffnen.
Pfeiltasten wählen einen Eintrag, Eingabe führt ihn aus, Escape schließt.
NVDA liest die normalen Windows-Menüeinträge. Dieser bewusst angeforderte
Fokuswechsel ist erlaubt; automatische Meldungen öffnen das Menü niemals.

Das Menü enthält HaulCue öffnen, Einstellungen, Verbindungsstatus, NVDA testen,
Meldungen anzeigen, Konfigurationsdatei öffnen, Logordner öffnen,
Diagnoseaufzeichnung starten/stoppen, Über HaulCue,
HaulCue neu starten und Beenden. Der Status wird beim Öffnen aktualisiert;
Auswahl liest ihn über den geschützten NVDA-Ausgabepfad vor. Beim Öffnen der
Konfiguration erinnert ein Dialog daran, dass Änderungen erst nach Neustart gelten.
Ein Neustart beendet eine laufende Diagnoseaufzeichnung.

„NVDA testen“ zeigt im Bereich „Meldungen“ den Testsatz „HaulCue NVDA-Sprachtest.“.
Nach dem Fensterwechsel wird der Satz an NVDA gesendet; erkannte Verbindungsfehler
werden dort angezeigt. Eine erfolgreiche Übergabe beweist nicht, dass die
Sprache tatsächlich hörbar war.

Antwortet NVDA während des Betriebs nicht, etwa bei einem NVDA-Neustart, läuft
HaulCue weiter. Meldungen aus dieser Zeit gehen verloren und werden nicht
nachgeholt, auch Warnungen nicht. Sobald NVDA wieder antwortet, spricht HaulCue
ohne eigenen Neustart weiter; das kann etwa eine Sekunde dauern. Dabei kann
HaulCue einmal die gerade laufende NVDA-Sprache abbrechen.

„Meldungen anzeigen“ öffnet die letzten bis zu 100 zur Sprachausgabe übergebenen
Texte, auch wenn die anschließende Sprachübergabe scheiterte. Lange Texte werden
nach 4000 Zeichen gekürzt. „Aktualisieren“ lädt den aktuellen Stand; Tab wechselt
zwischen Text und Schaltflächen, Escape schließt. Automatische Meldungen öffnen
kein Fenster und aktualisieren den Lesetext nicht während des Lesens. Der Verlauf
liegt nur im Arbeitsspeicher, kann Spielnamen enthalten und wird bei erkanntem
Sperrbildschirm sowie beim Beenden verworfen.

## Was gespeichert wird

Standard: `%LOCALAPPDATA%\HaulCue`. Mit ausdrücklich angelegter `portable.flag`
neben der EXE: `data` neben der EXE. Unterordner:

- `logs`: höchstens fünf technische Dateien mit je maximal etwa 1 MB.
  Der historische Dateiname `plugin-failures.jsonl` bleibt erhalten; heute
  enthält diese Familie auch Start, Ende, Verbindungswechsel und technische
  Fehlercodes. Keine 10-Hz-Snapshots, Namen, Tastatureingaben oder Fehlertexte.
- `crashes`: letzter begrenzter Fehlerbericht (`last-error.json`). Die Diagnoseversion
  ergänzt höchstens 16 numerisch bezeichnete Aufrufstellen eigener Module, ohne
  Dateipfade, Argumente, Fehlertexte oder Fahrtdaten. Bei Windows-Fehlern steht
  zusätzlich der numerische Code in `NativeErrorCode`. Buildkennung und mitgelieferte
  Programmdateien zur Zuordnung bewahren. Kein vollständiger Speicherabzug.
- `diagnostics`: ausschließlich ausdrücklich gestartete Aufzeichnungen
  `recording-…​.haulcue.jsonl`. Vom geöffneten Logordner eine Ebene nach oben
  und dann in `diagnostics` wechseln.

Eine Aufnahme endet manuell, beim Programmende, nach zwei Stunden oder vor
250.000.000 Bytes. Ein begrenzter Schreibpuffer schützt die Telemetrie-Abfragen.
Bei Überlauf oder Schreibfehler wird abgebrochen und ein Hinweis über den
geschützten Ausgabepfad versucht. Eine beschädigte oder nicht sauber abgeschlossene
Datei gilt nicht als vollständiges Replay. Stop/Programmende warten höchstens
zwei Sekunden auf die Aufzeichnung und fordern danach einen Schreibabbruch an;
ein hängender Treiber darf das Programm nicht festhalten. Solche Dateien sind
möglicherweise unvollständig. Jede Aufnahme ist einzeln begrenzt;
es gibt noch keine automatische Löschung älterer Aufnahmen. Löschen Sie nicht
mehr benötigte Aufnahmen selbst, um den Gesamtplatz zu begrenzen.

Fracht-, Stadt-, Firmen-, Kennzeichen- und weitere Textwerte werden standardmäßig
durch zufällig geschlüsselte, innerhalb einer Aufnahme stabile Kennungen ersetzt.
Dadurch bleiben erkennbare Identitätswechsel für Regeltests erhalten. Der Schlüssel
wird nicht gespeichert. Nur `diagnostics.includeNames: true` in den Einstellungen
und ein Neustart erlauben echte Namen. Die Position des LKW in der Spielwelt
wird nur mit `diagnostics.includePosition: true` und einem Neustart
aufgezeichnet, unabhängig von der Namensoption. Auch redigierte Aufnahmen
enthalten Fahrverläufe und sollten bewusst behandelt werden. Es gibt keinen
Upload.

## Backend-Fehler und eindeutiger Teststand

Unter „Über HaulCue“ stehen Version und Quellcommit des tatsächlich gestarteten
Programms. Dieselbe eingebaute Kennung steht im Startprotokoll als `Build` und
in Fehlerberichten. Nicht anhand des Änderungsdatums einer EXE auswählen.
Im Entwicklungsworkspace ist ausschließlich `out\versions\latest\HaulCue.exe`
der aktuelle Startpunkt; frühere Stände liegen unter `out\versions\archived`.
`scripts/Set-LatestBuild.ps1` prüft den vollständigen Hashmanifest-Inhalt eines
frisch gebauten Pakets, archiviert den Vorgänger und tauscht den Ordner aus.
HaulCue muss beendet sein; NVDA und ETS2 werden nicht beendet. Bei `portable.flag`
oder `data` wird zum Schutz lokaler Einstellungen keine automatische Übernahme
versucht. SHA-256 erkennt Änderungen, ersetzt aber keine Herausgebersignatur.

Backend-Fehler nennen nun Prozesserkennung, Speicherzugriff oder Pluginzustand
und, wenn vorhanden, den hexadezimalen Windows-/HRESULT-Code. Notieren Sie Code,
Version und ob ETS2 bereits lief. Keine Administratorrechte oder deaktivierten
Schutzfunktionen als Umgehung verwenden. Während ETS2 im Vordergrund ist, bleibt
der Fehlerdialog unterdrückt; die Meldung wird für den nächsten sicheren Start
aufbewahrt. Technische Logs enthalten keine freien Ausnahme-/Telemetrietexte.

Die bestehenden rollierenden Logs erfassen außerdem `Event: 7` (Baseline),
`Revision` und `Baseline`: 0 Start, 1 neuer Plugin-Schreiber, 2 Profilwechsel,
3 Datenlücke oder neue Ausgabebasis nach einem geschützten Desktop. Es werden
keine 10-Hz-Snapshots protokolliert. `FailureKind`: 0 fehlendes Plugin,
1 inkompatibles Protokoll, 2 nicht unterstützte Umgebung, 3 Speicher-Backend,
4 Prozesserkennung, 5 Pluginzustand. `Event: 8` meldet, dass NVDA nicht mehr
antwortet, mit dem Windows-Fehlercode in `ErrorCode` (1460 bei einem Zeitlimit);
`Event: 9` meldet, dass NVDA wieder antwortet. Beide stehen je Ausfall einmal im
Log. `ErrorCode` ist numerisch; `Dropped` meldet
verworfene Logeinträge. Logverlust oder Rollierung begrenzen den Nachweis:
Ein leeres Log ist kein bestandener Zehn-Stunden-Test. Testnachweise lokal sichern.

## Replay für Entwicklung

Versionierte JSON-Lines enthalten Sequenznummern, relative monotone Zeit in
100-Nanosekunden-Ticks, normalisierte Snapshots, Baselinegründe, Ereignisse und
den beobachteten Ausgabeschutz. Beim ersten erfassten Update wird der relevante
vorherige Warnungszustand ohne identifizierende Schlüssel als Checkpoint bewahrt.
Der echte Update und seine Ereignisse bleiben unverändert; damit ist auch ein
Aufnahmestart mitten in einer Fahrt reproduzierbar. Der Replay-Regelsatz muss
zur aufgezeichneten Version passen. Replay betrifft
Telemetrie-/Regeltests, nicht die Wiederholung von Tasten oder Fahrzeugsteuerung.
Manuelle Abfragen und tatsächlich hörbare NVDA-Sprache werden nicht aufgezeichnet.
Die internen Replay-Lesefunktionen prüfen Abschluss, Reihenfolge und Version;
es gibt noch keinen Replay-Menübefehl für Nutzer.

## Testpaket

Die ZIP ist selbstenthalten für Windows x64 und benötigt kein installiertes .NET.
Entpacken Sie sie vollständig, nicht nur HaulCue.exe. Installieren Sie das eigene
Plugin nach der Installationsanleitung. Die vorbereitete portable NVDA-Kopie mit
HaulCue-Erweiterung wird separat benötigt: Ihr `nvdaPortablePath` muss darauf
zeigen. Die ZIP enthält bewusst weder Ihre NVDA-Kopie noch deren Einstellungen.
Die automatische Startfunktion erstellt oder installiert keine solche Kopie.
Dieser Stand ist unsigniert.
