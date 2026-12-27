using System;
using System.Collections.Generic;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 战斗界面总控视图：
/// 只负责把状态渲染到聊天气泡式 UI 各模块，并把交互事件向上抛出，不包含任何游戏规则。
/// </summary>
public class SessionHUDView : MonoBehaviour
{
    [Header("核心预制体与皮肤配置")]
    [SerializeField] private MessageItemView messageItemPrefab;
    [SerializeField] private ChatBubbleView chatBubblePrefab;
    [SerializeField] private StoryReplyOptionView storyReplyOptionPrefab;
    [SerializeField] private BattleUISkinSetSO battleUISkin;

    [Header("区域 0：左侧会话栏与右侧 3 层显隐控制")]
    [SerializeField] private SessionListView sessionListView;
    [SerializeField] private GameObject[] rightChatUiRoots;
    [SerializeField] private GameObject[] battleOnlyRoots;
    [SerializeField] private GameObject[] storyOnlyRoots;
    [SerializeField] private GameObject[] readOnlyRoots;
    [SerializeField] private GameObject composerToolbarRoot;
    [SerializeField] private GameObject rightEmptyStateRoot;

    [Header("区域 1：聊天顶栏 ChatHeaderSlot")]
    [SerializeField] private Image contactAvatarImage;
    [SerializeField] private Sprite defaultPartnerAvatarSprite;
    [SerializeField] private Text caseTitleText;
    [SerializeField] private Text phaseStatusText;
    [SerializeField] private Text contextTurnText;

    [Header("区域 2：置顶心防与下轮意图 StatusIntentBanner")]
    [SerializeField] private Image barrierBarFillImage;
    [SerializeField] private Text barrierValueText;
    [SerializeField] private Text barrierNumericBadgeText;
    [SerializeField] private Text intentTitleText;
    [SerializeField] private Text intentDescText;

    [Header("区域 3：聊天气泡流 ChatFeedPanel")]
    [SerializeField] private ScrollRect chatScrollRect;
    [SerializeField] private RectTransform chatFeedRect;
    [SerializeField] private Transform chatContentRoot;
    [SerializeField] private TypingIndicatorView typingIndicatorPrefab;
    [SerializeField] private Button newMessagePillButton;
    [SerializeField] private Text newMessagePillText;

    private TypingIndicatorView typingIndicatorInstance;
    private ChatBubbleView lastAgentBubble;
    private bool isSmoothScrollingToBottom;
    private int unseenMessageCountWhileScrolledUp;

    [Header("区域 4：心理距离轨道 DistanceTrackPanel")]
    [SerializeField] private DistanceTrackView distanceTrackView;

    [Header("区域 5：输入工具栏、手牌区与非对战底部栏 ComposerSlot")]
    [SerializeField] private Image stabilityBarFillImage;
    [SerializeField] private Text stabilityValueText;
    [SerializeField] private TokenMeterView tokenMeterView;
    [SerializeField] private Button endTurnButton;
    [SerializeField] private Button sendButton;
    [SerializeField] private Transform handContainer;
    [SerializeField] private Transform storyReplyContainer;
    [SerializeField] private Text readOnlyHintText;

    [Header("区域 6：消息池弹窗与结局结算层")]
    [SerializeField] private Button restartButton;
    [SerializeField] private Button drawPileButton;
    [SerializeField] private Text drawPileButtonText;
    [SerializeField] private Button discardPileButton;
    [SerializeField] private Text discardPileButtonText;
    [SerializeField] private Button exhaustPileButton;
    [SerializeField] private Text exhaustPileButtonText;
    [SerializeField] private PileViewerPopup pileViewerPopup;
    [SerializeField] private ExternalLinkPopup externalLinkPopup;
    private ContextCluePopup contextCluePopup;
    private ClueInterpretationModal clueInterpretationModal;
    private StatusBuffTooltipView statusBuffTooltip;
    private StatusBuffBarView partnerBuffBar;
    private StatusBuffBarView agentBuffBar;
    private DraftQueueBarView draftQueueBar;
    internal DraftQueueBarView DraftBar => draftQueueBar;
    private TutorialFocusOverlay tutorialFocusOverlay;
    private RectTransform distanceTrackPanelRect;
    private RectTransform drawPileButtonRect;
    private RectTransform rightPileButtonsRect;
    private RectTransform leftToolsGroupRect;
    private HorizontalLayoutGroup leftToolsGroupHlg;
    private RectTransform centerStatusPillsRect;
    private Button contextClueHeaderButton;
    private RectTransform contextClueHeaderRect;
    private Image contextClueHeaderBg;
    private Text contextClueHeaderText;
    private float contextPillPopElapsed = -1f;

    private GameObject hudToastRoot;
    private CanvasGroup hudToastCg;
    private Text hudToastText;
    private float hudToastTimer = -1f;
    [SerializeField] private GameObject endOverlayRoot;
    [SerializeField] private Image endBadgeBg;
    [SerializeField] private Text endBadgeText;
    [SerializeField] private Text endTitleText;
    [SerializeField] private Text endDetailText;
    [SerializeField] private Button endRestartButton;
    [SerializeField] private Button endContinueButton;

    // 统一泛型对象池：复用手牌、历史气泡与剧情回复选项
    private UIPool<MessageItemView> handPool;
    private HorizontalLayoutGroup handLayout;
    private float normalHandSpacing;
    internal BattleCardMotion CardMotion { get; private set; }
    private UIPool<ChatBubbleView> chatPool;
    private UIPool<StoryReplyOptionView> storyReplyPool;

    private float targetBarrierFill = 1f;
    private float targetStabilityFill = 1f;
    private bool hasInitializedBars;
    private bool isPartnerTypingHeader;
    private string cachedHeaderStatusText = string.Empty;
    private Color cachedHeaderStatusColor = new Color(0.369f, 0.412f, 0.486f, 1f);
    private bool hasCachedHeaderColor;
    private float headerTypingAnimTime;
    private float headerTransitionElapsed = 1f;
    private int lastTypingDotCount = -1;

    private const float HeaderTransitionDuration = 0.20f;
    private const float HeaderDotStepSeconds = 0.38f;
    private static readonly Color TypingStatusColor = new Color32(65, 106, 86, 255);
    private static readonly string[] HeaderTypingDotFrames =
    {
        "● 对方正在输入.",
        "● 对方正在输入..",
        "● 对方正在输入..."
    };

    public event Action<string> ConversationSelected;
    public event Action<int> MessageClicked;
    public event Action<int, bool> MessageHoverChanged;
    public event Action<int> StoryReplyClicked;
    public event Action SendClicked;
    public event Action EndTurnClicked;
    public event Action RestartClicked;
    public event Action EndOverlayContinueClicked;
    public event Action<MessagePileKind> PileViewRequested;
    public event Action ContextClueButtonClicked;
    public event Action ContextClueApplyAndRestartRequested;
    public event Action<int> DraftSlotRemoveRequested;
    public event Action<int, int> DraftSlotMoveRequested;
    public event Action DraftQueueClearRequested;

    /// <summary>由 SessionController 注入，用于解析当前预览/对战关卡（LinkTestScene 可留空）</summary>
    public Func<SessionCaseSO> ActiveCaseResolver;

    public bool IsPilePopupVisible => pileViewerPopup != null && pileViewerPopup.IsVisible;
    public bool IsExternalLinkPopupVisible => externalLinkPopup != null && externalLinkPopup.IsVisible;
    public bool IsContextCluePopupVisible => contextCluePopup != null && contextCluePopup.IsVisible;
    public bool IsInterpretationModalVisible => clueInterpretationModal != null && clueInterpretationModal.IsVisible;
    public bool IsTutorialFocusActive => tutorialFocusOverlay != null && tutorialFocusOverlay.IsVisible;
    public string ActiveTutorialFocusKey => tutorialFocusOverlay != null ? tutorialFocusOverlay.ActiveTargetKey : string.Empty;

    public void ShowTutorialFocus(string targetKey, string caption, bool lockOutside)
    {
        if (CardMotion?.Busy == true || CardMotion?.Editing == true)
        {
            pendingFocus = () => ShowTutorialFocus(targetKey, caption, lockOutside);
            return;
        }
        pendingFocus = null;
        if (tutorialFocusOverlay == null)
            tutorialFocusOverlay = TutorialFocusOverlay.Create(ResolveOverlayRoot());
        if (tutorialFocusOverlay == null) return;
        string key = targetKey ?? string.Empty;
        tutorialFocusOverlay.Show(key, () => ResolveTutorialFocusTarget(key), caption, lockOutside);
    }

    private Action pendingFocus;
    public void HideTutorialFocus()
    {
        pendingFocus = null;
        if (tutorialFocusOverlay != null)
            tutorialFocusOverlay.Hide();
    }

    private RectTransform ResolveTutorialFocusTarget(string targetKey)
    {
        if (string.IsNullOrWhiteSpace(targetKey)) return null;
        string key = targetKey.Trim();

        if (key.StartsWith("Hand:", StringComparison.OrdinalIgnoreCase))
        {
            if (int.TryParse(key.Substring(5).Trim(), out int idx) && handPool != null && idx >= 0 && idx < handPool.ActiveCount)
                return handPool.Items[idx] != null ? handPool.Items[idx].GetComponent<RectTransform>() : null;
            return null;
        }

        if (key.Equals("DistanceTrack", StringComparison.OrdinalIgnoreCase))
            return distanceTrackPanelRect != null ? distanceTrackPanelRect : (distanceTrackView != null ? distanceTrackView.GetComponent<RectTransform>() : null);
        if (key.Equals("BarrierBar", StringComparison.OrdinalIgnoreCase))
            return barrierBarFillImage != null ? (barrierBarFillImage.transform.parent as RectTransform ?? barrierBarFillImage.rectTransform) : null;
        if (key.Equals("IntentBanner", StringComparison.OrdinalIgnoreCase))
            return intentTitleText != null ? (intentTitleText.transform.parent as RectTransform ?? intentTitleText.rectTransform) : null;
        if (key.Equals("ContextTurn", StringComparison.OrdinalIgnoreCase))
            return contextTurnText != null ? (contextTurnText.transform.parent as RectTransform ?? contextTurnText.rectTransform) : null;
        if (key.Equals("Tokens", StringComparison.OrdinalIgnoreCase))
            return tokenMeterView != null ? tokenMeterView.GetComponent<RectTransform>() : null;
        if (key.Equals("PlanBar", StringComparison.OrdinalIgnoreCase))
            return planBar;
        if (key.Equals("PlanFuse", StringComparison.OrdinalIgnoreCase))
            return planButtons[0] != null ? planButtons[0].GetComponent<RectTransform>() : null;
        if (key.Equals("PlanDrop", StringComparison.OrdinalIgnoreCase))
            return planButtons[1] != null ? planButtons[1].GetComponent<RectTransform>() : null;
        if (key.Equals("PlanConsume", StringComparison.OrdinalIgnoreCase))
            return planButtons[2] != null ? planButtons[2].GetComponent<RectTransform>() : null;
        if (key.Equals("PlanDirection", StringComparison.OrdinalIgnoreCase))
            return planButtons[3] != null ? planButtons[3].GetComponent<RectTransform>() : null;
        if (key.Equals("DraftQueue", StringComparison.OrdinalIgnoreCase))
            return draftQueueBar != null ? draftQueueBar.GetComponent<RectTransform>() : null;
        if (key.Equals("Hand", StringComparison.OrdinalIgnoreCase))
            return handContainer as RectTransform;
        if (key.Equals("SendButton", StringComparison.OrdinalIgnoreCase))
            return sendButton != null ? sendButton.GetComponent<RectTransform>() : null;
        if (key.Equals("EndTurnButton", StringComparison.OrdinalIgnoreCase))
            return endTurnButton != null ? endTurnButton.GetComponent<RectTransform>() : null;
        if (key.Equals("DrawPile", StringComparison.OrdinalIgnoreCase))
            return drawPileButton != null ? drawPileButton.GetComponent<RectTransform>() : null;
        if (key.Equals("DiscardPile", StringComparison.OrdinalIgnoreCase))
            return discardPileButton != null ? discardPileButton.GetComponent<RectTransform>() : null;
        if (key.Equals("ExhaustPile", StringComparison.OrdinalIgnoreCase))
            return exhaustPileButton != null ? exhaustPileButton.GetComponent<RectTransform>() : null;
        if (key.Equals("ClueButton", StringComparison.OrdinalIgnoreCase))
            return contextClueHeaderRect;
        if (key.Equals("StoryReplies", StringComparison.OrdinalIgnoreCase))
            return storyReplyContainer as RectTransform;
        if (key.Equals("ConversationList", StringComparison.OrdinalIgnoreCase))
            return sessionListView != null ? sessionListView.GetComponent<RectTransform>() : null;

        return null;
    }

    public void HideExternalLinkPopup()
    {
        if (externalLinkPopup != null) externalLinkPopup.Hide();
    }

    public void ShowContextCluePopup(SessionCaseSO activeCase, bool isInActiveBattle, string appliedSignature, string focusClueId = null)
    {
        if (contextCluePopup != null)
            contextCluePopup.Show(activeCase, isInActiveBattle, appliedSignature, focusClueId);
    }

    public void HideContextCluePopup()
    {
        if (contextCluePopup != null) contextCluePopup.Hide();
    }

    public void ShowInterpretationModal(ContextClueEntry entry, string sourceLabel, string sourceLinkId, SessionCaseSO activeCase = null)
    {
        if (clueInterpretationModal != null)
            clueInterpretationModal.Show(entry, sourceLabel, sourceLinkId, activeCase);
    }

    public void HideInterpretationModal()
    {
        if (clueInterpretationModal != null) clueInterpretationModal.Hide();
    }

    private void Awake()
    {
        handLayout = handContainer ? handContainer.GetComponent<HorizontalLayoutGroup>() : null;
        if (handLayout) normalHandSpacing = handLayout.spacing;
        handPool = new UIPool<MessageItemView>(
            messageItemPrefab,
            handContainer,
            onCreated: item =>
            {
                // 六张牌需允许布局压缩到预制体的 240 以下。五张仍按原首选宽度布局。
                if (item.TryGetComponent<LayoutElement>(out var layout) && layout.minWidth > 200f)
                    layout.minWidth = 200f;
                item.Clicked += HandleMessageClicked;
                item.HoverChanged += HandleMessageHoverChanged;
            },
            onDispose: item =>
            {
                item.Clicked -= HandleMessageClicked;
                item.HoverChanged -= HandleMessageHoverChanged;
            });

        if (handContainer != null && drawPileButton && discardPileButton && exhaustPileButton)
            CardMotion = new BattleCardMotion(this, handPool, handContainer, battleUISkin,
                drawPileButton, discardPileButton, exhaustPileButton);

        chatPool = new UIPool<ChatBubbleView>(chatBubblePrefab, chatContentRoot);

        storyReplyPool = new UIPool<StoryReplyOptionView>(
            storyReplyOptionPrefab,
            storyReplyContainer,
            onCreated: item => item.Clicked += HandleStoryReplyClicked,
            onDispose: item => item.Clicked -= HandleStoryReplyClicked);

        if (sessionListView != null)
            sessionListView.ConversationSelected += HandleConversationSelected;
        if (sendButton != null)
            sendButton.onClick.AddListener(() => SendClicked?.Invoke());
        if (endTurnButton != null)
            endTurnButton.onClick.AddListener(() => EndTurnClicked?.Invoke());
        if (restartButton != null)
            restartButton.onClick.AddListener(() => RestartClicked?.Invoke());
        if (endRestartButton != null)
            endRestartButton.onClick.AddListener(() => RestartClicked?.Invoke());
        if (endContinueButton != null)
            endContinueButton.onClick.AddListener(() => EndOverlayContinueClicked?.Invoke());
        if (drawPileButton != null)
            drawPileButton.onClick.AddListener(() => PileViewRequested?.Invoke(MessagePileKind.Draw));
        if (discardPileButton != null)
            discardPileButton.onClick.AddListener(() => PileViewRequested?.Invoke(MessagePileKind.Discard));
        if (exhaustPileButton != null)
            exhaustPileButton.onClick.AddListener(() => PileViewRequested?.Invoke(MessagePileKind.Exhaust));
        if (newMessagePillButton != null)
        {
            newMessagePillButton.onClick.AddListener(JumpToLatestMessages);
            if (newMessagePillButton.image) newMessagePillButton.image.color = new Color32(56, 89, 75, 255);
            if (newMessagePillText) newMessagePillText.color = Color.white;
            newMessagePillButton.gameObject.SetActive(false);
        }

        if (rightEmptyStateRoot != null)
        {
            // Empty-state fills hide the composer seam without covering the window corners.
            foreach (var fill in rightEmptyStateRoot.GetComponentsInChildren<Image>(true))
                if (fill.name == "BackgroundFill" || fill.name == "BottomCornerSafeFill")
                    fill.color = new Color32(246, 246, 240, 255);
            foreach (var label in rightEmptyStateRoot.GetComponentsInChildren<Text>(true))
                label.color = label.name == "EmptyTitle"
                    ? new Color32(51, 77, 69, 255)
                    : new Color32(88, 102, 94, 255);
        }

        // The same white sprite is also used by other controls. Tint only this button.
        if (sendButton != null)
        {
            var colors = sendButton.colors;
            colors.normalColor = new Color32(51, 77, 69, 255);
            colors.highlightedColor = new Color32(65, 97, 83, 255);
            colors.selectedColor = colors.normalColor;
            colors.pressedColor = new Color32(36, 57, 51, 255);
            colors.disabledColor = new Color32(109, 125, 115, 255);
            sendButton.colors = colors;
        }

        InitializeBattleUi();
        SetSelectedHandIndex(-1, false);
        ShowEndOverlay(false, "", "", true);
        GameEventBus.Subscribe<ContextClueCollectedEvent>(HandleContextClueCollected);
        GameEventBus.Subscribe<ContextClueMountChangedEvent>(HandleContextClueMountChanged);
        GameEventBus.Subscribe<ContextClueInterpretationRequestedEvent>(HandleInterpretationRequested);
        GameEventBus.Subscribe<ContextClueInterpretationChangedEvent>(HandleInterpretationChanged);
    }

    private void OnDisable()
    {
        CardMotion?.Cancel();
        pendingFocus = pendingPreview = null;
    }

    private void OnDestroy()
    {
        foreach (var clip in cardClips) if (clip != null) Destroy(clip);
        GameEventBus.Unsubscribe<ContextClueCollectedEvent>(HandleContextClueCollected);
        GameEventBus.Unsubscribe<ContextClueMountChangedEvent>(HandleContextClueMountChanged);
        GameEventBus.Unsubscribe<ContextClueInterpretationRequestedEvent>(HandleInterpretationRequested);
        GameEventBus.Unsubscribe<ContextClueInterpretationChangedEvent>(HandleInterpretationChanged);
        if (contextCluePopup != null)
            contextCluePopup.ApplyAndRestartRequested -= HandleContextClueApplyAndRestart;
        if (clueInterpretationModal != null)
            clueInterpretationModal.InterpretationConfirmed -= HandleInterpretationConfirmed;
        if (draftQueueBar != null)
        {
            draftQueueBar.SlotRemoveRequested -= HandleDraftSlotRemoved;
            draftQueueBar.SlotMoveRequested -= HandleDraftSlotMoved;
            draftQueueBar.ClearRequested -= HandleDraftQueueCleared;
        }
        if (sessionListView != null)
            sessionListView.ConversationSelected -= HandleConversationSelected;

        handPool?.Dispose();
        chatPool?.Dispose();
        storyReplyPool?.Dispose();
    }

    /// <summary>控制右侧全部聊天相关 UI 的显隐（未选中任何会话时彻底隐藏）</summary>
    public void SetRightChatVisible(bool visible)
    {
        SetGroupActive(rightChatUiRoots, visible);

        if (rightEmptyStateRoot != null)
            rightEmptyStateRoot.SetActive(!visible);

        if (!visible)
        {
            SetGroupActive(battleOnlyRoots, false);
            SetGroupActive(storyOnlyRoots, false);
            SetGroupActive(readOnlyRoots, false);
            if (composerToolbarRoot != null) composerToolbarRoot.SetActive(false);

            if (draftQueueBar != null) draftQueueBar.SetVisible(false);
            if (partnerBuffBar != null) partnerBuffBar.Clear();
            if (agentBuffBar != null) agentBuffBar.Clear();
            if (statusBuffTooltip != null) statusBuffTooltip.Hide();

            HidePilePopup();
            HideTutorialFocus();
            ShowEndOverlay(false, "", "", true);
            SetSelectedHandIndex(-1, false);
        }
    }

    /// <summary>按会话模式（ReadOnly / StoryChat / Battle）切换右侧 UI 层级与聊天流高度</summary>
    public void ApplyConversationModeLayout(ConversationMode mode, string readOnlyHint = null)
    {
        bool isBattle = mode == ConversationMode.Battle;
        bool isStory = mode == ConversationMode.StoryChat;
        bool isReadOnly = mode == ConversationMode.ReadOnly;

        SetRightChatVisible(true);
        SetGroupActive(battleOnlyRoots, isBattle);
        SetGroupActive(storyOnlyRoots, isStory);
        SetGroupActive(readOnlyRoots, isReadOnly);

        if (composerToolbarRoot != null)
            composerToolbarRoot.SetActive(isBattle || isStory);

        if (readOnlyHintText != null && isReadOnly)
        {
            readOnlyHintText.font = UIFontHelper.ResolveDefaultFont();
            readOnlyHintText.text = string.IsNullOrWhiteSpace(readOnlyHint)
                ? "该会话当前为只读状态 · 仅可回顾历史聊天记录"
                : readOnlyHint;
        }

        // 严格按 1920×1080 像素预算分配空间：Battle 态为 52px 待发草稿栏留足干净通道，手牌区保持 226px 不变
        if (chatFeedRect != null)
        {
            chatFeedRect.offsetMin = isBattle ? new Vector2(0f, 212f) : new Vector2(0f, 12f);
            chatFeedRect.offsetMax = isBattle ? new Vector2(0f, -98f) : new Vector2(0f, -12f);
        }

        ApplyBattleSpaceLayout(isBattle);

        if (!isBattle)
        {
            ResetPresentation();
            if (sendLabel != null) sendLabel.text = originalSendLabel;
            HidePilePopup();
            if (partnerBuffBar != null) partnerBuffBar.Clear();
            if (agentBuffBar != null) agentBuffBar.Clear();
            if (statusBuffTooltip != null) statusBuffTooltip.Hide();
        }

        UpdateContextClueHeaderPosition(isBattle);
        RefreshContextClueHeaderButton();
    }

    private static Color BarrierTint(float ratio) =>
        Color.Lerp(new Color32(180, 100, 79, 255), new Color32(83, 121, 97, 255), ratio);

    /// <summary>切会话时重置进度条缓动标志，让新会话的心防/稳定度立即对齐</summary>
    public void ResetBarSmoothing()
    {
        hasInitializedBars = false;
        lastTurn = -1;
        distanceTrackView?.ResetPlayback();
        ResetPresentation();
    }

    public void RefreshConversationList(
        IReadOnlyList<ConversationRecord> conversations,
        string activeConversationId,
        string newlyPoppedConversationId = null)
    {
        if (sessionListView != null)
            sessionListView.Refresh(conversations, activeConversationId, newlyPoppedConversationId);
    }

    public void RefreshHeaderForMode(
        string title,
        ConversationMode mode,
        SessionPhase battlePhase,
        int currentTurn,
        int maxContextTurns,
        Sprite contactAvatar = null,
        int contextTurnReduction = 0)
    {
        if (contactAvatarImage != null)
        {
            Sprite chosen = contactAvatar != null ? contactAvatar : defaultPartnerAvatarSprite;
            if (chosen != null) contactAvatarImage.sprite = chosen;
        }

        if (caseTitleText != null) caseTitleText.text = title;

        if (phaseStatusText != null)
        {
            if (!hasCachedHeaderColor)
            {
                cachedHeaderStatusColor = phaseStatusText.color;
                hasCachedHeaderColor = true;
            }

            string normalStatus;
            if (mode == ConversationMode.ReadOnly)
            {
                normalStatus = "○ 只读归档";
            }
            else if (mode == ConversationMode.StoryChat)
            {
                normalStatus = "● 在线 · 轻互动对话";
            }
            else
            {
                switch (battlePhase)
                {
                    case SessionPhase.AgentTurn: normalStatus = "● Agent 操作中"; break;
                    case SessionPhase.PartnerTurn: normalStatus = "● 等待对方回应"; break;
                    case SessionPhase.Ended: normalStatus = "● 会话已结束"; break;
                    default: normalStatus = "○ 待开始"; break;
                }
            }

            cachedHeaderStatusText = normalStatus;
            if (isPartnerTypingHeader)
            {
                int dotIdx = Mathf.Clamp(lastTypingDotCount, 0, HeaderTypingDotFrames.Length - 1);
                phaseStatusText.text = HeaderTypingDotFrames[dotIdx];
                phaseStatusText.color = TypingStatusColor;
            }
            else
            {
                phaseStatusText.text = normalStatus;
                phaseStatusText.color = cachedHeaderStatusColor;
            }
        }

        if (contextTurnText != null && mode == ConversationMode.Battle)
        {
            if (lastTurn != currentTurn)
            {
                lastTurn = currentTurn;
                if (maxContextTurns > 0 && currentTurn >= maxContextTurns-1) turnPulse = .5f;
            }
            if (maxContextTurns > 0)
            {
                contextTurnText.text = contextTurnReduction > 0
                    ? $"上下文轮数：{currentTurn} / {maxContextTurns} (-{contextTurnReduction})"
                    : $"上下文轮数：{currentTurn} / {maxContextTurns}";
            }
            else
            {
                contextTurnText.text = $"上下文轮数：{currentTurn}";
            }
        }
        RefreshContextClueHeaderButton();
    }

    private void Update()
    {
        if (!Application.isPlaying) return;
        UpdatePresentation();
        float speed = BattleCardMotion.Reduced ? 1 : Time.unscaledDeltaTime * 9f;

        if (barrierBarFillImage != null)
        {
            float cur = Mathf.Lerp(barrierBarFillImage.fillAmount, targetBarrierFill, speed);
            barrierBarFillImage.fillAmount = cur;
            barrierBarFillImage.color = BarrierTint(cur);
        }

        if (stabilityBarFillImage != null)
        {
            float cur = Mathf.Lerp(stabilityBarFillImage.fillAmount, targetStabilityFill, speed);
            stabilityBarFillImage.fillAmount = cur;
            Color healthy = new Color(0.133f, 0.757f, 0.518f, 1f);
            Color warn = new Color(0.929f, 0.667f, 0.161f, 1f);
            Color critical = new Color(0.898f, 0.294f, 0.314f, 1f);
            stabilityBarFillImage.color = cur > 0.5f
                ? Color.Lerp(warn, healthy, (cur - 0.5f) * 2f)
                : Color.Lerp(critical, warn, cur * 2f);
        }

        // Smooth scroll-to-bottom & auto-dismiss unread pill when user reaches bottom
        if (chatScrollRect != null)
        {
            if (isSmoothScrollingToBottom && UnityEngine.InputSystem.Mouse.current?.scroll.ReadValue().y > 0)
                isSmoothScrollingToBottom = false;
            if (isSmoothScrollingToBottom)
            {
                float next = Mathf.Lerp(chatScrollRect.verticalNormalizedPosition, 0f, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
                chatScrollRect.verticalNormalizedPosition = next;
                if (next <= 0.004f)
                {
                    chatScrollRect.verticalNormalizedPosition = 0f;
                    isSmoothScrollingToBottom = false;
                }
            }
            else if (unseenMessageCountWhileScrolledUp > 0 && !IsUserScrolledUp())
            {
                HideNewMessagePill();
            }
        }

        UpdateHeaderTypingVisual(Time.unscaledDeltaTime);
        UpdateContextClueFeedbackAnimations(Time.unscaledDeltaTime);
    }

    private float turnPulse, handOpacity = 1, handTarget = 1;
    private int lastTurn = -1;
    private Color? turnColor;
    private CanvasGroup handFade, planFade, draftFade, skipFade, feeFade;
    private Image sendIcon;
    internal void ShowTruthLine(string line) => draftQueueBar?.ShowTruth(line);

    public void SetReducedMotion(bool enabled)
    {
        BattleCardMotion.SetReduced(enabled);
        ShowHudToast(enabled ? "低动效已开启 · F6 切换" : "标准动效已开启 · F6 切换");
    }
    private readonly List<CanvasGroup> exitGroups = new List<CanvasGroup>();
    private static CanvasGroup Group(Transform target)
    {
        if (!target.TryGetComponent<CanvasGroup>(out var group)) group = target.gameObject.AddComponent<CanvasGroup>();
        return group;
    }

    internal void SetTruthMode(bool ready)
    {
        if (!handContainer || !planBar || !draftQueueBar) return;
        if (!handFade)
        {
            handFade = Group(handContainer);
            planFade = Group(planBar);
            draftFade = Group(draftQueueBar.transform);
            if (endTurnButton) skipFade = Group(endTurnButton.transform);
            if (tokenMeterView) feeFade = Group(tokenMeterView.transform);
            if (sendLabel && sendLabel.transform.parent.childCount == 2)
                sendIcon = sendLabel.transform.parent.GetChild(0).GetComponent<Image>();
        }
        if (sendIcon) sendIcon.gameObject.SetActive(!ready);
        handTarget = ready ? .18f : 1;
        handFade.blocksRaycasts = planFade.blocksRaycasts = draftFade.blocksRaycasts = !ready;
        draftFade.alpha = 1;
    }

    private void ResetPresentation()
    {
        pendingPreview = null;
        foreach (var group in exitGroups) if (group) group.alpha = 1;
        exitGroups.Clear();
        SetTruthMode(false);
        handOpacity = 1;
        if (handFade) handFade.alpha = planFade.alpha = draftFade.alpha = 1;
        if (skipFade) skipFade.alpha = 1;
        if (feeFade) feeFade.alpha = 1;
        if (contextTurnText && turnColor.HasValue) contextTurnText.color = turnColor.Value;
        turnPulse = 0;
        if (cardSource) cardSource.Stop();
    }

    private void UpdatePresentation()
    {
        if (CardMotion?.Editing != true && CardMotion?.Busy != true)
        {
            var preview = pendingPreview;
            pendingPreview = null;
            preview?.Invoke();
            pendingFocus?.Invoke();
        }
        if (handFade && exitGroups.Count == 0 && handOpacity != handTarget)
        {
            handOpacity = Mathf.MoveTowards(handOpacity, handTarget, Time.unscaledDeltaTime*5);
            handFade.alpha = planFade.alpha = handOpacity;
            if (skipFade) skipFade.alpha = handOpacity;
            if (feeFade) feeFade.alpha = handOpacity;
        }
        if (turnPulse > 0 && contextTurnText)
        {
            turnColor ??= contextTurnText.color;
            turnPulse = Mathf.Max(0,turnPulse-Time.unscaledDeltaTime);
            contextTurnText.color = Color.Lerp(turnColor.Value, new Color32(201,122,53,255), Mathf.Sin(turnPulse*2*Mathf.PI));
        }
    }

    internal IEnumerator FadeBattleControls()
    {
        foreach (var root in battleOnlyRoots)
            if (root && root.activeInHierarchy) exitGroups.Add(Group(root.transform));
        if (draftQueueBar) exitGroups.Add(Group(draftQueueBar.transform));
        if (planBar) exitGroups.Add(Group(planBar));
        float[] start = exitGroups.ConvertAll(group => group.alpha).ToArray();
        float seconds = BattleCardMotion.Reduced ? .06f : .16f;
        for (float t = 0; t < seconds; t += Time.unscaledDeltaTime)
        {
            for (int i=0; i<exitGroups.Count; ++i)
                exitGroups[i].alpha = start[i]*(1-Mathf.SmoothStep(0,1,t/seconds));
            yield return null;
        }
        foreach (var group in exitGroups) group.alpha = 0;
    }

    internal IEnumerator PauseBeforeFailure()
    {
        SetPartnerTyping(false);
        if (intentTitleText) intentTitleText.text = "会话已暂停";
        if (intentDescText) intentDescText.text = string.Empty;
        yield return new WaitForSecondsRealtime(.28f);
    }

    // 三个短促的机械触点声，按需生成并复用，不占用对白音轨。
    private AudioSource cardSource;
    private readonly AudioClip[] cardClips = new AudioClip[3];
    internal void PlayCardSound(int index)
    {
        if (!isActiveAndEnabled || AudioListener.pause || GameFeedbackRouter.EffectsLevel <= 0f) return;
        if (!cardSource)
        {
            cardSource = gameObject.AddComponent<AudioSource>();
            cardSource.playOnAwake = false;
            cardSource.spatialBlend = 0;
        }
        if (!cardClips[index])
        {
            const int rate = 24000;
            float[] pcm = new float[index == 0 ? 840 : 1680];
            float hz = index == 0 ? 680 : index == 1 ? 940 : 390;
            var noise = new System.Random(17);
            for (int i=0; i<pcm.Length; ++i)
            {
                float t = (float)i/rate;
                float envelope = Mathf.Min(1,t*900)*Mathf.Exp(-t*(index == 0 ? 180 : 98));
                pcm[i] = envelope*(.45f*Mathf.Sin(2*Mathf.PI*hz*t) + .28f*((float)noise.NextDouble()-.5f));
            }
            var clip = AudioClip.Create("CardTick"+index, pcm.Length, 1, rate, false);
            clip.SetData(pcm, 0);
            cardClips[index] = clip;
        }
        cardSource.PlayOneShot(cardClips[index], GameFeedbackRouter.EffectsLevel * (index == 1 ? .19f : .12f));
    }

    private void UpdateHeaderTypingVisual(float dt)
    {
        if (phaseStatusText == null) return;

        if (headerTransitionElapsed < HeaderTransitionDuration)
            headerTransitionElapsed = Mathf.Min(HeaderTransitionDuration, headerTransitionElapsed + dt);

        float transT = HeaderTransitionDuration > 0.001f
            ? Mathf.SmoothStep(0f, 1f, headerTransitionElapsed / HeaderTransitionDuration)
            : 1f;

        if (isPartnerTypingHeader)
        {
            headerTypingAnimTime += dt;
            int dotIdx = (int)(headerTypingAnimTime / HeaderDotStepSeconds) % HeaderTypingDotFrames.Length;
            if (dotIdx != lastTypingDotCount)
            {
                lastTypingDotCount = dotIdx;
                phaseStatusText.text = HeaderTypingDotFrames[dotIdx];
            }

            float pulse = Mathf.Lerp(0.76f, 1.0f, 0.5f + 0.5f * Mathf.Sin(headerTypingAnimTime * 4.0f));
            Color c = TypingStatusColor;
            c.a = Mathf.Lerp(0.32f, 1f, transT) * pulse;
            phaseStatusText.color = c;
        }
        else if (transT < 1f)
        {
            Color c = cachedHeaderStatusColor;
            c.a = cachedHeaderStatusColor.a * Mathf.Lerp(0.35f, 1f, transT);
            phaseStatusText.color = c;
        }
    }

    public void RefreshBarrierAndIntent(int barrier, int maxBarrier, PartnerIntentSO intent, int maxDistance)
    {
        float ratio = maxBarrier > 0 ? Mathf.Clamp01((float)barrier / maxBarrier) : 0f;
        targetBarrierFill = ratio;
        if (barrierBarFillImage != null && (!Application.isPlaying || !hasInitializedBars))
        {
            barrierBarFillImage.fillAmount = ratio;
            barrierBarFillImage.color = BarrierTint(ratio);
        }
        if (barrierValueText != null)
        {
            barrierValueText.text = barrier > 0
                ? "对方心防 · 归零解锁零距离"
                : "对方心防已融 · 零距离开放！";
        }
        if (barrierNumericBadgeText != null)
        {
            barrierNumericBadgeText.text = $"{barrier} / {maxBarrier}";
        }

        if (intent != null)
        {
            if (intentTitleText != null)
                intentTitleText.text = $"下轮回应：{intent.displayName}  [危险格：{intent.dangerZone.Describe(maxDistance)}]";
            if (intentDescText != null)
                intentDescText.text = intent.description;
        }
        else
        {
            if (intentTitleText != null) intentTitleText.text = "下轮回应：暂无意图";
            if (intentDescText != null) intentDescText.text = "";
        }
    }

    public void RefreshDistanceTrack(
        int currentDistance,
        int maxDistance,
        bool zeroUnlocked,
        PartnerIntentSO currentIntent,
        int? previewDistance)
    {
        if (distanceTrackView != null)
        {
            distanceTrackView.Refresh(currentDistance, maxDistance, zeroUnlocked, currentIntent, previewDistance);
        }
    }

    public void RefreshActionBar(
        int stability,
        int maxStability,
        int currentTokens,
        int maxTokens,
        int drawCount,
        int discardCount,
        int exhaustCount,
        bool canEndTurn)
    {
        float ratio = maxStability > 0 ? Mathf.Clamp01((float)stability / maxStability) : 0f;
        targetStabilityFill = ratio;
        if (stabilityBarFillImage != null && (!Application.isPlaying || !hasInitializedBars))
        {
            stabilityBarFillImage.fillAmount = ratio;
        }
        hasInitializedBars = true;

        if (stabilityValueText != null) stabilityValueText.text = $"稳定度 {stability}/{maxStability}";
        if (tokenMeterView != null)
        {
            tokenMeterView.Refresh(currentTokens, maxTokens);
            tokenMeterView.SetPreviewSpend(0);
        }
        RefreshPileCounts(drawCount, discardCount, exhaustCount);
        if (endTurnButton != null) endTurnButton.interactable = canEndTurn;
    }

    internal void RefreshPileCounts(int drawCount, int discardCount, int exhaustCount)
    {
        if (drawPileButtonText != null) drawPileButtonText.text = $"待抽池 ({drawCount})";
        if (discardPileButtonText != null) discardPileButtonText.text = $"弃置池 ({discardCount})";
        if (exhaustPileButtonText != null) exhaustPileButtonText.text = $"已消耗 ({exhaustCount})";
    }

    public void PreviewTokenCost(int cost)
    {
        if (tokenMeterView != null)
            tokenMeterView.SetPreviewSpend(cost);
    }

    private MessagePileKind openPile;
    internal void OpenPile(MessagePileKind kind, SessionContext ctx, CardTransfers snapshot)
    {
        openPile = kind;
        if (snapshot != null && snapshot.Matches(ctx)) RefreshOpenPile(snapshot);
        else DisplayPile(ctx.DrawPile, ctx.DiscardPile, ctx.ExhaustPile);
    }

    internal void RefreshOpenPile(CardTransfers snapshot) =>
        DisplayPile(snapshot.Draw, snapshot.Discard, snapshot.Exhaust);

    private void DisplayPile(IReadOnlyList<MessageInstance> draw, IReadOnlyList<MessageInstance> discard,
        IReadOnlyList<MessageInstance> spent)
    {
        switch (openPile)
        {
            case MessagePileKind.Draw:
                ShowPilePopup($"待抽候选池（{draw.Count} 条）", "按分类展示，不显示抽取顺序 · Esc 关闭", draw, true);
                break;
            case MessagePileKind.Discard:
                ShowPilePopup($"上下文弃置池（{discard.Count} 条）", "待抽池耗尽且仍需补牌时洗回 · Esc 关闭", discard, false);
                break;
            case MessagePileKind.Exhaust:
                ShowPilePopup($"已消耗移出本局（{spent.Count} 条）", "这些消息本场不会再回到候选池 · Esc 关闭", spent, false);
                break;
        }
    }

    public void ShowPilePopup(string title, string subtitle, IReadOnlyList<MessageInstance> items, bool hideTrueOrder)
    {
        if (pileViewerPopup != null)
            pileViewerPopup.Show(title, subtitle, items, hideTrueOrder);
    }

    public void HidePilePopup()
    {
        if (pileViewerPopup != null)
            pileViewerPopup.Hide();
    }

    public event Action<int> PlanAction;
    private RectTransform planBar;
    private readonly Button[] planButtons = new Button[4];
    private Text sendLabel;
    private string originalSendLabel;

    private void CreatePlanBar()
    {
        var tray = centerStatusPillsRect.Find("StabilityTray");
        var bar = new GameObject("PlanBar", typeof(RectTransform), typeof(LayoutElement));
        planBar = (RectTransform)bar.transform;
        planBar.SetParent(centerStatusPillsRect, false);
        planBar.SetSiblingIndex(tray.GetSiblingIndex());
        bar.GetComponent<LayoutElement>().preferredWidth = 326;
        bar.GetComponent<LayoutElement>().preferredHeight = 40;
        planBar.sizeDelta = new Vector2(326,40);
        for (int i = 0; i < planButtons.Length; i++)
        {
            int index = i;
            var go = new GameObject("Plan_" + i, typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = (RectTransform)go.transform;
            rect.SetParent(planBar, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0,0.5f);
            rect.anchoredPosition = new Vector2(i * 82, 0);
            rect.sizeDelta = new Vector2(78,36);
            var button = go.GetComponent<Button>();
            planButtons[i] = button;
            button.targetGraphic = go.GetComponent<Image>();
            button.image.sprite = battleUISkin.draftSlotCapsuleSprite;
            button.image.type = Image.Type.Sliced;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => PlanAction?.Invoke(index));
            var label = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            label.transform.SetParent(rect, false);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
            label.font = UIFontHelper.ResolveDefaultFont();
            label.fontSize = 15;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            label.raycastTarget = false;
        }
        bar.SetActive(false);
        sendLabel = sendButton.GetComponentInChildren<Text>(true);
        if (sendLabel != null) originalSendLabel = sendLabel.text;
    }

    public void SetFusionLayout(bool enabled)
    {
        if (planBar == null) return;
        planBar.gameObject.SetActive(enabled);
        centerStatusPillsRect.Find("StabilityTray").gameObject.SetActive(!enabled);
        if (sendLabel != null) sendLabel.text = originalSendLabel;
    }

    public void ShowPlan(string title, string detail, string send, string[] labels,
        bool[] available, int selected, IReadOnlyList<int> drops, IReadOnlyList<int> materials, int? consume, bool canSkip)
    {
        intentTitleText.text = title;
        intentDescText.text = detail;
        if (sendLabel != null) sendLabel.text = send;
        if (sendIcon) sendIcon.gameObject.SetActive(send.Length <= 2 && handTarget == 1);
        endTurnButton.interactable = canSkip;
        for (int i = 0; i < planButtons.Length; i++)
        {
            var btn = planButtons[i];
            var label = btn.GetComponentInChildren<Text>(true);
            label.text = labels[i];
            btn.interactable = available[i];
            bool active = i == selected;
            btn.image.color = active ? new Color32(51, 77, 69, 255) : new Color32(229, 236, 225, 255);
            label.color = active ? new Color32(255, 255, 255, 255) : available[i] ? new Color32(48, 74, 62, 255) : new Color32(100, 111, 103, 255);
        }
        foreach (int idx in drops)
            if (idx < handPool.ActiveCount) handPool.Items[idx].MarkPlan("弃置 · 回池");
        for (int i = 0; i < materials.Count; i++)
        {
            int idx = materials[i];
            if (idx < handPool.ActiveCount) handPool.Items[idx].MarkPlan($"素材 {i + 1}");
        }
        if (consume.HasValue && consume.Value < handPool.ActiveCount)
            handPool.Items[consume.Value].MarkPlan("消耗 · 移出");
    }

    public void RefreshHand(SessionContext ctx, DraftQueuePreview queue, bool isInteractable = true)
    {
        if (handPool == null || !handPool.IsValid) return;
        bool compact = ctx.Hand.Count >= 6;
        if (handLayout) handLayout.spacing = compact ? Mathf.Min(6f, normalHandSpacing) : normalHandSpacing;
        int used = 0;
        for (int i = 0; i < ctx.Hand.Count; i++)
        {
            MessageInstance instance = ctx.Hand[i];
            if (instance?.Data == null) continue;
            MessageItemView item = handPool.Acquire(used++);
            item.name = $"MsgItem_{i}_{instance.Data.id}";
            var card = new HandCardPreview(ctx, queue, i);
            item.Bind(i, instance, card.Fit, card.CanAfford, card.Distance, ctx.MaxDistance, card.Barrier,
                card.Order, allowQueueEvenIfTightTokens: true, dynamicContext: card.Effects, compact: compact);
            if (!isInteractable) item.SetInputLocked(true);
        }
        handPool.ReleaseRest(used);
        var opening = ctx.TakeOpeningTransfers();
        if (opening != null && used > 0 && Application.isPlaying && isActiveAndEnabled)
        {
            handOpacity = BattleCardMotion.Reduced ? 1 : 0;
            CardMotion?.Deal(opening);
        }
    }

    private Action pendingPreview;
    internal void PreviewPlanLanding(SessionContext ctx, int cost, int? preview)
    {
        void Apply()
        {
            PreviewTokenCost(cost);
            RefreshDistanceTrack(ctx.CurrentDistance, ctx.MaxDistance, ctx.ZeroDistanceUnlocked, ctx.CurrentIntent, preview);
        }
        pendingPreview = null;
        if (CardMotion?.Editing == true) pendingPreview = Apply;
        else Apply();
    }

    internal void ShowRemainingCost(int tokens, int max)
    {
        PreviewTokenCost(0);
        tokenMeterView?.Refresh(tokens, max);
        if (intentTitleText) intentTitleText.text = $"本轮余费 {tokens} / {max}";
    }

    internal void ShowReceipt(SessionContext ctx, int barrier, int distance, int tokens,
        PartnerIntentSO intent, int fit, bool unlocked)
    {
        RefreshBarrierAndIntent(barrier, ctx.MaxBarrier, intent, ctx.MaxDistance);
        RefreshDistanceTrack(distance, ctx.MaxDistance, barrier == 0, intent, null);
        distanceTrackView?.React(fit, unlocked);
        ShowRemainingCost(tokens, ctx.MaxTokens);
        if (intentDescText) intentDescText.text = unlocked ? "心防已融 · 零距离开放" : $"已读 · 距离 {distance}";
    }

    internal void BeginDraftSend(CardTransfers snapshot)
    {
        pendingPreview = null;
        PreviewTokenCost(0);
        if (endTurnButton) endTurnButton.interactable = false;
        foreach (var button in planButtons) if (button) button.interactable = false;
        RefreshDistanceTrack(snapshot.Distance, snapshot.MaxDistance, snapshot.Barrier == 0, snapshot.Intent, null);
        if (intentTitleText) intentTitleText.text = "本轮结算中";
        if (intentDescText) intentDescText.text = string.Empty;
        if (sendButton != null) sendButton.interactable = false;
        if (draftQueueBar != null) draftQueueBar.BeginSending();
    }

    public void RefreshDraftQueue(DraftQueuePreview preview, bool isInteractable, bool canCommitNow)
    {
        if (draftQueueBar != null)
        {
            if (CardMotion != null && planBar != null && planBar.gameObject.activeInHierarchy)
                CardMotion.RefreshDraft(draftQueueBar, preview, isInteractable);
            else
                draftQueueBar.Refresh(preview, isInteractable);
        }

        if (sendButton != null)
            sendButton.interactable = isInteractable && canCommitNow;
    }

    public void RefreshBattleBuffs(
        IReadOnlyList<BattleBuffDescriptor> partnerBuffs,
        IReadOnlyList<BattleBuffDescriptor> agentBuffs)
    {
        if (partnerBuffBar != null) partnerBuffBar.Refresh(partnerBuffs);
        if (agentBuffBar != null) agentBuffBar.Refresh(agentBuffs);
    }

    /// <summary>同步手牌选中态高亮与发送主按钮可用状态</summary>
    public void SetSelectedHandIndex(int selectedIndex, bool canSendNow)
    {
        int activeCount = handPool != null ? handPool.ActiveCount : 0;
        if (handPool != null)
        {
            for (int i = 0; i < activeCount && i < handPool.Items.Count; i++)
            {
                if (handPool.Items[i] != null)
                    handPool.Items[i].SetSelected(i == selectedIndex);
            }
        }

        if (sendButton != null)
            sendButton.interactable = canSendNow && selectedIndex >= 0 && selectedIndex < activeCount;
    }

    /// <summary>切换会话时一次性载入该会话的完整历史聊天记录（对象池复用）</summary>
    public void LoadChatHistory(IReadOnlyList<ChatLogEntry> entries, bool preserveScroll = false)
    {
        bool keep = preserveScroll && !isSmoothScrollingToBottom && IsUserScrolledUp();
        float offset = keep ? chatScrollRect.content.anchoredPosition.y : 0;
        ClearChat();
        if (chatPool == null || !chatPool.IsValid || entries == null) return;

        for (int i = 0; i < entries.Count; i++)
        {
            ChatLogEntry entry = entries[i];
            ChatBubbleView bubble = chatPool.Acquire(i);
            bubble.Bind(entry.Role, entry.SenderName, entry.GetDisplayContent(), entry.DeliveryState);
            if (entry.Role == ChatSenderRole.Agent)
                lastAgentBubble = bubble;
        }

        if (keep)
        {
            Canvas.ForceUpdateCanvases();
            var content = chatScrollRect.content;
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, offset);
        }
        else ScrollChatToBottomImmediate();
    }

    public void PushChatMessage(
        ChatSenderRole role,
        string senderName,
        string content,
        ChatDeliveryState deliveryState = ChatDeliveryState.None,
        bool playPopIn = true)
    {
        if (chatPool == null || !chatPool.IsValid) return;

        bool wasScrolledUp = !isSmoothScrollingToBottom && IsUserScrolledUp();
        ChatBubbleView bubble = chatPool.AcquireNext();
        bubble.Bind(role, senderName, content, deliveryState);
        if (playPopIn && !BattleCardMotion.Reduced) bubble.PlayPopIn();

        if (role == ChatSenderRole.Agent)
            lastAgentBubble = bubble;

        if (typingIndicatorInstance != null && typingIndicatorInstance.IsShowing)
            typingIndicatorInstance.transform.SetAsLastSibling();

        if (wasScrolledUp)
        {
            if (role == ChatSenderRole.System) return;
            unseenMessageCountWhileScrolledUp++;
            ShowNewMessagePill(unseenMessageCountWhileScrolledUp);
        }
        else
        {
            HideNewMessagePill();
            RequestSmoothScrollToBottom();
        }
    }

    public void UpdateLastAgentDeliveryState(ChatDeliveryState state)
    {
        if (lastAgentBubble != null && lastAgentBubble.gameObject.activeInHierarchy)
            lastAgentBubble.SetDeliveryState(state);
    }

    public void MarkAllVisibleAgentBubblesRead()
    {
        if (chatPool == null) return;
        for (int i = 0; i < chatPool.ActiveCount && i < chatPool.Items.Count; i++)
        {
            // Safe no-op on non-Agent bubbles because deliveryStatusText is hidden unless Agent
            if (chatPool.Items[i] != null && chatPool.Items[i] == lastAgentBubble)
                chatPool.Items[i].SetDeliveryState(ChatDeliveryState.Read);
        }
    }

    /// <summary>
    /// 控制顶栏与聊天流底部的“对方正在输入…”状态，并在输入期间平滑锁定发送/跳过按钮：
    /// - isTyping = true：顶栏与底部三点气泡同步平滑淡入；
    /// - isTyping = false & softPauseBubble = true（犹豫删字停顿）：顶栏柔淡回常态，底部三点气泡原地平滑淡出但保留占位，零布局跳动；
    /// - isTyping = false & softPauseBubble = false（回复送达或中断）：立即收起底部气泡无缝衔接真实消息。
    /// </summary>
    public void SetPartnerTyping(bool isTyping, string senderName = null, Sprite contactAvatar = null, bool softPauseBubble = false)
    {
        bool stateChanged = isPartnerTypingHeader != isTyping;
        isPartnerTypingHeader = isTyping;

        if (phaseStatusText != null)
        {
            if (!hasCachedHeaderColor)
            {
                cachedHeaderStatusColor = phaseStatusText.color;
                hasCachedHeaderColor = true;
            }

            if (stateChanged)
                headerTransitionElapsed = 0f;

            if (isTyping)
            {
                if (stateChanged)
                {
                    headerTypingAnimTime = 0f;
                    lastTypingDotCount = 0;
                }
                int dotIdx = Mathf.Clamp(lastTypingDotCount, 0, HeaderTypingDotFrames.Length - 1);
                phaseStatusText.text = HeaderTypingDotFrames[dotIdx];
                Color c = TypingStatusColor;
                if (stateChanged) c.a = 0.32f;
                phaseStatusText.color = c;
            }
            else if (!string.IsNullOrEmpty(cachedHeaderStatusText))
            {
                phaseStatusText.text = cachedHeaderStatusText;
                Color c = cachedHeaderStatusColor;
                if (stateChanged) c.a = cachedHeaderStatusColor.a * 0.35f;
                phaseStatusText.color = c;
            }
        }

        if (isTyping)
        {
            if (sendButton != null) sendButton.interactable = false;
            if (endTurnButton != null) endTurnButton.interactable = false;

            if (typingIndicatorInstance == null && typingIndicatorPrefab != null && chatContentRoot != null)
            {
                chatPool?.EnsureInitialChildrenCleared();
                typingIndicatorInstance = Instantiate(typingIndicatorPrefab, chatContentRoot);
                typingIndicatorInstance.name = "TypingIndicatorView";
            }

            if (typingIndicatorInstance != null)
                typingIndicatorInstance.Show(senderName, contactAvatar != null ? contactAvatar : defaultPartnerAvatarSprite);

            if (!IsUserScrolledUp())
                RequestSmoothScrollToBottom();
        }
        else if (typingIndicatorInstance != null)
        {
            if (softPauseBubble)
                typingIndicatorInstance.PauseSoftly();
            else
                typingIndicatorInstance.Hide();
        }
    }

    public void ClearChat()
    {
        if (typingIndicatorInstance != null) typingIndicatorInstance.Hide();
        isPartnerTypingHeader = false;
        headerTransitionElapsed = HeaderTransitionDuration;
        lastTypingDotCount = -1;
        lastAgentBubble = null;
        isSmoothScrollingToBottom = false;
        HideNewMessagePill();
        chatPool?.ReleaseAll();
    }

    private bool IsUserScrolledUp()
    {
        if (chatScrollRect == null || chatScrollRect.content == null || chatScrollRect.viewport == null)
            return false;
        float overflow = chatScrollRect.content.rect.height - chatScrollRect.viewport.rect.height;
        if (overflow <= 24f) return false;
        return chatScrollRect.verticalNormalizedPosition > 0.08f;
    }

    private void RequestSmoothScrollToBottom()
    {
        Canvas.ForceUpdateCanvases();
        if (BattleCardMotion.Reduced) ScrollChatToBottomImmediate();
        else isSmoothScrollingToBottom = true;
    }

    private void ScrollChatToBottomImmediate()
    {
        isSmoothScrollingToBottom = false;
        Canvas.ForceUpdateCanvases();
        if (chatScrollRect != null)
            chatScrollRect.verticalNormalizedPosition = 0f;
    }

    private void JumpToLatestMessages()
    {
        HideNewMessagePill();
        RequestSmoothScrollToBottom();
    }

    private void ShowNewMessagePill(int count)
    {
        if (newMessagePillButton == null) return;
        newMessagePillButton.gameObject.SetActive(true);
        if (newMessagePillText != null)
        {
            newMessagePillText.font = UIFontHelper.ResolveDefaultFont();
            newMessagePillText.text = count > 1 ? $"↓ {count} 条新消息" : "↓ 有新消息";
        }
    }

    private void HideNewMessagePill()
    {
        unseenMessageCountWhileScrolledUp = 0;
        if (newMessagePillButton != null)
            newMessagePillButton.gameObject.SetActive(false);
    }

    /// <summary>刷新非对战轻互动模式（StoryChat）下的 1~3 条回复选项（对象池复用）</summary>
    public void RefreshStoryReplies(IReadOnlyList<StoryReplyOption> options, int selectedIndex)
    {
        if (storyReplyPool == null || !storyReplyPool.IsValid) return;

        int writeIndex = 0;
        if (options != null)
        {
            for (int i = 0; i < options.Count; i++)
            {
                if (options[i] == null) continue;
                StoryReplyOptionView view = storyReplyPool.Acquire(writeIndex);
                view.Bind(i, options[i], i == selectedIndex);
                writeIndex++;
            }
        }

        storyReplyPool.ReleaseRest(writeIndex);

        if (sendButton != null)
            sendButton.interactable = selectedIndex >= 0 && selectedIndex < writeIndex;
    }

    public void SetSelectedStoryReplyIndex(int selectedIndex)
    {
        int activeCount = storyReplyPool != null ? storyReplyPool.ActiveCount : 0;
        if (storyReplyPool != null)
        {
            for (int i = 0; i < activeCount && i < storyReplyPool.Items.Count; i++)
            {
                if (storyReplyPool.Items[i] != null)
                    storyReplyPool.Items[i].SetSelected(i == selectedIndex);
            }
        }

        if (sendButton != null)
            sendButton.interactable = selectedIndex >= 0 && selectedIndex < activeCount;
    }

    public void ShowEndOverlay(bool visible, string title, string detail, bool isVictory = true)
    {
        if (endOverlayRoot != null) endOverlayRoot.SetActive(visible);
        if (!visible) return;

        Font font = UIFontHelper.ResolveDefaultFont();
        if (endTitleText != null)
        {
            endTitleText.font = font;
            endTitleText.text = title;
        }
        if (endDetailText != null)
        {
            endDetailText.font = font;
            endDetailText.text = detail;
        }
        if (endBadgeText != null)
        {
            endBadgeText.font = font;
            endBadgeText.text = isVictory ? "★ 达成理解" : "▲ 会话中断";
            endBadgeText.color = isVictory
                ? new Color(0.863f, 0.220f, 0.416f, 1f)
                : new Color(0.839f, 0.251f, 0.275f, 1f);
        }
        if (endBadgeBg != null)
        {
            endBadgeBg.color = isVictory
                ? new Color(0.910f, 0.333f, 0.502f, 0.14f)
                : new Color(0.878f, 0.322f, 0.341f, 0.14f);
        }
        if (endRestartButton != null)
            endRestartButton.gameObject.SetActive(!isVictory);
        if (endContinueButton != null)
            endContinueButton.gameObject.SetActive(true);
    }

    private static void SetGroupActive(GameObject[] group, bool active)
    {
        if (group == null) return;
        for (int i = 0; i < group.Length; i++)
        {
            if (group[i] != null)
                group[i].SetActive(active);
        }
    }

    private void HandleConversationSelected(string conversationId) => ConversationSelected?.Invoke(conversationId);
    private void HandleMessageClicked(int index) => MessageClicked?.Invoke(index);
    private void HandleMessageHoverChanged(int index, bool hovering) => MessageHoverChanged?.Invoke(index, hovering);
    private void HandleStoryReplyClicked(int index) => StoryReplyClicked?.Invoke(index);
    private void HandleContextClueApplyAndRestart() => ContextClueApplyAndRestartRequested?.Invoke();
    private void HandleDraftSlotRemoved(int queueIdx) => DraftSlotRemoveRequested?.Invoke(queueIdx);
    private void HandleDraftSlotMoved(int queueIdx, int delta) => DraftSlotMoveRequested?.Invoke(queueIdx, delta);
    private void HandleDraftQueueCleared() => DraftQueueClearRequested?.Invoke();

    private void HandleInterpretationRequested(ContextClueInterpretationRequestedEvent evt)
    {
        if (evt.Entry == null || !evt.Entry.HasInterpretations) return;
        SessionCaseSO activeCase = ActiveCaseResolver != null ? ActiveCaseResolver() : null;
        ShowInterpretationModal(evt.Entry, evt.SourceLabel, evt.SourceLinkId, activeCase);
    }

    private void HandleInterpretationChanged(ContextClueInterpretationChangedEvent evt)
    {
        RefreshContextClueHeaderButton();
    }

    private void HandleInterpretationConfirmed(
        ContextClueEntry entry,
        ClueInterpretationEntry chosen,
        bool isNew,
        bool mountedNow)
    {
        RefreshContextClueHeaderButton();
        if (entry == null || chosen == null) return;
        contextPillPopElapsed = 0f;
        string mountHint = mountedNow ? "下次开战或重开生效" : "在「上下文」选择后生效";
        string badge = !string.IsNullOrWhiteSpace(chosen.ruleBadgeName) ? chosen.ruleBadgeName.Trim() : chosen.DisplayStanceName;
        ShowHudToast($"✦ 已收录「{badge}」· {entry.ScopeLabel} · {mountHint}");
    }

    #region 战斗与上下文界面

    private void InitializeBattleUi()
    {
        var ui = Resources.Load<BattleUIPrefabs>("UI/BattleUIPrefabs");
        if (ui == null)
        {
            Debug.LogError("缺少 Resources/UI/BattleUIPrefabs，无法初始化战斗与上下文界面。", this);
            return;
        }
        if (battleUISkin == null) battleUISkin = ui.defaultSkin;

        Transform overlay = ResolveOverlayRoot();
        contextCluePopup = Instantiate(ui.context, overlay);
        contextCluePopup.ApplyAndRestartRequested += HandleContextClueApplyAndRestart;
        clueInterpretationModal = Instantiate(ui.interpretation, overlay);
        clueInterpretationModal.Initialize(battleUISkin);
        clueInterpretationModal.InterpretationConfirmed += HandleInterpretationConfirmed;
        statusBuffTooltip = Instantiate(ui.tooltip, overlay);
        statusBuffTooltip.Initialize(battleUISkin);

        hudToastCg = Instantiate(ui.toast, overlay);
        hudToastRoot = hudToastCg.gameObject;
        hudToastText = hudToastRoot.GetComponentInChildren<Text>(true);

        Transform header = transform.Find("ChatWindowFrame/ChatHeaderSlot");
        if (header != null)
        {
            contextClueHeaderButton = Instantiate(ui.header, header);
            contextClueHeaderRect = (RectTransform)contextClueHeaderButton.transform;
            contextClueHeaderBg = contextClueHeaderButton.image;
            contextClueHeaderText = contextClueHeaderButton.GetComponentInChildren<Text>(true);
            contextClueHeaderButton.onClick.AddListener(() => ContextClueButtonClicked?.Invoke());
            RefreshContextClueHeaderButton();
        }

        Transform chat = transform.Find("ChatWindowFrame/ChatCanvasSlot");
        if (chat != null)
        {
            draftQueueBar = Instantiate(ui.draftQueue, chat);
            draftQueueBar.Initialize(battleUISkin);
            draftQueueBar.SlotRemoveRequested += HandleDraftSlotRemoved;
            draftQueueBar.SlotMoveRequested += HandleDraftSlotMoved;
            draftQueueBar.ClearRequested += HandleDraftQueueCleared;
            draftQueueBar.SetVisible(false);
            distanceTrackPanelRect = chat.Find("DistanceTrackPanel") as RectTransform;
            drawPileButtonRect = chat.Find("Btn_DrawPile") as RectTransform;
            rightPileButtonsRect = chat.Find("RightPileButtonsGroup") as RectTransform;
            Transform intent = chat.Find("StatusIntentBanner/IntentCard");
            if (intent != null)
            {
                partnerBuffBar = Instantiate(ui.partnerBuffs, intent);
                partnerBuffBar.Initialize(battleUISkin, statusBuffTooltip);
            }
        }

        Transform toolbar = transform.Find("ChatWindowFrame/ComposerSlot/ComposerToolbarSlot");
        if (toolbar != null)
        {
            leftToolsGroupRect = toolbar.Find("LeftToolsGroup") as RectTransform;
            if (leftToolsGroupRect != null)
                leftToolsGroupHlg = leftToolsGroupRect.GetComponent<HorizontalLayoutGroup>();
            centerStatusPillsRect = toolbar.Find("CenterStatusPills") as RectTransform;
            CreatePlanBar();
            agentBuffBar = Instantiate(ui.agentBuffs, toolbar);
            agentBuffBar.Initialize(battleUISkin, statusBuffTooltip);
            var buffRect = (RectTransform)agentBuffBar.transform;
            buffRect.anchoredPosition = new Vector2(236f, 0f);
            buffRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 248f);
        }
    }

    private void ApplyBattleSpaceLayout(bool isBattle)
    {
        if (draftQueueBar != null)
            draftQueueBar.SetVisible(isBattle);

        // ChatCanvasSlot 底部：52px 草稿栏占 y: 6..58，DistanceTrackPanel 上移至 y: 64..166，完整保留 226px 手牌区
        if (distanceTrackPanelRect != null)
        {
            distanceTrackPanelRect.anchoredPosition = isBattle ? new Vector2(0f, 64f) : new Vector2(0f, 10f);
            distanceTrackPanelRect.sizeDelta = isBattle ? new Vector2(780f, 102f) : new Vector2(780f, 108f);
        }
        if (drawPileButtonRect != null)
            drawPileButtonRect.anchoredPosition = isBattle ? new Vector2(24f, 91f) : new Vector2(24f, 36f);
        if (rightPileButtonsRect != null)
            rightPileButtonsRect.anchoredPosition = isBattle ? new Vector2(-24f, 69f) : new Vector2(-24f, 18f);

        // ComposerToolbarSlot 水平防拥挤分配：
        // Five 38px tools + four 4px gaps. Keep 10px before and after the buff area.
        // Battle: LeftTools(20..226) | AgentBuffBar(236..484) | CenterStatusPills(494..1090) | RightActions(1108..1368)
        if (leftToolsGroupRect != null)
        {
            leftToolsGroupRect.anchoredPosition = isBattle ? new Vector2(20f, 0f) : new Vector2(24f, 0f);
            leftToolsGroupRect.sizeDelta = isBattle ? new Vector2(206f, 40f) : new Vector2(240f, 40f);
        }
        if (leftToolsGroupHlg != null)
            leftToolsGroupHlg.spacing = isBattle ? 4f : 12f;

        if (centerStatusPillsRect != null)
            centerStatusPillsRect.anchoredPosition = isBattle ? new Vector2(96f, 0f) : new Vector2(-10f, 0f);
    }

    private Transform ResolveOverlayRoot()
    {
        Transform overlayRoot = transform.Find("PopupOverlayRoot");
        if (overlayRoot == null && externalLinkPopup != null)
            overlayRoot = externalLinkPopup.transform.parent;
        return overlayRoot != null ? overlayRoot : transform;
    }

    private void UpdateContextClueHeaderPosition(bool isBattle)
    {
        if (contextClueHeaderRect == null) return;
        // Battle 模式让位给 ContextTurnPill（宽 204，位于右侧 -190）；非对战模式直接紧邻窗口三键
        contextClueHeaderRect.anchoredPosition = isBattle
            ? new Vector2(-406f, 0f)
            : new Vector2(-176f, 0f);
    }

    private void RefreshContextClueHeaderButton()
    {
        if (contextClueHeaderText == null || contextClueHeaderBg == null) return;

        int collected = ContextClueManager.CollectedCount;
        int mounted = ContextClueManager.MountedCount;
        int cost = ContextClueManager.ComputeMountedTurnCost(ActiveCaseResolver?.Invoke());


        if (mounted > 0)
        {
            contextClueHeaderBg.color = new Color(0.878f, 0.933f, 0.996f, 1f);
            contextClueHeaderText.color = new Color(0.114f, 0.365f, 0.816f, 1f);
            string costPart = cost > 0 ? $" (-{cost}轮)" : string.Empty;
            contextClueHeaderText.text = $"✦ 上下文 {mounted}/{collected}{costPart}";
        }
        else if (collected > 0)
        {
            contextClueHeaderBg.color = new Color(0.996f, 0.953f, 0.816f, 1f);
            contextClueHeaderText.color = new Color(0.706f, 0.325f, 0.035f, 1f);
            contextClueHeaderText.text = $"✦ 上下文 {collected} 待选";
        }
        else
        {
            contextClueHeaderBg.color = new Color32(234, 238, 228, 255);
            contextClueHeaderText.color = new Color32(76, 99, 86, 255);
            contextClueHeaderText.text = "上下文 0";
        }
    }

    private void HandleContextClueCollected(ContextClueCollectedEvent evt)
    {
        RefreshContextClueHeaderButton();
        if (evt.IsNewlyCollected)
        {
            contextPillPopElapsed = 0f;
            if (!IsExternalLinkPopupVisible && evt.Entry != null)
            {
                string costDesc = evt.Entry.contextTurnCost > 0 ? $"挂载消耗 -{evt.Entry.contextTurnCost} 轮" : "不占用轮数";
                ShowHudToast($"✦ 已提取上下文「{evt.Entry.DisplayTitle}」· {costDesc}");
            }
        }
    }

    private void HandleContextClueMountChanged(ContextClueMountChangedEvent evt)
    {
        RefreshContextClueHeaderButton();
    }

    public void ShowHudToast(string message)
    {
        if (hudToastRoot == null || hudToastText == null || string.IsNullOrWhiteSpace(message)) return;
        hudToastText.text = message;
        hudToastRoot.transform.SetAsLastSibling();
        hudToastRoot.SetActive(true);
        if (hudToastCg != null) hudToastCg.alpha = 0f;
        hudToastTimer = 0f;
    }

    private void UpdateContextClueFeedbackAnimations(float dt)
    {
        if (contextPillPopElapsed >= 0f && contextClueHeaderRect != null)
        {
            contextPillPopElapsed += dt;
            float t = Mathf.Clamp01(contextPillPopElapsed / 0.32f);
            Vector2 pos = contextClueHeaderRect.anchoredPosition;
            pos.y = Mathf.Round(Mathf.Sin(t * Mathf.PI) * 4f);
            contextClueHeaderRect.anchoredPosition = pos;
            if (t >= 1f) contextPillPopElapsed = -1f;
        }

        if (hudToastTimer >= 0f && hudToastRoot != null)
        {
            hudToastTimer += dt;
            if (hudToastTimer < 0.14f)
            {
                if (hudToastCg != null) hudToastCg.alpha = hudToastTimer / 0.14f;
            }
            else if (hudToastTimer < 2.25f)
            {
                if (hudToastCg != null) hudToastCg.alpha = 1f;
            }
            else
            {
                float fade = (hudToastTimer - 2.25f) / 0.25f;
                if (hudToastCg != null) hudToastCg.alpha = Mathf.Clamp01(1f - fade);
                if (fade >= 1f)
                {
                    hudToastRoot.SetActive(false);
                    hudToastTimer = -1f;
                }
            }
        }
    }

    #endregion
}
