using System;
using UnityEngine;
using UnityEngine.UI;

public class ClueInterpretationModal : CluePopupView
{
    [SerializeField] private Text titleText;
    [SerializeField] private Text sourceText;
    [SerializeField] private Text quoteText;
    [SerializeField] private Transform optionsRoot;
    [SerializeField] private Toggle autoMountToggle;
    [SerializeField] private Text footerHintText;
    [SerializeField] private InterpretationOptionView optionPrefab;
    private UIPool<InterpretationOptionView> options;
    private BattleUISkinSetSO skin;
    private ContextClueEntry boundEntry;
    private string boundSourceLabel;
    private string boundSourceLinkId;
    private SessionCaseSO boundActiveCase;

    public event Action<ContextClueEntry, ClueInterpretationEntry, bool, bool> InterpretationConfirmed;

    public void Initialize(BattleUISkinSetSO skinSet)
    {
        skin = skinSet;
        options = new UIPool<InterpretationOptionView>(optionPrefab, optionsRoot,
            onCreated: option => option.Initialize(HandleOptionSelected));
    }

    public void Show(ContextClueEntry entry, string sourceLabel, string sourceLinkId, SessionCaseSO activeCase = null)
    {
        if (entry == null || !entry.HasInterpretations) return;
        boundEntry = entry;
        boundSourceLabel = !string.IsNullOrWhiteSpace(sourceLabel) ? sourceLabel : entry.sourceLabel;
        boundSourceLinkId = !string.IsNullOrWhiteSpace(sourceLinkId) ? sourceLinkId : entry.sourceLinkId;
        boundActiveCase = activeCase;
        Open();
        titleText.text = $"选择语义解读视角 · {entry.DisplayTitle}";
        sourceText.text = string.IsNullOrWhiteSpace(boundSourceLabel)
                ? "同一段话在不同解读下会触发截然不同的对战规则 · 后续可在上下文库随时切换"
                : $"摘自：{boundSourceLabel}  ·  同一段话可择一视角解读，后续可在「上下文」随时切换";
        quoteText.text = $"“{(string.IsNullOrWhiteSpace(entry.quote) ? entry.DisplayTitle : entry.quote.Trim())}”";
        footerHintText.text = ContextClueManager.IsMounted(entry.id)
                ? "当前线索已挂载 · 切换视角后可在对战中重新应用"
                : "点击任一解读卡即完成收录 · 按 Esc 取消";

        bool alreadyCollected = ContextClueManager.IsCollected(boundEntry.id);
        string currentInterpId = alreadyCollected ? ContextClueManager.GetSelectedInterpretationId(boundEntry.id) : string.Empty;
        int used = 0;
        for (int i = 0; i < boundEntry.interpretations.Length; i++)
        {
            ClueInterpretationEntry interp = boundEntry.interpretations[i];
            if (interp == null) continue;
            bool isCurrent = alreadyCollected && string.Equals(interp.id, currentInterpId, StringComparison.OrdinalIgnoreCase);
            options.Acquire(used++).Bind(interp, isCurrent, skin);
        }
        options.ReleaseRest(used);
    }

    private void HandleOptionSelected(ClueInterpretationEntry chosen)
    {
        if (boundEntry == null || chosen == null) return;
        ClearSelection();

        ContextClueManager.CollectWithInterpretation(
            boundEntry.id,
            chosen.id,
            boundEntry.quote,
            boundSourceLabel,
            boundSourceLinkId,
            out ContextClueEntry resolved,
            out bool isNew);

        bool mountedNow = ContextClueManager.IsMounted(boundEntry.id);
        if (autoMountToggle != null && autoMountToggle.isOn && !mountedNow)
        {
            if (ContextClueManager.TryToggleMount(boundEntry.id, boundActiveCase, out bool nowMounted, out _))
                mountedNow = nowMounted;
        }

        ContextClueEntry entryRef = resolved ?? boundEntry;
        Hide();
        InterpretationConfirmed?.Invoke(entryRef, chosen, isNew, mountedNow);
    }
}
