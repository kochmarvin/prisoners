# Phase 2 – Vertical Slice (MVP B)

Bezug: GDD Abschnitt 20 (Phase 2). Baut auf Phase 0/1 auf. Entscheidungen ab D-031 in `DECISIONS.md`.

## Entscheidungen des Auftraggebers (2026-12-04)

| Frage | Antwort |
|---|---|
| Grafik | Synty-Assets (Low Poly): intakter Baukasten `PolygonGeneric` (Gebäude, Requisiten, Figuren). Teile aus `PolygonMapsPrison`, die Materialien aus fehlenden Basispaketen brauchen, werden ersetzt, bis diese Pakete importiert sind |
| Voice | Eigener rollengetrennter Voice-Chat über die bestehende Netcode-Verbindung, später austauschbar |
| Steam | Steamworks.NET jetzt, Test-App-ID 480 |

## Umfang laut GDD und Umsetzungsplan

| GDD Phase 2 | Plan | Requirements |
|---|---|---|
| Kleine ausgearbeitete Map, 4–8 Spieler, 15–30 NPCs | Low-Poly-Gefängnis aus Synty-Modulen auf dem bestehenden Grundriss (Zonen und Logik bleiben), Synty-Figuren für alle Häftlinge und Wärter (ein Modellpool, Wärter an der Uniformfarbe erkennbar), prozedurale Lauf-, Steh- und Fallanimation | MAP-01, MAP-02, ART-01, NPC-01 |
| 3–5 Ausbruchswege, zufällige Teilmenge, organische Hinweise, Blockierung | Neu: ESC_GATE (Haupttor mit Zeitfenster), ESC_MAINT (Wartungsausgang mit Marke) und eventuell ESC_TUNNEL. Seed wählt 2–4 nach Lobbygröße, mindestens ein Solo-Weg. Hinweise als Aushänge und Zettel, die nur aktive Routen erwähnen | ESC-01..07, GEN-01 |
| Ausgereiftes Inventar: Tausch, Diebstahl, Verstecken, Beschlagnahme | Geben (an Spieler oder NPC), Stehlen (von hinten, Zeitdauer, beobachtbar), Verstecke (Behälter, versteckte Items werden bei der Durchsuchung nicht gefunden) | ITM-01 |
| Aktencomputer mit echten Hinweisen und harmlosen Fehlern | Sicherheitscomputer: Akten aller Häftlinge, Register mit Referenzen, Anomalien None/Benign/IdentityClue per Seed. Manche Runden ohne Hinweis | INV-01 |
| Kameras | Begrenzte Überwachungskameras, Ansicht am Sicherheitscomputer, Beobachtung über Kamera als Beweis | GRD-02, EVD-01 |
| Transport/Befreiung, elektrischer Stuhl | Vorhanden. Sequenz wird ausgebaut (Kamerafahrt, Effekte, Ton, reduzierte Effekte) | PEN-02, PEN-03 |
| Kampf, Ragdoll | Schlagen und Schubsen (Reichweite, Cooldown), Schlagstock, Knockout 2–5 s mit Schutzzeit, fallengelassene Gegenstände, Umfallen als einfacher Ragdoll-Ersatz | CMB-01 |
| Einfacher Alarm | Alarmterminal, 30 s Sirene und rotes Licht, 120 s Cooldown, NPC-Reaktion, keine Strafe, kein Lockdown | GRD-03 |
| Rollenbasierter Voice-Chat, Zuschauertrennung | Drei Kanäle, der Host leitet nur an berechtigte Empfänger weiter, Push-to-Talk (V), Kanalwechsel beim Entkommen oder Ausscheiden | COM-01, SPC-01 |
| UI, erste Soundeffekte | HUD überarbeitet. Prozedural erzeugte Platzhalter-Sounds (Schritte, Tür, Alarm, Schlag, Sequenz), keine Fremd-Audiodateien | UI-01, AUD-01 |
| Kleine Ereignisse | Kamera defekt, verstopfte Toilette, Fehlalarm, lokaler Stromausfall. Budget nach Wärterzahl, nie mehrere gleichzeitig | EVT-01 |
| Steam-nahe Lobby | Steamworks.NET (App-ID 480): Steam-Lobby öffentlich/privat, Lobby-Liste, Beitritt, Einladung über das Overlay, Steam-Transport. Direkt-IP bleibt für Entwicklung und Tests | LOB-02, TEC-01 |
| Tests unter realistischen Netzwerkbedingungen | Unity-Transport-Simulator (Latenz, Jitter, Paketverlust) im Mehrprozess-Test, 8-Prozess-Lauf | NET-01..04 |

## Grenzen dieser Umgebung

- Steam-Mehrspieler lässt sich auf einem einzelnen Rechner mit einem Steam-Konto nicht vollständig testen (Verbindung zu sich selbst). Steam-Init und Lobby lassen sich prüfen, eine echte Steam-Verbindung braucht zwei Rechner oder Konten.
- Mikrofon kann ich nicht automatisiert testen. Die Kanalweiterleitung wird mit synthetischen Audiodaten getestet.
- Die Abnahme verlangt je ein gespieltes Match mit 4 und mit 8 Menschen. Das kann ich nicht durchführen.

## Status (2026-12-04)

| Bereich | Stand |
|---|---|
| Synty-Karte und Figuren | umgesetzt (D-031, D-032, D-033). `PolygonMapsPrison` bleibt bis zum Import der Basispakete ungenutzt |
| Routen und Hinweise | umgesetzt: Lüftung, Kooperation, Wartungstor, Haupttor. ESC_TUNNEL nicht umgesetzt. Vier Wege liegen im GDD-Rahmen von 3–5 |
| Inventar | umgesetzt (D-038) |
| Akten, Kameras, Alarm, Kampf, Ereignisse | umgesetzt (D-035 bis D-039) |
| Voice | umgesetzt (D-040), Weiterleitung getestet, Mikrofon nicht |
| UI und Sounds | umgesetzt (IMGUI-Platzhalter, prozedurale Sounds) |
| Hinrichtungssequenz | ausgebaut: Kamerafahrt, Licht, Blitz, Ton, Option „Reduzierte Effekte“ im Hauptmenü. Figur sitzt noch nicht |
| Steam | Code umgesetzt (D-041), nicht mit echter Verbindung getestet |
| Netzwerktests | Simulator eingebunden (D-044), 4- und 8-Prozess-Läufe bestanden |
| Abnahme mit Menschen | offen |
