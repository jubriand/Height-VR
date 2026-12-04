using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using XRDevice = UnityEngine.XR.InputDevice;
using XRUsages = UnityEngine.XR.CommonUsages;
using XRNode = UnityEngine.XR.XRNode;
using XRDevices = UnityEngine.XR.InputDevices;

namespace VRStudy
{
    public enum ControllerHand { Left, Right }
    public enum ControllerPart { Stick, Button1, Button2, Trigger, Grip }   // Button1 = X / A, Button2 = Y / B

    /// <summary>
    /// Manette dessinée d'après les manettes du Quest 3 (aucun asset, aucun SDK Meta) : poignée gris clair
    /// mat, tête ronde avec un disque noir brillant portant le stick et les deux boutons lettrés, trois
    /// voyants verts côté intérieur, gâchette à l'avant et bouton grip sur le côté intérieur.
    /// Les pièces peuvent être mises en surbrillance (halo bleu pulsé, comme dans les menus du casque) et
    /// réagissent aux appuis réels.
    /// Repère du modèle = pose de visée (« aim ») : +Z vers où pointe la manette, +Y vers le haut, +X à droite ;
    /// origine au centre de la main (pose de préhension, « grip »).
    /// </summary>
    public class ControllerModel : MonoBehaviour
    {
        public ControllerHand hand;
        public static readonly Color GlowColor = new Color(0.20f, 0.55f, 1.00f);

        readonly Dictionary<ControllerPart, List<Renderer>> parts = new Dictionary<ControllerPart, List<Renderer>>();
        readonly Dictionary<Renderer, Material> baseMat = new Dictionary<Renderer, Material>();
        readonly HashSet<ControllerPart> lit = new HashSet<ControllerPart>();
        Transform stickPivot, btn1, btn2, triggerPivot, grip;
        Vector3 btn1Rest, btn2Rest, gripRest;
        Quaternion faceRot, triggerRest;
        Vector3 inner;

        /// <summary>Normale du disque de la tête et direction « avant » dans ce disque (repère local).</summary>
        public Vector3 FaceNormal { get; private set; }
        public Vector3 FaceForward { get; private set; }
        public Vector3 FaceCenter { get; private set; }

        static Material body, plate, button, chrome, rubber, darkGrey, led, glow;

        public static ControllerModel Create(ControllerHand hand, Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var m = go.AddComponent<ControllerModel>();
            m.hand = hand;
            m.Build();
            return m;
        }

        static void EnsureMaterials()
        {
            if (body != null) return;
            body = MaterialFactory.Lit(new Color(0.76f, 0.76f, 0.77f), 0.22f);       // plastique gris clair mat
            darkGrey = MaterialFactory.Lit(new Color(0.60f, 0.60f, 0.62f), 0.30f);   // gâchette, grip
            plate = MaterialFactory.Lit(new Color(0.17f, 0.165f, 0.16f), 0.38f);     // disque gris anthracite satiné (Touch Plus)
            button = MaterialFactory.Lit(new Color(0.10f, 0.10f, 0.105f), 0.62f);
            chrome = MaterialFactory.Lit(new Color(0.78f, 0.77f, 0.74f), 0.85f, 0.9f);   // liseré clair des boutons
            rubber = MaterialFactory.Lit(new Color(0.07f, 0.07f, 0.075f), 0.20f);
            led = MaterialFactory.Lit(new Color(0.1f, 0.6f, 0.2f), 0.5f);
            MaterialFactory.SetEmission(led, null, new Color(0.25f, 1.0f, 0.35f) * 1.6f);
            glow = MaterialFactory.Lit(GlowColor * 0.6f, 0.6f);
            MaterialFactory.SetEmission(glow, null, GlowColor);
        }

        /// <summary>Halo pulsé partagé par toutes les pièces en surbrillance.</summary>
        public static void PulseGlow()
        {
            if (glow == null) return;
            float k = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 5f);
            glow.SetColor("_EmissionColor", GlowColor * (0.8f + 1.4f * k));
        }

        void Build()
        {
            EnsureMaterials();
            float s = hand == ControllerHand.Left ? 1f : -1f;
            inner = new Vector3(s, 0, 0);                                  // vers l'autre main
            Vector3 n = new Vector3(0, 0.94f, -0.34f).normalized;          // disque tourné vers le haut et vers soi
            Vector3 f = (Vector3.forward - n * n.z).normalized;            // « avant » dans le plan du disque
            Vector3 hd = new Vector3(s * 0.12f, -0.82f, -0.56f).normalized; // poignée : vers le bas et vers soi
            Vector3 c = -hd * 0.068f;                                      // centre de la tête (origine = main)
            FaceNormal = n; FaceForward = f; FaceCenter = c;
            faceRot = Quaternion.LookRotation(f, n);                       // y local = normale du disque
            Quaternion handleRot = Quaternion.LookRotation(hd, n);

            // tête ronde : bague grise + disque noir
            Cyl("Ring", transform, c - n * 0.004f, faceRot, new Vector3(0.068f, 0.0105f, 0.068f), body, null);
            Cyl("RingTop", transform, c + n * 0.0055f, faceRot, new Vector3(0.064f, 0.0012f, 0.064f), body, null);
            Cyl("Plate", transform, c + n * 0.0068f, faceRot, new Vector3(0.062f, 0.0012f, 0.062f), plate, null);
            // dessous de la tête et col qui rejoint la poignée
            Ellipsoid("HeadBottom", transform, c - n * 0.013f + hd * 0.006f, faceRot, new Vector3(0.062f, 0.020f, 0.060f), body, null);
            Ellipsoid("Neck", transform, c + hd * 0.030f - n * 0.006f, handleRot, new Vector3(0.042f, 0.040f, 0.060f), body, null);
            // poignée effilée
            Ellipsoid("Handle", transform, c + hd * 0.075f, handleRot, new Vector3(0.031f, 0.036f, 0.112f), body, null);
            Ellipsoid("HandleEnd", transform, c + hd * 0.118f, handleRot, new Vector3(0.026f, 0.030f, 0.042f), body, null);

            // stick (côté intérieur, un peu vers l'avant), pivot à sa base pour l'inclinaison
            Vector3 plateTop = c + n * 0.0082f;
            stickPivot = new GameObject("StickPivot").transform;
            stickPivot.SetParent(transform, false);
            stickPivot.localPosition = plateTop - inner * 0.011f + f * 0.007f;   // stick côté extérieur
            stickPivot.localRotation = faceRot;
            Cyl("StickBase", stickPivot, Vector3.up * 0.0006f, Quaternion.identity, new Vector3(0.024f, 0.0008f, 0.024f), rubber, null);
            Cyl("StickPost", stickPivot, Vector3.up * 0.004f, Quaternion.identity, new Vector3(0.007f, 0.004f, 0.007f), rubber, ControllerPart.Stick);
            Cyl("StickCap", stickPivot, Vector3.up * 0.0092f, Quaternion.identity, new Vector3(0.019f, 0.0016f, 0.019f), rubber, ControllerPart.Stick);
            Cyl("StickRim", stickPivot, Vector3.up * 0.0102f, Quaternion.identity, new Vector3(0.021f, 0.0008f, 0.021f), button, ControllerPart.Stick);

            // boutons côté extérieur : 1 = X/A (vers soi), 2 = Y/B (vers l'avant)
            btn1Rest = plateTop + inner * 0.004f - f * 0.010f + n * 0.0012f;    // X/A : centre, vers soi
            btn2Rest = plateTop + inner * 0.014f + f * 0.006f + n * 0.0012f;    // Y/B : côté intérieur, vers l'avant
            Cyl("Button1Rim", transform, btn1Rest - n * 0.0006f, faceRot, new Vector3(0.0135f, 0.0010f, 0.0135f), chrome, null);
            Cyl("Button2Rim", transform, btn2Rest - n * 0.0006f, faceRot, new Vector3(0.0135f, 0.0010f, 0.0135f), chrome, null);
            btn1 = Cyl("Button1", transform, btn1Rest, faceRot, new Vector3(0.0115f, 0.0016f, 0.0115f), button, ControllerPart.Button1).transform;
            btn2 = Cyl("Button2", transform, btn2Rest, faceRot, new Vector3(0.0115f, 0.0016f, 0.0115f), button, ControllerPart.Button2).transform;
            Letter(btn1, hand == ControllerHand.Left ? "X" : "A");
            Letter(btn2, hand == ControllerHand.Left ? "Y" : "B");
            Cyl("MenuButton", transform, plateTop - inner * 0.014f - f * 0.014f + n * 0.0004f, faceRot, new Vector3(0.0072f, 0.0006f, 0.0072f), button, null);
            for (int k = -1; k <= 1; k++)   // pictogramme ≡ (menu à gauche, Meta à droite)
                Box("MenuGlyph", transform, plateTop - inner * 0.014f - f * (0.014f + k * 0.0013f) + n * 0.0009f, faceRot, new Vector3(0.0036f, 0.0002f, 0.0005f), chrome, null);

            // trois voyants verts sur le bord intérieur du disque
            for (int i = 0; i < 4; i++)   // quatre voyants verts alignés sur le bord intérieur
            {
                float a = (i - 1.5f) * 6.5f * Mathf.Deg2Rad;
                Vector3 p = plateTop + (inner * Mathf.Cos(a) + f * Mathf.Sin(a)) * 0.0265f + n * 0.0003f;
                Ellipsoid("Led", transform, p, faceRot, new Vector3(0.0018f, 0.0010f, 0.0018f), led, null);
            }

            // gâchette (sous l'avant de la tête, pivot pour l'appui) et grip (côté intérieur de la poignée)
            triggerPivot = new GameObject("TriggerPivot").transform;
            triggerPivot.SetParent(transform, false);
            triggerPivot.localPosition = c - n * 0.016f + f * 0.022f;
            triggerRest = Quaternion.LookRotation(hd, Vector3.forward);
            triggerPivot.localRotation = triggerRest;
            Box("Trigger", triggerPivot, new Vector3(0, 0.003f, 0.013f), Quaternion.Euler(-12f, 0, 0), new Vector3(0.017f, 0.010f, 0.028f), darkGrey, ControllerPart.Trigger);
            Box("TriggerTip", triggerPivot, new Vector3(0, 0.0075f, 0.027f), Quaternion.Euler(-40f, 0, 0), new Vector3(0.016f, 0.008f, 0.010f), darkGrey, ControllerPart.Trigger);
            gripRest = c + hd * 0.055f + inner * 0.017f + Vector3.forward * 0.004f;
            grip = Box("Grip", transform, gripRest, handleRot, new Vector3(0.008f, 0.020f, 0.040f), darkGrey, ControllerPart.Grip).transform;
        }

        // ------------------------------------------------------------------ pièces
        GameObject Part(string name, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, Mesh mesh, Material mat, ControllerPart? p)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            if (p.HasValue)
            {
                if (!parts.TryGetValue(p.Value, out var list)) parts[p.Value] = list = new List<Renderer>();
                list.Add(mr);
                baseMat[mr] = mat;
            }
            return go;
        }

        GameObject Ellipsoid(string n, Transform t, Vector3 p, Quaternion q, Vector3 s, Material m, ControllerPart? part) => Part(n, t, p, q, s, LowPoly.Sphere, m, part);
        // cylindre LowPoly : hauteur 2, rayon 0,5 -> s = (diamètre, demi-hauteur, diamètre)
        GameObject Cyl(string n, Transform t, Vector3 p, Quaternion q, Vector3 s, Material m, ControllerPart? part) => Part(n, t, p, q, s, SmoothCylinder, m, part);

        // cylindre lisse (32 côtés), mêmes dimensions que LowPoly.Cylinder : hauteur 2, rayon 0,5
        static Mesh smoothCyl;
        static Mesh SmoothCylinder
        {
            get
            {
                if (smoothCyl != null) return smoothCyl;
                const int N = 32;
                var v = new List<Vector3>(); var nr = new List<Vector3>(); var tr = new List<int>();
                for (int cap = -1; cap <= 1; cap += 2)
                {
                    int c0 = v.Count;
                    v.Add(new Vector3(0, cap, 0)); nr.Add(new Vector3(0, cap, 0));
                    for (int i = 0; i <= N; i++)
                    {
                        float a = i * Mathf.PI * 2f / N;
                        v.Add(new Vector3(Mathf.Cos(a) * 0.5f, cap, Mathf.Sin(a) * 0.5f)); nr.Add(new Vector3(0, cap, 0));
                    }
                    for (int i = 0; i < N; i++)
                        if (cap > 0) { tr.Add(c0); tr.Add(c0 + i + 2); tr.Add(c0 + i + 1); }
                        else { tr.Add(c0); tr.Add(c0 + i + 1); tr.Add(c0 + i + 2); }
                }
                int s0 = v.Count;
                for (int i = 0; i <= N; i++)
                {
                    float a = i * Mathf.PI * 2f / N;
                    var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    v.Add(d * 0.5f + Vector3.down); nr.Add(d);
                    v.Add(d * 0.5f + Vector3.up); nr.Add(d);
                }
                for (int i = 0; i < N; i++)
                {
                    int a = s0 + i * 2;
                    tr.Add(a); tr.Add(a + 1); tr.Add(a + 3);
                    tr.Add(a); tr.Add(a + 3); tr.Add(a + 2);
                }
                smoothCyl = new Mesh { name = "SmoothCylinder" };
                smoothCyl.SetVertices(v); smoothCyl.SetNormals(nr); smoothCyl.SetTriangles(tr, 0);
                smoothCyl.RecalculateBounds();
                return smoothCyl;
            }
        }
        GameObject Box(string n, Transform t, Vector3 p, Quaternion q, Vector3 s, Material m, ControllerPart? part)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var col = go.GetComponent<Collider>();
            if (Application.isPlaying) Destroy(col); else DestroyImmediate(col);
            go.name = n;
            go.transform.SetParent(t, false);
            go.transform.localPosition = p; go.transform.localRotation = q; go.transform.localScale = s;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = m; mr.shadowCastingMode = ShadowCastingMode.Off;
            if (part.HasValue)
            {
                if (!parts.TryGetValue(part.Value, out var list)) parts[part.Value] = list = new List<Renderer>();
                list.Add(mr); baseMat[mr] = m;
            }
            return go;
        }

        static void Letter(Transform buttonTr, string s)
        {
            var go = new GameObject("Letter");
            go.transform.SetParent(buttonTr, false);
            // le bouton est un cylindre aplati (échelle non uniforme) : on compense pour garder une lettre nette
            Vector3 ls = buttonTr.localScale;
            go.transform.localScale = new Vector3(1f / ls.x, 1f / ls.z, 1f / ls.y) * 0.009f;   // (lettre tournée de 90° : y local = z du bouton)
            go.transform.localPosition = Vector3.up * 1.05f;
            go.transform.localRotation = Quaternion.Euler(90, 0, 0);
            var tm = go.AddComponent<TextMesh>();
            Font f = null;
            try { f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
            tm.font = f; tm.text = s; tm.fontSize = 64; tm.characterSize = 0.1f;
            tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
            tm.color = new Color(0.85f, 0.85f, 0.88f);
            var mr = go.GetComponent<MeshRenderer>();
            if (f != null) mr.sharedMaterial = f.material;
        }

        // ------------------------------------------------------------------ état
        public void SetHighlights(ICollection<ControllerPart> on)
        {
            lit.Clear();
            if (on != null) foreach (var p in on) lit.Add(p);
            Refresh(null);
        }

        public Transform PartTransform(ControllerPart p)
        {
            switch (p)
            {
                case ControllerPart.Stick: return stickPivot;
                case ControllerPart.Button1: return btn1;
                case ControllerPart.Button2: return btn2;
                case ControllerPart.Trigger: return triggerPivot;
                default: return grip;
            }
        }

        void Refresh(HashSet<ControllerPart> pressed)
        {
            foreach (var kv in parts)
            {
                bool on = lit.Contains(kv.Key) || (pressed != null && pressed.Contains(kv.Key));
                foreach (var r in kv.Value) r.sharedMaterial = on ? glow : baseMat[r];
            }
        }

        readonly HashSet<ControllerPart> pressedNow = new HashSet<ControllerPart>();

        /// <summary>Reflète l'état réel de la manette (stick incliné, boutons enfoncés, pièces pressées éclairées).</summary>
        public void ApplyInput(XRDevice d)
        {
            if (!d.isValid) return;
            pressedNow.Clear();
            d.TryGetFeatureValue(XRUsages.primary2DAxis, out Vector2 ax);
            stickPivot.localRotation = faceRot * Quaternion.Euler(ax.y * 18f, 0, -ax.x * 18f);
            if ((d.TryGetFeatureValue(XRUsages.primary2DAxisClick, out bool sc) && sc) || ax.sqrMagnitude > 0.25f) pressedNow.Add(ControllerPart.Stick);
            bool b1 = d.TryGetFeatureValue(XRUsages.primaryButton, out bool v1) && v1;
            bool b2 = d.TryGetFeatureValue(XRUsages.secondaryButton, out bool v2) && v2;
            btn1.localPosition = btn1Rest - FaceNormal * (b1 ? 0.0012f : 0f);
            btn2.localPosition = btn2Rest - FaceNormal * (b2 ? 0.0012f : 0f);
            if (b1) pressedNow.Add(ControllerPart.Button1);
            if (b2) pressedNow.Add(ControllerPart.Button2);
            d.TryGetFeatureValue(XRUsages.trigger, out float tr);
            triggerPivot.localRotation = triggerRest * Quaternion.Euler(-16f * tr, 0, 0);
            if (tr > 0.5f) pressedNow.Add(ControllerPart.Trigger);
            d.TryGetFeatureValue(XRUsages.grip, out float g);
            grip.localPosition = gripRest - inner * (0.003f * g);
            if (g > 0.5f) pressedNow.Add(ControllerPart.Grip);
            Refresh(pressedNow);
        }
    }

    /// <summary>
    /// Affiche les deux manettes suivies dans la main du participant (même repère que la caméra, comme
    /// HeadPoseDriver) et met en surbrillance les boutons utiles à l'écran courant.
    /// </summary>
    [DefaultExecutionOrder(-1900)]
    public class ControllerTracker : MonoBehaviour
    {
        public static ControllerTracker Instance { get; private set; }
        public ControllerModel Left { get; private set; }
        public ControllerModel Right { get; private set; }

        public static ControllerTracker Ensure(Camera cam)
        {
            if (Instance != null || cam == null) return Instance;
            var parent = cam.transform.parent;   // même espace de suivi que la tête
            var go = new GameObject("Controllers");
            go.transform.SetParent(parent, false);
            Instance = go.AddComponent<ControllerTracker>();
            Instance.Left = ControllerModel.Create(ControllerHand.Left, go.transform, "LeftController");
            Instance.Right = ControllerModel.Create(ControllerHand.Right, go.transform, "RightController");
            return Instance;
        }

        void OnEnable() => Application.onBeforeRender += Pose;
        void OnDisable() => Application.onBeforeRender -= Pose;

        void Update()
        {
            ControllerModel.PulseGlow();
            Pose();
            var l = XRDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            var r = XRDevices.GetDeviceAtXRNode(XRNode.RightHand);
            Left.ApplyInput(l);
            Right.ApplyInput(r);
        }

        void Pose()
        {
            Place(Left, XRNode.LeftHand);
            Place(Right, XRNode.RightHand);
        }

        static readonly UnityEngine.XR.InputFeatureUsage<Quaternion> PointerRotation =
            new UnityEngine.XR.InputFeatureUsage<Quaternion>("PointerRotation");
        static readonly bool[] logged = new bool[2];

        // Position = pose de préhension (centre de la main) ; orientation = pose de visée (+Z vers où l'on
        // pointe, +Y vers le haut), dont le sens est le même pour les deux mains. Si la pose de visée n'est
        // pas fournie, on la déduit de la pose de préhension (poignée inclinée d'environ 60°).
        static void Place(ControllerModel m, XRNode node)
        {
            if (m == null) return;
            var d = XRDevices.GetDeviceAtXRNode(node);
            Vector3 pos = Vector3.zero; Quaternion rot = Quaternion.identity;
            bool ok = d.isValid
                      && d.TryGetFeatureValue(XRUsages.devicePosition, out pos)
                      && d.TryGetFeatureValue(XRUsages.deviceRotation, out rot);
            bool tracked = ok && (!d.TryGetFeatureValue(XRUsages.isTracked, out bool t) || t);
            if (m.gameObject.activeSelf != tracked) m.gameObject.SetActive(tracked);
            if (!tracked) return;
            bool hasAim = d.TryGetFeatureValue(PointerRotation, out Quaternion aim) && aim != new Quaternion(0, 0, 0, 0);
            Quaternion q = hasAim ? aim : rot * Quaternion.Euler(60f, 0, 0);
            int i = node == XRNode.LeftHand ? 0 : 1;
            if (!logged[i] && Application.isPlaying)
            {
                logged[i] = true;
                var rel = Quaternion.Inverse(rot) * (hasAim ? aim : q);
                var usages = new List<UnityEngine.XR.InputFeatureUsage>();
                d.TryGetFeatureUsages(usages);
                var names = new List<string>(); foreach (var u in usages) names.Add(u.name);
                Debug.Log($"[VRStudy] Manette {node} : visée={(hasAim ? "PointerRotation" : "déduite")} ; visée dans le repère grip : avant={rel * Vector3.forward} haut={rel * Vector3.up} ; usages={string.Join(",", names)}");
            }
            m.transform.localPosition = pos;
            m.transform.localRotation = q;
        }

        public void SetHighlights(List<ControllerPart> left, List<ControllerPart> right)
        {
            if (Left != null) Left.SetHighlights(left);
            if (Right != null) Right.SetHighlights(right);
        }
    }

    /// <summary>
    /// Aide visuelle des menus : les deux manettes en grand à côté de l'écran, tournées vers le participant,
    /// avec les boutons utiles en surbrillance et ce qu'ils font écrit à côté (au lieu de « X : commencer »).
    /// </summary>
    public class ControllerHints : MonoBehaviour
    {
        public struct Hint
        {
            public StudyAction action; public string label;
            public Hint(StudyAction a, string l) { action = a; label = l; }
        }

        ControllerModel left, right;
        Transform labels;
        string current = null;
        Vector2 screen;
        Font font;

        public void Init(Transform screenAnchor, Vector2 screenSize)
        {
            screen = screenSize;
            transform.SetParent(screenAnchor, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
            left = ControllerModel.Create(ControllerHand.Left, transform, "HintLeft");
            right = ControllerModel.Create(ControllerHand.Right, transform, "HintRight");
            Place(left, -1f);
            Place(right, 1f);
            labels = new GameObject("Labels").transform;
            labels.SetParent(transform, false);
            Clear();
        }

        // manette « présentée » : plaque face au participant (qui est du côté -Z de l'écran), poignée vers le bas
        void Place(ControllerModel m, float side)
        {
            Quaternion faceToLocal = Quaternion.LookRotation(m.FaceNormal, m.FaceForward);
            // on veut : disque tourné vers le participant (légèrement vers le haut), avant du disque -> +Y
            Quaternion target = Quaternion.LookRotation(new Vector3(0, 0.25f, -1f).normalized, Vector3.up);
            m.transform.localRotation = target * Quaternion.Inverse(faceToLocal);
            const float scale = 2.0f;
            m.transform.localScale = Vector3.one * scale;
            // la tête de la manette est à hauteur du haut de l'écran, la poignée descend en dessous
            Vector3 head = m.transform.localRotation * m.FaceCenter * scale;
            m.transform.localPosition = new Vector3(side * (screen.x / 2f + 0.11f), screen.y * 0.18f, -0.03f) - head;
        }

        static (ControllerHand hand, ControllerPart part) Map(StudyAction a)
        {
            switch (a)
            {
                case StudyAction.Yes: return (ControllerHand.Right, ControllerPart.Trigger);
                case StudyAction.No: return (ControllerHand.Right, ControllerPart.Button2);
                case StudyAction.Next: return (ControllerHand.Left, ControllerPart.Button1);
                case StudyAction.Recenter: return (ControllerHand.Left, ControllerPart.Button2);
                case StudyAction.Test: return (ControllerHand.Left, ControllerPart.Grip);
                default: return (ControllerHand.Left, ControllerPart.Stick);   // stick (haut/bas/gauche/droite, clic)
            }
        }

        public void Clear()
        {
            if (current == "") return;
            current = "";
            gameObject.SetActive(false);
            if (ControllerTracker.Instance != null) ControllerTracker.Instance.SetHighlights(null, null);
        }

        public void Show(params Hint[] hints)
        {
            if (hints == null || hints.Length == 0) { Clear(); return; }
            string key = "";
            foreach (var h in hints) key += h.action + ":" + h.label + "|";
            gameObject.SetActive(true);
            if (key == current) return;
            current = key;

            for (int i = labels.childCount - 1; i >= 0; i--)
            {
                var c = labels.GetChild(i).gameObject;
                if (Application.isPlaying) Destroy(c); else DestroyImmediate(c);
            }
            var l = new List<ControllerPart>(); var r = new List<ControllerPart>();
            // regroupe les libellés d'une même pièce (ex. stick : changer / clic : calibrer)
            var text = new Dictionary<(ControllerHand, ControllerPart), string>();
            foreach (var h in hints)
            {
                var (hand, part) = Map(h.action);
                (hand == ControllerHand.Left ? l : r).Add(part);
                var k = (hand, part);
                text[k] = text.TryGetValue(k, out var s) ? s + "\n" + h.label : h.label;
            }
            left.SetHighlights(l);
            right.SetHighlights(r);
            if (ControllerTracker.Instance != null) ControllerTracker.Instance.SetHighlights(l, r);

            // libellés empilés à l'extérieur de chaque manette, reliés à la pièce par un trait
            var rows = new Dictionary<ControllerHand, int>();
            foreach (var kv in text)
            {
                var (hand, part) = kv.Key;
                var model = hand == ControllerHand.Left ? left : right;
                float side = hand == ControllerHand.Left ? -1f : 1f;
                rows.TryGetValue(hand, out int row); rows[hand] = row + 1;
                Vector3 partPos = transform.InverseTransformPoint(model.PartTransform(part).position);
                Vector3 labelPos = new Vector3(side * (screen.x / 2f + 0.20f), screen.y * 0.36f - row * 0.065f, -0.03f);
                Label(kv.Value, labelPos, side);
                Line(partPos + new Vector3(0, 0, -0.005f), labelPos - new Vector3(side * 0.005f, 0, 0));
            }
        }

        void Label(string s, Vector3 pos, float side)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(labels, false);
            go.transform.localPosition = pos;
            var tm = go.AddComponent<TextMesh>();
            tm.font = font; tm.text = s; tm.fontSize = 64; tm.characterSize = 0.0042f;
            tm.anchor = side < 0 ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
            tm.alignment = side < 0 ? TextAlignment.Right : TextAlignment.Left;
            tm.color = new Color(0.75f, 0.88f, 1f);
            var mr = go.GetComponent<MeshRenderer>();
            if (font != null) mr.sharedMaterial = font.material;
            // plaque sombre derrière le texte : lisible sur le ciel comme sur les murs blancs
            if (plateMat == null) plateMat = MaterialFactory.Lit(new Color(0.05f, 0.06f, 0.08f), 0.3f);
            int lines = 1, longest = 0, cur = 0;
            foreach (char ch in s) { if (ch == '\n') { lines++; cur = 0; } else longest = Mathf.Max(longest, ++cur); }
            float w = longest * 0.0145f + 0.02f, h = lines * 0.031f + 0.012f;
            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var col = plate.GetComponent<Collider>();
            if (Application.isPlaying) Destroy(col); else DestroyImmediate(col);
            plate.transform.SetParent(labels, false);
            plate.transform.localPosition = pos + new Vector3(side * (w / 2f - 0.01f), 0, 0.004f);
            plate.transform.localScale = new Vector3(w, h, 0.002f);
            var pr = plate.GetComponent<MeshRenderer>();
            pr.sharedMaterial = plateMat; pr.shadowCastingMode = ShadowCastingMode.Off;
        }

        static Material lineMat, plateMat;
        void Line(Vector3 a, Vector3 b)
        {
            if (lineMat == null) { lineMat = MaterialFactory.Lit(ControllerModel.GlowColor * 0.5f, 0.3f); MaterialFactory.SetEmission(lineMat, null, ControllerModel.GlowColor * 0.8f); }
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var col = go.GetComponent<Collider>();
            if (Application.isPlaying) Destroy(col); else DestroyImmediate(col);
            go.transform.SetParent(labels, false);
            go.transform.localPosition = (a + b) / 2f;
            go.transform.localRotation = Quaternion.LookRotation(b - a, Vector3.back);
            go.transform.localScale = new Vector3(0.0012f, 0.0012f, Vector3.Distance(a, b));
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = lineMat; mr.shadowCastingMode = ShadowCastingMode.Off;
        }
    }
}
