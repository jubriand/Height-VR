using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace VRStudy
{
    /// <summary>
    /// Vie au sol : circulation (voitures, taxis jaunes, bus) sur deux voies par sens, feux tricolores à chaque
    /// carrefour (les voitures freinent, attendent au feu rouge, repartent en file) et piétons sur les trottoirs
    /// qui traversent aux passages piétons quand le feu le permet.
    /// Tout est dessiné en « instancing » (quelques appels de dessin pour des milliers d'objets) : compatible
    /// avec les 72 im/s du Quest.
    /// Géométrie de la grille (voir MaterialFactory.GroundTexture) : routes à (k + 0,5) × pas, chaussée de
    /// ±10 m, voies à 2,5 et 7,5 m de l'axe, ligne d'arrêt à 14,5 m du centre du carrefour, trottoirs de 10,4
    /// à 12,9 m de l'axe. Circulation à droite.
    /// </summary>
    public class CarTraffic : MonoBehaviour
    {
        public int pedestrianCount = 3200;
        public float pedestrianRange = 650f;

        // ------------------------------------------------------------------ véhicules
        struct Car { public int lane; public float pos, speed, maxSpeed, len; public int kind; }
        struct Lane { public bool alongX; public int sign; public float offset; public bool outer; public int[] cars; }   // cars : ordre de marche (le premier est en tête)

        Car[] cars;
        Lane[] lanes;
        float pitch, groundY, range;
        Transform parent;

        // ------------------------------------------------------------------ piétons
        struct Walker { public bool alongX; public float line, pos, speed; public int sign, kind; }
        Walker[] walkers;

        // promeneurs du parvis : vont d'un point à l'autre, s'arrêtent, repartent
        struct Stroller { public Vector2 pos, target; public float speed, wait; public int batch; }
        Stroller[] strollers = new Stroller[0];
        Rect strollArea; Rect[] strollAvoid = new Rect[0];
        System.Random strollRng;
        int firstPersonBatch, personKinds;

        // ------------------------------------------------------------------ dessin
        class Batch { public Mesh mesh; public Material[] mats; public List<Matrix4x4> m = new List<Matrix4x4>(); }

        /// <summary>Direction de la lumière du soleil (vers le bas) dans le repère du parent : ombres portées et éclats.</summary>
        public static Vector3 SunDir = new Vector3(-0.47f, -0.41f, 0.78f);
        // ombres au sol (longues ombres de fin de journée) et éclats du soleil sur les pare-brise
        Batch shadowBatch, shadowBusBatch, shadowPersonBatch, glintBatch;
        Mesh shadowProxyCar, shadowProxyBus, shadowProxyPerson;
        Vector3[] carGlintN;   // normale de pare-brise propre à chaque véhicule (inclinaison variable)
        readonly List<Batch> batches = new List<Batch>();
        int[] carBatch, walkerBatch;
        static readonly Matrix4x4[] chunk = new Matrix4x4[1023];

        public void Init(int count, float groundY, float pitch, float roadWidth, float range, int seed, Transform parent)
        {
            this.pitch = pitch; this.groundY = groundY; this.range = range; this.parent = parent;
            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();

            // --- maillages et matières
            // véhicules en 3 parties (carrosserie, vitres, pneus/bas de caisse), piétons en 3 parties (haut, bas, peau)
            Mesh car = CarMesh(false), bus = CarMesh(true), person = PersonMesh();
            var glass = MaterialFactory.Lit(new Color(0.05f, 0.07f, 0.09f), 0.95f, 0.1f);
            var tyre = MaterialFactory.Lit(new Color(0.035f, 0.035f, 0.04f), 0.25f);
            // palette réelle du parc automobile (blanc, noir, gris, argent dominent) ; w = fréquence
            Vector4[] carCols =
            {
                new Vector4(0.86f, 0.87f, 0.86f, 0.24f), new Vector4(0.035f, 0.037f, 0.042f, 0.20f), new Vector4(0.30f, 0.31f, 0.33f, 0.16f),
                new Vector4(0.62f, 0.63f, 0.65f, 0.13f), new Vector4(0.07f, 0.15f, 0.36f, 0.09f), new Vector4(0.52f, 0.05f, 0.05f, 0.08f),
                new Vector4(0.50f, 0.44f, 0.34f, 0.04f), new Vector4(0.10f, 0.22f, 0.15f, 0.03f), new Vector4(0.80f, 0.32f, 0.05f, 0.03f),
            };
            int firstCar = batches.Count;
            foreach (var c in carCols)
                batches.Add(new Batch { mesh = car, mats = new[] { MaterialFactory.Lit(new Color(c.x, c.y, c.z), 0.86f, 0.45f), glass, tyre } });
            int taxi = batches.Count;
            batches.Add(new Batch { mesh = car, mats = new[] { MaterialFactory.Lit(new Color(0.98f, 0.70f, 0.02f), 0.82f, 0.25f), glass, tyre } });
            int busB = batches.Count;
            batches.Add(new Batch { mesh = bus, mats = new[] { MaterialFactory.Lit(new Color(0.88f, 0.89f, 0.90f), 0.6f, 0.1f), glass, MaterialFactory.Lit(new Color(0.10f, 0.42f, 0.24f), 0.5f) } });
            Color[] tops = { new Color(0.06f, 0.06f, 0.07f), new Color(0.18f, 0.20f, 0.26f), new Color(0.88f, 0.87f, 0.84f), new Color(0.48f, 0.40f, 0.30f),
                             new Color(0.62f, 0.10f, 0.09f), new Color(0.10f, 0.20f, 0.42f), new Color(0.85f, 0.62f, 0.12f), new Color(0.30f, 0.38f, 0.26f) };
            Color[] legs = { new Color(0.05f, 0.05f, 0.06f), new Color(0.13f, 0.18f, 0.30f), new Color(0.36f, 0.33f, 0.28f) };
            Color[] skins = { new Color(0.80f, 0.60f, 0.46f), new Color(0.42f, 0.28f, 0.19f) };   // 8 × 3 × 2 = 48 silhouettes
            var legMats = new Material[legs.Length]; for (int i = 0; i < legs.Length; i++) legMats[i] = MaterialFactory.Lit(legs[i], 0.12f);
            var skinMats = new Material[skins.Length]; for (int i = 0; i < skins.Length; i++) skinMats[i] = MaterialFactory.Lit(skins[i], 0.3f);
            int firstPerson = batches.Count; firstPersonBatch = firstPerson;
            foreach (var t in tops)
            {
                var topMat = MaterialFactory.Lit(t, 0.15f);
                for (int l = 0; l < legs.Length; l++)
                    for (int s = 0; s < skins.Length; s++)
                        batches.Add(new Batch { mesh = person, mats = new[] { topMat, legMats[l], skinMats[s] } });
            }
            personKinds = batches.Count - firstPerson;

            // ombres portées (proxys simples, projetés au sol le long du soleil) et éclats
            var shSh = Resources.Load<Shader>("VRStudy/Shaders/GroundShadow") ?? Shader.Find("VRStudy/GroundShadow");
            if (shSh != null)
            {
                var shMat = new Material(shSh) { enableInstancing = true };
                shMat.SetColor("_Color", new Color(0.50f, 0.54f, 0.66f));
                shadowProxyCar = CarMeshProxy(false); shadowProxyBus = CarMeshProxy(true); shadowProxyPerson = PersonMeshProxy();
                shadowBatch = new Batch { mesh = shadowProxyCar, mats = new[] { shMat } };
                shadowBusBatch = new Batch { mesh = shadowProxyBus, mats = new[] { shMat } };
                shadowPersonBatch = new Batch { mesh = shadowProxyPerson, mats = new[] { shMat } };
            }
            var glSh = Resources.Load<Shader>("VRStudy/Shaders/Glint") ?? Shader.Find("VRStudy/Glint");
            if (glSh != null)
            {
                var glMat = new Material(glSh) { enableInstancing = true, mainTexture = StarTexture() };
                glMat.SetColor("_Color", new Color(1f, 0.93f, 0.80f));
                glintBatch = new Batch { mesh = Quad(), mats = new[] { glMat } };
            }

            // --- voies : 2 par sens sur chaque route de la zone
            int nRoads = Mathf.FloorToInt(range / pitch);
            var laneList = new List<Lane>();
            for (int axis = 0; axis < 2; axis++)
            for (int k = -nRoads; k < nRoads; k++)
            for (int s = -1; s <= 1; s += 2)
            foreach (float off in new[] { 2.5f, 7.5f })
                laneList.Add(new Lane { alongX = axis == 0, sign = s, outer = off > 5f, offset = (k + 0.5f) * pitch + (axis == 0 ? -s : s) * off });
            lanes = laneList.ToArray();

            // --- véhicules répartis dans les voies, en files ordonnées
            cars = new Car[count];
            carBatch = new int[count];
            var perLane = new List<int>[lanes.Length];
            for (int i = 0; i < lanes.Length; i++) perLane[i] = new List<int>();
            for (int i = 0; i < count; i++)
            {
                int l = rng.Next(lanes.Length);
                bool isBus = lanes[l].outer && R() < 0.10f;
                cars[i] = new Car
                {
                    lane = l, pos = (R() * 2f - 1f) * range, kind = isBus ? 2 : (R() < 0.3f ? 1 : 0),
                    len = isBus ? 12f : 4.5f, maxSpeed = isBus ? 9f : 10f + R() * 5f,
                };
                cars[i].speed = cars[i].maxSpeed * R();
                if (isBus) carBatch[i] = busB;
                else if (cars[i].kind == 1) carBatch[i] = taxi;
                else
                {
                    float u = R(), acc = 0f; int ci = 0;
                    for (; ci < carCols.Length - 1; ci++) { acc += carCols[ci].w; if (u < acc) break; }
                    carBatch[i] = firstCar + ci;
                }
                perLane[l].Add(i);
            }
            for (int l = 0; l < lanes.Length; l++)
            {
                int s = lanes[l].sign;
                perLane[l].Sort((a, b) => (s * cars[b].pos).CompareTo(s * cars[a].pos));   // tête de file d'abord
                // écarte les véhicules qui se chevauchent au départ
                for (int j = 1; j < perLane[l].Count; j++)
                {
                    ref Car prev = ref cars[perLane[l][j - 1]];
                    ref Car cur = ref cars[perLane[l][j]];
                    float minGap = (prev.len + cur.len) / 2f + 2.5f;
                    if (s * (prev.pos - cur.pos) < minGap) cur.pos = prev.pos - s * minGap;
                }
                lanes[l].cars = perLane[l].ToArray();
            }

            // --- piétons sur les trottoirs (à 11,7 m de l'axe de chaque route), dans un rayon plus petit
            int nP = Mathf.FloorToInt(pedestrianRange / pitch);
            walkers = new Walker[pedestrianCount];
            walkerBatch = new int[pedestrianCount];
            for (int i = 0; i < pedestrianCount; i++)
            {
                int k = rng.Next(-nP, nP);
                walkers[i] = new Walker
                {
                    alongX = R() < 0.5f,
                    line = (k + 0.5f) * pitch + (R() < 0.5f ? -1 : 1) * (11.0f + R() * 1.4f),
                    pos = (R() * 2f - 1f) * pedestrianRange,
                    sign = R() < 0.5f ? -1 : 1,
                    speed = 1.0f + R() * 0.6f,
                };
                walkerBatch[i] = firstPerson + rng.Next(personKinds);
            }
            // vitres bombées : décalage d'orientation propre à chaque véhicule (lacet, inclinaison), en degrés
            carGlintN = new Vector3[count];
            for (int i = 0; i < count; i++)
                carGlintN[i] = new Vector3((R() - 0.5f) * 14f, (R() - 0.5f) * 12f, 0.6f + R() * 0.7f);
            Simulate(20f, 0.1f);
        }

        // ------------------------------------------------------------------ feux
        /// <summary>Vrai si le feu est vert pour la circulation le long de x (alongX) ou de z au carrefour (ix, iz).</summary>
        static bool Green(bool alongX, int ix, int iz, float t)
        {
            float c = Mathf.Repeat(t + (ix * 7 + iz * 3) * 2.3f, 44f);   // cycle de 44 s, décalé par carrefour
            return alongX ? c < 19f : (c >= 22f && c < 41f);
        }

        float clock;

        void Update()
        {
            if (cars == null) return;
            Simulate(Mathf.Min(Time.deltaTime, 0.1f), 1f);
            Draw(null);
        }

        /// <summary>Fait avancer la simulation de « seconds » (par pas de « step »).</summary>
        public void Simulate(float seconds, float step)
        {
            for (float done = 0; done < seconds - 1e-4f; done += step)
                Step(Mathf.Min(step, seconds - done));
        }

        void Step(float dt)
        {
            clock += dt;
            float L = range, span = 2f * range;
            for (int l = 0; l < lanes.Length; l++)
            {
                var ln = lanes[l];
                int s = ln.sign;
                int roadIdx = Mathf.FloorToInt(ln.offset / pitch);   // index de la route (pour les feux)
                for (int j = 0; j < ln.cars.Length; j++)
                {
                    ref Car c = ref cars[ln.cars[j]];
                    float target = c.maxSpeed;
                    // véhicule devant (file circulaire)
                    if (ln.cars.Length > 1)
                    {
                        ref Car lead = ref cars[ln.cars[(j - 1 + ln.cars.Length) % ln.cars.Length]];
                        float gap = Mathf.Repeat(s * (lead.pos - c.pos), span) - (lead.len + c.len) / 2f;
                        target = Mathf.Min(target, Mathf.Max(0f, (gap - 2.5f) * 0.9f));
                    }
                    // prochain carrefour : ligne d'arrêt à 14,5 m de son centre
                    float front = c.pos + s * c.len / 2f;
                    float crossCenter = (Mathf.Floor(front / pitch - 0.5f + (s > 0 ? 1f : 0f)) + 0.5f) * pitch;
                    if (s * (crossCenter - front) < 0) crossCenter += s * pitch;
                    float stopLine = crossCenter - s * 14.5f;
                    float toStop = s * (stopLine - front);
                    if (toStop > -0.5f && toStop < 60f)
                    {
                        int ci = Mathf.FloorToInt(crossCenter / pitch);
                        bool green = ln.alongX ? Green(true, ci, roadIdx, clock) : Green(false, roadIdx, ci, clock);
                        if (!green) target = Mathf.Min(target, Mathf.Max(0f, toStop * 0.6f));
                    }
                    float a = target > c.speed ? 2.2f : 6f;
                    c.speed = Mathf.MoveTowards(c.speed, target, a * dt);
                    c.pos += s * c.speed * dt;
                    if (c.pos > L) c.pos -= span; else if (c.pos < -L) c.pos += span;
                }
            }

            for (int i = 0; i < strollers.Length; i++)
            {
                ref Stroller s = ref strollers[i];
                if (s.wait > 0f) { s.wait -= dt; continue; }
                Vector2 to = s.target - s.pos;
                float dist = to.magnitude, stepLen = s.speed * dt;
                if (dist <= stepLen) { s.pos = s.target; s.target = StrollTarget(s.pos); s.wait = strollRng.NextDouble() < 0.4 ? 2f + (float)strollRng.NextDouble() * 20f : 0f; }
                else s.pos += to / dist * stepLen;
            }

            float P = pedestrianRange, pspan = 2f * P;
            for (int i = 0; i < walkers.Length; i++)
            {
                ref Walker w = ref walkers[i];
                float next = w.pos + w.sign * w.speed * dt;
                // traversée d'une rue perpendiculaire : chaussée à moins de 10,4 m de l'axe de cette rue
                float axis = (Mathf.Round(next / pitch - 0.5f) + 0.5f) * pitch;
                bool inRoad = Mathf.Abs(next - axis) < 10.4f, wasInRoad = Mathf.Abs(w.pos - axis) < 10.4f;
                if (inRoad && !wasInRoad)
                {
                    int ci = Mathf.FloorToInt(axis / pitch), li = Mathf.FloorToInt(w.line / pitch);
                    // on traverse quand les voitures qui vont dans notre sens ont le vert
                    bool ok = w.alongX ? Green(true, ci, li, clock) : Green(false, li, ci, clock);
                    if (!ok) continue;   // attend au bord du trottoir
                }
                w.pos = next;
                if (w.pos > P) w.pos -= pspan; else if (w.pos < -P) w.pos += pspan;
            }
        }

        // ------------------------------------------------------------------ dessin
        /// <summary>Dessine voitures et piétons (cam = null : toutes les caméras).</summary>
        public void Draw(Camera cam)
        {
            if (cars == null) return;
            foreach (var b in batches) b.m.Clear();
            shadowBatch?.m.Clear(); shadowBusBatch?.m.Clear(); shadowPersonBatch?.m.Clear(); glintBatch?.m.Clear();
            Matrix4x4 root = parent != null ? parent.localToWorldMatrix : Matrix4x4.identity;
            bool shadows = shadowBatch != null;

            // projection au sol le long du soleil : v' = v - d (v.y - g) / d.y
            Vector3 d = SunDir.normalized;
            if (d.y > -0.05f) shadows = false;
            Matrix4x4 proj = Matrix4x4.identity;
            if (shadows)
            {
                float g = groundY + 0.12f;
                proj.m01 = -d.x / d.y; proj.m11 = 0f; proj.m21 = -d.z / d.y;
                proj.m03 = d.x / d.y * g; proj.m13 = g; proj.m23 = d.z / d.y * g;
                proj = root * proj;
            }

            // éclats : le soleil se reflète dans une vitre quand sa normale est la bissectrice soleil / œil
            Camera eyeCam = cam != null ? cam : Camera.main;
            bool glints = glintBatch != null && eyeCam != null;
            Vector3 eye = Vector3.zero, toSun = -d;
            if (glints) eye = parent != null ? parent.InverseTransformPoint(eyeCam.transform.position) : eyeCam.transform.position;

            for (int i = 0; i < cars.Length; i++)
            {
                var c = cars[i]; var ln = lanes[c.lane];
                Vector3 p = ln.alongX ? new Vector3(c.pos, groundY, ln.offset) : new Vector3(ln.offset, groundY, c.pos);
                Vector3 fwd = ln.alongX ? new Vector3(ln.sign, 0, 0) : new Vector3(0, 0, ln.sign);
                Quaternion q = Quaternion.LookRotation(fwd);
                var local = Matrix4x4.TRS(p, q, Vector3.one);
                batches[carBatch[i]].m.Add(root * local);
                if (shadows) (c.kind == 2 ? shadowBusBatch : shadowBatch).m.Add(proj * local);
                if (glints) AddGlint(i, c, p, fwd, eye, toSun, root);
            }
            for (int i = 0; i < walkers.Length; i++)
            {
                var w = walkers[i];
                Vector3 p = w.alongX ? new Vector3(w.pos, groundY, w.line) : new Vector3(w.line, groundY, w.pos);
                Quaternion q = Quaternion.LookRotation(w.alongX ? new Vector3(w.sign, 0, 0) : new Vector3(0, 0, w.sign));
                var local = Matrix4x4.TRS(p, q, Vector3.one);
                batches[walkerBatch[i]].m.Add(root * local);
                if (shadows) shadowPersonBatch.m.Add(proj * local);
            }
            for (int i = 0; i < strollers.Length; i++)
            {
                var s = strollers[i];
                Vector2 dir = s.target - s.pos;
                Quaternion q = dir.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(new Vector3(dir.x, 0, dir.y)) : Quaternion.identity;
                var local = Matrix4x4.TRS(new Vector3(s.pos.x, groundY + 0.06f, s.pos.y), q, Vector3.one);
                batches[s.batch].m.Add(root * local);
                if (shadows) shadowPersonBatch.m.Add(proj * local);
            }
            foreach (var b in batches) DrawBatch(b, cam);
            if (shadows) { DrawBatch(shadowBatch, cam); DrawBatch(shadowBusBatch, cam); DrawBatch(shadowPersonBatch, cam); }
            if (glints) DrawBatch(glintBatch, cam);
        }

        static void DrawBatch(Batch b, Camera cam)
        {
            if (b == null || b.m.Count == 0) return;
            int subs = Mathf.Min(b.mesh.subMeshCount, b.mats.Length);
            for (int start = 0; start < b.m.Count; start += 1023)
            {
                int n = Mathf.Min(1023, b.m.Count - start);
                b.m.CopyTo(start, chunk, 0, n);
                for (int s = 0; s < subs; s++)
                    Graphics.DrawMeshInstanced(b.mesh, s, b.mats[s], chunk, n, null, ShadowCastingMode.Off, false, 0, cam);
            }
        }

        /// <summary>Pare-brise (avant, normale ~50° au-dessus de l'horizontale) et lunette arrière (~40°), bombés :
        /// éclat si la bissectrice soleil/œil tombe dans le cône de la vitre (± 7° en lacet).</summary>
        void AddGlint(int i, Car c, Vector3 p, Vector3 fwd, Vector3 eye, Vector3 toSun, Matrix4x4 root)
        {
            Vector3 glassPos = p + Vector3.up * (c.kind == 2 ? 2.2f : 1.15f);
            Vector3 toEye = eye - glassPos;
            float dist = toEye.magnitude;
            if (dist < 1f || dist > 1400f) return;
            Vector3 h = (toSun + toEye / dist).normalized;
            Vector3 right = new Vector3(fwd.z, 0, -fwd.x);
            float hz = Vector3.Dot(h, fwd), hx = Vector3.Dot(h, right);
            float elev = Mathf.Asin(Mathf.Clamp(h.y, -1f, 1f)) * Mathf.Rad2Deg;
            var j = carGlintN[i];
            float best = 0f;
            // avant
            if (hz > 0f)
            {
                float yaw = Mathf.Atan2(hx, hz) * Mathf.Rad2Deg - j.x;
                float e0 = c.kind == 2 ? 2f : 40f, e1 = c.kind == 2 ? 20f : 66f;
                if (elev > e0 + j.y && elev < e1 + j.y) best = Mathf.Max(best, 1f - Mathf.Abs(yaw) / 7f);
            }
            else if (c.kind != 2)
            {
                float yaw = Mathf.Atan2(-hx, -hz) * Mathf.Rad2Deg + j.x;
                if (elev > 30f + j.y && elev < 58f + j.y) best = Mathf.Max(best, 1f - Mathf.Abs(yaw) / 7f);
            }
            if (best <= 0f) return;
            float size = dist * 0.0075f * best * best * j.z;
            Vector3 wp = root.MultiplyPoint3x4(glassPos + fwd * (hz > 0 ? 0.9f : -1.2f) * (c.kind == 2 ? 6f : 1f));
            Vector3 we = parent != null ? parent.TransformPoint(eye) : eye;
            glintBatch.m.Add(Matrix4x4.TRS(wp, Quaternion.LookRotation(wp - we), Vector3.one * size));
        }

        /// <summary>Ajoute des promeneurs sur une zone (parvis), qui évitent les obstacles donnés (bassin, jardinières).</summary>
        public void AddStrollers(Rect area, Rect[] avoid, int count, int seed)
        {
            strollArea = area; strollAvoid = avoid ?? new Rect[0];
            strollRng = new System.Random(seed);
            strollers = new Stroller[count];
            for (int i = 0; i < count; i++)
            {
                Vector2 p = StrollTarget(new Vector2(area.center.x, area.yMin + 1f));
                strollers[i] = new Stroller
                {
                    pos = p, target = StrollTarget(p), speed = 0.9f + (float)strollRng.NextDouble() * 0.6f,
                    wait = (float)strollRng.NextDouble() * 10f, batch = firstPersonBatch + strollRng.Next(personKinds),
                };
            }
        }

        Vector2 StrollTarget(Vector2 from)
        {
            for (int tries = 0; tries < 12; tries++)
            {
                var t = new Vector2(strollArea.xMin + (float)strollRng.NextDouble() * strollArea.width,
                                    strollArea.yMin + (float)strollRng.NextDouble() * strollArea.height);
                bool bad = false;
                foreach (var r in strollAvoid)
                    for (float u = 0.1f; u <= 1f && !bad; u += 0.15f)
                        if (r.Contains(Vector2.Lerp(from, t, u))) bad = true;
                if (!bad) return t;
            }
            return from;
        }


        // ------------------------------------------------------------------ maillages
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

        static Mesh Combine(string name, params (Vector3 pos, Vector3 size)[] boxes)
        {
            var ci = new CombineInstance[boxes.Length];
            for (int i = 0; i < boxes.Length; i++)
                ci[i] = new CombineInstance { mesh = Cube(), transform = Matrix4x4.TRS(boxes[i].pos, Quaternion.identity, boxes[i].size) };
            var m = new Mesh { name = name };
            m.CombineMeshes(ci, true, true);
            return m;
        }

        /// <summary>Mesh de pavés répartis en sous-maillages (un par matière).</summary>
        static Mesh MultiPart(string name, int subCount, params (Vector3 pos, Vector3 size, int sub)[] boxes)
        {
            var parts = new CombineInstance[subCount];
            for (int s = 0; s < subCount; s++)
            {
                var list = new List<(Vector3, Vector3)>();
                foreach (var b in boxes) if (b.sub == s) list.Add((b.pos, b.size));
                parts[s] = new CombineInstance { mesh = Combine(name + s, list.ToArray()), transform = Matrix4x4.identity };
            }
            var m = new Mesh { name = name };
            m.CombineMeshes(parts, false, false);
            m.RecalculateBounds();
            return m;
        }

        static (Vector3, Vector3, int) B(float x, float y, float z, float w, float h, float d, int sub) => (new Vector3(x, y, z), new Vector3(w, h, d), sub);

        // 0 carrosserie, 1 vitres, 2 pneus / bas de caisse (bus : bandeau de couleur)
        static Mesh CarMesh(bool bus) => bus
            ? MultiPart("Bus", 3,
                B(0, 1.70f, 0, 2.50f, 2.60f, 12f, 0), B(0, 2.15f, -0.2f, 2.54f, 0.95f, 11.2f, 1), B(0, 1.75f, 5.99f, 2.30f, 1.70f, 0.06f, 1),
                B(0, 3.15f, -1f, 1.6f, 0.30f, 4f, 0), B(0, 1.00f, 0, 2.53f, 0.28f, 12.02f, 2))
            : MultiPart("Car", 3,
                B(0, 0.62f, 0, 1.80f, 0.56f, 4.5f, 0), B(0, 1.12f, -0.25f, 1.62f, 0.48f, 2.3f, 1), B(0, 1.38f, -0.35f, 1.52f, 0.06f, 1.8f, 0),
                B(0, 0.30f, 0, 1.84f, 0.12f, 4.52f, 2),
                B(0.80f, 0.33f, 1.38f, 0.26f, 0.66f, 0.66f, 2), B(-0.80f, 0.33f, 1.38f, 0.26f, 0.66f, 0.66f, 2),
                B(0.80f, 0.33f, -1.38f, 0.26f, 0.66f, 0.66f, 2), B(-0.80f, 0.33f, -1.38f, 0.26f, 0.66f, 0.66f, 2));

        // 0 haut (buste, bras), 1 bas (jambes), 2 peau (tête, mains)
        static Mesh PersonMesh() => MultiPart("Person", 3,
            B(0, 1.17f, 0, 0.44f, 0.62f, 0.26f, 0), B(0, 0.43f, 0, 0.34f, 0.86f, 0.22f, 1),
            B(0, 1.60f, 0, 0.21f, 0.24f, 0.23f, 2), B(0.25f, 0.84f, 0, 0.07f, 0.09f, 0.08f, 2), B(-0.25f, 0.84f, 0, 0.07f, 0.09f, 0.08f, 2),
            B(0.25f, 1.10f, 0, 0.08f, 0.44f, 0.10f, 0), B(-0.25f, 1.10f, 0, 0.08f, 0.44f, 0.10f, 0));

        // proxys d'ombre (un seul sous-maillage)
        static Mesh CarMeshProxy(bool bus) => bus
            ? Combine("BusShadow", (new Vector3(0, 1.65f, 0), new Vector3(2.5f, 2.9f, 12f)))
            : Combine("CarShadow", (new Vector3(0, 0.6f, 0), new Vector3(1.8f, 0.7f, 4.5f)), (new Vector3(0, 1.15f, -0.3f), new Vector3(1.55f, 0.5f, 2.2f)));

        static Mesh PersonMeshProxy() =>
            Combine("PersonShadow", (new Vector3(0, 0.85f, 0), new Vector3(0.44f, 1.7f, 0.26f)));

        static Mesh quad;
        static Mesh Quad()
        {
            if (quad != null) return quad;
            quad = new Mesh { name = "GlintQuad" };
            quad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) };
            quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            quad.RecalculateBounds();
            quad.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
            return quad;
        }

        /// <summary>Étoile d'éclat : cœur brillant + 4 rayons fins (diffraction), un peu chaude.</summary>
        static Texture2D star;
        public static Texture2D StarTexture()
        {
            if (star != null) return star;
            const int N = 64;
            star = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "GlintStar" };
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float core = Mathf.Exp(-r * r * 60f) + 0.35f * Mathf.Exp(-r * r * 10f);
                    float rays = Mathf.Exp(-Mathf.Abs(u) * 70f) * Mathf.Pow(Mathf.Max(0, 1f - Mathf.Abs(v)), 3f)
                               + Mathf.Exp(-Mathf.Abs(v) * 70f) * Mathf.Pow(Mathf.Max(0, 1f - Mathf.Abs(u)), 3f);
                    float k = Mathf.Clamp01(core + 0.8f * rays) * Mathf.Clamp01(1f - r * 0.95f);
                    px[y * N + x] = new Color(k, k * 0.97f, k * 0.9f, k);
                }
            star.SetPixels(px);
            star.Apply(true, true);
            return star;
        }
    }
}
