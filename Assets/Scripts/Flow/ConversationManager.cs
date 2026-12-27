using System.Collections.Generic;

/// <summary>
/// 多会话运行时仓储（纯 C#，零 UI 依赖）：
/// 专注管理左侧会话列表、当前选中会话、置顶排序、未读计数与三模式原地流转。
/// </summary>
public sealed class ConversationManager
{
    private readonly List<ConversationRecord> conversations = new List<ConversationRecord>();

    public IReadOnlyList<ConversationRecord> Conversations => conversations;
    public ConversationRecord ActiveConversation { get; private set; }
    public string ActiveConversationId => ActiveConversation != null ? ActiveConversation.ConversationId : null;

    public void ClearAll()
    {
        conversations.Clear();
        ActiveConversation = null;
    }

    public ConversationRecord Find(string conversationId)
    {
        if (string.IsNullOrEmpty(conversationId)) return null;
        for (int i = 0; i < conversations.Count; i++)
        {
            if (conversations[i] != null && conversations[i].ConversationId == conversationId)
                return conversations[i];
        }
        return null;
    }

    public ConversationRecord RegisterStageEntry(
        StageConversationEntry entry,
        bool insertAtTop,
        out string emittedEnterFlag,
        out string emittedExitFlag,
        out bool isNewConversation)
    {
        emittedEnterFlag = null;
        emittedExitFlag = null;
        isNewConversation = false;
        if (entry == null) return null;

        string id = !string.IsNullOrWhiteSpace(entry.conversationId)
            ? entry.conversationId
            : (entry.battleCase != null ? entry.battleCase.caseId
                : (entry.storyDialogue != null ? entry.storyDialogue.storyId : "session"));

        ConversationRecord existing = Find(id);
        if (existing != null)
        {
            SetMode(
                id,
                entry.initialMode,
                entry.storyDialogue,
                entry.battleCase,
                entry.readOnlyHint,
                entry.openingMessageOverride,
                out emittedEnterFlag,
                out emittedExitFlag);
            return existing;
        }

        ConversationRecord rec = new ConversationRecord(
            id,
            entry.contactName,
            entry.contactAvatar,
            entry.battleCase,
            entry.storyDialogue);

        switch (entry.initialMode)
        {
            case ConversationMode.ReadOnly:
                string notice = !string.IsNullOrWhiteSpace(entry.openingMessageOverride)
                    ? entry.openingMessageOverride
                    : (entry.storyDialogue != null && entry.storyDialogue.FindNode(entry.storyDialogue.entryNodeId)?.partnerLines?.Length > 0
                        ? string.Join("\n", entry.storyDialogue.FindNode(entry.storyDialogue.entryNodeId).partnerLines)
                        : null);
                rec.EnterReadOnlyMode(entry.readOnlyHint, notice, markUnread: entry.markUnreadOnAppear, clearHistory: true);
                break;

            case ConversationMode.StoryChat:
                emittedEnterFlag = rec.EnterStoryMode(
                    entry.storyDialogue,
                    out emittedExitFlag,
                    markUnread: entry.markUnreadOnAppear,
                    clearHistory: true,
                    openingOverride: entry.openingMessageOverride,
                    deferOpeningLines: true);
                break;

            case ConversationMode.Battle:
                rec.EnterBattleMode(
                    entry.battleCase,
                    incomingOpeningOverride: entry.openingMessageOverride,
                    markOpeningAsUnread: entry.markUnreadOnAppear,
                    clearHistory: true,
                    deferOpeningLines: true);
                break;
        }

        if (insertAtTop) conversations.Insert(0, rec);
        else conversations.Add(rec);

        isNewConversation = true;
        return rec;
    }

    public ConversationRecord ReceiveBattleCase(
        SessionCaseSO caseAsset,
        string customOpening,
        bool markUnread,
        out bool isNewConversation)
    {
        isNewConversation = false;
        if (caseAsset == null) return null;

        string id = !string.IsNullOrWhiteSpace(caseAsset.caseId) ? caseAsset.caseId : caseAsset.name;
        ConversationRecord existing = Find(id);
        if (existing != null)
        {
            if (!string.IsNullOrWhiteSpace(customOpening))
            {
                PushIncomingMessage(id, existing.DisplayName, customOpening, out _);
            }
            else
            {
                string[] openingLines = caseAsset.GetOpeningPartnerLines();
                if (openingLines != null && openingLines.Length > 0)
                {
                    for (int i = 0; i < openingLines.Length; i++)
                        PushIncomingMessage(id, existing.DisplayName, openingLines[i], out _);
                }
                else
                {
                    PushIncomingMessage(id, existing.DisplayName, "刚刚发来一条新消息。", out _);
                }
            }
            return existing;
        }

        ConversationRecord created = new ConversationRecord(caseAsset, id);
        created.EnterBattleMode(caseAsset, customOpening, markOpeningAsUnread: markUnread, clearHistory: true, deferOpeningLines: true);
        conversations.Insert(0, created);
        isNewConversation = true;
        return created;
    }

    public ConversationRecord PushIncomingMessage(
        string conversationId,
        string senderName,
        string messageText,
        out bool isCurrentlyOpen)
    {
        isCurrentlyOpen = false;
        if (string.IsNullOrEmpty(messageText)) return null;

        ConversationRecord rec = Find(conversationId);
        if (rec == null) return null;

        isCurrentlyOpen = ActiveConversation == rec;
        string displaySender = string.IsNullOrWhiteSpace(senderName) ? rec.DisplayName : senderName;
        rec.AppendChat(ChatSenderRole.Partner, displaySender, messageText, isCurrentlyOpen);
        MoveToTop(rec);
        return rec;
    }

    public ConversationRecord SetMode(
        string conversationId,
        ConversationMode targetMode,
        StoryDialogueSO storyDialogue,
        SessionCaseSO battleCase,
        string readOnlyHint,
        string optionalMessage,
        out string emittedEnterFlag,
        out string emittedExitFlag)
    {
        emittedEnterFlag = null;
        emittedExitFlag = null;
        ConversationRecord rec = Find(conversationId);
        if (rec == null) return null;

        bool isOpen = ActiveConversation == rec;
        switch (targetMode)
        {
            case ConversationMode.ReadOnly:
                rec.EnterReadOnlyMode(readOnlyHint, optionalMessage, markUnread: !isOpen, clearHistory: false);
                break;
            case ConversationMode.StoryChat:
                emittedEnterFlag = rec.EnterStoryMode(storyDialogue, out emittedExitFlag, markUnread: !isOpen, clearHistory: false, openingOverride: optionalMessage, deferOpeningLines: true);
                break;
            case ConversationMode.Battle:
                rec.EnterBattleMode(battleCase, incomingOpeningOverride: optionalMessage, markOpeningAsUnread: !isOpen, clearHistory: false, deferOpeningLines: true);
                break;
        }

        return rec;
    }

    public ConversationRecord Select(string conversationId, out bool firstTimeOpened)
    {
        firstTimeOpened = false;
        ConversationRecord rec = Find(conversationId);
        if (rec == null) return null;

        ActiveConversation = rec;
        rec.MarkRead();

        if (!rec.HasOpenedOnce)
        {
            rec.HasOpenedOnce = true;
            firstTimeOpened = true;
        }
        return rec;
    }

    public void Deselect()
    {
        ActiveConversation = null;
    }

    public ConversationRecord PickBackgroundOrFirst()
    {
        for (int i = 0; i < conversations.Count; i++)
        {
            if (conversations[i] != ActiveConversation)
                return conversations[i];
        }
        return conversations.Count > 0 ? conversations[0] : null;
    }

    public void MoveToTop(ConversationRecord rec)
    {
        int idx = conversations.IndexOf(rec);
        if (idx > 0)
        {
            conversations.RemoveAt(idx);
            conversations.Insert(0, rec);
        }
    }
}
