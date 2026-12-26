using UnityEngine;
using UnityEngine.UI;

public sealed class DraftMergeGroupView : MonoBehaviour
{
    [SerializeField] private Image frame;
    [SerializeField] private Image mergeTag;
    [SerializeField] private Text label;

    public void Bind(DraftPacketPreview packet)
    {
        frame.color = mergeTag.color = MessageCardStyleSetSO.GetDefaultCardColor(packet.PrimaryColor);
        label.text = $"合×{packet.Slots.Count}";
    }
}
