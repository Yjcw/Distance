using UnityEngine;
using UnityEngine.UI;

[System.Serializable]
public sealed class CluePill
{
    [SerializeField] private Image background;
    [SerializeField] private Text label;
    private static readonly Color AccentAmberBg = new Color(0.996f, 0.953f, 0.780f, 1f);
    private static readonly Color AccentAmberFg = new Color(0.706f, 0.325f, 0.035f, 1f);
    private static readonly Color AccentEmeraldBg = new Color(0.863f, 0.988f, 0.906f, 1f);
    private static readonly Color AccentEmeraldFg = new Color(0.016f, 0.471f, 0.341f, 1f);

    public void Set(string text, Color bg, Color fg)
    {
        background.gameObject.SetActive(!string.IsNullOrWhiteSpace(text));
        background.color = bg;
        label.color = fg;
        label.text = text;
    }

    public void SetCost(int turns) => SetCost(background, label, turns);

    public static void SetCost(Image bg, Text text, int turns)
    {
        bg.color = turns > 0 ? AccentAmberBg : AccentEmeraldBg;
        text.color = turns > 0 ? AccentAmberFg : AccentEmeraldFg;
        text.text = turns > 0 ? $"-{turns} 轮上下文" : "0 轮消耗";
    }
}
