using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public enum MessagePileKind
{
    Draw,    // 待抽候选池
    Discard, // 上下文弃置池
    Exhaust  // 已消耗移出本局
}

/// <summary>只读上下文消息池查看弹窗（支持 Esc / 点遮罩 / 点按钮关闭）</summary>
public class PileViewerPopup : MonoBehaviour
{
    [SerializeField] private GameObject popupRoot;
    [SerializeField] private Button backdropButton;
    [SerializeField] private Button closeButton;
    [SerializeField] private Text titleText;
    [SerializeField] private Text subtitleText;
    [SerializeField] private Text emptyHintText;
    [SerializeField] private ScrollRect scrollRect;
    [SerializeField] private Transform contentRoot;
    [SerializeField] private PileEntryView entryPrefab;

    private UIPool<PileEntryView> entryPool;

    public bool IsVisible => popupRoot != null && popupRoot.activeSelf;

    private void Awake()
    {
        entryPool = new UIPool<PileEntryView>(entryPrefab, contentRoot);
        if (closeButton != null) closeButton.onClick.AddListener(Hide);
        if (backdropButton != null) backdropButton.onClick.AddListener(Hide);
        Hide();
    }

    public void Show(string title, string subtitle, IReadOnlyList<MessageInstance> items, bool hideTrueOrder)
    {
        if (popupRoot == null) return;

        Font font = UIFontHelper.ResolveDefaultFont();

        if (titleText != null)
        {
            titleText.font = font;
            titleText.text = title;
        }

        if (subtitleText != null)
        {
            subtitleText.font = font;
            subtitleText.text = subtitle;
        }

        List<MessageInstance> displayList = new List<MessageInstance>();
        if (items != null)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] != null && items[i].Data != null)
                    displayList.Add(items[i]);
            }
        }

        // 查看待抽池时按分类与名称排序展示，防止透视真实抽牌顺序
        if (hideTrueOrder)
        {
            displayList.Sort((a, b) =>
            {
                int catCmp = a.Data.category.CompareTo(b.Data.category);
                if (catCmp != 0) return catCmp;
                return string.CompareOrdinal(a.Data.displayName, b.Data.displayName);
            });
        }

        bool isEmpty = displayList.Count == 0;
        if (emptyHintText != null)
        {
            emptyHintText.gameObject.SetActive(isEmpty);
            emptyHintText.font = font;
        }

        int activeCount = 0;
        if (!isEmpty && entryPool != null && entryPool.IsValid)
        {
            for (int i = 0; i < displayList.Count; i++)
            {
                PileEntryView entry = entryPool.Acquire(i);
                entry.name = $"PileEntry_{i}_{displayList[i].Data.id}";
                entry.Bind(displayList[i]);
                activeCount++;
            }
        }

        entryPool?.ReleaseRest(activeCount);

        popupRoot.SetActive(true);
        Canvas.ForceUpdateCanvases();
        if (scrollRect != null)
            scrollRect.verticalNormalizedPosition = 1f;
    }

    public void Hide()
    {
        if (popupRoot != null)
            popupRoot.SetActive(false);
    }
}
