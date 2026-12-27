using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>序章冷启动。只呈现自检，实际的记录和来信计时仍由会话系统管理。</summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class PrologueBootView : Graphic, IPointerClickHandler
{
    private const float WarnAt = 2.55f;
    private const float ReadyAt = 4.65f;
    private const float FadeAt = 5.35f;
    private const float FadeDuration = 0.78f;
    private const float TrackWidth = 650f;
    private static readonly Color Ink = new Color32(13, 28, 34, 255);
    private static readonly Color Ivory = new Color32(255, 249, 231, 255);
    private static readonly Color Mint = new Color32(165, 225, 208, 255);
    private static readonly Color Amber = new Color32(255, 191, 122, 255);

    private Image backdrop;
    private RawImage street;
    private CanvasGroup foreground;
    private RectTransform panel;
    private Text title, subtitle, phase, percent, first, second, warning, skip, clock;
    private string warningLine, connecting;
    private Action openMemo;
    private float elapsed, progress;
    private int lastPercent = -1;
    private bool skipping;

    public static PrologueBootView Play(Transform canvas, StageConfigSO stage, ConversationRecord memo, Action onReady)
    {
        var root = Layer<Image>(canvas, "PrologueBoot");
        root.color = Ink;
        var photo = Layer<RawImage>(root.transform, "Window");
        photo.texture = Resources.Load<Texture2D>("UI/Posts/Post_Xiaolin_Rain");
        photo.enabled = photo.texture != null;
        photo.raycastTarget = false;

        var view = Layer<PrologueBootView>(root.transform, "SelfCheck");
        view.backdrop = root;
        view.street = photo;
        view.openMemo = onReady;
        view.Build(stage, memo);
        view.DrawFrame();
        return view;
    }

    private static T Layer<T>(Transform parent, string name) where T : Graphic
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return go.AddComponent<T>();
    }

    private void Build(StageConfigSO stage, ConversationRecord memo)
    {
        foreground = gameObject.AddComponent<CanvasGroup>();
        panel = (RectTransform)new GameObject("Terminal", typeof(RectTransform)).transform;
        panel.gameObject.layer = gameObject.layer;
        panel.SetParent(transform, false);
        panel.anchorMin = panel.anchorMax = new Vector2(0.087f, 0.5f);
        panel.pivot = new Vector2(0, 0.5f);
        panel.sizeDelta = new Vector2(TrackWidth, 560);
        panel.anchoredPosition = Vector2.zero;

        clock = Label("Clock", stage.storyDate + "     " + stage.storyStartTime, 23, 0, 0, Ivory);
        subtitle = Label("Version", "D  I  S  T  A  N  C  E      /      2.0", 23, 4, 225, Mint);
        title = Label("Title", "心 距", 132, -5, 114, Ivory);
        title.font = UIFontHelper.ResolveNarrativeFont();
        phase = Label("Phase", "系统自检", 30, 0, -23, Ivory);
        percent = Label("Progress", "", 25, 0, -23, Mint, true);
        first = Label("Agent", "沟通代理「心距 2.0」已唤醒", 26, 32, -113, Ivory);
        second = Label("Mode", "已进入纯文本模式", 26, 32, -165, Ivory);
        warningLine = ReadWarning(memo);
        warning = Label("Cache", warningLine, 26, 32, -224, Amber);
        warning.horizontalOverflow = HorizontalWrapMode.Wrap;
        warning.resizeTextForBestFit = true;
        warning.resizeTextMinSize = 20;
        warning.resizeTextMaxSize = 26;
        warning.rectTransform.sizeDelta = new Vector2(TrackWidth - 28, 80);
        connecting = "正在接入" + memo.DisplayName;
        skip = Label("Skip", "点击或按空格跳过", 22, 0, 0, Ivory, true);
    }

    private static string ReadWarning(ConversationRecord memo)
    {
        foreach (var entry in memo.ChatHistory)
        {
            if (string.IsNullOrEmpty(entry.Content)) continue;
            foreach (var line in entry.Content.Split('\n'))
            {
                if (!line.StartsWith("[WARN", StringComparison.OrdinalIgnoreCase)) continue;
                return line.Substring(5).Trim('：', ':', ' ', ']', '\r');
            }
        }
        return "";
    }

    private Text Label(string id, string value, int size, float x, float y, Color tint, bool right = false)
    {
        var label = Layer<Text>(panel, id);
        label.raycastTarget = false;
        label.supportRichText = false;
        label.font = UIFontHelper.ResolveDefaultFont();
        label.fontSize = size;
        label.text = value;
        label.color = tint;
        label.alignment = right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        var rt = label.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 0.5f);
        rt.sizeDelta = new Vector2(TrackWidth, size * 2);
        rt.anchoredPosition = new Vector2(x, y);
        return label;
    }

    public void OnPointerClick(PointerEventData evt)
    {
        if (evt.button == PointerEventData.InputButton.Left) Skip();
    }

    private void Skip()
    {
        if (elapsed >= FadeAt || skipping) return;
        skipping = true;
    }

    private void Update()
    {
        var keys = Keyboard.current;
        if (keys != null && (keys.spaceKey.wasPressedThisFrame || keys.escapeKey.wasPressedThisFrame))
            Skip();

        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        elapsed += dt;
        if (skipping || elapsed >= FadeAt)
        {
            var onReady = openMemo;
            openMemo = null;
            onReady?.Invoke();
            float fade = skipping ? 0.24f : FadeDuration;
            if (skipping) elapsed = Mathf.Max(elapsed, FadeAt);
            float t = Mathf.InverseLerp(FadeAt, FadeAt + fade, elapsed);
            foreground.alpha = 1f - Smooth(t, 0f, 0.65f);
            street.color = WithAlpha(Color.white, 1f - Smooth(t, 0f, 0.85f));
            backdrop.color = WithAlpha(Color.Lerp(Ink, Ivory, t), 1f - Smooth(t, 0.35f, 1f));
            if (t >= 1f) Cancel();
            return;
        }
        DrawFrame();
    }

    public void Cancel()
    {
        openMemo = null;
        backdrop.gameObject.SetActive(false);
        Destroy(backdrop.gameObject);
    }

    private static float Smooth(float time, float start, float end) =>
        Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, time));

    private static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

    private void DrawFrame()
    {
        var bounds = rectTransform.rect;
        if (bounds.width < 1 || bounds.height < 1) return;
        float scale = Mathf.Min(1f, bounds.width * 0.84f / TrackWidth, bounds.height / 790f);
        panel.localScale = Vector3.one * scale;
        float insetY = bounds.height * 0.432f / scale;
        clock.rectTransform.anchoredPosition = new Vector2(0, insetY);
        skip.rectTransform.anchoredPosition = new Vector2(bounds.width * 0.826f / scale - TrackWidth, -insetY);

        if (street.texture != null)
        {
            float aspect = bounds.width / bounds.height * street.texture.height / street.texture.width;
            float w = Mathf.Min(1, aspect);
            float h = Mathf.Min(1, 1f / aspect);
            street.uvRect = new Rect((1 - w) * 0.55f, (1 - h) * 0.5f, w, h);
            street.color = WithAlpha(Color.white, Smooth(elapsed, 0, 1.2f));
        }

        // 自检停在缓存异常上，再恢复到 100%。
        progress = 0.82f * Smooth(elapsed, 0.45f, WarnAt + 0.2f)
                 + 0.18f * Smooth(elapsed, WarnAt + 1.25f, ReadyAt);
        bool blocked = warningLine.Length > 0 && elapsed >= WarnAt && elapsed < WarnAt + 1.25f;
        var accent = blocked ? Amber : Mint;
        int value = Mathf.FloorToInt(progress * 100);
        if (value != lastPercent)
        {
            percent.text = value + "%";
            lastPercent = value;
        }
        phase.text = elapsed >= ReadyAt ? connecting : "系统自检";
        percent.color = accent;
        float appear = Smooth(elapsed, 0.15f, 1.1f);
        title.rectTransform.anchoredPosition = new Vector2(-5, 114 - 18 * (1 - appear));
        title.canvasRenderer.SetAlpha(appear);
        subtitle.canvasRenderer.SetAlpha(Smooth(elapsed, 0.3f, 1.2f));
        clock.canvasRenderer.SetAlpha(0.82f * appear);
        skip.canvasRenderer.SetAlpha(0.79f * appear);
        phase.canvasRenderer.SetAlpha(appear);
        percent.canvasRenderer.SetAlpha(appear);
        first.canvasRenderer.SetAlpha(Smooth(elapsed, 0.92f, 1.38f));
        second.canvasRenderer.SetAlpha(Smooth(elapsed, 1.65f, 2.08f));
        warning.canvasRenderer.SetAlpha(Smooth(elapsed, WarnAt, WarnAt + 0.28f));
        SetVerticesDirty();
    }

    // 由同一张 uGUI 网格绘制窗外的雨、自检轨道和指示灯，不占用游戏随机数序列。
    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (panel == null) return;
        Rect r = rectTransform.rect;
        var dark = WithAlpha(Ink, 0.96f);
        var middle = WithAlpha(Ink, 0.79f);
        var light = WithAlpha(Ink, 0.1f);
        float edge = Mathf.Min(r.xMax, panel.localPosition.x + TrackWidth * panel.localScale.x * 0.75f);
        Quad(vh, r.xMin, edge, r.yMin, r.yMax, dark, middle);
        Quad(vh, edge, r.xMax, r.yMin, r.yMax, middle, light);
        float rain = Smooth(elapsed, 0f, 1.15f);
        for (int i = 0; i < 135; i++)
        {
            float depth = Mathf.Repeat(i * 0.618034f, 1f);
            float y = Mathf.Repeat(i * 79.231f - elapsed * (0.41f + depth * 0.9f), 1f);
            float x = Mathf.Repeat(i * 0.41421f + y * 0.065f, 1f);
            float brightness = rain * Smooth(x, 0.16f, 0.61f) * (0.045f + 0.2f * depth);
            var drop = WithAlpha(Ivory, brightness);
            float len = 11f + depth * 49f;
            float left = r.xMin + x * r.width;
            float bottom = r.yMin - len + y * (r.height + len);
            Quad(vh, left, left + 0.75f + depth, bottom, bottom + len,
                drop, drop, len * 0.065f * r.width / r.height, true);
        }

        float s = panel.localScale.x;
        float start = panel.localPosition.x;
        float end = start + TrackWidth * s;
        float head = Mathf.Lerp(start, end, progress);
        float track = -66f * s;
        Color line = WithAlpha(Ivory, rain * 0.28f);
        var signal = WithAlpha(percent.color, rain);
        Quad(vh, start, end, track - s, track + s, line, line);
        Quad(vh, start, head, track - s, track + s, signal, signal);
        Dot(vh, head, track, 5f * s, signal);
        Dot(vh, start + 6*s, -113*s, 5*s, WithAlpha(Mint, Smooth(elapsed, 0.88f, 1.2f)));
        Dot(vh, start + 6*s, -165*s, 5*s, WithAlpha(Mint, Smooth(elapsed, 1.6f, 1.95f)));
        if (warningLine.Length > 0 && elapsed > WarnAt)
        {
            float pulse = 0.5f + 0.5f * Mathf.Cos((elapsed - WarnAt) * 7f);
            Dot(vh, start + 6*s, -224*s, (9 + 6 * pulse)*s, WithAlpha(Amber, pulse * 0.25f));
            Dot(vh, start + 6*s, -224*s, 6*s, Amber);
        }
    }

    private static void Dot(VertexHelper vh, float x, float y, float radius, Color tint)
    {
        int first = vh.currentVertCount;
        for (int i = 0; i < 12; i++)
        {
            float a = i * Mathf.PI / 6;
            vh.AddVert(new Vector3(x + radius * Mathf.Cos(a), y + radius * Mathf.Sin(a)), tint, Vector2.zero);
            if (i > 1) vh.AddTriangle(first, first + i, first + i - 1);
        }
    }

    private static void Quad(VertexHelper vh, float left, float right, float bottom, float top,
        Color a, Color b, float tilt = 0, bool trail = false)
    {
        int i = vh.currentVertCount;
        vh.AddVert(new Vector3(left, bottom), a, Vector2.zero);
        vh.AddVert(new Vector3(left + tilt, top), trail ? Color.clear : a, Vector2.zero);
        vh.AddVert(new Vector3(right + tilt, top), trail ? Color.clear : b, Vector2.zero);
        vh.AddVert(new Vector3(right, bottom), b, Vector2.zero);
        vh.AddTriangle(i, i + 1, i + 2);
        vh.AddTriangle(i + 2, i + 3, i);
    }
}
