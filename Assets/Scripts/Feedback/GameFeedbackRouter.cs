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

    private void OnEnable()
    {
        GameEventBus.Subscribe<IncomingMessageEvent>(HandleIncomingMessage);
        GameEventBus.Subscribe<BattleMessageSentEvent>(HandleBattleMessageSent);
        GameEventBus.Subscribe<BattlePartnerTurnEvent>(HandlePartnerTurn);
        GameEventBus.Subscribe<BattleFinishedEvent>(HandleBattleFinished);
        GameEventBus.Subscribe<StageChangedEvent>(HandleStageChanged);
    }

    private void OnDisable()
    {
        GameEventBus.Unsubscribe<IncomingMessageEvent>(HandleIncomingMessage);
        GameEventBus.Unsubscribe<BattleMessageSentEvent>(HandleBattleMessageSent);
        GameEventBus.Unsubscribe<BattlePartnerTurnEvent>(HandlePartnerTurn);
        GameEventBus.Unsubscribe<BattleFinishedEvent>(HandleBattleFinished);
        GameEventBus.Unsubscribe<StageChangedEvent>(HandleStageChanged);
    }

    private void HandleIncomingMessage(IncomingMessageEvent evt)
    {
        if (!evt.IsCurrentlyOpen)
            PlaySfx(sfxIncomingMessage);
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
        PlaySfx(evt.Outcome == SessionOutcome.Completed ? sfxBattleCompleted : sfxBattleFailed);
    }

    private void HandleStageChanged(StageChangedEvent evt)
    {
        PlaySfx(sfxStageChanged);
    }

    private void PlaySfx(AudioClip clip)
    {
        if (clip == null) return;
        if (sfxSource == null)
        {
            sfxSource = GetComponent<AudioSource>();
            if (sfxSource == null) sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
        }
        sfxSource.PlayOneShot(clip);
    }
}
