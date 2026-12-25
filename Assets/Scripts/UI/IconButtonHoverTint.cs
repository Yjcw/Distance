using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 轻量纯表现悬停变色组件（不绑定任何业务逻辑）：
/// 仅用于在鼠标悬停/按下图标按钮时，同步调整内部图标颜色（如关闭按钮悬停红底配白叉）。
/// </summary>
public class IconButtonHoverTint : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    [SerializeField] private Graphic targetIcon;
    [SerializeField] private Color normalColor = new Color(0.369f, 0.412f, 0.486f, 1f);
    [SerializeField] private Color hoverColor = new Color(0.137f, 0.169f, 0.227f, 1f);
    [SerializeField] private Color pressedColor = new Color(0.086f, 0.110f, 0.165f, 1f);

    private bool isHovered;

    public void Configure(Graphic icon, Color normal, Color hover, Color pressed)
    {
        targetIcon = icon;
        normalColor = normal;
        hoverColor = hover;
        pressedColor = pressed;
        Apply(normalColor);
    }

    private void OnEnable()
    {
        isHovered = false;
        Apply(normalColor);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        isHovered = true;
        Apply(hoverColor);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isHovered = false;
        Apply(normalColor);
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        Apply(pressedColor);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        Apply(isHovered ? hoverColor : normalColor);
    }

    private void Apply(Color c)
    {
        if (targetIcon != null) targetIcon.color = c;
    }
}
