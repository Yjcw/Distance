using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "Intent_New", menuName = "Distance/Partner Intent Asset")]
public class PartnerIntentSO : ScriptableObject
{
    [Header("基础信息")]
    public string id = "new_intent";
    public string displayName = "新意图";
    [TextArea(1, 3)] public string description;

    [Header("危险区间与触发效果")]
    public DistanceRule dangerZone = DistanceRule.Exact(1);
    public List<SessionEffect> onHitEffects = new List<SessionEffect>();
    public List<SessionEffect> onMissEffects = new List<SessionEffect>();

    [Header("对话文案预留")]
    public string hitReplyLine;
    public string missReplyLine;

    public bool IsDanger(int distance, int maxDistance)
    {
        return dangerZone.Matches(distance, maxDistance);
    }
}
