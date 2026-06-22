using System.Collections.Generic;
using UnityEngine;

public class OnlineSceneSetup : MonoBehaviour
{
    [Header("Board")]
    public CircleBoard circleBoard;

    [Header("Racks")]
    public InventoryRack[] racks;

    [Header("Camera")]
    public Camera sceneCamera;
    public Transform[] seatCameraAnchors;

    public float cameraBaseBoardRadius = 4f;
    public float cameraBaseDistance = 9f;

    [SerializeField] private Transform torusBorder;
    [SerializeField] private float torusBaseRadius = 4f;

    [SerializeField] private Transform[] seatCharacters;
    [SerializeField] private Transform[] seatRackTransforms;
    [SerializeField] private float baseBoardRadius = 4f;
    [SerializeField] private float baseCharacterDistance = 6f;

    private Vector3 torusInitialScale;
    private Vector3[] rackInitialPositions;
    float cameraHeight = 3.5f;
    void Awake()
    {
        if (torusBorder != null)
            torusInitialScale = torusBorder.localScale;

        if (seatCharacters != null)
        {
            foreach (var ch in seatCharacters)
                if (ch != null)
                    ch.gameObject.SetActive(false);
        }
        if (seatRackTransforms != null)
        {
            rackInitialPositions = new Vector3[seatRackTransforms.Length];

            for (int i = 0; i < seatRackTransforms.Length; i++)
            {
                if (seatRackTransforms[i] != null)
                    rackInitialPositions[i] =
                        seatRackTransforms[i].position;
            }
        }
    }
    public void ApplyLayout(int playerCount)
    {
        if (circleBoard != null)
            circleBoard.SetRadiusForPlayerCount(playerCount);

        UpdateTorusBorder();
        ArrangeSeatCharacters(playerCount);
        ArrangeRacks(playerCount);
    }
    void UpdateTorusBorder()
    {
        if (torusBorder == null || circleBoard == null) return;

        float targetRadius = circleBoard.GetRadius();
        float scaleMultiplier = targetRadius / torusBaseRadius;

        torusBorder.localScale = new Vector3(
            torusInitialScale.x * scaleMultiplier,
            torusInitialScale.y,
            torusInitialScale.z * scaleMultiplier
        );
    }

    public void ArrangeSeatCharacters(int playerCount)
    {
        if (circleBoard == null || seatCharacters == null)
            return;

        float radiusIncrease =
            circleBoard.GetRadius() - baseBoardRadius;

        float dist =
            baseCharacterDistance + radiusIncrease;

        float[] seatAngles = { 180f, 90f, 0f, 270f };

        for (int i = 0; i < seatCharacters.Length; i++)
        {
            var ch = seatCharacters[i];
            if (ch == null) continue;

            if (i >= playerCount)
            {
                ch.gameObject.SetActive(false);
                continue;
            }

            ch.gameObject.SetActive(true);

            float angleRad = seatAngles[i] * Mathf.Deg2Rad;

            Vector3 dir = new Vector3(
                Mathf.Sin(angleRad),
                0f,
                Mathf.Cos(angleRad)
            );

            Vector3 pos = circleBoard.transform.position + dir * dist;
            pos.y = ch.position.y;

            ch.position = pos;

            Vector3 lookDir = (circleBoard.transform.position - ch.position);
            lookDir.y = 0f;

            if (lookDir != Vector3.zero)
                ch.rotation = Quaternion.LookRotation(lookDir.normalized);

            ch.Rotate(0f, 180f, 0f);
        }
    }

    void ArrangeRacks(int playerCount)
    {
        if (circleBoard == null ||
            seatRackTransforms == null ||
            rackInitialPositions == null)
            return;

        Vector3 center = circleBoard.transform.position;

        for (int i = 0; i < seatRackTransforms.Length; i++)
        {
            var rack = seatRackTransforms[i];

            if (rack == null)
                continue;

            if (i >= playerCount)
            {
                rack.gameObject.SetActive(false);
                continue;
            }

            rack.gameObject.SetActive(true);

            Vector3 initialPos = rackInitialPositions[i];

            Vector3 dir =
                (initialPos - center).normalized;

            float initialDist =
                Vector3.Distance(center, initialPos);

            float radiusIncrease =
                circleBoard.GetRadius() - baseBoardRadius;

            float newDist =
                initialDist + radiusIncrease;

            Vector3 newPos =
                center + dir * newDist;

            newPos.y = initialPos.y;

            rack.position = newPos;
        }
    }
    public void SetupLocalCamera(int seat, int playerCount)
    {
        Debug.Log($"[CLIENT] SetupLocalCamera seat={seat}, playerCount={playerCount}");
        Camera cam = GetLocalCamera();

        if (cam == null)
        {
            Debug.LogError("No Main Camera found.");
            return;
        }
            
        int seatIndex = seat - 1;

        float radiusScale =
            circleBoard.GetRadius() / cameraBaseBoardRadius;

        float extraDistance =
            cameraBaseDistance * (radiusScale - 1f);

        if (seatCameraAnchors != null &&
            seatIndex < seatCameraAnchors.Length &&
            seatCameraAnchors[seatIndex] != null)
        {
            Transform anchor = seatCameraAnchors[seatIndex];

            Vector3 dir =
                (anchor.position - circleBoard.transform.position).normalized;

            cam.transform.position =
                anchor.position + dir * extraDistance;

            cam.transform.rotation = anchor.rotation;

            return;
        }

        // Fallback sistem
        float boardRadius = circleBoard.GetRadius();

        float angle = SeatAngle(seatIndex, playerCount);
        float dist = cameraBaseDistance * radiusScale;

        Vector3 pos = new Vector3(
            Mathf.Sin(angle) * dist,
            cameraHeight,
            Mathf.Cos(angle) * dist
        );

        cam.transform.position = pos;
        cam.transform.LookAt(circleBoard.transform.position);
    }
    Camera GetLocalCamera()
    {
        if (sceneCamera != null)
            return sceneCamera;

        Camera[] cams = FindObjectsByType<Camera>(FindObjectsSortMode.None);

        foreach (var cam in cams)
        {
            if (cam.enabled && cam.gameObject.activeInHierarchy)
                return cam;
        }

        return null;
    }

    public static float SeatAngle(int seatIndex, int totalPlayers)
        => (float)seatIndex / totalPlayers * Mathf.PI * 2f;
}