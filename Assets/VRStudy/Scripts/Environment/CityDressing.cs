using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace VRStudy
{
    /// <summary>
    /// Ce qui rend la vue plongeante crédible : un « canyon » de gratte-ciel tout proches (certains plus hauts
    /// que la plateforme), balcons filants, toits équipés, une grue, des arbres dans les rues, des nappes de
    /// brume entre les tours et des rayons de soleil. Tout est généré, regroupé en peu de meshes (Quest).
    /// Repère : dessus de la plateforme à y = 0, participant tourné vers +Z, le toit de notre tour derrière lui.
    /// </summary>
    public static class CityDressing
    {
        public struct Rect2 { public Vector2 c, size; public Rect2(Vector2 c, Vector2 s) { this.c = c; size = s; } }

        /// <summary>Emprises des tours voisines (pour que la ville générique ne construise pas dessus).</summary>
        public static readonly List<Rect2> Reserved = new List<Rect2>();

        /// <summary>Points de toit d'où s'échappe de la vapeur (remplis par les tours voisines et la ville).</summary>
        public static readonly List<Vector3> SteamSpots = new List<Vector3>();

        // ------------------------------------------------------------------ tours voisines
        public static void BuildNeighbourTowers(Transform root, float groundY, Vector2 ourTower, float ourFoot,
                                                float blockPitch, float roadWidth, int seed)
        {
            Reserved.Clear();
            SteamSpots.Clear();
            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();

            var builders = new BoxMeshBuilder[FacadeKit.Styles];
            var mats = new Material[FacadeKit.Styles];
            var floorH = new float[FacadeKit.Styles];
            var bay = new float[FacadeKit.Styles];
            for (int s = 0; s < FacadeKit.Styles; s++)
            {
                builders[s] = new BoxMeshBuilder();
                mats[s] = FacadeKit.Facade(s, seed + s, out floorH[s], out bay[s]);
            }
            var bands = new BoxMeshBuilder();      // balcons / nez de dalle en saillie
            var roofs = new BoxMeshBuilder();      // dalles de toit, édicules, gaines
            var tanks = new MeshCombiner();
            var bandMat = MaterialFactory.Lit(new Color(0.88f, 0.87f, 0.84f), 0.3f);
            var roofMat = MaterialFactory.Textured(FacadeKit.Weathered(128, new Color(0.36f, 0.35f, 0.33f), new Color(0.60f, 0.58f, 0.55f), seed + 61, 3f, 0.15f), Color.white, 0.15f);
            var roofTops = new BoxMeshBuilder { planarTopMeters = 16f };   // dessus des toits-terrasses texturés
            var tankMat = MaterialFactory.Lit(new Color(0.70f, 0.71f, 0.72f), 0.5f, 0.6f);

            float lot = blockPitch - roadWidth;
            // 1er passage : implantation des tours (cellule, taille, hauteur, style)
            var plans = new List<(Vector2 cell, float w, float d, float H, int style)>();
            for (int bx = -2; bx <= 2; bx++)
            for (int bz = -2; bz <= 2; bz++)
            {
                Vector2 c = new Vector2(bx * blockPitch, bz * blockPitch);
                bool ownBlock = bx == 0 && bz == 0;
                float ring = Mathf.Max(Mathf.Abs(bx), Mathf.Abs(bz));
                if (ring == 2 && R() < 0.35f) continue;   // couronne extérieure plus aérée
                int split = ownBlock ? 2 : (R() < 0.45f ? 2 : (R() < 0.5f ? 1 : 4));
                for (int k = 0; k < split; k++)
                {
                    Vector2 cell, cs;
                    if (split == 1) { cell = c; cs = new Vector2(lot, lot); }
                    else if (split == 2) { cell = c + new Vector2(k == 0 ? -lot / 4 : lot / 4, 0); cs = new Vector2(lot / 2, lot); }
                    else { cell = c + new Vector2((k % 2 == 0 ? -1 : 1) * lot / 4, (k < 2 ? -1 : 1) * lot / 4); cs = new Vector2(lot / 2, lot / 2); }

                    // pas sur notre tour, ni devant la plateforme (la vue plongeante reste dégagée)
                    if (Mathf.Abs(cell.x - ourTower.x) < ourFoot / 2 + cs.x / 2 + 4 &&
                        Mathf.Abs(cell.y - ourTower.y) < ourFoot / 2 + cs.y / 2 + 4) continue;
                    if (Mathf.Abs(cell.x) < 22f && cell.y > 0 && cell.y < 70f) continue;

                    float w = Mathf.Max(18f, cs.x - 6f - R() * 6f), d = Mathf.Max(18f, cs.y - 6f - R() * 10f);
                    // hauteurs : quelques tours dépassent la plateforme (H > 450 m), la plupart sont en dessous
                    float H = ring == 1 ? 300f + R() * 230f : 220f + R() * 260f;
                    if (plans.Count % 5 == 2) H = 470f + R() * 70f;
                    int style = (R() < 0.45f ? 4 + rng.Next(2) : rng.Next(4)) + FacadeKit.Photos6 * rng.Next(3);   // anciennes et modernes, propres ou sales
                    plans.Add((cell, w, d, H, style));
                }
            }
            // les deux tours les plus proches, à gauche et à droite de la plateforme, sont soignées :
            // à gauche une tour de verre miroir à ailettes, à droite un immeuble de pierre à corniches
            int heroL = -1, heroR = -1; float bestL = 1e9f, bestR = 1e9f;
            for (int i = 0; i < plans.Count; i++)
            {
                var p = plans[i];
                if (p.cell.y + p.d / 2f < -25f) continue;   // derrière le participant : invisible depuis la chaise
                // distance de la plateforme (origine) au bord le plus proche de la tour
                float dx = Mathf.Max(0f, Mathf.Abs(p.cell.x) - p.w / 2f), dz = Mathf.Max(0f, Mathf.Abs(p.cell.y) - p.d / 2f);
                float dist = Mathf.Sqrt(dx * dx + dz * dz) + (p.cell.y < 0f ? 10f : 0f);   // à égalité, celle qu'on voit de face
                if (p.cell.x < 0 && dist < bestL) { bestL = dist; heroL = i; }
                if (p.cell.x > 0 && dist < bestR) { bestR = dist; heroR = i; }
            }
            var heroFins = new BoxMeshBuilder();
            // et la tour qui domine en avant à droite du champ de vision (moins de 55° de l'axe)
            int heroF = -1; float bestF = 1e9f;
            for (int i = 0; i < plans.Count; i++)
            {
                var p = plans[i];
                if (i == heroL || i == heroR || p.cell.y <= 0f || p.cell.x <= 0f) continue;
                if (Mathf.Atan2(p.cell.x, p.cell.y) * Mathf.Rad2Deg > 55f) continue;
                float dd = p.cell.magnitude;
                if (dd < bestF) { bestF = dd; heroF = i; }
            }
            if (heroF >= 0) { var p = plans[heroF]; p.style = 0 + FacadeKit.Photos6; p.H = Mathf.Max(p.H, 480f); plans[heroF] = p; }            // et la tour juste en face, rehaussée bien au-dessus de la plateforme (verre bronze à ailettes)
            int heroC = -1; float bestC = 1e9f;
            for (int i = 0; i < plans.Count; i++)
            {
                var p = plans[i];
                if (i == heroL || i == heroR || i == heroF || p.cell.y <= 0f || Mathf.Abs(p.cell.x) > 30f) continue;
                if (p.cell.y < bestC) { bestC = p.cell.y; heroC = i; }
            }
            if (heroC >= 0)
            {
                var p = plans[heroC];
                p.style = 3 + 2 * FacadeKit.Photos6; p.H = Mathf.Max(p.H, 560f);
                p.w = Mathf.Min(p.w, 48f); p.d = Mathf.Min(p.d, 48f);
                plans[heroC] = p;
            }            Debug.Log("[VRStudy] Tours soignées : gauche " + (heroL >= 0 ? plans[heroL].cell.ToString() : "-") + ", droite " + (heroR >= 0 ? plans[heroR].cell.ToString() : "-") + ", avant droite " + (heroF >= 0 ? plans[heroF].cell.ToString() : "-") + ", en face " + (heroC >= 0 ? plans[heroC].cell + " H=" + plans[heroC].H : "-"));
            var heroStone = new BoxMeshBuilder();
            var shops = new BoxMeshBuilder();
            var awnings = new BoxMeshBuilder();
            if (heroL >= 0) { var p = plans[heroL]; p.style = 3 + FacadeKit.Photos6; p.H = Mathf.Max(p.H, 490f); plans[heroL] = p; }
            if (heroR >= 0) { var p = plans[heroR]; p.style = 5 + FacadeKit.Photos6; p.H = Mathf.Max(p.H, 470f); plans[heroR] = p; }

            // 2e passage : construction
            for (int towerIdx = 0; towerIdx < plans.Count; towerIdx++)
            {
                var (cell, w, d, H, style) = plans[towerIdx];
                bool hero = towerIdx == heroL || towerIdx == heroR || towerIdx == heroF || towerIdx == heroC;
                Vector3 basePos = new Vector3(cell.x, groundY, cell.y);
                builders[style].AddBox(basePos, new Vector3(w, H, d), 0, bay[style] * FacadeKit.Tiles, floorH[style] * FacadeKit.Tiles);
                GroundShadows.Add(basePos, new Vector3(w, H, d));

                // balcons filants sur les tours « à bandeaux », un étage sur deux
                if (style % FacadeKit.Photos6 == 1)
                    for (float y = 6f; y < H - 2f; y += floorH[style] * 2f)
                        bands.AddBox(basePos + Vector3.up * y, new Vector3(w + 1.6f, 0.28f, d + 1.6f), 0, 4, 4, top: true, bottom: true);

                if (towerIdx == heroL || towerIdx == heroF || towerIdx == heroC) GlassHero(heroFins, basePos, w, d, H);
                if (towerIdx == heroR) StoneHero(heroStone, basePos, w, d, H);
                if (hero)   // rez-de-chaussée commerçant éclairé, stores en saillie
                {
                    shops.AddBox(basePos, new Vector3(w + 0.4f, 5f, d + 0.4f), 0, 4, 4, top: false);
                    for (int side = 0; side < 4; side++)
                    {
                        Quaternion r = Quaternion.Euler(0, side * 90f, 0);
                        float fw = side % 2 == 0 ? w : d, off = side % 2 == 0 ? d / 2f : w / 2f;
                        for (float x = -fw / 2f + 3f; x < fw / 2f - 3f; x += 6f)
                            awnings.AddBox(basePos + Vector3.up * 4.4f + r * new Vector3(x + 2.5f, 0, off + 1f), new Vector3(4.6f, 0.18f, 2f), side * 90f, 4, 4, top: true, bottom: true);
                    }
                }

                float top = groundY + H;
                roofTops.AddBox(new Vector3(cell.x, top, cell.y), new Vector3(w - 0.4f, 0.25f, d - 0.4f), 0, 4, 4);
                // gradin et couronne
                if (!hero && R() < 0.55f)
                {
                    float h2 = 12f + R() * 30f;
                    builders[style].AddBox(basePos + Vector3.up * H, new Vector3(w * 0.7f, h2, d * 0.7f), 0, bay[style] * FacadeKit.Tiles, floorH[style] * FacadeKit.Tiles);
                    GroundShadows.Add(basePos + Vector3.up * H, new Vector3(w * 0.7f, h2, d * 0.7f));
                    top += h2;
                    roofTops.AddBox(new Vector3(cell.x, top, cell.y), new Vector3(w * 0.7f - 0.3f, 0.25f, d * 0.7f - 0.3f), 0, 4, 4);
                }
                roofs.AddBox(new Vector3(cell.x, top, cell.y), new Vector3(w * 0.66f + 0.4f, 0.4f, d * 0.66f + 0.4f), 0, 4, 4);
                // équipements de toit
                int n = 2 + rng.Next(4);
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = new Vector3(cell.x + (R() - 0.5f) * w * 0.45f, top + 0.4f, cell.y + (R() - 0.5f) * d * 0.45f);
                    if (R() < 0.5f) roofs.AddBox(p, new Vector3(2f + R() * 4f, 1.5f + R() * 2.5f, 2f + R() * 4f), 0, 4, 4);
                    else tanks.Add(LowPoly.Cylinder, p + Vector3.up * 1.6f, Quaternion.identity, new Vector3(2.6f, 1.6f, 2.6f));
                }
                if (R() < 0.45f) SteamSpots.Add(new Vector3(cell.x + (R() - 0.5f) * w * 0.4f, top + 2f, cell.y + (R() - 0.5f) * d * 0.4f));
                if (towerIdx == 3) BuildCrane(root, new Vector3(cell.x + w * 0.2f, top, cell.y - d * 0.15f), rng);
                Reserved.Add(new Rect2(cell, new Vector2(w + 8f, d + 8f)));
            }            var parent = new GameObject("NeighbourTowers").transform;
            parent.SetParent(root, false);
            for (int s = 0; s < FacadeKit.Styles; s++) builders[s].BuildObject("Towers_style" + s, parent, mats[s]);
            bands.BuildObject("Balconies", parent, bandMat);
            roofs.BuildObject("RoofEquipment", parent, roofMat);
            roofTops.BuildObject("RoofTops", parent, FacadeKit.Roof());
            tanks.Build("WaterTanks", parent, tankMat);
            heroFins.BuildObject("HeroGlassFins", parent, MaterialFactory.Lit(new Color(0.60f, 0.61f, 0.62f), 0.65f, 0.85f));
            heroStone.BuildObject("HeroStoneCornices", parent, MaterialFactory.Lit(new Color(0.78f, 0.74f, 0.66f), 0.22f));
            var shopMat = MaterialFactory.Lit(new Color(0.95f, 0.82f, 0.60f), 0.8f);
            MaterialFactory.SetEmission(shopMat, null, new Color(1f, 0.80f, 0.50f) * 0.8f);
            shops.BuildObject("HeroShopfronts", parent, shopMat);
            awnings.BuildObject("HeroAwnings", parent, MaterialFactory.Lit(new Color(0.55f, 0.10f, 0.09f), 0.3f));
        }

        /// <summary>Tour de verre miroir : ailettes verticales alu tous les 3 m, nez de dalle à chaque étage, couronne en retrait.</summary>
        static void GlassHero(BoxMeshBuilder b, Vector3 basePos, float w, float d, float H)
        {
            float top = H - 3f;
            for (int side = 0; side < 4; side++)
            {
                Quaternion r = Quaternion.Euler(0, side * 90f, 0);
                float fw = side % 2 == 0 ? w : d, off = side % 2 == 0 ? d / 2f : w / 2f;
                int n = Mathf.RoundToInt(fw / 3f);
                for (int i = 0; i <= n; i++)
                    b.AddBox(basePos + Vector3.up * 5f + r * new Vector3(-fw / 2f + i * fw / n, 0, off + 0.25f), new Vector3(0.14f, top - 5f, 0.5f), side * 90f, 4, 4);
            }
            for (float y = 8.9f; y < top; y += 3.9f)
                b.AddBox(basePos + Vector3.up * y, new Vector3(w + 0.5f, 0.3f, d + 0.5f), 0, 4, 4, top: true, bottom: true);
            b.AddBox(basePos + Vector3.up * top, new Vector3(w + 1.2f, 3.2f, d + 1.2f), 0, 4, 4, top: false, bottom: true);
            b.AddBox(basePos + Vector3.up * H, new Vector3(w * 0.5f, 9f, d * 0.5f), 0, 4, 4);   // édicule technique habillé
        }

        /// <summary>Immeuble de pierre : soubassement, pilastres d'angle, corniches tous les 4 étages, grande corniche sommitale.</summary>
        static void StoneHero(BoxMeshBuilder b, Vector3 basePos, float w, float d, float H)
        {
            b.AddBox(basePos + Vector3.up * 5f, new Vector3(w + 0.8f, 9f, d + 0.8f), 0, 4, 4, top: true);       // soubassement
            for (float y = 14f + 13.6f; y < H - 6f; y += 13.6f)
                b.AddBox(basePos + Vector3.up * y, new Vector3(w + 1.0f, 0.55f, d + 1.0f), 0, 4, 4, top: true, bottom: true);
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
                b.AddBox(basePos + new Vector3(sx * (w / 2f - 0.6f), 14f, sz * (d / 2f - 0.6f)), new Vector3(2.0f, H - 20f, 2.0f), 0, 4, 4);
            for (int side = 0; side < 4; side++)   // pilastres intermédiaires
            {
                Quaternion r = Quaternion.Euler(0, side * 90f, 0);
                float fw = side % 2 == 0 ? w : d, off = side % 2 == 0 ? d / 2f : w / 2f;
                for (float x = -fw / 2f + fw / 4f; x < fw / 2f - 1f; x += fw / 4f)
                    b.AddBox(basePos + Vector3.up * 14f + r * new Vector3(x, 0, off + 0.2f), new Vector3(0.9f, H - 20f, 0.4f), side * 90f, 4, 4);
            }
            b.AddBox(basePos + Vector3.up * (H - 4f), new Vector3(w + 2.6f, 1.6f, d + 2.6f), 0, 4, 4, top: true, bottom: true);  // corniche
            b.AddBox(basePos + Vector3.up * (H - 2.4f), new Vector3(w + 0.6f, 2.4f, d + 0.6f), 0, 4, 4, top: true);              // attique
        }

        static void BuildCrane(Transform root, Vector3 basePos, System.Random rng)
        {
            var yellow = MaterialFactory.Lit(new Color(0.95f, 0.72f, 0.08f), 0.35f, 0.2f);
            var b = new BoxMeshBuilder();
            float mast = 38f, jib = 48f, back = 14f;
            b.AddBox(basePos, new Vector3(1.8f, mast, 1.8f), 0, 4, 4);
            b.AddBox(basePos + Vector3.up * mast, new Vector3(2.6f, 2.4f, 2.6f), 0, 4, 4);               // cabine
            float yaw = (float)rng.NextDouble() * 360f;
            Quaternion r = Quaternion.Euler(0, yaw, 0);
            Vector3 jibCenter = basePos + Vector3.up * (mast + 2.4f) + r * new Vector3(0, 0, (jib - back) / 2f);
            b.AddBox(jibCenter, new Vector3(1.2f, 1.2f, jib + back), yaw, 4, 4);                        // flèche + contre-flèche
            b.AddBox(basePos + Vector3.up * (mast + 0.6f) + r * new Vector3(0, 0, -back + 2f), new Vector3(2.4f, 2.2f, 3.5f), yaw, 4, 4); // contrepoids
            b.AddBox(basePos + Vector3.up * (mast + 3.6f), new Vector3(0.8f, 6f, 0.8f), 0, 4, 4);           // pointe
            b.BuildObject("Crane", root, yellow);
        }

        // ------------------------------------------------------------------ arbres
        public static void BuildTrees(Transform root, float groundY, float blockPitch, float roadWidth, float radius, int maxTrees, int seed)
        {
            var rng = new System.Random(seed);
            var canopy = new MeshCombiner();
            var trunks = new MeshCombiner();
            int count = 0;
            int nb = Mathf.CeilToInt(radius / blockPitch);
            float half = blockPitch / 2f, walk = roadWidth / 2f + 1.6f;  // alignés le long des trottoirs (à 11,6 m de l'axe de la rue)
            for (int bx = -nb; bx <= nb && count < maxTrees; bx++)
            for (int bz = -nb; bz <= nb && count < maxTrees; bz++)
            {
                Vector2 c = new Vector2(bx * blockPitch, bz * blockPitch);
                if (c.magnitude > radius) continue;
                for (float t = -half + 17f; t < half - 17f && count < maxTrees; t += 8.5f)
                {
                    foreach (var p in new[] { new Vector2(c.x + t, c.y + half - walk), new Vector2(c.x + half - walk, c.y + t),
                                             new Vector2(c.x + t, c.y - half + walk), new Vector2(c.x - half + walk, c.y + t) })
                    {
                        if (Blocked(p)) continue;
                        float s = 0.8f + (float)rng.NextDouble() * 0.5f;
                        Vector3 g = new Vector3(p.x, groundY, p.y);
                        trunks.Add(LowPoly.Cylinder, g + Vector3.up * 1.6f * s, Quaternion.identity, new Vector3(0.45f, 1.6f, 0.45f) * s);
                        canopy.Add(LowPoly.Sphere, g + Vector3.up * 5.2f * s, Quaternion.Euler(0, rng.Next(360), 0), new Vector3(5.5f, 4.6f, 5.5f) * s);
                        canopy.Add(LowPoly.Sphere, g + new Vector3(1.2f, 6.4f, 0.6f) * s, Quaternion.identity, new Vector3(3.6f, 3.2f, 3.6f) * s);
                        count++;
                    }
                }
            }
            var parent = new GameObject("Trees").transform;
            parent.SetParent(root, false);
            canopy.Build("Canopies", parent, MaterialFactory.Lit(new Color(0.30f, 0.45f, 0.18f), 0.1f));
            trunks.Build("Trunks", parent, MaterialFactory.Lit(new Color(0.30f, 0.22f, 0.15f), 0.1f));
        }

        static bool Blocked(Vector2 p)
        {
            foreach (var r in Reserved)
                if (Mathf.Abs(p.x - r.c.x) < r.size.x / 2 && Mathf.Abs(p.y - r.c.y) < r.size.y / 2) return true;
            return false;
        }

        // ------------------------------------------------------------------ ligne d'horizon masquée
        /// <summary>
        /// Couronne de tours lointaines, toutes plus hautes que les yeux du participant : l'horizon n'est
        /// jamais visible, on ne voit au loin qu'une ligne de gratte-ciel noyés dans la brume chaude.
        /// </summary>
        public static void BuildSkylineRing(Transform root, float groundY, float rInner, float rOuter, int seed)
        {
            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();
            var builders = new BoxMeshBuilder[FacadeKit.Styles];
            var mats = new Material[FacadeKit.Styles];
            var floorH = new float[FacadeKit.Styles];
            var bay = new float[FacadeKit.Styles];
            for (int s = 0; s < FacadeKit.Styles; s++)
            {
                builders[s] = new BoxMeshBuilder();
                mats[s] = FacadeKit.Facade(s, seed + 40 + s, out floorH[s], out bay[s]);
            }
            float eye = -groundY;                         // hauteur des yeux au-dessus du sol (~450 m)
            int rows = 3;
            for (int row = 0; row < rows; row++)
            {
                float r = Mathf.Lerp(rInner, rOuter, row / (rows - 1f));
                float step = 70f + row * 15f;
                int n = Mathf.CeilToInt(2f * Mathf.PI * r / step);
                float a0 = R() * Mathf.PI * 2f;
                for (int i = 0; i < n; i++)
                {
                    float a = a0 + i * Mathf.PI * 2f / n + (R() - 0.5f) * 0.4f / n;
                    float rr = r + (R() - 0.5f) * 120f;
                    float w = 45f + R() * 45f, d = 45f + R() * 45f;
                    // le premier rang ferme l'horizon (sommet au-dessus des yeux), les suivants varient la silhouette
                    float H = row == 0 ? eye + 15f + R() * 160f : eye - 80f + R() * 330f;
                    int style = rng.Next(FacadeKit.Styles);
                    Vector3 p = new Vector3(Mathf.Cos(a) * rr, groundY, Mathf.Sin(a) * rr);
                    float yaw = -a * Mathf.Rad2Deg + 90f;
                    builders[style].AddBox(p, new Vector3(w, H, d), yaw, bay[style] * FacadeKit.Tiles, floorH[style] * FacadeKit.Tiles);
                    if (R() < 0.5f)
                    {
                        float h2 = 20f + R() * 60f;
                        builders[style].AddBox(p + Vector3.up * H, new Vector3(w * 0.6f, h2, d * 0.6f), yaw, bay[style] * FacadeKit.Tiles, floorH[style] * FacadeKit.Tiles);
                        if (R() < 0.3f)   // flèche / antenne
                            builders[style].AddBox(p + Vector3.up * (H + h2), new Vector3(3f, 25f + R() * 40f, 3f), yaw, 4, 4);
                    }
                }
            }
            var parent = new GameObject("SkylineRing").transform;
            parent.SetParent(root, false);
            for (int s = 0; s < FacadeKit.Styles; s++) builders[s].BuildObject("Skyline_style" + s, parent, mats[s]);
        }

        // ------------------------------------------------------------------ vapeur sur les toits
        public static void BuildSteam(Transform root, int seed, int maxPlumes = 26)
        {
            if (SteamSpots.Count == 0) return;
            var rng = new System.Random(seed);
            var mat = FacadeKit.Particle(FacadeKit.CloudTexture(seed + 77), false, new Color(0.62f, 0.60f, 0.57f, 0.55f));
            var parent = new GameObject("Steam").transform;
            parent.SetParent(root, false);
            const int puffs = 6;
            var items = new List<Transform>(); var bases = new List<Vector3>(); var phases = new List<float>();
            int plumes = Mathf.Min(maxPlumes, SteamSpots.Count);
            for (int k = 0; k < plumes; k++)
            {
                Vector3 b = SteamSpots[(k * 7 + rng.Next(3)) % SteamSpots.Count];
                for (int i = 0; i < puffs; i++)
                {
                    var go = new GameObject("Puff");
                    go.transform.SetParent(parent, false);
                    go.AddComponent<MeshFilter>().sharedMesh = LowPoly.Quad;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = mat;
                    mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                    items.Add(go.transform); bases.Add(b);
                    phases.Add((i + (float)rng.NextDouble() * 0.3f) / puffs);
                }
            }
            var sp = parent.gameObject.AddComponent<SteamPlumes>();
            sp.items = items.ToArray(); sp.bases = bases.ToArray(); sp.phases = phases.ToArray();
            sp.Apply(Camera.main, 0f);
        }

        // ------------------------------------------------------------------ brume et rayons de soleil
        public static void BuildAtmosphere(Transform root, float groundY, Vector3 sunDir, int seed)
        {
            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();
            var parent = new GameObject("Atmosphere").transform;
            parent.SetParent(root, false);

            var cloudMats = new Material[3];
            for (int i = 0; i < cloudMats.Length; i++)
                cloudMats[i] = FacadeKit.Particle(FacadeKit.CloudTexture(seed + i), false, new Color(0.56f, 0.50f, 0.42f, 0.30f));
            var quad = LowPoly.Quad;
            var clouds = new List<Transform>();
            // nappes entre les tours, sous la plateforme (comme vues en plongée)
            for (int i = 0; i < 110; i++)
            {
                float ang = R() * Mathf.PI * 2f, dist = 25f + Mathf.Pow(R(), 0.8f) * 650f;
                float y = Mathf.Lerp(groundY + 60f, -45f, Mathf.Pow(R(), 0.7f));
                float size = 30f + R() * 70f + dist * 0.08f;
                clouds.Add(Billboard(parent, quad, cloudMats[i % 3], new Vector3(Mathf.Cos(ang) * dist, y, Mathf.Sin(ang) * dist + 20f), size));
            }
            // quelques nappes au niveau du regard et au-dessus, au loin
            for (int i = 0; i < 18; i++)
            {
                float ang = R() * Mathf.PI * 2f, dist = 260f + R() * 700f;
                clouds.Add(Billboard(parent, quad, cloudMats[i % 3], new Vector3(Mathf.Cos(ang) * dist, -20f + R() * 90f, Mathf.Sin(ang) * dist), 90f + R() * 120f));
            }
            var drift = parent.gameObject.AddComponent<CloudDrift>();
            drift.items = clouds.ToArray();

            // rayons de soleil : longs faisceaux additifs parallèles au soleil, entre les tours
            var shaftMat = FacadeKit.Particle(FacadeKit.ShaftTexture(), true, new Color(0.22f, 0.15f, 0.07f, 1f));
            var shafts = new List<Transform>();
            Vector3 dir = -sunDir.normalized;   // direction de la lumière (du soleil vers le sol)
            for (int i = 0; i < 12; i++)
            {
                float ang = R() * Mathf.PI * 2f, dist = 40f + R() * 260f;
                Vector3 mid = new Vector3(Mathf.Cos(ang) * dist, Mathf.Lerp(groundY + 120f, -60f, R()), Mathf.Sin(ang) * dist + 30f);
                float len = 260f + R() * 260f, width = 10f + R() * 26f;
                var go = new GameObject("SunShaft");
                go.transform.SetParent(parent, false);
                go.transform.localPosition = mid;
                go.transform.localScale = new Vector3(width, len, 1f);
                go.AddComponent<MeshFilter>().sharedMesh = quad;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = shaftMat;
                mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                shafts.Add(go.transform);
            }
            var sb = parent.gameObject.AddComponent<AxisBillboards>();
            sb.items = shafts.ToArray();
            sb.axis = dir;
        }

        static Transform Billboard(Transform parent, Mesh quad, Material m, Vector3 pos, float size)
        {
            var go = new GameObject("Mist");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = new Vector3(size, size * 0.55f, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = quad;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = m;
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            return go.transform;
        }
    }

    /// <summary>Nappes de brume tournées vers la caméra, qui dérivent lentement avec le vent.</summary>
    public class CloudDrift : MonoBehaviour
    {
        public Transform[] items;
        public Vector3 wind = new Vector3(1.2f, 0f, 0.5f);   // m/s
        public float wrapRadius = 900f;

        void LateUpdate() => Apply(Camera.main, Time.deltaTime);

        public void Apply(Camera cam, float dt)
        {
            if (cam == null || items == null) return;
            Vector3 cp = cam.transform.position;
            Vector3 step = transform.TransformVector(wind) * dt;
            foreach (var t in items)
            {
                Vector3 p = t.position + step;
                Vector3 lp = transform.InverseTransformPoint(p);
                if (new Vector2(lp.x, lp.z).magnitude > wrapRadius) { lp.x = -lp.x * 0.98f; lp.z = -lp.z * 0.98f; p = transform.TransformPoint(lp); }
                t.position = p;
                Vector3 toCam = cp - p;
                if (toCam.sqrMagnitude > 1e-4f) t.rotation = Quaternion.LookRotation(-toCam, Vector3.up);
            }
        }
    }

    /// <summary>Panaches de vapeur : chaque bouffée monte, grossit, dérive avec le vent puis disparaît, en boucle.</summary>
    public class SteamPlumes : MonoBehaviour
    {
        public Transform[] items;
        public Vector3[] bases;      // repère local du parent
        public float[] phases;
        public float period = 7f, rise = 16f, drift = 9f;
        public Vector3 wind = new Vector3(0.9f, 0f, 0.4f);
        float time;

        void LateUpdate() => Apply(Camera.main, Time.deltaTime);

        public void Apply(Camera cam, float dt)
        {
            if (items == null) return;
            time += dt;
            Vector3 cp = cam != null ? cam.transform.position : Vector3.zero;
            Vector3 wdir = wind.normalized;
            for (int i = 0; i < items.Length; i++)
            {
                float t = Mathf.Repeat(time / period + phases[i], 1f);
                Vector3 lp = bases[i] + Vector3.up * (rise * Mathf.Sqrt(t)) + wdir * (drift * t * t);
                var tr = items[i];
                tr.localPosition = lp;
                float fade = t < 0.1f ? t / 0.1f : (t > 0.75f ? (1f - t) / 0.25f : 1f);
                float size = Mathf.Lerp(2.5f, 13f, t) * fade;
                tr.localScale = new Vector3(size, size, 1f);
                if (cam != null)
                {
                    Vector3 toCam = cp - tr.position;
                    if (toCam.sqrMagnitude > 1e-4f) tr.rotation = Quaternion.LookRotation(-toCam, Vector3.up);
                }
            }
        }
    }

    /// <summary>Faisceaux alignés sur un axe fixe (la lumière du soleil), tournés vers la caméra autour de cet axe.</summary>
    public class AxisBillboards : MonoBehaviour
    {
        public Transform[] items;
        public Vector3 axis = Vector3.down;   // dans le repère local du parent

        void LateUpdate() => Apply(Camera.main);

        public void Apply(Camera cam)
        {
            if (cam == null || items == null) return;
            Vector3 a = transform.TransformDirection(axis).normalized;
            foreach (var t in items)
            {
                Vector3 toCam = cam.transform.position - t.position;
                Vector3 n = Vector3.ProjectOnPlane(toCam, a);
                if (n.sqrMagnitude < 1e-4f) continue;
                // l'axe Y du quad suit le faisceau, sa face regarde la caméra
                t.rotation = Quaternion.LookRotation(-n.normalized, a);
            }
        }
    }

    /// <summary>Meshes bas-poly partagés (arbres, citernes, quads).</summary>
    public static class LowPoly
    {
        static Mesh cyl, sph, quad;

        public static Mesh Quad
        {
            get
            {
                if (quad != null) return quad;
                quad = new Mesh { name = "LP_Quad" };
                quad.SetVertices(new List<Vector3> { new Vector3(-.5f, -.5f, 0), new Vector3(.5f, -.5f, 0), new Vector3(.5f, .5f, 0), new Vector3(-.5f, .5f, 0) });
                quad.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
                quad.SetNormals(new List<Vector3> { Vector3.back, Vector3.back, Vector3.back, Vector3.back });
                quad.SetTriangles(new[] { 0, 2, 1, 0, 3, 2, 0, 1, 2, 0, 2, 3 }, 0);   // double face
                quad.RecalculateBounds();
                return quad;
            }
        }

        /// <summary>Cylindre à 8 pans, hauteur 2 (y de -1 à 1), rayon 0,5.</summary>
        public static Mesh Cylinder
        {
            get
            {
                if (cyl != null) return cyl;
                const int n = 8;
                var v = new List<Vector3>(); var nr = new List<Vector3>(); var t = new List<int>();
                for (int i = 0; i <= n; i++)
                {
                    float a = i * Mathf.PI * 2f / n;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    v.Add(d * 0.5f + Vector3.down); nr.Add(d);
                    v.Add(d * 0.5f + Vector3.up); nr.Add(d);
                }
                for (int i = 0; i < n; i++)
                {
                    int a = i * 2;
                    t.AddRange(new[] { a, a + 1, a + 3, a, a + 3, a + 2 });
                }
                int c = v.Count; v.Add(Vector3.up); nr.Add(Vector3.up);
                for (int i = 0; i <= n; i++)
                {
                    float a = i * Mathf.PI * 2f / n;
                    v.Add(new Vector3(Mathf.Cos(a) * 0.5f, 1f, Mathf.Sin(a) * 0.5f)); nr.Add(Vector3.up);
                }
                for (int i = 0; i < n; i++) t.AddRange(new[] { c, c + 2 + i, c + 1 + i });
                cyl = new Mesh { name = "LP_Cylinder" };
                cyl.SetVertices(v); cyl.SetNormals(nr); cyl.SetTriangles(t, 0); cyl.RecalculateBounds();
                FixWinding(cyl);
                return cyl;
            }
        }

        /// <summary>Sphère facettée (8 × 5), diamètre 1.</summary>
        public static Mesh Sphere
        {
            get
            {
                if (sph != null) return sph;
                const int lon = 8, lat = 5;
                var v = new List<Vector3>(); var t = new List<int>();
                for (int j = 0; j <= lat; j++)
                for (int i = 0; i <= lon; i++)
                {
                    float th = j * Mathf.PI / lat, ph = i * Mathf.PI * 2f / lon;
                    v.Add(new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph)) * 0.5f);
                }
                for (int j = 0; j < lat; j++)
                for (int i = 0; i < lon; i++)
                {
                    int a = j * (lon + 1) + i, b = a + lon + 1;
                    t.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });
                }
                sph = new Mesh { name = "LP_Sphere" };
                sph.SetVertices(v); sph.SetTriangles(t, 0); sph.RecalculateNormals(); sph.RecalculateBounds();
                FixWinding(sph);
                return sph;
            }
        }

        // s'assure que les faces sont tournées vers l'extérieur (normale sortante)
        static void FixWinding(Mesh m)
        {
            var v = m.vertices; var t = m.triangles;
            Vector3 center = m.bounds.center;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a);
                Vector3 mid = (a + b + c) / 3f - center;
                if (Vector3.Dot(n, mid) < 0) { int k = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = k; }
            }
            m.triangles = t;
            if (m.normals == null || m.normals.Length == 0) m.RecalculateNormals();
        }
    }

    /// <summary>Regroupe de nombreuses copies de petits meshes en un seul (un draw call).</summary>
    public class MeshCombiner
    {
        readonly List<CombineInstance> items = new List<CombineInstance>();
        public void Add(Mesh m, Vector3 pos, Quaternion rot, Vector3 scale)
            => items.Add(new CombineInstance { mesh = m, transform = Matrix4x4.TRS(pos, rot, scale) });

        public GameObject Build(string name, Transform parent, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            if (items.Count > 0) mesh.CombineMeshes(items.ToArray(), true, true);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            go.isStatic = true;
            return go;
        }
    }
}
