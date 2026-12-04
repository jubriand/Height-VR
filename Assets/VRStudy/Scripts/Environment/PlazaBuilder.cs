using UnityEngine;

namespace VRStudy
{
    /// <summary>
    /// Parvis vivant au pied de notre tour (vu en plongée depuis 450 m) : dallage clair à motif, hall vitré éclairé,
    /// auvent d'entrée, bassin miroir, jardinières plantées, terrasse de café aux parasols colorés, kiosque,
    /// bancs et bornes. Les formes sont franches et contrastées pour rester lisibles à cette distance ;
    /// les promeneurs (CarTraffic.AddStrollers) l'animent.
    /// Repère : WorldRoot, notre tour occupe x ∈ ±tf/2, z ∈ [frontZ - tf, frontZ] ; le parvis va de frontZ à plazaEndZ.
    /// </summary>
    public static class PlazaBuilder
    {
        public static void Build(Transform root, float groundY, float frontZ, float tf, float plazaEndZ, int seed,
                                 out Rect strollArea)
        {
            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();
            var parent = new GameObject("Plaza").transform;
            parent.SetParent(root, false);
            float half = 36.5f;                     // îlot de 80 m, trottoirs à partir de 37 m
            float y = groundY;

            // --- dallage : granit clair, grandes dalles de 1,5 m, bandes sombres tous les 9 m
            var paveTex = PavingTexture();
            var pave = MaterialFactory.Textured(paveTex, Color.white, 0.35f);
            float pz0 = frontZ - tf - 2f, pz1 = plazaEndZ;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Quad);
            floor.name = "PlazaPaving";
            Object.DestroyImmediate(floor.GetComponent<Collider>());
            floor.transform.SetParent(parent, false);
            floor.transform.localPosition = new Vector3(0, y + 0.06f, (pz0 + pz1) / 2f);
            floor.transform.localRotation = Quaternion.Euler(90, 0, 0);
            floor.transform.localScale = new Vector3(half * 2f, pz1 - pz0, 1);
            pave.mainTextureScale = new Vector2(half * 2f / 18f, (pz1 - pz0) / 18f);
            floor.GetComponent<MeshRenderer>().sharedMaterial = pave;

            var stone = new BoxMeshBuilder();       // margelles, bancs, jardinières, socles
            var steel = new BoxMeshBuilder();       // auvent, poteaux, bornes, kiosque
            var glassRoof = new BoxMeshBuilder();
            var lobby = new BoxMeshBuilder();
            var water = new BoxMeshBuilder();
            var soil = new BoxMeshBuilder();
            var trunks = new MeshCombiner();
            var leaves = new MeshCombiner();
            var leaves2 = new MeshCombiner();
            var parasolsA = new MeshCombiner();
            var parasolsB = new MeshCombiner();
            var parasolsC = new MeshCombiner();
            var tables = new MeshCombiner();
            var awning = new BoxMeshBuilder();

            // --- hall d'entrée double hauteur éclairé (façade avant et côtés de notre tour)
            lobby.AddBox(new Vector3(0, y, frontZ - tf / 2f), new Vector3(tf + 0.7f, 7.4f, tf + 0.7f), 0, 4, 4, top: false);
            steel.AddBox(new Vector3(0, y + 7.4f, frontZ - tf / 2f), new Vector3(tf + 1.0f, 0.6f, tf + 1.0f), 0, 4, 4, top: true, bottom: true);
            for (int i = 0; i <= 12; i++)   // meneaux du hall
            {
                float x = -tf / 2f + i * tf / 12f;
                steel.AddBox(new Vector3(x, y, frontZ + 0.38f), new Vector3(0.18f, 7.4f, 0.12f), 0, 4, 4);
            }

            // --- auvent d'entrée : verre sur portique d'acier, 18 x 9 m
            float cz = frontZ + 4.5f;
            glassRoof.AddBox(new Vector3(0, y + 5.6f, cz), new Vector3(18f, 0.18f, 9f), 0, 4, 4, top: true, bottom: true);
            steel.AddBox(new Vector3(0, y + 5.45f, cz + 4.4f), new Vector3(18.2f, 0.35f, 0.3f), 0, 4, 4, top: true, bottom: true);
            foreach (float x in new[] { -8.5f, -2.8f, 2.8f, 8.5f })
                steel.AddBox(new Vector3(x, y, cz + 4.2f), new Vector3(0.3f, 5.5f, 0.3f), 0, 4, 4);

            // --- bassin miroir et ses margelles, au centre du parvis
            float poolZ = frontZ + 18f;
            stone.AddBox(new Vector3(0, y, poolZ), new Vector3(22f, 0.55f, 8f), 0, 4, 4);
            water.AddBox(new Vector3(0, y + 0.55f, poolZ), new Vector3(21f, 0.02f, 7f), 0, 4, 4);
            for (int i = 0; i < 5; i++)   // jets d'eau
                stone.AddBox(new Vector3(-8f + i * 4f, y + 0.55f, poolZ), new Vector3(0.6f, 0.15f, 0.6f), 0, 4, 4);

            // --- jardinières plantées (deux allées d'arbres de part et d'autre de l'axe)
            for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = new Vector3(side * (15f + (i % 2) * 1.5f), y, frontZ + 9f + i * 7.5f);
                stone.AddBox(p, new Vector3(4.2f, 0.7f, 4.2f), 0, 4, 4);
                soil.AddBox(p + Vector3.up * 0.7f, new Vector3(3.8f, 0.02f, 3.8f), 0, 4, 4);
                Tree(trunks, R() < 0.5f ? leaves : leaves2, p + Vector3.up * 0.7f, 5.5f + R() * 2f, 5f + R() * 1.5f);
                stone.AddBox(p + new Vector3(side * -3.2f, 0, 0), new Vector3(0.6f, 0.45f, 3.2f), 0, 4, 4);   // banc
            }

            // --- terrasse de café sur le côté droit du parvis : parasols colorés, tables
            var seats = new System.Collections.Generic.List<Vector3>();
            for (int i = 0; i < 4; i++)
            for (int j = 0; j < 4; j++)
            {
                Vector3 p = new Vector3(23f + i * 4f + (R() - 0.5f), y, frontZ + 5f + j * 4.2f + (R() - 0.5f));
                var pc = (i + j) % 3 == 0 ? parasolsA : (i + j) % 3 == 1 ? parasolsB : parasolsC;
                pc.Add(LowPoly.Cylinder, p + Vector3.up * 2.45f, Quaternion.identity, new Vector3(3.0f, 0.06f, 3.0f));
                pc.Add(LowPoly.Cylinder, p + Vector3.up * 2.35f, Quaternion.identity, new Vector3(2.2f, 0.08f, 2.2f));
                tables.Add(LowPoly.Cylinder, p + Vector3.up * 1.2f, Quaternion.identity, new Vector3(0.06f, 1.2f, 0.06f));
                tables.Add(LowPoly.Cylinder, p + Vector3.up * 0.74f, Quaternion.identity, new Vector3(0.8f, 0.02f, 0.8f));
            }
            // kiosque à café et son store
            Vector3 k = new Vector3(-27f, y, frontZ + 8f);
            steel.AddBox(k, new Vector3(5f, 3f, 3.2f), 0, 4, 4);
            awning.AddBox(k + new Vector3(0, 2.6f, 2.2f), new Vector3(5.4f, 0.12f, 1.6f), 0, 4, 4, top: true, bottom: true);
            for (int i = 0; i < 6; i++)   // tables hautes devant le kiosque
                tables.Add(LowPoly.Cylinder, k + new Vector3(-2.5f + i, 0.55f, 4.5f + (i % 2) * 1.3f), Quaternion.identity, new Vector3(0.6f, 0.02f, 0.6f));

            // --- bornes en bord de trottoir et vélos en libre-service
            for (float x = -half + 1f; x <= half - 1f; x += 2.4f)
                if (Mathf.Abs(x) > 4f) steel.AddBox(new Vector3(x, y, plazaEndZ - 0.8f), new Vector3(0.22f, 0.9f, 0.22f), 0, 4, 4);
            for (int i = 0; i < 10; i++)
                awning.AddBox(new Vector3(-30f + i * 0.8f, y + 0.4f, plazaEndZ - 3f), new Vector3(0.12f, 0.9f, 1.7f), 0, 4, 4);

            // --- matières (couleurs franches, lisibles de très haut)
            var stoneMat = MaterialFactory.Lit(new Color(0.80f, 0.77f, 0.71f), 0.3f);
            var steelMat = MaterialFactory.Lit(new Color(0.24f, 0.25f, 0.27f), 0.55f, 0.7f);
            var glassMat = MaterialFactory.Lit(new Color(0.45f, 0.58f, 0.60f), 0.95f, 0.6f);
            var lobbyMat = MaterialFactory.Lit(new Color(0.95f, 0.80f, 0.55f), 0.8f);
            MaterialFactory.SetEmission(lobbyMat, null, new Color(1.0f, 0.78f, 0.48f) * 0.9f);
            var waterMat = MaterialFactory.Lit(new Color(0.05f, 0.12f, 0.16f), 0.97f, 0.2f);
            var soilMat = MaterialFactory.Lit(new Color(0.20f, 0.15f, 0.10f), 0.05f);
            var trunkMat = MaterialFactory.Lit(new Color(0.28f, 0.22f, 0.16f), 0.1f);
            var leafMat = MaterialFactory.Lit(new Color(0.22f, 0.40f, 0.15f), 0.15f);
            var leafMat2 = MaterialFactory.Lit(new Color(0.36f, 0.48f, 0.18f), 0.15f);
            var redMat = MaterialFactory.Lit(new Color(0.75f, 0.12f, 0.10f), 0.3f);
            var creamMat = MaterialFactory.Lit(new Color(0.93f, 0.90f, 0.82f), 0.3f);
            var greenMat = MaterialFactory.Lit(new Color(0.10f, 0.42f, 0.30f), 0.3f);
            var tableMat = MaterialFactory.Lit(new Color(0.15f, 0.15f, 0.16f), 0.5f, 0.5f);
            var awningMat = MaterialFactory.Lit(new Color(0.08f, 0.35f, 0.25f), 0.25f);

            stone.BuildObject("PlazaStone", parent, stoneMat);
            steel.BuildObject("PlazaSteel", parent, steelMat);
            glassRoof.BuildObject("EntranceCanopy", parent, glassMat);
            lobby.BuildObject("Lobby", parent, lobbyMat);
            water.BuildObject("ReflectingPool", parent, waterMat);
            soil.BuildObject("PlanterSoil", parent, soilMat);
            awning.BuildObject("Awnings", parent, awningMat);
            trunks.Build("PlazaTrunks", parent, trunkMat);
            leaves.Build("PlazaLeaves", parent, leafMat);
            leaves2.Build("PlazaLeaves2", parent, leafMat2);
            parasolsA.Build("ParasolsRed", parent, redMat);
            parasolsB.Build("ParasolsCream", parent, creamMat);
            parasolsC.Build("ParasolsGreen", parent, greenMat);
            tables.Build("CafeTables", parent, tableMat);

            strollArea = new Rect(-half + 1f, frontZ + 0.5f, half * 2f - 2f, plazaEndZ - frontZ - 1.5f);
        }

        static void Tree(MeshCombiner trunks, MeshCombiner leaves, Vector3 p, float h, float crown)
        {
            trunks.Add(LowPoly.Cylinder, p + Vector3.up * h * 0.3f, Quaternion.identity, new Vector3(0.35f, h * 0.3f, 0.35f));
            leaves.Add(LowPoly.Sphere, p + Vector3.up * h * 0.72f, Quaternion.identity, new Vector3(crown, crown * 0.8f, crown));
            leaves.Add(LowPoly.Sphere, p + new Vector3(crown * 0.2f, h * 0.9f, -crown * 0.15f), Quaternion.identity, new Vector3(crown * 0.7f, crown * 0.6f, crown * 0.7f));
        }

        /// <summary>Dallage de granit : dalles de 1,5 m (12 par tuile de 18 m), teintes alternées, bandes sombres.</summary>
        static Texture2D PavingTexture()
        {
            const int n = 256;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true);
            var px = new Color[n * n];
            var rng = new System.Random(77);
            float slab = n / 12f;
            var shades = new float[144];
            for (int i = 0; i < shades.Length; i++) shades[i] = 0.92f + (float)rng.NextDouble() * 0.12f;
            for (int yy = 0; yy < n; yy++)
            for (int xx = 0; xx < n; xx++)
            {
                int sx = Mathf.Min(11, (int)(xx / slab)), sy = Mathf.Min(11, (int)(yy / slab));
                float g = 0.74f * shades[sy * 12 + sx];
                g *= 0.95f + 0.08f * Mathf.PerlinNoise(xx * 0.3f, yy * 0.3f);
                bool joint = (xx % slab) < 1f || (yy % slab) < 1f;
                if (joint) g *= 0.72f;
                bool band = sx % 6 == 0 || sy % 6 == 0;          // bande de granit sombre tous les 9 m
                Color c = band ? new Color(g * 0.55f, g * 0.55f, g * 0.57f) : new Color(g, g * 0.97f, g * 0.92f);
                c.a = 1f;
                px[yy * n + xx] = c;
            }
            tex.SetPixels(px);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 8;
            tex.Apply(true, true);
            return tex;
        }
    }
}
