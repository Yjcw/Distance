using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 轻量交互协调层：
/// 将用户输入、HUD 事件转交给 ConversationManager 与当前模式的状态机/剧情节点，
/// 协调“对方正在输入…”按文本长度自然延迟的真实对话节奏，
/// 并通过 GameEventBus 向章节导演与视听反馈模块广播核心事件。
/// </summary>
public class SessionController : MonoBehaviour
{
    [Header("界面引用")]
    [SerializeField] private SessionHUDView hudView;

    [Header("对方正在输入…节奏参数（按字数动态缩放）")]
    [SerializeField] private float typingPreDelaySeconds = 0.70f;
    [SerializeField] private float typingPreDelayPerAgentChar = 0.022f;
    [SerializeField] private float typingPreDelayMaxSeconds = 1.55f;
    [SerializeField] private float typingBaseSeconds = 0.65f;
    [SerializeField] private float typingSecondsPerChar = 0.052f;
    [SerializeField] private float typingMinSeconds = 0.90f;
    [SerializeField] private float typingMaxSeconds = 2.85f;
    [SerializeField] private float multiLinePauseSeconds = 0.62f;
    [SerializeField] private float hesitateDeletePauseSeconds = 1.20f;

    private readonly ConversationManager manager = new ConversationManager();
    private int selectedHandIndex = -1;
    private int selectedStoryReplyIndex = -1;
    private int hoveredHandIndex = -1;
    private int? hoveredPreviewDistance;
    private int demoFollowUpIndex;

    private Coroutine activeTypingCoroutine;
    private Action flushPendingTypingAction;
    private DateTime lastSyncedClockDate = default;
    private bool IsPartnerTyping => activeTypingCoroutine != null;

    private static readonly string[] DemoIncomingLines =
    {
        "在吗？刚刚那件事我想了好久，还是想听听你的看法……",
        "抱歉打扰一下，有句话在输入框里删了又写，不知道该不该发。",
        "其实刚才我语气有点重，你现在方便聊两句吗？"
    };

    public ConversationRecord ActiveConversation => manager.ActiveConversation;
    public SessionStateMachine StateMachine => ActiveConversation != null ? ActiveConversation.StateMachine : null;
    public IReadOnlyList<ConversationRecord> Conversations => manager.Conversations;

    private void Awake()
    {
        if (hudView == null)
            hudView = FindFirstObjectByType<SessionHUDView>();
    }

    private void OnEnable()
    {
        if (hudView == null) return;
        hudView.ConversationSelected += SelectConversation;
        hudView.MessageClicked += HandleMessageClicked;
        hudView.MessageHoverChanged += HandleMessageHoverChanged;
        hudView.StoryReplyClicked += HandleStoryReplyClicked;
        hudView.SendClicked += HandleSendClicked;
        hudView.EndTurnClicked += HandleEndTurnClicked;
        hudView.RestartClicked += RestartSession;
        hudView.EndOverlayContinueClicked += HandleEndOverlayContinue;
        hudView.PileViewRequested += HandlePileViewRequested;
        hudView.ContextClueButtonClicked += HandleContextClueButtonClicked;
        hudView.ContextClueApplyAndRestartRequested += RestartSession;
        GameEventBus.Subscribe<ContextClueDrawerRequestedEvent>(HandleContextClueDrawerRequested);
        lastSyncedClockDate = GameClockService.CurrentDateTime.Date;
        GameClockService.ClockChanged += HandleStoryClockChanged;
    }

    private void OnDisable()
    {
        GameEventBus.Unsubscribe<ContextClueDrawerRequestedEvent>(HandleContextClueDrawerRequested);
        GameClockService.ClockChanged -= HandleStoryClockChanged;
        FlushAndCancelTyping(commitPending: false);
        if (hudView == null) return;
        hudView.ConversationSelected -= SelectConversation;
        hudView.MessageClicked -= HandleMessageClicked;
        hudView.MessageHoverChanged -= HandleMessageHoverChanged;
        hudView.StoryReplyClicked -= HandleStoryReplyClicked;
        hudView.SendClicked -= HandleSendClicked;
        hudView.EndTurnClicked -= HandleEndTurnClicked;
        hudView.RestartClicked -= RestartSession;
        hudView.EndOverlayContinueClicked -= HandleEndOverlayContinue;
        hudView.PileViewRequested -= HandlePileViewRequested;
        hudView.ContextClueButtonClicked -= HandleContextClueButtonClicked;
        hudView.ContextClueApplyAndRestartRequested -= RestartSession;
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
            HandleEscapeKey();
            return;
        }

        if (kb.cKey.wasPressedThisFrame)
        {
            ToggleContextCluePopup();
            return;
        }

        if (kb.nKey.wasPressedThisFrame)
        {
            TriggerDemoIncomingMessage();
            return;
        }

        if (ActiveConversation == null) return;

        if (kb.f9Key.wasPressedThisFrame && ActiveConversation.Mode == ConversationMode.Battle)
        {
            DebugForceWinCurrentBattle();
            return;
        }

        if (kb.rKey.wasPressedThisFrame && ActiveConversation.Mode == ConversationMode.Battle)
        {
            RestartSession();
            return;
        }

        if (hudView != null && (hudView.IsPilePopupVisible || hudView.IsExternalLinkPopupVisible || hudView.IsContextCluePopupVisible)) return;
        if (IsPartnerTyping) return;

        if (ActiveConversation.Mode == ConversationMode.StoryChat)
        {
            HandleStoryHotkeys(kb);
            return;
        }

        if (ActiveConversation.Mode == ConversationMode.Battle && StateMachine != null && StateMachine.CurrentPhase == SessionPhase.AgentTurn)
        {
            HandleBattleHotkeys(kb);
        }
    }

    #region 供 ChapterFlowController / 外部系统调用的调度 API

    public void ClearAllConversations()
    {
        FlushAndCancelTyping(commitPending: false);
        manager.ClearAll();
        ResetInteractionSelection();
        if (hudView != null)
        {
            hudView.HidePilePopup();
            hudView.ClearChat();
            hudView.SetRightChatVisible(false);
            hudView.RefreshConversationList(manager.Conversations, null);
        }
    }

    public ConversationRecord RegisterStageConversation(StageConversationEntry entry, bool insertAtTop, bool animatePopIn)
    {
        ConversationRecord rec = manager.RegisterStageEntry(entry, insertAtTop, out string enterFlag, out bool isNew);
        if (rec == null) return null;

        if (hudView != null)
        {
            hudView.RefreshConversationList(
                manager.Conversations,
                manager.ActiveConversationId,
                newlyPoppedConversationId: animatePopIn ? rec.ConversationId : null);
        }

        if (isNew && animatePopIn)
            GameEventBus.Publish(new IncomingMessageEvent(rec.ConversationId, isNewConversation: true, isCurrentlyOpen: false));

        if (!string.IsNullOrWhiteSpace(enterFlag))
            GameEventBus.Publish(new StoryFlagEvent(rec.ConversationId, enterFlag));

        return rec;
    }

    public void PushIncomingMessage(string conversationId, string senderName, string messageText)
    {
        ConversationRecord target = manager.Find(conversationId);
        bool isOpen = target != null && ActiveConversation == target;

        if (isOpen && !IsPartnerTyping && !string.IsNullOrWhiteSpace(messageText))
        {
            string resolvedSender = string.IsNullOrWhiteSpace(senderName) ? target.DisplayName : senderName;
            StartTypingSequence(
                target,
                resolvedSender,
                new[] { messageText },
                onComplete: () =>
                {
                    if (hudView != null)
                        hudView.RefreshConversationList(manager.Conversations, manager.ActiveConversationId);
                    GameEventBus.Publish(new IncomingMessageEvent(target.ConversationId, isNewConversation: false, isCurrentlyOpen: ActiveConversation == target));
                });
            return;
        }

        ConversationRecord rec = manager.PushIncomingMessage(conversationId, senderName, messageText, out bool nowOpen);
        if (rec == null) return;

        if (hudView != null)
        {
            if (nowOpen)
                hudView.PushChatMessage(ChatSenderRole.Partner, string.IsNullOrWhiteSpace(senderName) ? rec.DisplayName : senderName, messageText);

            hudView.RefreshConversationList(
                manager.Conversations,
                manager.ActiveConversationId,
                newlyPoppedConversationId: nowOpen ? null : rec.ConversationId);
        }

        GameEventBus.Publish(new IncomingMessageEvent(rec.ConversationId, isNewConversation: false, isCurrentlyOpen: nowOpen));
    }

    public void SetConversationMode(
        string conversationId,
        ConversationMode targetMode,
        StoryDialogueSO storyDialogue = null,
        SessionCaseSO battleCase = null,
        string readOnlyHint = null,
        string optionalMessage = null)
    {
        if (ActiveConversation != null && ActiveConversation.ConversationId == conversationId)
            FlushAndCancelTyping();

        ConversationRecord rec = manager.SetMode(
            conversationId, targetMode, storyDialogue, battleCase, readOnlyHint, optionalMessage, out string enterFlag);
        if (rec == null) return;

        if (ActiveConversation == rec)
        {
            ResetInteractionSelection();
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
                manager.Conversations,
                manager.ActiveConversationId,
                newlyPoppedConversationId: !string.IsNullOrWhiteSpace(optionalMessage) ? rec.ConversationId : null);
        }

        if (!string.IsNullOrWhiteSpace(enterFlag))
            GameEventBus.Publish(new StoryFlagEvent(rec.ConversationId, enterFlag));
    }

    #endregion

    #region 会话切换与交互逻辑

    public void SelectConversation(string conversationId)
    {
        FlushAndCancelTyping();
        ConversationRecord rec = manager.Select(conversationId, out bool firstTimeOpened);
        if (rec == null) return;

        ResetInteractionSelection();
        if (hudView != null)
        {
            hudView.HidePilePopup();
            hudView.ResetBarSmoothing();
            hudView.LoadChatHistory(rec.ChatHistory);
        }

        SyncAll();
        GameEventBus.Publish(new ConversationOpenedEvent(rec.ConversationId, rec.Mode, firstTimeOpened));
    }

    public void DeselectConversation()
    {
        FlushAndCancelTyping();
        manager.Deselect();
        ResetInteractionSelection();
        if (hudView != null)
        {
            hudView.SetRightChatVisible(false);
            hudView.RefreshConversationList(manager.Conversations, null);
        }
    }

    [ContextMenu("调试：重开当前对战会话")]
    public void RestartSession()
    {
        if (ActiveConversation == null || ActiveConversation.Mode != ConversationMode.Battle) return;

        FlushAndCancelTyping(commitPending: false);
        ResetInteractionSelection();
        ActiveConversation.EnterBattleMode(ActiveConversation.CaseConfig, markOpeningAsUnread: false, clearHistory: true);

        if (hudView != null)
        {
            hudView.HidePilePopup();
            hudView.ShowEndOverlay(false, "", "", true);
            hudView.ResetBarSmoothing();
            hudView.LoadChatHistory(ActiveConversation.ChatHistory);
        }

        SyncAll();
    }

    [ContextMenu("调试：立即赢得当前对战（快捷键 F9）")]
    public void DebugForceWinCurrentBattle()
    {
        if (ActiveConversation == null || ActiveConversation.Mode != ConversationMode.Battle || StateMachine == null) return;
        FlushAndCancelTyping(commitPending: false);
        StateMachine.TransitionTo(new SessionEndedState(SessionOutcome.Completed, SessionFailReason.None));
        AppendActiveChat(ChatSenderRole.System, "", "[调试] 已触发当前会话达成理解。");
        SyncAll();
    }

    [ContextMenu("调试：模拟后台会话发来新消息（快捷键 N）")]
    public void TriggerDemoIncomingMessage()
    {
        ConversationRecord target = manager.PickBackgroundOrFirst();
        if (target == null) return;
        string line = DemoIncomingLines[demoFollowUpIndex++ % DemoIncomingLines.Length];
        PushIncomingMessage(target.ConversationId, target.DisplayName, line);
    }

    private void HandleEscapeKey()
    {
        if (hudView != null && hudView.IsContextCluePopupVisible) { hudView.HideContextCluePopup(); return; }
        if (hudView != null && hudView.IsExternalLinkPopupVisible) { hudView.HideExternalLinkPopup(); return; }
        if (hudView != null && hudView.IsPilePopupVisible) { hudView.HidePilePopup(); return; }
        if (selectedHandIndex >= 0) { SelectHandCard(-1); return; }
        if (selectedStoryReplyIndex >= 0) { SelectStoryReply(-1); return; }
        if (ActiveConversation != null) DeselectConversation();
    }

    private void HandleContextClueButtonClicked()
    {
        ToggleContextCluePopup();
    }

    private void HandleContextClueDrawerRequested(ContextClueDrawerRequestedEvent evt)
    {
        OpenContextCluePopup(evt.FocusClueId);
    }

    private void ToggleContextCluePopup()
    {
        if (hudView == null) return;
        if (hudView.IsContextCluePopupVisible)
            hudView.HideContextCluePopup();
        else
            OpenContextCluePopup(null);
    }

    private void OpenContextCluePopup(string focusClueId)
    {
        if (hudView == null) return;
        SessionCaseSO targetCase = ResolveContextCaseForPreview();
        bool inBattle = ActiveConversation != null && ActiveConversation.Mode == ConversationMode.Battle;
        string appliedSig = inBattle ? ActiveConversation.AppliedClueSignature : string.Empty;
        hudView.ShowContextCluePopup(targetCase, inBattle, appliedSig, focusClueId);
    }

    private SessionCaseSO ResolveContextCaseForPreview()
    {
        if (ActiveConversation == null) return null;
        if (ActiveConversation.CaseConfig != null) return ActiveConversation.CaseConfig;
        StoryDialogueNode node = ActiveConversation.CurrentStoryNode;
        if (node != null && node.replyOptions != null)
        {
            for (int i = 0; i < node.replyOptions.Count; i++)
            {
                if (node.replyOptions[i] != null && node.replyOptions[i].enterBattleCase != null)
                    return node.replyOptions[i].enterBattleCase;
            }
        }
        return null;
    }

    private void HandleStoryHotkeys(Keyboard kb)
    {
        if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
        {
            if (selectedStoryReplyIndex >= 0) HandleSendClicked();
            return;
        }
        if (kb.digit1Key.wasPressedThisFrame) ToggleOrSendStory(0);
        else if (kb.digit2Key.wasPressedThisFrame) ToggleOrSendStory(1);
        else if (kb.digit3Key.wasPressedThisFrame) ToggleOrSendStory(2);
    }

    private void HandleBattleHotkeys(Keyboard kb)
    {
        if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
        {
            if (selectedHandIndex >= 0) HandleSendClicked();
            return;
        }
        if (kb.spaceKey.wasPressedThisFrame) { HandleEndTurnClicked(); return; }
        if (kb.digit1Key.wasPressedThisFrame) ToggleOrSendBattle(0);
        else if (kb.digit2Key.wasPressedThisFrame) ToggleOrSendBattle(1);
        else if (kb.digit3Key.wasPressedThisFrame) ToggleOrSendBattle(2);
        else if (kb.digit4Key.wasPressedThisFrame) ToggleOrSendBattle(3);
        else if (kb.digit5Key.wasPressedThisFrame) ToggleOrSendBattle(4);
        else if (kb.digit6Key.wasPressedThisFrame) ToggleOrSendBattle(5);
    }

    private void ToggleOrSendStory(int idx)
    {
        if (selectedStoryReplyIndex == idx) HandleSendClicked();
        else HandleStoryReplyClicked(idx);
    }

    private void ToggleOrSendBattle(int idx)
    {
        if (selectedHandIndex == idx) HandleSendClicked();
        else HandleMessageClicked(idx);
    }

    private void HandleStoryReplyClicked(int optionIndex)
    {
        if (IsPartnerTyping) return;
        if (ActiveConversation == null || ActiveConversation.Mode != ConversationMode.StoryChat) return;
        StoryDialogueNode node = ActiveConversation.CurrentStoryNode;
        if (node == null || node.replyOptions == null || optionIndex < 0 || optionIndex >= node.replyOptions.Count) return;
        SelectStoryReply(selectedStoryReplyIndex == optionIndex ? -1 : optionIndex);
    }

    private void SelectStoryReply(int optionIndex)
    {
        selectedStoryReplyIndex = optionIndex;
        if (hudView != null) hudView.SetSelectedStoryReplyIndex(selectedStoryReplyIndex);
    }

    private void HandleMessageHoverChanged(int handIndex, bool hovering)
    {
        if (hovering) hoveredHandIndex = handIndex;
        else if (hoveredHandIndex == handIndex) hoveredHandIndex = -1;
        RefreshPreviewFromInteraction();
    }

    private void HandleMessageClicked(int handIndex)
    {
        if (IsPartnerTyping) return;
        if (ActiveConversation == null || ActiveConversation.Mode != ConversationMode.Battle) return;
        if (StateMachine == null || StateMachine.CurrentPhase != SessionPhase.AgentTurn) return;

        if (selectedHandIndex == handIndex) { SelectHandCard(-1); return; }
        MessagePreview preview = StateMachine.PreviewMessage(handIndex);
        if (preview != null && preview.CanSend) SelectHandCard(handIndex);
    }

    private void SelectHandCard(int handIndex)
    {
        selectedHandIndex = handIndex;
        bool canSend = StateMachine != null && StateMachine.CurrentPhase == SessionPhase.AgentTurn;
        if (hudView != null) hudView.SetSelectedHandIndex(selectedHandIndex, canSend);
        RefreshPreviewFromInteraction();
    }

    private void HandleSendClicked()
    {
        if (IsPartnerTyping || ActiveConversation == null) return;
        if (ActiveConversation.Mode == ConversationMode.StoryChat) { SendSelectedStoryReply(); return; }
        if (ActiveConversation.Mode != ConversationMode.Battle || StateMachine == null || StateMachine.CurrentPhase != SessionPhase.AgentTurn || selectedHandIndex < 0) return;

        ConversationRecord targetConv = ActiveConversation;
        bool wasBarrierPositive = StateMachine.Context.CurrentBarrier > 0;
        SendMessageResult res = StateMachine.SendMessage(selectedHandIndex);
        if (res == null || !res.Success) return;

        bool zeroJustUnlocked = wasBarrierPositive && StateMachine.Context.ZeroDistanceUnlocked;
        ResetInteractionSelection();

        string agentLine = res.SentMessage != null ? res.SentMessage.GetAgentLine() : null;
        if (!string.IsNullOrEmpty(agentLine))
            AppendChatToRecord(targetConv, ChatSenderRole.Agent, "AGENT", agentLine, ChatDeliveryState.Sending);

        string partnerReply = res.SentMessage != null ? ResolvePartnerReply(res.SentMessage.Data, res.FitState) : null;
        string summary = res.Summary;

        Action finishBattleSend = () =>
        {
            if (!string.IsNullOrEmpty(summary))
                AppendChatToRecord(targetConv, ChatSenderRole.System, string.Empty, summary);
            GameEventBus.Publish(new BattleMessageSentEvent(targetConv.ConversationId, res, zeroJustUnlocked));
            SyncAll();
        };

        if (!string.IsNullOrEmpty(partnerReply))
        {
            if (hudView != null) hudView.SetSelectedHandIndex(-1, false);
            StartTypingSequence(targetConv, targetConv.DisplayName, new[] { partnerReply }, finishBattleSend, ComputeReadDelay(agentLine), transitionAgentDelivery: true);
        }
        else
        {
            SetAgentDelivery(targetConv, ChatDeliveryState.Read);
            finishBattleSend();
        }
    }

    private void SendSelectedStoryReply()
    {
        ConversationRecord targetConv = ActiveConversation;
        StoryDialogueNode node = targetConv.CurrentStoryNode;
        if (node == null || node.replyOptions == null || selectedStoryReplyIndex < 0 || selectedStoryReplyIndex >= node.replyOptions.Count) return;

        StoryReplyOption chosen = node.replyOptions[selectedStoryReplyIndex];
        selectedStoryReplyIndex = -1;
        if (chosen == null) return;

        AppendChatToRecord(targetConv, ChatSenderRole.Agent, "AGENT", chosen.replyText, ChatDeliveryState.Sending);
        string convId = targetConv.ConversationId;

        if (chosen.enterBattleCase != null)
        {
            SetAgentDelivery(targetConv, ChatDeliveryState.Read);
            targetConv.EnterBattleMode(chosen.enterBattleCase, markOpeningAsUnread: false, clearHistory: false);
            if (hudView != null) { hudView.ResetBarSmoothing(); hudView.LoadChatHistory(targetConv.ChatHistory); }
            SyncAll();
            if (!string.IsNullOrWhiteSpace(chosen.emitFlag))
                GameEventBus.Publish(new StoryFlagEvent(convId, chosen.emitFlag));
        }
        else if (!string.IsNullOrWhiteSpace(chosen.nextNodeId))
        {
            string enterFlag = targetConv.AdvanceStoryNodeDeferred(chosen.nextNodeId, out string[] pendingLines);
            if (hudView != null) hudView.RefreshStoryReplies(null, -1);

            Action finishStoryAdvance = () =>
            {
                SyncAll();
                if (!string.IsNullOrWhiteSpace(enterFlag))
                    GameEventBus.Publish(new StoryFlagEvent(convId, enterFlag));
                if (!string.IsNullOrWhiteSpace(chosen.emitFlag))
                    GameEventBus.Publish(new StoryFlagEvent(convId, chosen.emitFlag));
            };

            if (pendingLines != null && pendingLines.Length > 0)
                StartTypingSequence(targetConv, targetConv.DisplayName, pendingLines, finishStoryAdvance, ComputeReadDelay(chosen.replyText), transitionAgentDelivery: true);
            else
            {
                SetAgentDelivery(targetConv, ChatDeliveryState.Read);
                finishStoryAdvance();
            }
        }
        else
        {
            SetAgentDelivery(targetConv, ChatDeliveryState.Delivered);
            targetConv.EnterReadOnlyMode(chosen.postReplyReadOnlyHint, clearHistory: false);
            SyncAll();
            if (!string.IsNullOrWhiteSpace(chosen.emitFlag))
                GameEventBus.Publish(new StoryFlagEvent(convId, chosen.emitFlag));
        }
    }

    private void HandleEndTurnClicked()
    {
        if (IsPartnerTyping || ActiveConversation == null || ActiveConversation.Mode != ConversationMode.Battle) return;
        if (StateMachine == null || StateMachine.CurrentPhase != SessionPhase.AgentTurn) return;

        ConversationRecord targetConv = ActiveConversation;
        ResetInteractionSelection();
        PartnerTurnResult partnerRes = StateMachine.EndAgentTurn();

        string reply = partnerRes != null && partnerRes.Intent != null
            ? (partnerRes.Hit ? partnerRes.Intent.hitReplyLine : partnerRes.Intent.missReplyLine)
            : null;
        string summary = partnerRes != null ? partnerRes.Summary : null;
        bool isOngoing = StateMachine.Context.Outcome == SessionOutcome.Ongoing;
        int nextTurn = StateMachine.Context.CurrentContextTurn;

        Action finishPartnerTurn = () =>
        {
            if (!string.IsNullOrEmpty(summary))
                AppendChatToRecord(targetConv, ChatSenderRole.System, string.Empty, summary);
            if (isOngoing)
                AppendChatToRecord(targetConv, ChatSenderRole.System, string.Empty, $"—— 第 {nextTurn} 轮上下文开始 ——");

            GameEventBus.Publish(new BattlePartnerTurnEvent(targetConv.ConversationId, partnerRes));
            SyncAll();
        };

        if (!string.IsNullOrEmpty(reply))
        {
            if (hudView != null) hudView.SetSelectedHandIndex(-1, false);
            StartTypingSequence(targetConv, targetConv.DisplayName, new[] { reply }, finishPartnerTurn);
        }
        else
        {
            finishPartnerTurn();
        }
    }

    private void HandleEndOverlayContinue()
    {
        if (hudView != null) hudView.ShowEndOverlay(false, "", "", true);
        if (ActiveConversation == null || ActiveConversation.Mode != ConversationMode.Battle || StateMachine == null) return;
        if (StateMachine.Context.Outcome == SessionOutcome.Failed)
            GameEventBus.Publish(new BattleFinishedEvent(ActiveConversation.ConversationId, SessionOutcome.Failed, StateMachine.Context.FailReason));
    }

    private void HandlePileViewRequested(MessagePileKind pileKind)
    {
        if (hudView == null || ActiveConversation == null || ActiveConversation.Mode != ConversationMode.Battle || StateMachine == null) return;
        SessionContext ctx = StateMachine.Context;

        switch (pileKind)
        {
            case MessagePileKind.Draw:
                hudView.ShowPilePopup($"待抽候选池（{ctx.DrawPile.Count} 条）", "已按分类排序展示（不剧透下一轮抽牌顺序）· 按 Esc 或点击空白关闭", ctx.DrawPile, hideTrueOrder: true);
                break;
            case MessagePileKind.Discard:
                hudView.ShowPilePopup($"上下文弃置池（{ctx.DiscardPile.Count} 条）", "待抽池耗尽时将自动洗回 · 按 Esc 或点击空白关闭", ctx.DiscardPile, hideTrueOrder: false);
                break;
            case MessagePileKind.Exhaust:
                hudView.ShowPilePopup($"已消耗移出本局（{ctx.ExhaustPile.Count} 条）", "这些消息在本场会话中不会再回到候选池 · 按 Esc 或点击空白关闭", ctx.ExhaustPile, hideTrueOrder: false);
                break;
        }
    }

    private void SyncAll()
    {
        if (hudView == null) return;
        hudView.RefreshConversationList(manager.Conversations, manager.ActiveConversationId);

        if (ActiveConversation == null) { hudView.SetRightChatVisible(false); return; }

        ConversationMode mode = ActiveConversation.Mode;
        hudView.ApplyConversationModeLayout(mode, ActiveConversation.ReadOnlyHint);

        if (mode == ConversationMode.ReadOnly)
        {
            hudView.RefreshHeaderForMode(ActiveConversation.DisplayName, ConversationMode.ReadOnly, SessionPhase.NotStarted, 0, 0, ActiveConversation.Avatar);
            hudView.ShowEndOverlay(false, "", "", true);
            return;
        }

        if (mode == ConversationMode.StoryChat)
        {
            hudView.RefreshHeaderForMode(ActiveConversation.DisplayName, ConversationMode.StoryChat, SessionPhase.NotStarted, 0, 0, ActiveConversation.Avatar);
            IReadOnlyList<StoryReplyOption> options = ActiveConversation.CurrentStoryNode?.replyOptions;
            if (options == null || selectedStoryReplyIndex >= options.Count) selectedStoryReplyIndex = -1;
            hudView.RefreshStoryReplies(options, selectedStoryReplyIndex);
            hudView.ShowEndOverlay(false, "", "", true);
            return;
        }

        if (StateMachine == null || StateMachine.Context.CaseConfig == null) return;
        SessionContext ctx = StateMachine.Context;
        bool isAgentTurn = StateMachine.CurrentPhase == SessionPhase.AgentTurn;

        hudView.RefreshHeaderForMode(ActiveConversation.DisplayName, ConversationMode.Battle, StateMachine.CurrentPhase, ctx.CurrentContextTurn, ctx.MaxContextTurns, ActiveConversation.Avatar, ctx.ContextTurnReduction);
        hudView.RefreshBarrierAndIntent(ctx.CurrentBarrier, ctx.MaxBarrier, ctx.CurrentIntent, ctx.MaxDistance);
        hudView.RefreshDistanceTrack(ctx.CurrentDistance, ctx.MaxDistance, ctx.ZeroDistanceUnlocked, ctx.CurrentIntent, hoveredPreviewDistance);
        hudView.RefreshActionBar(ctx.CurrentStability, ctx.MaxStability, ctx.CurrentTokens, ctx.MaxTokens, ctx.DrawPile.Count, ctx.DiscardPile.Count, ctx.ExhaustPile.Count, isAgentTurn);
        hudView.RefreshHand(ctx.Hand, ctx.CurrentDistance, ctx.MaxDistance, ctx.CurrentBarrier, ctx.CurrentTokens);

        if (!isAgentTurn || selectedHandIndex < 0 || selectedHandIndex >= ctx.Hand.Count || !(StateMachine.PreviewMessage(selectedHandIndex)?.CanSend ?? false))
            selectedHandIndex = -1;

        hudView.SetSelectedHandIndex(selectedHandIndex, isAgentTurn);
        RefreshPreviewFromInteraction();

        if (ctx.Outcome == SessionOutcome.Completed)
        {
            hudView.ShowEndOverlay(false, "", "", true);
            if (!ActiveConversation.BattleCompletionAcknowledged)
            {
                ActiveConversation.BattleCompletionAcknowledged = true;
                GameEventBus.Publish(new BattleFinishedEvent(ActiveConversation.ConversationId, SessionOutcome.Completed, SessionFailReason.None));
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

    private void RefreshPreviewFromInteraction()
    {
        int activeIndex = hoveredHandIndex >= 0 ? hoveredHandIndex : selectedHandIndex;
        int previewTokenCost = 0;

        if (ActiveConversation == null || ActiveConversation.Mode != ConversationMode.Battle
            || activeIndex < 0 || StateMachine == null || StateMachine.CurrentPhase != SessionPhase.AgentTurn)
        {
            hoveredPreviewDistance = null;
        }
        else
        {
            MessagePreview preview = StateMachine.PreviewMessage(activeIndex);
            hoveredPreviewDistance = preview != null && preview.CanSend ? (int?)preview.PredictedDistance : null;

            var hand = StateMachine.Context.Hand;
            if (hand != null && activeIndex < hand.Count && hand[activeIndex]?.Data != null && (preview == null || preview.FitState != DistanceFitState.Locked))
                previewTokenCost = hand[activeIndex].Data.tokenCost;
        }

        if (hudView != null)
        {
            hudView.PreviewTokenCost(previewTokenCost);
            if (ActiveConversation != null && ActiveConversation.Mode == ConversationMode.Battle && StateMachine != null)
            {
                SessionContext ctx = StateMachine.Context;
                hudView.RefreshDistanceTrack(ctx.CurrentDistance, ctx.MaxDistance, ctx.ZeroDistanceUnlocked, ctx.CurrentIntent, hoveredPreviewDistance);
            }
        }
    }

    public bool HasActiveConversation => ActiveConversation != null;

    /// <summary>向当前打开的会话追加一条持久化系统提示（发送消息/切换会话后不消失，且不覆盖侧栏摘要）</summary>
    public void AppendActiveSystemNotice(string content)
    {
        if (ActiveConversation == null || string.IsNullOrEmpty(content)) return;
        ActiveConversation.AppendChat(ChatSenderRole.System, string.Empty, content, isCurrentlyOpen: true, updatePreview: false);
        if (hudView != null) hudView.PushChatMessage(ChatSenderRole.System, string.Empty, content);
    }

    private void AppendActiveChat(ChatSenderRole role, string senderName, string content)
    {
        if (ActiveConversation == null || string.IsNullOrEmpty(content)) return;
        AppendChatToRecord(ActiveConversation, role, senderName, content);
    }

    private void AppendChatToRecord(
        ConversationRecord rec,
        ChatSenderRole role,
        string senderName,
        string content,
        ChatDeliveryState deliveryState = ChatDeliveryState.None)
    {
        if (rec == null || string.IsNullOrEmpty(content)) return;
        bool isCurrentlyOpen = ActiveConversation == rec;
        int prevCount = rec.ChatHistory.Count;

        rec.AppendChat(role, senderName, content, isCurrentlyOpen, updatePreview: true, deliveryState: deliveryState);

        if (isCurrentlyOpen && hudView != null)
        {
            // If AppendChat auto-inserted a centered timestamp right before this message, push it too
            for (int i = prevCount; i < rec.ChatHistory.Count; i++)
            {
                ChatLogEntry added = rec.ChatHistory[i];
                bool isStamp = added.Role == ChatSenderRole.System && added.SenderName == ChatLogEntry.TimestampSenderTag;
                hudView.PushChatMessage(added.Role, added.SenderName, added.Content, added.DeliveryState, playPopIn: !isStamp);
            }
        }
    }

    private void SetAgentDelivery(ConversationRecord rec, ChatDeliveryState state)
    {
        if (rec == null) return;
        rec.UpdateLastAgentDeliveryState(state);
        if (ActiveConversation == rec && hudView != null)
            hudView.UpdateLastAgentDeliveryState(state);
    }

    /// <summary>按消息文本字数计算真实自然的打字延迟（剔除 [[hesitate]]、[[clue:...]] 与 [[link:...]] 标记）</summary>
    private float ComputeTypingDuration(string rawText)
    {
        string visible = ChatMarkupHelper.StripInlineMarkupForPlainText(rawText ?? string.Empty);
        if (ExternalLinkRegistry.TryExtractLink(visible, out string clean, out _, out _))
            visible = clean;
        int charCount = visible.Trim().Length;
        return Mathf.Clamp(typingBaseSeconds + charCount * typingSecondsPerChar, typingMinSeconds, typingMaxSeconds);
    }

    /// <summary>按玩家刚发出消息的长度，计算对方“看到并读完消息”前的自然停顿时间</summary>
    private float ComputeReadDelay(string agentSentText)
    {
        int len = string.IsNullOrWhiteSpace(agentSentText) ? 0 : agentSentText.Trim().Length;
        return Mathf.Clamp(typingPreDelaySeconds + len * typingPreDelayPerAgentChar, typingPreDelaySeconds, typingPreDelayMaxSeconds);
    }

    private void StartTypingSequence(
        ConversationRecord targetConv,
        string senderName,
        string[] lines,
        Action onComplete,
        float? firstPreDelayOverride = null,
        bool transitionAgentDelivery = false)
    {
        FlushAndCancelTyping();

        List<string> validLines = new List<string>();
        if (lines != null)
        {
            for (int i = 0; i < lines.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(lines[i]))
                    validLines.Add(lines[i]);
            }
        }

        if (validLines.Count == 0)
        {
            if (transitionAgentDelivery) SetAgentDelivery(targetConv, ChatDeliveryState.Read);
            onComplete?.Invoke();
            return;
        }

        int deliveredCount = 0;
        flushPendingTypingAction = () =>
        {
            if (transitionAgentDelivery) SetAgentDelivery(targetConv, ChatDeliveryState.Read);
            for (int i = deliveredCount; i < validLines.Count; i++)
                AppendChatToRecord(targetConv, ChatSenderRole.Partner, senderName, validLines[i]);
            deliveredCount = validLines.Count;
            onComplete?.Invoke();
        };

        float firstWait = firstPreDelayOverride ?? typingPreDelaySeconds;
        activeTypingCoroutine = StartCoroutine(RunTypingSequenceRoutine(
            targetConv, senderName, validLines, firstWait, transitionAgentDelivery,
            () => deliveredCount,
            val => deliveredCount = val,
            onComplete));
    }

    private IEnumerator RunTypingSequenceRoutine(
        ConversationRecord targetConv,
        string senderName,
        List<string> lines,
        float firstPreWait,
        bool transitionAgentDelivery,
        Func<int> getDelivered,
        Action<int> setDelivered,
        Action onComplete)
    {
        for (int i = 0; i < lines.Count; i++)
        {
            float preWait = i == 0 ? firstPreWait : multiLinePauseSeconds;

            // First message after Agent send: Sending -> Delivered -> Read -> Digest cadence!
            if (i == 0 && transitionAgentDelivery)
            {
                float sendTick = Mathf.Min(0.18f, preWait * 0.22f);
                yield return new WaitForSecondsRealtime(sendTick);
                SetAgentDelivery(targetConv, ChatDeliveryState.Delivered);

                float remain = Mathf.Max(0f, preWait - sendTick);
                float beforeRead = remain * 0.50f;
                float afterRead = remain - beforeRead;

                if (beforeRead > 0f)
                    yield return new WaitForSecondsRealtime(beforeRead);
                SetAgentDelivery(targetConv, ChatDeliveryState.Read);

                if (afterRead > 0f)
                    yield return new WaitForSecondsRealtime(afterRead);
            }
            else if (preWait > 0f)
            {
                yield return new WaitForSecondsRealtime(preWait);
            }

            // Optional script-configured [[hesitate]] "写写删删" hesitation beats:
            // Show the bottom 3-dot bubble right where the player's eyes are focused,
            // then softly fade it out in place (preserving layout height = zero layout jump)
            // during the delete/think pause before fading back in for the final reply.
            ChatMarkupHelper.TryExtractHesitation(lines[i], out string cleanLine, out int hesitateCount, out float hesitateDuration, out float customPause);
            float deletePause = customPause > 0f ? customPause : hesitateDeletePauseSeconds;
            for (int h = 0; h < hesitateCount; h++)
            {
                if (ActiveConversation == targetConv && hudView != null)
                    hudView.SetPartnerTyping(true, senderName, targetConv.Avatar);
                yield return new WaitForSecondsRealtime(hesitateDuration);

                if (hudView != null)
                    hudView.SetPartnerTyping(false, softPauseBubble: true);
                yield return new WaitForSecondsRealtime(deletePause);
            }

            if (ActiveConversation == targetConv && hudView != null)
                hudView.SetPartnerTyping(true, senderName, targetConv.Avatar);

            float duration = ComputeTypingDuration(cleanLine);
            yield return new WaitForSecondsRealtime(duration);

            if (hudView != null)
                hudView.SetPartnerTyping(false);

            AppendChatToRecord(targetConv, ChatSenderRole.Partner, senderName, lines[i]);
            setDelivered(i + 1);
        }

        activeTypingCoroutine = null;
        flushPendingTypingAction = null;
        if (hudView != null) hudView.SetPartnerTyping(false);
        onComplete?.Invoke();
    }

    private void FlushAndCancelTyping(bool commitPending = true)
    {
        if (activeTypingCoroutine != null)
        {
            StopCoroutine(activeTypingCoroutine);
            activeTypingCoroutine = null;
        }

        if (hudView != null)
            hudView.SetPartnerTyping(false);

        Action pending = flushPendingTypingAction;
        flushPendingTypingAction = null;
        if (commitPending)
            pending?.Invoke();
    }

    private void HandleStoryClockChanged()
    {
        DateTime curDate = GameClockService.CurrentDateTime.Date;
        if (curDate == lastSyncedClockDate) return;
        lastSyncedClockDate = curDate;

        // 故事时钟跨午夜或切到次日章节时，自动刷新侧栏“昨天/前天”与当前聊天记录中的相对时间戳
        if (hudView == null) return;
        hudView.RefreshConversationList(manager.Conversations, manager.ActiveConversationId);
        if (ActiveConversation != null && !IsPartnerTyping)
            hudView.LoadChatHistory(ActiveConversation.ChatHistory);
    }

    private void ResetInteractionSelection()
    {
        selectedHandIndex = -1;
        selectedStoryReplyIndex = -1;
        hoveredHandIndex = -1;
        hoveredPreviewDistance = null;
    }

    private static bool IsTypingInInputField()
    {
        return EventSystem.current != null
            && EventSystem.current.currentSelectedGameObject != null
            && EventSystem.current.currentSelectedGameObject.GetComponent<InputField>() != null;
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

    #endregion
}
