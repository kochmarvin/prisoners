# Testmatrix

Stand: 2026-12-04, Phase 0. Nur tatsächlich ausgeführte Tests sind als bestanden markiert. Testumgebung: macOS (Apple M1 Max), Unity 6000.4.0f1, NGO 2.14.0, macOS-Development-Build, alle Prozesse auf einem Rechner über `127.0.0.1`. **Kein Windows-Build getestet** (Modul fehlt, siehe D-018). Keine Tests unter Paketverlust oder Latenz.

## Automatisierte Tests

| Suite | Anzahl | Ergebnis | Ausführung |
|---|---:|---|---|
| EditMode `ProjectPrison.Tests.EditMode` | 37 | 37 bestanden | Test Runner (Editor) |
| PlayMode `ProjectPrison.Tests.PlayMode` | 4 | 4 bestanden | Test Runner (Editor, ein Prozess) |

### EditMode (Domain)

| Datei | Requirement / QA | Inhalt |
|---|---|---|
| `MatchLifecycleTests` | RND-01, WIN-01, QA-31 | Zustandsdiagramm, ungültige Übergänge, neue RoundId pro Runde, Abbruch, Ergebnis 0/1/2+ |
| `LobbyAndRoleTests` | LOB-01, LOB-02, QA-01, QA-02 | Quote für 4–12 Spieler, Zufallsverteilung variiert, Präferenzmodus, nie leeres Team, Start-Validierung, Rundenlänge 20–30 min |
| `IdentityPrivacyTests` | NET-02, INF-01, INF-02, INM-02, LOB-03, QA-06, QA-07 | Wärter erhält keine Häftlingszuordnung, Häftlinge sehen nur Spieler-Häftlinge, Terminalstatus irreversibel, deterministischer Cast pro Seed, eindeutige IDs/Nummern, Spawn-Reihenfolge und ActorId-Rang korrelieren nicht mit „Mensch“ (je 2000 Seeds) |
| `RequestAndInteractionTests` | NET-01, NET-03, QA-30 | Jede Validierungsstufe, Häftling an Wärterobjekt abgelehnt, alte Runde abgelehnt, Duplikat idempotent |

### PlayMode (Host in einem Prozess)

| Test | Requirement | Inhalt |
|---|---|---|
| `Host_ReachesLobby_AndCannotStartAlone` | RND-01, LOB-01 | Bootstrap → MainMenu → Host → Lobby-Szene, eigener Lobby-Snapshot, Start mit 1 Spieler abgelehnt |
| `HostCommand_FromOtherConnection_IsRejected` | NET-03 | Gefälschter Host-Befehl von fremder Verbindung: abgelehnt, Zustand unverändert |
| `Interact_OutsideOfRound_IsRejected` | NET-03, QA-30 | Interaktion ohne laufende Runde und mit erfundener RoundId: `StaleRound` |
| `ThreeHostSessions_StartWithFreshState` | QA-31 (teilweise) | Drei Host-Sitzungen nacheinander ohne Neustart, kein übertragener Zustand |

## Mehrprozess-Abnahmetest (Phase 0)

Ausführung: `Tools/run_multiprocess_test.sh <out> <port> 4 30 240`. 1 Host + 3 Clients als getrennte Prozesse, alle im Bot-Modus (`AutoPilot`). Jeder Prozess schreibt, was er als normaler Client tatsächlich beobachtet. 4 Runden = 3 Rematches, 30 s pro Runde, 8 Platzhalter-NPCs.

**Lauf `final` vom 2026-12-04, 16:43–16:47: bestanden.**

| Abnahmekriterium | Beobachtung | Ergebnis |
|---|---|---|
| 4 Clients inkl. Host verbinden | Alle 4 Lobbys zeigen 4 Mitglieder, alle sehen Runden 1–4 | bestanden |
| Gültige Rollen | Jede Runde 1 Wärter + 3 Häftlinge, Wärter wechselte zufällig (R1 Host, R2 Ana, R3 Host, R4 Cem) | bestanden |
| Bewegung | Eigene Figur je Runde 31–70 m bewegt (Position kommt vom Host zurück). Andere Figuren je Client und Runde 257–343 m sichtbar bewegt | bestanden |
| Testobjekt gemeinsam sehen | Am Rundenende zeigen alle 4 Prozesse identische Zustände, z. B. R1 `GuardConsole:on:1, TestLamp:off:4` | bestanden |
| Verbotene Client-Aktion abgelehnt | Häftlinge an der Wärterkonsole: `RoleNotPermitted` (jede Runde). Host-Befehl von Clients: 12/12 abgelehnt. Alte RoundId: `StaleRound`. Erfundene Ziel-ID: `UnknownTarget`. Unbekannte Aktion: `UnknownAction` | bestanden |
| Duplikate nicht doppelt ausgeführt | 16 Duplikate gesendet, 16 aus dem Cache beantwortet. Ausgeführte Interaktionen (17) = Summe der Nutzungszähler aller Runden (5+4+4+4) | bestanden |
| Wärterclient ohne Häftlingszuordnung | In jeder Runde, in der ein Prozess Wärter war: 0 Teameinträge, 0 bekannte Spieler-Häftlinge | bestanden |
| Keine technischen Artefakte | Jede Runde bei jedem Client: 12 Figuren, 0 nicht server-owned, 1 Prefab-Hash, 1 Komponenten-Layout, 0 Player-Objects | bestanden |
| Häftlinge erkennen Mitspieler (INM-02) | Jeder Häftling: genau 2 Teameinträge, beide sind Häftlingsfiguren | bestanden |
| Drei Rematches ohne alten Zustand | Neue RoundId (1–4), neue ActorIds pro Runde (bei allen Clients gleich), Testobjekte zu Rundenbeginn immer `off:0` | bestanden |
| Reichweite / Cooldown | `OutOfRange` (früherer Lauf, Wärter-Bot außer Reichweite), `OnCooldown` (zwei Bots am selben Objekt innerhalb 0,5 s) | bestanden |

### Disconnect-Szenarien (NET-04)

| Szenario | Beobachtung | Ergebnis |
|---|---|---|
| Ein Spieler-Häftling bricht hart ab (`kill -9`) während der Runde | Nach ca. 30 s (Transport-Timeout) erkannt. Runde läuft weiter, alle Clients sehen weiterhin 12 Figuren (Figur bleibt), Teamlisten der übrigen Häftlinge aktualisiert, Lobby-Liste aktualisiert | bestanden |
| Alle Spieler-Häftlinge brechen ab | Nach 31 s: Runde abgebrochen, Meldung „Alle Spieler-Häftlinge haben das Spiel verlassen. Runde abgebrochen.“, alle Figuren entfernt, Host in der Lobby | bestanden |
| Host bricht hart ab | Nach ca. 32 s kehren alle 3 Clients ins Hauptmenü zurück, keine Figuren mehr | bestanden. Die angezeigte Meldung war NGOs technischer Text. Danach auf einen klaren Satz umgestellt, **dieser Text ist im Build noch nicht erneut getestet** |
| Beitritt während laufender Runde | Im Debug-Lauf kam ein vierter Client während des Ladens nicht in die Runde. Ob er sauber mit Grund abgelehnt wurde und danach per Retry beitreten kann, wurde nicht eindeutig beobachtet | **nicht verifiziert** |
| Client stirbt während des Ladens | Debug-Lauf mit Editor-Host: ein bereits beendeter Client war noch als verbunden gelistet. Host brach das Laden ab („Ein Spieler hat die Verbindung während des Ladens verloren.“) und kehrte in die Lobby zurück | bestanden |
| Letzter Wärter trennt die Verbindung | Nicht End-to-End getestet: Im Testaufbau war der Wärter mehrfach der Host. Logik vorhanden (`ServerMatch.OnClientDisconnected`), Zählfunktion per EditMode getestet | **ungetestet (E2E)** |

## Nicht getestet / offen

- Windows-Build (Modul fehlt).
- Echte Netzwerkbedingungen (Latenz, Paketverlust, zwei Rechner). Nur Loopback.
- Manuelles Spielen mit Maus und Tastatur. Steuerung, Kamera und HUD wurden nur kompiliert und von Bots indirekt genutzt, nicht von einem Menschen gespielt.
- Disconnect-Erkennung dauert bei hartem Abbruch ca. 30 s (Standard-Timeout von Unity Transport). Ob das kürzer sein soll, ist zu entscheiden.
- Kurze Lobbys (2–3 Spieler) nur in Development-Builds, nicht im Release-Pfad getestet.

## GDD-QA-IDs: Abdeckung in Phase 0

| QA-ID | Status |
|---|---|
| QA-01 | Quote per EditMode für 4, 5, 6, 8, 9, 10, 12 Spieler. Mehrprozess nur mit 4 |
| QA-02 | Teilweise: Zufall und Präferenz. Übrige drei Modi folgen in Phase 3 |
| QA-06 | Teilweise: Ownership, Prefab, Komponenten, Player-Objects, Teamdaten geprüft. Paket-Mitschnitt und Voice-Metadaten nicht (Voice existiert noch nicht) |
| QA-07 | Teilweise: Teamdaten geprüft. Nametag-Darstellung nicht visuell geprüft |
| QA-30 | Bestanden (EditMode, PlayMode, Mehrprozess) |
| QA-31 | Teilweise: RoundId, Figuren, Testobjekte, Bindings, Teams. Items/Strafen/Akten/NPC-Routinen/Voice existieren noch nicht |
| QA-33 | Teilweise: alle Figuren nutzen dieselbe `BalanceSettings`-Instanz (Code). Keine Messung pro Rolle |
| übrige | Gehören zu späteren Phasen |

---

# Phase 1 (MVP A)

Stand: 2026-12-04. Gleiche Testumgebung wie Phase 0 (macOS, ein Rechner, Loopback). **Nicht getestet:** Windows-Build, echtes Netzwerk, menschliches Spielen.

## Automatisierte Tests

| Suite | Anzahl | Ergebnis |
|---|---:|---|
| EditMode gesamt (Phase 0 + 1) | 64 | 64 bestanden |
| PlayMode gesamt (Phase 0 + 1) | 8 | 8 bestanden |

### Neue EditMode-Tests (`Phase1RuleTests.cs`, 27 Tests)

| Klasse | Requirement / QA | Inhalt |
|---|---|---|
| `ScheduleAndAccessTests` | RND-02, RND-03, QA-11 | Phasengewichte und Skalierung, pausierbare Uhr, Zugangsmatrix-Stichproben, Kulanz + Verweildauer, Fluchtbereich = Fluchtversuch, befreite Figuren ausgenommen, Appell mit Verweildauer, eine Prüfung pro Appell |
| `ItemLedgerTests` | ITM-01, QA-17, QA-18 | Gleichzeitiges Aufheben → genau ein Besitzer, 5 Slots, Ablegen/Weitergabe, Beschlagnahme, Einsetzen, 2000 Zufallsoperationen: jedes Item hat genau einen Ort |
| `DisciplineTests` | EVD-01, PEN-01, QA-08, QA-09, QA-10, QA-13 | Kein Lebensabzug ohne entdeckten Beweis, ein Beweis für zwei Wärter, genau eine Sanktion, Nicht-Wärter/inaktives Ziel/Reichweite abgelehnt, Appell 1. Mal Verwarnung, Konterbande eine Episode, letztes Leben → ExecutionPending, Haft ohne freie Handschellen abgelehnt ohne Änderung |
| `CustodyTests` | PEN-02, QA-12 | Fesseln → Haft → Freilassung, Handschellen zurück, ein Transport je Wärter, Befreiung, Timeout, Haft endet spätestens mit der Runde |
| `EscapeRouteTests` | ESC-01..05, QA-19, QA-20 | Lüftung: Einsetzen öffnet, keine Nutzungsgrenze, temporäre Sperre. Koop: Gleichzeitigkeitsfenster, Öffnungsdauer, Zurücksetzen, erneute Kooperation. Exit lehnt Wärter, Gefesselte, Terminale ab |
| `NpcResultAndLifecycleTests` | NPC-02, WIN-01, RND-01, PEN-03 | Obergrenze problematischer NPCs, Sequenz-Übergänge, vorzeitiges Ende erst ohne aktive Spieler-Häftlinge, NPC-Fluchten zählen nicht, alle getrennt → abgebrochen, Solo-Entwicklungslobby nur mit Flag |

### Neue PlayMode-Tests (`Phase1RoundTests.cs`, Solo-Host gegen NPCs, nur Development)

| Test | Requirement / QA | Inhalt |
|---|---|---|
| `SoloInmate_EscapesThroughVent_..._ThenRematchResets` | ESC-01, ESC-05, ITM-01, WIN-01, QA-31 | Exit bei geschlossener Route wirkungslos, Klappe ohne Marke `MissingItem`, Marke aufheben (privates Inventar kommt an), 5 s einsetzen → Route `Ready`, Gitter offen, Marke installiert statt dupliziert, Exit → `Escaped`, vorzeitiges Ende `Draw`, private Ergebnisliste. Rematch: neue RoundId, Route `Available`, beide Marken zurück, 5 Leben, keine Beweise, Gitter zu |
| `Guard_NeedsEvidence_ObservedNpcViolation_Detention_ThenExecution` | EVD-01, PEN-01, PEN-02, PEN-03, QA-08, QA-10, QA-14, NPC-01 | Gefälschte Sanktion ohne Kontrolle wirkungslos, NPC im Sicherheitsbüro beobachtet → Beweis, Kontrollansicht zeigt ihn, unbekannte Beweis-ID abgelehnt, Sanktion −1 + gefesselt, zweite Sanktion desselben Verstoßes abgelehnt, Haft in der Haftzone, Handschellen zurück, Freilassung, letztes Leben → Sequenz, Anfragen währenddessen `NotInMatch`, Uhr pausiert, danach `Eliminated` und Figur entfernt |
| `Guard_SearchFindsContraband_SanctionConfiscates_AndBlocksVent` | EVD-01, ITM-01, ESC-04 | Mitführen allein ist kein Beweis, Durchsuchung (3 s) findet die Marke und erzeugt genau einen Beweis (auch bei zweiter Durchsuchung), Sanktion −1 und Beschlagnahme ohne Transport, Wärter sperrt die Wartungsklappe, sichtbarer Zustand folgt |
| `RollCallCheck_ListsAbsentees_ForGuardsOnly_OncePerRollCall` | EVD-01, GRD-01 | Zu früh `NotNow`, nach 40 % angenommen, Liste der Fehlenden kommt beim Wärter an (15 fehlend, weil die Uhr per Testhilfe gesprungen ist), Appell-Beweise erzeugt, zweite Prüfung `AlreadyDone` |

## Mehrprozess-Tests (Phase 1)

Aufbau: `Tools/run_multiprocess_test.sh`, 1 Host (Wärter-Bot) + 3 Clients (Häftlings-Bots), Rollenmodus „Nach Wunsch“, 240 s Rundenlänge (Development-Override), 15 NPCs (GDD-Tabelle). Bots laufen über die normale Client-Eingabe und die NavMesh-Pfade.

**Lauf `final1` (finaler Build, 2 Runden): bestanden**

| Kriterium | Beobachtung |
|---|---|
| Vollständige Runde Lobby → Ergebnis → Rematch | 2 Runden, Rematch dazwischen, alle zurück in der Lobby |
| Häftling kann erfolgreich fliehen | Je Runde holten die Häftlings-Bots eine Marke, setzten sie ein und krochen durch den Tunnel. 3/3 entkommen → Häftlingssieg (WIN-01) |
| Mehrere Häftlinge nutzen denselben Weg (QA-19) | 3 Fluchten über dieselbe Lüftung pro Runde |
| Ergebnis erst am Ende (ESC-07) | Entkommene erhielten nur eine private Meldung. Die Ergebnisliste mit Namen, Nummer und Ausgang kam bei allen 4 Clients erst in der Ergebnisphase |
| Zuschauer (SPC-01) | Entkommene bekamen die Liste der aktiven Spieler (2 Einträge, solange noch zwei aktiv waren) |
| Informationsschutz (NET-02) | Jede Runde bei jedem Client: 19 Figuren (4 Menschen + 15 NPCs), 0 nicht server-owned, 1 Prefab-Hash, 1 Komponenten-Layout, 0 Player-Objects. Wärter: 0 Teameinträge. Häftlinge: genau 2, beide Häftlingsfiguren. Häftlings-Clients erhielten 0 Kontrollansichten |
| Reset | Neue ActorIds pro Runde (bei allen Clients gleich), Weltgegenstände neu gespawnt |
| Bewegung | Andere Figuren je Client und Runde 1100–1370 m sichtbar bewegt (NPC-Routinen + Spieler) |

**Lauf `final2` (finaler Build, Ausscheiden): bestanden**

Host als Wärter-Bot („hunt“, Startleben 1 nur für diesen Test), Ana betritt das Sicherheitsbüro („trespass“), Ben und Cem fliehen.

| Kriterium | Beobachtung |
|---|---|
| Häftling scheidet nach entdecktem Verstoß aus | Der Wärter kontrollierte Ana mehrmals. Erst nach Ablauf der Kulanzzeit gab es den Beobachtungsbeweis „Unerlaubter Aufenthalt“, dann folgte die Sanktion. Ana: `Eliminated` |
| Gemeinsame Sequenz (PEN-03) | Alle 4 Clients sahen die Hinrichtungssequenz für dieselbe Nummer |
| Anfragen während der Sequenz abgelehnt (QA-14) | Im Vorlauf `p1exec` wurde eine Einsetz-Anfrage während der Sequenz abgelehnt und danach erfolgreich wiederholt |
| Ergebnis | Ana ausgeschieden, Ben und Cem entkommen → Häftlingssieg |

**Beobachtete Einschränkung:** Die Appellprüfung des Wärter-Bots wurde in den 240-s-Testrunden abgebrochen. Der Morgenappell dauert dort nur etwa 19 s, und der Bot erreichte die Tafel erst kurz vor Phasenende (Kanal 5 s). Die Appellprüfung selbst ist per PlayMode-Test belegt. Bei der Standard-Rundenlänge (25 min) dauert der Morgenappell 2 Minuten.

## Abnahmekriterien Phase 1 (GDD 20)

| Kriterium | Status |
|---|---|
| Vollständige Runde vom Lobby-Start bis Ergebnis und Rematch | bestanden (Mehrprozess `final1`) |
| Häftling kann erfolgreich fliehen | bestanden (Mehrprozess, PlayMode) |
| Häftling kann nach entdeckten Verstößen ausscheiden | bestanden (Mehrprozess `final2` mit 1 Startleben, PlayMode mit NPC). Der Weg über 5 Leben ist nur per Domain-/PlayMode-Logik geprüft |
| NPC kann Regeln brechen, ohne echte Spieler zu verraten | Logik bestanden: NPCs erzeugen dieselben Verstöße, Beweise, Sanktionen und Hinrichtungen (PlayMode). NPC-Fehlverhalten über Persönlichkeiten aktiv. Ob es sich im Spiel glaubwürdig anfühlt, ist **nur durch menschliches Spielen zu bewerten** |
| Wärter kann ohne Beweis nicht Leben abziehen | bestanden (EditMode, PlayMode, Mehrprozess: gefälschte Sanktion wirkungslos) |
| Mindestens ein tatsächlich spielbares 4-Personen-Match mit Feedback zur Wärterrolle | **offen**. Kann ich nicht durchführen. Nötig ist ein Playtest mit 4 Menschen |
| Core Loop muss Spaß machen | **offen**, nur durch Playtest zu beurteilen |

## Nicht getestet / offen (Phase 1)

- Menschliches Spielen mit Maus/Tastatur (HUD, Kontrollansicht und Tagesplan nur per Screenshot geprüft, Zuschauerkamera nicht visuell geprüft).
- Koop-Route (ESC_COOP) im Mehrprozess-Test. Die Logik ist per EditMode getestet, die Weltintegration (Schalter, Tor, Exit) aber nicht automatisiert.
- Befreiung gefesselter Häftlinge in der Welt (nur Domain-Test).
- NPC-Verhalten über eine volle 25-Minuten-Runde, Performance mit 15 NPCs nur grob beobachtet (flüssig auf M1 Max), nicht profiliert.

---

# Phase 2 (Vertical Slice, MVP B)

Stand: 2026-12-04. macOS (M1 Max), ein Rechner, Loopback, Development-Build. **Nicht getestet:** Windows-Build, echtes Internet, echte Steam-Verbindung, Mikrofon, menschliches Spielen.

## Automatisierte Tests

| Suite | Anzahl | Ergebnis |
|---|---:|---|
| EditMode gesamt (Phase 0–2) | 77 | 77 bestanden |
| PlayMode gesamt (Phase 0–2) | 13 | 13 bestanden |

### Neue EditMode-Tests (`Phase2RuleTests.cs`, 13 Tests)

| Klasse | Requirement | Inhalt |
|---|---|---|
| `RoutePlanningTests` | GEN-01, ESC-06 | Routenzahl skaliert mit Lobbygröße, immer ein Solo-Weg, deterministisch pro Seed, Variation über Seeds, nicht gewählte Routen unbenutzbar, Haupttor nur im Fenster offen, Wärter schließt nur das aktuelle Fenster |
| `SecurityRuleTests` | GRD-03, CMB-01, EVT-01, COM-01 | Alarm ohne Stapeln mit Cooldown, Schläge stapeln zum Knockout, Schlagstock nur für Wärter, Schutzzeit gegen Dauer-Knockout, Ereignisbudget ohne Überlappung und nicht am Ende, Voice-Kanäle nach Rolle getrennt |
| `RecordTests` | INV-01 | Keine versteckten Kennzeichen in Client-Daten, deterministisch, Hinweis nur bei Menschen und nur mit beiden Quellen, manche Runden ohne Hinweis, Halbtreffer und Fehler bei NPCs |
| `InventoryExchangeTests` | ITM-01 | Geben und Stehlen behalten genau einen Besitzer, Verstecktes ist für Durchsuchung unsichtbar und für jeden entnehmbar |

### Neue PlayMode-Tests (`Phase2RoundTests.cs`, Solo-Host auf der Synty-Karte, nur Development)

| Test | Requirement | Inhalt |
|---|---|---|
| `Guard_Records_CameraEvidence_AndAlarm` | INV-01, GRD-02, EVD-01, GRD-03 | Akten kommen vollständig beim Wärter an, ohne Menschen-Kennzeichen. Kameramonitor öffnet, Umschalten auf Kamera 3. NPC im verbotenen Speisesaal wird nur von der Kamera gesehen → `EvidenceKind.Camera`. Monitor schließen beendet die Beobachtung. Alarm einmal, zweiter Versuch `OnCooldown`, Alarm endet nach 30 s, Cooldown danach |
| `Guard_BatonKnocksOut_RecoveryGivesImmunity` | CMB-01 | Angriff nach hinten wirkungslos, Schlagstock → Knockout (auch sichtbar beim Client), Erholung, danach Schutz gegen erneuten Knockout |
| `Inmate_Stash_Give_Steal_KeepOneOwner` | ITM-01, EVD-01 | Verstecken und Herausnehmen, Geben an NPC, Stehlen von vorn `NotNow`, von hinten nach 2 s erfolgreich, genau ein Besitzer, unbeobachteter Diebstahl erzeugt keinen Beweis |
| `Inmate_GateOpensOnlyInWindow_MaintRouteEscape` | ESC (Gate, Maint), WIN-01 | Zwei Torfenster, Ausgang bei geschlossenem Tor wirkungslos, Tor öffnet im Fenster und schließt danach. Wartungsstation ohne Marke `MissingItem`, mit roter Marke 5 s → Tür offen, Ausgang → `Escaped`, `Draw` |
| `RouteSubset_UnavailableRoutesStayShut` | GEN-01, ESC-06 | Nicht gewählte Routen `Unavailable`, keine Marken für sie in der Welt, Snapshot-Maske und Aushänge zeigen nur die aktiven Routen |

Die vier Phase-1-PlayMode-Tests wurden auf die neue Karte umgestellt (Koordinaten, feste Routen, keine Ereignisse) und bestehen.

## Mehrprozess-Tests (Phase 2)

Aufbau wie Phase 1, Bots mit `-ppVoiceTest` (synthetischer 440-Hz-Ton, 1 s von 4 s). Routen per `-ppRoutes` festgelegt, damit jede neue Route einmal läuft.

| Lauf | Aufbau | Ergebnis |
|---|---|---|
| `mp_p2a` | 4 Prozesse, Routen Wartungstor + Haupttor, ohne Ereignisse | 3/3 Häftlinge über das Wartungstor entkommen → Häftlingssieg. Host leitete 25.296 Voice-Rahmen weiter, 0 verworfen |
| `mp_p2b` | 4 Prozesse, Lüftung + Haupttor, Ben „trespass“, mit Ereignissen | 2 entkommen durch den Lüftungstunnel (geduckt), Ben blieb im Sicherheitsbüro. Wärter-Bot öffnete die Sicherheitstür, 7 Kontrollen. Logik-Layout 1, Optik pro Aussehen 1. Häftlinge hörten im Spiel nur Häftlinge, der Wärter niemanden. Fund: NullReferenceException beim Herunterfahren → behoben |
| `mp_p2c` | 4 Prozesse, 2 Runden mit Rematch, Clients mit 120 ms Latenz, 30 ms Jitter, 3 % Verlust | Beide Runden vollständig, Häftlingssieg je Runde. Fund: 1 Wärter-Rahmen aus der Lobby kam nach Rundenstart bei einem Häftling an → Kanal und Runde im Rahmen, Client verwirft Abweichungen |
| `mp_p2d` | **8 Prozesse** (2 Wärter, 6 Häftlinge), Clients mit 100 ms Latenz, 20 ms Jitter, 2 % Verlust | Gemessene RTT 187–226 ms (Simulator wirkt). 38 Figuren bei allen Clients, 0 nicht server-owned, 1 Prefab-Hash, Logik-Layout 1, Optik pro Aussehen 1. Wärter: 1 Teameintrag (der andere Wärter), Häftlinge: 5, alle Häftlingsfiguren. Voice im Spiel: Wärter hörten nur den anderen Wärter, Häftlinge nur Häftlinge, 68.794 Rahmen weitergeleitet, 0 verworfen, 0–11 verspätete Rahmen pro Client an Phasengrenzen verworfen. Keine Exceptions |
| `mp_p2e` | 4 Prozesse, **finaler Build**, 2 Runden, Routen-Teilmenge per Seed, Ereignisse aktiv, Clients mit 60 ms Latenz, 10 ms Jitter, 1 % Verlust | RTT 113–114 ms. Beide Runden vollständig mit Rematch, je 3/3 Häftlinge entkommen. Logik-Layout 1, Optik pro Aussehen 1, 0 nicht server-owned, Wärter 0 Teameinträge. Voice-Trennung wie oben, 45.943 Rahmen weitergeleitet. Keine Exceptions |

## Visuelle Prüfung (Screenshots im Editor, `Screenshots/`, nicht versioniert)

Zellengang, Kantine, Hof, Sicherheitsbüro, Aktenansicht, Kameramonitor (Kantine, Hof), Alarmanzeige, Aushang, Hinrichtungssequenz. Gefunden und behoben: Panels überlappten HUD und Host-Leiste, Aushang bot fälschlich [E] an, Synty-Papiere ragten flach aus der Wand (jetzt Korktafel), Monitor ohne Post-Processing überbelichtet, Figur stand vor dem Stuhl.

## Abnahmekriterien Phase 2 (GDD 20)

| Kriterium | Status |
|---|---|
| Kleine ausgearbeitete Map für 4–8 Spieler mit 15–30 NPCs | umgesetzt (Synty-Karte, 15 NPCs bei 4, 30 bei 8 Spielern laut GDD-Tabelle), 8-Prozess-Lauf bestanden |
| 3–5 Ausbruchswege, zufällige Teilmenge, Hinweise, Blockierung | 4 Wege, Teilmenge 2–4 per Seed, Aushänge und Durchsagen, alle Blockierungen per Test |
| Inventar mit Tausch, Diebstahl, Verstecken, Beschlagnahme | umgesetzt und getestet |
| Aktencomputer, Kameras, Alarm, Kampf, Ereignisse | umgesetzt und getestet. Ereignisse nur per EditMode und im Lauf `mp_p2b` ohne Fehler, nicht einzeln in der Welt geprüft |
| Rollenbasierter Voice-Chat mit Zuschauertrennung | Weiterleitung mit synthetischem Ton belegt (4 und 8 Prozesse). **Mikrofon nicht getestet** |
| Steam-nahe Lobby | Code vorhanden, Initialisierung schlägt ohne Steam-Client kontrolliert fehl. **Echte Steam-Lobby und Verbindung nicht getestet** |
| Tests unter realistischen Netzwerkbedingungen | bestanden (bis 120 ms, 30 ms Jitter, 3 % Verlust; 8 Prozesse mit 100 ms) |
| Gespieltes Match mit 4 und mit 8 Menschen | **offen**, kann ich nicht durchführen |

## Nicht getestet / offen (Phase 2)

- Menschliches Spielen, Gefühl von Kampf, Diebstahl, Kameras und Voice.
- Echte Steam-Verbindung (Lobby, Einladung, Transport) mit zwei Konten.
- Koop-Route weiterhin nicht im Mehrprozess-Test (der Bot kann keine zwei Schalter koordinieren).
- Ereignisse „verstopfte Toilette“, „Stromausfall“, „Kamera defekt“ nicht einzeln in der Welt ausgelöst und angesehen.
- Ein Wärter-Bot, der Routen verteidigt, fehlt. Die Fluchtzeiten der Bots (20–50 s) sagen nichts über die Balance.
