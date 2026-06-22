using UnityEngine;
using System.Collections.Generic;

public class MagneticForce : MonoBehaviour
{
    public float strength = 10f;
    public float minDistance = 0.3f;
    public bool northPoleUp = true;

    public int Polarity => northPoleUp ? 1 : -1;

    Rigidbody rb;
    MagnetPiece piece;

    bool activeOnBoard = false;
    static readonly List<MagneticForce> active = new();

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        piece = GetComponent<MagnetPiece>();
    }

    public void SetBoardActive(bool value)
    {
        activeOnBoard = value;

        if (value)
        {
            if (!active.Contains(this))
                active.Add(this);
        }
        else
        {
            active.Remove(this);
        }
    }
    void OnCollisionEnter(Collision col)
    {
        var other = col.gameObject.GetComponent<MagnetPiece>();
        if (other == null) return;

        // Local
        GameManager.Instance?.OnMagnetsCollide(piece, other);

        // Online
        NetworkGameManager nm = FindAnyObjectByType<NetworkGameManager>();
        nm?.OnMagnetsCollideServer(piece, other);
    }

    void FixedUpdate()
    {
        if (!activeOnBoard) return;
        if (piece != null && piece.IsInInventory) return;
        if (rb == null || rb.isKinematic) return;

        foreach (var other in active)
        {
            if (other == null || other == this) continue;
            if (!other.activeOnBoard) continue;
            if (other.piece != null && other.piece.IsInInventory) continue;
            if (other.rb == null) continue;

            Vector3 dir = transform.position - other.transform.position;
            float dist = Mathf.Max(dir.magnitude, minDistance);
            float sign = Polarity == other.Polarity ? 1f : -1f;

            rb.AddForce(dir.normalized * sign * strength / (dist * dist), ForceMode.Force);
        }
    }
}