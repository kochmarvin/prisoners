using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Infrastructure.Networking;
using ProjectPrison.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectPrison.Presentation.HUD
{
    /// <summary>
    /// Orientation aids: room and object signs, a marker for the own routine duty and a short role briefing (H).
    /// The duty marker only points at the routine step the host sent privately (task point or zone); it never shows
    /// exits, routes or other actors (UI-01, ESC-06).
    /// </summary>
    public sealed partial class GameUi
    {
        private const float BriefingSeconds = 25f;

        private bool _helpOpen;
        private int _briefedRound;
        private float _briefingUntil;
        private GUIStyle _signLarge, _signSmall, _marker, _help;

        private void Update()
        {
            UpdateMenus();
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.hKey.wasPressedThisFrame)
            {
                _helpOpen = !_helpOpen;
                _briefingUntil = 0f;
            }
        }

        private void DrawGuidance(NetSession session)
        {
            EnsureGuidanceStyles();
            var client = session.Client;
            if (client.HasActiveBinding && _briefedRound != client.Match.RoundId)
            {
                _briefedRound = client.Match.RoundId;
                _briefingUntil = Time.unscaledTime + BriefingSeconds;
            }
            DrawSigns();
            if (client.HasActiveBinding) DrawDutyMarker(client.Self);
            if (_helpOpen || Time.unscaledTime < _briefingUntil) DrawHelp(client.MyRole);
        }

        // ---------------------------------------------------------------- signs

        private void DrawSigns()
        {
            var cam = Camera.main;
            if (cam == null || Event.current.type != EventType.Repaint) return;
            var camPos = cam.transform.position;
            var forward = cam.transform.forward;
            var previous = GUI.color;
            foreach (var sign in RoomSign.All)
            {
                var pos = sign.transform.position;
                var to = pos - camPos;
                var distance = to.magnitude;
                if (distance > sign.range || Vector3.Dot(to, forward) <= 0f) continue;
                if (Physics.Linecast(camPos, pos, out var hit, ~0, QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<ActorNet>() == null
                    && (hit.point - pos).sqrMagnitude > 0.04f) continue;
                var screen = ToGui(cam.WorldToScreenPoint(pos));
                var style = sign.large ? _signLarge : _signSmall;
                var content = new GUIContent(sign.text);
                var size = style.CalcSize(content);
                var rect = new Rect(screen.x - size.x * 0.5f - 6f, screen.y - size.y * 0.5f, size.x + 12f, size.y);
                var fade = Mathf.Clamp01((sign.range - distance) / (sign.range * 0.3f));
                GUI.color = new Color(sign.color.r, sign.color.g, sign.color.b, 0.85f * fade);
                GUI.DrawTexture(rect, Texture2D.whiteTexture);
                var dark = sign.color.r * 0.3f + sign.color.g * 0.59f + sign.color.b * 0.11f < 0.5f;
                GUI.color = dark ? new Color(1f, 1f, 1f, fade) : new Color(0f, 0f, 0f, fade);
                GUI.Label(rect, content, style);
            }
            GUI.color = previous;
        }

        // ---------------------------------------------------------------- duty marker

        private void DrawDutyMarker(SelfStatus self)
        {
            var cam = Camera.main;
            var own = player != null ? player.OwnActor : null;
            if (cam == null || own == null || !TryDutyTarget(self, own.transform.position, out var target)) return;

            var flat = target - own.transform.position;
            flat.y = 0f;
            var distance = flat.magnitude;
            if (distance < 1.5f) return;

            const float marginX = 90f, marginY = 60f;
            var raw = cam.WorldToScreenPoint(target);
            var screen = ToGui(raw);
            var x = screen.x;
            var y = screen.y;
            var behind = raw.z < 0f;
            var arrow = string.Empty;
            if (behind || x < marginX || x > W - marginX || y < marginY || y > H - marginY)
            {
                // Off screen or behind: pin to the left or right edge on the side the target lies.
                var local = cam.transform.InverseTransformPoint(target);
                var right = local.x >= 0f;
                x = right ? W - marginX : marginX;
                y = behind ? H * 0.5f : Mathf.Clamp(y, marginY, H - marginY);
                arrow = right ? " ▸" : "◂ ";
            }

            var previous = GUI.color;
            GUI.color = new Color(1f, 0.85f, 0.1f);
            GUI.Label(new Rect(x - 60f, y - 22f, 120f, 26f), arrow.StartsWith("◂") ? arrow + "◆" : "◆" + arrow, _marker);
            GUI.Label(new Rect(x - 80f, y + 2f, 160f, 20f), $"Pflicht · {Mathf.RoundToInt(distance)} m", _marker);
            GUI.color = previous;
        }

        /// <summary>Resolves the private duty to a world position: the nearest matching task point, else the zone centre.</summary>
        private static bool TryDutyTarget(SelfStatus self, Vector3 from, out Vector3 target)
        {
            target = default;
            var best = float.MaxValue;
            if (self.DutyTask != TaskKind.None)
            {
                foreach (var point in Interactable.All)
                {
                    if (point.Task != self.DutyTask || (self.DutyTask == TaskKind.MakeBed && point.CellIndex != self.Cell)) continue;
                    var d = (point.transform.position - from).sqrMagnitude;
                    if (d < best)
                    {
                        best = d;
                        target = point.transform.position + Vector3.up * 0.6f;
                    }
                }
                return best < float.MaxValue;
            }
            if (self.DutyZone == ZoneKind.None) return false;
            foreach (var zone in ZoneVolume.All)
            {
                if (zone.kind != self.DutyZone || (self.DutyZone == ZoneKind.Cell && zone.cellIndex != self.Cell)) continue;
                var bounds = zone.Bounds;
                if (bounds.Contains(new Vector3(from.x, bounds.center.y, from.z))) return false;
                var d = (bounds.center - from).sqrMagnitude;
                if (d < best)
                {
                    best = d;
                    target = new Vector3(bounds.center.x, 1.2f, bounds.center.z);
                }
            }
            return best < float.MaxValue;
        }

        // ---------------------------------------------------------------- briefing

        private void DrawHelp(Role role)
        {
            string title, body;
            if (role == Role.Guard)
            {
                title = "Du bist WÄRTER (blau, mit Mütze)";
                body =
                    "Ziel: Kein Spieler-Häftling darf ausbrechen.\n" +
                    "• Unter den orangen Häftlingen sind NPCs und echte Spieler. Achte darauf, wer sich anders verhält.\n" +
                    "• [E] auf einen Häftling: Kontrolle – durchsuchen und Verstöße bestrafen.\n" +
                    "• Deine Pflicht steht oben links, der gelbe ◆ zeigt den Weg dorthin.\n" +
                    "• Sicherheitsbüro: Aktencomputer, Kameramonitor, Torsteuerung, Alarmknopf.\n" +
                    "• An Wartungsklappe, Wartungsstation und Torsteuerung kannst du Fluchtwege sperren.";
            }
            else
            {
                title = "Du bist HÄFTLING (orange)";
                body =
                    "Ziel: aus dem Gefängnis ausbrechen.\n" +
                    "• Du siehst aus wie die NPC-Häftlinge. Der Wärter weiß nicht, wer du bist – fall nicht auf.\n" +
                    "• Erledige deine Pflicht (oben links, gelber ◆), sonst wirkst du verdächtig.\n" +
                    "• Lies die gelben AUSHÄNGE: Sie verraten, welche Fluchtwege diese Runde funktionieren.\n" +
                    "• Blaue und rote Marken liegen irgendwo herum: [E] aufheben, in Verstecken ablegen.\n" +
                    "• Verstöße kosten Strafleben. Bei 0 folgt der elektrische Stuhl.";
            }
            const string controls = "WASD laufen · Shift sprinten · Strg ducken · Leertaste springen · E benutzen · F stehlen · G ablegen\n" +
                                    "1–5 Inventar · Linksklick schlagen · Rechtsklick schubsen · V Funk · Tab Tagesplan · Esc Menü · H Hilfe";
            var width = Mathf.Min(640f, W - 40f);
            var rect = new Rect(W / 2f - width / 2f, 130f, width, 250f);
            var previous = GUI.color;
            GUI.color = new Color(0.05f, 0.06f, 0.08f, 0.92f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
            GUI.Label(new Rect(rect.x + 14f, rect.y + 8f, rect.width - 28f, 26f), title, _big);
            GUI.Label(new Rect(rect.x + 14f, rect.y + 40f, rect.width - 28f, 140f), body, _help);
            GUI.Label(new Rect(rect.x + 14f, rect.y + 180f, rect.width - 28f, 40f), controls, _small);
            GUI.Label(new Rect(rect.x + 14f, rect.y + 222f, rect.width - 28f, 20f), "[H] schließen / wieder öffnen", _small);
        }

        private void EnsureGuidanceStyles()
        {
            if (_signLarge != null) return;
            _signLarge = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 17, fontStyle = FontStyle.Bold };
            _signLarge.normal.textColor = Color.white;
            _signSmall = new GUIStyle(_signLarge) { fontSize = 12 };
            _marker = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 18, fontStyle = FontStyle.Bold };
            _marker.normal.textColor = Color.white;
            _help = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true };
        }
    }
}
