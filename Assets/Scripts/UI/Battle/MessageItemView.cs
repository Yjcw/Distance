using System;
using System.Collections.Generic;
using static MessageChipPalette;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 聊天气泡样式待发消息卡视图（v4 · 像素级零模糊 + Gameplay 大字聚焦 + 数值临时异色高亮 + 可融合联动提示）：
/// 1. 严禁非整数 localScale 缩放（hover/queued 始终 localScale = 1，仅整数像素上浮），彻底消灭悬停字体发糊；
/// 2. 颜色身份永久锚定：5 色顶部色带 + 细描边基底不被任何状态篡改；
/// 3. 突出效果与颜色（L2a 15px Bold 大字效果芯片、L2b 13px Bold 加成行、L3 11px 轻量化宋体台词）；
/// 4. 数值临时变动异色高亮（增益亮翡翠绿白字 + ↑，恶化警示红白字 + ▲）；
/// 5. 与草稿栏末位可自动融合时，左上角弹出高对比「🔗 可融合」胶囊 + 外框呼吸流光。
/// </summary>
public class MessageItemView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [Serializable]
    public struct RangeChipSlot
    {
        public GameObject root;
        public Image ringImage;
        public Image pointerImage;
        public Image backgroundImage;
        public Text labelText;
    }

    [Serializable]
    public struct EffectChipSlot
    {
        public GameObject root;
        public Image backgroundImage;
        public Text labelText;
    }

    [Header("样式配置资产")]
    [SerializeField] private MessageCardStyleSetSO styleSet;

    [Header("交互与动效层（锁死 localScale=1 防字糊，纯整数像素抬升）")]
    [SerializeField] private Button button;
    [SerializeField] private RectTransform visualRoot;
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private float hoverLiftY = 10f;

    [Header("气泡底框与正交状态叠加层")]
    [SerializeField] private Image frameImage;
    [SerializeField] private Image hoverRingImage;
    [SerializeField] private Image lockedVeilImage;
    [SerializeField] private Image dividerImage;

    [Header("独立浮动左上角队列序号圆标（①~④）")]
    [SerializeField] private GameObject queueOrderBadgeRoot;
    [SerializeField] private Image queueOrderBadgeRingImage;
    [SerializeField] private Image queueOrderBadgeFillImage;
    [SerializeField] private Text queueOrderBadgeText;

    [Header("独立浮动左上角「可融合」联动提示胶囊（未入队且可与草稿末位融合时显示）")]
    [SerializeField] private GameObject mergeReadyBadgeRoot;
    [SerializeField] private Image mergeReadyBadgeBgImage;
    [SerializeField] private Image mergeReadyBadgeIconImage;
    [SerializeField] private Text mergeReadyBadgeText;

    [Header("第 1 层：顶部元信息槽位")]
    [SerializeField] private Image categoryAccentImage;
    [SerializeField] private Text categoryLabelText;
    [SerializeField] private GameObject roleBadgeRoot;
    [SerializeField] private Image roleBadgeBgImage;
    [SerializeField] private Image roleBadgeIconImage;
    [SerializeField] private Text roleBadgeText;
    [SerializeField] private Text cardNameText;
    [SerializeField] private GameObject exhaustBadgeRoot;
    [SerializeField] private Image exhaustBadgeImage;
    [SerializeField] private Text exhaustBadgeText;
    [SerializeField] private Image iconImage;
    [SerializeField] private Image tokenBadgeImage;
    [SerializeField] private Image tokenHexIcon;
    [SerializeField] private Text tokenCostText;

    [Header("第 2 层：中上图形化效果条（L2a 15px 大字主效果 + L2b 13px 加成行）")]
    [SerializeField] private Image effectStripBgImage;
    [SerializeField] private EffectChipSlot[] effectChipSlots;
    [SerializeField] private Text summaryText;
    [SerializeField] private GameObject bonusRowRoot;
    [SerializeField] private Image bonusDividerImage;
    [SerializeField] private Image bonusIconImage;
    [SerializeField] private Text bonusText;

    [Header("第 3 层：中下轻量化叙事台词（11px 思源宋体）")]
    [SerializeField] private Text titleText;

    [Header("第 4 层：底部降噪射程条与正交状态角标")]
    [SerializeField] private GameObject anyRangePillRoot;
    [SerializeField] private Image anyRangePillImage;
    [SerializeField] private Text anyRangePillText;
    [SerializeField] private RangeChipSlot[] rangeChipSlots;
    [SerializeField] private GameObject fitBadgeRoot;
    [SerializeField] private Image fitBadgeImage;
    [SerializeField] private Image fitBadgeIconImage;
    [SerializeField] private Text fitBadgeText;

    [Header("编辑器实时预览（仅 Edit Mode / 调试使用）")]
    [SerializeField] private MessageSO previewMessage;
    [SerializeField] private bool overridePreviewState;
    [SerializeField] private MessageCardVisualState previewStateOverride = MessageCardVisualState.Normal;
    [SerializeField, Range(0, 6)] private int previewCurrentDistance = 2;
    [SerializeField, Range(1, 6)] private int previewMaxDistance = 4;
    [SerializeField, Min(0)] private int previewCurrentBarrier = 10;
    [SerializeField, Min(0)] private int previewCurrentTokens = 3;

    private static readonly Color TextPrimary = new Color(0.118f, 0.161f, 0.231f, 1f);
    private static readonly Color TextCardName = new Color(0.200f, 0.255f, 0.333f, 1f);
    private static readonly Color TextNarrative = new Color32(39, 59, 51, 255);
    private static readonly Color TextMuted = new Color(0.478f, 0.529f, 0.604f, 1f);
    private static readonly Color DangerRed = new Color(0.863f, 0.149f, 0.149f, 1f);
    private static readonly Color FreeEmerald = new Color(0.020f, 0.588f, 0.412f, 1f);
    private static readonly Color LockBadgeBg = new Color(0.200f, 0.255f, 0.333f, 0.92f);

    private readonly List<EffectChipData> scratchChips = new List<EffectChipData>(4);

    private int boundHandIndex = -1;
    private bool isInteractable;
    private bool isHovering;
    private bool isSelected;
    private string planMark;
    private int boundQueueOrder;
    private MessageCardDynamicContext boundDynamic;
    private MessageInstance boundInstance;
    private DistanceFitState boundFitState;
    private bool boundCanAfford = true;
    private int boundCurrentDistance = 2;
    private int boundMaxDistance = 4;
    private int boundCurrentBarrier = 10;
    private MessageCardVisualState baseVisualState = MessageCardVisualState.Normal;
    private bool pulseMergeRing;
    private Color pulseRingColor = Color.white;

    public event Action<int> Clicked;
    public event Action<int, bool> HoverChanged;

    public bool IsSelected => isSelected || boundQueueOrder > 0;

    public MessageCardVisualState CurrentVisualState =>
        (isSelected || isHovering) && isInteractable && baseVisualState == MessageCardVisualState.Normal
            ? MessageCardVisualState.Hover
            : baseVisualState;

    private void Awake()
    {
        if (button != null)
            button.onClick.AddListener(HandleClick);
    }

    private void OnDisable()
    {
        FinishTravel();
        isHovering = false;
        isSelected = false;
        boundQueueOrder = 0;
        boundDynamic = default;
        pulseMergeRing = false;
        ResetVisualTransform();
    }

    private void OnDestroy()
    {
        if (button != null)
            button.onClick.RemoveListener(HandleClick);
    }

    private void Update()
    {
        if (!Application.isPlaying) return;

        UpdateHoverArt();
        // 可融合联动呼吸流光（纯透明度脉动，不改 localScale，绝不糊字）
        if (pulseMergeRing && hoverRingImage != null && hoverRingImage.gameObject.activeSelf)
        {
            float a = 0.40f + 0.52f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5.2f));
            hoverRingImage.color = new Color(pulseRingColor.r, pulseRingColor.g, pulseRingColor.b, a);
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (Application.isPlaying || previewMessage == null) return;
        UnityEditor.EditorApplication.delayCall += DeferredEditorPreview;
    }

    private void DeferredEditorPreview()
    {
        if (this == null || Application.isPlaying || previewMessage == null) return;
        ApplyEditorPreview();
    }
#endif

    [ContextMenu("刷新卡面预览（使用 Preview Message）")]
    public void ApplyEditorPreview()
    {
        if (previewMessage == null) return;
        MessageInstance fakeInstance = new MessageInstance(0, previewMessage, 0);
        DistanceFitState fit = previewMessage.EvaluateFit(previewCurrentDistance, previewMaxDistance, previewCurrentBarrier);
        bool canAfford = previewCurrentTokens >= previewMessage.tokenCost;

        if (overridePreviewState)
        {
            ApplyExplicitVisualState(
                fakeInstance,
                previewStateOverride,
                previewCurrentDistance,
                previewMaxDistance,
                previewCurrentBarrier);
        }
        else
        {
            Bind(0, fakeInstance, fit, canAfford, previewCurrentDistance, previewMaxDistance, previewCurrentBarrier);
        }
    }

    private bool compactHand;

    public void Bind(
        int handIndex,
        MessageInstance instance,
        DistanceFitState fitState,
        bool canAfford,
        int currentDistance,
        int maxDistance,
        int currentBarrier,
        int queueOrderOneBased = 0,
        bool allowQueueEvenIfTightTokens = true,
        MessageCardDynamicContext dynamicContext = default,
        bool compact = false)
    {
        compactHand = compact;
        boundHandIndex = handIndex;
        planMark = null;
        boundInstance = instance;
        boundFitState = fitState;
        boundCanAfford = canAfford;
        boundCurrentDistance = currentDistance;
        boundMaxDistance = Mathf.Clamp(maxDistance, 1, 6);
        boundCurrentBarrier = currentBarrier;
        boundQueueOrder = Mathf.Max(0, queueOrderOneBased);
        boundDynamic = dynamicContext;
        isHovering = false;
        isSelected = boundQueueOrder > 0;

        ResetVisualTransform();
        if (instance == null || instance.Data == null) return;

        isInteractable = boundQueueOrder > 0 || (fitState != DistanceFitState.Locked && (canAfford || allowQueueEvenIfTightTokens));
        if (button != null) button.interactable = isInteractable;
        if (canvasGroup != null) canvasGroup.alpha = 1f;

        baseVisualState = ResolveVisualState(instance.Data, fitState, canAfford || boundQueueOrder > 0);
        RenderCardContent(instance, fitState, baseVisualState, currentDistance, boundMaxDistance, currentBarrier, showHoverOverlay: isSelected);
        if (isSelected && visualRoot != null)
        {
            visualRoot.localScale = Vector3.one;
            visualRoot.anchoredPosition = new Vector2(0f, 7f);
        }
    }

    public void SetQueueOrder(int orderOneBased)
    {
        int next = Mathf.Max(0, orderOneBased);
        if (boundQueueOrder == next && isSelected == (next > 0)) return;
        boundQueueOrder = next;
        isSelected = next > 0;
        if (boundQueueOrder > 0)
        {
            isInteractable = true;
            if (button != null) button.interactable = true;
        }
        RefreshInteractiveVisuals();
    }

    public void SetSelected(bool selected)
    {
        bool next = selected && isInteractable;
        if (isSelected == next) return;
        isSelected = next;
        RefreshInteractiveVisuals();
    }

    internal void MarkPlan(string label)
    {
        planMark = label;
        isSelected = isInteractable;
        RefreshInteractiveVisuals();
    }

    public void SetInputLocked(bool locked)
    {
        if (locked)
        {
            isInteractable = false;
            isHovering = false;
            hoverAmount = 0f;
            rainWindowView?.ApplyHoverAndBorder(0f, 0f);
            if (button != null) button.interactable = false;
            if (canvasGroup != null) canvasGroup.alpha = 0.58f;
        }
        else if (canvasGroup != null)
        {
            canvasGroup.alpha = 1f;
        }
    }

    public void ApplyExplicitVisualState(
        MessageInstance instance,
        MessageCardVisualState visualState,
        int currentDistance,
        int maxDistance,
        int currentBarrier)
    {
        boundInstance = instance;
        boundCurrentDistance = currentDistance;
        boundMaxDistance = Mathf.Clamp(maxDistance, 1, 6);
        boundCurrentBarrier = currentBarrier;
        baseVisualState = visualState;
        boundCanAfford = visualState != MessageCardVisualState.InsufficientTokens;
        boundDynamic = default;
        isInteractable = visualState != MessageCardVisualState.Locked;
        isHovering = visualState == MessageCardVisualState.Hover;

        DistanceFitState effectiveFit;
        switch (visualState)
        {
            case MessageCardVisualState.SweetSpot: effectiveFit = DistanceFitState.SweetSpot; break;
            case MessageCardVisualState.Backlash: effectiveFit = DistanceFitState.Backlash; break;
            case MessageCardVisualState.Locked: effectiveFit = DistanceFitState.Locked; break;
            default: effectiveFit = DistanceFitState.Normal; break;
        }

        if (button != null) button.interactable = isInteractable;
        boundFitState = effectiveFit;
        RenderCardContent(instance, effectiveFit, visualState, currentDistance, boundMaxDistance, currentBarrier, showHoverOverlay: visualState == MessageCardVisualState.Hover);

        if (visualRoot != null)
        {
            visualRoot.localScale = Vector3.one;
            visualRoot.anchoredPosition = visualState == MessageCardVisualState.Hover ? new Vector2(0f, Mathf.Round(hoverLiftY)) : Vector2.zero;
        }
    }

    public static MessageCardVisualState ResolveVisualState(MessageSO data, DistanceFitState fitState, bool canAfford)
    {
        if (data == null) return MessageCardVisualState.Locked;
        if (fitState == DistanceFitState.Locked) return MessageCardVisualState.Locked;
        if (data.color == CardColor.Rose) return MessageCardVisualState.CoreDraftReady;
        if (data.color == CardColor.Gray) return MessageCardVisualState.Noise;
        if (fitState == DistanceFitState.SweetSpot) return MessageCardVisualState.SweetSpot;
        if (fitState == DistanceFitState.Backlash) return MessageCardVisualState.Backlash;
        if (!canAfford) return MessageCardVisualState.InsufficientTokens;
        return MessageCardVisualState.Normal;
    }

    private void RenderCardContent(
        MessageInstance instance,
        DistanceFitState fitState,
        MessageCardVisualState visualState,
        int currentDistance,
        int maxDistance,
        int currentBarrier,
        bool showHoverOverlay)
    {
        if (instance == null || instance.Data == null) return;
        MessageSO data = instance.Data;
        Font uiFont = UIFontHelper.ResolveDefaultFont();
        Font narrativeFont = UIFontHelper.ResolveNarrativeFont();

        if (visualRoot != null && MessageCardRainWindowView.EnsureAssetsLoaded())
        {
            if (rainWindowView == null)
            {
                rainWindowView = new MessageCardRainWindowView(visualRoot);
                HideLegacyVisuals();
                if (button != null)
                {
                    button.targetGraphic = rainWindowView.RaycastGraphic;
                    button.transition = Selectable.Transition.None;
                }
            }

            if (canvasGroup != null)
                canvasGroup.alpha = 1f;

            pulseMergeRing = false;
            float previewHoverU = !Application.isPlaying && visualState == MessageCardVisualState.Hover
                ? 1f
                : Mathf.SmoothStep(0f, 1f, hoverAmount);
            rainWindowView.Render(
                instance,
                fitState,
                visualState,
                currentDistance,
                maxDistance,
                currentBarrier,
                boundQueueOrder,
                planMark,
                boundCanAfford,
                boundDynamic,
                styleSet,
                instance.GetAgentLine(),
                uiFont,
                narrativeFont,
                previewHoverU,
                compactHand);
            return;
        }

        Color catColor = styleSet != null
            ? styleSet.GetCardColor(data.color)
            : MessageCardStyleSetSO.GetDefaultCardColor(data.color);
        if (data.color == CardColor.Warm) catColor = new Color32(164, 74, 36, 255);
        else if (data.color == CardColor.Cool) catColor = new Color32(34, 108, 97, 255);
        else if (data.color == CardColor.Insight) catColor = new Color32(99, 87, 136, 255);
        voiceTint = catColor;
        Color catLightBg = MessageCardStyleSetSO.GetCardLightBg(data.color);

        bool isLocked = visualState == MessageCardVisualState.Locked;
        bool isTightTokens = (!boundCanAfford && boundQueueOrder == 0) || visualState == MessageCardVisualState.InsufficientTokens;
        bool isSweet = fitState == DistanceFitState.SweetSpot || visualState == MessageCardVisualState.SweetSpot;
        bool isBacklash = fitState == DistanceFitState.Backlash || visualState == MessageCardVisualState.Backlash;
        bool isQueued = boundQueueOrder > 0;
        bool canMergeNow = !isLocked && !isQueued && boundDynamic.CanMergeWithDraftTail;

        // 1. 颜色身份永久锚定（不因状态篡改底色）
        if (canvasGroup != null)
            canvasGroup.alpha = 1f;

        if (frameImage != null)
        {
            Sprite colorBubble = styleSet != null ? styleSet.GetColorBubbleSprite(data.color) : null;
            if (colorBubble != null)
            {
                frameImage.sprite = colorBubble;
                frameImage.type = Image.Type.Sliced;
            }
            frameImage.color = Color.white;
        }

        // 2. 正交外框叠加层：Queued 双层框 > Hover 同色外光晕 > CanMerge 呼吸流光框
        pulseMergeRing = false;
        if (hoverRingImage != null)
        {
            Sprite ringSprite = null;
            Color ringTint = catColor;
            if (isQueued)
            {
                ringSprite = styleSet != null
                    ? (styleSet.queuedRingWhiteSprite != null ? styleSet.queuedRingWhiteSprite : styleSet.hoverRingWhiteSprite)
                    : null;
                ringTint = catColor;
            }
            else if (showHoverOverlay && !isLocked)
            {
                ringSprite = styleSet != null
                    ? (styleSet.hoverRingWhiteSprite != null ? styleSet.hoverRingWhiteSprite : styleSet.hoverRingSprite)
                    : null;
                ringTint = new Color(catColor.r, catColor.g, catColor.b, 0.90f);
            }
            else if (canMergeNow)
            {
                ringSprite = styleSet != null
                    ? (styleSet.hoverRingWhiteSprite != null ? styleSet.hoverRingWhiteSprite : styleSet.hoverRingSprite)
                    : null;
                ringTint = data.sequenceRole == CardSequenceRole.Bridge
                    ? MessageCardStyleSetSO.GetDefaultCardColor(CardColor.Insight)
                    : catColor;
                pulseMergeRing = ringSprite != null;
                pulseRingColor = ringTint;
            }

            bool showRing = ringSprite != null;
            hoverRingImage.gameObject.SetActive(showRing);
            if (showRing)
            {
                hoverRingImage.sprite = ringSprite;
                hoverRingImage.type = Image.Type.Sliced;
                hoverRingImage.color = ringTint;
            }
        }

        // 3. 锁定态轻磨砂白雾遮罩
        if (lockedVeilImage != null)
        {
            bool showVeil = isLocked && styleSet != null && styleSet.lockedVeilSprite != null;
            lockedVeilImage.gameObject.SetActive(showVeil);
            if (showVeil)
            {
                lockedVeilImage.sprite = styleSet.lockedVeilSprite;
                lockedVeilImage.type = Image.Type.Sliced;
                lockedVeilImage.color = Color.white;
            }
        }

        // 4. 左上角独立浮动层：已入队显示实体序号圆标 ①~④；未入队且可融合时显示显眼「🔗 可融合」高光胶囊！
        if (queueOrderBadgeRoot != null)
        {
            queueOrderBadgeRoot.SetActive(isQueued);
            if (isQueued)
            {
                if (queueOrderBadgeRingImage != null && styleSet != null && styleSet.queueOrderBadgeRingSprite != null)
                {
                    queueOrderBadgeRingImage.sprite = styleSet.queueOrderBadgeRingSprite;
                    queueOrderBadgeRingImage.color = Color.white;
                }
                if (queueOrderBadgeFillImage != null)
                {
                    if (styleSet != null && styleSet.queueOrderBadgeSprite != null)
                        queueOrderBadgeFillImage.sprite = styleSet.queueOrderBadgeSprite;
                    queueOrderBadgeFillImage.color = catColor;
                }
                if (queueOrderBadgeText != null)
                {
                    queueOrderBadgeText.font = uiFont;
                    queueOrderBadgeText.text = boundQueueOrder.ToString();
                    queueOrderBadgeText.color = Color.white;
                }
            }
        }

        if (mergeReadyBadgeRoot != null)
        {
            mergeReadyBadgeRoot.SetActive(canMergeNow);
            if (canMergeNow)
            {
                Color mergeBg = data.sequenceRole == CardSequenceRole.Bridge
                    ? MessageCardStyleSetSO.GetDefaultCardColor(CardColor.Insight)
                    : catColor;

                if (mergeReadyBadgeBgImage != null)
                {
                    if (styleSet != null && styleSet.capsuleSprite != null)
                    {
                        mergeReadyBadgeBgImage.sprite = styleSet.capsuleSprite;
                        mergeReadyBadgeBgImage.type = Image.Type.Sliced;
                    }
                    mergeReadyBadgeBgImage.color = mergeBg;
                }
                if (mergeReadyBadgeIconImage != null)
                {
                    Sprite ic = styleSet != null ? styleSet.chainLinkIcon : null;
                    mergeReadyBadgeIconImage.gameObject.SetActive(ic != null);
                    if (ic != null)
                    {
                        mergeReadyBadgeIconImage.sprite = ic;
                        mergeReadyBadgeIconImage.color = Color.white;
                    }
                }
                if (mergeReadyBadgeText != null)
                {
                    mergeReadyBadgeText.font = uiFont;
                    mergeReadyBadgeText.text = data.sequenceRole == CardSequenceRole.Bridge ? "可桥接融合" : "可融合";
                    mergeReadyBadgeText.color = Color.white;
                }
            }
        }

        if (dividerImage != null)
            dividerImage.color = new Color(catColor.r, catColor.g, catColor.b, 0.16f);

        // 5. L1 顶栏（突出颜色与费用）
        if (categoryAccentImage != null)
        {
            if (styleSet != null && styleSet.capsuleSprite != null)
            {
                categoryAccentImage.sprite = styleSet.capsuleSprite;
                categoryAccentImage.type = Image.Type.Sliced;
            }
            categoryAccentImage.color = new Color(catColor.r, catColor.g, catColor.b, 0.16f);
        }

        if (categoryLabelText != null)
        {
            categoryLabelText.font = uiFont;
            categoryLabelText.text = CardColorHelper.GetShortLabel(data.color);
            categoryLabelText.color = catColor;
        }

        if (iconImage != null)
        {
            Sprite resolvedIcon = data.icon != null
                ? data.icon
                : (styleSet != null ? styleSet.GetCardColorIcon(data.color) : null);
            bool hasIcon = resolvedIcon != null;
            iconImage.gameObject.SetActive(hasIcon);
            if (hasIcon)
            {
                iconImage.sprite = resolvedIcon;
                iconImage.color = catColor;
            }
        }

        RenderRoleBadge(data.sequenceRole, uiFont);

        if (cardNameText != null)
        {
            bool showName = !data.exhaustOnSend && !string.IsNullOrEmpty(data.displayName);
            cardNameText.gameObject.SetActive(showName);
            if (showName)
            {
                cardNameText.font = uiFont;
                cardNameText.text = TrimCardName(data.displayName, data.sequenceRole != CardSequenceRole.None ? 5 : 8);
                cardNameText.color = isLocked ? TextMuted : TextCardName;
            }
        }

        if (exhaustBadgeRoot != null)
        {
            exhaustBadgeRoot.SetActive(data.exhaustOnSend);
            if (data.exhaustOnSend)
            {
                if (exhaustBadgeImage != null)
                {
                    if (styleSet != null && styleSet.capsuleSprite != null)
                    {
                        exhaustBadgeImage.sprite = styleSet.capsuleSprite;
                        exhaustBadgeImage.type = Image.Type.Sliced;
                    }
                    exhaustBadgeImage.color = ChipNeutralBg;
                }
                if (exhaustBadgeText != null)
                {
                    exhaustBadgeText.font = uiFont;
                    exhaustBadgeText.text = "消耗";
                    exhaustBadgeText.color = TextMuted;
                }
            }
        }

        // Token 六角晶体角标（余费紧张仅此处变警示红）
        Color tokBg;
        if (isTightTokens && !isLocked)
            tokBg = DangerRed;
        else if (data.tokenCost == 0 && data.color != CardColor.Rose)
            tokBg = FreeEmerald;
        else
            tokBg = catColor;

        if (tokenBadgeImage != null)
        {
            if (styleSet != null && styleSet.capsuleSprite != null)
            {
                tokenBadgeImage.sprite = styleSet.capsuleSprite;
                tokenBadgeImage.type = Image.Type.Sliced;
            }
            tokenBadgeImage.color = tokBg;
        }

        bool hasHexIcon = tokenHexIcon != null && styleSet != null && styleSet.tokenHexSprite != null;
        if (tokenHexIcon != null)
        {
            tokenHexIcon.gameObject.SetActive(hasHexIcon);
            if (hasHexIcon)
            {
                tokenHexIcon.sprite = styleSet.tokenHexSprite;
                tokenHexIcon.color = Color.white;
            }
        }

        if (tokenCostText != null)
        {
            tokenCostText.font = uiFont;
            tokenCostText.text = hasHexIcon ? data.tokenCost.ToString() : $"{data.tokenCost}T";
            tokenCostText.color = Color.white;
        }

        // 6. L2 战术核心区（大字 15px 效果芯片 + 数值临时变动异色高亮 + 13px 加成行）
        RenderEffectStrip(data, fitState, isSweet, isBacklash, isLocked, currentBarrier, uiFont);
        RenderBonusRow(data, catColor, isLocked, uiFont);

        // 7. L3 叙事台词，长句适应剩余空间
        if (titleText != null)
        {
            titleText.font = narrativeFont;
            titleText.fontSize = 15;
            titleText.resizeTextForBestFit = true;
            titleText.resizeTextMinSize = 11;
            titleText.resizeTextMaxSize = 15;
            string rawLine = instance.GetAgentLine();
            if (!string.IsNullOrEmpty(rawLine) && !rawLine.StartsWith("“") && !rawLine.StartsWith("「") && !rawLine.StartsWith("（"))
                rawLine = $"“{rawLine}”";
            titleText.text = rawLine;
            titleText.color = isLocked ? TextMuted : TextNarrative;
        }

        // 8. L4 降噪底栏
        RenderRangeArea(data, currentDistance, maxDistance, uiFont);

        // 9. 右下角正交状态微标
        RenderStatusBadge(data, isSweet, isBacklash, isLocked, isTightTokens, isQueued, canMergeNow, currentBarrier, catColor, catLightBg, uiFont);
    }

    private void RenderRoleBadge(CardSequenceRole role, Font uiFont)
    {
        if (roleBadgeRoot == null) return;
        bool hasRole = role != CardSequenceRole.None;
        roleBadgeRoot.SetActive(hasRole);
        if (!hasRole) return;

        Color bgCol;
        Color fgCol;
        string label = CardColorHelper.GetRoleLabel(role);
        switch (role)
        {
            case CardSequenceRole.Opener:
                bgCol = ChipTealBg;
                fgCol = ChipTealFg;
                break;
            case CardSequenceRole.Finisher:
                bgCol = ChipBlueBg;
                fgCol = ChipBlueFg;
                break;
            default:
                bgCol = ChipPurpleBg;
                fgCol = ChipPurpleFg;
                break;
        }

        if (roleBadgeBgImage != null)
        {
            if (styleSet != null && styleSet.capsuleSprite != null)
            {
                roleBadgeBgImage.sprite = styleSet.capsuleSprite;
                roleBadgeBgImage.type = Image.Type.Sliced;
            }
            roleBadgeBgImage.color = bgCol;
        }

        if (roleBadgeIconImage != null)
        {
            Sprite rIcon = styleSet != null ? styleSet.GetRoleIcon(role) : null;
            roleBadgeIconImage.gameObject.SetActive(rIcon != null);
            if (rIcon != null)
            {
                roleBadgeIconImage.sprite = rIcon;
                roleBadgeIconImage.color = fgCol;
            }
        }

        if (roleBadgeText != null)
        {
            roleBadgeText.font = uiFont;
            roleBadgeText.text = label;
            roleBadgeText.color = fgCol;
        }
    }

    private void RenderEffectStrip(
        MessageSO data,
        DistanceFitState fitState,
        bool isSweet,
        bool isBacklash,
        bool isLocked,
        int currentBarrier,
        Font uiFont)
    {
        if (effectStripBgImage != null)
        {
            if (isBacklash && styleSet != null && styleSet.backlashStripSprite != null)
            {
                effectStripBgImage.sprite = styleSet.backlashStripSprite;
                effectStripBgImage.type = Image.Type.Sliced;
                effectStripBgImage.color = Color.white;
            }
            else
            {
                if (styleSet != null && styleSet.effectStripSprite != null)
                {
                    effectStripBgImage.sprite = styleSet.effectStripSprite;
                    effectStripBgImage.type = Image.Type.Sliced;
                }

                if (isSweet)
                    effectStripBgImage.color = new Color(1.000f, 0.984f, 0.914f, 1f);
                else if (!isLocked && (boundDynamic.CanMergeWithDraftTail || boundDynamic.MergeBonusWillTrigger))
                    effectStripBgImage.color = new Color(0.945f, 0.961f, 1.000f, 1f);
                else if (data.color == CardColor.Rose)
                    effectStripBgImage.color = new Color(1.000f, 0.961f, 0.969f, 1f);
                else
                    effectStripBgImage.color = new Color(0.953f, 0.967f, 0.988f, 1f);
            }
        }

        bool hasChipSlots = effectChipSlots != null && effectChipSlots.Length > 0;
        if (!hasChipSlots)
        {
            if (summaryText != null)
            {
                summaryText.gameObject.SetActive(true);
                summaryText.font = uiFont;
                summaryText.text = FormatEffectPreview(data, isLocked, currentBarrier);
                summaryText.color = isBacklash ? ChipRedFg : TextPrimary;
            }
            return;
        }

        MessageEffectFormatter.Build(data, fitState, boundDynamic, scratchChips);

        if (scratchChips.Count == 0)
        {
            for (int i = 0; i < effectChipSlots.Length; i++)
            {
                if (effectChipSlots[i].root != null)
                    effectChipSlots[i].root.SetActive(false);
            }

            if (summaryText != null)
            {
                summaryText.gameObject.SetActive(true);
                summaryText.font = uiFont;
                summaryText.text = FormatEffectPreview(data, isLocked, currentBarrier);
                summaryText.color = TextMuted;
            }
            return;
        }

        if (summaryText != null)
            summaryText.gameObject.SetActive(false);

        int count = Mathf.Min(scratchChips.Count, effectChipSlots.Length);
        for (int i = 0; i < effectChipSlots.Length; i++)
        {
            EffectChipSlot slot = effectChipSlots[i];
            if (slot.root == null) continue;

            bool active = i < count;
            slot.root.SetActive(active);
            if (!active) continue;

            EffectChipData chip = scratchChips[i];
            if (slot.backgroundImage != null)
            {
                if (styleSet != null && styleSet.capsuleSprite != null)
                {
                    slot.backgroundImage.sprite = styleSet.capsuleSprite;
                    slot.backgroundImage.type = Image.Type.Sliced;
                }
                slot.backgroundImage.color = chip.bgColor;
            }
            if (slot.labelText != null)
            {
                slot.labelText.font = uiFont;
                slot.labelText.text = chip.label;
                slot.labelText.color = chip.textColor;
            }
        }
    }

    private void RenderBonusRow(MessageSO data, Color catColor, bool isLocked, Font uiFont)
    {
        if (bonusRowRoot == null) return;

        string text = null;
        Sprite icon = null;
        Color accent = catColor;
        bool isActiveNow = false;

        if (data.fusionRole == FusionRole.Listen)
            text = "移出 1 张剩余手牌";
        else if (data.fusionRole == FusionRole.Empathy)
            text = boundDynamic.BonusDistanceDelta == 0 ? "停留 · 可改方向" :
                boundDynamic.BonusDistanceDelta < 0 ? "靠近 1 · 可改方向" : "退远 1 · 可改方向";
        else if (data.sequenceRole == CardSequenceRole.Bridge)
        {
            isActiveNow = !isLocked && (boundDynamic.CanMergeWithDraftTail || boundDynamic.MergeBonusWillTrigger);
            text = isActiveNow ? "✓ 桥接生效，连接相邻话术" : "桥接不同颜色的相邻话术";
            icon = styleSet != null ? styleSet.chainLinkIcon : null;
            accent = isActiveNow ? TempBuffPurpleBg : MessageCardStyleSetSO.GetDefaultCardColor(CardColor.Insight);
        }
        else if (data.mergeBonusEffects != null && data.mergeBonusEffects.Count > 0)
        {
            isActiveNow = !isLocked && boundDynamic.MergeBonusWillTrigger;
            text = isActiveNow
                ? $"✓ 已计入合并：{MessageEffectFormatter.FormatBonusList(data.mergeBonusEffects)}"
                : $"合并：{MessageEffectFormatter.FormatBonusList(data.mergeBonusEffects)}";
            icon = styleSet != null ? styleSet.chainLinkIcon : null;
            accent = isActiveNow ? TempBuffBg : catColor;
        }
        else if (data.sequenceRole != CardSequenceRole.None && data.sequenceBonusEffects != null && data.sequenceBonusEffects.Count > 0)
        {
            isActiveNow = !isLocked && boundDynamic.SequenceRoleWillTrigger;
            string rLabel = CardColorHelper.GetRoleLabel(data.sequenceRole);
            text = isActiveNow
                ? $"✓ {rLabel}触发：{MessageEffectFormatter.FormatBonusList(data.sequenceBonusEffects)}"
                : $"{rLabel}：{MessageEffectFormatter.FormatBonusList(data.sequenceBonusEffects)}";
            icon = styleSet != null ? styleSet.GetRoleIcon(data.sequenceRole) : null;
            accent = isActiveNow ? TempBuffBg : (data.sequenceRole == CardSequenceRole.Opener ? ChipTealFg : ChipBlueFg);
        }
        else if (data.color == CardColor.Gray && boundDynamic.AbsorbGrayNoiseActive)
        {
            isActiveNow = !isLocked && (boundDynamic.CanMergeWithDraftTail || boundDynamic.MergeBonusWillTrigger);
            text = isActiveNow ? "✓ 吞噬触发：自动消耗并额外破防" : "解读：可与相邻基色合并吞噬";
            icon = styleSet != null ? styleSet.absorbNoiseIcon : null;
            accent = isActiveNow ? TempBuffPurpleBg : MessageCardStyleSetSO.GetDefaultCardColor(CardColor.Insight);
        }

        bool show = !string.IsNullOrEmpty(text);
        bonusRowRoot.SetActive(show);
        if (!show) return;

        if (bonusDividerImage != null)
            bonusDividerImage.color = isActiveNow
                ? new Color(accent.r, accent.g, accent.b, 0.35f)
                : new Color(0.863f, 0.890f, 0.933f, 0.82f);

        if (bonusIconImage != null)
        {
            bonusIconImage.gameObject.SetActive(icon != null);
            if (icon != null)
            {
                bonusIconImage.sprite = icon;
                bonusIconImage.color = accent;
            }
        }

        if (bonusText != null)
        {
            bonusText.font = uiFont;
            bonusText.fontStyle = FontStyle.Bold;
            bonusText.text = text;
            bonusText.color = accent;
        }
    }

    private void RenderRangeArea(MessageSO data, int currentDistance, int maxDistance, Font uiFont)
    {
        bool hasSpecialRangeRule =
            data.color == CardColor.Rose ||
            data.playableZone.kind != DistanceRuleKind.Any ||
            data.sweetSpotZone.kind != DistanceRuleKind.None ||
            data.backlashZone.kind != DistanceRuleKind.None;

        if (anyRangePillRoot != null)
        {
            bool showAny = !hasSpecialRangeRule;
            anyRangePillRoot.SetActive(showAny);
            if (showAny)
            {
                if (anyRangePillImage != null)
                {
                    if (styleSet != null && styleSet.capsuleSprite != null)
                    {
                        anyRangePillImage.sprite = styleSet.capsuleSprite;
                        anyRangePillImage.type = Image.Type.Sliced;
                    }
                    anyRangePillImage.color = ChipMutedBg;
                }
                if (anyRangePillText != null)
                {
                    anyRangePillText.font = uiFont;
                    anyRangePillText.text = "全距离";
                    anyRangePillText.color = ChipMutedFg;
                }
            }
        }

        if (rangeChipSlots == null || rangeChipSlots.Length == 0) return;

        for (int i = 0; i < rangeChipSlots.Length; i++)
        {
            RangeChipSlot slot = rangeChipSlots[i];
            if (slot.root == null) continue;

            bool visible = hasSpecialRangeRule && i <= maxDistance;
            slot.root.SetActive(visible);
            if (!visible) continue;

            bool isZeroCore = i == 0 && (data.color == CardColor.Rose || data.playableZone.kind == DistanceRuleKind.ZeroOnly);
            bool playableAt = data.playableZone.Matches(i, maxDistance) && (i > 0 || isZeroCore || data.playableZone.kind == DistanceRuleKind.Any);
            bool isSweet = playableAt && data.sweetSpotZone.Matches(i, maxDistance);
            bool isBacklash = playableAt && data.backlashZone.Matches(i, maxDistance);

            Color bg;
            Color fg;
            if (isZeroCore)
            {
                bg = styleSet != null ? styleSet.coreChipBg : new Color(0.882f, 0.114f, 0.282f, 1f);
                fg = styleSet != null ? styleSet.coreChipText : Color.white;
            }
            else if (isSweet)
            {
                bg = styleSet != null ? styleSet.sweetChipBg : new Color(0.063f, 0.725f, 0.506f, 1f);
                fg = styleSet != null ? styleSet.sweetChipText : Color.white;
            }
            else if (isBacklash)
            {
                bg = styleSet != null ? styleSet.backlashChipBg : new Color(0.937f, 0.267f, 0.267f, 1f);
                fg = styleSet != null ? styleSet.backlashChipText : Color.white;
            }
            else if (playableAt && (i > 0 || !data.requiresZeroBarrier))
            {
                bg = styleSet != null ? styleSet.normalChipBg : ChipBlueBg;
                fg = styleSet != null ? styleSet.normalChipText : ChipBlueFg;
            }
            else
            {
                bg = styleSet != null ? styleSet.disabledChipBg : ChipNeutralBg;
                fg = styleSet != null ? styleSet.disabledChipText : new Color(0.580f, 0.639f, 0.722f, 1f);
            }

            if (slot.backgroundImage != null)
            {
                if (styleSet != null && styleSet.rangeChipSprite != null)
                {
                    slot.backgroundImage.sprite = styleSet.rangeChipSprite;
                    slot.backgroundImage.type = Image.Type.Sliced;
                }
                slot.backgroundImage.color = bg;
            }

            bool isCurrent = i == currentDistance;
            Color ringCol = styleSet != null
                ? styleSet.currentDistanceRingColor
                : new Color(0.118f, 0.161f, 0.231f, 0.90f);

            if (slot.ringImage != null)
            {
                slot.ringImage.enabled = isCurrent;
                if (isCurrent)
                {
                    if (styleSet != null && styleSet.rangeChipSprite != null)
                    {
                        slot.ringImage.sprite = styleSet.rangeChipSprite;
                        slot.ringImage.type = Image.Type.Sliced;
                    }
                    slot.ringImage.color = ringCol;
                }
            }

            if (slot.pointerImage != null)
            {
                bool showPointer = isCurrent && styleSet != null && styleSet.rangePointerSprite != null;
                slot.pointerImage.enabled = showPointer;
                if (showPointer)
                {
                    slot.pointerImage.sprite = styleSet.rangePointerSprite;
                    slot.pointerImage.color = ringCol;
                }
            }

            if (slot.labelText != null)
            {
                slot.labelText.font = uiFont;
                slot.labelText.text = i.ToString();
                slot.labelText.color = fg;
            }
        }
    }

    private void RenderStatusBadge(
        MessageSO data,
        bool isSweet,
        bool isBacklash,
        bool isLocked,
        bool isTightTokens,
        bool isQueued,
        bool canMergeNow,
        int currentBarrier,
        Color catColor,
        Color catLightBg,
        Font uiFont)
    {
        GameObject badgeObj = fitBadgeRoot != null
            ? fitBadgeRoot
            : (fitBadgeImage != null ? fitBadgeImage.gameObject : null);
        if (badgeObj == null) return;

        string label = null;
        Sprite icon = null;
        Color bg = Color.clear;
        Color fg = TextPrimary;

        if (planMark != null)
        {
            label = planMark;
            bg = planMark == "移出本场" ? LockBadgeBg : planMark == "待弃" ? ChipAmberBg : ChipPurpleBg;
            fg = planMark == "移出本场" ? Color.white : planMark == "待弃" ? ChipAmberFg : ChipPurpleFg;
        }
        else if (isLocked)
        {
            label = (data.requiresZeroBarrier && currentBarrier > 0) ? "心防未破 · 需距 0" : data.requiresZeroBarrier && data.playableZone.kind == DistanceRuleKind.ZeroOnly ? "心防已破 · 需距 0" : "距离不符";
            icon = styleSet != null ? styleSet.lockIcon : null;
            bg = LockBadgeBg;
            fg = Color.white;
        }
        else if (isBacklash)
        {
            label = "越界反噬";
            icon = styleSet != null ? styleSet.warnTriIcon : null;
            bg = DangerRed;
            fg = Color.white;
        }
        else if (isSweet)
        {
            label = "最佳契合";
            icon = styleSet != null ? styleSet.starSweetIcon : null;
            bg = ChipAmberBg;
            fg = ChipAmberFg;
        }
        else if (isTightTokens && !isQueued)
        {
            label = "余费紧张";
            icon = styleSet != null ? styleSet.warnTriIcon : null;
            bg = ChipRedBg;
            fg = ChipRedFg;
        }
        else if (canMergeNow)
        {
            label = data.sequenceRole == CardSequenceRole.Bridge ? "点击桥接融合" : "点击合并";
            icon = styleSet != null ? styleSet.chainLinkIcon : null;
            bg = data.sequenceRole == CardSequenceRole.Bridge ? ChipPurpleBg : catLightBg;
            fg = data.sequenceRole == CardSequenceRole.Bridge ? ChipPurpleFg : catColor;
        }
        else if (data.color == CardColor.Gray && boundDynamic.AbsorbGrayNoiseActive)
        {
            label = "可合并吞噬";
            icon = styleSet != null ? styleSet.absorbNoiseIcon : null;
            bg = ChipPurpleBg;
            fg = ChipPurpleFg;
        }
        else if (isQueued)
        {
            label = $"待发队列 #{boundQueueOrder}";
            icon = null;
            bg = catLightBg;
            fg = catColor;
        }

        bool show = !string.IsNullOrEmpty(label);
        badgeObj.SetActive(show);
        if (!show) return;

        if (fitBadgeImage != null)
        {
            if (styleSet != null && styleSet.capsuleSprite != null)
            {
                fitBadgeImage.sprite = styleSet.capsuleSprite;
                fitBadgeImage.type = Image.Type.Sliced;
            }
            fitBadgeImage.color = bg;
        }

        if (fitBadgeIconImage != null)
        {
            fitBadgeIconImage.gameObject.SetActive(icon != null);
            if (icon != null)
            {
                fitBadgeIconImage.sprite = icon;
                fitBadgeIconImage.color = fg;
            }
        }

        if (fitBadgeText != null)
        {
            fitBadgeText.font = uiFont;
            fitBadgeText.text = label;
            fitBadgeText.color = fg;
        }
    }

    private static string TrimCardName(string name, int maxChars)
    {
        if (string.IsNullOrEmpty(name)) return string.Empty;
        int dotIdx = name.IndexOf('·');
        if (dotIdx > 0)
            name = name.Substring(0, dotIdx).Trim();
        return name.Length > maxChars ? name.Substring(0, maxChars) : name;
    }

    private static string FormatEffectPreview(MessageSO data, bool isLocked, int currentBarrier)
    {
        if (data == null) return string.Empty;
        if (isLocked)
        {
            if (data.requiresZeroBarrier && currentBarrier > 0)
                return "需心防归零并进入距离 0";
            return string.IsNullOrEmpty(data.effectSummary) ? "当前心理距离暂不可发送" : data.effectSummary;
        }
        return string.IsNullOrEmpty(data.effectSummary) ? data.displayName : data.effectSummary;
    }

    private void HandleClick()
    {
        if (boundHandIndex >= 0 && isInteractable)
            Clicked?.Invoke(boundHandIndex);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (travelling) return;
        isHovering = true;
        RefreshInteractiveVisuals();

        if (boundHandIndex >= 0)
            HoverChanged?.Invoke(boundHandIndex, true);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isHovering = false;
        if (travelling) return;
        RefreshInteractiveVisuals();

        if (boundHandIndex >= 0)
            HoverChanged?.Invoke(boundHandIndex, false);
    }

    internal MessageInstance BoundMessage => boundInstance;
    private CanvasGroup travelGroup;
    private bool travelling;
    private float restingAlpha;
    private bool restingRaycasts;
    private Vector2 restingPosition;

    // 在视觉子层移动，外层仍交给 HorizontalLayoutGroup。独立透明度保留开场白的置灰状态。
    internal void Travel(Vector2 offset, float opacity)
    {
        if (visualRoot == null) return;
        if (!travelling)
        {
            if (travelGroup == null && !TryGetComponent(out travelGroup))
                travelGroup = gameObject.AddComponent<CanvasGroup>();
            restingAlpha = travelGroup.alpha;
            restingRaycasts = travelGroup.blocksRaycasts;
            travelGroup.blocksRaycasts = false;
            restingPosition = visualRoot.anchoredPosition;
            travelling = true;
        }
        travelGroup.alpha = restingAlpha * Mathf.Clamp01(opacity);
        visualRoot.anchoredPosition = BattleCardMotion.Reduced ? restingPosition : restingPosition + new Vector2(Mathf.Round(offset.x), Mathf.Round(offset.y));
    }

    internal void FinishTravel()
    {
        if (!travelling) return;
        travelling = false;
        if (travelGroup != null)
        {
            travelGroup.alpha = restingAlpha;
            travelGroup.blocksRaycasts = restingRaycasts;
        }
        if (visualRoot != null) visualRoot.anchoredPosition = restingPosition;
    }

    private void RefreshInteractiveVisuals()
    {
        if (travelling) return;
        bool elevated = isInteractable && (isSelected || isHovering);

        if (visualRoot != null)
        {
            // 始终锁死 localScale = (1,1,1)，仅做整数像素垂直抬升，杜绝悬停字糊！
            visualRoot.localScale = Vector3.one;
            if (rainWindowView != null && Application.isPlaying)
            {
                float u = Mathf.SmoothStep(0f, 1f, hoverAmount);
                float baseLift = isSelected && isInteractable ? 8f : 0f;
                visualRoot.anchoredPosition = new Vector2(0f, Mathf.Round(Mathf.Max(baseLift, hoverLiftY * u)));
            }
            else if (isSelected && isInteractable)
                visualRoot.anchoredPosition = new Vector2(0f, isHovering ? Mathf.Round(hoverLiftY) : 7f);
            else if (elevated)
                visualRoot.anchoredPosition = new Vector2(0f, Mathf.Round(hoverLiftY));
            else
                visualRoot.anchoredPosition = Vector2.zero;
        }

        if (boundInstance != null)
        {
            RenderCardContent(boundInstance, boundFitState, baseVisualState, boundCurrentDistance, boundMaxDistance, boundCurrentBarrier, showHoverOverlay: elevated);
        }
    }

    // 02-渐隐雨窗卡面实例与悬停渐隐状态
    private MessageCardRainWindowView rainWindowView;
    private RawImage rainLayer, voiceLayer;
    private float hoverAmount;
    private Color voiceTint;

    private void HideLegacyVisuals()
    {
        if (visualRoot == null) return;
        for (int i = 0; i < visualRoot.childCount; i++)
        {
            Transform child = visualRoot.GetChild(i);
            if (rainWindowView != null && child == rainWindowView.Root) continue;
            child.gameObject.SetActive(false);
        }
    }

    private static RawImage Decoration(RectTransform parent, string key)
    {
        var go = new GameObject(key, typeof(RectTransform), typeof(RawImage), typeof(LayoutElement));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        go.GetComponent<LayoutElement>().ignoreLayout = true;
        var img = go.GetComponent<RawImage>();
        img.texture = Resources.Load<Texture2D>("UI/" + key);
        img.raycastTarget = false;
        img.color = Color.clear;
        return img;
    }

    private void UpdateHoverArt()
    {
        if (rainWindowView != null)
        {
            bool v2Active = isHovering && isInteractable && boundHandIndex >= 0 &&
                boundInstance?.Data != null && baseVisualState != MessageCardVisualState.Locked;
            if (!v2Active && hoverAmount <= 0f) return;

            hoverAmount = Mathf.MoveTowards(hoverAmount, v2Active ? 1f : 0f, Time.unscaledDeltaTime / 0.22f);
            float u = Mathf.SmoothStep(0f, 1f, hoverAmount);
            rainWindowView.ApplyHoverAndBorder(u, Time.unscaledTime);

            if (!travelling && visualRoot != null)
            {
                float baseLift = isSelected && isInteractable ? 8f : 0f;
                visualRoot.localScale = Vector3.one;
                visualRoot.anchoredPosition = new Vector2(0f, Mathf.Round(Mathf.Max(baseLift, hoverLiftY * u)));
            }
            return;
        }

        bool active = isHovering && isInteractable && boundHandIndex >= 0 && titleText && tokenBadgeImage &&
            boundInstance?.Data != null && baseVisualState != MessageCardVisualState.Locked;
        if (!active && hoverAmount <= 0f) return;
        if (!rainLayer)
        {
            rainLayer = Decoration((RectTransform)titleText.transform.parent, "ChatRain");
            rainLayer.transform.SetSiblingIndex(titleText.transform.GetSiblingIndex());
            voiceLayer = Decoration((RectTransform)tokenBadgeImage.transform.parent, "ChatWave");
            var wave = voiceLayer.rectTransform;
            wave.anchorMin = wave.anchorMax = wave.pivot = new Vector2(1f, .5f);
            wave.anchoredPosition = new Vector2(-59, 0);
            wave.sizeDelta = new Vector2(40, 15);
        }
        RectTransform textRect = titleText.rectTransform;
        var rain = rainLayer.rectTransform;
        rain.anchorMin = textRect.anchorMin;
        rain.anchorMax = textRect.anchorMax;
        rain.pivot = textRect.pivot;
        rain.sizeDelta = textRect.sizeDelta;
        rain.anchoredPosition = textRect.anchoredPosition;
        hoverAmount = Mathf.MoveTowards(hoverAmount, active ? 1f : 0f, Time.unscaledDeltaTime / .22f);
        float a = Mathf.SmoothStep(0, 1, hoverAmount);
        rainLayer.color = new Color(1f, 1f, 1f, rainLayer.texture ? a * .20f : 0f);
        bool room = !cardNameText || !cardNameText.gameObject.activeSelf ||
            cardNameText.rectTransform.TransformPoint(cardNameText.rectTransform.rect.max).x + 4 <
            voiceLayer.rectTransform.TransformPoint(voiceLayer.rectTransform.rect.min).x;
        voiceLayer.color = new Color(voiceTint.r, voiceTint.g, voiceTint.b, voiceLayer.texture && room ? a * .85f : 0f);
    }

    private void ResetVisualTransform()
    {
        hoverAmount = 0;
        rainWindowView?.ApplyHoverAndBorder(0f, 0f);
        if (rainLayer) rainLayer.color = Color.clear;
        if (voiceLayer) voiceLayer.color = Color.clear;
        if (visualRoot != null)
        {
            visualRoot.anchoredPosition = Vector2.zero;
            visualRoot.localScale = Vector3.one;
        }
    }
}
