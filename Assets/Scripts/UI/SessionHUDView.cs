using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 基础战斗界面的总控视图：
/// 只负责把状态渲染到 6 大区域，并把按钮/消息点击事件向上抛出，不包含任何游戏规则。
/// </summary>
public class SessionHUDView : MonoBehaviour
{
    [Header("主题与预制体（替换美术只需换主题或编辑 Prefab）")]
    [SerializeField] private UIThemeSO theme;
    [SerializeField] private MessageItemView messageItemPrefab;
    [SerializeField] private ChatBubbleView chatBubblePrefab;

    [Header("区域 1：顶栏 TopHeader")]
    [SerializeField] private Image windowBackgroundImage;
    [SerializeField] private Image headerBackgroundImage;
    [SerializeField] private Text caseTitleText;
    [SerializeField] private Text phaseStatusText;
    [SerializeField] private Text contextTurnText;
    [SerializeField] private Button restartButton;

    [Header("区域 2：心防与对方意图 StatusIntentBand")]
    [SerializeField] private Image barrierPanelImage;
    [SerializeField] private Image barrierBarTrackImage;
    [SerializeField] private Image barrierBarFillImage;
    [SerializeField] private Text barrierValueText;
    [SerializeField] private Text barrierNumericBadgeText;
    [SerializeField] private Image intentPanelImage;
    [SerializeField] private Text intentTitleText;
    [SerializeField] private Text intentDescText;

    [Header("区域 3：聊天记录窗口 ChatWindowPanel")]
    [SerializeField] private Image chatAreaBackgroundImage;
    [SerializeField] private ScrollRect chatScrollRect;
    [SerializeField] private Transform chatContentRoot;

    [Header("区域 4：动态心理距离轨道 DistanceTrackPanel")]
    [SerializeField] private Image trackPanelImage;
    [SerializeField] private DistanceTrackView distanceTrackView;

    [Header("区域 5：资源与操作栏 AgentActionBar")]
    [SerializeField] private Image actionBarPanelImage;
    [SerializeField] private Image stabilityBarTrackImage;
    [SerializeField] private Image stabilityBarFillImage;
    [SerializeField] private Text stabilityValueText;
    [SerializeField] private Text tokenValueText;
    [SerializeField] private TokenMeterView tokenMeterView;
    [SerializeField] private Text pileCountText;
    [SerializeField] private Button drawPileButton;
    [SerializeField] private Text drawPileButtonText;
    [SerializeField] private Button discardPileButton;
    [SerializeField] private Text discardPileButtonText;
    [SerializeField] private Button exhaustPileButton;
    [SerializeField] private Text exhaustPileButtonText;
    [SerializeField] private Button endTurnButton;
    [SerializeField] private Text endTurnButtonText;

    [Header("区域 6：底部待发消息栏 HandMessageBar")]
    [SerializeField] private Image handPanelImage;
    [SerializeField] private Transform handContainer;

    [Header("弹窗与结局覆盖层")]
    [SerializeField] private PileViewerPopup pileViewerPopup;
    [SerializeField] private GameObject endOverlayRoot;
    [SerializeField] private Text endTitleText;
    [SerializeField] private Text endDetailText;
    [SerializeField] private Button endRestartButton;

    private readonly List<MessageItemView> spawnedHandItems = new List<MessageItemView>();
    private float targetBarrierFill = 1f;
    private float targetStabilityFill = 1f;
    private bool hasInitializedBars;

    public event Action<int> MessageClicked;
    public event Action<int, bool> MessageHoverChanged;
    public event Action EndTurnClicked;
    public event Action RestartClicked;
    public event Action<MessagePileKind> PileViewRequested;

    public UIThemeSO Theme => theme;
    public bool IsPilePopupVisible => pileViewerPopup != null && pileViewerPopup.IsVisible;

    private void Awake()
    {
        if (endTurnButton != null)
            endTurnButton.onClick.AddListener(() => EndTurnClicked?.Invoke());
        if (restartButton != null)
            restartButton.onClick.AddListener(() => RestartClicked?.Invoke());
        if (endRestartButton != null)
            endRestartButton.onClick.AddListener(() => RestartClicked?.Invoke());
        if (drawPileButton != null)
            drawPileButton.onClick.AddListener(() => PileViewRequested?.Invoke(MessagePileKind.Draw));
        if (discardPileButton != null)
            discardPileButton.onClick.AddListener(() => PileViewRequested?.Invoke(MessagePileKind.Discard));
        if (exhaustPileButton != null)
            exhaustPileButton.onClick.AddListener(() => PileViewRequested?.Invoke(MessagePileKind.Exhaust));

        ApplyTheme();
        ShowEndOverlay(false, "", "");
    }

    public void SetupPileViewerReferences(
        Button drawBtn,
        Text drawTxt,
        Button discardBtn,
        Text discardTxt,
        Button exhaustBtn,
        Text exhaustTxt,
        PileViewerPopup popup)
    {
        drawPileButton = drawBtn;
        drawPileButtonText = drawTxt;
        discardPileButton = discardBtn;
        discardPileButtonText = discardTxt;
        exhaustPileButton = exhaustBtn;
        exhaustPileButtonText = exhaustTxt;
        pileViewerPopup = popup;
    }

    public void SetupReferences(
        UIThemeSO uiTheme,
        MessageItemView messagePrefab,
        ChatBubbleView bubblePrefab,
        Image windowBg,
        Image headerBg,
        Text titleTxt,
        Text phaseTxt,
        Text contextTxt,
        Button restartBtn,
        Image barrierPanel,
        Image barrierTrack,
        Image barrierFill,
        Text barrierValTxt,
        Image intentPanel,
        Text intentTitle,
        Text intentDesc,
        Image chatBg,
        ScrollRect scrollRect,
        Transform chatContent,
        Image trackPanel,
        DistanceTrackView trackView,
        Image actionPanel,
        Image stabilityTrack,
        Image stabilityFill,
        Text stabilityValTxt,
        Text tokenTxt,
        Text pileTxt,
        Button endTurnBtn,
        Text endTurnTxt,
        Image handPanel,
        Transform handRoot,
        GameObject overlayRoot,
        Text overlayTitle,
        Text overlayDetail,
        Button overlayRestartBtn)
    {
        theme = uiTheme;
        messageItemPrefab = messagePrefab;
        chatBubblePrefab = bubblePrefab;
        windowBackgroundImage = windowBg;
        headerBackgroundImage = headerBg;
        caseTitleText = titleTxt;
        phaseStatusText = phaseTxt;
        contextTurnText = contextTxt;
        restartButton = restartBtn;
        barrierPanelImage = barrierPanel;
        barrierBarTrackImage = barrierTrack;
        barrierBarFillImage = barrierFill;
        barrierValueText = barrierValTxt;
        intentPanelImage = intentPanel;
        intentTitleText = intentTitle;
        intentDescText = intentDesc;
        chatAreaBackgroundImage = chatBg;
        chatScrollRect = scrollRect;
        chatContentRoot = chatContent;
        trackPanelImage = trackPanel;
        distanceTrackView = trackView;
        actionBarPanelImage = actionPanel;
        stabilityBarTrackImage = stabilityTrack;
        stabilityBarFillImage = stabilityFill;
        stabilityValueText = stabilityValTxt;
        tokenValueText = tokenTxt;
        pileCountText = pileTxt;
        endTurnButton = endTurnBtn;
        endTurnButtonText = endTurnTxt;
        handPanelImage = handPanel;
        handContainer = handRoot;
        endOverlayRoot = overlayRoot;
        endTitleText = overlayTitle;
        endDetailText = overlayDetail;
        endRestartButton = overlayRestartBtn;
    }

    public void ApplyTheme()
    {
        if (theme == null) return;

        Font font = theme.ResolveFont();
        Sprite fillSprite = theme.ResolveFillSprite();

        if (windowBackgroundImage != null) windowBackgroundImage.color = theme.windowBackground;
        if (headerBackgroundImage != null) headerBackgroundImage.color = theme.headerBackground;
        if (barrierPanelImage != null) barrierPanelImage.color = theme.panelBackground;
        if (intentPanelImage != null) intentPanelImage.color = theme.panelBackground;
        if (chatAreaBackgroundImage != null) chatAreaBackgroundImage.color = theme.chatAreaBackground;
        if (trackPanelImage != null) trackPanelImage.color = theme.panelBackground;
        if (actionBarPanelImage != null) actionBarPanelImage.color = theme.panelBackground;
        if (handPanelImage != null) handPanelImage.color = theme.windowBackground;

        if (barrierBarTrackImage != null) barrierBarTrackImage.color = theme.barTrackBackground;
        if (barrierBarFillImage != null)
        {
            barrierBarFillImage.sprite = fillSprite;
            barrierBarFillImage.color = theme.barrierBarColor;
        }

        if (stabilityBarTrackImage != null) stabilityBarTrackImage.color = theme.barTrackBackground;
        if (stabilityBarFillImage != null)
        {
            stabilityBarFillImage.sprite = fillSprite;
            stabilityBarFillImage.color = theme.stabilityBarColor;
        }

        ApplyTextStyle(caseTitleText, font, theme.headerText);
        ApplyTextStyle(phaseStatusText, font, new Color(theme.headerText.r, theme.headerText.g, theme.headerText.b, 0.78f));
        ApplyTextStyle(contextTurnText, font, theme.headerText);
        ApplyTextStyle(barrierValueText, font, theme.primaryText);
        ApplyTextStyle(intentTitleText, font, theme.dangerColor);
        ApplyTextStyle(intentDescText, font, theme.secondaryText);
        ApplyTextStyle(stabilityValueText, font, theme.primaryText);
        ApplyTextStyle(tokenValueText, font, theme.tokenBadgeColor);
        ApplyTextStyle(pileCountText, font, theme.secondaryText);
        ApplyTextStyle(drawPileButtonText, font, theme.primaryText);
        ApplyTextStyle(discardPileButtonText, font, theme.primaryText);
        ApplyTextStyle(exhaustPileButtonText, font, theme.secondaryText);
        ApplyTextStyle(endTurnButtonText, font, Color.white);
        ApplyTextStyle(endTitleText, font, theme.primaryText);
        ApplyTextStyle(endDetailText, font, theme.secondaryText);
    }

    public void RefreshHeader(string caseTitle, SessionPhase phase, int currentTurn, int maxContextTurns)
    {
        if (caseTitleText != null) caseTitleText.text = caseTitle;

        if (phaseStatusText != null)
        {
            switch (phase)
            {
                case SessionPhase.AgentTurn: phaseStatusText.text = "● Agent 操作中"; break;
                case SessionPhase.PartnerTurn: phaseStatusText.text = "● 对方正在输入…"; break;
                case SessionPhase.Ended: phaseStatusText.text = "● 会话已结束"; break;
                default: phaseStatusText.text = "○ 待开始"; break;
            }
        }

        if (contextTurnText != null)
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
            distanceTrackView.Refresh(currentDistance, maxDistance, zeroUnlocked, currentIntent, previewDistance, theme);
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
        if (tokenValueText != null) tokenValueText.text = $"{currentTokens}/{maxTokens}";
        if (tokenMeterView != null)
        {
            tokenMeterView.Refresh(currentTokens, maxTokens);
            tokenMeterView.SetPreviewSpend(0);
        }
        if (pileCountText != null) pileCountText.text = $"待抽：{drawCount}   弃置：{discardCount}   消耗：{exhaustCount}";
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
            pileViewerPopup.Show(title, subtitle, items, hideTrueOrder, theme);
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
        if (handContainer == null || messageItemPrefab == null) return;

        for (int i = 0; i < spawnedHandItems.Count; i++)
        {
            if (spawnedHandItems[i] != null)
            {
                spawnedHandItems[i].Clicked -= HandleMessageClicked;
                spawnedHandItems[i].HoverChanged -= HandleMessageHoverChanged;
            }
        }
        spawnedHandItems.Clear();

        for (int i = handContainer.childCount - 1; i >= 0; i--)
        {
            Destroy(handContainer.GetChild(i).gameObject);
        }

        if (hand == null) return;

        for (int i = 0; i < hand.Count; i++)
        {
            MessageInstance instance = hand[i];
            if (instance == null || instance.Data == null) continue;

            MessageItemView item = Instantiate(messageItemPrefab, handContainer);
            item.name = $"MsgItem_{i}_{instance.Data.id}";
            DistanceFitState fit = instance.Data.EvaluateFit(currentDistance, maxDistance, currentBarrier);
            bool canAfford = currentTokens >= instance.Data.tokenCost;

            item.Bind(i, instance, fit, canAfford, currentDistance, maxDistance, currentBarrier, theme);
            item.Clicked += HandleMessageClicked;
            item.HoverChanged += HandleMessageHoverChanged;
            spawnedHandItems.Add(item);
        }
    }

    public void PushChatMessage(ChatSenderRole role, string senderName, string content)
    {
        if (chatContentRoot == null || chatBubblePrefab == null) return;

        ChatBubbleView bubble = Instantiate(chatBubblePrefab, chatContentRoot);
        bubble.Bind(role, senderName, content, theme);

        Canvas.ForceUpdateCanvases();
        if (chatScrollRect != null)
            chatScrollRect.verticalNormalizedPosition = 0f;
    }

    public void ClearChat()
    {
        if (chatContentRoot == null) return;
        for (int i = chatContentRoot.childCount - 1; i >= 0; i--)
        {
            Destroy(chatContentRoot.GetChild(i).gameObject);
        }
    }

    public void ShowEndOverlay(bool visible, string title, string detail)
    {
        if (endOverlayRoot != null) endOverlayRoot.SetActive(visible);
        if (endTitleText != null) endTitleText.text = title;
        if (endDetailText != null) endDetailText.text = detail;
    }

    private void HandleMessageClicked(int index) => MessageClicked?.Invoke(index);
    private void HandleMessageHoverChanged(int index, bool hovering) => MessageHoverChanged?.Invoke(index, hovering);

    private static void ApplyTextStyle(Text text, Font font, Color color)
    {
        if (text == null) return;
        if (font != null) text.font = font;
        text.color = color;
    }
}
