using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>线索由文字本身着色。用本帧排版后的字符位置命中，不另画矩形。</summary>
[RequireComponent(typeof(Text))]
public class InlineClueTextHighlighter : MonoBehaviour, IPointerEnterHandler, IPointerMoveHandler, IPointerExitHandler, IPointerClickHandler
{
    private Text targetText;
    private RectTransform targetRect;
    private RectTransform hint;
    private Text hintText;
    private string rawSourceText, defaultSourceLabel, defaultSourceLinkId;
    private Action<ContextClueEntry, bool> onClueClickedCallback, onClueHoverCallback;
    private List<ParsedClueSpan> spans = new List<ParsedClueSpan>();
    private int hoveredSpanIndex = -1;
    public bool HasClues => spans.Count > 0;

    private void OnEnable()
    {
        GameEventBus.Subscribe<ContextClueCollectedEvent>(HandleCollected);
        if (HasClues) RebuildRichText();
    }

    private void OnDisable()
    {
        GameEventBus.Unsubscribe<ContextClueCollectedEvent>(HandleCollected);
        EndHover();
    }

    private void OnDestroy()
    {
        if (hint) Destroy(hint.gameObject);
    }

    private void HandleCollected(ContextClueCollectedEvent evt)
    {
        if (spans.Exists(s => s.ClueId == evt.ClueId))
        {
            EndHover();
            RebuildRichText();
        }
    }

    public void Bind(string rawText, string sourceLabel = null, string sourceLinkId = null,
        Action<ContextClueEntry, bool> onClueClicked = null, Action<ContextClueEntry, bool> onClueHovered = null)
    {
        Clear();
        rawSourceText = rawText ?? string.Empty;
        defaultSourceLabel = sourceLabel;
        defaultSourceLinkId = sourceLinkId;
        onClueClickedCallback = onClueClicked;
        onClueHoverCallback = onClueHovered;
        RebuildRichText();
    }

    public void Clear()
    {
        EndHover();
        targetText = GetComponent<Text>();
        targetRect = targetText.rectTransform;
        rawSourceText = null;
        spans.Clear();
        onClueClickedCallback = onClueHoverCallback = null;
        targetText.supportRichText = targetText.raycastTarget = false;
    }

    private void RebuildRichText()
    {
        targetText.text = ContextClueRegistry.BuildRichTextWithSpans(rawSourceText,
            ContextClueManager.IsCollected, out spans, hoveredSpanIndex);
        targetText.supportRichText = targetText.raycastTarget = HasClues;
    }

    private int HitTestSpan(PointerEventData evt)
    {
        if (!HasClues || !RectTransformUtility.ScreenPointToLocalPointInRectangle(targetRect,
            evt.position, evt.enterEventCamera ?? evt.pressEventCamera, out var point)) return -1;
        // UGUI 的字符表含零宽的富文本标签，索引与原串相同。每次直接取当前行，不缓存旧宽度。
        var gen = targetText.cachedTextGenerator;
        var chars = gen.characters;
        var lines = gen.lines;
        point *= targetText.pixelsPerUnit;
        for (int l = 0; l < lines.Count; l++)
        {
            var line = lines[l];
            if (point.y > line.topY || point.y < line.topY - line.height) continue;
            int end = l + 1 < lines.Count ? lines[l + 1].startCharIdx : chars.Count;
            for (int i = 0; i < spans.Count; i++)
            {
                int from = Mathf.Max(line.startCharIdx, spans[i].RichStartIndex);
                int to = Mathf.Min(end, spans[i].RichEndIndex);
                for (int k = from; k < to; k++)
                {
                    var ch = chars[k];
                    if (ch.charWidth > 0 && point.x >= ch.cursorPos.x && point.x < ch.cursorPos.x + ch.charWidth)
                        return i;
                }
            }
        }
        return -1;
    }

    private void EndHover()
    {
        if (hint) hint.gameObject.SetActive(false);
        if (hoveredSpanIndex < 0) return;
        hoveredSpanIndex = -1;
        onClueHoverCallback?.Invoke(null, false);
        if (targetText && HasClues) RebuildRichText();
    }

    public void OnPointerEnter(PointerEventData evt) => OnPointerMove(evt);
    public void OnPointerExit(PointerEventData evt) => EndHover();
    public void OnPointerMove(PointerEventData evt)
    {
        int hit = evt.dragging ? -1 : HitTestSpan(evt);
        if (hit < 0) { EndHover(); return; }
        if (hit != hoveredSpanIndex)
        {
            hoveredSpanIndex = hit;
            RebuildRichText();
            var sp = spans[hit];
            bool known = ContextClueManager.IsCollected(sp.ClueId);
            var entry = ContextClueRegistry.GetOrCreateFallback(sp.ClueId, sp.DisplayText, defaultSourceLabel, defaultSourceLinkId);
            onClueHoverCallback?.Invoke(entry, known);
            var canvas = targetText.canvas;
            if (!canvas) return;
            if (!hint)
            {
                var go = new GameObject("ClueHint", typeof(RectTransform), typeof(Image));
                go.layer = gameObject.layer;
                var bg = go.GetComponent<Image>();
                bg.color = new Color32(30, 61, 57, 245);
                bg.raycastTarget = false;
                hint = bg.rectTransform;
                hint.SetParent(canvas.rootCanvas.transform, false);
                hint.sizeDelta = new Vector2(170, 34);
                hintText = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
                hintText.gameObject.layer = go.layer;
                hintText.rectTransform.SetParent(hint, false);
                hintText.rectTransform.sizeDelta = hint.sizeDelta;
                hintText.font = UIFontHelper.ResolveDefaultFont();
                hintText.fontSize = 15;
                hintText.alignment = TextAnchor.MiddleCenter;
                hintText.raycastTarget = false;
                hintText.color = new Color32(255, 245, 218, 255);
            }
            hintText.text = known ? "已收录 · 点击查看" : "点击提取上下文";
            hint.SetAsLastSibling();
            hint.gameObject.SetActive(true);
        }
        if (!hint) return;
        var root = (RectTransform)hint.parent;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, evt.position, evt.enterEventCamera, out var p)) return;
        var rect = root.rect;
        p.x = Mathf.Clamp(p.x, rect.xMin + 90f, rect.xMax - 90f);
        p.y += p.y + 56f > rect.yMax ? -38f : 35f;
        hint.localPosition = p;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left || !HasClues || eventData.dragging) return;
        int hit = HitTestSpan(eventData);
        if (hit < 0 || hit >= spans.Count) return;

        ParsedClueSpan sp = spans[hit];
        ContextClueEntry entry = ContextClueRegistry.GetOrCreateFallback(
            sp.ClueId, sp.DisplayText, defaultSourceLabel, defaultSourceLinkId);
        if (entry == null) return;

        // 含多义解读视角的线索：点击瞬间弹出「语义解读选择浮卡」让玩家当场定调
        if (entry.HasInterpretations)
        {
            EndHover();
            GameEventBus.Publish(new ContextClueInterpretationRequestedEvent(entry, defaultSourceLabel, defaultSourceLinkId));
            return;
        }

        bool isNew = ContextClueManager.Collect(
            sp.ClueId,
            sp.DisplayText,
            defaultSourceLabel,
            defaultSourceLinkId,
            out ContextClueEntry collectedEntry);

        EndHover();
        RebuildRichText();


        onClueClickedCallback?.Invoke(collectedEntry, isNew);
    }
}
