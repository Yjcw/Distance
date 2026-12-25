using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 紧凑强互动动态心理距离轨道视图：
/// 1. 按关卡 maxDistance 动态生成 0..maxDistance 紧凑节点；
/// 2. 顶部独立 AI Agent 发光游标平滑滑行（带轻弹性）跟随当前距离；
/// 3. 悬停消息卡时弹出方向轨迹提示横幅（拉近/推远/零距/危险警告）。
/// </summary>
public class DistanceTrackView : MonoBehaviour
{
    [Header("轨道结构引用")]
    [SerializeField] private Transform slotContainer;
    [SerializeField] private DistanceSlotView slotPrefab;
    [SerializeField] private RectTransform slidingAgentPin;
    [SerializeField] private float cursorBaseY = 48f;
    [SerializeField] private float cursorGlideSpeed = 14f;

    [Header("悬停轨迹提示横幅")]
    [SerializeField] private GameObject trajectoryBannerRoot;
    [SerializeField] private Image trajectoryBannerBg;
    [SerializeField] private Text trajectoryBannerText;

    private readonly List<DistanceSlotView> spawnedSlots = new List<DistanceSlotView>();
    private int builtMaxDistance = -1;
    private int trackedCurrentDistance = -1;
    private bool hasSnappedCursor;
    private bool currentInDanger;

    private static readonly Color BannerSafeBg = new Color(1.000f, 0.969f, 0.910f, 0.98f);
    private static readonly Color BannerSafeText = new Color(0.722f, 0.447f, 0.047f, 1f);
    private static readonly Color BannerDangerBg = new Color(1.000f, 0.929f, 0.933f, 0.98f);
    private static readonly Color BannerDangerText = new Color(0.812f, 0.212f, 0.235f, 1f);
    private static readonly Color BannerCoreBg = new Color(1.000f, 0.933f, 0.957f, 0.98f);
    private static readonly Color BannerCoreText = new Color(0.824f, 0.196f, 0.392f, 1f);

    public void SetupReferences(
        Transform container,
        DistanceSlotView prefab,
        RectTransform agentPin = null,
        GameObject bannerRoot = null,
        Image bannerBg = null,
        Text bannerText = null)
    {
        slotContainer = container;
        slotPrefab = prefab;
        slidingAgentPin = agentPin;
        trajectoryBannerRoot = bannerRoot;
        trajectoryBannerBg = bannerBg;
        trajectoryBannerText = bannerText;
    }

    public void EnsureBuilt(int maxDistance, UIThemeSO theme)
    {
        if (maxDistance < 1 || slotContainer == null || slotPrefab == null) return;
        if (builtMaxDistance == maxDistance && spawnedSlots.Count == maxDistance + 1) return;

        for (int i = slotContainer.childCount - 1; i >= 0; i--)
        {
            Destroy(slotContainer.GetChild(i).gameObject);
        }
        spawnedSlots.Clear();

        for (int d = 0; d <= maxDistance; d++)
        {
            DistanceSlotView slot = Instantiate(slotPrefab, slotContainer);
            slot.name = $"Slot_{d}";
            slot.ApplyTheme(theme);
            spawnedSlots.Add(slot);
        }

        builtMaxDistance = maxDistance;
        hasSnappedCursor = false;
    }

    public void Refresh(
        int currentDistance,
        int maxDistance,
        bool zeroUnlocked,
        PartnerIntentSO currentIntent,
        int? previewDistance,
        UIThemeSO theme)
    {
        EnsureBuilt(maxDistance, theme);

        trackedCurrentDistance = Mathf.Clamp(currentDistance, 0, Mathf.Max(0, spawnedSlots.Count - 1));
        currentInDanger = !(trackedCurrentDistance == 0 && !zeroUnlocked)
            && currentIntent != null
            && currentIntent.IsDanger(trackedCurrentDistance, maxDistance);

        for (int d = 0; d < spawnedSlots.Count; d++)
        {
            bool isLocked = d == 0 && !zeroUnlocked;
            bool isCurrent = d == trackedCurrentDistance;
            bool isDanger = !isLocked && currentIntent != null && currentIntent.IsDanger(d, maxDistance);
            bool isPreview = previewDistance.HasValue && previewDistance.Value == d;

            spawnedSlots[d].SetState(d, isLocked, isCurrent, isDanger, isPreview, theme);
        }

        UpdateTrajectoryBanner(trackedCurrentDistance, previewDistance, maxDistance, zeroUnlocked, currentIntent);

        if (slidingAgentPin != null)
        {
            slidingAgentPin.gameObject.SetActive(spawnedSlots.Count > 0);
            if (!hasSnappedCursor)
            {
                Canvas.ForceUpdateCanvases();
                SnapAgentPinImmediate();
            }
        }
    }

    private void UpdateTrajectoryBanner(
        int currentDist,
        int? previewDist,
        int maxDist,
        bool zeroUnlocked,
        PartnerIntentSO intent)
    {
        if (trajectoryBannerRoot == null) return;

        if (!previewDist.HasValue)
        {
            trajectoryBannerRoot.SetActive(false);
            return;
        }

        trajectoryBannerRoot.SetActive(true);
        int target = previewDist.Value;
        int delta = target - currentDist;
        bool targetDanger = !(target == 0 && !zeroUnlocked) && intent != null && intent.IsDanger(target, maxDist);
        bool targetZero = target == 0 && zeroUnlocked;

        string dirText;
        if (delta < 0) dirText = $"← 拉近 {Mathf.Abs(delta)} 格";
        else if (delta > 0) dirText = $"推远 {delta} 格 →";
        else dirText = "原地停留";

        string statusText = targetDanger
            ? $"（落点 {target} · 危险区！）"
            : (targetZero ? "（踏入零距离 · 可送出真心）" : $"（落点 {target} · 安全）");

        if (trajectoryBannerText != null)
        {
            trajectoryBannerText.text = targetDanger
                ? $"▲ 预警：{dirText}{statusText}"
                : (targetZero ? $"★ {dirText}{statusText}" : $"悬停预览：{dirText}{statusText}");
            trajectoryBannerText.color = targetDanger
                ? BannerDangerText
                : (targetZero ? BannerCoreText : BannerSafeText);
        }

        if (trajectoryBannerBg != null)
        {
            trajectoryBannerBg.color = targetDanger
                ? BannerDangerBg
                : (targetZero ? BannerCoreBg : BannerSafeBg);
        }
    }

    private void Update()
    {
        if (!Application.isPlaying || slidingAgentPin == null || slotContainer == null) return;
        if (trackedCurrentDistance < 0 || trackedCurrentDistance >= spawnedSlots.Count) return;

        float targetX = ComputeSlotLocalX(trackedCurrentDistance);
        float bob = currentInDanger
            ? Mathf.Sin(Time.unscaledTime * 16f) * 2.2f
            : Mathf.Sin(Time.unscaledTime * 3.8f) * 2.0f;

        Vector2 pos = slidingAgentPin.anchoredPosition;
        pos.x = Mathf.Lerp(pos.x, targetX, Time.unscaledDeltaTime * cursorGlideSpeed);
        pos.y = cursorBaseY + bob;
        slidingAgentPin.anchoredPosition = pos;
    }

    private void SnapAgentPinImmediate()
    {
        if (slidingAgentPin == null || trackedCurrentDistance < 0 || trackedCurrentDistance >= spawnedSlots.Count) return;
        float targetX = ComputeSlotLocalX(trackedCurrentDistance);
        slidingAgentPin.anchoredPosition = new Vector2(targetX, cursorBaseY);
        hasSnappedCursor = true;
    }

    private float ComputeSlotLocalX(int slotIndex)
    {
        RectTransform slotRt = spawnedSlots[slotIndex].GetComponent<RectTransform>();
        RectTransform pinParent = slidingAgentPin.parent as RectTransform;
        if (slotRt == null || pinParent == null) return 0f;

        Vector3 worldCenter = slotRt.TransformPoint(slotRt.rect.center);
        Vector3 localInParent = pinParent.InverseTransformPoint(worldCenter);
        return localInParent.x;
    }
}
