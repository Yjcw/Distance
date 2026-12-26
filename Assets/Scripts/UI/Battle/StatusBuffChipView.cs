using UnityEngine.EventSystems;
using UnityEngine;
using UnityEngine.UI;

public sealed class StatusBuffChipView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private Image background;
    [SerializeField] private Image icon;
    [SerializeField] private Text label;
    private StatusBuffTooltipView tooltip;
    private BattleBuffDescriptor descriptor;
    private Color idle, hover;
    private bool hovered;

    public void Bind(BattleBuffDescriptor desc, BattleUISkinSetSO skin, StatusBuffTooltipView tooltipView)
    {
        tooltip = tooltipView;
        descriptor = desc;
        Color accent = desc.IsWarningStyle
            ? new Color(0.863f, 0.149f, 0.149f, 1f)
            : MessageCardStyleSetSO.GetDefaultCardColor(desc.AccentColor);
        idle = desc.IsWarningStyle
            ? new Color(0.996f, 0.886f, 0.886f, 0.98f)
            : MessageCardStyleSetSO.GetCardLightBg(desc.AccentColor);
        hover = desc.IsWarningStyle
            ? new Color(0.996f, 0.816f, 0.816f, 1f)
            : new Color(accent.r, accent.g, accent.b, 0.20f);
        icon.sprite = skin.GetBuffIcon(desc.IconType);
        icon.gameObject.SetActive(icon.sprite != null);
        icon.color = label.color = accent;
        label.text = desc.BadgeText;
        background.color = hovered ? hover : idle;
        if (hovered && tooltip != null) tooltip.Show(desc, (RectTransform)transform);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        hovered = true;
        background.color = hover;
        if (tooltip != null) tooltip.Show(descriptor, (RectTransform)transform);
    }

    public void OnPointerExit(PointerEventData eventData) => ResetHover();
    private void OnDisable() => ResetHover();

    private void ResetHover()
    {
        if (!hovered) return;
        hovered = false;
        background.color = idle;
        if (tooltip != null) tooltip.Hide();
    }
}
