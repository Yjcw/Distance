using System;
using UnityEngine;
using UnityEngine.UI;

public sealed class DraftSlotView : MonoBehaviour
{
    [SerializeField] private Image background;
    [SerializeField] private Image badge;
    [SerializeField] private Text number;
    [SerializeField] private Text label;
    [SerializeField] private Image alert;
    [SerializeField] private Text alertText;
    [SerializeField] private Button left;
    [SerializeField] private Button right;
    [SerializeField] private Button body;
    private int index;

    public void Initialize(Action<int, int> onAction)
    {
        left.onClick.AddListener(() => onAction(index, -1));
        right.onClick.AddListener(() => onAction(index, 1));
        body.onClick.AddListener(() => onAction(index, 0));
    }

    public void Bind(DraftSlotPreview slot, int totalSlots, bool interactive, BattleUISkinSetSO skin)
    {
        index = slot.QueueSlotIndex;
        MessageSO data = slot.Message.Data;
        bool error = slot.HasTokenDeficit || slot.IsLocked;
        Color red = new Color(0.863f, 0.149f, 0.149f);
        background.sprite = error ? skin.draftSlotDeficitSprite : skin.draftSlotCapsuleSprite;
        badge.color = error ? red : MessageCardStyleSetSO.GetDefaultCardColor(data.color);
        number.text = (index + 1).ToString();
        string shortName = TrimShortName(data.displayName, totalSlots >= 4 ? 5 : 6);
        string costStr = data.tokenCost == 0 && slot.TokenDeltaAfterCard > 0
            ? $"+{slot.TokenDeltaAfterCard}T"
            : $"{data.tokenCost}T";
        label.text = data.fusionRole == FusionRole.None ? $"{shortName} · {costStr}" :
            $"{shortName} {slot.From}→{slot.To}{(slot.FitState == DistanceFitState.SweetSpot ? "★" : "")}";
        if (data.fusionRole != FusionRole.None)
        {
            string line = slot.Message.GetAgentLine().Replace("\n", " ").Trim();
            int limit = totalSlots >= 4 ? 5 : 7;
            if (line.Length > limit)
                line = line.Substring(0, char.IsHighSurrogate(line[limit-1]) ? limit-1 : limit) + "…";
            label.text = line;
        }
        label.resizeTextForBestFit = true;
        label.resizeTextMinSize = 10;
        label.resizeTextMaxSize = 14;
        label.color = error ? red : data.fusionRole == FusionRole.None
            ? new Color(0.118f, 0.161f, 0.231f) : Color.Lerp(badge.color, Color.black, .42f);
        alert.gameObject.SetActive(error);
        if (error) alertText.text = slot.HasTokenDeficit ? $"缺{slot.DeficitAmount}T" : "未解锁";
        left.gameObject.SetActive(index > 0);
        right.gameObject.SetActive(index < totalSlots - 1);
        body.interactable = left.interactable = right.interactable = interactive;
    }

    private static string TrimShortName(string name, int maxChars)
    {
        if (string.IsNullOrEmpty(name)) return string.Empty;
        int dotIdx = name.IndexOf('·');
        if (dotIdx > 0) name = name.Substring(0, dotIdx).Trim();
        name = name.Replace("《", "").Replace("》", "");
        return name.Length > maxChars ? name.Substring(0, maxChars) : name;
    }
}
