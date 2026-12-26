using System.Collections.Generic;
using System.Text;
using UnityEngine;
using static MessageChipPalette;

// 单独保留文字与颜色规则，卡面组件只负责把结果绑定到预制体。
internal static class MessageChipPalette
{
    // 常规语义芯片色板
    internal static readonly Color ChipBlueBg = new Color(0.859f, 0.918f, 0.996f, 1f);
    internal static readonly Color ChipBlueFg = new Color(0.114f, 0.306f, 0.847f, 1f);
    internal static readonly Color ChipTealBg = new Color(0.800f, 0.984f, 0.945f, 1f);
    internal static readonly Color ChipTealFg = new Color(0.059f, 0.463f, 0.431f, 1f);
    internal static readonly Color ChipGreenBg = new Color(0.863f, 0.988f, 0.906f, 1f);
    internal static readonly Color ChipGreenFg = new Color(0.016f, 0.471f, 0.341f, 1f);
    internal static readonly Color ChipAmberBg = new Color(0.996f, 0.953f, 0.780f, 1f);
    internal static readonly Color ChipAmberFg = new Color(0.706f, 0.325f, 0.035f, 1f);
    internal static readonly Color ChipRedBg = new Color(0.996f, 0.886f, 0.886f, 1f);
    internal static readonly Color ChipRedFg = new Color(0.725f, 0.110f, 0.110f, 1f);
    internal static readonly Color ChipPurpleBg = new Color(0.878f, 0.906f, 1.000f, 1f);
    internal static readonly Color ChipPurpleFg = new Color(0.263f, 0.220f, 0.792f, 1f);
    internal static readonly Color ChipRoseBg = new Color(1.000f, 0.894f, 0.902f, 1f);
    internal static readonly Color ChipRoseFg = new Color(0.745f, 0.071f, 0.235f, 1f);
    internal static readonly Color ChipNeutralBg = new Color(0.886f, 0.910f, 0.941f, 1f);
    internal static readonly Color ChipNeutralFg = new Color(0.118f, 0.161f, 0.231f, 1f);
    internal static readonly Color ChipMutedBg = new Color(0.933f, 0.949f, 0.969f, 1f);
    internal static readonly Color ChipMutedFg = new Color(0.392f, 0.455f, 0.545f, 1f);

    // 数值「临时变化」异色高亮色板（一眼区分动态增益 / 动态减益）
    internal static readonly Color TempBuffBg = new Color(0.020f, 0.588f, 0.412f, 1f);     // 亮翡翠绿 #059669 实底白字
    internal static readonly Color TempBuffPurpleBg = new Color(0.427f, 0.157f, 0.851f, 1f); // 亮紫罗兰 #6D28D9 实底白字（额外融合破防）
    internal static readonly Color TempNerfBg = new Color(0.863f, 0.149f, 0.149f, 1f);     // 警示红 #DC2626 实底白字
}

internal readonly struct EffectChipData
{
    public readonly string label;
    public readonly Color bgColor, textColor;

    public EffectChipData(string text, Color background, Color foreground)
    {
        label = text;
        bgColor = background;
        textColor = foreground;
    }
}

internal static class MessageEffectFormatter
{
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

    public static void Build(MessageSO data, DistanceFitState fit, MessageCardDynamicContext context,
        List<EffectChipData> output)
    {
        output.Clear();
        if (data.color == CardColor.Rose)
        {
            output.Add(Completion);
            return;
        }

        bool locked = fit == DistanceFitState.Locked;
        var effects = locked ? data.normalEffects : data.GetEffectsFor(fit);
        if (fit == DistanceFitState.Normal && (effects == null || effects.Count == 0))
            effects = data.sweetSpotEffects;
        if (locked) context = default;

        if (effects == null || effects.Count == 0)
        {
            if (data.color == CardColor.Gray)
            {
                output.Add(context.BonusBarrierDelta < 0
                    ? new EffectChipData($"吞噬破防 {context.BonusBarrierDelta} ↑", TempBuffPurpleBg, Color.white)
                    : context.AbsorbGrayNoiseActive
                        ? new EffectChipData("可被基色吞噬", ChipPurpleBg, ChipPurpleFg)
                        : new EffectChipData("移除杂讯", ChipMutedBg, ChipMutedFg));
                context.BonusBarrierDelta = 0;
            }
        }
        else
        {
            // 同种数值在首个出现的位置汇总一次，避免两次叠加同一条合并奖励。
            for (int i = 0; i < effects.Count; i++)
            {
                SessionEffect effect = effects[i];
                if (effect == null) continue;
                var type = effect.type;
                if (type == SessionEffectType.ModifyBarrier || type == SessionEffectType.ModifyDistance ||
                    type == SessionEffectType.ModifyStability || type == SessionEffectType.ModifyTokens)
                {
                    if (AlreadyShown(effects, i, type)) continue;
                    int amount = SumEffectAmount(effects, type) + TakeBonus(ref context, type);
                    output.Add(Number(type, amount, SumEffectAmount(data.normalEffects, type), fit));
                }
                else AddSpecial(output, effect);
            }
        }

        if (output.Count < 3 && context.BonusBarrierDelta < 0)
            output.Add(new EffectChipData($"额外心防 {context.BonusBarrierDelta} ↑", TempBuffPurpleBg, Color.white));
        if (output.Count < 3 && context.BonusTokensDelta > 0)
            output.Add(Buff($"回 +{context.BonusTokensDelta}T"));
    }

    private static bool AlreadyShown(List<SessionEffect> effects, int index, SessionEffectType type)
    {
        for (int i = 0; i < index; i++)
            if (effects[i]?.type == type) return true;
        return false;
    }

    private static int TakeBonus(ref MessageCardDynamicContext context, SessionEffectType type)
    {
        switch (type)
        {
            case SessionEffectType.ModifyBarrier:
                int barrier = context.BonusBarrierDelta;
                context.BonusBarrierDelta = 0;
                return barrier;
            case SessionEffectType.ModifyTokens:
                int tokens = context.BonusTokensDelta;
                context.BonusTokensDelta = 0;
                return tokens;
            case SessionEffectType.ModifyStability: return context.BonusStabilityDelta;
            default: return context.BonusDistanceDelta;
        }
    }

    private static EffectChipData Buff(string text) => new EffectChipData(text + " ↑", TempBuffBg, Color.white);
    private static EffectChipData Warning(string text) => new EffectChipData("▲ " + text, TempNerfBg, Color.white);
    private static EffectChipData Completion => new EffectChipData("送出真心 · 达成理解", ChipRoseBg, ChipRoseFg);

    private static EffectChipData Number(SessionEffectType type, int value, int normal, DistanceFitState fit)
    {
        bool changed = fit != DistanceFitState.Locked && value != normal;
        switch (type)
        {
            case SessionEffectType.ModifyBarrier:
                if (changed && value < normal) return Buff($"心防 {value}");
                if (value > 0) return Warning($"心防 +{value}");
                if (changed) return new EffectChipData($"▼ 心防 {value}", TempNerfBg, Color.white);
                return new EffectChipData($"心防 {value}", ChipNeutralBg, ChipNeutralFg);
            case SessionEffectType.ModifyStability:
                if (value < 0 || (changed && value < normal)) return Warning($"稳态 {value}");
                return changed ? Buff($"稳态 +{value}") : new EffectChipData($"稳态 +{value}", ChipGreenBg, ChipGreenFg);
            case SessionEffectType.ModifyTokens:
                if (value < 0) return Warning($"耗 {value}T");
                if (changed && value > normal) return Buff($"回 +{value}T");
                return new EffectChipData($"回 +{value}T", ChipGreenBg, ChipGreenFg);
            default:
                if (changed && normal > 0 && value == 0) return Buff("退远已抵消");
                if (value < 0)
                    return changed && value < normal ? Buff($"← 拉近 {-value}")
                        : new EffectChipData($"← 拉近 {-value}", ChipBlueBg, ChipBlueFg);
                if (value > 0 && (fit == DistanceFitState.Backlash || (changed && value > normal)))
                    return Warning($"退远 {value}");
                return new EffectChipData($"→ 退远 {value}", ChipTealBg, ChipTealFg);
        }
    }

    private static void AddSpecial(List<EffectChipData> output, SessionEffect effect)
    {
        switch (effect.type)
        {
            case SessionEffectType.SetDistanceToMax:
                output.Add(Warning("退至最远"));
                break;
            case SessionEffectType.DrawMessages:
                output.Add(new EffectChipData($"抽 +{effect.amount}", ChipBlueBg, ChipBlueFg));
                break;
            case SessionEffectType.InjectMessageToDiscard:
                output.Add(Warning($"杂讯 +{effect.amount}"));
                break;
            case SessionEffectType.ConsumeHandByCategory:
                output.Add(new EffectChipData("转化杂讯", ChipPurpleBg, ChipPurpleFg));
                output.Add(new EffectChipData($"每条心防 {effect.amount}", ChipGreenBg, ChipGreenFg));
                break;
            case SessionEffectType.ModifyNextTurnDraw:
                output.Add(new EffectChipData($"下轮抽 +{effect.amount}", ChipBlueBg, ChipBlueFg));
                break;
            case SessionEffectType.GrantNextPacketShield:
                output.Add(new EffectChipData("下条免反噬", ChipTealBg, ChipTealFg));
                break;
            case SessionEffectType.TriggerSessionComplete:
                output.Add(Completion);
                break;
        }
    }

    public static string FormatBonusList(List<SessionEffect> effects)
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
}
