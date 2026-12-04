using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace VRStudy
{
    /// <summary>
    /// Accumule de nombreux pavés dans un seul mesh (peu de draw calls : indispensable sur Quest).
    /// Les UV des faces latérales sont en "nombre de fenêtres" pour que la façade ne soit jamais étirée.
    /// </summary>
    public class BoxMeshBuilder
    {
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Vector3> nrm = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int> tri = new List<int>();

        public int VertexCount => v.Count;

        /// <param name="center">centre de la base du pavé</param>
        /// <param name="size">largeur X, hauteur Y, profondeur Z (m)</param>
        /// <param name="uvMetersX">mètres par tuile de texture en horizontal</param>
        /// <param name="uvMetersY">mètres par tuile de texture en vertical</param>
        /// <summary>Si &gt; 0 : le dessus des pavés reçoit une texture plaquée à plat (m par tuile), pour les toits texturés.</summary>
        public float planarTopMeters = 0f;

        public void AddBox(Vector3 center, Vector3 size, float yawDeg, float uvMetersX, float uvMetersY,
                           bool top = true, bool bottom = false, Vector2 uvOffset = default)
        {
            Quaternion r = Quaternion.Euler(0, yawDeg, 0);
            float hx = size.x * 0.5f, hz = size.z * 0.5f, h = size.y;
            Vector3 P(float x, float y, float z) => center + r * new Vector3(x, y, z);

            // faces latérales : +Z, -Z, +X, -X
            Face(P(-hx, 0, hz), P(hx, 0, hz), P(hx, h, hz), P(-hx, h, hz), r * Vector3.forward, size.x, h, uvMetersX, uvMetersY, uvOffset);
            Face(P(hx, 0, -hz), P(-hx, 0, -hz), P(-hx, h, -hz), P(hx, h, -hz), r * Vector3.back, size.x, h, uvMetersX, uvMetersY, uvOffset);
            Face(P(hx, 0, hz), P(hx, 0, -hz), P(hx, h, -hz), P(hx, h, hz), r * Vector3.right, size.z, h, uvMetersX, uvMetersY, uvOffset);
            Face(P(-hx, 0, -hz), P(-hx, 0, hz), P(-hx, h, hz), P(-hx, h, -hz), r * Vector3.left, size.z, h, uvMetersX, uvMetersY, uvOffset);
            if (top)
                Face(P(-hx, h, hz), P(hx, h, hz), P(hx, h, -hz), P(-hx, h, -hz), Vector3.up, 0, 0, 1, 1, Vector2.zero, flatUv: true);
            if (bottom)
                Face(P(-hx, 0, -hz), P(hx, 0, -hz), P(hx, 0, hz), P(-hx, 0, hz), Vector3.down, 0, 0, 1, 1, Vector2.zero, flatUv: true);
        }

        // a,b,c,d dans le sens anti-horaire vu de l'extérieur (bas-gauche, bas-droit, haut-droit, haut-gauche)
        void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, float w, float h,
                  float umx, float umy, Vector2 off, bool flatUv = false)
        {
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            nrm.Add(n); nrm.Add(n); nrm.Add(n); nrm.Add(n);
            if (flatUv && planarTopMeters > 0f)
            {
                foreach (var p in new[] { a, b, c, d }) uv.Add(new Vector2(p.x, p.z) / planarTopMeters);
            }
            else if (flatUv)
            {
                // toit : on vise une zone unie (coin mur de la texture)
                Vector2 z = new Vector2(0.01f, 0.01f);
                uv.Add(z); uv.Add(z); uv.Add(z); uv.Add(z);
            }
            else
            {
                float uw = w / umx, vh = h / umy;
                uv.Add(off + new Vector2(0, 0)); uv.Add(off + new Vector2(uw, 0));
                uv.Add(off + new Vector2(uw, vh)); uv.Add(off + new Vector2(0, vh));
            }
            // Unity : la face avant a pour normale Cross(p1-p0, p2-p0). On choisit l'ordre qui colle à n.
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) >= 0f)
            {
                tri.Add(i); tri.Add(i + 1); tri.Add(i + 2);
                tri.Add(i); tri.Add(i + 2); tri.Add(i + 3);
            }
            else
            {
                tri.Add(i); tri.Add(i + 2); tri.Add(i + 1);
                tri.Add(i); tri.Add(i + 3); tri.Add(i + 2);
            }
        }

        public Mesh Build(string name)
        {
            var m = new Mesh { name = name };
            if (v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(v);
            m.SetNormals(nrm);
            m.SetUVs(0, uv);
            m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            return m;
        }

        public GameObject BuildObject(string name, Transform parent, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = Build(name);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.isStatic = true;
            return go;
        }
    }
}
