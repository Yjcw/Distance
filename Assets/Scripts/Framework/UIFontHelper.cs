using UnityEngine;

/// <summary>
/// 全局 UI 默认字体回退助手：
/// 统一提供微软雅黑动态字体，消除各 UI 视图中重复的系统字体创建代码。
/// </summary>
public static class UIFontHelper
{
    private static Font cachedDefaultFont;

    public static Font ResolveDefaultFont()
    {
        if (cachedDefaultFont == null)
        {
            cachedDefaultFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Arial" },
                24);
        }
        return cachedDefaultFont;
    }
}
