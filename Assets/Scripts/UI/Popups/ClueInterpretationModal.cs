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
        titleText.text = $"选择战斗加成 · {entry.DisplayTitle}";
        sourceText.text = $"{boundSourceLabel}  ·  {entry.ScopeLabel}  ·  收录后可在「上下文」切换解读";
        quoteText.text = $"“{(string.IsNullOrWhiteSpace(entry.quote) ? entry.DisplayTitle : entry.quote.Trim())}”";
        bool mounted = ContextClueManager.IsMounted(entry.id);
        if (autoMountToggle != null)
        {
            autoMountToggle.SetIsOnWithoutNotify(mounted || ContextClueManager.MountedCount == 0);
            autoMountToggle.interactable = !mounted;
            var label = autoMountToggle.GetComponentInChildren<Text>(true);
            if (label) label.text = mounted ? "已选作战斗加成" : ContextClueManager.MountedCount > 0
                ? "替换当前战斗加成" : "收录并带入对战";
        }
        footerHintText.text = "选择解读即可收录 · 下次开战或重开生效";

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
