using UnityEngine;
using UnityEngine.UI;

public enum ChatSenderRole
{
    Partner, // 对话对象（左侧白底气泡 + 左侧头像）
    Agent,   // 玩家操控的 AI Agent（右侧浅绿气泡 + 右侧头像）
    System   // 系统状态/战报提示（居中浅灰胶囊）
}

/// <summary>
/// 聊天记录视口中的单条气泡视图（区别于底部待发送消息卡）：
/// 自动按角色切换左/右/居中排版、对应 9-Slice 聊天气泡底图、头像与自动换行限宽。
/// </summary>
public class ChatBubbleView : MonoBehaviour
{
    [Header("角色气泡与头像贴图")]
    [SerializeField] private Sprite partnerBubbleSprite;
    [SerializeField] private Sprite agentBubbleSprite;
    [SerializeField] private Sprite systemBubbleSprite;
    [SerializeField] private Sprite partnerAvatarSprite;
    [SerializeField] private Sprite agentAvatarSprite;

    [Header("层级与文本引用")]
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private HorizontalLayoutGroup rowLayout;
    [SerializeField] private GameObject leftAvatarRoot;
    [SerializeField] private Image leftAvatarImage;
    [SerializeField] private GameObject rightAvatarRoot;
    [SerializeField] private Image rightAvatarImage;
    [SerializeField] private VerticalLayoutGroup messageColumnLayout;
    [SerializeField] private Text senderText;
    [SerializeField] private RectTransform bubbleRect;
    [SerializeField] private Image bubbleBackground;
    [SerializeField] private VerticalLayoutGroup bubbleInnerPadding;
    [SerializeField] private Text bodyText;
    [SerializeField] private LayoutElement bodyLayoutElement;
    [SerializeField] private Text deliveryStatusText;

    [Header("内嵌外链预览卡片（可选：检测 [[link:id]] 自动显示）")]
    [SerializeField] private GameObject linkCardRoot;
    [SerializeField] private Button linkCardButton;
    [SerializeField] private Image linkCardBg;
    [SerializeField] private Image linkAccentBar;
    [SerializeField] private Image linkIconImage;
    [SerializeField] private Text linkSourceText;
    [SerializeField] private Text linkTitleText;
    [SerializeField] private Text linkSnippetText;
    [SerializeField] private Text linkActionText;

    [Header("排版参数")]
    [SerializeField] private float maxBubbleTextWidth = 620f;

    private string boundLinkId;
    private float popInTimer = -1f;
    private const float PopInDuration = 0.20f;

    private static readonly Color PartnerTextColor = new Color32(40, 55, 51, 255);
    private static readonly Color AgentTextColor = new Color32(34, 52, 46, 255);
    private static readonly Color SystemTextColor = new Color32(76, 92, 82, 255);
    private static readonly Color SystemDividerTextColor = new Color32(91, 104, 96, 255);
    private static readonly Color PartnerSenderColor = new Color32(88, 102, 94, 255);
    private static readonly Color AgentSenderColor = new Color32(57, 91, 72, 255);

    private static readonly Color LinkCardAgentBg = new Color(1f, 1f, 1f, 0.92f);
    private static readonly Color DeliveryMutedColor = new Color32(92, 106, 97, 255);
    private static readonly Color DeliveryReadColor = new Color32(53, 100, 82, 255);

    private void Awake()
    {
        if (linkCardButton != null)
            linkCardButton.onClick.AddListener(HandleLinkCardClicked);
    }

    private void OnDisable()
    {
        boundLinkId = null;
        if (linkPreviewImage) linkPreviewImage.sprite = null;
        popInTimer = -1f;
        ResetPopVisual();
    }

    private void Update()
    {
        if (!Application.isPlaying || popInTimer < 0f) return;
        popInTimer += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(popInTimer / PopInDuration);
        float ease = 1f - Mathf.Pow(1f - t, 3f);

        if (canvasGroup != null) canvasGroup.alpha = ease;


        if (t >= 1f)
        {
            popInTimer = -1f;
            ResetPopVisual();
        }
    }

    public void PlayPopIn()
    {
        if (!Application.isPlaying) return;
        popInTimer = 0f;
        if (canvasGroup != null) canvasGroup.alpha = 0f;
        if (bubbleRect != null) bubbleRect.localScale = Vector3.one;
    }

    private void ResetPopVisual()
    {
        if (canvasGroup != null) canvasGroup.alpha = 1f;
        if (bubbleRect != null) bubbleRect.localScale = Vector3.one;
    }

    public void SetDeliveryState(ChatDeliveryState state)
    {
        if (deliveryStatusText == null) return;
        bool show = state != ChatDeliveryState.None;
        deliveryStatusText.gameObject.SetActive(show);
        if (!show) return;

        deliveryStatusText.font = UIFontHelper.ResolveDefaultFont();
        switch (state)
        {
            case ChatDeliveryState.Sending:
                deliveryStatusText.text = "发送中…";
                deliveryStatusText.color = DeliveryMutedColor;
                break;
            case ChatDeliveryState.Delivered:
                deliveryStatusText.text = "已送达";
                deliveryStatusText.color = DeliveryMutedColor;
                break;
            case ChatDeliveryState.Read:
                deliveryStatusText.text = "✓ 已读";
                deliveryStatusText.color = DeliveryReadColor;
                break;
        }
    }

    private void OnDestroy()
    {
        if (linkCardButton != null)
            linkCardButton.onClick.RemoveListener(HandleLinkCardClicked);
    }

    private Image linkPreviewImage;

    private void ConfigureLinkCard(ExternalLinkEntry entry)
    {
        // 禁止内部可伸展的标题行把整条消息拉满。正文与卡片仍由原布局排版。
        if (linkCardRoot.TryGetComponent<LayoutElement>(out var bounds))
        {
            bounds.flexibleWidth = 0;
            bounds.preferredWidth = Mathf.Min(620f, maxBubbleTextWidth);
            // 外链卡片保持紧凑的信息卡比例，避免旧 prefab 的初始高度参与布局反馈。
            bounds.flexibleHeight = 0;
            bounds.preferredHeight = 132f;
            bounds.minHeight = 132f;
        }
        var sprite = string.IsNullOrEmpty(entry.imageResourcePath) ? null : Resources.Load<Sprite>(entry.imageResourcePath);
        if (sprite != null && linkPreviewImage == null)
        {
            var thumb = new GameObject("PreviewPhoto", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            thumb.layer = linkCardRoot.layer;
            thumb.transform.SetParent(linkCardRoot.transform, false);
            thumb.transform.SetSiblingIndex(1);
            linkPreviewImage = thumb.GetComponent<Image>();
            linkPreviewImage.raycastTarget = false;
            linkPreviewImage.preserveAspect = true;
            var shape = thumb.GetComponent<LayoutElement>();
            shape.minWidth = shape.preferredWidth = 148;
            shape.minHeight = 84;
        }
        if (linkPreviewImage != null)
        {
            linkPreviewImage.sprite = sprite;
            linkPreviewImage.gameObject.SetActive(sprite != null);
        }
        if (linkTitleText)
        {
            linkTitleText.fontStyle = FontStyle.Normal;
            linkTitleText.fontSize = 18;
        }
        if (linkSourceText) linkSourceText.fontSize = 13;
        if (linkSnippetText) linkSnippetText.fontSize = 14;
        if (linkActionText) linkActionText.fontSize = 13;

        // 动态切换外链卡片时，父级布局组不会总是自动重算，尤其是对象池复用的气泡。
        // 逐级重建可以让 620px 上限立即落到卡片与气泡上，避免残留 prefab 的 100px 初始尺寸。
        Canvas.ForceUpdateCanvases();
        RectTransform layoutNode = linkCardRoot.transform as RectTransform;
        while (layoutNode != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(layoutNode);
            layoutNode = layoutNode.parent as RectTransform;
        }
        Canvas.ForceUpdateCanvases();
    }

    private void HandleLinkCardClicked()
    {
        if (!string.IsNullOrEmpty(boundLinkId))
            GameEventBus.Publish(new ExternalLinkClickedEvent(boundLinkId));
    }

    private static void HandleChatClueClicked(ContextClueEntry entry, bool isNew)
    {
        if (entry != null && !isNew)
            GameEventBus.Publish(new ContextClueDrawerRequestedEvent(entry.id));
    }

    public void Bind(ChatSenderRole role, string senderName, string content, ChatDeliveryState deliveryState = ChatDeliveryState.None)
    {
        popInTimer = -1f;
        ResetPopVisual();

        Font uiFont = UIFontHelper.ResolveDefaultFont();
        Font narrativeFont = UIFontHelper.ResolveNarrativeFont();

        bool isPartner = role == ChatSenderRole.Partner;
        bool isAgent = role == ChatSenderRole.Agent;
        bool isSystem = role == ChatSenderRole.System;
        bool isTimestamp = isSystem && senderName == ChatLogEntry.TimestampSenderTag;

        if (leftAvatarRoot != null)
        {
            leftAvatarRoot.SetActive(isPartner);
            if (isPartner && leftAvatarImage != null && partnerAvatarSprite != null)
                leftAvatarImage.sprite = partnerAvatarSprite;
        }

        if (rightAvatarRoot != null)
        {
            rightAvatarRoot.SetActive(isAgent);
            if (isAgent && rightAvatarImage != null && agentAvatarSprite != null)
                rightAvatarImage.sprite = agentAvatarSprite;
        }

        if (rowLayout != null)
        {
            if (isPartner)
            {
                rowLayout.childAlignment = TextAnchor.UpperLeft;
                rowLayout.padding = new RectOffset(20, 140, 6, 6);
            }
            else if (isAgent)
            {
                rowLayout.childAlignment = TextAnchor.UpperRight;
                rowLayout.padding = new RectOffset(140, 20, 6, 6);
            }
            else
            {
                rowLayout.childAlignment = TextAnchor.UpperCenter;
                rowLayout.padding = new RectOffset(80, 80, 3, 3);
            }
        }

        if (messageColumnLayout != null)
        {
            messageColumnLayout.childAlignment = isAgent
                ? TextAnchor.UpperRight
                : (isPartner ? TextAnchor.UpperLeft : TextAnchor.UpperCenter);
        }

        if (senderText != null)
        {
            bool showSender = !isSystem && !string.IsNullOrEmpty(senderName);
            senderText.gameObject.SetActive(showSender);
            if (showSender)
            {
                senderText.font = uiFont;
                senderText.text = senderName;
                senderText.alignment = isAgent ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
                senderText.color = isAgent ? AgentSenderColor : PartnerSenderColor;
            }
        }

        string rawContent = ChatMarkupHelper.StripHesitationTag(content ?? string.Empty);
        bool isTurnDivider = isSystem && (isTimestamp || rawContent.StartsWith("——"));

        string cleanText = rawContent;
        boundLinkId = null;
        ExternalLinkEntry linkEntry = null;
        bool hasLink = !isSystem && ExternalLinkRegistry.TryExtractLink(rawContent, out cleanText, out boundLinkId, out linkEntry) && linkEntry != null;
        if (!hasLink) boundLinkId = null;

        if (bubbleBackground != null)
        {
            Sprite chosen = isPartner ? partnerBubbleSprite : (isAgent ? agentBubbleSprite : systemBubbleSprite);
            if (chosen != null)
            {
                bubbleBackground.sprite = chosen;
                bubbleBackground.type = Image.Type.Sliced;
            }
            bubbleBackground.color = isTurnDivider
                ? new Color(1f, 1f, 1f, 0f)
                : Color.white;
        }

        if (bubbleInnerPadding != null)
        {
            if (isPartner)
                bubbleInnerPadding.padding = new RectOffset(24, 18, 12, 14);
            else if (isAgent)
                bubbleInnerPadding.padding = new RectOffset(18, 24, 12, 14);
            else
                bubbleInnerPadding.padding = isTurnDivider
                    ? new RectOffset(12, 12, 2, 2)
                    : new RectOffset(14, 14, 4, 5);
        }

        string displayContent = cleanText;
        if (isSystem && !isTimestamp && !string.IsNullOrEmpty(senderName))
            displayContent = $"{senderName} · {displayContent}";

        if (bodyText != null)
        {
            bool showBody = !string.IsNullOrEmpty(displayContent);
            bodyText.gameObject.SetActive(showBody);
            if (showBody)
            {
                bodyText.font = isSystem ? uiFont : narrativeFont;
                bodyText.fontSize = isTimestamp ? 13 : (isSystem ? 13 : 19);
                bodyText.lineSpacing = isSystem ? 1.1f : 1.16f;
                bodyText.alignment = isSystem ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
                bodyText.color = isPartner
                    ? PartnerTextColor
                    : (isAgent ? AgentTextColor : (isTurnDivider ? SystemDividerTextColor : SystemTextColor));

                InlineClueTextHighlighter clueHighlighter = bodyText.GetComponent<InlineClueTextHighlighter>();
                bool hasClue = !isSystem && ContextClueRegistry.ContainsClueMarkup(displayContent);
                if (hasClue)
                {
                    if (clueHighlighter == null)
                        clueHighlighter = bodyText.gameObject.AddComponent<InlineClueTextHighlighter>();
                    string srcLabel = string.IsNullOrWhiteSpace(senderName) ? "聊天记录" : $"{senderName} · 对话摘录";
                    clueHighlighter.Bind(displayContent, srcLabel, null, HandleChatClueClicked, null);
                }
                else
                {
                    if (clueHighlighter != null) clueHighlighter.Clear();
                    bodyText.text = displayContent;
                }

                // Clamp bubble width neatly so short replies stay compact and long replies wrap cleanly
                if (bodyLayoutElement != null)
                {
                    float cap = isSystem ? 760f : maxBubbleTextWidth;
                    float naturalWidth = bodyText.preferredWidth;
                    bodyLayoutElement.preferredWidth = naturalWidth > cap ? cap : -1f;
                }
            }
        }

        SetDeliveryState(isAgent ? deliveryState : ChatDeliveryState.None);

        if (linkCardRoot != null)
        {
            linkCardRoot.SetActive(hasLink);
            if (hasLink) ConfigureLinkCard(linkEntry);
            else if (linkPreviewImage) linkPreviewImage.sprite = null;
            if (hasLink)
            {
                ExternalLinkTheme theme = ExternalLinkRegistry.ResolveTheme(linkEntry);

                if (linkAccentBar == null)
                {
                    Transform barTf = linkCardRoot.transform.Find("AccentBar");
                    if (barTf != null) linkAccentBar = barTf.GetComponent<Image>();
                }
                if (linkIconImage == null)
                {
                    Transform iconTf = linkCardRoot.transform.Find("CardBody/SourceRow/LinkIcon");
                    if (iconTf != null) linkIconImage = iconTf.GetComponent<Image>();
                }

                if (linkCardBg != null)
                    linkCardBg.color = isAgent ? LinkCardAgentBg : theme.CardTintBg;
                if (linkAccentBar != null)
                    linkAccentBar.color = theme.AccentColor;
                if (linkIconImage != null)
                    linkIconImage.color = theme.AccentColor;

                if (linkSourceText != null)
                {
                    linkSourceText.font = uiFont;
                    linkSourceText.color = theme.AccentColor;
                    string plat = string.IsNullOrEmpty(linkEntry.platformName) ? theme.DefaultBadgeLabel : linkEntry.platformName;
                    string catPrefix = theme.Category == ExternalLinkCategory.Social ? string.Empty : $"{theme.PreviewTag} ";
                    linkSourceText.text = string.IsNullOrEmpty(linkEntry.urlDisplay)
                        ? $"{catPrefix}{plat}"
                        : $"{catPrefix}{plat}  ·  {linkEntry.urlDisplay}";
                }

                if (linkTitleText != null)
                {
                    linkTitleText.font = narrativeFont;
                    linkTitleText.color = PartnerTextColor;
                    linkTitleText.text = string.IsNullOrEmpty(linkEntry.cardTitle) ? linkEntry.postTitle : linkEntry.cardTitle;
                }

                if (linkSnippetText != null)
                {
                    bool hasSnip = !string.IsNullOrWhiteSpace(linkEntry.cardSnippet);
                    linkSnippetText.gameObject.SetActive(hasSnip);
                    if (hasSnip)
                    {
                        linkSnippetText.font = uiFont;
                        linkSnippetText.color = DeliveryMutedColor;
                        linkSnippetText.text = linkEntry.cardSnippet;
                    }
                }

                if (linkActionText != null)
                {
                    linkActionText.font = uiFont;
                    linkActionText.color = theme.AccentColor;
                    linkActionText.text = theme.CardActionText;
                }
            }
        }
    }
}
