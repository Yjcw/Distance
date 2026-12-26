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
    private readonly List<int> draftQueueHandIndices = new List<int>(DraftQueueResolver.MaxDraftSlots);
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
        hudView.DraftSlotRemoveRequested += HandleDraftSlotRemoved;
        hudView.DraftSlotMoveRequested += HandleDraftSlotMoved;
        hudView.DraftQueueClearRequested += HandleDraftQueueCleared;
        hudView.ActiveCaseResolver = ResolveContextCaseForPreview;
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
        hudView.DraftSlotRemoveRequested -= HandleDraftSlotRemoved;
        hudView.DraftSlotMoveRequested -= HandleDraftSlotMoved;
        hudView.DraftQueueClearRequested -= HandleDraftQueueCleared;
        if (hudView.ActiveCaseResolver == ResolveContextCaseForPreview)
            hudView.ActiveCaseResolver = null;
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

        if (hudView != null && (hudView.IsPilePopupVisible || hudView.IsExternalLinkPopupVisible || hudView.IsContextCluePopupVisible || hudView.IsInterpretationModalVisible)) return;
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
        if (hudView != null && hudView.IsInterpretationModalVisible) { hudView.HideInterpretationModal(); return; }
        if (hudView != null && hudView.IsContextCluePopupVisible) { hudView.HideContextCluePopup(); return; }
        if (hudView != null && hudView.IsExternalLinkPopupVisible) { hudView.HideExternalLinkPopup(); return; }
        if (hudView != null && hudView.IsPilePopupVisible) { hudView.HidePilePopup(); return; }
        if (draftQueueHandIndices.Count > 0) { HandleDraftQueueCleared(); return; }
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
            if (draftQueueHandIndices.Count > 0) HandleSendClicked();
            return;
        }
        if (kb.backspaceKey.wasPressedThisFrame)
        {
            if (draftQueueHandIndices.Count > 0)
                HandleDraftSlotRemoved(draftQueueHandIndices.Count - 1);
            return;
        }
        if (kb.spaceKey.wasPressedThisFrame) { HandleEndTurnClicked(); return; }
        if (kb.digit1Key.wasPressedThisFrame) HandleMessageClicked(0);
        else if (kb.digit2Key.wasPressedThisFrame) HandleMessageClicked(1);
        else if (kb.digit3Key.wasPressedThisFrame) HandleMessageClicked(2);
        else if (kb.digit4Key.wasPressedThisFrame) HandleMessageClicked(3);
        else if (kb.digit5Key.wasPressedThisFrame) HandleMessageClicked(4);
        else if (kb.digit6Key.wasPressedThisFrame) HandleMessageClicked(5);
    }

    private void ToggleOrSendStory(int idx)
    {
        if (selectedStoryReplyIndex == idx) HandleSendClicked();
        else HandleStoryReplyClicked(idx);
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

        SessionContext ctx = StateMachine.Context;
        if (handIndex < 0 || handIndex >= ctx.Hand.Count || ctx.Hand[handIndex]?.Data == null) return;

        int existingPos = draftQueueHandIndices.IndexOf(handIndex);
        if (existingPos >= 0)
        {
            draftQueueHandIndices.RemoveAt(existingPos);
            RefreshDraftQueueAndHand();
            return;
        }

        if (draftQueueHandIndices.Count >= DraftQueueResolver.MaxDraftSlots)
        {
            if (hudView != null) hudView.ShowHudToast($"单回合草稿队列最多排入 {DraftQueueResolver.MaxDraftSlots} 张话术卡");
            return;
        }

        // 基于当前队列预计落点与心防校验是否解锁（允许先放破防卡再接 0 格真心底牌）
        DraftQueuePreview curPrev = StateMachine.PreviewDraftQueue(draftQueueHandIndices);
        int projDist = curPrev != null && curPrev.Slots.Count > 0 ? curPrev.PredictedDistance : ctx.CurrentDistance;
        int projBarrier = curPrev != null && curPrev.Slots.Count > 0 ? curPrev.PredictedBarrierAfter : ctx.CurrentBarrier;
        DistanceFitState fit = ctx.Hand[handIndex].Data.EvaluateFit(projDist, ctx.MaxDistance, projBarrier);
        if (fit == DistanceFitState.Locked)
        {
            if (hudView != null) hudView.ShowHudToast("该话术卡在当前预计距离或心防下暂未解锁");
            return;
        }

        draftQueueHandIndices.Add(handIndex);
        RefreshDraftQueueAndHand();
    }

    private void HandleDraftSlotRemoved(int queueSlotIndex)
    {
        if (IsPartnerTyping) return;
        if (queueSlotIndex < 0 || queueSlotIndex >= draftQueueHandIndices.Count) return;
        draftQueueHandIndices.RemoveAt(queueSlotIndex);
        RefreshDraftQueueAndHand();
    }

    private void HandleDraftSlotMoved(int queueSlotIndex, int delta)
    {
        if (IsPartnerTyping) return;
        int targetIdx = queueSlotIndex + delta;
        if (queueSlotIndex < 0 || queueSlotIndex >= draftQueueHandIndices.Count) return;
        if (targetIdx < 0 || targetIdx >= draftQueueHandIndices.Count) return;

        int tmp = draftQueueHandIndices[queueSlotIndex];
        draftQueueHandIndices[queueSlotIndex] = draftQueueHandIndices[targetIdx];
        draftQueueHandIndices[targetIdx] = tmp;
        RefreshDraftQueueAndHand();
    }

    private void HandleDraftQueueCleared()
    {
        if (IsPartnerTyping || draftQueueHandIndices.Count == 0) return;
        draftQueueHandIndices.Clear();
        RefreshDraftQueueAndHand();
    }

    private void HandleSendClicked()
    {
        if (IsPartnerTyping || ActiveConversation == null) return;
        if (ActiveConversation.Mode == ConversationMode.StoryChat) { SendSelectedStoryReply(); return; }
        if (ActiveConversation.Mode != ConversationMode.Battle || StateMachine == null || StateMachine.CurrentPhase != SessionPhase.AgentTurn) return;
        if (draftQueueHandIndices.Count == 0) return;

        DraftQueuePreview check = StateMachine.PreviewDraftQueue(draftQueueHandIndices);
        if (check == null || !check.CanCommit)
        {
            if (hudView != null && check != null && check.HasTokenDeficit)
                hudView.ShowHudToast("草稿队列费用超支，请调整排布顺序或移除部分卡牌");
            return;
        }

        ConversationRecord targetConv = ActiveConversation;
        List<int> toCommit = new List<int>(draftQueueHandIndices);
        DraftQueueCommitResult commitRes = StateMachine.CommitDraftQueue(toCommit, autoEndTurn: true);
        if (commitRes == null || !commitRes.Success) return;

        ResetInteractionSelection();
        if (hudView != null)
            hudView.RefreshDraftQueue(null, isInteractable: false, canCommitNow: false);

        int nextTurn = StateMachine.Context.CurrentContextTurn;
        bool isOngoing = StateMachine.Context.Outcome == SessionOutcome.Ongoing;

        StartDraftCommitSequence(targetConv, commitRes, isOngoing, nextTurn);
    }

    private void StartDraftCommitSequence(
        ConversationRecord targetConv,
        DraftQueueCommitResult commitRes,
        bool isOngoingAfterPartner,
        int nextTurnNumber)
    {
        FlushAndCancelTyping();

        int packetsDelivered = 0;
        bool partnerTurnDelivered = false;

        Action finishAll = () =>
        {
            if (commitRes.PacketResults.Count > 0)
            {
                DraftPacketExecutionResult lastPkt = commitRes.PacketResults[commitRes.PacketResults.Count - 1];
                SendMessageResult synthetic = new SendMessageResult
                {
                    Success = true,
                    SentMessage = lastPkt.SentMessages.Count > 0 ? lastPkt.SentMessages[0] : null,
                    FitState = lastPkt.HighlightFitState,
                    BarrierDelta = commitRes.TotalBarrierDelta,
                    StabilityDelta = commitRes.TotalStabilityDelta,
                    DistanceBefore = commitRes.DistanceBefore,
                    DistanceAfter = commitRes.DistanceAfter,
                    RetrievedCoreDraftCount = commitRes.RetrievedCoreDraftCount,
                    TriggeredComplete = commitRes.TriggeredComplete,
                    Summary = commitRes.Summary
                };
                GameEventBus.Publish(new BattleMessageSentEvent(targetConv.ConversationId, synthetic, commitRes.ZeroBarrierJustUnlocked));
            }
            if (commitRes.PartnerTurnResult != null)
                GameEventBus.Publish(new BattlePartnerTurnEvent(targetConv.ConversationId, commitRes.PartnerTurnResult));

            SyncAll();
        };

        flushPendingTypingAction = () =>
        {
            for (int i = packetsDelivered; i < commitRes.PacketResults.Count; i++)
            {
                DraftPacketExecutionResult pkt = commitRes.PacketResults[i];
                if (!string.IsNullOrWhiteSpace(pkt.CombinedAgentLine))
                    AppendChatToRecord(targetConv, ChatSenderRole.Agent, "AGENT", pkt.CombinedAgentLine, ChatDeliveryState.Read);
                if (!string.IsNullOrWhiteSpace(pkt.Summary))
                    AppendChatToRecord(targetConv, ChatSenderRole.System, string.Empty, pkt.Summary);
                if (!string.IsNullOrWhiteSpace(pkt.PartnerReplyLine) && (commitRes.TriggeredComplete || commitRes.PartnerTurnResult == null))
                    AppendChatToRecord(targetConv, ChatSenderRole.Partner, targetConv.DisplayName, pkt.PartnerReplyLine);
            }
            packetsDelivered = commitRes.PacketResults.Count;

            if (!partnerTurnDelivered && commitRes.PartnerTurnResult != null)
            {
                PartnerTurnResult pr = commitRes.PartnerTurnResult;
                string intentReply = pr.Intent != null ? (pr.Hit ? pr.Intent.hitReplyLine : pr.Intent.missReplyLine) : null;
                if (!string.IsNullOrWhiteSpace(intentReply))
                    AppendChatToRecord(targetConv, ChatSenderRole.Partner, targetConv.DisplayName, intentReply);
                if (!string.IsNullOrWhiteSpace(pr.Summary))
                    AppendChatToRecord(targetConv, ChatSenderRole.System, string.Empty, pr.Summary);
                if (isOngoingAfterPartner)
                    AppendChatToRecord(targetConv, ChatSenderRole.System, string.Empty, $"—— 第 {nextTurnNumber} 轮上下文开始 ——");
                partnerTurnDelivered = true;
            }

            finishAll();
        };

        activeTypingCoroutine = StartCoroutine(RunDraftCommitRoutine(
            targetConv,
            commitRes,
            isOngoingAfterPartner,
            nextTurnNumber,
            val => packetsDelivered = val,
            () => partnerTurnDelivered = true,
            finishAll));
    }

    private IEnumerator RunDraftCommitRoutine(
        ConversationRecord targetConv,
        DraftQueueCommitResult commitRes,
        bool isOngoingAfterPartner,
        int nextTurnNumber,
        Action<int> setPacketsDelivered,
        Action markPartnerTurnDelivered,
        Action onComplete)
    {
        // 1. 逐条气泡发出（同色/桥接已合并为单条长气泡，异色则逐条发出）
        for (int i = 0; i < commitRes.PacketResults.Count; i++)
        {
            DraftPacketExecutionResult pkt = commitRes.PacketResults[i];
            if (!string.IsNullOrWhiteSpace(pkt.CombinedAgentLine))
            {
                AppendChatToRecord(targetConv, ChatSenderRole.Agent, "AGENT", pkt.CombinedAgentLine, ChatDeliveryState.Sending);
                yield return new WaitForSecondsRealtime(0.16f);
                SetAgentDelivery(targetConv, ChatDeliveryState.Delivered);
                yield return new WaitForSecondsRealtime(0.16f);
                SetAgentDelivery(targetConv, ChatDeliveryState.Read);
            }

            if (!string.IsNullOrWhiteSpace(pkt.Summary))
                AppendChatToRecord(targetConv, ChatSenderRole.System, string.Empty, pkt.Summary);

            bool shouldPlayPacketReply = !string.IsNullOrWhiteSpace(pkt.PartnerReplyLine) &&
                                         (commitRes.TriggeredComplete || commitRes.ConnectionBroken || commitRes.PartnerTurnResult == null);
            if (shouldPlayPacketReply)
            {
                yield return RunSinglePartnerTypingLine(targetConv, targetConv.DisplayName, pkt.PartnerReplyLine, 0.32f);
            }

            setPacketsDelivered(i + 1);
            if (i + 1 < commitRes.PacketResults.Count)
                yield return new WaitForSecondsRealtime(0.24f);
        }

        // 2. 自动进入对方回应轮演出（单回合仅发送一次）
        if (commitRes.PartnerTurnResult != null)
        {
            PartnerTurnResult pr = commitRes.PartnerTurnResult;
            string intentReply = pr.Intent != null ? (pr.Hit ? pr.Intent.hitReplyLine : pr.Intent.missReplyLine) : null;
            if (!string.IsNullOrWhiteSpace(intentReply))
            {
                yield return RunSinglePartnerTypingLine(targetConv, targetConv.DisplayName, intentReply, 0.42f);
            }
            if (!string.IsNullOrWhiteSpace(pr.Summary))
                AppendChatToRecord(targetConv, ChatSenderRole.System, string.Empty, pr.Summary);
            if (isOngoingAfterPartner)
                AppendChatToRecord(targetConv, ChatSenderRole.System, string.Empty, $"—— 第 {nextTurnNumber} 轮上下文开始 ——");
            markPartnerTurnDelivered();
        }

        activeTypingCoroutine = null;
        flushPendingTypingAction = null;
        if (hudView != null) hudView.SetPartnerTyping(false);
        onComplete?.Invoke();
    }

    private IEnumerator RunSinglePartnerTypingLine(ConversationRecord targetConv, string senderName, string rawLine, float preWait)
    {
        if (preWait > 0f)
            yield return new WaitForSecondsRealtime(preWait);

        ChatMarkupHelper.TryExtractHesitation(rawLine, out string cleanLine, out int hesitateCount, out float hesitateDuration, out float customPause);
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

        AppendChatToRecord(targetConv, ChatSenderRole.Partner, senderName, rawLine);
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
        hudView.RefreshActionBar(ctx.CurrentStability, ctx.MaxStability, ctx.CurrentTokens, ctx.MaxTokens, ctx.DrawPile.Count, ctx.DiscardPile.Count, ctx.ExhaustPile.Count, isAgentTurn);

        // 清理越界的草稿索引
        for (int i = draftQueueHandIndices.Count - 1; i >= 0; i--)
        {
            if (!isAgentTurn || draftQueueHandIndices[i] < 0 || draftQueueHandIndices[i] >= ctx.Hand.Count)
                draftQueueHandIndices.RemoveAt(i);
        }

        RefreshDraftQueueAndHand();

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

    private void RefreshDraftQueueAndHand()
    {
        if (hudView == null || ActiveConversation == null || ActiveConversation.Mode != ConversationMode.Battle || StateMachine == null)
            return;

        SessionContext ctx = StateMachine.Context;
        bool isAgentTurn = StateMachine.CurrentPhase == SessionPhase.AgentTurn && !IsPartnerTyping;
        DraftQueuePreview queuePreview = isAgentTurn ? StateMachine.PreviewDraftQueue(draftQueueHandIndices) : null;

        int projDist = queuePreview != null && queuePreview.Slots.Count > 0 ? queuePreview.PredictedDistance : ctx.CurrentDistance;
        int projBarrier = queuePreview != null && queuePreview.Slots.Count > 0 ? queuePreview.PredictedBarrierAfter : ctx.CurrentBarrier;
        int projTokens = queuePreview != null && queuePreview.Slots.Count > 0 ? Mathf.Max(0, queuePreview.RemainingTokens) : ctx.CurrentTokens;

        List<MessageCardDynamicContext> handDynamics = BuildHandDynamicContexts(ctx, queuePreview);
        hudView.RefreshHand(ctx.Hand, projDist, ctx.MaxDistance, projBarrier, projTokens, draftQueueHandIndices, handDynamics);
        hudView.RefreshDraftQueue(queuePreview, isAgentTurn, queuePreview != null && queuePreview.CanCommit);
        hudView.RefreshBattleBuffs(ctx.BuildPartnerBuffDescriptors(), ctx.BuildAgentBuffDescriptors(queuePreview));
        RefreshPreviewFromInteraction();
    }

    /// <summary>
    /// 基于 DraftQueueResolver 同源规则，为每张手牌实时计算：
    /// 1. 是否可与草稿栏末位自动融合（显眼联动提示）；
    /// 2. 合并/排列角色/上下文解读规则是否会带来临时数值改变（异色高亮显示）。
    /// </summary>
    private List<MessageCardDynamicContext> BuildHandDynamicContexts(SessionContext ctx, DraftQueuePreview queuePreview)
    {
        List<MessageCardDynamicContext> list = new List<MessageCardDynamicContext>(ctx.Hand.Count);
        bool disableAutoMerge = ctx.HasClueRule(ClueBattleRuleType.DisableAutoMergeForPacketBonus);
        bool absorbGray = ctx.HasClueRule(ClueBattleRuleType.AbsorbGrayNoise);
        int bonusBarrierPerMerge = ctx.GetClueRuleTotalValue(ClueBattleRuleType.BonusBarrierPerMerge);
        int mergeTokenRefund = ctx.GetClueRuleTotalValue(ClueBattleRuleType.MergeTokenRefund);
        int absorbGrayValue = ctx.GetClueRuleTotalValue(ClueBattleRuleType.AbsorbGrayNoise);
        bool queueFull = draftQueueHandIndices.Count >= DraftQueueResolver.MaxDraftSlots;

        MessageSO tailCard = null;
        bool tailAlreadyMerged = false;
        if (draftQueueHandIndices.Count > 0)
        {
            int tailHandIdx = draftQueueHandIndices[draftQueueHandIndices.Count - 1];
            if (tailHandIdx >= 0 && tailHandIdx < ctx.Hand.Count && ctx.Hand[tailHandIdx] != null)
                tailCard = ctx.Hand[tailHandIdx].Data;
            if (queuePreview != null && queuePreview.Packets.Count > 0)
                tailAlreadyMerged = queuePreview.Packets[queuePreview.Packets.Count - 1].IsMerged;
        }

        for (int i = 0; i < ctx.Hand.Count; i++)
        {
            MessageCardDynamicContext dyn = new MessageCardDynamicContext
            {
                AbsorbGrayNoiseActive = absorbGray
            };

            MessageInstance inst = ctx.Hand[i];
            MessageSO data = inst != null ? inst.Data : null;
            if (data == null)
            {
                list.Add(dyn);
                continue;
            }

            int queuedSlotIndex = draftQueueHandIndices.IndexOf(i);
            if (queuedSlotIndex >= 0 && queuePreview != null)
            {
                // 已入队卡：从当前队列预览的所属 Packet 精确读取是否已触发合并 / 起手 / 收尾
                DraftPacketPreview ownerPacket = null;
                for (int p = 0; p < queuePreview.Packets.Count; p++)
                {
                    var pkt = queuePreview.Packets[p];
                    for (int s = 0; s < pkt.Slots.Count; s++)
                    {
                        if (pkt.Slots[s].HandIndex == i)
                        {
                            ownerPacket = pkt;
                            break;
                        }
                    }
                    if (ownerPacket != null) break;
                }

                if (ownerPacket != null)
                {
                    if (ownerPacket.IsMerged)
                    {
                        dyn.MergeBonusWillTrigger = true;
                        AccumulateEffectDeltas(data.mergeBonusEffects, ref dyn);
                        // 仅在合并包中首张带心防或首张卡上标注额外解读破防/回费，避免整包重复叠加视觉误解
                        if (ownerPacket.Slots.Count > 0 && ownerPacket.Slots[0].HandIndex == i)
                        {
                            if (bonusBarrierPerMerge > 0) dyn.BonusBarrierDelta -= bonusBarrierPerMerge;
                            if (mergeTokenRefund > 0) dyn.BonusTokensDelta += mergeTokenRefund;
                        }
                        if (data.color == CardColor.Gray && absorbGrayValue > 0)
                            dyn.BonusBarrierDelta -= absorbGrayValue;
                    }

                    bool isFirstPkt = ownerPacket.PacketIndex == 0;
                    bool isLastPkt = ownerPacket.PacketIndex == queuePreview.Packets.Count - 1;
                    if ((data.sequenceRole == CardSequenceRole.Opener && isFirstPkt) ||
                        (data.sequenceRole == CardSequenceRole.Finisher && isLastPkt))
                    {
                        dyn.SequenceRoleWillTrigger = true;
                        AccumulateEffectDeltas(data.sequenceBonusEffects, ref dyn);
                    }
                }
            }
            else
            {
                // 未入队手牌：检查点击排入草稿栏末尾时是否会立即融合！
                if (!queueFull && tailCard != null && DraftQueueResolver.ShouldMergeAdjacent(tailCard, data, disableAutoMerge, absorbGray))
                {
                    dyn.CanMergeWithDraftTail = true;
                    dyn.MergeBonusWillTrigger = true;
                    AccumulateEffectDeltas(data.mergeBonusEffects, ref dyn);

                    // 如果末尾原本是孤立单卡，点这张融合进来就会立刻激活【深度安抚】/【合并回费】
                    if (!tailAlreadyMerged)
                    {
                        if (bonusBarrierPerMerge > 0) dyn.BonusBarrierDelta -= bonusBarrierPerMerge;
                        if (mergeTokenRefund > 0) dyn.BonusTokensDelta += mergeTokenRefund;
                    }
                    if (data.color == CardColor.Gray && absorbGrayValue > 0)
                        dyn.BonusBarrierDelta -= absorbGrayValue;
                }

                // 空草稿时，起手牌点击即为首个气泡，直接提示起手将生效
                if (draftQueueHandIndices.Count == 0 && data.sequenceRole == CardSequenceRole.Opener)
                {
                    dyn.SequenceRoleWillTrigger = true;
                    AccumulateEffectDeltas(data.sequenceBonusEffects, ref dyn);
                }
            }

            list.Add(dyn);
        }

        return list;
    }

    private static void AccumulateEffectDeltas(List<SessionEffect> effects, ref MessageCardDynamicContext dyn)
    {
        if (effects == null) return;
        for (int i = 0; i < effects.Count; i++)
        {
            SessionEffect eff = effects[i];
            if (eff == null) continue;
            switch (eff.type)
            {
                case SessionEffectType.ModifyBarrier: dyn.BonusBarrierDelta += eff.amount; break;
                case SessionEffectType.ModifyDistance: dyn.BonusDistanceDelta += eff.amount; break;
                case SessionEffectType.ModifyStability: dyn.BonusStabilityDelta += eff.amount; break;
                case SessionEffectType.ModifyTokens: dyn.BonusTokensDelta += eff.amount; break;
            }
        }
    }

    private void RefreshPreviewFromInteraction()
    {
        if (hudView == null || ActiveConversation == null || ActiveConversation.Mode != ConversationMode.Battle || StateMachine == null)
            return;

        SessionContext ctx = StateMachine.Context;
        bool isAgentTurn = StateMachine.CurrentPhase == SessionPhase.AgentTurn && !IsPartnerTyping;
        int previewTokenSpend = 0;
        hoveredPreviewDistance = null;

        if (isAgentTurn)
        {
            List<int> simList = new List<int>(draftQueueHandIndices);
            if (hoveredHandIndex >= 0 && hoveredHandIndex < ctx.Hand.Count &&
                !simList.Contains(hoveredHandIndex) && simList.Count < DraftQueueResolver.MaxDraftSlots)
            {
                simList.Add(hoveredHandIndex);
            }

            if (simList.Count > 0)
            {
                DraftQueuePreview prev = StateMachine.PreviewDraftQueue(simList);
                if (prev != null)
                {
                    hoveredPreviewDistance = prev.PredictedDistance;
                    previewTokenSpend = Mathf.Max(0, ctx.CurrentTokens - prev.RemainingTokens);
                }
            }
        }

        hudView.PreviewTokenCost(previewTokenSpend);
        hudView.RefreshDistanceTrack(ctx.CurrentDistance, ctx.MaxDistance, ctx.ZeroDistanceUnlocked, ctx.CurrentIntent, hoveredPreviewDistance);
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
        draftQueueHandIndices.Clear();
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
