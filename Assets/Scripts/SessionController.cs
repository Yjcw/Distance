using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 神经中枢（多会话与三模式编排控制层）：
/// 1. 维护左侧会话栏多个独立 ConversationRecord（支持 ReadOnly / StoryChat / Battle 原地流转）；
/// 2. 处理选牌/选剧情回复 -> 点发送、查牌堆、结算确认与未选会话右侧全隐藏；
/// 3. 向 ChapterFlowController 广播 3 个极简事件（打开会话 / 剧情标记 / 对战结束），解耦章节剧情调度。
/// </summary>
public class SessionController : MonoBehaviour
{
    [Header("单场景回退配置（当场景中未挂载 ChapterFlowController 时生效）")]
    [SerializeField] private SessionCaseSO activeCase;
    [SerializeField] private List<SessionCaseSO> startupConversations = new List<SessionCaseSO>();
    [SerializeField] private List<SessionCaseSO> queuedIncomingConversations = new List<SessionCaseSO>();
    [Tooltip("勾选则开局自动选中第一条会话；取消勾选则开局右侧不显示聊天 UI")]
    [SerializeField] private bool selectFirstConversationOnStart;

    [Header("界面引用")]
    [SerializeField] private SessionHUDView hudView;

    private readonly List<ConversationRecord> conversations = new List<ConversationRecord>();
    private ConversationRecord activeConversation;
    private int nextIncomingQueueIndex;
    private int demoFollowUpIndex;

    private int selectedHandIndex = -1;
    private int selectedStoryReplyIndex = -1;
    private int hoveredHandIndex = -1;
    private int? hoveredPreviewDistance;

    private static readonly string[] DemoIncomingLines =
    {
        "在吗？刚刚那件事我想了好久，还是想听听你的看法……",
        "抱歉打扰一下，有句话在输入框里删了又写，不知道该不该发。",
        "其实刚才我语气有点重，你现在方便聊两句吗？"
    };

    public event Action<string> ConversationOpened;
    public event Action<string, string> StoryFlagTriggered;
    public event Action<string, SessionOutcome> BattleFinished;

    public SessionStateMachine StateMachine => activeConversation != null ? activeConversation.StateMachine : null;
    public ConversationRecord ActiveConversation => activeConversation;
    public IReadOnlyList<ConversationRecord> Conversations => conversations;

    private void Awake()
    {
        if (hudView == null)
            hudView = FindFirstObjectByType<SessionHUDView>();
    }

    private void OnEnable()
    {
        if (hudView != null)
        {
            hudView.ConversationSelected += HandleConversationSelected;
            hudView.MessageClicked += HandleMessageClicked;
            hudView.MessageHoverChanged += HandleMessageHoverChanged;
            hudView.StoryReplyClicked += HandleStoryReplyClicked;
            hudView.SendClicked += HandleSendClicked;
            hudView.EndTurnClicked += HandleEndTurnClicked;
            hudView.RestartClicked += RestartSession;
            hudView.EndOverlayContinueClicked += HandleEndOverlayContinue;
            hudView.PileViewRequested += HandlePileViewRequested;
        }
    }

    private void OnDisable()
    {
        if (hudView != null)
        {
            hudView.ConversationSelected -= HandleConversationSelected;
            hudView.MessageClicked -= HandleMessageClicked;
            hudView.MessageHoverChanged -= HandleMessageHoverChanged;
            hudView.StoryReplyClicked -= HandleStoryReplyClicked;
            hudView.SendClicked -= HandleSendClicked;
            hudView.EndTurnClicked -= HandleEndTurnClicked;
            hudView.RestartClicked -= RestartSession;
            hudView.EndOverlayContinueClicked -= HandleEndOverlayContinue;
            hudView.PileViewRequested -= HandlePileViewRequested;
        }
    }

    private void Start()
    {
        // 若场景中挂载了章节导演 ChapterFlowController，由其负责开场阶段载入；否则走原有回退初始化
        ChapterFlowController flow = FindFirstObjectByType<ChapterFlowController>();
        if (flow == null || !flow.isActiveAndEnabled)
        {
            InitializeConversations();
        }
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (IsTypingInInputField())
        {
            if (kb.escapeKey.wasPressedThisFrame && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);
            return;
        }

        if (kb.escapeKey.wasPressedThisFrame)
        {
            if (hudView != null && hudView.IsPilePopupVisible)
            {
                hudView.HidePilePopup();
                return;
            }
            if (selectedHandIndex >= 0)
            {
                SelectHandCard(-1);
                return;
            }
            if (selectedStoryReplyIndex >= 0)
            {
                SelectStoryReply(-1);
                return;
            }
            if (activeConversation != null)
            {
                DeselectConversation();
                return;
            }
        }

        if (kb.nKey.wasPressedThisFrame)
        {
            TriggerNextIncoming();
            return;
        }

        if (activeConversation == null) return;

        // F9 调试快捷键：一键模拟当前对战胜利，方便快速验收章节推进与结算流转
        if (kb.f9Key.wasPressedThisFrame && activeConversation.Mode == ConversationMode.Battle)
        {
            DebugForceWinCurrentBattle();
            return;
        }

        if (kb.rKey.wasPressedThisFrame && activeConversation.Mode == ConversationMode.Battle)
        {
            RestartSession();
            return;
        }

        if (hudView != null && hudView.IsPilePopupVisible) return;

        if (activeConversation.Mode == ConversationMode.StoryChat)
        {
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
            {
                if (selectedStoryReplyIndex >= 0) HandleSendClicked();
                return;
            }
            if (kb.digit1Key.wasPressedThisFrame) HandleStoryShortcut(0);
            else if (kb.digit2Key.wasPressedThisFrame) HandleStoryShortcut(1);
            else if (kb.digit3Key.wasPressedThisFrame) HandleStoryShortcut(2);
            return;
        }

        if (activeConversation.Mode != ConversationMode.Battle) return;
        if (StateMachine == null || StateMachine.CurrentPhase != SessionPhase.AgentTurn) return;

        if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
        {
            if (selectedHandIndex >= 0) HandleSendClicked();
            return;
        }

        if (kb.spaceKey.wasPressedThisFrame)
        {
            HandleEndTurnClicked();
            return;
        }

        if (kb.digit1Key.wasPressedThisFrame) HandleBattleNumberShortcut(0);
        else if (kb.digit2Key.wasPressedThisFrame) HandleBattleNumberShortcut(1);
        else if (kb.digit3Key.wasPressedThisFrame) HandleBattleNumberShortcut(2);
        else if (kb.digit4Key.wasPressedThisFrame) HandleBattleNumberShortcut(3);
        else if (kb.digit5Key.wasPressedThisFrame) HandleBattleNumberShortcut(4);
        else if (kb.digit6Key.wasPressedThisFrame) HandleBattleNumberShortcut(5);
    }

    /// <summary>清空全部会话并恢复右侧空白状态（供章节导演开场调用）</summary>
    public void ClearAllConversations()
    {
        conversations.Clear();
        activeConversation = null;
        selectedHandIndex = -1;
        selectedStoryReplyIndex = -1;
        hoveredHandIndex = -1;
        hoveredPreviewDistance = null;

        if (hudView != null)
        {
            hudView.HidePilePopup();
            hudView.ClearChat();
            hudView.SetRightChatVisible(false);
            hudView.RefreshConversationList(conversations, null);
        }
    }

    /// <summary>根据 StageConversationEntry 在左侧注册并弹出一个三模式会话</summary>
    public ConversationRecord RegisterStageConversation(
        StageConversationEntry entry,
        bool insertAtTop,
        bool animatePopIn)
    {
        if (entry == null) return null;

        string id = !string.IsNullOrWhiteSpace(entry.conversationId)
            ? entry.conversationId
            : (entry.battleCase != null ? entry.battleCase.caseId
                : (entry.storyDialogue != null ? entry.storyDialogue.storyId : "session"));

        ConversationRecord existing = FindConversation(id);
        if (existing != null)
        {
            SetConversationMode(id, entry.initialMode, entry.storyDialogue, entry.battleCase, entry.readOnlyHint, entry.openingMessageOverride);
            return existing;
        }

        ConversationRecord rec = new ConversationRecord(
            id,
            entry.contactName,
            entry.contactAvatar,
            entry.battleCase,
            entry.storyDialogue);

        string enterFlag = null;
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
                enterFlag = rec.EnterStoryMode(
                    entry.storyDialogue,
                    markUnread: entry.markUnreadOnAppear,
                    clearHistory: true,
                    openingOverride: entry.openingMessageOverride);
                break;

            case ConversationMode.Battle:
                rec.EnterBattleMode(
                    entry.battleCase,
                    incomingOpeningOverride: entry.openingMessageOverride,
                    markOpeningAsUnread: entry.markUnreadOnAppear,
                    clearHistory: true);
                break;
        }

        if (insertAtTop) conversations.Insert(0, rec);
        else conversations.Add(rec);

        if (hudView != null)
        {
            hudView.RefreshConversationList(
                conversations,
                activeConversation != null ? activeConversation.ConversationId : null,
                newlyPoppedConversationId: animatePopIn ? rec.ConversationId : null);
        }

        if (!string.IsNullOrWhiteSpace(enterFlag))
            StoryFlagTriggered?.Invoke(rec.ConversationId, enterFlag);

        return rec;
    }

    /// <summary>原地切换指定会话的交互模式（保留历史聊天记录，支持 ReadOnly / StoryChat / Battle 互相流转）</summary>
    public void SetConversationMode(
        string conversationId,
        ConversationMode targetMode,
        StoryDialogueSO storyDialogue = null,
        SessionCaseSO battleCase = null,
        string readOnlyHint = null,
        string optionalMessage = null)
    {
        ConversationRecord rec = FindConversation(conversationId);
        if (rec == null) return;

        bool isOpen = activeConversation == rec;
        string enterFlag = null;

        switch (targetMode)
        {
            case ConversationMode.ReadOnly:
                rec.EnterReadOnlyMode(readOnlyHint, optionalMessage, markUnread: !isOpen, clearHistory: false);
                break;

            case ConversationMode.StoryChat:
                enterFlag = rec.EnterStoryMode(storyDialogue, markUnread: !isOpen, clearHistory: false, openingOverride: optionalMessage);
                break;

            case ConversationMode.Battle:
                rec.EnterBattleMode(battleCase, incomingOpeningOverride: optionalMessage, markOpeningAsUnread: !isOpen, clearHistory: false);
                break;
        }

        if (isOpen)
        {
            selectedHandIndex = -1;
            selectedStoryReplyIndex = -1;
            hoveredHandIndex = -1;
            hoveredPreviewDistance = null;
            if (hudView != null)
            {
                hudView.ResetBarSmoothing();
                hudView.LoadChatHistory(rec.ChatHistory);
            }
            SyncAll();
        }
        else if (hudView != null)
        {
            hudView.RefreshConversationList(
                conversations,
                activeConversation != null ? activeConversation.ConversationId : null,
                newlyPoppedConversationId: !string.IsNullOrWhiteSpace(optionalMessage) ? rec.ConversationId : null);
        }

        if (!string.IsNullOrWhiteSpace(enterFlag))
            StoryFlagTriggered?.Invoke(rec.ConversationId, enterFlag);
    }

    public void InitializeConversations()
    {
        ClearAllConversations();
        nextIncomingQueueIndex = 0;

        if (startupConversations != null && startupConversations.Count > 0)
        {
            for (int i = 0; i < startupConversations.Count; i++)
                AddInitialBattleConversation(startupConversations[i]);
        }
        else if (activeCase != null)
        {
            AddInitialBattleConversation(activeCase);
        }

        if (hudView != null)
            hudView.RefreshConversationList(conversations, null);

        if (selectFirstConversationOnStart && conversations.Count > 0)
            SelectConversation(conversations[0].ConversationId);
    }

    public ConversationRecord ReceiveIncomingConversation(
        SessionCaseSO caseAsset,
        string customIncomingMessage = null,
        bool autoSelect = false)
    {
        if (caseAsset == null) return null;

        string id = !string.IsNullOrWhiteSpace(caseAsset.caseId) ? caseAsset.caseId : caseAsset.name;
        ConversationRecord existing = FindConversation(id);
        if (existing != null)
        {
            string msg = !string.IsNullOrWhiteSpace(customIncomingMessage)
                ? customIncomingMessage
                : (!string.IsNullOrWhiteSpace(caseAsset.openingPartnerMessage)
                    ? caseAsset.openingPartnerMessage
                    : "刚刚发来一条新消息。");
            PushIncomingMessage(id, existing.DisplayName, msg);
            if (autoSelect) SelectConversation(id);
            return existing;
        }

        ConversationRecord created = new ConversationRecord(caseAsset, id);
        created.EnterBattleMode(caseAsset, customIncomingMessage, markOpeningAsUnread: !autoSelect, clearHistory: true);
        conversations.Insert(0, created);

        if (autoSelect)
        {
            SelectConversation(created.ConversationId);
        }
        else if (hudView != null)
        {
            hudView.RefreshConversationList(
                conversations,
                activeConversation != null ? activeConversation.ConversationId : null,
                newlyPoppedConversationId: created.ConversationId);
        }

        return created;
    }

    public void PushIncomingMessage(string conversationId, string senderName, string messageText)
    {
        if (string.IsNullOrEmpty(messageText)) return;

        ConversationRecord rec = FindConversation(conversationId);
        if (rec == null) return;

        bool isOpen = activeConversation == rec;
        string displaySender = string.IsNullOrWhiteSpace(senderName) ? rec.DisplayName : senderName;
        rec.AppendChat(ChatSenderRole.Partner, displaySender, messageText, isOpen);

        int idx = conversations.IndexOf(rec);
        if (idx > 0)
        {
            conversations.RemoveAt(idx);
            conversations.Insert(0, rec);
        }

        if (hudView != null)
        {
            if (isOpen)
                hudView.PushChatMessage(ChatSenderRole.Partner, displaySender, messageText);

            hudView.RefreshConversationList(
                conversations,
                activeConversation != null ? activeConversation.ConversationId : null,
                newlyPoppedConversationId: isOpen ? null : rec.ConversationId);
        }
    }

    [ContextMenu("调试：在左侧弹出新会话/新消息（快捷键 N）")]
    public void TriggerNextIncoming()
    {
        while (queuedIncomingConversations != null && nextIncomingQueueIndex < queuedIncomingConversations.Count)
        {
            SessionCaseSO nextCase = queuedIncomingConversations[nextIncomingQueueIndex++];
            if (nextCase == null) continue;
            string nextId = !string.IsNullOrWhiteSpace(nextCase.caseId) ? nextCase.caseId : nextCase.name;
            if (FindConversation(nextId) == null)
            {
                ReceiveIncomingConversation(nextCase, autoSelect: false);
                return;
            }
        }

        ConversationRecord target = null;
        for (int i = 0; i < conversations.Count; i++)
        {
            if (conversations[i] != activeConversation)
            {
                target = conversations[i];
                break;
            }
        }
        if (target == null && conversations.Count > 0)
            target = conversations[0];

        if (target != null)
        {
            string line = DemoIncomingLines[demoFollowUpIndex % DemoIncomingLines.Length];
            demoFollowUpIndex++;
            PushIncomingMessage(target.ConversationId, target.DisplayName, line);
        }
    }

    public void SelectConversation(string conversationId)
    {
        ConversationRecord rec = FindConversation(conversationId);
        if (rec == null) return;

        activeConversation = rec;
        activeConversation.MarkRead();

        selectedHandIndex = -1;
        selectedStoryReplyIndex = -1;
        hoveredHandIndex = -1;
        hoveredPreviewDistance = null;

        if (hudView != null)
        {
            hudView.HidePilePopup();
            hudView.ResetBarSmoothing();
            hudView.LoadChatHistory(activeConversation.ChatHistory);
        }

        SyncAll();

        if (!activeConversation.HasOpenedOnce)
        {
            activeConversation.HasOpenedOnce = true;
            ConversationOpened?.Invoke(activeConversation.ConversationId);
        }
    }

    public void DeselectConversation()
    {
        activeConversation = null;
        selectedHandIndex = -1;
        selectedStoryReplyIndex = -1;
        hoveredHandIndex = -1;
        hoveredPreviewDistance = null;

        if (hudView != null)
        {
            hudView.SetRightChatVisible(false);
            hudView.RefreshConversationList(conversations, null);
        }
    }

    [ContextMenu("调试：重开当前对战会话（不清空其他会话）")]
    public void RestartSession()
    {
        if (activeConversation == null || activeConversation.Mode != ConversationMode.Battle)
            return;

        selectedHandIndex = -1;
        hoveredHandIndex = -1;
        hoveredPreviewDistance = null;

        activeConversation.EnterBattleMode(activeConversation.CaseConfig, markOpeningAsUnread: false, clearHistory: true);

        if (hudView != null)
        {
            hudView.HidePilePopup();
            hudView.ShowEndOverlay(false, "", "", true);
            hudView.ResetBarSmoothing();
            hudView.LoadChatHistory(activeConversation.ChatHistory);
        }

        SyncAll();
    }

    [ContextMenu("调试：立即赢得当前对战（快捷键 F9）")]
    public void DebugForceWinCurrentBattle()
    {
        if (activeConversation == null || activeConversation.Mode != ConversationMode.Battle || StateMachine == null)
            return;

        StateMachine.TransitionTo(new SessionEndedState(SessionOutcome.Completed, SessionFailReason.None));
        AppendActiveChat(ChatSenderRole.System, "", "[调试] 已触发当前会话达成理解。");
        SyncAll();
    }

    private void AddInitialBattleConversation(SessionCaseSO caseAsset)
    {
        if (caseAsset == null) return;
        string id = !string.IsNullOrWhiteSpace(caseAsset.caseId) ? caseAsset.caseId : caseAsset.name;
        if (FindConversation(id) != null) return;

        ConversationRecord rec = new ConversationRecord(caseAsset, id);
        rec.EnterBattleMode(caseAsset, markOpeningAsUnread: !selectFirstConversationOnStart, clearHistory: true);
        conversations.Add(rec);
    }

    private ConversationRecord FindConversation(string conversationId)
    {
        if (string.IsNullOrEmpty(conversationId)) return null;
        for (int i = 0; i < conversations.Count; i++)
        {
            if (conversations[i] != null && conversations[i].ConversationId == conversationId)
                return conversations[i];
        }
        return null;
    }

    private void HandleConversationSelected(string conversationId) => SelectConversation(conversationId);

    private void HandleBattleNumberShortcut(int handIndex)
    {
        if (selectedHandIndex == handIndex) HandleSendClicked();
        else HandleMessageClicked(handIndex);
    }

    private void HandleStoryShortcut(int optionIndex)
    {
        if (selectedStoryReplyIndex == optionIndex) HandleSendClicked();
        else HandleStoryReplyClicked(optionIndex);
    }

    private void HandleStoryReplyClicked(int optionIndex)
    {
        if (activeConversation == null || activeConversation.Mode != ConversationMode.StoryChat) return;
        StoryDialogueNode node = activeConversation.CurrentStoryNode;
        if (node == null || node.replyOptions == null || optionIndex < 0 || optionIndex >= node.replyOptions.Count)
            return;

        SelectStoryReply(selectedStoryReplyIndex == optionIndex ? -1 : optionIndex);
    }

    private void SelectStoryReply(int optionIndex)
    {
        selectedStoryReplyIndex = optionIndex;
        if (hudView != null)
            hudView.SetSelectedStoryReplyIndex(selectedStoryReplyIndex);
    }

    private void HandleMessageHoverChanged(int handIndex, bool hovering)
    {
        if (hovering) hoveredHandIndex = handIndex;
        else if (hoveredHandIndex == handIndex) hoveredHandIndex = -1;

        RefreshPreviewFromInteraction();
    }

    private void HandleMessageClicked(int handIndex)
    {
        if (activeConversation == null || activeConversation.Mode != ConversationMode.Battle) return;
        if (StateMachine == null || StateMachine.CurrentPhase != SessionPhase.AgentTurn) return;

        if (selectedHandIndex == handIndex)
        {
            SelectHandCard(-1);
            return;
        }

        MessagePreview preview = StateMachine.PreviewMessage(handIndex);
        if (preview == null || !preview.CanSend)
            return;

        SelectHandCard(handIndex);
    }

    private void SelectHandCard(int handIndex)
    {
        selectedHandIndex = handIndex;
        bool isAgentTurn = StateMachine != null && StateMachine.CurrentPhase == SessionPhase.AgentTurn;
        if (hudView != null)
            hudView.SetSelectedHandIndex(selectedHandIndex, isAgentTurn);
        RefreshPreviewFromInteraction();
    }

    private void HandleSendClicked()
    {
        if (activeConversation == null) return;

        if (activeConversation.Mode == ConversationMode.StoryChat)
        {
            SendSelectedStoryReply();
            return;
        }

        if (activeConversation.Mode != ConversationMode.Battle) return;
        if (StateMachine == null || StateMachine.CurrentPhase != SessionPhase.AgentTurn) return;
        if (selectedHandIndex < 0) return;

        SendMessageResult res = StateMachine.SendMessage(selectedHandIndex);
        if (res == null || !res.Success)
        {
            if (res != null && !string.IsNullOrEmpty(res.FailureReason))
                Debug.Log($"[Session] 无法发送：{res.FailureReason}");
            return;
        }

        selectedHandIndex = -1;
        hoveredHandIndex = -1;
        hoveredPreviewDistance = null;

        if (res.SentMessage != null)
        {
            string partnerName = activeConversation.DisplayName;
            AppendActiveChat(ChatSenderRole.Agent, "AGENT", res.SentMessage.GetAgentLine());

            string partnerReply = ResolvePartnerReply(res.SentMessage.Data, res.FitState);
            if (!string.IsNullOrEmpty(partnerReply))
                AppendActiveChat(ChatSenderRole.Partner, partnerName, partnerReply);

            AppendActiveChat(ChatSenderRole.System, "", res.Summary);
        }

        SyncAll();
    }

    private void SendSelectedStoryReply()
    {
        StoryDialogueNode node = activeConversation.CurrentStoryNode;
        if (node == null || node.replyOptions == null) return;
        if (selectedStoryReplyIndex < 0 || selectedStoryReplyIndex >= node.replyOptions.Count) return;

        StoryReplyOption chosen = node.replyOptions[selectedStoryReplyIndex];
        selectedStoryReplyIndex = -1;

        if (chosen == null) return;

        AppendActiveChat(ChatSenderRole.Agent, "AGENT", chosen.replyText);

        string convId = activeConversation.ConversationId;
        string emitFlag = chosen.emitFlag;

        if (chosen.enterBattleCase != null)
        {
            activeConversation.EnterBattleMode(chosen.enterBattleCase, markOpeningAsUnread: false, clearHistory: false);
            if (hudView != null)
            {
                hudView.ResetBarSmoothing();
                hudView.LoadChatHistory(activeConversation.ChatHistory);
            }
            SyncAll();
        }
        else if (!string.IsNullOrWhiteSpace(chosen.nextNodeId))
        {
            string enterFlag = activeConversation.AdvanceStoryNode(chosen.nextNodeId, isCurrentlyOpen: true);
            if (hudView != null)
                hudView.LoadChatHistory(activeConversation.ChatHistory);
            SyncAll();

            if (!string.IsNullOrWhiteSpace(enterFlag))
                StoryFlagTriggered?.Invoke(convId, enterFlag);
        }
        else
        {
            activeConversation.EnterReadOnlyMode(chosen.postReplyReadOnlyHint, clearHistory: false);
            SyncAll();
        }

        if (!string.IsNullOrWhiteSpace(emitFlag))
            StoryFlagTriggered?.Invoke(convId, emitFlag);
    }

    private void HandleEndTurnClicked()
    {
        if (activeConversation == null || activeConversation.Mode != ConversationMode.Battle) return;
        if (StateMachine == null || StateMachine.CurrentPhase != SessionPhase.AgentTurn) return;

        selectedHandIndex = -1;
        hoveredHandIndex = -1;
        hoveredPreviewDistance = null;
        PartnerTurnResult partnerRes = StateMachine.EndAgentTurn();

        string partnerName = activeConversation.DisplayName;
        if (partnerRes != null)
        {
            string reply = partnerRes.Intent != null
                ? (partnerRes.Hit ? partnerRes.Intent.hitReplyLine : partnerRes.Intent.missReplyLine)
                : null;

            if (!string.IsNullOrEmpty(reply))
                AppendActiveChat(ChatSenderRole.Partner, partnerName, reply);

            AppendActiveChat(ChatSenderRole.System, "", partnerRes.Summary);
        }

        if (StateMachine.Context.Outcome == SessionOutcome.Ongoing)
        {
            AppendActiveChat(
                ChatSenderRole.System,
                "",
                $"—— 第 {StateMachine.Context.CurrentContextTurn} 轮上下文开始 ——");
        }

        SyncAll();
    }

    private void HandleEndOverlayContinue()
    {
        if (hudView != null)
            hudView.ShowEndOverlay(false, "", "", true);

        if (activeConversation == null || activeConversation.Mode != ConversationMode.Battle || StateMachine == null)
            return;

        SessionOutcome outcome = StateMachine.Context.Outcome;
        if (outcome == SessionOutcome.Completed && !activeConversation.BattleCompletionAcknowledged)
        {
            activeConversation.BattleCompletionAcknowledged = true;
            BattleFinished?.Invoke(activeConversation.ConversationId, SessionOutcome.Completed);
        }
        else if (outcome == SessionOutcome.Failed)
        {
            BattleFinished?.Invoke(activeConversation.ConversationId, SessionOutcome.Failed);
        }
    }

    private void AppendActiveChat(ChatSenderRole role, string senderName, string content)
    {
        if (activeConversation == null || string.IsNullOrEmpty(content)) return;
        activeConversation.AppendChat(role, senderName, content, isCurrentlyOpen: true);
        if (hudView != null)
            hudView.PushChatMessage(role, senderName, content);
    }

    private void SyncAll()
    {
        if (hudView == null) return;

        string activeId = activeConversation != null ? activeConversation.ConversationId : null;
        hudView.RefreshConversationList(conversations, activeId);

        if (activeConversation == null)
        {
            hudView.SetRightChatVisible(false);
            return;
        }

        ConversationMode mode = activeConversation.Mode;
        hudView.ApplyConversationModeLayout(mode, activeConversation.ReadOnlyHint);

        if (mode == ConversationMode.ReadOnly)
        {
            hudView.RefreshHeaderForMode(
                activeConversation.DisplayName,
                ConversationMode.ReadOnly,
                SessionPhase.NotStarted,
                0,
                0,
                activeConversation.Avatar);
            hudView.ShowEndOverlay(false, "", "", true);
            return;
        }

        if (mode == ConversationMode.StoryChat)
        {
            hudView.RefreshHeaderForMode(
                activeConversation.DisplayName,
                ConversationMode.StoryChat,
                SessionPhase.NotStarted,
                0,
                0,
                activeConversation.Avatar);
            StoryDialogueNode node = activeConversation.CurrentStoryNode;
            IReadOnlyList<StoryReplyOption> options = node != null ? node.replyOptions : null;
            if (options == null || selectedStoryReplyIndex >= options.Count)
                selectedStoryReplyIndex = -1;
            hudView.RefreshStoryReplies(options, selectedStoryReplyIndex);
            hudView.ShowEndOverlay(false, "", "", true);
            return;
        }

        // Battle Mode
        if (StateMachine == null || StateMachine.Context.CaseConfig == null) return;

        SessionContext ctx = StateMachine.Context;
        bool isAgentTurn = StateMachine.CurrentPhase == SessionPhase.AgentTurn;

        hudView.RefreshHeaderForMode(
            activeConversation.DisplayName,
            ConversationMode.Battle,
            StateMachine.CurrentPhase,
            ctx.CurrentContextTurn,
            ctx.MaxContextTurns,
            activeConversation.Avatar);
        hudView.RefreshBarrierAndIntent(ctx.CurrentBarrier, ctx.MaxBarrier, ctx.CurrentIntent, ctx.MaxDistance);
        hudView.RefreshDistanceTrack(ctx.CurrentDistance, ctx.MaxDistance, ctx.ZeroDistanceUnlocked, ctx.CurrentIntent, hoveredPreviewDistance);
        hudView.RefreshActionBar(ctx.CurrentStability, ctx.MaxStability, ctx.CurrentTokens, ctx.MaxTokens, ctx.DrawPile.Count, ctx.DiscardPile.Count, ctx.ExhaustPile.Count, isAgentTurn);
        hudView.RefreshHand(ctx.Hand, ctx.CurrentDistance, ctx.MaxDistance, ctx.CurrentBarrier, ctx.CurrentTokens);

        if (!isAgentTurn || selectedHandIndex < 0 || selectedHandIndex >= ctx.Hand.Count)
        {
            selectedHandIndex = -1;
        }
        else
        {
            MessagePreview selPreview = StateMachine.PreviewMessage(selectedHandIndex);
            if (selPreview == null || !selPreview.CanSend)
                selectedHandIndex = -1;
        }

        hudView.SetSelectedHandIndex(selectedHandIndex, isAgentTurn);
        RefreshPreviewFromInteraction();

        if (ctx.Outcome == SessionOutcome.Completed)
        {
            // 胜利不弹遮挡弹窗：直接无缝触发达成理解回调，由章节导演平滑归档并推进下一阶段
            hudView.ShowEndOverlay(false, "", "", true);
            if (!activeConversation.BattleCompletionAcknowledged)
            {
                activeConversation.BattleCompletionAcknowledged = true;
                BattleFinished?.Invoke(activeConversation.ConversationId, SessionOutcome.Completed);
            }
        }
        else if (ctx.Outcome == SessionOutcome.Failed)
        {
            string reasonText = ctx.FailReason == SessionFailReason.ContextOverflow
                ? $"上下文窗口已达上限（{ctx.MaxContextTurns} 轮），会话被截断。"
                : "连接稳定度归零，对话中断。";
            hudView.ShowEndOverlay(true, "会话中断 · 任务未完成", reasonText, isVictory: false);
        }
        else
        {
            hudView.ShowEndOverlay(false, "", "", true);
        }
    }

    private void HandlePileViewRequested(MessagePileKind pileKind)
    {
        if (hudView == null || activeConversation == null || activeConversation.Mode != ConversationMode.Battle) return;
        if (StateMachine == null || StateMachine.Context.CaseConfig == null) return;
        SessionContext ctx = StateMachine.Context;

        switch (pileKind)
        {
            case MessagePileKind.Draw:
                hudView.ShowPilePopup(
                    $"待抽候选池（{ctx.DrawPile.Count} 条）",
                    "已按分类排序展示（不剧透下一轮抽牌顺序）· 按 Esc 或点击空白关闭",
                    ctx.DrawPile,
                    hideTrueOrder: true);
                break;
            case MessagePileKind.Discard:
                hudView.ShowPilePopup(
                    $"上下文弃置池（{ctx.DiscardPile.Count} 条）",
                    "待抽池耗尽时将自动洗回 · 按 Esc 或点击空白关闭",
                    ctx.DiscardPile,
                    hideTrueOrder: false);
                break;
            case MessagePileKind.Exhaust:
                hudView.ShowPilePopup(
                    $"已消耗移出本局（{ctx.ExhaustPile.Count} 条）",
                    "这些消息在本场会话中不会再回到候选池 · 按 Esc 或点击空白关闭",
                    ctx.ExhaustPile,
                    hideTrueOrder: false);
                break;
        }
    }

    private void RefreshPreviewFromInteraction()
    {
        int activeIndex = hoveredHandIndex >= 0 ? hoveredHandIndex : selectedHandIndex;
        int previewTokenCost = 0;

        if (activeConversation == null || activeConversation.Mode != ConversationMode.Battle
            || activeIndex < 0 || StateMachine == null || StateMachine.CurrentPhase != SessionPhase.AgentTurn)
        {
            hoveredPreviewDistance = null;
        }
        else
        {
            MessagePreview preview = StateMachine.PreviewMessage(activeIndex);
            hoveredPreviewDistance = preview != null && preview.CanSend
                ? (int?)preview.PredictedDistance
                : null;

            var hand = StateMachine.Context.Hand;
            if (hand != null && activeIndex >= 0 && activeIndex < hand.Count && hand[activeIndex]?.Data != null)
            {
                if (preview == null || preview.FitState != DistanceFitState.Locked)
                    previewTokenCost = hand[activeIndex].Data.tokenCost;
            }
        }

        if (hudView != null) hudView.PreviewTokenCost(previewTokenCost);
        RefreshTrackOnly();
    }

    private void RefreshTrackOnly()
    {
        if (hudView == null || activeConversation == null || activeConversation.Mode != ConversationMode.Battle) return;
        if (StateMachine == null || StateMachine.Context.CaseConfig == null) return;
        SessionContext ctx = StateMachine.Context;
        hudView.RefreshDistanceTrack(ctx.CurrentDistance, ctx.MaxDistance, ctx.ZeroDistanceUnlocked, ctx.CurrentIntent, hoveredPreviewDistance);
    }

    private static bool IsTypingInInputField()
    {
        if (EventSystem.current == null || EventSystem.current.currentSelectedGameObject == null)
            return false;
        return EventSystem.current.currentSelectedGameObject.GetComponent<InputField>() != null;
    }

    private static string ResolvePartnerReply(MessageSO data, DistanceFitState fit)
    {
        if (data == null) return null;
        switch (fit)
        {
            case DistanceFitState.SweetSpot: return data.partnerSweetReply;
            case DistanceFitState.Backlash: return data.partnerBacklashReply;
            default: return data.partnerNormalReply;
        }
    }
}
