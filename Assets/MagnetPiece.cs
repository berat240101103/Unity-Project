using Unity.Netcode;
using UnityEngine;

public class MagnetPiece : MonoBehaviour
{
    public int Owner { get; private set; }
    public bool IsInInventory { get; private set; } = true;

    Rigidbody rb;
    Collider[] cols;
    MagneticForce force;
    MagnetCollision collision;
    Renderer[] rends;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        cols = GetComponentsInChildren<Collider>(true);
        force = GetComponent<MagneticForce>();
        collision = GetComponent<MagnetCollision>();
        rends = GetComponentsInChildren<Renderer>(true);
    }

    public void ApplyBoardState(Vector3 pos, Quaternion rot)
    {
        transform.SetParent(null, true);
        IsInInventory = false;
        transform.SetPositionAndRotation(pos, rot);

        if (rb != null)
        {
            rb.isKinematic = false;
            rb.detectCollisions = true;
            rb.constraints = RigidbodyConstraints.FreezeRotation;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.WakeUp();
        }

        foreach (var c in cols)
            c.enabled = true;

        if (collision != null)
        {
            collision.ResetCollisionState();
            collision.enabled = true;
        }

        if (force != null)
        {
            force.enabled = true;
            force.SetBoardActive(true);
        }

        enabled = true;
        Physics.SyncTransforms();
        SetVisible(true);
    }
    public void SetNorthPoleUp(bool value)
    {
        var mf = GetComponent<MagneticForce>();
        if (mf != null)
            mf.northPoleUp = value;
    }

    public void ApplyInventoryState(int owner, Transform slotTransform)
    {
        Owner = owner;
        IsInInventory = true;
        transform.SetPositionAndRotation(slotTransform.position, slotTransform.rotation);

        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;
            rb.detectCollisions = false;
            rb.constraints = RigidbodyConstraints.None;
            rb.WakeUp();
        }

        foreach (var c in cols)
            c.enabled = false;

        if (force != null)
        {
            force.SetBoardActive(false);
            force.enabled = false;
        }

        if (collision != null)
        {
            collision.ResetCollisionState();
            collision.enabled = false;
        }

        Physics.SyncTransforms();
        SetVisible(true);
    }

    public void PutInInventory(int owner, Transform slotTransform)
    {
        ApplyInventoryState(owner, slotTransform);
    }
    public void PutOnBoard(Vector3 worldPos)
    {
        transform.SetParent(null, true);

        ApplyBoardState(
            new Vector3(worldPos.x, 0.15f, worldPos.z),
            Quaternion.identity
        );
    }

    public void BeginCarry()
    {
        SetVisible(false);
        if (rb != null)
        {
            rb.isKinematic = true;
            rb.detectCollisions = false;
        }
    }

    public void CancelCarry()
    {
        SetVisible(true);
        if (rb != null)
        {
            rb.isKinematic = true;
            rb.detectCollisions = false;
        }
    }

    void SetInventoryState(bool inInventory)
    {
        if (rb != null)
        {
            if (!inInventory)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }

            rb.isKinematic = inInventory;
            rb.detectCollisions = !inInventory;
        }

        foreach (var c in cols)
            c.enabled = !inInventory;
        if (force != null)
            force.SetBoardActive(!inInventory);

        if (collision != null)
            collision.ResetCollisionState();
    }

    void SetVisible(bool visible)
    {
        if (rends == null) return;

        foreach (var r in rends)
            r.enabled = visible;
    }

}