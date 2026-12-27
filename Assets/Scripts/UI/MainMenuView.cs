using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 《心距 · DISTANCE》雨中主菜单封面（严格还原 demo/心距_主界面预览_04_雨中菜单）：
/// - 全屏 1672×941 雨夜街角油画底图（cover 59% 53% 精准对齐）+ 左侧阅读渐暗遮罩；
/// - 零 GC 程序化街角多层次斜雨、屋檐/树叶滴水弹道、路面水洼涟漪与暖光反光；
/// - 思源宋体「心距 / DISTANCE」交错浮现 + 两侧金色呼吸光点指示线平滑跟随；
/// - 内置「设置（雨速 / 全屏）」与「退出游戏」毛玻璃风格确认窗；
/// - 点击「开始游戏」经深黑光标帷幕平滑衔接至序章冷启动。
/// </summary>
public sealed class MainMenuView : MonoBehaviour
{
    private const float RefWidth = 1672f;
    private const float RefHeight = 941f;
    private const float MenuX = 347f;
    private const float TitleY = 276f;
    private const float SubY = 392f;
    private const float FirstBtnY = 530f;
    private const float BtnStep = 79f;
    private const float MenuOrigin = RefHeight * 0.5f - 300f;
    private const string RainSpeedPrefKey = "Distance_MainMenu_RainSpeed";

    private static readonly Color BgInk = new Color32(10, 29, 33, 255);
    private static readonly Color Ivory = new Color32(255, 248, 229, 255);
    private static readonly Color SubIvory = new Color32(244, 239, 220, 255);
    private static readonly Color GoldHover = new Color32(255, 224, 170, 255);
    private static readonly Color DialogBg = new Color(20f / 255f, 42f / 255f, 44f / 255f, 0.96f);
    private static readonly Color DialogBorder = new Color(220f / 255f, 233f / 255f, 206f / 255f, 0.22f);
    private static readonly Color DialogBackdrop = new Color(4f / 255f, 19f / 255f, 26f / 255f, 0.52f);
    private static readonly Color VeilBlack = new Color32(3, 6, 6, 255);
    private static readonly Color CursorIvory = new Color32(243, 237, 217, 255);

    private RectTransform rootRect;
    private RawImage paintingImage;
    private MainMenuRainGraphic rainGraphic;
    private RectTransform menuBlock;
    private Text titleText;
    private Text subtitleText;
    private readonly Text[] navTexts = new Text[3];
    private readonly RectTransform[] navRects = new RectTransform[3];
    private MainMenuIndicatorGraphic indicatorGraphic;

    private GameObject settingsModal;
    private Slider rainSpeedSlider;
    private Text rainSpeedValueText;
    private Text fullscreenBtnText;
    private GameObject exitModal;

    private GameObject veilRoot;
    private CanvasGroup veilCg;
    private Image veilCursor;

    private Action onStartGame;
    private readonly float[] weights = { 1f, 0f, 0f };
    private readonly float[] initialWeights = { 1f, 0f, 0f };
    private readonly float[] pressAmt = { 0f, 0f, 0f };

    private int choice;
    private int hold = -1;
    private float focus;
    private float focusFrom;
    private float movingSince = -10f;
    private float elapsed;
    private float rainClock;
    private float rainSpeed = 1f;
    private float lastBgClickTime = -10f;

    private enum TransitionMode { None, Starting, Exiting }
    private TransitionMode transitionMode = TransitionMode.None;
    private float transitionElapsed;
    private bool handedOff;

    public static MainMenuView Show(Transform canvasRoot, Action onStart)
    {
        GameObject rootGo = new GameObject("MainMenuCover", typeof(RectTransform), typeof(Image));
        rootGo.layer = canvasRoot.gameObject.layer;
        RectTransform rt = (RectTransform)rootGo.transform;
        rt.SetParent(canvasRoot, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.SetAsLastSibling();

        Image bg = rootGo.GetComponent<Image>();
        bg.color = BgInk;
        bg.raycastTarget = true;

        MainMenuView view = rootGo.AddComponent<MainMenuView>();
        view.rootRect = rt;
        view.onStartGame = onStart;
        view.rainSpeed = Mathf.Clamp(PlayerPrefs.GetFloat(RainSpeedPrefKey, 1f), 0f, 1.5f);
        view.BuildUi();
        return view;
    }

    public void CloseImmediate()
    {
        onStartGame = null;
        if (gameObject != null)
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }

    private void BuildUi()
    {
        Font serifFont = UIFontHelper.ResolveNarrativeFont();
        Font uiFont = UIFontHelper.ResolveDefaultFont();

        // 1. 街角油画底图
        paintingImage = CreateLayer<RawImage>(rootRect, "RainStreetPainting");
        paintingImage.texture = Resources.Load<Texture2D>("UI/MainMenu_RainStreet");
        paintingImage.color = new Color(1f, 1f, 1f, 0f);
        paintingImage.raycastTarget = true;
        var bgClick = paintingImage.gameObject.AddComponent<MenuBackgroundClickCatcher>();
        bgClick.Clicked += HandleBackgroundClicked;

        // 2. 程序化雨丝 / 屋檐滴水 / 水洼涟漪 + 左侧渐暗阅读层
        rainGraphic = CreateLayer<MainMenuRainGraphic>(rootRect, "StreetRainFx");
        rainGraphic.raycastTarget = false;
        rainGraphic.Initialize();

        // 3. 左侧主菜单排版区 (440x600 参考盒，自适应缩放)
        GameObject menuGo = new GameObject("MenuBlock", typeof(RectTransform));
        menuGo.layer = gameObject.layer;
        menuBlock = (RectTransform)menuGo.transform;
        menuBlock.SetParent(rootRect, false);
        menuBlock.anchorMin = menuBlock.anchorMax = new Vector2(0f, 1f);
        menuBlock.pivot = new Vector2(0f, 1f);
        menuBlock.sizeDelta = new Vector2(440f, 600f);

        // 标题：心 距
        titleText = CreateMenuText(menuBlock, "Title", "心 距", serifFont, 134, Ivory, FontStyle.Normal);
        SetCenteredTop(titleText.rectTransform, 420f, 180f, TitleY - MenuOrigin - 90f);
        AddSoftShadow(titleText.gameObject, new Color(0.03f, 0.08f, 0.10f, 0.42f), new Vector2(0f, -3f));

        // 英文副标题：D I S T A N C E
        subtitleText = CreateMenuText(menuBlock, "Subtitle", "D  I  S  T  A  N  C  E", serifFont, 24, SubIvory, FontStyle.Normal);
        SetCenteredTop(subtitleText.rectTransform, 360f, 44f, SubY - MenuOrigin - 22f);
        AddSoftShadow(subtitleText.gameObject, new Color(0.03f, 0.08f, 0.10f, 0.35f), new Vector2(0f, -2f));

        // 3 个主菜单选项
        string[] labels = { "开 始 游 戏", "设  置", "退 出 游 戏" };
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            GameObject btnGo = new GameObject($"NavBtn_{i}", typeof(RectTransform), typeof(Image));
            btnGo.layer = gameObject.layer;
            RectTransform brt = (RectTransform)btnGo.transform;
            brt.SetParent(menuBlock, false);
            SetCenteredTop(brt, 326f, 79f, FirstBtnY + BtnStep * i - MenuOrigin - 39.5f);

            Image hitImg = btnGo.GetComponent<Image>();
            hitImg.color = Color.clear;
            hitImg.raycastTarget = true;

            Text lbl = CreateMenuText(brt, "Label", labels[i], serifFont, 34, Ivory, FontStyle.Normal);
            lbl.rectTransform.anchorMin = Vector2.zero;
            lbl.rectTransform.anchorMax = Vector2.one;
            lbl.rectTransform.offsetMin = Vector2.zero;
            lbl.rectTransform.offsetMax = Vector2.zero;
            AddSoftShadow(lbl.gameObject, new Color(0.03f, 0.08f, 0.10f, 0.45f), new Vector2(0f, -2f));

            var itemEvents = btnGo.AddComponent<MenuNavItemEvents>();
            itemEvents.Entered += () => SelectItem(idx);
            itemEvents.Down += () => { hold = idx; SelectItem(idx); };
            itemEvents.Up += () => { if (hold == idx) hold = -1; };
            itemEvents.Clicked += () => ActivateItem(idx);

            navRects[i] = brt;
            navTexts[i] = lbl;
        }

        // 两侧金色渐隐线 + 圆点指示器 (#mark)
        GameObject markGo = new GameObject("FocusIndicator", typeof(RectTransform));
        markGo.layer = gameObject.layer;
        RectTransform markRt = (RectTransform)markGo.transform;
        markRt.SetParent(menuBlock, false);
        markRt.anchorMin = markRt.anchorMax = new Vector2(0.5f, 1f);
        markRt.pivot = new Vector2(0.5f, 0.5f);
        markRt.sizeDelta = new Vector2(400f, 24f);
        indicatorGraphic = markGo.AddComponent<MainMenuIndicatorGraphic>();
        indicatorGraphic.raycastTarget = false;

        // 4. 设置与退出弹窗
        BuildSettingsModal(serifFont, uiFont);
        BuildExitModal(serifFont);

        // 5. 开始/退出过渡黑幕 + 闪烁光标 (#veil)
        veilRoot = new GameObject("TransitionVeil", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        veilRoot.layer = gameObject.layer;
        RectTransform vrt = (RectTransform)veilRoot.transform;
        vrt.SetParent(rootRect, false);
        vrt.anchorMin = Vector2.zero;
        vrt.anchorMax = Vector2.one;
        vrt.offsetMin = vrt.offsetMax = Vector2.zero;

        Image veilBg = veilRoot.GetComponent<Image>();
        veilBg.color = VeilBlack;
        veilBg.raycastTarget = true;
        veilCg = veilRoot.GetComponent<CanvasGroup>();
        veilCg.alpha = 0f;
        var veilClick = veilRoot.AddComponent<MenuBackgroundClickCatcher>();
        veilClick.Clicked += SkipStartVeil;

        GameObject cursorGo = new GameObject("BlinkCursor", typeof(RectTransform), typeof(Image));
        cursorGo.layer = gameObject.layer;
        RectTransform crt = (RectTransform)cursorGo.transform;
        crt.SetParent(vrt, false);
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0.5f, 0.5f);
        crt.sizeDelta = new Vector2(2.5f, 34f);
        veilCursor = cursorGo.GetComponent<Image>();
        veilCursor.color = new Color(CursorIvory.r, CursorIvory.g, CursorIvory.b, 0f);
        veilCursor.raycastTarget = false;

        veilRoot.SetActive(false);

        UpdateLayout();
        ApplyMenuVisuals();
    }

    private static MainMenuView gameSettings;
    public static bool GameSettingsOpen => gameSettings != null && gameSettings.IsAnyModalOpen;

    public static void CloseGameSettings()
    {
        if (gameSettings) gameSettings.CloseModals();
    }

    public static void ShowGameSettings(Transform canvas)
    {
        if (GameSettingsOpen) return;
        var root = new GameObject("InGameSettings", typeof(RectTransform));
        root.layer = canvas.gameObject.layer;
        var rect = (RectTransform)root.transform;
        rect.SetParent(canvas, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        var view = root.AddComponent<MainMenuView>();
        // 只复用设置卡片，不创建封面，也不接管主菜单的按键与下雨动画。
        view.enabled = false;
        view.rootRect = rect;
        gameSettings = view;
        view.BuildSettingsModal(UIFontHelper.ResolveNarrativeFont(), UIFontHelper.ResolveDefaultFont(), true);
        view.OpenSettingsModal();
    }

    private void BuildSettingsModal(Font serifFont, Font uiFont, bool inGame = false)
    {
        settingsModal = CreateModalShell("SettingsModal", 400f, 402f, () => CloseModals(), out RectTransform card);

        Text heading = CreateMenuText(card, "Heading", "设  置", serifFont, 26, Ivory, FontStyle.Normal);
        SetCenteredTop(heading.rectTransform, 320f, 40f, 28f);

        if (inGame)
        {
            var motion = CreateMenuText(card, "MotionLabel", "低动效", serifFont, 20, Ivory, FontStyle.Normal);
            SetCenteredTop(motion.rectTransform, 316f, 44f, 88f);
            motion.alignment = TextAnchor.MiddleLeft;
            Text value = null;
            var toggle = CreateDialogTextButton(card, "Motion", BattleCardMotion.Reduced ? "已开启" : "已关闭",
                serifFont, 19, 130f, 44f, () =>
                {
                    BattleCardMotion.SetReduced(!BattleCardMotion.Reduced);
                    value.text = BattleCardMotion.Reduced ? "已开启" : "已关闭";
                });
            value = toggle.GetComponentInChildren<Text>(true);
            value.alignment = TextAnchor.MiddleRight;
            var buttonRect = (RectTransform)toggle.transform;
            SetCenteredTop(buttonRect, 130f, 44f, 88f);
            buttonRect.anchoredPosition += Vector2.right * 93f;
        }
        else
        {
        // 行 1：雨速
        GameObject row1 = new GameObject("Row_RainSpeed", typeof(RectTransform));
        row1.layer = gameObject.layer;
        RectTransform r1 = (RectTransform)row1.transform;
        r1.SetParent(card, false);
        SetCenteredTop(r1, 316f, 44f, 88f);

        Text paceLbl = CreateMenuText(r1, "Label", "雨速", serifFont, 20, Ivory, FontStyle.Normal);
        paceLbl.alignment = TextAnchor.MiddleLeft;
        paceLbl.rectTransform.anchorMin = paceLbl.rectTransform.anchorMax = paceLbl.rectTransform.pivot = new Vector2(0f, 0.5f);
        paceLbl.rectTransform.anchoredPosition = Vector2.zero;
        paceLbl.rectTransform.sizeDelta = new Vector2(70f, 40f);

        rainSpeedSlider = CreateCleanSlider(r1, 165f);
        RectTransform sRt = (RectTransform)rainSpeedSlider.transform;
        sRt.anchorMin = sRt.anchorMax = sRt.pivot = new Vector2(0.5f, 0.5f);
        sRt.anchoredPosition = new Vector2(8f, 0f);
        rainSpeedSlider.minValue = 0f;
        rainSpeedSlider.maxValue = 150f;
        rainSpeedSlider.wholeNumbers = true;
        rainSpeedSlider.value = Mathf.Round(rainSpeed * 100f);
        rainSpeedSlider.onValueChanged.AddListener(v =>
        {
            rainSpeed = v / 100f;
            PlayerPrefs.SetFloat(RainSpeedPrefKey, rainSpeed);
            if (rainSpeedValueText != null) rainSpeedValueText.text = $"{Mathf.RoundToInt(v)}%";
        });

        rainSpeedValueText = CreateMenuText(r1, "Val", $"{Mathf.RoundToInt(rainSpeed * 100f)}%", uiFont, 15, SubIvory, FontStyle.Normal);
        rainSpeedValueText.alignment = TextAnchor.MiddleRight;
        rainSpeedValueText.rectTransform.anchorMin = rainSpeedValueText.rectTransform.anchorMax = rainSpeedValueText.rectTransform.pivot = new Vector2(1f, 0.5f);
        rainSpeedValueText.rectTransform.anchoredPosition = Vector2.zero;
        rainSpeedValueText.rectTransform.sizeDelta = new Vector2(54f, 40f);

        }

        void VolumeRow(string key, string label, float top, float level, Action<float> change)
        {
            var row = new GameObject(key, typeof(RectTransform));
            row.layer = gameObject.layer;
            var rect = (RectTransform)row.transform;
            rect.SetParent(card, false);
            SetCenteredTop(rect, 316f, 44f, top);
            var title = CreateMenuText(rect, "Label", label, serifFont, 20, Ivory, FontStyle.Normal);
            title.alignment = TextAnchor.MiddleLeft;
            var t = title.rectTransform;
            t.anchorMin = t.anchorMax = t.pivot = new Vector2(0, .5f);
            t.anchoredPosition = Vector2.zero;
            t.sizeDelta = new Vector2(70f, 40f);
            var slider = CreateCleanSlider(rect, 165f);
            var s = (RectTransform)slider.transform;
            s.anchorMin = s.anchorMax = s.pivot = new Vector2(.5f, .5f);
            s.anchoredPosition = new Vector2(8, 0);
            slider.maxValue = 100;
            slider.wholeNumbers = true;
            slider.value = Mathf.Round(level * 100f);
            var val = CreateMenuText(rect, "Val", $"{slider.value:0}%", uiFont, 15, SubIvory, FontStyle.Normal);
            val.alignment = TextAnchor.MiddleRight;
            var v = val.rectTransform;
            v.anchorMin = v.anchorMax = v.pivot = new Vector2(1, .5f);
            v.anchoredPosition = Vector2.zero;
            v.sizeDelta = new Vector2(54f, 40f);
            slider.onValueChanged.AddListener(n => { change(n / 100f); val.text = $"{n:0}%"; });
        }
        VolumeRow("Music", "音乐", 144f, GameFeedbackRouter.MusicLevel, GameFeedbackRouter.SetMusic);
        VolumeRow("Effects", "音效", 200f, GameFeedbackRouter.EffectsLevel, GameFeedbackRouter.SetEffects);

        // 显示（全屏切换）
        GameObject row2 = new GameObject("Row_Display", typeof(RectTransform));
        row2.layer = gameObject.layer;
        RectTransform r2 = (RectTransform)row2.transform;
        r2.SetParent(card, false);
        SetCenteredTop(r2, 316f, 44f, 256f);

        Text dispLbl = CreateMenuText(r2, "Label", "显示", serifFont, 20, Ivory, FontStyle.Normal);
        dispLbl.alignment = TextAnchor.MiddleLeft;
        dispLbl.rectTransform.anchorMin = dispLbl.rectTransform.anchorMax = dispLbl.rectTransform.pivot = new Vector2(0f, 0.5f);
        dispLbl.rectTransform.anchoredPosition = Vector2.zero;
        dispLbl.rectTransform.sizeDelta = new Vector2(70f, 40f);

        Button fsBtn = CreateDialogTextButton(r2, "ToggleFullscreen", Screen.fullScreen ? "退出全屏" : "进入全屏", serifFont, 19, 130f, 42f, ToggleFullscreen);
        RectTransform fsRt = (RectTransform)fsBtn.transform;
        fsRt.anchorMin = fsRt.anchorMax = fsRt.pivot = new Vector2(1f, 0.5f);
        fsRt.anchoredPosition = Vector2.zero;
        fullscreenBtnText = fsBtn.GetComponentInChildren<Text>(true);
        if (fullscreenBtnText != null) fullscreenBtnText.alignment = TextAnchor.MiddleRight;

        // 分割线 + 返回按钮
        CreateDivider(card, 316f, 320f);
        Button backBtn = CreateDialogTextButton(card, "BackBtn", "返  回", serifFont, 20, 140f, 44f, CloseModals);
        SetCenteredTop((RectTransform)backBtn.transform, 140f, 44f, 336f);

        settingsModal.SetActive(false);
    }

    private void BuildExitModal(Font serifFont)
    {
        exitModal = CreateModalShell("ExitModal", 380f, 198f, () => CloseModals(), out RectTransform card);

        Text heading = CreateMenuText(card, "Heading", "退出游戏？", serifFont, 25, Ivory, FontStyle.Normal);
        SetCenteredTop(heading.rectTransform, 300f, 44f, 38f);

        CreateDivider(card, 296f, 108f);

        Button cancelBtn = CreateDialogTextButton(card, "CancelBtn", "取  消", serifFont, 20, 120f, 44f, CloseModals);
        RectTransform cRt = (RectTransform)cancelBtn.transform;
        cRt.anchorMin = cRt.anchorMax = new Vector2(0.5f, 1f);
        cRt.pivot = new Vector2(0.5f, 1f);
        cRt.anchoredPosition = new Vector2(-68f, -126f);
        cRt.sizeDelta = new Vector2(120f, 44f);

        Button quitBtn = CreateDialogTextButton(card, "QuitBtn", "退  出", serifFont, 20, 120f, 44f, BeginExitTransition);
        RectTransform qRt = (RectTransform)quitBtn.transform;
        qRt.anchorMin = qRt.anchorMax = new Vector2(0.5f, 1f);
        qRt.pivot = new Vector2(0.5f, 1f);
        qRt.anchoredPosition = new Vector2(68f, -126f);
        qRt.sizeDelta = new Vector2(120f, 44f);

        exitModal.SetActive(false);
    }

    private GameObject CreateModalShell(string name, float width, float height, Action onBackdropClick, out RectTransform cardRect)
    {
        GameObject overlay = new GameObject(name, typeof(RectTransform), typeof(Image));
        overlay.layer = gameObject.layer;
        RectTransform ort = (RectTransform)overlay.transform;
        ort.SetParent(rootRect, false);
        ort.anchorMin = Vector2.zero;
        ort.anchorMax = Vector2.one;
        ort.offsetMin = ort.offsetMax = Vector2.zero;

        Image dim = overlay.GetComponent<Image>();
        dim.color = DialogBackdrop;
        dim.raycastTarget = true;
        var catcher = overlay.AddComponent<MenuBackgroundClickCatcher>();
        catcher.Clicked += () => onBackdropClick?.Invoke();

        GameObject card = new GameObject("Card", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(Shadow));
        card.layer = gameObject.layer;
        cardRect = (RectTransform)card.transform;
        cardRect.SetParent(ort, false);
        cardRect.anchorMin = cardRect.anchorMax = cardRect.pivot = new Vector2(0.5f, 0.5f);
        cardRect.sizeDelta = new Vector2(width, height);

        Image cardBg = card.GetComponent<Image>();
        cardBg.color = DialogBg;
        cardBg.raycastTarget = true;

        Outline outline = card.GetComponent<Outline>();
        outline.effectColor = DialogBorder;
        outline.effectDistance = new Vector2(1.2f, -1.2f);

        Shadow shadow = card.GetComponent<Shadow>();
        shadow.effectColor = new Color(0.02f, 0.06f, 0.08f, 0.45f);
        shadow.effectDistance = new Vector2(0f, -8f);

        return overlay;
    }

    private Slider CreateCleanSlider(Transform parent, float width)
    {
        GameObject root = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
        root.layer = gameObject.layer;
        RectTransform rt = (RectTransform)root.transform;
        rt.SetParent(parent, false);
        rt.sizeDelta = new Vector2(width, 28f);

        GameObject bgGo = new GameObject("TrackBg", typeof(RectTransform), typeof(Image));
        bgGo.layer = gameObject.layer;
        RectTransform bgRt = (RectTransform)bgGo.transform;
        bgRt.SetParent(rt, false);
        bgRt.anchorMin = new Vector2(0f, 0.5f);
        bgRt.anchorMax = new Vector2(1f, 0.5f);
        bgRt.sizeDelta = new Vector2(0f, 4f);
        bgGo.GetComponent<Image>().color = new Color(1f, 0.97f, 0.89f, 0.22f);

        GameObject fillArea = new GameObject("FillArea", typeof(RectTransform));
        fillArea.layer = gameObject.layer;
        RectTransform faRt = (RectTransform)fillArea.transform;
        faRt.SetParent(rt, false);
        faRt.anchorMin = new Vector2(0f, 0.5f);
        faRt.anchorMax = new Vector2(1f, 0.5f);
        faRt.sizeDelta = new Vector2(0f, 4f);

        GameObject fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        fillGo.layer = gameObject.layer;
        RectTransform fRt = (RectTransform)fillGo.transform;
        fRt.SetParent(faRt, false);
        fRt.anchorMin = Vector2.zero;
        fRt.anchorMax = Vector2.one;
        fRt.offsetMin = fRt.offsetMax = Vector2.zero;
        fillGo.GetComponent<Image>().color = new Color32(233, 216, 174, 235);

        GameObject handleArea = new GameObject("HandleArea", typeof(RectTransform));
        handleArea.layer = gameObject.layer;
        RectTransform haRt = (RectTransform)handleArea.transform;
        haRt.SetParent(rt, false);
        haRt.anchorMin = Vector2.zero;
        haRt.anchorMax = Vector2.one;
        haRt.offsetMin = new Vector2(8f, 0f);
        haRt.offsetMax = new Vector2(-8f, 0f);

        GameObject handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
        handleGo.layer = gameObject.layer;
        RectTransform hRt = (RectTransform)handleGo.transform;
        hRt.SetParent(haRt, false);
        hRt.sizeDelta = new Vector2(14f, 14f);
        Image hImg = handleGo.GetComponent<Image>();
        hImg.color = Ivory;

        Slider slider = root.GetComponent<Slider>();
        slider.fillRect = fRt;
        slider.handleRect = hRt;
        slider.targetGraphic = hImg;
        slider.direction = Slider.Direction.LeftToRight;
        return slider;
    }

    private Button CreateDialogTextButton(Transform parent, string name, string label, Font font, int size, float width, float height, Action onClick)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.layer = gameObject.layer;
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.sizeDelta = new Vector2(width, height);

        Image bg = go.GetComponent<Image>();
        bg.color = Color.clear;

        Text txt = CreateMenuText(rt, "Label", label, font, size, new Color(Ivory.r, Ivory.g, Ivory.b, 0.85f), FontStyle.Normal);
        txt.rectTransform.anchorMin = Vector2.zero;
        txt.rectTransform.anchorMax = Vector2.one;
        txt.rectTransform.offsetMin = txt.rectTransform.offsetMax = Vector2.zero;

        Button btn = go.GetComponent<Button>();
        btn.targetGraphic = txt;
        var colors = btn.colors;
        colors.normalColor = new Color(1f, 1f, 1f, 0.84f);
        colors.highlightedColor = GoldHover;
        colors.selectedColor = GoldHover;
        colors.pressedColor = Ivory;
        btn.colors = colors;
        btn.navigation = new Navigation { mode = Navigation.Mode.None };
        btn.onClick.AddListener(() => onClick?.Invoke());
        return btn;
    }

    private void CreateDivider(Transform parent, float width, float topOffset)
    {
        GameObject div = new GameObject("Divider", typeof(RectTransform), typeof(Image));
        div.layer = gameObject.layer;
        RectTransform rt = (RectTransform)div.transform;
        rt.SetParent(parent, false);
        SetCenteredTop(rt, width, 1f, topOffset);
        Image img = div.GetComponent<Image>();
        img.color = new Color(244f / 255f, 237f / 255f, 197f / 255f, 0.19f);
        img.raycastTarget = false;
    }

    private void SelectItem(int idx)
    {
        if (choice == idx || transitionMode != TransitionMode.None) return;
        focusFrom = focus;
        choice = idx;
        movingSince = elapsed;
        for (int k = 0; k < 3; k++) initialWeights[k] = weights[k];
    }

    private void ActivateItem(int idx)
    {
        if (transitionMode != TransitionMode.None) return;
        SelectItem(idx);
        if (idx == 0) BeginStartTransition();
        else if (idx == 1) OpenSettingsModal();
        else if (idx == 2) OpenExitModal();
    }

    private void OpenSettingsModal()
    {
        if (exitModal != null) exitModal.SetActive(false);
        if (fullscreenBtnText != null) fullscreenBtnText.text = Screen.fullScreen ? "退出全屏" : "进入全屏";
        if (settingsModal != null) settingsModal.SetActive(true);
    }

    private void OpenExitModal()
    {
        if (settingsModal != null) settingsModal.SetActive(false);
        if (exitModal != null) exitModal.SetActive(true);
    }

    private void CloseModals()
    {
        if (gameSettings == this)
        {
            gameSettings = null;
            CloseImmediate();
            return;
        }
        if (settingsModal != null) settingsModal.SetActive(false);
        if (exitModal != null) exitModal.SetActive(false);
    }

    private bool IsAnyModalOpen =>
        (settingsModal != null && settingsModal.activeSelf) ||
        (exitModal != null && exitModal.activeSelf);

    private void ToggleFullscreen()
    {
        Screen.fullScreen = !Screen.fullScreen;
        if (fullscreenBtnText != null)
            fullscreenBtnText.text = Screen.fullScreen ? "退出全屏" : "进入全屏";
    }

    private void HandleBackgroundClicked()
    {
        if (IsAnyModalOpen || transitionMode != TransitionMode.None) return;
        float now = Time.unscaledTime;
        if (now - lastBgClickTime <= 0.34f)
        {
            ToggleFullscreen();
            lastBgClickTime = -10f;
        }
        else
        {
            lastBgClickTime = now;
        }
    }

    private void BeginStartTransition()
    {
        CloseModals();
        transitionMode = TransitionMode.Starting;
        transitionElapsed = 0f;
        handedOff = false;
        if (veilRoot != null)
        {
            veilRoot.SetActive(true);
            veilRoot.transform.SetAsLastSibling();
        }
    }

    private void BeginExitTransition()
    {
        CloseModals();
        transitionMode = TransitionMode.Exiting;
        transitionElapsed = 0f;
        if (veilRoot != null)
        {
            veilRoot.SetActive(true);
            veilRoot.transform.SetAsLastSibling();
        }
    }

    private void SkipStartVeil()
    {
        if (transitionMode == TransitionMode.Starting && transitionElapsed > 0.15f)
            FinishStartHandoff();
    }

    private void FinishStartHandoff()
    {
        if (handedOff) return;
        handedOff = true;
        Action cb = onStartGame;
        onStartGame = null;
        cb?.Invoke();
        CloseImmediate();
    }

    private void Update()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.08f);
        elapsed += dt;

        HandleKeyboard();
        UpdateLayout();

        if (rainSpeed > 0f || rainClock <= 0f)
        {
            rainClock += dt * rainSpeed;
            if (rainSpeed <= 0f && rainClock <= 0f) rainClock = 0.0001f;
        }

        float bgFade = Smooth(elapsed / 0.85f);
        if (paintingImage != null)
            paintingImage.color = new Color(1f, 1f, 1f, bgFade);

        if (rainGraphic != null)
            rainGraphic.SetFrameState(rainClock, bgFade, paintingImage != null ? paintingImage.uvRect : new Rect(0, 0, 1, 1));

        float u = movingSince < 0f ? 1f : Smooth((elapsed - movingSince) / 0.275f);
        focus = Mathf.Lerp(focusFrom, choice, u);
        for (int i = 0; i < 3; i++)
        {
            weights[i] = Mathf.Lerp(initialWeights[i], i == choice ? 1f : 0f, u);
            pressAmt[i] += ((hold == i ? 1f : 0f) - pressAmt[i]) * Mathf.Min(1f, dt * 19f);
        }

        ApplyMenuVisuals();

        if (transitionMode == TransitionMode.Starting)
        {
            transitionElapsed += dt;
            float alpha = Smooth(transitionElapsed / 0.68f);
            if (veilCg != null) veilCg.alpha = alpha;
            if (veilCursor != null)
            {
                float blink = transitionElapsed < 0.55f ? 0f : 0.45f + 0.45f * Mathf.Sin((transitionElapsed - 0.55f) * Mathf.PI * 2f / 1.1f);
                veilCursor.color = new Color(CursorIvory.r, CursorIvory.g, CursorIvory.b, blink);
            }
            if (transitionElapsed >= 1.25f)
                FinishStartHandoff();
        }
        else if (transitionMode == TransitionMode.Exiting)
        {
            transitionElapsed += dt;
            if (veilCg != null) veilCg.alpha = Smooth(transitionElapsed / 0.55f);
            if (transitionElapsed >= 0.62f)
            {
#if UNITY_EDITOR
                EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
                transitionMode = TransitionMode.None;
            }
        }
    }

    private void HandleKeyboard()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (transitionMode == TransitionMode.Starting)
        {
            if (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame)
                SkipStartVeil();
            return;
        }
        if (transitionMode != TransitionMode.None) return;

        if (IsAnyModalOpen)
        {
            if (kb.escapeKey.wasPressedThisFrame) CloseModals();
            return;
        }

        if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame)
            SelectItem((choice + 1) % 3);
        else if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame)
            SelectItem((choice + 2) % 3);
        else if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)
            ActivateItem(choice);
    }

    private void UpdateLayout()
    {
        if (rootRect == null) return;
        Rect r = rootRect.rect;
        if (r.width < 1f || r.height < 1f) return;

        // 1. cover 59% 53% 映射
        if (paintingImage != null && paintingImage.texture != null)
        {
            float paintAspect = RefWidth / RefHeight;
            float viewAspect = r.width / r.height;
            if (viewAspect >= paintAspect)
            {
                float uvH = paintAspect / viewAspect;
                paintingImage.uvRect = new Rect(0f, (1f - uvH) * (1f - 0.53f), 1f, uvH);
            }
            else
            {
                float uvW = viewAspect / paintAspect;
                paintingImage.uvRect = new Rect((1f - uvW) * 0.59f, 0f, uvW, 1f);
            }
        }

        // 2. 与原 HTML resize() 完全一致的响应式菜单缩放与水平落点
        if (menuBlock != null)
        {
            float aspect = r.width / r.height;
            float s = Mathf.Min(r.height / RefHeight, r.width / 1150f);
            if (aspect < 1.22f) s = Mathf.Min(r.height / 840f, r.width / 790f);
            if (aspect < 0.83f) s = Mathf.Min(r.height / 810f, r.width / 545f);
            float centerX = aspect < 0.83f
                ? 0.50f * r.width
                : Mathf.Max(201f * s, Mathf.Min(0.32f * r.width, MenuX * s + Mathf.Max(0f, (r.width - RefWidth * s) * 0.17f)));

            menuBlock.localScale = Vector3.one * s;
            menuBlock.anchoredPosition = new Vector2(centerX - 220f * s, -(r.height * 0.5f - 300f * s));
        }
    }

    private void ApplyMenuVisuals()
    {
        float a = Smooth((elapsed - 0.08f) / 1.18f);
        float b = Smooth((elapsed - 0.43f) / 1.08f);
        float show = Smooth((elapsed - 0.76f) / 0.90f);

        if (titleText != null)
        {
            titleText.color = new Color(Ivory.r, Ivory.g, Ivory.b, a);
            SetCenteredTop(titleText.rectTransform, 420f, 180f, TitleY - MenuOrigin - 90f + (1f - a) * 10f);
        }

        if (subtitleText != null)
        {
            subtitleText.color = new Color(SubIvory.r, SubIvory.g, SubIvory.b, 0.90f * b);
            SetCenteredTop(subtitleText.rectTransform, 360f, 44f, SubY - MenuOrigin - 22f + (1f - b) * 6f);
        }

        for (int i = 0; i < 3; i++)
        {
            float f = Smooth((elapsed - (0.72f + i * 0.15f)) / 0.74f);
            float alpha = f * (0.78f + 0.22f * weights[i]) * (1f - 0.22f * pressAmt[i]);
            float yOff = 7f * (1f - f) + 1.5f * pressAmt[i];
            if (navTexts[i] != null)
                navTexts[i].color = new Color(Ivory.r, Ivory.g, Ivory.b, alpha);
            if (navRects[i] != null)
                SetCenteredTop(navRects[i], 326f, 79f, FirstBtnY + BtnStep * i - MenuOrigin - 39.5f + yOff);
        }

        if (indicatorGraphic != null)
        {
            float indAlpha = show * (0.93f + 0.07f * Mathf.Sin(2f * Mathf.PI * elapsed / 4f));
            float dist = 100f - 31f * weights[1] + 17f * (1f - show);
            float topY = FirstBtnY + focus * BtnStep - MenuOrigin;
            indicatorGraphic.rectTransform.anchoredPosition = new Vector2(0f, -topY);
            indicatorGraphic.SetVisual(dist, indAlpha);
        }
    }

    private static float Smooth(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }

    private static T CreateLayer<T>(Transform parent, string name) where T : Graphic
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return go.AddComponent<T>();
    }

    private static Text CreateMenuText(Transform parent, string name, string content, Font font, int size, Color color, FontStyle style)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.layer = parent.gameObject.layer;
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        Text txt = go.GetComponent<Text>();
        txt.font = font;
        txt.fontSize = size;
        txt.fontStyle = style;
        txt.text = content;
        txt.color = color;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        txt.raycastTarget = false;
        return txt;
    }

    private static void SetCenteredTop(RectTransform rt, float width, float height, float topPx)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(width, height);
        rt.anchoredPosition = new Vector2(0f, -topPx);
    }

    private static void AddSoftShadow(GameObject go, Color col, Vector2 dist)
    {
        Shadow s = go.AddComponent<Shadow>();
        s.effectColor = col;
        s.effectDistance = dist;
    }

    private sealed class MenuBackgroundClickCatcher : MonoBehaviour, IPointerClickHandler
    {
        public event Action Clicked;
        public void OnPointerClick(PointerEventData evt)
        {
            if (evt.button == PointerEventData.InputButton.Left)
                Clicked?.Invoke();
        }
    }

    private sealed class MenuNavItemEvents : MonoBehaviour, IPointerEnterHandler, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
    {
        public event Action Entered, Down, Up, Clicked;
        public void OnPointerEnter(PointerEventData evt) => Entered?.Invoke();
        public void OnPointerDown(PointerEventData evt) { if (evt.button == PointerEventData.InputButton.Left) Down?.Invoke(); }
        public void OnPointerUp(PointerEventData evt) => Up?.Invoke();
        public void OnPointerClick(PointerEventData evt) { if (evt.button == PointerEventData.InputButton.Left) Clicked?.Invoke(); }
    }

    /// <summary>左右两侧金色渐隐线与呼吸光点指示器（还原 HTML #mark SVG）</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    private sealed class MainMenuIndicatorGraphic : Graphic
    {
        private float halfGap = 100f;
        private float alpha;

        private static readonly Color LineGold = new Color32(255, 232, 184, 235);
        private static readonly Color DotGold = new Color32(255, 228, 171, 255);

        public void SetVisual(float distance, float opacity)
        {
            halfGap = distance;
            alpha = opacity;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (alpha <= 0.004f) return;

            Color cOut = new Color(LineGold.r, LineGold.g, LineGold.b, 0f);
            Color cIn = new Color(LineGold.r, LineGold.g, LineGold.b, 0.92f * alpha);
            Color cDot = new Color(DotGold.r, DotGold.g, DotGold.b, alpha);

            // 左侧：从 -(halfGap + 74) 渐亮到 -(halfGap + 14)，内侧点在 -(halfGap + 8)
            QuadLR(vh, -(halfGap + 74f), -(halfGap + 14f), -0.8f, 0.8f, cOut, cIn);
            Dot(vh, -(halfGap + 8f), 0f, 2.8f, cDot);

            // 右侧镜像
            QuadLR(vh, halfGap + 14f, halfGap + 74f, -0.8f, 0.8f, cIn, cOut);
            Dot(vh, halfGap + 8f, 0f, 2.8f, cDot);
        }

        private static void QuadLR(VertexHelper vh, float l, float r, float b, float t, Color cl, Color cr)
        {
            int i = vh.currentVertCount;
            vh.AddVert(new Vector3(l, b), cl, Vector2.zero);
            vh.AddVert(new Vector3(l, t), cl, Vector2.zero);
            vh.AddVert(new Vector3(r, t), cr, Vector2.zero);
            vh.AddVert(new Vector3(r, b), cr, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i + 2, i + 3, i);
        }

        private static void Dot(VertexHelper vh, float cx, float cy, float rad, Color col)
        {
            int center = vh.currentVertCount;
            vh.AddVert(new Vector3(cx, cy), col, Vector2.zero);
            const int segs = 12;
            for (int k = 0; k <= segs; k++)
            {
                float ang = k * Mathf.PI * 2f / segs;
                vh.AddVert(new Vector3(cx + Mathf.Cos(ang) * rad, cy + Mathf.Sin(ang) * rad), col, Vector2.zero);
                if (k > 0) vh.AddTriangle(center, center + k, center + k + 1);
            }
        }
    }

    /// <summary>单 Mesh 绘制街角多层次雨丝、屋檐/树叶滴水、路面水洼涟漪与左侧渐暗阅读遮罩</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    private sealed class MainMenuRainGraphic : Graphic
    {
        private const float W = 1672f;
        private const float H = 941f;
        private const float LoopPeriod = 16f;
        private const float TwoPi = Mathf.PI * 2f;

        private struct RainDrop
        {
            public float x, y, t, speed, slope, len, alpha, width, phase;
            public Color col;
            public bool dist;
        }

        private struct EaveDrip
        {
            public float x, y, t, dur, g, vx, alpha;
            public Color col;
        }

        private struct Splash
        {
            public float x, y, t, size, life, alpha, ratio;
            public Color col, shade;
            public bool fromEave;
            public float sparkVx0, sparkVy0, sparkVx1, sparkVy1;
        }

        private readonly List<RainDrop> drops = new List<RainDrop>(4200);
        private readonly List<EaveDrip> drips = new List<EaveDrip>(80);
        private readonly List<Splash> splashes = new List<Splash>(600);

        private uint rngState = 0x5202033u;
        private float currentTime;
        private float masterAlpha;
        private Rect paintUv = new Rect(0, 0, 1, 1);

        private float Rnd()
        {
            rngState = rngState * 1664525u + 1013904223u;
            return rngState / 4294967296f;
        }

        private static float Curb(float x) => x < 842f ? 0f : 689f + 0.171f * (x - 842f);
        private static bool OnRoad(float x, float y) => (x < 833f && y > 613f) || y > Curb(x) + 10f;
        private static float Glow(float x, float y) => Mathf.Clamp01(1.1f - Mathf.Abs(x - 1385f) / 420f - Mathf.Abs(y - 460f) / 940f);
        private static Color RainLight(float x, float y)
        {
            float m = Glow(x, y);
            return new Color((197f + 58f * m) / 255f, (219f + 13f * m) / 255f, (227f - 33f * m) / 255f, 1f);
        }

        public void Initialize()
        {
            drops.Clear();
            drips.Clear();
            splashes.Clear();
            rngState = 0x5202033u;

            AddRainLayer(900, 553f, 624f, 310f, 570f, 0.045f, 0.11f, 0f, 0.025f, true);
            AddRainLayer(850, 612f, 702f, 610f, 1020f, 0.08f, 0.19f, 0.25f, 0.023f, true);
            AddRainLayer(900, 640f, 861f, 890f, 1560f, 0.09f, 0.26f, 0.24f, 0.022f, false);
            AddRainLayer(700, 854f, 1130f, 1550f, 2300f, 0.11f, 0.29f, 0.36f, 0.021f, false);
            AddRainLayer(360, 1150f, 1530f, 2400f, 3410f, 0.08f, 0.19f, 0f, 0.021f, false);
            AddRainLayer(140, 1560f, 2390f, 3800f, 5200f, 0.045f, 0.11f, 0f, 0.021f, false);

            int[,] awning = { { 1039, 17 }, { 1064, 6 }, { 1112, 3 }, { 1176, 5 }, { 1228, 3 }, { 1301, 7 }, { 1364, 4 }, { 1438, 11 } };
            for (int i = 0; i < awning.GetLength(0); i++)
            {
                float x = awning[i, 0];
                int n = awning[i, 1];
                AddEave(x, 338f - (x - 1038f) * 0.220f, 692f + (x - 1038f) * 0.147f, n, false);
            }
            AddEave(697f, 74f, 762f, 4, true);
            AddEave(893f, 208f, 751f, 5, true);
            AddEave(964f, 254f, 808f, 4, true);
        }

        private void AddRainLayer(int n, float y0, float y1, float s0, float s1, float a0, float a1, float splashRatio, float exposure, bool dist)
        {
            for (int k = 0; k < n; k++)
            {
                float x = Rnd() * (W + 160f) - 125f;
                float y = y0 + Rnd() * (y1 - y0);
                float t = LoopPeriod * Rnd();
                if (dist && x > 1036f) continue;
                if (dist && x > 831f && y > 617f) y = 608f + 18f * Rnd();
                if (!dist && x > 1036f && y < Curb(x) - 7f) continue;

                float speed = s0 + (s1 - s0) * Rnd();
                float slope = 0.087f + 0.036f * (Rnd() - 0.5f);
                float len = speed * exposure * (0.75f + 0.55f * Rnd());
                float alpha = (a0 + Rnd() * (a1 - a0)) * (1f + 0.43f * Glow(x, y * 0.66f));
                float width = speed > 2400f ? 1.85f : (speed > 1300f ? 1.35f : 0.95f);
                float d = Mathf.Max(0.12f, (y - 520f) / 362f);

                drops.Add(new RainDrop
                {
                    x = x, y = y, t = t, speed = speed, slope = slope, len = len,
                    alpha = alpha, width = width, phase = Rnd() * TwoPi, col = RainLight(x, y * 0.69f), dist = dist
                });

                if (y < H + 12f && OnRoad(x, y) && Rnd() < splashRatio)
                    AddSplash(x, y, t, d, 0.68f + 0.52f * Rnd(), false);
            }
        }

        private void AddEave(float x, float y, float by, int count, bool leaf)
        {
            float g = leaf ? 1580f : 1780f + (x - 1036f) * 1.24f;
            Color pearl = new Color32(218, 233, 233, 255);
            Color sun = new Color32(255, 247, 214, 255);
            for (int n = 0; n < count; n++)
            {
                float t = LoopPeriod * (n + 0.14f + 0.68f * Rnd()) / count;
                float x0 = x + 2f * Rnd() - 1f;
                float vx = -(5f + 16f * Rnd());
                float dur = Mathf.Sqrt(2f * (by - y) / g);
                drips.Add(new EaveDrip
                {
                    x = x0, y = y, t = t, dur = dur, g = g, vx = vx,
                    col = x < 1150f ? pearl : sun, alpha = 0.52f + 0.35f * Rnd()
                });
                AddSplash(x0 + vx * dur, by, (t + dur) % LoopPeriod, 0.65f + (by - 690f) / 325f, 1.25f + 0.35f * Rnd(), true);
            }
        }

        private void AddSplash(float x, float y, float t, float d, float force, bool fromEave)
        {
            bool bright = x > 1010f && (y > Curb(x) - 50f || fromEave);
            splashes.Add(new Splash
            {
                x = x, y = y, t = t,
                size = (14f + 18f * Rnd()) * d * force,
                life = 0.42f + 0.42f * Rnd() + 0.18f * force,
                alpha = (0.20f + 0.24f * Rnd()) * Mathf.Min(1.3f, d) * force,
                ratio = 0.055f + 0.125f * Mathf.Min(1.32f, d),
                col = bright ? (Color)new Color32(255, 247, 214, 255) : new Color32(218, 233, 233, 255),
                shade = bright ? (Color)new Color32(81, 55, 34, 255) : new Color32(18, 44, 51, 255),
                fromEave = fromEave,
                sparkVx0 = (Rnd() - 0.5f) * 140f * d,
                sparkVy0 = (40f + Rnd() * 88f) * force * d,
                sparkVx1 = (Rnd() - 0.5f) * 140f * d,
                sparkVy1 = (35f + Rnd() * 75f) * force * d
            });
        }

        public void SetFrameState(float timeSec, float fade, Rect uv)
        {
            currentTime = timeSec;
            masterAlpha = fade;
            paintUv = uv;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            if (r.width < 2f || r.height < 2f) return;

            float scaleX = r.width / (paintUv.width * W);
            float scaleY = r.height / (paintUv.height * H);

            Vector2 Map(float px, float py)
            {
                float u = px / W;
                float v = 1f - py / H;
                float lx = r.xMin + (u - paintUv.x) / paintUv.width * r.width;
                float ly = r.yMin + (v - paintUv.y) / paintUv.height * r.height;
                return new Vector2(lx, ly);
            }

            float t = currentTime % LoopPeriod;
            if (t < 0f) t += LoopPeriod;

            // 1. 路面水洼涟漪 + 溅起水花
            if (masterAlpha > 0.01f)
            {
                for (int i = 0; i < splashes.Count; i++)
                {
                    Splash s = splashes[i];
                    float age = t - s.t;
                    if (age < 0f) age += LoopPeriod;
                    if (age >= s.life) continue;
                    float p = age / s.life;
                    float rad = s.size * (0.08f + 1.23f * p - 0.31f * p * p);
                    float a = masterAlpha * s.alpha * Mathf.Min(1f, p * 14f) * (1f - p) * (1f - 0.6f * p);
                    if (a < 0.012f || rad < 1f) continue;

                    Vector2 c = Map(s.x, s.y);
                    float rx = rad * scaleX;
                    float ry = rad * s.ratio * scaleY;
                    if (c.x + rx < r.xMin || c.x - rx > r.xMax || c.y + ry < r.yMin || c.y - ry > r.yMax) continue;

                    Color rim = new Color(s.col.r, s.col.g, s.col.b, Mathf.Clamp01(a * 1.45f));
                    Color trough = new Color(s.shade.r, s.shade.g, s.shade.b, Mathf.Clamp01(a * 0.7f));
                    DrawEllipseRing(vh, c.x, c.y - 1.1f * scaleY, rx, ry, 1.2f, trough, 14);
                    DrawEllipseRing(vh, c.x, c.y, rx, ry, 1.3f, rim, 14);
                    if (s.fromEave && p > 0.25f)
                        DrawEllipseRing(vh, c.x, c.y, rx * 0.66f, ry * 0.66f, 1.0f, new Color(s.col.r, s.col.g, s.col.b, a * 0.85f), 12);

                    if (age < 0.26f)
                    {
                        float up0 = s.sparkVy0 * age - 735f * age * age;
                        if (up0 > 0f) DrawSpark(vh, Map(s.x + s.sparkVx0 * age, s.y - up0), 1.5f, new Color(s.col.r, s.col.g, s.col.b, masterAlpha * 0.55f));
                        float up1 = s.sparkVy1 * age - 735f * age * age;
                        if (up1 > 0f) DrawSpark(vh, Map(s.x + s.sparkVx1 * age, s.y - up1), 1.3f, new Color(s.col.r, s.col.g, s.col.b, masterAlpha * 0.45f));
                    }
                }

                // 2. 多层次街角风斜雨丝
                float wind = 0.011f * Mathf.Sin(TwoPi * t / LoopPeriod * 2f)
                           + 0.012f * Mathf.Sin(TwoPi * t / LoopPeriod * 3f + 0.6f)
                           + 0.007f * Mathf.Sin(TwoPi * t / LoopPeriod * 5f);

                for (int i = 0; i < drops.Count; i++)
                {
                    RainDrop drop = drops[i];
                    float dt = drop.t - t;
                    if (dt < 0f) dt += LoopPeriod;
                    float path = dt * drop.speed;
                    if (path > drop.y + 4f) continue;

                    float py = drop.y - path;
                    float sl = drop.slope + wind;
                    float px = drop.x + sl * path;
                    float len = Mathf.Min(drop.len, drop.len * 0.25f + (drop.y - py));
                    if (len < 2f) continue;

                    float a = masterAlpha * 1.45f * drop.alpha * (0.88f + 0.12f * Mathf.Sin(drop.phase + py * 0.015f));
                    if (drop.dist)
                    {
                        a *= Smooth01((1042f - px) / 65f);
                        if (py < 261f && px > 665f)
                            a *= 0.13f + 0.87f * Smooth01((py - 53f - (px - 695f) * 0.62f) / 24f);
                    }
                    if (a < 0.012f) continue;

                    Vector2 head = Map(px, py);
                    Vector2 tail = Map(px + len * sl, py - len);
                    if (head.x < r.xMin - 20f || head.x > r.xMax + 20f || tail.y < r.yMin - 20f || head.y > r.yMax + 20f) continue;

                    DrawStreak(vh, head, tail, drop.width, new Color(drop.col.r, drop.col.g, drop.col.b, Mathf.Clamp01(a)));
                }

                // 3. 屋檐与树叶凝结滴水
                for (int i = 0; i < drips.Count; i++)
                {
                    EaveDrip d = drips[i];
                    float age = t - d.t;
                    if (age < -0.24f) age += LoopPeriod;
                    if (age > d.dur || age < -0.24f) continue;
                    if (age <= 0f)
                    {
                        float grow = 1f + age / 0.24f;
                        Vector2 p = Map(d.x, d.y + 1.2f * grow);
                        DrawSpark(vh, p, 1.4f + 1.2f * grow, new Color(d.col.r, d.col.g, d.col.b, masterAlpha * grow * d.alpha));
                    }
                    else
                    {
                        float dx = d.x + age * d.vx;
                        float vy = d.g * age;
                        float dy = d.y + 0.5f * vy * age;
                        float tailLen = 3f + 0.015f * vy;
                        Vector2 head = Map(dx, dy);
                        Vector2 tail = Map(dx - d.vx * 0.015f, dy - tailLen);
                        DrawStreak(vh, head, tail, 1.8f, new Color(d.col.r, d.col.g, d.col.b, masterAlpha * d.alpha * 0.85f));
                        DrawSpark(vh, head, 1.8f, new Color(d.col.r, d.col.g, d.col.b, masterAlpha * d.alpha));
                    }
                }
            }

            // 4. 左侧柔和渐暗遮罩 (#shade：保持右侧灯光清晰、左侧文字锐利)
            float x0 = r.xMin;
            float x21 = Mathf.Lerp(r.xMin, r.xMax, 0.21f);
            float x39 = Mathf.Lerp(r.xMin, r.xMax, 0.39f);
            float x59 = Mathf.Lerp(r.xMin, r.xMax, 0.59f);
            Color s0 = new Color(BgInk.r, BgInk.g, BgInk.b, 0.425f);
            Color s21 = new Color(BgInk.r, BgInk.g, BgInk.b, 0.3485f);
            Color s39 = new Color(BgInk.r, BgInk.g, BgInk.b, 0.16575f);
            Color s59 = new Color(BgInk.r, BgInk.g, BgInk.b, 0f);
            ShadeBand(vh, x0, x21, r.yMin, r.yMax, s0, s21);
            ShadeBand(vh, x21, x39, r.yMin, r.yMax, s21, s39);
            ShadeBand(vh, x39, x59, r.yMin, r.yMax, s39, s59);
        }

        private static float Smooth01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        private static void ShadeBand(VertexHelper vh, float l, float r, float b, float t, Color cl, Color cr)
        {
            int i = vh.currentVertCount;
            vh.AddVert(new Vector3(l, b), cl, Vector2.zero);
            vh.AddVert(new Vector3(l, t), cl, Vector2.zero);
            vh.AddVert(new Vector3(r, t), cr, Vector2.zero);
            vh.AddVert(new Vector3(r, b), cr, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i + 2, i + 3, i);
        }

        private static void DrawStreak(VertexHelper vh, Vector2 head, Vector2 tail, float width, Color col)
        {
            Vector2 dir = head - tail;
            float mag = dir.magnitude;
            if (mag < 0.5f) return;
            Vector2 n = new Vector2(-dir.y / mag, dir.x / mag) * (width * 0.5f);
            Color tailCol = new Color(col.r, col.g, col.b, 0f);
            int i = vh.currentVertCount;
            vh.AddVert(head - n, col, Vector2.zero);
            vh.AddVert(head + n, col, Vector2.zero);
            vh.AddVert(tail + n * 0.6f, tailCol, Vector2.zero);
            vh.AddVert(tail - n * 0.6f, tailCol, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i + 2, i + 3, i);
        }

        private static void DrawSpark(VertexHelper vh, Vector2 p, float rad, Color col)
        {
            int i = vh.currentVertCount;
            vh.AddVert(new Vector3(p.x - rad, p.y), col, Vector2.zero);
            vh.AddVert(new Vector3(p.x, p.y + rad), col, Vector2.zero);
            vh.AddVert(new Vector3(p.x + rad, p.y), col, Vector2.zero);
            vh.AddVert(new Vector3(p.x, p.y - rad), col, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i + 2, i + 3, i);
        }

        private static void DrawEllipseRing(VertexHelper vh, float cx, float cy, float rx, float ry, float thickness, Color col, int segs)
        {
            float half = thickness * 0.5f;
            float rxIn = Mathf.Max(0.2f, rx - half);
            float ryIn = Mathf.Max(0.1f, ry - half * 0.5f);
            float rxOut = rx + half;
            float ryOut = ry + half * 0.5f;

            int baseIdx = vh.currentVertCount;
            for (int k = 0; k <= segs; k++)
            {
                float ang = k * TwoPi / segs;
                float cs = Mathf.Cos(ang);
                float sn = Mathf.Sin(ang);
                float sideFade = sn > 0f ? 0.8f : 1f;
                Color c = new Color(col.r, col.g, col.b, col.a * sideFade);
                vh.AddVert(new Vector3(cx + cs * rxIn, cy + sn * ryIn), c, Vector2.zero);
                vh.AddVert(new Vector3(cx + cs * rxOut, cy + sn * ryOut), c, Vector2.zero);
                if (k > 0)
                {
                    int v = baseIdx + k * 2;
                    vh.AddTriangle(v - 2, v - 1, v + 1);
                    vh.AddTriangle(v + 1, v, v - 2);
                }
            }
        }
    }
}
