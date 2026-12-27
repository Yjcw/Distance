using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 章节与阶段流程导演：
/// 专注监听 SessionController 的 3 个极简事件（打开会话 / 剧情标记 / 对战结束），
/// 对照当前 StageConfigSO 的条件规则，延迟驱动左侧来信、模式切换与阶段推进。
/// </summary>
public class ChapterFlowController : MonoBehaviour
{
    [Header("JSON 配置文件驱动（推荐：Assets/Resources/GameData/）")]
    [SerializeField] private bool loadFromJsonConfig = true;
    [SerializeField] private string manifestResourcePath = "GameData/manifest";

    [Header("回退：直接引用 SO 资产（当取消勾选 loadFromJsonConfig 时生效）")]
    [SerializeField] private StageConfigSO initialStage;
    [SerializeField] private SessionController sessionController;

    private LoadedCampaignData loadedCampaign;
    private StageConfigSO currentStage;
    private readonly HashSet<int> firedRuleIndices = new HashSet<int>();
    private readonly List<Coroutine> pendingCoroutines = new List<Coroutine>();

    public StageConfigSO CurrentStage => currentStage;
    public LoadedCampaignData LoadedCampaign => loadedCampaign;

    private void Awake()
    {
        if (sessionController == null)
            sessionController = FindFirstObjectByType<SessionController>();
    }

    private void OnEnable()
    {
        GameEventBus.Subscribe<ConversationOpenedEvent>(HandleConversationOpened);
        GameEventBus.Subscribe<StoryFlagEvent>(HandleStoryFlagTriggered);
        GameEventBus.Subscribe<BattleFinishedEvent>(HandleBattleFinished);
    }

    private void OnDisable()
    {
        GameEventBus.Unsubscribe<ConversationOpenedEvent>(HandleConversationOpened);
        GameEventBus.Unsubscribe<StoryFlagEvent>(HandleStoryFlagTriggered);
        GameEventBus.Unsubscribe<BattleFinishedEvent>(HandleBattleFinished);
    }

    private void Start()
    {
        if (sessionController == null) return;

        if (loadFromJsonConfig)
            ReloadFromJsonAndRestart();
        else if (initialStage != null)
            StartStage(initialStage, clearExistingConversations: true);

        // 只在冷启动时显示雨中主菜单封面，点击「开始游戏」后衔接序章冷启动自检。调试重载、章节推进与对战重开都不重播。
        if (currentStage != null && currentStage.stageId == "stage_01_prologue")
        {
            sessionController.ShowMainMenu(() =>
            {
                if (this != null && currentStage != null && currentStage.stageId == "stage_01_prologue")
                    sessionController.PlayPrologueBoot(currentStage);
            });
        }
    }

    [ContextMenu("调试：重新加载 JSON 配置并重开")]
    public void ReloadFromJsonAndRestart()
    {
        if (sessionController == null) return;

        loadedCampaign = GameDataLoader.LoadCampaign(manifestResourcePath);
        if (loadedCampaign != null && loadedCampaign.EntryStage != null)
        {
            StartStage(loadedCampaign.EntryStage, clearExistingConversations: true);
        }
        else if (initialStage != null)
        {
            Debug.LogWarning("[ChapterFlow] JSON 加载失败，已回退至 Inspector 配置的 initialStage。");
            StartStage(initialStage, clearExistingConversations: true);
        }
    }

    /// <summary>载入指定阶段（首次进入清空旧列表；推进下一阶段时默认保留旧阶段会话作为只读历史留档）</summary>
    public void StartStage(StageConfigSO stage, bool clearExistingConversations = false)
    {
        if (stage == null || sessionController == null) return;

        CancelPendingRules();
        currentStage = stage;
        firedRuleIndices.Clear();

        if (clearExistingConversations)
        {
            StoryProgress.Clear();
            ContextClueManager.ResetAll();
            sessionController.ClearAllConversations();
        }

        if (!string.IsNullOrWhiteSpace(stage.storyStartTime) || !string.IsNullOrWhiteSpace(stage.storyDate))
            GameClockService.SetStoryClock(stage.storyStartTime, stage.storyDate);
        else
            GameClockService.ApplyDefaultForStageId(stage.stageId);

        Debug.Log($"[ChapterFlow] 进入阶段：{stage.stageTitle} ({stage.stageId})");
        GameEventBus.Publish(new StageChangedEvent(stage.stageId, stage.stageTitle));

        if (stage.initialConversations != null)
        {
            for (int i = 0; i < stage.initialConversations.Count; i++)
            {
                StageConversationEntry entry = stage.initialConversations[i];
                if (entry != null)
                    sessionController.RegisterStageConversation(entry, insertAtTop: false, animatePopIn: !clearExistingConversations);
            }
        }

        EvaluateRules(StageTriggerType.OnStageStart, null, null);
    }

#if UNITY_EDITOR
    // 仅在编辑器试玩时使用。沿用教学胜利后的真实事件规则。
    private void Update()
    {
        if (UnityEngine.InputSystem.Keyboard.current?.f7Key.wasPressedThisFrame == true)
            PreviewFirstCommission();
    }

    [ContextMenu("试玩：直接进入晨光委托 (F7)")]
    public void PreviewFirstCommission()
    {
        if (!Application.isPlaying || loadedCampaign?.EntryStage == null) return;
        var entry = loadedCampaign.EntryStage;
        var start = entry.eventRules.Find(r => r.triggerType == StageTriggerType.OnBattleWon &&
            r.actions.Exists(a => a.conversationEntry?.conversationId == "client_chenguang"));
        if (start == null) return;
        StartStage(entry, true);
        // 跳过备忘录首次打开的开场规则，避免重复进入教程。
        for (int i = 0; i < entry.eventRules.Count; i++)
            if (entry.eventRules[i].triggerType == StageTriggerType.OnConversationOpened &&
                entry.eventRules[i].triggerConversationId == "sys_memo") firedRuleIndices.Add(i);
        firedRuleIndices.Add(entry.eventRules.IndexOf(start));
        ExecuteRuleActions(start);
        sessionController.SelectConversation("client_chenguang");
    }
#endif

    private void HandleConversationOpened(ConversationOpenedEvent evt)
    {
        if (evt.FirstTimeOpened)
            EvaluateRules(StageTriggerType.OnConversationOpened, evt.ConversationId, null);
    }

    private void HandleStoryFlagTriggered(StoryFlagEvent evt)
    {
        EvaluateRules(StageTriggerType.OnStoryFlag, evt.ConversationId, evt.Flag);
    }

    private void HandleBattleFinished(BattleFinishedEvent evt)
    {
        if (evt.Outcome == SessionOutcome.Completed)
            EvaluateRules(StageTriggerType.OnBattleWon, evt.ConversationId, null);
        else if (evt.Outcome == SessionOutcome.Failed)
            EvaluateRules(StageTriggerType.OnBattleFailed, evt.ConversationId, null);
    }

    private void EvaluateRules(StageTriggerType triggerType, string conversationId, string flag)
    {
        if (currentStage == null || currentStage.eventRules == null) return;

        for (int i = 0; i < currentStage.eventRules.Count; i++)
        {
            StageEventRule rule = currentStage.eventRules[i];
            if (rule == null || rule.triggerType != triggerType) continue;
            if (rule.triggerOnce && firedRuleIndices.Contains(i)) continue;

            if (!string.IsNullOrWhiteSpace(rule.triggerConversationId)
                && rule.triggerConversationId != conversationId)
                continue;

            if (triggerType == StageTriggerType.OnStoryFlag
                && !string.IsNullOrWhiteSpace(rule.triggerFlag)
                && rule.triggerFlag != flag)
                continue;

            if (rule.triggerOnce)
                firedRuleIndices.Add(i);

            if (rule.delaySeconds > 0f)
                pendingCoroutines.Add(StartCoroutine(ExecuteRuleDelayed(rule)));
            else
                ExecuteRuleActions(rule);
        }
    }

    private IEnumerator ExecuteRuleDelayed(StageEventRule rule)
    {
        yield return new WaitForSecondsRealtime(rule.delaySeconds);
        ExecuteRuleActions(rule);
    }

    private void ExecuteRuleActions(StageEventRule rule)
    {
        if (rule == null || rule.actions == null || sessionController == null) return;

        // 场间跳时只向前走。久停在页面上时不要把时钟拨回过去。
        if (!string.IsNullOrWhiteSpace(rule.storyTime) &&
            System.DateTime.TryParseExact(currentStage.storyDate + " " + rule.storyTime, "yyyy/MM/dd HH:mm",
                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var target) &&
            target > GameClockService.CurrentDateTime)
            GameClockService.SetStoryClock(rule.storyTime, currentStage.storyDate);
        StoryProgress.Mark(rule.unlockKey);

        for (int i = 0; i < rule.actions.Count; i++)
        {
            StageRuleAction action = rule.actions[i];
            if (action == null) continue;

            switch (action.actionType)
            {
                case StageActionType.PopConversation:
                    if (action.conversationEntry != null)
                        sessionController.RegisterStageConversation(action.conversationEntry, insertAtTop: true, animatePopIn: true);
                    break;

                case StageActionType.PushMessage:
                    sessionController.PushIncomingMessage(action.targetConversationId, action.senderName, action.messageText);
                    break;

                case StageActionType.SwitchConversationMode:
                    sessionController.SetConversationMode(
                        action.targetConversationId,
                        action.targetMode,
                        action.targetStoryDialogue,
                        action.targetBattleCase,
                        action.targetReadOnlyHint,
                        action.messageText);
                    break;

                case StageActionType.AdvanceToNextStage:
                    StageConfigSO next = action.overrideNextStage != null
                        ? action.overrideNextStage
                        : (currentStage != null ? currentStage.nextStage : null);
                    if (next != null)
                    {
                        StartStage(next, clearExistingConversations: false);
                        return; // 阶段已切换，停止执行旧阶段剩余动作
                    }
                    break;
            }
        }
    }

    private void CancelPendingRules()
    {
        for (int i = 0; i < pendingCoroutines.Count; i++)
        {
            if (pendingCoroutines[i] != null)
                StopCoroutine(pendingCoroutines[i]);
        }
        pendingCoroutines.Clear();
    }
}
