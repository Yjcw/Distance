using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>线索弹窗共用的遮罩、关闭与淡入淡出。保留文字的原始像素比例。</summary>
public abstract class CluePopupView : MonoBehaviour
{
    [SerializeField] private Button backdrop;
    [SerializeField] private Button closeButton;
    [SerializeField] private CanvasGroup backdropGroup;
    [SerializeField] private CanvasGroup cardGroup;
    [SerializeField] private GameObject modalRoot;
    private bool closing;
    private float elapsed;
    private float startAlpha;
    [SerializeField] private float openDuration = 0.20f;
    [SerializeField] private float closeDuration = 0.14f;
    public bool IsVisible => modalRoot.activeSelf && !closing;

    protected virtual void Awake()
    {
        backdrop.onClick.AddListener(Hide);
        closeButton.onClick.AddListener(Hide);
        HideImmediate();
    }

    protected void Open()
    {
        transform.SetAsLastSibling();
        modalRoot.SetActive(true);
        closing = false;
        cardGroup.interactable = true;
        cardGroup.alpha = backdropGroup.alpha = 0f;
        elapsed = 0f;
        enabled = true;
    }

    public void Hide()
    {
        if (!IsVisible) return;
        closing = true;
        cardGroup.interactable = false;
        startAlpha = cardGroup.alpha;
        elapsed = 0f;
        enabled = true;
    }

    public void HideImmediate()
    {
        modalRoot.SetActive(false);
        closing = false;
        enabled = false;
    }

    protected virtual void Update()
    {
        if (elapsed < 0f) return;
        elapsed += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(elapsed / (closing ? closeDuration : openDuration));
        cardGroup.alpha = backdropGroup.alpha = closing ? startAlpha * (1f - t * t) : 1f - Mathf.Pow(1f - t, 3f);
        if (t >= 1f)
        {
            if (closing) HideImmediate();
            else elapsed = -1f;
        }
    }

    protected static void ClearSelection()
    {
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }
}
