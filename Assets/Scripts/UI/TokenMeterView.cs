using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 图形化 Token 晶体能量槽视图：
/// 用六边形发光晶体球直观展示当前/上限 Token，并在悬停候选消息卡时脉动预扣对应颗数的晶体（或红闪提示不足）。
/// </summary>
public class TokenMeterView : MonoBehaviour
{
    [Header("晶体贴图")]
    [SerializeField] private Sprite filledOrbSprite;
    [SerializeField] private Sprite emptyOrbSprite;
    [SerializeField] private Sprite previewSpendOrbSprite;
    [SerializeField] private Sprite insufficientOrbSprite;

    [Header("节点引用（预建 6 颗晶体槽以支持任意 1~6 Token 上限）")]
    [SerializeField] private Image[] orbImages;
    [SerializeField] private Text countText;

    private int cachedCurrent = 3;
    private int cachedMax = 3;
    private int cachedPreviewCost;
    private bool[] pulsingMask = new bool[6];

    private static readonly Color TextNormal = new Color(0.149f, 0.376f, 0.839f, 1f);
    private static readonly Color TextPreview = new Color(0.800f, 0.502f, 0.055f, 1f);
    private static readonly Color TextInsufficient = new Color(0.839f, 0.251f, 0.275f, 1f);

    public void SetupReferences(
        Sprite spFilled,
        Sprite spEmpty,
        Sprite spPreview,
        Sprite spInsufficient,
        Image[] orbs,
        Text countLabel)
    {
        filledOrbSprite = spFilled;
        emptyOrbSprite = spEmpty;
        previewSpendOrbSprite = spPreview;
        insufficientOrbSprite = spInsufficient;
        orbImages = orbs;
        countText = countLabel;
        if (orbs != null) pulsingMask = new bool[orbs.Length];
    }

    public void Refresh(int currentTokens, int maxTokens)
    {
        cachedCurrent = Mathf.Max(0, currentTokens);
        cachedMax = Mathf.Clamp(maxTokens, 1, orbImages != null && orbImages.Length > 0 ? orbImages.Length : 6);
        ApplyVisuals();
    }

    public void SetPreviewSpend(int previewCost)
    {
        cachedPreviewCost = Mathf.Max(0, previewCost);
        ApplyVisuals();
    }

    private void ApplyVisuals()
    {
        if (orbImages == null || orbImages.Length == 0) return;
        if (pulsingMask == null || pulsingMask.Length != orbImages.Length)
            pulsingMask = new bool[orbImages.Length];

        bool insufficient = cachedPreviewCost > cachedCurrent;
        int previewStartIdx = Mathf.Max(0, cachedCurrent - cachedPreviewCost);

        for (int i = 0; i < orbImages.Length; i++)
        {
            Image orb = orbImages[i];
            if (orb == null) continue;

            bool active = i < cachedMax;
            orb.gameObject.SetActive(active);
            pulsingMask[i] = false;
            orb.rectTransform.localScale = Vector3.one;
            if (!active) continue;

            if (insufficient && i < cachedPreviewCost)
            {
                orb.sprite = insufficientOrbSprite != null ? insufficientOrbSprite : filledOrbSprite;
                pulsingMask[i] = true;
            }
            else if (i < cachedCurrent)
            {
                bool willSpend = cachedPreviewCost > 0 && i >= previewStartIdx;
                orb.sprite = willSpend && previewSpendOrbSprite != null ? previewSpendOrbSprite : filledOrbSprite;
                pulsingMask[i] = willSpend;
            }
            else
            {
                orb.sprite = emptyOrbSprite;
            }
            orb.color = Color.white;
        }

        if (countText != null)
        {
            if (insufficient)
            {
                countText.text = $"{cachedCurrent}/{cachedMax}";
                countText.color = TextInsufficient;
            }
            else if (cachedPreviewCost > 0)
            {
                int after = Mathf.Max(0, cachedCurrent - cachedPreviewCost);
                countText.text = $"{after}/{cachedMax}";
                countText.color = TextPreview;
            }
            else
            {
                countText.text = $"{cachedCurrent}/{cachedMax}";
                countText.color = TextNormal;
            }
        }
    }

    private void Update()
    {
        if (!Application.isPlaying || orbImages == null) return;
        float pulse = 1f + Mathf.Sin(Time.unscaledTime * 8.5f) * 0.11f;
        for (int i = 0; i < orbImages.Length && i < pulsingMask.Length; i++)
        {
            if (pulsingMask[i] && orbImages[i] != null && orbImages[i].gameObject.activeSelf)
            {
                orbImages[i].rectTransform.localScale = Vector3.one * pulse;
            }
        }
    }
}
