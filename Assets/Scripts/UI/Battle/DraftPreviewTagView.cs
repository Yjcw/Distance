using UnityEngine;
using UnityEngine.UI;

public sealed class DraftPreviewTagView : MonoBehaviour
{
    [SerializeField] private Image background;
    [SerializeField] private Image icon;
    [SerializeField] private Text label;

    public void Bind(string text, Color bg, Color fg, Sprite sprite)
    {
        background.color = bg;
        icon.gameObject.SetActive(sprite != null);
        icon.sprite = sprite;
        icon.color = label.color = fg;
        label.text = text;
    }
}
