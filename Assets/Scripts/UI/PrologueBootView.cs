using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>序章冷启动自检页：纯暗色极简终端，仅呈现自检进度条与自检字样。</summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class PrologueBootView : Graphic, IPointerClickHandler
{
    private const float WarnAt = 2.55f;
    private const float ReadyAt = 4.65f;
    private const float FadeAt = 5.35f;
    private const float FadeDuration = 0.72f;
    private const float TrackWidth = 620f;
    private static readonly Color Ink = new Color32(7, 15, 18, 255);
    private static readonly Color Ivory = new Color32(246, 242, 228, 255);
    private static readonly Color Mint = new Color32(165, 225, 208, 255);
    private static readonly Color Amber = new Color32(255, 191, 122, 255);

    private Image backdrop;
    private CanvasGroup foreground;
    private RectTransform panel;
    private Text phase, percent, first, second, warning, skip;
    private string warningLine, connecting;
    private Action openMemo;
    private float elapsed, progress;
    private int lastPercent = -1;
    private bool skipping;

    public static PrologueBootView Play(Transform canvas, StageConfigSO stage, ConversationRecord memo, Action onReady)
    {
        var root = Layer<Image>(canvas, "PrologueBoot");
        root.color = Ink;
        root.transform.SetAsLastSibling();

        var view = Layer<PrologueBootView>(root.transform, "SelfCheck");
        view.backdrop = root;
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
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.pivot = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(TrackWidth, 320f);
        panel.anchoredPosition = Vector2.zero;

        phase = Label("Phase", "系统自检", 28, 0, 86f, Ivory);
        percent = Label("Progress", "0%", 24, 0, 86f, Mint, true);
        first = Label("Agent", "沟通代理「心距 2.0」已唤醒", 23, 28, -2f, Ivory);
        second = Label("Mode", "已进入纯文本模式", 23, 28, -50f, Ivory);
        warningLine = ReadWarning(memo);
        warning = Label("Cache", warningLine, 22, 28, -104f, Amber);
        warning.horizontalOverflow = HorizontalWrapMode.Wrap;
        warning.resizeTextForBestFit = true;
        warning.resizeTextMinSize = 18;
        warning.resizeTextMaxSize = 23;
        warning.rectTransform.sizeDelta = new Vector2(TrackWidth - 28f, 72f);
        connecting = "正在接入" + memo.DisplayName;
        skip = Label("Skip", "点击或按空格跳过", 18, 0, 0, Ivory, true);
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
            backdrop.color = WithAlpha(Color.Lerp(Ink, Ivory, t * 0.35f), 1f - Smooth(t, 0.28f, 1f));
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
        float scale = Mathf.Min(1f, bounds.width * 0.84f / TrackWidth, bounds.height / 640f);
        panel.localScale = Vector3.one * scale;
        float bottomY = -bounds.height * 0.43f / scale;
        float rightEdgeOffset = (bounds.width * 0.45f / scale) - TrackWidth * 0.5f;
        skip.rectTransform.anchoredPosition = new Vector2(rightEdgeOffset, bottomY);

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
        float appear = Smooth(elapsed, 0.12f, 0.72f);
        skip.canvasRenderer.SetAlpha(0.55f * appear);
        phase.canvasRenderer.SetAlpha(appear);
        percent.canvasRenderer.SetAlpha(appear);
        first.canvasRenderer.SetAlpha(Smooth(elapsed, 0.85f, 1.28f));
        second.canvasRenderer.SetAlpha(Smooth(elapsed, 1.55f, 1.98f));
        warning.canvasRenderer.SetAlpha(Smooth(elapsed, WarnAt, WarnAt + 0.28f));
        SetVerticesDirty();
    }

    // 仅绘制居中的自检进度条轨道与状态指示灯。
    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (panel == null) return;

        float s = panel.localScale.x;
        float start = -TrackWidth * 0.5f * s;
        float end = TrackWidth * 0.5f * s;
        float head = Mathf.Lerp(start, end, progress);
        float trackY = 42f * s;
        float appear = Smooth(elapsed, 0.12f, 0.72f);

        Color line = WithAlpha(Ivory, appear * 0.24f);
        var signal = WithAlpha(percent.color, appear);
        Quad(vh, start, end, trackY - 1.5f * s, trackY + 1.5f * s, line, line);
        Quad(vh, start, head, trackY - 1.5f * s, trackY + 1.5f * s, signal, signal);
        Dot(vh, head, trackY, 4.5f * s, signal);

        Dot(vh, start + 6f * s, -2f * s, 4.5f * s, WithAlpha(Mint, Smooth(elapsed, 0.82f, 1.15f)));
        Dot(vh, start + 6f * s, -50f * s, 4.5f * s, WithAlpha(Mint, Smooth(elapsed, 1.52f, 1.88f)));
        if (warningLine.Length > 0 && elapsed > WarnAt)
        {
            float pulse = 0.5f + 0.5f * Mathf.Cos((elapsed - WarnAt) * 7f);
            Dot(vh, start + 6f * s, -104f * s, (8.5f + 5.5f * pulse) * s, WithAlpha(Amber, pulse * 0.25f));
            Dot(vh, start + 6f * s, -104f * s, 5.5f * s, Amber);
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
