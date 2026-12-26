using System;
using UnityEngine;

/// <summary>聊天气泡消息卡的 8 种视觉状态变种</summary>
public enum MessageCardVisualState
{
    Normal,             // 标准待发
    SweetSpot,          // 最佳契合（甜蜜点强化）
    Backlash,           // 越界反噬警告
    Hover,              // 悬停抬起高亮
    CoreDraftReady,     // 核心真心草稿破防就绪
    Noise,              // 情绪杂讯（虚线雾灰）
    InsufficientTokens, // Token 预算不足
    Locked              // 条件未满足 / 心防未破
}

[Serializable]
public struct MessageCardVariantStyle
{
    public Sprite bubbleSprite;
    public Color bubbleTint;
    public Color titleTextColor;
    public Color effectTextColor;
    public Color dividerColor;
    public Color tokenBadgeBgColor;
    public Color tokenBadgeTextColor;
    public Color fitBadgeBgColor;
    public Color fitBadgeTextColor;
    public string defaultStatusLabel;
    [Range(0.2f, 1f)] public float cardAlpha;
}

/// <summary>
/// 聊天气泡消息卡视觉样式表：
/// 集中管理 8 种状态变种的 9-Slice 气泡贴图、配色与射程芯片样式，可在 Inspector 中实时调整。
/// </summary>
[CreateAssetMenu(fileName = "MessageCardStyleSet_Default", menuName = "Distance/Message Card Style Set")]
public class MessageCardStyleSetSO : ScriptableObject
{
    [Header("v3 颜色身份 5 色 9-Slice 气泡基底（通道分离 · 永不被状态篡改）")]
    public Sprite warmBubbleSprite;
    public Sprite coolBubbleSprite;
    public Sprite insightBubbleSprite;
    public Sprite roseBubbleSprite;
    public Sprite grayBubbleSprite;

    [Header("v3 正交状态叠加层与实体序号圆标")]
    public Sprite hoverRingWhiteSprite;
    public Sprite queuedRingWhiteSprite;
    public Sprite lockedVeilSprite;
    public Sprite backlashStripSprite;
    public Sprite queueOrderBadgeSprite;
    public Sprite queueOrderBadgeRingSprite;

    [Header("v3 卡面单色线框微图标（替代 Emoji）")]
    public Sprite chainLinkIcon;
    public Sprite roleOpenerIcon;
    public Sprite roleFinisherIcon;
    public Sprite starSweetIcon;
    public Sprite warnTriIcon;
    public Sprite lockIcon;
    public Sprite absorbNoiseIcon;

    [Header("通用辅助 9-Slice 贴图")]
    public Sprite capsuleSprite;
    public Sprite rangeChipSprite;
    public Sprite hoverRingSprite;
    public Sprite tokenHexSprite;
    public Sprite rangePointerSprite;
    public Sprite effectStripSprite;

    [Header("6 类消息默认分类小图标（纯白透明 PNG，运行时按分类着色）")]
    public Sprite approachIcon;
    public Sprite retreatIcon;
    public Sprite resonateIcon;
    public Sprite transformIcon;
    public Sprite coreDraftIcon;
    public Sprite noiseIcon;

    [Header("8 种状态变种样式")]
    public MessageCardVariantStyle normalStyle = new MessageCardVariantStyle
    {
        bubbleTint = Color.white,
        titleTextColor = new Color(0.137f, 0.169f, 0.227f, 1f),
        effectTextColor = new Color(0.298f, 0.345f, 0.424f, 1f),
        dividerColor = new Color(0.843f, 0.878f, 0.925f, 0.72f),
        tokenBadgeBgColor = new Color(0.231f, 0.510f, 0.965f, 1f),
        tokenBadgeTextColor = Color.white,
        fitBadgeBgColor = new Color(0.369f, 0.412f, 0.486f, 0.14f),
        fitBadgeTextColor = new Color(0.369f, 0.412f, 0.486f, 1f),
        defaultStatusLabel = "标准发送",
        cardAlpha = 1f
    };

    public MessageCardVariantStyle sweetSpotStyle = new MessageCardVariantStyle
    {
        bubbleTint = Color.white,
        titleTextColor = new Color(0.110f, 0.200f, 0.165f, 1f),
        effectTextColor = new Color(0.086f, 0.533f, 0.369f, 1f),
        dividerColor = new Color(0.141f, 0.706f, 0.494f, 0.28f),
        tokenBadgeBgColor = new Color(0.141f, 0.706f, 0.494f, 1f),
        tokenBadgeTextColor = Color.white,
        fitBadgeBgColor = new Color(0.141f, 0.706f, 0.494f, 0.16f),
        fitBadgeTextColor = new Color(0.094f, 0.596f, 0.408f, 1f),
        defaultStatusLabel = "最佳契合",
        cardAlpha = 1f
    };

    public MessageCardVariantStyle backlashStyle = new MessageCardVariantStyle
    {
        bubbleTint = Color.white,
        titleTextColor = new Color(0.227f, 0.137f, 0.145f, 1f),
        effectTextColor = new Color(0.769f, 0.220f, 0.243f, 1f),
        dividerColor = new Color(0.878f, 0.322f, 0.341f, 0.26f),
        tokenBadgeBgColor = new Color(0.878f, 0.322f, 0.341f, 1f),
        tokenBadgeTextColor = Color.white,
        fitBadgeBgColor = new Color(0.878f, 0.322f, 0.341f, 0.15f),
        fitBadgeTextColor = new Color(0.839f, 0.251f, 0.275f, 1f),
        defaultStatusLabel = "越界反噬",
        cardAlpha = 1f
    };

    public MessageCardVariantStyle hoverStyle = new MessageCardVariantStyle
    {
        bubbleTint = Color.white,
        titleTextColor = new Color(0.118f, 0.165f, 0.255f, 1f),
        effectTextColor = new Color(0.165f, 0.361f, 0.698f, 1f),
        dividerColor = new Color(0.231f, 0.510f, 0.965f, 0.26f),
        tokenBadgeBgColor = new Color(0.231f, 0.510f, 0.965f, 1f),
        tokenBadgeTextColor = Color.white,
        fitBadgeBgColor = new Color(0.231f, 0.510f, 0.965f, 0.15f),
        fitBadgeTextColor = new Color(0.165f, 0.424f, 0.878f, 1f),
        defaultStatusLabel = "预览发送 →",
        cardAlpha = 1f
    };

    public MessageCardVariantStyle coreDraftReadyStyle = new MessageCardVariantStyle
    {
        bubbleTint = Color.white,
        titleTextColor = new Color(0.255f, 0.114f, 0.165f, 1f),
        effectTextColor = new Color(0.769f, 0.188f, 0.376f, 1f),
        dividerColor = new Color(0.910f, 0.333f, 0.502f, 0.28f),
        tokenBadgeBgColor = new Color(0.910f, 0.333f, 0.502f, 1f),
        tokenBadgeTextColor = Color.white,
        fitBadgeBgColor = new Color(0.910f, 0.333f, 0.502f, 0.16f),
        fitBadgeTextColor = new Color(0.863f, 0.220f, 0.416f, 1f),
        defaultStatusLabel = "真心就绪",
        cardAlpha = 1f
    };

    public MessageCardVariantStyle noiseStyle = new MessageCardVariantStyle
    {
        bubbleTint = Color.white,
        titleTextColor = new Color(0.251f, 0.278f, 0.333f, 1f),
        effectTextColor = new Color(0.408f, 0.447f, 0.510f, 1f),
        dividerColor = new Color(0.604f, 0.643f, 0.710f, 0.35f),
        tokenBadgeBgColor = new Color(0.494f, 0.533f, 0.604f, 1f),
        tokenBadgeTextColor = Color.white,
        fitBadgeBgColor = new Color(0.447f, 0.486f, 0.557f, 0.15f),
        fitBadgeTextColor = new Color(0.447f, 0.486f, 0.557f, 1f),
        defaultStatusLabel = "可转化/清除",
        cardAlpha = 0.96f
    };

    public MessageCardVariantStyle insufficientTokensStyle = new MessageCardVariantStyle
    {
        bubbleTint = Color.white,
        titleTextColor = new Color(0.220f, 0.255f, 0.318f, 1f),
        effectTextColor = new Color(0.463f, 0.502f, 0.573f, 1f),
        dividerColor = new Color(0.800f, 0.831f, 0.878f, 0.65f),
        tokenBadgeBgColor = new Color(0.878f, 0.322f, 0.341f, 1f),
        tokenBadgeTextColor = Color.white,
        fitBadgeBgColor = new Color(0.878f, 0.322f, 0.341f, 0.14f),
        fitBadgeTextColor = new Color(0.839f, 0.267f, 0.282f, 1f),
        defaultStatusLabel = "Token 不足",
        cardAlpha = 0.78f
    };

    public MessageCardVariantStyle lockedStyle = new MessageCardVariantStyle
    {
        bubbleTint = Color.white,
        titleTextColor = new Color(0.416f, 0.455f, 0.518f, 1f),
        effectTextColor = new Color(0.518f, 0.557f, 0.620f, 1f),
        dividerColor = new Color(0.745f, 0.780f, 0.839f, 0.55f),
        tokenBadgeBgColor = new Color(0.643f, 0.682f, 0.745f, 1f),
        tokenBadgeTextColor = Color.white,
        fitBadgeBgColor = new Color(0.525f, 0.565f, 0.627f, 0.14f),
        fitBadgeTextColor = new Color(0.525f, 0.565f, 0.627f, 1f),
        defaultStatusLabel = "暂不可发",
        cardAlpha = 0.72f
    };

    [Header("动态射程指示芯片配色")]
    public Color sweetChipBg = new Color(0.141f, 0.706f, 0.494f, 1f);
    public Color sweetChipText = Color.white;
    public Color backlashChipBg = new Color(0.878f, 0.322f, 0.341f, 1f);
    public Color backlashChipText = Color.white;
    public Color normalChipBg = new Color(0.831f, 0.886f, 0.961f, 1f);
    public Color normalChipText = new Color(0.180f, 0.290f, 0.463f, 1f);
    public Color coreChipBg = new Color(0.910f, 0.333f, 0.502f, 1f);
    public Color coreChipText = Color.white;
    public Color disabledChipBg = new Color(0.894f, 0.914f, 0.941f, 1f);
    public Color disabledChipText = new Color(0.612f, 0.651f, 0.714f, 1f);
    public Color currentDistanceRingColor = new Color(0.137f, 0.169f, 0.227f, 0.85f);

    [Header("新颜色体系 5 色主色（暖橙 / 青绿 / 靛紫 / 玫瑰 / 灰雾）")]
    public Color warmColor = new Color(0.918f, 0.345f, 0.047f, 1f);    // #EA580C
    public Color coolColor = new Color(0.051f, 0.580f, 0.533f, 1f);    // #0D9488
    public Color insightColor = new Color(0.310f, 0.275f, 0.898f, 1f); // #4F46E5
    public Color roseColor = new Color(0.882f, 0.114f, 0.282f, 1f);    // #E11D48
    public Color grayColor = new Color(0.392f, 0.455f, 0.545f, 1f);    // #64748B

    [Header("6 类消息分类强调色（兼容旧引用）")]
    public Color approachColor = new Color(0.231f, 0.510f, 0.965f, 1f);
    public Color retreatColor = new Color(0.173f, 0.573f, 0.549f, 1f);
    public Color resonateColor = new Color(0.882f, 0.463f, 0.239f, 1f);
    public Color transformColor = new Color(0.518f, 0.384f, 0.824f, 1f);
    public Color coreDraftColor = new Color(0.878f, 0.267f, 0.447f, 1f);
    public Color noiseColor = new Color(0.447f, 0.486f, 0.557f, 1f);

    public Color GetCardColor(CardColor color)
    {
        switch (color)
        {
            case CardColor.Warm: return warmColor;
            case CardColor.Cool: return coolColor;
            case CardColor.Insight: return insightColor;
            case CardColor.Rose: return roseColor;
            case CardColor.Gray: return grayColor;
            default: return warmColor;
        }
    }

    public static Color GetDefaultCardColor(CardColor color)
    {
        switch (color)
        {
            case CardColor.Warm: return new Color(0.918f, 0.345f, 0.047f, 1f);    // #EA580C
            case CardColor.Cool: return new Color(0.051f, 0.580f, 0.533f, 1f);    // #0D9488
            case CardColor.Insight: return new Color(0.310f, 0.275f, 0.898f, 1f); // #4F46E5
            case CardColor.Rose: return new Color(0.882f, 0.114f, 0.282f, 1f);    // #E11D48
            case CardColor.Gray: return new Color(0.392f, 0.455f, 0.545f, 1f);    // #64748B
            default: return new Color(0.918f, 0.345f, 0.047f, 1f);
        }
    }

    public static Color GetCardLightBg(CardColor color)
    {
        switch (color)
        {
            case CardColor.Warm: return new Color(1.000f, 0.969f, 0.929f, 1f);    // #FFF7ED
            case CardColor.Cool: return new Color(0.941f, 0.992f, 0.980f, 1f);    // #F0FDFA
            case CardColor.Insight: return new Color(0.933f, 0.949f, 1.000f, 1f); // #EEF2FF
            case CardColor.Rose: return new Color(1.000f, 0.945f, 0.949f, 1f);    // #FFF1F2
            case CardColor.Gray: return new Color(0.945f, 0.961f, 0.976f, 1f);    // #F1F5F9
            default: return new Color(1.000f, 0.969f, 0.929f, 1f);
        }
    }

    public Sprite GetColorBubbleSprite(CardColor color)
    {
        switch (color)
        {
            case CardColor.Warm: return warmBubbleSprite != null ? warmBubbleSprite : normalStyle.bubbleSprite;
            case CardColor.Cool: return coolBubbleSprite != null ? coolBubbleSprite : normalStyle.bubbleSprite;
            case CardColor.Insight: return insightBubbleSprite != null ? insightBubbleSprite : normalStyle.bubbleSprite;
            case CardColor.Rose: return roseBubbleSprite != null ? roseBubbleSprite : coreDraftReadyStyle.bubbleSprite;
            case CardColor.Gray: return grayBubbleSprite != null ? grayBubbleSprite : noiseStyle.bubbleSprite;
            default: return warmBubbleSprite != null ? warmBubbleSprite : normalStyle.bubbleSprite;
        }
    }

    public Sprite GetRoleIcon(CardSequenceRole role)
    {
        switch (role)
        {
            case CardSequenceRole.Opener: return roleOpenerIcon;
            case CardSequenceRole.Finisher: return roleFinisherIcon;
            case CardSequenceRole.Bridge: return chainLinkIcon;
            default: return null;
        }
    }

    public Sprite GetCardColorIcon(CardColor color)
    {
        switch (color)
        {
            case CardColor.Warm: return resonateIcon != null ? resonateIcon : approachIcon;
            case CardColor.Cool: return retreatIcon;
            case CardColor.Insight: return transformIcon;
            case CardColor.Rose: return coreDraftIcon;
            case CardColor.Gray: return noiseIcon;
            default: return approachIcon;
        }
    }

    public MessageCardVariantStyle GetStyle(MessageCardVisualState state)
    {
        switch (state)
        {
            case MessageCardVisualState.SweetSpot: return sweetSpotStyle;
            case MessageCardVisualState.Backlash: return backlashStyle;
            case MessageCardVisualState.Hover: return hoverStyle;
            case MessageCardVisualState.CoreDraftReady: return coreDraftReadyStyle;
            case MessageCardVisualState.Noise: return noiseStyle;
            case MessageCardVisualState.InsufficientTokens: return insufficientTokensStyle;
            case MessageCardVisualState.Locked: return lockedStyle;
            default: return normalStyle;
        }
    }

    public Color GetCategoryColor(MessageCategory category)
    {
        switch (category)
        {
            case MessageCategory.Approach: return approachColor;
            case MessageCategory.Retreat: return retreatColor;
            case MessageCategory.Resonate: return resonateColor;
            case MessageCategory.Transform: return transformColor;
            case MessageCategory.CoreDraft: return coreDraftColor;
            case MessageCategory.Noise: return noiseColor;
            default: return approachColor;
        }
    }

    public Sprite GetCategoryIcon(MessageCategory category)
    {
        switch (category)
        {
            case MessageCategory.Approach: return approachIcon;
            case MessageCategory.Retreat: return retreatIcon;
            case MessageCategory.Resonate: return resonateIcon;
            case MessageCategory.Transform: return transformIcon;
            case MessageCategory.CoreDraft: return coreDraftIcon;
            case MessageCategory.Noise: return noiseIcon;
            default: return approachIcon;
        }
    }

    public static string GetCategoryShortLabel(MessageCategory category)
    {
        switch (category)
        {
            case MessageCategory.Approach: return "试探";
            case MessageCategory.Retreat: return "留白";
            case MessageCategory.Resonate: return "共鸣";
            case MessageCategory.Transform: return "转化";
            case MessageCategory.CoreDraft: return "真心";
            case MessageCategory.Noise: return "杂讯";
            default: return "消息";
        }
    }

    public static string GetCategoryLabel(MessageCategory category)
    {
        switch (category)
        {
            case MessageCategory.Approach: return "试探拉近";
            case MessageCategory.Retreat: return "留白退让";
            case MessageCategory.Resonate: return "共鸣直击";
            case MessageCategory.Transform: return "语义转化";
            case MessageCategory.CoreDraft: return "核心草稿";
            case MessageCategory.Noise: return "情绪杂讯";
            default: return "消息";
        }
    }
}
