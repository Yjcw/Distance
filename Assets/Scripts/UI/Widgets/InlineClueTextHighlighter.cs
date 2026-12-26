using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// uGUI Text 内联上下文线索高亮与点击提取组件：
/// - 解析文本中的 [[clue:id|高亮文案]] 标记，渲染精准贴合每一行文字的高亮色块与下划线（支持跨行自动折行与窗口缩放重排）；
/// - 鼠标悬停时增强高亮并回调提示文案，点击即通过 ContextClueManager 提取该外部上下文；
/// - 仅在文本确实包含线索时启用 supportRichText 与 raycastTarget，不会拦截 ScrollRect 滚轮或拖拽，且兼容 UIPool 复用重置。
/// </summary>
[RequireComponent(typeof(Text))]
public class InlineClueTextHighlighter : MonoBehaviour, IPointerMoveHandler, IPointerExitHandler, IPointerClickHandler
{
    private struct HitSegment
    {
        public int SpanIndex;
        public Rect LocalRect;
        public Image FillImage;
        public Image UnderlineImage;
    }

    private Text targetText;
    private RectTransform targetRect;
    private RectTransform overlayRoot;

    private string rawSourceText;
    private string defaultSourceLabel;
    private string defaultSourceLinkId;
    private Action<ContextClueEntry, bool> onClueClickedCallback;
    private Action<ContextClueEntry, bool> onClueHoverCallback;

    private readonly List<ParsedClueSpan> spans = new List<ParsedClueSpan>();
    private readonly List<HitSegment> hitSegments = new List<HitSegment>();
    private readonly List<GameObject> pooledRectObjects = new List<GameObject>();

    private int hoveredSpanIndex = -1;
    private int flashingSpanIndex = -1;
    private float flashElapsed = -1f;
    private bool layoutDirty;
    private float lastRectWidth = -1f;
    private float lastRectHeight = -1f;
    private string lastRenderedText = string.Empty;

    private const float FlashDuration = 0.36f;

    // 未提取（暖琥珀标记笔） vs 已提取（清透翡翠绿）
    private static readonly Color UncollectedFillIdle = new Color(0.961f, 0.620f, 0.043f, 0.14f);
    private static readonly Color UncollectedFillHover = new Color(0.961f, 0.620f, 0.043f, 0.28f);
    private static readonly Color UncollectedLineIdle = new Color(0.851f, 0.467f, 0.024f, 0.78f);
    private static readonly Color UncollectedLineHover = new Color(0.706f, 0.325f, 0.035f, 1.00f);

    private static readonly Color CollectedFillIdle = new Color(0.063f, 0.725f, 0.506f, 0.13f);
    private static readonly Color CollectedFillHover = new Color(0.063f, 0.725f, 0.506f, 0.24f);
    private static readonly Color CollectedLineIdle = new Color(0.020f, 0.588f, 0.412f, 0.55f);
    private static readonly Color CollectedLineHover = new Color(0.016f, 0.471f, 0.341f, 0.90f);

    private static readonly Color FlashHighlightColor = new Color(0.063f, 0.725f, 0.506f, 0.48f);

    public bool HasClues => spans.Count > 0;

    private void Awake()
    {
        EnsureTextRef();
    }

    private void OnEnable()
    {
        GameEventBus.Subscribe<ContextClueCollectedEvent>(HandleClueCollectedExternally);
        if (spans.Count > 0)
            layoutDirty = true;
    }

    private void OnDisable()
    {
        GameEventBus.Unsubscribe<ContextClueCollectedEvent>(HandleClueCollectedExternally);
        if (hoveredSpanIndex >= 0)
        {
            hoveredSpanIndex = -1;
            onClueHoverCallback?.Invoke(null, false);
        }
    }

    private void EnsureTextRef()
    {
        if (targetText == null) targetText = GetComponent<Text>();
        if (targetRect == null) targetRect = transform as RectTransform;
    }

    /// <summary>绑定可能包含 [[clue:id|高亮文案]] 的原始文本</summary>
    public void Bind(
        string rawText,
        string sourceLabel = null,
        string sourceLinkId = null,
        Action<ContextClueEntry, bool> onClueClicked = null,
        Action<ContextClueEntry, bool> onClueHovered = null)
    {
        EnsureTextRef();
        rawSourceText = rawText ?? string.Empty;
        defaultSourceLabel = sourceLabel;
        defaultSourceLinkId = sourceLinkId;
        onClueClickedCallback = onClueClicked;
        onClueHoverCallback = onClueHovered;
        hoveredSpanIndex = -1;
        flashingSpanIndex = -1;
        flashElapsed = -1f;

        if (!ContextClueRegistry.ContainsClueMarkup(rawSourceText))
        {
            Clear();
            if (targetText != null)
                targetText.text = rawText ?? string.Empty;
            return;
        }

        // 复用到另一条含线索的文本时，先清掉上一条的命中区域，等待新布局完成。
        hitSegments.Clear();
        HideAllOverlayRects();
        RebuildRichText();
    }

    /// <summary>清空线索高亮并恢复普通文本状态（兼容 UIPool 对象复用）</summary>
    public void Clear()
    {
        EnsureTextRef();
        rawSourceText = null;
        spans.Clear();
        hitSegments.Clear();
        hoveredSpanIndex = -1;
        flashingSpanIndex = -1;
        flashElapsed = -1f;
        layoutDirty = false;
        HideAllOverlayRects();

        if (targetText != null)
        {
            targetText.supportRichText = false;
            targetText.raycastTarget = false;
        }
    }

    private void RebuildRichText()
    {
        EnsureTextRef();
        if (targetText == null) return;

        string rich = ContextClueRegistry.BuildRichTextWithSpans(
            rawSourceText,
            ContextClueManager.IsCollected,
            out List<ParsedClueSpan> parsed);

        spans.Clear();
        if (parsed != null) spans.AddRange(parsed);

        bool hasAny = spans.Count > 0;
        targetText.supportRichText = hasAny;
        targetText.raycastTarget = hasAny;
        targetText.text = rich;
        lastRenderedText = rich;
        layoutDirty = hasAny;

        if (!hasAny)
            HideAllOverlayRects();
    }

    private void HandleClueCollectedExternally(ContextClueCollectedEvent evt)
    {
        if (spans.Count == 0 || string.IsNullOrEmpty(evt.ClueId)) return;

        bool affected = false;
        for (int i = 0; i < spans.Count; i++)
        {
            if (string.Equals(spans[i].ClueId, evt.ClueId, StringComparison.OrdinalIgnoreCase))
            {
                affected = true;
                break;
            }
        }

        if (affected)
            RebuildRichText();
    }

    private void LateUpdate()
    {
        if (spans.Count == 0 || targetText == null || targetRect == null) return;

        float curW = targetRect.rect.width;
        float curH = targetRect.rect.height;
        if (Mathf.Abs(curW - lastRectWidth) > 0.5f ||
            Mathf.Abs(curH - lastRectHeight) > 0.5f ||
            targetText.text != lastRenderedText)
        {
            layoutDirty = true;
        }

        if (layoutDirty && curW > 1f)
        {
            if (RebuildOverlayGeometry())
            {
                layoutDirty = false;
                lastRectWidth = curW;
                lastRectHeight = curH;
                lastRenderedText = targetText.text;
            }
        }

        if (flashElapsed >= 0f)
        {
            flashElapsed += Time.unscaledDeltaTime;
            if (flashElapsed >= FlashDuration)
            {
                flashElapsed = -1f;
                flashingSpanIndex = -1;
            }
            ApplySegmentVisualColors();
        }
    }

    private void EnsureOverlayRoot()
    {
        if (overlayRoot != null) return;
        GameObject rootGo = new GameObject("ClueHighlightsOverlay", typeof(RectTransform));
        rootGo.transform.SetParent(transform, false);
        overlayRoot = rootGo.GetComponent<RectTransform>();
        overlayRoot.anchorMin = Vector2.zero;
        overlayRoot.anchorMax = Vector2.one;
        overlayRoot.pivot = targetRect != null ? targetRect.pivot : new Vector2(0.5f, 0.5f);
        overlayRoot.offsetMin = Vector2.zero;
        overlayRoot.offsetMax = Vector2.zero;

        LayoutElement le = rootGo.AddComponent<LayoutElement>();
        le.ignoreLayout = true;
    }

    private bool RebuildOverlayGeometry()
    {
        if (targetText == null || targetRect == null) return false;
        TextGenerator gen = targetText.cachedTextGenerator;
        if (gen == null || gen.characterCount <= 0 || gen.lineCount <= 0)
        {
            // 尝试主动用当前几何尺寸生成一次，防止首次开启延迟一帧空白
            Vector2 ext = targetRect.rect.size;
            if (ext.x <= 1f) return false;
            TextGenerationSettings settings = targetText.GetGenerationSettings(ext);
            gen.Populate(targetText.text, settings);
            if (gen.characterCount <= 0 || gen.lineCount <= 0) return false;
        }

        EnsureOverlayRoot();
        overlayRoot.pivot = targetRect.pivot;

        float ppu = targetText.pixelsPerUnit;
        float invScale = ppu > 0.001f ? (1f / ppu) : 1f;
        IList<UICharInfo> chars = gen.characters;
        IList<UILineInfo> lines = gen.lines;

        hitSegments.Clear();
        int rectIdx = 0;

        for (int s = 0; s < spans.Count; s++)
        {
            ParsedClueSpan span = spans[s];
            for (int l = 0; l < lines.Count; l++)
            {
                int lineStart = lines[l].startCharIdx;
                int lineEnd = (l + 1 < lines.Count) ? lines[l + 1].startCharIdx : chars.Count;

                int segStart = Mathf.Max(span.RichStartIndex, lineStart);
                int segEnd = Mathf.Min(span.RichEndIndex, lineEnd);
                if (segStart >= segEnd) continue;

                float minX = float.MaxValue;
                float maxX = float.MinValue;
                bool foundChar = false;

                for (int k = segStart; k < segEnd && k < chars.Count; k++)
                {
                    float w = chars[k].charWidth;
                    if (w <= 0.01f) continue;
                    float x0 = chars[k].cursorPos.x;
                    float x1 = x0 + w;
                    if (x0 < minX) minX = x0;
                    if (x1 > maxX) maxX = x1;
                    foundChar = true;
                }

                if (!foundChar) continue;

                float left = minX * invScale - 2f;
                float right = maxX * invScale + 2f;
                float top = lines[l].topY * invScale + 1f;
                float rawLineH = lines[l].height * invScale;
                float pillH = Mathf.Clamp(targetText.fontSize * 1.24f, 16f, Mathf.Max(16f, rawLineH));
                float bottom = top - pillH;
                float width = Mathf.Max(8f, right - left);

                Rect localRect = new Rect(left, bottom, width, pillH);
                AcquireOverlayVisual(rectIdx++, localRect, out Image fillImg, out Image lineImg);
                hitSegments.Add(new HitSegment
                {
                    SpanIndex = s,
                    LocalRect = localRect,
                    FillImage = fillImg,
                    UnderlineImage = lineImg
                });
            }
        }

        for (int i = rectIdx; i < pooledRectObjects.Count; i++)
        {
            if (pooledRectObjects[i] != null)
                pooledRectObjects[i].SetActive(false);
        }

        ApplySegmentVisualColors();
        return true;
    }

    private void AcquireOverlayVisual(int index, Rect localRect, out Image fillImg, out Image lineImg)
    {
        GameObject go;
        if (index < pooledRectObjects.Count && pooledRectObjects[index] != null)
        {
            go = pooledRectObjects[index];
            go.SetActive(true);
            fillImg = go.GetComponent<Image>();
            Transform ul = go.transform.Find("Underline");
            lineImg = ul != null ? ul.GetComponent<Image>() : null;
        }
        else
        {
            go = new GameObject($"ClueSeg_{index}", typeof(RectTransform));
            go.transform.SetParent(overlayRoot, false);
            fillImg = go.AddComponent<Image>();
            fillImg.raycastTarget = false;

            GameObject ulGo = new GameObject("Underline", typeof(RectTransform));
            ulGo.transform.SetParent(go.transform, false);
            RectTransform ulRt = ulGo.GetComponent<RectTransform>();
            ulRt.anchorMin = new Vector2(0f, 0f);
            ulRt.anchorMax = new Vector2(1f, 0f);
            ulRt.pivot = new Vector2(0.5f, 0f);
            ulRt.anchoredPosition = Vector2.zero;
            ulRt.sizeDelta = new Vector2(0f, 2f);

            lineImg = ulGo.AddComponent<Image>();
            lineImg.raycastTarget = false;

            if (index < pooledRectObjects.Count)
                pooledRectObjects[index] = go;
            else
                pooledRectObjects.Add(go);
        }

        RectTransform rt = go.GetComponent<RectTransform>();
        // Overlay root shares Text's local space; place segment using pivot-aligned local coordinates
        Vector2 anchor = targetRect != null ? targetRect.pivot : new Vector2(0.5f, 0.5f);
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = new Vector2(0f, 0f);
        rt.anchoredPosition = new Vector2(localRect.xMin, localRect.yMin);
        rt.sizeDelta = new Vector2(localRect.width, localRect.height);
    }

    private void HideAllOverlayRects()
    {
        for (int i = 0; i < pooledRectObjects.Count; i++)
        {
            if (pooledRectObjects[i] != null)
                pooledRectObjects[i].SetActive(false);
        }
    }

    private void ApplySegmentVisualColors()
    {
        float flashT = flashElapsed >= 0f ? 1f - Mathf.Clamp01(flashElapsed / FlashDuration) : 0f;

        for (int i = 0; i < hitSegments.Count; i++)
        {
            HitSegment seg = hitSegments[i];
            if (seg.SpanIndex < 0 || seg.SpanIndex >= spans.Count) continue;

            string clueId = spans[seg.SpanIndex].ClueId;
            bool collected = ContextClueManager.IsCollected(clueId);
            bool hovered = seg.SpanIndex == hoveredSpanIndex;

            Color fill = collected
                ? (hovered ? CollectedFillHover : CollectedFillIdle)
                : (hovered ? UncollectedFillHover : UncollectedFillIdle);
            Color line = collected
                ? (hovered ? CollectedLineHover : CollectedLineIdle)
                : (hovered ? UncollectedLineHover : UncollectedLineIdle);

            if (seg.SpanIndex == flashingSpanIndex && flashT > 0f)
                fill = Color.Lerp(fill, FlashHighlightColor, flashT);

            if (seg.FillImage != null) seg.FillImage.color = fill;
            if (seg.UnderlineImage != null) seg.UnderlineImage.color = line;
        }
    }

    private int HitTestSpan(PointerEventData eventData)
    {
        if (targetRect == null || hitSegments.Count == 0) return -1;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                targetRect, eventData.position, eventData.pressEventCamera, out Vector2 localPt))
            return -1;

        const float pad = 3f;
        for (int i = 0; i < hitSegments.Count; i++)
        {
            Rect r = hitSegments[i].LocalRect;
            if (localPt.x >= r.xMin - pad && localPt.x <= r.xMax + pad &&
                localPt.y >= r.yMin - pad && localPt.y <= r.yMax + pad)
            {
                return hitSegments[i].SpanIndex;
            }
        }
        return -1;
    }

    public void OnPointerMove(PointerEventData eventData)
    {
        if (spans.Count == 0) return;
        int hit = HitTestSpan(eventData);
        if (hit == hoveredSpanIndex) return;

        hoveredSpanIndex = hit;
        ApplySegmentVisualColors();

        if (hit >= 0 && hit < spans.Count)
        {
            ParsedClueSpan sp = spans[hit];
            ContextClueEntry entry = ContextClueRegistry.GetOrCreateFallback(
                sp.ClueId, sp.DisplayText, defaultSourceLabel, defaultSourceLinkId);
            onClueHoverCallback?.Invoke(entry, ContextClueManager.IsCollected(sp.ClueId));
        }
        else
        {
            onClueHoverCallback?.Invoke(null, false);
        }
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (hoveredSpanIndex < 0) return;
        hoveredSpanIndex = -1;
        ApplySegmentVisualColors();
        onClueHoverCallback?.Invoke(null, false);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (spans.Count == 0 || eventData.dragging) return;
        int hit = HitTestSpan(eventData);
        if (hit < 0 || hit >= spans.Count) return;

        ParsedClueSpan sp = spans[hit];
        ContextClueEntry entry = ContextClueRegistry.GetOrCreateFallback(
            sp.ClueId, sp.DisplayText, defaultSourceLabel, defaultSourceLinkId);
        if (entry == null) return;

        // 含多义解读视角的线索：点击瞬间弹出「语义解读选择浮卡」让玩家当场定调
        if (entry.HasInterpretations)
        {
            flashingSpanIndex = hit;
            flashElapsed = 0f;
            GameEventBus.Publish(new ContextClueInterpretationRequestedEvent(entry, defaultSourceLabel, defaultSourceLinkId));
            return;
        }

        bool isNew = ContextClueManager.Collect(
            sp.ClueId,
            sp.DisplayText,
            defaultSourceLabel,
            defaultSourceLinkId,
            out ContextClueEntry collectedEntry);

        flashingSpanIndex = hit;
        flashElapsed = 0f;
        RebuildRichText();
        RebuildOverlayGeometry();

        onClueClickedCallback?.Invoke(collectedEntry, isNew);
    }
}
