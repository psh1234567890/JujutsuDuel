using UnityEngine;

namespace JujutsuDuel.Prototype
{
    internal enum AkaAimStatus : byte
    {
        None,
        Chanting,
        Ready,
        Aiming
    }

    internal static class CombatAimCue
    {
        private static GUIStyle label;

        internal static string Text(bool focusWindow, AkaAimStatus aka, bool domainCasting = false,
            bool aoHolding = false, bool aoReady = false, bool korean = true)
        {
            if (focusWindow) return korean ? "흑섬 · 지금 우클릭" : "Black Flash · Right-click now";
            if (domainCasting) return korean ? "영역전개 · 전개 중" : "Domain Expansion · Casting";
            return aka switch
            {
                AkaAimStatus.Chanting => korean ? "아카 · 영창 중" : "Red · Chanting",
                AkaAimStatus.Ready => korean ? "아카 · E 발사 가능" : "Red · E to fire",
                AkaAimStatus.Aiming => korean ? "아카 · 조준 중" : "Red · Aiming",
                _ when !aoHolding => null,
                _ when aoReady => korean ? "아오 · Q 발사 가능" : "Blue · Q to fire",
                _ => korean ? "아오 · 영창 중" : "Blue · Chanting"
            };
        }

        internal static void Draw(Camera view, bool focusWindow, AkaAimStatus aka,
            bool domainCasting, bool aoHolding, bool aoReady, bool korean = true)
        {
            string cue = Text(focusWindow, aka, domainCasting, aoHolding, aoReady, korean);
            if (cue == null) return;

            label ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 16,
                wordWrap = false,
                clipping = TextClipping.Overflow,
                font = DuelGuiLanguage.KoreanFont,
                padding = new RectOffset(10, 10, 4, 4),
                normal = { textColor = Color.white }
            };
            var content = new GUIContent(cue);
            float width = Mathf.Max(190f, label.CalcSize(content).x + 8f);
            float height = Mathf.Max(34f, label.CalcHeight(content, width));
            Vector2 center = view.pixelRect.center;
            var area = new Rect(center.x - width * .5f, Screen.height - center.y + 20f, width, height);
            GUI.DrawTexture(area, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                new Color(.06f, .07f, .09f, .86f), 0f, 4f);
            GUI.Label(area, content, label);
        }
    }

    internal static class SummonOcclusionCue
    {
        private const float MaximumOccluderDistance = 6f;
        private static readonly Color Ink = new Color(.035f, .055f, .09f, .94f);
        private static GUIStyle caption;

        internal static Vector3 Chest(Vector3 feet) => feet + Vector3.up * 1.5f;

        internal static bool IsOccluding(Vector3 eye, Vector3 target, Bounds body)
        {
            Vector3 delta = target - eye;
            float length = delta.magnitude;
            if (length <= .01f) return false;
            if (body.Contains(eye)) return true;
            return body.IntersectRay(new Ray(eye, delta / length), out float distance)
                && distance < length && distance <= MaximumOccluderDistance;
        }

        internal static bool TryLayout(Camera camera, Vector3 actor, Vector3 opponent, out Vector2 point)
        {
            point = default;
            Vector3 chest = Chest(opponent);
            Vector3 head = camera.WorldToScreenPoint(chest + Vector3.up * .65f);
            Rect viewport = camera.pixelRect;
            if (viewport.width < 84f || viewport.height < 46f
                || head.z <= 0f || !viewport.Contains((Vector2)head)
                || !HasClearSight(camera.transform.position, actor, opponent))
                return false;
            point = new Vector2(Mathf.Clamp(head.x, viewport.xMin + 41f, viewport.xMax - 41f),
                Screen.height - Mathf.Clamp(head.y, viewport.yMin + 22f, viewport.yMax - 22f));
            return true;
        }

        internal static bool HasClearSight(Vector3 eye, Vector3 actor, Vector3 opponent) =>
            DuelCameraOrbit.VisibleOpponent(actor, opponent)
            && !Physics.Linecast(eye, Chest(opponent), CityArena.GeometryMask, QueryTriggerInteraction.Ignore);

        internal static void Draw(Vector2 point, bool opponentIsGojo, bool korean = false)
        {
            caption ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                font = DuelGuiLanguage.KoreanFont,
                fontSize = 12,
                normal = { textColor = Color.white }
            };
            Color accent = opponentIsGojo ? new Color(.49f, .79f, 1f) : new Color(1f, .59f, .48f);
            var chip = new Rect(point.x - 39f, point.y - 20f, 78f, 20f);
            GUI.DrawTexture(chip, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Ink, 0f, 4f);
            GUI.DrawTexture(new Rect(point.x - 4f, point.y, 8f, 2f), Texture2D.whiteTexture,
                ScaleMode.StretchToFill, true, 0f, accent, 0f, 1f);
            string name = opponentIsGojo ? "GOJO" : "SUKUNA";
            GUI.Label(chip, korean ? KoreanGameText.Name(name) : name, caption);
        }
    }

    // Shared presentation-only off-screen cue. No camera rotation or targeting.
    internal static class AerialOpponentCue
    {
        private static GUIStyle caption;
        private static readonly Color Ink = new Color(.035f, .055f, .09f, .91f);
        private static readonly Color Accent = new Color(.60f, .85f, 1f);

        internal static bool TryLayout(Rect viewport, Vector3 projected, Vector3 relative,
            out Vector2 anchor, out Vector2 direction)
        {
            anchor = direction = Vector2.zero;
            if (viewport.width < 320f || viewport.height < 240f) return false;
            if (projected.z > 0f && viewport.Contains((Vector2)projected)) return false;
            // Rear projections invert at the camera plane. Work in camera space
            // instead; a directly rearward target gets the bottom cue.
            Vector2 delta = projected.z > .001f
                ? (Vector2)projected - viewport.center
                : new Vector2(relative.x, relative.y);
            if (delta.sqrMagnitude < .000001f) delta = Vector2.down;
            direction = delta.normalized;
            // Reserve upper corners for the room/technique HUD and lower
            // corners for vitals. Keep one compact cue inside the safe lanes.
            float halfWidth = viewport.width * .36f;
            float halfHeight = viewport.height * .21f;
            float t = Mathf.Min(halfWidth / Mathf.Max(.0001f, Mathf.Abs(direction.x)),
                halfHeight / Mathf.Max(.0001f, Mathf.Abs(direction.y)));
            anchor = viewport.center + direction * t;
            return true;
        }

        internal static string DistanceText(Vector3 actor, Vector3 opponent, bool korean = false)
        {
            int distance = Mathf.RoundToInt(Vector3.Distance(actor, opponent));
            float height = opponent.y - actor.y;
            int meters = Mathf.RoundToInt(Mathf.Abs(height));
            string altitude = korean
                ? meters <= 1 ? "같은 높이" : (height > 0f ? "위 " : "아래 ") + meters + "m"
                : meters <= 1 ? "LEVEL" : (height > 0f ? "UP " : "DOWN ") + meters + "m";
            return distance + "m  |  " + altitude;
        }

        internal static bool CanShow(Vector3 actor, Vector3 opponent, bool airborne)
            => airborne && DuelCameraOrbit.VisibleOpponent(actor, opponent);

        internal static void Draw(Camera view, Vector3 actor, Vector3 opponent, bool korean = false)
        {
            if (view == null || Event.current.type != EventType.Repaint) return;
            Vector3 chest = opponent + Vector3.up * 1.5f;
            Vector3 screen = view.WorldToScreenPoint(chest);
            Vector3 relative = view.transform.InverseTransformPoint(chest);
            if (!TryLayout(view.pixelRect, screen, relative, out Vector2 point, out Vector2 direction)) return;
            if (!CanShow(actor, opponent, PlayerMotor.IsAboveSurface(actor) ||
                PlayerMotor.IsAboveSurface(opponent))) return;
            if (Physics.Linecast(view.transform.position, chest, CityArena.GeometryMask,
                QueryTriggerInteraction.Ignore)) return;
            float scale = Mathf.Clamp(Mathf.Min(view.pixelWidth / 1280f, view.pixelHeight / 720f), .65f, 1.5f);
            point.y = Screen.height - point.y;
            direction.y = -direction.y;
            var rect = new Rect(point.x - 76f * scale, point.y - 20f * scale,
                152f * scale, 40f * scale);
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true,
                0f, Ink, 0f, 5f * scale);
            // A rotated three-stroke chevron works without Unicode font glyphs.
            Vector2 arrow = new Vector2(rect.x + 17f * scale, point.y);
            Matrix4x4 original = GUI.matrix;
            Color originalColor = GUI.color;
            try
            {
                GUI.color = Accent;
                GUIUtility.RotateAroundPivot(Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg, arrow);
                GUI.DrawTexture(new Rect(arrow.x - 7f * scale, arrow.y - 1f * scale, 14f * scale, 2f * scale),
                    Texture2D.whiteTexture);
            }
            finally { GUI.matrix = original; GUI.color = originalColor; }
            // Draw two diagonal arrowhead strokes in screen coordinates.
            Vector2 tip = arrow + direction * 7f * scale;
            Vector2 normal = new Vector2(-direction.y, direction.x);
            DrawLine(tip - direction * 6f * scale + normal * 4f * scale, tip, scale);
            DrawLine(tip - direction * 6f * scale - normal * 4f * scale, tip, scale);
            caption ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontStyle = FontStyle.Bold,
                font = DuelGuiLanguage.KoreanFont,
                normal = { textColor = Color.white }
            };
            caption.fontSize = Mathf.RoundToInt(12f * scale);
            GUI.Label(new Rect(rect.x + 30f * scale, rect.y, rect.width - 32f * scale, rect.height),
                DistanceText(actor, opponent, korean) + (relative.z <= 0f ? korean ? "\n뒤쪽" : "\nREAR" : ""), caption);
        }

        private static void DrawLine(Vector2 a, Vector2 b, float scale)
        {
            Matrix4x4 original = GUI.matrix;
            Color old = GUI.color;
            try
            {
                GUI.color = Accent;
                Vector2 delta = b - a;
                GUIUtility.RotateAroundPivot(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, a);
                GUI.DrawTexture(new Rect(a.x, a.y - scale, delta.magnitude, 2f * scale),
                    Texture2D.whiteTexture);
            }
            finally { GUI.matrix = original; GUI.color = old; }
        }
    }
}
