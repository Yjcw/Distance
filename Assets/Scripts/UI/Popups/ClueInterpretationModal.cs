using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 外部上下文「语义解读选择浮卡」（全 9-Slice 圆角贴图 + 4× 单色线框图标）：
/// 点击外链或聊天气泡中带多义解读的高亮短句时当场弹出，
/// 让玩家从 2~3 种立场视角中择一定调（后续仍可在顶栏「外部上下文库」随时切换）。
/// </summary>
public class ClueInterpretationModal : MonoBehaviour
{
    private BattleUISkinSetSO skin;
    private GameObject modalRoot;
    private CanvasGroup backdropCg;
    private CanvasGroup cardCg;
    private RectTransform cardRect;

    private Text titleText;
    private Text sourceText;
    private Text quoteText;
    private Transform optionsRoot;
    private Toggle autoMountToggle;
    private Text footerHintText;

    private readonly List<GameObject> spawnedOptionCards = new List<GameObject>();

    private ContextClueEntry boundEntry;
    private string boundSourceLabel;
    private string boundSourceLinkId;
    private SessionCaseSO boundActiveCase;

    private bool isOpening;
    private bool isClosing;
    private float animElapsed;
    private const float OpenDuration = 0.18f;
    private const float CloseDuration = 0.12f;

    public event Action<ContextClueEntry, ClueInterpretationEntry, bool, bool> InterpretationConfirmed;

    public bool IsVisible => modalRoot != null && modalRoot.activeSelf && !isClosing;

    private static readonly Color WindowBgFallback = new Color(0.992f, 0.994f, 0.998f, 1f);
    private static readonly Color WindowBorderFallback = new Color(0.804f, 0.847f, 0.910f, 1f);
    private static readonly Color QuoteBg = new Color(0.957f, 0.969f, 0.984f, 1f);
    private static readonly Color TextPrimary = new Color(0.118f, 0.161f, 0.231f, 1f);
    private static readonly Color TextSecondary = new Color(0.392f, 0.455f, 0.545f, 1f);
    private static readonly Color AccentAmberBg = new Color(0.996f, 0.953f, 0.780f, 1f);
    private static readonly Color AccentAmberFg = new Color(0.706f, 0.325f, 0.035f, 1f);
    private static readonly Color AccentEmeraldBg = new Color(0.863f, 0.988f, 0.906f, 1f);
    private static readonly Color AccentEmeraldFg = new Color(0.016f, 0.471f, 0.341f, 1f);
    private static readonly Color AccentBlue = new Color(0.231f, 0.510f, 0.965f, 1f);

    public static ClueInterpretationModal CreateUnder(Transform popupOverlayParent, BattleUISkinSetSO skinSet = null)
    {
        if (popupOverlayParent == null) return null;
        GameObject go = new GameObject("ClueInterpretationModal", typeof(RectTransform));
        go.transform.SetParent(popupOverlayParent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        ClueInterpretationModal modal = go.AddComponent<ClueInterpretationModal>();
        modal.skin = skinSet;
        modal.BuildHierarchy();
        modal.HideImmediate();
        return modal;
    }

    public void BindSkin(BattleUISkinSetSO skinSet)
    {
        skin = skinSet;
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
                float s = Mathf.Lerp(0.94f, 1f, ease);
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

    public void Show(ContextClueEntry entry, string sourceLabel, string sourceLinkId, SessionCaseSO activeCase = null)
    {
        if (entry == null || !entry.HasInterpretations) return;
        if (modalRoot == null) BuildHierarchy();

        boundEntry = entry;
        boundSourceLabel = !string.IsNullOrWhiteSpace(sourceLabel) ? sourceLabel : entry.sourceLabel;
        boundSourceLinkId = !string.IsNullOrWhiteSpace(sourceLinkId) ? sourceLinkId : entry.sourceLinkId;
        boundActiveCase = activeCase;

        transform.SetAsLastSibling();
        RebuildContent();

        modalRoot.SetActive(true);
        isClosing = false;
        isOpening = true;
        animElapsed = 0f;
        if (backdropCg != null) backdropCg.alpha = 0f;
        if (cardCg != null) cardCg.alpha = 0f;
        if (cardRect != null) cardRect.localScale = new Vector3(0.94f, 0.94f, 1f);

        Canvas.ForceUpdateCanvases();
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

    private void RebuildContent()
    {
        ClearOptions();
        if (boundEntry == null) return;

        Font uiFont = UIFontHelper.ResolveDefaultFont();
        Font narrativeFont = UIFontHelper.ResolveNarrativeFont();

        if (titleText != null)
        {
            titleText.font = uiFont;
            titleText.text = $"选择语义解读视角 · {boundEntry.DisplayTitle}";
        }
        if (sourceText != null)
        {
            sourceText.font = uiFont;
            sourceText.text = string.IsNullOrWhiteSpace(boundSourceLabel)
                ? "同一段话在不同解读下会触发截然不同的对战规则 · 后续可在上下文库随时切换"
                : $"摘自：{boundSourceLabel}  ·  同一段话可择一视角解读，后续可在「上下文」随时切换";
        }
        if (quoteText != null)
        {
            quoteText.font = narrativeFont;
            string q = !string.IsNullOrWhiteSpace(boundEntry.quote) ? boundEntry.quote.Trim() : boundEntry.DisplayTitle;
            quoteText.text = $"“{q}”";
        }

        bool alreadyCollected = ContextClueManager.IsCollected(boundEntry.id);
        string currentInterpId = alreadyCollected ? ContextClueManager.GetSelectedInterpretationId(boundEntry.id) : string.Empty;

        for (int i = 0; i < boundEntry.interpretations.Length; i++)
        {
            ClueInterpretationEntry interp = boundEntry.interpretations[i];
            if (interp == null) continue;
            bool isCurrent = alreadyCollected && string.Equals(interp.id, currentInterpId, StringComparison.OrdinalIgnoreCase);
            CreateOptionCard(interp, isCurrent, uiFont);
        }

        if (footerHintText != null)
        {
            footerHintText.font = uiFont;
            footerHintText.text = ContextClueManager.IsMounted(boundEntry.id)
                ? "当前线索已挂载 · 切换视角后可在对战中重新应用"
                : "点击任一解读卡即完成收录 · 按 Esc 取消";
        }
    }

    private void CreateOptionCard(ClueInterpretationEntry interp, bool isCurrent, Font uiFont)
    {
        CardColor cColor = interp.GetCardColor();
        Color accent = MessageCardStyleSetSO.GetDefaultCardColor(cColor);
        Color lightBg = MessageCardStyleSetSO.GetCardLightBg(cColor);

        GameObject go = new GameObject($"InterpOpt_{interp.id}", typeof(RectTransform));
        go.transform.SetParent(optionsRoot, false);

        Image bg = go.AddComponent<Image>();
        if (skin != null && skin.popupEntryRowSprite != null)
        {
            bg.sprite = skin.popupEntryRowSprite;
            bg.type = Image.Type.Sliced;
            bg.color = isCurrent ? lightBg : Color.white;
        }
        else
        {
            bg.color = isCurrent ? lightBg : Color.white;
            Outline border = go.AddComponent<Outline>();
            border.effectColor = isCurrent ? accent : new Color(accent.r, accent.g, accent.b, 0.34f);
            border.effectDistance = isCurrent ? new Vector2(2f, -2f) : new Vector2(1f, -1f);
        }

        // 当前已选态叠加柔和圆角着色外框
        if (isCurrent && skin != null && skin.draftMergeGroupSprite != null)
        {
            GameObject selRing = new GameObject("SelectedRing", typeof(RectTransform));
            selRing.transform.SetParent(go.transform, false);
            LayoutElement ringLe = selRing.AddComponent<LayoutElement>();
            ringLe.ignoreLayout = true;
            RectTransform rRt = selRing.GetComponent<RectTransform>();
            rRt.anchorMin = Vector2.zero;
            rRt.anchorMax = Vector2.one;
            rRt.offsetMin = new Vector2(2f, 2f);
            rRt.offsetMax = new Vector2(-2f, -2f);
            Image rImg = selRing.AddComponent<Image>();
            rImg.sprite = skin.draftMergeGroupSprite;
            rImg.type = Image.Type.Sliced;
            rImg.color = accent;
            rImg.raycastTarget = false;
        }

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = bg;
        DisableNav(btn);
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(0.96f, 0.98f, 1f, 1f);
        cb.pressedColor = new Color(0.90f, 0.94f, 0.99f, 1f);
        cb.selectedColor = Color.white;
        cb.fadeDuration = 0.06f;
        btn.colors = cb;

        ClueInterpretationEntry captured = interp;
        btn.onClick.AddListener(() => HandleOptionSelected(captured));

        HorizontalLayoutGroup outerHlg = go.AddComponent<HorizontalLayoutGroup>();
        outerHlg.padding = new RectOffset(12, 16, 12, 12);
        outerHlg.spacing = 12f;
        outerHlg.childAlignment = TextAnchor.MiddleLeft;
        outerHlg.childControlWidth = true;
        outerHlg.childControlHeight = true;
        outerHlg.childForceExpandWidth = false;
        outerHlg.childForceExpandHeight = false;

        // 左侧圆角颜色竖条
        GameObject stripe = new GameObject("ColorStripe", typeof(RectTransform));
        stripe.transform.SetParent(go.transform, false);
        Image stripeImg = stripe.AddComponent<Image>();
        if (skin != null && skin.cardStripeLeftSprite != null)
        {
            stripeImg.sprite = skin.cardStripeLeftSprite;
            stripeImg.type = Image.Type.Sliced;
        }
        stripeImg.color = accent;
        stripeImg.raycastTarget = false;
        LayoutElement stripeLe = stripe.AddComponent<LayoutElement>();
        stripeLe.minWidth = 5f;
        stripeLe.preferredWidth = 5f;
        stripeLe.flexibleHeight = 1f;

        // 右侧信息纵列
        GameObject body = new GameObject("Body", typeof(RectTransform));
        body.transform.SetParent(go.transform, false);
        body.AddComponent<LayoutElement>().flexibleWidth = 1f;
        VerticalLayoutGroup bodyVlg = body.AddComponent<VerticalLayoutGroup>();
        bodyVlg.spacing = 6f;
        bodyVlg.childControlWidth = true;
        bodyVlg.childControlHeight = true;
        bodyVlg.childForceExpandWidth = true;
        bodyVlg.childForceExpandHeight = false;

        // 第 1 行：颜色短标 + 立场名称 + 当前已选标 + 轮数成本
        GameObject topRow = new GameObject("TopRow", typeof(RectTransform));
        topRow.transform.SetParent(body.transform, false);
        HorizontalLayoutGroup topHlg = topRow.AddComponent<HorizontalLayoutGroup>();
        topHlg.spacing = 8f;
        topHlg.childAlignment = TextAnchor.MiddleLeft;
        topHlg.childControlWidth = true;
        topHlg.childControlHeight = true;
        topHlg.childForceExpandWidth = false;
        topHlg.childForceExpandHeight = false;

        Sprite colorIcon = skin != null ? skin.GetCardColorIcon(cColor) : null;
        CreatePill(topRow.transform, "ColorPill", uiFont, CardColorHelper.GetShortLabel(cColor),
            new Color(accent.r, accent.g, accent.b, 0.14f), accent, colorIcon);

        Text nameTxt = CreateText("StanceName", topRow.transform, uiFont, 15, TextPrimary, interp.DisplayStanceName);
        nameTxt.alignment = TextAnchor.MiddleLeft;
        nameTxt.horizontalOverflow = HorizontalWrapMode.Overflow;

        GameObject sp = new GameObject("Spacer", typeof(RectTransform));
        sp.transform.SetParent(topRow.transform, false);
        sp.AddComponent<LayoutElement>().flexibleWidth = 1f;

        if (isCurrent)
            CreatePill(topRow.transform, "CurrentPill", uiFont, "当前视角", AccentEmeraldBg, AccentEmeraldFg, skin != null ? skin.buffSkipCheckIcon : null);

        string costStr = interp.contextTurnCost > 0 ? $"-{interp.contextTurnCost} 轮上下文" : "0 轮消耗";
        CreatePill(
            topRow.transform,
            "CostPill",
            uiFont,
            costStr,
            interp.contextTurnCost > 0 ? AccentAmberBg : AccentEmeraldBg,
            interp.contextTurnCost > 0 ? AccentAmberFg : AccentEmeraldFg,
            null);

        // 第 2 行：解读语境一句话
        if (!string.IsNullOrWhiteSpace(interp.summary))
        {
            Text sumTxt = CreateText("Summary", body.transform, uiFont, 13, TextSecondary, interp.summary.Trim());
            sumTxt.lineSpacing = 1.25f;
        }

        // 第 3 行：激活的对战规则圆角胶囊条 + 对应规则单色图标
        GameObject ruleBox = new GameObject("RuleStrip", typeof(RectTransform));
        ruleBox.transform.SetParent(body.transform, false);
        Image ruleBg = ruleBox.AddComponent<Image>();
        ApplyCapsule(ruleBg, new Color(accent.r, accent.g, accent.b, 0.09f));
        ruleBg.raycastTarget = false;

        HorizontalLayoutGroup rHlg = ruleBox.AddComponent<HorizontalLayoutGroup>();
        rHlg.padding = new RectOffset(9, 10, 6, 6);
        rHlg.spacing = 6f;
        rHlg.childAlignment = TextAnchor.MiddleLeft;
        rHlg.childControlWidth = true;
        rHlg.childControlHeight = true;
        rHlg.childForceExpandWidth = false;
        rHlg.childForceExpandHeight = false;

        Sprite ruleIcon = ResolveRuleIcon(interp.GetBattleRuleType());
        if (ruleIcon != null)
            CreateIcon("RuleIcon", ruleBox.transform, ruleIcon, 14f, accent);

        string badgeName = !string.IsNullOrWhiteSpace(interp.ruleBadgeName) ? interp.ruleBadgeName.Trim() : interp.FormatEffectSummary();
        string ruleDetail = !string.IsNullOrWhiteSpace(interp.ruleDescription)
            ? $"【{badgeName}】{interp.ruleDescription.Trim()}"
            : interp.FormatEffectSummary();
        Text ruleTxt = CreateText("RuleText", ruleBox.transform, uiFont, 12, accent, ruleDetail);
        ruleTxt.lineSpacing = 1.22f;
        ruleTxt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

        spawnedOptionCards.Add(go);
    }

    private Sprite ResolveRuleIcon(ClueBattleRuleType ruleType)
    {
        if (skin == null) return null;
        switch (ruleType)
        {
            case ClueBattleRuleType.BonusBarrierPerMerge: return skin.chainLinkIcon;
            case ClueBattleRuleType.CoolProtectsNext: return skin.buffShieldLeafIcon;
            case ClueBattleRuleType.DisableAutoMergeForPacketBonus: return skin.buffMultiBubbleIcon;
            case ClueBattleRuleType.AbsorbGrayNoise: return skin.buffAbsorbNoiseIcon;
            case ClueBattleRuleType.MergeTokenRefund: return skin.buffTokenRefundIcon;
            case ClueBattleRuleType.OpenerDrawBonus: return skin.buffDrawSparkIcon;
            default: return skin.buffDrawSparkIcon;
        }
    }

    private void HandleOptionSelected(ClueInterpretationEntry chosen)
    {
        if (boundEntry == null || chosen == null) return;
        ClearSelection();

        ContextClueManager.CollectWithInterpretation(
            boundEntry.id,
            chosen.id,
            boundEntry.quote,
            boundSourceLabel,
            boundSourceLinkId,
            out ContextClueEntry resolved,
            out bool isNew);

        bool mountedNow = ContextClueManager.IsMounted(boundEntry.id);
        if (autoMountToggle != null && autoMountToggle.isOn && !mountedNow)
        {
            if (ContextClueManager.TryToggleMount(boundEntry.id, boundActiveCase, out bool nowMounted, out _))
                mountedNow = nowMounted;
        }

        ContextClueEntry entryRef = resolved ?? boundEntry;
        Hide();
        InterpretationConfirmed?.Invoke(entryRef, chosen, isNew, mountedNow);
    }

    private void ClearOptions()
    {
        for (int i = 0; i < spawnedOptionCards.Count; i++)
        {
            if (spawnedOptionCards[i] != null)
                Destroy(spawnedOptionCards[i]);
        }
        spawnedOptionCards.Clear();
    }

    private void BuildHierarchy()
    {
        Font uiFont = UIFontHelper.ResolveDefaultFont();
        Font narrativeFont = UIFontHelper.ResolveNarrativeFont();

        modalRoot = new GameObject("ModalRoot", typeof(RectTransform));
        modalRoot.transform.SetParent(transform, false);
        StretchFull(modalRoot.GetComponent<RectTransform>());

        // 半透明遮罩
        GameObject backdropGo = new GameObject("Backdrop", typeof(RectTransform));
        backdropGo.transform.SetParent(modalRoot.transform, false);
        StretchFull(backdropGo.GetComponent<RectTransform>());
        Image bgImg = backdropGo.AddComponent<Image>();
        bgImg.color = new Color(0.059f, 0.090f, 0.165f, 0.50f);
        backdropCg = backdropGo.AddComponent<CanvasGroup>();
        Button bgBtn = backdropGo.AddComponent<Button>();
        bgBtn.transition = Selectable.Transition.None;
        DisableNav(bgBtn);
        bgBtn.onClick.AddListener(Hide);

        // 主浮卡 (740 宽，9-Slice UI_Popup_Card 圆角白卡 + 柔和投影)
        GameObject cardGo = new GameObject("InterpretationCard", typeof(RectTransform));
        cardGo.transform.SetParent(modalRoot.transform, false);
        cardRect = cardGo.GetComponent<RectTransform>();
        cardRect.anchorMin = new Vector2(0.5f, 0.5f);
        cardRect.anchorMax = new Vector2(0.5f, 0.5f);
        cardRect.pivot = new Vector2(0.5f, 0.5f);
        cardRect.sizeDelta = new Vector2(740f, 0f);
        cardRect.anchoredPosition = Vector2.zero;

        ContentSizeFitter cardCsf = cardGo.AddComponent<ContentSizeFitter>();
        cardCsf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        cardCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        Image cardBg = cardGo.AddComponent<Image>();
        if (skin != null && skin.popupCardSprite != null)
        {
            cardBg.sprite = skin.popupCardSprite;
            cardBg.type = Image.Type.Sliced;
            cardBg.color = Color.white;
        }
        else
        {
            cardBg.color = WindowBgFallback;
            Outline cardOutline = cardGo.AddComponent<Outline>();
            cardOutline.effectColor = WindowBorderFallback;
            cardOutline.effectDistance = new Vector2(1f, -1f);
        }
        cardCg = cardGo.AddComponent<CanvasGroup>();

        VerticalLayoutGroup winVlg = cardGo.AddComponent<VerticalLayoutGroup>();
        winVlg.padding = new RectOffset(26, 26, 22, 22);
        winVlg.spacing = 12f;
        winVlg.childControlWidth = true;
        winVlg.childControlHeight = true;
        winVlg.childForceExpandWidth = true;
        winVlg.childForceExpandHeight = false;

        // 1. 顶栏（线框星芒图标 + 标题/副标 + 圆角关闭钮）
        GameObject header = new GameObject("Header", typeof(RectTransform));
        header.transform.SetParent(cardGo.transform, false);
        HorizontalLayoutGroup hdrHlg = header.AddComponent<HorizontalLayoutGroup>();
        hdrHlg.spacing = 10f;
        hdrHlg.childAlignment = TextAnchor.MiddleLeft;
        hdrHlg.childControlWidth = true;
        hdrHlg.childControlHeight = true;
        hdrHlg.childForceExpandWidth = false;
        hdrHlg.childForceExpandHeight = false;

        if (skin != null && skin.buffDrawSparkIcon != null)
            CreateIcon("TitleIcon", header.transform, skin.buffDrawSparkIcon, 20f, MessageCardStyleSetSO.GetDefaultCardColor(CardColor.Insight));

        GameObject titleCol = new GameObject("TitleCol", typeof(RectTransform));
        titleCol.transform.SetParent(header.transform, false);
        titleCol.AddComponent<LayoutElement>().flexibleWidth = 1f;
        VerticalLayoutGroup tVlg = titleCol.AddComponent<VerticalLayoutGroup>();
        tVlg.spacing = 3f;
        tVlg.childControlWidth = true;
        tVlg.childControlHeight = true;
        tVlg.childForceExpandWidth = true;
        tVlg.childForceExpandHeight = false;

        titleText = CreateText("Title", titleCol.transform, uiFont, 17, TextPrimary, "选择语义解读视角");
        sourceText = CreateText("Subtitle", titleCol.transform, uiFont, 12, TextSecondary, "");

        Button closeBtn = CreateCloseButton(header.transform, uiFont);
        closeBtn.onClick.AddListener(Hide);

        CreateDivider(cardGo.transform);

        // 2. 原文引用块（圆角浅底 + 圆角琥珀左竖条 + 宋体）
        GameObject quoteBox = new GameObject("QuoteBox", typeof(RectTransform));
        quoteBox.transform.SetParent(cardGo.transform, false);
        Image qBg = quoteBox.AddComponent<Image>();
        if (skin != null && skin.effectStripSprite != null)
        {
            qBg.sprite = skin.effectStripSprite;
            qBg.type = Image.Type.Sliced;
        }
        qBg.color = QuoteBg;
        qBg.raycastTarget = false;

        HorizontalLayoutGroup qHlg = quoteBox.AddComponent<HorizontalLayoutGroup>();
        qHlg.padding = new RectOffset(12, 14, 11, 11);
        qHlg.spacing = 10f;
        qHlg.childAlignment = TextAnchor.MiddleLeft;
        qHlg.childControlWidth = true;
        qHlg.childControlHeight = true;
        qHlg.childForceExpandWidth = false;
        qHlg.childForceExpandHeight = false;

        GameObject qBar = new GameObject("QuoteBar", typeof(RectTransform));
        qBar.transform.SetParent(quoteBox.transform, false);
        Image qBarImg = qBar.AddComponent<Image>();
        if (skin != null && skin.cardStripeLeftSprite != null)
        {
            qBarImg.sprite = skin.cardStripeLeftSprite;
            qBarImg.type = Image.Type.Sliced;
        }
        qBarImg.color = new Color(0.851f, 0.467f, 0.024f, 0.90f);
        qBarImg.raycastTarget = false;
        LayoutElement qBarLe = qBar.AddComponent<LayoutElement>();
        qBarLe.minWidth = 4f;
        qBarLe.preferredWidth = 4f;
        qBarLe.flexibleHeight = 1f;

        quoteText = CreateText("QuoteText", quoteBox.transform, narrativeFont, 15, TextPrimary, "");
        quoteText.lineSpacing = 1.32f;
        quoteText.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

        // 3. 2~3 张视角单选卡容器
        GameObject optContainer = new GameObject("OptionsContainer", typeof(RectTransform));
        optContainer.transform.SetParent(cardGo.transform, false);
        VerticalLayoutGroup optVlg = optContainer.AddComponent<VerticalLayoutGroup>();
        optVlg.spacing = 10f;
        optVlg.childControlWidth = true;
        optVlg.childControlHeight = true;
        optVlg.childForceExpandWidth = true;
        optVlg.childForceExpandHeight = false;
        optionsRoot = optContainer.transform;

        CreateDivider(cardGo.transform);

        // 4. 底栏：圆角复选框 + 提示
        GameObject footer = new GameObject("Footer", typeof(RectTransform));
        footer.transform.SetParent(cardGo.transform, false);
        HorizontalLayoutGroup fHlg = footer.AddComponent<HorizontalLayoutGroup>();
        fHlg.spacing = 12f;
        fHlg.childAlignment = TextAnchor.MiddleLeft;
        fHlg.childControlWidth = true;
        fHlg.childControlHeight = true;
        fHlg.childForceExpandWidth = false;
        fHlg.childForceExpandHeight = false;

        autoMountToggle = CreateAutoMountToggle(footer.transform, uiFont);

        GameObject fSp = new GameObject("Spacer", typeof(RectTransform));
        fSp.transform.SetParent(footer.transform, false);
        fSp.AddComponent<LayoutElement>().flexibleWidth = 1f;

        footerHintText = CreateText("FooterHint", footer.transform, uiFont, 12, TextSecondary, "点击任一解读卡即完成收录 · 按 Esc 取消");
        footerHintText.horizontalOverflow = HorizontalWrapMode.Overflow;
    }

    private Toggle CreateAutoMountToggle(Transform parent, Font uiFont)
    {
        GameObject go = new GameObject("Toggle_AutoMount", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        HorizontalLayoutGroup hlg = go.AddComponent<HorizontalLayoutGroup>();
        hlg.spacing = 8f;
        hlg.childAlignment = TextAnchor.MiddleLeft;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        GameObject box = new GameObject("Box", typeof(RectTransform));
        box.transform.SetParent(go.transform, false);
        LayoutElement boxLe = box.AddComponent<LayoutElement>();
        boxLe.minWidth = 18f;
        boxLe.preferredWidth = 18f;
        boxLe.minHeight = 18f;
        boxLe.preferredHeight = 18f;
        Image boxImg = box.AddComponent<Image>();
        if (skin != null && skin.toggleCheckBoxSprite != null)
        {
            boxImg.sprite = skin.toggleCheckBoxSprite;
            boxImg.type = Image.Type.Sliced;
            boxImg.color = Color.white;
        }
        else
        {
            boxImg.color = Color.white;
            Outline boxOut = box.AddComponent<Outline>();
            boxOut.effectColor = new Color(0.580f, 0.639f, 0.722f, 1f);
            boxOut.effectDistance = new Vector2(1f, -1f);
        }

        // 选中高亮底 + 圆头白勾
        GameObject checkFill = new GameObject("CheckFill", typeof(RectTransform));
        checkFill.transform.SetParent(box.transform, false);
        StretchFull(checkFill.GetComponent<RectTransform>());
        Image checkFillImg = checkFill.AddComponent<Image>();
        if (skin != null && skin.toggleCheckBoxSprite != null)
        {
            checkFillImg.sprite = skin.toggleCheckBoxSprite;
            checkFillImg.type = Image.Type.Sliced;
        }
        checkFillImg.color = AccentBlue;
        checkFillImg.raycastTarget = false;

        if (skin != null && skin.toggleCheckMarkSprite != null)
        {
            GameObject mark = new GameObject("CheckMark", typeof(RectTransform));
            mark.transform.SetParent(checkFill.transform, false);
            RectTransform mRt = mark.GetComponent<RectTransform>();
            mRt.anchorMin = new Vector2(0.14f, 0.14f);
            mRt.anchorMax = new Vector2(0.86f, 0.86f);
            mRt.offsetMin = Vector2.zero;
            mRt.offsetMax = Vector2.zero;
            Image markImg = mark.AddComponent<Image>();
            markImg.sprite = skin.toggleCheckMarkSprite;
            markImg.preserveAspect = true;
            markImg.color = Color.white;
            markImg.raycastTarget = false;
        }

        Text lbl = CreateText("Label", go.transform, uiFont, 12, TextPrimary, "收录后同时挂载到对战（占用上下文轮数）");
        lbl.horizontalOverflow = HorizontalWrapMode.Overflow;

        Toggle toggle = go.AddComponent<Toggle>();
        toggle.targetGraphic = boxImg;
        toggle.graphic = checkFillImg;
        toggle.isOn = false;
        Navigation nav = toggle.navigation;
        nav.mode = Navigation.Mode.None;
        toggle.navigation = nav;
        return toggle;
    }

    private Button CreateCloseButton(Transform parent, Font uiFont)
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
            Text txt = CreateText("Label", go.transform, uiFont, 13, TextSecondary, "✕");
            txt.alignment = TextAnchor.MiddleCenter;
            StretchFull(txt.rectTransform);
        }
        return btn;
    }

    private void CreatePill(Transform parent, string name, Font font, string text, Color bgColor, Color fgColor, Sprite icon)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(0f, 22f);
        LayoutElement pLe = go.AddComponent<LayoutElement>();
        pLe.minHeight = 22f;
        pLe.preferredHeight = 22f;

        Image img = go.AddComponent<Image>();
        ApplyCapsule(img, bgColor);
        img.raycastTarget = false;

        HorizontalLayoutGroup hlg = go.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(8, 8, 2, 2);
        hlg.spacing = 4f;
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        if (icon != null)
            CreateIcon("Icon", go.transform, icon, 11f, fgColor);

        Text lbl = CreateText("Label", go.transform, font, 11, fgColor, text);
        lbl.alignment = TextAnchor.MiddleCenter;
        lbl.horizontalOverflow = HorizontalWrapMode.Overflow;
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

    private static void CreateDivider(Transform parent)
    {
        GameObject div = new GameObject("Divider", typeof(RectTransform));
        div.transform.SetParent(parent, false);
        LayoutElement le = div.AddComponent<LayoutElement>();
        le.minHeight = 1f;
        le.preferredHeight = 1f;
        Image img = div.AddComponent<Image>();
        img.color = new Color(0.886f, 0.910f, 0.941f, 1f);
        img.raycastTarget = false;
    }

    private static void CreateIcon(string name, Transform parent, Sprite sprite, float size, Color tint)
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
