using UnityEngine;

namespace VRStudy
{
    /// <summary>
    /// Grue à tour jaune posée sur un toit. Elle travaille lentement, en boucle :
    /// le crochet remonte une charge (botte de poutrelles) sur toute la hauteur de levage,
    /// la flèche pivote, le chariot avance, puis la charge redescend de l'autre côté.
    /// Le grand mouvement vertical du crochet et du câble donne un repère de hauteur qui bouge.
    ///
    /// Utilisation : RooftopCrane.Create(parent, pointDuToitMonde, orientationDeg);
    /// </summary>
    public class RooftopCrane : MonoBehaviour
    {
        [Header("Dimensions (m)")]
        public float mastHeight = 34f;
        public float jibLength = 48f;
        public float counterJibLength = 15f;

        [Header("Travail")]
        [Tooltip("Course verticale du crochet sous la flèche (m). Plus c'est grand, plus le mouvement vertical se voit.")]
        public float hoistRange = 60f;
        [Tooltip("Vitesse du treuil (m/s). Réel : 0,5 à 1,5 m/s.")]
        public float hoistSpeed = 0.9f;
        [Tooltip("Vitesse d'orientation (deg/s). Réel : 3 à 10 deg/s ; plus lent = plus calme.")]
        public float slewSpeed = 3f;
        public float slewSpan = 70f;       // amplitude entre les deux zones de travail
        public float pauseSeconds = 6f;
        public int seed = 7;

        Transform slew, trolley, hook, cable;
        float trolleyMin, trolleyMax;

        // segments de la boucle : chaque étape va d'un état (orientation, chariot, profondeur) à un autre
        struct Pose { public float yaw, trolley, depth; public Pose(float y, float t, float d) { yaw = y; trolley = t; depth = d; } }
        Pose[] poses;
        float[] durations;
        int step;
        float stepT;
        float swayPhase;

        public static RooftopCrane Create(Transform parent, Vector3 roofWorldPos, float yawDeg, int seed = 7)
        {
            var go = new GameObject("RooftopCrane");
            go.transform.SetParent(parent, true);
            go.transform.position = roofWorldPos;
            go.transform.rotation = Quaternion.Euler(0, yawDeg, 0);
            var c = go.AddComponent<RooftopCrane>();
            c.seed = seed;
            c.Build();
            return c;
        }

        public void Build()
        {
            var yellow = MaterialFactory.Lit(new Color(0.96f, 0.74f, 0.05f), 0.35f, 0.1f);
            var concrete = MaterialFactory.Lit(new Color(0.62f, 0.61f, 0.58f), 0.1f);
            var dark = MaterialFactory.Lit(new Color(0.12f, 0.12f, 0.13f), 0.4f, 0.6f);
            var glass = MaterialFactory.Lit(new Color(0.25f, 0.35f, 0.42f), 0.9f, 0.2f);
            var steel = MaterialFactory.Lit(new Color(0.45f, 0.30f, 0.18f), 0.25f, 0.4f); // poutrelles rouillées
            var red = MaterialFactory.Lit(new Color(0.8f, 0.1f, 0.08f), 0.4f);

            var root = transform;
            // embase et lest
            SceneLifeKit.Box("Base", root, new Vector3(0, 0.4f, 0), new Vector3(6f, 0.8f, 6f), concrete);
            SceneLifeKit.Box("Ballast", root, new Vector3(-1.6f, 1.3f, 0), new Vector3(1.2f, 1f, 4.5f), concrete);
            SceneLifeKit.Box("Ballast", root, new Vector3(1.6f, 1.3f, 0), new Vector3(1.2f, 1f, 4.5f), concrete);

            // mât en treillis
            SceneLifeKit.LatticeY(root, new Vector3(0, 0.8f, 0), 1.8f, mastHeight, 0.16f, yellow);

            // partie tournante
            slew = SceneLifeKit.Node("Slew", root, new Vector3(0, 0.8f + mastHeight, 0));
            SceneLifeKit.Box("Turntable", slew, new Vector3(0, 0.3f, 0), new Vector3(2.4f, 0.6f, 2.4f), dark);
            SceneLifeKit.Box("Cab", slew, new Vector3(1.6f, -0.6f, 1.2f), new Vector3(1.4f, 2.2f, 1.6f), yellow);
            SceneLifeKit.Box("CabGlass", slew, new Vector3(1.6f, -0.4f, 2.02f), new Vector3(1.2f, 1.4f, 0.05f), glass);

            // flèche (treillis couché vers +Z) et contre-flèche (vers -Z)
            var jib = SceneLifeKit.Node("Jib", slew, new Vector3(0, 1.4f, 1f));
            jib.localRotation = Quaternion.Euler(90, 0, 0);
            SceneLifeKit.LatticeY(jib, Vector3.zero, 1.5f, jibLength, 0.12f, yellow);
            var cj = SceneLifeKit.Node("CounterJib", slew, new Vector3(0, 1.4f, -1f));
            cj.localRotation = Quaternion.Euler(-90, 0, 0);
            SceneLifeKit.LatticeY(cj, Vector3.zero, 1.5f, counterJibLength, 0.14f, yellow);
            SceneLifeKit.Box("CounterJibDeck", slew, new Vector3(0, 0.7f, -1f - counterJibLength / 2f), new Vector3(1.9f, 0.1f, counterJibLength), dark);
            for (int i = 0; i < 4; i++)
                SceneLifeKit.Box("Counterweight", slew, new Vector3(0, -0.4f, -counterJibLength + 0.5f + i * 0.85f), new Vector3(2.4f, 2.2f, 0.8f), concrete);
            SceneLifeKit.Box("Winch", slew, new Vector3(0, 1.0f, -5f), new Vector3(1.6f, 1.0f, 1.4f), dark);

            // pointe (A) et tirants
            float apexH = 8f;
            SceneLifeKit.LatticeY(slew, new Vector3(0, 0.6f, 0), 1.3f, apexH, 0.12f, yellow);
            Vector3 apex = new Vector3(0, 0.6f + apexH, 0);
            Tie(slew, apex, new Vector3(0, 2.1f, 1f + jibLength * 0.72f), dark);
            Tie(slew, apex, new Vector3(0, 2.1f, -1f - counterJibLength + 0.5f), dark);
            SceneLifeKit.Box("Beacon", slew, apex + new Vector3(0, 0.25f, 0), new Vector3(0.35f, 0.35f, 0.35f), red);
            SceneLifeKit.Box("BeaconTip", slew, new Vector3(0, 2.3f, 1f + jibLength), new Vector3(0.3f, 0.3f, 0.3f), red);

            // chariot, câble, crochet, charge
            trolleyMin = 6f;
            trolleyMax = jibLength - 3f;
            trolley = SceneLifeKit.Node("Trolley", slew, new Vector3(0, 0.6f, trolleyMin));
            SceneLifeKit.Box("TrolleyBody", trolley, Vector3.zero, new Vector3(1.7f, 0.5f, 1.4f), dark);
            hook = SceneLifeKit.Node("Hook", slew, new Vector3(0, -10f, trolleyMin));
            SceneLifeKit.Box("HookBlock", hook, new Vector3(0, 0.4f, 0), new Vector3(0.6f, 0.8f, 0.4f), yellow);
            SceneLifeKit.Box("Sling", hook, new Vector3(0, -0.8f, 0), new Vector3(0.05f, 1.6f, 2.2f), dark);
            for (int i = 0; i < 6; i++) // botte de poutrelles de 6 m
                SceneLifeKit.Box("Beam", hook, new Vector3((i % 3 - 1) * 0.32f, -1.75f - (i / 3) * 0.32f, 0), new Vector3(0.28f, 0.3f, 6f), steel);
            var cableGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cableGo.name = "HoistCable";
            SceneLifeKit.Kill(cableGo.GetComponent<Collider>());
            cableGo.GetComponent<MeshRenderer>().sharedMaterial = dark;
            cable = cableGo.transform;
            cable.SetParent(slew, false);

            // boucle de travail : monter, pivoter + avancer, descendre, pause, puis retour
            float low = -hoistRange, high = -6f;
            float yawA = -slewSpan / 2f, yawB = slewSpan / 2f;
            // les deux zones de travail sont en bout de flèche : la grue doit être placée près du bord du toit,
            // flèche orientée vers le vide, pour que la charge descende le long de la façade
            float tA = trolleyMin + (trolleyMax - trolleyMin) * 0.7f, tB = trolleyMax;
            poses = new[]
            {
                new Pose(yawA, tA, low),   // charge posée en bas, zone A
                new Pose(yawA, tA, high),  // levage
                new Pose(yawB, tB, high),  // orientation + chariot
                new Pose(yawB, tB, low),   // descente
                new Pose(yawB, tB, low),   // pause (dépose)
                new Pose(yawB, tB, high),  // remontée
                new Pose(yawA, tA, high),  // retour
                new Pose(yawA, tA, low),   // descente
                new Pose(yawA, tA, low),   // pause (accroche)
            };
            durations = new float[poses.Length];
            for (int i = 0; i < poses.Length; i++)
            {
                var a = poses[i]; var b = poses[(i + 1) % poses.Length];
                float d = Mathf.Max(Mathf.Abs(b.depth - a.depth) / hoistSpeed,
                                    Mathf.Abs(Mathf.DeltaAngle(a.yaw, b.yaw)) / slewSpeed,
                                    Mathf.Abs(b.trolley - a.trolley) / 0.6f);
                durations[i] = d < 0.01f ? pauseSeconds : d * 1.15f;
            }
            // départ décalé, pour que deux grues ne soient pas synchrones
            var rng = new System.Random(seed);
            step = rng.Next(poses.Length);
            stepT = (float)rng.NextDouble() * durations[step];
            Apply();
        }

        static void Tie(Transform parent, Vector3 a, Vector3 b, Material m)
        {
            var t = SceneLifeKit.Box("Tie", parent, Vector3.zero, Vector3.one, m);
            Vector3 d = b - a;
            t.localPosition = (a + b) / 2f;
            t.localRotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
            t.localScale = new Vector3(0.07f, d.magnitude, 0.07f);
        }

        void Update() { Tick(Time.deltaTime); }

        /// <summary>Avance l'animation de dt secondes (appelé par Update ; utilisable hors Play pour les aperçus).</summary>
        public void Tick(float dt)
        {
            if (poses == null) return;
            stepT += dt;
            while (stepT >= durations[step]) { stepT -= durations[step]; step = (step + 1) % poses.Length; }
            lastDt = dt;
            Apply();
        }

        float lastDt;

        void Apply()
        {
            var a = poses[step]; var b = poses[(step + 1) % poses.Length];
            float u = SceneLifeKit.Smooth(stepT / durations[step]);
            float yaw = Mathf.LerpAngle(a.yaw, b.yaw, u);
            float tro = Mathf.Lerp(a.trolley, b.trolley, u);
            float depth = Mathf.Lerp(a.depth, b.depth, u);
            slew.localRotation = Quaternion.Euler(0, yaw, 0);
            trolley.localPosition = new Vector3(0, 0.6f, tro);

            // léger balancement de la charge quand la flèche tourne
            bool slewing = Mathf.Abs(Mathf.DeltaAngle(a.yaw, b.yaw)) > 0.1f;
            float ropeLen = Mathf.Abs(depth);
            swayPhase += lastDt * Mathf.Sqrt(9.81f / Mathf.Max(ropeLen, 1f));
            float amp = (slewing ? 0.6f : 0.25f) * Mathf.Sin(u * Mathf.PI) + 0.12f;
            Vector3 sway = new Vector3(Mathf.Sin(swayPhase) * amp, 0, Mathf.Sin(swayPhase * 0.71f) * amp * 0.5f);
            hook.localPosition = new Vector3(0, 0.3f + depth, tro) + sway;
            hook.localRotation = Quaternion.Euler(0, Mathf.Sin(swayPhase * 0.3f) * 8f, 0);

            SceneLifeKit.StretchCable(cable, trolley.position, hook.TransformPoint(new Vector3(0, 0.8f, 0)), 0.05f);
        }
    }
}
