using Unity.VisualScripting;
using UnityEngine;

/// <summary>
/// Generates a flat circle mesh at runtime.
/// Attach to the board GameObject together with a MeshRenderer and MeshCollider.
/// </summary>
[RequireComponent(typeof(MeshFilter))]
[RequireComponent(typeof(MeshRenderer))]
[RequireComponent(typeof(MeshCollider))]
public class CircleBoard : MonoBehaviour
{
    [Header("Circle Shape")]
    [SerializeField] private float radius = 4f;
    [SerializeField] private int segments = 72;

    [Header("Auto Resize")]
    [SerializeField] private float baseRadius = 4f;
    [SerializeField] private float radiusPerExtraPlayer = 1.3f;
    [SerializeField] private int minPlayers = 2;

    public float Radius => radius;
    private Mesh runtimeMesh;
    public float GetRadius() => radius;

    void Awake() => GenerateMesh();
#if UNITY_EDITOR
    void OnValidate()
    {
        if (!Application.isPlaying)
            GenerateMesh();
    }
#endif

    public void SetRadius(float r)
    {
        r = Mathf.Max(0.5f, r);
        if (Mathf.Approximately(radius, r))
            return;

        radius = r;
        GenerateMesh();
    }

    public float CalculateBoardRadius(int playerCount)
    {
        return baseRadius +
               Mathf.Max(0, playerCount - minPlayers) * radiusPerExtraPlayer;
    }
    public void SetRadiusForPlayerCount(int playerCount)
    {
        float r = baseRadius + Mathf.Max(0, playerCount - minPlayers) * radiusPerExtraPlayer;
        SetRadius(r);
    }

    public bool IsInsideCircle(Vector3 worldPos)
    {
        Vector3 local = transform.InverseTransformPoint(worldPos);
        return local.x * local.x + local.z * local.z <= radius * radius;
    }

    private void GenerateMesh()
    {
        var mf = GetComponent<MeshFilter>();
        var col = GetComponent<MeshCollider>();
        if (mf == null) return;

        segments = Mathf.Max(3, segments);

        if (runtimeMesh == null)
        {
            runtimeMesh = new Mesh();
            runtimeMesh.name = "CircleMesh";
        }
        else
        {
            runtimeMesh.Clear();
        }

        var verts = new Vector3[segments + 1];
        var uvs = new Vector2[segments + 1];
        var tris = new int[segments * 3];

        verts[0] = Vector3.zero;
        uvs[0] = new Vector2(0.5f, 0.5f);

        for (int i = 0; i < segments; i++)
        {
            float angle = (float)i / segments * Mathf.PI * 2f;
            float x = Mathf.Sin(angle) * radius;
            float z = Mathf.Cos(angle) * radius;

            verts[i + 1] = new Vector3(x, 0f, z);
            uvs[i + 1] = new Vector2(x / (radius * 2f) + 0.5f, z / (radius * 2f) + 0.5f);

            tris[i * 3] = 0;
            tris[i * 3 + 1] = i + 1;
            tris[i * 3 + 2] = (i + 1) % segments + 1;
        }

        runtimeMesh.vertices = verts;
        runtimeMesh.triangles = tris;
        runtimeMesh.uv = uvs;

        runtimeMesh.RecalculateNormals();
        runtimeMesh.RecalculateBounds();

        mf.sharedMesh = runtimeMesh;

        if (col != null)
        {
            col.sharedMesh = null;
            col.sharedMesh = runtimeMesh;
        }
    }
    private void OnDestroy()
    {
        if (runtimeMesh != null)
        {
            Destroy(runtimeMesh);
            runtimeMesh = null;
        }
    }

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        int steps = 64;
        Vector3 prev = transform.position + new Vector3(0f, 0.01f, radius);

        for (int i = 1; i <= steps; i++)
        {
            float a = (float)i / steps * Mathf.PI * 2f;
            Vector3 next = transform.position +
                           new Vector3(Mathf.Sin(a) * radius, 0.01f, Mathf.Cos(a) * radius);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }
#endif
}