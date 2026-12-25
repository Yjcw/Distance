using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 左侧会话列表中的单个联系人/对话条目视图：
/// 展示头像、名称、状态标签、最新消息摘要与红色未读角标，并支持新消息弹出动效与对象池复用。
/// </summary>
public class SessionListItemView : MonoBehaviour
{
    [Header("底图与默认头像")]
    [SerializeField] private Sprite normalSprite;
    [SerializeField] private Sprite selectedSprite;
    [SerializeField] private Sprite defaultAvatarSprite;

    [Header("交互与动效层")]
    [SerializeField] private Button button;
    [SerializeField] private Image backgroundImage;
    [SerializeField] private RectTransform visualRoot;
    [SerializeField] private CanvasGroup canvasGroup;

    [Header("信息槽位")]
    [SerializeField] private Image avatarImage;
    [SerializeField] private Text nameText;
    [SerializeField] private Text timeText;
    [SerializeField] private Text statusBadgeText;
    [SerializeField] private Text previewText;
    [SerializeField] private GameObject unreadBadgeRoot;
    [SerializeField] private Text unreadCountText;

    private string boundConversationId;
    private float popInTimer = -1f;
    private const float PopInDuration = 0.32f;

    private static readonly Color NameNormalColor = new Color(0.137f, 0.169f, 0.227f, 1f);
    private static readonly Color NameSelectedColor = new Color(0.118f, 0.278f, 0.659f, 1f);
    private static readonly Color PreviewNormalColor = new Color(0.412f, 0.455f, 0.525f, 1f);
    private static readonly Color PreviewUnreadColor = new Color(0.180f, 0.227f, 0.310f, 1f);
    private static readonly Color StatusOngoingColor = new Color(0.494f, 0.541f, 0.612f, 1f);
    private static readonly Color StatusUnreadColor = new Color(0.231f, 0.510f, 0.965f, 1f);
    private static readonly Color StatusCompletedColor = new Color(0.141f, 0.643f, 0.451f, 1f);
    private static readonly Color StatusFailedColor = new Color(0.863f, 0.294f, 0.310f, 1f);

    public event Action<string> Clicked;

    private void Awake()
    {
        if (button != null)
            button.onClick.AddListener(HandleClick);
    }

    private void OnDisable()
    {
        popInTimer = -1f;
        ResetVisualAnim();
    }

    private void OnDestroy()
    {
        if (button != null)
            button.onClick.RemoveListener(HandleClick);
    }

    public void Bind(ConversationRecord record, bool isSelected)
    {
        if (record == null) return;
        boundConversationId = record.ConversationId;
        Font font = UIFontHelper.ResolveDefaultFont();

        if (backgroundImage != null)
        {
            Sprite bg = isSelected ? selectedSprite : normalSprite;
            if (bg != null)
            {
                backgroundImage.sprite = bg;
                backgroundImage.type = Image.Type.Sliced;
            }
            backgroundImage.color = Color.white;
        }

        if (avatarImage != null)
        {
            Sprite av = record.Avatar != null ? record.Avatar : defaultAvatarSprite;
            if (av != null) avatarImage.sprite = av;
        }

        if (nameText != null)
        {
            nameText.font = font;
            nameText.text = record.DisplayName;
            nameText.color = isSelected ? NameSelectedColor : NameNormalColor;
        }

        if (timeText != null)
        {
            timeText.font = font;
            string t = string.IsNullOrWhiteSpace(record.LastMessageTimeText)
                ? GameClockService.CurrentTimeText
                : record.LastMessageTimeText;
            timeText.text = t;
            timeText.color = StatusOngoingColor;
        }

        bool hasUnread = !isSelected && record.UnreadCount > 0;
        if (previewText != null)
        {
            previewText.font = font;
            previewText.text = string.IsNullOrWhiteSpace(record.LastPreviewText)
                ? "点击进入对话…"
                : record.LastPreviewText;
            previewText.color = hasUnread ? PreviewUnreadColor : PreviewNormalColor;
        }

        if (statusBadgeText != null)
        {
            statusBadgeText.font = font;
            SessionOutcome outcome = record.StateMachine.Context.Outcome;
            if (record.Mode == ConversationMode.Battle && outcome == SessionOutcome.Completed)
            {
                statusBadgeText.text = "已理解";
                statusBadgeText.color = StatusCompletedColor;
            }
            else if (record.Mode == ConversationMode.Battle && outcome == SessionOutcome.Failed)
            {
                statusBadgeText.text = "已中断";
                statusBadgeText.color = StatusFailedColor;
            }
            else if (hasUnread)
            {
                statusBadgeText.text = "新消息";
                statusBadgeText.color = StatusUnreadColor;
            }
            else if (record.Mode == ConversationMode.ReadOnly)
            {
                statusBadgeText.text = "只读";
                statusBadgeText.color = StatusOngoingColor;
            }
            else if (record.Mode == ConversationMode.StoryChat)
            {
                statusBadgeText.text = isSelected ? "聊天中" : "对话";
                statusBadgeText.color = isSelected ? StatusUnreadColor : StatusCompletedColor;
            }
            else
            {
                statusBadgeText.text = isSelected ? "心距中" : "心距战";
                statusBadgeText.color = StatusUnreadColor;
            }
        }

        if (unreadBadgeRoot != null)
            unreadBadgeRoot.SetActive(hasUnread);

        if (unreadCountText != null && hasUnread)
        {
            unreadCountText.font = font;
            unreadCountText.text = record.UnreadCount > 99 ? "99+" : record.UnreadCount.ToString();
        }
    }

    /// <summary>新会话或新来信在左侧弹出时的轻滑入动效</summary>
    public void PlayPopIn()
    {
        popInTimer = 0f;
        ApplyPopInFrame(0f);
    }

    private void Update()
    {
        if (!Application.isPlaying || popInTimer < 0f) return;

        popInTimer += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(popInTimer / PopInDuration);
        ApplyPopInFrame(t);

        if (t >= 1f)
            popInTimer = -1f;
    }

    private void ApplyPopInFrame(float t)
    {
        // Ease-out cubic
        float ease = 1f - Mathf.Pow(1f - t, 3f);
        if (visualRoot != null)
        {
            visualRoot.anchoredPosition = new Vector2(Mathf.Lerp(-24f, 0f, ease), 0f);
            float s = Mathf.Lerp(0.95f, 1f, ease);
            visualRoot.localScale = new Vector3(s, s, 1f);
        }
        if (canvasGroup != null)
            canvasGroup.alpha = Mathf.Lerp(0.15f, 1f, ease);
    }

    private void ResetVisualAnim()
    {
        if (visualRoot != null)
        {
            visualRoot.anchoredPosition = Vector2.zero;
            visualRoot.localScale = Vector3.one;
        }
        if (canvasGroup != null)
            canvasGroup.alpha = 1f;
    }

    private void HandleClick()
    {
        if (!string.IsNullOrEmpty(boundConversationId))
            Clicked?.Invoke(boundConversationId);
    }
}
