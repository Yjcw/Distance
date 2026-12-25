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

    private readonly List<SessionListItemView> itemPool = new List<SessionListItemView>();
    private IReadOnlyList<ConversationRecord> cachedConversations;
    private string cachedActiveId;
    private bool hasClearedPreviewItems;

    public event Action<string> ConversationSelected;

    private void Awake()
    {
        if (searchInputField != null)
            searchInputField.onValueChanged.AddListener(HandleSearchChanged);
    }

    private void OnDestroy()
    {
        if (searchInputField != null)
            searchInputField.onValueChanged.RemoveListener(HandleSearchChanged);

        for (int i = 0; i < itemPool.Count; i++)
        {
            if (itemPool[i] != null)
                itemPool[i].Clicked -= HandleItemClicked;
        }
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
        if (listContentRoot == null || itemPrefab == null) return;

        if (!hasClearedPreviewItems)
        {
            for (int i = listContentRoot.childCount - 1; i >= 0; i--)
            {
                Destroy(listContentRoot.GetChild(i).gameObject);
            }
            itemPool.Clear();
            hasClearedPreviewItems = true;
        }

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

                SessionListItemView item = GetOrCreatePooledItem(visibleCount);
                item.gameObject.SetActive(true);
                item.transform.SetSiblingIndex(visibleCount);
                item.name = $"SessionItem_{rec.ConversationId}";
                item.Bind(rec, isSelected);

                if (!string.IsNullOrEmpty(newlyPoppedConversationId) && rec.ConversationId == newlyPoppedConversationId)
                    item.PlayPopIn();

                visibleCount++;
            }
        }

        for (int i = visibleCount; i < itemPool.Count; i++)
        {
            if (itemPool[i] != null)
                itemPool[i].gameObject.SetActive(false);
        }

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

    private SessionListItemView GetOrCreatePooledItem(int poolIndex)
    {
        while (itemPool.Count <= poolIndex)
        {
            SessionListItemView created = Instantiate(itemPrefab, listContentRoot);
            created.Clicked += HandleItemClicked;
            itemPool.Add(created);
        }

        if (itemPool[poolIndex] == null)
        {
            SessionListItemView recreated = Instantiate(itemPrefab, listContentRoot);
            recreated.Clicked += HandleItemClicked;
            itemPool[poolIndex] = recreated;
        }

        return itemPool[poolIndex];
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
