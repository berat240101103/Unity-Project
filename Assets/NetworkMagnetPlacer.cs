using UnityEngine;
using Unity.Netcode;

public class NetworkMagnetPlacer : MagnetPlacer
{
    [SerializeField] private NetworkGameManager netGM;
    private bool onlineMode;

    protected override void Awake()
    {
        base.Awake();
        Instance = this;

        if (netGM == null)
            netGM = FindFirstObjectByType<NetworkGameManager>();

        onlineMode = netGM != null;
    }

    public override bool BeginDragFromSlot(InventoryRack rack, int slotIndex)
    {
        if (!onlineMode)
            return base.BeginDragFromSlot(rack, slotIndex);

        if (netGM == null) return false;
        if (!netGM.CanLocalPlayerPlace()) return false;
        if (rack == null) return false;

        if (!rack.TryGetPiece(slotIndex, out var piece)) return false;

        carriedPiece = piece;
        sourceRack = rack;
        sourceSlotIndex = slotIndex;
        dragging = true;

        carriedPiece.BeginCarry();

        if (ghostPrefab != null)
        {
            previewGhost = Instantiate(ghostPrefab);
            ApplyGhostColor(true);
        }

        return true;
    }

    public override void OnDrag(Vector2 screenPos)
    {
        if (!onlineMode)
        {
            base.OnDrag(screenPos);
            return;
        }

        if (!dragging || previewGhost == null) return;
        if (netGM == null || netGM.circleBoard == null) return;

        if (RaycastToBoard(screenPos, out Vector3 world))
        {
            previewGhost.transform.position = new Vector3(world.x, 0.15f, world.z);
            ApplyGhostColor(netGM.circleBoard.IsInsideCircle(world));
        }
    }

    public override void OnDrop(Vector2 screenPos)
    {
        if (!onlineMode)
        {
            base.OnDrop(screenPos);
            return;
        }

        if (!dragging)
            return;

        if (netGM == null || carriedPiece == null)
        {
            ResetToRack();
            CleanupDrag(true);
            return;
        }

        if (!RaycastToBoard(screenPos, out Vector3 worldPos) ||
            !(netGM.circleBoard != null && netGM.circleBoard.IsInsideCircle(worldPos)))
        {
            ResetToRack();
            CleanupDrag(true);
            return;
        }

        bool success = netGM.TryPlaceMagnet(carriedPiece, worldPos);
        if (!success)
        {
            ResetToRack();
            CleanupDrag(true);
            return;
        }

        CleanupDrag(false);
    }

    protected void CleanupDrag(bool restorePiece)
    {
        if (previewGhost != null)
        {
            Destroy(previewGhost);
            previewGhost = null;
        }

        if (restorePiece && carriedPiece != null)
            carriedPiece.CancelCarry();

        carriedPiece = null;
        sourceRack = null;
        sourceSlotIndex = -1;
        dragging = false;
        ghostSpawned = false;
    }
}