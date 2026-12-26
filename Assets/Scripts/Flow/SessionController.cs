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
    private readonly List<int> hoverQueue = new List<int>(DraftQueueResolver.MaxDraftSlots);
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
        hudView.PlanAction += HandlePlanAction;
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
        hudView.PlanAction -= HandlePlanAction;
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

#if UNITY_EDITOR
        if (kb.f8Key.wasPressedThisFrame && !IsPartnerTyping)
        {
            OpenTraining();
            return;
        }
#endif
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
        ConversationRecord rec = manager.RegisterStageEntry(entry, insertAtTop, out string enterFlag, out string exitFlag, out bool isNew);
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

        PublishDistinctStoryFlags(rec.ConversationId, enterFlag, exitFlag);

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
            conversationId, targetMode, storyDialogue, battleCase, readOnlyHint, optionalMessage, out string enterFlag, out string exitFlag);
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

        PublishDistinctStoryFlags(rec.ConversationId, enterFlag, exitFlag);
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

#if UNITY_EDITOR
    [ContextMenu("调试：基础训练（F8）")]
    public void OpenTraining()
    {
        if (!Application.isPlaying) return;
        var campaign = FindFirstObjectByType<ChapterFlowController>()?.LoadedCampaign;
        if (campaign == null || !campaign.Cases.TryGetValue("case_teach", out var training)) return;
        if (manager.Find(training.caseId) == null)
            manager.ReceiveBattleCase(training, null, false, out _);
        SelectConversation(training.caseId);
    }
#endif

    private void HandleEscapeKey()
    {
        if (hudView != null && hudView.IsInterpretationModalVisible) { hudView.HideInterpretationModal(); return; }
        if (hudView != null && hudView.IsContextCluePopupVisible) { hudView.HideContextCluePopup(); return; }
        if (hudView != null && hudView.IsExternalLinkPopupVisible) { hudView.HideExternalLinkPopup(); return; }
        if (hudView != null && hudView.IsPilePopupVisible) { hudView.HidePilePopup(); return; }
        if (planMode != PlanMode.Queue)
        {
            materials.Clear();
            planMode = PlanMode.Queue;
            RefreshDraftQueueAndHand();
            return;
        }
        if (draftQueueHandIndices.Count > 0 || drops.Count > 0) { HandleDraftQueueCleared(); return; }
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
            if (planMode == PlanMode.Fuse) HandlePlanAction(0);
            else if (draftQueueHandIndices.Count > 0 || drops.Count > 0 || StateMachine.Context.ReadyForTruth) HandleSendClicked();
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

    private enum PlanMode { Queue = -1, Fuse, Drop, Consume }
    private PlanMode planMode = PlanMode.Queue;
    private readonly List<int> materials = new List<int>(2);
    private readonly List<int> drops = new List<int>(3);
    private int? consumeIndex;

    private DraftQueuePreview PreviewPlan(IReadOnlyList<int> queue)
    {
        var ctx = StateMachine.Context;
        return ctx.UsesFusion ? FusionTurn.Preview(ctx, queue, drops, consumeIndex) : StateMachine.PreviewDraftQueue(queue);
    }

    private bool Queued(FusionRole role)
    {
        var hand = StateMachine.Context.Hand;
        return draftQueueHandIndices.Exists(i => hand[i].Data.fusionRole == role);
    }

    private void HandlePlanAction(int index)
    {
        if (IsPartnerTyping || ActiveConversation?.Mode != ConversationMode.Battle ||
            StateMachine.CurrentPhase != SessionPhase.AgentTurn || !StateMachine.Context.CanPlan) return;
        var ctx = StateMachine.Context;
        if (index == 3)
        {
            ctx.EmpathyStep = ctx.EmpathyStep == 0 ? -1 : ctx.EmpathyStep == -1 ? 1 : 0;
        }
        else
        {
            if (index == 0 && planMode == PlanMode.Fuse && materials.Count == 2)
            {
                int removed = Math.Max(materials[0], materials[1]);
                if (!ctx.TryFuse(materials[0], materials[1])) return;
                // No queued or marked card can be a material. Only the higher index disappears.
                void Shift(List<int> indices)
                {
                    for (int i = 0; i < indices.Count; i++)
                        if (indices[i] > removed) indices[i]--;
                }
                Shift(draftQueueHandIndices);
                Shift(drops);
                if (consumeIndex > removed) consumeIndex--;
                hoveredHandIndex = -1;
            }
            materials.Clear();
            planMode = (int)planMode == index ? PlanMode.Queue : (PlanMode)index;
        }
        RefreshDraftQueueAndHand();
    }

    private bool PickPlanCard(int i)
    {
        var ctx = StateMachine.Context;
        if (!ctx.CanPlan) return true;
        if (draftQueueHandIndices.Contains(i) && planMode == PlanMode.Queue) return false;
        if (materials.Remove(i) || drops.Remove(i)) { RefreshDraftQueueAndHand(); return true; }
        if (consumeIndex == i) { consumeIndex = null; RefreshDraftQueueAndHand(); return true; }
        if (draftQueueHandIndices.Contains(i))
        {
            hudView.ShowHudToast("请先从草稿中撤回这张牌");
            return true;
        }
        switch (planMode)
        {
            case PlanMode.Fuse:
                var role = ctx.Hand[i].Data.fusionRole;
                if (role != FusionRole.Express && role != FusionRole.Space)
                    hudView.ShowHudToast("只有表达和留白可以作为素材");
                else if (materials.Count == 2) hudView.ShowHudToast("点已选素材可取消选择");
                else materials.Add(i);
                break;
            case PlanMode.Drop:
                if (PreviewPlan(draftQueueHandIndices).RemainingTokens <= 0)
                    hudView.ShowHudToast("每弃一张需预留 1 费");
                else drops.Add(i);
                break;
            case PlanMode.Consume:
                consumeIndex = i;
                planMode = PlanMode.Queue;
                break;
            default: return false;
        }
        RefreshDraftQueueAndHand();
        return true;
    }

    private void RenderPlan(SessionContext ctx, DraftQueuePreview p, bool active)
    {
        bool fuse = planMode == PlanMode.Fuse;
        bool listen = Queued(FusionRole.Listen);
        bool empathy = Queued(FusionRole.Empathy);
        bool truth = ctx.ReadyForTruth;
        bool resolving = active && ctx.CanPlan;
        bool onlyDrop = draftQueueHandIndices.Count == 0 && drops.Count > 0;
        string direction = ctx.EmpathyStep == 0 ? "停留" : ctx.EmpathyStep < 0 ? "靠近" : "退远";
        string Names(List<int> list) => string.Join("、", list.ConvertAll(i => $"{i+1}号{ctx.Hand[i].DisplayName}"));
        string title = $"本轮余费 {p.RemainingTokens} / 3    ·    留牌跨轮保留，下轮补至 5 张";
        string detail = "点击手牌排队 · 可免费融合两张基础牌 · 每弃一张花 1 费";
        if (empathy) detail = $"共情将{direction} · 点击「{direction}」切换方向";
        if (drops.Count > 0) detail = $"弃置 {Names(drops)} · 下轮补牌";
        if (listen && consumeIndex.HasValue)
        {
            int i = consumeIndex.Value;
            detail = $"本场移出 {i+1}号{ctx.Hand[i].DisplayName} · 牌组余 {ctx.LiveCards-1} 张" +
                (drops.Count > 0 ? $" · 弃置 {Names(drops)}" : "");
        }
        if (p.PlanError != null) title = p.PlanError;
        if (listen && p.NeedsConsumption && !consumeIndex.HasValue)
            detail = "先点「消耗」，再点要移出的手牌。只有发送时才生效。";
        if (planMode == PlanMode.Drop)
            title = $"选择弃牌 · 再点撤回 · 余 {p.RemainingTokens} 费 · 点「完成」退出选择";
        if (planMode == PlanMode.Consume)
            title = "点选一张余牌，发送后永久移出本场 · 不立即补牌";
        if (fuse)
        {
            title = "免费融合 · 任选两张基础牌 · Esc 取消";
            detail = materials.Count == 0 ? "橙橙 → 倾诉      绿绿 → 倾听      橙绿 → 共情" : $"已选 {Names(materials)}";
            if (materials.Count == 2)
            {
                var card = ctx.PreviewFusion(materials[0], materials[1]);
                if (card != null)
                {
                    title = $"{Names(materials)} → {card.displayName}（发送 {card.tokenCost} 费） · 本场保留";
                    int d = p.PredictedDistance;
                    bool sweet = card.EvaluateFit(d,ctx.MaxDistance,p.PredictedBarrierAfter) == DistanceFitState.SweetSpot;
                    detail = $"{card.effectSummary} · 队尾距离 {d}{(sweet ? " ★契合" : "")}" +
                        (p.RemainingTokens < card.tokenCost ? " · 余费不足，可留牌" : " · 确认后替换素材");
                }
            }
        }
        if (truth)
        {
            title = "距离与心防已归零 · 发送真心不占轮次";
            detail = ctx.CaseConfig.FusionCard(FusionRole.Truth)?.agentLines?[0] ?? "真心已准备好";
        }
        if (ctx.Outcome == SessionOutcome.Completed) { title = "真心已送达"; detail = "本场对话已完成"; }
        hudView.ShowPlan(title, detail, truth ? "发送真心" : onlyDrop ? "仅整理" : "发送",
            new[] { fuse ? materials.Count == 2 ? "确认融合" : "取消" : "融合",
                planMode == PlanMode.Drop ? "完成" : $"弃置 {drops.Count}",
                planMode == PlanMode.Consume ? "取消" : "消耗", empathy ? direction : "方向" },
            new[] { resolving, resolving && !fuse, resolving && listen && !fuse, resolving && empathy && !fuse },
            (int)planMode, fuse ? materials : drops, consumeIndex,
            resolving && !fuse && drops.Count == 0 && draftQueueHandIndices.Count == 0);
    }

    private void HandleMessageClicked(int handIndex)
    {
        if (IsPartnerTyping) return;
        if (ActiveConversation == null || ActiveConversation.Mode != ConversationMode.Battle) return;
        if (StateMachine == null || StateMachine.CurrentPhase != SessionPhase.AgentTurn) return;

        SessionContext ctx = StateMachine.Context;
        if (handIndex < 0 || handIndex >= ctx.Hand.Count || ctx.Hand[handIndex]?.Data == null) return;

        if (ctx.UsesFusion && PickPlanCard(handIndex)) return;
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

        var candidate = new HandCardPreview(ctx, PreviewPlan(draftQueueHandIndices), handIndex);
        if (candidate.Fit == DistanceFitState.Locked)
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
        if (IsPartnerTyping) return;
        ResetInteractionSelection();
        RefreshDraftQueueAndHand();
    }

    private void HandleSendClicked()
    {
        if (IsPartnerTyping || ActiveConversation == null) return;
        if (ActiveConversation.Mode == ConversationMode.StoryChat) { SendSelectedStoryReply(); return; }
        if (ActiveConversation.Mode != ConversationMode.Battle || StateMachine == null || StateMachine.CurrentPhase != SessionPhase.AgentTurn) return;
        var ctx = StateMachine.Context;
        if (planMode == PlanMode.Fuse) return;
        ConversationRecord targetConv = ActiveConversation;
        DraftQueueCommitResult commitRes;
        if (ctx.ReadyForTruth) commitRes = StateMachine.SendTruth();
        else
        {
            var check = PreviewPlan(draftQueueHandIndices);
            if (check == null || !check.CanCommit)
            {
                hudView.ShowHudToast(check?.PlanError ?? "请检查草稿与剩余费用");
                return;
            }
            commitRes = ctx.UsesFusion ? StateMachine.CommitPlan(draftQueueHandIndices, drops, consumeIndex)
                : StateMachine.CommitDraftQueue(draftQueueHandIndices);
        }
        if (!commitRes.Success) return;
        if (commitRes.PacketResults.Count == 0)
        {
            AppendActiveSystemNotice($"整理手牌 · 弃置 {drops.Count} 张");
            ResetInteractionSelection();
            SyncAll();
            return;
        }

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
        // 逐条播放已结算的气泡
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

    private static void PublishDistinctStoryFlags(string convId, params string[] flags)
    {
        if (flags == null || flags.Length == 0) return;
        HashSet<string> emitted = null;
        for (int i = 0; i < flags.Length; i++)
        {
            string f = flags[i];
            if (string.IsNullOrWhiteSpace(f)) continue;
            string clean = f.Trim();
            if (emitted == null) emitted = new HashSet<string>(StringComparer.Ordinal);
            if (emitted.Add(clean))
                GameEventBus.Publish(new StoryFlagEvent(convId, clean));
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
        string nodeExitFlag = node.onExitFlag;

        if (chosen.enterBattleCase != null)
        {
            SetAgentDelivery(targetConv, ChatDeliveryState.Read);
            targetConv.EnterBattleMode(chosen.enterBattleCase, markOpeningAsUnread: false, clearHistory: false);
            if (hudView != null) { hudView.ResetBarSmoothing(); hudView.LoadChatHistory(targetConv.ChatHistory); }
            SyncAll();
            PublishDistinctStoryFlags(convId, nodeExitFlag, chosen.emitFlag);
        }
        else if (!string.IsNullOrWhiteSpace(chosen.nextNodeId))
        {
            string enterFlag = targetConv.AdvanceStoryNodeDeferred(chosen.nextNodeId, out string[] pendingLines, out string terminalExitFlag);
            if (hudView != null) hudView.RefreshStoryReplies(null, -1);

            // 离开当前节点时立即触发本节点的 onExitFlag；目标节点打字结束后再触发目标节点的 onEnterFlag / onExitFlag（无选项时）与选项 emitFlag
            if (!string.IsNullOrWhiteSpace(nodeExitFlag))
                GameEventBus.Publish(new StoryFlagEvent(convId, nodeExitFlag.Trim()));

            Action finishStoryAdvance = () =>
            {
                SyncAll();
                string optionFlag = string.Equals(chosen.emitFlag?.Trim(), nodeExitFlag?.Trim(), StringComparison.Ordinal)
                    ? null
                    : chosen.emitFlag;
                PublishDistinctStoryFlags(convId, enterFlag, optionFlag, terminalExitFlag);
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
            PublishDistinctStoryFlags(convId, nodeExitFlag, chosen.emitFlag);
        }
    }

    private void HandleEndTurnClicked()
    {
        if (IsPartnerTyping || ActiveConversation == null || ActiveConversation.Mode != ConversationMode.Battle) return;
        if (StateMachine == null || StateMachine.CurrentPhase != SessionPhase.AgentTurn) return;

        if (StateMachine.Context.UsesFusion && (!StateMachine.Context.CanPlan ||
            draftQueueHandIndices.Count > 0 || drops.Count > 0 || planMode == PlanMode.Fuse)) return;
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
        hudView.SetFusionLayout(ctx.UsesFusion);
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
        if (ctx.UsesFusion && !Queued(FusionRole.Empathy)) ctx.EmpathyStep = 0;
        if (ctx.UsesFusion && !Queued(FusionRole.Listen))
        {
            consumeIndex = null;
            if (planMode == PlanMode.Consume) planMode = PlanMode.Queue;
        }
        DraftQueuePreview queuePreview = isAgentTurn || ctx.UsesFusion ? PreviewPlan(draftQueueHandIndices) : null;
        hudView.RefreshHand(ctx, queuePreview);
        hudView.RefreshDraftQueue(queuePreview, isAgentTurn, ctx.ReadyForTruth ||
            (planMode != PlanMode.Fuse && queuePreview != null && queuePreview.CanCommit));
        if (ctx.UsesFusion) RenderPlan(ctx, queuePreview, isAgentTurn);
        hudView.RefreshBattleBuffs(ctx.BuildPartnerBuffDescriptors(), ctx.BuildAgentBuffDescriptors(queuePreview));
        RefreshPreviewFromInteraction(queuePreview);
    }

    private void RefreshPreviewFromInteraction(DraftQueuePreview current = null)
    {
        if (hudView == null || ActiveConversation == null || ActiveConversation.Mode != ConversationMode.Battle || StateMachine == null)
            return;

        SessionContext ctx = StateMachine.Context;
        bool isAgentTurn = StateMachine.CurrentPhase == SessionPhase.AgentTurn && !IsPartnerTyping;
        int previewTokenSpend = 0;
        hoveredPreviewDistance = null;

        if (isAgentTurn)
        {
            bool append = planMode == PlanMode.Queue && !ctx.ReadyForTruth &&
                !drops.Contains(hoveredHandIndex) && hoveredHandIndex != consumeIndex && hoveredHandIndex >= 0 && hoveredHandIndex < ctx.Hand.Count &&
                !draftQueueHandIndices.Contains(hoveredHandIndex) && draftQueueHandIndices.Count < DraftQueueResolver.MaxDraftSlots;
            var preview = current;
            if (append)
            {
                hoverQueue.Clear();
                hoverQueue.AddRange(draftQueueHandIndices);
                hoverQueue.Add(hoveredHandIndex);
                preview = PreviewPlan(hoverQueue);
            }
            else if (preview == null && (draftQueueHandIndices.Count > 0 || drops.Count > 0))
                preview = PreviewPlan(draftQueueHandIndices);

            if (preview != null && (preview.Slots.Count > 0 || preview.DropCount > 0) && !(append && preview.HasLockedCard))
            {
                hoveredPreviewDistance = preview.PredictedDistance;
                previewTokenSpend = Mathf.Max(0, ctx.CurrentTokens - preview.RemainingTokens);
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
        materials.Clear();
        drops.Clear();
        consumeIndex = null;
        planMode = PlanMode.Queue;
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
