using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 外部上下文库与战前/战中挂载弹窗（零场景预配置、运行时自适应构建）：
/// - 展示玩家从外链与对话中摘录的全部上下文碎片（Context Clues）；
/// - 允许勾选/取消挂载进对战，并实时预览「上下文轮数（maxContextTurns）缩减 ↔ 开局破防/洞察优势」的博弈结果；
/// - 若在已开战的会话中修改了挂载，提供「应用并重开本局」按钮一键生效。
/// </summary>
public class ContextCluePopup : MonoBehaviour
{
    private BattleUISkinSetSO skin;
    private GameObject modalRoot;
    private CanvasGroup backdropCg;
    private CanvasGroup cardCg;
    private RectTransform cardRect;

    private Text summaryText;
    private Text feedbackText;
    private Button applyRestartButton;
    private Text emptyHintText;
    private ScrollRect scrollRect;
    private Transform contentRoot;

    private readonly List<GameObject> spawnedCards = new List<GameObject>();

    private SessionCaseSO boundCase;
    private bool boundIsInActiveBattle;
    private string boundAppliedSignature = string.Empty;
    private string focusedClueId;

    private bool isOpening;
    private bool isClosing;
    private float animElapsed;
    private const float OpenDuration = 0.20f;
    private const float CloseDuration = 0.14f;

    public event Action ApplyAndRestartRequested;

    public bool IsVisible => modalRoot != null && modalRoot.activeSelf && !isClosing;

    // 柔和桌面暖白/石板蓝配色（与 ExternalLinkPopup / PileViewerPopup 风格统一）
    private static readonly Color WindowBg = new Color(0.988f, 0.992f, 0.996f, 1f);
    private static readonly Color WindowBorder = new Color(0.820f, 0.855f, 0.910f, 1f);
    private static readonly Color HeaderBg = new Color(0.949f, 0.965f, 0.988f, 1f);
    private static readonly Color SummaryBg = new Color(0.945f, 0.969f, 0.996f, 1f);
    private static readonly Color CardBgIdle = new Color(0.976f, 0.982f, 0.992f, 1f);
    private static readonly Color CardBgMounted = new Color(0.929f, 0.969f, 0.996f, 1f);
    private static readonly Color CardBgFocused = new Color(0.996f, 0.976f, 0.906f, 1f);
    private static readonly Color QuoteBg = new Color(1f, 1f, 1f, 0.92f);
    private static readonly Color TextPrimary = new Color(0.098f, 0.133f, 0.196f, 1f);
    private static readonly Color TextSecondary = new Color(0.396f, 0.447f, 0.525f, 1f);
    private static readonly Color AccentBlue = new Color(0.180f, 0.467f, 0.918f, 1f);
    private static readonly Color AccentAmberBg = new Color(0.996f, 0.949f, 0.808f, 1f);
    private static readonly Color AccentAmberFg = new Color(0.706f, 0.325f, 0.035f, 1f);
    private static readonly Color AccentEmeraldBg = new Color(0.863f, 0.984f, 0.918f, 1f);
    private static readonly Color AccentEmeraldFg = new Color(0.016f, 0.471f, 0.341f, 1f);
    private static readonly Color MutedPillBg = new Color(0.918f, 0.933f, 0.957f, 1f);

    public static ContextCluePopup CreateUnder(Transform popupOverlayParent, BattleUISkinSetSO skinSet = null)
    {
        if (popupOverlayParent == null) return null;
        GameObject go = new GameObject("ContextCluePopup", typeof(RectTransform));
        go.transform.SetParent(popupOverlayParent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        ContextCluePopup popup = go.AddComponent<ContextCluePopup>();
        popup.skin = skinSet;
        popup.BuildHierarchy();
        popup.HideImmediate();
        return popup;
    }

    private void OnEnable()
    {
        GameEventBus.Subscribe<ContextClueCollectedEvent>(HandleClueDataChanged);
        GameEventBus.Subscribe<ContextClueMountChangedEvent>(HandleMountDataChanged);
        GameEventBus.Subscribe<ContextClueInterpretationChangedEvent>(HandleInterpretationDataChanged);
    }

    private void OnDisable()
    {
        GameEventBus.Unsubscribe<ContextClueCollectedEvent>(HandleClueDataChanged);
        GameEventBus.Unsubscribe<ContextClueMountChangedEvent>(HandleMountDataChanged);
        GameEventBus.Unsubscribe<ContextClueInterpretationChangedEvent>(HandleInterpretationDataChanged);
    }

    private void HandleClueDataChanged(ContextClueCollectedEvent evt)
    {
        if (IsVisible) RebuildList();
    }

    private void HandleMountDataChanged(ContextClueMountChangedEvent evt)
    {
        if (IsVisible) RebuildList();
    }

    private void HandleInterpretationDataChanged(ContextClueInterpretationChangedEvent evt)
    {
        if (IsVisible) RebuildList();
    }

    private void Update()
    {
        if (modalRoot == null || !modalRoot.activeSelf) return;
        float dt = Time.unscaledDeltaTime;

        if (isOpening)
        {
            animElapsed += dt;
            float t = Mathf.Clamp01(animElapsed / OpenDuration);
            float ease = 1f - Mathf.Pow(1f - t, 3f);
            if (backdropCg != null) backdropCg.alpha = ease;
            if (cardCg != null) cardCg.alpha = ease;
            if (cardRect != null)
            {
                float s = Mathf.Lerp(0.95f, 1f, ease);
                cardRect.localScale = new Vector3(s, s, 1f);
            }
            if (t >= 1f) isOpening = false;
        }
        else if (isClosing)
        {
            animElapsed += dt;
            float t = Mathf.Clamp01(animElapsed / CloseDuration);
            float inv = 1f - t * t;
            if (backdropCg != null) backdropCg.alpha = inv;
            if (cardCg != null) cardCg.alpha = inv;
            if (cardRect != null)
            {
                float s = Mathf.Lerp(1f, 0.96f, t);
                cardRect.localScale = new Vector3(s, s, 1f);
            }
            if (t >= 1f)
            {
                isClosing = false;
                modalRoot.SetActive(false);
            }
        }
    }

    public void Show(SessionCaseSO activeCase, bool isInActiveBattle, string appliedSignature, string focusClueId = null)
    {
        if (modalRoot == null) BuildHierarchy();

        boundCase = activeCase;
        boundIsInActiveBattle = isInActiveBattle;
        boundAppliedSignature = appliedSignature ?? string.Empty;
        focusedClueId = focusClueId;
        if (feedbackText != null) feedbackText.gameObject.SetActive(false);

        // 始终置于 PopupOverlayRoot 最顶层，确保从外链浏览器点击时也能清晰显示在上方
        transform.SetAsLastSibling();

        RebuildList();

        modalRoot.SetActive(true);
        isClosing = false;
        isOpening = true;
        animElapsed = 0f;
        if (backdropCg != null) backdropCg.alpha = 0f;
        if (cardCg != null) cardCg.alpha = 0f;
        if (cardRect != null) cardRect.localScale = new Vector3(0.95f, 0.95f, 1f);

        Canvas.ForceUpdateCanvases();
        if (scrollRect != null) scrollRect.verticalNormalizedPosition = 1f;
    }

    public void Hide()
    {
        if (modalRoot == null || !modalRoot.activeSelf || isClosing) return;
        isOpening = false;
        isClosing = true;
        animElapsed = 0f;
    }

    public void HideImmediate()
    {
        isOpening = false;
        isClosing = false;
        if (modalRoot != null) modalRoot.SetActive(false);
    }

    private void RebuildList()
    {
        ClearSpawnedCards();

        Font uiFont = UIFontHelper.ResolveDefaultFont();
        Font narrativeFont = UIFontHelper.ResolveNarrativeFont();

        List<ContextClueEntry> collected = ContextClueManager.GetCollectedEntries();
        int mountedCount = ContextClueManager.MountedCount;
        int totalCost = ContextClueManager.ComputeMountedTurnCost(boundCase);
        int globalCost = ContextClueManager.ComputeMountedTurnCost(null);

        // 顶部预算摘要
        if (summaryText != null)
        {
            summaryText.font = uiFont;
            if (boundCase != null && boundCase.maxContextTurns > 0)
            {
                int effective = ContextClueManager.ComputeEffectiveMaxContextTurns(boundCase);
                string caseLabel = boundCase.DisplayContactName;
                string costNote = totalCost > 0
                    ? $"窗口 {boundCase.maxContextTurns} → {effective} 轮（-{totalCost} 轮）"
                    : $"窗口 {boundCase.maxContextTurns} 轮（未占用）";
                summaryText.text = $"已提取 {collected.Count} 条 · 已挂载 {mountedCount} 条 · 「{caseLabel}」{costNote}";
            }
            else
            {
                string costNote = globalCost > 0 ? $"预计挂载占用 -{globalCost} 轮上下文" : "当前未占用额外上下文轮数";
                summaryText.text = $"已提取 {collected.Count} 条 · 已挂载 {mountedCount} 条 · {costNote}";
            }
        }

        // 若已在对战中且当前挂载组合与开局不同，显示一键重开应用按钮
        if (applyRestartButton != null)
        {
            string currentSig = ContextClueManager.BuildMountedSignature(boundCase);
            bool showApply = boundIsInActiveBattle && boundCase != null && currentSig != boundAppliedSignature;
            applyRestartButton.gameObject.SetActive(showApply);
        }

        bool isEmpty = collected.Count == 0;
        if (emptyHintText != null)
        {
            emptyHintText.gameObject.SetActive(isEmpty);
            emptyHintText.font = uiFont;
        }
        if (isEmpty) return;

        for (int i = 0; i < collected.Count; i++)
        {
            ContextClueEntry clue = collected[i];
            if (clue == null) continue;
            CreateClueCard(clue, uiFont, narrativeFont);
        }

        Canvas.ForceUpdateCanvases();
    }

    private void CreateClueCard(ContextClueEntry clue, Font uiFont, Font narrativeFont)
    {
        bool mounted = ContextClueManager.IsMounted(clue.id);
        bool focused = !string.IsNullOrEmpty(focusedClueId) &&
                       string.Equals(clue.id, focusedClueId, StringComparison.OrdinalIgnoreCase);
        bool applicable = boundCase == null || clue.AppliesToCase(boundCase);
        string selectedInterpId = ContextClueManager.GetSelectedInterpretationId(clue.id);
        ClueInterpretationEntry activeInterp = ContextClueManager.GetSelectedInterpretation(clue);
        int effectiveCost = clue.GetEffectiveTurnCost(selectedInterpId);
        Color interpAccent = activeInterp != null
            ? MessageCardStyleSetSO.GetDefaultCardColor(activeInterp.GetCardColor())
            : AccentBlue;

        GameObject card = new GameObject($"ClueCard_{clue.id}", typeof(RectTransform));
        card.transform.SetParent(contentRoot, false);
        Image cardBg = card.AddComponent<Image>();
        if (skin != null && skin.popupEntryRowSprite != null)
        {
            cardBg.sprite = skin.popupEntryRowSprite;
            cardBg.type = Image.Type.Sliced;
        }
        else
        {
            Outline border = card.AddComponent<Outline>();
            border.effectColor = mounted ? new Color(0.231f, 0.510f, 0.965f, 0.55f) : WindowBorder;
            border.effectDistance = new Vector2(1f, -1f);
        }
        cardBg.color = focused ? CardBgFocused : (mounted ? CardBgMounted : Color.white);
        cardBg.raycastTarget = false;

        VerticalLayoutGroup vlg = card.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(18, 18, 14, 14);
        vlg.spacing = 8f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        // 第 1 行：标题 + 来源标签 + 轮数消耗胶囊 + 挂载开关按钮
        GameObject topRow = new GameObject("TopRow", typeof(RectTransform));
        topRow.transform.SetParent(card.transform, false);
        HorizontalLayoutGroup topHlg = topRow.AddComponent<HorizontalLayoutGroup>();
        topHlg.spacing = 8f;
        topHlg.childAlignment = TextAnchor.MiddleLeft;
        topHlg.childControlWidth = true;
        topHlg.childControlHeight = true;
        topHlg.childForceExpandWidth = false;
        topHlg.childForceExpandHeight = false;

        Text titleTxt = CreateText("Title", topRow.transform, uiFont, 16, TextPrimary, clue.DisplayTitle);
        titleTxt.horizontalOverflow = HorizontalWrapMode.Overflow;

        if (!string.IsNullOrWhiteSpace(clue.sourceLabel))
            CreatePill(topRow.transform, "SourcePill", uiFont, clue.sourceLabel, MutedPillBg, TextSecondary);

        string costText = effectiveCost > 0 ? $"-{effectiveCost} 轮上下文" : "0 轮消耗";
        CreatePill(
            topRow.transform,
            "CostPill",
            uiFont,
            costText,
            effectiveCost > 0 ? AccentAmberBg : AccentEmeraldBg,
            effectiveCost > 0 ? AccentAmberFg : AccentEmeraldFg);

        if (!string.IsNullOrWhiteSpace(clue.targetCaseId))
        {
            string scopeText = applicable ? "适用于当前对话" : $"限定：{clue.targetCaseId}";
            CreatePill(
                topRow.transform,
                "ScopePill",
                uiFont,
                scopeText,
                applicable ? AccentEmeraldBg : MutedPillBg,
                applicable ? AccentEmeraldFg : TextSecondary);
        }

        GameObject spacer = new GameObject("Spacer", typeof(RectTransform));
        spacer.transform.SetParent(topRow.transform, false);
        spacer.AddComponent<LayoutElement>().flexibleWidth = 1f;

        // 挂载 / 取消挂载按钮
        Button toggleBtn = CreateActionButton(
            topRow.transform,
            "Btn_ToggleMount",
            uiFont,
            mounted ? "已挂载" : "+ 挂载",
            mounted ? AccentBlue : new Color(0.933f, 0.957f, 0.996f, 1f),
            mounted ? Color.white : AccentBlue,
            88f,
            28f);

        string capturedId = clue.id;
        toggleBtn.onClick.AddListener(() => HandleToggleMountClicked(capturedId));

        // 第 2 行：摘录原文（宋体引用块）
        if (!string.IsNullOrWhiteSpace(clue.quote))
        {
            GameObject quoteBox = new GameObject("QuoteBox", typeof(RectTransform));
            quoteBox.transform.SetParent(card.transform, false);
            Image qBg = quoteBox.AddComponent<Image>();
            if (skin != null && skin.effectStripSprite != null)
            {
                qBg.sprite = skin.effectStripSprite;
                qBg.type = Image.Type.Sliced;
            }
            qBg.color = QuoteBg;
            qBg.raycastTarget = false;

            HorizontalLayoutGroup qHlg = quoteBox.AddComponent<HorizontalLayoutGroup>();
            qHlg.padding = new RectOffset(10, 12, 8, 8);
            qHlg.spacing = 10f;
            qHlg.childAlignment = TextAnchor.UpperLeft;
            qHlg.childControlWidth = true;
            qHlg.childControlHeight = true;
            qHlg.childForceExpandWidth = false;
            qHlg.childForceExpandHeight = false;

            GameObject bar = new GameObject("AccentStripe", typeof(RectTransform));
            bar.transform.SetParent(quoteBox.transform, false);
            Image barImg = bar.AddComponent<Image>();
            if (skin != null && skin.cardStripeLeftSprite != null)
            {
                barImg.sprite = skin.cardStripeLeftSprite;
                barImg.type = Image.Type.Sliced;
            }
            barImg.color = activeInterp != null ? interpAccent : (mounted ? AccentBlue : new Color(0.851f, 0.467f, 0.024f, 0.80f));
            barImg.raycastTarget = false;
            LayoutElement barLe = bar.AddComponent<LayoutElement>();
            barLe.minWidth = 4f;
            barLe.preferredWidth = 4f;
            barLe.flexibleHeight = 1f;

            Text qTxt = CreateText("QuoteText", quoteBox.transform, narrativeFont, 15, TextPrimary, $"“{clue.quote.Trim()}”");
            qTxt.lineSpacing = 1.32f;
            qTxt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
        }

        // 第 2.5 行：多义解读视角切换条（同一段话可随时在上下文库切立场）
        if (clue.HasInterpretations)
        {
            GameObject stanceRow = new GameObject("StanceSwitchRow", typeof(RectTransform));
            stanceRow.transform.SetParent(card.transform, false);
            HorizontalLayoutGroup stHlg = stanceRow.AddComponent<HorizontalLayoutGroup>();
            stHlg.spacing = 6f;
            stHlg.childAlignment = TextAnchor.MiddleLeft;
            stHlg.childControlWidth = true;
            stHlg.childControlHeight = true;
            stHlg.childForceExpandWidth = false;
            stHlg.childForceExpandHeight = false;

            Text stLbl = CreateText("StanceLbl", stanceRow.transform, uiFont, 12, TextSecondary, "解读视角：");
            stLbl.horizontalOverflow = HorizontalWrapMode.Overflow;

            for (int k = 0; k < clue.interpretations.Length; k++)
            {
                ClueInterpretationEntry opt = clue.interpretations[k];
                if (opt == null) continue;
                bool isSel = activeInterp != null && string.Equals(opt.id, activeInterp.id, StringComparison.OrdinalIgnoreCase);
                Color optCol = MessageCardStyleSetSO.GetDefaultCardColor(opt.GetCardColor());
                string pillText = !string.IsNullOrWhiteSpace(opt.ruleBadgeName)
                    ? $"{(isSel ? "● " : "○ ")}{opt.ruleBadgeName.Trim()}"
                    : $"{(isSel ? "● " : "○ ")}{opt.DisplayStanceName}";

                Button swBtn = CreateStanceSwitchPill(stanceRow.transform, uiFont, pillText, optCol, isSel);
                string capClueId = clue.id;
                string capInterpId = opt.id;
                swBtn.onClick.AddListener(() => HandleInterpretationSwitchClicked(capClueId, capInterpId));
            }
        }

        // 第 3 行：情报说明 + 战术效果标签
        GameObject footRow = new GameObject("FootRow", typeof(RectTransform));
        footRow.transform.SetParent(card.transform, false);
        HorizontalLayoutGroup footHlg = footRow.AddComponent<HorizontalLayoutGroup>();
        footHlg.spacing = 10f;
        footHlg.childAlignment = TextAnchor.MiddleLeft;
        footHlg.childControlWidth = true;
        footHlg.childControlHeight = true;
        footHlg.childForceExpandWidth = false;
        footHlg.childForceExpandHeight = false;

        string summaryBody = activeInterp != null
            ? (!string.IsNullOrWhiteSpace(activeInterp.ruleDescription)
                ? activeInterp.ruleDescription.Trim()
                : (!string.IsNullOrWhiteSpace(activeInterp.summary) ? activeInterp.summary.Trim() : clue.summary))
            : (!string.IsNullOrWhiteSpace(clue.summary) ? clue.summary.Trim() : "可用于协助洞察对方处境。");
        Text sumTxt = CreateText("Summary", footRow.transform, uiFont, 13, TextSecondary, summaryBody);
        sumTxt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

        Color effectBg = activeInterp != null ? new Color(interpAccent.r, interpAccent.g, interpAccent.b, 0.13f) : AccentEmeraldBg;
        Color effectFg = activeInterp != null ? interpAccent : AccentEmeraldFg;
        CreatePill(footRow.transform, "EffectPill", uiFont, clue.FormatEffectSummary(selectedInterpId), effectBg, effectFg);

        spawnedCards.Add(card);
    }

    private void HandleInterpretationSwitchClicked(string clueId, string interpretationId)
    {
        ClearSelection();
        focusedClueId = null;

        if (!ContextClueManager.TrySetInterpretation(clueId, interpretationId, boundCase, out string failReason))
        {
            ShowFeedback(failReason, isWarning: true);
            return;
        }

        if (boundIsInActiveBattle && ContextClueManager.IsMounted(clueId))
        {
            ShowFeedback("已切换语义解读视角 · 点击上方「应用并重开本局」立即按新规则开战", isWarning: false);
        }
        else if (feedbackText != null)
        {
            feedbackText.gameObject.SetActive(false);
        }

        RebuildList();
    }

    private Button CreateStanceSwitchPill(Transform parent, Font uiFont, string label, Color accent, bool selected)
    {
        GameObject go = new GameObject("StancePill", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Image img = go.AddComponent<Image>();
        ApplyCapsule(img, selected ? accent : new Color(accent.r, accent.g, accent.b, 0.12f));
        if (skin == null || (skin.capsuleWhiteSprite == null && skin.statusPillSprite == null))
        {
            Outline outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(accent.r, accent.g, accent.b, selected ? 0.85f : 0.35f);
            outline.effectDistance = new Vector2(1f, -1f);
        }

        HorizontalLayoutGroup hlg = go.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(9, 9, 4, 4);
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        Text txt = CreateText("Label", go.transform, uiFont, 12, selected ? Color.white : accent, label);
        txt.alignment = TextAnchor.MiddleCenter;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        DisableNav(btn);
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(0.92f, 0.95f, 1f, 1f);
        cb.pressedColor = new Color(0.84f, 0.89f, 0.97f, 1f);
        cb.selectedColor = Color.white;
        cb.fadeDuration = 0.06f;
        btn.colors = cb;
        return btn;
    }

    private void HandleToggleMountClicked(string clueId)
    {
        ClearSelection();
        focusedClueId = null;

        if (!ContextClueManager.TryToggleMount(clueId, boundCase, out bool nowMounted, out string failReason))
        {
            ShowFeedback(failReason, isWarning: true);
            return;
        }

        if (boundIsInActiveBattle)
        {
            ShowFeedback(
                nowMounted
                    ? "已勾选挂载 · 点击上方「应用并重开本局」即可按新上下文窗口开战"
                    : "已取消挂载 · 点击上方「应用并重开本局」或留待下局生效",
                isWarning: false);
        }
        else if (feedbackText != null)
        {
            feedbackText.gameObject.SetActive(false);
        }

        RebuildList();
    }

    private void ShowFeedback(string message, bool isWarning)
    {
        if (feedbackText == null || string.IsNullOrWhiteSpace(message)) return;
        feedbackText.font = UIFontHelper.ResolveDefaultFont();
        feedbackText.text = message;
        feedbackText.color = isWarning ? new Color(0.761f, 0.220f, 0.220f, 1f) : AccentBlue;
        feedbackText.gameObject.SetActive(true);
    }

    private void ClearSpawnedCards()
    {
        for (int i = 0; i < spawnedCards.Count; i++)
        {
            if (spawnedCards[i] != null)
                Destroy(spawnedCards[i]);
        }
        spawnedCards.Clear();
    }

    private void BuildHierarchy()
    {
        Font uiFont = UIFontHelper.ResolveDefaultFont();

        modalRoot = new GameObject("ModalRoot", typeof(RectTransform));
        modalRoot.transform.SetParent(transform, false);
        StretchFull(modalRoot.GetComponent<RectTransform>());

        // 半透明遮罩
        GameObject backdropGo = new GameObject("Backdrop", typeof(RectTransform));
        backdropGo.transform.SetParent(modalRoot.transform, false);
        StretchFull(backdropGo.GetComponent<RectTransform>());
        Image bgImg = backdropGo.AddComponent<Image>();
        bgImg.color = new Color(0.059f, 0.090f, 0.165f, 0.48f);
        backdropCg = backdropGo.AddComponent<CanvasGroup>();
        Button bgBtn = backdropGo.AddComponent<Button>();
        bgBtn.transition = Selectable.Transition.None;
        DisableNav(bgBtn);
        bgBtn.onClick.AddListener(Hide);

        // 主窗口卡片 (800 × 640，9-Slice UI_Popup_Card 圆角白卡 + 柔和投影)
        GameObject cardGo = new GameObject("WindowCard", typeof(RectTransform));
        cardGo.transform.SetParent(modalRoot.transform, false);
        cardRect = cardGo.GetComponent<RectTransform>();
        cardRect.anchorMin = new Vector2(0.5f, 0.5f);
        cardRect.anchorMax = new Vector2(0.5f, 0.5f);
        cardRect.pivot = new Vector2(0.5f, 0.5f);
        cardRect.sizeDelta = new Vector2(800f, 640f);
        cardRect.anchoredPosition = Vector2.zero;

        Image cardBg = cardGo.AddComponent<Image>();
        if (skin != null && skin.popupCardSprite != null)
        {
            cardBg.sprite = skin.popupCardSprite;
            cardBg.type = Image.Type.Sliced;
            cardBg.color = Color.white;
        }
        else
        {
            cardBg.color = WindowBg;
            Outline cardOutline = cardGo.AddComponent<Outline>();
            cardOutline.effectColor = WindowBorder;
            cardOutline.effectDistance = new Vector2(1f, -1f);
        }
        cardCg = cardGo.AddComponent<CanvasGroup>();

        VerticalLayoutGroup winVlg = cardGo.AddComponent<VerticalLayoutGroup>();
        winVlg.padding = new RectOffset(18, 18, 16, 18);
        winVlg.childControlWidth = true;
        winVlg.childControlHeight = true;
        winVlg.childForceExpandWidth = true;
        winVlg.childForceExpandHeight = false;

        // 1. 顶部标题栏
        GameObject header = new GameObject("Header", typeof(RectTransform));
        header.transform.SetParent(cardGo.transform, false);
        Image headerImg = header.AddComponent<Image>();
        if (skin != null && skin.effectStripSprite != null)
        {
            headerImg.sprite = skin.effectStripSprite;
            headerImg.type = Image.Type.Sliced;
        }
        headerImg.color = HeaderBg;
        headerImg.raycastTarget = false;

        HorizontalLayoutGroup hdrHlg = header.AddComponent<HorizontalLayoutGroup>();
        hdrHlg.padding = new RectOffset(22, 16, 14, 14);
        hdrHlg.spacing = 12f;
        hdrHlg.childAlignment = TextAnchor.MiddleLeft;
        hdrHlg.childControlWidth = true;
        hdrHlg.childControlHeight = true;
        hdrHlg.childForceExpandWidth = false;
        hdrHlg.childForceExpandHeight = false;

        GameObject titleCol = new GameObject("TitleCol", typeof(RectTransform));
        titleCol.transform.SetParent(header.transform, false);
        titleCol.AddComponent<LayoutElement>().flexibleWidth = 1f;
        VerticalLayoutGroup tVlg = titleCol.AddComponent<VerticalLayoutGroup>();
        tVlg.spacing = 3f;
        tVlg.childControlWidth = true;
        tVlg.childControlHeight = true;
        tVlg.childForceExpandWidth = true;
        tVlg.childForceExpandHeight = false;

        CreateText("Title", titleCol.transform, uiFont, 18, TextPrimary, "外部上下文库 · Context Window");
        CreateText("Subtitle", titleCol.transform, uiFont, 12, TextSecondary,
            "挂载外部情报会占用对话上下文窗口（缩短可用轮数），换取开局破防与精准洞察 · 按 Esc 或 C 关闭");

        Button closeBtn = CreateCloseButton(header.transform, uiFont);
        closeBtn.onClick.AddListener(Hide);

        // 2. 预算摘要条
        GameObject summaryBar = new GameObject("SummaryBar", typeof(RectTransform));
        summaryBar.transform.SetParent(cardGo.transform, false);
        Image sumImg = summaryBar.AddComponent<Image>();
        sumImg.color = SummaryBg;
        sumImg.raycastTarget = false;

        HorizontalLayoutGroup sumHlg = summaryBar.AddComponent<HorizontalLayoutGroup>();
        sumHlg.padding = new RectOffset(22, 18, 10, 10);
        sumHlg.spacing = 12f;
        sumHlg.childAlignment = TextAnchor.MiddleLeft;
        sumHlg.childControlWidth = true;
        sumHlg.childControlHeight = true;
        sumHlg.childForceExpandWidth = false;
        sumHlg.childForceExpandHeight = false;

        summaryText = CreateText("SummaryText", summaryBar.transform, uiFont, 13, AccentBlue, string.Empty);
        summaryText.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

        applyRestartButton = CreateActionButton(
            summaryBar.transform,
            "Btn_ApplyRestart",
            uiFont,
            "应用并重开本局",
            AccentBlue,
            Color.white,
            136f,
            30f);
        applyRestartButton.onClick.AddListener(() =>
        {
            ClearSelection();
            Hide();
            ApplyAndRestartRequested?.Invoke();
        });
        applyRestartButton.gameObject.SetActive(false);

        // 2b. 反馈提示行（默认隐藏）
        GameObject fbWrap = new GameObject("FeedbackRow", typeof(RectTransform));
        fbWrap.transform.SetParent(cardGo.transform, false);
        VerticalLayoutGroup fbVlg = fbWrap.AddComponent<VerticalLayoutGroup>();
        fbVlg.padding = new RectOffset(22, 22, 4, 2);
        fbVlg.childControlWidth = true;
        fbVlg.childControlHeight = true;
        fbVlg.childForceExpandWidth = true;
        fbVlg.childForceExpandHeight = false;

        feedbackText = CreateText("FeedbackText", fbWrap.transform, uiFont, 12, AccentBlue, string.Empty);
        feedbackText.gameObject.SetActive(false);

        // 3. 可滚动线索列表区
        GameObject scrollGo = new GameObject("ClueScrollView", typeof(RectTransform));
        scrollGo.transform.SetParent(cardGo.transform, false);
        LayoutElement scrollLe = scrollGo.AddComponent<LayoutElement>();
        scrollLe.flexibleHeight = 1f;
        scrollLe.minHeight = 320f;

        Image scrollBg = scrollGo.AddComponent<Image>();
        scrollBg.color = new Color(1f, 1f, 1f, 0.001f); // 接住滚轮射线
        scrollGo.AddComponent<RectMask2D>();

        scrollRect = scrollGo.AddComponent<ScrollRect>();
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;
        scrollRect.scrollSensitivity = 36f;

        GameObject contentGo = new GameObject("Content", typeof(RectTransform));
        contentGo.transform.SetParent(scrollGo.transform, false);
        RectTransform contentRt = contentGo.GetComponent<RectTransform>();
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.anchoredPosition = Vector2.zero;
        contentRt.sizeDelta = new Vector2(0f, 0f);

        VerticalLayoutGroup contentVlg = contentGo.AddComponent<VerticalLayoutGroup>();
        contentVlg.padding = new RectOffset(22, 22, 14, 18);
        contentVlg.spacing = 12f;
        contentVlg.childControlWidth = true;
        contentVlg.childControlHeight = true;
        contentVlg.childForceExpandWidth = true;
        contentVlg.childForceExpandHeight = false;

        ContentSizeFitter csf = contentGo.AddComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scrollRect.viewport = scrollGo.GetComponent<RectTransform>();
        scrollRect.content = contentRt;
        contentRoot = contentGo.transform;

        // 空状态文案
        emptyHintText = CreateText(
            "EmptyHint",
            contentRoot,
            uiFont,
            15,
            TextSecondary,
            "尚未提取任何外部上下文线索。\n\n打开聊天里的外链网页（动态、新闻、社区热帖、评论区）或对话记录，\n点击带有琥珀色高亮下划线的关键短句即可提取并收纳到这里。");
        emptyHintText.alignment = TextAnchor.MiddleCenter;
        emptyHintText.lineSpacing = 1.45f;
        LayoutElement emptyLe = emptyHintText.gameObject.AddComponent<LayoutElement>();
        emptyLe.minHeight = 240f;
    }

    private static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private static Text CreateText(string name, Transform parent, Font font, int fontSize, Color color, string content)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Text t = go.AddComponent<Text>();
        t.font = font;
        t.fontSize = fontSize;
        t.color = color;
        t.text = content ?? string.Empty;
        t.raycastTarget = false;
        t.supportRichText = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }

    private void CreatePill(Transform parent, string name, Font font, string text, Color bgColor, Color fgColor)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Image img = go.AddComponent<Image>();
        ApplyCapsule(img, bgColor);
        img.raycastTarget = false;

        HorizontalLayoutGroup hlg = go.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(8, 8, 3, 3);
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        Text lbl = CreateText("Label", go.transform, font, 12, fgColor, text);
        lbl.alignment = TextAnchor.MiddleCenter;
        lbl.horizontalOverflow = HorizontalWrapMode.Overflow;
    }

    private Button CreateActionButton(
        Transform parent,
        string name,
        Font font,
        string label,
        Color bgColor,
        Color fgColor,
        float width,
        float height)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        LayoutElement le = go.AddComponent<LayoutElement>();
        le.minWidth = width;
        le.preferredWidth = width;
        le.minHeight = height;
        le.preferredHeight = height;

        Image img = go.AddComponent<Image>();
        ApplyCapsule(img, bgColor);

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        DisableNav(btn);
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(0.92f, 0.94f, 0.98f, 1f);
        cb.pressedColor = new Color(0.84f, 0.88f, 0.95f, 1f);
        cb.selectedColor = Color.white;
        cb.fadeDuration = 0.08f;
        btn.colors = cb;

        Text txt = CreateText("Label", go.transform, font, 13, fgColor, label);
        txt.alignment = TextAnchor.MiddleCenter;
        StretchFull(txt.rectTransform);
        return btn;
    }

    private Button CreateCloseButton(Transform parent, Font font)
    {
        GameObject go = new GameObject("Btn_Close", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        LayoutElement le = go.AddComponent<LayoutElement>();
        le.minWidth = 32f;
        le.preferredWidth = 32f;
        le.minHeight = 32f;
        le.preferredHeight = 32f;

        Image img = go.AddComponent<Image>();
        if (skin != null && skin.draftMiniBtnSprite != null)
        {
            img.sprite = skin.draftMiniBtnSprite;
            img.type = Image.Type.Sliced;
        }
        img.color = Color.white;

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        DisableNav(btn);

        if (skin != null && skin.closeSmallIcon != null)
        {
            GameObject icGo = new GameObject("Icon", typeof(RectTransform));
            icGo.transform.SetParent(go.transform, false);
            RectTransform icRt = icGo.GetComponent<RectTransform>();
            icRt.anchorMin = new Vector2(0.5f, 0.5f);
            icRt.anchorMax = new Vector2(0.5f, 0.5f);
            icRt.sizeDelta = new Vector2(14f, 14f);
            Image icImg = icGo.AddComponent<Image>();
            icImg.sprite = skin.closeSmallIcon;
            icImg.preserveAspect = true;
            icImg.color = TextSecondary;
            icImg.raycastTarget = false;
        }
        else
        {
            Text txt = CreateText("Label", go.transform, font, 13, TextSecondary, "✕");
            txt.alignment = TextAnchor.MiddleCenter;
            StretchFull(txt.rectTransform);
        }
        return btn;
    }

    private void ApplyCapsule(Image img, Color color)
    {
        if (img == null) return;
        Sprite s = skin != null ? (skin.capsuleWhiteSprite != null ? skin.capsuleWhiteSprite : skin.statusPillSprite) : null;
        if (s != null)
        {
            img.sprite = s;
            img.type = Image.Type.Sliced;
        }
        img.color = color;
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
