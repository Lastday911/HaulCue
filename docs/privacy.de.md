# Datenschutz

HaulCue verarbeitet Telemetrie lokal zwischen ETS2-Plugin, Begleitanwendung und
NVDA. Es enthält keine Laufzeit-Netzwerkverbindung, Cloud-Telemetrie, Nutzungsanalyse,
automatische Updateprüfung oder Uploadfunktion. Entwicklung, bewusste Downloads
und eine spätere Cloud-Signierung sind davon getrennte Vorgänge.

Einstellungen, begrenzte technische Logs und letzter Crashbericht liegen unter
`%LOCALAPPDATA%\HaulCue`, im ausdrücklich aktivierten portablen Modus unter `data`
neben der EXE. Technische Logs enthalten keine Fahr-Snapshots oder Tastatureingaben.
Der letzte Fehlerbericht enthält Zeitpunkt, Fehlertyp, Fehlernummer und Buildkennung.
Die Diagnoseversion ergänzt höchstens 16 Aufrufstellen aus eigenen HaulCue-Modulen:
Modulkennung (App/Core/Telemetry), numerisches Methoden-Token und IL-Offset. Diese
lassen sich offline nur mit dem passenden Build zuordnen. Keine Dateipfade,
Methodenargumente, Exception-Nachrichten oder Speicherabbilder werden gespeichert.
Auf dem sicheren Desktop wird nicht gesprochen.

Die schriftliche Meldungsanzeige hält bis zu 100 Meldungen mit jeweils höchstens
4000 Zeichen plus Kürzungszeichen ausschließlich im Arbeitsspeicher. Darin können
angesagte Spielnamen stehen. Erkanntes Sperren oder Programmende löscht den Verlauf;
er wird weder in technische Logs geschrieben noch automatisch als Datei gespeichert.

Nur ein bewusster Befehl im Fenster oder im Tray startet eine Diagnoseaufnahme. Standardmäßig werden
sämtliche Telemetrietexte durch pro Aufnahme stabile, zufällig geschlüsselte
Kennungen ersetzt. Echte Namen erfordern `diagnostics.includeNames: true` und
Neustart. Die Position des LKW in der Spielwelt wird nur mit
`diagnostics.includePosition: true` aufgezeichnet. Auch redigierte Fahrverläufe können persönlich sein. Grenzen und
Löschung: [Diagnose](diagnostics.de.md). Alte Aufnahmen werden nicht automatisch gelöscht.

Der Kartenindex für Tankstellen- und Schlafplatzhinweise entsteht lokal aus den
installierten Spieldateien und bleibt auf diesem Rechner. HaulCue liest ihn nur
und überträgt weder ihn noch die Position irgendwohin.

Die Abfrage „Nächste Straße“ legt auf Ihren Tastendruck einen Konsolenbefehl mit
der Position des LKW in der Spielwelt in die Windows-Zwischenablage und ersetzt
deren bisherigen Inhalt. Der Eintrag ist so markiert, dass Windows ihn weder in
den Zwischenablageverlauf aufnimmt noch auf andere Geräte synchronisiert. Andere
laufende Programme können die Zwischenablage wie immer lesen.

Fehlerberichte nur bewusst teilen, vorher Namen/Pfade/Fahrdaten entfernen.
Niemals Passwörter, komplette Profile oder ungeprüfte game.log.txt-Dateien posten.
Einladungen zu externen Tests dürfen keine stillen Uploads aktivieren.
