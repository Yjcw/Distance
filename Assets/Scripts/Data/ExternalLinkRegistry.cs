using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class ExternalLinkComment
{
    public string authorName;
    public string timeText;
    public string content;
}

[Serializable]
public class ExternalLinkEntry
{
    public string id;
    public string platformName;
    public string urlDisplay;
    public string cardTitle;
    public string cardSnippet;
    public string authorName;
    public string authorHandle;
    public string publishTime;
    public string authorAvatarPath;
    public string postTitle;
    public string postBody;
    public string[] tags;
    public string imageResourcePath;
    public int likeCount;
    public int commentCount;
    public int repostCount;
    public ExternalLinkComment[] comments;
}

[Serializable]
public class ExternalLinkFileDto
{
    public ExternalLinkEntry[] links;
}

/// <summary>
/// 聊天外链 / 社媒帖子配置注册表（纯 JSON 驱动）：
/// - 自动加载 Resources/GameData/links.json，并支持各阶段目录附带 links.json 扩展；
/// - 统一解析对话正文中的 [[link:id]] 内联标记，供 ChatBubbleView 渲染可点击卡片、侧栏生成友好摘要。
/// </summary>
public static class ExternalLinkRegistry
{
    private const string DefaultResourcePath = "GameData/links";
    private const string TagPrefix = "[[link:";
    private const string TagSuffix = "]]";

    private static readonly Dictionary<string, ExternalLinkEntry> Entries = new Dictionary<string, ExternalLinkEntry>();
    private static bool defaultLoaded;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void Reset()
    {
        Entries.Clear();
        defaultLoaded = false;
    }

    public static void EnsureDefaultLoaded()
    {
        if (defaultLoaded) return;
        defaultLoaded = true;
        RegisterFromResources(DefaultResourcePath);
    }

    public static void RegisterFromResources(string resourcePath)
    {
        if (string.IsNullOrWhiteSpace(resourcePath)) return;
        TextAsset asset = Resources.Load<TextAsset>(resourcePath);
        if (asset == null || string.IsNullOrWhiteSpace(asset.text)) return;

        ExternalLinkFileDto dto = JsonUtility.FromJson<ExternalLinkFileDto>(asset.text);
        if (dto == null || dto.links == null) return;

        for (int i = 0; i < dto.links.Length; i++)
        {
            ExternalLinkEntry item = dto.links[i];
            if (item != null && !string.IsNullOrWhiteSpace(item.id))
                Entries[item.id.Trim()] = item;
        }
    }

    public static ExternalLinkEntry Get(string linkId)
    {
        EnsureDefaultLoaded();
        if (string.IsNullOrWhiteSpace(linkId)) return null;
        Entries.TryGetValue(linkId.Trim(), out ExternalLinkEntry entry);
        return entry;
    }

    /// <summary>
    /// 从原始对话文本中提取首个 [[link:id]] 标记：
    /// cleanText 返回去掉标记后的正文；linkId / entry 返回解析结果。
    /// </summary>
    public static bool TryExtractLink(string rawText, out string cleanText, out string linkId, out ExternalLinkEntry entry)
    {
        string noHesitate = ChatMarkupHelper.StripHesitationTag(rawText);
        cleanText = noHesitate ?? string.Empty;
        linkId = null;
        entry = null;

        if (string.IsNullOrEmpty(noHesitate)) return false;

        int start = noHesitate.IndexOf(TagPrefix, StringComparison.Ordinal);
        if (start < 0) return false;

        int idStart = start + TagPrefix.Length;
        int end = noHesitate.IndexOf(TagSuffix, idStart, StringComparison.Ordinal);
        if (end < 0) return false;

        linkId = noHesitate.Substring(idStart, end - idStart).Trim();
        string before = noHesitate.Substring(0, start).TrimEnd();
        string after = noHesitate.Substring(end + TagSuffix.Length).TrimStart();

        if (string.IsNullOrEmpty(before))
            cleanText = after;
        else if (string.IsNullOrEmpty(after))
            cleanText = before;
        else
            cleanText = $"{before}\n{after}";

        entry = Get(linkId);
        return !string.IsNullOrEmpty(linkId);
    }

    /// <summary>用于左侧会话列表预览摘要：把 [[link:id]] 替换为友好的“[链接] 标题”</summary>
    public static string FormatPreviewText(string rawText)
    {
        string noHesitate = ChatMarkupHelper.StripHesitationTag(rawText);
        if (!TryExtractLink(noHesitate, out string clean, out _, out ExternalLinkEntry entry))
            return noHesitate;

        string title = entry != null && !string.IsNullOrEmpty(entry.cardTitle)
            ? entry.cardTitle
            : "外链分享";

        return string.IsNullOrEmpty(clean)
            ? $"[链接] {title}"
            : $"{clean} [链接] {title}";
    }
}
