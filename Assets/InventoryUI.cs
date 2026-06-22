using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Manages the visual inventory panel for one player.
/// Put this on the panel root that also has the CanvasGroup.
/// Each slot should have an InventorySlotUI component and an Image.
/// </summary>
public class InventoryUI : MonoBehaviour
{
    [Header("Slot UI components (one per slot)")]
    [SerializeField] private InventorySlotUI[] slotUIs;

    [Header("Active highlight frame")]
    [SerializeField] private GameObject activeFrame;

    [Header("CanvasGroup on this panel — REQUIRED")]
    [SerializeField] private CanvasGroup canvasGroup;

    private void Awake()
    {
        CacheReferences();
        SetActivePlayer(false, false);
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (!Application.isPlaying)
            CacheReferences();
    }
#endif

    private void CacheReferences()
    {
        if (slotUIs != null && slotUIs.Length > 1)
        {
            Array.Sort(slotUIs, (a, b) =>
            {
                if (a == null && b == null) return 0;
                if (a == null) return 1;
                if (b == null) return -1;
                return a.transform.GetSiblingIndex().CompareTo(b.transform.GetSiblingIndex());
            });
        }
    }
    public void Rebuild(InventoryRack rack)
    {
        CacheReferences();

        if (slotUIs == null)
            return;

        for (int i = 0; i < slotUIs.Length; i++)
        {
            var slotUI = slotUIs[i];
            if (slotUI == null)
                continue;

            bool hasPiece = rack != null && rack.TryGetPiece(i, out _);

            slotUI.gameObject.SetActive(true);

            var image = slotUI.GetComponent<Image>();
            if (image != null)
            {
                image.enabled = hasPiece;
                image.raycastTarget = hasPiece;
            }
        }
    }

    public void SetActivePlayer(bool active, bool interactable)
    {
        if (activeFrame != null)
            activeFrame.SetActive(active);

        if (canvasGroup == null)
            return;

        canvasGroup.alpha = active ? 1f : 0.45f;

        canvasGroup.interactable = active && interactable;
        canvasGroup.blocksRaycasts = active && interactable;
    }
    public void Initialize(InventoryRack rack)
    {
        CacheReferences();

        if (slotUIs == null) return;

        for (int i = 0; i < slotUIs.Length; i++)
        {
            slotUIs[i].Setup(rack, i);
        }
    }
}