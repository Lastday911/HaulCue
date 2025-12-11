# HaulCue: Tastenkombinationen im aktuellen Teststand

Jede Abfragekombination enthält **Strg + Umschalt + Windows**. Zum Stoppen genügt **Strg allein**, links oder rechts.

Ein separates NVDA-Add-on verhindert Sprachabbrüche durch Pfeile und WASD. Es
wird in die portable NVDA-Kopie installiert; eine Desktop-NVDA-Installation
enthält diese Erweiterung nicht.
Vorbereitung und Grenzen stehen in der [Konfiguration](configuration.de.md).
Die Abfragebelegung und die ETS2-Plugin-DLL bleiben unverändert.

| Zusätzliche Taste | Befehl | Aktueller Teststand |
|---|---|---|
| G | Fahrt | Geschwindigkeit, Gang und Tempomat |
| S | Kurzer Status | Fahrt, Kraftstoffprozent, Navigation und aktuell kritische Schäden |
| U | Vollständiger Status | Alle verfügbaren Informationen in neun Abschnitten |
| N | Navigation | Reststrecke, Restzeit und Tempolimit |
| J | Auftrag | Fracht, Ausgang/Ziel, Firmen, erwartetes Entgelt, Frist und geplante Strecke |
| F | Kraftstoff | Prozent, Menge, Kapazität und geschätzte Reichweite |
| D | Schäden und Verschleiß | Alle fünf LKW-Verschleißkomponenten einzeln |
| V | Licht und Fahrzeugzustände | Motor, Feststellbremse, Blinker, Warnblinker, Beleuchtung und Wischer |
| A | Anhänger und Fracht | Verbindung, Verschleiß und Frachtschaden je Anhänger; Auftragsfrachtschaden separat |
| K | Kilometerstände | LKW-Kilometerstand und Strecke dieser Sitzung |

Alle zehn Abfragen sind implementiert. Bei veralteter Telemetrie gilt weiterhin
die reine Nichtverfügbarkeitsmeldung.
Eine neue manuelle Abfrage
unterbricht laufende NVDA-Sprache. Auch Strg kann Sprache anderer Programme abbrechen.
Zum erneuten Abfragen drücken Sie dieselbe Tastenkombination noch einmal.
Jede Abfrage verwendet die dann aktuellen Daten, nicht eine gespeicherte Ansage.
Es gibt keinen separaten Wiederholen- oder Stop-Hotkey; R und Q sind standardmäßig
nicht belegt. Ein neuer Strg-Tastendruck leert HaulCues Warteschlange und stoppt
NVDA. Gedrückthalten und Loslassen lösen keinen weiteren Stop aus. Eine neue
Abfrage funktioniert auch dann, wenn Strg zuerst gedrückt wird. Die passive
Windows-Erkennung verschluckt keine Tasten und zeichnet keine Tastatureingaben auf.

## Fahrt und Navigation

G nennt zuerst die Geschwindigkeit, dann den angezeigten Gang (ersatzweise den
gewählten Gang, falls die Anzeige fehlt) und den Tempomat. Beispiel:
„80 Kilometer pro Stunde. Gang 12. Tempomat aktiv, 90 Kilometer pro Stunde.“
Ein deaktivierter Tempomat wird ausdrücklich als „Tempomat aus“ bezeichnet.
Negative Geschwindigkeit ab 0,1 Kilometer pro Stunde wird als Rückwärtsfahrt
gesprochen, auch wenn die gerundete Zahl null ist; darunter gilt der LKW als
stehend. Ein negativer Gang heißt „Rückwärtsgang“, Gang null „Leerlauf“.

N nennt Reststrecke und Restzeit der Spielnavigation sowie das vom Spiel gelieferte
Tempolimit. Dieses hängt auch von der ETS2-Einstellung für das Route-Advisor-
Tempolimit ab. Ein fehlendes oder als null geliefertes Limit heißt „Tempolimit
nicht verfügbar“, niemals „unbegrenzt“. Null Meter Reststrecke oder null Minuten
Restzeit bleiben dagegen gültige Werte; daraus wird kein Auftragsende abgeleitet.

Fehlende Einzelwerte werden jeweils ausdrücklich benannt. Bei Pause werden die
letzten Daten mit „Spiel pausiert“ ausgegeben. Bei veralteter, getrennter oder
fehlerhafter Telemetrie wird ausschließlich „Telemetrie nicht verfügbar“ gesprochen.
Diese Abfragen lösen keine automatischen Tempomat- oder Tempolimitwarnungen aus.
Sprache und Einheiten werden beim Start aus der
[Konfiguration](configuration.de.md) übernommen.

## Kraftstoff und Kilometerstände

F nennt Kraftstoffprozent, vorhandene Menge, Tankkapazität und geschätzte Reichweite
in dieser Reihenfolge. Die Reichweite stammt ausschließlich aus der gültigen
Spieltelemetrie; HaulCue errechnet keinen Ersatz aus dem Verbrauch. Unbekannte oder
ungültige Felder werden einzeln benannt. Eine Kapazität von null ist ungültig;
eine vorhandene Menge von null bedeutet dagegen einen leeren Tank. Übersteigt die
Menge die Kapazität, wird kein Prozentwert erfunden; die einzelnen gültigen
Messwerte bleiben hörbar. Imperiale Mengen sind ausdrücklich US-Gallonen.

K trennt „LKW-Kilometerstand“ und „Strecke dieser Sitzung“. Die Sitzungsstrecke
gehört zur ETS2-Spiel-/Profilsitzung; sie ist kein Auftragskilometerstand und wird
durch eine kurze Verbindungsunterbrechung nicht zurückgesetzt.

## Auftrag

J nennt den aktiven Auftrag in fester Reihenfolge: Fracht, Frachtmasse,
Ausgangsstadt/-firma, Zielstadt/-firma, erwartetes Entgelt, Lieferfrist und
geplante Auftragsstrecke. Die Lieferfrist verwendet Spielzeit, nicht die echte
Uhrzeit; fällig, verbleibend und überschritten werden unterschieden. Das Entgelt
ist der erwartete Betrag vor möglichen Abzügen. Die geplante Strecke ist nicht
die aktuelle Navigations-Reststrecke und enthält laut SDK keine Fährstrecke.

„Kein aktiver Auftrag“ wird nur bei ausdrücklich bekanntem Zustand gesprochen.
Unbekannte Auftragsdaten heißen „Auftragsdaten nicht verfügbar“. Dafür muss die
für HC-045 korrigierte Plugin-DLL installiert sein; ältere Test-DLLs können einen
fehlenden Auftrag weiterhin nur als unbekannt liefern. Fracht-, Stadt- und
Firmennamen bleiben in der vom Spiel gelieferten Sprache. Gemischte Ansagen sind
erlaubt, fehlende Firmen etwa bei Spezialtransporten werden benannt, gekürzte
Namen erhalten den Hinweis „abgeschnitten“ und werden niemals ergänzt.

## Verschleiß, Anhänger und Fracht

D nennt getrennt Motor, Getriebe, Kabine, Fahrgestell und Räder. Es gibt keinen
erfundenen LKW-Gesamtschaden. Die Höchstwertauswahl für den
Kurzstatus vergleicht ungerundete gültige Werte; bei Gleichstand gilt
diese Komponentenreihenfolge. Im Kurzstatus erscheint der höchste LKW-Wert erst ab 50 Prozent.

A spricht alle gemeldeten Anhänger nach SDK-Index, für Nutzer ab 1 nummeriert:
Verbindung, Aufbauverschleiß, Fahrgestellverschleiß, Radverschleiß und Frachtschaden.
Eine Lücke in den Nummern wird nicht umnummeriert. Auch ein gemeldeter, nicht
verbundener Anhänger bleibt mit seinem Zustand erkennbar. Abschließend folgt der
Frachtschaden des bekannten aktiven Auftrags als eigener Wert. Kein Wert wird mit
einem anderen zu einem Gesamt- oder Durchschnittsschaden verrechnet. Eine unbekannte
Anhängerliste unterscheidet sich von „Keine Anhänger gemeldet“; fehlende Werte
sind nicht automatisch null Prozent.

Alle neuen Abfragen verwenden denselben Pausen-, Aktualitäts- und
Sperrbildschirmschutz wie G und N. Sie erzeugen keine neuen automatischen Warnungen.
Unabhängig von den Abfragen sind jetzt Verbindungs-, Kraftstoff- und getrennte
Verschleiß-/Schadenswarnungen sowie bestätigte Auftragsereignisse aktiv.

## Automatische Meldungen

Echte Spielereignisse melden „Auftrag abgeliefert“ und „Auftrag abgebrochen“.
Das offizielle SCS-SDK liefert kein Ereignis für eine Auftragsannahme, einen
Fehlschlag oder das Verbinden und Trennen eines Anhängers. HaulCue meldet diese
Vorgänge deshalb nicht automatisch; J und A lesen den aktuellen Zustand vor.
Die gemeldeten Ereignisse werden auch bei Pause verarbeitet (etwa beim
Abliefern); Fahrwarnungen bleiben pausiert. Verschwundene Snapshotwerte, Start, Reconnect, Profilwechsel und
Ereignislücken erzeugen keine erfundenen Ereignisse. Bestätigte neue Ereignisse
bleiben geordnet und duplikatfrei; manuelle Abfragen haben Vorrang.

HaulCue meldet beim Start einmal das Warten auf Telemetrie und danach die erste
Verbindung. Ein anhaltender nicht verfügbarer Zustand wird nach fünf Sekunden
einmal gemeldet, die anschließende Wiederverbindung ebenfalls. Bei ausbleibenden
Live-Daten sind das zwei Sekunden bis „veraltet“ plus fünf Sekunden Verlustfrist.
Pause zählt als verbunden; beim Warten auf ein noch nicht gestartetes Spiel gibt
es keine Wiederholungen. Alte wartende Fahransagen werden beim Verlust verworfen.

Kraftstoff warnt beim Erreichen oder Unterschreiten von 20, 10 und 5 Prozent.
Nach einer Warnung wird die jeweilige Schwelle erst mindestens drei Prozentpunkte
darüber wieder scharf. LKW-Komponenten, Anhänger-Aufbau/Fahrgestell/Räder sowie
Anhänger- und Auftragsfrachtschäden warnen jeweils getrennt bei 5, 10, 25 und
50 Prozent. Hier wird eine Schwelle erst nach Rückgang um mindestens einen
Prozentpunkt darunter wieder scharf. 5 Prozent Kraftstoff und 50 Prozent Schaden
sind kritisch. Die Ansage nennt ausdrücklich die erreichte Schwelle.

Ein beim Start, nach Pause oder Datenlücke bereits vorhandener Zustand bleibt
stumm; fehlende Daten werden nicht als null interpretiert. Warnungen wiederholen
sich nicht periodisch. Strg allein stoppt auch diese Sprache. Am Sperrbildschirm
bleiben alle Ausgaben unterdrückt. Für Tests weder absichtlich Schäden erzeugen
noch den Tank leerfahren: Grenzwertfolgen sind mit synthetischen Daten getestet.

## Fahrzeugzustände und Status

V benennt Motor, Feststellbremse, linken und rechten Blinker, Warnblinker,
Standlicht, Abblendlicht, Fernlicht und Scheibenwischer. Unbekannt ist nicht aus.
Warnblinker werden nicht aus beiden Blinkern erraten. Der SDK-Wischerkanal liefert
nur an/aus; eine Wischstufe wird nicht erfunden. Widersprüchliche Wischerwerte
werden als nicht verfügbar behandelt.

S nennt Fahrt, aktiven Tempomat, Kraftstoffprozent und Navigations-Reststrecke/-zeit.
Zusätzlich werden der höchste kritische LKW-Verschleißwert (ab 50 Prozent) sowie
kritischer Anhängerverschleiß und Frachtschaden getrennt benannt. Nicht kritische
Fahrzeugzustände und deaktivierter Tempomat entfallen; aus Motor aus oder
angezogener Feststellbremse wird keine Gefahr erfunden.

U folgt Verbindung/Pause → Fahrt → Kraftstoff → Kilometerstände → Navigation →
Auftrag → LKW-Verschleiß → Anhänger/Fracht → Fahrzeugzustände. S und U überspringen
unbekannte optionale Werte ohne leere Überschriften. Thematische Abfragen benennen
sie weiterhin ausdrücklich. U kann bei zehn Anhängern lang werden: Strg allein
stoppt, jede neue Abfrage unterbricht wie bisher.

## Belegung ändern

Optional kann `config.json` unter `%LOCALAPPDATA%\HaulCue` einen `hotkeys`-Abschnitt
enthalten. Mit `portable.flag` neben der EXE wird stattdessen `data\config.json`
neben der Anwendung gelesen. Eine fehlende Datei wird vollständig mit Standards
angelegt; siehe [Konfiguration](configuration.de.md).

```json
{
  "hotkeys": {
    "speed": "Ctrl+Alt+F8"
  }
}
```

Die Befehlsnamen sind `shortStatus`, `fullStatus`, `speed`, `navigation`, `job`,
`fuel`, `damage`, `vehicle`, `trailers` und `distance`.
Eventuell selbst angelegte alte `hotkeys.repeat`- oder `hotkeys.stopSpeech`-Einträge
müssen entfernt werden; jeder wird wie ein unbekannter Befehl mit einer Fehlermeldung abgelehnt.
Nicht angegebene Befehle behalten ihre Standards. Zulässig sind Ctrl/Strg,
Shift/Umschalt, Windows/Win und Alt zusammen mit genau einem Buchstaben A–Z,
einer Ziffer 0–9 oder einer F-Taste F1–F24 außer F12. Mindestens eine Modifikatortaste
ist erforderlich. F12 ist für Windows-Debugger reserviert.

Änderungen gelten erst nach einem Neustart von HaulCue. Ungültige, doppelte oder
bereits belegte Kombinationen brechen den Start ab und nennen den betroffenen
Befehl. Bereits registrierte Tasten werden dabei freigegeben. Eine ungültige
Datei wird niemals überschrieben. Bei fokussiertem ETS2 wird kein Dialog geöffnet;
auf dem gesperrten Bildschirm wird außerdem jede Sprache unterdrückt. Der Fehler
bleibt dann für den nächsten sicheren Start aufbewahrt.
