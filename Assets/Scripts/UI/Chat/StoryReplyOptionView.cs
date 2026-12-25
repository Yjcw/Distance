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

    private static readonly Color TextNormal = new Color(0.137f, 0.169f, 0.227f, 1f);
    private static readonly Color TextSelected = new Color(0.118f, 0.278f, 0.659f, 1f);
    private static readonly Color IndexNormal = new Color(0.455f, 0.506f, 0.588f, 1f);
    private static readonly Color IndexSelected = new Color(0.231f, 0.510f, 0.965f, 1f);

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
            replyBodyText.text = option != null ? option.replyText : string.Empty;
        }

        bool entersBattle = option != null && option.enterBattleCase != null;
        if (battleHintTagRoot != null)
            battleHintTagRoot.SetActive(entersBattle);
        if (battleHintTagText != null && entersBattle)
        {
            battleHintTagText.font = uiFont;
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
            indexBadgeText.color = isSelected ? IndexSelected : IndexNormal;
    }

    private void HandleClick()
    {
        if (boundOptionIndex >= 0)
            Clicked?.Invoke(boundOptionIndex);
    }
}
