using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 聊天气泡样式待发消息卡预制体视图（四层信息层级版）：
/// 1. 顶栏：固定色分类图标胶囊 + 短卡名/消耗标 + 六边形晶体费用标；
/// 2. 中上决策区：图形化效果芯片条（带 ← / → 方向箭头与核心数值高亮，0.3 秒扫读）；
/// 3. 中下叙事区：思源宋体柔和台词（限 2 行，保留温度不抢机械数据焦点）；
/// 4. 底栏：带顶部 ▼ 当前格指针的动态 0..maxDistance 射程芯片 + 仅异常/强化时出现的状态胶囊。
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

    [Header("第 1 层：顶部元信息槽位")]
    [SerializeField] private Image categoryAccentImage;
    [SerializeField] private Text categoryLabelText;
    [SerializeField] private Text cardNameText;
    [SerializeField] private GameObject exhaustBadgeRoot;
    [SerializeField] private Image exhaustBadgeImage;
    [SerializeField] private Text exhaustBadgeText;
    [SerializeField] private Image iconImage;
    [SerializeField] private Image tokenBadgeImage;
    [SerializeField] private Image tokenHexIcon;
    [SerializeField] private Text tokenCostText;

    [Header("第 2 层：中上图形化效果条")]
    [SerializeField] private Image effectStripBgImage;
    [SerializeField] private EffectChipSlot[] effectChipSlots;
    [SerializeField] private Text summaryText;

    [Header("第 3 层：中下叙事台词")]
    [SerializeField] private Text titleText;

    [Header("第 4 层：底部动态射程芯片与状态胶囊")]
    [SerializeField] private RangeChipSlot[] rangeChipSlots;
    [SerializeField] private GameObject fitBadgeRoot;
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

    private static readonly Color ChipBlueBg = new Color(0.898f, 0.937f, 0.988f, 1f);
    private static readonly Color ChipBlueFg = new Color(0.169f, 0.424f, 0.902f, 1f);
    private static readonly Color ChipTealBg = new Color(0.894f, 0.957f, 0.953f, 1f);
    private static readonly Color ChipTealFg = new Color(0.133f, 0.486f, 0.467f, 1f);
    private static readonly Color ChipGreenBg = new Color(0.847f, 0.961f, 0.914f, 1f);
    private static readonly Color ChipGreenFg = new Color(0.078f, 0.533f, 0.369f, 1f);
    private static readonly Color ChipRedBg = new Color(0.992f, 0.910f, 0.914f, 1f);
    private static readonly Color ChipRedFg = new Color(0.761f, 0.204f, 0.227f, 1f);
    private static readonly Color ChipPurpleBg = new Color(0.941f, 0.918f, 0.988f, 1f);
    private static readonly Color ChipPurpleFg = new Color(0.427f, 0.290f, 0.753f, 1f);
    private static readonly Color ChipRoseBg = new Color(0.992f, 0.918f, 0.945f, 1f);
    private static readonly Color ChipRoseFg = new Color(0.839f, 0.200f, 0.424f, 1f);
    private static readonly Color ChipNeutralBg = new Color(0.925f, 0.945f, 0.973f, 1f);
    private static readonly Color ChipNeutralFg = new Color(0.137f, 0.169f, 0.227f, 1f);
    private static readonly Color ChipMutedBg = new Color(0.929f, 0.941f, 0.961f, 1f);
    private static readonly Color ChipMutedFg = new Color(0.369f, 0.412f, 0.486f, 1f);
    private static readonly Color CardNameColor = new Color(0.392f, 0.443f, 0.525f, 1f);
    private static readonly Color CardNameLockedColor = new Color(0.569f, 0.608f, 0.667f, 1f);

    private readonly List<EffectChipData> scratchChips = new List<EffectChipData>(4);

    private int boundHandIndex = -1;
    private bool isInteractable;
    private bool isHovering;
    private bool isSelected;
    private MessageInstance boundInstance;
    private DistanceFitState boundFitState = DistanceFitState.Normal;
    private bool boundCanAfford = true;
    private int boundCurrentDistance = 2;
    private int boundMaxDistance = 4;
    private int boundCurrentBarrier = 10;
    private MessageCardVisualState baseVisualState = MessageCardVisualState.Normal;

    public event Action<int> Clicked;
    public event Action<int, bool> HoverChanged;

    public bool IsSelected => isSelected;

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
        ResetVisualTransform();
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
                previewCurrentBarrier);
        }
        else
        {
            Bind(0, fakeInstance, fit, canAfford, previewCurrentDistance, previewMaxDistance, previewCurrentBarrier);
        }
    }

    /// <summary>完整绑定：依据具体消息内容、当前心理距离、轨道长度与心防状态自动刷新全部卡面元素</summary>
    public void Bind(
        int handIndex,
        MessageInstance instance,
        DistanceFitState fitState,
        bool canAfford,
        int currentDistance,
        int maxDistance,
        int currentBarrier)
    {
        boundHandIndex = handIndex;
        boundInstance = instance;
        boundFitState = fitState;
        boundCanAfford = canAfford;
        boundCurrentDistance = currentDistance;
        boundMaxDistance = Mathf.Clamp(maxDistance, 1, 6);
        boundCurrentBarrier = currentBarrier;
        isHovering = false;
        isSelected = false;

        ResetVisualTransform();
        if (instance == null || instance.Data == null) return;

        isInteractable = fitState != DistanceFitState.Locked && canAfford;
        if (button != null) button.interactable = isInteractable;

        baseVisualState = ResolveVisualState(instance.Data, fitState, canAfford);
        RenderCardContent(instance, fitState, baseVisualState, currentDistance, boundMaxDistance, currentBarrier, showHoverOverlay: false);
    }

    /// <summary>切换当前卡片的选中待发状态（选中后保持抬起与蓝光高亮，等待点击发送按钮）</summary>
    public void SetSelected(bool selected)
    {
        bool next = selected && isInteractable;
        if (isSelected == next) return;
        isSelected = next;
        RefreshInteractiveVisuals();
    }

    /// <summary>供预览/展示板直接强制渲染 8 种变种之一</summary>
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
        RenderCardContent(instance, effectiveFit, visualState, currentDistance, boundMaxDistance, currentBarrier, showHoverOverlay: visualState == MessageCardVisualState.Hover);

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
        bool showHoverOverlay)
    {
        if (instance == null || instance.Data == null) return;
        MessageSO data = instance.Data;
        Font uiFont = UIFontHelper.ResolveDefaultFont();
        Font narrativeFont = UIFontHelper.ResolveNarrativeFont();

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
            bool showRing = (isSelected || (showHoverOverlay && visualState != MessageCardVisualState.Hover))
                && styleSet != null
                && styleSet.hoverRingSprite != null;
            hoverRingImage.gameObject.SetActive(showRing);
            if (showRing)
            {
                hoverRingImage.sprite = styleSet.hoverRingSprite;
                hoverRingImage.type = Image.Type.Sliced;
            }
        }

        if (dividerImage != null)
            dividerImage.color = style.dividerColor;

        // 2. Top Row: Fixed-identity Category pill + icon + optional cardName / Exhaust pill
        Color catColor = styleSet != null
            ? styleSet.GetCategoryColor(data.category)
            : new Color(0.231f, 0.510f, 0.965f, 1f);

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
            categoryLabelText.font = uiFont;
            categoryLabelText.text = MessageCardStyleSetSO.GetCategoryShortLabel(data.category);
            categoryLabelText.color = catColor;
        }

        if (iconImage != null)
        {
            Sprite resolvedIcon = data.icon != null
                ? data.icon
                : (styleSet != null ? styleSet.GetCategoryIcon(data.category) : null);
            bool hasIcon = resolvedIcon != null;
            iconImage.gameObject.SetActive(hasIcon);
            if (hasIcon)
            {
                iconImage.sprite = resolvedIcon;
                iconImage.color = catColor;
            }
        }

        if (cardNameText != null)
        {
            bool showName = !data.exhaustOnSend && !string.IsNullOrEmpty(data.displayName);
            cardNameText.gameObject.SetActive(showName);
            if (showName)
            {
                cardNameText.font = uiFont;
                cardNameText.text = TrimCardName(data.displayName);
                cardNameText.color = visualState == MessageCardVisualState.Locked ? CardNameLockedColor : CardNameColor;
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
                    exhaustBadgeImage.color = new Color(0.392f, 0.431f, 0.502f, 0.13f);
                }
                if (exhaustBadgeText != null)
                {
                    exhaustBadgeText.font = uiFont;
                    exhaustBadgeText.text = "消耗";
                    exhaustBadgeText.color = new Color(0.369f, 0.412f, 0.486f, 1f);
                }
            }
        }

        // 3. Token badge (Hex Crystal + number)
        if (tokenBadgeImage != null)
        {
            if (styleSet != null && styleSet.capsuleSprite != null)
            {
                tokenBadgeImage.sprite = styleSet.capsuleSprite;
                tokenBadgeImage.type = Image.Type.Sliced;
            }
            tokenBadgeImage.color = style.tokenBadgeBgColor;
        }

        bool hasHexIcon = tokenHexIcon != null && styleSet != null && styleSet.tokenHexSprite != null;
        if (tokenHexIcon != null)
        {
            tokenHexIcon.gameObject.SetActive(hasHexIcon);
            if (hasHexIcon)
            {
                tokenHexIcon.sprite = styleSet.tokenHexSprite;
                tokenHexIcon.color = style.tokenBadgeTextColor;
            }
        }

        if (tokenCostText != null)
        {
            tokenCostText.font = uiFont;
            tokenCostText.text = hasHexIcon ? data.tokenCost.ToString() : $"{data.tokenCost}T";
            tokenCostText.color = style.tokenBadgeTextColor;
        }

        // 4. Layer 2: Structured visual Effect Strip
        RenderEffectStrip(data, fitState, visualState, currentBarrier, uiFont, style);

        // 5. Layer 3: Narrative chat quote (Noto Serif SC)
        if (titleText != null)
        {
            titleText.font = narrativeFont;
            string rawLine = instance.GetAgentLine();
            if (!string.IsNullOrEmpty(rawLine) && !rawLine.StartsWith("“") && !rawLine.StartsWith("「") && !rawLine.StartsWith("（"))
                rawLine = $"“{rawLine}”";
            titleText.text = rawLine;
            titleText.color = style.titleTextColor;
        }

        // 6. Layer 4: Dynamic 0..maxDistance range chips with top pointer
        RenderRangeChips(data, currentDistance, maxDistance, uiFont);

        // 7. Bottom-right status pill (hidden on quiet Normal state to eliminate clutter)
        bool showFitBadge = visualState != MessageCardVisualState.Normal || isSelected;
        GameObject badgeObj = fitBadgeRoot != null
            ? fitBadgeRoot
            : (fitBadgeImage != null ? fitBadgeImage.gameObject : null);

        if (badgeObj != null)
            badgeObj.SetActive(showFitBadge);

        if (showFitBadge)
        {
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
                fitBadgeText.font = uiFont;
                string statusLabel = ResolveStatusLabel(data, visualState, currentBarrier, style.defaultStatusLabel);
                if (isSelected && baseVisualState == MessageCardVisualState.Normal)
                    statusLabel = "已选中 · 点发送";
                fitBadgeText.text = statusLabel;
                fitBadgeText.color = style.fitBadgeTextColor;
            }
        }
    }

    private void RenderEffectStrip(
        MessageSO data,
        DistanceFitState fitState,
        MessageCardVisualState visualState,
        int currentBarrier,
        Font uiFont,
        MessageCardVariantStyle style)
    {
        if (effectStripBgImage != null)
        {
            if (styleSet != null && styleSet.effectStripSprite != null)
            {
                effectStripBgImage.sprite = styleSet.effectStripSprite;
                effectStripBgImage.type = Image.Type.Sliced;
            }
            effectStripBgImage.color = ResolveEffectStripBg(visualState);
        }

        bool hasChipSlots = effectChipSlots != null && effectChipSlots.Length > 0;
        if (!hasChipSlots)
        {
            if (summaryText != null)
            {
                summaryText.gameObject.SetActive(true);
                summaryText.font = uiFont;
                summaryText.text = FormatEffectPreview(data, fitState, visualState, currentBarrier);
                summaryText.color = style.effectTextColor;
            }
            return;
        }

        scratchChips.Clear();
        bool useFallbackText = visualState == MessageCardVisualState.Locked;

        if (!useFallbackText)
            BuildEffectChips(data, fitState, visualState, scratchChips);

        if (useFallbackText || scratchChips.Count == 0)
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
                summaryText.text = FormatEffectPreview(data, fitState, visualState, currentBarrier);
                summaryText.color = style.effectTextColor;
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

    private static Color ResolveEffectStripBg(MessageCardVisualState visualState)
    {
        switch (visualState)
        {
            case MessageCardVisualState.SweetSpot:
            case MessageCardVisualState.Backlash:
            case MessageCardVisualState.CoreDraftReady:
                return Color.white;
            case MessageCardVisualState.Noise:
            case MessageCardVisualState.Locked:
            case MessageCardVisualState.InsufficientTokens:
                return new Color(0.953f, 0.961f, 0.976f, 0.92f);
            default:
                return new Color(0.957f, 0.973f, 0.996f, 1f);
        }
    }

    private static void BuildEffectChips(
        MessageSO data,
        DistanceFitState fitState,
        MessageCardVisualState visualState,
        List<EffectChipData> output)
    {
        if (visualState == MessageCardVisualState.CoreDraftReady)
        {
            output.Add(new EffectChipData
            {
                label = "♥ 送出真心 · 达成理解",
                bgColor = ChipRoseBg,
                textColor = ChipRoseFg
            });
            return;
        }

        List<SessionEffect> effects = data.GetEffectsFor(fitState);
        if (effects == null || effects.Count == 0)
            effects = data.normalEffects;

        if (effects == null || effects.Count == 0)
        {
            if (data.category == MessageCategory.Noise)
            {
                output.Add(new EffectChipData
                {
                    label = "移除杂讯",
                    bgColor = ChipMutedBg,
                    textColor = ChipMutedFg
                });
                output.Add(new EffectChipData
                {
                    label = "可留待转化",
                    bgColor = ChipPurpleBg,
                    textColor = ChipPurpleFg
                });
            }
            return;
        }

        bool isSweet = visualState == MessageCardVisualState.SweetSpot;
        bool isBacklash = visualState == MessageCardVisualState.Backlash;

        for (int i = 0; i < effects.Count; i++)
        {
            SessionEffect eff = effects[i];
            if (eff == null) continue;

            switch (eff.type)
            {
                case SessionEffectType.ModifyBarrier:
                    if (eff.amount < 0)
                    {
                        output.Add(new EffectChipData
                        {
                            label = isSweet ? $"★ 心防 {eff.amount}" : $"心防 {eff.amount}",
                            bgColor = isSweet ? ChipGreenBg : ChipNeutralBg,
                            textColor = isSweet ? ChipGreenFg : ChipNeutralFg
                        });
                    }
                    else
                    {
                        output.Add(new EffectChipData
                        {
                            label = $"▲ 心防 +{eff.amount}",
                            bgColor = ChipRedBg,
                            textColor = ChipRedFg
                        });
                    }
                    break;

                case SessionEffectType.ModifyStability:
                    if (eff.amount >= 0)
                    {
                        output.Add(new EffectChipData
                        {
                            label = $"稳定 +{eff.amount}",
                            bgColor = ChipGreenBg,
                            textColor = ChipGreenFg
                        });
                    }
                    else
                    {
                        output.Add(new EffectChipData
                        {
                            label = $"▲ 稳定 {eff.amount}",
                            bgColor = ChipRedBg,
                            textColor = ChipRedFg
                        });
                    }
                    break;

                case SessionEffectType.ModifyDistance:
                    if (eff.amount < 0)
                    {
                        output.Add(new EffectChipData
                        {
                            label = $"← 拉近 {Mathf.Abs(eff.amount)}",
                            bgColor = ChipBlueBg,
                            textColor = ChipBlueFg
                        });
                    }
                    else
                    {
                        output.Add(new EffectChipData
                        {
                            label = $"→ 退远 {eff.amount}",
                            bgColor = isBacklash ? ChipRedBg : ChipTealBg,
                            textColor = isBacklash ? ChipRedFg : ChipTealFg
                        });
                    }
                    break;

                case SessionEffectType.SetDistanceToMax:
                    output.Add(new EffectChipData
                    {
                        label = "→ 退至最远",
                        bgColor = ChipRedBg,
                        textColor = ChipRedFg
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
                        label = $"杂讯 +{eff.amount}",
                        bgColor = ChipRedBg,
                        textColor = ChipRedFg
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

                case SessionEffectType.TriggerSessionComplete:
                    output.Add(new EffectChipData
                    {
                        label = "♥ 送出真心 · 达成理解",
                        bgColor = ChipRoseBg,
                        textColor = ChipRoseFg
                    });
                    break;
            }
        }
    }

    private void RenderRangeChips(MessageSO data, int currentDistance, int maxDistance, Font uiFont)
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

            bool isCurrent = i == currentDistance;
            Color ringCol = styleSet != null
                ? styleSet.currentDistanceRingColor
                : new Color(0.137f, 0.169f, 0.227f, 0.90f);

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
                slot.labelText.text = isZeroCore ? "♥" : i.ToString();
                slot.labelText.color = fg;
            }
        }
    }

    private static string TrimCardName(string name)
    {
        if (string.IsNullOrEmpty(name)) return string.Empty;
        int dotIdx = name.IndexOf('·');
        if (dotIdx > 0)
            name = name.Substring(0, dotIdx).Trim();
        return name.Length > 9 ? name.Substring(0, 9) : name;
    }

    private static string ResolveStatusLabel(MessageSO data, MessageCardVisualState state, int currentBarrier, string fallback)
    {
        switch (state)
        {
            case MessageCardVisualState.SweetSpot:
                return "★ 最佳契合";
            case MessageCardVisualState.Backlash:
                return "▲ 越界反噬";
            case MessageCardVisualState.Locked:
                if (data != null && data.requiresZeroBarrier && currentBarrier > 0)
                    return "心防未破";
                return "距离不符";
            default:
                return string.IsNullOrEmpty(fallback) ? string.Empty : fallback;
        }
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
                return "需心防归零并进入距离 0";
            return string.IsNullOrEmpty(data.effectSummary) ? "当前心理距离暂不可发送" : data.effectSummary;
        }

        if (visualState == MessageCardVisualState.CoreDraftReady)
            return "♥ 心防已融 · 0 费发出达成理解";

        List<SessionEffect> effects = data.GetEffectsFor(fitState);
        if (effects == null || effects.Count == 0)
            effects = data.normalEffects;

        if (effects == null || effects.Count == 0)
            return string.IsNullOrEmpty(data.effectSummary) ? data.displayName : data.effectSummary;

        StringBuilder sb = new StringBuilder();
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
                    sb.Append(eff.amount < 0 ? $"稳定 {eff.amount}" : $"稳定 +{eff.amount}");
                    break;
                case SessionEffectType.ModifyDistance:
                    sb.Append(eff.amount < 0 ? $"← 拉近 {Mathf.Abs(eff.amount)}" : $"→ 退远 {eff.amount}");
                    break;
                case SessionEffectType.SetDistanceToMax:
                    sb.Append("→ 退至最远");
                    break;
                case SessionEffectType.DrawMessages:
                    sb.Append($"抽 +{eff.amount}");
                    break;
                case SessionEffectType.InjectMessageToDiscard:
                    sb.Append($"杂讯 +{eff.amount}");
                    break;
                case SessionEffectType.ConsumeHandByCategory:
                    sb.Append($"转化杂讯(每条心防 {eff.amount})");
                    break;
                case SessionEffectType.TriggerSessionComplete:
                    sb.Append("♥ 送出真心 · 达成理解");
                    break;
            }
        }

        return sb.ToString();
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
            if (isSelected && isInteractable)
            {
                visualRoot.anchoredPosition = new Vector2(0f, hoverLiftY + 2f);
                visualRoot.localScale = Vector3.one * (hoverScale + 0.01f);
            }
            else if (elevated)
            {
                visualRoot.anchoredPosition = new Vector2(0f, hoverLiftY);
                visualRoot.localScale = Vector3.one * hoverScale;
            }
            else
            {
                ResetVisualTransform();
            }
        }

        if (boundInstance != null)
        {
            MessageCardVisualState visual = elevated && baseVisualState == MessageCardVisualState.Normal
                ? MessageCardVisualState.Hover
                : baseVisualState;
            RenderCardContent(boundInstance, boundFitState, visual, boundCurrentDistance, boundMaxDistance, boundCurrentBarrier, showHoverOverlay: elevated);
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
