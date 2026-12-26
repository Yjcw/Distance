using System;
using UnityEngine;
using UnityEngine.UI;

public sealed class InterpretationOptionView : MonoBehaviour
{
    [SerializeField] private Button button;
    [SerializeField] private Image ring;
    [SerializeField] private Image stripe;
    [SerializeField] private Image colorPill;
    [SerializeField] private Image colorIcon;
    [SerializeField] private Text colorLabel;
    [SerializeField] private Text stance;
    [SerializeField] private GameObject current;
    [SerializeField] private Image cost;
    [SerializeField] private Text costLabel;
    [SerializeField] private Text summary;
    [SerializeField] private Image rule;
    [SerializeField] private Image ruleIcon;
    [SerializeField] private Text ruleText;
    private ClueInterpretationEntry entry;

    public void Initialize(Action<ClueInterpretationEntry> choose)
    {
        button.onClick.AddListener(() => choose(entry));
    }

    public void Bind(ClueInterpretationEntry interp, bool isCurrent, BattleUISkinSetSO skin)
    {
        entry = interp;
        CardColor cColor = interp.GetCardColor();
        Color accent = MessageCardStyleSetSO.GetDefaultCardColor(cColor);
        Color lightBg = MessageCardStyleSetSO.GetCardLightBg(cColor);
        button.image.color = isCurrent ? lightBg : Color.white;
        ring.gameObject.SetActive(isCurrent);
        current.SetActive(isCurrent);
        ring.color = stripe.color = colorIcon.color = colorLabel.color = accent;
        colorPill.color = new Color(accent.r, accent.g, accent.b, 0.14f);
        colorIcon.sprite = skin.GetCardColorIcon(cColor);
        colorIcon.gameObject.SetActive(colorIcon.sprite != null);
        colorLabel.text = CardColorHelper.GetShortLabel(cColor);
        stance.text = interp.DisplayStanceName;
        CluePill.SetCost(cost, costLabel, interp.contextTurnCost);
        summary.gameObject.SetActive(!string.IsNullOrWhiteSpace(interp.summary));
        summary.text = interp.summary?.Trim();
        rule.color = new Color(accent.r, accent.g, accent.b, 0.09f);
        ruleIcon.color = ruleText.color = accent;
        ruleIcon.sprite = ResolveRuleIcon(interp.GetBattleRuleType(), skin);
        ruleIcon.gameObject.SetActive(ruleIcon.sprite != null);
        string badgeName = !string.IsNullOrWhiteSpace(interp.ruleBadgeName) ? interp.ruleBadgeName.Trim() : interp.FormatEffectSummary();
        string ruleDetail = !string.IsNullOrWhiteSpace(interp.ruleDescription)
            ? $"【{badgeName}】{interp.ruleDescription.Trim()}"
            : interp.FormatEffectSummary();
        ruleText.text = ruleDetail;
    }

    private static Sprite ResolveRuleIcon(ClueBattleRuleType ruleType, BattleUISkinSetSO skin)
    {
        if (skin == null) return null;
        switch (ruleType)
        {
            case ClueBattleRuleType.BonusBarrierPerMerge: return skin.chainLinkIcon;
            case ClueBattleRuleType.CoolProtectsNext: return skin.buffShieldLeafIcon;
            case ClueBattleRuleType.DisableAutoMergeForPacketBonus: return skin.buffMultiBubbleIcon;
            case ClueBattleRuleType.AbsorbGrayNoise: return skin.buffAbsorbNoiseIcon;
            case ClueBattleRuleType.MergeTokenRefund: return skin.buffTokenRefundIcon;
            case ClueBattleRuleType.OpenerDrawBonus: return skin.buffDrawSparkIcon;
            default: return skin.buffDrawSparkIcon;
        }
    }
}
