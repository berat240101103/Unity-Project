using UnityEngine;

public class MagnetPlacer : MonoBehaviour
{

    public static MagnetPlacer Instance;

    [SerializeField] protected GameObject ghostPrefab;
    [SerializeField] protected Camera cam;

    protected GameObject previewGhost;
    protected MagnetPiece carriedPiece;
    protected InventoryRack sourceRack;
    protected int sourceSlotIndex = -1;
    protected bool dragging;
    protected bool ghostSpawned;
    protected virtual void Awake()
    {
        Instance = this;
        if (cam == null) cam = Camera.main;
    }


    public virtual bool BeginDragFromSlot(InventoryRack rack, int slotIndex)
    {
        if (dragging || ghostSpawned)
            ForceCleanup();

        if (GameManager.Instance == null) return false;
        if (!GameManager.Instance.CanCurrentPlayerPlaceMagnet()) return false;
        if (GameManager.Instance.IsSimulating) return false;
        if (rack == null) return false;

        if (GameManager.Instance.CurrentPlayer == 1 && rack != GameManager.Instance.p1Rack)
            return false;

        if (GameManager.Instance.CurrentPlayer == 2 && rack != GameManager.Instance.p2Rack)
            return false;

        if (!rack.TryGetPiece(slotIndex, out var piece) || piece == null)
            return false;

        carriedPiece = piece;
        sourceRack = rack;
        sourceSlotIndex = slotIndex;

        dragging = true;
        ghostSpawned = true;

        carriedPiece.BeginCarry();

        if (ghostPrefab != null)
        {
            previewGhost = Instantiate(ghostPrefab);
            ApplyGhostColor(true);
        }

        return true;
    }

    public void ForceCleanup()
    {
        if (previewGhost != null)
        {
            Destroy(previewGhost);
            previewGhost = null;
        }

        if (carriedPiece != null)
        {
            carriedPiece.CancelCarry();
        }

        carriedPiece = null;
        sourceRack = null;
        sourceSlotIndex = -1;
        dragging = false;
        ghostSpawned = false;
    }
    protected bool RaycastToBoard(Vector2 screenPos, out Vector3 hitPoint)
    {
        Ray ray = cam.ScreenPointToRay(screenPos);
        if (Physics.Raycast(ray, out RaycastHit hit, 100f))
        {
            hitPoint = hit.point;
            return true;
        }

        hitPoint = Vector3.zero;
        return false;
    }
    public virtual void OnDrag(Vector2 screenPos)
    {
        if (!dragging || previewGhost == null) return;
        if (GameManager.Instance?.board == null) return;

        if (RaycastToBoard(screenPos, out Vector3 world))
        {
            previewGhost.transform.position = new Vector3(world.x, 0.15f, world.z);
            ApplyGhostColor(GameManager.Instance.board.IsInsidePill(world));
        }
    }

    public virtual void OnDrop(Vector2 screenPos)
    {
        try
        {
            if (!dragging) return;

            Vector3 worldPos = Vector3.zero;

            bool landed =
                GameManager.Instance != null &&
                GameManager.Instance.board != null &&
                RaycastToBoard(screenPos, out worldPos) &&
                GameManager.Instance.board.IsInsidePill(worldPos);

            if (landed)
            {
                bool success = GameManager.Instance.TryPlaceMagnet(carriedPiece, worldPos);
                if (!success)
                    ResetToRack();
            }
            else
            {
                ResetToRack();
            }
        }
        finally
        {
            CleanupDrag();
        }
    }
    protected void ResetToRack()
    {
        if (sourceRack != null && carriedPiece != null)
        {
            sourceRack.TryPlacePieceInSpecificSlot(
                carriedPiece,
                sourceSlotIndex,
                carriedPiece.Owner);

            carriedPiece.CancelCarry();
        }
    }

    protected virtual void CleanupDrag()
    {
        if (previewGhost != null)
        {
            Destroy(previewGhost);
            previewGhost = null;
        }

        carriedPiece = null;
        sourceRack = null;
        sourceSlotIndex = -1;
        dragging = false;
        ghostSpawned = false;
    }

    protected void ApplyGhostColor(bool valid)
    {
        if (previewGhost == null) return;

        Color c = valid
            ? new Color(0.2f, 1f, 0.4f, 0.5f)
            : new Color(1f, 0.2f, 0.2f, 0.5f);

        foreach (var r in previewGhost.GetComponentsInChildren<Renderer>())
        {
            if (r == null) continue;
            var m = r.material;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            else if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }
    }
}