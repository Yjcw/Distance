using System;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 弹窗右下角自由缩放抓手：
/// 挂载在 WindowCard 右下角热区上，拖动时回传 Canvas 空间增量。
/// </summary>
public class PopupResizeCornerHandle : MonoBehaviour, IDragHandler
{
    public event Action<Vector2> Resized;

    private Canvas rootCanvas;

    private void Awake()
    {
        rootCanvas = GetComponentInParent<Canvas>();
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        float scale = (rootCanvas != null && rootCanvas.scaleFactor > 0.001f) ? rootCanvas.scaleFactor : 1f;
        Resized?.Invoke(eventData.delta / scale);
    }
}
