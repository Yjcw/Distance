using System;
using UnityEngine;
using UnityEngine.UI;

public sealed class ContextClueRowView : MonoBehaviour
{
    [SerializeField] private Image background;
    [SerializeField] private Text title;
    [SerializeField] private Button mountButton;
    [SerializeField] private GameObject quote;
    [SerializeField] private Image stripe;
    [SerializeField] private Text quoteText;
    [SerializeField] private Transform stanceRoot;
    [SerializeField] private Text summary;
    [SerializeField] private ClueStanceView stancePrefab;
    [SerializeField] private CluePill source;
    [SerializeField] private CluePill scope;
    [SerializeField] private CluePill cost;
    [SerializeField] private CluePill mount;
    [SerializeField] private CluePill effect;
    private UIPool<ClueStanceView> stances;
    private string clueId;

    private static readonly Color CardBgMounted = new Color(0.929f, 0.969f, 0.996f, 1f);
    private static readonly Color CardBgFocused = new Color(0.996f, 0.976f, 0.906f, 1f);
    private static readonly Color TextSecondary = new Color(0.396f, 0.447f, 0.525f, 1f);
    private static readonly Color AccentBlue = new Color(0.180f, 0.467f, 0.918f, 1f);
    private static readonly Color AccentEmeraldBg = new Color(0.863f, 0.984f, 0.918f, 1f);
    private static readonly Color AccentEmeraldFg = new Color(0.016f, 0.471f, 0.341f, 1f);
    private static readonly Color MutedPillBg = new Color(0.918f, 0.933f, 0.957f, 1f);

    public void Initialize(Action<string> toggle, Action<string, string> change)
    {
        mountButton.onClick.AddListener(() => toggle(clueId));
        stances = new UIPool<ClueStanceView>(stancePrefab, stanceRoot,
            onCreated: item => item.Initialize(change), preserveChildren: true);
    }

    public void Bind(ContextClueEntry clue, SessionCaseSO boundCase, string focusedClueId)
    {
        clueId = clue.id;
        bool mounted = ContextClueManager.IsMounted(clue.id);
        bool focused = !string.IsNullOrEmpty(focusedClueId) &&
                       string.Equals(clue.id, focusedClueId, StringComparison.OrdinalIgnoreCase);
        bool applicable = boundCase == null || clue.AppliesToCase(boundCase);
        string selectedInterpId = ContextClueManager.GetSelectedInterpretationId(clue.id);
        ClueInterpretationEntry activeInterp = ContextClueManager.GetSelectedInterpretation(clue);
        int effectiveCost = clue.GetEffectiveTurnCost(selectedInterpId);
        Color interpAccent = activeInterp != null
            ? MessageCardStyleSetSO.GetDefaultCardColor(activeInterp.GetCardColor())
            : AccentBlue;
        background.color = focused ? CardBgFocused : (mounted ? CardBgMounted : Color.white);
        title.text = clue.DisplayTitle;
        source.Set(clue.sourceLabel, MutedPillBg, TextSecondary);
        cost.SetCost(effectiveCost);
        string scopeText = string.IsNullOrWhiteSpace(clue.targetCaseId) ? null
            : applicable ? "适用于当前对话" : $"限定：{clue.targetCaseId}";
        scope.Set(scopeText, applicable ? AccentEmeraldBg : MutedPillBg, applicable ? AccentEmeraldFg : TextSecondary);
        mount.Set(mounted ? "已挂载" : "+ 挂载",
            mounted ? AccentBlue : new Color(0.933f, 0.957f, 0.996f), mounted ? Color.white : AccentBlue);

        quote.SetActive(!string.IsNullOrWhiteSpace(clue.quote));
        quoteText.text = $"“{clue.quote?.Trim()}”";
        stripe.color = activeInterp != null ? interpAccent : (mounted ? AccentBlue : new Color(0.851f, 0.467f, 0.024f, 0.80f));
        stanceRoot.gameObject.SetActive(clue.HasInterpretations);
        int used = 0;
        if (clue.HasInterpretations)
        {
            for (int k = 0; k < clue.interpretations.Length; k++)
            {
                ClueInterpretationEntry opt = clue.interpretations[k];
                if (opt == null) continue;
                bool isSel = activeInterp != null && string.Equals(opt.id, activeInterp.id, StringComparison.OrdinalIgnoreCase);
                stances.AcquireAt(used, stanceRoot, used + 1).Bind(clueId, opt, isSel);
                used++;
            }
        }
        stances.ReleaseRest(used);

        string summaryBody = activeInterp != null
            ? (!string.IsNullOrWhiteSpace(activeInterp.ruleDescription)
                ? activeInterp.ruleDescription.Trim()
                : (!string.IsNullOrWhiteSpace(activeInterp.summary) ? activeInterp.summary.Trim() : clue.summary))
            : (!string.IsNullOrWhiteSpace(clue.summary) ? clue.summary.Trim() : "可用于协助洞察对方处境。");
        summary.text = summaryBody;
        Color effectBg = activeInterp != null ? new Color(interpAccent.r, interpAccent.g, interpAccent.b, 0.13f) : AccentEmeraldBg;
        Color effectFg = activeInterp != null ? interpAccent : AccentEmeraldFg;
        effect.Set(activeInterp == null ? "开局 6橙7绿" : clue.FormatEffectSummary(selectedInterpId), effectBg, effectFg);
    }
}
