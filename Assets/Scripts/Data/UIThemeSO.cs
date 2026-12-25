using UnityEngine;

[CreateAssetMenu(fileName = "UITheme_New", menuName = "Distance/UI Theme Asset")]
public class UIThemeSO : ScriptableObject
{
    [Header("字体与基础贴图预留（留空自动回退到系统字体/纯白占位）")]
    public Font customFont;
    public Sprite panelSprite;
    public Sprite cardFrameSprite;
    public Sprite barFillSprite;
    public Sprite slotSprite;
    public Sprite bubbleSprite;

    [Header("窗口基础配色（中性聊天窗口白盒风格，可随时换肤）")]
    public Color windowBackground = new Color(0.93f, 0.94f, 0.96f, 1f);
    public Color headerBackground = new Color(0.18f, 0.21f, 0.27f, 1f);
    public Color panelBackground = new Color(1f, 1f, 1f, 1f);
    public Color chatAreaBackground = new Color(0.96f, 0.97f, 0.98f, 1f);
    public Color barTrackBackground = new Color(0.84f, 0.87f, 0.90f, 1f);
    public Color primaryText = new Color(0.14f, 0.17f, 0.22f, 1f);
    public Color secondaryText = new Color(0.42f, 0.46f, 0.53f, 1f);
    public Color headerText = new Color(0.96f, 0.97f, 0.99f, 1f);

    [Header("核心数值与轨道状态配色")]
    public Color barrierBarColor = new Color(0.31f, 0.56f, 0.86f, 1f);
    public Color stabilityBarColor = new Color(0.24f, 0.69f, 0.52f, 1f);
    public Color tokenBadgeColor = new Color(0.22f, 0.30f, 0.44f, 1f);
    public Color dangerColor = new Color(0.86f, 0.29f, 0.31f, 1f);
    public Color safeColor = new Color(0.20f, 0.66f, 0.45f, 1f);
    public Color previewColor = new Color(0.93f, 0.66f, 0.16f, 1f);
    public Color lockedColor = new Color(0.68f, 0.71f, 0.76f, 1f);
    public Color currentMarkerColor = new Color(0.20f, 0.47f, 0.88f, 1f);

    [Header("聊天记录气泡配色")]
    public Color partnerBubbleColor = new Color(1f, 1f, 1f, 1f);
    public Color agentBubbleColor = new Color(0.84f, 0.93f, 1f, 1f);
    public Color systemBubbleColor = new Color(0.89f, 0.91f, 0.94f, 1f);

    [Header("6 类消息分类强调色")]
    public Color approachColor = new Color(0.24f, 0.55f, 0.88f, 1f);
    public Color retreatColor = new Color(0.22f, 0.65f, 0.58f, 1f);
    public Color resonateColor = new Color(0.88f, 0.46f, 0.24f, 1f);
    public Color transformColor = new Color(0.55f, 0.40f, 0.84f, 1f);
    public Color coreDraftColor = new Color(0.85f, 0.28f, 0.48f, 1f);
    public Color noiseColor = new Color(0.45f, 0.47f, 0.52f, 1f);

    private static Font cachedFallbackFont;
    private static Sprite cachedWhiteSprite;

    public Font ResolveFont()
    {
        if (customFont != null) return customFont;
        if (cachedFallbackFont == null)
        {
            cachedFallbackFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Arial" },
                24);
        }
        return cachedFallbackFont;
    }

    public Sprite ResolveFillSprite()
    {
        if (barFillSprite != null) return barFillSprite;
        if (cachedWhiteSprite == null)
        {
            Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Color[] pixels = { Color.white, Color.white, Color.white, Color.white };
            tex.SetPixels(pixels);
            tex.Apply();
            cachedWhiteSprite = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f));
        }
        return cachedWhiteSprite;
    }

    public Color GetCategoryColor(MessageCategory category)
    {
        switch (category)
        {
            case MessageCategory.Approach: return approachColor;
            case MessageCategory.Retreat: return retreatColor;
            case MessageCategory.Resonate: return resonateColor;
            case MessageCategory.Transform: return transformColor;
            case MessageCategory.CoreDraft: return coreDraftColor;
            case MessageCategory.Noise: return noiseColor;
            default: return primaryText;
        }
    }
}
