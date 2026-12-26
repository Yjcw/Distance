using System.Collections.Generic;
using UnityEngine;

public enum FusionRole { None, Express, Space, Confide, Listen, Empathy, Truth }

[CreateAssetMenu(fileName = "Msg_New", menuName = "Distance/Message Asset")]
public class MessageSO : ScriptableObject
{
    [Header("基础信息")]
    public string id = "new_message";
    public string displayName = "新消息";
    public FusionRole fusionRole;
    public CardColor color = CardColor.Warm;
    public CardSequenceRole sequenceRole = CardSequenceRole.None;
    [Tooltip("过渡兼容字段（由 GameDataLoader 自动与 color 同步）")]
    public MessageCategory category = MessageCategory.Approach;
    [Min(0)] public int tokenCost = 1;
    [TextArea(1, 3)] public string effectSummary;

    [Header("距离规则（自动适配关卡 MaxDistance）")]
    public DistanceRule playableZone = DistanceRule.Any();
    public DistanceRule sweetSpotZone = DistanceRule.None();
    public DistanceRule backlashZone = DistanceRule.None();

    [Header("效果积木列表")]
    public List<SessionEffect> sweetSpotEffects = new List<SessionEffect>();
    public List<SessionEffect> normalEffects = new List<SessionEffect>();
    public List<SessionEffect> backlashEffects = new List<SessionEffect>();
    [Tooltip("与相邻卡牌合并为复合气泡时触发的额外效果")]
    public List<SessionEffect> mergeBonusEffects = new List<SessionEffect>();
    [Tooltip("满足排列角色（起手/收尾）时触发的额外效果")]
    public List<SessionEffect> sequenceBonusEffects = new List<SessionEffect>();

    [Header("特殊机制开关")]
    [Tooltip("是否必须对方心防归零后才能发送（如核心真心草稿）")]
    public bool requiresZeroBarrier;
    [Tooltip("发送后移出本场上下文池（如情绪杂讯）")]
    public bool exhaustOnSend;
    [Tooltip("当心防归零且进入可发距离时，自动从牌堆检索回手")]
    public bool autoRetrieveWhenReady;

    [Header("美术资源预留")]
    [Tooltip("可选消息图标（留空时界面自动隐藏图标槽，有图时自动显示）")]
    public Sprite icon;

    [Header("对话文案预留（聊天窗口包装时填写）")]
    public string[] agentLines;
    public string partnerSweetReply;
    public string partnerNormalReply;
    public string partnerBacklashReply;

    /// <summary>评估此消息在当前距离与心防下的契合状态（预览与正式结算共用）</summary>
    public DistanceFitState EvaluateFit(int distance, int maxDistance, int currentBarrier)
    {
        if (requiresZeroBarrier && currentBarrier > 0)
            return DistanceFitState.Locked;

        if (!playableZone.Matches(distance, maxDistance))
            return DistanceFitState.Locked;

        if (sweetSpotZone.Matches(distance, maxDistance))
            return DistanceFitState.SweetSpot;

        if (backlashZone.Matches(distance, maxDistance))
            return DistanceFitState.Backlash;

        return DistanceFitState.Normal;
    }

    /// <summary>获取对应契合状态要执行的效果积木列表</summary>
    public List<SessionEffect> GetEffectsFor(DistanceFitState state)
    {
        switch (state)
        {
            case DistanceFitState.SweetSpot: return sweetSpotEffects;
            case DistanceFitState.Backlash: return backlashEffects;
            case DistanceFitState.Normal: return normalEffects;
            default: return null;
        }
    }
}
