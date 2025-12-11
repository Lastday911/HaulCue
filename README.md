# HaulCue

[English](README.en.md)

HaulCue liest ETS2-Fahrinformationen über ein eigenes Plugin für das offizielle
SCS Telemetry SDK und spricht sie mit NVDA. Es steuert kein Fahrzeug und macht
die ETS2-Menüs oder den Frachtmarkt nicht zugänglich.

**Stand: unsignierte Vorabversion (Alpha). Version 0.1 ist noch nicht freigegeben.**
Windows 11 x64; ausschließlich NVDA. Die vorbereitete portable NVDA-Kopie mit
HaulCue-Erweiterung wird separat benötigt. Eine laufende Zielkopie bleibt aktiv;
andernfalls startet HaulCue sie und ersetzt gegebenenfalls Desktop-NVDA. Das kann
die Sprache kurz unterbrechen. NVDA wird beim Beenden von HaulCue nicht beendet.

## Einstieg

1. Das vollständige selbstenthaltene ZIP entpacken; .NET muss nicht installiert werden.
2. Eigenes Plugin nach der [Installationsanleitung](docs/installation/installation.de.md)
   installieren. Nur beim Kopieren in geschützte Spielordner kann UAC nötig sein.
3. Die vorbereitete portable NVDA-Kopie in der [Konfiguration](docs/configuration.de.md)
   hinterlegen. Keine automatische NVDA- oder Add-on-Installation.
4. HaulCue.exe normal starten, ETS2-Profil und Fahrt laden. Im HaulCue-Fenster
   sind alle Abfragen und Einstellungen per Klick erreichbar.
5. Strg+Umschalt+Windows+G liest Fahrtwerte; Strg allein stoppt Sprache.

Alle zwölf [Abfragekürzel](docs/hotkeys.de.md), DE/EN, metrische/imperiale Einheiten,
Kraftstoff-/Verschleißwarnungen und Auftragsereignisse sind implementiert.
Weitere Hinweise: [Fenster, Tray und Diagnose](docs/diagnostics.de.md),
[Datenschutz](docs/privacy.de.md), [Grenzen und Versionsstand](docs/compatibility.de.md),
[Lizenzen](docs/licenses.de.md), [Bauen aus dem Quellcode](docs/build.md).

## Grenzen

Keine Cloud-Telemetrie, Nutzungsanalyse oder automatische Updateprüfung.
Keine Speicherinjektion, internen ETS2-Hooks, Overlays, Bilderkennung oder
automatischen Eingaben. ATS, TruckersMP, öffentliche Betas, weitere Screenreader
und Braille sind ausgeschlossen. Gewöhnliche Mods erhalten keine Garantie.
Manuelle neue Abfragen und Strg können auch NVDA-Sprache anderer Programme stoppen.
Spielnamen können trotz anderer HaulCue-Sprache in der Spielsprache erscheinen.
Automatische Meldungen dürfen ETS2 nie den Fokus nehmen; bewusst geöffnete
Fenster und Tray-Aktionen dürfen den Fokus wechseln.

HaulCue ist unabhängig von SCS Software. Der [SCS-Hinweis](docs/legal/scs-unabhaengigkeit-und-kompatibilitaet.de.md)
beschreibt das Verhältnis zum Spiel.

## Lizenz und Beiträge

HaulCue ist Open Source unter der [MIT-Lizenz](LICENSE). Drittkomponenten
behalten ihre eigenen Lizenzen; Einzelheiten stehen in [LICENSING.md](LICENSING.md).
Fehlerberichte, Testergebnisse und Pull Requests sind willkommen; siehe
[CONTRIBUTING.md](CONTRIBUTING.md).

## Entwicklung

Build: `pwsh -File build.ps1 -Configuration Release`. Paketierung:
`pwsh -File scripts/Build-PortablePackage.ps1 -Version 0.1.0-alpha.1`.
Voraussetzungen und Tests beschreibt [docs/build.md](docs/build.md).
Das Programm ist nicht signiert; Windows SmartScreen kann deshalb warnen.
