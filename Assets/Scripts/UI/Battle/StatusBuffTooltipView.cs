using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 聊天软件气泡名片式 Buff 悬浮提示卡（9-Slice 圆角白卡 UI_Popup_Card + 圆角左侧色条 + 单色线框图标）：
/// 置于 PopupOverlayRoot 顶层，不阻挡射线，悬停 0.08s 柔淡入并自动防裁切于 1920×1080 画布内。
/// </summary>
public class StatusBuffTooltipView : MonoBehaviour
{
    private BattleUISkinSetSO skin;
    private RectTransform cardRect;
    private CanvasGroup cardCg;
    private Image cardBgImage;
    private Image borderStripeImage;
    private Image iconImage;
    private Image sourcePillBg;
    private Text sourcePillText;
    private Text titleText;
    private Text descText;

    private bool isShowing;
    private float fadeAlpha;
    private const float FadeInDuration = 0.08f;

    private static readonly Color CardBgFallback = new Color(0.996f, 0.998f, 1f, 0.98f);
    private static readonly Color CardBorderFallback = new Color(0.792f, 0.835f, 0.902f, 1f);
    private static readonly Color TextPrimary = new Color(0.118f, 0.161f, 0.231f, 1f);
    private static readonly Color TextSecondary = new Color(0.329f, 0.380f, 0.459f, 1f);

    public static StatusBuffTooltipView CreateUnder(Transform popupOverlayParent, BattleUISkinSetSO skinSet = null)
    {
        if (popupOverlayParent == null) return null;
        GameObject go = new GameObject("StatusBuffTooltip", typeof(RectTransform));
        go.transform.SetParent(popupOverlayParent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        StatusBuffTooltipView view = go.AddComponent<StatusBuffTooltipView>();
        view.skin = skinSet;
        view.BuildHierarchy();
        view.HideImmediate();
        return view;
    }

    public void BindSkin(BattleUISkinSetSO skinSet)
    {
        if (skin == skinSet) return;
        skin = skinSet;
        ApplySkinChrome();
    }

    private void Update()
    {
        if (cardRect == null || !cardRect.gameObject.activeSelf) return;
        if (isShowing)
        {
            fadeAlpha = Mathf.MoveTowards(fadeAlpha, 1f, Time.unscaledDeltaTime / FadeInDuration);
            if (cardCg != null) cardCg.alpha = fadeAlpha;
        }
    }

    public void Show(BattleBuffDescriptor desc, RectTransform anchorTarget)
    {
        if (desc == null || anchorTarget == null) return;
        if (cardRect == null) BuildHierarchy();

        Font uiFont = UIFontHelper.ResolveDefaultFont();
        Color accent = desc.IsWarningStyle
            ? new Color(0.863f, 0.149f, 0.149f, 1f)
            : MessageCardStyleSetSO.GetDefaultCardColor(desc.AccentColor);
        Color pillBgCol = desc.IsWarningStyle
            ? new Color(0.996f, 0.886f, 0.886f, 1f)
            : MessageCardStyleSetSO.GetCardLightBg(desc.AccentColor);

        if (borderStripeImage != null) borderStripeImage.color = accent;

        if (iconImage != null)
        {
            Sprite ic = skin != null ? skin.GetBuffIcon(desc.IconType) : null;
            iconImage.gameObject.SetActive(ic != null);
            if (ic != null)
            {
                iconImage.sprite = ic;
                iconImage.color = accent;
            }
        }

        if (sourcePillBg != null) sourcePillBg.color = pillBgCol;
        if (sourcePillText != null)
        {
            sourcePillText.font = uiFont;
            sourcePillText.text = ResolveSourceLabel(desc.Source);
            sourcePillText.color = accent;
        }
        if (titleText != null)
        {
            titleText.font = uiFont;
            titleText.text = string.IsNullOrWhiteSpace(desc.Title) ? desc.BadgeText : desc.Title;
        }
        if (descText != null)
        {
            descText.font = uiFont;
            descText.text = desc.Description ?? string.Empty;
        }

        transform.SetAsLastSibling();
        cardRect.gameObject.SetActive(true);
        isShowing = true;
        fadeAlpha = 0f;
        if (cardCg != null) cardCg.alpha = 0f;

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(cardRect);
        PositionNearTarget(anchorTarget);
    }

    public void Hide()
    {
        isShowing = false;
        fadeAlpha = 0f;
        if (cardRect != null) cardRect.gameObject.SetActive(false);
    }

    public void HideImmediate()
    {
        isShowing = false;
        fadeAlpha = 0f;
        if (cardRect != null) cardRect.gameObject.SetActive(false);
    }

    private void PositionNearTarget(RectTransform target)
    {
        RectTransform rootRect = transform as RectTransform;
        if (rootRect == null || cardRect == null || target == null) return;

        Vector3[] targetCorners = new Vector3[4];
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

    private void BuildHierarchy()
    {
        Font uiFont = UIFontHelper.ResolveDefaultFont();

        GameObject go = new GameObject("TooltipCard", typeof(RectTransform));
        go.transform.SetParent(transform, false);
        cardRect = go.GetComponent<RectTransform>();
        cardRect.anchorMin = new Vector2(0.5f, 0.5f);
        cardRect.anchorMax = new Vector2(0.5f, 0.5f);
        cardRect.pivot = new Vector2(0.5f, 0.5f);
        cardRect.sizeDelta = new Vector2(348f, 0f);

        ContentSizeFitter csf = go.AddComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        cardCg = go.AddComponent<CanvasGroup>();
        cardCg.blocksRaycasts = false;
        cardCg.interactable = false;

        cardBgImage = go.AddComponent<Image>();
        cardBgImage.raycastTarget = false;

        HorizontalLayoutGroup hlg = go.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(20, 22, 18, 18); // 匹配 UI_Popup_Card 外柔影安全内距
        hlg.spacing = 12f;
        hlg.childAlignment = TextAnchor.UpperLeft;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        GameObject stripe = new GameObject("Stripe", typeof(RectTransform));
        stripe.transform.SetParent(go.transform, false);
        borderStripeImage = stripe.AddComponent<Image>();
        borderStripeImage.raycastTarget = false;
        LayoutElement sLe = stripe.AddComponent<LayoutElement>();
        sLe.minWidth = 5f;
        sLe.preferredWidth = 5f;
        sLe.flexibleHeight = 1f;

        GameObject col = new GameObject("Body", typeof(RectTransform));
        col.transform.SetParent(go.transform, false);
        col.AddComponent<LayoutElement>().flexibleWidth = 1f;
        VerticalLayoutGroup vlg = col.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(0, 0, 2, 2);
        vlg.spacing = 6f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        // 标题行：单色线框图标 + 标题 + 圆角来源胶囊
        GameObject headRow = new GameObject("HeadRow", typeof(RectTransform));
        headRow.transform.SetParent(col.transform, false);
        HorizontalLayoutGroup headHlg = headRow.AddComponent<HorizontalLayoutGroup>();
        headHlg.spacing = 7f;
        headHlg.childAlignment = TextAnchor.MiddleLeft;
        headHlg.childControlWidth = true;
        headHlg.childControlHeight = true;
        headHlg.childForceExpandWidth = false;
        headHlg.childForceExpandHeight = false;

        GameObject icGo = new GameObject("BuffIcon", typeof(RectTransform));
        icGo.transform.SetParent(headRow.transform, false);
        RectTransform icRt = icGo.GetComponent<RectTransform>();
        icRt.sizeDelta = new Vector2(16f, 16f);
        LayoutElement icLe = icGo.AddComponent<LayoutElement>();
        icLe.minWidth = 16f;
        icLe.preferredWidth = 16f;
        icLe.minHeight = 16f;
        icLe.preferredHeight = 16f;
        icLe.flexibleHeight = 0f;
        iconImage = icGo.AddComponent<Image>();
        iconImage.preserveAspect = true;
        iconImage.raycastTarget = false;

        titleText = CreateText("Title", headRow.transform, uiFont, 14, TextPrimary);
        titleText.alignment = TextAnchor.MiddleLeft;
        titleText.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

        GameObject pillGo = new GameObject("SourcePill", typeof(RectTransform));
        pillGo.transform.SetParent(headRow.transform, false);
        RectTransform pRt = pillGo.GetComponent<RectTransform>();
        pRt.sizeDelta = new Vector2(0f, 22f);
        LayoutElement pLe = pillGo.AddComponent<LayoutElement>();
        pLe.minHeight = 22f;
        pLe.preferredHeight = 22f;
        sourcePillBg = pillGo.AddComponent<Image>();
        sourcePillBg.raycastTarget = false;
        HorizontalLayoutGroup pHlg = pillGo.AddComponent<HorizontalLayoutGroup>();
        pHlg.padding = new RectOffset(8, 8, 2, 2);
        pHlg.childAlignment = TextAnchor.MiddleCenter;
        pHlg.childControlWidth = true;
        pHlg.childControlHeight = true;
        pHlg.childForceExpandWidth = false;
        pHlg.childForceExpandHeight = false;
        sourcePillText = CreateText("Label", pillGo.transform, uiFont, 11, TextSecondary);
        sourcePillText.horizontalOverflow = HorizontalWrapMode.Overflow;

        // 效果说明
        descText = CreateText("Description", col.transform, uiFont, 12, TextSecondary);
        descText.lineSpacing = 1.32f;

        ApplySkinChrome();
    }

    private void ApplySkinChrome()
    {
        if (cardBgImage != null)
        {
            if (skin != null && skin.popupCardSprite != null)
            {
                cardBgImage.sprite = skin.popupCardSprite;
                cardBgImage.type = Image.Type.Sliced;
                cardBgImage.color = Color.white;
            }
            else
            {
                cardBgImage.color = CardBgFallback;
                if (cardRect != null && cardRect.GetComponent<Outline>() == null)
                {
                    Outline outline = cardRect.gameObject.AddComponent<Outline>();
                    outline.effectColor = CardBorderFallback;
                    outline.effectDistance = new Vector2(1f, -1f);
                }
            }
        }

        if (borderStripeImage != null && skin != null && skin.cardStripeLeftSprite != null)
        {
            borderStripeImage.sprite = skin.cardStripeLeftSprite;
            borderStripeImage.type = Image.Type.Sliced;
        }

        if (sourcePillBg != null && skin != null && skin.capsuleWhiteSprite != null)
        {
            sourcePillBg.sprite = skin.capsuleWhiteSprite;
            sourcePillBg.type = Image.Type.Sliced;
        }
    }

    private static Text CreateText(string name, Transform parent, Font font, int size, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Text t = go.AddComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.color = color;
        t.raycastTarget = false;
        t.supportRichText = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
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
