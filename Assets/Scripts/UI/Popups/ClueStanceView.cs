using System;
using UnityEngine;
using UnityEngine.UI;

public sealed class ClueStanceView : MonoBehaviour
{
    [SerializeField] private Button button;
    [SerializeField] private Text label;
    private string clueId, interpretationId;

    public void Initialize(Action<string, string> onSwitch)
    {
        button.onClick.AddListener(() => onSwitch(clueId, interpretationId));
    }

    public void Bind(string id, ClueInterpretationEntry option, bool selected)
    {
        clueId = id;
        interpretationId = option.id;
        Color accent = MessageCardStyleSetSO.GetDefaultCardColor(option.GetCardColor());
        button.image.color = selected ? accent : new Color(accent.r, accent.g, accent.b, 0.12f);
        label.color = selected ? Color.white : accent;
        label.text = (selected ? "● " : "○ ") + (string.IsNullOrWhiteSpace(option.ruleBadgeName)
            ? option.DisplayStanceName : option.ruleBadgeName.Trim());
    }
}
