using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 新手引导 / 系统扫描式 UI 高亮浮层（纯程序化 UGUI，零 Shader 依赖）：
/// - 支持实时跟踪任意语义目标 RectTransform（动态手牌/窗口缩放不偏移）；
/// - 柔和鼠尾草青呼吸描边框 + 外圈脉冲扫光 + 智能避边贴边气泡；
/// - 可选 4 块半透明边缘板拼出精准镂空轻遮罩（洞内原生点击穿透，洞外防误触）。
/// </summary>
public sealed class TutorialFocusOverlay : MonoBehaviour
{
    private RectTransform overlayRect;
    private Canvas rootCanvas;
    private GameObject visualRoot;

    private RectTransform topMask;
    private RectTransform bottomMask;
    private RectTransform leftMask;
    private RectTransform rightMask;

    private RectTransform frameRect;
    private RectTransform glowRect;
    private Image[] glowEdges;

    private RectTransform captionRect;
    private Text captionText;
    private RectTransform arrowRect;

    private Func<RectTransform> targetResolver;
    private string activeTargetKey = string.Empty;
    private bool lockOutside;
    private bool hasCaption;
    private bool isShowing;

    private readonly Vector3[] worldCorners = new Vector3[4];

    private static readonly Color MaskColor = new Color(0.09f, 0.13f, 0.12f, 0.40f);
    private static readonly Color FrameBorderColor = new Color32(45, 138, 110, 255);
    private static readonly Color GlowBaseColor = new Color32(58, 168, 134, 140);
    private static readonly Color CaptionBgColor = new Color32(35, 56, 49, 246);
    private static readonly Color CaptionBorderColor = new Color32(72, 160, 131, 220);

    public bool IsVisible => isShowing;
    public string ActiveTargetKey => activeTargetKey;

    public static TutorialFocusOverlay Create(Transform overlayParent)
    {
        GameObject go = new GameObject("TutorialFocusOverlay", typeof(RectTransform));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(overlayParent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        TutorialFocusOverlay overlay = go.AddComponent<TutorialFocusOverlay>();
        overlay.BuildVisuals(rt);
        return overlay;
    }

    private void BuildVisuals(RectTransform root)
    {
        overlayRect = root;
        rootCanvas = GetComponentInParent<Canvas>();

        visualRoot = new GameObject("FocusVisualRoot", typeof(RectTransform));
        RectTransform vr = (RectTransform)visualRoot.transform;
        vr.SetParent(root, false);
        vr.anchorMin = Vector2.zero;
        vr.anchorMax = Vector2.one;
        vr.offsetMin = Vector2.zero;
        vr.offsetMax = Vector2.zero;

        topMask = CreateMaskPanel(vr, "Mask_Top");
        bottomMask = CreateMaskPanel(vr, "Mask_Bottom");
        leftMask = CreateMaskPanel(vr, "Mask_Left");
        rightMask = CreateMaskPanel(vr, "Mask_Right");

        glowRect = CreateRect(vr, "GlowFrame");
        glowEdges = CreateBorderEdges(glowRect, 4f, GlowBaseColor);

        frameRect = CreateRect(vr, "CoreFrame");
        CreateBorderEdges(frameRect, 3f, FrameBorderColor);

        // 指向目标框的小三角（旋转 45° 的小菱形）
        arrowRect = CreateRect(vr, "CaptionArrow");
        arrowRect.sizeDelta = new Vector2(12f, 12f);
        arrowRect.localRotation = Quaternion.Euler(0f, 0f, 45f);
        Image arrowImg = arrowRect.gameObject.AddComponent<Image>();
        arrowImg.color = CaptionBgColor;
        arrowImg.raycastTarget = false;

        // 提示气泡胶囊
        captionRect = CreateRect(vr, "CaptionBubble");
        Image capBg = captionRect.gameObject.AddComponent<Image>();
        capBg.color = CaptionBgColor;
        capBg.raycastTarget = false;

        Outline capOutline = captionRect.gameObject.AddComponent<Outline>();
        capOutline.effectColor = CaptionBorderColor;
        capOutline.effectDistance = new Vector2(1.5f, -1.5f);

        Shadow capShadow = captionRect.gameObject.AddComponent<Shadow>();
        capShadow.effectColor = new Color(0f, 0f, 0f, 0.25f);
        capShadow.effectDistance = new Vector2(0f, -3f);

        GameObject textGo = new GameObject("CaptionText", typeof(RectTransform), typeof(Text));
        RectTransform textRt = (RectTransform)textGo.transform;
        textRt.SetParent(captionRect, false);
        textRt.anchorMin = Vector2.zero;
        textRt.anchorMax = Vector2.one;
        textRt.offsetMin = new Vector2(14f, 8f);
        textRt.offsetMax = new Vector2(-14f, -8f);

        captionText = textGo.GetComponent<Text>();
        captionText.font = UIFontHelper.ResolveDefaultFont();
        captionText.fontSize = 15;
        captionText.fontStyle = FontStyle.Bold;
        captionText.color = Color.white;
        captionText.alignment = TextAnchor.MiddleCenter;
        captionText.horizontalOverflow = HorizontalWrapMode.Wrap;
        captionText.verticalOverflow = VerticalWrapMode.Overflow;
        captionText.raycastTarget = false;

        visualRoot.SetActive(false);
    }

    public void Show(string targetKey, Func<RectTransform> resolver, string caption, bool lockOutsideTarget)
    {
        activeTargetKey = targetKey ?? string.Empty;
        targetResolver = resolver;
        lockOutside = lockOutsideTarget;
        hasCaption = !string.IsNullOrWhiteSpace(caption);
        isShowing = resolver != null;

        if (captionText != null)
            captionText.text = hasCaption ? $"●  {caption.Trim()}" : string.Empty;

        if (isShowing)
        {
            transform.SetAsLastSibling();
            UpdateLayoutNow();
        }
        else
        {
            Hide();
        }
    }

    public void Hide()
    {
        isShowing = false;
        activeTargetKey = string.Empty;
        targetResolver = null;
        if (visualRoot != null) visualRoot.SetActive(false);
    }

    private void LateUpdate()
    {
        if (!isShowing) return;
        UpdateLayoutNow();
    }

    private void UpdateLayoutNow()
    {
        if (overlayRect == null || visualRoot == null) return;
        RectTransform target = targetResolver != null ? targetResolver() : null;
        if (target == null || !target.gameObject.activeInHierarchy)
        {
            visualRoot.SetActive(false);
            return;
        }

        if (rootCanvas == null) rootCanvas = GetComponentInParent<Canvas>();
        Camera cam = rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? rootCanvas.worldCamera
            : null;

        target.GetWorldCorners(worldCorners);
        float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
        float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
        for (int i = 0; i < 4; i++)
        {
            Vector2 screenPt = RectTransformUtility.WorldToScreenPoint(cam, worldCorners[i]);
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(overlayRect, screenPt, cam, out Vector2 localPt))
            {
                if (localPt.x < minX) minX = localPt.x;
                if (localPt.x > maxX) maxX = localPt.x;
                if (localPt.y < minY) minY = localPt.y;
                if (localPt.y > maxY) maxY = localPt.y;
            }
        }

        if (float.IsInfinity(minX) || maxX - minX < 2f || maxY - minY < 2f)
        {
            visualRoot.SetActive(false);
            return;
        }

        visualRoot.SetActive(true);
        Rect bounds = overlayRect.rect;
        const float pad = 6f;

        float holeL = Mathf.Clamp(minX - pad, bounds.xMin, bounds.xMax);
        float holeR = Mathf.Clamp(maxX + pad, bounds.xMin, bounds.xMax);
        float holeB = Mathf.Clamp(minY - pad, bounds.yMin, bounds.yMax);
        float holeT = Mathf.Clamp(maxY + pad, bounds.yMin, bounds.yMax);

        // 1. 4 块轻度半透明镂空遮罩（仅 lockOutside 开启时显示）
        SetMaskActive(lockOutside);
        if (lockOutside)
        {
            SetRectBounds(topMask, bounds.xMin, holeT, bounds.xMax, bounds.yMax);
            SetRectBounds(bottomMask, bounds.xMin, bounds.yMin, bounds.xMax, holeB);
            SetRectBounds(leftMask, bounds.xMin, holeB, holeL, holeT);
            SetRectBounds(rightMask, holeR, holeB, bounds.xMax, holeT);
        }

        // 2. 核心呼吸边框 + 外扩脉冲晕圈
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4.2f);
        SetRectBounds(frameRect, holeL, holeB, holeR, holeT);

        float glowExpand = 2f + pulse * 6f;
        SetRectBounds(glowRect, holeL - glowExpand, holeB - glowExpand, holeR + glowExpand, holeT + glowExpand);
        if (glowEdges != null)
        {
            Color gCol = GlowBaseColor;
            gCol.a = Mathf.Lerp(0.55f, 0.12f, pulse);
            for (int i = 0; i < glowEdges.Length; i++)
                if (glowEdges[i] != null) glowEdges[i].color = gCol;
        }

        // 3. 智能贴边气泡提示（自动判断放在目标上方或下方，且水平防裁切）
        captionRect.gameObject.SetActive(hasCaption);
        arrowRect.gameObject.SetActive(hasCaption);
        if (hasCaption && captionText != null)
        {
            float maxCapW = Mathf.Min(400f, bounds.width - 32f);
            float prefW = Mathf.Clamp(captionText.preferredWidth + 32f, 120f, maxCapW);
            captionRect.sizeDelta = new Vector2(prefW, 38f);
            float prefH = Mathf.Max(38f, captionText.preferredHeight + 18f);
            captionRect.sizeDelta = new Vector2(prefW, prefH);

            float centerX = (holeL + holeR) * 0.5f;
            float capX = Mathf.Clamp(centerX - prefW * 0.5f, bounds.xMin + 14f, bounds.xMax - 14f - prefW);

            bool placeAbove = (holeT + 14f + prefH) <= (bounds.yMax - 10f);
            float capB = placeAbove ? (holeT + 12f) : Mathf.Max(bounds.yMin + 10f, holeB - 12f - prefH);
            SetRectBounds(captionRect, capX, capB, capX + prefW, capB + prefH);

            float arrowX = Mathf.Clamp(centerX, capX + 16f, capX + prefW - 16f);
            float arrowY = placeAbove ? capB : (capB + prefH);
            arrowRect.anchoredPosition = new Vector2(arrowX, arrowY);
        }
    }

    private void SetMaskActive(bool active)
    {
        if (topMask != null) topMask.gameObject.SetActive(active);
        if (bottomMask != null) bottomMask.gameObject.SetActive(active);
        if (leftMask != null) leftMask.gameObject.SetActive(active);
        if (rightMask != null) rightMask.gameObject.SetActive(active);
    }

    private static RectTransform CreateRect(Transform parent, string name)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        return rt;
    }

    private static RectTransform CreateMaskPanel(Transform parent, string name)
    {
        RectTransform rt = CreateRect(parent, name);
        Image img = rt.gameObject.AddComponent<Image>();
        img.color = MaskColor;
        img.raycastTarget = true;
        return rt;
    }

    private static Image[] CreateBorderEdges(RectTransform parent, float thickness, Color color)
    {
        Image[] edges = new Image[4];
        edges[0] = CreateEdge(parent, "Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -thickness), Vector2.zero, color);
        edges[1] = CreateEdge(parent, "Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, thickness), color);
        edges[2] = CreateEdge(parent, "Left", new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(thickness, 0f), color);
        edges[3] = CreateEdge(parent, "Right", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-thickness, 0f), Vector2.zero, color);
        return edges;
    }

    private static Image CreateEdge(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        Image img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private static void SetRectBounds(RectTransform rt, float left, float bottom, float right, float top)
    {
        if (rt == null) return;
        float w = Mathf.Max(0f, right - left);
        float h = Mathf.Max(0f, top - bottom);
        rt.anchoredPosition = new Vector2((left + right) * 0.5f, (bottom + top) * 0.5f);
        rt.sizeDelta = new Vector2(w, h);
    }
}
