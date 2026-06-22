using UnityEngine;
using UnityEngine.EventSystems;

public class InventorySlotUI : MonoBehaviour,
    IPointerDownHandler,
    IDragHandler,
    IPointerUpHandler
{
    [SerializeField] private InventoryRack rack;
    [SerializeField] private int slotIndex = -1;

    private bool dragStarted = false;

    public int SlotIndex => slotIndex;

    public void Setup(InventoryRack targetRack, int index)
    {
        rack = targetRack;
        slotIndex = index;
        dragStarted = false;
    }

    public void SetRack(InventoryRack targetRack)
    {
        rack = targetRack;
        dragStarted = false;
    }

    public void OnPointerDown(PointerEventData e)
    {
        if (rack == null || slotIndex < 0) return;
        if (MagnetPlacer.Instance == null) return;
        dragStarted = MagnetPlacer.Instance.BeginDragFromSlot(rack, slotIndex);
    }

    public void OnDrag(PointerEventData e)
    {
        if (!dragStarted) return;
        MagnetPlacer.Instance?.OnDrag(e.position);
    }

    public void OnPointerUp(PointerEventData e)
    {
        if (!dragStarted) return;

        dragStarted = false;
        MagnetPlacer.Instance?.OnDrop(e.position);
    }
    void OnDisable()
    {
        if (!dragStarted)
            return;

        dragStarted = false;
        MagnetPlacer.Instance?.ForceCleanup();
    }
}