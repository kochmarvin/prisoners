# Technische Entscheidungen

Format: ID · Entscheidung · Begründung · Alternativen · Status. Bezug auf Requirement-IDs aus `GAME_DESIGN.md`.
Alle Entscheidungen sind für Phase 0 getroffen und können mit dem Auftraggeber neu bewertet werden. GDD-Punkte mit Status OPEN werden hier nicht als endgültig festgelegt, sondern als „gewählt für den Prototyp“ markiert.

---

## D-001 · Unity-Version: 6000.4.0f1 beibehalten (TEC-01)

- **Begründung:** Projekt existiert bereits in dieser Version. Kein Grund für Wechsel.
- **Status:** gewählt für den Prototyp.

## D-002 · Netzwerkbibliothek: Netcode for GameObjects 2.14.0 + Unity Transport 2.6.0 (TEC-01, NET-01, OPEN im GDD)

- **Begründung:**
  - Offizielles Unity-Paket, in der Registry für 6000.4 verfügbar und im Projekt fehlerfrei kompiliert. Version aus der Registry abgefragt, nicht angenommen.
  - Unterstützt Listen-Server (Host), Connection Approval, servergesteuerten Szenenwechsel (`NetworkSceneManager`), server-autoritatives `NetworkTransform` und Custom Named Messages an einzelne Empfänger. Diese Bausteine reichen für die private Identitätszuordnung (NET-02).
  - Steam lässt sich später über einen Transport-Adapter anbinden, ohne Domain- oder Session-Logik zu ändern.
- **Geprüfte API (aus dem installierten Paket):** `CustomMessagingManager.RegisterNamedMessageHandler/SendNamedMessage`, `NetworkManager.ConnectionApprovalCallback`, `NetworkSceneManager.LoadScene/OnLoadEventCompleted`, `NetworkTransform.AuthorityMode`, `UnityTransport.SetConnectionData`, `NetworkObject.Spawn/Despawn/PrefabIdHash`. Host-Selbstzustellung von Named Messages im Quelltext geprüft (`CustomMessageManager.cs`, synchroner Aufruf).
- **Alternativen:** Mirror, FishNet (Community-Lösungen, eigene Steam-Transports vorhanden). Nicht gewählt, um zusätzliche Fremdabhängigkeiten zu vermeiden. Netcode for Entities passt nicht zu einem GameObject-Projekt.
- **Risiko:** NGO bietet keinen eingebauten Steam-Transport. Für Phase 2 ist ein Community-Transport (Steamworks.NET oder Facepunch) zu prüfen, inklusive Lizenz und Kompatibilität mit NGO 2.14.
- **Status:** gewählt für den Prototyp.

## D-003 · Multiplayer Play Mode 2.0.2 installiert

- **Begründung:** Erlaubt lokale Tests mit bis zu vier Spielern direkt im Editor (manuell über das MPPM-Fenster). Der automatisierte Nachweis nutzt dagegen echte getrennte Build-Prozesse (GDD 21.2: „Ein Host-Editor allein genügt nicht“).
- **Status:** installiert, kein Laufzeitcode hängt davon ab.

## D-004 · Phase-0-Transport: direkte IP über Unity Transport, kein Relay, kein Steam (TEC-01, Abnahme Phase 0)

- **Begründung:** GDD verlangt „erst lokale Netzwerkverbindung, danach Transport/Steam-Integration“. Host lauscht auf `0.0.0.0:<Port>` (Standard 7777), Clients verbinden per IP.
- **Offen für Phase 2:** Steam-Lobby, Einladungen, NAT-Traversal/Relay. Kosten und Limits vor Auswahl prüfen (GDD 18.1).

## D-005 · Keine Player-Objects, alle Figuren server-owned (NET-02, INF-01)

- **Begründung:** NGO repliziert `OwnerClientId` an alle Clients. Player-Objects oder Client-Ownership würden jede gesteuerte Figur sofort als Mensch markieren. Daher: `PlayerPrefab = null`, `CreatePlayerObject = false`, alle Figuren über `Spawn()` ohne Ownership-Übergabe.
- **Folge:** Eingaben laufen nicht über Owner-RPCs, sondern über Custom Named Messages an den Host. Der Host ordnet den Absender über die Transport-Verbindung seiner Figur zu (`CharacterRegistry`).

## D-006 · Ein Prefab für alle Figuren, gemischte Spawn-Reihenfolge, zufällige ActorIds (NET-02, LOB-03, ART-01)

- **Begründung:** Unterschiedliche Prefabs, Komponenten, Spawn-Reihenfolgen oder fortlaufende IDs wären technische Artefakte, die Menschen verraten. `RoundCastGenerator` zieht ActorIds, Gefangenennummern, Aussehen und Spawnpunkte aus einem gemeinsamen Pool und mischt die Spawn-Reihenfolge. Statistische EditMode-Tests prüfen, dass weder Spawn-Position noch ActorId-Rang mit „Mensch“ korrelieren.
- **Restrisiko:** `NetworkObjectId` wird von NGO fortlaufend vergeben. Da die Reihenfolge gemischt ist, trägt sie keine Information. Bewegungsmuster bleiben ein legitimer Hinweis (GDD-Absicht).

## D-007 · Private Daten nur als gezielte Nachricht (NET-02, INF-02, UI-01)

- **Begründung:** GDD verlangt „separate private Nachrichten statt global replizierter Variablen mit lokal verborgenem UI“. Umsetzung:
  - `pp/binding` (eigene Figur, Rolle) nur an den Besitzer.
  - `pp/team` nur an aktive Spieler: Häftlinge erhalten die anderen Spieler-Häftlinge, Wärter nur Wärter-Kollegen (`VisibilityPolicy`).
  - Lobby-Snapshot enthält keine Transport-IDs, nur Name, Ready, Wunsch, Host-Flag und „du“.
- **Bekannte Grenze (GDD 10.2):** Ein manipulierter Host sieht alles. Schutz richtet sich gegen normale Clients und versehentliche Leaks.

## D-008 · Server-autoritative Bewegung ohne Client-Prediction in Phase 0 (NET-01, MOV-01)

- **Begründung:** Einfachste korrekte Lösung: Client sendet Eingaben (30 Hz, `UnreliableSequenced`, Sequenznummer), Host simuliert per `CharacterController`, `NetworkTransform` (Server-Authority, interpoliert) verteilt. Blickrichtung wird lokal sofort angewendet, Position kommt vom Host.
- **Folge:** Spürbare Eingabeverzögerung über Internet. Im LAN gering. Prediction mit Korrektur ist für eine spätere Phase vorgesehen (GDD erlaubt sie ausdrücklich).
- **Schutz:** Bewegungseingaben werden normiert (Betrag ≤ 1), Pitch begrenzt, NaN verworfen, alte Sequenzen ignoriert, nach 0,5 s ohne Eingabe stoppt die Figur. Alle Figuren nutzen dieselbe `BalanceSettings`-Instanz und werden im selben Host-Tick simuliert (gleiche Update-Rate für Menschen und NPCs).

## D-009 · Interaktionsvalidierung als reine Domain-Regel (NET-01, NET-03, TEC-02)

- **Reihenfolge:** Runde/Duplikat (`RequestGuard`) → Phase → Bindung → Terminalstatus → Ziel → Aktion → Rolle → Reichweite → Sichtlinie → Cooldown.
- **Duplikate** werden idempotent mit dem gecachten Ergebnis beantwortet und nicht erneut ausgeführt. Requests aus einer alten Runde liefern `StaleRound`.
- **Rolle vor Reichweite:** Ein Häftling erhält für eine Wärter-Konsole immer `RoleNotPermitted`, egal wie weit entfernt. Das verrät nichts Verborgenes, da Rechte öffentlich an der Uniform erkennbar sind.

## D-010 · Host-Befehle nur von der Host-Verbindung (NET-03)

- Start, Rundenende, Rematch, Abbruch und Moduswechsel laufen über `pp/host_cmd`. Der Host prüft den Absender (`ServerClientId`). Fremde Absender erhalten eine Ablehnung, der Zähler `RejectedHostCommands` wird erhöht.

## D-011 · Szenenfluss Bootstrap → MainMenu → Lobby → Prison_Prototype (17.4)

- Persistente Wurzel (`Session`) liegt in `Bootstrap` und überlebt Szenenwechsel. Netzwerk-Szenen (`Lobby`, `Prison_Prototype`) lädt nur der Host über den `NetworkSceneManager` im Single-Modus. Rematch lädt `Lobby` neu, die nächste Runde lädt `Prison_Prototype` neu. Testobjekte und Figuren entstehen dadurch jede Runde frisch.
- Gesamter Rundenzustand liegt in einem `RoundContext`, der beim Rematch oder Abbruch verworfen wird. Neue `RoundId` pro Runde.

## D-012 · Kein Mid-Match-Join, Disconnect = terminaler Status, Figur bleibt (NET-04)

- Connection Approval lehnt Beitritte außerhalb der Lobby-Phase ab.
- Disconnect während der Runde: `TerminalState.Disconnected`, kein Sieg, Figur läuft als Platzhalter-NPC weiter. Ein Verschwinden würde sie als menschlich enttarnen.
- Letzter Wärter weg oder alle Spieler-Häftlinge weg: Runde abgebrochen (`RoundOutcome.Aborted`), kein künstlicher Sieg. Host weg: Clients kehren mit Meldung ins Hauptmenü zurück.

## D-013 · Rollenmodi in Phase 0: Zufall und Präferenz (LOB-02)

- Quote aus GDD 2.1 (`RoleQuotaTable`). Kein Team kann leer werden. Freie Wahl, Rotation und manuelle Zuweisung folgen in Phase 3 (Roadmap).
- **Entwicklungs-Override:** 2–3 Spieler und kurze Runden sind nur in Development-Builds und im Editor möglich (`LobbyConfig.devAllowSmallLobby`, `devAllowShortRounds`). In Release-Builds gelten 4–12 Spieler und 20–30 Minuten.

## D-014 · Platzhalter-NPCs in Phase 0

- 8 NPC-Häftlinge (konfigurierbar) mit demselben Prefab und demselben Bewegungspfad, nur zufälliges Umherlaufen. Grund: Ohne NPCs wäre die Identitätsprüfung in Phase 0 bedeutungslos. Echtes NPC-Verhalten (NPC-01 bis NPC-03) ist Phase 1.

## D-015 · Platzhalter-UI mit IMGUI

- Schnellste Lösung ohne Assets. Zeigt nur Daten, die dieser Client erhalten hat, und sendet nur Requests. Wird in Phase 1/2 durch eine echte UI ersetzt (Empfehlung: UI Toolkit).

## D-016 · Assembly-Trennung, Domain ohne Engine-Referenz (TEC-02, 17.3)

- `ProjectPrison.Domain` hat `noEngineReferences: true`. Regeln sind dadurch ohne Szene und ohne Netzwerk testbar.
- Namespace für die Anwendungsschicht ist `ProjectPrison.Services` (Ordner `Application/`), weil `ProjectPrison.Application` mit `UnityEngine.Application` kollidiert.

## D-017 · Reproduzierbarer Content-Builder

- Seit Phase 1: `Project Prison/Rebuild Content and Scenes` (`PrototypeBuilder`, ersetzt `Phase0Builder`) erzeugt Configs, Materialien, Actor-Prefab, Netzwerk-Prefab-Liste, alle vier Szenen, Build-Szenenliste und Player-Einstellungen (`runInBackground`, Fenster­modus). Er überschreibt nur Dateien unter `Assets/_ProjectPrison`.

## D-018 · Windows-Build-Ziel: noch nicht möglich

- Das Modul „Windows Build Support (Mono)“ ist für 6000.4.0f1 nicht installiert (`build.target list`: StandaloneWindows64 `IS INSTALLED false`). Tests laufen deshalb mit macOS-Development-Builds. **Aktion für den Auftraggeber:** Modul im Unity Hub nachinstallieren, danach Windows-Build erstellen und testen.

## D-019 · Versionskontrolle: Git

- Repository im Projektordner initialisiert, Unity-`.gitignore` (Library, Temp, Logs, UserSettings, Builds ausgeschlossen). Baseline-Commit vor allen Phase-0-Änderungen. Remote ist nicht eingerichtet.

---

# Phase 1

## D-020 · Partielle `ServerMatch`-Klasse statt vieler Einzeldienste (TEC-02)

- Host-Logik aufgeteilt in `ServerMatch.cs` (Lebenszyklus), `.World` (Zonen, Items, Routen, Exits), `.Interaction` (Anfragen, Kanäle, Kontrolle, Sanktion), `.Rules` (Tagesplan, Verstöße, Beobachtung, Gewahrsam, Hinrichtung, Status) und `NpcDirector`. Alle Regeln, die ohne Szene prüfbar sind, liegen in der Domain (`DaySchedule`, `AccessPolicy`, `PresenceTracker`, `RollCallLog`, `ItemLedger`, `DisciplineLog`, `CustodyLog`, `VentRoute`, `CoopRoute`, `ExitRules`, `NpcPersonalityTable`, `RoundResultBuilder`).
- **Begründung:** Gemeinsamer Rundenzustand (`RoundContext`) ohne Service-Locator. Die GDD-Module bleiben als Dateien und Domain-Klassen erkennbar.

## D-021 · Aktive Uhr für alle Spieltimer (RND-01, PEN-03)

- Kanäle, Haft, Routen-Sperren, Kulanz und Tagesphasen laufen auf der aktiven Rundenzeit (`MatchClock`). Während der Hinrichtungssequenz stehen dadurch alle Timer still. Clients rechnen die Anzeige aus einem Snapshot (aktive Zeit + Serverzeit + Pausenflag) hoch.

## D-022 · Zugangsmatrix: Auslegung der GDD-Begriffe (RND-03, DEFAULT)

- „erlaubt“ und „bei Freigabe erlaubt“ → erlaubt. „nur mit Zuweisung“ und „eingeschränkt“ bei Arbeitsräumen (Kantine/Küche, Werkstatt) → nur mit passender Arbeitszuweisung. Übrige „eingeschränkt“ (Hof zur Mahlzeit, Duschen nachts) → verboten. „eigene Zelle“ → nur eigene Zelle. Sicherheitsbüro, Haft, Hinrichtungsraum und Fluchtbereiche sind immer verboten.
- Appellphasen sind eigene Spalten: Kantine und Werkstatt verboten, Hof erlaubt. Der Abendappell erlaubt zusätzlich die Kantine (Abendessen).
- Kulanzzeit 15 s nach Phasenwechsel, danach 3 s Verweildauer, bevor eine Verstoß-Episode beginnt. **Bitte bestätigen**, da die Matrix im GDD als DEFAULT markiert ist.

## D-023 · Beweise und Sanktionen (EVD-01, PEN-01)

- Verstöße werden nur intern registriert. Beweise entstehen ausschließlich durch: Beobachtung (Distanz ≤ 18 m, Sichtfeld ±55° um die Blickrichtung des Wärters, freie Sichtlinie, während der Verstoß läuft), Durchsuchung (3 s, gefundener verbotener Gegenstand, eine Episode pro Gegenstand) oder abgeschlossene Appellprüfung (frühestens nach 40 % der Appellphase, einmal pro Appell).
- Beobachtung erzeugt den Beweis still. Der Wärter sieht ihn erst, wenn er diesen Häftling kontrolliert (keine globale Pop-up-Liste, GDD 8.2).
- Sanktion nur über die Kontrollansicht: offener Beweis, passende Ziel-ID, Distanz ≤ 4 m, Wärter aktiv und nicht gefesselt, Ziel aktiv, bei Haft freie Handschellen. Danach atomar: markieren, Leben abziehen, Konsequenz anwenden, Rückmeldung an Wärter und (privat) an den Betroffenen.
- Konsequenzen (DEFAULT): Appell-Fehlen 1. Mal Verwarnung, danach −1 + 20 s Haft. Unerlaubter Aufenthalt −1 + 15 s Haft („Rückführung“ als kurze Haft umgesetzt). Verbotener Gegenstand −1 + Beschlagnahme. Fluchtversuch (Aufenthalt im Fluchtbereich) −2 + 45 s Einzelhaft + Beschlagnahme verbotener Gegenstände.

## D-024 · Gewahrsam als Leine, eine Haftzelle (PEN-02)

- Gefesselte Figuren folgen ihrem Wärter über denselben Motor (gleiche Geschwindigkeit für Menschen und NPCs). Menschliche Eingaben werden währenddessen ignoriert. Ankunft in der Haftzone → Haft, Handschellen zurück. Transport-Timeout 60 s → Fesseln gelöst, Strafe bleibt. Andere Häftlinge können in 3 s befreien. Nach der Haft 20 s Schonfrist, um die Haftzone zu verlassen.
- Kurze Haft und Einzelhaft nutzen in Phase 1 dieselbe Zelle mit unterschiedlicher Dauer (Platzhalter). Die Haftzellentür schließt, solange jemand in Haft ist und kein Transport ankommt.

## D-025 · Hinrichtung als Platzhalter-Sequenz (PEN-03)

- 0 Leben → `ExecutionPending` (endgültig) → globale Phase `ExecutionSequence` für 6 s: Uhr pausiert, Simulation eingefroren, alle Anfragen abgelehnt (Phase ≠ Playing), alle Kameras zeigen den Hinrichtungsraum, Textanzeige ohne Flackern. Danach `Eliminated`, Figur entfernt, Mensch wird Zuschauer. Mehrere gleichzeitige Fälle werden gebündelt.
- **Abweichung vom GDD (bewusst, Platzhalter):** kein physischer Transport zum Stuhl. Die Figur wird zu Sequenzbeginn auf den Stuhl gesetzt.

## D-026 · Zwei Fluchtwege (ESC-01..05)

- ESC_VENT (Solo): blaue Wartungsmarke (verboten für Häftlinge) finden, an der Wartungsklappe 5 s einsetzen → Klappe offen für alle. Tunnel nur geduckt passierbar. Wärter können 90 s sperren, danach ist die Klappe wieder offen. Zwei Marken pro Runde auf 6 möglichen Positionen (per Seed).
- ESC_COOP: Schalter A (Werkstatt) und B (Kantine) innerhalb von 3 s abschließen (je 4 s) → Hoftor 20 s offen. Wärter setzen an der Sicherheitskonsole zurück (60 s Sperre). Erneute Kooperation danach möglich.
- Keine Nutzungsgrenze. Exit-Trigger: Host prüft Rolle, Status, Fesselung und Routenstatus im selben Tick. Entkommene Figuren verschwinden wie entkommene NPCs.

## D-027 · NPC-Director mit Laufzeit-NavMesh (NPC-01..03)

- Navigationsdaten werden beim Rundenstart aus den Kollidern gebaut (`UnityEngine.AI.NavMeshBuilder`, kein Zusatzpaket). NPCs bewegen sich über denselben Motor wie Menschen (Pfadecken → Eingabe). Aufgaben über dieselbe Interaktions-API inklusive Belegung (`Busy`).
- Persönlichkeiten (regelkonform, faul, nervös, rebellisch, kleptoman, ausbruchswillig) mit gewichteten Wahrscheinlichkeiten. Höchstens etwa ein Viertel problematische NPCs. Zufällige Startverzögerung je Phase gegen Gleichschritt.
- NPCs kennen keine Spieleridentitäten. Der Director liest nur Laufzeitdaten der eigenen Figur, Zonen, Aufgabenpunkte und öffentliche Weltobjekte.
- Kleptomane NPCs heben Gegenstände (auch Marken) auf und legen sie nach 30–90 s wieder ab. Ausbruchswillige NPCs nutzen eine offene Route. NPC-Fluchten zählen nicht zum Ergebnis.

## D-028 · NPC-Zahl aus GDD-Tabelle

- `LobbyConfig.npcInmatesOverride = -1` nutzt die Tabelle (15 bei 4 Spielern). Das entspricht der Obergrenze von „10–15 NPCs“ in der Phase-1-Beschreibung.

## D-029 · Entwicklungs-Solo-Lobby und Testhilfen

- `LobbySettings.DevAllowSolo` (nur Development/Editor) erlaubt eine Runde mit nur dem Host gegen NPCs. Sie wird nur in automatisierten Tests aktiviert.
- `ServerMatch.DebugSetActiveElapsed`, `DebugTeleport`, `DebugHoldNpc` arbeiten nur bei `Debug.isDebugBuild`. Die Bots nutzen dagegen nur die normale Client-API.
- `-ppStartLives` (Host, nur Development) setzt die Startleben für das Ausscheiden-Szenario.

## D-030 · Komponenten in eigenen Dateien

- Unity serialisiert MonoBehaviours nur, wenn Datei- und Klassenname übereinstimmen. Weltkomponenten liegen deshalb je in einer Datei (`ZoneVolume`, `ExitTrigger`, `ItemAnchor`, `NpcSpot`, `SceneAnchors`, `DoorNet`, `WorldItem`).

# Phase 2 (Vertical Slice, MVP B)

## D-031 · Low-Poly-Grafik aus Synty POLYGON Generic (ART-01, MAP-01)

- Auftraggeberentscheidung: Synty-Assets. Genutzt wird nur der intakte Baukasten `Assets/Synty/PolygonGeneric` (Wände, Böden, Decken, Türen, Requisiten, Figuren). Von `PolygonMapsPrison` sind nur 2 von 73 Prefabs ohne fehlende Basispakete nutzbar; der Rest wird erst verwendet, wenn die Basispakete importiert sind.
- Synty-Dateien werden nie verändert. Abweichende Materialien (Boden-Triplanar mit Beton/Erde) sind projekteigene Kopien unter `Content/Materials`.
- Die Karte wird vom Editor-Builder (`PrototypeBuilder.SyntyPrison.cs`) im 2,5-m-Raster erzeugt. Spiellogik (Zonen, Türen, Interaktionspunkte, Ausgänge) bleibt in eigenen Komponenten; Synty-Requisiten sind nur Optik. Jeder Interaktionspunkt mit Synty-Optik bekommt eine kleine Statusleuchte, damit Zustände lesbar bleiben.
- Grundriss: Gebäude 50 × 35 m (Kantine, Werkstatt, Duschen, Krankenstation, Halle, 24 Zellen in zwei Reihen, Sicherheitsbüro, Haftzelle, Hinrichtungsraum), ummauerter Hof 30 × 45 m mit Appellfläche und zwei Türmen, Wartungshof, zwei Pferche hinter Hoftor und Haupttor, Lüftungstunnel.
- Neue Zone `Infirmary` (Krankenstation), erlaubt wie die Duschen.

## D-032 · Figuren: ein Synty-Modellpool, prozedurale Animation (ART-01, CHR-01)

- Alle Figuren nutzen ein Prefab (`ActorLook`), Häftlinge die Synty-Overall-Körper (männlich/weiblich), Wärter nur `Business_Male` mit Mütze und Headset. Wärter sind über Kleidung erkennbar, Mensch und NPC sind nicht unterscheidbar (gleicher Pool, gleiche Animation).
- Keine Animator-Controller aus Fremdpaketen: Gehen, Stehen, Ducken, Fesselung und Bewusstlosigkeit werden über `HumanPoseHandler`-Muskeln erzeugt (`ProceduralHumanoid`). Bewusstlos = Figur kippt um (einfacher Ragdoll-Ersatz).

## D-033 · Vorgebackene NavMesh

- Synty-Meshes sind nicht CPU-lesbar. Der Laufzeit-Bau aus D-027 funktioniert damit nur im Editor (Fehlermeldung „does not allow read access … not in player“). Der Builder backt die NavMesh deshalb im Editor als Asset (`Content/Balance/Prison_NavMesh.asset`) und legt eine `PrebakedNavMesh`-Komponente in die Szene. Laufzeit-Bau bleibt Rückfall für Karten ohne Asset.
- Agent-Typ 0 mit überschriebenen Maßen (Radius 0,35 m, Höhe 1,0 m), damit gebackene Daten sitzungsübergreifend gültig sind.

## D-034 · Routen-Teilmenge pro Runde (GEN-01, ESC-06/07)

- Vier Routen: Lüftung (Solo, blaue Marke), Kooperation (zwei Schalter), Wartungstor (Solo, rote Marke an der Wartungsstation), Haupttor (Solo, zwei angekündigte Lieferfenster in Arbeitszeit und Freizeit, je höchstens 40 s).
- `RoutePlanner.Select(seed, Spieler)`: bis 4 Spieler 2–3 Routen, bis 8 Spieler 3–4, darüber 4. Immer mindestens ein Solo-Weg. Nicht gewählte Routen sind `Unavailable`: keine Marken in der Welt, Stationen „außer Betrieb“, Tore bleiben zu.
- Hinweise: Aushänge an drei Stellen nennen nur aktive Routen. Durchsage 20 s vor jedem Torfenster.
- Wärter blockieren: Lüftung und Wartungstor 90 s sperren, Kooperation zurücksetzen, Haupttor nur für das aktuelle Fenster schließen.
- `ServerMatch.DevForcedRoutes` und `DevDisableEvents` nur für Tests.

## D-035 · Akten mit echten Hinweisen und harmlosen Fehlern (INV-01)

- `RecordGenerator` erzeugt pro Seed Akten aller Häftlinge und eine Belegungsliste. Ein echter Hinweis besteht nur, wenn beide Quellen zusammenpassen: Akte mit Bemerkung „Aufnahme ohne Vorlauf“ und Register-Status „Akte nachgereicht“. Er betrifft nur Menschen; in 35 % der Runden gibt es keinen.
- Harmlose Halbtreffer (nur eine der beiden Angaben) und Tippfehler betreffen NPCs, damit der Hinweis nicht allein reicht.
- Hinweise auf Menschen kennt nur der Host (`HostAnomalies`). Der Client bekommt Akten ohne Menschen-Kennzeichen; ein Test prüft das.

## D-036 · Kameras und Kamerabeweis (GRD-02, EVD-01)

- Fünf feste Kameras (Korridor West/Ost, Hof, Kantine, Zellengang), Sichtfeld 70°, Reichweite 24 m, Sichtlinie per Raycast. Keine vollständige Abdeckung.
- Ein Wärter am Kameramonitor sieht eine Kamera zur Zeit (lokales Render-Target, umschalten, schließen). Nur solange er zuschaut und in Reichweite des Terminals bleibt, erzeugt die Kamera Beweise (`EvidenceKind.Camera`).
- Ereignisse „Kamera defekt“ und „Stromausfall“ schalten Bilder ab („Kein Signal“).

## D-037 · Kampfwerte (CMB-01)

- Reichweite 1,9 m, Ziel muss im 70°-Kegel vor dem Angreifer stehen. Schlag (alle) 1 s Cooldown, 3 Schläge in 8 s → Knockout. Schlagstock (nur Wärter) 4 s Cooldown, sofort Knockout. Schubsen ohne Schaden, nur Rückstoß.
- Knockout 3,5 s (GDD: 2–5 s), danach 3 s Schutz gegen erneuten Knockout. Bewusstlose lassen einen zufälligen Gegenstand fallen und können nichts tun.
- Angriff eines Häftlings auf einen Wärter ist ein Verstoß (`AssaultGuard`, 2 Leben, Einzelhaft 45 s); der angegriffene Wärter gilt als Beobachter. NPCs schlagen mit 40 % zurück.

## D-038 · Geben, Stehlen, Verstecken (ITM-01)

- Geben: aktiver Slot an einen Häftling in Reichweite (Mensch oder NPC), Empfänger braucht freien Slot.
- Stehlen: nur von hinten (Winkel ≥ 110° zur Blickrichtung des Opfers), 2 s Kanal, zufälliger Gegenstand. Diebstahl ist Verstoß `Theft` (1 Leben, 20 s Haft) und wird nur Beweis, wenn ein Wärter oder eine beobachtete Kamera den Dieb sieht.
- Verstecke: Kartons, Fässer, Kisten, Säcke. Versteckte Gegenstände gehören niemandem, eine Durchsuchung findet sie nicht, jeder Häftling kann sie herausnehmen.

## D-039 · Alarm und kleine Ereignisse (GRD-03, EVT-01)

- Alarm: 30 s Sirene und rote Lichter, 120 s Cooldown, kein Stapeln, keine Strafe, kein Lockdown. NPCs gehen in die Zellen, rebellische ignorieren das zu 40 %.
- Ereignisse pro Runde: höchstens 3, mindestens 75 s Abstand, nicht in den letzten 60 s, keine Dopplung, 15 % Runden ohne Ereignis. Arten: Kamera defekt, verstopfte Toilette (Reparatur im Duschraum), Fehlalarm, lokaler Stromausfall (Sicherungskasten). Wärter sehen die Störung als Aufgabe.

## D-040 · Eigener Voice-Chat über Netcode (COM-01, SPC-01)

- Auftraggeberentscheidung: eigener Voice-Chat. Push-to-Talk V, M schaltet stumm. Mikrofon 16 kHz → 8 kHz, G.711 µ-law, 20-ms-Rahmen (160 Byte), unzuverlässiger Kanal.
- Der Client schickt Rahmen nur an den Host. Der Host bestimmt den Kanal aus der Rolle (Lobby, Häftlinge, Wärter, Zuschauer) und leitet nur an Verbindungen im selben Kanal weiter. Entkommene und Ausgeschiedene wechseln automatisch zu den Zuschauern.
- Wiedergabe 2D, nicht räumlich: Stimmen sind kein Figurengeräusch und verraten keine Position oder Figur.
- Die Anzeige nennt nur die Anzahl sprechender Stimmen, keine Namen. Austauschbar durch Vivox oder Steam Voice.

## D-041 · Steamworks.NET und Steam-Transport (LOB-02, TEC-01)

- Auftraggeberentscheidung: Steamworks.NET 2025.165.0 per Git-URL, Test-App-ID 480 (`steam_appid.txt`). Steam-Lobby öffentlich oder nur Freunde, Lobby-Liste, Beitritt per Code, Einladung über das Overlay.
- Transport: `SteamNetworkingSocketsTransport` aus dem Community-Repository (MIT, unverändert, Lizenz beiliegend) als eigene Assembly. Direkt-IP über Unity Transport bleibt für Entwicklung und Tests.
- Ohne laufenden Steam-Client schlägt die Initialisierung kontrolliert fehl, das Menü zeigt nur Direkt-IP.

## D-042 · Prozedurale Platzhalter-Sounds (AUD-01)

- `SoundBoard` erzeugt beim Start alle Klänge per Code (Schritte, Tür, Schlag, Knockout, Sirene, Gong, Hinrichtung). Keine Fremd-Audiodateien, keine Hintergrundmusik im Spiel.
- Schritte klingen für alle Figuren gleich (leiser beim Ducken), damit Geräusche keine Menschen verraten.

## D-043 · Neue Spieler-Eingaben

- Linke Maustaste: Schlag (Häftling) bzw. Schlagstock (Wärter). Rechte Maustaste: Schubsen. F: Stehlen. E ist kontextabhängig: am Versteck verstecken (aktiver Slot belegt) oder herausnehmen, bei einem Häftling geben (aktiver Slot belegt), sonst wie bisher.

## D-044 · Tests unter Netzbedingungen mit dem Multiplayer-Tools-Simulator (NET-01..04)

- `UnityTransport.DebugSimulator` ist in NGO 2.14 wirkungslos. Ersatz: `com.unity.multiplayer.tools` 2.2.12, Komponente `NetworkSimulator`, gesetzt über `-ppNetSim <Latenz ms> <Jitter ms> <Verlust %>`.
- NGO baut die Simulator-Stufe nur mit dem Scripting-Define `UNITY_MP_TOOLS_NETSIM_IMPLEMENTATION_ENABLED` in die Pipeline. Es ist für Standalone gesetzt. Ohne Parameter wirkt die Stufe nicht, **vor einem Release-Build muss das Define trotzdem entfernt werden**.
- Nachweis im Bericht über die gemessene RTT der Clients.

## D-045 · Spielbare Blockwelt statt Synty-Optik (ART-01, MAP-02, UI-01)

- Auftraggeberentscheidung (2026-12-09): Das Spiel soll spielbar sein, ohne Assets, nur mit farbigen Blöcken.
- Karte (`PrototypeBuilder.BlockPrison.cs`, ersetzt `PrototypeBuilder.SyntyPrison.cs`) mit unverändertem Grundriss, damit NPC-Punkte, Anker, Bot-Routen und Tests gültig bleiben. Jeder Raum hat eine eigene Bodenfarbe. Keine Decken, damit Innenräume hell und lesbar bleiben. Wände, Möbel, Türen und Interaktionspunkte sind Würfel.
- Figuren sind Blockfiguren (Beine, Rumpf, Arme, Kopf, Visier für die Blickrichtung, Mütze nur bei Wärtern). Häftlinge orange, Wärter blau, Hautton aus dem Aussehen. Menschen und NPCs nutzen denselben Code. Bewusstlose Figuren kippen um. `ActorLook` und `ProceduralHumanoid` entfernt.
- Orientierung: `RoomSign` (Raumschilder über Durchgängen und in Räumen, Zellennummern, kleine Beschriftungen an Interaktionspunkten). Das HUD zeichnet sie nur bei Sichtkontakt.
- Pflicht-Wegpunkt: Der Host schickt im privaten `SelfStatus` das Ziel der aktuellen Routinepflicht mit (`DutyTask` oder `DutyZone`). Das HUD zeigt dorthin. Laut UI-01/ESC-06 gibt es keinen Marker zu Ausgängen, Routen oder anderen Figuren und keine Minimap. Protokoll `pp-blocks-1`.
- Rollen-Einführung: 25 s zu Rundenbeginn, danach mit H ein- und ausblendbar (GDD 14 PROPOSAL „kurze kontextsensitive Erklärungen“).
- Testbuilds: Der Host kann in der Lobby die Rundenlänge wählen (8/15/25 Min, nur mit `DevAllowShortRounds`).
