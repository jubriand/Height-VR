using UnityEngine;

namespace VRStudy
{
    /// <summary>
    /// Nacelle de laveurs de vitres suspendue à deux câbles le long d'une façade.
    /// Elle descend lentement par paliers d'un étage, s'arrête pour laver (les bras frottent),
    /// puis remonte d'une traite : mouvement vertical lent, visible et réaliste.
    ///
    /// Utilisation : WindowCleaners.Create(parent, pointHautDeFacadeMonde, normaleSortanteMonde, descenteMax);
    /// </summary>
    public class WindowCleaners : MonoBehaviour
    {
        public float floorHeight = 3.6f;
        public float descent = 90f;          // course totale sous le toit (m)
        public float topDepth = 4f;          // haut de la zone de travail sous le toit (m) : la nacelle remonte jusque-là
        public float lowerSpeed = 0.35f;     // m/s (réel : 0,2 à 0,5)
        public float raiseSpeed = 0.5f;
        public float washSeconds = 9f;
        public int seed = 3;

        Transform gondola, cableL, cableR, anchorL, anchorR;
        Transform[] arms;
        float y;            // profondeur actuelle sous le toit (positive vers le bas)
        float target;
        float wait;
        bool goingUp;
        float t0;

        public static WindowCleaners Create(Transform parent, Vector3 facadeTopWorld, Vector3 outwardNormal,
                                            float descent, int seed = 3, float topDepth = 4f)
        {
            var go = new GameObject("WindowCleaners");
            go.transform.SetParent(parent, true);
            go.transform.position = facadeTopWorld;
            Vector3 n = Vector3.ProjectOnPlane(outwardNormal, Vector3.up).normalized;
            go.transform.rotation = Quaternion.LookRotation(n, Vector3.up);   // +Z local = vers l'extérieur
            var w = go.AddComponent<WindowCleaners>();
            w.descent = descent;
            w.topDepth = topDepth;
            w.seed = seed;
            w.Build();
            return w;
        }

        public void Build()
        {
            var white = MaterialFactory.Lit(new Color(0.88f, 0.89f, 0.9f), 0.4f, 0.5f);
            var dark = MaterialFactory.Lit(new Color(0.1f, 0.1f, 0.11f), 0.4f, 0.5f);
            var hiVis = MaterialFactory.Lit(new Color(1f, 0.45f, 0.05f), 0.3f);      // gilet orange
            var navy = MaterialFactory.Lit(new Color(0.12f, 0.15f, 0.25f), 0.2f);
            var skin = MaterialFactory.Lit(new Color(0.78f, 0.6f, 0.48f), 0.3f);
            var helmet = MaterialFactory.Lit(new Color(0.95f, 0.95f, 0.92f), 0.6f);

            var root = transform;
            // bras de toit (BMU) qui dépassent de la façade
            float outZ = 0.85f, half = 2.2f;
            for (int s = -1; s <= 1; s += 2)
            {
                SceneLifeKit.Box("RoofArm", root, new Vector3(s * half, 0.9f, outZ / 2f - 0.8f), new Vector3(0.25f, 0.3f, outZ + 1.6f), white);
                SceneLifeKit.Box("RoofPost", root, new Vector3(s * half, 0.45f, -0.6f), new Vector3(0.25f, 0.9f, 0.25f), white);
            }
            anchorL = SceneLifeKit.Node("AnchorL", root, new Vector3(-half, 0.75f, outZ));
            anchorR = SceneLifeKit.Node("AnchorR", root, new Vector3(half, 0.75f, outZ));

            // nacelle
            gondola = SceneLifeKit.Node("Gondola", root, new Vector3(0, -4f, outZ - 0.1f));
            float gw = 4.6f, gd = 0.8f;
            SceneLifeKit.Box("Floor", gondola, new Vector3(0, 0, 0), new Vector3(gw, 0.08f, gd), dark);
            SceneLifeKit.Box("Kick", gondola, new Vector3(0, 0.15f, gd / 2f), new Vector3(gw, 0.3f, 0.03f), white);
            SceneLifeKit.Box("RailTop", gondola, new Vector3(0, 1.05f, gd / 2f), new Vector3(gw, 0.06f, 0.06f), white);
            SceneLifeKit.Box("RailMid", gondola, new Vector3(0, 0.6f, gd / 2f), new Vector3(gw, 0.04f, 0.04f), white);
            SceneLifeKit.Box("RailBack", gondola, new Vector3(0, 1.05f, -gd / 2f), new Vector3(gw, 0.05f, 0.05f), white);
            for (int s = -1; s <= 1; s += 2)
            {
                SceneLifeKit.Box("End", gondola, new Vector3(s * gw / 2f, 0.55f, 0), new Vector3(0.06f, 1.1f, gd), white);
                SceneLifeKit.Box("Hoist", gondola, new Vector3(s * (gw / 2f - 0.1f), 1.35f, 0.1f), new Vector3(0.35f, 0.5f, 0.35f), dark);
            }
            SceneLifeKit.Box("Bucket", gondola, new Vector3(0.3f, 0.2f, 0.1f), new Vector3(0.35f, 0.3f, 0.3f), MaterialFactory.Lit(new Color(0.1f, 0.35f, 0.8f), 0.4f));

            // deux laveurs face à la vitre (dos à l'extérieur)
            arms = new Transform[2];
            for (int k = 0; k < 2; k++)
            {
                var p = SceneLifeKit.Node("Worker", gondola, new Vector3(k == 0 ? -1.1f : 1.2f, 0.04f, 0.05f));
                SceneLifeKit.Box("Legs", p, new Vector3(0, 0.45f, 0), new Vector3(0.32f, 0.9f, 0.22f), navy);
                SceneLifeKit.Box("Torso", p, new Vector3(0, 1.2f, 0), new Vector3(0.42f, 0.6f, 0.26f), hiVis);
                SceneLifeKit.Box("Head", p, new Vector3(0, 1.62f, 0), new Vector3(0.2f, 0.22f, 0.22f), skin);
                SceneLifeKit.Box("Helmet", p, new Vector3(0, 1.76f, 0), new Vector3(0.26f, 0.1f, 0.28f), helmet);
                var shoulder = SceneLifeKit.Node("Shoulder", p, new Vector3(0.18f, 1.42f, -0.08f));
                SceneLifeKit.Box("Arm", shoulder, new Vector3(0, 0, -0.32f), new Vector3(0.1f, 0.1f, 0.62f), hiVis);
                SceneLifeKit.Box("Squeegee", shoulder, new Vector3(0, 0, -0.66f), new Vector3(0.4f, 0.06f, 0.05f), dark);
                arms[k] = shoulder;
            }

            cableL = MakeCable(dark);
            cableR = MakeCable(dark);

            var rng = new System.Random(seed);
            y = topDepth + (float)rng.NextDouble() * (descent - topDepth) * 0.6f;
            y = Mathf.Round(y / floorHeight) * floorHeight;
            target = y;
            wait = (float)rng.NextDouble() * washSeconds;
            t0 = (float)rng.NextDouble() * 10f;
            Apply();
        }

        Transform MakeCable(Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Cable";
            SceneLifeKit.Kill(go.GetComponent<Collider>());
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            go.transform.SetParent(transform, false);
            return go.transform;
        }

        void Update() { Tick(Time.deltaTime); }

        float clock;

        /// <summary>Avance l'animation de dt secondes (appelé par Update ; utilisable hors Play pour les aperçus).</summary>
        public void Tick(float dt)
        {
            clock += dt;
            if (wait > 0f) { wait -= dt; }
            else if (!Mathf.Approximately(y, target))
            {
                float v = goingUp ? raiseSpeed : lowerSpeed;
                // accélération et freinage doux sur les 0,6 derniers mètres
                float left = Mathf.Abs(target - y);
                v *= Mathf.Clamp(left / 0.6f, 0.15f, 1f);
                y = Mathf.MoveTowards(y, target, v * dt);
            }
            else
            {
                if (goingUp) { goingUp = false; target = y + floorHeight; wait = 4f; }
                else if (y + floorHeight > descent) { goingUp = true; target = topDepth; wait = 3f; }
                else { target = y + floorHeight; wait = washSeconds; }
            }
            Apply();
        }

        void Apply()
        {
            float bob = Mathf.Sin((clock + t0) * 0.7f) * 0.015f; // léger balancement de la nacelle
            gondola.localPosition = new Vector3(bob * 3f, -y, 0.75f);
            bool washing = wait > 0f && !goingUp;
            for (int k = 0; k < arms.Length; k++)
            {
                float ph = (clock + t0) * (washing ? 2.4f : 0.4f) + k * 1.7f;
                float swingY = washing ? Mathf.Sin(ph) * 35f : 0f;
                float swingX = washing ? Mathf.Sin(ph * 0.5f) * 25f - 20f : 40f;
                arms[k].localRotation = Quaternion.Euler(swingX, swingY, 0);
            }
            SceneLifeKit.StretchCable(cableL, anchorL.position, gondola.TransformPoint(new Vector3(-2.2f, 1.6f, 0.1f)), 0.03f);
            SceneLifeKit.StretchCable(cableR, anchorR.position, gondola.TransformPoint(new Vector3(2.2f, 1.6f, 0.1f)), 0.03f);
        }
    }
}
