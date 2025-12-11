# HaulCue Shared-Memory-Telemetrieprotokoll 1.1

Status: normativ  
Mapping: `Local\HaulCue.Telemetry.v1`  
Protokollversion: Major 1, Minor 1

Minor 1 ist rein additiv: Er belegt 64 Bytes des bisher reservierten
Snapshot-Endes mit dem Weltblock (Abschnitt 4.3) und definiert die
Gültigkeitsbits 31 und 32. Alle Größen und alle Offsets aus 1.0 sind
unverändert. Wo dieses Dokument „in 1.0 null“ sagt, gilt das auch für 1.1,
sofern Abschnitt 4.3 nichts anderes festlegt.

Diese Spezifikation ist der sprachneutrale Datenvertrag zwischen dem nativen
SCS-Plugin und der verwalteten HaulCue-Anwendung. Die C++-Deklarationen in
`protocol/include/haulcue/telemetry_v1.hpp` und die C#-Offsetkonstanten in
`src/HaulCue.Telemetry/Protocol/TelemetryProtocolV1.cs` bilden diesen Vertrag
ab. C#-Leser lesen Felder explizit an Offsets; Struct-Marshalling ist nicht
Teil des Vertrags.

## 1. Kodierung und Skalare

- Alle Mehrbytewerte sind Little Endian.
- Ganzzahlen haben die in den Tabellen genannte feste Breite und Zweierkomplement
  für vorzeichenbehaftete Werte.
- `f64` ist IEEE-754 binary64. NaN und Unendlich sind keine gültigen fachlichen
  Werte. Der Writer löscht bei einem solchen Eingang das zugehörige
  Gültigkeitsbit.
- Boolesche Zustände stehen ausschließlich in Zustandsbitfeldern. Ein
  Gültigkeitsbit bedeutet nur, dass der zugehörige Wert verfügbar ist; es trägt
  niemals den booleschen Wert selbst.
- Entfernungen sind Meter, Geschwindigkeiten Meter pro Sekunde, Masse
  Kilogramm, Druck Pascal, Flüssigkeiten Liter, Zeiten wie bezeichnet Sekunden,
  Minuten oder Nanosekunden. Verschleiß, Schaden sowie Gas-, Brems- und
  Kupplungsstellung sind Verhältnisse im Bereich 0 bis 1; die Lenkstellung liegt
  im Bereich -1 bis 1.
- Reservierte Bytes und reservierte Bits schreibt Version 1.0 als null. Leser
  ignorieren sie.

## 2. Gesamtlayout

| Bereich | absoluter Offset | Größe |
|---|---:|---:|
| Header | 0 | 256 |
| Snapshot | 256 | 8192 |
| Ereignisring | 8448 | 64 × 256 |
| Ende des Frames | 24832 | – |

Der Writer erzeugt das Mapping mit mindestens `frame_size` Bytes. Für exakt
Version 1.0 sind alle vier Werte exakt wie oben. Ein Leser darf niemals über
die im Header angekündigte Framegröße hinaus lesen.

## 3. Header

| Offset | Typ | Feld | Semantik |
|---:|---|---|---|
| 0 | u8[8] | magic | `48 41 55 4C 43 55 45 00` (`HAULCUE\0`) |
| 8 | u16 | major | `1` |
| 10 | u16 | minor | `0` |
| 12 | u32 | header_size | `256` |
| 16 | u32 | frame_size | `24832` |
| 20 | u32 | snapshot_offset | `256` |
| 24 | u32 | snapshot_size | `8192` |
| 28 | u32 | event_ring_offset | `8448` |
| 32 | u32 | event_record_size | `256` |
| 36 | u32 | event_capacity | `64` |
| 40 | u64 | sequence | Sequence-Lock-Zähler, 8-Byte-ausgerichtet |
| 48 | u64 | writer_session_id | zufällige, von null verschiedene ID je Plugininstanz |
| 56 | u64 | monotonic_timestamp_ns | Zeitpunkt des letzten veröffentlichten Snapshots, Nanosekunden seit Start dieser Writerinstanz |
| 64 | u64 | newest_event_id | neueste veröffentlichte Ereignisnummer, oder null |
| 72 | u64 | oldest_event_id | älteste noch im Ring vorhandene Ereignisnummer, oder null |
| 80 | u64 | published_event_count | Anzahl erzeugter Ereignisse dieser Writerinstanz |
| 88 | u64 | event_overflow_count | Anzahl durch Überschreiben aus dem Ring verdrängter Ereignisse |
| 96 | u64 | writer_error_count | unerwartete interne Publikations-/Validierungsfehler |
| 104 | u64 | sdk_version_mismatch_count | abgelehnte inkompatible SCS-SDK-Initialisierungen |
| 112 | u64 | unsupported_game_count | abgelehnte Spiele; Version 0.1 akzeptiert nur ETS2 |
| 120 | u64 | dropped_callback_count | nicht veröffentlichte Callback-Aktualisierungen |
| 128 | u64 | writer_state | Writer-Zustandsbits |
| 136 | u64 | snapshot_validity_low | Verfügbarkeit der bekannten Snapshotwerte |
| 144 | u64 | snapshot_validity_high | in 1.0 null |
| 152 | u8[104] | reserved | null |

Writer-Zustandsbits: Bit 0 `initialized`, 1 `live`, 2 `paused`, 3
`shutting_down`, 4 `sdk_version_incompatible`, 5 `unsupported_game`.

`monotonic_timestamp_ns` wird aus einer monotonen Windows-Zeitquelle berechnet,
nicht aus der Wanduhr. Er läuft innerhalb derselben `writer_session_id` niemals
rückwärts. Bei einer neuen Writerinstanz darf er wieder bei null beginnen.

### 3.1 Sequence-Lock

Es gibt genau einen Writer. `sequence` beginnt gerade. Für eine Publikation:

1. Der Writer erhöht `sequence` mit einer Windows-Interlocked-Operation auf
   einen ungeraden Wert (Release-Semantik).
2. Er schreibt Headerdaten außer `sequence`, Snapshot und neue Ringeinträge.
3. Nach einer Release-Barriere erhöht er `sequence` atomar auf den nächsten
   geraden Wert.

Ein Leser:

1. liest `sequence` mit Acquire-Semantik;
2. verwirft den Versuch sofort, wenn der Wert ungerade ist;
3. kopiert nur die benötigten Bytes in privaten Speicher;
4. liest `sequence` erneut mit Acquire-Semantik;
5. akzeptiert die Kopie ausschließlich, wenn beide Werte identisch und gerade
   sind.

Nach begrenzten erfolglosen Wiederholungen liefert der Leser „gerade in
Aktualisierung“ statt zu blockieren. Das 64-Bit-Feld liegt am Offset 40 und ist
damit 8-Byte-ausgerichtet. C++-`std::atomic` allein ist kein
prozessübergreifendes Versprechen; die Implementierung verwendet die
entsprechenden Windows-Interlocked-Primitiven.

## 4. Snapshot

Alle folgenden Offsets sind relativ zum Snapshotanfang (absolut also plus
256). Die festen Blöcke halten häufig zusammen gelesene Daten lokal und lassen
am Ende Erweiterungsraum.

| Bereich | Offset | Größe |
|---|---:|---:|
| Präfix | 0 | 128 |
| Fahrt | 128 | 128 |
| Kraftstoff | 256 | 64 |
| Navigation | 320 | 64 |
| Auftrag | 384 | 128 |
| Verschleiß | 512 | 64 |
| Fahrzeuganzeigen | 576 | 128 |
| Kilometerstand | 704 | 64 |
| neun lange UTF-8-Felder | 768 | 1188 |
| reserviert vor Anhängern | 1956 | 92 |
| Anhängerarray | 2048 | 10 × 512 |
| Weltblock (ab Minor 1) | 7168 | 64 |
| reserviertes Ende | 7232 | 960 |

### 4.1 Präfix

| Offset | Typ | Feld |
|---:|---|---|
| 0 | u32 | structure_size (`8192`) |
| 4 | u16 | game_id (`1` = ETS2, `0` = unbekannt) |
| 6 | u16 | SCS-Telemetrie-Major |
| 8 | u16 | SCS-Telemetrie-Minor |
| 10 | u16 | reserved |
| 12 | u32 | trailer_count, 0 bis 10 |
| 16 | u64 | game_time_minutes |
| 24 | u64 | simulation_time_ns |
| 32 | u8[16] | reserved |
| 48 | u64 | state_low |
| 56 | u64 | state_high, in 1.0 null |
| 64 | u64 | profile_session_id |
| 72 | u8[56] | reserved |

`profile_session_id` ist eine nicht personenbezogene, zufällige Laufzeit-ID. Sie
ändert sich, wenn der Writer einen Profil-/Spielsitzungswechsel sicher erkennt.
Sie wird nicht aus Profilnamen gebildet.

`snapshot_validity_low` im Header definiert: Bit 0 Spielkennung, 1 Spielzeit, 2 Geschwindigkeit,
3 Motordrehzahl, 4 Gang, 5 Tempomat, 6 Fahrereingaben, 7 Beschleunigung, 8
Kraftstoffmenge, 9 Tankkapazität, 10 Durchschnittsverbrauch, 11 Reichweite,
12 AdBlue, 13 Navigationsreststrecke, 14 Navigationsrestzeit, 15 Tempolimit,
16 Auftragsidentität, 17 Auftragszeitplan, 18 Auftragsvergütung, 19 Fracht,
20 Motorverschleiß, 21 Getriebeverschleiß, 22 Kabinenverschleiß, 23
Fahrgestellverschleiß, 24 Radverschleiß, 25 Zustandsbits, 26
Fahrzeuganzeigen, 27 LKW-Kilometerstand, 28 LKW-Identität, 29 Profilsitzung
und 30 Anhängerliste. Ab Minor 1 kommen hinzu: 31 Weltposition und
-orientierung, 32 Pausen-Restzeit. Ein Writer 1.0 setzt diese beiden Bits nie;
ein Leser wertet sie nur aus, wenn der Header mindestens Minor 1 ankündigt.

`state_low` definiert: Bit 0 Spiel pausiert, 1 Auftrag aktiv, 2 Motor an, 3
Elektrik an, 4 Tempomat aktiv, 5 Feststellbremse, 6 Motorbremse, 7 Retarder
aktiv, 8 Scheibenwischer aktiv, 9 Standlicht, 10 Abblendlicht, 11 Fernlicht,
12 Rundumleuchte, 13 Bremslicht, 14 Rückfahrlicht, 15 linker Blinker, 16
rechter Blinker, 17 Warnblinker, 18 Differentialsperre, 19 Liftachse und 20
mindestens ein Anhänger angekuppelt. Gültigkeitsbit 25 gilt für die
Fahrzeugzustände in den Bits 2 bis 20; ist eines davon nicht gesetzt, bedeutet
das ausdrücklich „aus“. Auftragszustand Bit 1 wird nur ausgewertet, wenn
Gültigkeitsbit 16 eine aktive Auftragskonfiguration bestätigt. Ohne dieses Bit
ist der Auftragszustand nicht verfügbar; ein
inaktiver Auftrag wird nicht geraten.

### 4.2 Fachblöcke

Offsets in dieser Tabelle sind relativ zum jeweiligen Block.

| Block | Felder |
|---|---|
| Fahrt | f64 Geschwindigkeit 0, RPM 8, maximale RPM 16, Tempomatgeschwindigkeit 24; i32 gewählter Gang 32 und angezeigter Gang 36; f64 Lenken 40, Gas 48, Bremse 56, Kupplung 64, Längsbeschleunigung 72; 48 Bytes reserviert |
| Kraftstoff | f64 Liter 0, Kapazität 8, Durchschnittsverbrauch Liter/Meter 16, Reichweite Meter 24, AdBlue-Liter 32, AdBlue-Kapazität 40; 16 Bytes reserviert |
| Navigation | f64 Restmeter 0, Restsekunden 8, Tempolimit m/s 16, geplante Meter 24; 32 Bytes reserviert |
| Auftrag | u64 Einkommen 0; f64 geplante Meter 8, Frachtmasse kg 16, Frachtschaden 24; i64 reserviert 32 (in 1.0 null), Liefer-Spielminute 40, verbleibende Minuten 48; u64 reservierte Flags 56 (in 1.0 null); 64 Bytes reserviert |
| Verschleiß | f64 Motor 0, Getriebe 8, Kabine 16, Fahrgestell 24, Räder 32; 24 Bytes reserviert |
| Fahrzeuganzeigen | u64 reservierte Flags 0 und 8 (in 1.0 null); i32 Wischerstufe 16 und Retarderstufe 20; f64 Bremsluftdruck in Pascal 24, Öldruck in Pascal 32, Öltemperatur °C 40, Wassertemperatur °C 48, Batteriespannung 56; 64 Bytes reserviert |
| Kilometerstand | f64 LKW-Kilometerstand in Metern 0; 56 Bytes reserviert |

Der Kilometerstand dieser Truck-Instanz kommt vom Plugin. Die „Strecke dieser
Sitzung“ ist absichtlich kein Protokollfeld; sie wird deterministisch in der
Begleitanwendung berechnet.

Die langen UTF-8-Felder stehen in dieser Reihenfolge: LKW-ID Offset 768,
Hersteller 900, Modell 1032, Kennzeichen 1164, Frachtname 1296, Quellstadt
1428, Quellfirma 1560, Zielstadt 1692 und Zielfirma 1824.

### 4.3 Weltblock (ab Minor 1)

Der Weltblock beginnt bei Snapshot-Offset 7168 und ist 64 Bytes groß. Offsets
sind relativ zum Block.

| Offset | Typ | Feld |
|---:|---|---|
| 0 | f64 | Position X in Kartenmetern, nach Osten |
| 8 | f64 | Position Y in Kartenmetern, nach oben |
| 16 | f64 | Position Z in Kartenmetern, nach Süden |
| 24 | f32 | Heading in Umdrehungen |
| 28 | f32 | Pitch in Umdrehungen |
| 32 | f32 | Roll in Umdrehungen |
| 36 | i32 | Spielminuten bis zur nächsten nötigen Ruhepause |
| 40 | 24 Bytes | reserviert, null |

Die Felder 0 bis 35 stammen unverändert aus dem offiziellen SCS-Kanal
`truck.world.placement` und stehen gemeinsam unter Gültigkeitsbit 31. Das
Heading läuft gegen den Uhrzeigersinn von oben gesehen: 0 ist Norden, 0,25
Westen, 0,5 Süden und 0,75 Osten. Die Position ist keine geografische
Koordinate.

Der Writer übernimmt eine Platzierung nur vollständig: Ist einer der sechs
Werte nicht endlich, bleibt der letzte gültige Inhalt stehen und Bit 31 wird
gelöscht. Der Leser lehnt zusätzlich ein Heading außerhalb von 0 bis 1 ab und
meldet genau 1 als 0.

Feld 36 stammt aus dem offiziellen Kanal `rest.stop` und steht unter
Gültigkeitsbit 32. Der Wert ist vorzeichenbehaftet und nennt eine Dauer, keinen
Ort. Bei abgeschalteter Müdigkeitssimulation darf das Spiel den Wert weglassen
oder den Wert liefern, der bei eingeschalteter Simulation gelten würde.

Bietet ein Spielstand einen der beiden Kanäle nicht an, bleibt nur das
jeweilige Bit null; alle übrigen Daten bleiben verfügbar.

## 5. UTF-8-Felder

Ein langes Feld ist 132 Bytes (`u16 byte_length`, `u16 flags`, 128 Nutzbytes),
ein kurzes Feld 68 Bytes mit 64 Nutzbytes. Flagbit 0 bedeutet gültig, Flagbit 1
gekürzt.

- `byte_length` zählt ausschließlich Nutzbytes, nie einen Terminator.
- Die ersten `byte_length` Nutzbytes sind wohlgeformtes UTF-8. Der Writer
  ersetzt ungültige Eingabe durch U+FFFD oder veröffentlicht das Feld als
  ungültig.
- Der Writer trennt niemals eine Mehrbytefolge. Passt die Quelle nicht
  vollständig, verwendet er den längsten gültigen Präfix und setzt `truncated`.
- Nicht benutzte Nutzbytes sind null. Leser verlassen sich nicht auf
  Nullterminierung.
- Ohne `valid` ist `byte_length` null und der Text fachlich nicht verfügbar.
  Leerer, aber verfügbarer Text hat `valid` und Länge null.
- `truncated` ohne `valid`, eine Länge über der Kapazität, unbekannte Flagbits
  oder ungültiges UTF-8 machen dieses Textfeld ungültig, nicht automatisch den
  gesamten Snapshot.

## 6. Anhänger

`trailer_count` ist höchstens zehn. Einträge `[0, trailer_count)` werden
ausgewertet; spätere Einträge werden ignoriert. Jeder 512-Byte-Eintrag hat:

| Offset | Typ | Feld |
|---:|---|---|
| 0 | u32 | structure_size (`512`) |
| 4 | u32 | stabiler SDK-Index 0 bis 9 |
| 8 | u64 | trailer_validity |
| 16 | u64 | trailer_state |
| 24 | u32 | reserviert, in 1.0 null |
| 28 | u32 | reserved |
| 32 | f64 | Karosserieverschleiß |
| 40 | f64 | Fahrgestellverschleiß |
| 48 | f64 | Radverschleiß |
| 56 | f64 | Frachtschaden |
| 64 | u8[32] | reserved |
| 96 | UTF8-64 | ID |
| 164 | UTF8-64 | Hersteller |
| 232 | UTF8-64 | Modell |
| 300 | UTF8-64 | Kennzeichen |
| 368 | UTF8-64 | Kennzeichenland |
| 436 | UTF8-64 | Frachtzubehör-ID |
| 504 | u8[8] | reserved |

Gültigkeitsbits sind: Bit 0 Eintrag vorhanden, 1 Ankuppelzustand verfügbar, 2
Karosserie-, 3 Fahrgestell-, 4 Radverschleiß, 5 Frachtschaden, 6 ID, 7
Hersteller, 8 Modell, 9 Kennzeichen, 10 Kennzeichenland und 11
Frachtzubehör-ID. `trailer_state` Bit 0 trägt den Wert
„angekuppelt“. Somit
bedeutet ein gesetztes Gültigkeitsbit 1 bei gelöschtem Zustandsbit eindeutig
„nicht angekuppelt“.

## 7. Ereignisring

Der Ring enthält 64 Datensätze zu je 256 Bytes. Ereignisnummern beginnen pro
`writer_session_id` mit 1 und steigen ohne Lücken für jedes vom Writer
akzeptierte diskrete Ereignis. Slotindex ist `(event_id - 1) modulo 64`.

| Offset | Typ | Feld |
|---:|---|---|
| 0 | u32 | structure_size (`256`) |
| 4 | u16 | event_type |
| 6 | u16 | flags, in 1.0 null |
| 8 | u64 | event_id |
| 16 | u64 | monotonic_timestamp_ns |
| 24 | i64 | game_time_minutes |
| 32 | u64 | event_validity |
| 40 | i64 | integer_0 |
| 48 | i64 | integer_1 |
| 56 | f64 | real_0 |
| 64 | f64 | real_1 |
| 72 | i32 | trailer_index, `-1` wenn nicht anwendbar |
| 76 | u32 | reason_code, null = unbekannt |
| 80 | UTF8-128 | text |
| 212 | u8[44] | reserved |

Ereignistypen: 1 Auftragsannahme, 2 erfolgreiche Lieferung, 3 Abbruch, 4
Fehlschlag, 5 Anhänger verbunden und 6 Anhänger getrennt. Andere Typen werden
von einem 1.0-Leser übersprungen, nicht als bekannte Ereignisse geraten.
Gültigkeitsbits 0 bis 7 gelten der Reihe nach für Spielzeit, `integer_0`,
`integer_1`, `real_0`, `real_1`, Anhängerindex, Grundcode und Text.

Für Auftragsereignisse darf `text` den zum Ereigniszeitpunkt verfügbaren
Frachtnamen tragen. Bei Lieferung sind `integer_0` Einkommen, `integer_1`
Erfahrung und `real_0` Frachtschaden, sofern jeweils gültig. Bei
Anhängerereignissen sind Anhängerindex und optionale Anhänger-ID belegt. Leser
verwenden ausschließlich gesetzte Gültigkeitsbits und vermuten keine Ursache
aus verschwundenen Snapshotdaten.

### 7.1 Überlauf

Solange weniger als 64 Ereignisse veröffentlicht sind, ist
`oldest_event_id = 1`. Danach überschreibt jedes neue Ereignis exakt den
ältesten Slot, erhöht `event_overflow_count` um eins und setzt
`oldest_event_id = newest_event_id - 63`. `published_event_count` zählt alle
veröffentlichten Ereignisse einschließlich verdrängter Einträge. Ohne Ereignis
sind newest, oldest und published null. Der Überlaufzähler zählt ausschließlich
Kapazitätsüberschreibungen des Writers; er behauptet nicht, dass ein bestimmter
Leser das verdrängte Ereignis tatsächlich verpasst hat.

Der Sequence-Lock schützt Ring und Metadaten gemeinsam. Ein Leser prüft nach
einer konsistenten Kopie zusätzlich, dass der Datensatz im erwarteten Slot die
angeforderte `event_id` trägt. Liegt seine nächste erwartete Nummer unter
`oldest_event_id`, ändert sich die Writerinstanz oder passt die Slotnummer
nicht, meldet er eine Ereignislücke und erzeugt eine neue Baseline. Er erfindet
keine verlorenen Ereignisse.

## 8. Kompatibilität und Validierung

Ein Leser prüft mit überlaufsicherer Arithmetik in dieser Reihenfolge:

1. Es sind mindestens 40 Bytes zum Lesen des festen Identitätspräfixes
   vorhanden; Magic und Major werden noch vor fachlichen Feldern geprüft.
2. Unbekannte Major-Versionen werden strikt abgelehnt. Aus ihnen werden weder
   Snapshot noch Ring gelesen.
3. Für jede dem Leser bekannte Minor-Version (1.0 und 1.1) müssen Header-,
   Snapshot-, Ereignis- und Framegrößen sowie Offsets exakt den Tabellen
   entsprechen.
4. Eine neuere Minor-Version derselben Major darf nur additiv erweitern. Die
   bekannten Headerfelder bis Offset 151, alle bekannten Snapshot-Offsets und
   die bekannten 256 Ereignisbytes bleiben unverändert. `header_size` muss
   mindestens 256, `snapshot_size` mindestens 8192 und `event_record_size`
   mindestens 256 sein. Die angekündigten, nicht überlappenden Bereiche müssen
   vollständig innerhalb `frame_size` liegen. Ist eine dieser Bedingungen
   falsch, ist der Frame unsicher groß und wird abgelehnt.
5. Bei einer sicheren neueren Minor liest der Leser nur bekannte Felder, deren
   vollständige Bytes innerhalb der angekündigten Struktur liegen und deren
   Gültigkeitsbit gesetzt ist. Unbekannte Bits, Felder und Ereignistypen werden
   ignoriert.
6. Ein älterer als der kleinste unterstützte Minor wird abgelehnt. Für Major 1
   ist 0 der kleinste bekannte Minor.
7. Ein Leser 1.1 liest einen Writer 1.0 ohne Weltblock: Position, Orientierung
   und Pausen-Restzeit sind dann „nicht verfügbar“. Ein Leser 1.0 liest einen
   Writer 1.1 nach Regel 5 und ignoriert die neuen Bits und Bytes.

Der 1.x-Leser begrenzt eine angekündigte Mappinggröße aus Ressourcenschutz auf
ein MiB. Größere Frames werden als inkompatibel abgelehnt, auch wenn ihre
Bereiche ansonsten additiv aufgebaut wären.

Der Writer 1.0 veröffentlicht ausschließlich das exakte 1.0-Layout, der Writer
1.1 dasselbe Layout mit Weltblock und den Bits 31 und 32. Jede
inkompatible Bedeutungsänderung, Offsetverschiebung, Skalartypänderung oder
Wiederverwendung eines bestehenden Bits erfordert eine neue Major-Version.
Additive Felder in reserviertem Tailspace, neue bislang reservierte Bits oder
neue Ereignistypen erfordern mindestens eine neue Minor-Version und eine
bewusste Protokollversionsentscheidung.

## 9. Callback- und Datenschutzgrenze

Der Plugin-Callback führt keine Datei-, Netzwerk- oder blockierende Arbeit aus.
Er schreibt nur in privaten Zustand beziehungsweise das Mapping und erhöht bei
Fehlern die oben definierten Zähler. Das Protokoll enthält keine Cloud-ID und
keinen Uploadpfad. Namen und Kennzeichen bleiben ausschließlich lokal; spätere
Diagnoseaufzeichnungen entscheiden getrennt, ob sie solche Textfelder
redigieren. Die Weltposition ist ein Fahrverlauf; Diagnoseaufzeichnungen
enthalten sie nur mit der eigenen Option `diagnostics.includePosition`.
