# HaulCue-Telemetrie-Plugin installieren

## Pluginfehler: zuerst prüfen

- **Keine Telemetrie:** Im Spiel Profil und Fahrt vollständig laden. HaulCue wartet
  auch bei fehlender DLL weiter; ein Wartezustand beweist keine erfolgreiche Installation.
- **Inkompatibles Protokoll:** Erwartete/gefundene Version aus der Fehlermeldung
  notieren. Nur App und Plugin aus demselben geprüften ZIP verwenden. Unbekannte
  Major-Versionen werden nicht gelesen. Keine fremde DLL umbenennen.
- **DLL blockiert oder nicht geladen:** ZIP-Herkunft und SHA-256 prüfen. Bei einer
  Windows-Sicherheitswarnung nicht pauschal Schutzfunktionen deaktivieren. Nach
  bestätigter Herkunft eine eventuelle Dateiblockierung in den Eigenschaften prüfen;
  bei Unsicherheit abbrechen. Im ETS2-`game.log.txt` nach dem Plugin-Ladefehler suchen.
  Die Datei kann Profil-/Nutzernamen enthalten: nur relevante redigierte Zeilen teilen.
- Nach jedem DLL-Austausch ETS2 vollständig beenden und neu starten. HaulCue
  allein neu zu starten lädt kein Plugin im bereits laufenden Spiel neu.

## Sichere Erstinstallation

Das Paket vollständig in einen beschreibbaren eigenen Ordner entpacken. Es
enthält .NET; keine Laufzeitinstallation ist nötig. Eine vorbereitete portable
NVDA-Kopie mit HaulCue-Erweiterung ist separat erforderlich und muss in
`nvdaPortablePath` eingetragen sein. Das Paket installiert sie nicht.
In Steam über ETS2 → Eigenschaften → Installierte Dateien → Durchsuchen den
tatsächlichen Spielordner öffnen; keine Standardpfade erraten. Bei geschütztem
Spielordner kann Windows einmalig beim Kopieren Administratorrechte verlangen.
HaulCue und ETS2 anschließend normal und niemals als Administrator starten.

1. Beenden Sie Euro Truck Simulator 2.
2. Kopieren Sie `haulcue-telemetry.dll` in den Ordner `bin\win_x64\plugins` Ihrer ETS2-Installation.
3. Starten Sie ETS2 und prüfen Sie dessen Telemetrie-SDK-Hinweis. Ein solcher Hinweis ist kein Nachweis einer digitalen Herausgebersignatur; verwenden Sie nur das zuvor geprüfte eigene Plugin.
4. Starten Sie anschließend `HaulCue.exe` ohne Administratorrechte.

Das veröffentlichte `win-x64`-Paket enthält die benötigte .NET-10- und Windows-Desktop-Laufzeit. Nutzer müssen .NET weder installieren noch aktualisieren. Eine entsprechende Aufforderung weist auf ein fehlerhaft erzeugtes Paket hin und darf in einer freigegebenen Version nicht erscheinen.

HaulCue darf auch vor ETS2 gestartet werden und startet die vorbereitete portable NVDA-Kopie bei Bedarf automatisch. Es wartet während des Spielstarts und der Profilwahl auf das Plugin und verbindet sich automatisch, sobald es bereitsteht. Ein langsamer Start führt nicht mehr nach zehn Sekunden zu einem Pluginfehler.

Wählen Sie Ihr Profil, bestätigen Sie gegebenenfalls den SDK-Hinweis und laden Sie eine Fahrt. Drücken Sie dann `Strg+Umschalt+Windows+G`, um Geschwindigkeit, Gang und Tempomat abzufragen. `Strg+Umschalt+Windows+N` nennt Reststrecke, Restzeit und Tempolimit. Solange noch keine Fahrdaten vorliegen, meldet die Abfrage deren Nichtverfügbarkeit; bei Pause wird die Ausgabe entsprechend gekennzeichnet. Bleiben die Daten auch in der geladenen Fahrt aus, prüfen Sie, ob `haulcue-telemetry.dll` zur installierten HaulCue-Version gehört und wirklich im x64-Plugin-Ordner liegt. Nach einer Plugininstallation muss ETS2 neu gestartet werden. Bei einer tatsächlich fehlenden DLL bleibt HaulCue ebenfalls im Wartezustand, da es diesen Fall während des Spielstarts nicht zuverlässig unterscheiden kann.

## Erweiterte Abfragen und Plugin-Aktualisierung

F und K liefern jetzt Kraftstoff und Kilometerstände, J den Auftrag, D den
LKW-Verschleiß und A Anhänger-/Frachtschäden. Alle verwenden weiterhin
`Strg+Umschalt+Windows` als gemeinsame Modifikatoren; Details stehen
in der Datei `hotkeys.de.md` im Dokumentationsordner.

Für die sichere Unterscheidung zwischen „kein Auftrag“ und unbekannten Daten
wurde die Plugin-DLL korrigiert. Beenden Sie ETS2 vor dem Austausch,
sichern Sie die bisherige DLL außerhalb des Plugin-Ordners und kopieren Sie
dann die zum neuen Teststand gehörende `haulcue-telemetry.dll` an dieselbe Stelle.
Das Protokoll bleibt 1.0. Lassen Sie keine zweite alte Plugin-DLL im Plugin-Ordner.
Starten Sie anschließend ETS2 und HaulCue erneut.

## NVDA-Ausgabe

Der aktuelle Stand verwendet die vorbereitete portable NVDA-2026.2-Kopie mit der Fahrtastenerweiterung. Der vollständige lokale EXE-Pfad wird einmalig in `nvdaPortablePath` hinterlegt; Standard ist `NVDA/nvda.exe` neben HaulCue. Details stehen in `configuration.de.md`. HaulCue verwendet eine laufende Zielkopie weiter oder startet sie automatisch, auch anstelle von Desktop-NVDA. Der Wechsel unterbricht Sprache kurz. Die Vorbereitung wird vor dem Wechsel geprüft; HaulCue lädt oder installiert weder NVDA noch Add-ons automatisch. Mitgeliefert wird nur der x64 NVDA Controller Client 2026.2, nicht automatisch eine vollständige NVDA-Kopie. Schlägt der begrenzte Startversuch fehl, beendet sich HaulCue. Ein Fehlerdialog erscheint nur außerhalb des ETS2-Vordergrunds auf dem normalen Windows-Desktop; andernfalls bleibt der Fehler lokal zurückgestellt. Auf dem sicheren Desktop erfolgt kein NVDA-Start.

Eine neue manuelle Abfrage sowie Strg allein verwenden `nvdaController_cancelSpeech`. Dieser NVDA-Befehl beendet die gesamte aktuell laufende NVDA-Sprachausgabe und kann deshalb auch eine Meldung eines anderen Programms abbrechen. Anschließend spricht HaulCue bei einer manuellen Abfrage ausschließlich die neue Antwort. Zum erneuten Abfragen drücken Sie dieselbe Tastenkombination noch einmal; dabei werden die aktuellen Daten verwendet. Einen separaten Wiederholen-Hotkey gibt es nicht.

## Aktualisierung und Entfernung

Vor Aktualisierungen HaulCue und ETS2 beenden. Einstellungen und benötigte lokale
Diagnosen sichern. Das neue ZIP separat vollständig entpacken und seine Prüfsumme
verifizieren; keine einzelne EXE in ein altes Laufzeitpaket mischen. Nur die eigene
`haulcue-telemetry.dll` ersetzen, alte Kopie außerhalb des Pluginordners aufbewahren.
Fremde Plugins weder verschieben noch löschen. Es gibt keine automatische Updateprüfung.

Zur Entfernung HaulCue und ETS2 beenden und ausschließlich
`bin\win_x64\plugins\haulcue-telemetry.dll` entfernen. Den eigenen HaulCue-Paketordner
bei Bedarf löschen. `%LOCALAPPDATA%\HaulCue` beziehungsweise den ausdrücklich
portablen `data`-Ordner nur nach eigener Datensicherung entfernen. NVDA und dessen
andere Add-ons bleiben erhalten. Die separat installierte HaulCue-Erweiterung nur
bewusst über die Add-on-Verwaltung der betreffenden NVDA-Kopie entfernen.
