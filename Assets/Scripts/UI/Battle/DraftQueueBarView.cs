using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class DraftQueueBarView : MonoBehaviour
{
    [SerializeField] private Image leftStripeImage;
    [SerializeField] private Transform chipsContainer;
    [SerializeField] private Text emptyHintText;
    [SerializeField] private Text previewSummaryText;
    [SerializeField] private Transform previewTagsRoot;
    [SerializeField] private Button clearButton;
    [SerializeField] private DraftSlotView slotPrefab;
    [SerializeField] private DraftMergeGroupView groupPrefab;
    [SerializeField] private RectTransform separatorPrefab;
    [SerializeField] private DraftPreviewTagView tagPrefab;

    private BattleUISkinSetSO skin;
    private UIPool<DraftSlotView> slots;
    private UIPool<DraftMergeGroupView> groups;
    private UIPool<RectTransform> separators;
    private UIPool<DraftPreviewTagView> tags;
    private int tagCount;
    internal DraftQueuePreview Current { get; private set; }

    internal CanvasGroup SlotGroup(int index)
    {
        if (index < 0 || index >= slots.ActiveCount) return null;
        return Group(slots.Items[index]);
    }

    private static CanvasGroup Group(Component view)
    {
        if (!view.TryGetComponent<CanvasGroup>(out var group))
            group = view.gameObject.AddComponent<CanvasGroup>();
        return group;
    }

    private const string EmptyHint = "点牌排入草稿，再点撤回 · 左右箭头调序 · ★ 最佳契合";
    private Color hintColor;

    internal void ShowTruth(string line)
    {
        emptyHintText.gameObject.SetActive(true);
        emptyHintText.text = line;
        emptyHintText.color = new Color32(141, 55, 76, 255);
        emptyHintText.resizeTextForBestFit = true;
        emptyHintText.resizeTextMinSize = 13;
        emptyHintText.resizeTextMaxSize = 18;
    }

    internal void BeginSending()
    {
        // 此时只保留逐句淡出的视图。洗回后即刻重抽的同一张牌不能再触发撤回。
        Current = null;
        emptyHintText.gameObject.SetActive(false);
        clearButton.gameObject.SetActive(false);
        for (int i = 0; i < separators.ActiveCount; ++i)
            Group(separators.Items[i]).alpha = 0;
        previewSummaryText.text = string.Empty;
        tags.ReleaseRest(0);
        for (int i = 0; i < slots.ActiveCount; ++i)
        {
            var group = SlotGroup(i);
            group.blocksRaycasts = false;
            group.alpha = .55f;
        }
    }

    public event Action<int> SlotRemoveRequested;
    public event Action<int, int> SlotMoveRequested;
    public event Action ClearRequested;

    private static readonly Color BarAccentBlue = new Color(0.231f, 0.510f, 0.965f, 0.90f);
    private static readonly Color TextPrimary = new Color(0.118f, 0.161f, 0.231f, 1f);
    private static readonly Color DangerRed = new Color(0.863f, 0.149f, 0.149f, 1f);
    private static readonly Color DangerRedBg = new Color(0.996f, 0.886f, 0.886f, 1f);
    private static readonly Color EmeraldFg = new Color(0.016f, 0.471f, 0.341f, 1f);
    private static readonly Color EmeraldBg = new Color(0.863f, 0.988f, 0.906f, 1f);
    private static readonly Color WarnAmberFg = new Color(0.706f, 0.325f, 0.035f, 1f);
    private static readonly Color WarnAmberBg = new Color(0.996f, 0.953f, 0.780f, 1f);

    public void Initialize(BattleUISkinSetSO skinSet)
    {
        skin = skinSet;
        hintColor = emptyHintText.color;
        emptyHintText.text = EmptyHint;
        slots = new UIPool<DraftSlotView>(slotPrefab, chipsContainer,
            onCreated: slot => slot.Initialize(HandleSlotAction), preserveChildren: true);
        groups = new UIPool<DraftMergeGroupView>(groupPrefab, chipsContainer, preserveChildren: true);
        separators = new UIPool<RectTransform>(separatorPrefab, chipsContainer, preserveChildren: true);
        tags = new UIPool<DraftPreviewTagView>(tagPrefab, previewTagsRoot);
        clearButton.onClick.AddListener(() =>
        {
            ClearSelection();
            ClearRequested?.Invoke();
        });
    }

    private void HandleSlotAction(int index, int delta)
    {
        ClearSelection();
        if (delta == 0) SlotRemoveRequested?.Invoke(index);
        else SlotMoveRequested?.Invoke(index, delta);
    }

    public void SetVisible(bool visible)
    {
        if (gameObject.activeSelf != visible)
            gameObject.SetActive(visible);
    }

    public void Refresh(DraftQueuePreview preview, bool isInteractable)
    {
        Current = preview;
        emptyHintText.color = hintColor;
        emptyHintText.text = EmptyHint;
        emptyHintText.resizeTextForBestFit = false;
        int count = preview?.Slots.Count ?? 0;
        bool hasItems = count > 0;
        bool hasError = hasItems && (preview.HasTokenDeficit || preview.HasLockedCard);
        leftStripeImage.color = hasError ? DangerRed : BarAccentBlue;
        emptyHintText.gameObject.SetActive(!hasItems);
        clearButton.gameObject.SetActive(hasItems);
        clearButton.interactable = hasItems && isInteractable;
        BindPackets(hasItems ? preview : null, count, isInteractable);
        for (int i = 0; i < separators.ActiveCount; ++i)
            Group(separators.Items[i]).alpha = 1;
        for (int i = 0; i < slots.ActiveCount; ++i)
        {
            var group = SlotGroup(i);
            group.alpha = 1;
            group.blocksRaycasts = true;
        }
        tagCount = 0;
        if (hasItems) BindPreview(preview, hasError);
        else previewSummaryText.text = string.Empty;
        tags.ReleaseRest(tagCount);
    }

    private void BindPackets(DraftQueuePreview preview, int count, bool interactive)
    {
        int slotIndex = 0, groupIndex = 0, separatorIndex = 0;
        int sibling = 1; // 第一个子节点是预制体自带的空队列提示。
        int packetCount = preview?.Packets.Count ?? 0;
        for (int i = 0; i < packetCount; i++)
        {
            DraftPacketPreview packet = preview.Packets[i];
            if (i > 0) separators.AcquireAt(separatorIndex++, chipsContainer, sibling++);
            Transform parent = chipsContainer;
            if (packet.IsMerged)
            {
                var group = groups.AcquireAt(groupIndex++, chipsContainer, sibling++);
                group.Bind(packet);
                parent = group.transform;
            }
            for (int j = 0; j < packet.Slots.Count; j++)
            {
                DraftSlotPreview slot = packet.Slots[j];
                if (slot.Message?.Data == null) continue;
                int order = packet.IsMerged ? j + 1 : sibling++;
                slots.AcquireAt(slotIndex++, parent, order).Bind(slot, count, interactive, skin);
            }
        }
        slots.ReleaseRest(slotIndex);
        groups.ReleaseRest(groupIndex);
        separators.ReleaseRest(separatorIndex);
    }

    private void BindPreview(DraftQueuePreview preview, bool hasError)
    {
        string barrierStr;
        if (preview.PredictedBarrierDelta < 0)
            barrierStr = $"<color=#059669>心防 {preview.PredictedBarrierDelta}</color>";
        else if (preview.PredictedBarrierDelta > 0)
            barrierStr = $"<color=#DC2626>心防 +{preview.PredictedBarrierDelta}</color>";
        else
            barrierStr = "心防 ±0";

        string distStr = preview.PredictedDistance == preview.StartDistance
            ? $"距 {preview.StartDistance}"
            : $"<color=#2563EB>距 {preview.StartDistance}→{preview.PredictedDistance}</color>";

        string tokenStr = preview.HasTokenDeficit
            ? $"<color=#DC2626>余 {preview.RemainingTokens}/{preview.MaxTokens}T</color>"
            : $"余 {preview.RemainingTokens}/{preview.MaxTokens}T";

        previewSummaryText.text = $"发 {preview.Packets.Count} 条 · {distStr} · {barrierStr} · {tokenStr}";
        previewSummaryText.color = hasError ? DangerRed : TextPrimary;

        if (preview.HasTokenDeficit)
            ShowTag("费用超支", DangerRedBg, DangerRed, skin.warnTriIcon);
        else if (preview.HasLockedCard)
            ShowTag("含未解锁牌", DangerRedBg, DangerRed, skin.warnTriIcon);

        if (preview.WillTriggerComplete)
            ShowTag("直达真心", new Color(1f, 0.894f, 0.902f, 1f), new Color(0.882f, 0.114f, 0.282f, 1f), skin.starSweetIcon);

        if (preview.SkippedDangerTiles.Count > 0)
            ShowTag($"跳过{string.Join("/", preview.SkippedDangerTiles)}格", EmeraldBg, EmeraldFg, skin.buffSkipCheckIcon);

        for (int i = 0; i < preview.TriggeredTraitNotices.Count && i < 2; i++)
        {
            string notice = StripLeadingEmoji(preview.TriggeredTraitNotices[i]);
            Sprite noticeIcon = ResolveTraitNoticeIcon(notice);
            ShowTag(notice, WarnAmberBg, WarnAmberFg, noticeIcon);
        }

        if (preview.PredictedDistanceIsDanger && !preview.WillTriggerComplete)
            ShowTag("落点危险", DangerRedBg, DangerRed, skin.warnTriIcon);
    }

    private void ShowTag(string label, Color background, Color foreground, Sprite icon)
    {
        tags.Acquire(tagCount++).Bind(label, background, foreground, icon);
    }

    private Sprite ResolveTraitNoticeIcon(string notice)
    {
        if (skin == null || string.IsNullOrEmpty(notice)) return null;
        if (notice.Contains("刷屏")) return skin.buffAntiSpamIcon;
        if (notice.Contains("作文")) return skin.buffAntiEssayIcon;
        if (notice.Contains("边界") || notice.Contains("反噬")) return skin.buffPathMineIcon;
        return skin.warnTriIcon;
    }

    private static readonly string[] NoticePrefixes = { "⚠", "🚫", "📄", "⚡", "▲", "✓", "♥", "🔗" };

    private static string StripLeadingEmoji(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        string s = text.Trim();
        for (int i = 0; i < NoticePrefixes.Length; i++)
        {
            if (s.StartsWith(NoticePrefixes[i], StringComparison.Ordinal))
                s = s.Substring(NoticePrefixes[i].Length).Trim();
        }
        return s;
    }

    private static void ClearSelection()
    {
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(null);
    }
}
