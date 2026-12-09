# Phase 1 – Implementierungsplan (Minimaler Core-Gameplay-Prototyp, MVP A)

Bezug: GDD Abschnitt 20 (Phase 1) und die dort genannten Requirements. Baut auf Phase 0 auf (`PHASE0_PLAN.md`). Entscheidungen in `DECISIONS.md` ab D-020.

## Umfang laut GDD und Umsetzung

| GDD Phase 1 | Umsetzung | Requirements |
|---|---|---|
| Graybox mit Zellen, Hof/Appell, Kantine, Sicherheitsbereich, kurzer Haft, Platzhalter-Sequenzraum | Neue Graybox: 9 Zellen, Zellenblock, Hauptkorridor, Kantine, Werkstatt, Duschen, Hof mit Appellfläche, Sicherheitsbüro (Wärtertür), Haftzelle, Hinrichtungsraum, Lüftungstunnel, Hoftor. Zonen als Trigger-Volumen | MAP-01, MAP-02 |
| 4 Spieler, 10–15 NPCs, NPC-Routine, wenige Persönlichkeiten | NPC-Zahl aus der GDD-Tabelle (15 bei 4 Spielern). NpcDirector mit Tagesroutine, Laufzeit-NavMesh, reservierbaren Aufgabenpunkten. Persönlichkeiten: regelkonform, faul, rebellisch, kleptoman, ausbruchswillig, mit Obergrenze für problematische NPCs | NPC-01..03 |
| Rundenzeit, Tagesphasen | 7 Tagesphasen mit Gewichten nach GDD 3.2, proportional zur Rundenlänge. Aktive Uhr pausiert während der Hinrichtungssequenz | RND-01, RND-02 |
| Kurze Aufgaben | Bett machen, Essen abholen, Arbeit (Küche/Werkstatt/Reinigung), Appell-Position. Wärter: Appell prüfen, Anlage prüfen. Zeitbasierte Interaktion, abbrechbar, keine Belohnung | TSK-01 |
| Zonenregeln | Zugangstabelle je Phase und Zone, Arbeitszuweisung, eigene Zelle nachts, Kulanzzeit nach Phasenwechsel, Verstoß-Episoden nur intern | RND-03 |
| Einfache Suche, Beweise, Strafleben | Beobachtung (Distanz, Sichtfeld, Sichtlinie), Durchsuchung (3 s), Appellprüfung. Kontrollansicht nur mit entdeckten Beweisen. Atomare Sanktion, je Verstoß einmal, 5 Strafleben | EVD-01, PEN-01 |
| Einfache Festnahme | Handschellen (2 je Wärter), Transport an der Leine in die Haftzelle, Timeout, Befreiung durch andere Häftlinge | PEN-02 |
| Finales Ausscheiden | 0 Leben → ExecutionPending → gemeinsame Platzhalter-Sequenz (6 s, Uhr pausiert, alle Aktionen abgelehnt) → Eliminated → Zuschauer | PEN-03 |
| 2 abstrakte Ausbruchswege | ESC_VENT (Solo): blaue Wartungsmarke finden, an der Wartungsklappe einsetzen, Tunnel geduckt durchqueren. ESC_COOP (Koop): zwei Schalter in Kantine und Werkstatt fast gleichzeitig bedienen, Hoftor 20 s offen. Markenpositionen pro Seed variiert. Keine Nutzungsobergrenze. Wärter können beide temporär sperren | ESC-01..05, GEN-01 (Teil) |
| Minimales Inventar | 5 Slots, aufheben, ablegen (Weitergabe durch Ablegen), Beschlagnahme. Server-autoritatives Besitzregister. Kein Crafting | ITM-01 |
| Exit-Validierung | Exit-Trigger prüft Rolle, Status, Fesselung und Routenstatus atomar auf dem Host | ESC-01, ESC-05 |
| 0/1/2+-Ergebnis | vorhanden, jetzt mit echten Ausbrüchen, vorzeitiges Ende ohne aktive Spieler-Häftlinge | WIN-01 |
| Passiver Zuschauermodus | Entkommene und Ausgeschiedene folgen aktiven Spielern, keine Interaktion | SPC-01 |
| Einfaches HUD | Phase, Restzeit, Pflichtaufgabe, Strafleben, Inventar, Interaktionshinweis, Kontrollansicht, Tagesplan (Tab), Ergebnisanzeige | UI-01 |

Nicht in Phase 1 (laut Roadmap später): Kampf/Ragdoll, Alarm, Akten/Sicherheitscomputer, Kameras, Diebstahl und direkter Tausch, Verstecken, Voice, Steam, Ereignisse, weitere Routen, Rollenmodi 3–5. Ausgeschlossene Systeme werden nicht gebaut.

## Architektur-Erweiterung

Domain (rein, getestet): `DaySchedule`, `MatchClock`, `AccessPolicy`/`ZoneRuleTable`, `PresenceTracker`, `ItemCatalog`/`ItemLedger`, `ViolationCatalog`/`IncidentLog` (Verstöße, Beweise, Sanktion), `CustodyRules`, `EscapeRoute` (Vent/Koop-Zustandsmaschine), `NpcPersonality`, `RoundResult`.

Runtime (Host): `ServerMatch` orchestriert pro Runde einen `RoundContext` mit Subsystemen für Zeitplan, Zonen, Aufgaben/Kanäle, Items, Beweise/Sanktionen, Gewahrsam, Routen, NPCs, Hinrichtung, Ergebnis. Clients erhalten nur gefilterte Daten: öffentlich (Phase, Uhr, Weltobjekte), privat (eigene Leben, Inventar, Aufgabe, Kontrollansicht nur an Wärter, Zuschauerliste nur an Zuschauer).

## Tests

- EditMode für jede neue Domain-Regel (u. a. QA-08, QA-10, QA-11, QA-13, QA-17, QA-19, QA-20, QA-25 Domain-Teil).
- PlayMode mit Entwicklungs-Solo-Lobby (Host allein, nur Development): Solo-Flucht über den Lüftungsweg, NPC-Verstoß bis zur Hinrichtung, Sanktion ohne Beweis abgelehnt, Appellprüfung, Anfragen während der Sequenz abgelehnt.
- Mehrprozess (4 Prozesse): vollständige Runde mit Flucht über das Netzwerk, Datenschutz-Checks aus Phase 0, Rematch.
- Menschlicher 4-Spieler-Playtest mit Feedback zur Wärterrolle: **kann ich nicht durchführen**, wird als offener Abnahmepunkt geführt.

## Stand (2026-12-04)

| Schritt | Stand |
|---|---|
| Domain-Regeln + EditMode-Tests | erledigt, 64/64 gesamt |
| Host-Logik (Zeitplan, Zonen, Aufgaben, Items, Routen, Beweise, Gewahrsam, Hinrichtung, NPCs) | erledigt |
| Netzwerk-Nachrichten und Client-Darstellung | erledigt (Platzhalter-UI) |
| Graybox und Builder | erledigt |
| PlayMode-Tests | erledigt, 8/8 gesamt |
| Mehrprozess-Tests (Flucht, Ausscheiden, Rematch) | bestanden (siehe TEST_MATRIX) |
| Menschlicher 4-Spieler-Playtest mit Feedback zur Wärterrolle | **offen** |

## Selbst ausprobieren

- Development-Build erstellen, Editor: `Bootstrap` → Play → Hosten, drei Build-Instanzen → Beitreten. In Development-Builds reichen 2 Spieler.
- Rundenlänge für Tests: `LobbyConfig.devRoundDurationOverrideSeconds` (z. B. 300).
- Steuerung: WASD, Maus, Shift, Strg (ducken, nötig im Lüftungstunnel), Leertaste, E (interagieren, Kontrolle als Wärter), G (ablegen), 1–5 (Slot), Tab (Tagesplan und Zugangsregeln), Esc (Maus). Zuschauer: linke Maustaste oder Leertaste wechselt den Spieler.
- Fluchtwege: blaue Wartungsmarke suchen und an der Wartungsklappe im Duschraum einsetzen, dann geduckt durch den Tunnel. Oder Schalter A (Werkstatt) und B (Kantine) zu zweit fast gleichzeitig betätigen, dann durch das Hoftor.
- Automatisch: `Tools/run_multiprocess_test.sh /tmp/pp 7777 2 240 600`. Ausscheiden-Szenario: `EXTRA_HOST="-ppBotPlan hunt -ppStartLives 1" EXTRA_ANA="-ppBotPlan trespass" Tools/run_multiprocess_test.sh /tmp/pp2 7778 1 240 400`.
