using System.Collections.Generic;
using UnityEngine;

public class StatusBuffBarView : MonoBehaviour
{
    [SerializeField] private StatusBuffChipView chipPrefab;
    private UIPool<StatusBuffChipView> chips;
    private BattleUISkinSetSO skin;
    private StatusBuffTooltipView tooltip;

    public void Initialize(BattleUISkinSetSO skinSet, StatusBuffTooltipView tooltipView)
    {
        skin = skinSet;
        tooltip = tooltipView;
        chips = new UIPool<StatusBuffChipView>(chipPrefab, transform);
        Clear();
    }

    public void Refresh(IReadOnlyList<BattleBuffDescriptor> buffs)
    {
        int used = 0;
        if (buffs != null)
        {
            for (int i = 0; i < buffs.Count; i++)
                if (buffs[i] != null) chips.Acquire(used++).Bind(buffs[i], skin, tooltip);
        }
        chips.ReleaseRest(used);
        if (gameObject.activeSelf != (used > 0)) gameObject.SetActive(used > 0);
    }

    public void Clear() => Refresh(null);
}
