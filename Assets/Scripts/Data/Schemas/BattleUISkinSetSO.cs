using UnityEngine;

/// <summary>
/// 战斗新循环 UI 共享美术皮肤资产（草稿栏 / 双方 Buff 胶囊与名片 / 多义解读浮卡 / 上下文库弹窗）：
/// 集中管理全部 9-Slice 圆角贴图与 4× 超采样单色线框图标，由 SessionHUDView 注入运行时组件。
/// </summary>
[CreateAssetMenu(fileName = "BattleUISkinSet_Default", menuName = "Distance/Battle UI Skin Set")]
public class BattleUISkinSetSO : ScriptableObject
{
    [Header("待发草稿栏 9-Slice 套件")]
    public Sprite draftBarContainerSprite;
    public Sprite draftMergeGroupSprite;
    public Sprite draftSlotCapsuleSprite;
    public Sprite draftSlotDeficitSprite;
    public Sprite draftMiniBtnSprite;
    public Sprite queueOrderBadgeSprite;
    public Sprite queueOrderBadgeRingSprite;

    [Header("通用胶囊 / 弹窗 / 名片 9-Slice 套件")]
    public Sprite capsuleWhiteSprite;
    public Sprite statusPillSprite;
    public Sprite effectStripSprite;
    public Sprite popupCardSprite;
    public Sprite popupEntryRowSprite;
    public Sprite cardStripeLeftSprite;
    public Sprite toggleCheckBoxSprite;
    public Sprite toggleCheckMarkSprite;

    [Header("草稿栏与通用操作单色线框图标（纯白透明 PNG）")]
    public Sprite chainLinkIcon;
    public Sprite moveLeftIcon;
    public Sprite moveRightIcon;
    public Sprite arrowSepIcon;
    public Sprite closeSmallIcon;
    public Sprite starSweetIcon;
    public Sprite warnTriIcon;

    [Header("双方 Buff 与多义解读单色线框图标（纯白透明 PNG）")]
    public Sprite buffAntiSpamIcon;
    public Sprite buffAntiEssayIcon;
    public Sprite buffPathMineIcon;
    public Sprite buffShieldLeafIcon;
    public Sprite buffMultiBubbleIcon;
    public Sprite buffAbsorbNoiseIcon;
    public Sprite buffTokenRefundIcon;
    public Sprite buffDrawSparkIcon;
    public Sprite buffSkipCheckIcon;

    [Header("卡面颜色分类图标（复用供多义解读浮卡）")]
    public Sprite warmColorIcon;
    public Sprite coolColorIcon;
    public Sprite insightColorIcon;
    public Sprite roseColorIcon;
    public Sprite grayColorIcon;

    public Sprite GetBuffIcon(BattleBuffIconType iconType)
    {
        switch (iconType)
        {
            case BattleBuffIconType.AntiSpam: return buffAntiSpamIcon;
            case BattleBuffIconType.AntiEssay: return buffAntiEssayIcon;
            case BattleBuffIconType.PathMine: return buffPathMineIcon;
            case BattleBuffIconType.MergeBonus: return chainLinkIcon;
            case BattleBuffIconType.ShieldLeaf: return buffShieldLeafIcon;
            case BattleBuffIconType.MultiBubble: return buffMultiBubbleIcon;
            case BattleBuffIconType.AbsorbNoise: return buffAbsorbNoiseIcon;
            case BattleBuffIconType.TokenRefund: return buffTokenRefundIcon;
            case BattleBuffIconType.DrawSpark: return buffDrawSparkIcon;
            case BattleBuffIconType.SkipCheck: return buffSkipCheckIcon;
            default: return null;
        }
    }

    public Sprite GetCardColorIcon(CardColor color)
    {
        switch (color)
        {
            case CardColor.Warm: return warmColorIcon;
            case CardColor.Cool: return coolColorIcon;
            case CardColor.Insight: return insightColorIcon;
            case CardColor.Rose: return roseColorIcon;
            case CardColor.Gray: return grayColorIcon;
            default: return warmColorIcon;
        }
    }
}
