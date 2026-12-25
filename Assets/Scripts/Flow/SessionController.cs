using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 轻量交互协调层：
/// 将用户输入、HUD 事件转交给 ConversationManager 与当前模式的状态机/剧情节点，
/// 并通过 GameEventBus 向章节导演与视听反馈模块广播核心事件。
/// </summary>
public class SessionController : MonoBehaviour
{
    [Header("界面引用")]
    [SerializeField] private SessionHUDView hudView;

    private readonly ConversationManager manager = new ConversationManager();
    private int selectedHandIndex = -1;
    private int selectedStoryReplyIndex = -1;
    private int hoveredHandIndex = -1;
    private int? hoveredPreviewDistance;
    private int demoFollowUpIndex;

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
    }

    private void OnDisable()
    {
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

        if (hudView != null && hudView.IsPilePopupVisible) return;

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
        ConversationRecord rec = manager.PushIncomingMessage(conversationId, senderName, messageText, out bool isOpen);
        if (rec == null) return;

        if (hudView != null)
        {
            if (isOpen)
                hudView.PushChatMessage(ChatSenderRole.Partner, string.IsNullOrWhiteSpace(senderName) ? rec.DisplayName : senderName, messageText);

            hudView.RefreshConversationList(
                manager.Conversations,
                manager.ActiveConversationId,
                newlyPoppedConversationId: isOpen ? null : rec.ConversationId);
        }

        GameEventBus.Publish(new IncomingMessageEvent(rec.ConversationId, isNewConversation: false, isCurrentlyOpen: isOpen));
    }

    public void SetConversationMode(
        string conversationId,
        ConversationMode targetMode,
        StoryDialogueSO storyDialogue = null,
        SessionCaseSO battleCase = null,
        string readOnlyHint = null,
        string optionalMessage = null)
    {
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
        if (hudView != null && hudView.IsPilePopupVisible) { hudView.HidePilePopup(); return; }
        if (selectedHandIndex >= 0) { SelectHandCard(-1); return; }
        if (selectedStoryReplyIndex >= 0) { SelectStoryReply(-1); return; }
        if (ActiveConversation != null) DeselectConversation();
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
        if (ActiveConversation == null) return;
        if (ActiveConversation.Mode == ConversationMode.StoryChat) { SendSelectedStoryReply(); return; }
        if (ActiveConversation.Mode != ConversationMode.Battle || StateMachine == null || StateMachine.CurrentPhase != SessionPhase.AgentTurn || selectedHandIndex < 0) return;

        bool wasBarrierPositive = StateMachine.Context.CurrentBarrier > 0;
        SendMessageResult res = StateMachine.SendMessage(selectedHandIndex);
        if (res == null || !res.Success) return;

        bool zeroJustUnlocked = wasBarrierPositive && StateMachine.Context.ZeroDistanceUnlocked;
        ResetInteractionSelection();

        if (res.SentMessage != null)
        {
            AppendActiveChat(ChatSenderRole.Agent, "AGENT", res.SentMessage.GetAgentLine());
            string partnerReply = ResolvePartnerReply(res.SentMessage.Data, res.FitState);
            if (!string.IsNullOrEmpty(partnerReply))
                AppendActiveChat(ChatSenderRole.Partner, ActiveConversation.DisplayName, partnerReply);
            AppendActiveChat(ChatSenderRole.System, "", res.Summary);
        }

        GameEventBus.Publish(new BattleMessageSentEvent(ActiveConversation.ConversationId, res, zeroJustUnlocked));
        SyncAll();
    }

    private void SendSelectedStoryReply()
    {
        StoryDialogueNode node = ActiveConversation.CurrentStoryNode;
        if (node == null || node.replyOptions == null || selectedStoryReplyIndex < 0 || selectedStoryReplyIndex >= node.replyOptions.Count) return;

        StoryReplyOption chosen = node.replyOptions[selectedStoryReplyIndex];
        selectedStoryReplyIndex = -1;
        if (chosen == null) return;

        AppendActiveChat(ChatSenderRole.Agent, "AGENT", chosen.replyText);
        string convId = ActiveConversation.ConversationId;

        if (chosen.enterBattleCase != null)
        {
            ActiveConversation.EnterBattleMode(chosen.enterBattleCase, markOpeningAsUnread: false, clearHistory: false);
            if (hudView != null) { hudView.ResetBarSmoothing(); hudView.LoadChatHistory(ActiveConversation.ChatHistory); }
            SyncAll();
        }
        else if (!string.IsNullOrWhiteSpace(chosen.nextNodeId))
        {
            string enterFlag = ActiveConversation.AdvanceStoryNode(chosen.nextNodeId, isCurrentlyOpen: true);
            if (hudView != null) hudView.LoadChatHistory(ActiveConversation.ChatHistory);
            SyncAll();
            if (!string.IsNullOrWhiteSpace(enterFlag))
                GameEventBus.Publish(new StoryFlagEvent(convId, enterFlag));
        }
        else
        {
            ActiveConversation.EnterReadOnlyMode(chosen.postReplyReadOnlyHint, clearHistory: false);
            SyncAll();
        }

        if (!string.IsNullOrWhiteSpace(chosen.emitFlag))
            GameEventBus.Publish(new StoryFlagEvent(convId, chosen.emitFlag));
    }

    private void HandleEndTurnClicked()
    {
        if (ActiveConversation == null || ActiveConversation.Mode != ConversationMode.Battle) return;
        if (StateMachine == null || StateMachine.CurrentPhase != SessionPhase.AgentTurn) return;

        ResetInteractionSelection();
        PartnerTurnResult partnerRes = StateMachine.EndAgentTurn();

        if (partnerRes != null)
        {
            string reply = partnerRes.Intent != null
                ? (partnerRes.Hit ? partnerRes.Intent.hitReplyLine : partnerRes.Intent.missReplyLine)
                : null;
            if (!string.IsNullOrEmpty(reply))
                AppendActiveChat(ChatSenderRole.Partner, ActiveConversation.DisplayName, reply);
            AppendActiveChat(ChatSenderRole.System, "", partnerRes.Summary);
        }

        if (StateMachine.Context.Outcome == SessionOutcome.Ongoing)
            AppendActiveChat(ChatSenderRole.System, "", $"—— 第 {StateMachine.Context.CurrentContextTurn} 轮上下文开始 ——");

        GameEventBus.Publish(new BattlePartnerTurnEvent(ActiveConversation.ConversationId, partnerRes));
        SyncAll();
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

        hudView.RefreshHeaderForMode(ActiveConversation.DisplayName, ConversationMode.Battle, StateMachine.CurrentPhase, ctx.CurrentContextTurn, ctx.MaxContextTurns, ActiveConversation.Avatar);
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

    private void AppendActiveChat(ChatSenderRole role, string senderName, string content)
    {
        if (ActiveConversation == null || string.IsNullOrEmpty(content)) return;
        ActiveConversation.AppendChat(role, senderName, content, isCurrentlyOpen: true);
        if (hudView != null) hudView.PushChatMessage(role, senderName, content);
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
