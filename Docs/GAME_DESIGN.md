# PROJECT PRISON — Game Design Document

> **Arbeitstitel:** Project Prison (Platzhalter, kein finaler Markenname)  
> **Dokumentversion:** 1.0 — Konzeptbasis für KI-gestützte Entwicklung  
> **Genre:** Asymmetrisches First-Person-Multiplayer-Partyspiel / Social Stealth  
> **Plattform:** Windows-PC / Steam  
> **Engine:** Unity / C#  
> **Zielgruppe:** Freundesgruppen, Streamer, kleine bis mittlere öffentliche Lobbys  
> **Dokumentsprache:** Deutsch; technische Bezeichner in Englisch

## 0. Verwendung und Verbindlichkeit

Dieses GDD ist die zentrale Spezifikation für die Entwicklung eines fiktiven, stilisierten Gefängnisspiels. Es konsolidiert die gemeinsam getroffenen Designentscheidungen und übersetzt sie in modular umsetzbare Anforderungen. Es ist kein bereits implementierter oder getesteter Spielstand.

### Statuskonventionen

- **FIX:** Vom Auftraggeber gewählte Spielrichtung bzw. ausdrücklich bestätigte Entscheidung. Nicht eigenmächtig ändern.
- **DEFAULT:** Aus der Diskussion übernommener oder für eine konsistente Implementierung vorgeschlagener Startwert. Konfigurierbar halten und durch Spieltests validieren.
- **PROPOSAL:** Ergänzende Ausgestaltung, die nicht separat bestätigt wurde. Darf im Prototyp verwendet werden, sofern sie keine FIX-Regel verletzt; vor einer größeren Erweiterung abstimmen.
- **OPEN:** Noch nicht entschieden; keine endgültige Technologie oder Spielregel daraus ableiten.

Abschnitte sind thematisch sortiert; die vollständige Zuordnung zu den 42 Gesprächsentscheidungen steht am Ende. Neuere Entscheidungen haben Vorrang. Insbesondere wurde Crafting nachträglich vollständig gestrichen. Frühere Beispiele mit Rezepten oder herstellbaren Gegenständen sind ungültig. Auch frühere Vorschläge zu Proximity-Voice, NPC-Komplizen, Progression, Lockdown und automatischer NPC-Tarnung wurden nicht übernommen.

### Anweisungen für KI-Entwicklungsagenten

1. Lies das gesamte GDD vor architektonischen Änderungen. Verwende die FIX-Regeln als Akzeptanzkriterien.
2. Implementiere phasenweise nach Abschnitt 20. Nicht alle Features gleichzeitig bauen. Ein spielbarer, testbarer Zwischenstand hat Vorrang.
3. Prüfe vorhandene Dateien, Unity-Version, Packages und Projektkonventionen, bevor du neue Abhängigkeiten oder Dateien anlegst. Verändere keine nicht relevanten Dateien.
4. Halte Spielwerte in Konfigurationen und Content in Datenassets. Trenne statische Definitionen von autoritativem Rundenstatus.
5. Implementiere autoritative Regeln zuerst; UI und Animationen stellen nur validierten Status dar. Vertraue keinen Client-Behauptungen über Strafen, Identität, Gegenstände oder Ausbrüche.
6. Verwende für jede Funktion die angegebenen Requirement-IDs in Aufgaben, Tests und Änderungsdokumentation. Schreibe bei jeder Änderung auf, was implementiert wurde, wie es getestet wurde und welche Risiken offen sind.
7. Füge keine ausgeschlossenen Systeme über vermeintliche Verbesserungen hinzu. Erfinde keine neue Wirtschaft, Quests, Klassen, Progression, Crafting oder NPC-Befehle.
8. Stelle bei widersprüchlichen FIX-Anforderungen eine konkrete Rückfrage. Verwende bei offenen Zahlen die DEFAULT-Werte, ohne sie als endgültiges Balancing auszugeben.
9. Verifiziere API-/SDK-Kompatibilität anhand der zur tatsächlichen Projektversion passenden Dokumentation. Keine erfundenen Package-Versionen oder API-Aufrufe.
10. Verwende zunächst Platzhalter-Assets. Prüfe später Lizenzen und Plattformanforderungen. Behaupte keine erfolgreichen Builds oder Playtests, die nicht tatsächlich ausgeführt wurden.

---

## 1. Vision und Kernidentität

### 1.1 Elevator Pitch

In einem lebendigen Low-Poly-Gefängnis versuchen menschliche Häftlinge, inmitten autonomer NPC-Mitgefangener unauffällig einen Ausbruch vorzubereiten. Menschliche Wärter halten den Betrieb aufrecht, entdecken Regelverstöße, untersuchen Hinweise und vereiteln Fluchtpläne — ohne automatisch zu wissen, welche Gefangenen Spieler sind. Jede 20–30-minütige Runde verwendet andere verfügbare Ausbruchswege, Gegenstände, Persönlichkeiten und kleinere Ereignisse. Freiwillige Kooperation, Verrat, Missverständnisse und physikalisches Chaos erzeugen die Geschichten, die Spieler und Zuschauer erleben.

### 1.2 Design-Pillars (FIX)

| ID | Säule | Konsequenz für das Design |
|---|---|---|
| PIL-01 | Humor und Chaos | Situationskomik durch Spieler, NPCs, Ragdolls und Sound; keine realistische Gewalt. |
| PIL-02 | Social Stealth | Wärter unterscheiden Menschen von NPCs durch Beobachtung und optionale Ermittlungen. |
| PIL-03 | Gleichwertige Rollen | Wärter haben eigenständige Ziele, Entscheidungen und Erfolgserlebnisse; keine Strafrolle. |
| PIL-04 | Wiederholbarkeit | Vertraute Map, wechselnde Bedingungen; jede Runde ist unabhängig. |
| PIL-05 | Schneller Spielfluss | Aufgaben sind kurze Interaktionen, keine Arbeitssimulation oder Pflicht-Grind. |
| PIL-06 | Freiheit und Konsequenz | Individuelle Flucht, freiwillige Bündnisse, nachvollziehbare Strafen, endgültiges Ausscheiden. |
| PIL-07 | Kleine Gruppen zuerst | Eine kleine Streamergruppe muss bereits ein vollständiges Match erleben können. |

Priorität: Humor und Social Stealth sehr hoch; Wiederspielwert sehr hoch; Teamwork hoch; taktische Tiefe mittel; Realismus niedrig. Leicht verständlich, durch Spielerfahrung besser meisterbar.

### 1.3 Nicht-Ziele (FIX)

Kein realistischer Gefängnissimulator, kein Shooter, kein Survival-Crafting-Spiel, kein Economy- oder Managementsimulator, kein dauerhaftes MMO, kein umfangreiches Rätselspiel, kein kompetitiver Ranglistenmodus. Das Spiel hat keine dauerhaften spielerischen oder kosmetischen Freischaltungen.

---

## 2. Spieler, Rollen und Lobby

### 2.1 Spielerzahlen (LOB-01)

**FIX:** Kleine bis mittlere Lobbys; kein Zwang zu mehr als zehn Mitspielern. **DEFAULT:** 4–12 menschliche Spieler, mindestens ein Wärter und mehrere Häftlinge. Vier Spieler bilden die primäre Prototyp-Testkonfiguration. Kein verpflichtender NPC-Wärter als Ersatz für einen menschlichen Wärter.

| Menschen | Spieler-Häftlinge | Spieler-Wärter | zusätzliche NPC-Häftlinge | aktive Ausbruchswege |
|---:|---:|---:|---:|---:|
| 4 | 3 | 1 | 15 | 2–3 |
| 5 | 3 | 2 | 20 | 2–3 |
| 6 | 4 | 2 | 25 | 3–4 |
| 7 | 5 | 2 | 25–30 | 3–4 |
| 8 | 6 | 2 | 30 | 3–4 |
| 9 | 6 | 3 | 35 | 4–5 |
| 10 | 7 | 3 | 40 | 4–5 |
| 11 | 8 | 3 | 40–45 | 4–5 |
| 12 | 9 | 3 | 45 | 4–5 |

Alle Zahlen sind DEFAULT; insbesondere die Wärterquote bei 5 und 9 Spielern und die NPC-Dichte sind zu testen. NPC-Zahl ist zusätzlich zur Zahl der menschlichen Häftlinge angegeben. Größere Lobbys erhalten bei Bedarf zusätzliche Mapbereiche und mehr parallele Aufgaben. Kleinere Lobbys dürfen nicht durch NPC-Fehlverhalten, lange Transporte oder gleichzeitige Störungen überlastet werden.

### 2.2 Lobby-Modi (LOB-02, FIX)

Der Host wählt freie Rollenwahl, Zufallsverteilung, Rollenpräferenz, Rotation oder manuelle Rollenzuweisung. Bei Präferenzverteilung können Spieler Häftling, Wärter oder keine Präferenz wählen. Fairnesshistorie ist höchstens für die laufende Lobby nötig, nicht als Progression. Rotation tauscht die Wärter nach Runden gemäß konfigurierter Quote.

**DEFAULT:** Private/öffentliche Lobby, Steam-Einladung und/oder Lobby-Code, Ready-Status, konfigurierbare Rundenlänge und Strafleben, automatische Rollenquoten und gemeinsamer Rematch. Der Standardmodus verwendet die empfohlene Quote; freie/manuelle Wahl bleibt innerhalb gültiger Teamgrößen (kein Team darf leer sein). Private Custom-Matches dürfen von empfohlenen Quoten abweichen, sofern mindestens ein Wärter und mehrere Häftlinge vorhanden sind.

### 2.3 Rundenidentitäten (LOB-03, INF-01)

Vor Rundenstart sind Lobby-Mitglieder bekannt. Beim Rundenstart erhalten alle Häftlinge zufällige **In-World-Identitäten** (Gefangenennummer, Aussehen, Zelle, ggf. fiktiver Name). Diese sind von Steam-/Account-ID getrennt. Kenntnis der Teilnehmerliste darf nicht automatisch die Zuordnung zu einer Gefangenenfigur verraten. Spawns, Ladeabläufe, Voice-Anzeigen und Netzwerkmetadaten dürfen nicht absichtlich Spieler-Häftlinge markieren.

---

## 3. Runde und Gefängnisalltag

### 3.1 Runden-Lifecycle (RND-01, FIX)

Rundenbasiertes Spiel, 20–30 Minuten. Eine Runde soll wiederholbar sein, ohne immer denselben Ablauf zu erzwingen. **DEFAULT:** ein komprimierter Gefängnistag, 25 Minuten aktive Spielzeit. Ein vorzeitiges Ende erfolgt, wenn keine aktiven Spieler-Häftlinge mehr existieren (alle entkommen oder endgültig ausgeschieden). Keine automatische Beendigung, nur weil ein Ausbruchsweg gesperrt wurde oder ein erster Häftling entkommt.

```mermaid
stateDiagram-v2
    [*] --> Lobby
    Lobby --> Loading: Host startet gültige Lobby
    Loading --> Playing: Initialisierung und Ready
    Playing --> ExecutionSequence: ausstehende Hinrichtung
    ExecutionSequence --> Playing: Sequenz abgeschlossen
    Playing --> Results: Zeit abgelaufen oder keine aktiven Spieler-Häftlinge
    ExecutionSequence --> Results: letztes aktives Ziel ausgeschieden
    Results --> Lobby: Rematch
    Loading --> Lobby: Initialisierung fehlgeschlagen
    Playing --> Lobby: Match abgebrochen, sofern Host noch verfügbar
```

**PROPOSAL:** Lade-/Ergebnisphasen und kurze Hinrichtungssequenzen zählen nicht zur aktiven Rundenzeit. Dauerhafte Verlängerung durch NPC-Ereignisse vermeiden (Sequenzen bündeln und begrenzen). Der Host führt eine autoritative Match-Uhr. Alle Clients zeigen dieselbe Zeitbasis an.

### 3.2 Tagesplan (RND-02, DEFAULT)

| Aktive Minute | Spielweltphase | Häftlinge | Wärter |
|---|---|---|---|
| 0–2 | Aufstehen / Morgenappell | Zelle verlassen, Anwesenheit | Appell durchführen |
| 2–5 | Frühstück | Essen abholen, Routine | Kantine beaufsichtigen |
| 5–10 | Arbeitszeit | Kurze Arbeitsaufgaben, Zugang nutzen | Arbeitsbereiche kontrollieren |
| 10–13 | Mittagessen | Essen, Begegnungen, Absprachen | Betrieb und Ordnung |
| 13–18 | Freizeit / Hofgang | Erkunden, vorbereiten, soziale Aktionen | Patrouillen, freiwillige Ermittlungen |
| 18–21 | Abendessen / Abendappell | Routine und Anwesenheit | Anwesenheit überprüfen |
| 21–25 | Nachtruhe | Nachtruhe oder riskante freie Aktionen | Sicherheitskontrollen |

Bei 20/30 Minuten Phasendauern proportional skalieren und Mindestfenster für Aufgaben einhalten. Ausbrüche sind in verschiedenen Tagesphasen möglich; Nacht ist kein zwingender Endgame-Zeitpunkt. Aushänge, HUD und Durchsagen kommunizieren Phasen. Tagesphasen ändern Zugangsregeln, nicht direkt die Spielerposition.

### 3.3 Pflicht-, optionale und dynamische Aufgaben (TSK-01, FIX)

Aufgaben sind kurze physische Interaktionen in der Spielwelt; kleine Minigames sind erlaubt. Fokus bleibt Multiplayer und Flucht/Sicherheit. Kein Ausdauern von Ladebalken oder kompliziertes Task-Grinding.

| Aufgabe | Rolle | Interaktionszeit (DEFAULT) | Nutzen |
|---|---|---:|---|
| Appell-Position erreichen | Häftling | 1–3 s nach Ankunft | glaubwürdige Routine |
| Bett machen | Häftling | 3–5 s | Tagesroutine |
| Essen abholen | Häftling | 3–5 s | Anwesenheit / Begegnungen |
| Reinigen, Müll entsorgen | Häftling | 5–10 s | legaler Aufenthalt und Interaktion |
| Wäsche sortieren (wenn Bereich aktiv) | Häftling | 5–15 s | Arbeitszuweisung |
| Appell überprüfen | Wärter | 5–15 s | Abwesenheiten feststellen |
| Anlage überprüfen | Wärter | 5–10 s | Sicherheitsbetrieb |
| Register aktualisieren | Wärter | 5–10 s | Betrieb |
| Kleine Störung beheben | Wärter | 5–15 s | Betrieb wiederherstellen |
| Gefangenenakte prüfen | Wärter | freiwillig, frei abbrechbar | Ermittlungsinformationen |

Zeitwerte ohne Laufwege. **DEFAULT:** ca. 15 % der aktiven Runde für Pflichtaufgaben, 45 % für Multiplayer/Täuschung und 40 % für Flucht bzw. Sicherheitsarbeit; kein erzwungenes Zeitbudget. NPCs nutzen dieselben Aufgabenpunkte und Animationsabläufe. Aufgaben können unterbrochen werden, geben keine Währung und sind nicht als Grind wiederholbar. **PROPOSAL:** Ein Pflichtversäumnis kann als leichter Verstoß registriert werden; Sanktion erst nach Entdeckung und Ahndung durch Wärter.

### 3.4 Zugänge (RND-03, FIX)

Flexible Bewegung in erlaubten Bereichen, zeitabhängige Sperrzonen, individuelle Arbeitszuweisung, Kulanz beim Phasenwechsel. Ein Häftling kann eine Verbotszone betreten, wenn eine physische Tür dies zulässt; das ist ein möglicher Regelverstoß, keine automatische Strafe. Physische Türzustände, persönliche Berechtigung und tatsächlicher Standort sind separate Zustände.

| Zone | Mahlzeit | Arbeitszeit | Freizeit | Nachtruhe |
|---|---|---|---|---|
| Zellenblock | erlaubt | erlaubt | erlaubt | eigene Zelle / zugewiesener Bereich |
| Kantine | erlaubt | eingeschränkt | bei Freigabe erlaubt | verboten |
| Hof | eingeschränkt | bei Freigabe erlaubt | erlaubt | verboten |
| Werkstatt | verboten | nur mit Zuweisung | eingeschränkt | verboten |
| Duschen | erlaubt | erlaubt | erlaubt | eingeschränkt |
| Sicherheitsbüro | verboten | verboten | verboten | verboten |

Matrix ist DEFAULT, nicht final. Kulanzzeit vorgeschlagen 10–20 Sekunden, Datenasset je Phase/Zone. Keine automatische Verfolgung oder Markierung im HUD. Wärter sehen relevante Zugangsregeln und können sie bei Kontrollen anhand der Gefangenennummer prüfen.

---

## 4. Gameplay der Häftlinge

### 4.1 Kern-Loop (INM-01, FIX)

Routine erfüllen → Spielwelt beobachten → verfügbare Fluchtmöglichkeit vermuten → Gegenstände und Voraussetzungen finden → alleine oder freiwillig mit anderen vorbereiten → Wärter und NPCs einschätzen → Gelegenheit nutzen → erfolgreich entkommen oder neue Strategie versuchen.

Häftlinge verfolgen individuell den Ausbruch. Sie können zusammenarbeiten, Informationen austauschen, Gegenstände tauschen oder stehlen, Vereinbarungen brechen, andere verraten oder von fremder Vorbereitung profitieren. Kein festes kooperatives Teamziel für persönliche Siege. Es gibt auch Ausbruchswege, die die gleichzeitige Aktion mehrerer Spieler erfordern; Einzelgänger haben immer mindestens eine realisierbare Option zu Rundenbeginn.

### 4.2 Informationen (INM-02, FIX)

Spieler-Häftlinge erkennen andere menschliche Häftlinge von Anfang an (z. B. Nametag bei Sichtkontakt). NPCs besitzen keinen solchen Spielernametag. Wärter erhalten diese Zuordnung nicht. Gefangenennummern sind für beide Rollen in der Spielwelt lesbar. Keine Minimap, keine globale Positionsanzeige anderer Spieler, keine automatische Verdachtsanzeige. Kein automatischer NPC-Modus und keine spezielle Tarnungstaste. Der Spieler imitiert NPCs durch eigene Bewegung und gewöhnliche Interaktionen.

### 4.3 Inventar und Gegenstände (ITM-01, FIX)

Gegenstände werden gebrauchsfertig gefunden, gestohlen, direkt getauscht, abgelegt oder versteckt. Kein Crafting, keine Rezepte, keine Herstellung, keine Kombination zur Erzeugung eines neuen Gegenstands. Mehrere separat benötigte Gegenstände für einen Fluchtweg sind zulässig. Keine Währung, Shops oder gezielte NPC-Handelsdialoge. NPCs können Gegenstände eigenständig sammeln, tragen und verlieren.

**DEFAULT:** fünf Slots für Häftlinge; je Slot eine konkrete Item-Instanz; keine gewichtsbasierten Inventare oder komplexe Stapelregeln. Große Gegenstände werden sichtbar in den Händen getragen (zunächst ein Carry-Slot; genaue UI offen). Bei Aufnahme, Ablage, Handel, Diebstahl und Beschlagnahmung bleibt die Besitzzuordnung serverautoritativ. Kein Gegenstand kann gleichzeitig mehreren Inventaren gehören.

| Beispiel-Item (PROPOSAL) | Typ | Spielnutzen |
|---|---|---|
| Besen, Wischmopp | legal | Arbeitsaufgabe, physische Interaktion |
| Tablett | legal | Essensroutine, komische Physik |
| Arbeitsmarke | bedingt legal | Spielwelt-Zugangsinteraktion |
| Bunter Wartungs-Token | kontextabhängig | fiktive Fluchtstation aktivieren |
| Uniform-Requisite | verboten für Häftlinge | fiktive Verkleidungsroute |
| Farbiger Sicherheits-Token | verboten für Häftlinge | abstrakte Fluchtmechanik |
| Hinweiszettel | legal oder kontextabhängig | Information über Runde |

Legalität ist datengetrieben und kann von Rolle, Ort, Zuweisung oder Kontext abhängen. Verdächtige Gegenstände sind nicht automatisch verbotene Gegenstände. Items werden am Rundenende vollständig zurückgesetzt. Die Werkstatt ist nur Aufgabenraum, keine Crafting-Station.

---

## 5. Gameplay der Wärter

### 5.1 Kern-Loop (GRD-01, FIX)

Gefängnisbetrieb sicherstellen → beobachten → verdächtige Situationen einschätzen → freiwillig ermitteln → Beweise entdecken → verhältnismäßig eingreifen → Ausbruchsweg blockieren oder Alltag fortsetzen.

Die Rolle kombiniert Sicherheitsdienst, leichtes Management und Ermittlungen. Wärter verfolgen ein gemeinsames Ziel und können Aufgaben über ihren Team-Voice-Chat aufteilen. Es darf nicht genügen, an einer Tür stehen zu bleiben oder auf einen Alarm zu warten. Routinepflichten erzeugen Entscheidungen darüber, welcher Bereich wann beaufsichtigt wird. Bei einem einzelnen Wärter werden parallele Pflichten reduziert.

### 5.2 Ausrüstung und Befugnisse (GRD-02, FIX)

| Element | Funktion | Grenze (DEFAULT/PROPOSAL) |
|---|---|---|
| Schlüsselkarte | Gesicherte Türen bedienen | Zugangsprofil, keine beliebige Weltkontrolle |
| Schlagstock | Kurze Überwältigung | Cooldown, keine Tötung |
| Handschellen | Festnahme und Transport | 2 aktive Sets pro Wärter als Startwert |
| Taschenlampe | Dunkle Bereiche beobachten | einfache Nutzung |
| Notizblock | Gefangenennummern und Verdachtsnotizen | keine automatische Identifikation |
| Durchsuchung | Gegenstände eines Häftlings kontrollieren | ca. 3 s, Nähe, unterbrechbar |
| Sicherheitscomputer | Akten und Register, Kamera- und Türzugriff | stationär, kostet Aufmerksamkeit und Zeit |
| Alarmterminal | Gefängnisalarm | Cooldown |
| Asservatenkammer | Beschlagnahmte Gegenstände | eigene autoritative Lagerung |
| Lautsprecher | Vorgefertigte Anweisungen | kein rollenübergreifender Live-Voice |

Wärter dürfen ohne Beweis kontrollieren und durchsuchen. Durchsuchung ohne Fund ist kein Vergehen des Wärters. Festnahme zur Kontrolle darf nicht in unbegrenzte Freiheitsentziehung ausarten. Strafleben-Abzug erfordert einen gültigen, entdeckten Beweis. Keine unbegrenzte Wiederholungsbestrafung. Physisch oder administrativ frei wählbare Aktionen dürfen nicht das gesamte Spiel für Häftlinge dauerhaft unspielbar machen.

**PROPOSAL:** Durchsuchung gibt für die Dauer einen kurzen Interaktionszustand, keine automatische Fesselung; bei Bewegung/Entfernung abbrechen. Ein Wärter kann nur einen Transport gleichzeitig führen. Handschellen/Terminalaktionen haben klare Feedback-Zustände. Missbrauchsgrenzen für wiederholtes Schlagen, Festhalten und dauerhaftes Verriegeln sind zu testen.

### 5.3 Akten und Ermittlungen (INV-01, FIX)

Jeder Häftling (NPC oder menschlich) besitzt eine fiktive Akte. Wärter können diese freiwillig am Sicherheitscomputer prüfen. Zufällig eingestreute Unstimmigkeiten können auf echte Spieler hinweisen; in manchen Runden gibt es keine relevanten Aktenfehler. Nicht jeder echte Spieler muss eine fehlerhafte Akte besitzen. NPC-Akten dürfen ebenfalls harmlose Fehler enthalten. Die Akten sind keine automatisierte Spielerliste.

Beispiel-Felder: Gefangenennummer, fiktiver Name, Foto/Charakterdarstellung, Zelle, Arbeitszuweisung, Aufnahmedatum, Entlassungsdatum, Disziplinarhistorie, Eigenschaft. Register und Akte können getrennte, vergleichbare Einträge haben. Beispiele für Auffälligkeiten: widersprüchliche Datumswerte, falsche Zelle, doppelte Nummer in einem **angezeigten** Register, unpassendes Foto, fehlender Eintrag, widersprüchliche Arbeitszuweisung. Die interne `InmateId` bleibt immer eindeutig; ein falsches sichtbares Feld ist nur Spielcontent.

**PROPOSAL für belastbare Spiellogik:**

- `None`: keine Unstimmigkeit.
- `Benign`: Fehler kann NPCs oder Spielern zugewiesen sein; erhöht allenfalls menschlichen Verdacht.
- `IdentityClue`: pro Seed ausgewählter Hinweis, der in Verbindung mit einer zweiten Referenz eine echte Spieleridentität eindeutig erschließbar macht. Welche Muster eindeutig sind, muss durch verständliche In-Game-Referenzen vermittelt werden; nicht durch eine unsichtbare, willkürliche Regel.
- Aktenfehler werden nicht automatisch hervorgehoben. Identifikation bleibt optional und verleiht keine Sonderstrafrechte. Kein HUD-Status, der einen Häftling nach einem Hinweis automatisch als Spieler markiert.
- Beispiel für einen rein fiktiven Rätselhinweis: Ein spielinternes Register erklärt eine bestimmte Kombination von Akten-Symbolen als Ausnahmefall; ein entsprechender symbolischer Widerspruch kann über einen zweiten Eintrag bestätigt werden. Keine langen Rätselketten.

**DEFAULT:** Runde ohne Identitätshinweise ist möglich (z. B. 35 % der Runden); in anderen Runden 1–2 echte Identitätshinweise, je nach Lobby, plus optional harmlose Fehler. Werte offen für Tests. Auch ein erfahrener Wärter soll nicht in jeder Runde alle echten Spieler durch einen schnellen Akten-Scan finden. Keine automatische Anzeige aller Regelverstöße in Akten. Ermittlungszeit konkurriert mit Betrieb und Patrouille.

### 5.4 Einfacher Alarm (GRD-03, FIX)

Ein globaler Alarm löst Sirene, rote Warnbeleuchtung und standardisierte Rückkehranweisung aus. Alle Wärter erhalten Alarmstatus. NPCs unterbrechen ihre Tätigkeit und reagieren gemäß Persönlichkeit. Spieler-Häftlinge können die Anweisung ignorieren. Keine automatische Strafe, kein Spieler-Reveal, kein automatisches Verriegeln sämtlicher Türen, keine mehrstufige Eskalation und kein automatischer Lockdown.

**DEFAULT:** 30 s Dauer, 120 s Cooldown nach Ende, Auslösung am vorgesehenen Terminal; diese Zeiten sind nicht bestätigt. Bereits laufenden Alarm nicht stapeln. Alarmsignal allein ist kein Beweis gegen einen konkreten Häftling. Alarm durch Flucht- oder Event-Logik kann als Hinweis ausgelöst werden, unter Beachtung derselben Informationsregeln.

---

## 6. Autonome NPC-Häftlinge

### 6.1 Grundregeln (NPC-01, FIX)

NPCs sind selbstständig handelnde Gefangene. Sie folgen Tagesroutine, erledigen Aufgaben, können Fehler machen, Gegenstände besitzen, Streit anfangen und gelegentlich eigene Fluchtversuche unternehmen. Sie sind kein bloßes Statisten- oder Tarnungssystem. Keine NPC-Dialogmenüs, Rekrutierung, Auftragsvergabe, Beziehungssysteme, gezielte Manipulation oder NPC-Händler. Physische Interaktion und reguläre Wärterbefugnisse gelten weiterhin. Kurze automatisch abgespielte NPC-Sätze und Hinweise in der Umgebung sind zulässig; sie sind keine gezielte Dialogmechanik.

NPCs und Spieler verwenden denselben Modellpool, dieselben Animationen, Bewegungsgeschwindigkeiten, Interaktionspunkte, Geräusche und grundlegenden Regeln. Unterschiede dürfen über glaubwürdiges Verhalten erschließbar sein, nicht über eindeutige technische Artefakte. NPCs dürfen nicht perfekt regelkonform sein, sonst verrät jeder Regelverstoß einen Menschen.

### 6.2 Persönlichkeitstypen (NPC-02, FIX Grundprinzip; Typen PROPOSAL)

| Typ | Verhaltenstendenz |
|---|---|
| Regelkonform | Routine, Anweisungen, pünktliche Anwesenheit |
| Faul | Verspätungen, Trödeln, gelegentliches Auslassen von Aufgaben |
| Aggressiv | Streit, Schubsen, seltene Schlägerei |
| Kleptomane | gelegentlich Gegenstände aufnehmen/stehlen/verstecken |
| Nervös | auffälliges Umsehen und unruhiges Verhalten ohne zwingenden Verstoß |
| Rebellisch | Anweisungen gelegentlich ignorieren |
| Ausbruchswillig | nutzt selten eine spielerisch gültige Fluchtgelegenheit |
| Opportunistisch | reagiert auf Störungen und frei zugängliche Gegenstände |

Persönlichkeiten werden pro Runde neu verteilt, nicht offen angezeigt. Gewichtete Wahrscheinlichkeiten statt immer identischer Aktionen. Kein komplexes LLM-System für NPCs notwendig. Kleine Lobbys erhalten eine Begrenzung gleichzeitig problematischer NPCs; die meisten NPCs erfüllen Routine überwiegend. NPC-Fluchtversuche müssen dieselben Spielvoraussetzungen respektieren und dürfen nicht permanent verfügbare Ausbruchswege für Menschen verbrauchen.

### 6.3 State Machine (PROPOSAL, NPC-03)

```text
Idle -> SelectScheduleGoal -> Navigate -> PerformTask -> Idle
Navigate / PerformTask -> SocialIdle / RuleBreak / Fight / EscapeAttempt
AnyActive -> AlarmReaction / GuardControl / Cuffed / KnockedOut
Cuffed -> Detention -> Released -> SelectScheduleGoal
AnyActive -> ExecutionPending -> Eliminated
EscapeAttempt -> Escaped (nur bei gültiger Flucht) oder Idle
```

Prioritäten: terminale Zustände > Fesselung/Haft > Bewusstlosigkeit > Alarmreaktion > unmittelbare Störung > Tagesroutine. Bei Phasenwechsel Ziel neu bewerten; keine Teleportation zum Routineziel. Host verwendet Navigation und gemeinsame Interaktions-API. Zeitversetzte Entscheidungsupdates, Warteschlangen, reservierbare Aufgabenpunkte, Timeout/Fallback bei unerreichbarem Ziel. Kein gleichzeitiges Gedränge aller NPCs an exakt einem Zielpunkt. NPCs bekommen keine Kenntnis von versteckten Spieleridentitäten oder nicht entdeckten Informationen.

---

## 7. Ausbruchswege und Randomisierung

### 7.1 Grundregeln (ESC-01 bis ESC-04, FIX)

Unterschiedliche Komplexität/Risiken; Auswahl pro Runde skaliert mit Lobbygröße; organische Hinweise statt Liste; Solo- und Kooperationswege; unterschiedliche Deaktivierungsregeln; **keine feste Nutzungsobergrenze je Route**. Ein erfolgreicher Ausbruch verbraucht eine Route nicht. Zeitfenster und individuelle Voraussetzungen gelten weiter. Ein Weg kann durch berechtigte Wärterinteraktion temporär oder permanent blockiert werden. Häftlinge erhalten keine automatische Sperr- oder Fluchtroutenmeldung. Alle zum Start gewählten Wege müssen grundsätzlich machbar sein; spätere legitime Wärtereingriffe dürfen Flucht verhindern.

Fluchtmechaniken sind bewusst abstrakte, fiktive Spielrätsel und Interaktionspunkte; keine Simulation realer Sicherheitsanlagen. Die folgenden Content-Definitionen sind Vorschläge, keine endgültigen Level- oder Puzzle-Skripte.

### 7.2 Vorgeschlagener Pool (8 Routen)

| ID / Name | Aufwand / Risiko | Abstrahierte Spielvoraussetzung | Deaktivierung durch Wärter |
|---|---|---|---|
| ESC_GATE / Haupttor | niedrig / sehr hoch | autorisiertes zeitliches Spiel-Fenster und erreichbare Exit-Zone | temporär: fiktiven Gate-Status schließen |
| ESC_VENT / Lüftungssystem | mittel / mittel | farbiger Spiel-Token an zugeordnetem Interaktionspunkt; Route freigegeben | temporär: Interaktionspunkt auf gesperrt stellen |
| ESC_DELIVERY / Lieferfahrzeug | mittel / hoch | angekündigtes Zeitfenster und markierter, fiktiver Transport-Trigger | permanent: besonderen Transport im Spiel absagen |
| ESC_WALL / Gefängnismauer | mittel / hoch | aktivierter Parcours aus Spielobjekten / Route-Trigger | temporär: Parcours-Freigabe zurücksetzen |
| ESC_DISGUISE / Wärterverkleidung | hoch / mittel | fertiges Requisiten-Item und abstrahierte Verkleidungsprüfung | Requisiten beschlagnahmen / fiktive Prüfung aktivieren |
| ESC_TUNNEL / Geheimer Tunnel | hoch / niedrig | mehrere abstrakte, bereits vorhandene Spielobjekte/Interaktionsstationen aktivieren | permanent: Route im Spiel schließen |
| ESC_MAINT / Wartungsausgang | mittel / mittel | zur Route passende Spielmarke und aktive Station | temporär: Station deaktivieren |
| ESC_COOP / Sicherheitsausgang | hoch / hoch | zwei Häftlinge bedienen zeitgleich zugeordnete Spielschalter | temporär: Freigabe zurücksetzen; erneute Kooperation möglich |

Kein Weg erfordert Crafting. Jeder kann innerhalb seiner Freigabebedingungen beliebig viele Häftlinge passieren lassen. Bei einer Verkleidungsroute gilt ggf. individuelle Voraussetzung, aber keine verbrauchte Routen-Kapazität; der Generator und Content müssen einen plausiblen Nachnutzungsweg (z. B. wiederverwendbare Requisite oder mehrere Instanzen) ermöglichen. Wärter und NPCs erhalten keine künstliche Allwissenheit über die Routen. Ein erfolgreicher Ausbruch wird durch einen autoritativen Exit-Trigger mit gültigen Voraussetzungen abgeschlossen, nicht durch einen Client-Befehl oder bloßes Verlassen der Map-Geometrie.

### 7.3 Zustandsmodell (ESC-05, PROPOSAL)

```text
Unavailable (für diese Runde nicht gewählt)
Available -> Preparing -> Ready
Preparing / Ready -> TemporarilyBlocked -> Available / Preparing / Ready
Available / Preparing / Ready / TemporarilyBlocked -> PermanentlyDisabled
Ready -> Ready (erfolgreicher Ausbruch; Zustand wird nicht verbraucht)
Ready -> Available / Preparing (Zeitfenster endet, Voraussetzung entfällt)
```

`EscapeRouteState` speichert Fortschritt, gültige Zeitfenster, Blockierungsgrund und ggf. Wiederherstellbarkeit. Routendefinition trennt gemeinsame von individuellen Voraussetzungen. Bei gleichzeitiger Interaktion entscheidet der Host atomar über Reihenfolge und Gültigkeit. Ein bestätigter Ausbruch ist endgültig; ein späterer Blockierungsvorgang macht ihn nicht rückgängig.

### 7.4 Seed-basierter Generator (GEN-01, FIX Grundprinzip)

Eingaben: `RoundSeed`, gültige Lobbykonfiguration, verfügbarer Map-Content, Routenpool, Content-Version. Die gleiche Kombination soll denselben initialen Rundenplan liefern, nicht zwangsläufig identische Spielerhandlungen, Physik oder NPC-Entscheidungsverläufe. Separate Zufallsstreams für Routen, Mapmodule, Itemplatzierung, NPC-Persönlichkeiten, Aktenfehler und Eventplan reduzieren unerwünschte Kopplung.

```text
Generate(seed, lobby, content):
  validate lobby and content references
  choose compatible map modules and target route count for lobby size
  select route set with at least one solo route and mixed complexity
  reserve reachable, valid spawn locations for all required items
  validate route dependencies, permissions, time windows and task schedules
  create inmate identities, jobs, NPC personalities and records
  generate consistent clues and optional record anomalies
  generate limited event schedule
  validate complete plan
  if invalid: retry within configured limit, then use validated fallback plan
  return private RoundPlan + role-filtered public data
```

Validierung darf sich nicht auf bloße Existenz eines Item-IDs beschränken: Räume und Spawns müssen unter den vorgesehenen Spielbedingungen erreichbar sein, Routen dürfen keine zyklischen Pflichtvoraussetzungen haben, Kooperation darf nicht alle Optionen blockieren und Zeitfenster müssen in die Rundenlänge passen. Generator gibt keine bereits deaktivierte Route als startfähige Route aus. **PROPOSAL:** 20 Versuche und ein gepflegter, deterministischer Fallback je Test-Lobbygröße. Seed und vollständiger Plan sind hostintern; kein Versand an normale Clients, wenn damit versteckte Fakten rekonstruiert werden könnten.

### 7.5 Hinweise und Entdeckung (ESC-06, FIX)

Kurze Aushänge, automatisch abgespielte NPC-Sätze, Durchsagen, sichtbare Zustandsänderungen, ungewöhnliche Objektplatzierung, Arbeitszuweisungen, Ereignisse. Keine vollständige Startliste, kein Questmarker zum Ausgang, keine lange Rätselkette. Wärter können dieselben öffentlichen Hinweise entdecken und reagieren. Generator erzeugt nur tatsächlich passende Hinweise; harmlose Umgebungsinformationen dürfen existieren, aber Hinweise sollen nicht willkürlich lügen.

### 7.6 Fluchtmeldung (ESC-07, FIX)

Heimliche Flucht: keine globale Benachrichtigung. Beobachtete Flucht: Information durch tatsächliche Beobachtung. Route mit Alarm: Alarm, ggf. neutrale Warnung. Abwesenheit beim Appell: Hinweis auf fehlende Person, nicht automatisch auf bestätigten Ausbruch. NPCs und Menschen haben dieselben öffentlichen Meldebedingungen. Keine Angabe der Anzahl entkommener echter Spieler im laufenden Wärter-HUD. Der erfolgreiche menschliche Häftling erhält privat seinen persönlichen Sieg und wechselt in den Zuschauermodus. Das echte Ergebnis wird am Rundenende enthüllt.

---

## 8. Verstöße, Beweise, Strafen und Hinrichtung

### 8.1 Strafleben (PEN-01, FIX)

Begrenzte Strafleben pro Häftling, auch NPCs. Leichte Verstöße sind weniger gravierend als schwere; bei Verlust des letzten Lebens folgt die finale, humorvoll inszenierte elektrische-Stuhl-Sequenz und Ausscheiden. **DEFAULT:** 5 Strafleben zu Rundenbeginn. Keine automatische Strafe bei bloßem Regelverstoß. Strafleben sind kein physischer HP-Wert und werden nicht durch Faustschläge abgezogen.

| Verstoß | Konsequenz (DEFAULT) | Strafleben-Verlust |
|---|---|---:|
| Erster leichter Routineverstoß | Verwarnung | 0 |
| Wiederholter leichter Routineverstoß | kurze Zellenhaft | 1 |
| Unerlaubter Aufenthalt nach Kulanz | Rückführung | 1 |
| Besitz eines verbotenen Gegenstands | Beschlagnahmung | 1 |
| Beobachteter/nachweisbarer Diebstahl | Rückführung / kurze Haft | 1 |
| Angriff auf Wärter | Einzelhaft | 2 |
| Nachgewiesener gescheiterter Fluchtversuch | Einzelhaft, ggf. Beschlagnahmung | 2 |

Katalog und Schwere sind konfigurierbar, Werte nicht final. Leichte Haft vorgeschlagen 15–30 s, Einzelhaft 30–90 s, ab Ankunft. Keine Strafe über die verbleibende Rundenzeit hinaus; keine Wiederherstellung verlorener Strafleben durch Befreiung. Eine Folge von zwei schweren und einem mittleren Vergehen kann beispielsweise fünf Leben kosten. Jede Strafe erfordert eine gültige Beweiskette und aktive Ahndung.

### 8.2 Beweismodell (EVD-01, FIX)

| Gültige Beweisquelle | Ungültige Begründung |
|---|---|
| persönlich beobachteter Verstoß | verdächtige Bewegung ohne Verstoß |
| verbotener Gegenstand bei Kontrolle | bloßes Gerücht |
| Beobachtung über Sicherheitskamera | Aktenfehler allein |
| bestätigtes Fehlen beim Appell | bekannte echte Spieleridentität |
| nachträglicher eindeutig zuordenbarer Spielbeweis | internes, unentdecktes Ereignis |

Host registriert Verstöße intern, ohne sie automatisch an Wärter auszuliefern. Eine aktive Kontrolle, tatsächliche Beobachtung oder eindeutige Beweisinteraktion erzeugt eine `EvidenceRecord`-Referenz. Beweise sind einem Häftling, einer Regel und einem Verstoß zuordenbar und zwischen Wärtern teilbar. Ein Verstoß darf genau einmal geahndet werden. Ein Beweis darf nicht aus einem vom Client frei angegebenen Häftlingsnamen erzeugt werden.

**PROPOSAL für Implementierung:**

- Direkte Beobachtung: Host prüft Distanz, Sichtlinie, Kamera-/Charakterblick, zeitliches Beobachtungsfenster und tatsächliche Aktion; Wärter muss anschließend bewusst den Verstoß bei der Kontrolle auswählen/ahnden. Toleranz für Netzwerklatenz kalibrieren. Keine globale automatische Pop-up-Liste aller Delikte.
- Durchsuchung: Host verifiziert Abschluss der Suchinteraktion und tatsächlichen Besitz sowie Legalität. Ein Besitzverstoß ist eine Episode; derselbe Besitz darf nicht durch wiederholte Suchanfragen zu mehreren Strafen führen.
- Appell: Host erfasst Anwesenheit innerhalb des Fensters; ein aktiv abgeschlossener Appell macht Abwesenheiten für Wärter zugänglich. Abwesenheit beweist keinen Ausbruch.
- Nachträgliche Beweise: nur definierte Spielobjekte/Register mit eindeutiger Zuordnung; keine magische Forensik, kein Tracking aller Bewegungen.
- Atomare Transaktion bei `ApplySanction`: Rolle, aktiver Status, gültiger entdeckter Beweis, ungesühnter Verstoß, richtige Ziel-ID und zulässige Konsequenz prüfen; dann markieren, Leben abziehen, Gegenstand/Haftstatus anwenden und korrektes rollenbezogenes Feedback senden.

### 8.3 Festnahme und Transport (PEN-02, FIX)

Leicht: Verwarnung am Ort. Verbotener Gegenstand: Beschlagnahmung am Ort. Mittel: Fesselung und Rückführung. Schwer: physischer Transport in Einzelhaft. Null Strafleben: Transport zur elektrischen-Stuhl-Sequenz. Gefesselte Häftlinge können eingeschränkt laufen, aber nicht kämpfen oder Items benutzen. Andere Häftlinge können normale Transporte stören und Mitspieler befreien. Handschellen werden nach Abschluss oder Abbruch des Transports wieder verfügbar (Host räumt Besitz/Zustand auf). NPCs unterliegen denselben Regeln.

**PROPOSAL:** Status `Active`, `Cuffed`, `Detained`, `KnockedOut`, `ExecutionPending`, `Eliminated`, `Escaped`; Bewusstlosigkeit und Fesselung technisch als getrennte, kompatible Zustände modellieren, damit Übergänge keine Regel umgehen. Kein unendliches Festhalten: Transporttimeout mit validiertem Fallback und UI-Hinweis. Normale Befreiung erfolgt über abstrakte Spielinteraktion; kein Zurücksetzen von Verstoß/Strafe. Bei `ExecutionPending` ist das Ausscheiden bereits beschlossen, keine Wiederbelebung oder Ausbruchsvalidierung. Der genaue Umgang mit Störungen dieses finalen Transports ist noch offen; Prototyp-Default: nicht befreiungsfähig, kurzer Timeout löst die Sequenz dennoch aus.

### 8.4 Elektrischer Stuhl (PEN-03, FIX Kernidee)

Bei 0 Strafleben findet eine gemeinsame Zuschauer-Sequenz statt: alle anderen Spieler schauen zu, cartoonartige Effekte, kein Gore, keine realistische Gewaltdarstellung. Der Häftling scheidet endgültig aus. Ziel ist eine kurze, absurde, humorvolle Inszenierung mit übertriebenem Sound und Animationen, keine detailgetreue Darstellung einer realen Hinrichtung.

**PROPOSAL:** Durchsage, kurze gemeinsame Kamera auf den Hinrichtungsraum, fiktiver Knopf/Animation, Rauchwolke, Ergebnis, Rückkehr zur vorherigen Spielansicht. Aktive Spielzeit und relevante Weltaktionen während der gemeinsamen Sequenz pausieren; keine Bewegung, Itemtransfers, Kämpfe oder Ausbrüche im Hintergrund. Gesamtdauer 5–10 s, bei mehreren anstehenden Hinrichtungen nach Möglichkeit bündeln. NPCs erhalten dieselbe terminale Strafe; Häufigkeit über NPC-Balancing und gebündelte Präsentation begrenzen. Ein laufender Abspann darf den Rundensieg nicht nachträglich verändern. Reduzierte Effekte/kein schnelles Flackern als Zugänglichkeitsoption.

Frühere Idee „letzte Worte per Voice Chat“ ist nicht automatisch übernommen, da die gewählte Kommunikation strikt rollenbasiert ist. Standard: vorgefertigte humorvolle Sprachzeilen/Animationen, die Menschen und NPCs teilen. Ein öffentlicher Live-Voice-Sonderkanal wäre eine neue Entscheidung und würde potenziell Identität verraten.

---

## 9. Bewegung, Kampf und Physik

### 9.1 Steuerung (MOV-01, FIX)

First Person für beide Rollen; Maus/Tastatur. Gehen, Sprinten, Springen, Ducken, Interagieren, Aufnehmen/Ablegen/Benutzen, Schlagen/Schubsen. Keine Spezialtarnung und kein automatischer NPC-Modus. Gleiche körperliche Grundfähigkeiten, Stärke, Sprintgeschwindigkeit, Sprunghöhe und Ausdauer für Wärter und Häftlinge. Wärtervorteile stammen aus Ausrüstung und Rechten. NPC-Bewegung nutzt dieselben Grundgeschwindigkeiten. Kein Hunger-, Durst- oder Müdigkeitsmanagement als DEFAULT; keine komplexe Ausdaueranzeige (Sprintbegrenzung falls überhaupt für beide gleich).

**PROPOSAL Tastenbelegung:** WASD Bewegung, Maus Blick, Shift Sprint, Ctrl Ducken, Space Springen, E Interaktion, G Ablegen, 1–5 Slots, LMB primäre Nutzung, RMB sekundäre Nutzung/Schubsen, V Push-to-talk, Tab Tagesplan, Esc Menü. Belegung anpassbar; Konflikte zwischen Itemnutzung und Kampf im Prototyp prüfen.

### 9.2 Humorvolles Kampfsystem (CMB-01, FIX)

Faustschlag, Schubsen, Schlagstock, lustige physische Gegenstände, Ragdoll, kurze Bewusstlosigkeit, fallengelassene getragene Gegenstände, NPC-Schlägereien. Keine permanenten Kampftode, insbesondere kein dauerhafter Ausfall von Wärtern. Keine realistischen Verletzungen, kein Gore. Körperliche Aktionen sind vorübergehende Störung oder Ablenkung, nicht das zentrale Siegsystem.

**DEFAULT/PROPOSAL:** 2–5 s Knockout, kurze Erholungs-/Schutzzeit gegen Ketten-Knockout (z. B. 3 s), validierte Reichweite und Aktionscooldown, begrenzte Impulsstärke. Kein anhaltender Stunlock, kein Durchschieben durch Weltkollision, keine Straflebensänderung durch Schadenssystem. Host bestimmt Treffer, Knockout und Item-Drop; Clients visualisieren Ragdoll und Interpolation. Ragdoll darf nicht als Ausbruchs- oder Teleport-Exploit dienen. Mehrfachkollisionen und Netzwerkrace-Conditions testen.

---

## 10. Kommunikation und Informationsschutz

### 10.1 Team-Voice (COM-01, FIX)

Drei getrennte Kanäle: aktive Spieler-Häftlinge, aktive Spieler-Wärter, Zuschauer (entkommen/ausgeschieden). Kein Proximity-Voice, kein rollenübergreifender Live-Chat. Häftlinge können freiwillig kooperieren oder täuschen, alle im gleichen Rollenkanal. Vorgefertigte Spielwelt-Anweisungen und NPC-Sprachzeilen sind keine Live-Voice-Kanäle. Keine spezielle NPC-Tarnfunktion über Emote-Menüs erforderlich. Normale Interaktionsanimationen sind zulässig. Keine aktive Kommunikation von Zuschauern in die Runde. **PROPOSAL:** Push-to-talk, Lautstärke, Mute, optionale Sprachkanal-Anzeige nur für zulässige Mitglieder; textbasierte barrierearme Alternative als späteres UX-Thema, nicht als zusätzlicher Cross-Role-Chat.

### 10.2 Informationsmatrix (INF-02, FIX)

| Information | Aktiver Häftling | Wärter | Zuschauer | Host intern |
|---|---|---|---|---|
| Eigene Identität/Zustand | ja | ja | eigene Ergebnisdaten | ja |
| Spieler-Nametags anderer Häftlinge | ja, sichtbare Figuren | nein | nur zulässige Perspektive | ja |
| Mapping NPC vs. Mensch | ja, Häftlingsfiguren | nein (nur selbst erschlossene Hinweise) | keine eigene aktive Nutzung | ja |
| Gefangenennummer | in der Welt | in der Welt | Perspektive | ja |
| Akten | nein | an Terminal | Perspektive | ja |
| Fremdes Inventar | nein | bei gültiger Suche | Perspektive | ja |
| Route-Seed, private Routenplanung | nein | nein | nein | ja |
| Ausbruchsstatus echter Spieler gesamt | keine globale Liste | keine globale Liste | keine Live-Gesamtliste | ja |
| Rundenergebnis | am Ende / eigener Erfolg privat | am Ende | am Ende | ja |

Wärter-UI darf keine Verbindungs-/Voice-Teilnehmer-ID an Figuren koppeln. Eigene Lobby-Kenntnis, externe Streams und externe Voice-Tools lassen sich nicht technisch vollständig verhindern. Ein manipulierter Listen-Server-Host kann interne Daten sehen; Schutz richtet sich gegen normale Clients, versehentliche Leaks und triviale Client-Manipulation.

---

## 11. Rundenergebnis und Zuschauer

### 11.1 Siegbedingungen (WIN-01, FIX Richtung; DEFAULT Schwelle)

Individueller Häftlingssieg nur bei tatsächlichem Ausbruch. Gemeinsames klares Rundenergebnis statt Score als primärer Siegerlogik. Konkrete, in der Diskussion vorgeschlagene Regel:

| Anzahl tatsächlich entkommener Spieler-Häftlinge | Rundenergebnis |
|---:|---|
| 0 | Wärtersieg |
| 1 | Unentschieden |
| 2 oder mehr | Häftlingssieg |

Die Schwelle von zwei ist DEFAULT und vor allem bei 9–12 Spielern zu testen. NPC-Ausbrüche zählen nicht zum offiziellen Rundenergebnis. Ein Häftling, der nicht entkommen ist, hat auch bei Häftlingssieg persönlich verloren. Keine vorzeitige Siegesmeldung, nur weil bereits zwei entkommen sind; die restlichen individuellen Fluchtversuche bleiben relevant. Runde endet bei Ablauf der Uhr oder wenn kein aktiver Spieler-Häftling mehr verbleibt (terminaler Status). Bei ausstehender Hinrichtung deren Sequenz abschließen; Ergebnisse werden danach angezeigt. Kein Score kann die offiziellen Regeln überschreiben.

```csharp
// Pseudocode, unabhängig von konkreter Netzwerkbibliothek.
RoundOutcome ResolveOutcome(int escapedHumanInmates)
{
    if (escapedHumanInmates == 0) return RoundOutcome.GuardWin;
    if (escapedHumanInmates == 1) return RoundOutcome.Draw;
    return RoundOutcome.InmateWin;
}
```

**PROPOSAL:** Rundenstatistiken (verhinderte Ausbrüche, Aufgaben, Kontrollen, entdeckte Beweise, unberechtigte Eingriffe, entkommene Häftlinge, Strafleben) dienen ausschließlich Feedback/Humor. Keine permanente Wertung, XP, Rangliste, Belohnung oder andere Siegbedingung. Validierte Aktionen zählen einmal; nicht durch wiederholtes Durchsuchen farmbar. Ein unberechtigter Strafabzug wird abgelehnt, nicht lediglich mit Punktverlust kompensiert.

### 11.2 Zuschauermodus (SPC-01, FIX)

Ausgeschiedene und entkommene Spieler wechseln in klassischen passiven Zuschauermodus. Perspektivwechsel zwischen aktiven Spielern, Restzeit, separater Voice-Kanal. Keine Interaktion, Geisteraktionen, NPC-Übernahme, Respawn oder Weitergabe von Informationen über das Spiel an aktive Spieler. Keine freien No-Clip-Kameras als DEFAULT. Kamera-/Datenzugriff nur auf die für die gewählte Perspektive erforderlichen Informationen; keine aktive Rollenfunktion. Beim Wechsel in Zuschauerstatus Voice-Berechtigung atomar ändern. Rematch stellt normalen Status wieder her.

---

## 12. Gefängnismap und Leveldesign

### 12.1 Modulare Architektur (MAP-01, FIX)

Eine wiedererkennbare Map mit festem Kern und optionalen, lobby- bzw. seedabhängigen Bereichen. Zunächst eine einzige Map, keine vollständige prozedurale Neugenerierung des Grundrisses. Ein kleiner Kern soll kurze Laufwege, Begegnungen, natürliche Engstellen und gut lesbare Sichtlinien ermöglichen. Sicherheitsräume erfordern Zugangsrechte, gewöhnliche Bereiche wechseln nach Tagesplan.

| Kern | Funktion |
|---|---|
| Zellenblock | Spawn, Zellen, Nachtruhe, Rückführung, mögliche Appellnähe |
| Kantine und Küche | Mahlzeiten, NPC-Mengen, Arbeitsaufgaben |
| Gefängnishof | Hofgang, Appelloption, offene Begegnungen |
| Duschen | Routine und Begegnungen |
| Werkstatt | Arbeitsaufgaben, gebrauchsfertige Gegenstände; kein Crafting |
| Sicherheitsbüro | Akten, Kameras, Tür- und Alarmsteuerung |
| Krankenstation | thematischer Raum, optionale Recovery-Inszenierung, keine komplexe Medizin |
| Einzelhaft | zeitbegrenzte Strafen |
| Hinrichtungsraum | gemeinsame kurze Sequenz |
| Korridore / Übergänge | verknüpfen Räume, führen zu fiktiven Ausbruchs-Triggern |

Optionale Module: Wäscherei, Bibliothek, Keller, Besuchsraum, Sporthalle, Lieferantenbereich, Lagerhalle, Wartungsbereich, zweiter Zellenblock, weiterer Außenbereich. Ein Modul muss vor Rundenstart aktiv sein, wenn eine gewählte Route es voraussetzt. Nicht gewählte Module können sichtbar, aber unzugänglich sein; keine willkürlichen unsichtbaren Wände in erlaubten Bereichen. Dynamisch geschlossene Bereiche müssen Tagesplan und Aufgaben berücksichtigen.

### 12.2 Graybox-Richtlinien (MAP-02, PROPOSAL)

```text
                  [ Hof / Appellfläche ]
                           |
 [ Werkstatt ] -- [ Kantine / Küche ] -- [ optionales Modul ]
         |                 |                      |
 ================= Hauptkorridor =========================
         |                 |                      |
 [ Zellenblock ]     [ Duschen ]          [ Sicherheitsbüro ]
         |                                        |
 [ Krankenstation ]                    [ Einzelhaft / Sequenzraum ]
```

Schematisch, kein finaler Grundriss oder realer Bauplan. Ziel: alternative Wege, natürliche Sichtunterbrechungen, keine Sicht auf alle Fluchtpunkte aus einem einzigen Raum. Kernlaufwege zwischen benachbarten Aufgaben möglichst 5–15 s; konkrete Distanzen aus Bewegungstempo und Playtest ableiten. NPCs brauchen ausreichend breite Wege, Warteschlangen, stabile Navigationsflächen und Ausweichmöglichkeiten. Türen müssen ihren sichtbaren, physischen und autoritativen Zustand synchron halten. Mapmodule definieren Spawnpunkte, Zonen, Zugangskanten, Aufgabenpunkte, Interaktionspunkte und Navigationsdaten. Kameras haben bewusst begrenzte Abdeckung, keine vollständige Überwachung aus einem Terminal.

---

## 13. Dynamische Ereignisse (EVT-01, FIX)

Wenige kleinere und selten begrenzte größere Ereignisse. Meistes Chaos kommt von Spielern und NPCs. DEFAULT: 0–3 kleinere Ereignisse (typisch 1–3), 0–1 größeres Ereignis pro Runde; nicht alle gleichzeitig. Ereignisse dürfen keine automatischen Siege/Niederlagen verursachen oder Aufgaben minutenlang blockieren. Einzelne Ereignisse können durch gültige Spieler- oder NPC-Aktionen ausgelöst werden.

| Event | Effekt | Beispielhafte Dauer / Reaktion (PROPOSAL) |
|---|---|---|
| Kamera defekt | begrenzter Kamerafeed aus | 5–10 s Reparaturinteraktion |
| Verstopfte Toilette | kleine Betriebsaufgabe | 5–10 s Interaktion |
| NPC-Schlägerei | lokale Störung | normale Kampf-/Wärterregeln |
| Fehlalarm | Signal ohne bestätigten Täter | kurze Untersuchung, kein Strafbeweis |
| Lokaler Stromausfall | begrenzter Bereich beeinflusst | ca. 20–40 s oder kurze Reparatur |
| Ungeplante Lieferung | zeitliche Spielgelegenheit | nur bei gültigem Routen-/Modulplan |

`ScheduledEvent` enthält Typ, Startfenster, Dauer, betroffene Zone, Voraussetzungen und Reaktionslogik. Ereignisse pausieren während globaler Sequenzen. Ereignisbudget skaliert mit Anzahl Wärter. Ein optionaler Liefertermin darf keine nicht ausgewählte Route stillschweigend aktivieren; wenn die Lieferung eine Route eröffnet, muss sie Teil des validierten RoundPlans sein. Keine großflächige dauerhafte Systemsperre.

---

## 14. Benutzeroberfläche und UX (UI-01, FIX)

Reduziertes funktionales HUD, keine Minimap und keine automatische Verdachts-/Fluchtroutenanzeige.

| Ansicht | Inhalt |
|---|---|
| Häftling | Tageszeit/Phase, Restzeit, Pflichtaufgabe, Strafleben, Inventar/aktiver Slot, Interaktionshinweis, Alarm |
| Wärter | Tageszeit/Phase, Restzeit, Aufgaben, Ausrüstung, Interaktionshinweis, Alarm |
| Häftlingssicht | Namen anderer menschlicher Häftlinge bei Sichtkontakt; keine NPC-Nametags |
| Sicherheitscomputer | Akten, Register, Kameras, zulässige Türsteuerung; keine automatischen Hinweise auf versteckte Aktenfehler |
| Kontrollansicht | tatsächlich gefundenes Inventar und entdeckte, zuordenbare Beweise, keine versteckten Delikte |
| Zuschauer | erlaubte Perspektive, Restzeit, Rollen-/Statusinformation der beobachteten Perspektive soweit erforderlich |
| Lobby | Teilnehmer, Rolle/Präferenz, Modus, Ready, Einstellungen, Einladung |
| Ergebnis | Wärtersieg / Häftlingssieg / Unentschieden, persönliche Ausbruchsergebnisse, optionale Rundenzusammenfassung |

**PROPOSAL:** Phasenwechsel und Anweisungen zusätzlich als Text (Zugänglichkeit); Lautstärke-, Mute-, Sensitivitäts-, FOV- und Grafikoptionen, Remapping, reduzierte Kameraeffekte und Blitz-/Flackereffekte. Kurze kontextsensitive Erklärungen beim ersten Spielstart (kein längeres Pflicht-Tutorial), klare visuelle Interaktionszustände. Keine kosmetische Progression. Rollenspezifische UI muss Datenfilterung respektieren; bloßes Verstecken eines Widgets ist kein Informationsschutz.

---

## 15. Art Direction und Sound

### 15.1 Grafik (ART-01, FIX)

Klassischer Low-Poly-Stil: einfache geometrische Formen, weitgehend normale Körperproportionen, funktionale Farbpalette, einfache Materialien, gut lesbare interaktive Gegenstände, modulare Architektur. Kein Retro-Pixelzwang, keine extrem übertriebenen Körperproportionen, kein Gore. Humor vor allem durch Situationen, physische Reaktionen und Ragdoll. NPCs und Spieler verwenden denselben Pool aus Gesichtern, Körperformen, Frisuren und Häftlingsuniformen. Wärteruniformen klar erkennbar. Zufallscharaktere pro Runde; keine permanenten freischaltbaren Skins. Performance vor aufwendigen Effekten.

**PROPOSAL:** URP, gemeinsame Materialpaletten, einfache Beleuchtung und LODs, modulare Prefabs. Identische visuelle Pipeline und Animationen für NPC und Mensch. Keine Rolleninformation über unterschiedliche Renderqualität, LODs oder Collider offenlegen. Art-Assets erst nach bewiesenem Kern-Gameplay umfassend produzieren.

### 15.2 Audio (AUD-01, FIX)

Räumliche Schritte, Türen, Schlüssel, Interaktionsgeräusche, Umgebung, automatische Durchsagen, Alarm, NPC-Gemurmel, übertriebene Kampf-/Ragdoll-Sounds und humorvolle Sequenzmusik. Während des regulären Spiels keine durchgehende Hintergrundmusik; Musik gezielt für Menü, Rundenstart, Hinrichtung und Ergebnisse. Identische grundlegende Charaktergeräusche bei NPC und Mensch. Team-Voice ist nicht räumlich und gehört nicht zu den hörbaren Charaktergeräuschen der Gegenseite. Alarmsignale akustisch und visuell verständlich machen.

---

## 16. Kein langfristiger Fortschritt (PRG-01, FIX)

Alle Runden beginnen unabhängig von vorherigem Erfolg. Keine XP, Levels, Skilltrees, permanente Gegenstände, freischaltbare Kosmetik, Battle Pass, Währung, Shops, Grinding, permanente Wirtschaft oder Ranglisten. Wiederspielwert durch neue Seeds, Rollenwechsel, neue soziale Situationen und erlernte Spielerfähigkeiten. Einstellungen dürfen lokal gespeichert werden; temporäre Rollenrotation und Rundenergebnisse in einer Lobby sind keine Progression. Monetarisierung und Preis sind OPEN, nicht Teil des Gameplay-Designs.

---

## 17. Technische Architektur: Unity / C#

### 17.1 Fixe Plattform und Technologie (TEC-01, FIX)

Unity mit C#, Windows-PC, Steam, Maus/Tastatur, Player-Hosted/Listen-Server. Keine eigenen Dedicated Server zum Start, kein Konsolen-/Crossplay-Zwang, kein zusätzliches Pflichtkonto vorgesehen. Steam-Einladungen, öffentliche/private Lobbys und Rematch. **OPEN:** genaue Unity-Version, Netzwerkbibliothek, Transport/Relay, Steam-SDK-Integration, Voice-SDK, konkrete Packages, Lizenzen und Hardware-Zielwerte. URP, NavMesh, ScriptableObjects und modulare Prefabs sind PROPOSAL/Architektur-Defaults. Vor Implementierung Kompatibilität der konkreten SDK-Versionen prüfen; keine unbestätigten API-Details voraussetzen.

### 17.2 Systemgrenzen (TEC-02, PROPOSAL)

| Modul | Verantwortung | Abhängigkeiten (logisch) |
|---|---|---|
| `LobbyService` | Mitglieder, Modus, Ready, Einstellungen, Rollenverteilung | Plattformadapter, Netzwerk |
| `MatchAuthority` | autoritative Phase, Uhr, Lifecycle, Start/Ende | Lobby, Generator, ResultService |
| `RoundGenerator` | validierter Seed-basierter Plan | statische Content-Definitionen |
| `CharacterRegistry` | Figuren, private Controller-Zuordnung, Rolle/Status | MatchAuthority |
| `MovementSystem` | First-Person-Input, validierte Bewegung, NPC-Bewegung | Registry, World |
| `InteractionSystem` | generische Anfragen, Reichweite, Zustandsprüfung | Registry, World, MatchPhase |
| `ScheduleSystem` | Tagesplan, Aufgabenphase, Zeitfenster | MatchClock |
| `AccessSystem` | Zonen-/Rollen-/Aufgabenregeln | Schedule, Registry |
| `TaskSystem` | Aufgaben und Interaktionspunkte | Schedule, Interaction |
| `NpcDirector` | autonome Entscheidungen, Navigation, Eventbudget | Schedule, Interaction, Registry |
| `ItemSystem` | Spawn, Besitz, Inventar, Carry, Tausch, Beschlagnahmung | Interaction, Registry |
| `EscapeSystem` | Route-State, Voraussetzungen, Exit-Validierung | Items, Access, Interaction, MatchClock |
| `IncidentSystem` | versteckte Verstoß-Episoden | Access, Task, Item, Combat |
| `EvidenceSystem` | entdeckte und zuordenbare Beweise | Incident, Registry, Observation |
| `SanctionSystem` | validierte einmalige Sanktion und Strafleben | Evidence, Item, Registry |
| `CustodySystem` | Fesselung, Transport, Haft, Befreiung | Registry, Sanction, Interaction |
| `CombatSystem` | Treffer, Schubsen, Knockout, Recovery | Movement, Registry, Item |
| `InvestigationSystem` | Akten/Anomalien, Register, Beobachtungen | Generator, Registry, Evidence |
| `SecuritySystem` | Türen, Kameras, Alarm | Interaction, World |
| `EventDirector` | limitierte dynamische Ereignisse | MatchClock, Security, Task, NPC |
| `ExecutionDirector` | terminale Sequenz, globale Pause, Abschluss | Sanction, Custody, MatchAuthority |
| `ResultService` | persönliche Ergebnisse, Team-Ausgang, Rundenzusammenfassung | Registry, EscapeSystem |
| `SpectatorSystem` | passive Ansicht und Zielwechsel | Registry, ResultService |
| `VisibilityPolicy` | rollenbezogene Datenprojektionen | Registry, MatchPhase |
| `VoiceService` | autorisierte Mitgliedschaft in drei Kanälen | Registry, Plattformadapter |
| `Presentation` | HUD, Audio, Animation, UI | gefilterte Snapshots und Ereignisse |

Rundenstatus lebt ausschließlich im Match-Kontext. `RoundGenerator` ist möglichst reiner C#-Code ohne Szenenabhängigkeit. Netzwerk-, Voice- und Steam-Adapter sind austauschbare Infrastruktur. UI darf keine Domain-Regeln direkt verändern. Keine direkte zyklische Abhängigkeit zwischen MatchAuthority, ResultService und Registry: MatchAuthority orchestriert über Events bzw. schmale Interfaces.

### 17.3 Empfohlene Ordnerstruktur (an vorhandenes Projekt anpassen)

```text
Assets/_ProjectPrison/
  Art/{Characters,Environment,Props,Materials,Animations,VFX}/
  Audio/{SFX,VoiceLines,Music,Mixers}/
  Content/{Items,Routes,Tasks,Rules,Personalities,Events,Maps,Balance}/
  Prefabs/{Characters,Interactables,WorldModules,UI}/
  Scenes/{Bootstrap,MainMenu,Lobby,Prison_Prototype,Prison_Main}/
  Scripts/
    Domain/{Match,Characters,Items,Escapes,Rules,Evidence,Results}/
    Application/{Lobby,Round,Interaction,Tasks,NPC,Security,Custody,Combat}/
    Infrastructure/{Networking,Steam,Voice,Persistence}/
    Presentation/{Player,HUD,Animation,Audio,Spectator}/
    Config/
    Editor/
  Tests/{EditMode,PlayMode,Multiplayer}/
Docs/{GAME_DESIGN.md,DECISIONS.md,TEST_MATRIX.md}
```

`Domain` möglichst unabhängig von Unity-MonoBehaviours und SDKs halten, sofern sinnvoll. `ScriptableObject`-Assets enthalten statische Content-Daten; Runtime-Zustände niemals durch Mutation der Asset-Definition teilen. Prefabs sind Darstellung/Interaktionsadapter. Keine unnötige Framework-Komplexität oder Service-Locator-Zwang.

### 17.4 Szenen und Lifecycle

Bootstrap: Infrastruktur initialisieren. MainMenu: Lobby erstellen/finden/beitreten. Lobby: Rollen, Ready, Settings. Prison: Host generiert Plan und spawnt Welt/Figuren; Clients laden benötigten Content und melden Ready. Spiel: autoritative Uhr und Zustände. Results: finales Snapshot. Rematch: alten Match-Kontext vollständig entsorgen, NPC-/Item-/Event-/Voice-/Beweiszustand zurücksetzen, neuen Seed generieren, Lobby und Einstellungen erhalten. Keine versteckten Informationen aus dem vorigen Match in neue Runden übertragen.

---

## 18. Multiplayer, Datenschutz der Spielinformationen und Fehlerfälle

### 18.1 Autorität (NET-01, FIX Grundprinzip)

Ein menschlicher Host simuliert NPCs und autoritative Spielregeln. Andere Clients senden Eingaben oder Interaktionsanfragen, nicht selbst behauptete Resultate. Host validiert Bewegung/Interaktion, Rollenrechte, Reichweite, Sichtlinie soweit relevant, Cooldown, Matchphase, Itembesitz, Beweise, Routenanforderungen und Statuswechsel. Client-Prediction und Interpolation nur für responsive Darstellung, mit autoritativer Korrektur. Wahl der Netzwerklösung OPEN.

**Wichtig:** Keine eigene Dedicated-Server-Infrastruktur bedeutet nicht automatisch null laufende Kosten; Relay, NAT-Traversal, Lobby- und Voice-Angebote können Limits oder Kosten haben. Vor Auswahl prüfen. Keine absolute Cheat-Sicherheit: Host kann private Daten manipulieren oder auslesen. Ein zukünftiger Dedicated Server bleibt architektonisch möglich, aber nicht Teil des initialen Umfangs.

### 18.2 Private Identitätszuordnung (NET-02, FIX)

Das vollständige Mapping `ConnectionId -> PlayerId -> InmateId -> IsHuman` existiert nur hostintern. Öffentliche Figurenrepräsentation enthält eine in-world `ActorId`, Modellmerkmale, sichtbare Bewegung/Animation und Gefangenennummer, nicht menschliche Controller-ID. Wärter erhalten niemals eine komplette Liste mit `IsHuman`-Flags für Häftlingsfiguren, private Seeds, unentdeckte Beweise oder fremde geheime Inventare. Häftlingsclients erhalten ausdrücklich die zur Erkennung anderer Spieler-Häftlinge notwendige Zuordnung. Separate private Nachrichten/rollenbezogene Snapshots statt global replizierter Variablen mit lokal verborgenem UI.

**Technischer Stolperstein:** Standard-Netzwerkobjekte mit sichtbarer Client-Ownership, RPC-Absendern oder unterschiedlichen Prefabtypen können selbst dann Menschen verraten, wenn Nametags deaktiviert sind. PROPOSAL: server-owned öffentliche Figurenproxies für NPCs und Spieler-Häftlinge, privater Eingabekanal zur eigenen Figur, getrennte Darstellung von Controller und Actor. Konkrete Umsetzung mit gewählter Bibliothek durch Paket-/Inspector-Tests verifizieren; auch Spawnreihenfolge, Voice-Metadaten, Debug-Ausgaben und unterschiedliche Bewegungsraten prüfen. Ein Host-Wärter kann trotzdem interne Daten sehen, wenn er manipuliert.

### 18.3 Replikation und Aktionen (NET-03, PROPOSAL)

| Art | Beispiele | Ansatz |
|---|---|---|
| häufige Zustandsupdates | Position, Rotation, Bewegung, sichtbare Physik | interpolierte Snapshots, paketverlusttolerant, Rate profilieren |
| kritische Aktionen | Itemtransfer, Strafe, Türstatus, Escape, Phase | zuverlässige, validierte Nachrichten, idempotente Verarbeitung |
| private Informationen | eigenes Inventar, zulässige Nametags, Suchergebnis | explizit nur autorisierte Empfänger |
| Weltzustand | Türen, Alarm, sichtbare Items, NPC-Animation | initialer Snapshot und Änderungen |
| Ergebnisse | endgültige Zusammenfassung | zuverlässig am Matchende |

Jede Anfrage besitzt `RoundId`, Ziel-/Objekt-ID und ggf. `RequestId`; veraltete oder doppelte Requests ablehnen bzw. idempotent beantworten. Der Host ermittelt den Absender aus der Verbindung, niemals aus einem beliebigen Client-Parameter. Rejoin/Snapshot darf private Daten nicht versehentlich als öffentliche Payload enthalten. Während ExecutionSequence alle aktiven Gameplay-Requests ablehnen, nicht nur UI sperren.

### 18.4 Disconnects und Host-Ausfall (NET-04, PROPOSAL / OPEN)

Für den Prototyp kein laufender Rollenwechsel und kein Mid-Match-Join als aktiver Spieler. Neue Teilnehmer warten bis zur nächsten Runde (ggf. passiv zuschauen, nur mit erlaubtem Voice-Zugriff). Disconnected Häftling bekommt keinen Ausbruch und keinen persönlichen Sieg; ein vorher validierter Ausbruch bleibt gültig. Figur zunächst kontrolliert entfernen oder als nicht-siegfähigen NPC weiterführen; genaue Rejoin-Regel OPEN, zur Erstimplementierung sauberer terminaler `Disconnected`-Status. Nicht als Hinrichtung werten. Falls alle noch aktiven Häftlinge disconnecten, Match als abgebrochen/incomplete markieren, um keinen künstlichen Sieg aus einem leeren Match abzuleiten. Wenn letzter Wärter disconnectet, Match abbrechen statt automatischem Häftlingssieg. Bei Host-Ausfall Verbindung beenden und zum Menü zurückkehren, verständliche Meldung. Keine Host-Migration im MVP. Nach Abbruch können verbleibende Spieler neue Lobby erstellen bzw. in bestehender Lobby rematchen, falls Host noch da ist. Finales Verhalten vor Release abstimmen.

---

## 19. Datenmodelle und Konfiguration

### 19.1 Statische Definitionen (PROPOSAL)

Folgende Modelle sind schematisch; Feldtypen und serialisierbare Referenzen an die tatsächliche Unity-Version anpassen. IDs sind stabile interne Schlüssel, nicht Anzeigenamen.

```text
LobbyConfig { minPlayers, maxPlayers, roleMode, durationSeconds,
              startingPenaltyLives, roleRatioProfile, npcCountProfile }
BalanceConfig { walkSpeed, sprintSpeed, jumpHeight, inventorySlots,
                searchDuration, cuffLimit, detentionDurations, alarmDuration,
                alarmCooldown, knockoutDuration, recoveryImmunity,
                phaseGrace, escapeWinThreshold, eventBudgets, routeCountProfile }
MapModuleDefinition { id, requiredModules[], zones[], spawnAnchors[],
                      taskAnchors[], routeAnchors[], navConfig }
ZoneDefinition { id, moduleId, accessRulesByPhase[], guardPermissions[] }
PhaseDefinition { id, durationWeight, requiredTaskIds[], zoneRuleSetId }
TaskDefinition { id, roles[], phaseIds[], anchorType, actionType,
                 durationSeconds, required, associatedAccessRule }
ItemDefinition { id, displayName, prefab, legalContextRuleId,
                 inventorySizeType, allowedInteractions[], tagIds[] }
EscapeRouteDefinition { id, complexity, risk, requiredModuleIds[],
                        sharedConditions[], personalConditions[], timeWindow,
                        hintDefinitions[], cooperationCount, blockPolicy, exitAnchorId }
NpcPersonalityDefinition { id, decisionWeights, violationWeights, responseWeights }
ViolationDefinition { id, severity, penaltyLives, evidenceKinds[],
                      sanctionType, episodeRule, detentionSeconds }
EventDefinition { id, category, durationRange, moduleRequirements[],
                  effectType, recoveryTaskId }
RecordAnomalyDefinition { id, kind, affectedFields[], clueReferenceId,
                          eligibleActorKind, generationConstraints }
```

Keine `CraftRecipeDefinition`, `Currency`, `XP`, `SkillTree`, `Shop` oder NPC-Auftragsmodelle implementieren. Definitionen für Körperfähigkeiten werden rollenübergreifend verwendet. Keine `maxUses`-Kapazität für EscapeRoute: individuelle und zeitliche Bedingungen ersetzen feste Nutzungslimits.

### 19.2 Autoritative Runtime-Daten (PROPOSAL)

```text
RoundPlan { roundId, seed, contentVersion, configSnapshot, activeModuleIds[],
            selectedRouteIds[], itemSpawns[], inmateRecords[], npcProfiles[],
            clueSpawns[], eventSchedule[] }
ActorState { actorId, worldIdentityId, role, position, movementState,
             custodyState, combatState, terminalState, inventoryItemIds[], carryItemId }
PrivatePlayerBinding { connectionId, playerId, actorId, role, personalResult }
InmateState { actorId, penaltyLives, assignedCellId, assignedJobId,
              attendanceByPhase, warningHistory }
ItemInstance { itemId, definitionId, locationKind, ownerActorId?, anchorId?, pose }
RouteRuntime { routeId, state, progress, windowState, blockReason, sharedFlags }
ViolationIncident { incidentId, actorId, violationId, roundId, startTick,
                    endTick?, episodeKey, serverFacts, sanctioned }
EvidenceRecord { evidenceId, incidentId, actorId, kind, sourceId,
                 discoveredByGuardId, discoveredTick, sharedWithGuardIds[] }
CustodyRecord { actorId, guardId, cuffInstanceId, destinationId, startedTick,
                detentionUntilTick?, released }
InmateRecord { actorId, displayedFields, referenceFields, privateAnomalyKind }
RoundResult { roundId, outcome, personalResults[], escapedHumanCount,
              escapedNpcCount, optionalRoundStats }
```

`terminalState` = None / ExecutionPending / Eliminated / Escaped / Disconnected. Ein terminales Ergebnis ist nicht reversibel (ExecutionPending geht nur zu Eliminated). `ActorState` allein ist kein Netzwerk-Payload; rollenbezogene DTOs verwenden. Item-Lokation ist disjunkt: World, Inventory, Carried, Hidden, Confiscated oder Removed. Ein Item hat exakt eine gültige Lokation. Bewusstlosigkeit, Fesselung und terminaler Status gemeinsam validieren. NPCs besitzen keinen `PrivatePlayerBinding`.

### 19.3 Beispiel-Kommandos (Pseudocode)

```text
RequestInteract(roundId, requestId, targetId, actionId)
RequestMove(roundId, inputSequence, inputFrame)
RequestSearch(roundId, requestId, targetActorId)
RequestApplySanction(roundId, requestId, evidenceId, sanctionId)
RequestTransferItem(roundId, requestId, itemId, destinationId)
RequestCuff(roundId, requestId, targetActorId)
RequestAlarm(roundId, requestId, terminalId)
RequestSpectate(roundId, targetActorId)
```

Keine `RequestEscapeSuccess`, `SetPenaltyLives` oder `SetIsHuman`-Clientbefehle. Flucht erfolgt über autoritative Exit-Prüfung. Bei jeder Anfrage: Rolle, aktiver Zustand, Phase, Besitz/Reichweite, erlaubte Zielaktion, Cooldown und Idempotenz prüfen. NPCs verwenden dieselben Domain-Regeln über eine interne Aktionsquelle.

### 19.4 Startwerte für Balancing (alle DEFAULT)

| Parameter | Startwert / Bereich | Testziel |
|---|---|---|
| Runde | 25 min, konfigurierbar 20–30 | genug Zeit für Vorbereitung, keine langen Leerlaufphasen |
| Menschen | 4–12 | 4 Spieler vollständiges Erlebnis |
| Strafleben | 5 | leichte Fehler verzeihbar, schwere Fehler relevant |
| Inventar | 5 Slots | Entscheidungen ohne lange Menüs |
| Routineinteraktion | 3–15 s | kurze Aufgaben, wenig Pflichtzeit |
| Einzelhaft | 30–90 s | Strafe spürbar, nicht Hauptspielinhalt |
| Knockout | 2–5 s | lustig, aber kein Stunlock |
| Suche | ca. 3 s | Kosten durch Aufmerksamkeit, keine Massenabfertigung |
| Handschellen | 2 Sets pro Wärter | keine dauerhafte Massenfesselung |
| Alarm | 30 s, Cooldown 120 s | taktisch, kein Daueralarm |
| Globale Hinrichtungssequenz | 5–10 s | kurzer gemeinsamer Moment |
| Größere Events | höchstens 1 | kein dominierendes Event-Chaos |
| Sieggrenze Häftlinge | 2 echte Ausbrüche | 0 = Wärter, 1 = Remis |
| Bewegungswerte | noch offen, für beide Rollen gleich | identische Grundfähigkeiten |

Balancewerte zentral konfigurieren und validieren. Bei privaten Lobby-Overrides gültige Grenzen erzwingen. Keine Behauptung, dass Startwerte bereits ausgeglichen sind.

---

## 20. Entwicklungsfahrplan und Akzeptanzkriterien

### Phase 0 — Technisches Fundament

- Unity-Projekt und geprüfte Packages festlegen; Git/Versionskontrolle, Basisstruktur, Build-Ziel Windows.
- Lokaler First-Person-Controller, Graybox, Interaktionssystem, Rollen/Actor-Registry, kleine Netzwerk-Testszene.
- Listen-Server, Host/Join, Ready, minimaler Rollenmodus, RoundId und saubere Szenenübergänge.
- Autoritative gemeinsame Bewegung/Interaktion, private Figurzuordnung, erste EditMode-/PlayMode-Tests.

**Abnahme:** 4 menschliche Clients einschließlich Host können verbinden, gültige Rollen erhalten, sich bewegen und ein Testobjekt korrekt gemeinsam sehen. Eine verbotene Client-Aktion wird abgelehnt. Wärterclient hat keine sichtbare oder frei replizierte menschliche Häftlingszuordnung. Drei Rematches ohne Neustart und ohne alten Matchstatus. Erst lokale Netzwerkverbindung, danach Transport/Steam-Integration gemäß gewähltem SDK.

### Phase 1 — Minimaler Core-Gameplay-Prototyp (MVP A)

- 1 Graybox-Gefängnis mit Zellen, Hof/Appell, Kantine, einfachem Sicherheitsbereich, kurzer Haft und Platzhalter-Sequenzraum.
- 4 Spieler (3 Häftlinge, 1 Wärter), 10–15 NPCs. NPC-Routine, wenige Persönlichkeitstypen, gleiche Animationen.
- Rundenzeit, Tagesphasen, kurze Aufgaben, Zonenregeln, einfache Suche, Beweise, Strafleben, einfache Festnahme und finales Ausscheiden.
- 2 abstrakte Ausbruchswege (ein Solo-Weg und ein weiterer unterschiedlich komplexer Weg), mindestens eine jeweils nutzbare Option. Bei nur zwei implementierten Routendefinitionen zunächst Varianten in Seed/Items; die vollständige dynamische Auswahl folgt später.
- Minimales Inventar ohne Crafting, Exit-Validierung, 0/1/2+-Rundenergebnis, passiver Zuschauermodus, einfaches HUD. Platzhalter für Strafen/Sequenzen; kein finales Art- oder Audio-Design erforderlich.

**Abnahme:** vollständige Runde vom Lobby-Start bis Ergebnis und Rematch; Häftling kann erfolgreich fliehen oder nach entdeckten Verstößen ausscheiden; ein NPC kann Regeln brechen, ohne automatisch echte Spieler zu verraten; Wärter kann ohne Beweis nicht Leben abziehen; mindestens ein tatsächlich spielbares 4-Personen-Match mit Feedback zur Wärterrolle. Core Loop muss Spaß machen, bevor größere Content-Produktion startet.

### Phase 2 — Vertical Slice (MVP B)

- Kleine ausgearbeitete Map mit Kernbereichen, 4–8 Spielern, ca. 15–30 NPCs.
- 3–5 implementierte Ausbruchswege mit zufälliger Teilmenge, organischen Hinweisen und Blockierung.
- Ausgereiftes Inventar, Gegenstandstausch/Diebstahl/Verstecken/Beschlagnahmung, keine Herstellung.
- Aktencomputer mit randomisierten echten Hinweisen und harmlosen Fehlern, Kameras, Beweisführung, Transport/Befreiung, elektrische-Stuhl-Sequenz, Kampf/Ragdoll, einfacher Alarm.
- Rollenbasierter Voice Chat, Zuschauertrennung, UI, erste Soundeffekte und klassische Low-Poly-Grafik.
- Kleine Ereignisse, Steam-nahe Lobbyfunktion und Tests unter realistischen Netzwerkbedingungen.

**Abnahme:** komplette 20–30-minütige Runde mit beiden Rollen und allen Kernmechaniken; vollständiger Reset; keine automatischen Identitätsleaks an Wärter; Aktenhinweise fehlen in manchen Seeds; mehrere Häftlinge nutzen denselben Weg; Sequenz friert relevante Weltaktionen ein; getrennte Voice-Kanäle; spielbarer Wärter mit nur einem Mitspieler in seiner Rolle (4er Lobby). Mindestens eine Runde mit 4 und eine mit 8 Menschen tatsächlich spielen und auswerten.

### Phase 3 — Content und Wiederspielwert

- 8 vorgeschlagene Routen bzw. bestätigter finaler Pool, 4–12 Spieler, skalierende NPC-Zahl/Mapmodule/Route-Auswahl.
- Weitere NPC-Persönlichkeiten, kurze Aufgaben, Aktenvarianten und limitierte Ereignisse.
- Alle fünf Rollenverteilungsmodi, Konfigurationsgrenzen, robuste Lobby/Steam-Einladung.
- Seed-Validator, Reproduzierbarkeit und Fallbacks; Edge-Cases für Transport, Routen und Disconnects.

**Abnahme:** alle geplanten Lobbygrößen startbar, keine ungültigen Startpläne bei automatisiertem Seed-Test, drei unterschiedliche Seeds ergeben tatsächlich andere Rundenbedingungen, 12er Lobby im Playtest grundsätzlich funktionsfähig. Keine neue Progression oder Crafting hinzufügen.

### Phase 4 — Polish, Balancing, Release-Vorbereitung

- Finales Art-/Audio-Polish, Animationen, verständliche HUDs, Zugänglichkeit, Performance/Netzwerkprofiling, Absturz- und Fehlerbehandlung.
- Rollenbalance in 4-, 6-, 8- und 12-Spieler-Konfigurationen testen, insbesondere Solo-Wärter, Aktenhinweise, Strafen und Sieggrenze.
- Windows-Build, Steam-Integration und Anforderungen in konkreter SDK-/Plattformversion prüfen, Asset-/Audio-Lizenzen dokumentieren, Voice-/Datenschutzoptionen und Nutzer-Mute testen.

**Abnahme:** keine bekannten blockierenden Bugs in kritischen Spielflüssen, dokumentierte Playtests, stabile Rematches und überprüfte Informationsgrenzen. Konkrete Release-Performanceziele und akzeptable Netzwerkgrenzen anhand Zielhardware festlegen. Kein Release-Datum oder Entwicklungsaufwand ohne tatsächliche Projektgrundlage versprechen.

---

## 21. Testmatrix und Balancing-Auswertung

### 21.1 Kritische Funktionstests

| Test-ID | Szenario | Erwartung |
|---|---|---|
| QA-01 / LOB-01 | 4, 5, 6, 8, 10, 12 Spieler starten | beide Rollen vorhanden, gültige Quote und passender Rundenplan |
| QA-02 / LOB-02 | alle fünf Rollenmodi und ungültige Host-Zuweisung | gültige Verteilung; leeres Team verhindern |
| QA-03 / RND-01 | Zeit abgelaufen, aktive Häftlinge verbleiben | genau ein finales Ergebnis |
| QA-04 / RND-01 | alle menschlichen Häftlinge entkommen/ausgeschieden | vorzeitiges Ende nach ausstehender Sequenz |
| QA-05 / WIN-01 | 0, 1, 2+ echte Fluchten; NPC-Fluchten variieren | Wärtersieg, Remis, Häftlingssieg; NPCs ändern Ergebnis nicht |
| QA-06 / INF-01 | Wärterclient betrachtet Figuren, Pakete, Ownership und Voice-Metadaten | keine automatische NPC/Mensch-Zuordnung; Aktenhinweis bleibt legitimer Spielhinweis |
| QA-07 / INM-02 | Häftlingsclient sieht andere Spieler | nur zulässige Nametags, keine automatische globale Position |
| QA-08 / EVD-01 | Verstoß unbemerkt, Aktenfehler bekannt oder Gerücht | kein Straflebensverlust möglich |
| QA-09 / EVD-01 | beobachteter Verstoß / Fund / Appell / Kamera | richtige Person und Strafe, aktive Ahndung nötig |
| QA-10 / PEN-01 | identische Strafe mehrfach oder parallel durch zwei Wärter | genau einmal angewendet |
| QA-11 / RND-03 | Phasenwechsel in vormals erlaubter Zone | Kulanzzeit, danach registrierbarer Verstoß, keine automatische Strafe |
| QA-12 / PEN-02 | Fesselung, Transport, Befreiung, Timeout | Item-/Kampfblockade, Handschellen zurück, keine Lebensrückgabe |
| QA-13 / PEN-03 | letzter Strafpunkt, parallele Anfragen | einmaliger ExecutionPending-Status, kurze Sequenz, endgültiges Ausscheiden |
| QA-14 / PEN-03 | Item-/Escape-Anfragen während Sequenz | abgelehnt, aktive Uhr pausiert, danach konsistenter Zustand |
| QA-15 / SPC-01 | Zuschauer versucht Interaktion oder aktiven Voice-Kanal | abgelehnt, nur passive Perspektive |
| QA-16 / COM-01 | Spieler entkommt oder scheidet aus | atomarer Kanalwechsel, kein aktiver Voice-Zugriff |
| QA-17 / ITM-01 | zwei Spieler greifen gleichzeitig dasselbe Item | genau ein Besitzer, kein Duplikat |
| QA-18 / ITM-01 | Drop, Tausch, Diebstahl, verstecken, Beschlagnahme | konsistente Besitzzuordnung und Darstellung |
| QA-19 / ESC-01 | mehrere Menschen benutzen vorbereitete Route | keine Nutzungskapazität oder Verbrauch durch ersten Ausbruch |
| QA-20 / ESC-05 | Blockierung vor/nach gleichzeitigem Exit | Host entscheidet atomar, bestätigter Erfolg bleibt |
| QA-21 / ESC-07 | unbemerkte Flucht, Alarm-Flucht, NPC-Flucht | neutrale situationsgerechte Meldung, keine automatische Menschenidentität |
| QA-22 / GEN-01 | gleicher Seed, gleiche Konfiguration, gleiche Content-Version | identischer initialer Plan |
| QA-23 / GEN-01 | mindestens 1.000 Seeds je unterstützter Lobbygröße | alle Startpläne gültig oder geprüfter Fallback; mindestens eine Solo-Option |
| QA-24 / INV-01 | Seeds mit und ohne Aktenfehler, harmlose NPC-Fehler | variable, lösbare Hinweise ohne automatisches Reveal |
| QA-25 / NPC-01 | NPC-Alltag, Fehlverhalten, Flucht und Festnahme | gemeinsame Regeln, keine Teleport-/Strafsonderlogik |
| QA-26 / GRD-03 | Alarm, wiederholte Auslösung, Ignorieren | Cooldown, kein Lockdown, kein automatischer Lebensabzug |
| QA-27 / CMB-01 | Wärter niedergeschlagen, erneute Treffer | kurze Recovery, kein permanenter Kampftod, kein Stunlock |
| QA-28 / EVT-01 | Eventüberschneidung, deaktiviertes Modul | gültiges Budget, keine unerreichbare Pflichtaufgabe/automatischer Sieg |
| QA-29 / NET-04 | Host-/Wärter-/Häftlings-Disconnect | definierter Abbruch/Status, keine gefälschte Flucht |
| QA-30 / NET-03 | Replay alter Requests und ungültige Actor-ID | ablehnen, keine Änderung des neuen Match-Kontexts |
| QA-31 / RND-01 | 3+ Rematches, neue Seeds | Items, Strafen, Akten, NPCs, Routen, Tasks, Voice vollständig zurückgesetzt |
| QA-32 / PRG-01 | mehrere Runden gewonnen/verloren | keine XP, Freischaltung, Geld oder permanente Vorteile |
| QA-33 / MOV-01 | Rollen unter gleichen Bewegungsbedingungen | gleiche Grundgeschwindigkeit, Stärke, Sprung/Ausdauer |
| QA-34 / UI-01 | verschiedene Rollen, Alarm und Aufgaben | korrekter HUD-Inhalt, keine Minimap oder geheimen Daten |

### 21.2 Technische Testmethoden (PROPOSAL)

EditMode: Generator, Ergebnislogik, Regelvalidierung, Item-Transaktionen, Zustandsübergänge, Filterung. PlayMode: Interaktionen, Navigation, Tagesplan, Szenenreset, UI. Multiplayer: reale getrennte Prozesse, Host als Wärter und Host als Häftling, Paketverlust/Latenz, gleichzeitige Aktionen, Disconnects. Ein Host-Editor allein genügt nicht zum Nachweis privater Netzwerkdaten. Performance: Profiler mit maximaler NPC-/Spielerzahl, aktiven Ragdolls, Kameras und Events; Zielwerte und Testhardware erst festlegen. Automatisierte Tests ergänzen, nicht ersetzen, menschliche Spieltests.

### 21.3 Playtest-Metriken (PROPOSAL)

- Rundenergebnisse: Wärtersieg, Remis, Häftlingssieg, individuelle Fluchtquote, getrennt nach Lobbygröße und Erfahrung.
- Zeit bis zur ersten sinnvollen Aktion, erster Flucht, erster finaler Hinrichtung; Zuschauer-Wartezeit.
- Anteil Pflichtzeit und Laufwege, Anzahl und Dauer Transporte, Wärter-Leerlauf und parallele Störungen.
- Anteil gefundener Aktenhinweise, falsch verdächtigter NPCs, durch Beweise bestätigter Verstöße, unberechtigter Eingriffsversuche.
- Route-Nutzung, blockierte Routen, Seeds mit faktisch schwer erreichbaren Routen, Itemmangel.
- Spaßbewertung je Rolle, Bereitschaft dieselbe Rolle wieder zu spielen, Verständlichkeit der Regeln; qualitative Beobachtung lustiger Situationen.

Keine finalen Zielquoten behaupten. Als erstes Testziel: beide Rollen sollen in einer 4er Lobby freiwillig erneut gewählt werden und keine Rolle soll systematisch dominieren. Bei hoher Wärterüberforderung zuerst Aufgaben-/Eventbudget, NPC-Dichte, Route-Anzahl und Transportdauer prüfen. Bei dominanten Wärtern Such-/Haftmissbrauch, Hinweise, Map-Sichtlinien und erreichbare Routen prüfen. Nicht sofort die Kernregeln ändern. Falls die feste Sieggrenze 2 in größeren Lobbys unfair ist, neue Grenze mit Auftraggeber abstimmen.

---

## 22. Offene Entscheidungen und Entscheidungsregister

### 22.1 Offene Punkte und bewusst ergänzte Defaults

| Punkt | Status / Entscheidung |
|---|---|
| Endgültiger Titel / Markenverfügbarkeit | OPEN; Project Prison ist nur Arbeitstitel, nicht recherchiert |
| Unity-Version, Netzwerklibrary, Steam-Transport, Voice-SDK | OPEN; anhand des realen Projekts und aktueller SDK-Dokumentation wählen |
| Spieler-/NPC-Zahlen, exakte Quote | DEFAULT 4–12, Tabelle in Abschnitt 2; 4er Lobby Kernziel |
| Rundentag / Uhr | DEFAULT ein komprimierter Tag und 25 aktive Minuten |
| Strafleben, Haftdauer, Alarm, Inventar | DEFAULT-Werte, nicht playgetestet |
| Offizielles Ergebnis bei mehreren Ausbrüchen | DEFAULT 0/1/2+; klares Ergebnis mit Remis bei einem Ausbruch ist bestätigte Richtung |
| Akten-Hinweisrätsel | Grundmechanik FIX, exakte Referenzen und Wahrscheinlichkeiten PROPOSAL |
| Finale acht Ausbruchs-Puzzles, Raumlayout und Items | Content-Vorschläge, nicht endgültig abgenommen |
| Finale Transportbefreiung, Sequenzpause, Mehrfachhinrichtungen | PROPOSAL, siehe Abschnitt 8 |
| Rejoin, Host-Ausfall, letzte aktive Partei disconnectet | MVP-Vorschläge, endgültige Release-Regeln OPEN |
| Performanceziel, Eingabe- und Zugänglichkeitsdetails | OPEN/PROPOSAL, konkrete Hardware und Nutzeranforderungen fehlen |
| Preis, Veröffentlichungsdatum, Altersfreigabe | OPEN; Plattformanforderungen und tatsächliche Darstellung vor Release prüfen |

Das GDD löst erkennbare Widersprüche durch Vorrang der jüngsten Entscheidungen: kein Crafting auch in Unity-Datenmodellen; keine Dialogmenüs für NPCs trotz organischer NPC-Sprachhinweise; klassischer Team-Voice statt öffentlicher letzter Worte; keine Lockdown-Stufen; keine automatische NPC-Steuerung; keine prozentuale Siegwertung; keine feste Fluchtkapazität. Wo eine frühere Empfehlung nicht ausdrücklich entschieden wurde, ist sie als DEFAULT oder PROPOSAL markiert. Es wurde kein Spiel implementiert und kein Balancing durch reale Tests bestätigt.

### 22.2 Traceability: alle 42 Gesprächsentscheidungen

| Nr. | Bestätigtes Ergebnis | Abschnitt |
|---:|---|---|
| 01 | Humor/Chaos + Social Stealth, Taktik ergänzend | 1 |
| 02 | kleine bis mittlere Lobbys, kleine Streamergruppen | 2 |
| 03 | 20–30 Minuten | 3 |
| 04 | First Person beide Rollen | 9 |
| 05 | individueller Sieg, freiwillige Kooperation | 4, 11 |
| 06 | unbekannte Identitäten, autonome auffällige NPCs | 5, 6, 10 |
| 07 | unterschiedlich komplexe, randomisierte Ausbrüche | 7 |
| 08 | Inventar und ursprünglich einfaches Crafting; Crafting durch 33 gestrichen | 4, 20 |
| 09 | Sicherheitsdienst + Management + Ermittlungen; zufällige Aktenfehler | 5 |
| 10 | abgestufte Strafen, begrenzte Leben, elektrischer Stuhl als Zuschauerereignis | 8 |
| 11 | klassischer Zuschauermodus | 11 |
| 12 | rollenbasierter Team-Voice | 10 |
| 13 | humorvoller physischer Kampf | 9 |
| 14 | modularer Gefängniskern | 12 |
| 15 | physische, sehr kurze Aufgaben | 3 |
| 16 | keine Währung, direkter Gegenstandstausch | 4, 16 |
| 17 | klares Rundenergebnis, Remis bei einem Ausbruch als Lösung | 11 |
| 18 | Host-konfigurierbare Rollenmodi | 2 |
| 19 | kleine und größere Events, bewusst klein gehalten | 13 |
| 20 | keine Progression | 16 |
| 21 | klassische Steuerung, keine Spezialtarnung | 9 |
| 22 | freie Wärterbefugnisse mit Grenzen | 5, 8 |
| 23 | Häftlinge erkennen echte Mitspieler | 4, 10 |
| 24 | organische Hinweise auf Ausbrüche | 7 |
| 25 | flexible phasenabhängige Zugänge | 3 |
| 26 | passive NPC-Interaktion, keine gezielte Manipulation | 6 |
| 27 | einfacher Alarm ohne komplexe Eskalation | 5 |
| 28 | funktionales HUD | 14 |
| 29 | klassischer Low-Poly-Stil | 15 |
| 30 | funktionaler, humorvoller Sound | 15 |
| 31 | Player-Hosted Multiplayer | 17, 18 |
| 32 | Unity/C# | 17 |
| 33 | minimaler Prototyp + Vertical Slice; Crafting vollständig entfernt | 4, 20 |
| 34 | temporäre/permanente Routendeaktivierung je Route | 7 |
| 35 | unbegrenzte Nutzung eines freigegebenen Wegs | 7 |
| 36 | situationsabhängige Ausbruchsmeldung | 7 |
| 37 | identische körperliche Grundfähigkeiten | 9 |
| 38 | direkte und nachträgliche Beweisführung | 8 |
| 39 | gestaffelte Festnahmen und Transporte | 8 |
| 40 | Windows-PC / Steam | 17 |
| 41 | dynamische Zahl an Ausbruchswegen nach Lobbygröße | 2, 7 |
| 42 | Platzhaltername | Kopf, 22 |

### 22.3 Definition of Done für eine Implementierungsaufgabe

Eine Aufgabe gilt erst als abgeschlossen, wenn sie die relevanten FIX-Regeln erfüllt, als modularer Bestandteil im bestehenden Projekt integriert ist, autoritative Validierung und Rollenfilterung berücksichtigt, sichtbares Feedback bietet, relevante Tests ausführt und dokumentiert, keine ausgeschlossenen Features einführt und keine neuen blockierenden Fehler im Rundenloop erzeugt. Wenn Tests nicht ausführbar sind, den Zustand explizit als ungetestet kennzeichnen.

### 22.4 Erste konkrete Aufgabe für einen KI-Agenten

> Lies GAME_DESIGN.md vollständig. Untersuche das vorhandene Unity-Projekt; falls keines existiert, plane ein minimales Unity/C#-Projekt für Windows mit Listen-Server-Unterstützung. Schlage kompatible Versionen und Netzwerk-/Steam-/Voice-Optionen mit belegbaren Vor- und Nachteilen vor; erfinde keine SDK-Aufrufe. Beginne ausschließlich mit Phase 0: Projektstruktur, Lobby/Match-Grundzustände, gemeinsamer First-Person-Controller, autoritative Interaktion, getrennte Actor- und Player-Identitäten sowie Teststrategie. Halte die konkreten Paketauswahlentscheidungen fest. Implementiere noch keine vollständige Map, keine Crafting-, Economy- oder Progressionssysteme. Dokumentiere nach jeder Teilaufgabe die geänderten Dateien und tatsächlich ausgeführten Tests. Erst nach bestandener Phase-0-Abnahme mit dem Core Gameplay fortfahren.

---

**Ende des GDD — Project Prison / v1.0**
