using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 顶部紧凑型「待发草稿栏」（严格 1352 × 46px · 全 9-Slice 聊天输入框美术风格）：
/// - 落位 ChatCanvasSlot 底部 y: 6..52（不压缩 226px 手牌区）；
/// - 左半区：1~4 枚圆角阴影话术胶囊，同色/桥接自动包裹主题色圆角合并分组框 + 纯白线框链标；
/// - 实体序号圆标 1..4 与卡面左上角序号圆标一一呼应；单色线框调序箭头与分隔箭头替代文字符号；
/// - 动态超支标红：算费 < 0 切换斜纹警示红胶囊 + 缺NT 圆角标；
/// - 右半区：单行精炼战报 + 9-Slice 避雷/特质色标 + 圆角清空钮。
/// </summary>
public class DraftQueueBarView : MonoBehaviour
{
    private BattleUISkinSetSO skin;
    private RectTransform barRect;
    private Image barBgImage;
    private Image leftStripeImage;
    private Transform chipsContainer;
    private Text emptyHintText;
    private Text previewSummaryText;
    private Transform previewTagsRoot;
    private Button clearButton;

    private readonly List<GameObject> spawnedNodes = new List<GameObject>();
    private readonly List<GameObject> spawnedPreviewTags = new List<GameObject>();

    public event Action<int> SlotRemoveRequested;
    public event Action<int, int> SlotMoveRequested;
    public event Action ClearRequested;

    private static readonly Color BarBgFallback = new Color(0.973f, 0.980f, 0.988f, 0.98f);
    private static readonly Color BarBorderFallback = new Color(0.796f, 0.835f, 0.882f, 1f);
    private static readonly Color BarAccentBlue = new Color(0.231f, 0.510f, 0.965f, 0.90f);
    private static readonly Color TextPrimary = new Color(0.118f, 0.161f, 0.231f, 1f);
    private static readonly Color TextMuted = new Color(0.392f, 0.455f, 0.545f, 1f);
    private static readonly Color DangerRed = new Color(0.863f, 0.149f, 0.149f, 1f);
    private static readonly Color DangerRedBg = new Color(0.996f, 0.886f, 0.886f, 1f);
    private static readonly Color EmeraldFg = new Color(0.016f, 0.471f, 0.341f, 1f);
    private static readonly Color EmeraldBg = new Color(0.863f, 0.988f, 0.906f, 1f);
    private static readonly Color WarnAmberFg = new Color(0.706f, 0.325f, 0.035f, 1f);
    private static readonly Color WarnAmberBg = new Color(0.996f, 0.953f, 0.780f, 1f);

    public static DraftQueueBarView CreateIn(Transform chatCanvasSlot, BattleUISkinSetSO skinSet = null)
    {
        if (chatCanvasSlot == null) return null;
        GameObject go = new GameObject("DraftQueueBar", typeof(RectTransform));
        go.transform.SetParent(chatCanvasSlot, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.offsetMin = new Vector2(20f, 6f);
        rt.offsetMax = new Vector2(-20f, 58f); // 52px 舒适高度，确保 14px Bold 文字清晰易读

        DraftQueueBarView view = go.AddComponent<DraftQueueBarView>();
        view.barRect = rt;
        view.skin = skinSet;
        view.BuildHierarchy();
        return view;
    }

    public void BindSkin(BattleUISkinSetSO skinSet)
    {
        if (skin == skinSet) return;
        skin = skinSet;
        ApplyBarChrome();
    }

    public void SetVisible(bool visible)
    {
        if (gameObject.activeSelf != visible)
            gameObject.SetActive(visible);
    }

    public void Refresh(DraftQueuePreview preview, bool isInteractable)
    {
        ClearSpawned();

        Font uiFont = UIFontHelper.ResolveDefaultFont();
        bool hasItems = preview != null && preview.Slots.Count > 0;
        bool hasError = hasItems && (preview.HasTokenDeficit || preview.HasLockedCard);

        if (leftStripeImage != null)
            leftStripeImage.color = hasError ? DangerRed : BarAccentBlue;

        if (emptyHintText != null)
        {
            emptyHintText.gameObject.SetActive(!hasItems);
            emptyHintText.font = uiFont;
        }
        if (clearButton != null)
        {
            clearButton.gameObject.SetActive(hasItems);
            clearButton.interactable = hasItems && isInteractable;
        }

        if (!hasItems)
        {
            if (previewSummaryText != null)
            {
                previewSummaryText.font = uiFont;
                previewSummaryText.text = string.Empty;
            }
            return;
        }

        int totalSlots = preview.Slots.Count;

        for (int p = 0; p < preview.Packets.Count; p++)
        {
            DraftPacketPreview pkt = preview.Packets[p];
            if (p > 0)
                CreateSeparatorArrow(uiFont);

            if (pkt.IsMerged)
                CreateMergedPacketGroup(pkt, totalSlots, isInteractable, uiFont);
            else if (pkt.Slots.Count == 1)
                CreateSingleSlotCapsule(chipsContainer, pkt.Slots[0], totalSlots, isInteractable, uiFont);
        }

        // 右半区：单行大字实时战报（关键变化异色高亮）+ 避雷/特质短色标
        if (previewSummaryText != null)
        {
            previewSummaryText.font = uiFont;
            previewSummaryText.supportRichText = true;
            string barrierStr;
            if (preview.PredictedBarrierDelta < 0)
                barrierStr = $"<color=#059669>心防 {preview.PredictedBarrierDelta}</color>";
            else if (preview.PredictedBarrierDelta > 0)
                barrierStr = $"<color=#DC2626>心防 +{preview.PredictedBarrierDelta}</color>";
            else
                barrierStr = "心防 ±0";

            string distStr = preview.PredictedDistance == preview.StartDistance
                ? $"距 {preview.StartDistance}"
                : $"<color=#2563EB>距 {preview.StartDistance}→{preview.PredictedDistance}</color>";

            string tokenStr = preview.HasTokenDeficit
                ? $"<color=#DC2626>余 {preview.RemainingTokens}/{preview.MaxTokens}T</color>"
                : $"余 {preview.RemainingTokens}/{preview.MaxTokens}T";

            previewSummaryText.text = $"发 {preview.Packets.Count} 条 · {distStr} · {barrierStr} · {tokenStr}";
            previewSummaryText.color = hasError ? DangerRed : TextPrimary;
        }

        if (preview.HasTokenDeficit)
            CreatePreviewTag("费用超支", DangerRedBg, DangerRed, uiFont, skin != null ? skin.warnTriIcon : null);
        else if (preview.HasLockedCard)
            CreatePreviewTag("含未解锁牌", DangerRedBg, DangerRed, uiFont, skin != null ? skin.warnTriIcon : null);

        if (preview.WillTriggerComplete)
            CreatePreviewTag("直达真心", new Color(1f, 0.894f, 0.902f, 1f), new Color(0.882f, 0.114f, 0.282f, 1f), uiFont, skin != null ? skin.starSweetIcon : null);

        if (preview.SkippedDangerTiles.Count > 0)
            CreatePreviewTag($"跳过{string.Join("/", preview.SkippedDangerTiles)}格", EmeraldBg, EmeraldFg, uiFont, skin != null ? skin.buffSkipCheckIcon : null);

        for (int i = 0; i < preview.TriggeredTraitNotices.Count && i < 2; i++)
        {
            string notice = StripLeadingEmoji(preview.TriggeredTraitNotices[i]);
            Sprite noticeIcon = ResolveTraitNoticeIcon(notice);
            CreatePreviewTag(notice, WarnAmberBg, WarnAmberFg, uiFont, noticeIcon);
        }

        if (preview.PredictedDistanceIsDanger && !preview.WillTriggerComplete)
            CreatePreviewTag("落点危险", DangerRedBg, DangerRed, uiFont, skin != null ? skin.warnTriIcon : null);
    }

    private Sprite ResolveTraitNoticeIcon(string notice)
    {
        if (skin == null || string.IsNullOrEmpty(notice)) return null;
        if (notice.Contains("刷屏")) return skin.buffAntiSpamIcon;
        if (notice.Contains("作文")) return skin.buffAntiEssayIcon;
        if (notice.Contains("边界") || notice.Contains("反噬")) return skin.buffPathMineIcon;
        return skin.warnTriIcon;
    }

    private static string StripLeadingEmoji(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        string s = text.Trim();
        string[] prefixes = { "⚠", "🚫", "📄", "⚡", "▲", "✓", "♥", "🔗" };
        for (int i = 0; i < prefixes.Length; i++)
        {
            if (s.StartsWith(prefixes[i], StringComparison.Ordinal))
                s = s.Substring(prefixes[i].Length).Trim();
        }
        return s;
    }

    private void CreateMergedPacketGroup(DraftPacketPreview pkt, int totalSlots, bool isInteractable, Font uiFont)
    {
        Color accent = MessageCardStyleSetSO.GetDefaultCardColor(pkt.PrimaryColor);

        GameObject grp = new GameObject($"MergeGroup_{pkt.PacketIndex}", typeof(RectTransform));
        grp.transform.SetParent(chipsContainer, false);
        RectTransform gRt = grp.GetComponent<RectTransform>();
        gRt.sizeDelta = new Vector2(0f, 44f);

        Image bg = grp.AddComponent<Image>();
        bg.raycastTarget = false;
        if (skin != null && skin.draftMergeGroupSprite != null)
        {
            bg.sprite = skin.draftMergeGroupSprite;
            bg.type = Image.Type.Sliced;
            bg.color = accent;
        }
        else
        {
            bg.color = MessageCardStyleSetSO.GetCardLightBg(pkt.PrimaryColor);
            Outline outline = grp.AddComponent<Outline>();
            outline.effectColor = new Color(accent.r, accent.g, accent.b, 0.62f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
        }

        HorizontalLayoutGroup hlg = grp.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(6, 6, 3, 3);
        hlg.spacing = 5f;
        hlg.childAlignment = TextAnchor.MiddleLeft;
        hlg.childControlWidth = true;
        hlg.childControlHeight = false;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        // 左端合并小标（链条线框图标 + 合×N，13px Bold 清晰醒目）
        GameObject badge = new GameObject("MergeTag", typeof(RectTransform));
        badge.transform.SetParent(grp.transform, false);
        RectTransform bRt = badge.GetComponent<RectTransform>();
        bRt.sizeDelta = new Vector2(0f, 28f);
        Image bImg = badge.AddComponent<Image>();
        ApplyCapsuleSprite(bImg, accent);
        bImg.raycastTarget = false;

        HorizontalLayoutGroup bHlg = badge.AddComponent<HorizontalLayoutGroup>();
        bHlg.padding = new RectOffset(7, 8, 2, 2);
        bHlg.spacing = 4f;
        bHlg.childAlignment = TextAnchor.MiddleCenter;
        bHlg.childControlWidth = true;
        bHlg.childControlHeight = true;
        bHlg.childForceExpandWidth = false;
        bHlg.childForceExpandHeight = false;

        if (skin != null && skin.chainLinkIcon != null)
            CreateIconImage("LinkIcon", badge.transform, skin.chainLinkIcon, 13f, Color.white);

        Text bTxt = CreateText("Lbl", badge.transform, uiFont, 13, Color.white, $"合×{pkt.Slots.Count}");
        bTxt.fontStyle = FontStyle.Bold;
        bTxt.alignment = TextAnchor.MiddleCenter;
        bTxt.horizontalOverflow = HorizontalWrapMode.Overflow;

        for (int i = 0; i < pkt.Slots.Count; i++)
            CreateSingleSlotCapsule(grp.transform, pkt.Slots[i], totalSlots, isInteractable, uiFont);

        spawnedNodes.Add(grp);
    }

    private void CreateSingleSlotCapsule(
        Transform parent,
        DraftSlotPreview slot,
        int totalSlots,
        bool isInteractable,
        Font uiFont)
    {
        MessageSO data = slot.Message?.Data;
        if (data == null) return;

        bool isError = slot.HasTokenDeficit || slot.IsLocked;
        Color accent = isError ? DangerRed : MessageCardStyleSetSO.GetDefaultCardColor(data.color);

        GameObject cap = new GameObject($"DraftSlot_{slot.QueueSlotIndex}", typeof(RectTransform));
        cap.transform.SetParent(parent, false);
        RectTransform rt = cap.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(0f, 36f);

        Image bg = cap.AddComponent<Image>();
        Sprite slotSprite = isError
            ? (skin != null ? skin.draftSlotDeficitSprite : null)
            : (skin != null ? skin.draftSlotCapsuleSprite : null);
        if (slotSprite != null)
        {
            bg.sprite = slotSprite;
            bg.type = Image.Type.Sliced;
            bg.color = Color.white;
        }
        else
        {
            bg.color = isError ? DangerRedBg : Color.white;
            Outline outline = cap.AddComponent<Outline>();
            outline.effectColor = isError ? DangerRed : new Color(accent.r, accent.g, accent.b, 0.55f);
            outline.effectDistance = new Vector2(1f, -1f);
        }

        HorizontalLayoutGroup hlg = cap.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(6, 6, 3, 3);
        hlg.spacing = 4f;
        hlg.childAlignment = TextAnchor.MiddleLeft;
        hlg.childControlWidth = true;
        hlg.childControlHeight = false;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        int capturedQueueIdx = slot.QueueSlotIndex;

        if (totalSlots >= 2 && slot.QueueSlotIndex > 0)
        {
            Button leftBtn = CreateMiniReorderButton(cap.transform, isLeft: true, uiFont, isInteractable);
            leftBtn.onClick.AddListener(() =>
            {
                ClearSelection();
                SlotMoveRequested?.Invoke(capturedQueueIdx, -1);
            });
        }

        // 主体点击区：点击退回手牌
        GameObject bodyGo = new GameObject("BodyBtn", typeof(RectTransform));
        bodyGo.transform.SetParent(cap.transform, false);
        RectTransform bodyRt = bodyGo.GetComponent<RectTransform>();
        bodyRt.sizeDelta = new Vector2(0f, 30f);

        Image bodyHit = bodyGo.AddComponent<Image>();
        bodyHit.color = new Color(1f, 1f, 1f, 0.001f);
        Button bodyBtn = bodyGo.AddComponent<Button>();
        bodyBtn.targetGraphic = bodyHit;
        bodyBtn.interactable = isInteractable;
        DisableNav(bodyBtn);
        bodyBtn.onClick.AddListener(() =>
        {
            ClearSelection();
            SlotRemoveRequested?.Invoke(capturedQueueIdx);
        });

        HorizontalLayoutGroup bodyHlg = bodyGo.AddComponent<HorizontalLayoutGroup>();
        bodyHlg.padding = new RectOffset(2, 2, 0, 0);
        bodyHlg.spacing = 5f;
        bodyHlg.childAlignment = TextAnchor.MiddleLeft;
        bodyHlg.childControlWidth = true;
        bodyHlg.childControlHeight = true;
        bodyHlg.childForceExpandWidth = false;
        bodyHlg.childForceExpandHeight = false;

        // 实体序号圆标 1..4（22×22 + 12px Bold，与卡面左上角序号圆标呼应）
        GameObject numBadge = new GameObject("OrderBadge", typeof(RectTransform));
        numBadge.transform.SetParent(bodyGo.transform, false);
        RectTransform numRt = numBadge.GetComponent<RectTransform>();
        numRt.sizeDelta = new Vector2(21f, 21f);
        LayoutElement numLe = numBadge.AddComponent<LayoutElement>();
        numLe.minWidth = 21f;
        numLe.preferredWidth = 21f;
        numLe.minHeight = 21f;
        numLe.preferredHeight = 21f;
        numLe.flexibleHeight = 0f;
        Image numBg = numBadge.AddComponent<Image>();
        if (skin != null && skin.queueOrderBadgeSprite != null)
            numBg.sprite = skin.queueOrderBadgeSprite;
        numBg.preserveAspect = true;
        numBg.color = accent;
        numBg.raycastTarget = false;

        Text numTxt = CreateText("Num", numBadge.transform, uiFont, 12, Color.white, (slot.QueueSlotIndex + 1).ToString());
        numTxt.fontStyle = FontStyle.Bold;
        numTxt.alignment = TextAnchor.MiddleCenter;
        StretchFull(numTxt.rectTransform);

        string shortName = TrimShortName(data.displayName, totalSlots >= 4 ? 5 : 6);
        string costStr = data.tokenCost == 0 && slot.TokenDeltaAfterCard > 0
            ? $"+{slot.TokenDeltaAfterCard}T"
            : $"{data.tokenCost}T";

        Text mainLbl = CreateText("Text", bodyGo.transform, uiFont, 14, isError ? DangerRed : TextPrimary, $"{shortName} · {costStr}");
        mainLbl.fontStyle = FontStyle.Bold;
        mainLbl.alignment = TextAnchor.MiddleLeft;
        mainLbl.horizontalOverflow = HorizontalWrapMode.Overflow;

        if (slot.HasTokenDeficit)
            CreateInlineAlertBadge(bodyGo.transform, $"缺{slot.DeficitAmount}T", uiFont);
        else if (slot.IsLocked)
            CreateInlineAlertBadge(bodyGo.transform, "未解锁", uiFont);

        if (totalSlots >= 2 && slot.QueueSlotIndex < totalSlots - 1)
        {
            Button rightBtn = CreateMiniReorderButton(cap.transform, isLeft: false, uiFont, isInteractable);
            rightBtn.onClick.AddListener(() =>
            {
                ClearSelection();
                SlotMoveRequested?.Invoke(capturedQueueIdx, 1);
            });
        }

        if (parent == chipsContainer)
            spawnedNodes.Add(cap);
    }

    private void CreateSeparatorArrow(Font uiFont)
    {
        GameObject go = new GameObject("SepArrow", typeof(RectTransform));
        go.transform.SetParent(chipsContainer, false);

        if (skin != null && skin.arrowSepIcon != null)
        {
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.minWidth = 14f;
            le.preferredWidth = 14f;
            le.minHeight = 14f;
            le.preferredHeight = 14f;
            Image img = go.AddComponent<Image>();
            img.sprite = skin.arrowSepIcon;
            img.preserveAspect = true;
            img.color = TextMuted;
            img.raycastTarget = false;
        }
        else
        {
            Text txt = CreateText("Arrow", go.transform, uiFont, 15, TextMuted, "›");
            txt.alignment = TextAnchor.MiddleCenter;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        }
        spawnedNodes.Add(go);
    }

    private void CreatePreviewTag(string label, Color bgCol, Color fgCol, Font uiFont, Sprite icon)
    {
        if (previewTagsRoot == null) return;
        GameObject go = new GameObject("PreviewTag", typeof(RectTransform));
        go.transform.SetParent(previewTagsRoot, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(0f, 28f);

        Image bg = go.AddComponent<Image>();
        ApplyCapsuleSprite(bg, bgCol);
        bg.raycastTarget = false;

        HorizontalLayoutGroup hlg = go.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(8, 9, 2, 2);
        hlg.spacing = 4f;
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        if (icon != null)
            CreateIconImage("Icon", go.transform, icon, 13f, fgCol);

        Text txt = CreateText("Lbl", go.transform, uiFont, 13, fgCol, label);
        txt.fontStyle = FontStyle.Bold;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        spawnedPreviewTags.Add(go);
    }

    private void CreateInlineAlertBadge(Transform parent, string text, Font uiFont)
    {
        GameObject go = new GameObject("AlertBadge", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(0f, 18f);

        Image img = go.AddComponent<Image>();
        ApplyCapsuleSprite(img, DangerRed);
        img.raycastTarget = false;

        HorizontalLayoutGroup hlg = go.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(5, 5, 1, 1);
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;
        Text t = CreateText("Lbl", go.transform, uiFont, 10, Color.white, text);
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
    }

    private Button CreateMiniReorderButton(Transform parent, bool isLeft, Font uiFont, bool interactable)
    {
        GameObject go = new GameObject(isLeft ? "Btn_MoveLeft" : "Btn_MoveRight", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(18f, 20f);
        LayoutElement le = go.AddComponent<LayoutElement>();
        le.minWidth = 18f;
        le.preferredWidth = 18f;
        le.minHeight = 20f;
        le.preferredHeight = 20f;

        Image img = go.AddComponent<Image>();
        if (skin != null && skin.draftMiniBtnSprite != null)
        {
            img.sprite = skin.draftMiniBtnSprite;
            img.type = Image.Type.Sliced;
            img.color = Color.white;
        }
        else
        {
            img.color = new Color(0.922f, 0.941f, 0.969f, 1f);
        }

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.interactable = interactable;
        DisableNav(btn);
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(0.88f, 0.93f, 1f, 1f);
        cb.pressedColor = new Color(0.78f, 0.86f, 0.98f, 1f);
        cb.selectedColor = Color.white;
        cb.fadeDuration = 0.05f;
        btn.colors = cb;

        Sprite ic = skin != null ? (isLeft ? skin.moveLeftIcon : skin.moveRightIcon) : null;
        if (ic != null)
        {
            GameObject icGo = new GameObject("Icon", typeof(RectTransform));
            icGo.transform.SetParent(go.transform, false);
            RectTransform icRt = icGo.GetComponent<RectTransform>();
            icRt.anchorMin = new Vector2(0.5f, 0.5f);
            icRt.anchorMax = new Vector2(0.5f, 0.5f);
            icRt.sizeDelta = new Vector2(10f, 10f);
            Image icImg = icGo.AddComponent<Image>();
            icImg.sprite = ic;
            icImg.preserveAspect = true;
            icImg.color = TextMuted;
            icImg.raycastTarget = false;
        }
        else
        {
            Text lbl = CreateText("Lbl", go.transform, uiFont, 13, TextPrimary, isLeft ? "‹" : "›");
            lbl.alignment = TextAnchor.MiddleCenter;
            StretchFull(lbl.rectTransform);
        }
        return btn;
    }

    private void ClearSpawned()
    {
        for (int i = 0; i < spawnedNodes.Count; i++)
        {
            if (spawnedNodes[i] != null)
                Destroy(spawnedNodes[i]);
        }
        spawnedNodes.Clear();

        for (int i = 0; i < spawnedPreviewTags.Count; i++)
        {
            if (spawnedPreviewTags[i] != null)
                Destroy(spawnedPreviewTags[i]);
        }
        spawnedPreviewTags.Clear();
    }

    private void BuildHierarchy()
    {
        Font uiFont = UIFontHelper.ResolveDefaultFont();

        barBgImage = gameObject.AddComponent<Image>();
        barBgImage.raycastTarget = true;

        HorizontalLayoutGroup rootHlg = gameObject.AddComponent<HorizontalLayoutGroup>();
        rootHlg.padding = new RectOffset(6, 10, 0, 0);
        rootHlg.spacing = 8f;
        rootHlg.childAlignment = TextAnchor.MiddleLeft;
        rootHlg.childControlWidth = true;
        rootHlg.childControlHeight = true;
        rootHlg.childForceExpandWidth = false;
        rootHlg.childForceExpandHeight = false;

        // 左侧圆角微蓝竖装饰条
        GameObject accentWrap = new GameObject("LeftAccentWrap", typeof(RectTransform));
        accentWrap.transform.SetParent(transform, false);
        LayoutElement accWrapLe = accentWrap.AddComponent<LayoutElement>();
        accWrapLe.minWidth = 4f;
        accWrapLe.preferredWidth = 4f;
        accWrapLe.flexibleHeight = 1f;

        GameObject accentBar = new GameObject("LeftAccentBar", typeof(RectTransform));
        accentBar.transform.SetParent(accentWrap.transform, false);
        RectTransform aRt = accentBar.GetComponent<RectTransform>();
        aRt.anchorMin = new Vector2(0f, 0f);
        aRt.anchorMax = new Vector2(1f, 1f);
        aRt.offsetMin = new Vector2(0f, 7f);
        aRt.offsetMax = new Vector2(0f, -7f);
        leftStripeImage = accentBar.AddComponent<Image>();
        leftStripeImage.color = BarAccentBlue;
        leftStripeImage.raycastTarget = false;

        // 左半区：排队胶囊区
        GameObject leftArea = new GameObject("QueueChipsArea", typeof(RectTransform));
        leftArea.transform.SetParent(transform, false);
        LayoutElement leftLe = leftArea.AddComponent<LayoutElement>();
        leftLe.flexibleWidth = 1f;
        leftLe.minWidth = 520f;
        leftLe.flexibleHeight = 1f;

        HorizontalLayoutGroup chipsHlg = leftArea.AddComponent<HorizontalLayoutGroup>();
        chipsHlg.padding = new RectOffset(4, 4, 4, 4);
        chipsHlg.spacing = 6f;
        chipsHlg.childAlignment = TextAnchor.MiddleLeft;
        chipsHlg.childControlWidth = true;
        chipsHlg.childControlHeight = false;
        chipsHlg.childForceExpandWidth = false;
        chipsHlg.childForceExpandHeight = false;
        chipsContainer = leftArea.transform;

        // 空态提示
        GameObject emptyGo = new GameObject("EmptyHint", typeof(RectTransform));
        emptyGo.transform.SetParent(leftArea.transform, false);
        LayoutElement emptyLe = emptyGo.AddComponent<LayoutElement>();
        emptyLe.ignoreLayout = true;
        RectTransform emptyRt = emptyGo.GetComponent<RectTransform>();
        emptyRt.anchorMin = Vector2.zero;
        emptyRt.anchorMax = Vector2.one;
        emptyRt.offsetMin = new Vector2(8f, 0f);
        emptyRt.offsetMax = new Vector2(-8f, 0f);
        emptyHintText = emptyGo.AddComponent<Text>();
        emptyHintText.font = uiFont;
        emptyHintText.fontSize = 14;
        emptyHintText.color = TextMuted;
        emptyHintText.alignment = TextAnchor.MiddleLeft;
        emptyHintText.text = "点击下方话术卡排入发送队列（最多 4 张）· 同色相邻将自动合并为 1 条消息";
        emptyHintText.raycastTarget = false;

        // 右半区：战报短标 + 摘要 + 清空钮
        GameObject rightArea = new GameObject("PreviewAndClearArea", typeof(RectTransform));
        rightArea.transform.SetParent(transform, false);
        HorizontalLayoutGroup rightHlg = rightArea.AddComponent<HorizontalLayoutGroup>();
        rightHlg.spacing = 10f;
        rightHlg.childAlignment = TextAnchor.MiddleRight;
        rightHlg.childControlWidth = true;
        rightHlg.childControlHeight = false;
        rightHlg.childForceExpandWidth = false;
        rightHlg.childForceExpandHeight = false;

        GameObject tagsGo = new GameObject("PreviewTags", typeof(RectTransform));
        tagsGo.transform.SetParent(rightArea.transform, false);
        HorizontalLayoutGroup tagsHlg = tagsGo.AddComponent<HorizontalLayoutGroup>();
        tagsHlg.spacing = 6f;
        tagsHlg.childAlignment = TextAnchor.MiddleRight;
        tagsHlg.childControlWidth = true;
        tagsHlg.childControlHeight = false;
        tagsHlg.childForceExpandWidth = false;
        tagsHlg.childForceExpandHeight = false;
        previewTagsRoot = tagsGo.transform;

        previewSummaryText = CreateText("PreviewSummary", rightArea.transform, uiFont, 14, TextPrimary, string.Empty);
        previewSummaryText.fontStyle = FontStyle.Bold;
        previewSummaryText.supportRichText = true;
        previewSummaryText.alignment = TextAnchor.MiddleRight;
        previewSummaryText.horizontalOverflow = HorizontalWrapMode.Overflow;

        // 清空钮（圆角微钮 + 线框关闭图标 + 清空）
        GameObject clrGo = new GameObject("Btn_ClearQueue", typeof(RectTransform));
        clrGo.transform.SetParent(rightArea.transform, false);
        RectTransform clrRt = clrGo.GetComponent<RectTransform>();
        clrRt.sizeDelta = new Vector2(66f, 32f);
        LayoutElement clrLe = clrGo.AddComponent<LayoutElement>();
        clrLe.minWidth = 66f;
        clrLe.preferredWidth = 66f;
        clrLe.minHeight = 32f;
        clrLe.preferredHeight = 32f;

        Image clrBg = clrGo.AddComponent<Image>();
        if (skin != null && skin.draftMiniBtnSprite != null)
        {
            clrBg.sprite = skin.draftMiniBtnSprite;
            clrBg.type = Image.Type.Sliced;
            clrBg.color = Color.white;
        }
        else
        {
            clrBg.color = Color.white;
            Outline clrOut = clrGo.AddComponent<Outline>();
            clrOut.effectColor = BarBorderFallback;
            clrOut.effectDistance = new Vector2(1f, -1f);
        }

        clearButton = clrGo.AddComponent<Button>();
        clearButton.targetGraphic = clrBg;
        DisableNav(clearButton);
        ColorBlock cb = clearButton.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(0.92f, 0.95f, 0.99f, 1f);
        cb.pressedColor = new Color(0.84f, 0.89f, 0.96f, 1f);
        cb.selectedColor = Color.white;
        cb.fadeDuration = 0.06f;
        clearButton.colors = cb;
        clearButton.onClick.AddListener(() =>
        {
            ClearSelection();
            ClearRequested?.Invoke();
        });

        HorizontalLayoutGroup clrHlg = clrGo.AddComponent<HorizontalLayoutGroup>();
        clrHlg.padding = new RectOffset(7, 7, 0, 0);
        clrHlg.spacing = 4f;
        clrHlg.childAlignment = TextAnchor.MiddleCenter;
        clrHlg.childControlWidth = true;
        clrHlg.childControlHeight = true;
        clrHlg.childForceExpandWidth = false;
        clrHlg.childForceExpandHeight = false;

        if (skin != null && skin.closeSmallIcon != null)
            CreateIconImage("CloseIcon", clrGo.transform, skin.closeSmallIcon, 12f, TextMuted);

        Text clrTxt = CreateText("Label", clrGo.transform, uiFont, 13, TextMuted, "清空");
        clrTxt.fontStyle = FontStyle.Bold;
        clrTxt.alignment = TextAnchor.MiddleCenter;
        clrTxt.horizontalOverflow = HorizontalWrapMode.Overflow;

        clearButton.gameObject.SetActive(false);
        ApplyBarChrome();
    }

    private void ApplyBarChrome()
    {
        if (barBgImage != null)
        {
            if (skin != null && skin.draftBarContainerSprite != null)
            {
                barBgImage.sprite = skin.draftBarContainerSprite;
                barBgImage.type = Image.Type.Sliced;
                barBgImage.color = Color.white;
            }
            else
            {
                barBgImage.color = BarBgFallback;
                if (GetComponent<Outline>() == null)
                {
                    Outline border = gameObject.AddComponent<Outline>();
                    border.effectColor = BarBorderFallback;
                    border.effectDistance = new Vector2(1f, -1f);
                }
            }
        }

        if (leftStripeImage != null && skin != null && skin.cardStripeLeftSprite != null)
        {
            leftStripeImage.sprite = skin.cardStripeLeftSprite;
            leftStripeImage.type = Image.Type.Sliced;
        }
    }

    private void ApplyCapsuleSprite(Image img, Color tint)
    {
        if (img == null) return;
        Sprite s = skin != null ? (skin.capsuleWhiteSprite != null ? skin.capsuleWhiteSprite : skin.statusPillSprite) : null;
        if (s != null)
        {
            img.sprite = s;
            img.type = Image.Type.Sliced;
        }
        img.color = tint;
    }

    private static void CreateIconImage(string name, Transform parent, Sprite sprite, float size, Color tint)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(size, size);
        LayoutElement le = go.AddComponent<LayoutElement>();
        le.minWidth = size;
        le.preferredWidth = size;
        le.minHeight = size;
        le.preferredHeight = size;
        le.flexibleHeight = 0f;
        Image img = go.AddComponent<Image>();
        img.sprite = sprite;
        img.preserveAspect = true;
        img.color = tint;
        img.raycastTarget = false;
    }

    private static string TrimShortName(string name, int maxChars)
    {
        if (string.IsNullOrEmpty(name)) return string.Empty;
        int dotIdx = name.IndexOf('·');
        if (dotIdx > 0) name = name.Substring(0, dotIdx).Trim();
        name = name.Replace("《", "").Replace("》", "");
        return name.Length > maxChars ? name.Substring(0, maxChars) : name;
    }

    private static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private static Text CreateText(string name, Transform parent, Font font, int size, Color color, string text)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Text t = go.AddComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.color = color;
        t.text = text ?? string.Empty;
        t.raycastTarget = false;
        t.supportRichText = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }

    private static void DisableNav(Button btn)
    {
        if (btn == null) return;
        Navigation nav = btn.navigation;
        nav.mode = Navigation.Mode.None;
        btn.navigation = nav;
    }

    private static void ClearSelection()
    {
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(null);
    }
}
