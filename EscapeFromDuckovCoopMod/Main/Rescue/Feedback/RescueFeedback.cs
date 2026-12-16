using TMPro;
using UnityEngine.UI;
using static EscapeFromDuckovCoopMod.CoopModeCard;
using Object = UnityEngine.Object;

namespace EscapeFromDuckovCoopMod;

internal static class RescueFeedback
{
    private static readonly Dictionary<string, RescueDial> Markers = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<(RectTransform row, CanvasGroup fade, float time)> Notices = new();
    private static readonly Color Panel = new Color32(15, 22, 28, 205);
    private static Canvas _canvas;
    private static RescueDial _dial;
    private static bool Chinese => CoopLocalization.GetCurrentLanguage() == "zh-CN";

    private static Canvas Overlay()
    {
        if (_canvas) return _canvas;
        var go = new GameObject("RescueHUD", typeof(Canvas), typeof(CanvasScaler));
        Object.DontDestroyOnLoad(go);
        _canvas = go.GetComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 2400;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;
        return _canvas;
    }

    internal static void Local(bool down, bool expired, float remainingSeconds)
    {
        if (Notices.Count > 0) UpdateNotices();
        RescueAudio.FollowListener();
        RescueImpact.Critical(_canvas, down && !expired ? remainingSeconds : 0);
        if (!down || expired)
        {
            if (_dial && _dial.gameObject.activeSelf) _dial.gameObject.SetActive(false);
            return;
        }

        if (!_dial)
        {
            _dial = Dial("BleedOut", 102);
            var rect = _dial.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 0);
            rect.anchoredPosition = new Vector2(0, 230);
            var prompt = Box("GiveUp", rect, new Vector2(204, 36), new Vector2(0, -69), Panel);
            var keyX = Chinese ? -37 : -20;
            var key = Box("Key", prompt, new Vector2(24, 24), new Vector2(keyX, 0), Color.white);
            Label(key, "C", 17, Color.black, 24, 0);
            Label(prompt, Chinese ? "按" : "Press", 19, Color.white, 60, keyX - (Chinese ? 33 : 44));
            Label(prompt, Chinese ? "放弃挣扎" : "to give up", 19, Color.white, 102, keyX + 63);
        }
        if (!_dial.gameObject.activeSelf) _dial.gameObject.SetActive(true);
        _dial.SetTime(remainingSeconds, false);
    }

    internal static void Mark(string id, CharacterMainControl actor, bool down, bool expired, float remainingSeconds)
    {
        if (string.IsNullOrEmpty(id)) return;
        if (!actor || (!down && !expired))
        {
            if (Markers.Remove(id, out var old) && old) Object.Destroy(old.gameObject);
            return;
        }
        if (!Markers.TryGetValue(id, out var marker) || !marker)
            Markers[id] = marker = Dial("RescueMarker", 56);
        var camera = GameCamera.Instance ? GameCamera.Instance.renderCamera : null;
        var point = camera ? camera.WorldToScreenPoint(actor.transform.position + Vector3.up * 1.4f) : Vector3.back;
        var visible = actor.gameObject.activeInHierarchy && point.z > 0;
        if (marker.gameObject.activeSelf != visible) marker.gameObject.SetActive(visible);
        if (!visible) return;
        marker.rectTransform.position = new Vector3(point.x, point.y + 96 * _canvas.scaleFactor, 0);
        marker.SetTime(remainingSeconds, expired);
    }

    internal static void Event(string id, string name, CharacterMainControl actor, bool local, string kind)
    {
        if (kind is "dead" or "revived") Mark(id, actor, false, false, 0);
        if (kind is "down" or "revived") RescueImpact.Play(Overlay().transform, actor, local, kind == "revived");
        else if (local) RescueImpact.Stop();
        if (local)
        {
            RescueAudio.Transition(kind);
            return;
        }

        var (message, tint) = kind switch
        {
            "down" => (Chinese ? "队友倒地" : "Downed", RescueDial.Amber),
            "revived" => (Chinese ? "队友获救" : "Revived", (Color)new Color32(106, 231, 180, 255)),
            "expired" => (Chinese ? "死亡 · 可救" : "Can revive", RescueDial.Critical),
            _ => (Chinese ? "队友阵亡" : "Died", RescueDial.Critical)
        };
        var row = Box("TeamNotice", Overlay().transform, new Vector2(310, 39), Vector2.zero, Panel);
        row.anchorMin = row.anchorMax = row.pivot = new Vector2(0, 1);
        var fade = row.gameObject.AddComponent<CanvasGroup>();
        Label(row, message, 17, tint, 96, -99);
        var symbol = Rect("Pulse", row, new Vector2(32, 32), new Vector2(-34, 0)).gameObject.AddComponent<RescueDial>();
        symbol.raycastTarget = false;
        symbol.color = tint;
        var player = Label(row, name, 18, Color.white, 152, 68);
        player.alignment = TextAlignmentOptions.MidlineLeft;
        player.overflowMode = TextOverflowModes.Ellipsis;
        if (Notices.Count == 4) RemoveNotice(0);
        Notices.Add((row, fade, Time.unscaledTime));
        UpdateNotices();
    }

    private static void UpdateNotices()
    {
        while (Notices.Count > 0 && Time.unscaledTime - Notices[0].time >= 5) RemoveNotice(0);
        for (var i = 0; i < Notices.Count; i++)
        {
            var (row, fade, time) = Notices[i];
            var age = Time.unscaledTime - time;
            fade.alpha = Mathf.SmoothStep(0, 1, age / .18f) * Mathf.Clamp01((5 - age) / .35f);
            row.anchoredPosition = new Vector2(22 - 20 * (1 - fade.alpha), -144 - i * 43);
        }
    }

    private static void RemoveNotice(int index)
    {
        if (Notices[index].row) Object.Destroy(Notices[index].row.gameObject);
        Notices.RemoveAt(index);
    }

    private static RescueDial Dial(string name, float size)
    {
        var dial = Rect(name, Overlay().transform, Vector2.one * size, Vector2.zero).gameObject.AddComponent<RescueDial>();
        dial.raycastTarget = false;
        return dial;
    }

    private static RectTransform Box(string name, Transform parent, Vector2 size, Vector2 position, Color tint)
    {
        var rect = Rect(name, parent, size, position);
        var image = rect.gameObject.AddComponent<Image>();
        MModUI.StyleToggleBoxImage(image, tint);
        image.raycastTarget = false;
        return rect;
    }

    private static TMP_Text Label(Transform parent, string value, int size, Color color, float width, float x)
    {
        var label = Text("Label", parent, value, size, color, new Vector2(width, 28),
            new Vector2(x, 0), TextAlignmentOptions.Midline);
        label.richText = false;
        label.enableWordWrapping = false;
        label.fontStyle = FontStyles.Bold;
        return label;
    }

    internal static void Reset()
    {
        RescueAudio.Reset();
        RescueImpact.Stop();
        if (_canvas)
        {
            _canvas.gameObject.SetActive(false);
            Object.Destroy(_canvas.gameObject);
        }
        _canvas = null;
        _dial = null;
        Markers.Clear();
        Notices.Clear();
    }
}
