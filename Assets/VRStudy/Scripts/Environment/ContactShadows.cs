using System.Collections.Generic;
using UnityEngine;

namespace VRStudy
{
    /// <summary>
    /// Ombres nettes du soleil sur la plateforme : bureau, chaise, garde-corps et écran sur le plancher,
    /// écran et manettes sur le plateau du bureau. Chaque objet est pris comme un pavé (ses bornes locales),
    /// projeté le long du soleil sur le plan récepteur, enveloppe convexe découpée au rectangle du récepteur.
    /// Recalculé à chaque image dans le repère de la plateforme (elle bouge pendant les stimuli, les manettes
    /// aussi) : quelques dizaines de pavés, coût négligeable, aucune carte d'ombre.
    /// </summary>
    public class ContactShadows : MonoBehaviour
    {
        public static Vector3 SunDirWorld = new Vector3(-0.47f, -0.41f, 0.78f);
        public static Light Sun;

        struct Receiver { public float y; public Rect r; public Transform self; }
        readonly List<Receiver> receivers = new List<Receiver>();
        readonly List<Renderer> casters = new List<Renderer>();
        readonly List<Renderer> controllerParts = new List<Renderer>();
        readonly HashSet<string> skip = new HashSet<string> { "PlatformSlab", "Frame_F", "Frame_B", "Frame_L", "Frame_R", "Edge_F", "Edge_L", "Edge_R",
                                                             "Plank", "Girder", "Strut", "Plate", "CrossBrace", "Cable", "Pipe", "ScreenPanel" };
        Mesh mesh;
        float nextScan;
        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<int> tris = new List<int>();
        readonly List<Vector2> pts = new List<Vector2>(16);
        readonly Vector3[] corners = new Vector3[8];

        public void Init(Renderer floor, Renderer deskTop, Color tint)
        {
            AddReceiver(floor); AddReceiver(deskTop);
            var sh = Resources.Load<Shader>("VRStudy/Shaders/GroundShadow") ?? Shader.Find("VRStudy/GroundShadow");
            if (sh == null) { Debug.LogWarning("[VRStudy] Ombres de contact : shader introuvable"); enabled = false; return; }
            var mat = new Material(sh) { enableInstancing = true };
            mat.SetColor("_Color", tint);
            mesh = new Mesh { name = "ContactShadows" };
            mesh.MarkDynamic();
            var go = new GameObject("ContactShadowMesh");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.gameObject == go || skip.Contains(r.name) || r == floor || r == deskTop) continue;
                if (r.sharedMaterial != null && r.sharedMaterial.renderQueue >= 3000) continue;
                casters.Add(r);
            }
            Rebuild(true);
        }

        void AddReceiver(Renderer r)
        {
            if (r == null) return;
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null) return;
            var b = mf.sharedMesh.bounds;
            var t = r.transform;
            Vector3 a = transform.InverseTransformPoint(t.TransformPoint(b.min)), c = transform.InverseTransformPoint(t.TransformPoint(b.max));
            receivers.Add(new Receiver
            {
                y = Mathf.Max(a.y, c.y), self = t,
                r = Rect.MinMaxRect(Mathf.Min(a.x, c.x), Mathf.Min(a.z, c.z), Mathf.Max(a.x, c.x), Mathf.Max(a.z, c.z)),
            });
        }

        void LateUpdate() => Rebuild(false);

        /// <summary>Recalcule les ombres (forceScan : relit tout de suite la liste des manettes).</summary>
        public void Rebuild(bool forceScan)
        {
            if (mesh == null) return;
            if (forceScan || Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + 1f;
                controllerParts.Clear();
                foreach (var cm in FindObjectsOfType<ControllerModel>())
                    foreach (var r in cm.GetComponentsInChildren<MeshRenderer>())
                        if (r.enabled && r.sharedMaterial != null && r.sharedMaterial.renderQueue < 3000 && r.GetComponentInParent<ControllerHints>() == null)
                            controllerParts.Add(r);
            }
            verts.Clear(); tris.Clear();
            Vector3 d = transform.InverseTransformDirection(Sun != null ? Sun.transform.forward : SunDirWorld).normalized;
            if (d.y < -0.05f)
            {
                foreach (var rc in receivers)
                {
                    foreach (var r in casters) Cast(r, rc, d, 0.012f);
                    foreach (var r in controllerParts) Cast(r, rc, d, 0.006f);
                }
            }
            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 20f);
        }

        void Cast(Renderer r, Receiver rc, Vector3 d, float minSize)
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) return;
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return;
            var b = mf.sharedMesh.bounds;
            Vector3 s = Vector3.Scale(b.size, r.transform.lossyScale);
            if (Mathf.Max(s.x, Mathf.Max(s.y, s.z)) < minSize) return;     // boutons, voyants, lettres
            var t = r.transform;
            float maxY = float.MinValue;
            int k = 0;
            for (int ix = 0; ix < 2; ix++)
            for (int iy = 0; iy < 2; iy++)
            for (int iz = 0; iz < 2; iz++)
            {
                var lp = new Vector3(ix == 0 ? b.min.x : b.max.x, iy == 0 ? b.min.y : b.max.y, iz == 0 ? b.min.z : b.max.z);
                var p = transform.InverseTransformPoint(t.TransformPoint(lp));
                corners[k++] = p;
                maxY = Mathf.Max(maxY, p.y);
            }
            if (maxY < rc.y + 0.01f) return;                                  // sous le récepteur (ou le récepteur lui-même)
            pts.Clear();
            bool near = false;
            foreach (var p in corners)
            {
                float h = Mathf.Max(0f, p.y - rc.y);
                var q = new Vector2(p.x + d.x * (h / -d.y), p.z + d.z * (h / -d.y));   // le long du rayon jusqu'au plan
                pts.Add(q);
                if (rc.r.Contains(q)) near = true;
            }
            if (!near && !Overlaps(rc.r)) return;
            var hull = Hull(pts);
            var poly = Clip(hull, rc.r);
            if (poly.Count < 3) return;
            int i0 = verts.Count;
            float y = rc.y + 0.012f;   // au-dessus des bandes peintes du bord
            foreach (var p in poly) verts.Add(new Vector3(p.x, y, p.y));
            for (int i = 1; i < poly.Count - 1; i++) { tris.Add(i0); tris.Add(i0 + i + 1); tris.Add(i0 + i); }
        }

        bool Overlaps(Rect r)
        {
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            foreach (var p in pts) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y); }
            return x1 >= r.xMin && x0 <= r.xMax && y1 >= r.yMin && y0 <= r.yMax;
        }

        /// <summary>Enveloppe convexe (chaîne monotone d'Andrew), sens trigonométrique.</summary>
        public static List<Vector2> Hull(List<Vector2> p)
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

        /// <summary>Découpe un polygone convexe par un rectangle (Sutherland-Hodgman).</summary>
        public static List<Vector2> Clip(List<Vector2> poly, Rect r)
        {
            var cur = poly;
            for (int e = 0; e < 4 && cur.Count > 0; e++)
            {
                var next = new List<Vector2>(cur.Count + 4);
                for (int i = 0; i < cur.Count; i++)
                {
                    Vector2 a = cur[i], b = cur[(i + 1) % cur.Count];
                    float da = Side(a, e, r), db = Side(b, e, r);
                    if (da >= 0) next.Add(a);
                    if ((da >= 0) != (db >= 0)) next.Add(Vector2.Lerp(a, b, da / (da - db)));
                }
                cur = next;
            }
            return cur;
        }

        static float Side(Vector2 p, int e, Rect r) =>
            e == 0 ? p.x - r.xMin : e == 1 ? r.xMax - p.x : e == 2 ? p.y - r.yMin : r.yMax - p.y;
    }
}
