using UnityEngine;
using UnityEngine.UI;

/// <summary>消息池查看弹窗中的单条消息行（匹配桌面聊天风样式，支持对象池复用）</summary>
public class PileEntryView : MonoBehaviour
{
    [Header("样式与槽位引用")]
    [SerializeField] private MessageCardStyleSetSO styleSet;
    [SerializeField] private Image categoryAccentBar;
    [SerializeField] private Image categoryPillBg;
    [SerializeField] private Text categoryLabelText;
    [SerializeField] private Image tokenBadgeBg;
    [SerializeField] private Text tokenText;
    [SerializeField] private Text titleText;
    [SerializeField] private Text summaryText;

    private static readonly Color DefaultAccent = new Color(0.231f, 0.510f, 0.965f, 1f);
    private static readonly Color TitleColor = new Color(0.137f, 0.169f, 0.227f, 1f);
    private static readonly Color SummaryColor = new Color(0.369f, 0.412f, 0.486f, 1f);

    public void Bind(MessageInstance instance)
    {
        if (instance == null || instance.Data == null) return;
        MessageSO data = instance.Data;
        Font font = UIFontHelper.ResolveDefaultFont();

        Color catColor = styleSet != null
            ? styleSet.GetCardColor(data.color)
            : MessageCardStyleSetSO.GetDefaultCardColor(data.color);

        if (categoryAccentBar != null)
            categoryAccentBar.color = catColor;

        if (categoryPillBg != null)
            categoryPillBg.color = new Color(catColor.r, catColor.g, catColor.b, 0.14f);

        if (categoryLabelText != null)
        {
            categoryLabelText.font = font;
            string roleTag = CardColorHelper.GetRoleLabel(data.sequenceRole);
            categoryLabelText.text = string.IsNullOrEmpty(roleTag)
                ? CardColorHelper.GetFullLabel(data.color)
                : $"{CardColorHelper.GetShortLabel(data.color)} · {roleTag}";
            categoryLabelText.color = catColor;
        }

        if (tokenBadgeBg != null)
            tokenBadgeBg.color = catColor;

        if (tokenText != null)
        {
            tokenText.font = font;
            tokenText.text = $"{data.tokenCost}T";
            tokenText.color = Color.white;
        }

        if (titleText != null)
        {
            titleText.font = font;
            string line = instance.GetAgentLine();
            titleText.text = string.IsNullOrEmpty(line)
                ? data.displayName
                : $"{data.displayName}  ·  “{line}”";
            titleText.color = TitleColor;
        }

        if (summaryText != null)
        {
            summaryText.font = font;
            string summary = string.IsNullOrEmpty(data.effectSummary) ? "无附加说明" : data.effectSummary;
            if (data.exhaustOnSend) summary += "  ·  发送后移出本局";
            summaryText.text = summary;
            summaryText.color = SummaryColor;
        }
    }
}
