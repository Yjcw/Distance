using UnityEngine;
using UnityEngine.UI;

/// <summary>两个场景共用的界面入口，子项模板由各自的预制体管理。</summary>
[CreateAssetMenu(menuName = "Distance/Battle UI Prefabs")]
public sealed class BattleUIPrefabs : ScriptableObject
{
    [Header("战斗与上下文")]
    public BattleUISkinSetSO defaultSkin;
    public DraftQueueBarView draftQueue;
    public StatusBuffBarView partnerBuffs;
    public StatusBuffBarView agentBuffs;
    public StatusBuffTooltipView tooltip;
    public Button header;
    public CanvasGroup toast;
    public ContextCluePopup context;
    public ClueInterpretationModal interpretation;

    [Header("外链浏览器")]
    public ExternalCommentView comment;
    public Button pageClues;
}
