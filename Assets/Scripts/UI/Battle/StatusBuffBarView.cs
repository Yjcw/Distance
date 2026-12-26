using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 双方状态 Buff 胶囊条（9-Slice 圆角胶囊 + 4× 超采样单色线框图标，零直角 Outline、零 Emoji）：
/// 嵌入 StatusIntentBanner 或 ComposerToolbarSlot，鼠标悬浮触发 StatusBuffTooltipView 聊天名片式提示卡。
/// </summary>
public class StatusBuffBarView : MonoBehaviour
{
    private sealed class BuffChipHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public BattleBuffDescriptor Descriptor;
        public StatusBuffTooltipView Tooltip;
        public Image BgImage;
        public Color IdleColor;
        public Color HoverColor;

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (BgImage != null) BgImage.color = HoverColor;
            if (Tooltip != null && Descriptor != null)
                Tooltip.Show(Descriptor, transform as RectTransform);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (BgImage != null) BgImage.color = IdleColor;
            if (Tooltip != null) Tooltip.Hide();
        }

        private void OnDisable()
        {
            if (BgImage != null) BgImage.color = IdleColor;
            if (Tooltip != null) Tooltip.Hide();
        }
    }

    private BattleUISkinSetSO skin;
    private StatusBuffTooltipView tooltipView;
    private readonly List<GameObject> spawnedChips = new List<GameObject>();
    private string lastSignature = string.Empty;

    public static StatusBuffBarView CreateIn(
        Transform parent,
        string objectName,
        StatusBuffTooltipView tooltip,
        TextAnchor alignment,
        BattleUISkinSetSO skinSet = null)
    {
        if (parent == null) return null;
        GameObject go = new GameObject(objectName, typeof(RectTransform));
        go.transform.SetParent(parent, false);

        HorizontalLayoutGroup hlg = go.AddComponent<HorizontalLayoutGroup>();
        hlg.spacing = 6f;
        hlg.childAlignment = alignment;
        hlg.childControlWidth = true;
        hlg.childControlHeight = false;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        StatusBuffBarView bar = go.AddComponent<StatusBuffBarView>();
        bar.tooltipView = tooltip;
        bar.skin = skinSet;
        return bar;
    }

    public void BindTooltip(StatusBuffTooltipView tooltip)
    {
        tooltipView = tooltip;
    }

    public void BindSkin(BattleUISkinSetSO skinSet)
    {
        if (skin == skinSet) return;
        skin = skinSet;
        lastSignature = string.Empty;
    }

    public void Refresh(IReadOnlyList<BattleBuffDescriptor> buffs)
    {
        string sig = BuildSignature(buffs);
        if (sig == lastSignature) return;
        lastSignature = sig;

        ClearChips();
        if (buffs == null || buffs.Count == 0)
        {
            gameObject.SetActive(false);
            return;
        }

        gameObject.SetActive(true);
        Font uiFont = UIFontHelper.ResolveDefaultFont();

        for (int i = 0; i < buffs.Count; i++)
        {
            BattleBuffDescriptor b = buffs[i];
            if (b == null) continue;
            CreateChip(b, uiFont);
        }
    }

    public void Clear()
    {
        lastSignature = string.Empty;
        ClearChips();
        gameObject.SetActive(false);
    }

    private void CreateChip(BattleBuffDescriptor desc, Font uiFont)
    {
        Color accent = desc.IsWarningStyle
            ? new Color(0.863f, 0.149f, 0.149f, 1f)
            : MessageCardStyleSetSO.GetDefaultCardColor(desc.AccentColor);
        Color idleBg = desc.IsWarningStyle
            ? new Color(0.996f, 0.886f, 0.886f, 0.98f)
            : MessageCardStyleSetSO.GetCardLightBg(desc.AccentColor);
        Color hoverBg = desc.IsWarningStyle
            ? new Color(0.996f, 0.816f, 0.816f, 1f)
            : new Color(accent.r, accent.g, accent.b, 0.20f);

        GameObject chip = new GameObject($"BuffChip_{desc.Id}", typeof(RectTransform));
        chip.transform.SetParent(transform, false);
        RectTransform rt = chip.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(0f, 26f);

        Image bg = chip.AddComponent<Image>();
        Sprite pillSprite = skin != null
            ? (skin.capsuleWhiteSprite != null ? skin.capsuleWhiteSprite : skin.statusPillSprite)
            : null;
        if (pillSprite != null)
        {
            bg.sprite = pillSprite;
            bg.type = Image.Type.Sliced;
        }
        else
        {
            Outline border = chip.AddComponent<Outline>();
            border.effectColor = new Color(accent.r, accent.g, accent.b, desc.IsWarningStyle ? 0.45f : 0.35f);
            border.effectDistance = new Vector2(1f, -1f);
        }
        bg.color = idleBg;
        bg.raycastTarget = true;

        HorizontalLayoutGroup hlg = chip.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(9, 9, 3, 3);
        hlg.spacing = 5f;
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        // 单色线框图标（替代 Emoji）
        Sprite iconSprite = skin != null ? skin.GetBuffIcon(desc.IconType) : null;
        if (iconSprite != null)
        {
            GameObject icGo = new GameObject("Icon", typeof(RectTransform));
            icGo.transform.SetParent(chip.transform, false);
            RectTransform icRt = icGo.GetComponent<RectTransform>();
            icRt.sizeDelta = new Vector2(13f, 13f);
            LayoutElement icLe = icGo.AddComponent<LayoutElement>();
            icLe.minWidth = 13f;
            icLe.preferredWidth = 13f;
            icLe.minHeight = 13f;
            icLe.preferredHeight = 13f;
            icLe.flexibleHeight = 0f;
            Image icImg = icGo.AddComponent<Image>();
            icImg.sprite = iconSprite;
            icImg.preserveAspect = true;
            icImg.color = accent;
            icImg.raycastTarget = false;
        }

        GameObject lblGo = new GameObject("Label", typeof(RectTransform));
        lblGo.transform.SetParent(chip.transform, false);
        Text lbl = lblGo.AddComponent<Text>();
        lbl.font = uiFont;
        lbl.fontSize = 12;
        lbl.color = accent;
        lbl.text = desc.BadgeText;
        lbl.alignment = TextAnchor.MiddleCenter;
        lbl.horizontalOverflow = HorizontalWrapMode.Overflow;
        lbl.verticalOverflow = VerticalWrapMode.Overflow;
        lbl.raycastTarget = false;

        BuffChipHover hover = chip.AddComponent<BuffChipHover>();
        hover.Descriptor = desc;
        hover.Tooltip = tooltipView;
        hover.BgImage = bg;
        hover.IdleColor = idleBg;
        hover.HoverColor = hoverBg;

        spawnedChips.Add(chip);
    }

    private void ClearChips()
    {
        for (int i = 0; i < spawnedChips.Count; i++)
        {
            if (spawnedChips[i] != null)
                Destroy(spawnedChips[i]);
        }
        spawnedChips.Clear();
    }

    private static string BuildSignature(IReadOnlyList<BattleBuffDescriptor> buffs)
    {
        if (buffs == null || buffs.Count == 0) return string.Empty;
        System.Text.StringBuilder sb = new System.Text.StringBuilder(64);
        for (int i = 0; i < buffs.Count; i++)
        {
            BattleBuffDescriptor b = buffs[i];
            if (b == null) continue;
            sb.Append(b.Id).Append('|').Append((int)b.IconType).Append('|').Append(b.BadgeText).Append(';');
        }
        return sb.ToString();
    }
}
