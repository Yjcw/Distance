using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 《心距》02-渐隐雨窗 战斗卡面视图（严格按设计稿像素结构构建）：
/// - 暖白奶纸气泡 + 右下微尾 + 浅色粉彩顶栏 + 顶部色条 + 融合来源双点
/// - 悬停平滑浮现每张牌专属羽化雨窗雾影（最高 20% 不透明度）与 15 柱实时声波律动
/// - 正文顺序：思源宋体台词（雨窗层上）→ 细分割线 → 清晰心防/位移数值行 → 底部射程芯片/规则提示与正交状态胶囊
/// - 完整支持 待发送 / 弃置·回池（底虚线）/ 消耗·移出（左斜线）/ 素材 N / 费用不足（顶部淡灰）
/// </summary>
internal sealed class MessageCardRainWindowView
{
    private static readonly Color Paper = new Color32(255, 254, 249, 255);        // #FFFEF9
    private static readonly Color Ink = new Color32(36, 57, 51, 255);             // #243933
    private static readonly Color Muted = new Color32(92, 112, 102, 255);         // #5C7066
    private static readonly Color Divider = new Color32(227, 230, 221, 255);      // #E3E6DD
    private static readonly Color ChipNeutralBg = new Color32(235, 238, 231, 255);// #EBEEE7
    private static readonly Color ChipDisabledBg = new Color32(241, 243, 238, 255);
    private static readonly Color ChipDisabledFg = new Color32(150, 162, 155, 255);
    private static readonly Color ShadowTint = new Color32(35, 53, 47, 255);      // #23352F
    private static readonly Color BuffEmerald = new Color32(5, 134, 96, 255);     // #058660
    private static readonly Color BacklashRed = new Color32(184, 50, 54, 255);    // #B83236
    private static readonly Color LowVeilTint = new Color32(238, 240, 235, 166);

    // 5 色主色 / 色条 / 粉彩顶栏（严格对齐 02-渐隐雨窗）
    private static readonly Color WarmFg = new Color32(164, 74, 36, 255);         // #A44A24
    private static readonly Color WarmTone = new Color32(213, 121, 75, 255);      // #D5794B
    private static readonly Color WarmPastel = new Color32(250, 230, 211, 255);   // #FAE6D3

    private static readonly Color CoolFg = new Color32(34, 108, 97, 255);         // #226C61
    private static readonly Color CoolTone = new Color32(75, 151, 137, 255);      // #4B9789
    private static readonly Color CoolPastel = new Color32(220, 238, 231, 255);   // #DCEEE7

    private static readonly Color InsightFg = new Color32(99, 87, 136, 255);      // #635788
    private static readonly Color InsightTone = new Color32(138, 121, 181, 255);  // #8A79B5
    private static readonly Color InsightPastel = new Color32(236, 230, 245, 255);// #ECE6F5

    private static readonly Color RoseFg = new Color32(168, 50, 84, 255);         // #A83254
    private static readonly Color RoseTone = new Color32(212, 102, 132, 255);     // #D46684
    private static readonly Color RosePastel = new Color32(252, 230, 236, 255);   // #FCE6EC

    private static readonly Color GrayFg = new Color32(88, 100, 94, 255);         // #58645E
    private static readonly Color GrayTone = new Color32(138, 150, 143, 255);     // #8A968F
    private static readonly Color GrayPastel = new Color32(234, 236, 232, 255);   // #EAECE8

    // 5 种状态胶囊色（严格对齐 refine.py state）
    private static readonly Color StateQueued = new Color32(40, 87, 73, 255);     // #285749
    private static readonly Color StateDrop = new Color32(131, 80, 34, 255);      // #835022
    private static readonly Color StateConsume = new Color32(148, 63, 67, 255);   // #943F43
    private static readonly Color StateFuse = new Color32(97, 77, 131, 255);      // #614D83
    private static readonly Color StateLow = new Color32(88, 100, 94, 255);       // #58645E

    private static readonly float[] WaveBaseHeights = { 3, 6, 11, 16, 8, 5, 9, 6, 13, 18, 10, 6, 4, 7, 3 };

    private enum CardPlanState { None, Queued, Drop, Consume, Fuse, LowTokens, Locked }

    // 静态缓存资源，整场零重复加载
    private static bool assetsLoaded;
    private static Sprite sprShadow, sprBodyFill, sprBorder1, sprBorder2, sprHeaderFill, sprTopAccent;
    private static Sprite sprRoundedRect, sprRoundedOutline, sprHatchLeft, sprDashBottom;
    private static Sprite[] sprRainMists;
    private static Sprite icoExpress, icoSpace, icoListen, icoConfide, icoEmpathy;
    private static Sprite icoStar, icoHex, icoSend, icoArchive, icoGone, icoLink, icoLock, icoDot, icoCaretDown;

    private readonly RectTransform root;
    private readonly Image shadowImage;
    private readonly Image bodyFillImage;
    private readonly Image border1Image;
    private readonly Image border2Image;

    // Header
    private readonly Image headerBgImage;
    private readonly Image topAccentImage;
    private readonly Image headerIconImage;
    private readonly Text headerNameText;
    private readonly Image fusionDot0;
    private readonly Image fusionDot1;
    private readonly RectTransform voiceWaveRoot;
    private readonly Image[] voiceBars = new Image[15];
    private readonly Image tokenPillImage;
    private readonly Image tokenHexImage;
    private readonly Text tokenNumText;

    // Quote band + rain mist
    private readonly Image rainMistImage;
    private readonly Text quoteText;

    // Divider & Stats
    private readonly Image dividerImage;
    private readonly Text statLabelText;
    private readonly Text statValueText;
    private readonly Image statStarImage;
    private readonly Text statMoveText;

    // Footer
    private readonly RectTransform rangeGroupRect;
    private readonly HorizontalLayoutGroup rangeGroupHlg;
    private readonly RangeChip[] rangeChips = new RangeChip[7];
    private readonly Text ruleNoteText;
    private readonly GameObject fitHintRoot;
    private readonly Image fitHintStarImage;
    private readonly Text fitHintText;
    private readonly GameObject statePillRoot;
    private readonly Image statePillBgImage;
    private readonly Image statePillIconImage;
    private readonly Text statePillText;

    // State decorations
    private readonly Image consumeHatchImage;
    private readonly Image dropDashImage;
    private readonly Image lowVeilImage;

    // Current frame animation state
    private Color currentFg = WarmFg;
    private Color currentTone = WarmTone;
    private Color currentPastel = WarmPastel;
    private Color idleBorderColor = WarmTone;
    private CardPlanState activeState = CardPlanState.None;
    private bool allowVoiceWave = true;
    private bool hasRainSprite;

    public Image RaycastGraphic => bodyFillImage;
    public RectTransform Root => root;

    private struct RangeChip
    {
        public GameObject root;
        public RectTransform rect;
        public LayoutElement layout;
        public Image bg;
        public Image ring;
        public Image caret;
        public Text label;
    }

    public static bool EnsureAssetsLoaded()
    {
        if (assetsLoaded && sprBodyFill != null) return true;
        const string R = "UI/CardRain/";
        sprShadow = Resources.Load<Sprite>(R + "Card_Shadow");
        sprBodyFill = Resources.Load<Sprite>(R + "Card_BodyFill");
        sprBorder1 = Resources.Load<Sprite>(R + "Card_Border1px");
        sprBorder2 = Resources.Load<Sprite>(R + "Card_Border2px");
        sprHeaderFill = Resources.Load<Sprite>(R + "Card_HeaderFill");
        sprTopAccent = Resources.Load<Sprite>(R + "Card_TopAccent");
        sprRoundedRect = Resources.Load<Sprite>(R + "Card_RoundedRect");
        sprRoundedOutline = Resources.Load<Sprite>(R + "Card_RoundedOutline");
        sprHatchLeft = Resources.Load<Sprite>(R + "Card_HatchLeft");
        sprDashBottom = Resources.Load<Sprite>(R + "Card_DashBottom");

        sprRainMists = new Sprite[5];
        for (int i = 0; i < 5; i++)
            sprRainMists[i] = Resources.Load<Sprite>(R + "RainMist_" + i);

        const string I = R + "Icons/Ico_";
        icoExpress = Resources.Load<Sprite>(I + "Express");
        icoSpace = Resources.Load<Sprite>(I + "Space");
        icoListen = Resources.Load<Sprite>(I + "Listen");
        icoConfide = Resources.Load<Sprite>(I + "Confide");
        icoEmpathy = Resources.Load<Sprite>(I + "Empathy");
        icoStar = Resources.Load<Sprite>(I + "Star");
        icoHex = Resources.Load<Sprite>(I + "Hex");
        icoSend = Resources.Load<Sprite>(I + "Send");
        icoArchive = Resources.Load<Sprite>(I + "Archive");
        icoGone = Resources.Load<Sprite>(I + "Gone");
        icoLink = Resources.Load<Sprite>(I + "Link");
        icoLock = Resources.Load<Sprite>(I + "Lock");
        icoDot = Resources.Load<Sprite>(I + "Dot");
        icoCaretDown = Resources.Load<Sprite>(I + "CaretDown");

        assetsLoaded = sprBodyFill != null;
        return assetsLoaded;
    }

    public MessageCardRainWindowView(RectTransform visualRoot)
    {
        EnsureAssetsLoaded();
        int layer = visualRoot.gameObject.layer;

        // 销毁同名的旧动态副本（防止 EditMode 预览残留）
        Transform existing = visualRoot.Find("RainWindowCardV2");
        if (existing != null)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(existing.gameObject);
            else UnityEngine.Object.DestroyImmediate(existing.gameObject);
        }

        root = CreateRect("RainWindowCardV2", visualRoot, layer);
        Stretch(root, 0, 0, 0, 0);

        // 1. Shadow + Bubble paper fill (raycast target)
        shadowImage = CreateSlicedImage("Shadow", root, sprShadow, new Color(ShadowTint.r, ShadowTint.g, ShadowTint.b, 0.11f), false);
        Stretch(shadowImage.rectTransform, 0, 0, 0, 0);

        bodyFillImage = CreateSlicedImage("BodyFill", root, sprBodyFill, Paper, true);
        Stretch(bodyFillImage.rectTransform, 0, 0, 0, 0);

        // 2. Inner card safe body (exact 242x181 body inside 260x198 sprite margins: L=6, R=12, T=4, B=13)
        RectTransform inner = CreateRect("CardInner", root, layer);
        Stretch(inner, 6, 12, 4, 13);

        // 2a. Header band (top 44px, inset 1px so outer border frames it cleanly)
        RectTransform header = CreateRect("HeaderBand", inner, layer);
        header.anchorMin = new Vector2(0, 1);
        header.anchorMax = new Vector2(1, 1);
        header.pivot = new Vector2(0.5f, 1);
        header.offsetMin = new Vector2(1, -44);
        header.offsetMax = new Vector2(-1, -1);

        headerBgImage = CreateSlicedImage("HeaderBg", header, sprHeaderFill, WarmPastel, false);
        Stretch(headerBgImage.rectTransform, 0, 0, 0, 0);

        topAccentImage = CreateSlicedImage("TopAccent", header, sprTopAccent, WarmTone, false);
        topAccentImage.rectTransform.anchorMin = new Vector2(0, 1);
        topAccentImage.rectTransform.anchorMax = new Vector2(1, 1);
        topAccentImage.rectTransform.pivot = new Vector2(0.5f, 1);
        topAccentImage.rectTransform.offsetMin = new Vector2(17, -2.5f);
        topAccentImage.rectTransform.offsetMax = new Vector2(-17, 0);

        headerIconImage = CreateSimpleImage("HeaderIcon", header, icoExpress, WarmFg);
        headerIconImage.rectTransform.anchorMin = headerIconImage.rectTransform.anchorMax = new Vector2(0, 0.5f);
        headerIconImage.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        headerIconImage.rectTransform.anchoredPosition = new Vector2(22, -1);
        headerIconImage.rectTransform.sizeDelta = new Vector2(18, 18);

        headerNameText = CreateText("HeaderName", header, 18, FontStyle.Bold, TextAnchor.MiddleLeft, WarmFg);
        headerNameText.resizeTextForBestFit = true;
        headerNameText.resizeTextMinSize = 12;
        headerNameText.resizeTextMaxSize = 18;
        headerNameText.horizontalOverflow = HorizontalWrapMode.Wrap;
        headerNameText.verticalOverflow = VerticalWrapMode.Truncate;
        headerNameText.rectTransform.anchorMin = new Vector2(0, 0.5f);
        headerNameText.rectTransform.anchorMax = new Vector2(1, 0.5f);
        headerNameText.rectTransform.pivot = new Vector2(0, 0.5f);
        // 费用标占右侧 55，另留 8 的间距。标题随实际卡宽自适应。
        headerNameText.rectTransform.offsetMax = new Vector2(-63, 13);

        fusionDot0 = CreateSimpleImage("FusionDot0", header, icoDot, WarmTone);
        fusionDot0.rectTransform.anchorMin = fusionDot0.rectTransform.anchorMax = new Vector2(0, 0.5f);
        fusionDot0.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        fusionDot0.rectTransform.anchoredPosition = new Vector2(88, -0.5f);
        fusionDot0.rectTransform.sizeDelta = new Vector2(8, 8);
        fusionDot0.gameObject.SetActive(false);

        fusionDot1 = CreateSimpleImage("FusionDot1", header, icoDot, CoolTone);
        fusionDot1.rectTransform.anchorMin = fusionDot1.rectTransform.anchorMax = new Vector2(0, 0.5f);
        fusionDot1.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        fusionDot1.rectTransform.anchoredPosition = new Vector2(99, -0.5f);
        fusionDot1.rectTransform.sizeDelta = new Vector2(8, 8);
        fusionDot1.gameObject.SetActive(false);

        // 15-bar live voice wave in header (right of fusion dots, left of Token pill)
        voiceWaveRoot = CreateRect("VoiceWave", header, layer);
        voiceWaveRoot.anchorMin = voiceWaveRoot.anchorMax = new Vector2(1, 0.5f);
        voiceWaveRoot.pivot = new Vector2(1, 0.5f);
        voiceWaveRoot.anchoredPosition = new Vector2(-62, -0.5f);
        voiceWaveRoot.sizeDelta = new Vector2(56, 22);
        for (int i = 0; i < 15; i++)
        {
            Image bar = CreateSlicedImage("Bar_" + i, voiceWaveRoot, sprTopAccent, Color.clear, false);
            bar.rectTransform.anchorMin = bar.rectTransform.anchorMax = new Vector2(0, 0.5f);
            bar.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            bar.rectTransform.anchoredPosition = new Vector2(1.5f + i * 3.8f, 0);
            bar.rectTransform.sizeDelta = new Vector2(2f, WaveBaseHeights[i]);
            voiceBars[i] = bar;
        }
        voiceWaveRoot.gameObject.SetActive(false);

        // Right Token pill (44x26, solid fg, white hex + white bold number)
        tokenPillImage = CreateSlicedImage("TokenPill", header, sprRoundedRect, WarmFg, false);
        tokenPillImage.rectTransform.anchorMin = tokenPillImage.rectTransform.anchorMax = new Vector2(1, 0.5f);
        tokenPillImage.rectTransform.pivot = new Vector2(1, 0.5f);
        tokenPillImage.rectTransform.anchoredPosition = new Vector2(-11, -0.5f);
        tokenPillImage.rectTransform.sizeDelta = new Vector2(44, 26);

        tokenHexImage = CreateSimpleImage("TokenHex", tokenPillImage.rectTransform, icoHex, Paper);
        tokenHexImage.rectTransform.anchorMin = tokenHexImage.rectTransform.anchorMax = new Vector2(0, 0.5f);
        tokenHexImage.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        tokenHexImage.rectTransform.anchoredPosition = new Vector2(13, 0);
        tokenHexImage.rectTransform.sizeDelta = new Vector2(13, 13);

        tokenNumText = CreateText("TokenNum", tokenPillImage.rectTransform, 18, FontStyle.Bold, TextAnchor.MiddleCenter, Paper);
        tokenNumText.rectTransform.anchorMin = tokenNumText.rectTransform.anchorMax = new Vector2(1, 0.5f);
        tokenNumText.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        tokenNumText.rectTransform.anchoredPosition = new Vector2(-13, 0);
        tokenNumText.rectTransform.sizeDelta = new Vector2(20, 24);

        // 2b. Quote band (y = -44..-100, height 56px) with per-card feathered RainMist behind Serif Quote
        RectTransform quoteBand = CreateRect("QuoteBand", inner, layer);
        quoteBand.anchorMin = new Vector2(0, 1);
        quoteBand.anchorMax = new Vector2(1, 1);
        quoteBand.pivot = new Vector2(0.5f, 1);
        quoteBand.offsetMin = new Vector2(2, -100);
        quoteBand.offsetMax = new Vector2(-2, -44);

        rainMistImage = CreateSimpleImage("RainMist", quoteBand, sprRainMists != null ? sprRainMists[0] : null, Color.clear);
        rainMistImage.preserveAspect = false;
        Stretch(rainMistImage.rectTransform, 0, 0, 0, 0);

        quoteText = CreateText("QuoteText", quoteBand, 16, FontStyle.Normal, TextAnchor.MiddleLeft, Ink);
        quoteText.resizeTextForBestFit = true;
        quoteText.resizeTextMinSize = 12;
        quoteText.resizeTextMaxSize = 17;
        // 长台词最多排三行，避免末句被截断。
        quoteText.horizontalOverflow = HorizontalWrapMode.Wrap;
        quoteText.verticalOverflow = VerticalWrapMode.Truncate;
        Stretch(quoteText.rectTransform, 13, 13, 2, 2);

        // 2c. Thin horizontal divider (y = -100, 1px)
        dividerImage = CreateSimpleImage("DividerLine", inner, null, Divider);
        dividerImage.rectTransform.anchorMin = new Vector2(0, 1);
        dividerImage.rectTransform.anchorMax = new Vector2(1, 1);
        dividerImage.rectTransform.pivot = new Vector2(0.5f, 1);
        dividerImage.rectTransform.offsetMin = new Vector2(14, -101);
        dividerImage.rectTransform.offsetMax = new Vector2(-14, -100);

        // 2d. Stats Row (y = -101..-137, height 36px)
        RectTransform statsRow = CreateRect("StatsRow", inner, layer);
        statsRow.anchorMin = new Vector2(0, 1);
        statsRow.anchorMax = new Vector2(1, 1);
        statsRow.pivot = new Vector2(0.5f, 1);
        statsRow.offsetMin = new Vector2(14, -137);
        statsRow.offsetMax = new Vector2(-14, -101);

        RectTransform statLeft = CreateRect("StatLeft", statsRow, layer);
        statLeft.anchorMin = new Vector2(0, 0);
        statLeft.anchorMax = new Vector2(0.6f, 1);
        statLeft.offsetMin = Vector2.zero;
        statLeft.offsetMax = Vector2.zero;
        HorizontalLayoutGroup leftHlg = statLeft.gameObject.AddComponent<HorizontalLayoutGroup>();
        leftHlg.childAlignment = TextAnchor.MiddleLeft;
        leftHlg.spacing = 5f;
        leftHlg.childControlWidth = true;
        leftHlg.childControlHeight = false;
        leftHlg.childForceExpandWidth = false;
        leftHlg.childForceExpandHeight = false;

        statLabelText = CreateText("StatLabel", statLeft, 14, FontStyle.Normal, TextAnchor.MiddleLeft, Muted);
        statLabelText.rectTransform.sizeDelta = new Vector2(30, 26);

        statValueText = CreateText("StatValue", statLeft, 22, FontStyle.Bold, TextAnchor.MiddleLeft, Ink);
        statValueText.rectTransform.sizeDelta = new Vector2(36, 28);

        statStarImage = CreateSimpleImage("StatStar", statLeft, icoStar, WarmFg);
        LayoutElement starLe = statStarImage.gameObject.AddComponent<LayoutElement>();
        starLe.preferredWidth = starLe.minWidth = 14f;
        starLe.preferredHeight = starLe.minHeight = 14f;
        statStarImage.rectTransform.sizeDelta = new Vector2(14, 14);
        statStarImage.gameObject.SetActive(false);

        statMoveText = CreateText("StatMove", statsRow, 15, FontStyle.Bold, TextAnchor.MiddleRight, Ink);
        statMoveText.resizeTextForBestFit = true;
        statMoveText.resizeTextMinSize = 12;
        statMoveText.resizeTextMaxSize = 15;
        statMoveText.rectTransform.anchorMin = new Vector2(0.45f, 0);
        statMoveText.rectTransform.anchorMax = new Vector2(1, 1);
        statMoveText.rectTransform.offsetMin = Vector2.zero;
        statMoveText.rectTransform.offsetMax = Vector2.zero;

        // 2e. Footer Row (bottom 38px, inset 12px left/right)
        RectTransform footer = CreateRect("FooterRow", inner, layer);
        footer.anchorMin = new Vector2(0, 0);
        footer.anchorMax = new Vector2(1, 0);
        footer.pivot = new Vector2(0.5f, 0);
        footer.offsetMin = new Vector2(12, 6);
        footer.offsetMax = new Vector2(-12, 40);

        rangeGroupRect = CreateRect("RangeChips", footer, layer);
        rangeGroupRect.anchorMin = new Vector2(0, 0);
        rangeGroupRect.anchorMax = new Vector2(0.65f, 1);
        rangeGroupRect.offsetMin = new Vector2(0, 2);
        rangeGroupRect.offsetMax = new Vector2(0, -2);
        rangeGroupHlg = rangeGroupRect.gameObject.AddComponent<HorizontalLayoutGroup>();
        rangeGroupHlg.childAlignment = TextAnchor.MiddleLeft;
        rangeGroupHlg.spacing = 2f;
        rangeGroupHlg.childControlWidth = false;
        rangeGroupHlg.childControlHeight = false;
        rangeGroupHlg.childForceExpandWidth = false;
        rangeGroupHlg.childForceExpandHeight = false;

        for (int i = 0; i < 7; i++)
        {
            RectTransform chipRt = CreateRect("Chip_" + i, rangeGroupRect, layer);
            chipRt.sizeDelta = new Vector2(18, 19);
            LayoutElement le = chipRt.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = 18;
            le.preferredHeight = 19;

            Image bg = CreateSlicedImage("Bg", chipRt, sprRoundedRect, ChipNeutralBg, false);
            bg.pixelsPerUnitMultiplier = 1.4f;
            Stretch(bg.rectTransform, 0, 0, 0, 0);

            Image ring = CreateSlicedImage("Ring", chipRt, sprRoundedOutline, Ink, false);
            ring.pixelsPerUnitMultiplier = 1.4f;
            Stretch(ring.rectTransform, -0.5f, -0.5f, -0.5f, -0.5f);
            ring.gameObject.SetActive(false);

            Image caret = CreateSimpleImage("Caret", chipRt, icoCaretDown, Ink);
            caret.rectTransform.anchorMin = caret.rectTransform.anchorMax = new Vector2(0.5f, 1);
            caret.rectTransform.pivot = new Vector2(0.5f, 0);
            caret.rectTransform.anchoredPosition = new Vector2(0, 1.5f);
            caret.rectTransform.sizeDelta = new Vector2(8, 5);
            caret.gameObject.SetActive(false);

            Text lbl = CreateText("Num", chipRt, 13, FontStyle.Bold, TextAnchor.MiddleCenter, Ink);
            lbl.text = i.ToString();
            Stretch(lbl.rectTransform, 0, 0, 0, 0);

            rangeChips[i] = new RangeChip
            {
                root = chipRt.gameObject,
                rect = chipRt,
                layout = le,
                bg = bg,
                ring = ring,
                caret = caret,
                label = lbl
            };
        }

        ruleNoteText = CreateText("RuleNote", footer, 13, FontStyle.Normal, TextAnchor.MiddleLeft, Muted);
        ruleNoteText.resizeTextForBestFit = true;
        ruleNoteText.resizeTextMinSize = 11;
        ruleNoteText.resizeTextMaxSize = 13;
        ruleNoteText.rectTransform.anchorMin = new Vector2(0, 0);
        ruleNoteText.rectTransform.anchorMax = new Vector2(0.58f, 1);
        ruleNoteText.rectTransform.offsetMin = new Vector2(2, 0);
        ruleNoteText.rectTransform.offsetMax = Vector2.zero;
        ruleNoteText.gameObject.SetActive(false);

        // Right borderless FitHintRow (idle/hover)
        RectTransform fitRt = CreateRect("FitHintRow", footer, layer);
        fitRt.anchorMin = new Vector2(0.42f, 0);
        fitRt.anchorMax = new Vector2(1, 1);
        fitRt.offsetMin = Vector2.zero;
        fitRt.offsetMax = new Vector2(-1, 0);
        HorizontalLayoutGroup fitHlg = fitRt.gameObject.AddComponent<HorizontalLayoutGroup>();
        fitHlg.childAlignment = TextAnchor.MiddleRight;
        fitHlg.spacing = 4f;
        fitHlg.childControlWidth = true;
        fitHlg.childControlHeight = false;
        fitHlg.childForceExpandWidth = false;
        fitHlg.childForceExpandHeight = false;
        fitHintRoot = fitRt.gameObject;

        fitHintStarImage = CreateSimpleImage("FitStar", fitRt, icoStar, WarmFg);
        LayoutElement fStarLe = fitHintStarImage.gameObject.AddComponent<LayoutElement>();
        fStarLe.preferredWidth = fStarLe.minWidth = 13f;
        fStarLe.preferredHeight = fStarLe.minHeight = 13f;
        fitHintStarImage.rectTransform.sizeDelta = new Vector2(13, 13);

        fitHintText = CreateText("FitText", fitRt, 13, FontStyle.Bold, TextAnchor.MiddleRight, WarmFg);
        fitHintText.rectTransform.sizeDelta = new Vector2(72, 22);

        // Right solid StatePill (active queued / drop / consume / fuse / low / locked)
        RectTransform pillRt = CreateRect("StatePill", footer, layer);
        pillRt.anchorMin = pillRt.anchorMax = new Vector2(1, 0.5f);
        pillRt.pivot = new Vector2(1, 0.5f);
        pillRt.anchoredPosition = new Vector2(2, 0);
        pillRt.sizeDelta = new Vector2(96, 26);
        statePillRoot = pillRt.gameObject;

        statePillBgImage = pillRt.gameObject.AddComponent<Image>();
        statePillBgImage.sprite = sprRoundedRect;
        statePillBgImage.type = Image.Type.Sliced;
        statePillBgImage.color = StateQueued;
        statePillBgImage.raycastTarget = false;

        HorizontalLayoutGroup pillHlg = pillRt.gameObject.AddComponent<HorizontalLayoutGroup>();
        pillHlg.childAlignment = TextAnchor.MiddleCenter;
        pillHlg.padding = new RectOffset(8, 9, 2, 2);
        pillHlg.spacing = 5f;
        pillHlg.childControlWidth = true;
        pillHlg.childControlHeight = false;
        pillHlg.childForceExpandWidth = false;
        pillHlg.childForceExpandHeight = false;
        ContentSizeFitter pillCsf = pillRt.gameObject.AddComponent<ContentSizeFitter>();
        pillCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        pillCsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

        statePillIconImage = CreateSimpleImage("PillIcon", pillRt, icoSend, Paper);
        LayoutElement pIcoLe = statePillIconImage.gameObject.AddComponent<LayoutElement>();
        pIcoLe.preferredWidth = pIcoLe.minWidth = 13f;
        pIcoLe.preferredHeight = pIcoLe.minHeight = 13f;
        statePillIconImage.rectTransform.sizeDelta = new Vector2(13, 13);

        statePillText = CreateText("PillText", pillRt, 13, FontStyle.Bold, TextAnchor.MiddleLeft, Paper);
        statePillText.rectTransform.sizeDelta = new Vector2(68, 20);
        statePillRoot.SetActive(false);

        // 2f. State decorations (left hatch for consume, bottom dashes for drop, upper veil for low/locked)
        consumeHatchImage = CreateSimpleImage("ConsumeHatch", inner, sprHatchLeft, StateConsume);
        consumeHatchImage.rectTransform.anchorMin = consumeHatchImage.rectTransform.anchorMax = new Vector2(0, 1);
        consumeHatchImage.rectTransform.pivot = new Vector2(0, 1);
        consumeHatchImage.rectTransform.anchoredPosition = new Vector2(4, -44);
        consumeHatchImage.rectTransform.sizeDelta = new Vector2(14, 52);
        consumeHatchImage.gameObject.SetActive(false);

        dropDashImage = CreateSimpleImage("DropDash", inner, sprDashBottom, StateDrop);
        dropDashImage.preserveAspect = false;
        dropDashImage.rectTransform.anchorMin = new Vector2(0, 0);
        dropDashImage.rectTransform.anchorMax = new Vector2(1, 0);
        dropDashImage.rectTransform.pivot = new Vector2(0.5f, 0);
        dropDashImage.rectTransform.offsetMin = new Vector2(6, 2);
        dropDashImage.rectTransform.offsetMax = new Vector2(-10, 5);
        dropDashImage.gameObject.SetActive(false);

        lowVeilImage = CreateSlicedImage("LowTokensVeil", inner, sprHeaderFill, LowVeilTint, false);
        lowVeilImage.rectTransform.anchorMin = new Vector2(0, 1);
        lowVeilImage.rectTransform.anchorMax = new Vector2(1, 1);
        lowVeilImage.rectTransform.pivot = new Vector2(0.5f, 1);
        lowVeilImage.rectTransform.offsetMin = new Vector2(1, -137);
        lowVeilImage.rectTransform.offsetMax = new Vector2(-1, -1);
        lowVeilImage.gameObject.SetActive(false);

        // 3. Outer borders on top of header/content so corners and tail are razor-clean
        border1Image = CreateSlicedImage("Border1px", root, sprBorder1, WarmTone, false);
        Stretch(border1Image.rectTransform, 0, 0, 0, 0);

        border2Image = CreateSlicedImage("Border2px", root, sprBorder2, Color.clear, false);
        Stretch(border2Image.rectTransform, 0, 0, 0, 0);
    }

    public void Render(
        MessageInstance instance,
        DistanceFitState fitState,
        MessageCardVisualState visualState,
        int currentDistance,
        int maxDistance,
        int currentBarrier,
        int queueOrder,
        string planMark,
        bool canAfford,
        MessageCardDynamicContext dynamicContext,
        MessageCardStyleSetSO styleSet,
        string quoteLine,
        Font uiFont,
        Font narrativeFont,
        float hoverU,
        bool compact = false)
    {
        if (instance == null || instance.Data == null) return;
        MessageSO data = instance.Data;
        if (uiFont == null) uiFont = UIFontHelper.ResolveDefaultFont();
        if (narrativeFont == null) narrativeFont = UIFontHelper.ResolveNarrativeFont();

        ResolvePalette(data.color, out currentFg, out currentTone, out currentPastel);
        idleBorderColor = Color.Lerp(currentTone, Paper, 0.65f);

        bool isLocked = fitState == DistanceFitState.Locked || visualState == MessageCardVisualState.Locked;
        bool isSweet = !isLocked && (fitState == DistanceFitState.SweetSpot || visualState == MessageCardVisualState.SweetSpot);
        bool isBacklash = !isLocked && (fitState == DistanceFitState.Backlash || visualState == MessageCardVisualState.Backlash);
        bool isTruthReady = !isLocked && data.color == CardColor.Rose;

        activeState = ResolvePlanState(queueOrder, planMark, isLocked, canAfford);

        // 1. Header
        headerBgImage.color = currentPastel;
        topAccentImage.color = currentTone;

        Sprite roleIcon = ResolveCardIcon(data, styleSet);
        headerIconImage.gameObject.SetActive(roleIcon != null);
        if (roleIcon != null)
        {
            headerIconImage.sprite = roleIcon;
            headerIconImage.color = currentFg;
        }

        string cardTitle = TrimName(data.displayName, 6);
        headerNameText.font = uiFont;
        headerNameText.text = cardTitle;
        headerNameText.color = currentFg;
        headerNameText.rectTransform.offsetMin = new Vector2(roleIcon != null ? 38f : 14f, -15f);

        // Fusion source double dots (Confide = 2 warm, Listen = 2 cool, Empathy = 1 cool + 1 warm)
        bool showDots = data.fusionRole == FusionRole.Listen || data.fusionRole == FusionRole.Confide || data.fusionRole == FusionRole.Empathy;
        fusionDot0.gameObject.SetActive(showDots);
        fusionDot1.gameObject.SetActive(showDots);
        if (showDots)
        {
            float nameWidth = Mathf.Clamp(cardTitle.Length * 18.5f, 34f, 84f);
            float dotStart = (roleIcon != null ? 38f : 14f) + nameWidth + 10f;
            fusionDot0.rectTransform.anchoredPosition = new Vector2(dotStart, -0.5f);
            fusionDot1.rectTransform.anchoredPosition = new Vector2(dotStart + 11f, -0.5f);
            fusionDot0.color = data.fusionRole == FusionRole.Confide ? WarmTone : CoolTone;
            fusionDot1.color = data.fusionRole == FusionRole.Listen ? CoolTone : WarmTone;
        }
        allowVoiceWave = compact ? !showDots && cardTitle.Length <= 2 : cardTitle.Length <= 3;

        tokenPillImage.color = currentFg;
        tokenHexImage.color = Paper;
        tokenNumText.font = uiFont;
        tokenNumText.text = data.tokenCost.ToString();
        tokenNumText.color = Paper;

        // 2. Per-card rain mist & serif quote
        int rainIdx = ResolveRainCropIndex(data);
        Sprite rainSpr = (sprRainMists != null && rainIdx >= 0 && rainIdx < sprRainMists.Length) ? sprRainMists[rainIdx] : null;
        hasRainSprite = rainSpr != null;
        if (hasRainSprite) rainMistImage.sprite = rainSpr;

        quoteText.font = narrativeFont;
        quoteText.text = string.IsNullOrEmpty(quoteLine) ? data.displayName : quoteLine;
        quoteText.lineSpacing = quoteText.text.Length > 22 ? 0.88f : 1.02f;
        quoteText.resizeTextMinSize = quoteText.text.Length > 36 ? 11 : 12;
        quoteText.color = isLocked ? Muted : Ink;

        // 3. Stats Row
        RenderStatsRow(data, fitState, isSweet, isBacklash, isLocked, isTruthReady, currentBarrier, dynamicContext, uiFont);

        // 4. Footer Row (Range chips / Rule note + Fit hint / Active state pill)
        RenderFooterRow(data, isSweet, isBacklash, isLocked, isTruthReady, currentDistance, maxDistance, currentBarrier, queueOrder, planMark, uiFont, compact);

        // 5. State decorations & borders
        consumeHatchImage.gameObject.SetActive(activeState == CardPlanState.Consume);
        dropDashImage.gameObject.SetActive(activeState == CardPlanState.Drop);
        lowVeilImage.gameObject.SetActive(activeState == CardPlanState.LowTokens || activeState == CardPlanState.Locked);

        ApplyHoverAndBorder(hoverU, 0f);
    }

    public void ApplyHoverAndBorder(float hoverU, float wavePhaseTime)
    {
        float u = Mathf.Clamp01(hoverU);
        bool isActiveMarked = activeState == CardPlanState.Queued || activeState == CardPlanState.Drop
            || activeState == CardPlanState.Consume || activeState == CardPlanState.Fuse;
        bool isDimmed = activeState == CardPlanState.LowTokens || activeState == CardPlanState.Locked;

        // Shadow lift
        float liftStrength = activeState == CardPlanState.Queued ? Mathf.Max(u, 0.85f) : u;
        shadowImage.color = new Color(ShadowTint.r, ShadowTint.g, ShadowTint.b, Mathf.Lerp(0.10f, 0.24f, liftStrength));

        // Borders
        if (isActiveMarked)
        {
            Color stateCol = GetStateColor(activeState);
            border1Image.enabled = false;
            border2Image.enabled = true;
            border2Image.color = stateCol;
        }
        else if (isDimmed)
        {
            border1Image.enabled = true;
            border1Image.color = Color.Lerp(GrayTone, Paper, 0.55f);
            border2Image.enabled = false;
        }
        else
        {
            border1Image.enabled = true;
            border1Image.color = Color.Lerp(idleBorderColor, currentTone, u);
            bool showThick = u > 0.01f;
            border2Image.enabled = showThick;
            if (showThick)
                border2Image.color = new Color(currentTone.r, currentTone.g, currentTone.b, u);
        }

        // Rain window mist (max 20% opacity on hover, suppressed when locked/low)
        float rainAlpha = (hasRainSprite && !isDimmed) ? u * 0.20f : 0f;
        rainMistImage.color = new Color(1f, 1f, 1f, rainAlpha);

        // 15-bar animated voice wave on hover
        bool showWave = allowVoiceWave && !isDimmed && u > 0.01f;
        if (voiceWaveRoot.gameObject.activeSelf != showWave)
            voiceWaveRoot.gameObject.SetActive(showWave);
        if (showWave)
        {
            Color barCol = Color.Lerp(currentPastel, currentFg, u * 0.81f);
            barCol.a = u;
            for (int i = 0; i < voiceBars.Length; i++)
            {
                float h = WaveBaseHeights[i] * (0.86f + 0.14f * Mathf.Sin(i * 0.8f + Mathf.PI * u * 1.8f + wavePhaseTime * 3.0f));
                voiceBars[i].rectTransform.sizeDelta = new Vector2(2f, Mathf.Max(2f, h));
                voiceBars[i].color = barCol;
            }
        }
    }

    private void RenderStatsRow(
        MessageSO data,
        DistanceFitState fitState,
        bool isSweet,
        bool isBacklash,
        bool isLocked,
        bool isTruthReady,
        int currentBarrier,
        MessageCardDynamicContext ctx,
        Font uiFont)
    {
        statLabelText.font = uiFont;
        statValueText.font = uiFont;
        statMoveText.font = uiFont;

        if (data.color == CardColor.Rose)
        {
            statLabelText.text = "真心";
            statLabelText.color = Muted;
            statValueText.fontSize = 16;
            statValueText.text = isLocked ? "未解锁" : "达成理解";
            statValueText.color = isLocked ? Muted : currentFg;
            statStarImage.gameObject.SetActive(isTruthReady);
            statStarImage.color = currentFg;
            statMoveText.text = isLocked && currentBarrier > 0 ? "需心防归零" : "零距发送";
            statMoveText.color = isLocked ? Muted : Ink;
            return;
        }

        if (data.color == CardColor.Gray)
        {
            statLabelText.text = ctx.BonusBarrierDelta < 0 ? "破防" : "杂讯";
            statLabelText.color = Muted;
            statValueText.fontSize = ctx.BonusBarrierDelta < 0 ? 22 : 16;
            statValueText.text = ctx.BonusBarrierDelta < 0 ? $"−{-ctx.BonusBarrierDelta}" : "清除";
            statValueText.color = ctx.BonusBarrierDelta < 0 ? currentFg : Muted;
            statStarImage.gameObject.SetActive(false);
            statMoveText.text = ctx.AbsorbGrayNoiseActive ? "可被吞噬" : "弃置移出";
            statMoveText.color = Muted;
            return;
        }

        var activeEffects = isLocked ? data.normalEffects : data.GetEffectsFor(fitState);
        if (fitState == DistanceFitState.Normal && (activeEffects == null || activeEffects.Count == 0))
            activeEffects = data.sweetSpotEffects;

        bool hasBarrier = HasEffect(activeEffects, SessionEffectType.ModifyBarrier) || (!isLocked && ctx.BonusBarrierDelta != 0);
        int barrierDelta = SumEffect(activeEffects, SessionEffectType.ModifyBarrier) + (isLocked ? 0 : ctx.BonusBarrierDelta);
        int baseBarrier = SumEffect(data.normalEffects, SessionEffectType.ModifyBarrier);

        bool hasDist = HasEffect(activeEffects, SessionEffectType.ModifyDistance) || (!isLocked && ctx.BonusDistanceDelta != 0);
        int distDelta = SumEffect(activeEffects, SessionEffectType.ModifyDistance) + (isLocked ? 0 : ctx.BonusDistanceDelta);

        if (hasBarrier)
        {
            statLabelText.text = "心防";
            statLabelText.color = Muted;
            statValueText.fontSize = 22;
            statValueText.text = barrierDelta < 0 ? $"−{-barrierDelta}" : barrierDelta > 0 ? $"+{barrierDelta}" : "0";
            if (isLocked) statValueText.color = Muted;
            else if (barrierDelta > 0 || isBacklash) statValueText.color = BacklashRed;
            else if (isSweet) statValueText.color = currentFg;
            else if (barrierDelta < baseBarrier) statValueText.color = BuffEmerald;
            else statValueText.color = Ink;
            statStarImage.gameObject.SetActive(isSweet && barrierDelta < 0);
            statStarImage.color = currentFg;
        }
        else
        {
            string altLabel, altVal;
            ResolveSecondaryStat(activeEffects, ctx, out altLabel, out altVal);
            statLabelText.text = altLabel;
            statLabelText.color = Muted;
            statValueText.fontSize = 17;
            statValueText.text = altVal;
            statValueText.color = isLocked ? Muted : (isSweet ? currentFg : Ink);
            statStarImage.gameObject.SetActive(isSweet);
            statStarImage.color = currentFg;
        }

        // Right movement / secondary action
        if (HasEffect(activeEffects, SessionEffectType.SetDistanceToMax))
        {
            statMoveText.text = "退至最远 →";
            statMoveText.color = BacklashRed;
        }
        else if (data.fusionRole == FusionRole.Empathy && distDelta == 0)
        {
            statMoveText.text = "停留 · 可选";
            statMoveText.color = isLocked ? Muted : Ink;
        }
        else if (hasDist && distDelta != 0)
        {
            statMoveText.text = distDelta < 0 ? $"← 靠近 {-distDelta}" : $"退远 {distDelta} →";
            statMoveText.color = isLocked ? Muted : (isBacklash && distDelta > 0 ? BacklashRed : Ink);
        }
        else
        {
            statMoveText.text = FormatSecondaryRight(activeEffects, ctx);
            statMoveText.color = isLocked ? Muted : Ink;
        }
    }

    private void RenderFooterRow(
        MessageSO data,
        bool isSweet,
        bool isBacklash,
        bool isLocked,
        bool isTruthReady,
        int currentDistance,
        int maxDistance,
        int currentBarrier,
        int queueOrder,
        string planMark,
        Font uiFont,
        bool compact)
    {
        bool hasStatePill = activeState != CardPlanState.None;
        bool widePill = activeState == CardPlanState.Drop || activeState == CardPlanState.Consume;

        // Left: Range chips vs Rule note
        bool showRangeChips = HasVisibleRangeZone(data);
        rangeGroupRect.gameObject.SetActive(showRangeChips);
        ruleNoteText.gameObject.SetActive(!showRangeChips);

        if (showRangeChips)
        {
            // 留出右侧提示空间，终章同时显示 0 到 6 七个距离格。
            float chipW = compact ? (maxDistance >= 6 ? 14f : 16f) : (widePill ? 16.5f : 18f);
            rangeGroupHlg.spacing = compact ? 1f : (widePill ? 1.5f : 2f);

            for (int d = 0; d < rangeChips.Length; d++)
            {
                bool active = d <= maxDistance;
                rangeChips[d].root.SetActive(active);
                if (!active) continue;

                rangeChips[d].rect.sizeDelta = new Vector2(chipW, 19f);
                rangeChips[d].layout.preferredWidth = chipW;

                bool isCurr = d == currentDistance;
                bool playable = data.playableZone.Matches(d, maxDistance) && !(data.requiresZeroBarrier && currentBarrier > 0 && d == 0);
                bool sweetAtD = playable && (data.sweetSpotZone.Matches(d, maxDistance) || (data.color == CardColor.Rose && d == 0));
                bool backlashAtD = playable && data.backlashZone.Matches(d, maxDistance);

                Color bgCol, fgCol;
                if (sweetAtD) { bgCol = currentFg; fgCol = Paper; }
                else if (backlashAtD) { bgCol = BacklashRed; fgCol = Paper; }
                else if (playable) { bgCol = ChipNeutralBg; fgCol = Ink; }
                else { bgCol = ChipDisabledBg; fgCol = ChipDisabledFg; }

                rangeChips[d].bg.color = bgCol;
                rangeChips[d].label.font = uiFont;
                rangeChips[d].label.text = d.ToString();
                rangeChips[d].label.fontStyle = sweetAtD ? FontStyle.Bold : FontStyle.Normal;
                rangeChips[d].label.color = fgCol;
                rangeChips[d].ring.gameObject.SetActive(isCurr);
                rangeChips[d].caret.gameObject.SetActive(isCurr);
            }
        }
        else
        {
            ruleNoteText.font = uiFont;
            ruleNoteText.color = Muted;
            if (data.color == CardColor.Gray) ruleNoteText.text = "不可发送";
            else if (data.fusionRole == FusionRole.Listen) ruleNoteText.text = "消耗余牌 1 张";
            else if (data.fusionRole == FusionRole.Empathy) ruleNoteText.text = "方向可调";
            else if (data.exhaustOnSend) ruleNoteText.text = "发送后移出";
            else if (!string.IsNullOrEmpty(data.effectSummary)) ruleNoteText.text = TrimNote(data.effectSummary, 10);
            else ruleNoteText.text = "全距离可用";
        }

        // Right: StatePill OR FitHintRow
        statePillRoot.SetActive(hasStatePill);
        if (hasStatePill)
        {
            fitHintRoot.SetActive(false);
            Sprite pIcon;
            string pLabel;
            Color pBg = GetStateColor(activeState);
            switch (activeState)
            {
                case CardPlanState.Queued:
                    pIcon = icoSend;
                    pLabel = compact ? $"{queueOrder} 待发" : $"{queueOrder}  待发送";
                    break;
                case CardPlanState.Drop:
                    pIcon = icoArchive;
                    pLabel = data.color == CardColor.Gray ? "弃置 · 移出" : compact ? "回池" : "弃置 · 回池";
                    break;
                case CardPlanState.Consume:
                    pIcon = icoGone;
                    pLabel = compact ? "移出" : "消耗 · 移出";
                    break;
                case CardPlanState.Fuse:
                    pIcon = icoLink;
                    pLabel = (!string.IsNullOrEmpty(planMark) && planMark.StartsWith("素材")) ? planMark : "素材";
                    break;
                case CardPlanState.LowTokens:
                    pIcon = icoLock;
                    pLabel = "费用不足";
                    break;
                default:
                    pIcon = icoLock;
                    pLabel = (data.requiresZeroBarrier && currentBarrier > 0) ? "心防未破" : "暂不可发";
                    break;
            }
            statePillBgImage.color = pBg;
            statePillIconImage.gameObject.SetActive(pIcon != null && (!compact || pLabel.Length <= 3));
            if (pIcon != null)
            {
                statePillIconImage.sprite = pIcon;
                statePillIconImage.color = Paper;
            }
            statePillText.font = uiFont;
            statePillText.text = pLabel;
            statePillText.color = Paper;
            return;
        }

        // Idle / Hover borderless fit hint
        string hintText = null;
        bool showHintStar = false;
        Color hintColor = currentFg;

        if (isSweet)
        {
            hintText = "最佳契合";
            showHintStar = true;
            hintColor = currentFg;
        }
        else if (isTruthReady)
        {
            hintText = "真心就绪";
            showHintStar = true;
            hintColor = currentFg;
        }
        else if (isBacklash)
        {
            hintText = "越界反噬";
            hintColor = BacklashRed;
        }
        else if (data.sweetSpotZone.kind != DistanceRuleKind.None)
        {
            int sweetBreak = -SumEffect(data.sweetSpotEffects, SessionEffectType.ModifyBarrier);
            int normalBreak = -SumEffect(data.normalEffects, SessionEffectType.ModifyBarrier);
            if (sweetBreak > 0 && sweetBreak >= normalBreak)
            {
                int singleDist = FindSingleSweetDistance(data.sweetSpotZone, maxDistance);
                hintText = singleDist >= 0 ? $"距{singleDist} 破防{sweetBreak}" : $"契合破防 {sweetBreak}";
                hintColor = currentFg;
            }
        }

        bool hasHint = !string.IsNullOrEmpty(hintText);
        fitHintRoot.SetActive(hasHint);
        if (hasHint)
        {
            fitHintStarImage.gameObject.SetActive(!compact && showHintStar && icoStar != null);
            fitHintStarImage.color = hintColor;
            fitHintText.font = uiFont;
            fitHintText.text = hintText;
            fitHintText.color = hintColor;
            fitHintText.fontStyle = showHintStar || hintText.StartsWith("距 ") ? FontStyle.Bold : FontStyle.Normal;
        }
    }

    private static CardPlanState ResolvePlanState(int queueOrder, string planMark, bool isLocked, bool canAfford)
    {
        if (queueOrder > 0) return CardPlanState.Queued;
        if (!string.IsNullOrEmpty(planMark))
        {
            if (planMark.Contains("弃")) return CardPlanState.Drop;
            if (planMark.Contains("移出") || planMark.Contains("消耗")) return CardPlanState.Consume;
            if (planMark.Contains("融合") || planMark.Contains("素材")) return CardPlanState.Fuse;
        }
        if (isLocked) return CardPlanState.Locked;
        if (!canAfford) return CardPlanState.LowTokens;
        return CardPlanState.None;
    }

    private static Color GetStateColor(CardPlanState state)
    {
        switch (state)
        {
            case CardPlanState.Queued: return StateQueued;
            case CardPlanState.Drop: return StateDrop;
            case CardPlanState.Consume: return StateConsume;
            case CardPlanState.Fuse: return StateFuse;
            default: return StateLow;
        }
    }

    private static void ResolvePalette(CardColor color, out Color fg, out Color tone, out Color pastel)
    {
        switch (color)
        {
            case CardColor.Warm: fg = WarmFg; tone = WarmTone; pastel = WarmPastel; return;
            case CardColor.Cool: fg = CoolFg; tone = CoolTone; pastel = CoolPastel; return;
            case CardColor.Insight: fg = InsightFg; tone = InsightTone; pastel = InsightPastel; return;
            case CardColor.Rose: fg = RoseFg; tone = RoseTone; pastel = RosePastel; return;
            default: fg = GrayFg; tone = GrayTone; pastel = GrayPastel; return;
        }
    }

    private static Sprite ResolveCardIcon(MessageSO data, MessageCardStyleSetSO styleSet)
    {
        switch (data.fusionRole)
        {
            case FusionRole.Express: return icoExpress;
            case FusionRole.Space: return icoSpace;
            case FusionRole.Listen: return icoListen;
            case FusionRole.Confide: return icoConfide;
            case FusionRole.Empathy: return icoEmpathy;
        }
        if (data.icon != null) return data.icon;
        if (styleSet != null) return styleSet.GetCardColorIcon(data.color);
        return data.color == CardColor.Cool ? icoSpace : data.color == CardColor.Insight ? icoEmpathy : icoExpress;
    }

    private static int ResolveRainCropIndex(MessageSO data)
    {
        switch (data.fusionRole)
        {
            case FusionRole.Express: return 0;
            case FusionRole.Space: return 1;
            case FusionRole.Listen: return 2;
            case FusionRole.Confide: return 3;
            case FusionRole.Empathy: return 4;
        }
        switch (data.color)
        {
            case CardColor.Warm: return 0;
            case CardColor.Cool: return 1;
            case CardColor.Insight: return 2;
            case CardColor.Rose: return 3;
            default: return 4;
        }
    }

    private static bool HasVisibleRangeZone(MessageSO data)
    {
        if (data.fusionRole == FusionRole.Listen || data.fusionRole == FusionRole.Empathy) return false;
        if (data.sweetSpotZone.kind != DistanceRuleKind.None || data.backlashZone.kind != DistanceRuleKind.None) return true;
        return data.playableZone.kind != DistanceRuleKind.Any && data.playableZone.kind != DistanceRuleKind.None;
    }

    private static int FindSingleSweetDistance(DistanceRule zone, int maxDistance)
    {
        int found = -1;
        for (int d = 0; d <= maxDistance; d++)
        {
            if (zone.Matches(d, maxDistance))
            {
                if (found >= 0) return -1;
                found = d;
            }
        }
        return found;
    }

    private static bool HasEffect(List<SessionEffect> list, SessionEffectType type)
    {
        if (list == null) return false;
        for (int i = 0; i < list.Count; i++)
            if (list[i] != null && list[i].type == type) return true;
        return false;
    }

    private static int SumEffect(List<SessionEffect> list, SessionEffectType type)
    {
        if (list == null) return 0;
        int sum = 0;
        for (int i = 0; i < list.Count; i++)
            if (list[i] != null && list[i].type == type) sum += list[i].amount;
        return sum;
    }

    private static void ResolveSecondaryStat(List<SessionEffect> list, MessageCardDynamicContext ctx, out string label, out string val)
    {
        int tokens = SumEffect(list, SessionEffectType.ModifyTokens) + ctx.BonusTokensDelta;
        if (tokens != 0) { label = "余费"; val = tokens > 0 ? $"+{tokens}T" : $"{tokens}T"; return; }
        int stab = SumEffect(list, SessionEffectType.ModifyStability) + ctx.BonusStabilityDelta;
        if (stab != 0) { label = "稳态"; val = stab > 0 ? $"+{stab}" : $"{stab}"; return; }
        int draw = SumEffect(list, SessionEffectType.DrawMessages);
        if (draw > 0) { label = "抽牌"; val = $"+{draw}"; return; }
        if (HasEffect(list, SessionEffectType.GrantNextPacketShield)) { label = "护盾"; val = "免反噬"; return; }
        label = "效果";
        val = "特殊";
    }

    private static string FormatSecondaryRight(List<SessionEffect> list, MessageCardDynamicContext ctx)
    {
        int tokens = SumEffect(list, SessionEffectType.ModifyTokens) + ctx.BonusTokensDelta;
        if (tokens > 0) return $"回 +{tokens}T";
        int draw = SumEffect(list, SessionEffectType.DrawMessages);
        if (draw > 0) return $"抽 +{draw}";
        int nextDraw = SumEffect(list, SessionEffectType.ModifyNextTurnDraw);
        if (nextDraw > 0) return $"下轮抽 +{nextDraw}";
        int stab = SumEffect(list, SessionEffectType.ModifyStability) + ctx.BonusStabilityDelta;
        if (stab > 0) return $"稳态 +{stab}";
        if (HasEffect(list, SessionEffectType.GrantNextPacketShield)) return "下条免反噬";
        return "停留";
    }

    private static string TrimName(string name, int maxChars)
    {
        if (string.IsNullOrEmpty(name)) return string.Empty;
        int dot = name.IndexOf('·');
        if (dot > 0) name = name.Substring(0, dot).Trim();
        return name.Length > maxChars ? name.Substring(0, maxChars) : name;
    }

    private static string TrimNote(string text, int maxChars)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        return text.Length > maxChars ? text.Substring(0, maxChars) + "…" : text;
    }

    private static RectTransform CreateRect(string name, Transform parent, int layer)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = layer;
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static void Stretch(RectTransform rt, float left, float right, float top, float bottom)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
    }

    private static Image CreateSlicedImage(string name, Transform parent, Sprite sprite, Color color, bool raycast)
    {
        RectTransform rt = CreateRect(name, parent, parent.gameObject.layer);
        Image img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.type = sprite != null ? Image.Type.Sliced : Image.Type.Simple;
        img.color = color;
        img.raycastTarget = raycast;
        return img;
    }

    private static Image CreateSimpleImage(string name, Transform parent, Sprite sprite, Color color)
    {
        RectTransform rt = CreateRect(name, parent, parent.gameObject.layer);
        Image img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.type = Image.Type.Simple;
        img.preserveAspect = true;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private static Text CreateText(string name, Transform parent, int size, FontStyle style, TextAnchor align, Color color)
    {
        RectTransform rt = CreateRect(name, parent, parent.gameObject.layer);
        Text t = rt.gameObject.AddComponent<Text>();
        t.font = UIFontHelper.ResolveDefaultFont();
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = align;
        t.color = color;
        t.raycastTarget = false;
        t.supportRichText = false;
        return t;
    }
}
