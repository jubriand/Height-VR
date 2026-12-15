using UnityEngine;
using UnityEngine.Rendering;

namespace VRStudy
{
    /// <summary>
    /// Construit l'environnement à l'exécution, sans aucun asset :
    ///  - Height : toute petite plateforme (1,2 × 1,2 m) en porte-à-faux au bord du toit d'un gratte-ciel
    ///             de ~450 m, le participant assis sur une chaise devant une petite table et son écran ;
    ///             ville procédurale tout autour, sol, routes, voitures, vent.
    ///  - NeutralRoom : salle blanche neutre avec le même bureau et le même écran (pré-test).
    /// Convention : le dessus de la plateforme (ou le sol de la salle) est à y = 0 et centré en (0,0),
    /// le participant regarde vers +Z. Avec un XR Origin en mode "Floor", le sol réel coïncide avec y = 0.
    /// </summary>
    public class EnvironmentBuilder : MonoBehaviour
    {
        [Header("Général")]
        public EnvironmentMode mode = EnvironmentMode.Height;
        public int seed = 1234;
        [Tooltip("Optionnel mais conseillé pour le build Quest : un matériau Lit du projet (URP/Lit ou Standard).")]
        public Material templateMaterial;

        [Header("Plateforme")]
        [Tooltip("Largeur (m, de gauche à droite) : juste un peu plus large que la chaise.")]
        public float platformWidth = 0.62f;
        [Tooltip("Longueur (m, d'avant en arrière) : chaise + table.")]
        public float platformLength = 1.4f;
        public float platformThickness = 0.25f;
        public bool platformRailing = false;
        [Tooltip("Vide (m) entre le bord du toit et la plateforme ; seule une planche de bois les relie.")]
        public float platformGap = 3.2f;
        public float plankWidth = 0.32f;

        [Header("Variante « planche en verre » (mode HeightGlass)")]
        [Tooltip("Plancher de la plateforme en verre : on voit le vide sous la chaise. Les poutres passent alors sur les côtés.")]
        public bool glassPlatform = true;
        [Tooltip("Planche d'accès depuis le toit en verre.")]
        public bool glassPlank = true;
        [Tooltip("Épaisseur (m) du verre feuilleté du plancher.")]
        public float glassThickness = 0.045f;
        [Range(0f, 1f)] public float glassDirt = 0.35f;
        [Tooltip("Déplacement réel : le sol virtuel est calé sur le sol réel (au lieu de la hauteur d'yeux assise), pour se lever et marcher sur le verre, la planche et le toit. Décoché : calage assis de la v3.")]
        public bool glassFreeWalk = true;
        /// <summary>Vrai si la scène en cours se parcourt en marchant (sol réel = sol virtuel).</summary>
        public bool FreeWalk => mode == EnvironmentMode.HeightGlass && glassFreeWalk;

        [Header("Chaise, table et écran (participant assis)")]
        public bool seated = true;
        public float seatHeight = 0.46f;            // assise de la chaise
        [Tooltip("Position (m) du centre de l'assise par rapport au centre de la plateforme (vers l'arrière).")]
        public float chairZ = -0.28f;
        public float deskHeight = 0.72f;            // petite table ; 1,05 si debout
        public float deskWidth = 0.5f;
        public float deskDepth = 0.34f;
        public Vector2 screenSize = new Vector2(0.48f, 0.30f);

        [Header("Tour et ville")]
        public float towerHeight = 450f;
        public float towerFootprint = 36f;
        public float cityRadius = 2200f;
        public float blockPitch = 100f;             // îlot + route
        public float roadWidth = 20f;
        public int carCount = 1300;
        [Tooltip("Vent d'ambiance (coupé pour l'instant à la demande de Julien).")]
        public bool windSound = false;
        [Tooltip("Rumeur de ville étouffée + vent, en fond discret (scène de hauteur)")] public bool cityAmbience = true;
        [Tooltip("Coché : ambiance discrète du 15/12 (CityAmbienceSoft, lointaine, sans bruit large bande). Décoché : ancienne ambiance (CityAmbience).")]
        public bool softAmbience = true;
        [Tooltip("Niveau efficace de l'ambiance discrète (dB FS). -46 ≈ 30 dB sous le bruit blanc du stimulus.")]
        [Range(-70f, -20f)] public float softAmbienceDbfs = -46f;
        [Range(0f, 1f)] public float windVolume = 0.35f;
        [Header("Rendu réaliste")]
        public bool neighbourTowers = true;
        public bool mistAndSunShafts = true;
        public int streetTrees = 3000;
        [Tooltip("Couronne de tours lointaines qui cache l'horizon.")]
        public bool skylineRing = true;
        public float skylineInner = 1500f, skylineOuter = 2100f;
        [Tooltip("Panaches de vapeur sur les toits.")]
        public bool rooftopSteam = true;

        // Sorties utilisées par le reste du protocole
        public Transform PlatformRig { get; private set; }   // ce que les stimuli font bouger
        public Transform ScreenAnchor { get; private set; }  // centre de l'écran, regarde vers le participant
        public Transform WorldRoot { get; private set; }

        System.Random rng;
        float Side => platformLength;

        [Header("Salle neutre prÃ©calculÃ©e")]
        [Tooltip("Salle blanche construite et Ã©clairÃ©e dans l'Ã©diteur (lightmaps, ombres douces, occlusion ambiante, sonde de reflets). CrÃ©Ã©e par QuestSetup ; si vide, la salle est gÃ©nÃ©rÃ©e Ã  l'exÃ©cution sans prÃ©calcul.")]
        public GameObject bakedNeutralRoom;
        /// <summary>Vrai pendant la construction de la salle Ã  prÃ©calculer (Ã©diteur).</summary>
        [System.NonSerialized] public bool bakeBuild;

        public void Build()
        {
            if (WorldRoot != null)
            {
                if (bakedNeutralRoom != null && WorldRoot.gameObject == bakedNeutralRoom) bakedNeutralRoom.SetActive(false);
                else DestroyImmediate(WorldRoot.gameObject);
                WorldRoot = null;
            }
            MaterialFactory.Template = templateMaterial;
            rng = new System.Random(seed);

            if (mode == EnvironmentMode.NeutralRoom && bakedNeutralRoom != null && !bakeBuild)
            {
                UseBakedRoom();
                return;
            }
            if (bakedNeutralRoom != null) bakedNeutralRoom.SetActive(false);
            // les sondes de lumiÃ¨re prÃ©calculÃ©es de la salle blanche ne doivent pas Ã©clairer la ville
            if (LightmapSettings.lightProbes != null && !bakeBuild) { savedProbes = LightmapSettings.lightProbes; LightmapSettings.lightProbes = null; }
            WorldRoot = new GameObject("Environment_" + mode).transform;
            WorldRoot.SetParent(transform, false);

            RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Skybox;   // la ville remet son propre reflet
            if (mode.IsHeight()) BuildHeight();
            else BuildNeutralRoom();

            var cam = Camera.main;
            if (cam != null)
            {
                cam.farClipPlane = mode.IsHeight() ? cityRadius * 2.2f : 50f;
                cam.nearClipPlane = 0.03f;
            }
        }

        // ------------------------------------------------------------------ HAUTEUR
        void BuildHeight()
        {
            SetupSkyAndLight(height: true);
            GroundShadows.Boxes.Clear();

            // --- plateforme + bureau (groupe mobile pour les stimuli)
            PlatformRig = new GameObject("PlatformRig").transform;
            PlatformRig.SetParent(WorldRoot, false);
            float sw = platformWidth, sl = platformLength;   // largeur (x) et longueur (z)
            // matières usées : acier rouillé, béton taché, bois grisé
            var rust = MaterialFactory.Textured(FacadeKit.Weathered(128, new Color(0.22f, 0.12f, 0.07f), new Color(0.52f, 0.30f, 0.16f), seed + 1, 5f, 0.18f), Color.white, 0.25f);
            var steel = MaterialFactory.Textured(FacadeKit.Weathered(128, new Color(0.20f, 0.17f, 0.15f), new Color(0.42f, 0.36f, 0.31f), seed + 2, 3f, 0.10f), Color.white, 0.35f);
            var deck = MaterialFactory.Textured(FacadeKit.Weathered(128, new Color(0.24f, 0.22f, 0.20f), new Color(0.46f, 0.42f, 0.38f), seed + 3, 6f, 0.25f), Color.white, 0.2f);
            var worn = MaterialFactory.Textured(FacadeKit.Weathered(64, new Color(0.45f, 0.36f, 0.10f), new Color(0.80f, 0.64f, 0.16f), seed + 4, 4f, 0.2f), Color.white, 0.2f);

            // variante en verre : même plateforme, plancher et/ou planche en verre feuilleté transparent
            bool glassFloor = mode == EnvironmentMode.HeightGlass && glassPlatform;
            bool glassBoard = mode == EnvironmentMode.HeightGlass && glassPlank;
            Material glass = (glassFloor || glassBoard) ? GlassMaterial() : null;
            if (glassFloor)
                Cube("PlatformSlab", PlatformRig, new Vector3(0, -glassThickness / 2f, 0), new Vector3(sw, glassThickness, sl), glass);
            else
                Cube("PlatformSlab", PlatformRig, new Vector3(0, -platformThickness / 2f, 0),
                     new Vector3(sw, platformThickness, sl), deck);
            // cadre en cornières rouillées autour de la dalle
            float fr = 0.06f;
            Cube("Frame_F", PlatformRig, new Vector3(0, -platformThickness / 2f, sl / 2 + fr / 2), new Vector3(sw + 2 * fr, platformThickness + 0.02f, fr), rust);
            Cube("Frame_B", PlatformRig, new Vector3(0, -platformThickness / 2f, -sl / 2 - fr / 2), new Vector3(sw + 2 * fr, platformThickness + 0.02f, fr), rust);
            Cube("Frame_L", PlatformRig, new Vector3(-sw / 2 - fr / 2, -platformThickness / 2f, 0), new Vector3(fr, platformThickness + 0.02f, sl), rust);
            Cube("Frame_R", PlatformRig, new Vector3(sw / 2 + fr / 2, -platformThickness / 2f, 0), new Vector3(fr, platformThickness + 0.02f, sl), rust);
            // bordure peinte, usée, au ras du sol (repère visuel du bord)
            float e = 0.04f;
            Cube("Edge_F", PlatformRig, new Vector3(0, 0.005f, sl / 2 - e / 2), new Vector3(sw, 0.01f, e), worn);
            Cube("Edge_L", PlatformRig, new Vector3(-sw / 2 + e / 2, 0.005f, 0), new Vector3(e, 0.01f, sl), worn);
            Cube("Edge_R", PlatformRig, new Vector3(sw / 2 - e / 2, 0.005f, 0), new Vector3(e, 0.01f, sl), worn);
            // la plateforme est décollée de la tour : deux poutres en console + deux bracons rouillés
            // la tiennent, seule une planche de bois la relie au toit
            float gapLen = platformGap;
            float wallZ = -sl / 2f - gapLen;
            for (int i = -1; i <= 1; i += 2)
            {
                // sous un plancher en verre, les poutres passent le long des bords pour dégager la vue vers le bas
                float x = glassFloor ? i * (sw / 2f + fr + 0.07f) : i * sw * 0.32f;
                Beam("Girder", PlatformRig, new Vector3(x, -platformThickness - 0.12f, sl / 2), new Vector3(x, -platformThickness - 0.12f, wallZ - 0.3f), new Vector2(0.12f, 0.22f), rust);
                Beam("Strut", PlatformRig, new Vector3(x, -platformThickness - 0.2f, sl * 0.3f), new Vector3(x * 2f, -platformThickness - 4.5f, wallZ - 0.2f), new Vector2(0.11f, 0.11f), rust);
                // platine boulonnée sur la façade
                Cube("Plate", PlatformRig, new Vector3(x * 2f, -platformThickness - 4.5f, wallZ - 0.05f), new Vector3(0.5f, 0.5f, 0.06f), steel);
            }
            float braceW = glassFloor ? sw + 2 * fr + 0.26f : sw * 0.75f;
            Cube("CrossBrace", PlatformRig, new Vector3(0, -platformThickness - 0.12f, -sl / 2 - 0.05f), new Vector3(braceW, 0.12f, 0.12f), rust);
            Cube("CrossBrace", PlatformRig, new Vector3(0, -platformThickness - 0.12f, sl / 2 - 0.05f), new Vector3(braceW, 0.12f, 0.12f), rust);
            // câbles et tuyau le long de la console (détail du style de la référence)
            Beam("Cable", PlatformRig, new Vector3(sw * 0.12f, -platformThickness - 0.02f, -sl / 2), new Vector3(sw * 0.3f, -0.9f, wallZ), new Vector2(0.035f, 0.035f), MaterialFactory.Lit(new Color(0.05f, 0.05f, 0.05f), 0.4f));
            Beam("Pipe", PlatformRig, new Vector3(-sw / 2 - 0.12f, -0.15f, sl * 0.2f), new Vector3(-sw / 2 - 0.12f, -0.6f, wallZ), new Vector2(0.09f, 0.09f), rust);

            // planche de bois, seul accès depuis le toit
            var plankWood = MaterialFactory.Textured(FacadeKit.Weathered(128, new Color(0.30f, 0.24f, 0.18f), new Color(0.56f, 0.47f, 0.37f), seed + 5, 3f, 0.08f, woodGrain: true), Color.white, 0.15f);
            // elle repose sur le cadre arrière de la plateforme et sur le toit, un peu de travers
            float plankLen = gapLen + 0.6f;
            float plankZ = -sl / 2f - fr - plankLen / 2f + 0.1f;
            // (grand axe en x puis tourné de 90° : les fibres du bois suivent la longueur de la planche)
            var plank = Cube("Plank", PlatformRig, new Vector3(0.05f, 0.02f, plankZ), new Vector3(plankLen, 0.04f, plankWidth), glassBoard ? glass : plankWood);
            plank.transform.localRotation = Quaternion.Euler(0, 92f, 0.4f);
            if (platformRailing)
            {
                foreach (var (p, sz) in new[] {
                    (new Vector3(0, 1.05f, sl / 2), new Vector3(sw, 0.05f, 0.05f)),
                    (new Vector3(-sw / 2, 1.05f, 0), new Vector3(0.05f, 0.05f, sl)),
                    (new Vector3(sw / 2, 1.05f, 0), new Vector3(0.05f, 0.05f, sl)) })
                    Cube("Rail", PlatformRig, p, sz, steel);
            }
            BuildDeskAndScreen(PlatformRig, sl);
            if (seated) BuildChair(PlatformRig);
            // ombres nettes du soleil sur le plancher et le bureau (chaise, bureau, écran, manettes)
            ContactShadows.Sun = sunLight;
            PlatformRig.gameObject.AddComponent<ContactShadows>().Init(
                glassFloor ? null : PlatformRig.Find("PlatformSlab")?.GetComponent<Renderer>(), PlatformRig.Find("Desk/Top")?.GetComponent<Renderer>(),
                new Color(0.52f, 0.54f, 0.62f));

            // --- tour : la plateforme est suspendue à platformGap m devant le bord du toit
            float roofEdgeZ = wallZ;
            float tf = towerFootprint;
            Vector3 towerBase = new Vector3(0, -towerHeight, roofEdgeZ - tf / 2f);
            // notre tour : mur-rideau en verre miroir (reflète la ville via la sonde), ailettes verticales en
            // aluminium et nez de dalle à chaque étage, en relief : la profondeur se lit en regardant en bas
            var towerMat = FacadeKit.Facade(0 + FacadeKit.Photos6, seed + 7, out float tFloor, out float tBay);
            var tb = new BoxMeshBuilder();
            tb.AddBox(towerBase, new Vector3(tf, towerHeight - 0.02f, tf), 0, tBay * FacadeKit.Tiles, tFloor * FacadeKit.Tiles);
            tb.BuildObject("Tower", WorldRoot, towerMat);
            GroundShadows.Add(towerBase, new Vector3(tf, towerHeight, tf));
            BuildTowerSkin(towerBase, tf, towerHeight);
            PlazaBuilder.Build(WorldRoot, towerBase.y, roofEdgeZ, tf, 37f, seed + 21, out Rect strollArea);
            // toit + acrotère (le dos du participant est "en sécurité")
            var roofMat = MaterialFactory.Textured(FacadeKit.Weathered(256, new Color(0.30f, 0.29f, 0.27f), new Color(0.55f, 0.53f, 0.50f), seed + 6, 3f, 0.2f), Color.white, 0.1f);
            roofMat.mainTextureScale = new Vector2(tf / 8f, tf / 8f);
            Cube("Roof", WorldRoot, new Vector3(0, -0.11f, roofEdgeZ - tf / 2f), new Vector3(tf, 0.2f, tf), roofMat);
            float para = 1.1f, pt = 0.3f;
            Cube("Parapet_B", WorldRoot, new Vector3(0, -0.2f + para / 2, roofEdgeZ - tf + pt / 2), new Vector3(tf, para, pt), roofMat);
            Cube("Parapet_L", WorldRoot, new Vector3(-tf / 2 + pt / 2, -0.2f + para / 2, roofEdgeZ - tf / 2), new Vector3(pt, para, tf), roofMat);
            Cube("Parapet_R", WorldRoot, new Vector3(tf / 2 - pt / 2, -0.2f + para / 2, roofEdgeZ - tf / 2), new Vector3(pt, para, tf), roofMat);
            float gap = plankWidth + 0.7f; // ouverture dans l'acrotère avant, au droit de la planche
            float segW = (tf - gap) / 2f;
            Cube("Parapet_F1", WorldRoot, new Vector3(-gap / 2 - segW / 2, -0.2f + para / 2, roofEdgeZ - pt / 2), new Vector3(segW, para, pt), roofMat);
            Cube("Parapet_F2", WorldRoot, new Vector3(gap / 2 + segW / 2, -0.2f + para / 2, roofEdgeZ - pt / 2), new Vector3(segW, para, pt), roofMat);
            // équipements techniques sur le toit
            Cube("HVAC_1", WorldRoot, new Vector3(-9, 0.8f, roofEdgeZ - 22), new Vector3(5, 2.2f, 4), steel);
            Cube("HVAC_2", WorldRoot, new Vector3(8, 1.2f, roofEdgeZ - 26), new Vector3(4, 3f, 6), steel);
            Cube("Antenna", WorldRoot, new Vector3(10, 12f, roofEdgeZ - 12), new Vector3(0.4f, 24f, 0.4f), steel);

            // --- tours voisines toutes proches, sol, ville, arbres, brume
            if (neighbourTowers)
                CityDressing.BuildNeighbourTowers(WorldRoot, towerBase.y, new Vector2(0, towerBase.z), tf, blockPitch, roadWidth, seed + 300);
            else CityDressing.Reserved.Clear();
            BuildGround(towerBase.y);
            BuildCity(towerBase.y, new Vector2(0, towerBase.z), tf);
            if (skylineRing) CityDressing.BuildSkylineRing(WorldRoot, towerBase.y, skylineInner, skylineOuter, seed + 400);
            if (rooftopSteam) CityDressing.BuildSteam(WorldRoot, seed + 13);
            if (streetTrees > 0) CityDressing.BuildTrees(WorldRoot, towerBase.y, blockPitch, roadWidth, 850f, streetTrees, seed + 5);
            if (mistAndSunShafts && sunLight != null)
                CityDressing.BuildAtmosphere(WorldRoot, towerBase.y, WorldRoot.InverseTransformDirection(-sunLight.transform.forward), seed + 11);
            if (carCount > 0)
            {
                var traffic = WorldRoot.gameObject.AddComponent<CarTraffic>();
                if (sunLight != null) CarTraffic.SunDir = WorldRoot.InverseTransformDirection(sunLight.transform.forward);
                traffic.Init(carCount, towerBase.y, blockPitch, roadWidth, 900f, seed + 99, WorldRoot);
                // promeneurs du parvis, qui contournent le bassin, les jardinières et le kiosque
                float fz = roofEdgeZ;
                traffic.AddStrollers(strollArea, new[]
                {
                    new Rect(-11.5f, fz + 13.5f, 23f, 9f),
                    new Rect(-19.5f, fz + 6.5f, 7.5f, 28.5f), new Rect(12f, fz + 6.5f, 7.5f, 28.5f),
                    new Rect(-30f, fz + 6f, 6f, 4f),
                }, 180, seed + 98);
            }
            // goélands qui tournent dans le canyon, sous la plateforme (parallaxe de profondeur)
            WorldRoot.gameObject.AddComponent<Birds>().Init(new Rect(-28f, 18f, 56f, 40f), 14, -280f, -25f, seed + 77, WorldRoot);
            // ambiance : clip précalculé (rumeur, vent, klaxons lointains), joué comme le bruit du stimulus
            if (cityAmbience && softAmbience) WorldRoot.gameObject.AddComponent<CityAmbienceSoft>().levelDbfs = softAmbienceDbfs;
            else if (cityAmbience) WorldRoot.gameObject.AddComponent<CityAmbience>();
            else if (windSound)
            {
                var w = WorldRoot.gameObject.AddComponent<ProceduralWind>();
                w.volume = windVolume;
            }
            // vie verticale : grue jaune sur un toit plus bas, nacelles de laveurs de vitres sur deux tours voisines
            AddSceneLife();
            // ombres portées des tours au sol (soleil rasant), puis ombres temps réel limitées à la plateforme
            GroundShadows.Build(WorldRoot, towerBase.y, WorldRoot.InverseTransformDirection(sunLight.transform.forward), new Color(0.56f, 0.60f, 0.72f), 1500f);
            GroundShadows.BuildFacades(WorldRoot, WorldRoot.InverseTransformDirection(sunLight.transform.forward), new Color(0.58f, 0.61f, 0.72f), 650f, 40f);
            foreach (var r in WorldRoot.GetComponentsInChildren<Renderer>(true))
                if (!r.transform.IsChildOf(PlatformRig)) r.shadowCastingMode = ShadowCastingMode.Off;
            BuildReflections();
        }

        /// <summary>
        /// Grue et laveurs de vitres, placés d'après les pavés des tours (GroundShadows.Boxes, repère de WorldRoot,
        /// plateforme en 0) : la grue sur le toit d'un immeuble 80 à 260 m plus bas, devant, bien visible en
        /// plongée ; les nacelles en haut des façades des deux tours hautes les plus proches, côté plateforme,
        /// pour qu'elles descendent en croisant le niveau des yeux.
        /// </summary>
        /// <summary>Vrai si un autre pavé (retrait, édicule) est posé sur le toit de celui-ci.</summary>
        static bool Covered(int i)
        {
            var b = GroundShadows.Boxes[i];
            for (int j = 0; j < GroundShadows.Boxes.Count; j++)
            {
                var o = GroundShadows.Boxes[j];
                if (j != i && Mathf.Abs(o.b - b.h) < 1f && Mathf.Abs(o.c.x - b.c.x) < b.size.x / 2f && Mathf.Abs(o.c.y - b.c.y) < b.size.y / 2f) return true;
            }
            return false;
        }

        void AddSceneLife()
        {
            var boxes = GroundShadows.Boxes;
            // grue : toit plus bas, devant (z > 30), à 60-220 m, assez grand
            int crane = -1; float bestC = float.MaxValue;
            for (int i = 0; i < boxes.Count; i++)
            {
                var b = boxes[i];
                float dist = b.c.magnitude;
                if (b.c.y < 30f || dist < 60f || dist > 220f || b.h > -80f || b.h < -260f || Mathf.Min(b.size.x, b.size.y) < 24f || Covered(i)) continue;
                float score = Mathf.Abs(dist - 120f) + Mathf.Abs(b.c.x) * 0.5f;
                if (score < bestC) { bestC = score; crane = i; }
            }
            if (crane >= 0)
            {
                var b = boxes[crane];
                // mât près du bord côté plateforme ; la flèche passe au-dessus du vide de la rue
                Vector3 roof = new Vector3(b.c.x, b.h, b.c.y - b.size.y * 0.3f);
                var c = RooftopCrane.Create(WorldRoot, WorldRoot.TransformPoint(roof), WorldRoot.eulerAngles.y + 200f, seed + 61);
                c.hoistRange = 90f;
                Debug.Log($"[VRStudy] Grue sur le toit ({b.c.x:0}, {b.h:0}, {b.c.y:0})");
            }
            // laveurs : sur la tour en diagonale avant droite, à mi-hauteur (zone de travail de 40 à 60 % sous le toit)
            int best = -1; float bd = float.MaxValue;
            for (int i = 0; i < boxes.Count; i++)
            {
                var b = boxes[i];
                if (b.h < 25f || b.b > -400f || b.c.x < 20f || b.c.y < 20f) continue;   // tours entières, devant à droite
                float ang = Vector2.Angle(new Vector2(1f, 1f), b.c);
                float dist = b.c.magnitude;
                if (dist > 250f || ang > 35f) continue;
                if (dist + ang < bd) { bd = dist + ang; best = i; }
            }
            if (best >= 0)
            {
                var t = boxes[best];
                // face tournée vers la plateforme : axe dominant de la direction tour -> plateforme
                Vector2 to = -t.c;
                Vector3 n = Mathf.Abs(to.x) / t.size.x > Mathf.Abs(to.y) / t.size.y
                    ? new Vector3(Mathf.Sign(to.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(to.y));
                float half = n.x != 0 ? t.size.x / 2f : t.size.y / 2f;
                float halfU = n.x != 0 ? t.size.y / 2f : t.size.x / 2f;
                Vector3 tan = new Vector3(-n.z, 0, n.x);
                // décalée vers la plateforme le long de la façade, pour rester dans le champ de vision
                float along = Mathf.Clamp(Vector3.Dot(tan, new Vector3(-t.c.x, 0, -t.c.y)), -halfU * 0.6f, halfU * 0.6f);
                Vector3 top = new Vector3(t.c.x, t.h, t.c.y) + n * (half + 0.6f) + tan * along;
                float H = t.h - t.b;
                WindowCleaners.Create(WorldRoot, WorldRoot.TransformPoint(top), WorldRoot.TransformDirection(n), H * 0.6f, seed + 71, H * 0.4f);
                Debug.Log($"[VRStudy] Laveurs de vitres sur la tour ({t.c.x:0}, {t.c.y:0}), sommet {t.h:0} m, travail de {t.h - H * 0.4f:0} à {t.h - H * 0.6f:0} m");
            }
        }

        /// <summary>Ailettes verticales, nez de dalle, socle et couronne de notre tour (un seul mesh, alu brossé).</summary>
        void BuildTowerSkin(Vector3 b, float tf, float H)
        {
            var alu = MaterialFactory.Lit(new Color(0.62f, 0.63f, 0.64f), 0.62f, 0.85f);
            var fins = new BoxMeshBuilder();
            var slabs = new BoxMeshBuilder();
            float half = tf / 2f, finDepth = 0.42f, finW = 0.11f, spacing = 3f;
            int n = Mathf.RoundToInt(tf / spacing);
            float top = H - 2.6f;   // la couronne commence sous l'acrotère
            for (int side = 0; side < 4; side++)
            {
                float yaw = side * 90f;
                Quaternion r = Quaternion.Euler(0, yaw, 0);
                for (int i = 0; i <= n; i++)
                {
                    float x = -half + i * tf / n;
                    Vector3 p = b + r * new Vector3(x, 0, half + finDepth / 2f);
                    fins.AddBox(p, new Vector3(finW, top, finDepth), yaw, 4, 4);
                }
                // nez de dalle filant à chaque étage (3,9 m), bord supérieur un peu plus clair grâce au relief
                for (float y = 7.8f; y < top - 2f; y += 3.9f)
                    slabs.AddBox(b + Vector3.up * y + r * new Vector3(0, 0, half + 0.12f), new Vector3(tf + 0.24f, 0.32f, 0.24f), yaw, 4, 4, top: true, bottom: true);

            }
            fins.BuildObject("TowerFins", WorldRoot, alu);
            slabs.BuildObject("TowerSlabs", WorldRoot, alu);
            var crown = new BoxMeshBuilder();
            crown.AddBox(b + Vector3.up * top, new Vector3(tf + 0.9f, 2.4f, tf + 0.9f), 0, 4, 4, top: false, bottom: true);
            crown.BuildObject("TowerCrown", WorldRoot, alu);
        }

        /// <summary>
        /// Reflets « miroir » : une fois la ville construite, on photographie l'environnement depuis la plateforme
        /// dans un cubemap (6 faces, une seule fois) que toutes les surfaces brillantes reflètent ensuite.
        /// </summary>
        void BuildReflections()
        {
            var go = new GameObject("CityReflections");
            go.transform.SetParent(WorldRoot, false);
            go.transform.localPosition = new Vector3(0, -40f, 8f);
            var camGo = new GameObject("ReflectionCapture");
            camGo.transform.position = go.transform.position;
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.nearClipPlane = 0.5f; cam.farClipPlane = 6000f;
            cam.clearFlags = CameraClearFlags.Skybox;
            var rt = new RenderTexture(512, 512, 16, RenderTextureFormat.ARGB32)
            { dimension = UnityEngine.Rendering.TextureDimension.Cube, useMipMap = true, autoGenerateMips = true, name = "CityReflections" };
            rt.Create();
            bool ok = cam.RenderToCubemap(rt);
            if (Application.isPlaying) Destroy(camGo); else DestroyImmediate(camGo);
            // copie GPU dans un vrai Cubemap (accepté partout comme reflet par défaut)
            Texture refl = rt;
            if (SystemInfo.copyTextureSupport != UnityEngine.Rendering.CopyTextureSupport.None)
            {
                var cube = new Cubemap(512, TextureFormat.RGBA32, true) { name = "CityReflections" };
                for (int face = 0; face < 6; face++) Graphics.CopyTexture(rt, face, cube, face);   // toutes les mips
                refl = cube;
            }
            RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = refl;
            RenderSettings.reflectionIntensity = 1f;
            var probe = go.AddComponent<ReflectionProbe>();
            probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Custom;
            probe.customBakedTexture = refl;
            probe.size = new Vector3(9000f, 3000f, 9000f);
            probe.boxProjection = false;
            probe.importance = 1;
            Debug.Log("[VRStudy] Reflets de la ville : " + (ok ? "cubemap rendu" : "ÉCHEC du rendu"));
        }

        void BuildGround(float groundY)
        {
            float size = cityRadius * 2.6f;
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "Ground";
            Kill(go.GetComponent<Collider>());
            go.transform.SetParent(WorldRoot, false);
            go.transform.localPosition = new Vector3(0, groundY, 0);
            go.transform.localRotation = Quaternion.Euler(90, 0, 0);
            go.transform.localScale = new Vector3(size, size, 1);
            var mat = MaterialFactory.Textured(MaterialFactory.GroundTexture(seed), Color.white, 0.1f);
            float tiles = size / blockPitch;
            mat.mainTextureScale = new Vector2(tiles, tiles);
            if (mat.HasProperty("_BaseMap")) mat.SetTextureScale("_BaseMap", new Vector2(tiles, tiles));
            // décale pour que les routes tombent sur la grille des îlots (centres des îlots à k*pitch)
            float fr = 0.5f - Mathf.Repeat(size / (2f * blockPitch), 1f);
            Vector2 off = new Vector2(fr, fr);
            mat.mainTextureOffset = off;
            if (mat.HasProperty("_BaseMap")) mat.SetTextureOffset("_BaseMap", off);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        void BuildCity(float groundY, Vector2 towerXZ, float towerFoot)
        {
            const int variants = FacadeKit.Styles;
            var builders = new BoxMeshBuilder[variants];
            var mats = new Material[variants];
            var floors = new float[variants];
            var bays = new float[variants];
            for (int i = 0; i < variants; i++)
            {
                builders[i] = new BoxMeshBuilder();
                mats[i] = FacadeKit.Facade(i, seed + 50 + i, out floors[i], out bays[i]);
            }
            var roofBits = new BoxMeshBuilder();
            var roofTops = new BoxMeshBuilder { planarTopMeters = 16f };
            var roofUnits = new BoxMeshBuilder();
            var waterTanks = new MeshCombiner();

            float pitch = blockPitch, lot = blockPitch - roadWidth;
            int nb = Mathf.CeilToInt(cityRadius / pitch);
            for (int bx = -nb; bx <= nb; bx++)
            for (int bz = -nb; bz <= nb; bz++)
            {
                Vector2 c = new Vector2(bx * pitch, bz * pitch);
                float dist = c.magnitude;
                if (dist > cityRadius) continue;
                if (skylineRing && dist > skylineInner - 60f) continue;   // remplacé par la couronne
                // les îlots autour de notre tour sont occupés par les tours voisines
                if (neighbourTowers && Mathf.Abs(bx) <= 2 && Mathf.Abs(bz) <= 2) continue;
                // parc de temps en temps (respiration visuelle + repère au sol)
                if (R() < (dist < 800f ? 0.02f : 0.06f)) continue;

                // 1, 2 ou 4 bâtiments par îlot
                int split = dist < 800f ? (R() < 0.3f ? 2 : 4) : (R() < 0.35f ? 1 : (R() < 0.6f ? 2 : 4));
                for (int k = 0; k < split; k++)
                {
                    Vector2 cell; Vector2 cellSize;
                    if (split == 1) { cell = c; cellSize = new Vector2(lot, lot); }
                    else if (split == 2) { cell = c + new Vector2(k == 0 ? -lot / 4 : lot / 4, 0); cellSize = new Vector2(lot / 2, lot); }
                    else { cell = c + new Vector2((k % 2 == 0 ? -1 : 1) * lot / 4, (k < 2 ? -1 : 1) * lot / 4); cellSize = new Vector2(lot / 2, lot / 2); }

                    // ne pas construire dans l'îlot de notre tour
                    if (Mathf.Abs(cell.x - towerXZ.x) < towerFoot / 2 + cellSize.x / 2 + 6f &&
                        Mathf.Abs(cell.y - towerXZ.y) < towerFoot / 2 + cellSize.y / 2 + 6f) continue;

                    float margin = 4f;
                    float w = Mathf.Max(10f, cellSize.x - margin * 2 - R() * cellSize.x * 0.3f);
                    float d = Mathf.Max(10f, cellSize.y - margin * 2 - R() * cellSize.y * 0.3f);
                    float h = HeightFor(dist);
                    // près du centre : surtout des immeubles anciens en maçonnerie, quelques tours de verre
                    int v = ((h < 130f && R() < 0.65f) ? 4 + rng.Next(2) : rng.Next(FacadeKit.Photos6)) + FacadeKit.Photos6 * rng.Next(3);
                    Vector3 basePos = new Vector3(cell.x, groundY, cell.y);
                    float floorH = floors[v], bay = bays[v];
                    builders[v].AddBox(basePos, new Vector3(w, h, d), 0, bay * FacadeKit.Tiles, floorH * FacadeKit.Tiles);
                    GroundShadows.Add(basePos, new Vector3(w, h, d));
                    roofTops.AddBox(basePos + Vector3.up * h, new Vector3(w - 0.3f, 0.2f, d - 0.3f), 0, 4, 4);

                    // gradins pour les tours hautes (silhouette moins "cubique")
                    if (h > 120f && R() < 0.6f)
                    {
                        float h2 = h * (0.15f + R() * 0.2f);
                        builders[v].AddBox(basePos + Vector3.up * h, new Vector3(w * 0.65f, h2, d * 0.65f), 0, bay * FacadeKit.Tiles, floorH * FacadeKit.Tiles);
                        GroundShadows.Add(basePos + Vector3.up * h, new Vector3(w * 0.65f, h2, d * 0.65f));
                        roofTops.AddBox(basePos + Vector3.up * (h + h2), new Vector3(w * 0.65f - 0.3f, 0.2f, d * 0.65f - 0.3f), 0, 4, 4);
                        h += h2;
                    }
                    if (dist < 650f && R() < 0.10f)
                        CityDressing.SteamSpots.Add(basePos + Vector3.up * (h + 2f) + new Vector3((R() - 0.5f) * w * 0.3f, 0, (R() - 0.5f) * d * 0.3f));
                    // édicules en toiture
                    if (R() < 0.7f)
                        roofBits.AddBox(basePos + Vector3.up * h + new Vector3((R() - 0.5f) * w * 0.4f, 0, (R() - 0.5f) * d * 0.4f),
                                        new Vector3(3 + R() * 5, 2 + R() * 3, 3 + R() * 5), 0, 4, 4);
                    // toits encombrés vus d'en haut : climatiseurs, gaines, petits locaux, réservoirs d'eau
                    if (dist < 900f)
                    {
                        Vector3 top = basePos + Vector3.up * h;
                        int units = 4 + rng.Next(dist < 500f ? 9 : 5);
                        for (int u = 0; u < units; u++)
                        {
                            Vector3 p = top + new Vector3((R() - 0.5f) * (w - 4f), 0, (R() - 0.5f) * (d - 4f));
                            float r = R();
                            if (r < 0.55f) roofUnits.AddBox(p, new Vector3(1.2f + R() * 2f, 0.8f + R() * 1.2f, 1.2f + R() * 2.5f), 0, 4, 4);   // climatiseur
                            else if (r < 0.75f) roofUnits.AddBox(p, R() < 0.5f ? new Vector3(0.7f, 0.7f, 4f + R() * 8f) : new Vector3(4f + R() * 8f, 0.7f, 0.7f), 0, 4, 4); // gaine
                            else roofBits.AddBox(p, new Vector3(2.5f + R() * 3f, 2.4f + R() * 1.2f, 2.5f + R() * 3f), 0, 4, 4);     // local technique
                        }
                        // réservoir d'eau en bois sur pilotis sur les immeubles anciens
                        if (v >= 4 && R() < 0.45f)
                        {
                            Vector3 p = top + new Vector3((R() - 0.5f) * w * 0.4f, 0, (R() - 0.5f) * d * 0.4f);
                            roofUnits.AddBox(p, new Vector3(3.2f, 2.6f, 3.2f), 0, 4, 4);   // pilotis + plateau
                            waterTanks.Add(LowPoly.Cylinder, p + Vector3.up * 4.6f, Quaternion.identity, new Vector3(3.6f, 2.0f, 3.6f));
                            waterTanks.Add(LowPoly.Cylinder, p + Vector3.up * 6.9f, Quaternion.identity, new Vector3(3.9f, 0.3f, 3.9f));
                        }
                    }
                }
            }
            var cityRoot = new GameObject("City").transform;
            cityRoot.SetParent(WorldRoot, false);
            for (int i = 0; i < variants; i++) builders[i].BuildObject("Buildings_" + i, cityRoot, mats[i]);
            roofBits.BuildObject("RoofBits", cityRoot, MaterialFactory.Lit(new Color(0.4f, 0.4f, 0.4f)));
            roofTops.BuildObject("RoofTops", cityRoot, FacadeKit.Roof());
            roofUnits.BuildObject("RoofUnits", cityRoot, MaterialFactory.Lit(new Color(0.72f, 0.72f, 0.70f), 0.3f, 0.2f));
            waterTanks.Build("WaterTanks", cityRoot, MaterialFactory.Lit(new Color(0.42f, 0.33f, 0.25f), 0.1f));
        }

        float HeightFor(float dist)
        {
            // centre d'affaires dense autour de la tour, puis quartiers bas
            if (dist < 700f)
            {
                float r = R();
                if (r < 0.15f) return 200f + R() * 180f;   // grandes tours, plus basses que la nôtre
                if (r < 0.55f) return 90f + R() * 110f;
                return 35f + R() * 75f;
            }
            if (dist < 1400f) return R() < 0.15f ? 100f + R() * 140f : 25f + R() * 60f;
            return 8f + R() * 25f;
        }

        // salle prÃ©calculÃ©e : on l'active, l'Ã©clairage est dÃ©jÃ  dans les lightmaps (pas de soleil temps rÃ©el)
        static LightProbes savedProbes;

        void UseBakedRoom()
        {
            bakedNeutralRoom.SetActive(true);
            if (savedProbes != null) LightmapSettings.lightProbes = savedProbes;
            WorldRoot = bakedNeutralRoom.transform;
            PlatformRig = WorldRoot.Find("PlatformRig");
            foreach (var t in WorldRoot.GetComponentsInChildren<Transform>(true))
                if (t.name == "ScreenAnchor") { ScreenAnchor = t; break; }
            foreach (var l in FindObjectsOfType<Light>())
                if (l.type == LightType.Directional) l.enabled = false;
            RenderSettings.skybox = null;
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.56f);   // objets non prÃ©calculÃ©s (manettes) : complÃ©tÃ© par les sondes de lumiÃ¨re
            var cam = Camera.main;
            if (cam != null) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.9f, 0.9f, 0.9f); cam.farClipPlane = 50f; cam.nearClipPlane = 0.03f; }
            DynamicGI.UpdateEnvironment();
        }

        // ------------------------------------------------------------------ SALLE NEUTRE
        void BuildNeutralRoom()
        {
            SetupSkyAndLight(height: false);
            PlatformRig = new GameObject("PlatformRig").transform;
            PlatformRig.SetParent(WorldRoot, false);
            // salle blanche neutre, mais construite comme une vraie piÃ¨ce : peinture mate, sol en vinyle clair,
            // plinthes, joint creux au plafond, deux pavÃ©s lumineux (sources des lumiÃ¨res surfaciques prÃ©calculÃ©es),
            // porte. Tout reste blanc / gris clair pour garder une salle sans indices de hauteur.
            var white = MaterialFactory.Lit(new Color(0.90f, 0.90f, 0.89f), 0.08f);
            var floorTex = FacadeKit.Weathered(256, new Color(0.70f, 0.70f, 0.69f), new Color(0.80f, 0.80f, 0.79f), seed + 20, 6f, 0.04f);
            var floor = MaterialFactory.Textured(floorTex, Color.white, 0.35f);
            floor.mainTextureScale = new Vector2(3f, 3f);
            var trim = MaterialFactory.Lit(new Color(0.82f, 0.82f, 0.81f), 0.3f);
            var doorMat = MaterialFactory.Lit(new Color(0.84f, 0.84f, 0.83f), 0.25f);
            var handle = MaterialFactory.Lit(new Color(0.7f, 0.7f, 0.72f), 0.8f, 0.9f);
            var panel = MaterialFactory.Lit(new Color(0.95f, 0.95f, 0.93f), 0.2f);
            MaterialFactory.SetEmission(panel, null, new Color(1.6f, 1.55f, 1.45f));
            float L = 5f, H = 3f;
            Cube("Floor", WorldRoot, new Vector3(0, -0.05f, 0), new Vector3(L, 0.1f, L), floor);
            Cube("Ceiling", WorldRoot, new Vector3(0, H + 0.05f, 0), new Vector3(L, 0.1f, L), white);
            Cube("Wall_F", WorldRoot, new Vector3(0, H / 2, L / 2), new Vector3(L, H, 0.1f), white);
            Cube("Wall_B", WorldRoot, new Vector3(0, H / 2, -L / 2), new Vector3(L, H, 0.1f), white);
            Cube("Wall_L", WorldRoot, new Vector3(-L / 2, H / 2, 0), new Vector3(0.1f, H, L), white);
            Cube("Wall_R", WorldRoot, new Vector3(L / 2, H / 2, 0), new Vector3(0.1f, H, L), white);
            // plinthes (8 cm) et joint creux sous le plafond
            float i = L / 2 - 0.05f;
            foreach (var (p, s) in new[] {
                (new Vector3(0, 0.04f, i - 0.006f), new Vector3(L - 0.1f, 0.08f, 0.012f)), (new Vector3(0, 0.04f, -i + 0.006f), new Vector3(L - 0.1f, 0.08f, 0.012f)),
                (new Vector3(i - 0.006f, 0.04f, 0), new Vector3(0.012f, 0.08f, L - 0.1f)), (new Vector3(-i + 0.006f, 0.04f, 0), new Vector3(0.012f, 0.08f, L - 0.1f)) })
                Cube("Baseboard", WorldRoot, p, s, trim);
            foreach (var (p, s) in new[] {
                (new Vector3(0, H - 0.015f, i - 0.003f), new Vector3(L - 0.1f, 0.03f, 0.006f)), (new Vector3(0, H - 0.015f, -i + 0.003f), new Vector3(L - 0.1f, 0.03f, 0.006f)),
                (new Vector3(i - 0.003f, H - 0.015f, 0), new Vector3(0.006f, 0.03f, L - 0.1f)), (new Vector3(-i + 0.003f, H - 0.015f, 0), new Vector3(0.006f, 0.03f, L - 0.1f)) })
                Cube("ShadowGap", WorldRoot, p, s, MaterialFactory.Lit(new Color(0.55f, 0.55f, 0.55f), 0.1f));
            // pavÃ©s lumineux encastrÃ©s (les lumiÃ¨res surfaciques sont ajoutÃ©es dessus lors du prÃ©calcul)
            foreach (var x in new[] { -0.9f, 0.9f })
            {
                Cube("LightPanelFrame", WorldRoot, new Vector3(x, H - 0.006f, 0.2f), new Vector3(0.64f, 0.012f, 1.24f), trim);
                Cube("LightPanel", WorldRoot, new Vector3(x, H - 0.013f, 0.2f), new Vector3(0.6f, 0.004f, 1.2f), panel);
            }
            // porte dans le mur du fond (derriÃ¨re le participant)
            Cube("Door", WorldRoot, new Vector3(1.3f, 1.02f, -i + 0.02f), new Vector3(0.93f, 2.04f, 0.04f), doorMat);
            Cube("DoorFrame_T", WorldRoot, new Vector3(1.3f, 2.08f, -i + 0.015f), new Vector3(1.05f, 0.07f, 0.05f), trim);
            Cube("DoorFrame_L", WorldRoot, new Vector3(1.3f - 0.495f, 1.04f, -i + 0.015f), new Vector3(0.06f, 2.08f, 0.05f), trim);
            Cube("DoorFrame_R", WorldRoot, new Vector3(1.3f + 0.495f, 1.04f, -i + 0.015f), new Vector3(0.06f, 2.08f, 0.05f), trim);
            Cube("DoorHandle", WorldRoot, new Vector3(1.3f - 0.36f, 1.0f, -i + 0.065f), new Vector3(0.13f, 0.02f, 0.02f), handle);
            BuildDeskAndScreen(PlatformRig, Side);
            if (seated) BuildChair(PlatformRig);
        }

        // ------------------------------------------------------------------ COMMUN
        void BuildDeskAndScreen(Transform parent, float platformSide)
        {
            var wood = MaterialFactory.Textured(FacadeKit.Weathered(128, new Color(0.30f, 0.21f, 0.14f), new Color(0.55f, 0.41f, 0.28f), seed + 8, 2f, 0.06f, woodGrain: true), Color.white, 0.3f);
            var dark = MaterialFactory.Lit(new Color(0.08f, 0.08f, 0.09f), 0.6f);
            var metal = MaterialFactory.Lit(new Color(0.6f, 0.6f, 0.62f), 0.6f, 0.8f);

            float frontZ = platformSide / 2f - 0.03f;        // bord avant du bureau (table reculée au bout de la plateforme)
            float cz = frontZ - deskDepth / 2f;
            var desk = new GameObject("Desk").transform;
            desk.SetParent(parent, false);
            // plateau fin (2 cm) sur pieds fins en acier
            Cube("Top", desk, new Vector3(0, deskHeight - 0.01f, cz), new Vector3(deskWidth, 0.02f, deskDepth), wood);
            float lx = deskWidth / 2 - 0.035f, lz = deskDepth / 2 - 0.035f;
            foreach (var sx in new[] { -1, 1 })
            foreach (var sz in new[] { -1, 1 })
                Cube("Leg", desk, new Vector3(sx * lx, (deskHeight - 0.02f) / 2, cz + sz * lz),
                     new Vector3(0.022f, deskHeight - 0.02f, 0.022f), metal);

            // écran posé sur pied, légèrement incliné vers le participant
            var mon = new GameObject("Monitor").transform;
            mon.SetParent(parent, false);
            float screenZ = cz + deskDepth * 0.15f;
            float screenY = deskHeight + 0.08f + screenSize.y / 2f;
            mon.localPosition = new Vector3(0, screenY, screenZ);
            mon.localRotation = Quaternion.Euler(seated ? -12f : -8f, 0, 0);
            Cube("Stand", parent, new Vector3(0, deskHeight + 0.05f, screenZ + 0.03f), new Vector3(0.05f, 0.10f, 0.05f), metal);
            Cube("Foot", parent, new Vector3(0, deskHeight + 0.005f, screenZ + 0.03f), new Vector3(0.22f, 0.01f, 0.16f), metal);
            Cube("Bezel", mon, new Vector3(0, 0, 0.015f), new Vector3(screenSize.x + 0.03f, screenSize.y + 0.03f, 0.03f), dark);

            var panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
            panel.name = "ScreenPanel";
            Kill(panel.GetComponent<Collider>());
            panel.transform.SetParent(mon, false);
            panel.transform.localPosition = new Vector3(0, 0, -0.0005f);
            panel.transform.localRotation = Quaternion.Euler(0, 180, 0); // face vers -Z (le participant)
            panel.transform.localScale = new Vector3(screenSize.x, screenSize.y, 1);
            var scr = MaterialFactory.Lit(new Color(0.05f, 0.05f, 0.06f), 0.8f);
            MaterialFactory.SetEmission(scr, null, new Color(0.03f, 0.03f, 0.035f));
            panel.GetComponent<MeshRenderer>().sharedMaterial = scr;

            var anchor = new GameObject("ScreenAnchor").transform;
            anchor.SetParent(mon, false);
            anchor.localPosition = new Vector3(0, 0, -0.002f);
            anchor.localRotation = Quaternion.identity;
            ScreenAnchor = anchor;
        }

        // chaise simple : assise, dossier, 4 pieds (le participant est assis sur une vraie chaise de même hauteur)
        void BuildChair(Transform parent)
        {
            // chaise de bistrot : structure en tube d'acier noir, assise et dossier en bois cintré
            var wood = MaterialFactory.Textured(FacadeKit.Weathered(128, new Color(0.26f, 0.17f, 0.11f), new Color(0.48f, 0.33f, 0.21f), seed + 9, 2f, 0.05f, woodGrain: true), Color.white, 0.45f);
            var tube = MaterialFactory.Lit(new Color(0.07f, 0.07f, 0.075f), 0.55f, 0.6f);
            var rubber = MaterialFactory.Lit(new Color(0.03f, 0.03f, 0.03f), 0.1f);
            var chair = new GameObject("Chair").transform;
            chair.SetParent(parent, false);
            chair.localPosition = new Vector3(0, 0, chairZ);
            float w = 0.42f, d = 0.40f, th = 0.025f, r = 0.011f;   // r = rayon des tubes

            // assise : plateau légèrement galbé (bord avant arrondi par un cylindre)
            Cube("Seat", chair, new Vector3(0, seatHeight - th / 2, -0.01f), new Vector3(w, th, d - 0.03f), wood);
            Tube("SeatNose", chair, new Vector3(-w / 2, seatHeight - th / 2, d / 2 - 0.025f), new Vector3(w / 2, seatHeight - th / 2, d / 2 - 0.025f), th / 2f + 0.002f, wood);
            // ceinture sous l'assise
            foreach (var sz in new[] { -1, 1 })
                Tube("Rail", chair, new Vector3(-w / 2 + 0.02f, seatHeight - th - r, sz * (d / 2 - 0.03f)), new Vector3(w / 2 - 0.02f, seatHeight - th - r, sz * (d / 2 - 0.03f)), r, tube);
            foreach (var sx in new[] { -1, 1 })
                Tube("Rail", chair, new Vector3(sx * (w / 2 - 0.02f), seatHeight - th - r, -d / 2 + 0.03f), new Vector3(sx * (w / 2 - 0.02f), seatHeight - th - r, d / 2 - 0.03f), r, tube);

            // pieds légèrement évasés, patins caoutchouc, entretoises
            foreach (var sx in new[] { -1, 1 })
            foreach (var sz in new[] { -1, 1 })
            {
                Vector3 top = new Vector3(sx * (w / 2 - 0.025f), seatHeight - th, sz * (d / 2 - 0.03f));
                Vector3 foot = new Vector3(sx * (w / 2 + 0.005f), 0.012f, sz * (d / 2 + (sz > 0 ? 0.0f : 0.02f)));
                Tube("Leg", chair, foot, top, r * 1.15f, tube);
                Tube("Foot", chair, foot - Vector3.up * 0.012f, foot + Vector3.up * 0.006f, r * 1.4f, rubber);
            }
            foreach (var sx in new[] { -1, 1 })
                Tube("Stretcher", chair, new Vector3(sx * (w / 2 - 0.005f), 0.16f, -d / 2 + 0.0f), new Vector3(sx * (w / 2 - 0.005f), 0.16f, d / 2 - 0.02f), r * 0.8f, tube);
            Tube("Stretcher", chair, new Vector3(-w / 2 + 0.01f, 0.20f, 0.02f), new Vector3(w / 2 - 0.01f, 0.20f, 0.02f), r * 0.8f, tube);

            // dossier : deux montants inclinés vers l'arrière (10°), traverse cintrée en bois
            float tilt = 10f * Mathf.Deg2Rad, backH = 0.42f;
            Vector3 back0 = new Vector3(0, seatHeight - th, -d / 2 + 0.03f);
            Vector3 up = new Vector3(0, Mathf.Cos(tilt), -Mathf.Sin(tilt));
            foreach (var sx in new[] { -1, 1 })
                Tube("BackPost", chair, back0 + new Vector3(sx * (w / 2 - 0.025f), 0, 0), back0 + new Vector3(sx * (w / 2 - 0.035f), 0, 0) + up * backH, r * 1.1f, tube);
            // traverse : trois segments qui épousent une courbe (dos creux)
            float bw = w - 0.03f;
            for (int i = 0; i < 3; i++)
            {
                float a0 = (i / 3f - 0.5f) * bw, a1 = ((i + 1) / 3f - 0.5f) * bw;
                float bulge(float x) => 0.025f * (1f - (2f * x / bw) * (2f * x / bw));
                Vector3 c0 = back0 + up * (backH - 0.08f) + new Vector3(a0, 0, -bulge(a0));
                Vector3 c1 = back0 + up * (backH - 0.08f) + new Vector3(a1, 0, -bulge(a1));
                var slat = Cube("BackRest", chair, (c0 + c1) / 2f, new Vector3(Vector3.Distance(c0, c1) + 0.004f, 0.11f, 0.018f), wood);
                slat.transform.localRotation = Quaternion.LookRotation(Vector3.Cross(c1 - c0, up).normalized, up);
            }
            Cube("BackSlat", chair, back0 + up * 0.17f + new Vector3(0, 0, -0.006f), new Vector3(bw - 0.03f, 0.05f, 0.015f), wood)
                .transform.localRotation = Quaternion.LookRotation(new Vector3(0, Mathf.Sin(tilt), Mathf.Cos(tilt)), up);
        }

        Light sunLight;

        void SetupSkyAndLight(bool height)
        {
            Light sun = null;
            foreach (var l in FindObjectsOfType<Light>())
                if (l.type == LightType.Directional) { sun = l; break; }
            if (sun == null)
            {
                sun = new GameObject("Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.transform.SetParent(WorldRoot, false);
            }
            sun.enabled = true;
            // ombres temps réel seulement à quelques mètres (plateforme, table, chaise, manettes) : peu coûteux ;
            // les ombres des tours sur la ville sont précalculées (GroundShadows)
            sun.shadows = height ? LightShadows.Soft : LightShadows.None;
            sun.shadowStrength = 0.82f;
            sun.shadowBias = 0.02f; sun.shadowNormalBias = 0.25f;
            if (height)
            {
                QualitySettings.shadows = ShadowQuality.All;
                QualitySettings.shadowResolution = ShadowResolution.High;
                QualitySettings.shadowCascades = 1;
                QualitySettings.shadowDistance = 8f;
                QualitySettings.shadowProjection = ShadowProjection.StableFit;
            }
            sunLight = sun;
            if (height)
            {
                sun.transform.rotation = WorldRoot.rotation * Quaternion.Euler(24f, -35f, 0);   // soleil de fin d'après-midi, assez haut pour éclairer les façades
                // le soleil tourne avec la ville quand on recentre : les ombres précalculées restent justes
                sun.transform.SetParent(WorldRoot, true);
                sun.intensity = 1.8f;
                sun.color = new Color(1f, 0.87f, 0.70f);
                var sky = Shader.Find("Skybox/Procedural");
                if (sky != null)
                {
                    var m = new Material(sky);
                    if (m.HasProperty("_AtmosphereThickness")) m.SetFloat("_AtmosphereThickness", 1.6f);
                    if (m.HasProperty("_Exposure")) m.SetFloat("_Exposure", 1.4f);
                    if (m.HasProperty("_SkyTint")) m.SetColor("_SkyTint", new Color(0.62f, 0.55f, 0.46f));
                    if (m.HasProperty("_GroundColor")) m.SetColor("_GroundColor", new Color(0.42f, 0.36f, 0.30f));
                    if (m.HasProperty("_SunSize")) m.SetFloat("_SunSize", 0.045f);
                    RenderSettings.skybox = m;
                }
                var c = Camera.main;
                if (c != null) c.clearFlags = CameraClearFlags.Skybox;
                RenderSettings.ambientMode = AmbientMode.Trilight;
                // ambiance claire : les façades à l'ombre restent lisibles (retour de Julien : « un peu trop sombre »)
                RenderSettings.ambientSkyColor = new Color(0.80f, 0.83f, 0.90f);
                RenderSettings.ambientEquatorColor = new Color(0.80f, 0.71f, 0.60f);
                RenderSettings.ambientGroundColor = new Color(0.40f, 0.36f, 0.31f);
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Linear;
                RenderSettings.fogColor = new Color(0.84f, 0.76f, 0.64f);   // brume dorée claire
                RenderSettings.fogStartDistance = 150f;
                RenderSettings.fogEndDistance = 2900f;
                DynamicGI.UpdateEnvironment();
            }
            else
            {
                sun.transform.rotation = Quaternion.Euler(70f, 0, 0);
                sun.intensity = 0.6f;
                sun.color = Color.white;
                RenderSettings.skybox = null;
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.75f, 0.75f, 0.75f);
                RenderSettings.fog = false;
                var cam = Camera.main;
                if (cam != null) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.white; }
            }
        }

        /// <summary>Verre feuilleté presque transparent (shader VRStudy/Glass) avec une fine poussière.</summary>
        Material GlassMaterial()
        {
            var sh = Resources.Load<Shader>("VRStudy/Shaders/Glass") ?? Shader.Find("VRStudy/Glass");
            if (sh == null)
            {
                Debug.LogError("[VRStudy] Shader VRStudy/Glass introuvable : verre remplacé par un matériau opaque.");
                return MaterialFactory.Lit(new Color(0.55f, 0.75f, 0.72f), 0.95f);
            }
            var m = new Material(sh) { name = "Glass", enableInstancing = true };
            // poussière et traces : bruit doux + quelques rayures fines
            const int n = 256;
            var tex = new Texture2D(n, n, TextureFormat.R8, true) { wrapMode = TextureWrapMode.Repeat, name = "GlassDirt" };
            var r = new System.Random(seed + 41);
            var px = new Color[n * n];
            float ox = (float)r.NextDouble() * 100f, oy = (float)r.NextDouble() * 100f;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = x / (float)n, v = y / (float)n;
                float d = Mathf.PerlinNoise(ox + u * 6f, oy + v * 6f) * 0.6f + Mathf.PerlinNoise(ox + u * 23f, oy + v * 23f) * 0.4f;
                d = Mathf.Clamp01((d - 0.52f) * 2.2f) * 0.45f;
                px[y * n + x] = new Color(d, d, d, 1);
            }
            for (int k = 0; k < 40; k++)
            {
                float x0 = (float)r.NextDouble() * n, y0 = (float)r.NextDouble() * n;
                float ang = (float)r.NextDouble() * Mathf.PI, len = 10f + (float)r.NextDouble() * 60f;
                float b = 0.35f + 0.4f * (float)r.NextDouble();
                for (float t = 0; t < len; t += 0.5f)
                {
                    int xi = ((int)(x0 + Mathf.Cos(ang) * t) % n + n) % n, yi = ((int)(y0 + Mathf.Sin(ang) * t) % n + n) % n;
                    float vv = Mathf.Max(px[yi * n + xi].r, b);
                    px[yi * n + xi] = new Color(vv, vv, vv, 1);
                }
            }
            tex.SetPixels(px);
            tex.Apply(true, true);
            m.SetTexture("_DirtTex", tex);
            m.SetFloat("_DirtStrength", glassDirt);
            return m;
        }

        GameObject Cube(string name, Transform parent, Vector3 center, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = size;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            Kill(go.GetComponent<Collider>());
            return go;
        }

        /// <summary>Tube (cylindre à 8 pans) de rayon r entre deux points.</summary>
        GameObject Tube(string name, Transform parent, Vector3 a, Vector3 b, float r, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = (a + b) / 2f;
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
            go.transform.localScale = new Vector3(2f * r, Vector3.Distance(a, b) / 2f, 2f * r);
            go.AddComponent<MeshFilter>().sharedMesh = LowPoly.Cylinder;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        /// <summary>Poutre de section rectangulaire entre deux points.</summary>
        GameObject Beam(string name, Transform parent, Vector3 a, Vector3 b, Vector2 section, Material mat)
        {
            var go = Cube(name, parent, (a + b) / 2f, new Vector3(section.x, section.y, Vector3.Distance(a, b)), mat);
            go.transform.localRotation = Quaternion.LookRotation(b - a, Vector3.up);
            return go;
        }

        float R() => (float)rng.NextDouble();

        // fonctionne aussi hors lecture (aperçu généré dans l'éditeur)
        static void Kill(Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
    }
}
