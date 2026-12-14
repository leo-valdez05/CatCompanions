using UnityEngine;

// builds a simple cone horn; place it on the cat's head in the Scene view
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class Horn : MonoBehaviour
{
    public float sizeWorld = 0.05f;   // horn height in meters
    public float thickness = 0.35f;   // base width compared to height
    public Color color = new Color(0.45f, 0.03f, 0.03f);

    void OnEnable()
    {
        GetComponent<MeshFilter>().sharedMesh = BuildCone(16);
        var r = GetComponent<MeshRenderer>();
        if (r.sharedMaterial == null || r.sharedMaterial.name != "HornMat")
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "HornMat" };
            r.sharedMaterial = m;
        }
        r.sharedMaterial.SetColor("_BaseColor", color);
        r.sharedMaterial.SetFloat("_Smoothness", 0.6f);
    }

    void Update()
    {
        // keep the horn a fixed real-world size while you're editing
        if (!Application.isPlaying && transform.parent != null)
            transform.localScale = Vector3.one * (sizeWorld / transform.parent.lossyScale.y);
    }

    Mesh BuildCone(int seg)
    {
        var v = new Vector3[seg + 2];
        v[0] = Vector3.zero;             // base center
        v[seg + 1] = Vector3.up;         // tip
        for (int i = 0; i < seg; i++)
        {
            float a = i * Mathf.PI * 2f / seg;
            v[i + 1] = new Vector3(Mathf.Cos(a) * thickness, 0, Mathf.Sin(a) * thickness);
        }
        var t = new int[seg * 6];
        for (int i = 0; i < seg; i++)
        {
            int cur = 1 + i, next = 1 + (i + 1) % seg;
            t[i * 6 + 0] = cur;  t[i * 6 + 1] = seg + 1; t[i * 6 + 2] = next; // side
            t[i * 6 + 3] = 0;    t[i * 6 + 4] = cur;     t[i * 6 + 5] = next; // base
        }
        var mesh = new Mesh { name = "HornCone", vertices = v, triangles = t };
        mesh.RecalculateNormals();
        return mesh;
    }
}