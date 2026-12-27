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
    private bool isOpeningProtected;
    private string protectionBannerTitle = "对方正在发送开场白…";
    private string protectionBannerDetail = "请先看完开场白，完成后即可出牌操作";
    private string protectionToastText = "对方正在发送开场白，请稍候…";
    private bool IsPartnerTyping => activeTypingCoroutine != null;
    private BattleCardMotion Cards => hudView != null ? hudView.CardMotion : null;
    public bool IsOpeningProtected => isOpeningProtected && IsPartnerTyping;

    private bool GuardOpeningProtection(bool showToast = true)
    {
        if (Cards?.Dealing == true) return true;
        if (!IsOpeningProtected) return false;
        if (showToast && hudView != null)
            hudView.ShowHudToast(protectionToastText);
        return true;
    }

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
        StoryProgress.Changed += OnProgressChanged;
    }

    private void OnDisable()
    {
        GameEventBus.Unsubscribe<ContextClueDrawerRequestedEvent>(HandleContextClueDrawerRequested);
        GameClockService.ClockChanged -= HandleStoryClockChanged;
        StoryProgress.Changed -= OnProgressChanged;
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
        if (mainMenuView != null || bootView != null) return;
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (MainMenuView.GameSettingsOpen)
        {
            if (kb.escapeKey.wasPressedThisFrame) MainMenuView.CloseGameSettings();
            return;
        }

        if (IsTypingInInputField())
        {
            if (kb.escapeKey.wasPressedThisFrame && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);
            return;
        }

        if (kb.f6Key.wasPressedThisFrame)
        {
            hudView?.SetReducedMotion(!BattleCardMotion.Reduced);
            return;
        }

        if (kb.escapeKey.wasPressedThisFrame)
        {
            HandleEscapeKey();
            return;
        }

        if (kb.cKey.wasPressedThisFrame)
        {
            if (GuardOpeningProtection()) return;
            ToggleContextCluePopup();
            return;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (kb.nKey.wasPressedThisFrame)
        {
            if (IsOpeningProtected) return;
            TriggerDemoIncomingMessage();
            return;
        }
#endif

#if UNITY_EDITOR
        if (kb.f8Key.wasPressedThisFrame && !IsPartnerTyping)
        {
            OpenTraining();
            return;
        }
#endif
        if (ActiveConversation == null) return;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (kb.f9Key.wasPressedThisFrame && !IsPartnerTyping && ActiveConversation.Mode == ConversationMode.Battle)
        {
            if (GuardOpeningProtection()) return;
            DebugForceWinCurrentBattle();
            return;
        }
#endif

        if (kb.rKey.wasPressedThisFrame && ActiveConversation.Mode == ConversationMode.Battle)
        {
            if (GuardOpeningProtection()) return;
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

    private MainMenuView mainMenuView;
    private PrologueBootView bootView;

    public void ShowMainMenu(Action onStartGame)
    {
        if (hudView == null || mainMenuView != null) return;
        var canvas = hudView.GetComponentInParent<Canvas>();
        if (canvas == null) return;
        mainMenuView = MainMenuView.Show(canvas.rootCanvas.transform, () =>
        {
            mainMenuView = null;
            onStartGame?.Invoke();
        });
    }

    public void PlayPrologueBoot(StageConfigSO stage)
    {
        var memo = manager.Find("sys_memo");
        if (hudView == null || bootView != null || ActiveConversation != null ||
            memo == null || memo.Mode != ConversationMode.ReadOnly || memo.HasOpenedOnce) return;

        var canvas = hudView.GetComponentInParent<Canvas>();
        if (canvas == null) return;
        bootView = PrologueBootView.Play(canvas.rootCanvas.transform, stage, memo, () =>
        {
            if (this != null && ActiveConversation == null && manager.Find(memo.ConversationId) == memo)
                SelectConversation(memo.ConversationId);
        });
    }

    public void ClearAllConversations()
    {
        if (mainMenuView != null)
        {
            mainMenuView.CloseImmediate();
            mainMenuView = null;
        }
        if (bootView != null)
        {
            bootView.Cancel();
            bootView = null;
        }
        FlushAndCancelTyping(commitPending: false);
        manager.ClearAll();
        if (hudView != null) hudView.HideExternalLinkPopup();
        ResetInteractionSelection();
        if (hudView != null)
        {
            hudView.HidePilePopup();
            hudView.HideTutorialFocus();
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

        if (ActiveConversation != rec && rec.HasPendingStoryLines)
        {
            manager.MoveToTop(rec);
            if (rec.CanDeliverInBackground)
            {
                StartCoroutine(DeliverBackgroundStory(rec));
                return;
            }
            GameEventBus.Publish(new IncomingMessageEvent(rec.ConversationId, isNewConversation: false, isCurrentlyOpen: false));
        }

        if (ActiveConversation == rec)
        {
            ResetInteractionSelection();
            if (hudView != null)
            {
                hudView.ResetBarSmoothing();
                hudView.LoadChatHistory(rec.ChatHistory, true);
            }
            if (rec.Mode == ConversationMode.Battle && rec.HasPendingOpeningLines)
            {
                string[] openingLines = rec.ConsumePendingOpeningLines();
                StartBattleOpeningSequence(rec, openingLines, () =>
                {
                    PublishDistinctStoryFlags(rec.ConversationId, enterFlag, exitFlag);
                    TryTriggerBattleScriptsForTurnStart(rec);
                }, firstPreDelayOverride: 0.25f);
                return;
            }
            if (rec.HasPendingStoryLines)
            {
                PlayPendingStoryOpening(rec, () => PublishDistinctStoryFlags(rec.ConversationId, enterFlag, exitFlag));
                return;
            }
            SyncAll();
            if (rec.Mode == ConversationMode.Battle)
                TryTriggerBattleScriptsForTurnStart(rec);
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
        if (GuardOpeningProtection()) return;
        FlushAndCancelTyping();
        // 补齐当轮消息可能刚刚触发受保护的剧情。
        if (GuardOpeningProtection()) return;
        ConversationRecord rec = manager.Select(conversationId, out bool firstTimeOpened);
        if (rec == null) return;

        ResetInteractionSelection();
        if (hudView != null)
        {
            hudView.HidePilePopup();
            hudView.HideTutorialFocus();
            hudView.ResetBarSmoothing();
            hudView.LoadChatHistory(rec.ChatHistory);
        }

        if (rec.Mode == ConversationMode.Battle && rec.HasPendingOpeningLines)
        {
            string[] openingLines = rec.ConsumePendingOpeningLines();
            StartBattleOpeningSequence(
                rec,
                openingLines,
                () =>
                {
                    GameEventBus.Publish(new ConversationOpenedEvent(rec.ConversationId, rec.Mode, firstTimeOpened));
                    TryTriggerBattleScriptsForTurnStart(rec);
                },
                firstPreDelayOverride: 0.25f);
            return;
        }

        if (rec.HasPendingStoryLines)
        {
            PlayPendingStoryOpening(rec, () =>
                GameEventBus.Publish(new ConversationOpenedEvent(rec.ConversationId, rec.Mode, firstTimeOpened)));
            return;
        }

        SyncAll();
        GameEventBus.Publish(new ConversationOpenedEvent(rec.ConversationId, rec.Mode, firstTimeOpened));
        if (rec.Mode == ConversationMode.Battle && firstTimeOpened)
            TryTriggerBattleScriptsForTurnStart(rec);
    }

    // 只接收无需玩家答复的来信。切换窗口不会中断它，也不会占用前台输入状态。
    private IEnumerator DeliverBackgroundStory(ConversationRecord rec)
    {
        var story = rec.StoryConfig;
        var lines = rec.ConsumePendingStoryOpening(out var enterFlag, out var exitFlag, out _, out var hint);
        rec.FinalizePendingStoryReadOnly(hint);
        for (int i = 0; i < lines.Length; i++)
        {
            bool timed = ChatMarkupHelper.TryExtractDelay(lines[i], out var plain, out var delay);
            if (!timed) delay = i == 0 ? 0f : multiLinePauseSeconds + ComputeTypingDuration(plain);
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
            if (!isActiveAndEnabled || manager.Find(rec.ConversationId) != rec ||
                rec.Mode != ConversationMode.ReadOnly || rec.StoryConfig != story) yield break;

            DeliverScriptLine(rec, rec.DisplayName, lines[i]);
            if (!plain.StartsWith("[[recall:", StringComparison.Ordinal))
                GameEventBus.Publish(new IncomingMessageEvent(rec.ConversationId, false, ActiveConversation == rec));
        }
        PublishDistinctStoryFlags(rec.ConversationId, enterFlag, exitFlag);
    }

    private void PlayPendingStoryOpening(ConversationRecord rec, Action onAfterFinished = null)
    {
        if (rec == null || !rec.HasPendingStoryLines) return;
        string[] storyLines = rec.ConsumePendingStoryOpening(
            out string storyEnterFlag,
            out string storyTerminalExitFlag,
            out bool becomesReadOnly,
            out string readOnlyHint);

        StartTypingSequence(
            rec,
            rec.DisplayName,
            storyLines,
            () =>
            {
                if (becomesReadOnly)
                    rec.FinalizePendingStoryReadOnly(readOnlyHint);
                SyncAll();
                PublishDistinctStoryFlags(rec.ConversationId, storyEnterFlag, storyTerminalExitFlag);
                onAfterFinished?.Invoke();
            },
            firstPreDelayOverride: 0.20f);
        SyncAll();
    }

    public void DeselectConversation()
    {
        if (GuardOpeningProtection()) return;
        FlushAndCancelTyping();
        // 补齐当轮消息可能刚刚触发受保护的剧情。
        if (GuardOpeningProtection()) return;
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
        if (GuardOpeningProtection()) return;
        if (ActiveConversation == null || ActiveConversation.Mode != ConversationMode.Battle) return;

        FlushAndCancelTyping(commitPending: false);
        ResetInteractionSelection();
        ActiveConversation.EnterBattleMode(ActiveConversation.CaseConfig, markOpeningAsUnread: false, clearHistory: true, deferOpeningLines: true);

        if (hudView != null)
        {
            hudView.HidePilePopup();
            hudView.HideTutorialFocus();
            hudView.ShowEndOverlay(false, "", "", true);
            hudView.ResetBarSmoothing();
            hudView.LoadChatHistory(ActiveConversation.ChatHistory);
        }

        if (ActiveConversation.HasPendingOpeningLines)
        {
            string[] openingLines = ActiveConversation.ConsumePendingOpeningLines();
            StartBattleOpeningSequence(ActiveConversation, openingLines, () => TryTriggerBattleScriptsForTurnStart(ActiveConversation), firstPreDelayOverride: 0.25f);
            return;
        }

        SyncAll();
        TryTriggerBattleScriptsForTurnStart(ActiveConversation);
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
        if (GuardOpeningProtection()) return;
        if (hudView != null && hudView.IsTutorialFocusActive) { hudView.HideTutorialFocus(); return; }
        if (IsPartnerTyping && Cards?.Busy == true) return;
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
        if (GuardOpeningProtection()) return;
        ToggleContextCluePopup();
    }

    private void HandleContextClueDrawerRequested(ContextClueDrawerRequestedEvent evt)
    {
        if (GuardOpeningProtection()) return;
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
        ClearTutorialFocusIfMatches("ClueButton");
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

    private void OnProgressChanged(string key)
    {
        var node = ActiveConversation?.CurrentStoryNode;
        if (IsPartnerTyping || node?.replyOptions == null || !node.replyOptions.Exists(o => o?.requiresKey == key)) return;
        selectedStoryReplyIndex = -1;
        SyncAll();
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
        ClearTutorialFocusIfMatches("StoryReplies");
        if (ActiveConversation == null || ActiveConversation.Mode != ConversationMode.StoryChat) return;
        var options = ActiveConversation.VisibleReplies;
        if (options == null || optionIndex < 0 || optionIndex >= options.Count) return;
        SelectStoryReply(selectedStoryReplyIndex == optionIndex ? -1 : optionIndex);
    }

    private void SelectStoryReply(int optionIndex)
    {
        selectedStoryReplyIndex = optionIndex;
        if (hudView != null) hudView.SetSelectedStoryReplyIndex(selectedStoryReplyIndex);
    }

    private void HandleMessageHoverChanged(int handIndex, bool hovering)
    {
        if (IsPartnerTyping || Cards?.Busy == true) return;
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
        if (GuardOpeningProtection()) return;
        if (IsPartnerTyping || ActiveConversation?.Mode != ConversationMode.Battle ||
            StateMachine.CurrentPhase != SessionPhase.AgentTurn || !StateMachine.Context.CanPlan) return;
        ClearTutorialFocusIfStartsWith("Plan");
        var ctx = StateMachine.Context;
        int fusionLeft = -1;
        CardTransfers fusion = null;
        string fusedCardId = null;
        PlanMode prevMode = planMode;
        if (index == 3)
        {
            ctx.EmpathyStep = ctx.EmpathyStep == 0 ? -1 : ctx.EmpathyStep == -1 ? 1 : 0;
        }
        else
        {
            if (index == 0 && planMode == PlanMode.Fuse && materials.Count == 2)
            {
                int keepIdx = Math.Min(materials[0], materials[1]);
                int removed = Math.Max(materials[0], materials[1]);
                if (Cards != null) fusion = ctx.BeginTransfers();
                try { if (!ctx.TryFuse(materials[0], materials[1])) return; }
                finally { ctx.EndTransfers(); }
                fusionLeft = keepIdx;
                fusedCardId = keepIdx >= 0 && keepIdx < ctx.Hand.Count ? ctx.Hand[keepIdx]?.Data?.id : null;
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
        if (fusionLeft >= 0)
        {
            var conv = ActiveConversation;
            var animation = Cards?.Fuse(ctx, fusion, PreviewPlan(draftQueueHandIndices));
            PlayCardAction(animation, () =>
            {
                RefreshDraftQueueAndHand();
                TryTriggerBattleScript(conv, BattleScriptTrigger.OnFused, ctx.CurrentContextTurn, fusedCardId);
            });
            return;
        }
        RefreshDraftQueueAndHand();
        if (planMode == PlanMode.Fuse && prevMode != PlanMode.Fuse)
            TryTriggerBattleScript(ActiveConversation, BattleScriptTrigger.OnPlanModeFuse, ctx.CurrentContextTurn, null);
        else if (planMode == PlanMode.Drop && prevMode != PlanMode.Drop)
            TryTriggerBattleScript(ActiveConversation, BattleScriptTrigger.OnPlanModeDrop, ctx.CurrentContextTurn, null);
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
                if (ctx.MaxDiscardPerTurn > 0 && drops.Count >= ctx.MaxDiscardPerTurn)
                    hudView.ShowHudToast($"本轮最多弃置 {ctx.MaxDiscardPerTurn} 张手牌");
                else if (PreviewPlan(draftQueueHandIndices).RemainingTokens < ctx.NextDropCost(drops.Count))
                    hudView.ShowHudToast($"再弃一张需预留 {ctx.NextDropCost(drops.Count)} 费");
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
        string drawRuleHint = ctx.RefillHandToLimit
            ? (ctx.EffectiveHandLimit > 0 ? $"留牌跨轮保留，下轮补至 {ctx.EffectiveHandLimit} 张" : $"留牌跨轮保留，下轮补至 {ctx.HandDrawCount} 张")
            : (ctx.DiscardHandOnEndTurn ? $"回合末弃光手牌，下轮抽 {ctx.HandDrawCount} 张" : $"留牌跨轮保留，下轮抽 {ctx.HandDrawCount} 张");
        string dropCostHint = ctx.DiscardTokenCost == 0 ? "弃牌免费" : $"每弃一张花 {ctx.DiscardTokenCost} 费";
        if (ctx.FirstDropSaving > 0) dropCostHint = $"首张弃牌省 {ctx.FirstDropSaving} 费";
        string title = $"预计余费 {p.RemainingTokens} / {ctx.MaxTokens}    ·    {drawRuleHint}";
        string detail = $"点击手牌排队 · 可免费融合两张基础牌 · {dropCostHint}";
        if (ctx.NoiseIndex >= 0)
            title = $"预计余费 {p.RemainingTokens} / {ctx.MaxTokens} · " +
                (listen ? "倾听已入队，本轮可化解顾虑" : "妈妈还想叮嘱几句 · 发送倾听可避免顾虑");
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
                    title = $"{Names(materials)} → {card.displayName}（发送 {card.tokenCost} 费） · 牌组 {ctx.LiveCards} → {ctx.LiveCards - 1} 张";
                    int d = p.PredictedDistance;
                    bool sweet = card.EvaluateFit(d,ctx.MaxDistance,p.PredictedBarrierAfter) == DistanceFitState.SweetSpot;
                    detail = $"{card.effectSummary} · 队尾距离 {d}{(sweet ? " ★契合" : "")}" +
                        (p.RemainingTokens < card.tokenCost ? " · 余费不足，可留牌" : " · 确认后替换素材");
                    // 两张一费牌全用掉时，余下的一费可能只能用来整理手牌。
                    if (card.tokenCost > 1 && ctx.Hand.Count > 2)
                    {
                        bool keepsCheapCard = false;
                        for (int i = 0; i < ctx.Hand.Count; i++)
                        {
                            if (materials.Contains(i) || ctx.Hand[i].Data.tokenCost != 1) continue;
                            keepsCheapCard = true;
                            break;
                        }
                        if (!keepsCheapCard) detail = $"{card.effectSummary} · 融合后手里没有 1 费牌了";
                    }
                }
            }
        }
        if (truth)
        {
            title = "距离与心防已归零 · 发送真心不占轮次";
            var truthCard = ctx.CaseConfig.FusionCard(FusionRole.Truth);
            var lines = ctx.CaseConfig.ResolveAgentLines(truthCard);
            detail = (lines == null ? null : Array.Find(lines, line => !string.IsNullOrEmpty(line)))
                ?? truthCard?.displayName ?? "真心已准备好";
            ChatMarkupHelper.TryExtractSystem(detail, out var truthText);
            hudView.ShowTruthLine(truthText);
            detail = "准备好后，点击「发送真心」。";
        }
        if (ctx.Outcome == SessionOutcome.Completed) { title = "真心已送达"; detail = "本场对话已完成"; }
        if (IsOpeningProtected)
        {
            title = protectionBannerTitle;
            detail = protectionBannerDetail;
        }
        hudView.SetTruthMode(truth || ctx.Outcome == SessionOutcome.Completed);
        hudView.ShowPlan(title, detail, truth ? "发送真心" : onlyDrop ? "仅整理" : "发送",
            new[] { fuse ? materials.Count == 2 ? "确认融合" : "取消" : "融合",
                planMode == PlanMode.Drop ? "完成" : $"弃置 {drops.Count}",
                planMode == PlanMode.Consume ? "取消" : "消耗", empathy ? direction : "方向" },
            new[] { resolving, resolving && !fuse, resolving && listen && p.NeedsConsumption && !fuse, resolving && empathy && !fuse },
            (int)planMode, drops, materials, consumeIndex,
            resolving && !fuse && drops.Count == 0 && draftQueueHandIndices.Count == 0);
    }

    private void HandleMessageClicked(int handIndex)
    {
        if (GuardOpeningProtection()) return;
        if (IsPartnerTyping) return;
        ClearTutorialFocusIfStartsWith("Hand");
        if (ActiveConversation == null || ActiveConversation.Mode != ConversationMode.Battle) return;
        if (StateMachine == null || StateMachine.CurrentPhase != SessionPhase.AgentTurn) return;

        SessionContext ctx = StateMachine.Context;
        if (handIndex < 0 || handIndex >= ctx.Hand.Count || ctx.Hand[handIndex]?.Data == null) return;

        if (ctx.UsesFusion && PickPlanCard(handIndex)) return;
        if (ctx.UsesFusion && ctx.Hand[handIndex].Data.color == CardColor.Gray)
        {
            hudView.ShowHudToast("顾虑不能发送 · 选择「弃置」或用「倾听」消耗它");
            return;
        }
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

        string queuedCardId = ctx.Hand[handIndex].Data.id;
        draftQueueHandIndices.Add(handIndex);
        RefreshDraftQueueAndHand();
        TryTriggerBattleScript(ActiveConversation, BattleScriptTrigger.OnCardQueued, ctx.CurrentContextTurn, queuedCardId);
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

    // 与逐句发送共用取消路径，切会话时直接完成本次显示，重开时丢弃旧显示。
    private void PlayCardAction(IEnumerator motion, Action finished)
    {
        if (motion == null) { finished(); return; }
        flushPendingTypingAction = finished;
        activeTypingCoroutine = StartCoroutine(RunCardAction(motion, finished));
    }

    private IEnumerator RunCardAction(IEnumerator motion, Action finished)
    {
        yield return motion;
        activeTypingCoroutine = null;
        flushPendingTypingAction = null;
        finished();
    }

    private IEnumerator FinishCardTurn(SessionContext ctx)
    {
        yield return Cards.FinishTurn(ctx);
        if (ctx.Outcome == SessionOutcome.Failed) yield return hudView.PauseBeforeFailure();
    }

    private void HandleSendClicked()
    {
        if (GuardOpeningProtection()) return;
        if (IsPartnerTyping || ActiveConversation == null) return;
        if (hudView != null) hudView.HideTutorialFocus();
        if (ActiveConversation.Mode == ConversationMode.StoryChat) { SendSelectedStoryReply(); return; }
        if (ActiveConversation.Mode != ConversationMode.Battle || StateMachine == null || StateMachine.CurrentPhase != SessionPhase.AgentTurn) return;
        var ctx = StateMachine.Context;
        if (planMode == PlanMode.Fuse) return;
        ConversationRecord targetConv = ActiveConversation;
        int committedTurn = ctx.CurrentContextTurn;
        CardTransfers changes = null;
        DraftQueueCommitResult commitRes;
        if (ctx.ReadyForTruth)
        {
            commitRes = StateMachine.SendTruth();
            if (commitRes.Success) hudView?.PlayCardSound(1);
        }
        else
        {
            var check = PreviewPlan(draftQueueHandIndices);
            if (check == null || !check.CanCommit)
            {
                hudView.ShowHudToast(check?.PlanError ?? "请检查草稿与剩余费用");
                return;
            }
            if (Cards != null) changes = ctx.BeginTransfers();
            try
            {
                commitRes = ctx.UsesFusion ? StateMachine.CommitPlan(draftQueueHandIndices, drops, consumeIndex)
                    : StateMachine.CommitDraftQueue(draftQueueHandIndices);
            }
            finally { ctx.EndTransfers(); }
        }
        if (!commitRes.Success) return;
        if (commitRes.PacketResults.Count == 0)
        {
            AppendActiveSystemNotice("整理手牌 · " + commitRes.Summary);
            if (!string.IsNullOrEmpty(commitRes.PartnerTurnResult?.Reply))
            {
                StartDraftCommitSequence(targetConv, commitRes, ctx.Outcome == SessionOutcome.Ongoing,
                    ctx.CurrentContextTurn, committedTurn, changes);
                return;
            }
            ResetInteractionSelection();
            if (changes != null) Cards.BeginTurn(changes);
            PlayCardAction(changes != null ? FinishCardTurn(ctx) : null, () =>
            {
                SyncAll();
                TriggerPostTurnBattleScripts(targetConv, committedTurn, null, false, ctx.ReadyForTruth, ctx.Outcome == SessionOutcome.Ongoing, ctx.CurrentContextTurn);
            });
            return;
        }

        ResetInteractionSelection();
        if (hudView != null && changes == null)
            hudView.RefreshDraftQueue(null, isInteractable: false, canCommitNow: false);

        int nextTurn = StateMachine.Context.CurrentContextTurn;
        bool isOngoing = StateMachine.Context.Outcome == SessionOutcome.Ongoing;

        StartDraftCommitSequence(targetConv, commitRes, isOngoing, nextTurn, committedTurn, changes);
    }

    private void StartDraftCommitSequence(
        ConversationRecord targetConv,
        DraftQueueCommitResult commitRes,
        bool isOngoingAfterPartner,
        int nextTurnNumber,
        int committedTurnNumber,
        CardTransfers changes)
    {
        FlushAndCancelTyping();
        if (changes != null)
        {
            Cards.BeginTurn(changes);
        }

        var playbackContext = targetConv.StateMachine.Context;
        // 切会话时，当前包可能已经显示了发言或结算，还在等对方回复。
        int agentsDelivered = 0;
        int summariesDelivered = 0;
        int packetsDelivered = 0;
        bool partnerTurnDelivered = false;

        Action finishAll = () =>
        {
            if (targetConv.StateMachine?.Context != playbackContext || (changes != null && !changes.Matches(playbackContext))) return;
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

            if (ActiveConversation == targetConv && targetConv.Mode == ConversationMode.Battle && targetConv.StateMachine != null)
            {
                List<string> sentCardIds = new List<string>();
                for (int i = 0; i < commitRes.PacketResults.Count; i++)
                {
                    var sentList = commitRes.PacketResults[i].SentMessages;
                    if (sentList == null) continue;
                    for (int k = 0; k < sentList.Count; k++)
                        if (sentList[k]?.Data != null) sentCardIds.Add(sentList[k].Data.id);
                }
                TriggerPostTurnBattleScripts(
                    targetConv,
                    committedTurnNumber,
                    sentCardIds,
                    commitRes.ZeroBarrierJustUnlocked,
                    targetConv.StateMachine.Context.ReadyForTruth,
                    isOngoingAfterPartner,
                    nextTurnNumber);
            }
        };

        flushPendingTypingAction = () =>
        {
            for (int i = packetsDelivered; i < commitRes.PacketResults.Count; i++)
            {
                DraftPacketExecutionResult pkt = commitRes.PacketResults[i];
                if (i < agentsDelivered)
                    SetAgentDelivery(targetConv, ChatDeliveryState.Read);
                else if (!string.IsNullOrWhiteSpace(pkt.CombinedAgentLine))
                    AppendChatToRecord(targetConv, ChatSenderRole.Agent, "AGENT", pkt.CombinedAgentLine, ChatDeliveryState.Read);
                if (i >= summariesDelivered && !string.IsNullOrWhiteSpace(pkt.Summary))
                    AppendChatToRecord(targetConv, ChatSenderRole.System, string.Empty, pkt.Summary);
                if (!string.IsNullOrWhiteSpace(pkt.PartnerReplyLine))
                    AppendChatToRecord(targetConv, ChatSenderRole.Partner, targetConv.DisplayName, pkt.PartnerReplyLine);
            }
            packetsDelivered = commitRes.PacketResults.Count;

            if (!partnerTurnDelivered && commitRes.PartnerTurnResult != null)
            {
                PartnerTurnResult pr = commitRes.PartnerTurnResult;
                string intentReply = pr.Reply;
                if (!string.IsNullOrWhiteSpace(intentReply))
                    AppendChatToRecord(targetConv, ChatSenderRole.Partner, targetConv.DisplayName, intentReply);
                if (!string.IsNullOrWhiteSpace(pr.Summary))
                    AppendChatToRecord(targetConv, ChatSenderRole.System, string.Empty, pr.Summary);
                partnerTurnDelivered = true;
            }
            if (commitRes.PartnerTurnResult != null && isOngoingAfterPartner)
                AppendChatToRecord(targetConv, ChatSenderRole.System, string.Empty, $"—— 第 {nextTurnNumber} 轮上下文开始 ——");

            finishAll();
        };

        activeTypingCoroutine = StartCoroutine(RunDraftCommitRoutine(
            targetConv,
            commitRes,
            changes != null ? Cards : null,
            isOngoingAfterPartner,
            nextTurnNumber,
            val => agentsDelivered = val,
            val => summariesDelivered = val,
            val => packetsDelivered = val,
            () => partnerTurnDelivered = true,
            finishAll));
    }

    private IEnumerator RunDraftCommitRoutine(
        ConversationRecord targetConv,
        DraftQueueCommitResult commitRes,
        BattleCardMotion motion,
        bool isOngoingAfterPartner,
        int nextTurnNumber,
        Action<int> setAgentsDelivered,
        Action<int> setSummariesDelivered,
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
                setAgentsDelivered(i + 1);
                if (motion != null && pkt.SentMessages.Count > 0)
                    yield return motion.Send(i, pkt.SentMessages[0], () => SetAgentDelivery(targetConv, ChatDeliveryState.Delivered));
                else
                {
                    yield return new WaitForSecondsRealtime(0.16f);
                    SetAgentDelivery(targetConv, ChatDeliveryState.Delivered);
                    yield return new WaitForSecondsRealtime(0.16f);
                }
                SetAgentDelivery(targetConv, ChatDeliveryState.Read);
            }

            motion?.Read(targetConv.StateMachine.Context, pkt);
            if (!string.IsNullOrWhiteSpace(pkt.Summary))
                AppendChatToRecord(targetConv, ChatSenderRole.System, string.Empty, pkt.Summary);

            setSummariesDelivered(i + 1);
            bool shouldPlayPacketReply = !string.IsNullOrWhiteSpace(pkt.PartnerReplyLine);
            if (shouldPlayPacketReply)
            {
                yield return RunSinglePartnerTypingLine(targetConv, targetConv.DisplayName, pkt.PartnerReplyLine,
                    0.32f, pkt.TriggeredComplete && targetConv.StateMachine.Context.UsesFusion);
            }

            setPacketsDelivered(i + 1);
            if (i + 1 < commitRes.PacketResults.Count)
                yield return new WaitForSecondsRealtime(0.24f);
        }

        // 2. 自动进入对方回应轮演出（单回合仅发送一次）
        if (commitRes.PartnerTurnResult != null)
        {
            PartnerTurnResult pr = commitRes.PartnerTurnResult;
            string intentReply = pr.Reply;
            if (!string.IsNullOrWhiteSpace(intentReply))
            {
                yield return RunSinglePartnerTypingLine(targetConv, targetConv.DisplayName, intentReply, 0.42f);
            }
            if (!string.IsNullOrWhiteSpace(pr.Summary))
                AppendChatToRecord(targetConv, ChatSenderRole.System, string.Empty, pr.Summary);
            markPartnerTurnDelivered();
        }

        if (motion != null) yield return FinishCardTurn(targetConv.StateMachine.Context);
        if (commitRes.PartnerTurnResult != null && isOngoingAfterPartner)
            AppendChatToRecord(targetConv, ChatSenderRole.System, string.Empty, $"—— 第 {nextTurnNumber} 轮上下文开始 ——");
        activeTypingCoroutine = null;
        flushPendingTypingAction = null;
        if (hudView != null) hudView.SetPartnerTyping(false);
        onComplete?.Invoke();
    }

    private IEnumerator RunSinglePartnerTypingLine(ConversationRecord targetConv, string senderName, string rawLine, float preWait, bool finalReply = false)
    {
        bool hasCustomDelay = ChatMarkupHelper.TryExtractDelay(rawLine, out string lineAfterDelay, out float customDelay);
        float waitSeconds = hasCustomDelay ? customDelay : preWait;
        if (waitSeconds > 0f)
            yield return new WaitForSecondsRealtime(waitSeconds);

        ChatMarkupHelper.TryExtractHesitation(lineAfterDelay, out string cleanLine, out int hesitateCount, out float hesitateDuration, out float customPause);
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
        if (finalReply && hudView != null)
        {
            // 淡出占用原回复的最后一段，不延后章节切换。
            float fade = BattleCardMotion.Reduced ? .06f : .16f;
            yield return new WaitForSecondsRealtime(Mathf.Max(0, duration-fade));
            yield return hudView.FadeBattleControls();
        }
        else yield return new WaitForSecondsRealtime(duration);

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
        var options = targetConv.VisibleReplies;
        if (node == null || options == null || selectedStoryReplyIndex < 0 || selectedStoryReplyIndex >= options.Count) return;

        StoryReplyOption chosen = options[selectedStoryReplyIndex];
        selectedStoryReplyIndex = -1;
        if (chosen == null) return;

        AppendChatToRecord(targetConv, ChatSenderRole.Agent, "AGENT", chosen.replyText, ChatDeliveryState.Sending);
        string convId = targetConv.ConversationId;
        string nodeExitFlag = node.onExitFlag;

        if (chosen.enterBattleCase != null)
        {
            targetConv.EnterBattleMode(chosen.enterBattleCase, markOpeningAsUnread: false, clearHistory: false, deferOpeningLines: true);
            if (hudView != null) { hudView.ResetBarSmoothing(); hudView.LoadChatHistory(targetConv.ChatHistory, true); }
            if (targetConv.HasPendingOpeningLines)
            {
                string[] openingLines = targetConv.ConsumePendingOpeningLines();
                StartBattleOpeningSequence(
                    targetConv,
                    openingLines,
                    () =>
                    {
                        PublishDistinctStoryFlags(convId, nodeExitFlag, chosen.emitFlag);
                        TryTriggerBattleScriptsForTurnStart(targetConv);
                    },
                    ComputeReadDelay(chosen.replyText),
                    transitionAgentDelivery: true);
            }
            else
            {
                SetAgentDelivery(targetConv, ChatDeliveryState.Read);
                SyncAll();
                PublishDistinctStoryFlags(convId, nodeExitFlag, chosen.emitFlag);
                TryTriggerBattleScriptsForTurnStart(targetConv);
            }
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
        if (GuardOpeningProtection()) return;
        if (IsPartnerTyping || ActiveConversation == null || ActiveConversation.Mode != ConversationMode.Battle) return;
        if (hudView != null) hudView.HideTutorialFocus();
        if (StateMachine == null || StateMachine.CurrentPhase != SessionPhase.AgentTurn) return;

        if (StateMachine.Context.UsesFusion && (!StateMachine.Context.CanPlan ||
            draftQueueHandIndices.Count > 0 || drops.Count > 0 || planMode == PlanMode.Fuse)) return;
        ConversationRecord targetConv = ActiveConversation;
        ResetInteractionSelection();
        var ctx = StateMachine.Context;
        int committedTurn = ctx.CurrentContextTurn;
        var changes = Cards != null ? ctx.BeginTransfers() : null;
        PartnerTurnResult partnerRes;
        try { partnerRes = StateMachine.EndAgentTurn(); }
        finally { ctx.EndTransfers(); }

        string reply = partnerRes?.Reply;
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
            if (ActiveConversation == targetConv && isOngoing)
                TryTriggerBattleScriptsForTurnStart(targetConv);
        };

        if (changes != null && !string.IsNullOrEmpty(reply))
        {
            // 有回应的跳过也沿用逐句取消路径，回复后再展示真实补牌。
            StartDraftCommitSequence(targetConv, new DraftQueueCommitResult {
                Success = true, PartnerTurnResult = partnerRes
            }, isOngoing, nextTurn, committedTurn, changes);
        }
        else if (!string.IsNullOrEmpty(reply))
        {
            if (hudView != null) hudView.SetSelectedHandIndex(-1, false);
            StartTypingSequence(targetConv, targetConv.DisplayName, new[] { reply }, finishPartnerTurn);
        }
        else if (changes != null && (changes.Steps.Count > 0 || ctx.Outcome == SessionOutcome.Failed))
        {
            Cards.BeginTurn(changes);
            PlayCardAction(FinishCardTurn(ctx), finishPartnerTurn);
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
        if (GuardOpeningProtection()) return;
        if (hudView == null || ActiveConversation == null || ActiveConversation.Mode != ConversationMode.Battle || StateMachine == null) return;
        ClearTutorialFocusIfMatches("DrawPile");
        ClearTutorialFocusIfMatches("DiscardPile");
        ClearTutorialFocusIfMatches("ExhaustPile");
        hudView.OpenPile(pileKind, StateMachine.Context, Cards?.Display);
    }

    private void SyncAll()
    {
        if (hudView == null) return;
        hudView.RefreshConversationList(manager.Conversations, manager.ActiveConversationId);

        if (ActiveConversation == null) { hudView.SetRightChatVisible(false); return; }
        if (Cards?.Busy == true && Cards.Display?.Matches(StateMachine?.Context) == true) return;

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
            IReadOnlyList<StoryReplyOption> options = IsPartnerTyping ? null : ActiveConversation.VisibleReplies;
            if (options == null || selectedStoryReplyIndex >= options.Count) selectedStoryReplyIndex = -1;
            hudView.RefreshStoryReplies(options, selectedStoryReplyIndex);
            hudView.ShowEndOverlay(false, "", "", true);
            return;
        }

        if (StateMachine == null || StateMachine.Context.CaseConfig == null) return;
        SessionContext ctx = StateMachine.Context;
        bool isAgentTurn = StateMachine.CurrentPhase == SessionPhase.AgentTurn && !IsPartnerTyping;

        hudView.RefreshHeaderForMode(ActiveConversation.DisplayName, ConversationMode.Battle, StateMachine.CurrentPhase, ctx.CurrentContextTurn, ctx.MaxContextTurns, ActiveConversation.Avatar, ctx.ContextTurnReduction);
        hudView.RefreshBarrierAndIntent(ctx.CurrentBarrier, ctx.MaxBarrier, ctx.CurrentIntent, ctx.MaxDistance);
        hudView.SetFusionLayout(ctx.UsesFusion);
        hudView.RefreshActionBar(ctx.CurrentStability, ctx.MaxStability, ctx.CurrentTokens, ctx.MaxTokens, ctx.DrawPile.Count, ctx.DiscardPile.Count, ctx.ExhaustPile.Count, isAgentTurn);

        // 教学对白只临时锁住输入。仍在玩家轮时保留刚排入的草稿。
        for (int i = draftQueueHandIndices.Count - 1; i >= 0; i--)
        {
            if (StateMachine.CurrentPhase != SessionPhase.AgentTurn || draftQueueHandIndices[i] < 0 || draftQueueHandIndices[i] >= ctx.Hand.Count)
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
        hudView.RefreshHand(ctx, queuePreview, isAgentTurn);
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

        hudView.PreviewPlanLanding(ctx, previewTokenSpend, hoveredPreviewDistance);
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
        if (role == ChatSenderRole.Agent) senderName = rec.AgentName;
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
            if (role == ChatSenderRole.Partner)
                ApplyTutorialFocusFromLine(content);
        }
    }

    private void ApplyTutorialFocusFromLine(string rawLine)
    {
        if (hudView == null || string.IsNullOrEmpty(rawLine)) return;
        if (!ChatMarkupHelper.TryExtractFocus(rawLine, out _, out ChatMarkupHelper.FocusDirective dir)) return;
        if (dir.IsClear)
            hudView.HideTutorialFocus();
        else
            hudView.ShowTutorialFocus(dir.TargetKey, dir.Caption, dir.LockOutside);
    }

    private void ClearTutorialFocusIfMatches(string targetKey)
    {
        if (hudView != null && hudView.IsTutorialFocusActive &&
            string.Equals(hudView.ActiveTutorialFocusKey, targetKey, StringComparison.OrdinalIgnoreCase))
        {
            hudView.HideTutorialFocus();
        }
    }

    private void ClearTutorialFocusIfStartsWith(string prefix)
    {
        if (hudView != null && hudView.IsTutorialFocusActive &&
            hudView.ActiveTutorialFocusKey.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            hudView.HideTutorialFocus();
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

    private void TryTriggerBattleScriptsForTurnStart(ConversationRecord conv)
    {
        if (conv == null || conv.Mode != ConversationMode.Battle || conv.StateMachine == null) return;
        if (ActiveConversation != conv || IsPartnerTyping) return;
        SessionContext ctx = conv.StateMachine.Context;
        if (ctx.Outcome != SessionOutcome.Ongoing) return;
        TryTriggerBattleScript(conv, BattleScriptTrigger.OnTurnStart, ctx.CurrentContextTurn, null);
    }

    private void TryTriggerBattleScript(ConversationRecord conv, BattleScriptTrigger trigger, int turnNumber, string cardId)
    {
        List<BattleScriptRule> matched = CollectMatchingBattleScripts(conv, trigger, turnNumber,
            string.IsNullOrEmpty(cardId) ? null : new List<string> { cardId });
        if (matched.Count > 0)
            PlayBattleScriptRules(conv, matched, 0);
    }

    private void TriggerPostTurnBattleScripts(
        ConversationRecord conv,
        int committedTurn,
        List<string> sentCardIds,
        bool barrierJustZero,
        bool readyForTruth,
        bool isOngoingAfterPartner,
        int nextTurnNumber)
    {
        if (conv == null || ActiveConversation != conv || IsPartnerTyping || !isOngoingAfterPartner) return;
        List<BattleScriptRule> queue = new List<BattleScriptRule>();
        queue.AddRange(CollectMatchingBattleScripts(conv, BattleScriptTrigger.OnTurnCommitted, committedTurn, sentCardIds));
        if (barrierJustZero)
            queue.AddRange(CollectMatchingBattleScripts(conv, BattleScriptTrigger.OnBarrierZero, committedTurn, sentCardIds));
        if (readyForTruth)
            queue.AddRange(CollectMatchingBattleScripts(conv, BattleScriptTrigger.OnReadyForTruth, nextTurnNumber, sentCardIds));
        if (!readyForTruth && nextTurnNumber > 0)
            queue.AddRange(CollectMatchingBattleScripts(conv, BattleScriptTrigger.OnTurnStart, nextTurnNumber, null));

        if (queue.Count > 0)
            PlayBattleScriptRules(conv, queue, 0);
    }

    private static List<BattleScriptRule> CollectMatchingBattleScripts(
        ConversationRecord conv,
        BattleScriptTrigger trigger,
        int turnNumber,
        List<string> cardIds)
    {
        List<BattleScriptRule> result = new List<BattleScriptRule>();
        if (conv == null || conv.CaseConfig == null || conv.CaseConfig.battleScripts == null) return result;

        List<BattleScriptRule> scripts = conv.CaseConfig.battleScripts;
        for (int i = 0; i < scripts.Count; i++)
        {
            BattleScriptRule rule = scripts[i];
            if (rule == null || rule.trigger != trigger || rule.lines == null || rule.lines.Length == 0) continue;
            if (rule.triggerOnce && conv.HasTriggeredBattleScript(i)) continue;
            if (rule.turnNumber > 0 && turnNumber > 0 && rule.turnNumber != turnNumber) continue;
            if (!string.IsNullOrWhiteSpace(rule.cardId))
            {
                bool cardMatched = false;
                if (cardIds != null)
                {
                    for (int k = 0; k < cardIds.Count; k++)
                    {
                        if (string.Equals(cardIds[k], rule.cardId.Trim(), StringComparison.OrdinalIgnoreCase))
                        {
                            cardMatched = true;
                            break;
                        }
                    }
                }
                if (!cardMatched) continue;
            }

            if (rule.triggerOnce)
            {
                conv.MarkBattleScriptTriggered(i);
                if (!string.IsNullOrWhiteSpace(rule.onceGroup))
                    for (int j = 0; j < scripts.Count; j++)
                        if (scripts[j]?.onceGroup == rule.onceGroup) conv.MarkBattleScriptTriggered(j);
            }
            result.Add(rule);
        }
        return result;
    }

    private void PlayBattleScriptRules(ConversationRecord conv, List<BattleScriptRule> rules, int index)
    {
        if (conv == null || ActiveConversation != conv || rules == null || index >= rules.Count) return;
        BattleScriptRule rule = rules[index];
        Action playNext = () => PlayBattleScriptRules(conv, rules, index + 1);

        if (rule.lockDuringLines)
        {
            StartBattleOpeningSequence(
                conv,
                rule.lines,
                playNext,
                firstPreDelayOverride: 0.25f,
                transitionAgentDelivery: false,
                bannerTitle: "对方正在说明指引…",
                bannerDetail: "请先看完当前指引，完成后即可继续操作",
                toastText: "对方正在发送指引，请稍候…");
        }
        else
        {
            StartTypingSequence(conv, conv.DisplayName, rule.lines, () =>
            {
                SyncAll();
                playNext();
            }, firstPreDelayOverride: 0.25f);
            SyncAll();
        }
    }

    private void StartBattleOpeningSequence(
        ConversationRecord targetConv,
        string[] openingLines,
        Action onComplete = null,
        float? firstPreDelayOverride = null,
        bool transitionAgentDelivery = false,
        string bannerTitle = "对方正在发送开场白…",
        string bannerDetail = "请先看完开场白，完成后即可出牌操作",
        string toastText = "对方正在发送开场白，请稍候…")
    {
        protectionBannerTitle = bannerTitle;
        protectionBannerDetail = bannerDetail;
        protectionToastText = toastText;
        StartTypingSequence(
            targetConv,
            targetConv.DisplayName,
            openingLines,
            () =>
            {
                isOpeningProtected = false;
                SyncAll();
                onComplete?.Invoke();
            },
            firstPreDelayOverride,
            transitionAgentDelivery);
        isOpeningProtected = IsPartnerTyping;
        SyncAll();
    }

    // 正常播放和切会话补播共用同一入口，防止演出指令泄漏到历史或侧栏。
    private void DeliverScriptLine(ConversationRecord rec, string sender, string line)
    {
        ChatMarkupHelper.TryExtractDelay(line, out var plain, out _);
        if (plain.StartsWith("[[recall:", StringComparison.Ordinal) && plain.EndsWith("]]", StringComparison.Ordinal))
        {
            string original = plain.Substring(9, plain.Length - 11);
            if (rec.RecallPartnerLine(original, sender) && ActiveConversation == rec && hudView != null)
                hudView.LoadChatHistory(rec.ChatHistory, true);
        }
        else if (ChatMarkupHelper.TryExtractSystem(plain, out var notice))
        {
            ChatMarkupHelper.TryExtractFocus(notice, out var body, out _);
            AppendChatToRecord(rec, ChatSenderRole.System, string.Empty, body);
            if (ActiveConversation == rec) ApplyTutorialFocusFromLine(notice);
        }
        else if (plain.StartsWith("[[agent]]", StringComparison.Ordinal))
            AppendChatToRecord(rec, ChatSenderRole.Agent, rec.AgentName, plain.Substring(9), ChatDeliveryState.Read);
        else
            AppendChatToRecord(rec, ChatSenderRole.Partner, sender, line);

        if (hudView != null)
            hudView.RefreshConversationList(manager.Conversations, manager.ActiveConversationId);
    }

    private void StartTypingSequence(
        ConversationRecord targetConv,
        string senderName,
        string[] lines,
        Action onComplete,
        float? firstPreDelayOverride = null,
        bool transitionAgentDelivery = false)
    {
        // 入队触发的教学对白可以与草稿落位同时播放。
        FlushAndCancelTyping(keepDraftMotion: targetConv == ActiveConversation);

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
                DeliverScriptLine(targetConv, senderName, validLines[i]);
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
            bool hasCustomDelay = ChatMarkupHelper.TryExtractDelay(lines[i], out string lineAfterDelay, out float customDelay);
            float preWait = hasCustomDelay ? customDelay : (i == 0 ? firstPreWait : multiLinePauseSeconds);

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

            if (lineAfterDelay.StartsWith("[[recall:", StringComparison.Ordinal) ||
                lineAfterDelay.StartsWith(ChatMarkupHelper.SystemPrefix, StringComparison.Ordinal) ||
                lineAfterDelay.StartsWith("[[agent]]", StringComparison.Ordinal))
            {
                DeliverScriptLine(targetConv, senderName, lines[i]);
                setDelivered(i + 1);
                continue;
            }

            // Optional script-configured [[hesitate]] "写写删删" hesitation beats:
            // Show the bottom 3-dot bubble right where the player's eyes are focused,
            // then softly fade it out in place (preserving layout height = zero layout jump)
            // during the delete/think pause before fading back in for the final reply.
            ChatMarkupHelper.TryExtractHesitation(lineAfterDelay, out string cleanLine, out int hesitateCount, out float hesitateDuration, out float customPause);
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

            DeliverScriptLine(targetConv, senderName, lines[i]);
            setDelivered(i + 1);
        }

        activeTypingCoroutine = null;
        flushPendingTypingAction = null;
        isOpeningProtected = false;
        if (hudView != null) hudView.SetPartnerTyping(false);
        onComplete?.Invoke();
    }

    private void FlushAndCancelTyping(bool commitPending = true, bool keepDraftMotion = false)
    {
        if (!keepDraftMotion || (Cards?.Busy == true && !Cards.Dealing)) Cards?.Cancel();
        if (activeTypingCoroutine != null)
        {
            StopCoroutine(activeTypingCoroutine);
            activeTypingCoroutine = null;
        }
        isOpeningProtected = false;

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
