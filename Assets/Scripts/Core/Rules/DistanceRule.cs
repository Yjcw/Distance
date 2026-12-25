using System;

/// <summary>距离匹配规则类型</summary>
public enum DistanceRuleKind
{
    None,          // 永不匹配
    Any,           // 任意合法距离（0..maxDistance）
    ZeroOnly,      // 仅零距离（心防归零后解锁）
    Exact,         // 精确某格：d == valueA
    AbsoluteRange, // 固定区间：valueA <= d <= valueB
    FromFarEdge,   // 最远端往回数 valueA 格（4格轨取2格={3,4}，6格轨={5,6}）
    RelativeRange  // 下界=valueA，上界=maxDistance-valueB（如 valueA=2, valueB=1 表示排除两端后的中间带）
}

[Serializable]
public struct DistanceRule
{
    public DistanceRuleKind kind;
    public int valueA;
    public int valueB;

    public DistanceRule(DistanceRuleKind kind, int valueA = 0, int valueB = 0)
    {
        this.kind = kind;
        this.valueA = valueA;
        this.valueB = valueB;
    }

    // —— 快捷构造方法 ——
    public static DistanceRule None() => new DistanceRule(DistanceRuleKind.None);
    public static DistanceRule Any() => new DistanceRule(DistanceRuleKind.Any);
    public static DistanceRule ZeroOnly() => new DistanceRule(DistanceRuleKind.ZeroOnly);
    public static DistanceRule Exact(int distance) => new DistanceRule(DistanceRuleKind.Exact, distance);
    public static DistanceRule AbsoluteRange(int min, int max) => new DistanceRule(DistanceRuleKind.AbsoluteRange, min, max);
    public static DistanceRule FromFarEdge(int count) => new DistanceRule(DistanceRuleKind.FromFarEdge, count);
    public static DistanceRule RelativeRange(int minDistance, int insetFromMax) => new DistanceRule(DistanceRuleKind.RelativeRange, minDistance, insetFromMax);

    /// <summary>判断距离 distance 在轨道上限 maxDistance 下是否匹配</summary>
    public bool Matches(int distance, int maxDistance)
    {
        switch (kind)
        {
            case DistanceRuleKind.None:
                return false;
            case DistanceRuleKind.Any:
                return distance >= 0 && distance <= maxDistance;
            case DistanceRuleKind.ZeroOnly:
                return distance == 0;
            case DistanceRuleKind.Exact:
                return distance == valueA;
            case DistanceRuleKind.AbsoluteRange:
                return distance >= valueA && distance <= valueB;
            case DistanceRuleKind.FromFarEdge:
                int farStart = Math.Max(1, maxDistance - valueA + 1);
                return distance >= farStart && distance <= maxDistance;
            case DistanceRuleKind.RelativeRange:
                int upper = maxDistance - valueB;
                return distance >= valueA && distance <= upper;
            default:
                return false;
        }
    }

    /// <summary>根据当前轨道长度生成可读区间文本（例如 4格轨显示 "3~4"，6格轨自动显示 "5~6"）</summary>
    public string Describe(int maxDistance)
    {
        switch (kind)
        {
            case DistanceRuleKind.None:
                return "无";
            case DistanceRuleKind.Any:
                return "全距离";
            case DistanceRuleKind.ZeroOnly:
                return "0";
            case DistanceRuleKind.Exact:
                return valueA.ToString();
            case DistanceRuleKind.AbsoluteRange:
                return valueA == valueB ? valueA.ToString() : $"{valueA}~{valueB}";
            case DistanceRuleKind.FromFarEdge:
                int start = Math.Max(1, maxDistance - valueA + 1);
                return start >= maxDistance ? maxDistance.ToString() : $"{start}~{maxDistance}";
            case DistanceRuleKind.RelativeRange:
                int upper = maxDistance - valueB;
                if (upper < valueA) return "无";
                return valueA == upper ? valueA.ToString() : $"{valueA}~{upper}";
            default:
                return "?";
        }
    }
}
