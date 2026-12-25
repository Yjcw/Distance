using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 神经中枢（编排控制层）：
/// 唯一持有 SessionStateMachine 的 MonoBehaviour。
/// 负责把 UI 点击与键盘快捷键转成状态机指令，再把最新状态同步回 SessionHUDView。
/// </summary>
public class SessionController : MonoBehaviour
{
    [Header("核心配置与界面引用")]
    [SerializeField] private SessionCaseSO activeCase;
    [SerializeField] private SessionHUDView hudView;

    private readonly SessionStateMachine stateMachine = new SessionStateMachine();
    private int? hoveredPreviewDistance;

    public SessionStateMachine StateMachine => stateMachine;

    public void SetupReferences(SessionCaseSO caseAsset, SessionHUDView hud)
    {
        activeCase = caseAsset;
        hudView = hud;
    }

    private void Awake()
    {
        if (hudView == null)
            hudView = FindFirstObjectByType<SessionHUDView>();
    }

    private void OnEnable()
    {
        if (hudView != null)
        {
            hudView.MessageClicked += HandleMessageClicked;
            hudView.MessageHoverChanged += HandleMessageHoverChanged;
            hudView.EndTurnClicked += HandleEndTurnClicked;
            hudView.RestartClicked += RestartSession;
            hudView.PileViewRequested += HandlePileViewRequested;
        }
    }

    private void OnDisable()
    {
        if (hudView != null)
        {
            hudView.MessageClicked -= HandleMessageClicked;
            hudView.MessageHoverChanged -= HandleMessageHoverChanged;
            hudView.EndTurnClicked -= HandleEndTurnClicked;
            hudView.RestartClicked -= RestartSession;
            hudView.PileViewRequested -= HandlePileViewRequested;
        }
    }

    private void Start()
    {
        RestartSession();
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (kb.escapeKey.wasPressedThisFrame && hudView != null && hudView.IsPilePopupVisible)
        {
            hudView.HidePilePopup();
            return;
        }

        if (kb.rKey.wasPressedThisFrame)
        {
            RestartSession();
            return;
        }

        if (hudView != null && hudView.IsPilePopupVisible) return;
        if (stateMachine.CurrentPhase != SessionPhase.AgentTurn) return;

        if (kb.spaceKey.wasPressedThisFrame)
        {
            HandleEndTurnClicked();
            return;
        }

        // 1~6 数字键快捷发送对应位置的待发消息
        if (kb.digit1Key.wasPressedThisFrame) HandleMessageClicked(0);
        else if (kb.digit2Key.wasPressedThisFrame) HandleMessageClicked(1);
        else if (kb.digit3Key.wasPressedThisFrame) HandleMessageClicked(2);
        else if (kb.digit4Key.wasPressedThisFrame) HandleMessageClicked(3);
        else if (kb.digit5Key.wasPressedThisFrame) HandleMessageClicked(4);
        else if (kb.digit6Key.wasPressedThisFrame) HandleMessageClicked(5);
    }

    [ContextMenu("调试：重开当前会话")]
    public void RestartSession()
    {
        if (activeCase == null)
        {
            Debug.LogWarning("[SessionController] 未配置 activeCase（SessionCaseSO），请在 Inspector 中拖入关卡资产。");
            return;
        }

        hoveredPreviewDistance = null;
        stateMachine.StartSession(activeCase);

        if (hudView != null)
        {
            hudView.HidePilePopup();
            hudView.ClearChat();
            hudView.ShowEndOverlay(false, "", "");
            if (!string.IsNullOrEmpty(activeCase.briefingText))
            {
                hudView.PushChatMessage(ChatSenderRole.System, "任务简报", activeCase.briefingText);
            }
            hudView.PushChatMessage(
                ChatSenderRole.System,
                "",
                $"—— 第 {stateMachine.Context.CurrentContextTurn} 轮上下文开始（轨道 0~{stateMachine.Context.MaxDistance}）——");
        }

        SyncAll();
    }

    private void HandleMessageHoverChanged(int handIndex, bool hovering)
    {
        int previewTokenCost = 0;
        if (!hovering || stateMachine.CurrentPhase != SessionPhase.AgentTurn)
        {
            hoveredPreviewDistance = null;
        }
        else
        {
            MessagePreview preview = stateMachine.PreviewMessage(handIndex);
            hoveredPreviewDistance = preview != null && preview.CanSend
                ? (int?)preview.PredictedDistance
                : null;

            var hand = stateMachine.Context.Hand;
            if (hand != null && handIndex >= 0 && handIndex < hand.Count && hand[handIndex]?.Data != null)
            {
                if (preview == null || preview.FitState != DistanceFitState.Locked)
                    previewTokenCost = hand[handIndex].Data.tokenCost;
            }
        }

        if (hudView != null) hudView.PreviewTokenCost(previewTokenCost);
        RefreshTrackOnly();
    }

    private void HandleMessageClicked(int handIndex)
    {
        if (stateMachine.CurrentPhase != SessionPhase.AgentTurn) return;

        SendMessageResult res = stateMachine.SendMessage(handIndex);
        if (res == null || !res.Success)
        {
            if (res != null && !string.IsNullOrEmpty(res.FailureReason))
                Debug.Log($"[Session] 无法发送：{res.FailureReason}");
            return;
        }

        hoveredPreviewDistance = null;

        if (hudView != null && res.SentMessage != null)
        {
            hudView.PushChatMessage(ChatSenderRole.Agent, "AGENT", res.SentMessage.GetAgentLine());

            string partnerReply = ResolvePartnerReply(res.SentMessage.Data, res.FitState);
            if (!string.IsNullOrEmpty(partnerReply))
                hudView.PushChatMessage(ChatSenderRole.Partner, "对方", partnerReply);

            hudView.PushChatMessage(ChatSenderRole.System, "", res.Summary);
        }

        SyncAll();
    }

    private void HandleEndTurnClicked()
    {
        if (stateMachine.CurrentPhase != SessionPhase.AgentTurn) return;

        hoveredPreviewDistance = null;
        PartnerTurnResult partnerRes = stateMachine.EndAgentTurn();

        if (hudView != null)
        {
            if (partnerRes != null)
            {
                string reply = partnerRes.Intent != null
                    ? (partnerRes.Hit ? partnerRes.Intent.hitReplyLine : partnerRes.Intent.missReplyLine)
                    : null;

                if (!string.IsNullOrEmpty(reply))
                    hudView.PushChatMessage(ChatSenderRole.Partner, "对方", reply);

                hudView.PushChatMessage(ChatSenderRole.System, "", partnerRes.Summary);
            }

            if (stateMachine.Context.Outcome == SessionOutcome.Ongoing)
            {
                hudView.PushChatMessage(
                    ChatSenderRole.System,
                    "",
                    $"—— 第 {stateMachine.Context.CurrentContextTurn} 轮上下文开始 ——");
            }
        }

        SyncAll();
    }

    private void SyncAll()
    {
        if (hudView == null || stateMachine.Context.CaseConfig == null) return;

        SessionContext ctx = stateMachine.Context;
        bool isAgentTurn = stateMachine.CurrentPhase == SessionPhase.AgentTurn;

        hudView.RefreshHeader(ctx.CaseConfig.caseTitle, stateMachine.CurrentPhase, ctx.CurrentContextTurn, ctx.MaxContextTurns);
        hudView.RefreshBarrierAndIntent(ctx.CurrentBarrier, ctx.MaxBarrier, ctx.CurrentIntent, ctx.MaxDistance);
        hudView.RefreshDistanceTrack(ctx.CurrentDistance, ctx.MaxDistance, ctx.ZeroDistanceUnlocked, ctx.CurrentIntent, hoveredPreviewDistance);
        hudView.RefreshActionBar(ctx.CurrentStability, ctx.MaxStability, ctx.CurrentTokens, ctx.MaxTokens, ctx.DrawPile.Count, ctx.DiscardPile.Count, ctx.ExhaustPile.Count, isAgentTurn);
        hudView.RefreshHand(ctx.Hand, ctx.CurrentDistance, ctx.MaxDistance, ctx.CurrentBarrier, ctx.CurrentTokens);

        if (ctx.Outcome == SessionOutcome.Completed)
        {
            hudView.ShowEndOverlay(
                true,
                "会话完成 · 真心已送达",
                $"共消耗 {ctx.CurrentContextTurn} 轮上下文 · 剩余连接稳定度 {ctx.CurrentStability} / {ctx.MaxStability}");
        }
        else if (ctx.Outcome == SessionOutcome.Failed)
        {
            string reasonText = ctx.FailReason == SessionFailReason.ContextOverflow
                ? $"上下文窗口已达上限（{ctx.MaxContextTurns} 轮），会话被截断。"
                : "连接稳定度归零，对话中断。";
            hudView.ShowEndOverlay(true, "会话中断 · 任务未完成", reasonText);
        }
        else
        {
            hudView.ShowEndOverlay(false, "", "");
        }
    }

    private void HandlePileViewRequested(MessagePileKind pileKind)
    {
        if (hudView == null || stateMachine.Context.CaseConfig == null) return;
        SessionContext ctx = stateMachine.Context;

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

    private void RefreshTrackOnly()
    {
        if (hudView == null || stateMachine.Context.CaseConfig == null) return;
        SessionContext ctx = stateMachine.Context;
        hudView.RefreshDistanceTrack(ctx.CurrentDistance, ctx.MaxDistance, ctx.ZeroDistanceUnlocked, ctx.CurrentIntent, hoveredPreviewDistance);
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
