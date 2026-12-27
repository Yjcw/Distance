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

    private UIPool<ExternalCommentView> comments;
    private readonly Dictionary<string, ExternalCommentView.Vote> votes = new Dictionary<string, ExternalCommentView.Vote>();
    private readonly HashSet<string> likedIds = new HashSet<string>();
    private readonly HashSet<string> dislikedIds = new HashSet<string>();
    private readonly HashSet<string> bookmarkedIds = new HashSet<string>();
    private readonly HashSet<string> visitedIds = new HashSet<string>();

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
    private bool trackReading;
    private readonly Dictionary<RectTransform, string> trackedReplies = new Dictionary<RectTransform, string>();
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

    private static readonly Color ActionIdleBg = new Color(0.937f, 0.953f, 0.929f, 1f);
    private static readonly Color ActionIdleFg = new Color(0.365f, 0.443f, 0.400f, 1f);
    private static readonly Color LikeActiveBg = new Color(0.965f, 0.902f, 0.850f, 1f);
    private static readonly Color LikeActiveFg = new Color(0.620f, 0.325f, 0.220f, 1f);
    private static readonly Color DislikeActiveBg = new Color(0.890f, 0.929f, 0.890f, 1f);
    private static readonly Color DislikeActiveFg = new Color(0.235f, 0.365f, 0.300f, 1f);
    private static readonly Color BookmarkActiveBg = new Color(0.965f, 0.929f, 0.820f, 1f);
    private static readonly Color BookmarkActiveFg = new Color(0.565f, 0.384f, 0.165f, 1f);

    public bool IsVisible => popupRoot != null && popupRoot.activeSelf && !isClosingAnim;

    private void InitializeBrowser()
    {
        if (windowRect == null) return;
        // 旧场景中右下角的脚本引用可能失效。仅使用原有热区，不新建遮挡层。
        Transform grip = windowRect.Find("ResizeHandle");
        if (grip && !resizeCornerHandle)
        {
            resizeCornerHandle = grip.GetComponent<PopupResizeCornerHandle>();
            if (!resizeCornerHandle) resizeCornerHandle = grip.gameObject.AddComponent<PopupResizeCornerHandle>();
        }
        Color paper = new Color32(255, 254, 249, 255);
        Color ink = new Color32(39, 57, 50, 255);
        Color muted = new Color32(85, 106, 95, 255);
        if (backdropButton && backdropButton.image) backdropButton.image.color = new Color32(28, 43, 38, 102);
        // 只处理固定装饰，页面绑定时保留各平台独立强调色。
        foreach (var img in windowRect.GetComponentsInChildren<Image>(true))
        {
            switch (img.name)
            {
                case "WindowCard": case "ActiveTab": case "PostScrollView": case "LoadingOverlay":
                    img.color = paper; break;
                case "WindowTabBar": img.color = new Color32(229, 235, 225, 255); break;
                case "BrowserNavBar": case "StickyActionFooter": img.color = new Color32(248, 249, 243, 255); break;
                case "StatusBar": case "AddressBar": img.color = new Color32(235, 240, 231, 255); break;
                case "TopDivider": case "NavDivider": case "DividerBottom":
                    img.color = new Color32(211, 220, 208, 255); break;
                case "Dot": case "LockIcon": case "Spinner": img.color = new Color32(73, 112, 90, 255); break;
                case "ResizeHandle": case "Icon": img.color = muted; break;
                case "ToastBanner": img.color = new Color32(51, 82, 70, 246); break;
                case "Btn_Comment": case "Btn_Share": img.color = ActionIdleBg; break;
            }
        }
        foreach (var label in new[] { tabTitleText, authorNameText, postTitleText, postBodyText, commentsHeaderText })
            if (label) label.color = ink;
        foreach (var label in new[] { authorMetaText, urlText, loadingStatusText, statusBarLeftText, statusBarRightText })
            if (label) label.color = muted;
        if (scrollRect)
        {
            scrollRect.vertical = true;
            scrollRect.horizontal = false;
            scrollRect.scrollSensitivity = Mathf.Max(48f, scrollRect.scrollSensitivity);
        }
    }

    private void Awake()
    {
        InitializeBrowser();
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
        StoryProgress.Changed += RefreshReleasedReplies;
        InitializeLinkViews();
        HideImmediate();
    }

    private void OnDestroy()
    {
        GameEventBus.Unsubscribe<ExternalLinkClickedEvent>(HandleExternalLinkClicked);
        GameEventBus.Unsubscribe<ContextClueCollectedEvent>(HandleClueCollectedEvent);
        GameClockService.ClockChanged -= RefreshDynamicTimes;
        StoryProgress.Changed -= RefreshReleasedReplies;
        comments?.Dispose();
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
                windowRect.anchoredPosition = windowTargetPos + new Vector2(0f, Mathf.Round(Mathf.Lerp(-16f, 0f, ease)));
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
                windowRect.anchoredPosition = windowTargetPos + new Vector2(0f, Mathf.Round(Mathf.Lerp(0f, -10f, t)));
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

        if (trackReading && !isLoadingPage && !isFadingOutLoading && !isClosingAnim && currentEntry != null)
        {
            StoryProgress.Mark(currentEntry.id);
            TrackVisibleReplies();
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

    // 只折叠浏览器，保留弹窗锁与阅读位置。还原时沿用当前页，无需重新绑定。
    private bool folded;
    private Vector2 expandedSize, expandedPos;
    private float readingPosition;
    private bool gripWasActive;

    private void HandleMinimizeClicked()
    {
        if (!windowRect || !dragBarHandle || isClosingAnim) return;
        if (folded) { RestorePage(); return; }
        FinishOpening();
        expandedSize = windowRect.sizeDelta;
        expandedPos = windowRect.anchoredPosition;
        readingPosition = scrollRect ? scrollRect.verticalNormalizedPosition : 1f;
        isScrollingToComments = false;
        folded = true;
        if (scrollRect) { scrollRect.StopMovement(); scrollRect.gameObject.SetActive(false); }
        if (statusBarLeftText) statusBarLeftText.transform.parent.gameObject.SetActive(false);
        if (loadingOverlayRoot) loadingOverlayRoot.SetActive(false);
        if (resizeCornerHandle)
        {
            gripWasActive = resizeCornerHandle.gameObject.activeSelf;
            resizeCornerHandle.gameObject.SetActive(false);
        }
        // 内框带 RectMask2D，裁到只露出标签行。
        windowRect.sizeDelta = new Vector2(560f, ((RectTransform)dragBarHandle.transform).rect.height + 24f);
        windowTargetPos = new Vector2(0f, -Mathf.Max(0f, ((RectTransform)windowRect.parent).rect.height * .5f - 80f));
        windowRect.anchoredPosition = windowTargetPos;
        if (maximizeIconImage && restoreSprite) maximizeIconImage.sprite = restoreSprite;
    }

    private void RestorePage()
    {
        if (!folded) return;
        folded = false;
        windowRect.sizeDelta = expandedSize;
        windowRect.anchoredPosition = windowTargetPos = expandedPos;
        if (scrollRect) scrollRect.gameObject.SetActive(true);
        if (statusBarLeftText) statusBarLeftText.transform.parent.gameObject.SetActive(true);
        if (loadingOverlayRoot) loadingOverlayRoot.SetActive(isLoadingPage || isFadingOutLoading);
        if (resizeCornerHandle) resizeCornerHandle.gameObject.SetActive(gripWasActive);
        RefreshMaximizeIcon();
        Canvas.ForceUpdateCanvases();
        if (scrollRect) scrollRect.verticalNormalizedPosition = readingPosition;
    }

    private void FinishOpening()
    {
        if (!isOpeningAnim) return;
        isOpeningAnim = false;
        windowRect.anchoredPosition = windowTargetPos;
        if (windowCanvasGroup) windowCanvasGroup.alpha = 1f;
        if (backdropCanvasGroup) backdropCanvasGroup.alpha = 1f;
    }

    private void ToggleMaximize()
    {
        if (windowRect == null || isClosingAnim) return;
        FinishOpening();
        if (folded) { RestorePage(); return; }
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
        FinishOpening();
        if (folded)
        {
            windowRect.anchoredPosition = windowTargetPos = SnapPos(ClampWindowPosition(windowTargetPos + delta, windowRect.sizeDelta));
            return;
        }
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
        FinishOpening();
        if (folded) return;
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

        float maxX = Mathf.Max(0f, (canvasW - winSize.x) * .5f);
        float maxY = Mathf.Max(0f, (canvasH - winSize.y) * .5f);
        float minY = -Mathf.Max(0f, maxY - 36f);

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
        RestorePage();
        currentEntry = entry;
        BindContent(entry);

        trackReading = true;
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
            windowRect.localScale = Vector3.one;
            windowRect.anchoredPosition = windowTargetPos + new Vector2(0f, -16f);
        }

        RefreshMaximizeIcon();
        if (backdropCanvasGroup != null) backdropCanvasGroup.alpha = 0f;
        if (windowCanvasGroup != null) windowCanvasGroup.alpha = 0f;

        BeginPageLoading(firstVisit ? 0.52f : 0.24f);
    }

    /// <summary>供编辑器预览截图使用：直接跳过淡入与加载动画展示完整态</summary>
    public void ShowInstantForPreview(ExternalLinkEntry entry, bool showLoadingState = false, bool previewLiked = false)
    {
        if (popupRoot == null || entry == null) return;
        RestorePage();
        currentEntry = entry;
        trackReading = false;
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
            loadingStatusText.text = string.IsNullOrEmpty(currentEntry?.platformName)
                ? "正在加载页面内容…" : $"正在连接{currentEntry.platformName}…";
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
        if (spinnerRect && spinnerRect.TryGetComponent<Image>(out var spinner))
            spinner.color = currentTheme.AccentColor;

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
                postTitleText.font = currentTheme.Category == ExternalLinkCategory.Social ? narrativeFont : uiFont;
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
            {
                postImage.sprite = img;
                postImage.preserveAspect = true;
                if (postBodyText && imageContainerRoot.transform.parent == postBodyText.transform.parent)
                {
                    Transform photo = imageContainerRoot.transform;
                    int body = postBodyText.transform.GetSiblingIndex();
                    bool before = currentTheme.Category == ExternalLinkCategory.Social;
                    if (before != (photo.GetSiblingIndex() < body)) photo.SetSiblingIndex(body);
                }
            }
        }

        hoverClueStatusHint = null;
        RefreshInteractionButtons();
        RefreshPageCluesChip();
        RebuildComments(entry, uiFont);

        if (statusBarRightText != null)
        {
            statusBarRightText.font = uiFont;
            statusBarRightText.text = "拖标题栏移动 · 拖右下角缩放 · Esc 关闭";
        }

        if (scrollRect != null && scrollRect.content != null)
        {
            scrollRect.StopMovement();
            scrollRect.content.anchoredPosition = Vector2.zero;
        }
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
        int totalComments = currentEntry.CountAllComments();
        int comments = currentEntry.commentCount > 0
            ? Mathf.Max(currentEntry.commentCount, totalComments)
            : totalComments;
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

    private void InitializeLinkViews()
    {
        var ui = Resources.Load<BattleUIPrefabs>("UI/BattleUIPrefabs");
        if (ui == null || ui.comment == null || ui.pageClues == null)
        {
            Debug.LogError("请检查 BattleUIPrefabs 的外链评论和线索按钮引用。", this);
            return;
        }
        if (commentsContentRoot != null)
            comments = new UIPool<ExternalCommentView>(ui.comment, commentsContentRoot,
                onCreated: row => row.Initialize(votes, thumbUpOutlineSprite, thumbUpFilledSprite, thumbDownOutlineSprite, thumbDownFilledSprite,
                    HandleInlineClueClicked, HandleInlineClueHovered, ShowReplyNotice));

        if (shareButton == null) return;
        pageCluesButton = Instantiate(ui.pageClues, shareButton.transform.parent);
        pageCluesBg = pageCluesButton.image;
        pageCluesLabel = pageCluesButton.GetComponentInChildren<Text>(true);
        pageCluesButton.onClick.AddListener(HandlePageCluesChipClicked);
        pageCluesButton.gameObject.SetActive(false);
    }

    private void ShowReplyNotice() => ShowToast("当前终端仅限只读浏览，暂不支持发表评论回复");

    private void RefreshPageCluesChip()
    {
        if (pageCluesButton == null || currentEntry == null) return;

        ContextClueManager.CountCollectedInLink(currentEntry, out int collected, out int total);
        bool show = total > 0;
        pageCluesButton.gameObject.SetActive(show);
        if (!show) return;

        bool allDone = collected >= total;
        if (pageCluesBg != null)
        {
            pageCluesBg.color = allDone
                ? new Color32(219, 235, 221, 255)
                : new Color32(246, 232, 199, 255);
        }
        if (pageCluesLabel != null)
        {
            pageCluesLabel.color = allDone
                ? new Color32(46, 94, 69, 255)
                : new Color32(121, 77, 26, 255);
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
        if (comments == null) return;
        for (int i = 0; i < comments.ActiveCount; i++)
            comments.Items[i].RefreshTime();
    }

    // 只有真正滚进视口的楼中楼才会解锁对应对白。
    private void TrackVisibleReplies()
    {
        if (scrollRect == null || trackedReplies.Count == 0) return;
        var viewport = scrollRect.viewport != null ? scrollRect.viewport : scrollRect.transform as RectTransform;
        if (viewport == null) return;
        string seen = null;
        foreach (var pair in trackedReplies)
        {
            var row = pair.Key;
            if (StoryProgress.Allows(pair.Value) || !row.gameObject.activeInHierarchy || row.rect.height < 1f) continue;
            if (!viewport.rect.Contains(viewport.InverseTransformPoint(row.TransformPoint(row.rect.center)))) continue;
            seen = pair.Value;
            break;
        }
        if (seen != null) StoryProgress.Mark(seen);
    }

    private void RefreshReleasedReplies(string key)
    {
        if (!IsVisible || currentEntry?.comments == null) return;
        foreach (var parent in currentEntry.comments)
        {
            if (parent?.replies == null || !System.Array.Exists(parent.replies, r => r?.requiresKey == key)) continue;
            RebuildComments(currentEntry, UIFontHelper.ResolveDefaultFont());
            RefreshInteractionButtons();
            RefreshPageCluesChip();
            break;
        }
    }

    private void RebuildComments(ExternalLinkEntry entry, Font uiFont)
    {
        trackedReplies.Clear();
        int used = 0;
        if (comments != null && entry.comments != null)
        {
            for (int i = 0; i < entry.comments.Length; i++)
            {
                ExternalLinkComment parent = entry.comments[i];
                if (parent == null) continue;
                comments.Acquire(used++).Bind(entry, i, currentTheme);
                if (parent.replies == null) continue;
                for (int r = 0; r < parent.replies.Length; r++)
                {
                    var reply = parent.replies[r];
                    if (reply == null || !reply.Visible) continue;
                    var row = comments.Acquire(used++);
                    row.BindReply(entry, i, r, parent, currentTheme);
                    if (!string.IsNullOrWhiteSpace(reply.readKey))
                        trackedReplies[(RectTransform)row.transform] = reply.readKey;
                }
            }
        }
        comments?.ReleaseRest(used);
        if (commentsHeaderRoot != null) commentsHeaderRoot.SetActive(used > 0);
        if (commentsHeaderText == null || used == 0) return;
        commentsHeaderText.font = uiFont;
        commentsHeaderText.fontSize = 17;
        string prefix = string.IsNullOrEmpty(currentTheme.CommentsHeaderPrefix) ? "全部评论" : currentTheme.CommentsHeaderPrefix;
        commentsHeaderText.text = $"{prefix}（{used}）";
    }
}
