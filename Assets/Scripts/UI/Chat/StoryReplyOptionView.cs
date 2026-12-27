using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 非对战轻互动模式（StoryChat）下的单条回复选项视图：
/// 支持选中态高亮（配合统一「选中 → 点发送 / Enter」手感）与进入对战提示胶囊，支持对象池复用。
/// </summary>
public class StoryReplyOptionView : MonoBehaviour
{
    [Header("底图与交互引用")]
    [SerializeField] private Sprite normalSprite;
    [SerializeField] private Sprite selectedSprite;
    [SerializeField] private Button button;
    [SerializeField] private Image backgroundImage;
    [SerializeField] private Text indexBadgeText;
    [SerializeField] private Text replyBodyText;
    [SerializeField] private GameObject battleHintTagRoot;
    [SerializeField] private Text battleHintTagText;

    private int boundOptionIndex = -1;

    private static readonly Color TextNormal = new Color32(39, 57, 50, 255);
    private static readonly Color TextSelected = new Color32(32, 75, 55, 255);
    private static readonly Color IndexNormal = new Color32(79, 102, 87, 255);
    private static readonly Color IndexSelected = new Color32(255, 254, 249, 255);

    public event Action<int> Clicked;

    private void Awake()
    {
        if (button != null)
            button.onClick.AddListener(HandleClick);
    }

    private void OnDestroy()
    {
        if (button != null)
            button.onClick.RemoveListener(HandleClick);
    }

    public void Bind(int optionIndex, StoryReplyOption option, bool isSelected)
    {
        boundOptionIndex = optionIndex;
        Font uiFont = UIFontHelper.ResolveDefaultFont();
        Font narrativeFont = UIFontHelper.ResolveNarrativeFont();

        if (indexBadgeText != null)
        {
            indexBadgeText.font = uiFont;
            indexBadgeText.text = $"{optionIndex + 1}";
        }

        if (replyBodyText != null)
        {
            replyBodyText.font = narrativeFont;
            replyBodyText.fontSize = 18;
            replyBodyText.fontStyle = FontStyle.Normal;
            replyBodyText.text = option != null ? option.replyText : string.Empty;
        }

        bool entersBattle = option != null && option.enterBattleCase != null;
        if (battleHintTagRoot != null)
            battleHintTagRoot.SetActive(entersBattle);
        if (battleHintTagText != null && entersBattle)
        {
            battleHintTagText.font = uiFont;
            battleHintTagText.color = TextSelected;
            if (battleHintTagRoot.TryGetComponent<Image>(out var tag)) tag.color = new Color32(219, 232, 215, 255);
            battleHintTagText.text = "进入心距";
        }

        SetSelected(isSelected);
    }

    public void SetSelected(bool isSelected)
    {
        if (backgroundImage != null)
        {
            Sprite chosen = isSelected ? selectedSprite : normalSprite;
            if (chosen != null)
            {
                backgroundImage.sprite = chosen;
                backgroundImage.type = Image.Type.Sliced;
            }
            backgroundImage.color = Color.white;
        }

        if (replyBodyText != null)
            replyBodyText.color = isSelected ? TextSelected : TextNormal;
        if (indexBadgeText != null)
        {
            indexBadgeText.color = isSelected ? IndexSelected : IndexNormal;
            if (indexBadgeText.transform.parent.TryGetComponent<Image>(out var badge))
                badge.color = isSelected ? new Color32(57, 92, 78, 255) : new Color32(229, 236, 224, 255);
        }
    }

    private void HandleClick()
    {
        if (boundOptionIndex >= 0)
            Clicked?.Invoke(boundOptionIndex);
    }
}
