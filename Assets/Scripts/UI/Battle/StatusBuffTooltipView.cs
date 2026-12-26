using UnityEngine;
using UnityEngine.UI;

public class StatusBuffTooltipView : MonoBehaviour
{
    [SerializeField] private RectTransform cardRect;
    [SerializeField] private CanvasGroup cardCg;
    [SerializeField] private Image borderStripeImage;
    [SerializeField] private Image iconImage;
    [SerializeField] private Image sourcePillBg;
    [SerializeField] private Text sourcePillText;
    [SerializeField] private Text titleText;
    [SerializeField] private Text descText;
    private readonly Vector3[] targetCorners = new Vector3[4];
    private BattleUISkinSetSO skin;

    public void Initialize(BattleUISkinSetSO skinSet)
    {
        skin = skinSet;
        Hide();
    }

    private void Update()
    {
        cardCg.alpha = Mathf.MoveTowards(cardCg.alpha, 1f, Time.unscaledDeltaTime / 0.08f);
        if (cardCg.alpha >= 1f) enabled = false;
    }

    public void Show(BattleBuffDescriptor desc, RectTransform anchorTarget)
    {
        if (desc == null || anchorTarget == null) return;
        Color accent = desc.IsWarningStyle
            ? new Color(0.863f, 0.149f, 0.149f, 1f)
            : MessageCardStyleSetSO.GetDefaultCardColor(desc.AccentColor);
        Color pillBgCol = desc.IsWarningStyle
            ? new Color(0.996f, 0.886f, 0.886f, 1f)
            : MessageCardStyleSetSO.GetCardLightBg(desc.AccentColor);

        borderStripeImage.color = accent;
        iconImage.sprite = skin.GetBuffIcon(desc.IconType);
        iconImage.gameObject.SetActive(iconImage.sprite != null);
        iconImage.color = sourcePillText.color = accent;
        sourcePillBg.color = pillBgCol;
        sourcePillText.text = ResolveSourceLabel(desc.Source);
        titleText.text = string.IsNullOrWhiteSpace(desc.Title) ? desc.BadgeText : desc.Title;
        descText.text = desc.Description ?? string.Empty;
        transform.SetAsLastSibling();
        cardRect.gameObject.SetActive(true);
        enabled = true;
        cardCg.alpha = 0f;
        LayoutRebuilder.ForceRebuildLayoutImmediate(cardRect);
        PositionNearTarget(anchorTarget);
    }

    public void Hide()
    {
        enabled = false;
        cardRect.gameObject.SetActive(false);
    }

    private void PositionNearTarget(RectTransform target)
    {
        RectTransform rootRect = transform as RectTransform;
        if (rootRect == null || cardRect == null || target == null) return;

        target.GetWorldCorners(targetCorners);
        Vector2 bottomCenter = rootRect.InverseTransformPoint((targetCorners[0] + targetCorners[3]) * 0.5f);
        Vector2 topCenter = rootRect.InverseTransformPoint((targetCorners[1] + targetCorners[2]) * 0.5f);

        Vector2 tipSize = cardRect.rect.size;
        if (tipSize.y < 40f) tipSize.y = 104f;
        if (tipSize.x < 180f) tipSize.x = 340f;

        Rect bounds = rootRect.rect;
        const float margin = 14f;
        const float gap = 6f;

        float y = bottomCenter.y - gap - tipSize.y * 0.5f;
        if (y - tipSize.y * 0.5f < bounds.yMin + margin)
            y = topCenter.y + gap + tipSize.y * 0.5f;

        float x = bottomCenter.x;
        float minX = bounds.xMin + margin + tipSize.x * 0.5f;
        float maxX = bounds.xMax - margin - tipSize.x * 0.5f;
        float minY = bounds.yMin + margin + tipSize.y * 0.5f;
        float maxY = bounds.yMax - margin - tipSize.y * 0.5f;

        x = Mathf.Clamp(x, minX, maxX);
        y = Mathf.Clamp(y, minY, maxY);
        cardRect.anchoredPosition = new Vector2(x, y);
    }

    private static string ResolveSourceLabel(BattleBuffSource source)
    {
        switch (source)
        {
            case BattleBuffSource.PartnerTrait: return "对方性格";
            case BattleBuffSource.ContextClue: return "上下文解读";
            case BattleBuffSource.TurnContext: return "当轮语境";
            default: return "状态";
        }
    }
}
