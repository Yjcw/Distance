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
    [SerializeField] private float fadeInDuration = 0.24f;
    [SerializeField] private float fadeOutDuration = 0.28f;

    private float animTime;
    private float fadeElapsed;
    private bool isSoftPaused;
    private float startAlpha;
    private float startScale = 1f;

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

        bool wasActive = gameObject.activeSelf;
        isSoftPaused = false;
        animTime = 0f;
        fadeElapsed = 0f;
        startAlpha = (wasActive && canvasGroup != null) ? canvasGroup.alpha : 0f;
        startScale = wasActive ? transform.localScale.x : 0.95f;

        if (!wasActive)
        {
            if (canvasGroup != null) canvasGroup.alpha = 0f;
            transform.localScale = new Vector3(0.95f, 0.95f, 1f);
            gameObject.SetActive(true);
        }

        transform.SetAsLastSibling();
        UpdateDots(0f, 1f);
    }

    public void ShowInstantForPreview(string senderName, Sprite avatar)
    {
        Show(senderName, avatar);
        isSoftPaused = false;
        fadeElapsed = fadeInDuration;
        if (canvasGroup != null) canvasGroup.alpha = 1f;
        transform.localScale = Vector3.one;
        UpdateDots(0.45f, 1f);
    }

    /// <summary>
    /// 犹豫删字停顿时的原地柔消：平滑淡出至透明并让三点归位静止，
    /// 但保持对象激活以锁定聊天流占位高度，彻底避免上下布局突然跳动。
    /// </summary>
    public void PauseSoftly()
    {
        if (!gameObject.activeSelf) return;
        isSoftPaused = true;
        fadeElapsed = 0f;
        startAlpha = canvasGroup != null ? canvasGroup.alpha : 1f;
        startScale = transform.localScale.x;
    }

    public void Hide()
    {
        isSoftPaused = false;
        transform.localScale = Vector3.one;
        if (canvasGroup != null) canvasGroup.alpha = 1f;
        if (gameObject.activeSelf)
            gameObject.SetActive(false);
    }

    private void Update()
    {
        if (!gameObject.activeSelf) return;
        float dt = Time.unscaledDeltaTime;

        if (!isSoftPaused)
        {
            animTime += dt;
            if (fadeElapsed < fadeInDuration)
            {
                fadeElapsed = Mathf.Min(fadeInDuration, fadeElapsed + dt);
                float t = fadeInDuration > 0.001f ? Mathf.SmoothStep(0f, 1f, fadeElapsed / fadeInDuration) : 1f;
                if (canvasGroup != null) canvasGroup.alpha = Mathf.Lerp(startAlpha, 1f, t);
                float s = Mathf.Lerp(startScale, 1f, t);
                transform.localScale = new Vector3(s, s, 1f);
            }

            UpdateDots(animTime, 1f);
        }
        else
        {
            if (fadeElapsed < fadeOutDuration)
            {
                fadeElapsed = Mathf.Min(fadeOutDuration, fadeElapsed + dt);
                float t = fadeOutDuration > 0.001f ? Mathf.SmoothStep(0f, 1f, fadeElapsed / fadeOutDuration) : 1f;
                if (canvasGroup != null) canvasGroup.alpha = Mathf.Lerp(startAlpha, 0f, t);
                float s = Mathf.Lerp(startScale, 0.96f, t);
                transform.localScale = new Vector3(s, s, 1f);
                animTime += dt * (1f - t);
                UpdateDots(animTime, 1f - t);
            }
            else if (canvasGroup != null && canvasGroup.alpha > 0f)
            {
                canvasGroup.alpha = 0f;
                UpdateDots(animTime, 0f);
            }
        }
    }

    private void UpdateDots(float t, float amplitude)
    {
        if (dots == null) return;
        for (int i = 0; i < dots.Length; i++)
        {
            // Smooth wave pulse (0..1)
            float wave = Mathf.Sin(t * cycleSpeed - i * dotPhaseOffset);
            float lift = Mathf.Max(0f, wave);
            float easedLift = lift * lift * amplitude;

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
                float pulse = Mathf.Lerp(0.35f, 0.95f, (wave + 1f) * 0.5f);
                c.a = Mathf.Lerp(0.40f, pulse, amplitude);
                dotImages[i].color = c;
            }
        }
    }
}
