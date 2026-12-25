using UnityEngine;
using UnityEngine.UI;

public enum ChatSenderRole
{
    Partner, // 对话对象（左侧白底气泡 + 左侧头像）
    Agent,   // 玩家操控的 AI Agent（右侧浅蓝气泡 + 右侧头像）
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
    [SerializeField] private HorizontalLayoutGroup rowLayout;
    [SerializeField] private GameObject leftAvatarRoot;
    [SerializeField] private Image leftAvatarImage;
    [SerializeField] private GameObject rightAvatarRoot;
    [SerializeField] private Image rightAvatarImage;
    [SerializeField] private VerticalLayoutGroup messageColumnLayout;
    [SerializeField] private Text senderText;
    [SerializeField] private Image bubbleBackground;
    [SerializeField] private VerticalLayoutGroup bubbleInnerPadding;
    [SerializeField] private Text bodyText;
    [SerializeField] private LayoutElement bodyLayoutElement;

    [Header("排版参数")]
    [SerializeField] private float maxBubbleTextWidth = 620f;

    private static Font fallbackOsFont;

    private static readonly Color PartnerTextColor = new Color(0.137f, 0.169f, 0.227f, 1f);
    private static readonly Color AgentTextColor = new Color(0.110f, 0.165f, 0.259f, 1f);
    private static readonly Color SystemTextColor = new Color(0.369f, 0.412f, 0.486f, 1f);
    private static readonly Color PartnerSenderColor = new Color(0.455f, 0.494f, 0.565f, 1f);
    private static readonly Color AgentSenderColor = new Color(0.231f, 0.510f, 0.965f, 1f);

    public void SetupBubbleViewReferences(
        Sprite spPartnerBubble,
        Sprite spAgentBubble,
        Sprite spSystemBubble,
        Sprite spPartnerAvatar,
        Sprite spAgentAvatar,
        HorizontalLayoutGroup row,
        GameObject leftAvRoot,
        Image leftAvImg,
        GameObject rightAvRoot,
        Image rightAvImg,
        VerticalLayoutGroup msgCol,
        Text senderLbl,
        Image bubbleBg,
        VerticalLayoutGroup innerPad,
        Text bodyLbl,
        LayoutElement bodyLe)
    {
        partnerBubbleSprite = spPartnerBubble;
        agentBubbleSprite = spAgentBubble;
        systemBubbleSprite = spSystemBubble;
        partnerAvatarSprite = spPartnerAvatar;
        agentAvatarSprite = spAgentAvatar;
        rowLayout = row;
        leftAvatarRoot = leftAvRoot;
        leftAvatarImage = leftAvImg;
        rightAvatarRoot = rightAvRoot;
        rightAvatarImage = rightAvImg;
        messageColumnLayout = msgCol;
        senderText = senderLbl;
        bubbleBackground = bubbleBg;
        bubbleInnerPadding = innerPad;
        bodyText = bodyLbl;
        bodyLayoutElement = bodyLe;
    }

    public void Bind(ChatSenderRole role, string senderName, string content, UIThemeSO theme)
    {
        Font font = ResolveFont(theme);

        bool isPartner = role == ChatSenderRole.Partner;
        bool isAgent = role == ChatSenderRole.Agent;
        bool isSystem = role == ChatSenderRole.System;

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
                rowLayout.padding = new RectOffset(80, 80, 6, 6);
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
                senderText.font = font;
                senderText.text = senderName;
                senderText.alignment = isAgent ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
                senderText.color = isAgent ? AgentSenderColor : PartnerSenderColor;
            }
        }

        if (bubbleBackground != null)
        {
            Sprite chosen = isPartner ? partnerBubbleSprite : (isAgent ? agentBubbleSprite : systemBubbleSprite);
            if (chosen != null)
            {
                bubbleBackground.sprite = chosen;
                bubbleBackground.type = Image.Type.Sliced;
            }
            bubbleBackground.color = Color.white;
        }

        if (bubbleInnerPadding != null)
        {
            if (isPartner)
                bubbleInnerPadding.padding = new RectOffset(24, 18, 12, 14);
            else if (isAgent)
                bubbleInnerPadding.padding = new RectOffset(18, 24, 12, 14);
            else
                bubbleInnerPadding.padding = new RectOffset(18, 18, 7, 7);
        }

        string displayContent = content ?? string.Empty;
        if (isSystem && !string.IsNullOrEmpty(senderName))
            displayContent = $"[{senderName}] {displayContent}";

        if (bodyText != null)
        {
            bodyText.font = font;
            bodyText.fontSize = isSystem ? 13 : 15;
            bodyText.alignment = isSystem ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            bodyText.color = isPartner ? PartnerTextColor : (isAgent ? AgentTextColor : SystemTextColor);
            bodyText.text = displayContent;

            // Clamp bubble width neatly so short replies stay compact and long replies wrap cleanly
            if (bodyLayoutElement != null)
            {
                float cap = isSystem ? 760f : maxBubbleTextWidth;
                float naturalWidth = bodyText.preferredWidth;
                bodyLayoutElement.preferredWidth = naturalWidth > cap ? cap : -1f;
            }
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
