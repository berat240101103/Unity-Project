using UnityEngine;

[RequireComponent(typeof(MeshFilter))]
[RequireComponent(typeof(MeshRenderer))]

public class PillBoard : MonoBehaviour
{
    [Header("Pill Shape")]
    public float radiusX = 3f;
    public float radiusZ = 3f;
    public float straightLength = 4f;
    public int segments = 32;

    void Awake() => GenerateMesh();
    void OnValidate() => GenerateMesh();

    public bool IsInsidePill(Vector3 worldPos)
    {
        Vector3 p = transform.InverseTransformPoint(worldPos);
        float half = straightLength / 2f;

        if (Mathf.Abs(p.x) <= half && Mathf.Abs(p.z) <= radiusZ)
            return true;

        if (p.x < -half)
        {
            float dx = p.x + half, dz = p.z;
            return (dx * dx) / (radiusX * radiusX) +
                   (dz * dz) / (radiusZ * radiusZ) <= 1f;
        }
        if (p.x > half)
        {
            float dx = p.x - half, dz = p.z;
            return (dx * dx) / (radiusX * radiusX) +
                   (dz * dz) / (radiusZ * radiusZ) <= 1f;
        }
        return false;
    }

    void GenerateMesh()
    {
        var mf = GetComponent<MeshFilter>();
        if (mf == null) return;

        float half = straightLength / 2f;
        var perimeter = new System.Collections.Generic.List<Vector3>();

        for (int i = 0; i <= segments; i++)
        {
            float a = Mathf.PI * (-0.5f + (float)i / segments);
            perimeter.Add(new Vector3(
                half + Mathf.Cos(a) * radiusX, 0f,
                Mathf.Sin(a) * radiusZ));
        }
        for (int i = 0; i <= segments; i++)
        {
            float a = Mathf.PI * (0.5f + (float)i / segments);
            perimeter.Add(new Vector3(
                -half + Mathf.Cos(a) * radiusX, 0f,
                Mathf.Sin(a) * radiusZ));
        }

        int count = perimeter.Count;
        var verts = new Vector3[count + 1];
        var uvs = new Vector2[count + 1];
        verts[0] = Vector3.zero;
        uvs[0] = new Vector2(0.5f, 0.5f);

        float tw = straightLength + radiusX * 2f;
        float th = radiusZ * 2f;
        for (int i = 0; i < count; i++)
        {
            verts[i + 1] = perimeter[i];
            uvs[i + 1] = new Vector2(
                perimeter[i].x / tw + 0.5f,
                perimeter[i].z / th + 0.5f);
        }

        var tris = new int[count * 3];
        for (int i = 0; i < count; i++)
        {
            tris[i * 3] = 0;
            tris[i * 3 + 1] = (i + 2 > count) ? 1 : i + 2;
            tris[i * 3 + 2] = i + 1;
        }

        var mesh = new Mesh();
        mesh.name = "PillMesh";
        mesh.vertices = verts;
        mesh.triangles = tris;
        mesh.uv = uvs;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        mf.sharedMesh = mesh;
    }

}