using System.Collections.Generic;
using UnityEngine;

namespace VRStudy
{
    /// <summary>
    /// Ombres portées des tours sur le sol de la ville, calculées une fois pour le soleil de la scène :
    /// chaque tour projette l'enveloppe convexe de sa base et de son sommet décalé dans la direction du
    /// soleil (soleil rasant de fin d'après-midi : ombres très longues, rues en partie à l'ombre).
    /// Rendu par un seul mesh « multiplicatif » (shader VRStudy/GroundShadow) qui ne fonce qu'une fois
    /// les zones où plusieurs ombres se recouvrent. Beaucoup moins coûteux qu'une carte d'ombres.
    /// </summary>
    public static class GroundShadows
    {
        /// <summary>Pavés qui projettent une ombre : centre de la base (x, z), taille (w, d), hauteur.</summary>
        public static readonly List<(Vector2 c, Vector2 size, float h, float b)> Boxes = new List<(Vector2, Vector2, float, float)>();

        static Material mat;
        public static Material Material(Color tint)
        {
            if (mat == null)
            {
                var sh = Resources.Load<Shader>("VRStudy/Shaders/GroundShadow") ?? Shader.Find("VRStudy/GroundShadow");
                if (sh == null) return null;
                mat = new Material(sh) { enableInstancing = true };
            }
            mat.SetColor("_Color", tint);
            return mat;
        }

        public static void Add(Vector3 basePos, Vector3 size) => Boxes.Add((new Vector2(basePos.x, basePos.z), new Vector2(size.x, size.z), basePos.y + size.y, basePos.y));

        /// <summary>
        /// Ombres des tours sur les façades des tours voisines (faces tournées vers le soleil, tours proches) :
        /// chaque pavé « en amont » du soleil est projeté sur le plan de la façade, enveloppe convexe découpée
        /// au rectangle de la façade, polygone posé 0,5 m devant (au-delà des ailettes et nez de dalle).
        /// </summary>
        public static void BuildFacades(Transform root, Vector3 lightDir, Color tint, float receiverRange, float minHeight)
        {
            var mat = new Material(Material(tint)) { enableInstancing = true };
            mat.SetColor("_Color", tint);
            Vector3 d = lightDir.normalized;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var pts = new List<Vector2>(8);
            var corners = new Vector3[8];
            int faces = 0;
            var normals = new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
            for (int ri = 0; ri < Boxes.Count; ri++)
            {
                var rb = Boxes[ri];
                if (rb.c.magnitude > receiverRange || rb.h - rb.b < minHeight) continue;
                foreach (var n in normals)
                {
                    float ndl = Vector3.Dot(n, -d);
                    if (ndl < 0.03f) continue;                                      // face à l'ombre propre : déjà sombre
                    faces++;
                    Vector3 rc = new Vector3(rb.c.x, 0, rb.c.y);
                    float half = Mathf.Abs(n.x) > 0.5f ? rb.size.x / 2f : rb.size.y / 2f;
                    float halfU = Mathf.Abs(n.x) > 0.5f ? rb.size.y / 2f : rb.size.x / 2f;
                    float k = Vector3.Dot(n, rc) + half;                             // plan de la façade : n·x = k
                    Vector3 tan = new Vector3(-n.z, 0, n.x);                         // horizontale de la façade
                    float u0 = Vector3.Dot(tan, rc) - halfU;
                    var rect = Rect.MinMaxRect(u0, rb.b, u0 + 2f * halfU, rb.h);
                    float nd = Vector3.Dot(n, d);
                    for (int ci = 0; ci < Boxes.Count; ci++)
                    {
                        if (ci == ri) continue;
                        var cb = Boxes[ci];
                        if (cb.h <= rb.b + 1f) continue;
                        // le pavé doit être devant la façade (côté soleil) et assez proche pour l'atteindre
                        Vector2 dc = cb.c - rb.c;
                        if (dc.sqrMagnitude > 1300f * 1300f) continue;
                        if (Vector2.Dot(dc, new Vector2(-d.x, -d.z)) < -Mathf.Max(cb.size.x, cb.size.y)) continue;
                        int c8 = 0; bool behind = false;
                        for (int ix = 0; ix < 2 && !behind; ix++)
                        for (int iz = 0; iz < 2 && !behind; iz++)
                        for (int iy = 0; iy < 2; iy++)
                        {
                            var p = new Vector3(cb.c.x + (ix * 2 - 1) * cb.size.x / 2f, iy == 0 ? cb.b : cb.h, cb.c.y + (iz * 2 - 1) * cb.size.y / 2f);
                            if (Vector3.Dot(n, p) < k - 0.01f) { behind = true; break; }
                            corners[c8++] = p;
                        }
                        if (behind) continue;
                        pts.Clear();
                        float minU = float.MaxValue, maxU = float.MinValue, minV = float.MaxValue, maxV = float.MinValue;
                        foreach (var p in corners)
                        {
                            float t = (k - Vector3.Dot(n, p)) / nd;
                            var q = p + d * t;
                            var uv = new Vector2(Vector3.Dot(tan, q), q.y);
                            pts.Add(uv);
                            minU = Mathf.Min(minU, uv.x); maxU = Mathf.Max(maxU, uv.x); minV = Mathf.Min(minV, uv.y); maxV = Mathf.Max(maxV, uv.y);
                        }
                        if (maxU < rect.xMin || minU > rect.xMax || maxV < rect.yMin || minV > rect.yMax) continue;
                        var poly = ContactShadows.Clip(ContactShadows.Hull(pts), rect);
                        if (poly.Count < 3) continue;
                        int i0 = verts.Count;
                        Vector3 o = n * (k + 0.5f);
                        foreach (var p in poly) verts.Add(o + tan * p.x + Vector3.up * p.y);
                        // sens : face visible depuis l'extérieur (Cull Off de toute façon)
                        for (int i = 1; i < poly.Count - 1; i++) { tris.Add(i0); tris.Add(i0 + i); tris.Add(i0 + i + 1); }
                    }
                }
            }
            if (verts.Count == 0) return;
            var mesh = new Mesh { name = "FacadeShadows", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.uv = new Vector2[verts.Count];
            mesh.RecalculateBounds();
            var go = new GameObject("FacadeShadows");
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            Debug.Log($"[VRStudy] Ombres sur les façades : {faces} façades éclairées, {tris.Count / 3} triangles");
        }

        /// <param name="lightDir">direction de la lumière (vers le bas), dans le repère de root</param>
        public static void Build(Transform root, float groundY, Vector3 lightDir, Color tint, float maxRange)
        {
            var m = Material(tint);
            if (m == null) { Debug.LogWarning("[VRStudy] Shader d'ombre au sol introuvable"); return; }
            float down = -lightDir.y;
            if (down < 0.05f) return;
            Vector2 dir = new Vector2(lightDir.x, lightDir.z) / down;   // déplacement au sol par mètre de hauteur
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var pts = new List<Vector2>(8);
            float y = groundY + 0.15f;
            foreach (var b in Boxes)
            {
                if (b.c.magnitude > maxRange) continue;
                float h = b.h - groundY;
                if (h <= 1f) continue;
                pts.Clear();
                Vector2 hs = b.size / 2f, off = dir * h;
                foreach (var s in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) })
                {
                    Vector2 p = b.c + Vector2.Scale(s, hs);
                    pts.Add(p); pts.Add(p + off);
                }
                var hull = Hull(pts);
                int i0 = verts.Count;
                foreach (var p in hull) verts.Add(new Vector3(p.x, y, p.y));
                for (int i = 1; i < hull.Count - 1; i++) { tris.Add(i0); tris.Add(i0 + i + 1); tris.Add(i0 + i); }
            }
            var mesh = new Mesh { name = "GroundShadows", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            var uv = new Vector2[verts.Count];
            mesh.uv = uv;
            mesh.RecalculateBounds();
            var go = new GameObject("GroundShadows");
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            Debug.Log($"[VRStudy] Ombres au sol : {Boxes.Count} pavés, {tris.Count / 3} triangles");
        }

        /// <summary>Enveloppe convexe (chaîne monotone d'Andrew), sens trigonométrique.</summary>
        static List<Vector2> Hull(List<Vector2> p)
        {
            p.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            var h = new List<Vector2>(p.Count * 2);
            float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
            for (int i = 0; i < p.Count; i++)
            {
                while (h.Count >= 2 && Cross(h[h.Count - 2], h[h.Count - 1], p[i]) <= 0) h.RemoveAt(h.Count - 1);
                h.Add(p[i]);
            }
            for (int i = p.Count - 2, t = h.Count + 1; i >= 0; i--)
            {
                while (h.Count >= t && Cross(h[h.Count - 2], h[h.Count - 1], p[i]) <= 0) h.RemoveAt(h.Count - 1);
                h.Add(p[i]);
            }
            h.RemoveAt(h.Count - 1);
            return h;
        }
    }
}
