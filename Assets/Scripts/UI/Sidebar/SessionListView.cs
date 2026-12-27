using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 左侧对话选择栏总控视图（带实时搜索过滤、未读总数提示与列表项对象池复用）。
/// </summary>
public class SessionListView : MonoBehaviour
{
    [Header("列表结构引用")]
    [SerializeField] private SessionListItemView itemPrefab;
    [SerializeField] private Transform listContentRoot;
    [SerializeField] private Text emptyListHintText;

    [Header("顶部搜索与未读统计（可选）")]
    [SerializeField] private InputField searchInputField;
    [SerializeField] private GameObject totalUnreadBadgeRoot;
    [SerializeField] private Text totalUnreadBadgeText;

    private UIPool<SessionListItemView> itemPool;
    private IReadOnlyList<ConversationRecord> cachedConversations;
    private string cachedActiveId;

    public event Action<string> ConversationSelected;

    private void Awake()
    {
        BuildSettingsButton();
        itemPool = new UIPool<SessionListItemView>(
            itemPrefab,
            listContentRoot,
            onCreated: item => item.Clicked += HandleItemClicked,
            onDispose: item => item.Clicked -= HandleItemClicked);

        if (searchInputField != null)
            searchInputField.onValueChanged.AddListener(HandleSearchChanged);
    }

    private void BuildSettingsButton()
    {
        var scroll = GetComponentInChildren<ScrollRect>(true);
        if (!scroll || scroll.transform.parent != transform) return;
        ((RectTransform)scroll.transform).offsetMin += Vector2.up * 54f;
        var bar = new GameObject("Settings", typeof(RectTransform), typeof(Image), typeof(Button));
        bar.layer = gameObject.layer;
        var rect = (RectTransform)bar.transform;
        rect.SetParent(transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.right;
        rect.offsetMin = new Vector2(10, 8);
        rect.offsetMax = new Vector2(-10, 56);
        var bg = bar.GetComponent<Image>();
        bg.color = new Color32(226, 234, 226, 255);
        var button = bar.GetComponent<Button>();
        button.targetGraphic = bg;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() => MainMenuView.ShowGameSettings(GetComponentInParent<Canvas>().rootCanvas.transform));
        var label = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
        label.gameObject.layer = bar.layer;
        var rt = label.rectTransform;
        rt.SetParent(rect, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(54, 0);
        rt.offsetMax = Vector2.zero;
        label.font = UIFontHelper.ResolveDefaultFont();
        label.fontSize = 17;
        label.alignment = TextAnchor.MiddleLeft;
        label.color = new Color32(51, 85, 79, 255);
        label.text = "设置";
        label.raycastTarget = false;
        for (int i = 0; i < 3; i++)
        {
            void Stroke(float x, float w, float h)
            {
                var img = new GameObject("Slider", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                img.gameObject.layer = bar.layer;
                img.color = label.color;
                img.raycastTarget = false;
                var line = img.rectTransform;
                line.SetParent(rect, false);
                line.anchorMin = line.anchorMax = new Vector2(0, .5f);
                line.anchoredPosition = new Vector2(x, 6 - 6 * i);
                line.sizeDelta = new Vector2(w, h);
            }
            Stroke(29, 20, 1.5f);
            Stroke(i == 1 ? 33 : 25, 3, 5);
        }
    }

    private void OnDestroy()
    {
        if (searchInputField != null)
            searchInputField.onValueChanged.RemoveListener(HandleSearchChanged);

        itemPool?.Dispose();
    }

    public void Refresh(
        IReadOnlyList<ConversationRecord> conversations,
        string activeConversationId,
        string newlyPoppedConversationId = null)
    {
        cachedConversations = conversations;
        cachedActiveId = activeConversationId;
        RenderList(newlyPoppedConversationId);
    }

    private void HandleSearchChanged(string _)
    {
        RenderList(null);
    }

    private void RenderList(string newlyPoppedConversationId)
    {
        if (itemPool == null || !itemPool.IsValid) return;

        string keyword = searchInputField != null ? searchInputField.text?.Trim() : string.Empty;
        bool hasFilter = !string.IsNullOrEmpty(keyword);

        int totalUnread = 0;
        int visibleCount = 0;

        if (cachedConversations != null)
        {
            for (int i = 0; i < cachedConversations.Count; i++)
            {
                ConversationRecord rec = cachedConversations[i];
                if (rec == null) continue;

                bool isSelected = rec.ConversationId == cachedActiveId;
                if (!isSelected) totalUnread += rec.UnreadCount;

                if (hasFilter && !MatchesFilter(rec, keyword))
                    continue;

                SessionListItemView item = itemPool.Acquire(visibleCount);
                item.name = $"SessionItem_{rec.ConversationId}";
                item.Bind(rec, isSelected);

                if (!string.IsNullOrEmpty(newlyPoppedConversationId) && rec.ConversationId == newlyPoppedConversationId)
                    item.PlayPopIn();

                visibleCount++;
            }
        }

        itemPool.ReleaseRest(visibleCount);

        if (emptyListHintText != null)
        {
            emptyListHintText.font = UIFontHelper.ResolveDefaultFont();
            emptyListHintText.gameObject.SetActive(visibleCount == 0);
            emptyListHintText.text = hasFilter ? "没有匹配的会话" : "暂无新消息";
        }

        if (totalUnreadBadgeRoot != null)
            totalUnreadBadgeRoot.SetActive(totalUnread > 0);
        if (totalUnreadBadgeText != null && totalUnread > 0)
        {
            totalUnreadBadgeText.font = UIFontHelper.ResolveDefaultFont();
            totalUnreadBadgeText.text = totalUnread > 99 ? "99+" : totalUnread.ToString();
        }
    }

    private static bool MatchesFilter(ConversationRecord rec, string keyword)
    {
        if (!string.IsNullOrEmpty(rec.DisplayName)
            && rec.DisplayName.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
            return true;

        if (!string.IsNullOrEmpty(rec.LastPreviewText)
            && rec.LastPreviewText.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
            return true;

        return false;
    }

    private void HandleItemClicked(string conversationId)
    {
        ConversationSelected?.Invoke(conversationId);
    }
}
