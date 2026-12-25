using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 聊天气泡样式待发消息卡预制体视图：
/// 1. 根据绑定的 MessageInstance / MessageSO 自动变换卡面台词、分类胶囊、Token 徽章、消耗标记、动态 0..maxDistance 射程芯片与实时效果文案；
/// 2. 支持 8 种状态变种样式（Normal / SweetSpot / Backlash / Hover / CoreDraftReady / Noise / InsufficientTokens / Locked）；
/// 3. 外层交由 LayoutGroup 布局，内层 VisualRoot 承载悬停抬起与缩放动效；
/// 4. 支持在 Unity Inspector 编辑器中直接拖入任意 MessageSO 并切换预览状态实时查看效果。
/// </summary>
public class MessageItemView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [Serializable]
    public struct RangeChipSlot
    {
        public GameObject root;
        public Image ringImage;
        public Image backgroundImage;
        public Text labelText;
    }

    [Header("样式配置资产")]
    [SerializeField] private MessageCardStyleSetSO styleSet;

    [Header("交互与动效层")]
    [SerializeField] private Button button;
    [SerializeField] private RectTransform visualRoot;
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private float hoverLiftY = 12f;
    [SerializeField] private float hoverScale = 1.03f;

    [Header("气泡底框与悬停光环")]
    [SerializeField] private Image frameImage;
    [SerializeField] private Image hoverRingImage;
    [SerializeField] private Image dividerImage;

    [Header("顶部元信息槽位")]
    [SerializeField] private Image categoryAccentImage;
    [SerializeField] private Text categoryLabelText;
    [SerializeField] private GameObject exhaustBadgeRoot;
    [SerializeField] private Image exhaustBadgeImage;
    [SerializeField] private Text exhaustBadgeText;
    [SerializeField] private Image iconImage;
    [SerializeField] private Image tokenBadgeImage;
    [SerializeField] private Text tokenCostText;

    [Header("正文与实时效果槽位")]
    [SerializeField] private Text titleText;
    [SerializeField] private Text summaryText;

    [Header("底部动态射程芯片与状态胶囊")]
    [SerializeField] private RangeChipSlot[] rangeChipSlots;
    [SerializeField] private Image fitBadgeImage;
    [SerializeField] private Text fitBadgeText;

    [Header("编辑器实时预览（仅 Edit Mode / 调试使用）")]
    [SerializeField] private MessageSO previewMessage;
    [SerializeField] private bool overridePreviewState;
    [SerializeField] private MessageCardVisualState previewStateOverride = MessageCardVisualState.Normal;
    [SerializeField, Range(0, 6)] private int previewCurrentDistance = 2;
    [SerializeField, Range(1, 6)] private int previewMaxDistance = 4;
    [SerializeField, Min(0)] private int previewCurrentBarrier = 10;
    [SerializeField, Min(0)] private int previewCurrentTokens = 3;

    private int boundHandIndex = -1;
    private bool isInteractable;
    private bool isHovering;
    private MessageInstance boundInstance;
    private DistanceFitState boundFitState = DistanceFitState.Normal;
    private bool boundCanAfford = true;
    private int boundCurrentDistance = 2;
    private int boundMaxDistance = 4;
    private int boundCurrentBarrier = 10;
    private UIThemeSO boundTheme;
    private MessageCardVisualState baseVisualState = MessageCardVisualState.Normal;

    private static Font fallbackOsFont;

    public event Action<int> Clicked;
    public event Action<int, bool> HoverChanged;

    public MessageCardVisualState CurrentVisualState =>
        isHovering && isInteractable && baseVisualState == MessageCardVisualState.Normal
            ? MessageCardVisualState.Hover
            : baseVisualState;

    private void Awake()
    {
        if (button != null)
            button.onClick.AddListener(HandleClick);
    }

    private void OnDestroy()
    {
        if (button != null)
            button.onClick.RemoveListener(HandleClick);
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
                previewCurrentBarrier,
                null);
        }
        else
        {
            Bind(0, fakeInstance, fit, canAfford, previewCurrentDistance, previewMaxDistance, previewCurrentBarrier, null);
        }
    }

    public void SetupBubbleReferences(
        MessageCardStyleSetSO styles,
        Button btn,
        RectTransform visual,
        CanvasGroup group,
        Image frame,
        Image hoverRing,
        Image divider,
        Image categoryBg,
        Text categoryTxt,
        GameObject exhaustRoot,
        Image exhaustBg,
        Text exhaustTxt,
        Image icon,
        Image tokenBg,
        Text tokenTxt,
        Text titleTxt,
        Text summaryTxt,
        RangeChipSlot[] chips,
        Image fitBg,
        Text fitTxt)
    {
        styleSet = styles;
        button = btn;
        visualRoot = visual;
        canvasGroup = group;
        frameImage = frame;
        hoverRingImage = hoverRing;
        dividerImage = divider;
        categoryAccentImage = categoryBg;
        categoryLabelText = categoryTxt;
        exhaustBadgeRoot = exhaustRoot;
        exhaustBadgeImage = exhaustBg;
        exhaustBadgeText = exhaustTxt;
        iconImage = icon;
        tokenBadgeImage = tokenBg;
        tokenCostText = tokenTxt;
        titleText = titleTxt;
        summaryText = summaryTxt;
        rangeChipSlots = chips;
        fitBadgeImage = fitBg;
        fitBadgeText = fitTxt;
    }

    /// <summary>向后兼容旧版 5 参签名</summary>
    public void Bind(
        int handIndex,
        MessageInstance instance,
        DistanceFitState fitState,
        bool canAfford,
        UIThemeSO theme)
    {
        Bind(handIndex, instance, fitState, canAfford, 2, 4, 1, theme);
    }

    /// <summary>完整绑定：依据具体消息内容、当前心理距离、轨道长度与心防状态自动刷新全部卡面元素</summary>
    public void Bind(
        int handIndex,
        MessageInstance instance,
        DistanceFitState fitState,
        bool canAfford,
        int currentDistance,
        int maxDistance,
        int currentBarrier,
        UIThemeSO theme)
    {
        boundHandIndex = handIndex;
        boundInstance = instance;
        boundFitState = fitState;
        boundCanAfford = canAfford;
        boundCurrentDistance = currentDistance;
        boundMaxDistance = Mathf.Clamp(maxDistance, 1, 6);
        boundCurrentBarrier = currentBarrier;
        boundTheme = theme;
        isHovering = false;

        ResetVisualTransform();
        if (instance == null || instance.Data == null) return;

        isInteractable = fitState != DistanceFitState.Locked && canAfford;
        if (button != null) button.interactable = isInteractable;

        baseVisualState = ResolveVisualState(instance.Data, fitState, canAfford);
        RenderCardContent(instance, fitState, baseVisualState, currentDistance, boundMaxDistance, currentBarrier, theme, showHoverOverlay: false);
    }

    /// <summary>供预览/展示板直接强制渲染 8 种变种之一</summary>
    public void ApplyExplicitVisualState(
        MessageInstance instance,
        MessageCardVisualState visualState,
        int currentDistance,
        int maxDistance,
        int currentBarrier,
        UIThemeSO theme)
    {
        boundInstance = instance;
        boundCurrentDistance = currentDistance;
        boundMaxDistance = Mathf.Clamp(maxDistance, 1, 6);
        boundCurrentBarrier = currentBarrier;
        boundTheme = theme;
        baseVisualState = visualState;
        isInteractable = visualState != MessageCardVisualState.Locked && visualState != MessageCardVisualState.InsufficientTokens;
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
        RenderCardContent(instance, effectiveFit, visualState, currentDistance, boundMaxDistance, currentBarrier, theme, showHoverOverlay: visualState == MessageCardVisualState.Hover);

        if (visualRoot != null)
        {
            visualRoot.anchoredPosition = visualState == MessageCardVisualState.Hover ? new Vector2(0f, hoverLiftY * 0.65f) : Vector2.zero;
            visualRoot.localScale = visualState == MessageCardVisualState.Hover ? Vector3.one * hoverScale : Vector3.one;
        }
    }

    public static MessageCardVisualState ResolveVisualState(MessageSO data, DistanceFitState fitState, bool canAfford)
    {
        if (data == null) return MessageCardVisualState.Locked;
        if (fitState == DistanceFitState.Locked) return MessageCardVisualState.Locked;
        if (!canAfford) return MessageCardVisualState.InsufficientTokens;
        if (data.category == MessageCategory.CoreDraft) return MessageCardVisualState.CoreDraftReady;
        if (data.category == MessageCategory.Noise) return MessageCardVisualState.Noise;
        if (fitState == DistanceFitState.SweetSpot) return MessageCardVisualState.SweetSpot;
        if (fitState == DistanceFitState.Backlash) return MessageCardVisualState.Backlash;
        return MessageCardVisualState.Normal;
    }

    private void RenderCardContent(
        MessageInstance instance,
        DistanceFitState fitState,
        MessageCardVisualState visualState,
        int currentDistance,
        int maxDistance,
        int currentBarrier,
        UIThemeSO theme,
        bool showHoverOverlay)
    {
        if (instance == null || instance.Data == null) return;
        MessageSO data = instance.Data;
        Font font = ResolveFont(theme);

        MessageCardVariantStyle style = styleSet != null
            ? styleSet.GetStyle(visualState)
            : BuildFallbackStyle(visualState);

        // 1. Bubble frame & hover ring & alpha
        if (canvasGroup != null)
            canvasGroup.alpha = style.cardAlpha;

        if (frameImage != null)
        {
            if (style.bubbleSprite != null)
            {
                frameImage.sprite = style.bubbleSprite;
                frameImage.type = Image.Type.Sliced;
            }
            frameImage.color = style.bubbleTint;
        }

        if (hoverRingImage != null)
        {
            bool showRing = showHoverOverlay && styleSet != null && styleSet.hoverRingSprite != null && visualState != MessageCardVisualState.Hover;
            hoverRingImage.gameObject.SetActive(showRing);
            if (showRing)
            {
                hoverRingImage.sprite = styleSet.hoverRingSprite;
                hoverRingImage.type = Image.Type.Sliced;
            }
        }

        if (dividerImage != null)
            dividerImage.color = style.dividerColor;

        // 2. Category pill + optional Exhaust pill + optional Icon
        Color catColor = styleSet != null
            ? styleSet.GetCategoryColor(data.category)
            : (theme != null ? theme.GetCategoryColor(data.category) : new Color(0.231f, 0.510f, 0.965f, 1f));

        if (visualState == MessageCardVisualState.Locked)
            catColor = new Color(0.549f, 0.580f, 0.635f, 1f);

        if (categoryAccentImage != null)
        {
            if (styleSet != null && styleSet.capsuleSprite != null)
            {
                categoryAccentImage.sprite = styleSet.capsuleSprite;
                categoryAccentImage.type = Image.Type.Sliced;
            }
            categoryAccentImage.color = new Color(catColor.r, catColor.g, catColor.b, 0.14f);
        }

        if (categoryLabelText != null)
        {
            categoryLabelText.font = font;
            categoryLabelText.text = MessageCardStyleSetSO.GetCategoryLabel(data.category);
            categoryLabelText.color = catColor;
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
                    exhaustBadgeImage.color = new Color(0.392f, 0.431f, 0.502f, 0.13f);
                }
                if (exhaustBadgeText != null)
                {
                    exhaustBadgeText.font = font;
                    exhaustBadgeText.text = "消耗";
                    exhaustBadgeText.color = new Color(0.369f, 0.412f, 0.486f, 1f);
                }
            }
        }

        if (iconImage != null)
        {
            bool hasIcon = data.icon != null;
            iconImage.gameObject.SetActive(hasIcon);
            if (hasIcon) iconImage.sprite = data.icon;
        }

        // 3. Token badge
        if (tokenBadgeImage != null)
        {
            if (styleSet != null && styleSet.capsuleSprite != null)
            {
                tokenBadgeImage.sprite = styleSet.capsuleSprite;
                tokenBadgeImage.type = Image.Type.Sliced;
            }
            tokenBadgeImage.color = style.tokenBadgeBgColor;
        }
        if (tokenCostText != null)
        {
            tokenCostText.font = font;
            tokenCostText.text = $"{data.tokenCost}T";
            tokenCostText.color = style.tokenBadgeTextColor;
        }

        // 4. Main chat quote text
        if (titleText != null)
        {
            titleText.font = font;
            string rawLine = instance.GetAgentLine();
            if (!string.IsNullOrEmpty(rawLine) && !rawLine.StartsWith("“") && !rawLine.StartsWith("「"))
                rawLine = $"“{rawLine}”";
            titleText.text = rawLine;
            titleText.color = style.titleTextColor;
        }

        // 5. Dynamic context-aware effect summary
        if (summaryText != null)
        {
            summaryText.font = font;
            summaryText.text = FormatEffectPreview(data, fitState, visualState, currentBarrier);
            summaryText.color = style.effectTextColor;
        }

        // 6. Dynamic 0..maxDistance range chips
        RenderRangeChips(data, currentDistance, maxDistance, font);

        // 7. Bottom-right status pill
        if (fitBadgeImage != null)
        {
            if (styleSet != null && styleSet.capsuleSprite != null)
            {
                fitBadgeImage.sprite = styleSet.capsuleSprite;
                fitBadgeImage.type = Image.Type.Sliced;
            }
            fitBadgeImage.color = style.fitBadgeBgColor;
        }
        if (fitBadgeText != null)
        {
            fitBadgeText.font = font;
            fitBadgeText.text = ResolveStatusLabel(data, visualState, currentBarrier, style.defaultStatusLabel);
            fitBadgeText.color = style.fitBadgeTextColor;
        }
    }

    private void RenderRangeChips(MessageSO data, int currentDistance, int maxDistance, Font font)
    {
        if (rangeChipSlots == null || rangeChipSlots.Length == 0) return;

        for (int i = 0; i < rangeChipSlots.Length; i++)
        {
            RangeChipSlot slot = rangeChipSlots[i];
            if (slot.root == null) continue;

            bool visible = i <= maxDistance;
            slot.root.SetActive(visible);
            if (!visible) continue;

            bool isZeroCore = i == 0 && (data.category == MessageCategory.CoreDraft || data.playableZone.kind == DistanceRuleKind.ZeroOnly);
            bool playableAt = data.playableZone.Matches(i, maxDistance) && (i > 0 || isZeroCore || data.playableZone.kind == DistanceRuleKind.Any);
            bool isSweet = playableAt && data.sweetSpotZone.Matches(i, maxDistance);
            bool isBacklash = playableAt && data.backlashZone.Matches(i, maxDistance);

            Color bg;
            Color fg;
            if (isZeroCore)
            {
                bg = styleSet != null ? styleSet.coreChipBg : new Color(0.910f, 0.333f, 0.502f, 1f);
                fg = styleSet != null ? styleSet.coreChipText : Color.white;
            }
            else if (isSweet)
            {
                bg = styleSet != null ? styleSet.sweetChipBg : new Color(0.141f, 0.706f, 0.494f, 1f);
                fg = styleSet != null ? styleSet.sweetChipText : Color.white;
            }
            else if (isBacklash)
            {
                bg = styleSet != null ? styleSet.backlashChipBg : new Color(0.878f, 0.322f, 0.341f, 1f);
                fg = styleSet != null ? styleSet.backlashChipText : Color.white;
            }
            else if (playableAt && (i > 0 || data.requiresZeroBarrier == false))
            {
                bg = styleSet != null ? styleSet.normalChipBg : new Color(0.831f, 0.886f, 0.961f, 1f);
                fg = styleSet != null ? styleSet.normalChipText : new Color(0.180f, 0.290f, 0.463f, 1f);
            }
            else
            {
                bg = styleSet != null ? styleSet.disabledChipBg : new Color(0.894f, 0.914f, 0.941f, 1f);
                fg = styleSet != null ? styleSet.disabledChipText : new Color(0.612f, 0.651f, 0.714f, 1f);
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

            if (slot.ringImage != null)
            {
                bool isCurrent = i == currentDistance;
                slot.ringImage.enabled = isCurrent;
                if (isCurrent)
                {
                    if (styleSet != null && styleSet.rangeChipSprite != null)
                    {
                        slot.ringImage.sprite = styleSet.rangeChipSprite;
                        slot.ringImage.type = Image.Type.Sliced;
                    }
                    slot.ringImage.color = styleSet != null
                        ? styleSet.currentDistanceRingColor
                        : new Color(0.137f, 0.169f, 0.227f, 0.85f);
                }
            }

            if (slot.labelText != null)
            {
                slot.labelText.font = font;
                slot.labelText.text = i.ToString();
                slot.labelText.color = fg;
            }
        }
    }

    private static string ResolveStatusLabel(MessageSO data, MessageCardVisualState state, int currentBarrier, string fallback)
    {
        if (state == MessageCardVisualState.Locked)
        {
            if (data != null && data.requiresZeroBarrier && currentBarrier > 0)
                return "心防未破";
            return "距离不符";
        }
        return string.IsNullOrEmpty(fallback) ? "标准发送" : fallback;
    }

    private static string FormatEffectPreview(
        MessageSO data,
        DistanceFitState fitState,
        MessageCardVisualState visualState,
        int currentBarrier)
    {
        if (data == null) return string.Empty;

        if (visualState == MessageCardVisualState.Locked)
        {
            if (data.requiresZeroBarrier && currentBarrier > 0)
                return "需对方心防归零并进入距离 0";
            return string.IsNullOrEmpty(data.effectSummary) ? "当前心理距离暂不可发送" : data.effectSummary;
        }

        if (visualState == MessageCardVisualState.CoreDraftReady)
            return "★ 心防已融 · 0 费发出达成理解";

        List<SessionEffect> effects = data.GetEffectsFor(fitState);
        if (effects == null || effects.Count == 0)
            effects = data.normalEffects;

        if (effects == null || effects.Count == 0)
            return string.IsNullOrEmpty(data.effectSummary) ? data.displayName : data.effectSummary;

        StringBuilder sb = new StringBuilder();
        if (visualState == MessageCardVisualState.SweetSpot)
            sb.Append("★ 契合强化：");
        else if (visualState == MessageCardVisualState.Backlash)
            sb.Append("▲ 越界反噬：");

        for (int i = 0; i < effects.Count; i++)
        {
            SessionEffect eff = effects[i];
            if (eff == null) continue;
            if (i > 0) sb.Append(" · ");

            switch (eff.type)
            {
                case SessionEffectType.ModifyBarrier:
                    sb.Append(eff.amount < 0 ? $"心防 {eff.amount}" : $"心防 +{eff.amount}");
                    break;
                case SessionEffectType.ModifyStability:
                    sb.Append(eff.amount < 0 ? $"稳定度 {eff.amount}" : $"稳定度 +{eff.amount}");
                    break;
                case SessionEffectType.ModifyDistance:
                    sb.Append(eff.amount < 0 ? $"拉近 {Mathf.Abs(eff.amount)} 格" : $"推远 +{eff.amount} 格");
                    break;
                case SessionEffectType.SetDistanceToMax:
                    sb.Append("退至最远");
                    break;
                case SessionEffectType.DrawMessages:
                    sb.Append($"抽 {eff.amount} 条消息");
                    break;
                case SessionEffectType.InjectMessageToDiscard:
                    sb.Append($"塞入 {eff.amount} 条杂讯");
                    break;
                case SessionEffectType.ConsumeHandByCategory:
                    sb.Append($"转化全部杂讯(每条心防 {eff.amount})");
                    break;
                case SessionEffectType.TriggerSessionComplete:
                    sb.Append("送出真心 · 达成理解");
                    break;
            }
        }

        if (data.exhaustOnSend)
            sb.Append(" · 移出本局");

        return sb.ToString();
    }

    private static Font ResolveFont(UIThemeSO theme)
    {
        if (theme != null) return theme.ResolveFont();
        if (fallbackOsFont == null)
        {
            fallbackOsFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Arial" },
                24);
        }
        return fallbackOsFont;
    }

    private static MessageCardVariantStyle BuildFallbackStyle(MessageCardVisualState state)
    {
        return new MessageCardVariantStyle
        {
            bubbleTint = Color.white,
            titleTextColor = new Color(0.137f, 0.169f, 0.227f, 1f),
            effectTextColor = new Color(0.369f, 0.412f, 0.486f, 1f),
            dividerColor = new Color(0.843f, 0.878f, 0.925f, 0.72f),
            tokenBadgeBgColor = new Color(0.231f, 0.510f, 0.965f, 1f),
            tokenBadgeTextColor = Color.white,
            fitBadgeBgColor = new Color(0.369f, 0.412f, 0.486f, 0.14f),
            fitBadgeTextColor = new Color(0.369f, 0.412f, 0.486f, 1f),
            defaultStatusLabel = state.ToString(),
            cardAlpha = state == MessageCardVisualState.Locked ? 0.72f : 1f
        };
    }

    private void HandleClick()
    {
        if (boundHandIndex >= 0 && isInteractable)
            Clicked?.Invoke(boundHandIndex);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        isHovering = true;
        if (isInteractable)
        {
            if (visualRoot != null)
            {
                visualRoot.anchoredPosition = new Vector2(0f, hoverLiftY);
                visualRoot.localScale = Vector3.one * hoverScale;
            }

            if (boundInstance != null)
            {
                MessageCardVisualState hoverVisual = baseVisualState == MessageCardVisualState.Normal
                    ? MessageCardVisualState.Hover
                    : baseVisualState;
                RenderCardContent(boundInstance, boundFitState, hoverVisual, boundCurrentDistance, boundMaxDistance, boundCurrentBarrier, boundTheme, showHoverOverlay: true);
            }
        }

        if (boundHandIndex >= 0)
            HoverChanged?.Invoke(boundHandIndex, true);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isHovering = false;
        ResetVisualTransform();

        if (boundInstance != null)
        {
            RenderCardContent(boundInstance, boundFitState, baseVisualState, boundCurrentDistance, boundMaxDistance, boundCurrentBarrier, boundTheme, showHoverOverlay: false);
        }

        if (boundHandIndex >= 0)
            HoverChanged?.Invoke(boundHandIndex, false);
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
