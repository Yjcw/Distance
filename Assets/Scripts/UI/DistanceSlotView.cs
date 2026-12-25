using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 紧凑高对比度心理距离轨道单格视图：
/// - 支持 5 种状态贴图（常规/心防未破/零距开放/斜纹危险区/当前位置）+ 琥珀金悬停落点光环；
/// - 底部高对比实心胶囊标签 + 实时脉动/弹跳动画，显著强化交互反馈。
/// </summary>
public class DistanceSlotView : MonoBehaviour
{
    [Header("节点 9-Slice 状态贴图")]
    [SerializeField] private Sprite normalSprite;
    [SerializeField] private Sprite lockedSprite;
    [SerializeField] private Sprite zeroUnlockedSprite;
    [SerializeField] private Sprite dangerSprite;
    [SerializeField] private Sprite currentSprite;
    [SerializeField] private Sprite previewRingSprite;
    [SerializeField] private Sprite badgeCapsuleSprite;

    [Header("美术与显示引用")]
    [SerializeField] private RectTransform visualRoot;
    [SerializeField] private Image backgroundImage;
    [SerializeField] private Image previewRingImage;
    [SerializeField] private Text indexText;
    [SerializeField] private Image badgeBgImage;
    [SerializeField] private Text badgeText;
    [SerializeField] private GameObject lockIconRoot;
    [SerializeField] private RectTransform previewPinRect;

    private static Font fallbackOsFont;

    private bool animPreview;
    private bool animDanger;
    private bool animCurrent;
    private Vector2 basePreviewPinPos = new Vector2(0f, 12f);

    private static readonly Color TextPrimary = new Color(0.137f, 0.169f, 0.227f, 1f);
    private static readonly Color TextMuted = new Color(0.525f, 0.565f, 0.627f, 1f);
    private static readonly Color ColorCurrentBg = new Color(0.145f, 0.388f, 0.922f, 1f);
    private static readonly Color ColorDangerBg = new Color(0.863f, 0.220f, 0.243f, 1f);
    private static readonly Color ColorPreviewBg = new Color(0.925f, 0.580f, 0.063f, 1f);
    private static readonly Color ColorCoreBg = new Color(0.910f, 0.290f, 0.478f, 1f);
    private static readonly Color ColorSafeBg = new Color(0.910f, 0.933f, 0.965f, 1f);
    private static readonly Color ColorSafeText = new Color(0.412f, 0.455f, 0.525f, 1f);
    private static readonly Color ColorLockBg = new Color(0.894f, 0.918f, 0.957f, 1f);
    private static readonly Color ColorCoreNum = new Color(0.839f, 0.188f, 0.384f, 1f);
    private static readonly Color ColorDangerNum = new Color(0.769f, 0.157f, 0.180f, 1f);

    public void SetupCompactSlotReferences(
        Sprite spNormal,
        Sprite spLocked,
        Sprite spZeroUnlocked,
        Sprite spDanger,
        Sprite spCurrent,
        Sprite spPreviewRing,
        Sprite spBadgeCapsule,
        RectTransform visual,
        Image bg,
        Image previewRing,
        Text indexLabel,
        Image badgeBg,
        Text badgeLabel,
        GameObject lockIcon,
        RectTransform previewPin)
    {
        normalSprite = spNormal;
        lockedSprite = spLocked;
        zeroUnlockedSprite = spZeroUnlocked;
        dangerSprite = spDanger;
        currentSprite = spCurrent;
        previewRingSprite = spPreviewRing;
        badgeCapsuleSprite = spBadgeCapsule;
        visualRoot = visual;
        backgroundImage = bg;
        previewRingImage = previewRing;
        indexText = indexLabel;
        badgeBgImage = badgeBg;
        badgeText = badgeLabel;
        lockIconRoot = lockIcon;
        previewPinRect = previewPin;
        if (previewPinRect != null) basePreviewPinPos = previewPinRect.anchoredPosition;
    }

    public void ApplyTheme(UIThemeSO theme)
    {
        Font font = ResolveFont(theme);
        if (indexText != null) indexText.font = font;
        if (badgeText != null) badgeText.font = font;
    }

    public void SetState(
        int slotIndex,
        bool isLocked,
        bool isCurrent,
        bool isDanger,
        bool isPreviewTarget,
        UIThemeSO theme)
    {
        ApplyTheme(theme);

        animPreview = isPreviewTarget;
        animDanger = !isLocked && isDanger;
        animCurrent = !isLocked && isCurrent;

        if (indexText != null)
            indexText.text = slotIndex.ToString();

        if (lockIconRoot != null)
            lockIconRoot.SetActive(isLocked);

        if (previewPinRect != null)
        {
            previewPinRect.gameObject.SetActive(isPreviewTarget);
            previewPinRect.anchoredPosition = basePreviewPinPos;
        }

        if (previewRingImage != null)
        {
            previewRingImage.gameObject.SetActive(isPreviewTarget);
            if (isPreviewTarget && previewRingSprite != null)
            {
                previewRingImage.sprite = previewRingSprite;
                previewRingImage.type = Image.Type.Sliced;
                previewRingImage.color = Color.white;
            }
        }

        if (visualRoot != null)
        {
            float targetScale = (isCurrent || isPreviewTarget) ? 1.04f : 1f;
            visualRoot.localScale = Vector3.one * targetScale;
        }

        if (isLocked)
        {
            ApplyBg(lockedSprite);
            if (indexText != null) indexText.color = TextMuted;
            ApplyBadge("心防未破", ColorLockBg, TextMuted);
            return;
        }

        bool isZeroCore = slotIndex == 0;
        Sprite chosenBg = isZeroCore ? zeroUnlockedSprite : normalSprite;
        Color numColor = isZeroCore ? ColorCoreNum : TextPrimary;
        string label = isZeroCore ? "★ 零距开放" : "安全";
        Color pillBg = isZeroCore ? ColorCoreBg : ColorSafeBg;
        Color pillFg = isZeroCore ? Color.white : ColorSafeText;

        if (isDanger && isCurrent)
        {
            chosenBg = dangerSprite;
            numColor = ColorDangerNum;
            label = "▲ 当前·危险";
            pillBg = ColorDangerBg;
            pillFg = Color.white;
        }
        else if (isDanger && isPreviewTarget)
        {
            chosenBg = dangerSprite;
            numColor = ColorDangerNum;
            label = "▲ 危险落点";
            pillBg = ColorDangerBg;
            pillFg = Color.white;
        }
        else if (isDanger)
        {
            chosenBg = dangerSprite;
            numColor = ColorDangerNum;
            label = "▲ 危险区";
            pillBg = ColorDangerBg;
            pillFg = Color.white;
        }
        else if (isPreviewTarget)
        {
            chosenBg = isCurrent ? currentSprite : (isZeroCore ? zeroUnlockedSprite : normalSprite);
            label = isZeroCore ? "★ 踏入零距" : (isCurrent ? "▼ 原地停留" : "▼ 预计落点");
            pillBg = isZeroCore ? ColorCoreBg : ColorPreviewBg;
            pillFg = Color.white;
        }
        else if (isCurrent)
        {
            chosenBg = currentSprite;
            label = "● 当前位置";
            pillBg = ColorCurrentBg;
            pillFg = Color.white;
        }

        ApplyBg(chosenBg);
        if (indexText != null) indexText.color = numColor;
        ApplyBadge(label, pillBg, pillFg);
    }

    private void Update()
    {
        if (!Application.isPlaying) return;

        float t = Time.unscaledTime;

        if (animPreview)
        {
            if (previewRingImage != null && previewRingImage.gameObject.activeSelf)
            {
                float a = 0.65f + 0.35f * (0.5f + 0.5f * Mathf.Sin(t * 7.5f));
                previewRingImage.color = new Color(1f, 1f, 1f, a);
            }
            if (previewPinRect != null && previewPinRect.gameObject.activeSelf)
            {
                float bob = Mathf.Sin(t * 8.0f) * 4.5f;
                previewPinRect.anchoredPosition = basePreviewPinPos + new Vector2(0f, bob);
            }
        }

        if (animDanger && backgroundImage != null)
        {
            // Subtle coral breathing pulse to signal live threat
            float pulse = 0.90f + 0.10f * (0.5f + 0.5f * Mathf.Sin(t * 4.2f));
            backgroundImage.color = new Color(1f, pulse, pulse, 1f);
        }
        else if (backgroundImage != null && backgroundImage.color != Color.white)
        {
            backgroundImage.color = Color.white;
        }
    }

    private void ApplyBg(Sprite sprite)
    {
        if (backgroundImage == null) return;
        if (sprite != null)
        {
            backgroundImage.sprite = sprite;
            backgroundImage.type = Image.Type.Sliced;
            backgroundImage.color = Color.white;
        }
    }

    private void ApplyBadge(string label, Color bgColor, Color textColor)
    {
        if (badgeBgImage != null)
        {
            if (badgeCapsuleSprite != null)
            {
                badgeBgImage.sprite = badgeCapsuleSprite;
                badgeBgImage.type = Image.Type.Sliced;
            }
            badgeBgImage.color = bgColor;
        }
        if (badgeText != null)
        {
            badgeText.text = label;
            badgeText.color = textColor;
        }
    }

    private static Font ResolveFont(UIThemeSO theme)
    {
        if (theme != null) return theme.ResolveFont();
        if (fallbackOsFont == null)
        {
            fallbackOsFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Arial" },
                24);
        }
        return fallbackOsFont;
    }
}
