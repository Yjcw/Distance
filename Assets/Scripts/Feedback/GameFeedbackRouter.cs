using UnityEngine;

/// <summary>
/// 统一视听反馈路由（零侵入插槽）：
/// 订阅 GameEventBus 核心游戏事件，后续只需在 Inspector 拖入音效剪辑或扩展微动效即可生效，
/// 无需修改任何战斗逻辑或流程控制器代码。
/// </summary>
public class GameFeedbackRouter : MonoBehaviour
{
    [Header("音频播放器（留空时若有剪辑会自动挂载）")]
    [SerializeField] private AudioSource sfxSource;

    [Header("关键节点音效槽位（按需拖入 .wav / .ogg 即可生效）")]
    [SerializeField] private AudioClip sfxMessageSent;
    [SerializeField] private AudioClip sfxIncomingMessage;
    [SerializeField] private AudioClip sfxBarrierBroken;
    [SerializeField] private AudioClip sfxBacklash;
    [SerializeField] private AudioClip sfxPartnerDangerHit;
    [SerializeField] private AudioClip sfxBattleCompleted;
    [SerializeField] private AudioClip sfxBattleFailed;
    [SerializeField] private AudioClip sfxStageChanged;

    private const string MusicKey = "Distance.Music";
    private const string EffectsKey = "Distance.Effects";
    private AudioSource music;
    private bool enteredGame;
    private float nextNotice;
    private float softenUntil;
    public static float MusicLevel { get; private set; }
    public static float EffectsLevel { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void LoadLevels()
    {
        MusicLevel = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicKey, .4f));
        EffectsLevel = Mathf.Clamp01(PlayerPrefs.GetFloat(EffectsKey, .65f));
    }

    public static void SetMusic(float value)
    {
        MusicLevel = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(MusicKey, MusicLevel);
    }

    public static void SetEffects(float value)
    {
        EffectsLevel = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(EffectsKey, EffectsLevel);
    }

    private void Awake()
    {
        LoadLevels();
        if (!sfxSource)
        {
            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.spatialBlend = 0;
        }
        if (!sfxIncomingMessage) sfxIncomingMessage = Resources.Load<AudioClip>("Audio/Inbox");
        if (!sfxBarrierBroken) sfxBarrierBroken = Resources.Load<AudioClip>("Audio/Release");
        if (!sfxBattleCompleted) sfxBattleCompleted = Resources.Load<AudioClip>("Audio/Understood");
        music = gameObject.AddComponent<AudioSource>();
        music.playOnAwake = false;
        music.spatialBlend = 0;
        music.loop = true;
        music.volume = 0;
    }

    public void BeginMusic()
    {
        if (enteredGame || !music) return;
        enteredGame = true;
        music.clip = Resources.Load<AudioClip>("Audio/RainNight");
        if (music.clip && isActiveAndEnabled) music.Play();
    }

    private void Update()
    {
        if (!enteredGame || !music) return;
        float target = MusicLevel * (Time.unscaledTime < softenUntil ? .20f : .38f);
        music.volume = Mathf.MoveTowards(music.volume, target,
            Time.unscaledDeltaTime * (target < music.volume ? .65f : .25f));
    }

    private void OnEnable()
    {
        if (enteredGame && music && music.clip && !music.isPlaying)
        {
            if (music.timeSamples > 0) music.UnPause();
            else music.Play();
        }
        GameEventBus.Subscribe<IncomingMessageEvent>(HandleIncomingMessage);
        GameEventBus.Subscribe<BattleMessageSentEvent>(HandleBattleMessageSent);
        GameEventBus.Subscribe<BattlePartnerTurnEvent>(HandlePartnerTurn);
        GameEventBus.Subscribe<BattleFinishedEvent>(HandleBattleFinished);
        GameEventBus.Subscribe<StageChangedEvent>(HandleStageChanged);
    }

    private void OnDisable()
    {
        if (music) music.Pause();
        GameEventBus.Unsubscribe<IncomingMessageEvent>(HandleIncomingMessage);
        GameEventBus.Unsubscribe<BattleMessageSentEvent>(HandleBattleMessageSent);
        GameEventBus.Unsubscribe<BattlePartnerTurnEvent>(HandlePartnerTurn);
        GameEventBus.Unsubscribe<BattleFinishedEvent>(HandleBattleFinished);
        GameEventBus.Unsubscribe<StageChangedEvent>(HandleStageChanged);
    }

    private void HandleIncomingMessage(IncomingMessageEvent evt)
    {
        if (evt.IsCurrentlyOpen) return;
        // 一串后台来信只响第一声。
        if (Time.unscaledTime >= nextNotice || evt.IsNewConversation)
            PlaySfx(sfxIncomingMessage);
        nextNotice = Time.unscaledTime + 4f;
    }

    private void HandleBattleMessageSent(BattleMessageSentEvent evt)
    {
        if (evt.ZeroBarrierJustUnlocked && sfxBarrierBroken != null)
            PlaySfx(sfxBarrierBroken);
        else if (evt.Result != null && evt.Result.FitState == DistanceFitState.Backlash && sfxBacklash != null)
            PlaySfx(sfxBacklash);
        else
            PlaySfx(sfxMessageSent);
    }

    private void HandlePartnerTurn(BattlePartnerTurnEvent evt)
    {
        if (evt.Result != null && evt.Result.Hit)
            PlaySfx(sfxPartnerDangerHit);
    }

    private void HandleBattleFinished(BattleFinishedEvent evt)
    {
        if (evt.Outcome == SessionOutcome.Completed && EffectsLevel > 0f)
            softenUntil = Time.unscaledTime + 1.6f;
        PlaySfx(evt.Outcome == SessionOutcome.Completed ? sfxBattleCompleted : sfxBattleFailed);
    }

    private void HandleStageChanged(StageChangedEvent evt)
    {
        PlaySfx(sfxStageChanged);
    }

    private void PlaySfx(AudioClip clip)
    {
        if (!clip || !sfxSource || AudioListener.pause || EffectsLevel <= 0f) return;
        sfxSource.PlayOneShot(clip, EffectsLevel * .38f);
    }
}
