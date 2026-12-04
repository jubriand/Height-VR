using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace VRStudy
{
    /// <summary>
    /// Goélands qui tournent en planant dans le canyon, la plupart bien en dessous de la plateforme :
    /// vus de dessus, leurs dos blancs qui glissent sur la rue sombre donnent une parallaxe de profondeur
    /// (indice de vertige). Quelques battements d'ailes de temps en temps, inclinaison dans les virages.
    /// Dessin en instancing (3 poses d'ailes × 2 matières).
    /// </summary>
    public class Birds : MonoBehaviour
    {
        struct Bird { public Vector3 c; public float r, ang, w, y, bob, phase, flapT; }
        Bird[] birds;
        Mesh[] poses;
        Material[] mats;
        Transform parent;
        float clock;
        readonly List<Matrix4x4>[] lists = { new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>() };
        static readonly Matrix4x4[] chunk = new Matrix4x4[1023];
        System.Random rng;

        /// <param name="area">zone des centres de cercles (x, z) dans le repère du parent</param>
        public void Init(Rect area, int count, float yMin, float yMax, int seed, Transform parent)
        {
            this.parent = parent;
            rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();
            birds = new Bird[count];
            for (int i = 0; i < count; i++)
            {
                float r = 14f + R() * 22f, v = 7f + R() * 4f;
                birds[i] = new Bird
                {
                    c = new Vector3(area.xMin + R() * area.width, 0, area.yMin + R() * area.height),
                    r = r, ang = R() * Mathf.PI * 2f, w = (R() < 0.5f ? -1f : 1f) * v / r,
                    y = Mathf.Lerp(yMin, yMax, Mathf.Pow(R(), 0.7f)), bob = R() * 10f, phase = R() * 10f, flapT = R() * 6f,
                };
            }
            var white = MaterialFactory.Lit(new Color(0.93f, 0.93f, 0.91f), 0.25f);
            var grey = MaterialFactory.Lit(new Color(0.55f, 0.58f, 0.62f), 0.2f);
            mats = new[] { white, grey };
            poses = new[] { Pose(32f), Pose(4f), Pose(-26f) };
        }

        void Update()
        {
            if (birds == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            clock += dt;
            for (int i = 0; i < birds.Length; i++)
            {
                ref Bird b = ref birds[i];
                b.ang += b.w * dt;
                b.flapT -= dt;
                if (b.flapT < -1.6f) b.flapT = 3f + (float)rng.NextDouble() * 7f;   // planer, puis une série de battements
            }
            Draw(null);
        }

        public void Draw(Camera cam)
        {
            if (birds == null) return;
            foreach (var l in lists) l.Clear();
            Matrix4x4 root = parent != null ? parent.localToWorldMatrix : Matrix4x4.identity;
            for (int i = 0; i < birds.Length; i++)
            {
                var b = birds[i];
                Vector3 p = b.c + new Vector3(Mathf.Cos(b.ang) * b.r, b.y + Mathf.Sin(clock * 0.3f + b.bob) * 2.5f, Mathf.Sin(b.ang) * b.r);
                // tangente au cercle, sens de rotation ; inclinaison vers le centre
                Vector3 fwd = new Vector3(-Mathf.Sin(b.ang), 0, Mathf.Cos(b.ang)) * Mathf.Sign(b.w);
                float bank = -Mathf.Sign(b.w) * 22f;
                var q = Quaternion.LookRotation(fwd) * Quaternion.Euler(0, 0, bank);
                int pose = 1;
                if (b.flapT < 0f) { float s = Mathf.Sin((clock + b.phase) * 15f); pose = s > 0.35f ? 0 : s < -0.35f ? 2 : 1; }
                lists[pose].Add(root * Matrix4x4.TRS(p, q, Vector3.one));
            }
            for (int pz = 0; pz < 3; pz++)
            {
                var l = lists[pz];
                for (int start = 0; start < l.Count; start += 1023)
                {
                    int n = Mathf.Min(1023, l.Count - start);
                    l.CopyTo(start, chunk, 0, n);
                    for (int s = 0; s < 2; s++)
                        Graphics.DrawMeshInstanced(poses[pz], s, mats[s], chunk, n, null, ShadowCastingMode.Off, false, 0, cam);
                }
            }
        }

        static Mesh cube;
        static Mesh Cube()
        {
            if (cube == null)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube = go.GetComponent<MeshFilter>().sharedMesh;
                if (Application.isPlaying) Destroy(go); else DestroyImmediate(go);
            }
            return cube;
        }

        /// <summary>Goéland (envergure ~1,3 m) : corps, tête, queue en blanc ; ailes grises levées de « up » degrés.</summary>
        static Mesh Pose(float up)
        {
            var body = new List<CombineInstance>
            {
                Box(new Vector3(0, 0, 0), new Vector3(0.13f, 0.11f, 0.42f), Quaternion.identity),
                Box(new Vector3(0, 0.03f, 0.25f), new Vector3(0.08f, 0.08f, 0.10f), Quaternion.identity),
                Box(new Vector3(0, 0.01f, -0.27f), new Vector3(0.12f, 0.02f, 0.14f), Quaternion.identity),
            };
            var wings = new List<CombineInstance>();
            foreach (var sx in new[] { -1, 1 })
            {
                var rot = Quaternion.Euler(0, 0, sx * up);
                // aile intérieure (large) puis extérieure (pointue), articulées au corps
                Vector3 pivot = new Vector3(sx * 0.06f, 0.02f, 0.02f);
                wings.Add(Box(pivot + rot * new Vector3(sx * 0.17f, 0, 0), new Vector3(0.34f, 0.02f, 0.20f), rot));
                wings.Add(Box(pivot + rot * new Vector3(sx * 0.48f, 0, -0.03f), new Vector3(0.30f, 0.015f, 0.13f), rot));
            }
            var a = new Mesh(); a.CombineMeshes(body.ToArray(), true, true);
            var w = new Mesh(); w.CombineMeshes(wings.ToArray(), true, true);
            var m = new Mesh { name = "Gull" };
            m.CombineMeshes(new[] { new CombineInstance { mesh = a }, new CombineInstance { mesh = w } }, false, false);
            m.RecalculateBounds();
            return m;
        }

        static CombineInstance Box(Vector3 pos, Vector3 size, Quaternion rot) =>
            new CombineInstance { mesh = Cube(), transform = Matrix4x4.TRS(pos, rot, size) };
    }
}
