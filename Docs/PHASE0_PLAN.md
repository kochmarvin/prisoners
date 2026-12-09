# Phase 0 – Implementierungsplan (Technisches Fundament)

Bezug: `Docs/GAME_DESIGN.md` Abschnitt 20 (Phase 0), 17, 18, 19, 21. Entscheidungen mit Begründung in `Docs/DECISIONS.md`, Tests in `Docs/TEST_MATRIX.md`, Änderungsprotokoll in `Docs/CHANGELOG.md`.

## Ausgangslage (geprüft am 2026-12-04)

| Punkt | Befund |
|---|---|
| Projekt | `/Users/marvin/prisoners`, frisches URP-Template, nur `SampleScene` und Tutorial-Readme |
| Unity | 6000.4.0f1 |
| Render Pipeline | URP 17.4.0 (PC- und Mobile-Assets vorhanden) |
| Input | Nur neues Input System aktiv (`activeInputHandler: 1`), Input System 1.19.0 |
| Netzwerk | kein Netzwerkpaket installiert |
| Versionskontrolle | keine |
| Build-Module | macOS (Editor-Host), iOS, WebGL. **Windows Build Support fehlt** |
| Sonstiges | AI Navigation 2.0.11, Test Framework 1.6.0, Multiplayer Center 1.0.1 |

## Umfang Phase 0 (und nur Phase 0)

Implementiert werden:

1. Projektbasis: Git, Ordnerstruktur nach GDD 17.3 (angepasst), Assembly-Definitionen, Konfigurations-Assets.
2. Netzwerk: Listen-Server (Host) und Join über lokales Netzwerk, Connection Approval, Lobby mit Ready und Rollenpräferenz, minimaler Rollenmodus (Zufall nach Quote, Präferenz).
3. Match-Lifecycle: `Lobby → Loading → Playing → Results → Lobby` mit `RoundId`, Abbruch, Rematch, saubere Szenenübergänge.
4. Actor-Registry: getrennte `ConnectionId → PlayerId → ActorId → IsHuman`-Zuordnung nur auf dem Host, öffentliche Actor-Proxies ohne Controller-Information.
5. Autoritative Bewegung (Client sendet Eingaben, Host simuliert) mit gemeinsamem First-Person-Controller und identischen Werten für alle Rollen.
6. Autoritatives Interaktionssystem mit Validierung (Runde, Idempotenz, Phase, Rolle, Reichweite, Sichtlinie, Cooldown) und zwei Testobjekten.
7. Graybox-Testszene (kein vollständiges Gefängnis).
8. Platzhalter-NPC-Häftlinge (gleiches Prefab, gleiche Bewegungspipeline), nur damit die Identitätsprüfung aussagekräftig ist. Kein NPC-Verhalten über zufälliges Umherlaufen hinaus.
9. EditMode-Tests (Domain), PlayMode-Test (Host-Lifecycle, Rematches), Mehrprozess-Smoke-Test mit echten getrennten Prozessen.

Ausdrücklich **nicht** in Phase 0: Tagesplan, Aufgaben, Zonen, Items/Inventar, Ausbrüche, Verstöße/Beweise/Strafen, Akten, Alarm, Kampf, NPC-KI, Voice, Steam, Zuschauermodus, finale UI. Ausgeschlossene Systeme (Crafting, Währung, Progression, NPC-Dialoge usw.) werden in keiner Phase gebaut.

## Architektur

### Assemblies

| Assembly | Inhalt | Abhängigkeiten |
|---|---|---|
| `ProjectPrison.Domain` | Reine C#-Regeln: Match-Lifecycle, Rollen/Quoten, Registry, Sichtbarkeitsfilter, Request-Guard, Interaktionsregeln, Ergebnis | keine (auch keine UnityEngine-Referenz) |
| `ProjectPrison.Runtime` | Netzwerk-Session, Lobby-/Match-Autorität, Actor-Netzwerkproxy, Bewegung, Interaktion, Präsentation (Platzhalter-UI) | Domain, Netcode for GameObjects, Unity Transport, Collections, Input System |
| `ProjectPrison.Editor` | Reproduzierbarer Builder für Configs, Prefabs, Szenen, Build-Einstellungen | Runtime, Domain, Netcode |
| `ProjectPrison.Tests.EditMode` | Domain-Tests | Domain |
| `ProjectPrison.Tests.PlayMode` | Host-Lifecycle-Test | Runtime, Domain, Netcode |

### Szenen

`Bootstrap` (persistente Wurzel mit NetworkManager und Session, lädt sofort `MainMenu`) → `MainMenu` (Host/Join, lokal) → `Lobby` (über NetworkSceneManager) → `Prison_Prototype` (über NetworkSceneManager) → zurück zu `Lobby` beim Rematch. Bei Verbindungsende lädt jeder Client lokal `MainMenu`.

### Informationsschutz (NET-02, INF-01, INF-02)

- Alle Figuren (Häftlinge, Wärter, NPCs) nutzen **ein** Netzwerk-Prefab, werden **server-owned** gespawnt (`OwnerClientId` = Server) und in zufälliger Reihenfolge erzeugt. Kein `PlayerPrefab`, also keine Player-Objects.
- Öffentliche Actor-Daten: `ActorId` (zufällig), sichtbare Rolle (Uniform), Gefangenennummer, Aussehen, Ducken. Kein `IsHuman`, keine Client-ID.
- Eingaben laufen über Custom Named Messages an den Host. Der Host ermittelt den Absender aus der Verbindung, nie aus der Nutzlast.
- Private Daten (eigene Figur, eigene Rolle, Teamliste) gehen als gezielte Nachricht nur an berechtigte Empfänger. Häftlinge erhalten die Zuordnung der anderen Spieler-Häftlinge (Nametags), Wärter nur ihre Wärter-Kollegen.
- Disconnect während der Runde: Figur bleibt und läuft als Platzhalter-NPC weiter (kein Verschwinden, das einen Menschen verraten würde), Spieler bekommt Status `Disconnected`.

### Autorität (NET-01, NET-03)

- Bewegung: Client sendet Eingabe (Richtung, Blick, Sprint, Ducken, Sprungzähler) mit `RoundId` und Sequenznummer, der Host bewegt die Figur per `CharacterController`, `NetworkTransform` (Server-Authority) repliziert. Keine Client-Prediction in Phase 0 (Risiko im LAN gering, für später dokumentiert).
- Interaktion: `RequestInteract(roundId, requestId, targetId, actionId)`. Host prüft Runde, Duplikat (idempotent, gecachte Antwort), Phase, Bindung, Terminalstatus, Ziel, Reichweite, Sichtlinie, Rollenrecht, Cooldown. Antwort nur an den Absender.
- Host-Befehle (Match starten, beenden, Rematch) werden nur von der Host-Verbindung akzeptiert. Eine Client-Nachricht mit Host-Befehl wird abgelehnt (Test für „verbotene Client-Aktion“).

## Abnahme (GDD Phase 0) und wie sie geprüft wird

| Kriterium | Nachweis |
|---|---|
| 4 Clients inkl. Host verbinden, erhalten gültige Rollen, bewegen sich, sehen ein Testobjekt gemeinsam | Mehrprozess-Smoke-Test: Editor-Host + 3 macOS-Dev-Builds im Bot-Modus, Berichte je Prozess |
| Verbotene Client-Aktion wird abgelehnt | Bot-Häftling fordert Wärter-Konsole an → `RoleNotPermitted`; Client sendet Host-Befehl → abgelehnt; EditMode-Tests |
| Wärterclient hat keine menschliche Häftlingszuordnung | Bericht des Wärterclients: 0 bekannte Spieler-Häftlinge, alle Figuren server-owned, ein einziger Prefab-Hash, keine Player-Objects |
| Drei Rematches ohne Neustart und ohne alten Matchstatus | PlayMode-Test und Mehrprozess-Test: neue `RoundId`, neue `ActorId`s, Testobjekte zurückgesetzt, alte Requests abgelehnt |
| Erst lokale Verbindung, danach Steam | Phase 0 nutzt nur Unity Transport (direkte IP). Steam ist Phase 2 |

## Reihenfolge und Stand

| Schritt | Stand |
|---|---|
| 1. Git + Baseline-Commit | erledigt |
| 2. Pakete | erledigt |
| 3. Domain + EditMode-Tests | erledigt, 37/37 |
| 4. Runtime (Session, Lobby, Match, Actor, Bewegung, Interaktion, UI) | erledigt |
| 5. Editor-Builder: Configs, Prefab, Szenen, Build-Einstellungen | erledigt |
| 6. PlayMode-Test | erledigt, 4/4 |
| 7. macOS-Dev-Build + Mehrprozess-Test | erledigt, Abnahme bestanden (siehe TEST_MATRIX) |
| 8. Dokumentation | erledigt |
| Windows-Build | blockiert: Modul fehlt (D-018) |

## Selbst ausprobieren

**Im Editor (ein Spieler, nur Lobby):** Szene `Assets/_ProjectPrison/Scenes/Bootstrap.unity` öffnen, Play, „Hosten“.

**Mehrere Spieler lokal:**
1. Development-Build für macOS erstellen (Build Profiles, Development Build an) nach `Builds/macOS/ProjectPrison.app`. Nach Installation des Windows-Moduls analog für Windows.
2. Editor: Bootstrap → Play → „Hosten“. Build-Instanzen starten (`open -n Builds/macOS/ProjectPrison.app`) → „Beitreten“ mit `127.0.0.1`.
3. In der Lobby alle auf „Bereit“, Host klickt „Runde starten“. In Development-Builds reichen 2 Spieler.
4. Steuerung: WASD, Maus, Shift Sprint, Strg Ducken, Leertaste Springen, E Interaktion, Esc Maus freigeben. Der Host beendet die Runde über das Host-Panel (Esc) und startet danach „Rematch“.

Alternativ: Multiplayer Play Mode (Window › Multiplayer › Multiplayer Play Mode), virtuelle Spieler aktivieren, in jedem Fenster „Beitreten“.

**Automatischer Abnahmetest:** `Tools/run_multiprocess_test.sh /tmp/pp 7777 4 30 240` (Development-Build nötig). Danach `/tmp/pp/*.json` auswerten.

**Inhalte neu erzeugen:** Menü „Project Prison › Rebuild Content and Scenes“ (seit Phase 1 `PrototypeBuilder`).
