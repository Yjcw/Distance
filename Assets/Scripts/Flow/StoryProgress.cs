using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>当晚已经看过的页面、楼中楼和已经发生的事件。与线索的解读及挂载分别记录。</summary>
public static class StoryProgress
{
    private static readonly HashSet<string> unlocked = new HashSet<string>(StringComparer.Ordinal);
    public static event Action<string> Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        Clear();
        Changed = null;
    }

    public static void Clear() => unlocked.Clear();

    // 未设置条件的内容始终可见。
    public static bool Allows(string key) => string.IsNullOrWhiteSpace(key) || unlocked.Contains(key);

    public static void Mark(string key)
    {
        if (!string.IsNullOrWhiteSpace(key) && unlocked.Add(key)) Changed?.Invoke(key);
    }
}
