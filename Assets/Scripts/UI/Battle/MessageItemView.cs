using System;
using System.Collections.Generic;
using System.Text;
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

    private struct EffectChipData
    {
        public string label;
        public Color bgColor;
        public Color textColor;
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

    // 常规语义芯片色板
    private static readonly Color ChipBlueBg = new Color(0.859f, 0.918f, 0.996f, 1f);
    private static readonly Color ChipBlueFg = new Color(0.114f, 0.306f, 0.847f, 1f);
    private static readonly Color ChipTealBg = new Color(0.800f, 0.984f, 0.945f, 1f);
    private static readonly Color ChipTealFg = new Color(0.059f, 0.463f, 0.431f, 1f);
    private static readonly Color ChipGreenBg = new Color(0.863f, 0.988f, 0.906f, 1f);
    private static readonly Color ChipGreenFg = new Color(0.016f, 0.471f, 0.341f, 1f);
    private static readonly Color ChipAmberBg = new Color(0.996f, 0.953f, 0.780f, 1f);
    private static readonly Color ChipAmberFg = new Color(0.706f, 0.325f, 0.035f, 1f);
    private static readonly Color ChipRedBg = new Color(0.996f, 0.886f, 0.886f, 1f);
    private static readonly Color ChipRedFg = new Color(0.725f, 0.110f, 0.110f, 1f);
    private static readonly Color ChipPurpleBg = new Color(0.878f, 0.906f, 1.000f, 1f);
    private static readonly Color ChipPurpleFg = new Color(0.263f, 0.220f, 0.792f, 1f);
    private static readonly Color ChipRoseBg = new Color(1.000f, 0.894f, 0.902f, 1f);
    private static readonly Color ChipRoseFg = new Color(0.745f, 0.071f, 0.235f, 1f);
    private static readonly Color ChipNeutralBg = new Color(0.886f, 0.910f, 0.941f, 1f);
    private static readonly Color ChipNeutralFg = new Color(0.118f, 0.161f, 0.231f, 1f);
    private static readonly Color ChipMutedBg = new Color(0.933f, 0.949f, 0.969f, 1f);
    private static readonly Color ChipMutedFg = new Color(0.392f, 0.455f, 0.545f, 1f);

    // 数值「临时变化」异色高亮色板（一眼区分动态增益 / 动态减益）
    private static readonly Color TempBuffBg = new Color(0.020f, 0.588f, 0.412f, 1f);     // 亮翡翠绿 #059669 实底白字
    private static readonly Color TempBuffPurpleBg = new Color(0.427f, 0.157f, 0.851f, 1f); // 亮紫罗兰 #6D28D9 实底白字（额外融合破防）
    private static readonly Color TempNerfBg = new Color(0.863f, 0.149f, 0.149f, 1f);     // 警示红 #DC2626 实底白字

    private static readonly Color TextPrimary = new Color(0.118f, 0.161f, 0.231f, 1f);
    private static readonly Color TextCardName = new Color(0.200f, 0.255f, 0.333f, 1f);
    private static readonly Color TextNarrative = new Color(0.392f, 0.455f, 0.545f, 1f);
    private static readonly Color TextMuted = new Color(0.478f, 0.529f, 0.604f, 1f);
    private static readonly Color DangerRed = new Color(0.863f, 0.149f, 0.149f, 1f);
    private static readonly Color FreeEmerald = new Color(0.020f, 0.588f, 0.412f, 1f);
    private static readonly Color LockBadgeBg = new Color(0.200f, 0.255f, 0.333f, 0.92f);

    private readonly List<EffectChipData> scratchChips = new List<EffectChipData>(4);

    private int boundHandIndex = -1;
    private bool isInteractable;
    private bool isHovering;
    private bool isSelected;
    private int boundQueueOrder;
    private MessageCardDynamicContext boundDynamic;
    private MessageInstance boundInstance;
    private DistanceFitState boundFitState = DistanceFitState.Normal;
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
        MessageCardDynamicContext dynamicContext = default)
    {
        boundHandIndex = handIndex;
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

        Color catColor = styleSet != null
            ? styleSet.GetCardColor(data.color)
            : MessageCardStyleSetSO.GetDefaultCardColor(data.color);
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

        // 7. L3 轻量化叙事台词（11px 思源宋体，柔和灰让位给玩法信息）
        if (titleText != null)
        {
            titleText.font = narrativeFont;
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

        scratchChips.Clear();
        BuildDynamicEffectChips(data, fitState, isSweet, isBacklash, isLocked, boundDynamic, scratchChips);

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

        if (data.sequenceRole == CardSequenceRole.Bridge)
        {
            isActiveNow = !isLocked && (boundDynamic.CanMergeWithDraftTail || boundDynamic.MergeBonusWillTrigger);
            text = isActiveNow ? "✓ 桥接生效：焊连左右异色卡" : "桥接：无视颜色焊连左右卡";
            icon = styleSet != null ? styleSet.chainLinkIcon : null;
            accent = isActiveNow ? TempBuffPurpleBg : MessageCardStyleSetSO.GetDefaultCardColor(CardColor.Insight);
        }
        else if (data.mergeBonusEffects != null && data.mergeBonusEffects.Count > 0)
        {
            isActiveNow = !isLocked && boundDynamic.MergeBonusWillTrigger;
            text = isActiveNow
                ? $"✓ 合并触发：{FormatBonusList(data.mergeBonusEffects)}"
                : $"合并：{FormatBonusList(data.mergeBonusEffects)}";
            icon = styleSet != null ? styleSet.chainLinkIcon : null;
            accent = isActiveNow ? TempBuffBg : catColor;
        }
        else if (data.sequenceRole != CardSequenceRole.None && data.sequenceBonusEffects != null && data.sequenceBonusEffects.Count > 0)
        {
            isActiveNow = !isLocked && boundDynamic.SequenceRoleWillTrigger;
            string rLabel = CardColorHelper.GetRoleLabel(data.sequenceRole);
            text = isActiveNow
                ? $"✓ {rLabel}触发：{FormatBonusList(data.sequenceBonusEffects)}"
                : $"{rLabel}：{FormatBonusList(data.sequenceBonusEffects)}";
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

    private static int SumEffectAmount(List<SessionEffect> list, SessionEffectType type)
    {
        if (list == null) return 0;
        int sum = 0;
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] != null && list[i].type == type)
                sum += list[i].amount;
        }
        return sum;
    }

    private static bool HasEffectType(List<SessionEffect> list, SessionEffectType type)
    {
        if (list == null) return false;
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] != null && list[i].type == type) return true;
        }
        return false;
    }

    /// <summary>
    /// 构造核心效果芯片：
    /// 自动比对「卡牌基础常态数值」与「当前实时预测数值（含甜点/反噬/合并加成/上下文解读增益）」，
    /// 一旦数值发生临时变动，立即以异色高亮芯片呈现（增益=亮翡翠绿白字+↑；恶化=警示红白字+▲）。
    /// </summary>
    private static void BuildDynamicEffectChips(
        MessageSO data,
        DistanceFitState fitState,
        bool isSweet,
        bool isBacklash,
        bool isLocked,
        MessageCardDynamicContext dyn,
        List<EffectChipData> output)
    {
        if (data.color == CardColor.Rose)
        {
            output.Add(new EffectChipData
            {
                label = "送出真心 · 达成理解",
                bgColor = ChipRoseBg,
                textColor = ChipRoseFg
            });
            return;
        }

        List<SessionEffect> normalList = data.normalEffects;
        List<SessionEffect> activeList = data.GetEffectsFor(fitState);
        if (activeList == null || activeList.Count == 0)
            activeList = normalList;

        if (activeList == null || activeList.Count == 0)
        {
            if (data.color == CardColor.Gray)
            {
                bool boosted = !isLocked && dyn.BonusBarrierDelta < 0;
                output.Add(new EffectChipData
                {
                    label = boosted ? $"吞噬破防 {dyn.BonusBarrierDelta} ↑" : (dyn.AbsorbGrayNoiseActive ? "可被基色吞噬" : "移除杂讯"),
                    bgColor = boosted ? TempBuffPurpleBg : (dyn.AbsorbGrayNoiseActive ? ChipPurpleBg : ChipMutedBg),
                    textColor = boosted ? Color.white : (dyn.AbsorbGrayNoiseActive ? ChipPurpleFg : ChipMutedFg)
                });
            }
            return;
        }

        int baseBarrier = SumEffectAmount(normalList, SessionEffectType.ModifyBarrier);
        int baseDistance = SumEffectAmount(normalList, SessionEffectType.ModifyDistance);
        int baseStability = SumEffectAmount(normalList, SessionEffectType.ModifyStability);
        int baseTokens = SumEffectAmount(normalList, SessionEffectType.ModifyTokens);

        bool appliedBarrierBonus = false;
        bool appliedDistanceBonus = false;
        bool appliedStabilityBonus = false;
        bool appliedTokensBonus = false;

        for (int i = 0; i < activeList.Count; i++)
        {
            SessionEffect eff = activeList[i];
            if (eff == null) continue;

            switch (eff.type)
            {
                case SessionEffectType.ModifyBarrier:
                {
                    int effectiveAmt = eff.amount;
                    if (!isLocked && !appliedBarrierBonus && dyn.BonusBarrierDelta != 0)
                    {
                        effectiveAmt += dyn.BonusBarrierDelta;
                        appliedBarrierBonus = true;
                    }
                    bool changed = !isLocked && effectiveAmt != baseBarrier;
                    bool better = changed && effectiveAmt < baseBarrier;
                    bool worse = (changed && effectiveAmt > baseBarrier) || effectiveAmt > 0;

                    if (better)
                    {
                        output.Add(new EffectChipData
                        {
                            label = $"心防 {effectiveAmt} ↑",
                            bgColor = TempBuffBg,
                            textColor = Color.white
                        });
                    }
                    else if (worse)
                    {
                        output.Add(new EffectChipData
                        {
                            label = effectiveAmt > 0 ? $"▲ 心防 +{effectiveAmt}" : $"▼ 心防 {effectiveAmt}",
                            bgColor = TempNerfBg,
                            textColor = Color.white
                        });
                    }
                    else
                    {
                        output.Add(new EffectChipData
                        {
                            label = $"心防 {effectiveAmt}",
                            bgColor = ChipNeutralBg,
                            textColor = ChipNeutralFg
                        });
                    }
                    break;
                }

                case SessionEffectType.ModifyStability:
                {
                    int effectiveAmt = eff.amount;
                    if (!isLocked && !appliedStabilityBonus && dyn.BonusStabilityDelta != 0)
                    {
                        effectiveAmt += dyn.BonusStabilityDelta;
                        appliedStabilityBonus = true;
                    }
                    bool changed = !isLocked && effectiveAmt != baseStability;
                    bool better = changed && effectiveAmt > baseStability;
                    bool worse = (changed && effectiveAmt < baseStability) || effectiveAmt < 0;

                    if (better)
                    {
                        output.Add(new EffectChipData
                        {
                            label = $"稳态 +{effectiveAmt} ↑",
                            bgColor = TempBuffBg,
                            textColor = Color.white
                        });
                    }
                    else if (worse)
                    {
                        output.Add(new EffectChipData
                        {
                            label = $"▲ 稳态 {effectiveAmt}",
                            bgColor = TempNerfBg,
                            textColor = Color.white
                        });
                    }
                    else
                    {
                        output.Add(new EffectChipData
                        {
                            label = $"稳态 +{effectiveAmt}",
                            bgColor = ChipGreenBg,
                            textColor = ChipGreenFg
                        });
                    }
                    break;
                }

                case SessionEffectType.ModifyDistance:
                {
                    int effectiveAmt = eff.amount;
                    if (!isLocked && !appliedDistanceBonus && dyn.BonusDistanceDelta != 0)
                    {
                        effectiveAmt += dyn.BonusDistanceDelta;
                        appliedDistanceBonus = true;
                    }
                    bool changed = !isLocked && effectiveAmt != baseDistance;
                    bool isOffsetRetreat = changed && baseDistance > 0 && effectiveAmt <= 0;
                    bool isBetterApproach = changed && effectiveAmt < baseDistance;
                    bool isWorsePush = isBacklash || (changed && effectiveAmt > baseDistance);

                    if (isOffsetRetreat)
                    {
                        output.Add(new EffectChipData
                        {
                            label = effectiveAmt == 0 ? "退远已抵消 ↑" : $"← 拉近 {Mathf.Abs(effectiveAmt)} ↑",
                            bgColor = TempBuffBg,
                            textColor = Color.white
                        });
                    }
                    else if (isBetterApproach)
                    {
                        output.Add(new EffectChipData
                        {
                            label = $"← 拉近 {Mathf.Abs(effectiveAmt)} ↑",
                            bgColor = TempBuffBg,
                            textColor = Color.white
                        });
                    }
                    else if (isWorsePush && effectiveAmt > 0)
                    {
                        output.Add(new EffectChipData
                        {
                            label = $"▲ 退远 {effectiveAmt}",
                            bgColor = TempNerfBg,
                            textColor = Color.white
                        });
                    }
                    else if (effectiveAmt < 0)
                    {
                        output.Add(new EffectChipData
                        {
                            label = $"← 拉近 {Mathf.Abs(effectiveAmt)}",
                            bgColor = ChipBlueBg,
                            textColor = ChipBlueFg
                        });
                    }
                    else
                    {
                        output.Add(new EffectChipData
                        {
                            label = $"→ 退远 {effectiveAmt}",
                            bgColor = ChipTealBg,
                            textColor = ChipTealFg
                        });
                    }
                    break;
                }

                case SessionEffectType.SetDistanceToMax:
                    output.Add(new EffectChipData
                    {
                        label = "▲ 退至最远",
                        bgColor = TempNerfBg,
                        textColor = Color.white
                    });
                    break;

                case SessionEffectType.DrawMessages:
                    output.Add(new EffectChipData
                    {
                        label = $"抽 +{eff.amount}",
                        bgColor = ChipBlueBg,
                        textColor = ChipBlueFg
                    });
                    break;

                case SessionEffectType.InjectMessageToDiscard:
                    output.Add(new EffectChipData
                    {
                        label = $"▲ 杂讯 +{eff.amount}",
                        bgColor = TempNerfBg,
                        textColor = Color.white
                    });
                    break;

                case SessionEffectType.ConsumeHandByCategory:
                    output.Add(new EffectChipData
                    {
                        label = "转化杂讯",
                        bgColor = ChipPurpleBg,
                        textColor = ChipPurpleFg
                    });
                    output.Add(new EffectChipData
                    {
                        label = $"每条心防 {eff.amount}",
                        bgColor = ChipGreenBg,
                        textColor = ChipGreenFg
                    });
                    break;

                case SessionEffectType.ModifyTokens:
                {
                    int effectiveAmt = eff.amount;
                    if (!isLocked && !appliedTokensBonus && dyn.BonusTokensDelta != 0)
                    {
                        effectiveAmt += dyn.BonusTokensDelta;
                        appliedTokensBonus = true;
                    }
                    bool boosted = !isLocked && effectiveAmt > baseTokens;
                    output.Add(new EffectChipData
                    {
                        label = effectiveAmt >= 0 ? (boosted ? $"回 +{effectiveAmt}T ↑" : $"回 +{effectiveAmt}T") : $"耗 {effectiveAmt}T",
                        bgColor = boosted ? TempBuffBg : (effectiveAmt >= 0 ? ChipGreenBg : TempNerfBg),
                        textColor = (boosted || effectiveAmt < 0) ? Color.white : ChipGreenFg
                    });
                    break;
                }

                case SessionEffectType.ModifyNextTurnDraw:
                    output.Add(new EffectChipData
                    {
                        label = $"下轮抽 +{eff.amount}",
                        bgColor = ChipBlueBg,
                        textColor = ChipBlueFg
                    });
                    break;

                case SessionEffectType.GrantNextPacketShield:
                    output.Add(new EffectChipData
                    {
                        label = "下条免反噬",
                        bgColor = ChipTealBg,
                        textColor = ChipTealFg
                    });
                    break;

                case SessionEffectType.TriggerSessionComplete:
                    output.Add(new EffectChipData
                    {
                        label = "送出真心 · 达成理解",
                        bgColor = ChipRoseBg,
                        textColor = ChipRoseFg
                    });
                    break;
            }
        }

        // 若该卡原本没有心防效果，但因合并/解读规则临时获得额外破防（且槽位有空），追加一枚亮紫异色临时芯片
        if (!isLocked && !appliedBarrierBonus && dyn.BonusBarrierDelta < 0 && output.Count < 3)
        {
            output.Add(new EffectChipData
            {
                label = $"合破防 {dyn.BonusBarrierDelta} ↑",
                bgColor = TempBuffPurpleBg,
                textColor = Color.white
            });
        }
        if (!isLocked && !appliedTokensBonus && dyn.BonusTokensDelta > 0 && output.Count < 3)
        {
            output.Add(new EffectChipData
            {
                label = $"合回 +{dyn.BonusTokensDelta}T ↑",
                bgColor = TempBuffBg,
                textColor = Color.white
            });
        }
    }

    private static string FormatBonusList(List<SessionEffect> effects)
    {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < effects.Count; i++)
        {
            SessionEffect eff = effects[i];
            if (eff == null) continue;
            if (sb.Length > 0) sb.Append(" · ");
            switch (eff.type)
            {
                case SessionEffectType.ModifyBarrier:
                    sb.Append(eff.amount < 0 ? $"额外心防 {eff.amount}" : $"心防 +{eff.amount}");
                    break;
                case SessionEffectType.ModifyStability:
                    sb.Append(eff.amount >= 0 ? $"稳态 +{eff.amount}" : $"稳态 {eff.amount}");
                    break;
                case SessionEffectType.ModifyDistance:
                    sb.Append(eff.amount < 0 ? "抵消退远位移" : $"退远 {eff.amount}");
                    break;
                case SessionEffectType.ModifyTokens:
                    sb.Append(eff.amount >= 0 ? $"额外回 +{eff.amount}T" : $"耗 {eff.amount}T");
                    break;
                case SessionEffectType.ModifyNextTurnDraw:
                    sb.Append($"下轮额外抽 +{eff.amount}");
                    break;
                case SessionEffectType.GrantNextPacketShield:
                    sb.Append("下条气泡免反噬");
                    break;
                case SessionEffectType.DrawMessages:
                    sb.Append($"抽 +{eff.amount}");
                    break;
                default:
                    sb.Append("额外强化");
                    break;
            }
        }
        return sb.ToString();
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

        if (isLocked)
        {
            label = (data.requiresZeroBarrier && currentBarrier > 0) ? "心防未破 · 需距 0" : "距离不符";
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
            label = data.sequenceRole == CardSequenceRole.Bridge ? "点击桥接融合" : "点击同色融合";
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
        isHovering = true;
        RefreshInteractiveVisuals();

        if (boundHandIndex >= 0)
            HoverChanged?.Invoke(boundHandIndex, true);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isHovering = false;
        RefreshInteractiveVisuals();

        if (boundHandIndex >= 0)
            HoverChanged?.Invoke(boundHandIndex, false);
    }

    private void RefreshInteractiveVisuals()
    {
        bool elevated = isInteractable && (isSelected || isHovering);

        if (visualRoot != null)
        {
            // 始终锁死 localScale = (1,1,1)，仅做整数像素垂直抬升，杜绝悬停字糊！
            visualRoot.localScale = Vector3.one;
            if (isSelected && isInteractable)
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

    private void ResetVisualTransform()
    {
        if (visualRoot != null)
        {
            visualRoot.anchoredPosition = Vector2.zero;
            visualRoot.localScale = Vector3.one;
        }
    }
}
