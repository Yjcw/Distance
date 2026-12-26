using System;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 弹窗标题栏拖动与双击最大化手柄：
/// 挂载在浏览器 WindowTabBar 上，把鼠标位移按 Canvas 缩放换算后交由外部弹窗移动窗口。
/// </summary>
public class PopupDragBarHandle : MonoBehaviour, IPointerDownHandler, IDragHandler
{
    public event Action<Vector2> Dragged;
    public event Action DoubleClicked;

    private Canvas rootCanvas;
    private float lastClickTime = -10f;
    private const float DoubleClickThreshold = 0.30f;

    private void Awake()
    {
        rootCanvas = GetComponentInParent<Canvas>();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        float now = Time.unscaledTime;
        if (now - lastClickTime <= DoubleClickThreshold)
        {
            lastClickTime = -10f;
            DoubleClicked?.Invoke();
        }
        else
        {
            lastClickTime = now;
        }
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        float scale = (rootCanvas != null && rootCanvas.scaleFactor > 0.001f) ? rootCanvas.scaleFactor : 1f;
        Dragged?.Invoke(eventData.delta / scale);
    }
}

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
