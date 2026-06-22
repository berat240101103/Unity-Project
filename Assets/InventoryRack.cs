using UnityEngine;
using System.Collections.Generic;

public class InventoryRack : MonoBehaviour
{
    [Header("Grid (5 columns x 4 rows = 20 slots)")]
    public int columns = 5;
    public int rows = 4;
    public float spacingX = 0.5f;
    public float spacingZ = 0.5f;

    [Header("Slot root (leave empty to use this transform)")]
    public Transform slotRoot;

    // Dictionary-based occupancy — avoids relying on transform.childCount,
    // which broke when NetworkObject parenting was restricted.
    readonly Dictionary<int, MagnetPiece> slotOccupants = new();
    readonly Dictionary<MagnetPiece, int> pieceToSlot = new();

    public List<Transform> slots = new();

    readonly List<MagnetPiece> inRack = new();
    public int Count => inRack.Count;

    void Awake() => BuildSlots();

    [ContextMenu("Build Slots")]
    public void BuildSlots()
    {
        if (slotRoot == null) slotRoot = transform;

        ClearOldSlots();
        slots.Clear();
        slotOccupants.Clear();
        pieceToSlot.Clear();
        inRack.Clear();

        float startX = -((columns - 1) * spacingX) * 0.5f;
        float startZ = ((rows - 1) * spacingZ) * 0.5f;
        int index = 0;

        for (int z = 0; z < rows; z++)
        {
            for (int x = 0; x < columns; x++)
            {
                var go = new GameObject($"Slot_{index:00}");
                go.transform.SetParent(slotRoot, false);
                go.transform.localPosition = new Vector3(
                    startX + x * spacingX, 0.6f, startZ - z * spacingZ);
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
                slots.Add(go.transform);
                index++;
            }
        }
    }

    void ClearOldSlots()
    {
        if (slotRoot == null) return;
        for (int i = slotRoot.childCount - 1; i >= 0; i--)
        {
            var c = slotRoot.GetChild(i);
            if (c.name.StartsWith("Slot_"))
                Destroy(c.gameObject);
        }
    }

    // ?? Slot queries ?????????????????????????????????????????????????

    int GetFreeSlotIndex()
    {
        for (int i = 0; i < slots.Count; i++)
            if (!slotOccupants.ContainsKey(i)) return i;
        return -1;
    }

    // ?? Place in first free slot ?????????????????????????????????????

    public bool TryPlacePieceInFirstFreeSlot(MagnetPiece piece, int owner)
    {
        int index = GetFreeSlotIndex();
        if (piece == null || index < 0) return false;

        slotOccupants[index] = piece;
        pieceToSlot[piece] = index;

        if (!inRack.Contains(piece))
            inRack.Add(piece);

        piece.ApplyInventoryState(owner, slots[index]);
        return true;
    }

    public bool TryPlacePieceInFirstFreeSlot(
    MagnetPiece piece,
    int owner,
    out int slotIndex)
    {
        slotIndex = GetFreeSlotIndex();

        if (piece == null || slotIndex < 0)
            return false;

        slotOccupants[slotIndex] = piece;
        pieceToSlot[piece] = slotIndex;

        if (!inRack.Contains(piece))
            inRack.Add(piece);

        piece.ApplyInventoryState(owner, slots[slotIndex]);
        return true;
    }

    // ?? Place in a specific slot (used by cancel-drag) ???????????????

    public bool TryPlacePieceInSpecificSlot(MagnetPiece piece, int slotIndex, int owner)
    {
        if (piece == null) return false;
        if (slotIndex < 0 || slotIndex >= slots.Count) return false;
        if (slotOccupants.ContainsKey(slotIndex)) return false;

        slotOccupants[slotIndex] = piece;
        pieceToSlot[piece] = slotIndex;

        if (!inRack.Contains(piece)) inRack.Add(piece);
        piece.PutInInventory(owner, slots[slotIndex]);
        return true;
    }

    // ?? Remove a piece (call when it goes to the board) ??????????????

    public void RemoveFromRack(MagnetPiece piece)
    {
        inRack.Remove(piece);

        if (pieceToSlot.TryGetValue(piece, out int index))
        {
            pieceToSlot.Remove(piece);
            slotOccupants.Remove(index);
        }
    }

    // ?? Query helpers ????????????????????????????????????????????????

    public bool Contains(MagnetPiece piece)
        => piece != null && pieceToSlot.ContainsKey(piece);

    public bool TryGetPiece(int slotIndex, out MagnetPiece piece)
    {
        if (slotOccupants.TryGetValue(slotIndex, out piece))
            return piece != null;

        piece = null;
        return false;
    }

    public int GetFreeSlotIndexPublic()
    {
        for (int i = 0; i < slots.Count; i++)
            if (!slotOccupants.ContainsKey(i))
                return i;
        return -1;
    }

    public void ForcePlacePiece(MagnetPiece piece, int slotIndex, int owner)
    {
        if (piece == null) return;
        if (slotIndex < 0 || slotIndex >= slots.Count) return;

        slotOccupants[slotIndex] = piece;
        pieceToSlot[piece] = slotIndex;

        if (!inRack.Contains(piece))
            inRack.Add(piece);

        piece.ApplyInventoryState(owner, slots[slotIndex]);
    }

    public void ForceRemovePiece(MagnetPiece piece)
    {
        if (piece == null) return;

        inRack.Remove(piece);

        if (pieceToSlot.TryGetValue(piece, out int index))
        {
            pieceToSlot.Remove(piece);
            slotOccupants.Remove(index);
        }
    }
    public void RegisterPieceOnly(MagnetPiece piece, int slotIndex)
    {
        if (piece == null) return;
        if (slotIndex < 0 || slotIndex >= slots.Count) return;

        slotOccupants[slotIndex] = piece;
        pieceToSlot[piece] = slotIndex;

        if (!inRack.Contains(piece))
            inRack.Add(piece);
    }

    public bool TryGetFirstAvailablePiece(out MagnetPiece piece, out int slotIndex)
    {
        piece = null;
        slotIndex = -1;

        // Iterate in slot order (ascending index) for determinism
        for (int i = 0; i < slots.Count; i++)
        {
            if (!slotOccupants.TryGetValue(i, out var p) || p == null) continue;
            piece = p;
            slotIndex = i;
            return true;
        }
        return false;
    }
}