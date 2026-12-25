using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 聊天气泡流底部的“对方正在输入…”呼吸三点气泡视图：
/// 复用与 ChatBubbleView 完全一致的左侧头像与白色气泡排版，
/// 通过平滑错峰三点波浪跳动与轻柔淡入，模拟真实桌面聊天软件的等待呼吸感。
/// </summary>
public class TypingIndicatorView : MonoBehaviour
{
    [Header("外观与动效引用")]
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private Image avatarImage;
    [SerializeField] private Sprite defaultAvatarSprite;
    [SerializeField] private Text senderText;
    [SerializeField] private RectTransform[] dots;
    [SerializeField] private Image[] dotImages;

    [Header("波浪动画参数")]
    [SerializeField] private float cycleSpeed = 5.4f;
    [SerializeField] private float dotPhaseOffset = 0.72f;
    [SerializeField] private float bounceHeight = 4.5f;
    [SerializeField] private float fadeInDuration = 0.16f;

    private float animTime;
    private float fadeElapsed;

    private static readonly Color DotBaseColor = new Color(0.455f, 0.518f, 0.616f, 1f);
    private static readonly Color SenderColor = new Color(0.420f, 0.463f, 0.537f, 1f);

    public bool IsShowing => gameObject.activeSelf;

    public void Show(string senderName, Sprite avatar)
    {
        if (avatarImage != null)
        {
            Sprite chosen = avatar != null ? avatar : defaultAvatarSprite;
            if (chosen != null) avatarImage.sprite = chosen;
        }

        if (senderText != null)
        {
            bool hasSender = !string.IsNullOrEmpty(senderName);
            senderText.gameObject.SetActive(hasSender);
            if (hasSender)
            {
                senderText.font = UIFontHelper.ResolveDefaultFont();
                senderText.text = senderName;
                senderText.color = SenderColor;
            }
        }

        animTime = 0f;
        fadeElapsed = 0f;
        if (canvasGroup != null) canvasGroup.alpha = 0f;

        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        UpdateDots(0f);
    }

    public void ShowInstantForPreview(string senderName, Sprite avatar)
    {
        Show(senderName, avatar);
        fadeElapsed = fadeInDuration;
        if (canvasGroup != null) canvasGroup.alpha = 1f;
        UpdateDots(0.45f);
    }

    public void Hide()
    {
        if (gameObject.activeSelf)
            gameObject.SetActive(false);
    }

    private void Update()
    {
        if (!gameObject.activeSelf) return;
        float dt = Time.unscaledDeltaTime;
        animTime += dt;

        if (canvasGroup != null && fadeElapsed < fadeInDuration)
        {
            fadeElapsed += dt;
            canvasGroup.alpha = Mathf.Clamp01(fadeElapsed / fadeInDuration);
        }

        UpdateDots(animTime);
    }

    private void UpdateDots(float t)
    {
        if (dots == null) return;
        for (int i = 0; i < dots.Length; i++)
        {
            // Smooth wave pulse (0..1)
            float wave = Mathf.Sin(t * cycleSpeed - i * dotPhaseOffset);
            float lift = Mathf.Max(0f, wave);
            float easedLift = lift * lift;

            if (dots[i] != null)
            {
                Vector2 pos = dots[i].anchoredPosition;
                pos.y = easedLift * bounceHeight;
                dots[i].anchoredPosition = pos;
                float s = Mathf.Lerp(0.88f, 1.12f, easedLift);
                dots[i].localScale = new Vector3(s, s, 1f);
            }

            if (dotImages != null && i < dotImages.Length && dotImages[i] != null)
            {
                Color c = DotBaseColor;
                c.a = Mathf.Lerp(0.35f, 0.95f, (wave + 1f) * 0.5f);
                dotImages[i].color = c;
            }
        }
    }
}
