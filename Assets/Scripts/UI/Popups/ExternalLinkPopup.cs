using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 聊天外链 / 多类别网页查看弹窗（高拟真桌面内置迷你浏览器）：
/// - 舒适黄金阅读比例（默认 1140×860，正文 20px / 标题 25~28px / 评论 17px）；
/// - 支持标题栏自由拖动、双击/按钮切换最大化（1140×860 ↔ 1560×960）以及右下角安全范围自由缩放（920×660 ~ 1620×960）；
/// - 真实网页加载态（主题色细进度条 + 渐变圆环旋转加载 + 正文柔淡入）；
/// - 主内容支持点赞/点踩互斥联动、收藏、评论定位、复制链接与刷新重载；
/// - 现实社媒/论坛级评论区（彩色首字圆形头像、作者/楼主徽章、楼层号、单条评论赞/踩互斥与回复提示），状态跨打开持久记忆。
/// </summary>
public class ExternalLinkPopup : MonoBehaviour
{
    [Header("弹窗外框与动效组件")]
    [SerializeField] private GameObject popupRoot;
    [SerializeField] private CanvasGroup backdropCanvasGroup;
    [SerializeField] private Button backdropButton;
    [SerializeField] private RectTransform windowRect;
    [SerializeField] private CanvasGroup windowCanvasGroup;

    [Header("窗口标题栏、拖动/缩放与浏览器导航栏")]
    [SerializeField] private PopupDragBarHandle dragBarHandle;
    [SerializeField] private PopupResizeCornerHandle resizeCornerHandle;
    [SerializeField] private Text tabTitleText;
    [SerializeField] private Button minimizeButton;
    [SerializeField] private Button maximizeButton;
    [SerializeField] private Image maximizeIconImage;
    [SerializeField] private Sprite maximizeSprite;
    [SerializeField] private Sprite restoreSprite;
    [SerializeField] private Button closeButton;
    [SerializeField] private Button backButton;
    [SerializeField] private Button forwardButton;
    [SerializeField] private Button refreshButton;
    [SerializeField] private Image platformBadgeBg;
    [SerializeField] private Text platformBadgeText;
    [SerializeField] private Text urlText;
    [SerializeField] private RectTransform topProgressBarFill;
    [SerializeField] private Image topProgressBarImage;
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

    [Header("社媒互动工具栏（赞 / 踩 / 评论 / 收藏 / 分享）")]
    [SerializeField] private Button likeButton;
    [SerializeField] private Image likeButtonBg;
    [SerializeField] private Image likeIconImage;
    [SerializeField] private RectTransform likeIconRect;
    [SerializeField] private Text likeCountText;
    [SerializeField] private Sprite heartOutlineSprite;
    [SerializeField] private Sprite heartFilledSprite;

    [SerializeField] private Button dislikeButton;
    [SerializeField] private Image dislikeButtonBg;
    [SerializeField] private Image dislikeIconImage;
    [SerializeField] private RectTransform dislikeIconRect;
    [SerializeField] private Text dislikeCountText;
    [SerializeField] private Sprite thumbUpOutlineSprite;
    [SerializeField] private Sprite thumbUpFilledSprite;
    [SerializeField] private Sprite thumbDownOutlineSprite;
    [SerializeField] private Sprite thumbDownFilledSprite;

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
    private readonly List<(Text label, string rawTemplate)> dynamicCommentTimeLabels = new List<(Text, string)>();
    private readonly HashSet<string> likedIds = new HashSet<string>();
    private readonly HashSet<string> dislikedIds = new HashSet<string>();
    private readonly HashSet<string> bookmarkedIds = new HashSet<string>();
    private readonly HashSet<string> visitedIds = new HashSet<string>();
    private readonly HashSet<string> likedCommentKeys = new HashSet<string>();
    private readonly HashSet<string> dislikedCommentKeys = new HashSet<string>();

    private ExternalLinkEntry currentEntry;
    private ExternalLinkTheme currentTheme;
    private Transform cachedAuthorRow;
    private GameObject cachedAuthorAvatarRoot;
    private Button pageCluesButton;
    private Image pageCluesBg;
    private Text pageCluesLabel;
    private InlineClueTextHighlighter postBodyClueHighlighter;
    private string hoverClueStatusHint;

    // 窗口尺寸与拖动状态
    private static readonly Vector2 DefaultWindowSize = new Vector2(1140f, 860f);
    private static readonly Vector2 MaximizedWindowSize = new Vector2(1560f, 960f);
    private static readonly Vector2 MinWindowSize = new Vector2(920f, 660f);
    private static readonly Vector2 MaxWindowSize = new Vector2(1620f, 960f);

    private bool isMaximized;
    private int minimizeHintIndex;
    private Vector2 savedNormalSize = DefaultWindowSize;
    private Vector2 savedNormalPos = Vector2.zero;
    private Vector2 windowTargetPos = Vector2.zero;

    // 动画状态 (unscaledDeltaTime)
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
    private float dislikePopElapsed = -1f;
    private float bookmarkPopElapsed = -1f;
    private const float PopAnimDuration = 0.28f;

    private float toastTimer = -1f;
    private const float ToastHoldDuration = 1.65f;
    private const float ToastFadeDuration = 0.25f;

    private bool isScrollingToComments;

    // 程序化抗锯齿圆角/圆形 Sprite 缓存（用于网友彩色首字头像）
    private static Sprite cachedCircleSprite;

    private static readonly Color CommentBgColor = new Color(0.961f, 0.973f, 0.988f, 1f);
    private static readonly Color CommentDividerColor = new Color(0.898f, 0.922f, 0.953f, 1f);
    private static readonly Color CommentAuthorColor = new Color(0.118f, 0.149f, 0.204f, 1f);
    private static readonly Color CommentTimeColor = new Color(0.510f, 0.557f, 0.635f, 1f);
    private static readonly Color CommentBodyColor = new Color(0.176f, 0.216f, 0.286f, 1f);

    private static readonly Color ActionIdleBg = new Color(0.945f, 0.957f, 0.978f, 1f);
    private static readonly Color ActionIdleFg = new Color(0.369f, 0.412f, 0.486f, 1f);
    private static readonly Color LikeActiveBg = new Color(0.992f, 0.918f, 0.945f, 1f);
    private static readonly Color LikeActiveFg = new Color(0.910f, 0.290f, 0.455f, 1f);
    private static readonly Color DislikeActiveBg = new Color(0.929f, 0.937f, 0.957f, 1f);
    private static readonly Color DislikeActiveFg = new Color(0.247f, 0.298f, 0.396f, 1f);
    private static readonly Color BookmarkActiveBg = new Color(0.996f, 0.957f, 0.875f, 1f);
    private static readonly Color BookmarkActiveFg = new Color(0.847f, 0.576f, 0.086f, 1f);
    private static readonly Color CommentLikeActiveFg = new Color(0.231f, 0.510f, 0.965f, 1f);

    private static readonly Color[] AvatarPalette =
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

    public bool IsVisible => popupRoot != null && popupRoot.activeSelf && !isClosingAnim;

    private void Awake()
    {
        DisableNav(closeButton);
        DisableNav(minimizeButton);
        DisableNav(maximizeButton);
        DisableNav(backButton);
        DisableNav(forwardButton);
        DisableNav(refreshButton);
        DisableNav(likeButton);
        DisableNav(dislikeButton);
        DisableNav(commentButton);
        DisableNav(bookmarkButton);
        DisableNav(shareButton);

        if (closeButton != null) closeButton.onClick.AddListener(Hide);
        if (minimizeButton != null) minimizeButton.onClick.AddListener(HandleMinimizeClicked);
        if (maximizeButton != null) maximizeButton.onClick.AddListener(ToggleMaximize);
        if (backdropButton != null) backdropButton.onClick.AddListener(Hide);
        if (refreshButton != null) refreshButton.onClick.AddListener(HandleRefreshClicked);
        if (backButton != null) backButton.onClick.AddListener(() => ShowToast("已是当前浏览页起点"));
        if (forwardButton != null) forwardButton.onClick.AddListener(() => ShowToast("没有更靠后的浏览记录"));
        if (likeButton != null) likeButton.onClick.AddListener(HandleLikeClicked);
        if (dislikeButton != null) dislikeButton.onClick.AddListener(HandleDislikeClicked);
        if (commentButton != null) commentButton.onClick.AddListener(HandleCommentClicked);
        if (bookmarkButton != null) bookmarkButton.onClick.AddListener(HandleBookmarkClicked);
        if (shareButton != null) shareButton.onClick.AddListener(HandleShareClicked);

        if (dragBarHandle != null)
        {
            dragBarHandle.Dragged += HandleWindowDragged;
            dragBarHandle.DoubleClicked += ToggleMaximize;
        }
        if (resizeCornerHandle != null)
        {
            resizeCornerHandle.Resized += HandleWindowResized;
        }

        if (windowRect != null && windowRect.sizeDelta.x >= MinWindowSize.x)
            savedNormalSize = windowRect.sizeDelta;

        GameEventBus.Subscribe<ExternalLinkClickedEvent>(HandleExternalLinkClicked);
        GameEventBus.Subscribe<ContextClueCollectedEvent>(HandleClueCollectedEvent);
        GameClockService.ClockChanged += RefreshDynamicTimes;
        EnsurePageCluesChip();
        HideImmediate();
    }

    private void OnDestroy()
    {
        GameEventBus.Unsubscribe<ExternalLinkClickedEvent>(HandleExternalLinkClicked);
        GameEventBus.Unsubscribe<ContextClueCollectedEvent>(HandleClueCollectedEvent);
        GameClockService.ClockChanged -= RefreshDynamicTimes;
        if (dragBarHandle != null)
        {
            dragBarHandle.Dragged -= HandleWindowDragged;
            dragBarHandle.DoubleClicked -= ToggleMaximize;
        }
        if (resizeCornerHandle != null)
        {
            resizeCornerHandle.Resized -= HandleWindowResized;
        }
    }

    private static void DisableNav(Button btn)
    {
        if (btn == null) return;
        Navigation nav = btn.navigation;
        nav.mode = Navigation.Mode.None;
        btn.navigation = nav;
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
                float s = Mathf.Lerp(0.94f, 1f, ease);
                windowRect.localScale = new Vector3(s, s, 1f);
                windowRect.anchoredPosition = windowTargetPos + new Vector2(0f, Mathf.Lerp(-16f, 0f, ease));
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
                windowRect.anchoredPosition = windowTargetPos + new Vector2(0f, Mathf.Lerp(0f, -10f, t));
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

        // 3. Elastic pop animations on Like / Dislike / Bookmark icons
        TickPopAnim(ref likePopElapsed, likeIconRect, 0.34f, dt);
        TickPopAnim(ref dislikePopElapsed, dislikeIconRect, 0.28f, dt);
        TickPopAnim(ref bookmarkPopElapsed, bookmarkIconRect, 0.28f, dt);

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

    private static void TickPopAnim(ref float elapsed, RectTransform rect, float amplitude, float dt)
    {
        if (elapsed < 0f) return;
        elapsed += dt;
        float t = Mathf.Clamp01(elapsed / PopAnimDuration);
        float scale = 1f + Mathf.Sin(t * Mathf.PI) * amplitude;
        if (rect != null) rect.localScale = new Vector3(scale, scale, 1f);
        if (t >= 1f)
        {
            if (rect != null) rect.localScale = Vector3.one;
            elapsed = -1f;
        }
    }

    #region 窗口自由拖动 / 最大化 / 安全缩放

    private static readonly string[] MinimizeBlockedHints =
    {
        "沙箱只读浏览页不支持最小化，看完请直接关闭",
        "把外链收进任务栏可能会错过对方的新消息哦",
        "当前专注沟通模式已锁定，暂不支持后台挂起网页"
    };

    private void HandleMinimizeClicked()
    {
        string msg = MinimizeBlockedHints[minimizeHintIndex % MinimizeBlockedHints.Length];
        minimizeHintIndex++;
        ShowToast(msg);
    }

    private void ToggleMaximize()
    {
        if (windowRect == null || isClosingAnim) return;
        isOpeningAnim = false;
        windowRect.localScale = Vector3.one;

        if (!isMaximized)
        {
            savedNormalSize = windowRect.sizeDelta;
            savedNormalPos = windowRect.anchoredPosition;
            isMaximized = true;
            windowRect.sizeDelta = MaximizedWindowSize;
            windowRect.anchoredPosition = Vector2.zero;
            windowTargetPos = Vector2.zero;
        }
        else
        {
            isMaximized = false;
            windowRect.sizeDelta = ClampWindowSize(savedNormalSize);
            windowRect.anchoredPosition = ClampWindowPosition(savedNormalPos, windowRect.sizeDelta);
            windowTargetPos = windowRect.anchoredPosition;
        }

        RefreshMaximizeIcon();
        Canvas.ForceUpdateCanvases();
    }

    private void HandleWindowDragged(Vector2 delta)
    {
        if (windowRect == null || isClosingAnim) return;
        isOpeningAnim = false;
        windowRect.localScale = Vector3.one;

        if (isMaximized)
        {
            isMaximized = false;
            windowRect.sizeDelta = ClampWindowSize(savedNormalSize);
            RefreshMaximizeIcon();
        }

        Vector2 nextPos = SnapPos(ClampWindowPosition(windowRect.anchoredPosition + delta, windowRect.sizeDelta));
        windowRect.anchoredPosition = nextPos;
        windowTargetPos = nextPos;
        savedNormalPos = nextPos;
    }

    private void HandleWindowResized(Vector2 delta)
    {
        if (windowRect == null || isClosingAnim) return;
        isOpeningAnim = false;
        windowRect.localScale = Vector3.one;

        if (isMaximized)
        {
            isMaximized = false;
            RefreshMaximizeIcon();
        }

        Vector2 oldSize = windowRect.sizeDelta;
        // 右下角拖拽：向右拉宽 (+x)，向下拉高 (-y)，宽高对齐偶数避免 pivot=0.5 产生 .5px 亚像素模糊
        Vector2 desired = new Vector2(oldSize.x + delta.x, oldSize.y - delta.y);
        Vector2 clamped = SnapEvenSize(ClampWindowSize(desired));
        Vector2 actualDelta = clamped - oldSize;
        if (actualDelta.sqrMagnitude < 0.001f) return;

        windowRect.sizeDelta = clamped;
        Vector2 compensatedPos = windowRect.anchoredPosition + new Vector2(actualDelta.x * 0.5f, -actualDelta.y * 0.5f);
        compensatedPos = SnapPos(ClampWindowPosition(compensatedPos, clamped));
        windowRect.anchoredPosition = compensatedPos;
        windowTargetPos = compensatedPos;
        savedNormalSize = clamped;
        savedNormalPos = compensatedPos;
    }

    private static Vector2 SnapPos(Vector2 p) => new Vector2(Mathf.Round(p.x), Mathf.Round(p.y));

    private static Vector2 SnapEvenSize(Vector2 s) => new Vector2(Mathf.Round(s.x * 0.5f) * 2f, Mathf.Round(s.y * 0.5f) * 2f);

    private static Vector2 ClampWindowSize(Vector2 size)
    {
        return new Vector2(
            Mathf.Clamp(size.x, MinWindowSize.x, MaxWindowSize.x),
            Mathf.Clamp(size.y, MinWindowSize.y, MaxWindowSize.y));
    }

    private Vector2 ClampWindowPosition(Vector2 pos, Vector2 winSize)
    {
        RectTransform parentRect = windowRect != null ? windowRect.parent as RectTransform : null;
        float canvasW = parentRect != null && parentRect.rect.width > 100f ? parentRect.rect.width : 1920f;
        float canvasH = parentRect != null && parentRect.rect.height > 100f ? parentRect.rect.height : 1080f;

        float maxX = Mathf.Max(60f, (canvasW - winSize.x) * 0.5f + 160f);
        float maxY = Mathf.Max(30f, (canvasH - winSize.y) * 0.5f);
        float minY = -Mathf.Max(60f, (canvasH - winSize.y) * 0.5f + 140f);

        return new Vector2(
            Mathf.Clamp(pos.x, -maxX, maxX),
            Mathf.Clamp(pos.y, minY, maxY));
    }

    private void RefreshMaximizeIcon()
    {
        if (maximizeIconImage == null) return;
        Sprite sp = isMaximized ? restoreSprite : maximizeSprite;
        if (sp != null) maximizeIconImage.sprite = sp;
    }

    #endregion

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

        if (windowRect != null)
        {
            Vector2 targetSize = isMaximized ? MaximizedWindowSize : ClampWindowSize(savedNormalSize);
            windowRect.sizeDelta = targetSize;
            windowTargetPos = isMaximized ? Vector2.zero : ClampWindowPosition(savedNormalPos, targetSize);
            windowRect.localScale = new Vector3(0.94f, 0.94f, 1f);
            windowRect.anchoredPosition = windowTargetPos + new Vector2(0f, -16f);
        }

        RefreshMaximizeIcon();
        if (backdropCanvasGroup != null) backdropCanvasGroup.alpha = 0f;
        if (windowCanvasGroup != null) windowCanvasGroup.alpha = 0f;

        BeginPageLoading(firstVisit ? 0.42f : 0.18f);
    }

    /// <summary>供编辑器预览截图使用：直接跳过淡入与加载动画展示完整态</summary>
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
            windowRect.sizeDelta = DefaultWindowSize;
            windowRect.localScale = Vector3.one;
            windowRect.anchoredPosition = Vector2.zero;
            windowTargetPos = Vector2.zero;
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
        currentTheme = ExternalLinkRegistry.ResolveTheme(entry);

        if (platformBadgeBg == null && platformBadgeText != null && platformBadgeText.transform.parent != null)
            platformBadgeBg = platformBadgeText.transform.parent.GetComponent<Image>();
        if (topProgressBarImage == null && topProgressBarFill != null)
            topProgressBarImage = topProgressBarFill.GetComponent<Image>();
        if (cachedAuthorAvatarRoot == null && authorAvatarImage != null)
            cachedAuthorAvatarRoot = authorAvatarImage.gameObject;
        if (cachedAuthorRow == null && authorNameText != null && authorNameText.transform.parent != null)
            cachedAuthorRow = authorNameText.transform.parent.parent;

        string plat = string.IsNullOrEmpty(entry.platformName) ? currentTheme.DefaultBadgeLabel : entry.platformName;
        string badgeLabel = !string.IsNullOrWhiteSpace(entry.categoryLabel)
            ? entry.categoryLabel
            : (currentTheme.Category == ExternalLinkCategory.Social ? plat : currentTheme.DefaultBadgeLabel);

        if (tabTitleText != null)
        {
            tabTitleText.font = uiFont;
            if (currentTheme.Category == ExternalLinkCategory.Social && !string.IsNullOrEmpty(entry.authorName))
                tabTitleText.text = $"{plat} · {entry.authorName}的动态";
            else
                tabTitleText.text = $"{plat} · {currentTheme.TabSuffix}";
        }

        if (platformBadgeBg != null)
            platformBadgeBg.color = currentTheme.BadgeBg;

        if (platformBadgeText != null)
        {
            platformBadgeText.font = uiFont;
            platformBadgeText.color = currentTheme.BadgeFg;
            platformBadgeText.text = badgeLabel;
        }

        if (topProgressBarImage != null)
            topProgressBarImage.color = currentTheme.AccentColor;

        if (urlText != null)
        {
            urlText.font = uiFont;
            urlText.text = string.IsNullOrEmpty(entry.urlDisplay) ? "https://moment.link/post" : entry.urlDisplay;
        }

        // 新闻/论坛/专栏/公告将大标题置顶在署名行之上；社媒动态保持头像署名在标题之上
        if (cachedAuthorRow != null && postTitleText != null &&
            cachedAuthorRow.parent == postTitleText.transform.parent)
        {
            if (currentTheme.HeadlineFirst)
            {
                postTitleText.transform.SetSiblingIndex(0);
                cachedAuthorRow.SetSiblingIndex(1);
            }
            else
            {
                cachedAuthorRow.SetSiblingIndex(0);
                postTitleText.transform.SetSiblingIndex(1);
            }
        }

        if (cachedAuthorAvatarRoot != null)
            cachedAuthorAvatarRoot.SetActive(!currentTheme.HideAuthorAvatar);

        if (!currentTheme.HideAuthorAvatar && authorAvatarImage != null)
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
            string authorLabel = string.IsNullOrEmpty(entry.authorName) ? plat : entry.authorName;
            authorNameText.text = $"{authorLabel}{handlePart}";
        }

        if (authorMetaText != null)
        {
            authorMetaText.font = uiFont;
            string rawMeta = string.IsNullOrEmpty(entry.publishTime) ? "刚刚 · 公开可见" : entry.publishTime;
            authorMetaText.text = GameClockService.FormatDynamicTimeExpression(rawMeta);
        }

        if (postTitleText != null)
        {
            bool hasTitle = !string.IsNullOrWhiteSpace(entry.postTitle);
            postTitleText.gameObject.SetActive(hasTitle);
            if (hasTitle)
            {
                postTitleText.font = uiFont;
                postTitleText.fontSize = currentTheme.TitleFontSize;
                postTitleText.lineSpacing = 1.28f;
                postTitleText.text = entry.postTitle;
            }
        }

        if (postBodyText != null)
        {
            postBodyText.font = narrativeFont;
            postBodyText.fontSize = 20;
            postBodyText.lineSpacing = 1.46f;
            string rawBody = !string.IsNullOrWhiteSpace(entry.subtitle)
                ? $"【导语】{entry.subtitle.Trim()}\n\n{entry.postBody ?? string.Empty}"
                : (entry.postBody ?? string.Empty);

            if (postBodyClueHighlighter == null)
                postBodyClueHighlighter = postBodyText.GetComponent<InlineClueTextHighlighter>()
                    ?? postBodyText.gameObject.AddComponent<InlineClueTextHighlighter>();

            string sourceLabel = string.IsNullOrWhiteSpace(entry.authorName)
                ? plat
                : $"{entry.authorName} · {plat}";
            postBodyClueHighlighter.Bind(rawBody, sourceLabel, entry.id, HandleInlineClueClicked, HandleInlineClueHovered);
        }

        if (tagsText != null)
        {
            bool hasTags = entry.tags != null && entry.tags.Length > 0;
            tagsText.gameObject.SetActive(hasTags);
            if (hasTags)
            {
                tagsText.font = uiFont;
                tagsText.fontSize = 15;
                tagsText.color = currentTheme.AccentColor;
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

        hoverClueStatusHint = null;
        RefreshInteractionButtons();
        RefreshPageCluesChip();
        RebuildComments(entry, uiFont, narrativeFont);

        if (statusBarRightText != null)
        {
            statusBarRightText.font = uiFont;
            statusBarRightText.text = "拖标题栏移动 · 拖右下角缩放 · Esc 关闭";
        }

        Canvas.ForceUpdateCanvases();
        if (scrollRect != null)
            scrollRect.verticalNormalizedPosition = 1f;
    }

    private void RefreshInteractionButtons()
    {
        if (currentEntry == null) return;
        Font uiFont = UIFontHelper.ResolveDefaultFont();

        // 1. Like button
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
            string verb = isLiked ? currentTheme.LikedLabel : currentTheme.LikeLabel;
            likeCountText.text = likes > 0 ? $"{verb} {likes}" : verb;
            likeCountText.color = isLiked ? LikeActiveFg : ActionIdleFg;
        }

        // 2. Dislike button (hidden on official Notice; mutually exclusive with Like)
        bool showDislike = currentTheme.Category != ExternalLinkCategory.Notice;
        if (dislikeButton != null)
            dislikeButton.gameObject.SetActive(showDislike);

        if (showDislike)
        {
            bool isDisliked = dislikedIds.Contains(currentEntry.id);
            int dislikes = currentEntry.dislikeCount + (isDisliked ? 1 : 0);

            if (dislikeButtonBg != null) dislikeButtonBg.color = isDisliked ? DislikeActiveBg : ActionIdleBg;
            if (dislikeIconImage != null)
            {
                Sprite sp = isDisliked && thumbDownFilledSprite != null ? thumbDownFilledSprite : thumbDownOutlineSprite;
                if (sp != null) dislikeIconImage.sprite = sp;
                dislikeIconImage.color = isDisliked ? DislikeActiveFg : ActionIdleFg;
            }
            if (dislikeCountText != null)
            {
                dislikeCountText.font = uiFont;
                string label = isDisliked ? "已踩" : "踩";
                dislikeCountText.text = dislikes > 0 ? $"{label} {dislikes}" : label;
                dislikeCountText.color = isDisliked ? DislikeActiveFg : ActionIdleFg;
            }
        }

        // 3. Comment count button
        int comments = currentEntry.commentCount > 0
            ? currentEntry.commentCount
            : (currentEntry.comments != null ? currentEntry.comments.Length : 0);
        if (commentButton != null)
            commentButton.gameObject.SetActive(comments > 0 || currentTheme.Category != ExternalLinkCategory.Notice);
        if (commentCountText != null)
        {
            commentCountText.font = uiFont;
            commentCountText.text = $"{currentTheme.CommentLabel} {comments}";
            commentCountText.color = ActionIdleFg;
        }

        // 4. Bookmark button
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
            bookmarkLabelText.text = isBookmarked ? currentTheme.BookmarkedLabel : currentTheme.BookmarkLabel;
            bookmarkLabelText.color = isBookmarked ? BookmarkActiveFg : ActionIdleFg;
        }

        // 5. Share button
        if (shareLabelText != null)
        {
            shareLabelText.font = uiFont;
            shareLabelText.text = currentEntry.repostCount > 0
                ? $"{currentTheme.ShareLabel} {currentEntry.repostCount}"
                : currentTheme.ShareLabel;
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
            dislikedIds.Remove(currentEntry.id); // 与点踩互斥
            nowLiked = true;
        }
        likePopElapsed = 0f;
        RefreshInteractionButtons();
        if (nowLiked) ShowToast(currentTheme.LikeToast);
    }

    private void HandleDislikeClicked()
    {
        if (currentEntry == null || isLoadingPage) return;
        bool nowDisliked;
        if (dislikedIds.Contains(currentEntry.id))
        {
            dislikedIds.Remove(currentEntry.id);
            nowDisliked = false;
        }
        else
        {
            dislikedIds.Add(currentEntry.id);
            likedIds.Remove(currentEntry.id); // 与点赞互斥
            nowDisliked = true;
        }
        dislikePopElapsed = 0f;
        RefreshInteractionButtons();
        ShowToast(nowDisliked ? "已标记不赞同（不会同步至公开平台）" : "已取消点踩");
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
        if (!loading && !string.IsNullOrEmpty(hoverClueStatusHint))
        {
            statusBarLeftText.text = hoverClueStatusHint;
            return;
        }
        string host = ExtractHost(currentEntry != null ? currentEntry.urlDisplay : null);
        statusBarLeftText.text = loading
            ? $"正在建立安全连接 · {host}…"
            : $"已通过安全连接加载 · {host}";
    }

    private void EnsurePageCluesChip()
    {
        if (pageCluesButton != null || shareButton == null || shareButton.transform.parent == null) return;

        Transform actionBar = shareButton.transform.parent;
        GameObject chipGo = new GameObject("Btn_PageClues", typeof(RectTransform));
        chipGo.transform.SetParent(actionBar, false);
        RectTransform chipRt = chipGo.GetComponent<RectTransform>();
        chipRt.sizeDelta = new Vector2(150f, 32f);

        pageCluesBg = chipGo.AddComponent<Image>();
        Image shareBg = shareButton.GetComponent<Image>();
        if (shareBg != null && shareBg.sprite != null)
        {
            pageCluesBg.sprite = shareBg.sprite;
            pageCluesBg.type = shareBg.type;
        }
        pageCluesBg.color = new Color(0.996f, 0.953f, 0.780f, 1f);

        pageCluesButton = chipGo.AddComponent<Button>();
        pageCluesButton.targetGraphic = pageCluesBg;
        DisableNav(pageCluesButton);
        ColorBlock cb = pageCluesButton.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(0.96f, 0.94f, 0.90f, 1f);
        cb.pressedColor = new Color(0.90f, 0.87f, 0.80f, 1f);
        cb.selectedColor = Color.white;
        cb.fadeDuration = 0.08f;
        pageCluesButton.colors = cb;
        pageCluesButton.onClick.AddListener(HandlePageCluesChipClicked);

        HorizontalLayoutGroup hlg = chipGo.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(14, 14, 0, 0);
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        ContentSizeFitter csf = chipGo.AddComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        csf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

        LayoutElement le = chipGo.AddComponent<LayoutElement>();
        le.minHeight = 32f;
        le.preferredHeight = 32f;

        GameObject lblGo = new GameObject("Label", typeof(RectTransform));
        lblGo.transform.SetParent(chipGo.transform, false);
        pageCluesLabel = lblGo.AddComponent<Text>();
        pageCluesLabel.font = UIFontHelper.ResolveDefaultFont();
        pageCluesLabel.fontSize = 13;
        pageCluesLabel.alignment = TextAnchor.MiddleCenter;
        pageCluesLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
        pageCluesLabel.raycastTarget = false;

        chipGo.SetActive(false);
    }

    private void RefreshPageCluesChip()
    {
        EnsurePageCluesChip();
        if (pageCluesButton == null || currentEntry == null) return;

        ContextClueManager.CountCollectedInLink(currentEntry, out int collected, out int total);
        bool show = total > 0;
        pageCluesButton.gameObject.SetActive(show);
        if (!show) return;

        bool allDone = collected >= total;
        if (pageCluesBg != null)
        {
            pageCluesBg.color = allDone
                ? new Color(0.863f, 0.988f, 0.906f, 1f)
                : new Color(0.996f, 0.953f, 0.780f, 1f);
        }
        if (pageCluesLabel != null)
        {
            pageCluesLabel.font = UIFontHelper.ResolveDefaultFont();
            pageCluesLabel.color = allDone
                ? new Color(0.016f, 0.471f, 0.341f, 1f)
                : new Color(0.706f, 0.325f, 0.035f, 1f);
            pageCluesLabel.text = allDone
                ? $"✓ 本页上下文 {collected}/{total}"
                : $"✦ 本页可提取上下文 {collected}/{total}";
        }
    }

    private void HandlePageCluesChipClicked()
    {
        if (currentEntry == null || isLoadingPage) return;
        ContextClueManager.CountCollectedInLink(currentEntry, out int collected, out int total);
        if (collected == 0 && total > 0)
        {
            ShowToast("点击正文或评论中的琥珀色高亮词句即可提取上下文");
            return;
        }
        GameEventBus.Publish(new ContextClueDrawerRequestedEvent());
    }

    private void HandleClueCollectedEvent(ContextClueCollectedEvent evt)
    {
        if (currentEntry != null && popupRoot != null && popupRoot.activeSelf)
            RefreshPageCluesChip();
    }

    private void HandleInlineClueHovered(ContextClueEntry entry, bool alreadyCollected)
    {
        if (entry == null)
        {
            hoverClueStatusHint = null;
        }
        else if (entry.HasInterpretations)
        {
            if (alreadyCollected)
            {
                ClueInterpretationEntry active = ContextClueManager.GetSelectedInterpretation(entry);
                string badge = active != null && !string.IsNullOrWhiteSpace(active.ruleBadgeName) ? active.ruleBadgeName : active?.DisplayStanceName;
                hoverClueStatusHint = $"✓ 已按「{badge}」视角收录「{entry.DisplayTitle}」· 点击可重新选择语义解读立场";
            }
            else
            {
                hoverClueStatusHint = $"✦ 点击选择多义解读视角：「{entry.DisplayTitle}」（共 {entry.interpretations.Length} 种立场 · 可随时在上下文库切换）";
            }
        }
        else if (alreadyCollected)
        {
            hoverClueStatusHint = $"✓ 已提取上下文「{entry.DisplayTitle}」· 点击打开上下文挂载面板";
        }
        else
        {
            string costDesc = entry.contextTurnCost > 0 ? $"挂载消耗 -{entry.contextTurnCost} 轮" : "不占用轮数";
            hoverClueStatusHint = $"✦ 点击提取上下文：「{entry.DisplayTitle}」（{costDesc} · {entry.FormatEffectSummary()}）";
        }
        UpdateStatusBar(isLoadingPage);
    }

    private void HandleInlineClueClicked(ContextClueEntry entry, bool isNew)
    {
        if (entry == null) return;
        RefreshPageCluesChip();
        if (isNew)
        {
            string costDesc = entry.contextTurnCost > 0 ? $"挂载消耗 -{entry.contextTurnCost} 轮" : "无轮数消耗";
            ShowToast($"✦ 已提取上下文「{entry.DisplayTitle}」· {costDesc}（可在顶栏「上下文」挂载）");
        }
        else
        {
            GameEventBus.Publish(new ContextClueDrawerRequestedEvent(entry.id));
        }
    }

    private static string ExtractHost(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "moment.link";
        string s = url.Replace("https://", "").Replace("http://", "");
        int slash = s.IndexOf('/');
        return slash > 0 ? s.Substring(0, slash) : s;
    }

    private void RefreshDynamicTimes()
    {
        if (currentEntry == null || popupRoot == null || !popupRoot.activeSelf) return;
        if (authorMetaText != null)
        {
            string rawMeta = string.IsNullOrEmpty(currentEntry.publishTime) ? "刚刚 · 公开可见" : currentEntry.publishTime;
            authorMetaText.text = GameClockService.FormatDynamicTimeExpression(rawMeta);
        }
        for (int i = 0; i < dynamicCommentTimeLabels.Count; i++)
        {
            var item = dynamicCommentTimeLabels[i];
            if (item.label != null)
                item.label.text = GameClockService.FormatDynamicTimeExpression(item.rawTemplate);
        }
    }

    #region 现实社媒 / 论坛级评论区（彩色首字头像 + 身份标 + 单条评论赞/踩/回复）

    private void RebuildComments(ExternalLinkEntry entry, Font uiFont, Font narrativeFont)
    {
        for (int i = 0; i < spawnedComments.Count; i++)
        {
            if (spawnedComments[i] != null)
                Destroy(spawnedComments[i]);
        }
        spawnedComments.Clear();
        dynamicCommentTimeLabels.Clear();

        ExternalLinkComment[] comments = entry != null ? entry.comments : null;
        bool hasComments = comments != null && comments.Length > 0 && commentsContentRoot != null;
        if (commentsHeaderRoot != null)
            commentsHeaderRoot.SetActive(hasComments);
        if (commentsHeaderText != null && hasComments)
        {
            commentsHeaderText.font = uiFont;
            commentsHeaderText.fontSize = 17;
            string prefix = string.IsNullOrEmpty(currentTheme.CommentsHeaderPrefix) ? "全部评论" : currentTheme.CommentsHeaderPrefix;
            commentsHeaderText.text = $"{prefix}（{comments.Length}）";
        }

        if (!hasComments) return;

        Sprite circleSp = GetOrCreateCircleSprite();
        bool isForum = currentTheme.Category == ExternalLinkCategory.Forum;

        for (int i = 0; i < comments.Length; i++)
        {
            ExternalLinkComment c = comments[i];
            if (c == null) continue;

            string commentKey = $"{entry.id}::c{i}";
            string rawAuthor = string.IsNullOrWhiteSpace(c.authorName) ? "匿名网友" : c.authorName.Trim();
            bool isAuthorBadge = c.isAuthor
                || rawAuthor.Contains("作者")
                || rawAuthor.Contains("楼主")
                || (!string.IsNullOrWhiteSpace(entry.authorName) && rawAuthor == entry.authorName.Trim());
            string displayAuthor = CleanAuthorDisplayName(rawAuthor, isAuthorBadge);
            int baseLikes = c.likeCount > 0 ? c.likeCount : ComputeDefaultCommentLikes(commentKey, c.content);

            // 评论外卡：水平两栏（左：40px 网友趣味/彩色圆形头像，右：昵称/正文/互动条）
            GameObject card = new GameObject($"Comment_{i}", typeof(RectTransform));
            card.transform.SetParent(commentsContentRoot, false);
            Image cardBg = card.AddComponent<Image>();
            cardBg.color = CommentBgColor;
            cardBg.raycastTarget = false;

            HorizontalLayoutGroup cardHlg = card.AddComponent<HorizontalLayoutGroup>();
            cardHlg.padding = new RectOffset(18, 18, 15, 14);
            cardHlg.spacing = 14f;
            cardHlg.childAlignment = TextAnchor.UpperLeft;
            cardHlg.childControlWidth = true;
            cardHlg.childControlHeight = true;
            cardHlg.childForceExpandWidth = false;
            cardHlg.childForceExpandHeight = false;

            // 左列：趣味/彩蛋网友头像（或莫兰迪首字圆形头像）
            GameObject avGo = new GameObject("Avatar", typeof(RectTransform));
            avGo.transform.SetParent(card.transform, false);
            LayoutElement avLe = avGo.AddComponent<LayoutElement>();
            avLe.preferredWidth = 40f;
            avLe.preferredHeight = 40f;
            avLe.minWidth = 40f;
            avLe.minHeight = 40f;
            avLe.flexibleWidth = 0f;
            avLe.flexibleHeight = 0f;

            Image avImg = avGo.AddComponent<Image>();
            avImg.raycastTarget = false;
            avImg.preserveAspect = true;

            Sprite cuteAvatar = ResolveCommentAvatar(c, displayAuthor, commentKey);
            if (cuteAvatar != null)
            {
                avImg.sprite = cuteAvatar;
                avImg.color = Color.white;
            }
            else
            {
                avImg.sprite = circleSp;
                avImg.color = isAuthorBadge ? currentTheme.AccentColor : PickAvatarColor(displayAuthor);

                Text avInitial = CreateCommentText("Initial", avGo.transform, uiFont, 16, FontStyle.Normal, Color.white, ExtractAvatarInitial(displayAuthor));
                avInitial.alignment = TextAnchor.MiddleCenter;
                avInitial.horizontalOverflow = HorizontalWrapMode.Overflow;
                RectTransform avTxtRt = avInitial.rectTransform;
                avTxtRt.anchorMin = Vector2.zero;
                avTxtRt.anchorMax = Vector2.one;
                avTxtRt.offsetMin = Vector2.zero;
                avTxtRt.offsetMax = Vector2.zero;
            }

            // 右列：垂直排版（顶行署名 + 正文 + 底部互动栏）
            GameObject rightCol = new GameObject("RightCol", typeof(RectTransform));
            rightCol.transform.SetParent(card.transform, false);
            LayoutElement rightLe = rightCol.AddComponent<LayoutElement>();
            rightLe.flexibleWidth = 1f;

            VerticalLayoutGroup rightVlg = rightCol.AddComponent<VerticalLayoutGroup>();
            rightVlg.spacing = 7f;
            rightVlg.childControlWidth = true;
            rightVlg.childControlHeight = true;
            rightVlg.childForceExpandWidth = true;
            rightVlg.childForceExpandHeight = false;

            // 1. 顶行：昵称 + 清晰的横向作者/楼主胶囊徽章 + 时间 + (论坛楼层号)
            GameObject hdr = new GameObject("Header", typeof(RectTransform));
            hdr.transform.SetParent(rightCol.transform, false);
            HorizontalLayoutGroup hlg = hdr.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 9f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            Text authorTxt = CreateCommentText("Author", hdr.transform, uiFont, 15, FontStyle.Normal, CommentAuthorColor, displayAuthor);
            authorTxt.horizontalOverflow = HorizontalWrapMode.Overflow;

            if (isAuthorBadge)
            {
                GameObject badgeGo = new GameObject("AuthorBadge", typeof(RectTransform));
                badgeGo.transform.SetParent(hdr.transform, false);
                Image badgeImg = badgeGo.AddComponent<Image>();
                badgeImg.color = currentTheme.BadgeBg;
                badgeImg.raycastTarget = false;

                HorizontalLayoutGroup bh = badgeGo.AddComponent<HorizontalLayoutGroup>();
                bh.padding = new RectOffset(8, 8, 2, 2);
                bh.childAlignment = TextAnchor.MiddleCenter;
                bh.childControlWidth = true;
                bh.childControlHeight = true;
                bh.childForceExpandWidth = false;
                bh.childForceExpandHeight = false;

                Text badgeTxt = CreateCommentText("BadgeLabel", badgeGo.transform, uiFont, 11, FontStyle.Normal, currentTheme.BadgeFg, isForum ? "楼主" : "作者");
                badgeTxt.alignment = TextAnchor.MiddleCenter;
                badgeTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
                LayoutElement badgeLe = badgeGo.AddComponent<LayoutElement>();
                badgeLe.minHeight = 20f;
                badgeLe.preferredHeight = 20f;
                badgeLe.minWidth = 38f;
            }

            string rawCommentTime = c.timeText ?? string.Empty;
            Text timeTxt = CreateCommentText("Time", hdr.transform, uiFont, 13, FontStyle.Normal, CommentTimeColor, GameClockService.FormatDynamicTimeExpression(rawCommentTime));
            timeTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            dynamicCommentTimeLabels.Add((timeTxt, rawCommentTime));

            if (isForum)
            {
                GameObject spacer = new GameObject("Spacer", typeof(RectTransform));
                spacer.transform.SetParent(hdr.transform, false);
                spacer.AddComponent<LayoutElement>().flexibleWidth = 1f;
                Text floorTxt = CreateCommentText("Floor", hdr.transform, uiFont, 12, FontStyle.Normal, CommentTimeColor, $"#{i + 1}");
                floorTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            }

            // 2. 评论正文（思源宋体 17px，清晰易读；支持 [[clue:id|高亮文案]] 点击提取）
            Text body = CreateCommentText("Body", rightCol.transform, narrativeFont, 17, FontStyle.Normal, CommentBodyColor, c.content);
            body.lineSpacing = 1.38f;
            if (ContextClueRegistry.ContainsClueMarkup(c.content))
            {
                InlineClueTextHighlighter cHl = body.gameObject.AddComponent<InlineClueTextHighlighter>();
                string commentSrc = $"{displayAuthor} · 评论区";
                cHl.Bind(c.content, commentSrc, entry.id, HandleInlineClueClicked, HandleInlineClueHovered);
            }

            // 3. 评论底部互动栏（👍 赞 N · 👎 踩 · 回复）
            GameObject actionsRow = new GameObject("CommentActions", typeof(RectTransform));
            actionsRow.transform.SetParent(rightCol.transform, false);
            HorizontalLayoutGroup actHlg = actionsRow.AddComponent<HorizontalLayoutGroup>();
            actHlg.padding = new RectOffset(0, 0, 3, 0);
            actHlg.spacing = 14f;
            actHlg.childAlignment = TextAnchor.MiddleLeft;
            actHlg.childControlWidth = true;
            actHlg.childControlHeight = true;
            actHlg.childForceExpandWidth = false;
            actHlg.childForceExpandHeight = false;

            // 3a. 单条评论点赞按钮
            CreateCommentMiniAction(
                actionsRow.transform,
                "Btn_CommentLike",
                uiFont,
                thumbUpOutlineSprite,
                out Button cLikeBtn,
                out Image cLikeIcon,
                out Text cLikeText);

            // 3b. 单条评论点踩按钮
            CreateCommentMiniAction(
                actionsRow.transform,
                "Btn_CommentDislike",
                uiFont,
                thumbDownOutlineSprite,
                out Button cDislikeBtn,
                out Image cDislikeIcon,
                out Text cDislikeText);

            // 3c. 单条评论回复按钮
            CreateCommentMiniAction(
                actionsRow.transform,
                "Btn_CommentReply",
                uiFont,
                null,
                out Button cReplyBtn,
                out _,
                out Text cReplyText);
            cReplyText.text = "回复";
            cReplyText.color = CommentTimeColor;

            System.Action refreshCommentRow = () =>
            {
                bool liked = likedCommentKeys.Contains(commentKey);
                bool disliked = dislikedCommentKeys.Contains(commentKey);
                int count = baseLikes + (liked ? 1 : 0);

                if (cLikeIcon != null)
                {
                    Sprite sp = liked && thumbUpFilledSprite != null ? thumbUpFilledSprite : thumbUpOutlineSprite;
                    if (sp != null) cLikeIcon.sprite = sp;
                    cLikeIcon.color = liked ? CommentLikeActiveFg : CommentTimeColor;
                }
                cLikeText.text = count > 0 ? $"赞 {count}" : "赞";
                cLikeText.color = liked ? CommentLikeActiveFg : CommentTimeColor;

                if (cDislikeIcon != null)
                {
                    Sprite sp = disliked && thumbDownFilledSprite != null ? thumbDownFilledSprite : thumbDownOutlineSprite;
                    if (sp != null) cDislikeIcon.sprite = sp;
                    cDislikeIcon.color = disliked ? DislikeActiveFg : CommentTimeColor;
                }
                cDislikeText.text = disliked ? "已踩" : "踩";
                cDislikeText.color = disliked ? DislikeActiveFg : CommentTimeColor;
            };

            refreshCommentRow();

            cLikeBtn.onClick.AddListener(() =>
            {
                if (likedCommentKeys.Contains(commentKey))
                    likedCommentKeys.Remove(commentKey);
                else
                {
                    likedCommentKeys.Add(commentKey);
                    dislikedCommentKeys.Remove(commentKey);
                }
                refreshCommentRow();
            });

            cDislikeBtn.onClick.AddListener(() =>
            {
                if (dislikedCommentKeys.Contains(commentKey))
                    dislikedCommentKeys.Remove(commentKey);
                else
                {
                    dislikedCommentKeys.Add(commentKey);
                    likedCommentKeys.Remove(commentKey);
                }
                refreshCommentRow();
            });

            cReplyBtn.onClick.AddListener(() =>
            {
                ShowToast("当前终端仅限只读浏览，暂不支持发表评论回复");
            });

            spawnedComments.Add(card);
        }
    }

    private static void CreateCommentMiniAction(
        Transform parent,
        string name,
        Font uiFont,
        Sprite iconSprite,
        out Button button,
        out Image iconImage,
        out Text labelText)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Image hitBg = go.AddComponent<Image>();
        // ColorTint 会乘以 targetGraphic.color，底图必须为纯白，透明态交给 normalColor 控制！
        hitBg.color = Color.white;

        button = go.AddComponent<Button>();
        button.targetGraphic = hitBg;
        DisableNav(button);
        ColorBlock cb = button.colors;
        cb.normalColor = new Color(1f, 1f, 1f, 0f);
        cb.highlightedColor = new Color(0.859f, 0.898f, 0.957f, 0.90f);
        cb.pressedColor = new Color(0.769f, 0.824f, 0.914f, 1f);
        cb.selectedColor = cb.normalColor;
        cb.fadeDuration = 0.08f;
        button.colors = cb;

        HorizontalLayoutGroup hlg = go.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(6, 7, 3, 3);
        hlg.spacing = 5f;
        hlg.childAlignment = TextAnchor.MiddleLeft;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        iconImage = null;
        if (iconSprite != null)
        {
            GameObject icGo = new GameObject("Icon", typeof(RectTransform));
            icGo.transform.SetParent(go.transform, false);
            LayoutElement icLe = icGo.AddComponent<LayoutElement>();
            icLe.preferredWidth = 14f;
            icLe.preferredHeight = 14f;
            icLe.minWidth = 14f;
            icLe.minHeight = 14f;
            iconImage = icGo.AddComponent<Image>();
            iconImage.sprite = iconSprite;
            iconImage.preserveAspect = true;
            iconImage.raycastTarget = false;
        }

        labelText = CreateCommentText("Label", go.transform, uiFont, 13, FontStyle.Normal, CommentTimeColor, string.Empty);
    }

    private static Sprite GetOrCreateCircleSprite()
    {
        if (cachedCircleSprite != null) return cachedCircleSprite;
        const int sz = 64;
        Texture2D tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        float center = (sz - 1) * 0.5f;
        float radius = sz * 0.5f - 1f;
        Color[] pixels = new Color[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            for (int x = 0; x < sz; x++)
            {
                float dist = Mathf.Sqrt((x - center) * (x - center) + (y - center) * (y - center));
                float alpha = Mathf.Clamp01(radius - dist + 0.5f);
                pixels[y * sz + x] = new Color(1f, 1f, 1f, alpha);
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();
        cachedCircleSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
        return cachedCircleSprite;
    }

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
        int bucket = Mathf.Abs(hash) % 10;
        if (bucket < 6 && NetizenAvatarPool.Length > 0)
        {
            int idx = Mathf.Abs(hash / 10) % NetizenAvatarPool.Length;
            return Resources.Load<Sprite>(NetizenAvatarPool[idx]);
        }
        return null;
    }

    private static Color PickAvatarColor(string name)
    {
        int hash = 0;
        for (int i = 0; i < name.Length; i++) hash = hash * 31 + name[i];
        int idx = Mathf.Abs(hash) % AvatarPalette.Length;
        return AvatarPalette[idx];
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
        return 3 + (Mathf.Abs(hash) % 24);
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

    #endregion
}
