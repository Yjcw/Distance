using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 通用轻量 UI 组件对象池：
/// 统一托管手牌、聊天气泡、左侧会话项、消息池行、剧情选项等动态列表的复用与回收，
/// 首次运行时自动清理编辑期预览占位，全程零重复 Instantiate / Destroy。
/// </summary>
public sealed class UIPool<T> where T : Component
{
    private readonly List<T> pool = new List<T>();
    private readonly T prefab;
    private readonly Transform container;
    private readonly Action<T> onCreated;
    private readonly Action<T> onDispose;
    private bool clearedInitialChildren;

    public int ActiveCount { get; private set; }
    public IReadOnlyList<T> Items => pool;

    public UIPool(
        T prefab,
        Transform container,
        Action<T> onCreated = null,
        Action<T> onDispose = null,
        bool preserveChildren = false)
    {
        this.prefab = prefab;
        this.container = container;
        this.onCreated = onCreated;
        this.onDispose = onDispose;
        clearedInitialChildren = preserveChildren;
    }

    public bool IsValid => prefab != null && container != null;

    /// <summary>首次运行时清空容器内编辑期预览占位节点</summary>
    public void EnsureInitialChildrenCleared()
    {
        if (clearedInitialChildren || container == null) return;
        for (int i = container.childCount - 1; i >= 0; i--)
        {
            UnityEngine.Object.Destroy(container.GetChild(i).gameObject);
        }
        pool.Clear();
        ActiveCount = 0;
        clearedInitialChildren = true;
    }

    /// <summary>获取第 index 个复用的激活项（不足则自动扩容）</summary>
    public T Acquire(int index) => AcquireAt(index, container, index);

    // 混合布局允许同一个池的元素在不同分组之间移动，池索引与显示顺序相互独立。
    public T AcquireAt(int index, Transform parent, int siblingIndex)
    {
        if (!IsValid || parent == null) return null;
        EnsureInitialChildrenCleared();

        while (pool.Count <= index)
        {
            T created = UnityEngine.Object.Instantiate(prefab, parent);
            onCreated?.Invoke(created);
            pool.Add(created);
        }

        if (pool[index] == null)
        {
            T recreated = UnityEngine.Object.Instantiate(prefab, parent);
            onCreated?.Invoke(recreated);
            pool[index] = recreated;
        }

        T item = pool[index];
        Transform tr = item.transform;
        if (tr.parent != parent) tr.SetParent(parent, false);
        if (tr.GetSiblingIndex() != siblingIndex) tr.SetSiblingIndex(siblingIndex);
        if (!item.gameObject.activeSelf) item.gameObject.SetActive(true);
        if (index + 1 > ActiveCount)
            ActiveCount = index + 1;
        return item;
    }

    /// <summary>在末尾追加一个激活项（适用于聊天气泡流追加）</summary>
    public T AcquireNext()
    {
        return Acquire(ActiveCount);
    }

    /// <summary>隐藏从 activeCount 起的所有多余池对象</summary>
    public void ReleaseRest(int activeCount)
    {
        ActiveCount = Mathf.Max(0, activeCount);
        for (int i = ActiveCount; i < pool.Count; i++)
        {
            if (pool[i] != null && pool[i].gameObject.activeSelf)
                pool[i].gameObject.SetActive(false);
        }
    }

    /// <summary>回收全部激活项</summary>
    public void ReleaseAll()
    {
        EnsureInitialChildrenCleared();
        ReleaseRest(0);
    }

    /// <summary>宿主销毁时清理全部已创建项的回调订阅</summary>
    public void Dispose()
    {
        if (onDispose != null)
        {
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i] != null)
                    onDispose(pool[i]);
            }
        }
        pool.Clear();
        ActiveCount = 0;
    }
}
