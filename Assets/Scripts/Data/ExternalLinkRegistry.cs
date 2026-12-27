using System;
using System.Collections.Generic;
using UnityEngine;

public enum ExternalLinkCategory
{
    Social,  // 社媒动态（微光动态等）
    News,    // 新闻资讯（都市晚报、快讯、深度调查等）
    Forum,   // 社区论坛 / 树洞讨论帖
    Article, // 专栏长文 / 心理学随笔 / 科普
    Notice   // 官方公告 / 气象预警 / 系统通告
}

public struct ExternalLinkTheme
{
    public ExternalLinkCategory Category;
    public Color AccentColor;
    public Color CardTintBg;
    public Color BadgeBg;
    public Color BadgeFg;
    public string PreviewTag;
    public string DefaultBadgeLabel;
    public string TabSuffix;
    public string CardActionText;
    public string LikeLabel;
    public string LikedLabel;
    public string LikeToast;
    public string CommentLabel;
    public string BookmarkLabel;
    public string BookmarkedLabel;
    public string ShareLabel;
    public string CommentsHeaderPrefix;
    public bool HeadlineFirst;
    public bool HideAuthorAvatar;
    public int TitleFontSize;
}

[Serializable]
public class ExternalLinkCommentReply
{
    public string readKey;
    public string requiresKey;
    public bool Visible => StoryProgress.Allows(requiresKey);
    public string authorName;
    public string replyToAuthor;
    public string timeText;
    public string content;
    public int likeCount;
    public bool isAuthor;
    public string avatarPath;
}

[Serializable]
public class ExternalLinkComment
{
    public string authorName;
    public string timeText;
    public string content;
    public int likeCount;
    public bool isAuthor;
    public string avatarPath;
    public ExternalLinkCommentReply[] replies;
}

[Serializable]
public class ExternalLinkEntry
{
    public string id;
    public string category;
    public string categoryLabel;
    public string accentColorHex;
    public string platformName;
    public string urlDisplay;
    public string cardTitle;
    public string cardSnippet;
    public string authorName;
    public string authorHandle;
    public string publishTime;
    public string authorAvatarPath;
    public string postTitle;
    public string subtitle;
    public string postBody;
    public string[] tags;
    public string imageResourcePath;
    public int likeCount;
    public int dislikeCount;
    public int commentCount;
    public int repostCount;
    public ExternalLinkComment[] comments;

    public int CountAllComments()
    {
        if (comments == null) return 0;
        int total = 0;
        for (int i = 0; i < comments.Length; i++)
        {
            ExternalLinkComment c = comments[i];
            if (c == null) continue;
            total++;
            if (c.replies != null)
            {
                for (int j = 0; j < c.replies.Length; j++)
                {
                    if (c.replies[j] != null && c.replies[j].Visible) total++;
                }
            }
        }
        return total;
    }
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
    private static readonly List<string> OrderedIds = new List<string>();
    private static bool defaultLoaded;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void Reset()
    {
        Entries.Clear();
        OrderedIds.Clear();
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
        RegisterFromJsonText(asset.text);
    }

    /// <summary>直接从 JSON 文本注册外链（供编辑器热重载调试场景使用）</summary>
    public static void RegisterFromJsonText(string jsonText)
    {
        if (string.IsNullOrWhiteSpace(jsonText)) return;
        ExternalLinkFileDto dto = JsonUtility.FromJson<ExternalLinkFileDto>(jsonText);
        if (dto == null || dto.links == null) return;

        for (int i = 0; i < dto.links.Length; i++)
        {
            ExternalLinkEntry item = dto.links[i];
            if (item == null || string.IsNullOrWhiteSpace(item.id)) continue;
            string key = item.id.Trim();
            if (!Entries.ContainsKey(key))
                OrderedIds.Add(key);
            Entries[key] = item;
        }
    }

    /// <summary>按注册顺序返回当前全部外链条目</summary>
    public static List<ExternalLinkEntry> GetAllEntries()
    {
        EnsureDefaultLoaded();
        List<ExternalLinkEntry> list = new List<ExternalLinkEntry>(OrderedIds.Count);
        for (int i = 0; i < OrderedIds.Count; i++)
        {
            if (Entries.TryGetValue(OrderedIds[i], out ExternalLinkEntry entry) && entry != null)
                list.Add(entry);
        }
        return list;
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

    /// <summary>将 JSON 中的 category 字段解析为枚举（缺省兼容旧社媒动态）</summary>
    public static ExternalLinkCategory ResolveCategory(ExternalLinkEntry entry)
    {
        if (entry == null || string.IsNullOrWhiteSpace(entry.category))
            return ExternalLinkCategory.Social;

        switch (entry.category.Trim().ToLowerInvariant())
        {
            case "news":
            case "press":
            case "report":
                return ExternalLinkCategory.News;
            case "forum":
            case "thread":
            case "bbs":
            case "community":
                return ExternalLinkCategory.Forum;
            case "article":
            case "column":
            case "blog":
            case "wiki":
                return ExternalLinkCategory.Article;
            case "notice":
            case "announcement":
            case "alert":
            case "official":
                return ExternalLinkCategory.Notice;
            default:
                return ExternalLinkCategory.Social;
        }
    }

    /// <summary>按外链类别返回统一的视觉主题、排版规则与交互文案</summary>
    public static ExternalLinkTheme ResolveTheme(ExternalLinkEntry entry)
    {
        ExternalLinkCategory cat = ResolveCategory(entry);
        ExternalLinkTheme theme;

        switch (cat)
        {
            case ExternalLinkCategory.News:
                theme = new ExternalLinkTheme
                {
                    Category = cat,
                    AccentColor = new Color(0.784f, 0.157f, 0.220f, 1f),
                    CardTintBg = new Color(0.992f, 0.961f, 0.965f, 1f),
                    BadgeBg = new Color(0.784f, 0.157f, 0.220f, 1f),
                    BadgeFg = Color.white,
                    PreviewTag = "[新闻]",
                    DefaultBadgeLabel = "新闻资讯",
                    TabSuffix = "新闻报道",
                    CardActionText = "阅读新闻全文 →",
                    LikeLabel = "推荐",
                    LikedLabel = "已推荐",
                    LikeToast = "已推荐这篇新闻报道",
                    CommentLabel = "热评",
                    BookmarkLabel = "收藏报道",
                    BookmarkedLabel = "已收藏",
                    ShareLabel = "转发",
                    CommentsHeaderPrefix = "读者热评",
                    HeadlineFirst = true,
                    HideAuthorAvatar = true,
                    TitleFontSize = 28
                };
                break;

            case ExternalLinkCategory.Forum:
                theme = new ExternalLinkTheme
                {
                    Category = cat,
                    AccentColor = new Color(0.851f, 0.467f, 0.024f, 1f),
                    CardTintBg = new Color(0.996f, 0.976f, 0.937f, 1f),
                    BadgeBg = new Color(0.996f, 0.937f, 0.820f, 1f),
                    BadgeFg = new Color(0.706f, 0.349f, 0.016f, 1f),
                    PreviewTag = "[帖子]",
                    DefaultBadgeLabel = "社区热帖",
                    TabSuffix = "讨论帖",
                    CardActionText = "查看讨论帖 →",
                    LikeLabel = "顶帖",
                    LikedLabel = "已顶",
                    LikeToast = "已顶了这个讨论帖",
                    CommentLabel = "回帖",
                    BookmarkLabel = "收藏",
                    BookmarkedLabel = "已收藏",
                    ShareLabel = "分享",
                    CommentsHeaderPrefix = "楼层回复",
                    HeadlineFirst = true,
                    HideAuthorAvatar = false,
                    TitleFontSize = 25
                };
                break;

            case ExternalLinkCategory.Article:
                theme = new ExternalLinkTheme
                {
                    Category = cat,
                    AccentColor = new Color(0.051f, 0.580f, 0.533f, 1f),
                    CardTintBg = new Color(0.941f, 0.988f, 0.980f, 1f),
                    BadgeBg = new Color(0.847f, 0.965f, 0.949f, 1f),
                    BadgeFg = new Color(0.043f, 0.435f, 0.400f, 1f),
                    PreviewTag = "[专栏]",
                    DefaultBadgeLabel = "专栏文章",
                    TabSuffix = "专栏阅读",
                    CardActionText = "阅读专栏文章 →",
                    LikeLabel = "认同",
                    LikedLabel = "已认同",
                    LikeToast = "已标记认同这篇专栏",
                    CommentLabel = "笔记",
                    BookmarkLabel = "收藏",
                    BookmarkedLabel = "已收藏",
                    ShareLabel = "转发",
                    CommentsHeaderPrefix = "精选读者笔记",
                    HeadlineFirst = true,
                    HideAuthorAvatar = false,
                    TitleFontSize = 26
                };
                break;

            case ExternalLinkCategory.Notice:
                theme = new ExternalLinkTheme
                {
                    Category = cat,
                    AccentColor = new Color(0.310f, 0.275f, 0.898f, 1f),
                    CardTintBg = new Color(0.945f, 0.953f, 0.996f, 1f),
                    BadgeBg = new Color(0.878f, 0.906f, 0.996f, 1f),
                    BadgeFg = new Color(0.247f, 0.216f, 0.761f, 1f),
                    PreviewTag = "[公告]",
                    DefaultBadgeLabel = "官方通告",
                    TabSuffix = "通告详情",
                    CardActionText = "查看公告详情 →",
                    LikeLabel = "已阅",
                    LikedLabel = "已确认",
                    LikeToast = "已确认阅知该公告",
                    CommentLabel = "附注",
                    BookmarkLabel = "保存",
                    BookmarkedLabel = "已保存",
                    ShareLabel = "复制链接",
                    CommentsHeaderPrefix = "补充说明",
                    HeadlineFirst = true,
                    HideAuthorAvatar = true,
                    TitleFontSize = 25
                };
                break;

            default:
                theme = new ExternalLinkTheme
                {
                    Category = ExternalLinkCategory.Social,
                    AccentColor = new Color(0.278f, 0.443f, 0.365f, 1f),
                    CardTintBg = new Color(0.941f, 0.961f, 0.929f, 1f),
                    BadgeBg = new Color(0.878f, 0.925f, 0.871f, 1f),
                    BadgeFg = new Color(0.247f, 0.408f, 0.314f, 1f),
                    PreviewTag = "[动态]",
                    DefaultBadgeLabel = "微光动态",
                    TabSuffix = "动态",
                    CardActionText = "点击查看动态 →",
                    LikeLabel = "赞",
                    LikedLabel = "已赞",
                    LikeToast = "已为这条动态点赞",
                    CommentLabel = "评论",
                    BookmarkLabel = "收藏",
                    BookmarkedLabel = "已收藏",
                    ShareLabel = "转发",
                    CommentsHeaderPrefix = "全部评论",
                    HeadlineFirst = false,
                    HideAuthorAvatar = false,
                    TitleFontSize = 25
                };
                break;
        }

        if (entry != null && !string.IsNullOrWhiteSpace(entry.accentColorHex) &&
            ColorUtility.TryParseHtmlString(entry.accentColorHex.Trim(), out Color customAccent))
        {
            theme.AccentColor = customAccent;
            if (cat == ExternalLinkCategory.News)
                theme.BadgeBg = customAccent;
            else
                theme.BadgeFg = customAccent;
        }

        return theme;
    }

    /// <summary>用于左侧会话列表预览摘要：把 [[link:id]] 替换为友好的“[新闻]/[动态] 标题”，并剥离 [[clue:...]] 内联标记</summary>
    public static string FormatPreviewText(string rawText)
    {
        string noHesitate = ChatMarkupHelper.StripInlineMarkupForPlainText(rawText);
        if (!TryExtractLink(noHesitate, out string clean, out _, out ExternalLinkEntry entry))
            return noHesitate;

        ExternalLinkTheme theme = ResolveTheme(entry);
        string tag = string.IsNullOrEmpty(theme.PreviewTag) ? "[链接]" : theme.PreviewTag;
        string title = entry != null && !string.IsNullOrEmpty(entry.cardTitle)
            ? entry.cardTitle
            : "外链分享";

        return string.IsNullOrEmpty(clean)
            ? $"{tag} {title}"
            : $"{clean} {tag} {title}";
    }
}
