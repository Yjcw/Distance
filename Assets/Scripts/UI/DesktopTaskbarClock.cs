using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 暮色桌面底部 36px 任务栏右下角系统托盘时钟：
/// 驱动 GameClockService 随游玩缓慢流逝，并同步显示当前故事时间与日期。
/// </summary>
public class DesktopTaskbarClock : MonoBehaviour
{
    [SerializeField] private Text clockText;

    private void OnEnable()
    {
        GameClockService.ClockChanged += RefreshDisplay;
        RefreshDisplay();
    }

    private void OnDisable()
    {
        GameClockService.ClockChanged -= RefreshDisplay;
    }

    private void Update()
    {
        if (!Application.isPlaying) return;
        GameClockService.Tick(Time.unscaledDeltaTime);
    }

    public void RefreshDisplay()
    {
        if (clockText == null) return;
        clockText.font = UIFontHelper.ResolveDefaultFont();
        clockText.text = $"{GameClockService.CurrentTimeText}   {GameClockService.CurrentDateText}";
    }
}
