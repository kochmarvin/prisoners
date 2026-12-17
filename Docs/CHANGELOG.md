# Änderungsprotokoll

## 2026-12-17 · Echte Gefängniskarte, neues UI, bessere Insassen-KI

### Umfang
Die Runde läuft auf der Synty-Karte `Scenes/PrisonMap.unity` statt auf der Blockwelt. Neues Hauptmenü mit Kamerafahrten der Karte, Training (Solo), ESC-Pausemenü, Einstellungen, Lade- und Ergebnis-Screen im einheitlichen Theme. Insassen-KI mit Ausweichen, Stau-Auflösung und Gruppenverhalten.

### Raumzuordnung (aus den Props abgeleitet)
- Traditioneller Zellentrakt: 41 Zellen im EG (Spawns, Betten), Arrestzelle = Zelle neben der Nabe. Die achteckige Nabe ist der einzige Durchgang des Trakts (Kontrollpunkt), ihr OG mit `SM_Prop_Chair_05` ist der Hinrichtungsraum. SW/SO-Raum = Duschen. Appellplatz = Platz vor dem Eingang.
- Sicherheitsbüro = Büro mit vier Computern in der Verwaltung (Wärter-Spawn, Terminals), Waffenkammer daneben. Krankenstation = Raum mit den Krankenbetten.
- Kantine (Suppenkocher = Essensausgabe, Öfen = Küche), Werkstatt (Nummernschildpressen = Werkbänke), Hof = Sportplatz, Haupttor = Außentür des Empfangs.
- Fluchtbereiche aus Synty-Teilen: Lüftungsschacht hinter den SO-Duschen, Wartungshof östlich der Werkstatt, Hofzwinger auf dem Sportplatz, Vorplatz des Empfangs.

### Neue Dateien
- `Scripts/Editor/PrisonMapBuilder.cs`: legt die komplette Spielschicht unter `Gameplay` in `PrisonMap.unity` an (Menü *Project Prison/Build PrisonMap Gameplay*, wiederholbar). Setzt halb offene Türen zu, ergänzt fehlende Collider (Zäune, 45°-Türrahmen, gespiegelte Props), baut das NavMesh.
- `Scripts/Editor/MenuShotCapture.cs`: rendert die Menübilder nach `Resources/MenuShots` (*Project Prison/Capture Menu Shots*).
- `Scripts/Runtime/World/AutoDoor.cs` (Kartentüren öffnen automatisch, vom Gehenden weg), `NavBlocker.cs`, `MapBuildState.cs`.
- `Scripts/Runtime/Presentation/UI/UiTheme.cs`, `GameSettings.cs`, `MenuBackdrop.cs`, `Presentation/HUD/GameUi.Menus.cs`, `Presentation/Stage/LobbyStage.cs`.

### Geänderte Dateien
- `ServerMatch.PrisonScene` = `PrisonMap`; Pflichttexte an die neue Karte angepasst.
- `DoorNet`: optionale Türflügel, die um ihr Scharnier schwingen statt zu verschwinden.
- `NavMeshBaker`: Bake-Bereich aus den Zonen statt fester Koordinaten, `AutoDoor` ignoriert, `NavBlocker` als nicht begehbar.
- `NpcDirector`: lokales Ausweichen (Rechtsverkehr), Zurücksetzen und Neuplanen bei Stau, Aufgeben nach wiederholtem Feststecken, eilige NPCs joggen, Freundesgruppen in der Freizeit, Blickkontakt.
- `GameUi`: Theme, Hauptmenü, Pausemenü (Esc), Einstellungen, Lade- und Ergebnis-Screen; Lobby-Panel rechts.
- `LocalPlayerController`: Esc öffnet das Pausemenü, Mausempfindlichkeit/Y-Invertierung/Sichtfeld aus den Einstellungen.

### Offene Risiken
- `PrototypeBuilder` setzt beim erneuten Ausführen die Build-Szenen und `Lobby.unity` neu und würde `PrisonMap` aus der Build-Liste entfernen.
- Es gibt keine NPC-Wärter: Im Training als Häftling steht man ohne Gegenspieler da.
- Der Zellentrakt-Rasen (außerhalb des Sportplatzes) ist von der Karte her nicht erreichbar.

## 2026-12-09 · Spielbare Blockwelt (D-045)

### Umfang
Karte und Figuren aus farbigen Blöcken statt Synty-Assets, Raumschilder, Wegpunkt zur Pflichtaufgabe, Rollen-Einführung (H), wählbare Rundenlänge im Testbuild. Zwei Fehler für Mac-Tests behoben.

### Neue Dateien
- `Scripts/Editor/PrototypeBuilder.BlockPrison.cs` (ersetzt `PrototypeBuilder.SyntyPrison.cs`), `Scripts/Runtime/World/RoomSign.cs`, `Scripts/Runtime/Presentation/HUD/GameUi.Guidance.cs`.

### Geänderte Dateien
- `PrototypeBuilder.cs`: Flachfarben-Materialien, Blockfigur im Actor-Prefab. Configs werden nach `NewScene` neu geladen, weil `NewScene` sie entlädt. Dadurch waren `lobbyConfig` und `balanceConfig` in `Bootstrap.unity` leer: Lobbys verlangten 4 Spieler, und die Balance-Werte aus dem Asset galten nicht.
- `ActorNet`: Wärter-Teile (Mütze), Umkippen bei Knockout. `ActorLook.cs` und `ProceduralHumanoid.cs` entfernt.
- `ServerMatch.Rules`: Pflicht liefert zusätzlich ein Ziel (Aufgabenpunkt oder Zone). Klarere Texte („Essen erledigt – bleib in der Kantine“, „Freizeit – Zeit für Fluchtpläne“). `SelfStatus` um `DutyTask`/`DutyZone` erweitert, Protokoll `pp-blocks-1`.
- `GameUi`: Wegpunkt, Schilder, Hilfe, Hinweis „H: Hilfe“, Rundenlänge in der Lobby.
- `GameUi` skaliert: Das gesamte UI wird auf eine Referenzhöhe von 800 px skaliert (`GUI.matrix`), Bildschirmprojektionen (Schilder, Nametags, Wegpunkt) rechnen in UI-Einheiten. Die UI-Größe ist zusätzlich in 6 Stufen von 75 bis 150 % einstellbar (Regler unten rechts im Menü und bei freier Maus, gespeichert in `PlayerPrefs`). Das HUD ist kompakter: Statusbox 300×80, Pflicht gelb hervorgehoben, kleinere Inventarleiste.
- `SteamService`: setzt `SteamAppId` (480), falls nicht gesetzt. Steamworks.NET kopiert `steam_appid.txt` nur für Windows/Linux, ein aus dem Finder gestartetes Mac-Spiel hätte Steam nicht initialisiert.
- Szenen, Prefabs, NavMesh neu gebaut.

### Offene Risiken
- Synty-Ordner liegt weiter im Projekt, wird aber nicht mehr referenziert und landet nicht im Build.
- Schilder sind IMGUI-Overlays mit Sichtprüfung. Bei vielen gleichzeitig sichtbaren Schildern sind Überlappungen möglich.
- Echte Steam-Verbindung zwischen zwei Rechnern weiterhin ungetestet.

## 2026-12-04 · Phase 2 – Vertical Slice (MVP B), Low-Poly

### Umfang
Neue Low-Poly-Karte aus Synty POLYGON Generic, Synty-Figuren mit prozeduraler Animation, vier Fluchtwege mit zufälliger Teilmenge pro Runde (neu: Wartungstor, Haupttor mit Lieferfenstern), Aushänge, Geben/Stehlen/Verstecke, Aktencomputer mit echten Hinweisen und harmlosen Fehlern, fünf Überwachungskameras mit Monitor und Kamerabeweis, Alarm, Kampf mit Knockout, kleine Ereignisse, rollengetrennter eigener Voice-Chat, prozedurale Sounds, Steam-Lobby über Steamworks.NET, ausgebaute Hinrichtungssequenz mit Option „Reduzierte Effekte“, Netzwerk-Simulator für Tests. Entscheidungen D-031 bis D-044.

### Neue Dateien
| Bereich | Dateien |
|---|---|
| Domain | `Security/SecurityRules.cs` (Alarm, Kampf, Voice-Kanäle, Ereignisplanung), `Records/RecordGenerator.cs` |
| Host | `Application/Round/ServerMatch.Phase2.cs` |
| Netzwerk | `Infrastructure/Networking/NetMessagesPhase2.cs`, `Infrastructure/Steam/SteamService.cs`, `ThirdParty/SteamNetworkingSocketsTransport/` (MIT, unverändert) |
| Welt | `World/{ActorLook,ProceduralHumanoid,SecurityCamera,AlarmLight,PrebakedNavMesh}.cs` |
| Präsentation | `Presentation/Audio/{VoiceService,SoundBoard}.cs`, `Presentation/HUD/GameUi.Phase2.cs`, `Presentation/EffectSettings.cs` |
| Editor | `Scripts/Editor/PrototypeBuilder.SyntyPrison.cs` (Synty-Karte, NavMesh-Asset, Post-Processing) |
| Inhalte | `Content/Balance/Prison_NavMesh.asset`, `Content/Balance/PrisonVolume.asset`, Materialkopien `Ground_Grass`, `Ground_Dirt`, `Floor_Concrete` |
| Tests | `Tests/EditMode/Phase2RuleTests.cs` (13), `Tests/PlayMode/Phase2RoundTests.cs` (5) |
| Doku | `Docs/PHASE2_PLAN.md` |

### Geänderte Dateien
- Pakete: Steamworks.NET 2025.165.0 (Git), `com.unity.multiplayer.tools` 2.2.12. `steam_appid.txt` (480). Player Settings: macOS-Mikrofonbegründung, Scripting-Define `UNITY_MP_TOOLS_NETSIM_IMPLEMENTATION_ENABLED` (Standalone, nur für Tests, siehe D-044).
- Domain: `EscapeRoutes` (Wartungstor, Haupttor, `RoutePlanner`), `ItemLedger` (rote Wartungsmarke, Verstecke, Geben, Stehlen), `Discipline` (Diebstahl, Angriff auf Wärter, Kamerabeweis), `AccessRules` (Krankenstation), `RoundCastGenerator` (Aussehen für Synty-Figuren).
- Host: `ServerMatch` (RoundContext mit Phase-2-Zuständen, Snapshot mit Alarm/Kameras/Strom/Routen, `DevForcedRoutes`, `DevDisableEvents`), `.World` (Marken je aktiver Route, neue Türen, Stationszustände), `.Interaction` (Aktions-IDs, neue Punktarten), `.Rules` (Kamera-Beobachtung, private Statusdaten für Kamera und Knockout), `NpcDirector` (Alarm, Vergeltung, alle Ausgänge).
- Netzwerk: Protokoll `pp-phase2-3`. Neue Nachrichten Akten, Effekte, Voice, Angriff, Kameraansicht. Voice-Rahmen tragen Kanal und Runde. `Send`/`SendToServer` brechen während des Herunterfahrens ab.
- Präsentation: `LocalPlayerController` (LMB Schlag/Schlagstock, RMB Schubsen, F Stehlen, kontextabhängiges E, Sequenzkamera), `GameUi` (Steam-Menü, Aktenansicht, Kameramonitor, Alarm- und Stromanzeige, Funkanzeige, Aushänge, Hinweise für neue Punkte).
- `AutoPilot`: Routen-Bots für Lüftung, Wartungstor und Haupttor, neue Koordinaten, `-ppRoutes`, `-ppNoEvents`, `-ppVoiceTest`, `-ppNetSim`, Berichtsfelder für Voice, RTT, Layouts pro Aussehen. `Tools/run_multiprocess_test.sh` mit `CLIENTS` und `EXTRA_ALL` (8-Prozess-Lauf).
- Szenen und Prefabs neu gebaut. `Phase1RoundTests` auf die neue Karte und feste Routen angepasst.

### Während der Arbeit gefunden und behoben
- Synty-„Prisoner“-Körper sind mittelalterliche Kleidung → Overall-Körper. Anbauteile hingen an den Füßen → am Kopfknochen befestigt. Weiblicher Anzug war rot → Wärter nur `Business_Male`.
- Laufzeit-NavMesh kann Synty-Meshes im Build nicht lesen → NavMesh im Editor vorgebacken (D-033).
- Angehaltene NPCs überschrieben die Drehung eines Teleports mit ihrer gespeicherten Blickrichtung → Teleport setzt sie mit.
- macOS-Build brach ohne Mikrofonbegründung ab → Begründung gesetzt.
- NullReferenceException beim Herunterfahren des Hosts (Disconnect-Callbacks ohne Messaging-Manager) → abgefangen.
- Ein Voice-Rahmen aus der Lobby kam unter Latenz nach Rundenstart bei einem Häftling an → Kanal und Runde im Rahmen, Client verwirft Abweichungen.
- NavMesh-Daten blieben nach dem Verlassen der Szene registriert (Unity-Warnung beim Beenden des Play Mode) → werden beim Entladen entfernt.
- `Builds/` stand nicht in `.gitignore` → ergänzt.
- Komponenten-Layout-Prüfung zählte Synty-Optik mit (3 Layouts) → getrennt in Logik-Layout (muss 1 sein) und Optik pro sichtbarem Aussehen (muss 1 sein).

### Offene Risiken
- Kein menschlicher Playtest mit 4 oder 8 Personen. Abnahmekriterium der Phase.
- Echte Steam-Verbindung nicht getestet (braucht laufenden Steam-Client und zwei Konten/Rechner). Mikrofonaufnahme nicht automatisiert getestet, nur synthetischer Ton.
- Fehlende Synty-Basispakete: `PolygonMapsPrison` bleibt größtenteils ungenutzt.
- Bots fliehen in Testrunden sehr schnell (Wärter-Bot verteidigt keine Route). Balance ist ungeprüft.
- Das Netsim-Define muss vor einem Release-Build entfernt werden.

## 2026-12-04 · Phase 1 – Minimaler Core-Gameplay-Prototyp (MVP A)

### Umfang
Tagesplan mit 7 Phasen, Zonen und Zugangsregeln, kurze Aufgaben, Inventar (5 Slots), zwei Fluchtwege (Lüftung solo, Sicherheitsausgang koop), Verstoß-Episoden, Beweise (Beobachtung, Durchsuchung, Appell), Kontrollansicht und atomare Sanktionen, Strafleben, Festnahme mit Transport und Haft, Befreiung, Platzhalter-Hinrichtungssequenz, Zuschauermodus, Ergebnis 0/1/2+ mit Ergebnisliste, NPC-Director mit Persönlichkeiten, neue Graybox. Entscheidungen D-020 bis D-030.

### Neue Dateien
| Bereich | Dateien |
|---|---|
| Domain | `Schedule/DaySchedule.cs` (inkl. `MatchClock`), `Access/AccessRules.cs`, `Access/PresenceTracker.cs` (inkl. `RollCallLog`), `Items/ItemLedger.cs`, `Rules/Discipline.cs`, `Custody/CustodyLog.cs`, `Escapes/EscapeRoutes.cs`, `Npc/NpcPersonality.cs`, `Results/PersonalResult.cs` |
| Host | `Application/Round/ServerMatch.World.cs`, `ServerMatch.Interaction.cs`, `ServerMatch.Rules.cs`, `NpcDirector.cs` |
| Netzwerk | `Infrastructure/Networking/NetMessagesPhase1.cs` |
| Welt | `World/{ZoneVolume,ExitTrigger,ItemAnchor,NpcSpot,SceneAnchors,DoorNet,WorldItem,NavMeshBaker}.cs`, Prefab `Prefabs/Interactables/WorldItem.prefab` |
| Editor | `Scripts/Editor/PrototypeBuilder.cs` (ersetzt `Phase0Builder.cs`) |
| Tests | `Tests/EditMode/Phase1RuleTests.cs` (27), `Tests/PlayMode/Phase1RoundTests.cs` (4) |
| Doku | `Docs/PHASE1_PLAN.md` |

### Geänderte Dateien
- `ServerMatch.cs` neu strukturiert (partielle Klasse, `RoundContext` erweitert). `NpcPlaceholderBrain.cs` entfernt.
- `MatchLifecycle` um `ExecutionSequence`, `InteractionRules` um neue Ergebnisse, `LobbySettings`/`RoleAssigner` um die Solo-Entwicklungslobby, `ActorNet` um Fesselungsanzeige und Server-Teleport, `Interactable` datengetrieben (Art, Aufgabe, Zelle, Schalter, Tür).
- `NetMessages` (Protokoll `pp-phase1-1`, Match-Snapshot mit Tagesphase und aktiver Uhr), `NetSession` (neue Nachrichten, Item-Prefab, Schutz gegen Host-Start während des Bootstrap-Ladens), `ClientState` (private Phase-1-Daten), `LobbyConfig` (`npcInmatesOverride`, `devAllowSolo`).
- `LocalPlayerController` (Slots 1–5, G ablegen, Tab Tagesplan, Zuschauer- und Sequenzkamera), `GameUi` (HUD, Kontrollansicht, Tagesplan, Zuschauer, Sequenz, Ergebnisliste), `AutoPilot` (Phase-1-Bots: escape, trespass, hunt).
- Szenen und Prefabs neu gebaut. `Tools/run_multiprocess_test.sh` mit Rollenwunsch, Rundenlänge und Zusatzargumenten pro Prozess.

### Während der Arbeit gefunden und behoben
- Mehrere MonoBehaviours in einer Datei führten zu fehlenden Skriptreferenzen in Prefab und Szene → eine Datei pro Komponente (D-030).
- NPCs sammelten zu viele Gegenstände ein (3 von 7 in 30 s) → Wahrscheinlichkeiten gesenkt.
- Veraltete `SceneHandle`-Konvertierung im NavMesh-Baker ersetzt.
- Host-Start, während Bootstrap noch das Hauptmenü lädt, ließ die Lobby-Szene nicht laden → `StartHost` lehnt in der Bootstrap-Szene ab, Ladefehler werden protokolliert.

### Offene Risiken
- Kein menschlicher Playtest. Die Phase-1-Abnahme verlangt ein gespieltes 4-Personen-Match mit Feedback zur Wärterrolle.
- Koop-Route und Befreiung nicht in der Welt automatisiert getestet.
- Zugangsmatrix und alle Zahlen sind DEFAULT-Auslegungen (D-022, D-023).
- Bots und NPCs navigieren einfach (Pfadecken, Steckenbleiben → neu planen). In Engstellen können NPCs kurz hängen.
- Weiterhin kein Windows-Build, keine Client-Prediction.

## 2026-12-04 · Phase 0 – Technisches Fundament

### Projekt und Pakete
- Git initialisiert, Unity-`.gitignore`, Baseline-Commit des unveränderten Template-Projekts (D-019).
- Pakete: `com.unity.pipeline` 1.0.1 (Agent-Steuerung des Editors), `com.unity.netcode.gameobjects` 2.14.0 (zieht `com.unity.transport` 2.6.0), `com.unity.multiplayer.playmode` 2.0.2 (D-002, D-003).
- Player-Einstellungen: `runInBackground`, `visibleInBackground`, Fenstermodus 1280×720, Produktname „Project Prison“. Build-Szenen: Bootstrap, MainMenu, Lobby, Prison_Prototype.
- Nicht von mir bearbeitet: `Assets/Scenes/SampleScene.unity`, `Assets/Settings/*`, `Assets/TutorialInfo/*`, `InputSystem_Actions.inputactions`.
- Von Unity bzw. Paketen automatisch geändert (nicht durch Projektcode):
  - `Assets/Settings/PC_RPAsset.asset` (Shader-Prefilter-Felder) und `UniversalRenderPipelineGlobalSettings.asset` (Runtime-Settings-Liste): beim Player-Build von URP geschrieben.
  - `Assets/DefaultNetworkPrefabs.asset`: von NGO automatisch erzeugte Standard-Prefab-Liste. Der NetworkManager nutzt `Prefabs/System/NetworkPrefabs.asset`. Die Standardliste ist unbenutzt, enthält aber dasselbe Actor-Prefab und schadet nicht.
  - `ProjectSettings/UnityConnectSettings.asset`: `m_Enabled` von 0 auf 1. Wahrscheinlich durch die Paketinstallation oder den Build. Nicht zurückgesetzt. **Bitte prüfen**, ob Unity Services aktiv sein sollen.
  - `ProjectSettings/SceneTemplateSettings.json`, `VirtualProjectsConfig.json` (MPPM): vom Editor angelegt.

### Neue Dateien (alle unter `Assets/_ProjectPrison/`, außer Docs und Tools)

| Bereich | Dateien | Requirements |
|---|---|---|
| Domain | `Scripts/Domain/Match/MatchLifecycle.cs`, `Lobby/{Roles,RoleQuotaTable,LobbySettings,RoleAssigner}.cs`, `Characters/{CharacterRegistry,VisibilityPolicy,RoundCastGenerator}.cs`, `Networking/RequestGuard.cs`, `Interaction/InteractionRules.cs`, `Results/RoundOutcome.cs`, `Config/BalanceSettings.cs` | RND-01, LOB-01..03, NET-02, NET-03, INF-01/02, WIN-01, MOV-01 |
| Konfiguration | `Scripts/Runtime/Config/{BalanceConfig,LobbyConfig}.cs`, Assets `Content/Balance/{BalanceConfig,LobbyConfig}.asset` | GDD 19.1, 19.4 |
| Netzwerk | `Scripts/Runtime/Infrastructure/Networking/{NetSession,NetMessages}.cs` | NET-01..04, TEC-01 |
| Anwendung | `Scripts/Runtime/Application/ClientState.cs`, `Lobby/ServerLobby.cs`, `Round/{ServerMatch,NpcPlaceholderBrain}.cs` | LOB-02, RND-01, NET-03, NET-04 |
| Welt | `Scripts/Runtime/World/{ActorNet,ActorMotor,Interactable,SpawnPoint}.cs`, Prefab `Prefabs/Characters/Actor.prefab`, `Prefabs/System/NetworkPrefabs.asset`, Materialien `Art/Materials/*` | NET-02, MOV-01, ART-01 (Platzhalter) |
| Präsentation | `Scripts/Runtime/Presentation/Player/LocalPlayerController.cs`, `HUD/GameUi.cs` | MOV-01, INM-02, UI-01 (Platzhalter) |
| Diagnose | `Scripts/Runtime/Diagnostics/AutoPilot.cs` (nur aktiv mit `-pp…`-Argumenten) | Testautomatisierung |
| Editor | `Scripts/Editor/Phase0Builder.cs` (Menü „Project Prison/Phase 0/Rebuild Content and Scenes“) | D-017 |
| Szenen | `Scenes/{Bootstrap,MainMenu,Lobby,Prison_Prototype}.unity` (vom Builder erzeugt) | 17.4, MAP-02 (Graybox) |
| Tests | `Tests/EditMode/*` (4 Dateien, 37 Tests), `Tests/PlayMode/HostSessionTests.cs` (4 Tests) | siehe TEST_MATRIX |
| Doku | `Docs/{GAME_DESIGN,PHASE0_PLAN,DECISIONS,TEST_MATRIX,CHANGELOG}.md` | GDD 17.3 |
| Werkzeug | `Tools/run_multiprocess_test.sh` | Mehrprozess-Test |

### Während der Tests gefundene und behobene Punkte
- `ProjectPrison.Application` kollidierte mit `UnityEngine.Application` → Namespace `ProjectPrison.Services` (D-016).
- Fehlende Assembly-Referenz `Unity.Networking.Transport` ergänzt.
- Veraltete `FindObjectsByType(..., FindObjectsSortMode)`-Aufrufe ersetzt (Unity 6.4 Warnung CS0618).
- Host sendete Nachrichten an nicht (mehr) verbundene Client-IDs → `NetSession.Send` prüft jetzt die Verbindung.
- Client-Meldung bei Host-Ausfall zeigte NGOs technischen Text → klare Meldung (im Build noch nicht erneut getestet).
- Erster Mehrprozess-Lauf blieb in der Lobby hängen. Ursache war das Testskript, nicht das Spiel: zsh teilt unquotierte Variablen nicht auf, die Client-Argumente kamen als ein Argument an. Gelöst durch ein bash-Skript mit Array.

### Offene Risiken
- Kein Windows-Build möglich, bis das Modul installiert ist (D-018).
- Keine Client-Prediction: über Internet spürbare Eingabeverzögerung (D-008).
- Disconnect-Erkennung ca. 30 s bei hartem Abbruch.
- Steam-Transport für NGO ist noch nicht ausgewählt oder geprüft (D-002).
- Ein manipulierter Host kann alle privaten Daten sehen (GDD 10.2, bewusst akzeptiert).
- Platzhalter-NPCs laufen nur zufällig umher. In Phase 0 sind sie dadurch von Menschen leicht zu unterscheiden. Das ist erst mit echtem NPC-Verhalten (Phase 1) aussagekräftig.
