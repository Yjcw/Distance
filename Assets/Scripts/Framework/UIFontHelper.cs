using UnityEngine;

/// <summary>
/// 全局 UI 字体管理助手（方案 B 混排）：
/// - ResolveDefaultFont()：思源黑体（NotoSansSC-UI），用于所有界面控件、状态数值与机械效果；
/// - ResolveNarrativeFont()：思源宋体（NotoSerifSC-Narrative），用于聊天气泡正文、手牌台词与剧情选项。
/// </summary>
public static class UIFontHelper
{
    private const string DefaultFontResourcePath = "Fonts/NotoSansSC-UI";
    private const string NarrativeFontResourcePath = "Fonts/NotoSerifSC-Narrative";

    private static Font cachedDefaultFont;
    private static Font cachedNarrativeFont;

    public static Font ResolveDefaultFont()
    {
        if (cachedDefaultFont == null)
        {
            cachedDefaultFont = Resources.Load<Font>(DefaultFontResourcePath);
            if (cachedDefaultFont == null)
            {
                cachedDefaultFont = Font.CreateDynamicFontFromOSFont(
                    new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Arial" },
                    24);
            }
        }
        return cachedDefaultFont;
    }

    public static Font ResolveNarrativeFont()
    {
        if (cachedNarrativeFont == null)
        {
            cachedNarrativeFont = Resources.Load<Font>(NarrativeFontResourcePath);
            if (cachedNarrativeFont == null)
                cachedNarrativeFont = ResolveDefaultFont();
        }
        return cachedNarrativeFont;
    }

    public static void ClearCache()
    {
        cachedDefaultFont = null;
        cachedNarrativeFont = null;
    }
}
