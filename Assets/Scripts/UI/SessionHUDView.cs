using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 战斗界面总控视图：
/// 只负责把状态渲染到聊天气泡式 UI 各模块，并把交互事件向上抛出，不包含任何游戏规则。
/// </summary>
public class SessionHUDView : MonoBehaviour
{
    [Header("核心预制体")]
    [SerializeField] private MessageItemView messageItemPrefab;
    [SerializeField] private ChatBubbleView chatBubblePrefab;
    [SerializeField] private StoryReplyOptionView storyReplyOptionPrefab;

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
    [SerializeField] private GameObject endOverlayRoot;
    [SerializeField] private Image endBadgeBg;
    [SerializeField] private Text endBadgeText;
    [SerializeField] private Text endTitleText;
    [SerializeField] private Text endDetailText;
    [SerializeField] private Button endRestartButton;
    [SerializeField] private Button endContinueButton;

    // 统一泛型对象池：复用手牌、历史气泡与剧情回复选项
    private UIPool<MessageItemView> handPool;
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
    private static readonly Color TypingStatusBlue = new Color(0.231f, 0.510f, 0.965f, 1f);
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

    public bool IsPilePopupVisible => pileViewerPopup != null && pileViewerPopup.IsVisible;
    public bool IsExternalLinkPopupVisible => externalLinkPopup != null && externalLinkPopup.IsVisible;

    public void HideExternalLinkPopup()
    {
        if (externalLinkPopup != null) externalLinkPopup.Hide();
    }

    private void Awake()
    {
        handPool = new UIPool<MessageItemView>(
            messageItemPrefab,
            handContainer,
            onCreated: item =>
            {
                item.Clicked += HandleMessageClicked;
                item.HoverChanged += HandleMessageHoverChanged;
            },
            onDispose: item =>
            {
                item.Clicked -= HandleMessageClicked;
                item.HoverChanged -= HandleMessageHoverChanged;
            });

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
            newMessagePillButton.gameObject.SetActive(false);
        }

        SetSelectedHandIndex(-1, false);
        ShowEndOverlay(false, "", "", true);
    }

    private void OnDestroy()
    {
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

            HidePilePopup();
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

        // 非对战模式隐藏心防横幅与距离轨道后，自动扩展聊天气泡视口高度
        if (chatFeedRect != null)
        {
            chatFeedRect.offsetMin = isBattle ? new Vector2(0f, 146f) : new Vector2(0f, 12f);
            chatFeedRect.offsetMax = isBattle ? new Vector2(0f, -98f) : new Vector2(0f, -12f);
        }

        if (!isBattle)
            HidePilePopup();
    }

    /// <summary>切会话时重置进度条缓动标志，让新会话的心防/稳定度立即对齐</summary>
    public void ResetBarSmoothing()
    {
        hasInitializedBars = false;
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
        Sprite contactAvatar = null)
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
                phaseStatusText.color = TypingStatusBlue;
            }
            else
            {
                phaseStatusText.text = normalStatus;
                phaseStatusText.color = cachedHeaderStatusColor;
            }
        }

        if (contextTurnText != null && mode == ConversationMode.Battle)
        {
            contextTurnText.text = maxContextTurns > 0
                ? $"上下文轮数：{currentTurn} / {maxContextTurns}"
                : $"上下文轮数：{currentTurn}";
        }
    }

    private void Update()
    {
        if (!Application.isPlaying) return;
        float speed = Time.unscaledDeltaTime * 9f;

        if (barrierBarFillImage != null)
        {
            float cur = Mathf.Lerp(barrierBarFillImage.fillAmount, targetBarrierFill, speed);
            barrierBarFillImage.fillAmount = cur;
            Color warmRose = new Color(0.941f, 0.369f, 0.533f, 1f);
            Color iceBlue = new Color(0.243f, 0.584f, 0.941f, 1f);
            barrierBarFillImage.color = Color.Lerp(warmRose, iceBlue, cur);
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
            Color c = TypingStatusBlue;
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
            Color warmRose = new Color(0.941f, 0.369f, 0.533f, 1f);
            Color iceBlue = new Color(0.243f, 0.584f, 0.941f, 1f);
            barrierBarFillImage.color = Color.Lerp(warmRose, iceBlue, ratio);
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
        if (drawPileButtonText != null) drawPileButtonText.text = $"待抽池 ({drawCount})";
        if (discardPileButtonText != null) discardPileButtonText.text = $"弃置池 ({discardCount})";
        if (exhaustPileButtonText != null) exhaustPileButtonText.text = $"已消耗 ({exhaustCount})";
        if (endTurnButton != null) endTurnButton.interactable = canEndTurn;
    }

    public void PreviewTokenCost(int cost)
    {
        if (tokenMeterView != null)
            tokenMeterView.SetPreviewSpend(cost);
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

    public void RefreshHand(
        IReadOnlyList<MessageInstance> hand,
        int currentDistance,
        int maxDistance,
        int currentBarrier,
        int currentTokens)
    {
        if (handPool == null || !handPool.IsValid) return;

        int writeIndex = 0;
        if (hand != null)
        {
            for (int i = 0; i < hand.Count; i++)
            {
                MessageInstance instance = hand[i];
                if (instance == null || instance.Data == null) continue;

                MessageItemView item = handPool.Acquire(writeIndex);
                item.name = $"MsgItem_{i}_{instance.Data.id}";

                DistanceFitState fit = instance.Data.EvaluateFit(currentDistance, maxDistance, currentBarrier);
                bool canAfford = currentTokens >= instance.Data.tokenCost;

                item.Bind(i, instance, fit, canAfford, currentDistance, maxDistance, currentBarrier);
                writeIndex++;
            }
        }

        handPool.ReleaseRest(writeIndex);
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
    public void LoadChatHistory(IReadOnlyList<ChatLogEntry> entries)
    {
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

        ScrollChatToBottomImmediate();
    }

    public void PushChatMessage(
        ChatSenderRole role,
        string senderName,
        string content,
        ChatDeliveryState deliveryState = ChatDeliveryState.None,
        bool playPopIn = true)
    {
        if (chatPool == null || !chatPool.IsValid) return;

        bool wasScrolledUp = IsUserScrolledUp();
        ChatBubbleView bubble = chatPool.AcquireNext();
        bubble.Bind(role, senderName, content, deliveryState);
        if (playPopIn) bubble.PlayPopIn();

        if (role == ChatSenderRole.Agent)
            lastAgentBubble = bubble;

        if (typingIndicatorInstance != null && typingIndicatorInstance.IsShowing)
            typingIndicatorInstance.transform.SetAsLastSibling();

        if (wasScrolledUp && role == ChatSenderRole.Partner)
        {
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
                Color c = TypingStatusBlue;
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
        isSmoothScrollingToBottom = true;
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
}
