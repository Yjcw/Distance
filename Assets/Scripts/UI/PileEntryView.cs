using UnityEngine;
using UnityEngine.UI;

/// <summary>消息池查看弹窗中的单条消息行（可独立替换 Prefab 美术）</summary>
public class PileEntryView : MonoBehaviour
{
    [SerializeField] private Image backgroundImage;
    [SerializeField] private Image categoryAccentImage;
    [SerializeField] private Image tokenBadgeImage;
    [SerializeField] private Text tokenText;
    [SerializeField] private Text titleText;
    [SerializeField] private Text summaryText;

    public void SetupReferences(
        Image bg,
        Image accent,
        Image tokenBadge,
        Text tokenLabel,
        Text titleLabel,
        Text summaryLabel)
    {
        backgroundImage = bg;
        categoryAccentImage = accent;
        tokenBadgeImage = tokenBadge;
        tokenText = tokenLabel;
        titleText = titleLabel;
        summaryText = summaryLabel;
    }

    public void Bind(MessageInstance instance, UIThemeSO theme)
    {
        if (instance == null || instance.Data == null) return;
        MessageSO data = instance.Data;

        if (tokenText != null) tokenText.text = $"{data.tokenCost}T";
        if (titleText != null) titleText.text = $"{data.displayName}  ·  {instance.GetAgentLine()}";
        if (summaryText != null) summaryText.text = string.IsNullOrEmpty(data.effectSummary) ? "无说明" : data.effectSummary;

        if (theme == null) return;
        Font font = theme.ResolveFont();
        if (backgroundImage != null) backgroundImage.color = theme.panelBackground;
        if (categoryAccentImage != null) categoryAccentImage.color = theme.GetCategoryColor(data.category);
        if (tokenBadgeImage != null) tokenBadgeImage.color = theme.tokenBadgeColor;
        if (tokenText != null) tokenText.font = font;
        if (titleText != null)
        {
            titleText.font = font;
            titleText.color = theme.primaryText;
        }
        if (summaryText != null)
        {
            summaryText.font = font;
            summaryText.color = theme.secondaryText;
        }
    }
}
