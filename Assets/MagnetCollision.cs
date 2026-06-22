using Unity.Netcode;
using UnityEngine;

public class MagnetCollision : MonoBehaviour
{
    bool reported = false;

    NetworkGameManager netGM;

    void Start()
    {
        netGM = FindAnyObjectByType<NetworkGameManager>();
    }

    public void ResetCollisionState()
    {
        reported = false;
    }

    void OnCollisionEnter(Collision col)
    {
        if (reported) return;

        var myPiece = GetComponentInParent<MagnetPiece>();
        var otherPiece = col.gameObject.GetComponentInParent<MagnetPiece>();

        if (myPiece == null || otherPiece == null || myPiece == otherPiece)
            return;

        if (myPiece.IsInInventory || otherPiece.IsInInventory)
            return;

        reported = true;

        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
        {
            if (NetworkManager.Singleton.IsServer)
                FindFirstObjectByType<NetworkGameManager>()?.OnMagnetsCollideServer(myPiece, otherPiece);
            return;
        }

        GameManager.Instance?.OnMagnetsCollide(myPiece, otherPiece);
    }
}