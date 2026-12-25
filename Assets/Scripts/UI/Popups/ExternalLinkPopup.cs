using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 聊天外链 / 社媒帖子查看弹窗（高拟真桌面内置迷你浏览器）：
/// - 丝滑弹出/关闭动效（缩放 + 上浮 + 遮罩淡入淡出）；
/// - 真实网页加载态（顶部细蓝进度条 + 渐变圆环旋转加载图标 + 正文淡入）；
/// - 帖子互动体验（点赞 +1 弹性动效、收藏、评论快速定位、复制链接 Toast、刷新重载），状态按 linkId 持久记忆；
/// - 纯 JSON 驱动，支持 Esc / 点击遮罩 / 点击关闭按钮退出。
/// </summary>
public class ExternalLinkPopup : MonoBehaviour
{
    [Header("弹窗外框与动效组件")]
    [SerializeField] private GameObject popupRoot;
    [SerializeField] private CanvasGroup backdropCanvasGroup;
    [SerializeField] private Button backdropButton;
    [SerializeField] private RectTransform windowRect;
    [SerializeField] private CanvasGroup windowCanvasGroup;

    [Header("窗口标题栏与浏览器导航栏")]
    [SerializeField] private Text tabTitleText;
    [SerializeField] private Button closeButton;
    [SerializeField] private Button backButton;
    [SerializeField] private Button forwardButton;
    [SerializeField] private Button refreshButton;
    [SerializeField] private Text platformBadgeText;
    [SerializeField] private Text urlText;
    [SerializeField] private RectTransform topProgressBarFill;
    [SerializeField] private CanvasGroup topProgressCanvasGroup;

    [Header("网页加载覆盖层")]
    [SerializeField] private GameObject loadingOverlayRoot;
    [SerializeField] private CanvasGroup loadingCanvasGroup;
    [SerializeField] private RectTransform spinnerRect;
    [SerializeField] private Text loadingStatusText;

    [Header("帖子主体内容")]
    [SerializeField] private ScrollRect scrollRect;
    [SerializeField] private CanvasGroup contentCanvasGroup;
    [SerializeField] private Image authorAvatarImage;
    [SerializeField] private Sprite defaultAuthorAvatar;
    [SerializeField] private Text authorNameText;
    [SerializeField] private Text authorMetaText;
    [SerializeField] private Text postTitleText;
    [SerializeField] private Text postBodyText;
    [SerializeField] private Text tagsText;
    [SerializeField] private GameObject imageContainerRoot;
    [SerializeField] private Image postImage;

    [Header("社媒互动工具栏")]
    [SerializeField] private Button likeButton;
    [SerializeField] private Image likeButtonBg;
    [SerializeField] private Image likeIconImage;
    [SerializeField] private RectTransform likeIconRect;
    [SerializeField] private Text likeCountText;
    [SerializeField] private Sprite heartOutlineSprite;
    [SerializeField] private Sprite heartFilledSprite;

    [SerializeField] private Button commentButton;
    [SerializeField] private Text commentCountText;

    [SerializeField] private Button bookmarkButton;
    [SerializeField] private Image bookmarkButtonBg;
    [SerializeField] private Image bookmarkIconImage;
    [SerializeField] private RectTransform bookmarkIconRect;
    [SerializeField] private Text bookmarkLabelText;
    [SerializeField] private Sprite bookmarkOutlineSprite;
    [SerializeField] private Sprite bookmarkFilledSprite;

    [SerializeField] private Button shareButton;
    [SerializeField] private Text shareLabelText;

    [Header("评论区、底栏与轻提示 Toast")]
    [SerializeField] private GameObject commentsHeaderRoot;
    [SerializeField] private Text commentsHeaderText;
    [SerializeField] private Transform commentsContentRoot;
    [SerializeField] private Text statusBarLeftText;
    [SerializeField] private Text statusBarRightText;
    [SerializeField] private GameObject toastRoot;
    [SerializeField] private CanvasGroup toastCanvasGroup;
    [SerializeField] private Text toastText;

    private readonly List<GameObject> spawnedComments = new List<GameObject>();
    private readonly HashSet<string> likedIds = new HashSet<string>();
    private readonly HashSet<string> bookmarkedIds = new HashSet<string>();
    private readonly HashSet<string> visitedIds = new HashSet<string>();

    private ExternalLinkEntry currentEntry;

    // Animation state (unscaledDeltaTime)
    private bool isOpeningAnim;
    private bool isClosingAnim;
    private float windowAnimElapsed;
    private const float OpenAnimDuration = 0.24f;
    private const float CloseAnimDuration = 0.15f;

    private bool isLoadingPage;
    private float loadElapsed;
    private float loadDuration = 0.42f;
    private bool isFadingOutLoading;
    private float loadingFadeElapsed;
    private const float LoadingFadeDuration = 0.18f;

    private float likePopElapsed = -1f;
    private float bookmarkPopElapsed = -1f;
    private const float PopAnimDuration = 0.28f;

    private float toastTimer = -1f;
    private const float ToastHoldDuration = 1.55f;
    private const float ToastFadeDuration = 0.25f;

    private bool isScrollingToComments;

    private static readonly Color CommentBgColor = new Color(0.957f, 0.969f, 0.984f, 1f);
    private static readonly Color CommentAuthorColor = new Color(0.118f, 0.149f, 0.204f, 1f);
    private static readonly Color CommentTimeColor = new Color(0.510f, 0.557f, 0.635f, 1f);
    private static readonly Color CommentBodyColor = new Color(0.200f, 0.243f, 0.318f, 1f);

    private static readonly Color ActionIdleBg = new Color(0.949f, 0.961f, 0.980f, 1f);
    private static readonly Color ActionIdleFg = new Color(0.369f, 0.412f, 0.486f, 1f);
    private static readonly Color LikeActiveBg = new Color(0.992f, 0.918f, 0.945f, 1f);
    private static readonly Color LikeActiveFg = new Color(0.910f, 0.290f, 0.455f, 1f);
    private static readonly Color BookmarkActiveBg = new Color(0.996f, 0.957f, 0.875f, 1f);
    private static readonly Color BookmarkActiveFg = new Color(0.847f, 0.576f, 0.086f, 1f);

    public bool IsVisible => popupRoot != null && popupRoot.activeSelf && !isClosingAnim;

    private void Awake()
    {
        if (closeButton != null) closeButton.onClick.AddListener(Hide);
        if (backdropButton != null) backdropButton.onClick.AddListener(Hide);
        if (refreshButton != null) refreshButton.onClick.AddListener(HandleRefreshClicked);
        if (backButton != null) backButton.onClick.AddListener(() => ShowToast("已是当前浏览页起点"));
        if (forwardButton != null) forwardButton.onClick.AddListener(() => ShowToast("没有更靠后的浏览记录"));
        if (likeButton != null) likeButton.onClick.AddListener(HandleLikeClicked);
        if (commentButton != null) commentButton.onClick.AddListener(HandleCommentClicked);
        if (bookmarkButton != null) bookmarkButton.onClick.AddListener(HandleBookmarkClicked);
        if (shareButton != null) shareButton.onClick.AddListener(HandleShareClicked);

        GameEventBus.Subscribe<ExternalLinkClickedEvent>(HandleExternalLinkClicked);
        HideImmediate();
    }

    private void OnDestroy()
    {
        GameEventBus.Unsubscribe<ExternalLinkClickedEvent>(HandleExternalLinkClicked);
    }

    private void Update()
    {
        if (popupRoot == null || !popupRoot.activeSelf) return;
        float dt = Time.unscaledDeltaTime;

        // 1. Open / Close window animation
        if (isOpeningAnim)
        {
            windowAnimElapsed += dt;
            float t = Mathf.Clamp01(windowAnimElapsed / OpenAnimDuration);
            float ease = 1f - Mathf.Pow(1f - t, 3f);
            if (backdropCanvasGroup != null) backdropCanvasGroup.alpha = ease;
            if (windowCanvasGroup != null) windowCanvasGroup.alpha = ease;
            if (windowRect != null)
            {
                float s = Mathf.Lerp(0.93f, 1f, ease);
                windowRect.localScale = new Vector3(s, s, 1f);
                windowRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(-16f, 0f, ease));
            }
            if (t >= 1f) isOpeningAnim = false;
        }
        else if (isClosingAnim)
        {
            windowAnimElapsed += dt;
            float t = Mathf.Clamp01(windowAnimElapsed / CloseAnimDuration);
            float inv = 1f - t * t;
            if (backdropCanvasGroup != null) backdropCanvasGroup.alpha = inv;
            if (windowCanvasGroup != null) windowCanvasGroup.alpha = inv;
            if (windowRect != null)
            {
                float s = Mathf.Lerp(1f, 0.95f, t);
                windowRect.localScale = new Vector3(s, s, 1f);
                windowRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(0f, -10f, t));
            }
            if (t >= 1f)
            {
                isClosingAnim = false;
                popupRoot.SetActive(false);
                return;
            }
        }

        // 2. Loading spinner + top browser progress bar
        if (isLoadingPage)
        {
            loadElapsed += dt;
            if (spinnerRect != null)
                spinnerRect.Rotate(0f, 0f, -380f * dt);

            float p = Mathf.Clamp01(loadElapsed / loadDuration);
            float barProgress = 1f - Mathf.Pow(1f - p, 2.2f);
            SetProgressBar(barProgress * 0.92f, 1f);

            if (p >= 1f)
            {
                isLoadingPage = false;
                isFadingOutLoading = true;
                loadingFadeElapsed = 0f;
                UpdateStatusBar(loading: false);
            }
        }
        else if (isFadingOutLoading)
        {
            loadingFadeElapsed += dt;
            if (spinnerRect != null)
                spinnerRect.Rotate(0f, 0f, -260f * dt);

            float t = Mathf.Clamp01(loadingFadeElapsed / LoadingFadeDuration);
            float ease = 1f - Mathf.Pow(1f - t, 3f);

            if (loadingCanvasGroup != null) loadingCanvasGroup.alpha = 1f - ease;
            if (contentCanvasGroup != null) contentCanvasGroup.alpha = ease;
            SetProgressBar(Mathf.Lerp(0.92f, 1f, ease), 1f - ease);

            if (t >= 1f)
            {
                isFadingOutLoading = false;
                if (loadingOverlayRoot != null) loadingOverlayRoot.SetActive(false);
                if (contentCanvasGroup != null) contentCanvasGroup.alpha = 1f;
                SetProgressBar(0f, 0f);
            }
        }

        // 3. Elastic pop animations on Like / Bookmark icons
        if (likePopElapsed >= 0f)
        {
            likePopElapsed += dt;
            float t = Mathf.Clamp01(likePopElapsed / PopAnimDuration);
            float scale = 1f + Mathf.Sin(t * Mathf.PI) * 0.34f;
            if (likeIconRect != null) likeIconRect.localScale = new Vector3(scale, scale, 1f);
            if (t >= 1f)
            {
                if (likeIconRect != null) likeIconRect.localScale = Vector3.one;
                likePopElapsed = -1f;
            }
        }

        if (bookmarkPopElapsed >= 0f)
        {
            bookmarkPopElapsed += dt;
            float t = Mathf.Clamp01(bookmarkPopElapsed / PopAnimDuration);
            float scale = 1f + Mathf.Sin(t * Mathf.PI) * 0.28f;
            if (bookmarkIconRect != null) bookmarkIconRect.localScale = new Vector3(scale, scale, 1f);
            if (t >= 1f)
            {
                if (bookmarkIconRect != null) bookmarkIconRect.localScale = Vector3.one;
                bookmarkPopElapsed = -1f;
            }
        }

        // 4. Smooth scroll to comments when Comment button clicked
        if (isScrollingToComments && scrollRect != null)
        {
            scrollRect.verticalNormalizedPosition = Mathf.Lerp(scrollRect.verticalNormalizedPosition, 0f, 1f - Mathf.Exp(-10f * dt));
            if (scrollRect.verticalNormalizedPosition < 0.01f)
            {
                scrollRect.verticalNormalizedPosition = 0f;
                isScrollingToComments = false;
            }
        }

        // 5. In-window Toast fade
        if (toastTimer >= 0f && toastRoot != null)
        {
            toastTimer += dt;
            if (toastTimer < 0.14f)
            {
                if (toastCanvasGroup != null) toastCanvasGroup.alpha = toastTimer / 0.14f;
            }
            else if (toastTimer < 0.14f + ToastHoldDuration)
            {
                if (toastCanvasGroup != null) toastCanvasGroup.alpha = 1f;
            }
            else
            {
                float fadeT = (toastTimer - 0.14f - ToastHoldDuration) / ToastFadeDuration;
                if (toastCanvasGroup != null) toastCanvasGroup.alpha = Mathf.Clamp01(1f - fadeT);
                if (fadeT >= 1f)
                {
                    toastRoot.SetActive(false);
                    toastTimer = -1f;
                }
            }
        }
    }

    private void HandleExternalLinkClicked(ExternalLinkClickedEvent evt)
    {
        ExternalLinkEntry entry = ExternalLinkRegistry.Get(evt.LinkId);
        if (entry != null)
            Show(entry);
    }

    public void Show(ExternalLinkEntry entry)
    {
        if (popupRoot == null || entry == null) return;
        currentEntry = entry;
        BindContent(entry);

        bool firstVisit = visitedIds.Add(entry.id);
        popupRoot.SetActive(true);
        isClosingAnim = false;
        isOpeningAnim = true;
        windowAnimElapsed = 0f;
        isScrollingToComments = false;

        if (backdropCanvasGroup != null) backdropCanvasGroup.alpha = 0f;
        if (windowCanvasGroup != null) windowCanvasGroup.alpha = 0f;
        if (windowRect != null)
        {
            windowRect.localScale = new Vector3(0.93f, 0.93f, 1f);
            windowRect.anchoredPosition = new Vector2(0f, -16f);
        }

        BeginPageLoading(firstVisit ? 0.44f : 0.20f);
    }

    /// <summary>供编辑器预览截图使用：直接跳过淡入与加载动画展示完整态（或指定加载态）</summary>
    public void ShowInstantForPreview(ExternalLinkEntry entry, bool showLoadingState = false, bool previewLiked = false)
    {
        if (popupRoot == null || entry == null) return;
        currentEntry = entry;
        if (previewLiked) likedIds.Add(entry.id);
        BindContent(entry);

        popupRoot.SetActive(true);
        isOpeningAnim = false;
        isClosingAnim = false;
        isLoadingPage = showLoadingState;
        isFadingOutLoading = false;

        if (backdropCanvasGroup != null) backdropCanvasGroup.alpha = 1f;
        if (windowCanvasGroup != null) windowCanvasGroup.alpha = 1f;
        if (windowRect != null)
        {
            windowRect.localScale = Vector3.one;
            windowRect.anchoredPosition = Vector2.zero;
        }

        if (loadingOverlayRoot != null) loadingOverlayRoot.SetActive(showLoadingState);
        if (loadingCanvasGroup != null) loadingCanvasGroup.alpha = showLoadingState ? 1f : 0f;
        if (contentCanvasGroup != null) contentCanvasGroup.alpha = showLoadingState ? 0.08f : 1f;
        SetProgressBar(showLoadingState ? 0.62f : 0f, showLoadingState ? 1f : 0f);
        UpdateStatusBar(showLoadingState);
    }

    public void Hide()
    {
        if (popupRoot == null || !popupRoot.activeSelf || isClosingAnim) return;
        isOpeningAnim = false;
        isClosingAnim = true;
        windowAnimElapsed = 0f;
        if (toastRoot != null) toastRoot.SetActive(false);
        toastTimer = -1f;
    }

    private void HideImmediate()
    {
        isOpeningAnim = false;
        isClosingAnim = false;
        isLoadingPage = false;
        isFadingOutLoading = false;
        if (toastRoot != null) toastRoot.SetActive(false);
        if (popupRoot != null) popupRoot.SetActive(false);
    }

    private void BeginPageLoading(float duration)
    {
        loadDuration = Mathf.Max(0.15f, duration);
        loadElapsed = 0f;
        isLoadingPage = true;
        isFadingOutLoading = false;

        if (loadingOverlayRoot != null) loadingOverlayRoot.SetActive(true);
        if (loadingCanvasGroup != null) loadingCanvasGroup.alpha = 1f;
        if (contentCanvasGroup != null) contentCanvasGroup.alpha = 0f;
        if (spinnerRect != null) spinnerRect.localRotation = Quaternion.identity;
        if (loadingStatusText != null)
        {
            loadingStatusText.font = UIFontHelper.ResolveDefaultFont();
            loadingStatusText.text = "正在加载页面内容…";
        }
        SetProgressBar(0.08f, 1f);
        UpdateStatusBar(loading: true);
    }

    private void BindContent(ExternalLinkEntry entry)
    {
        Font uiFont = UIFontHelper.ResolveDefaultFont();
        Font narrativeFont = UIFontHelper.ResolveNarrativeFont();

        string plat = string.IsNullOrEmpty(entry.platformName) ? "网页预览" : entry.platformName;
        if (tabTitleText != null)
        {
            tabTitleText.font = uiFont;
            string shortTitle = string.IsNullOrEmpty(entry.authorName) ? plat : $"{plat} · {entry.authorName}的动态";
            tabTitleText.text = shortTitle;
        }

        if (platformBadgeText != null)
        {
            platformBadgeText.font = uiFont;
            platformBadgeText.text = plat;
        }

        if (urlText != null)
        {
            urlText.font = uiFont;
            urlText.text = string.IsNullOrEmpty(entry.urlDisplay) ? "https://moment.link/post" : entry.urlDisplay;
        }

        if (authorAvatarImage != null)
        {
            Sprite av = !string.IsNullOrEmpty(entry.authorAvatarPath)
                ? Resources.Load<Sprite>(entry.authorAvatarPath)
                : null;
            authorAvatarImage.sprite = av != null ? av : defaultAuthorAvatar;
        }

        if (authorNameText != null)
        {
            authorNameText.font = uiFont;
            string handlePart = string.IsNullOrEmpty(entry.authorHandle) ? string.Empty : $"  {entry.authorHandle}";
            authorNameText.text = $"{entry.authorName}{handlePart}";
        }

        if (authorMetaText != null)
        {
            authorMetaText.font = uiFont;
            authorMetaText.text = string.IsNullOrEmpty(entry.publishTime) ? "刚刚 · 公开可见" : entry.publishTime;
        }

        if (postTitleText != null)
        {
            bool hasTitle = !string.IsNullOrWhiteSpace(entry.postTitle);
            postTitleText.gameObject.SetActive(hasTitle);
            if (hasTitle)
            {
                postTitleText.font = uiFont;
                postTitleText.text = entry.postTitle;
            }
        }

        if (postBodyText != null)
        {
            postBodyText.font = narrativeFont;
            postBodyText.text = entry.postBody ?? string.Empty;
        }

        if (tagsText != null)
        {
            bool hasTags = entry.tags != null && entry.tags.Length > 0;
            tagsText.gameObject.SetActive(hasTags);
            if (hasTags)
            {
                tagsText.font = uiFont;
                tagsText.text = string.Join("   ", entry.tags);
            }
        }

        if (imageContainerRoot != null)
        {
            Sprite img = !string.IsNullOrEmpty(entry.imageResourcePath)
                ? Resources.Load<Sprite>(entry.imageResourcePath)
                : null;
            imageContainerRoot.SetActive(img != null);
            if (img != null && postImage != null)
                postImage.sprite = img;
        }

        RefreshInteractionButtons();
        RebuildComments(entry.comments, uiFont, narrativeFont);

        if (statusBarRightText != null)
        {
            statusBarRightText.font = uiFont;
            statusBarRightText.text = "按 Esc 或点击空白处关闭";
        }

        Canvas.ForceUpdateCanvases();
        if (scrollRect != null)
            scrollRect.verticalNormalizedPosition = 1f;
    }

    private void RefreshInteractionButtons()
    {
        if (currentEntry == null) return;
        Font uiFont = UIFontHelper.ResolveDefaultFont();

        bool isLiked = likedIds.Contains(currentEntry.id);
        int likes = currentEntry.likeCount + (isLiked ? 1 : 0);

        if (likeButtonBg != null) likeButtonBg.color = isLiked ? LikeActiveBg : ActionIdleBg;
        if (likeIconImage != null)
        {
            likeIconImage.sprite = isLiked && heartFilledSprite != null ? heartFilledSprite : heartOutlineSprite;
            likeIconImage.color = isLiked ? LikeActiveFg : ActionIdleFg;
        }
        if (likeCountText != null)
        {
            likeCountText.font = uiFont;
            likeCountText.text = isLiked ? $"已赞 {likes}" : $"赞 {likes}";
            likeCountText.color = isLiked ? LikeActiveFg : ActionIdleFg;
        }

        int comments = currentEntry.commentCount > 0
            ? currentEntry.commentCount
            : (currentEntry.comments != null ? currentEntry.comments.Length : 0);
        if (commentCountText != null)
        {
            commentCountText.font = uiFont;
            commentCountText.text = $"评论 {comments}";
            commentCountText.color = ActionIdleFg;
        }

        bool isBookmarked = bookmarkedIds.Contains(currentEntry.id);
        if (bookmarkButtonBg != null) bookmarkButtonBg.color = isBookmarked ? BookmarkActiveBg : ActionIdleBg;
        if (bookmarkIconImage != null)
        {
            bookmarkIconImage.sprite = isBookmarked && bookmarkFilledSprite != null ? bookmarkFilledSprite : bookmarkOutlineSprite;
            bookmarkIconImage.color = isBookmarked ? BookmarkActiveFg : ActionIdleFg;
        }
        if (bookmarkLabelText != null)
        {
            bookmarkLabelText.font = uiFont;
            bookmarkLabelText.text = isBookmarked ? "已收藏" : "收藏";
            bookmarkLabelText.color = isBookmarked ? BookmarkActiveFg : ActionIdleFg;
        }

        if (shareLabelText != null)
        {
            shareLabelText.font = uiFont;
            shareLabelText.text = currentEntry.repostCount > 0 ? $"转发 {currentEntry.repostCount}" : "分享";
            shareLabelText.color = ActionIdleFg;
        }
    }

    private void HandleLikeClicked()
    {
        if (currentEntry == null || isLoadingPage) return;
        bool nowLiked;
        if (likedIds.Contains(currentEntry.id))
        {
            likedIds.Remove(currentEntry.id);
            nowLiked = false;
        }
        else
        {
            likedIds.Add(currentEntry.id);
            nowLiked = true;
        }
        likePopElapsed = 0f;
        RefreshInteractionButtons();
        if (nowLiked) ShowToast("已为这条动态点赞");
    }

    private void HandleBookmarkClicked()
    {
        if (currentEntry == null || isLoadingPage) return;
        bool nowSaved;
        if (bookmarkedIds.Contains(currentEntry.id))
        {
            bookmarkedIds.Remove(currentEntry.id);
            nowSaved = false;
        }
        else
        {
            bookmarkedIds.Add(currentEntry.id);
            nowSaved = true;
        }
        bookmarkPopElapsed = 0f;
        RefreshInteractionButtons();
        ShowToast(nowSaved ? "已加入参考收藏夹" : "已取消收藏");
    }

    private void HandleCommentClicked()
    {
        if (isLoadingPage) return;
        isScrollingToComments = true;
    }

    private void HandleShareClicked()
    {
        if (currentEntry == null || isLoadingPage) return;
        if (!string.IsNullOrEmpty(currentEntry.urlDisplay))
            GUIUtility.systemCopyBuffer = currentEntry.urlDisplay;
        ShowToast("已复制链接 · 当前终端仅限只读浏览");
    }

    private void HandleRefreshClicked()
    {
        if (currentEntry == null) return;
        BeginPageLoading(0.45f);
    }

    private void ShowToast(string message)
    {
        if (toastRoot == null || toastText == null || string.IsNullOrEmpty(message)) return;
        toastText.font = UIFontHelper.ResolveDefaultFont();
        toastText.text = message;
        toastRoot.SetActive(true);
        if (toastCanvasGroup != null) toastCanvasGroup.alpha = 0f;
        toastTimer = 0f;
    }

    private void SetProgressBar(float normalizedWidth, float alpha)
    {
        if (topProgressBarFill != null)
            topProgressBarFill.localScale = new Vector3(Mathf.Clamp01(normalizedWidth), 1f, 1f);
        if (topProgressCanvasGroup != null)
            topProgressCanvasGroup.alpha = Mathf.Clamp01(alpha);
    }

    private void UpdateStatusBar(bool loading)
    {
        if (statusBarLeftText == null) return;
        statusBarLeftText.font = UIFontHelper.ResolveDefaultFont();
        string host = ExtractHost(currentEntry != null ? currentEntry.urlDisplay : null);
        statusBarLeftText.text = loading
            ? $"正在建立安全连接 · {host}…"
            : $"已通过安全连接加载 · {host}";
    }

    private static string ExtractHost(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "moment.link";
        string s = url.Replace("https://", "").Replace("http://", "");
        int slash = s.IndexOf('/');
        return slash > 0 ? s.Substring(0, slash) : s;
    }

    private void RebuildComments(ExternalLinkComment[] comments, Font uiFont, Font narrativeFont)
    {
        for (int i = 0; i < spawnedComments.Count; i++)
        {
            if (spawnedComments[i] != null)
                Destroy(spawnedComments[i]);
        }
        spawnedComments.Clear();

        bool hasComments = comments != null && comments.Length > 0 && commentsContentRoot != null;
        if (commentsHeaderRoot != null)
            commentsHeaderRoot.SetActive(hasComments);
        if (commentsHeaderText != null && hasComments)
        {
            commentsHeaderText.font = uiFont;
            commentsHeaderText.text = $"全部评论（{comments.Length}）";
        }

        if (!hasComments) return;

        for (int i = 0; i < comments.Length; i++)
        {
            ExternalLinkComment c = comments[i];
            if (c == null) continue;

            GameObject row = new GameObject($"Comment_{i}", typeof(RectTransform));
            row.transform.SetParent(commentsContentRoot, false);
            Image bg = row.AddComponent<Image>();
            bg.color = CommentBgColor;
            bg.raycastTarget = false;

            VerticalLayoutGroup vlg = row.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(16, 16, 11, 11);
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            GameObject hdr = new GameObject("Header", typeof(RectTransform));
            hdr.transform.SetParent(row.transform, false);
            HorizontalLayoutGroup hlg = hdr.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            CreateCommentText("Author", hdr.transform, uiFont, 13, FontStyle.Bold, CommentAuthorColor, c.authorName);
            CreateCommentText("Time", hdr.transform, uiFont, 11, FontStyle.Normal, CommentTimeColor, c.timeText);

            Text body = CreateCommentText("Body", row.transform, narrativeFont, 14, FontStyle.Normal, CommentBodyColor, c.content);
            body.lineSpacing = 1.24f;

            spawnedComments.Add(row);
        }
    }

    private static Text CreateCommentText(string name, Transform parent, Font font, int size, FontStyle style, Color color, string text)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Text t = go.AddComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.fontStyle = style;
        t.color = color;
        t.text = text ?? string.Empty;
        t.raycastTarget = false;
        t.supportRichText = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }
}
