using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public struct MessageDeckEntry
{
    public MessageSO message;
    [Min(1)] public int count;
}

[CreateAssetMenu(fileName = "Case_New", menuName = "Distance/Session Case Asset")]
public class SessionCaseSO : ScriptableObject
{
    [Header("单元剧信息")]
    public string caseId = "case_00";
    public string caseTitle = "训练关：基础对齐";
    public bool isTrainingStage;
    [TextArea(2, 4)] public string briefingText;

    [Header("联系人与左侧会话列表展示")]
    [Tooltip("左侧会话栏与顶栏显示的联系人昵称（留空则自动使用 caseTitle）")]
    public string contactName;
    [Tooltip("联系人专属头像（留空则使用默认对方头像）")]
    public Sprite contactAvatar;
    [Tooltip("该会话首次出现在左侧列表时，对方发出的首条来信（可选）")]
    [TextArea(1, 3)] public string openingPartnerMessage;

    public string DisplayContactName => string.IsNullOrWhiteSpace(contactName) ? caseTitle : contactName;

    [Header("距离轨道与心防设置")]
    [Min(2)] public int maxDistance = 4;
    [Min(1)] public int minLockedDistance = 1;
    [Min(1)] public int initialDistance = 3;
    [Min(1)] public int maxBarrier = 30;

    [Header("Agent 资源与上下文窗口")]
    [Min(1)] public int maxStability = 15;
    [Min(1)] public int tokensPerTurn = 3;
    [Min(1)] public int handDrawCount = 4;
    [Tooltip("上下文窗口最大轮数（0 = 不限轮数；>0 = 超出即上下文溢出失败）")]
    [Min(0)] public int maxContextTurns = 10;

    [Header("初始消息池配置")]
    public List<MessageDeckEntry> starterMessages = new List<MessageDeckEntry>();

    [Header("局内可注入的衍生消息库（如情绪杂讯）")]
    public List<MessageSO> extraMessagePool = new List<MessageSO>();

    public bool UsesFusion => starterMessages.Exists(e => e.message != null &&
        (e.message.fusionRole == FusionRole.Express || e.message.fusionRole == FusionRole.Space));

    public MessageSO FusionCard(FusionRole role) =>
        extraMessagePool.Find(m => m != null && m.fusionRole == role);

    [Header("对方意图循环序列")]
    public List<PartnerIntentSO> intentLoop = new List<PartnerIntentSO>();

    [Header("对手性格特质 Buff（battleTraits）")]
    public List<PartnerBattleTrait> battleTraits = new List<PartnerBattleTrait>();

    /// <summary>按类型查找对手性格特质</summary>
    public PartnerBattleTrait FindTrait(PartnerTraitType traitType)
    {
        if (battleTraits == null) return null;
        for (int i = 0; i < battleTraits.Count; i++)
        {
            if (battleTraits[i] != null && battleTraits[i].type == traitType)
                return battleTraits[i];
        }
        return null;
    }

    /// <summary>按 ID 查找可注入的衍生消息资产</summary>
    public MessageSO FindExtraMessage(string messageId)
    {
        if (string.IsNullOrEmpty(messageId)) return null;
        for (int i = 0; i < extraMessagePool.Count; i++)
        {
            if (extraMessagePool[i] != null && extraMessagePool[i].id == messageId)
                return extraMessagePool[i];
        }
        return null;
    }
}
