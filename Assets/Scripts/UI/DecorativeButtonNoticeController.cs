using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 聊天窗口装饰性按钮的首次点击趣味系统提示控制器：
/// 监听输入工具栏（表情/图片/文件/截图/记录）与窗口三键（最小化/最大化/关闭），
/// 玩家在会话窗口打开状态下首次点击时，向聊天流推送一条贴近现实客户端的轻量系统提示，
/// 不影响核心战斗逻辑，也不会污染左侧会话列表摘要或重复刷屏。
/// </summary>
public class DecorativeButtonNoticeController : MonoBehaviour
{
    [Serializable]
    public class ButtonNoticeEntry
    {
        public string key;
        public Button button;
        [TextArea(1, 2)] public string firstClickNotice;
    }

    [Header("目标控制器与聊天区域检测")]
    [SerializeField] private SessionController sessionController;
    [SerializeField] private GameObject chatVisibleCheckRoot;

    [Header("装饰按钮首次点击提示配置")]
    [SerializeField] private List<ButtonNoticeEntry> entries = new List<ButtonNoticeEntry>();

    private readonly HashSet<string> triggeredKeys = new HashSet<string>();

    private void Awake()
    {
        if (sessionController == null)
            sessionController = FindFirstObjectByType<SessionController>();

        for (int i = 0; i < entries.Count; i++)
        {
            ButtonNoticeEntry entry = entries[i];
            if (entry == null || entry.button == null) continue;

            // 关闭 uGUI 焦点停留，避免点击一次后按钮卡在 Selected 态而丢失后续悬停高亮
            Navigation nav = entry.button.navigation;
            nav.mode = Navigation.Mode.None;
            entry.button.navigation = nav;

            ButtonNoticeEntry captured = entry;
            captured.button.onClick.AddListener(() => HandleButtonClicked(captured));
        }
    }

    private void HandleButtonClicked(ButtonNoticeEntry entry)
    {
        if (entry != null && entry.button != null && EventSystem.current != null &&
            EventSystem.current.currentSelectedGameObject == entry.button.gameObject)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }

        if (entry == null || sessionController == null || !sessionController.HasActiveConversation) return;
        if (string.IsNullOrWhiteSpace(entry.firstClickNotice)) return;

        // 仅在当前打开了聊天窗口时触发并消费首次提示，避免空态点击时玩家看不到
        if (chatVisibleCheckRoot != null && !chatVisibleCheckRoot.activeInHierarchy)
            return;

        string id = string.IsNullOrEmpty(entry.key) ? entry.button.name : entry.key;
        if (!triggeredKeys.Add(id))
            return;

        sessionController.AppendActiveSystemNotice(entry.firstClickNotice);
    }

    /// <summary>可选重置：用于调试或重新开始完整流程时再次允许触发首次提示</summary>
    public void ResetTriggeredHistory()
    {
        triggeredKeys.Clear();
    }
}
