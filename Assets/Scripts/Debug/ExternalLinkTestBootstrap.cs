using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 独立外链调试场景引导脚本（仅挂载于 Assets/Scenes/LinkTestScene.unity）：
/// - 自动载入全局 links.json 与 manifest.json 下所有阶段目录的 links.json；
/// - 在左侧生成「全部外链总览」及 5 大分类会话，并同时演示对方白底气泡与 Agent 浅蓝气泡下的卡片样式；
/// - 快捷键：1~9 直接打开对应序号的外链浏览器弹窗；F5 直接从磁盘热重载 links.json；Esc 关闭弹窗。
/// </summary>
public class ExternalLinkTestBootstrap : MonoBehaviour
{
    [SerializeField] private SessionController sessionController;
    [SerializeField] private SessionHUDView hudView;
    [SerializeField] private ChapterFlowController chapterFlowToDisable;

    private List<ExternalLinkEntry> loadedLinks = new List<ExternalLinkEntry>();

    [Serializable]
    private class ManifestPeekDto
    {
        public string[] stageFolders;
    }

    private void Awake()
    {
        if (sessionController == null) sessionController = FindFirstObjectByType<SessionController>();
        if (hudView == null) hudView = FindFirstObjectByType<SessionHUDView>();
        if (chapterFlowToDisable == null) chapterFlowToDisable = FindFirstObjectByType<ChapterFlowController>();

        // 禁用正式剧情导演，避免覆盖外链测试会话
        if (chapterFlowToDisable != null)
            chapterFlowToDisable.enabled = false;
    }

    private void Start()
    {
        GameClockService.SetStoryClock("21:15", "2033/05/20");
        ReloadLinksAndPopulate();
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (kb.f5Key.wasPressedThisFrame)
        {
            ReloadLinksAndPopulate();
            return;
        }

        // [ / ] 切换故事日期（-1 天 / +1 天），- / = 调整故事分钟（-30 / +30 分钟），实时验证动态相对时间
        if (kb.leftBracketKey.wasPressedThisFrame)
        {
            GameClockService.AdvanceDays(-1);
            Debug.Log($"[ExternalLinkTest] 故事时钟回退 1 天 -> {GameClockService.CurrentDateText} {GameClockService.CurrentTimeText}");
            return;
        }
        if (kb.rightBracketKey.wasPressedThisFrame)
        {
            GameClockService.AdvanceDays(1);
            Debug.Log($"[ExternalLinkTest] 故事时钟推进 1 天 -> {GameClockService.CurrentDateText} {GameClockService.CurrentTimeText}");
            return;
        }
        if (kb.minusKey.wasPressedThisFrame)
        {
            GameClockService.AdvanceMinutes(-30);
            Debug.Log($"[ExternalLinkTest] 故事时钟 -30 分钟 -> {GameClockService.CurrentDateText} {GameClockService.CurrentTimeText}");
            return;
        }
        if (kb.equalsKey.wasPressedThisFrame)
        {
            GameClockService.AdvanceMinutes(30);
            Debug.Log($"[ExternalLinkTest] 故事时钟 +30 分钟 -> {GameClockService.CurrentDateText} {GameClockService.CurrentTimeText}");
            return;
        }

        if (hudView != null && (hudView.IsExternalLinkPopupVisible || hudView.IsContextCluePopupVisible || hudView.IsInterpretationModalVisible))
            return;

        int digit = ReadPressedDigit(kb);
        if (digit >= 1 && digit <= loadedLinks.Count)
        {
            ExternalLinkEntry target = loadedLinks[digit - 1];
            if (target != null && !string.IsNullOrEmpty(target.id))
                GameEventBus.Publish(new ExternalLinkClickedEvent(target.id));
        }
    }

    [ContextMenu("调试：热重载全部外链并刷新测试会话")]
    public void ReloadLinksAndPopulate()
    {
        if (sessionController == null) return;

        ReloadRegistryFromDiskOrResources();
        loadedLinks = ExternalLinkRegistry.GetAllEntries();

        sessionController.ClearAllConversations();

        // 1. 左侧先注册 5 大分类独立会话（逆序插入顶部或正序追加，让总览置顶）
        var categories = new (ExternalLinkCategory cat, string id, string title)[]
        {
            (ExternalLinkCategory.Notice,  "debug_links_notice",  "📢 官方公告 · Notice"),
            (ExternalLinkCategory.Article, "debug_links_article", "📖 专栏长文 · Article"),
            (ExternalLinkCategory.Forum,   "debug_links_forum",   "🔥 社区热帖 · Forum"),
            (ExternalLinkCategory.News,    "debug_links_news",    "📰 新闻报道 · News"),
            (ExternalLinkCategory.Social,  "debug_links_social",  "💬 社媒动态 · Social"),
        };

        for (int i = 0; i < categories.Length; i++)
        {
            var group = categories[i];
            List<ExternalLinkEntry> items = FilterByCategory(loadedLinks, group.cat);
            CreateLinkShowcaseConversation(
                group.id,
                group.title,
                items,
                isOverview: false,
                markUnread: items.Count > 0);
        }

        // 2. 置顶总览会话：一屏纵览全部外链与 5 种主题色
        CreateLinkShowcaseConversation(
            "debug_links_all",
            $"🌐 全部外链总览（{loadedLinks.Count} 条）",
            loadedLinks,
            isOverview: true,
            markUnread: false);

        sessionController.SelectConversation("debug_links_all");
        Debug.Log($"[ExternalLinkTest] 已加载 {loadedLinks.Count} 条外链。点击任意卡片预览，按 1~9 直开弹窗，按 F5 热重载 links.json。");
    }

    private void CreateLinkShowcaseConversation(
        string convId,
        string displayTitle,
        List<ExternalLinkEntry> items,
        bool isOverview,
        bool markUnread)
    {
        string footerHint = isOverview
            ? "外链调试：点击卡片预览 · 正文/评论琥珀高亮词句可点击提取上下文 · C 打开上下文库 · 1~9 直开 · F5 热重载"
            : "外链分类调试：点击琥珀高亮词句可提取上下文 · C 打开上下文库 · [ / ] 切换故事日期 · F5 热重载";

        StageConversationEntry entry = new StageConversationEntry
        {
            conversationId = convId,
            contactName = displayTitle,
            initialMode = ConversationMode.ReadOnly,
            readOnlyHint = footerHint,
            markUnreadOnAppear = markUnread
        };

        ConversationRecord rec = sessionController.RegisterStageConversation(entry, insertAtTop: true, animatePopIn: false);
        if (rec == null) return;

        rec.AppendChat(
            ChatSenderRole.System,
            string.Empty,
            isOverview
                ? $"共加载 {items.Count} 条外链（按 1~{Mathf.Min(9, items.Count)} 直开弹窗，按 F5 热重载 links.json）"
                : $"当前分类共 {items.Count} 条外链",
            isCurrentlyOpen: true,
            updatePreview: false);

        if (items.Count == 0)
        {
            rec.AppendChat(
                ChatSenderRole.Partner,
                displayTitle,
                "当前分类下暂无配置条目，可在 Distance Studio 中新建一条后按 F5 刷新查看。",
                isCurrentlyOpen: true,
                updatePreview: true);
            return;
        }

        for (int i = 0; i < items.Count; i++)
        {
            ExternalLinkEntry lk = items[i];
            ExternalLinkTheme th = ExternalLinkRegistry.ResolveTheme(lk);
            int globalNum = loadedLinks.IndexOf(lk) + 1;
            string sender = string.IsNullOrEmpty(lk.platformName) ? th.DefaultBadgeLabel : lk.platformName;
            string caption = $"[{globalNum}] {th.PreviewTag} id = {lk.id}\n[[link:{lk.id}]]";
            rec.AppendChat(
                ChatSenderRole.Partner,
                sender,
                caption,
                isCurrentlyOpen: !markUnread,
                updatePreview: true);

            // 非总览页额外附一条我方（Agent 浅蓝气泡）样式对比
            if (!isOverview && i == 0)
            {
                rec.AppendChat(
                    ChatSenderRole.Agent,
                    "AGENT",
                    $"我方气泡卡片样式对比：\n[[link:{lk.id}]]",
                    isCurrentlyOpen: true,
                    updatePreview: false,
                    deliveryState: ChatDeliveryState.Read);
            }
        }
    }

    private static List<ExternalLinkEntry> FilterByCategory(List<ExternalLinkEntry> all, ExternalLinkCategory cat)
    {
        List<ExternalLinkEntry> res = new List<ExternalLinkEntry>();
        for (int i = 0; i < all.Count; i++)
        {
            if (ExternalLinkRegistry.ResolveCategory(all[i]) == cat)
                res.Add(all[i]);
        }
        return res;
    }

    private static void ReloadRegistryFromDiskOrResources()
    {
        ExternalLinkRegistry.Reset();
        ContextClueRegistry.Reset();

#if UNITY_EDITOR
        string gameDataRoot = Path.Combine(Application.dataPath, "Resources", "GameData");
        string globalPath = Path.Combine(gameDataRoot, "links.json");
        if (File.Exists(globalPath))
            ExternalLinkRegistry.RegisterFromJsonText(File.ReadAllText(globalPath));

        string globalCluesPath = Path.Combine(gameDataRoot, "clues.json");
        if (File.Exists(globalCluesPath))
            ContextClueRegistry.RegisterFromJsonText(File.ReadAllText(globalCluesPath));

        string manifestPath = Path.Combine(gameDataRoot, "manifest.json");
        if (File.Exists(manifestPath))
        {
            ManifestPeekDto manifest = JsonUtility.FromJson<ManifestPeekDto>(File.ReadAllText(manifestPath));
            if (manifest != null && manifest.stageFolders != null)
            {
                for (int i = 0; i < manifest.stageFolders.Length; i++)
                {
                    string folder = manifest.stageFolders[i];
                    if (string.IsNullOrWhiteSpace(folder)) continue;
                    string stageLinkPath = Path.Combine(gameDataRoot, folder, "links.json");
                    if (File.Exists(stageLinkPath))
                        ExternalLinkRegistry.RegisterFromJsonText(File.ReadAllText(stageLinkPath));
                    string stageCluePath = Path.Combine(gameDataRoot, folder, "clues.json");
                    if (File.Exists(stageCluePath))
                        ContextClueRegistry.RegisterFromJsonText(File.ReadAllText(stageCluePath));
                }
            }
        }
        if (ExternalLinkRegistry.GetAllEntries().Count > 0)
            return;
#endif

        ExternalLinkRegistry.EnsureDefaultLoaded();
        ContextClueRegistry.EnsureDefaultLoaded();
        TextAsset manifestAsset = Resources.Load<TextAsset>("GameData/manifest");
        if (manifestAsset != null)
        {
            ManifestPeekDto manifest = JsonUtility.FromJson<ManifestPeekDto>(manifestAsset.text);
            if (manifest != null && manifest.stageFolders != null)
            {
                for (int i = 0; i < manifest.stageFolders.Length; i++)
                {
                    if (!string.IsNullOrWhiteSpace(manifest.stageFolders[i]))
                    {
                        ExternalLinkRegistry.RegisterFromResources($"GameData/{manifest.stageFolders[i]}/links");
                        ContextClueRegistry.RegisterFromResources($"GameData/{manifest.stageFolders[i]}/clues");
                    }
                }
            }
        }
    }

    private static int ReadPressedDigit(Keyboard kb)
    {
        if (kb.digit1Key.wasPressedThisFrame) return 1;
        if (kb.digit2Key.wasPressedThisFrame) return 2;
        if (kb.digit3Key.wasPressedThisFrame) return 3;
        if (kb.digit4Key.wasPressedThisFrame) return 4;
        if (kb.digit5Key.wasPressedThisFrame) return 5;
        if (kb.digit6Key.wasPressedThisFrame) return 6;
        if (kb.digit7Key.wasPressedThisFrame) return 7;
        if (kb.digit8Key.wasPressedThisFrame) return 8;
        if (kb.digit9Key.wasPressedThisFrame) return 9;
        return 0;
    }
}
