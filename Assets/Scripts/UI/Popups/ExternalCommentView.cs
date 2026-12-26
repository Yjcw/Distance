using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>外链评论行。池对象只注册一次按钮，换页时重新绑定作者、正文和互动状态。</summary>
public sealed class ExternalCommentView : MonoBehaviour
{
    [Header("身份与正文")]
    [SerializeField] private Image avatar;
    [SerializeField] private Text initial;
    [SerializeField] private Text author;
    [SerializeField] private Image badge;
    [SerializeField] private Text badgeText;
    [SerializeField] private Text timeLabel;
    [SerializeField] private Text floor;
    [SerializeField] private GameObject spacer;
    [SerializeField] private InlineClueTextHighlighter body;

    [Header("评论互动")]
    [SerializeField] private Button like;
    [SerializeField] private Image likeIcon;
    [SerializeField] private Text likeText;
    [SerializeField] private Button dislike;
    [SerializeField] private Image dislikeIcon;
    [SerializeField] private Text dislikeText;
    [SerializeField] private Button reply;
    [SerializeField] private Color likedColor = new Color(0.231f, 0.510f, 0.965f);
    [SerializeField] private Color dislikedColor = new Color(0.247f, 0.298f, 0.396f);

    private Sprite initialBackground, up, down, upSelected, downSelected;
    private Color idleColor;
    private string key, rawTime;
    private int baseLikes;
    private Dictionary<string, Vote> votes;
    private Action<ContextClueEntry, bool> onClick, onHover;

    public enum Vote { None, Like, Dislike }

    public void Initialize(Dictionary<string, Vote> history,
        Sprite likeIdle, Sprite likeSelected, Sprite dislikeIdle, Sprite dislikeSelected,
        Action<ContextClueEntry, bool> clueClicked, Action<ContextClueEntry, bool> clueHovered, Action replyClicked)
    {
        votes = history;
        onClick = clueClicked;
        onHover = clueHovered;
        initialBackground = avatar.sprite;
        idleColor = timeLabel.color;
        up = likeIdle != null ? likeIdle : likeIcon.sprite;
        down = dislikeIdle != null ? dislikeIdle : dislikeIcon.sprite;
        upSelected = likeSelected != null ? likeSelected : up;
        downSelected = dislikeSelected != null ? dislikeSelected : down;
        like.onClick.AddListener(() => Toggle(Vote.Like));
        dislike.onClick.AddListener(() => Toggle(Vote.Dislike));
        reply.onClick.AddListener(() => replyClicked());
    }

    public void Bind(ExternalLinkEntry entry, int index, ExternalLinkTheme theme)
    {
        ExternalLinkComment c = entry.comments[index];
        key = $"{entry.id}::c{index}";
        baseLikes = c.likeCount > 0 ? c.likeCount : ComputeDefaultCommentLikes(key, c.content);
        string rawAuthor = string.IsNullOrWhiteSpace(c.authorName) ? "匿名网友" : c.authorName.Trim();
        bool isAuthorBadge = c.isAuthor
            || rawAuthor.Contains("作者")
            || rawAuthor.Contains("楼主")
            || (!string.IsNullOrWhiteSpace(entry.authorName) && rawAuthor == entry.authorName.Trim());
        string displayAuthor = CleanAuthorDisplayName(rawAuthor, isAuthorBadge);
        // 编辑器中有些昵称自带“2F · ”等原始楼层，保留原号，避免同时显示两个楼层。
        Sprite picture = ResolveCommentAvatar(c, displayAuthor, key);
        bool forum = theme.Category == ExternalLinkCategory.Forum;
        string floorNumber = forum ? ExtractFloor(ref displayAuthor) : null;
        author.text = displayAuthor;
        badge.gameObject.SetActive(isAuthorBadge);
        badge.color = theme.BadgeBg;
        badgeText.color = theme.BadgeFg;
        badgeText.text = forum ? "楼主" : "作者";
        floor.gameObject.SetActive(floorNumber != null);
        spacer.SetActive(floorNumber != null);
        floor.text = floorNumber != null ? "#" + floorNumber : string.Empty;
        rawTime = c.timeText ?? string.Empty;
        RefreshTime();

        avatar.sprite = picture != null ? picture : initialBackground;
        avatar.color = picture != null ? Color.white : isAuthorBadge ? theme.AccentColor : PickAvatarColor(displayAuthor);
        initial.gameObject.SetActive(picture == null);
        if (picture == null) initial.text = ExtractAvatarInitial(displayAuthor);

        body.Bind(c.content, $"{displayAuthor} · 评论区", entry.id, onClick, onHover);
        body.enabled = body.HasClues;
        RefreshVotes();
    }

    private static string ExtractFloor(ref string name)
    {
        int dot = name.IndexOf('·');
        if (dot < 2 || dot == name.Length - 1) return null;
        string prefix = name.Substring(0, dot).Trim();
        if (!prefix.EndsWith("F", StringComparison.OrdinalIgnoreCase) ||
            !int.TryParse(prefix.Substring(0, prefix.Length - 1), out int floorNumber)) return null;
        name = name.Substring(dot + 1).Trim();
        return floorNumber.ToString();
    }

    public void RefreshTime() => timeLabel.text = GameClockService.FormatDynamicTimeExpression(rawTime);

    private void Toggle(Vote vote)
    {
        if (votes.TryGetValue(key, out var old) && old == vote) votes.Remove(key);
        else votes[key] = vote;
        RefreshVotes();
    }

    private void RefreshVotes()
    {
        votes.TryGetValue(key, out var vote);
        bool liked = vote == Vote.Like;
        bool disliked = vote == Vote.Dislike;
        likeIcon.sprite = liked ? upSelected : up;
        dislikeIcon.sprite = disliked ? downSelected : down;
        likeText.color = likeIcon.color = liked ? likedColor : idleColor;
        dislikeText.color = dislikeIcon.color = disliked ? dislikedColor : idleColor;
        likeText.text = $"赞 {baseLikes + (liked ? 1 : 0)}";
        dislikeText.text = disliked ? "已踩" : "踩";
    }

    [Header("无头像时的首字底色")]
    [SerializeField] private Color[] avatarPalette = new Color[]
    {
        new Color(0.357f, 0.549f, 0.847f, 1f), // 雾蓝
        new Color(0.220f, 0.643f, 0.588f, 1f), // 鼠尾草青
        new Color(0.835f, 0.514f, 0.329f, 1f), // 暖杏橙
        new Color(0.576f, 0.467f, 0.788f, 1f), // 丁香紫
        new Color(0.816f, 0.431f, 0.537f, 1f), // 柔和玫粉
        new Color(0.416f, 0.545f, 0.659f, 1f), // 灰钢蓝
    };

    private static readonly string[] NetizenAvatarPool =
    {
        "UI/CommentAvatars/Avatar_Net_Cat",
        "UI/CommentAvatars/Avatar_Net_Duck",
        "UI/CommentAvatars/Avatar_Net_Tea",
        "UI/CommentAvatars/Avatar_Net_Moon",
        "UI/CommentAvatars/Avatar_Net_Frog",
        "UI/CommentAvatars/Avatar_Net_Shiba",
        "UI/CommentAvatars/Avatar_Net_Umbrella",
        "UI/CommentAvatars/Avatar_Net_PixelBot",
    };
    private static string CleanAuthorDisplayName(string rawAuthor, bool hasAuthorBadge)
    {
        if (string.IsNullOrWhiteSpace(rawAuthor)) return "匿名网友";
        string cleaned = rawAuthor.Trim();
        if (hasAuthorBadge)
        {
            cleaned = cleaned
                .Replace("（作者回复）", "")
                .Replace("(作者回复)", "")
                .Replace("（作者）", "")
                .Replace("(作者)", "")
                .Replace("（楼主）", "")
                .Replace("(楼主)", "")
                .Trim();
        }
        return string.IsNullOrEmpty(cleaned) ? rawAuthor.Trim() : cleaned;
    }

    private static Sprite ResolveCommentAvatar(ExternalLinkComment comment, string displayAuthor, string commentKey)
    {
        if (comment != null && !string.IsNullOrWhiteSpace(comment.avatarPath))
        {
            Sprite explicitSp = Resources.Load<Sprite>(comment.avatarPath.Trim());
            if (explicitSp != null) return explicitSp;
        }

        // 昵称关键词趣味联动匹配（如“橘猫”自动配橘猫头像，“咖啡师/热汤面”配热饮，“雨伞”配小黄伞）
        string name = displayAuthor ?? string.Empty;
        string matchedPath = null;
        if (name.Contains("猫") || name.Contains("橘")) matchedPath = "UI/CommentAvatars/Avatar_Net_Cat";
        else if (name.Contains("鸭") || name.Contains("酷")) matchedPath = "UI/CommentAvatars/Avatar_Net_Duck";
        else if (name.Contains("咖啡") || name.Contains("茶") || name.Contains("面") || name.Contains("汤")) matchedPath = "UI/CommentAvatars/Avatar_Net_Tea";
        else if (name.Contains("夜") || name.Contains("晚") || name.Contains("月") || name.Contains("星")) matchedPath = "UI/CommentAvatars/Avatar_Net_Moon";
        else if (name.Contains("蛙") || name.Contains("慢")) matchedPath = "UI/CommentAvatars/Avatar_Net_Frog";
        else if (name.Contains("柴") || name.Contains("狗") || name.Contains("木") || name.Contains("林")) matchedPath = "UI/CommentAvatars/Avatar_Net_Shiba";
        else if (name.Contains("雨") || name.Contains("伞")) matchedPath = "UI/CommentAvatars/Avatar_Net_Umbrella";
        else if (name.Contains("AI") || name.Contains("终端") || name.Contains("机器人")) matchedPath = "UI/CommentAvatars/Avatar_Net_PixelBot";

        if (!string.IsNullOrEmpty(matchedPath))
        {
            Sprite matchedSp = Resources.Load<Sprite>(matchedPath);
            if (matchedSp != null) return matchedSp;
        }

        // 其他网友按稳定哈希约 60% 概率分配趣味/彩蛋头像（含像素小机器人彩蛋），约 40% 保留极简首字头像
        int hash = 23;
        string seed = (commentKey ?? string.Empty) + "|" + name;
        for (int i = 0; i < seed.Length; i++) hash = hash * 31 + seed[i];
        int bucket = Math.Abs(hash % 10);
        if (bucket < 6 && NetizenAvatarPool.Length > 0)
        {
            int idx = Mathf.Abs(hash / 10) % NetizenAvatarPool.Length;
            return Resources.Load<Sprite>(NetizenAvatarPool[idx]);
        }
        return null;
    }

    private Color PickAvatarColor(string name)
    {
        int hash = 0;
        for (int i = 0; i < name.Length; i++) hash = hash * 31 + name[i];
        if (avatarPalette == null || avatarPalette.Length == 0) return Color.gray;
        int idx = Math.Abs(hash % avatarPalette.Length);
        return avatarPalette[idx];
    }

    private static string ExtractAvatarInitial(string authorName)
    {
        if (string.IsNullOrWhiteSpace(authorName)) return "网";
        // 处理论坛如 "2F · 路过的橘猫" -> 取后半昵称首字
        int dotIdx = authorName.IndexOf('·');
        string clean = dotIdx >= 0 && dotIdx + 1 < authorName.Length
            ? authorName.Substring(dotIdx + 1).Trim()
            : authorName.Trim();
        return string.IsNullOrEmpty(clean) ? authorName.Substring(0, 1) : clean.Substring(0, 1);
    }

    private static int ComputeDefaultCommentLikes(string key, string content)
    {
        int hash = 17;
        string src = (key ?? string.Empty) + (content ?? string.Empty);
        for (int i = 0; i < src.Length; i++) hash = hash * 29 + src[i];
        return 3 + (Math.Abs(hash % 24));
    }
}
