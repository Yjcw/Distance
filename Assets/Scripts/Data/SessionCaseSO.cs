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

    [Header("对方意图循环序列")]
    public List<PartnerIntentSO> intentLoop = new List<PartnerIntentSO>();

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
