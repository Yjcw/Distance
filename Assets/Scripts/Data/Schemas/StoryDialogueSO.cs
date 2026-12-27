using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>单个会话当前的交互模式</summary>
public enum ConversationMode
{
    ReadOnly,  // 只读/归档/等待中：仅可浏览历史记录，底部不可操作
    StoryChat, // 非对战轻互动聊天：底部显示 1~3 个回复选项，可触发事件或原地切入对战
    Battle     // 心距对战：完整心理距离轨道、心防/意图、牌堆与待发消息卡
}

[Serializable]
public class StoryReplyOption
{
    [TextArea(1, 2)] public string replyText;
    [Tooltip("发送后跳转的下一剧情节点 ID（留空则结束当前轻互动分支）")]
    public string nextNodeId;
    public string requiresKey;
    [Tooltip("发送此回复时广播给章节导演的标记（如 briefing_done，留空则不广播）")]
    public string emitFlag;
    [Tooltip("若配置了关卡资产，发送此回复后当前会话原地展开心防与轨道，直接进入对战模式")]
    public SessionCaseSO enterBattleCase;
    [Tooltip("若不跳转且不进对战，切为只读态时底部显示的提示文案")]
    public string postReplyReadOnlyHint = "本段对话已告一段落 · 可随时回顾记录";
}

[Serializable]
public class StoryDialogueNode
{
    public string nodeId = "start";
    [Tooltip("进入该节点时对方发出的 1~N 条消息")]
    [TextArea(1, 3)] public string[] partnerLines;
    [Tooltip("玩家可选的 1~3 条回复选项（留空则自动转为只读态）")]
    public List<StoryReplyOption> replyOptions = new List<StoryReplyOption>();
    [Tooltip("进入该节点时自动广播给章节导演的标记（可选）")]
    public string onEnterFlag;
    [Tooltip("本节点对话结束时自动广播给章节导演的标记（有回复选项=玩家发出任意回复时触发；无选项=对方说完最后一句时触发）")]
    public string onExitFlag;
    [Tooltip("当本节点无回复选项时，切入只读态的提示语")]
    public string readOnlyHintWhenNoOptions = "本段对话已告一段落 · 仅可回顾历史记录";
}

/// <summary>
/// 非对战轻互动剧情对话配置资产：
/// 支持多节点问答、发送标记触发新来信，以及在关键节点原地无缝切入 Battle 对战模式。
/// </summary>
[CreateAssetMenu(fileName = "Story_New", menuName = "Distance/Story Dialogue Asset")]
public class StoryDialogueSO : ScriptableObject
{
    [Header("基础展示信息")]
    public string storyId = "story_01";
    public string agentName;
    [Tooltip("切换到无回复选项的剧情时，未打开的窗口也会继续收信。")]
    public bool playInBackground;
    public string defaultContactName = "新联系人";
    public Sprite defaultContactAvatar;
    public string entryNodeId = "start";

    [Header("剧情对话节点列表")]
    public List<StoryDialogueNode> nodes = new List<StoryDialogueNode>();

    public StoryDialogueNode FindNode(string nodeId)
    {
        if (nodes == null || nodes.Count == 0) return null;
        if (string.IsNullOrEmpty(nodeId)) return nodes[0];
        for (int i = 0; i < nodes.Count; i++)
        {
            if (nodes[i] != null && nodes[i].nodeId == nodeId)
                return nodes[i];
        }
        return null;
    }
}
