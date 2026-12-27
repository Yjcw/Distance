using System;
using UnityEngine;
using UnityEngine.UI;

public class ContextCluePopup : CluePopupView
{
    [SerializeField] private Text summaryText;
    [SerializeField] private Text feedbackText;
    [SerializeField] private Button applyRestartButton;
    [SerializeField] private ScrollRect scrollRect;
    [SerializeField] private Text emptyHintText;
    [SerializeField] private ContextClueRowView rowPrefab;
    private UIPool<ContextClueRowView> rows;
    private bool pendingRefresh;
    private SessionCaseSO boundCase;
    private bool boundIsInActiveBattle;
    private string boundAppliedSignature = string.Empty;
    private string focusedClueId;
    private static readonly Color AccentBlue = new Color(0.180f, 0.467f, 0.918f, 1f);

    public event Action ApplyAndRestartRequested;

    protected override void Awake()
    {
        base.Awake();
        foreach (var label in GetComponentsInChildren<Text>(true))
            if (label.name == "Subtitle")
                label.text = "每场可带入一条线索。更换只影响下次开战，已收录的解读会保留。";
        rows = new UIPool<ContextClueRowView>(rowPrefab, scrollRect.content,
            onCreated: row => row.Initialize(HandleToggleMountClicked, HandleInterpretationSwitchClicked),
            preserveChildren: true);
        applyRestartButton.onClick.AddListener(() =>
        {
            ClearSelection();
            Hide();
            ApplyAndRestartRequested?.Invoke();
        });
    }

    private void OnEnable()
    {
        GameEventBus.Subscribe<ContextClueCollectedEvent>(HandleClueDataChanged);
        GameEventBus.Subscribe<ContextClueMountChangedEvent>(HandleMountDataChanged);
        GameEventBus.Subscribe<ContextClueInterpretationChangedEvent>(HandleInterpretationDataChanged);
    }

    private void OnDisable()
    {
        GameEventBus.Unsubscribe<ContextClueCollectedEvent>(HandleClueDataChanged);
        GameEventBus.Unsubscribe<ContextClueMountChangedEvent>(HandleMountDataChanged);
        GameEventBus.Unsubscribe<ContextClueInterpretationChangedEvent>(HandleInterpretationDataChanged);
    }

    private void HandleClueDataChanged(ContextClueCollectedEvent evt)
    {
        pendingRefresh = true;
    }

    private void HandleMountDataChanged(ContextClueMountChangedEvent evt)
    {
        pendingRefresh = true;
    }

    private void HandleInterpretationDataChanged(ContextClueInterpretationChangedEvent evt)
    {
        pendingRefresh = true;
    }

    // 切换已挂载的视角同时触发两种通知，每帧只刷新一次。
    private void LateUpdate()
    {
        if (pendingRefresh && IsVisible) RebuildList();
    }

    public void Show(SessionCaseSO activeCase, bool isInActiveBattle, string appliedSignature, string focusClueId = null)
    {
        boundCase = activeCase;
        boundIsInActiveBattle = isInActiveBattle;
        boundAppliedSignature = appliedSignature ?? string.Empty;
        focusedClueId = focusClueId;
        if (feedbackText != null) feedbackText.gameObject.SetActive(false);
        Open();
        RebuildList();
        scrollRect.StopMovement();
        scrollRect.content.anchoredPosition = Vector2.zero;
    }

    private void RebuildList()
    {
        pendingRefresh = false;
        var collected = ContextClueManager.GetCollectedEntries();
        int mountedCount = ContextClueManager.MountedCount;
        int totalCost = ContextClueManager.ComputeMountedTurnCost(boundCase);
        if (boundCase != null && boundCase.maxContextTurns > 0)
        {
            int effective = ContextClueManager.ComputeEffectiveMaxContextTurns(boundCase);
            string caseLabel = boundCase.DisplayContactName;
            string costNote = totalCost > 0
                ? $"窗口 {boundCase.maxContextTurns} → {effective} 轮（-{totalCost} 轮）"
                : $"窗口 {boundCase.maxContextTurns} 轮（未占用）";
            summaryText.text = $"已提取 {collected.Count} 条 · 已挂载 {mountedCount} 条 · 「{caseLabel}」{costNote}";
        }
        else
        {
            int globalCost = ContextClueManager.ComputeMountedTurnCost(null);
            string costNote = globalCost > 0 ? $"预计挂载占用 -{globalCost} 轮上下文" : "当前未占用额外上下文轮数";
            summaryText.text = $"已提取 {collected.Count} 条 · 已挂载 {mountedCount} 条 · {costNote}";
        }
        string currentSig = ContextClueManager.BuildMountedSignature(boundCase);
        if (boundCase == null || boundCase.UsesFusion)
        {
            string state = mountedCount == 0 ? "选择一条线索带入对战"
                : string.IsNullOrEmpty(currentSig) ? "已选线索不适用于这场对话"
                : boundIsInActiveBattle && currentSig == boundAppliedSignature ? "本场已生效"
                : boundIsInActiveBattle ? "重开后生效" : "下次适用的对战生效";
            if (boundCase != null && boundCase.isTrainingStage) state = "教学关不使用加成";
            summaryText.text = $"已收录 {collected.Count} 条 · 已选 {mountedCount}/1 · {state}";
        }
        applyRestartButton.gameObject.SetActive(boundIsInActiveBattle && boundCase != null && currentSig != boundAppliedSignature);
        int used = 0;
        foreach (var clue in collected)
        {
            if (clue == null) continue;
            rows.AcquireAt(used, scrollRect.content, used + 1).Bind(clue, boundCase, focusedClueId);
            used++;
        }
        rows.ReleaseRest(used);
        emptyHintText.gameObject.SetActive(used == 0);
    }

    private void HandleInterpretationSwitchClicked(string clueId, string interpretationId)
    {
        ClearSelection();
        focusedClueId = null;

        if (!ContextClueManager.TrySetInterpretation(clueId, interpretationId, boundCase, out string failReason))
        {
            ShowFeedback(failReason, isWarning: true);
            return;
        }

        if (boundIsInActiveBattle && ContextClueManager.IsMounted(clueId))
        {
            ShowFeedback("已切换语义解读视角 · 点击上方「应用并重开本局」立即按新规则开战", isWarning: false);
        }
        else if (feedbackText != null)
        {
            feedbackText.gameObject.SetActive(false);
        }

        pendingRefresh = true;
    }

    private void HandleToggleMountClicked(string clueId)
    {
        ClearSelection();
        focusedClueId = null;

        if (!ContextClueManager.TryToggleMount(clueId, boundCase, out bool nowMounted, out string failReason))
        {
            ShowFeedback(failReason, isWarning: true);
            return;
        }

        if (nowMounted && boundCase != null && !ContextClueRegistry.Get(clueId).AppliesToCase(boundCase))
            ShowFeedback("已为其他对话准备，当场不会生效。", isWarning: false);
        else if (boundIsInActiveBattle)
        {
            ShowFeedback(
                nowMounted
                    ? "已选加成 · 点击「应用并重开本局」生效"
                    : "已取消选择 · 下次开战生效",
                isWarning: false);
        }
        else if (feedbackText != null)
        {
            feedbackText.gameObject.SetActive(false);
        }

        pendingRefresh = true;
    }

    private void ShowFeedback(string message, bool isWarning)
    {
        if (feedbackText == null || string.IsNullOrWhiteSpace(message)) return;
        feedbackText.text = message;
        feedbackText.color = isWarning ? new Color(0.761f, 0.220f, 0.220f, 1f) : AccentBlue;
        feedbackText.gameObject.SetActive(true);
    }

}
