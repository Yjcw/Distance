using System.Collections.Generic;
using UnityEngine;

/// <summary>单条历史聊天记录数据</summary>
public struct ChatLogEntry
{
    public ChatSenderRole Role;
    public string SenderName;
    public string Content;

    public ChatLogEntry(ChatSenderRole role, string senderName, string content)
    {
        Role = role;
        SenderName = senderName;
        Content = content;
    }
}

/// <summary>
/// 单个会话的独立运行时档案：
/// - 支持 ReadOnly / StoryChat / Battle 三种模式并可在同一联系人窗口内原地无损流转；
/// - 独立保存完整历史聊天记录、未读数、最新摘要与状态机进度。
/// </summary>
public sealed class ConversationRecord
{
    private readonly List<ChatLogEntry> chatHistory = new List<ChatLogEntry>();

    public string ConversationId { get; }
    public ConversationMode Mode { get; private set; } = ConversationMode.ReadOnly;

    public SessionCaseSO CaseConfig { get; private set; }
    public StoryDialogueSO StoryConfig { get; private set; }
    public string CurrentStoryNodeId { get; private set; }
    public string ReadOnlyHint { get; private set; } = "该会话当前为只读状态 · 仅可回顾历史聊天记录";

    public string CustomContactName { get; private set; }
    public Sprite CustomAvatar { get; private set; }
    public bool HasOpenedOnce { get; set; }
    public bool BattleCompletionAcknowledged { get; set; }

    public SessionStateMachine StateMachine { get; } = new SessionStateMachine();
    public IReadOnlyList<ChatLogEntry> ChatHistory => chatHistory;
    public int UnreadCount { get; private set; }
    public string LastPreviewText { get; private set; } = string.Empty;

    public string DisplayName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(CustomContactName)) return CustomContactName;
            if (CaseConfig != null) return CaseConfig.DisplayContactName;
            if (StoryConfig != null && !string.IsNullOrWhiteSpace(StoryConfig.defaultContactName))
                return StoryConfig.defaultContactName;
            return ConversationId;
        }
    }

    public Sprite Avatar
    {
        get
        {
            if (CustomAvatar != null) return CustomAvatar;
            if (CaseConfig != null && CaseConfig.contactAvatar != null) return CaseConfig.contactAvatar;
            if (StoryConfig != null && StoryConfig.defaultContactAvatar != null) return StoryConfig.defaultContactAvatar;
            return null;
        }
    }

    public StoryDialogueNode CurrentStoryNode =>
        Mode == ConversationMode.StoryChat && StoryConfig != null
            ? StoryConfig.FindNode(CurrentStoryNodeId)
            : null;

    public ConversationRecord(
        string conversationId,
        string contactName = null,
        Sprite contactAvatar = null,
        SessionCaseSO caseConfig = null,
        StoryDialogueSO storyConfig = null)
    {
        CaseConfig = caseConfig;
        StoryConfig = storyConfig;
        CustomContactName = contactName;
        CustomAvatar = contactAvatar;

        ConversationId = !string.IsNullOrWhiteSpace(conversationId)
            ? conversationId
            : (caseConfig != null && !string.IsNullOrWhiteSpace(caseConfig.caseId)
                ? caseConfig.caseId
                : (storyConfig != null && !string.IsNullOrWhiteSpace(storyConfig.storyId)
                    ? storyConfig.storyId
                    : "session"));
    }

    public ConversationRecord(SessionCaseSO caseConfig, string overrideId = null)
        : this(
            !string.IsNullOrWhiteSpace(overrideId) ? overrideId : caseConfig?.caseId,
            caseConfig != null ? caseConfig.DisplayContactName : null,
            caseConfig != null ? caseConfig.contactAvatar : null,
            caseConfig,
            null)
    {
    }

    /// <summary>初始化或切入只读模式（保留已有记录或写入初始内容）</summary>
    public void EnterReadOnlyMode(string hint, string initialNoticeMessage = null, bool markUnread = false, bool clearHistory = false)
    {
        if (clearHistory)
        {
            chatHistory.Clear();
            UnreadCount = 0;
        }

        Mode = ConversationMode.ReadOnly;
        if (!string.IsNullOrWhiteSpace(hint))
            ReadOnlyHint = hint;

        if (!string.IsNullOrWhiteSpace(initialNoticeMessage))
        {
            AppendChat(ChatSenderRole.Partner, DisplayName, initialNoticeMessage, isCurrentlyOpen: !markUnread);
        }
        else if (string.IsNullOrWhiteSpace(LastPreviewText))
        {
            LastPreviewText = ReadOnlyHint;
        }
    }

    /// <summary>初始化或原地切入轻互动剧情聊天模式（返回进入首节点时触发的标记，若有）</summary>
    public string EnterStoryMode(StoryDialogueSO story, bool markUnread = false, bool clearHistory = false, string openingOverride = null)
    {
        if (clearHistory)
        {
            chatHistory.Clear();
            UnreadCount = 0;
        }

        if (story != null)
            StoryConfig = story;

        Mode = ConversationMode.StoryChat;
        CurrentStoryNodeId = StoryConfig != null ? StoryConfig.entryNodeId : null;

        if (!string.IsNullOrWhiteSpace(openingOverride))
        {
            AppendChat(ChatSenderRole.Partner, DisplayName, openingOverride, isCurrentlyOpen: !markUnread);
        }

        StoryDialogueNode entry = CurrentStoryNode;
        if (entry != null)
        {
            if (string.IsNullOrWhiteSpace(openingOverride))
                AppendStoryPartnerLines(entry, isCurrentlyOpen: !markUnread);

            if (entry.replyOptions == null || entry.replyOptions.Count == 0)
            {
                Mode = ConversationMode.ReadOnly;
                if (!string.IsNullOrWhiteSpace(entry.readOnlyHintWhenNoOptions))
                    ReadOnlyHint = entry.readOnlyHintWhenNoOptions;
            }
            return entry.onEnterFlag;
        }

        return null;
    }

    /// <summary>推进剧情对话到指定节点（返回目标节点的 onEnterFlag，若有）</summary>
    public string AdvanceStoryNode(string nextNodeId, bool isCurrentlyOpen)
    {
        if (StoryConfig == null) return null;
        StoryDialogueNode next = StoryConfig.FindNode(nextNodeId);
        if (next == null)
        {
            Mode = ConversationMode.ReadOnly;
            return null;
        }

        CurrentStoryNodeId = next.nodeId;
        AppendStoryPartnerLines(next, isCurrentlyOpen);

        if (next.replyOptions == null || next.replyOptions.Count == 0)
        {
            Mode = ConversationMode.ReadOnly;
            if (!string.IsNullOrWhiteSpace(next.readOnlyHintWhenNoOptions))
                ReadOnlyHint = next.readOnlyHintWhenNoOptions;
        }

        return next.onEnterFlag;
    }

    /// <summary>初始化或原地切入心距对战模式（clearHistory=false 时保留战前寒暄记录！）</summary>
    public void EnterBattleMode(
        SessionCaseSO battleCase,
        string incomingOpeningOverride = null,
        bool markOpeningAsUnread = false,
        bool clearHistory = false)
    {
        if (battleCase != null)
            CaseConfig = battleCase;

        if (CaseConfig == null) return;

        if (clearHistory)
        {
            chatHistory.Clear();
            UnreadCount = 0;
            LastPreviewText = string.Empty;
        }

        Mode = ConversationMode.Battle;
        BattleCompletionAcknowledged = false;
        StateMachine.StartSession(CaseConfig);

        if (!string.IsNullOrWhiteSpace(CaseConfig.briefingText))
        {
            chatHistory.Add(new ChatLogEntry(ChatSenderRole.System, "任务简报", CaseConfig.briefingText));
            if (string.IsNullOrWhiteSpace(LastPreviewText))
                LastPreviewText = CaseConfig.briefingText;
        }

        chatHistory.Add(new ChatLogEntry(
            ChatSenderRole.System,
            "",
            $"—— 进入心距深度沟通 · 第 {StateMachine.Context.CurrentContextTurn} 轮上下文（轨道 0~{StateMachine.Context.MaxDistance}）——"));

        string opening = !string.IsNullOrWhiteSpace(incomingOpeningOverride)
            ? incomingOpeningOverride
            : (clearHistory ? CaseConfig.openingPartnerMessage : null);

        if (!string.IsNullOrWhiteSpace(opening))
        {
            chatHistory.Add(new ChatLogEntry(ChatSenderRole.Partner, DisplayName, opening));
            LastPreviewText = opening;
            if (markOpeningAsUnread)
                UnreadCount = Mathf.Max(1, UnreadCount + 1);
        }
        else if (string.IsNullOrWhiteSpace(LastPreviewText))
        {
            LastPreviewText = "点击进入心距沟通…";
        }
    }

    /// <summary>向后兼容旧版：重置当前 Battle 对战</summary>
    public void StartOrRestart(string incomingOpeningOverride = null, bool markOpeningAsUnread = false)
    {
        EnterBattleMode(CaseConfig, incomingOpeningOverride, markOpeningAsUnread, clearHistory: true);
    }

    public void AppendChat(ChatSenderRole role, string senderName, string content, bool isCurrentlyOpen)
    {
        if (string.IsNullOrEmpty(content)) return;

        chatHistory.Add(new ChatLogEntry(role, senderName, content));

        if (!content.StartsWith("——"))
        {
            LastPreviewText = role == ChatSenderRole.Agent ? $"[Agent] {content}" : content;
        }

        if (!isCurrentlyOpen && role != ChatSenderRole.Agent && !content.StartsWith("——"))
        {
            UnreadCount++;
        }
    }

    public void MarkRead()
    {
        UnreadCount = 0;
    }

    private void AppendStoryPartnerLines(StoryDialogueNode node, bool isCurrentlyOpen)
    {
        if (node == null || node.partnerLines == null) return;
        for (int i = 0; i < node.partnerLines.Length; i++)
        {
            string line = node.partnerLines[i];
            if (!string.IsNullOrWhiteSpace(line))
                AppendChat(ChatSenderRole.Partner, DisplayName, line, isCurrentlyOpen);
        }
    }
}
