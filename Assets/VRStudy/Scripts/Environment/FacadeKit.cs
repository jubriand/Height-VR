using UnityEngine;

namespace VRStudy
{
    /// <summary>
    /// Façades de gratte-ciel générées (aucun asset) : textures 256 px, une tuile = 1 étage × 1 travée,
    /// 4 × 4 tuiles par texture. Le vitrage est brillant (carte métal/lissé du shader Standard), ce qui lui
    /// fait refléter le ciel ; les nez de dalle et les meneaux restent mats.
    /// Styles : 0 mur-rideau (verre presque partout), 1 bandeaux horizontaux clairs (balcons filants),
    /// 2 grille béton + fenêtres, 3 verre sombre à cadres métalliques.
    /// </summary>
    public static class FacadeKit
    {
        /// <summary>6 photos x 3 états (propre, patiné, très sale) : style = photo + 6 x état.</summary>
        public const int Styles = 18;
        public const int Photos6 = 6;
        const int Size = 512, Tile = 64;
        /// <summary>Nombre de tuiles (étages / travées) par texture : la répétition n'apparaît que tous les 8 étages.</summary>
        public const int Tiles = Size / Tile;
        static readonly System.Collections.Generic.Dictionary<int, (Material m, float fh, float bw)> cache =
            new System.Collections.Generic.Dictionary<int, (Material, float, float)>();

        /// <summary>
        /// Styles : 0 mur-rideau, 1 bandeaux clairs, 2 grille béton, 3 verre sombre (tours modernes) ;
        /// 4 maçonnerie ancienne brun-gris à fenêtres percées, 5 pierre claire « années 30 ».
        /// Toutes les façades sont patinées (coulures sous les appuis, taches) et quelques bureaux sont
        /// éclairés en jaune chaud (carte d'émission), comme en fin de journée.
        /// </summary>
        public static Material Facade(int style, int seed, out float floorHeight, out float bayWidth)
        {
            // une seule texture par style (mémoire du Quest) ; la variété vient des 6 styles
            if (cache.TryGetValue(style, out var hit) && hit.m != null)
            { floorHeight = hit.fh; bayWidth = hit.bw; return hit.m; }
            var mat = PhotoFacade(style, out floorHeight, out bayWidth) ?? Create(style, seed, out floorHeight, out bayWidth);
            cache[style] = (mat, floorHeight, bayWidth);
            return mat;
        }

        // Façades photo (ambientCG, CC0) par style : (fichier, largeur et hauteur d'une tuile en m, brillance, métal, teinte)
        static readonly (string id, float w, float h, float smooth, float metal, Color tint)[] Photos =
        {
            ("Facade001", 36f, 36f, 0.80f, 0.35f, new Color(0.95f, 0.97f, 1.00f)),   // 0 mur-rideau
            ("Facade005", 28.8f, 28.8f, 0.55f, 0.15f, Color.white),                  // 1 bandeaux clairs
            ("Facade019A", 21.6f, 21.6f, 0.25f, 0f, Color.white),                    // 2 grille béton
            ("Facade006", 36f, 36f, 0.80f, 0.35f, Color.white),                      // 3 verre sombre
            ("Facade018A", 21.6f, 21.6f, 0.18f, 0f, Color.white),                    // 4 brique ancienne
            ("Facade020A", 21.6f, 21.6f, 0.18f, 0f, Color.white),                    // 5 brique et pierre
        };

        /// <summary>Façade à partir d'une photo (Resources/VRStudy/Photo) ; null si absente.</summary>
        static Material PhotoFacade(int style, out float floorHeight, out float bayWidth)
        {
            floorHeight = bayWidth = 0f;
            if (style < 0 || style >= Styles) return null;
            int variant = style / Photos6;
            var p = Photos[style % Photos6];
            var tex = Resources.Load<Texture2D>("VRStudy/Photo/" + p.id);
            if (tex == null) return null;
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.anisoLevel = 8;                       // façades vues très en biais
            // chaque état a sa teinte et ses reflets : verre bleuté / vert / bronze, pierre plus ou moins encrassée
            bool glass = p.metal > 0.3f;
            Color tint = p.tint; float smooth = p.smooth, metal = p.metal;
            if (variant == 1)
            {
                if (glass) { tint *= new Color(0.80f, 0.97f, 0.93f); smooth = 0.92f; metal = 0.55f; }   // vert d'eau très réfléchissant
                else { tint *= new Color(0.97f, 0.93f, 0.86f); smooth = Mathf.Min(0.6f, smooth + 0.12f); }   // pierre chaude, un peu lustrée
            }
            else if (variant == 2)
            {
                if (glass) { tint *= new Color(1.00f, 0.86f, 0.68f); smooth = 0.68f; metal = 0.22f; }   // verre bronze, reflets ternis
                else { tint *= new Color(0.86f, 0.86f, 0.88f); smooth = Mathf.Max(0.08f, smooth - 0.08f); }  // encrassé, mat
            }
            var m = MaterialFactory.Textured(tex, tint, smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            // salissures : coulures verticales et taches (carte de détail x2 du shader Standard, 1 texture par état)
            if (m.HasProperty("_DetailAlbedoMap"))
            {
                m.SetTexture("_DetailAlbedoMap", Dirt(variant));
                m.SetTextureScale("_DetailAlbedoMap", new Vector2(0.5f, 0.25f));     // 1 motif = 2 x 4 tuiles photo
                m.SetTextureOffset("_DetailAlbedoMap", new Vector2(0.37f * style, 0.21f * style));
                m.EnableKeyword("_DETAIL_MULX2");
            }
            // une tuile = Tiles travées x Tiles étages pour BoxMeshBuilder (uvMeters = valeur x Tiles)
            floorHeight = p.h / Tiles;
            bayWidth = p.w / Tiles;
            return m;
        }

        static readonly Texture2D[] dirtTex = new Texture2D[3];

        /// <summary>
        /// Patine raccordable (gris 0,5 = neutre pour la carte de détail x2) : coulures sombres verticales,
        /// taches de pollution, zones délavées. state 0 léger, 1 marqué, 2 très sale.
        /// </summary>
        static Texture2D Dirt(int state)
        {
            if (dirtTex[state] != null) return dirtTex[state];
            const int N = 256;
            float k = state == 0 ? 0.35f : state == 1 ? 0.7f : 1.05f;
            float sx = 50f + state * 17f, sy = 20f + state * 9f;
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = x / (float)N, v = y / (float)N;
                // coulures : très étirées verticalement, intensité qui varie le long de la coulure
                float streak = Tileable(u, v, (a, b) =>
                {
                    float s = Mathf.PerlinNoise(sx + a * 34f, sy + b * 1.6f);
                    float run = Mathf.PerlinNoise(sx + a * 9f + 7f, sy + b * 5f);
                    return Mathf.Clamp01((s - 0.52f) * 3.2f) * Mathf.Clamp01(run * 1.6f - 0.3f);
                });
                // taches de pollution (fractal basse fréquence) et zones délavées
                float blot = Tileable(u, v, (a, b) =>
                    0.6f * Mathf.PerlinNoise(sx + 3f + a * 4f, sy + b * 4f) + 0.4f * Mathf.PerlinNoise(sx + a * 11f, sy + 5f + b * 11f));
                float dark = Mathf.Clamp01((blot - 0.45f) * 2.2f);
                float bleach = Mathf.Clamp01((0.38f - blot) * 3f);
                float grain = Mathf.PerlinNoise(sx + u * 120f, sy + v * 120f) - 0.5f;
                float m = 1f - k * (0.62f * Mathf.Sqrt(streak) + 0.32f * dark) + k * 0.10f * bleach + grain * 0.05f * k;
                // la crasse tire vers le brun, le délavé vers le gris clair
                float g = 0.5f * m;
                px[y * N + x] = new Color(g * (1f + 0.04f * k * dark), g, g * (1f - 0.08f * k * (dark + streak)), 1f);
            }
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, true);
            tex.SetPixels(px);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 4;
            tex.Apply(true, false);
            tex.Compress(false);
            tex.Apply(false, true);
            Debug.Log("[VRStudy] Patine façade " + state + " : " + tex.format);
            return dirtTex[state] = tex;
        }

        /// <summary>Rend un champ de bruit raccordable sur [0,1]² en mélangeant ses 4 copies décalées.</summary>
        static float Tileable(float u, float v, System.Func<float, float, float> f)
        {
            return f(u, v) * (1 - u) * (1 - v) + f(u - 1, v) * u * (1 - v) + f(u, v - 1) * (1 - u) * v + f(u - 1, v - 1) * u * v;
        }

        static Material Create(int style, int seed, out float floorHeight, out float bayWidth)
        {
            style %= Photos6;
            var rng = new System.Random(seed * 31 + style);
            float hue = (float)rng.NextDouble();
            Color wall, glassTop, glassBottom, frame;
            switch (style)
            {
                case 0:  // mur-rideau gris-vert fumé
                    wall = new Color(0.50f, 0.52f, 0.53f); frame = new Color(0.36f, 0.37f, 0.38f);
                    glassTop = Color.Lerp(new Color(0.34f, 0.40f, 0.44f), new Color(0.36f, 0.40f, 0.38f), hue);
                    glassBottom = glassTop * 0.40f; break;
                case 1:  // bandeaux clairs
                    wall = new Color(0.74f, 0.72f, 0.68f); frame = new Color(0.58f, 0.57f, 0.54f);
                    glassTop = new Color(0.26f, 0.30f, 0.33f); glassBottom = new Color(0.08f, 0.09f, 0.11f); break;
                case 2:  // béton
                    wall = Color.Lerp(new Color(0.56f, 0.53f, 0.48f), new Color(0.50f, 0.50f, 0.49f), hue);
                    frame = wall * 0.8f; glassTop = new Color(0.24f, 0.26f, 0.29f); glassBottom = new Color(0.07f, 0.07f, 0.08f); break;
                case 3:  // verre sombre, cadres métal
                    wall = new Color(0.16f, 0.17f, 0.18f); frame = new Color(0.40f, 0.40f, 0.41f);
                    glassTop = new Color(0.18f, 0.21f, 0.24f); glassBottom = new Color(0.03f, 0.04f, 0.05f); break;
                case 4:  // maçonnerie ancienne
                    wall = Color.Lerp(new Color(0.46f, 0.38f, 0.32f), new Color(0.42f, 0.40f, 0.37f), hue);
                    frame = wall * 0.7f; glassTop = new Color(0.20f, 0.21f, 0.22f); glassBottom = new Color(0.05f, 0.05f, 0.05f); break;
                default: // pierre claire
                    wall = Color.Lerp(new Color(0.70f, 0.65f, 0.56f), new Color(0.64f, 0.62f, 0.58f), hue);
                    frame = wall * 0.75f; glassTop = new Color(0.22f, 0.23f, 0.24f); glassBottom = new Color(0.06f, 0.06f, 0.06f); break;
            }
            bool punched = style >= 4;
            // proportions (en pixels d'une tuile de 64)
            int slab = style == 1 ? 14 : style == 2 ? 12 : punched ? 14 : 5;   // nez de dalle / allège en bas
            int mullion = style == 2 ? 10 : style == 3 ? 4 : punched ? 22 : 2;  // trumeau entre fenêtres
            int sill = style == 2 || punched ? 6 : 0;
            int head = punched ? 8 : 0;                                         // linteau en haut

            var albedo = new Texture2D(Size, Size, TextureFormat.RGBA32, true);
            var gloss = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true);
            var emis = new Texture2D(Size, Size, TextureFormat.RGBA32, true);
            var pix = new Color[Size * Size];
            var gpx = new Color[Size * Size];
            var epx = new Color[Size * Size];
            float ox = seed * 3.1f, oy = seed * 1.7f;
            for (int ty = 0; ty < Size / Tile; ty++)
            for (int tx = 0; tx < Size / Tile; tx++)
            {
                // variation par fenêtre : stores, pièces éclairées ou sombres
                float shade = 0.80f + (float)rng.NextDouble() * 0.35f;
                float blind = rng.NextDouble() < 0.2 ? 0.25f + (float)rng.NextDouble() * 0.6f : 0f;
                bool lit = rng.NextDouble() < (punched ? 0.07 : 0.045);
                for (int y = 0; y < Tile; y++)
                for (int x = 0; x < Tile; x++)
                {
                    int px = tx * Tile + x, py = ty * Tile + y;
                    bool isSlab = y < slab || y >= Tile - head;
                    bool isMullion = x < mullion / 2 || x >= Tile - mullion / 2 - (mullion % 2);
                    bool isSill = !isSlab && y < slab + sill;
                    // patine : taches douces + coulures verticales qui partent des appuis
                    float blot = Mathf.PerlinNoise(ox + px * 0.035f, oy + py * 0.035f);
                    float streak = Mathf.PerlinNoise(ox + px * 0.55f, oy * 0.3f) * (1f - (y % Tile) / (float)Tile);
                    float grime = Mathf.Lerp(0.80f, 1.08f, blot) * (1f - 0.22f * streak);
                    Color c; float metal, smooth; Color e = Color.black;
                    if (isSlab || (punched && isMullion)) { c = wall * grime; metal = 0f; smooth = 0.12f; if (y == slab - 1) c *= 0.7f; }
                    else if (isMullion || isSill)
                    {
                        c = frame * grime; metal = style == 3 ? 0.7f : 0.1f; smooth = 0.3f;
                        if (isSill && y == slab + sill - 1) c *= 1.3f;          // arête éclairée de l'appui
                        if (isMullion && !punched && x == mullion / 2 - 1) c *= 1.25f;
                    }
                    else
                    {
                        float v = (y - slab - sill) / (float)(Tile - slab - sill - head);
                        c = Color.Lerp(glassBottom, glassTop, Mathf.SmoothStep(0, 1, v)) * shade;
                        if (blind > 0 && v > 1f - blind) c = Color.Lerp(c, new Color(0.70f, 0.66f, 0.58f), 0.5f);
                        if (v < 0.12f) c *= 0.7f;
                        // profondeur : ombre portée du linteau et du tableau sur la vitre en retrait
                        int fromTop = Tile - head - 1 - y, fromLeft = x - mullion / 2;
                        int depth = punched ? 7 : 3;
                        if (fromTop < depth) c *= Mathf.Lerp(0.45f, 1f, fromTop / (float)depth);
                        if (fromLeft < depth) c *= Mathf.Lerp(0.65f, 1f, fromLeft / (float)depth);
                        // reflet du ciel plus clair vers le haut de la vitre, en biais
                        c += new Color(0.05f, 0.05f, 0.055f) * Mathf.Clamp01((v + (x / (float)Tile) * 0.3f) - 0.5f);
                        metal = punched ? 0.15f : 0.35f; smooth = punched ? 0.7f : 0.9f;
                        if (lit)
                        {
                            // bureau éclairé : jaune chaud, plus clair vers le plafond
                            Color warm = new Color(1f, 0.74f, 0.40f) * (0.55f + 0.45f * v);
                            c = Color.Lerp(c, warm, 0.45f);
                            e = warm * 0.35f;
                            smooth = 0.5f;
                        }
                    }
                    c.a = 1f; e.a = 1f;
                    pix[py * Size + px] = c;
                    gpx[py * Size + px] = new Color(metal, metal, metal, smooth);
                    epx[py * Size + px] = e;
                }
            }
            albedo.SetPixels(pix); gloss.SetPixels(gpx); emis.SetPixels(epx);
            foreach (var t in new[] { albedo, gloss, emis })
            {
                t.wrapMode = TextureWrapMode.Repeat;
                t.filterMode = FilterMode.Trilinear;
                t.anisoLevel = 8;
                t.Apply(true, true);
            }
            var m = MaterialFactory.Textured(albedo, Color.white, 1f);
            if (m.HasProperty("_MetallicGlossMap"))
            {
                m.SetTexture("_MetallicGlossMap", gloss);
                m.EnableKeyword("_METALLICGLOSSMAP");
                if (m.HasProperty("_GlossMapScale")) m.SetFloat("_GlossMapScale", 1f);
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 1f);
            }
            MaterialFactory.SetEmission(m, emis, new Color(0.85f, 0.85f, 0.85f));
            floorHeight = punched ? 3.4f : 3.6f;
            bayWidth = style == 0 ? 2.4f : style == 3 ? 2.0f : punched ? 2.2f : 3.0f;
            return m;
        }

        static Material roofMat;

        /// <summary>
        /// Toit-terrasse vu d'en haut : membrane bitumée grise tachée, lés et joints, relevés clairs,
        /// quelques plaques de gravier. Plaqué à plat (BoxMeshBuilder.planarTopMeters = 16 m par tuile).
        /// </summary>
        public static Material Roof()
        {
            if (roofMat != null) return roofMat;
            const int n = 256;
            var tex = Weathered(n, new Color(0.24f, 0.23f, 0.22f), new Color(0.50f, 0.48f, 0.45f), 911, 3f, 0.22f, keepReadable: true);
            var px = tex.GetPixels();
            // grain de béton photographique (ambientCG, CC0) : 256 px pour 16 m
            var conc = MaterialFactory.PhotoDetail("Concrete046", 2.4f, n / 16f, out int cn);
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                Color c = px[y * n + x];
                if (conc != null) { Color q = conc[(y % cn) * cn + (x % cn)]; c = new Color(c.r * q.r, c.g * q.g, c.b * q.b); }
                if (y % 32 == 0 || y % 32 == 1) c *= 0.78f;                      // lés de membrane
                if (x % 64 == 0 && (y / 8) % 2 == 0) c *= 0.85f;                 // joints transversaux
                float g = Mathf.PerlinNoise(x * 0.02f + 40f, y * 0.02f + 11f);
                if (g > 0.68f) c = Color.Lerp(c, new Color(0.58f, 0.55f, 0.50f), 0.6f);   // gravier
                if (g < 0.22f) c *= 0.8f;                                         // flaques sèches, salissures
                c.a = 1f;
                px[y * n + x] = c;
            }
            tex.SetPixels(px);
            tex.Apply(true, true);
            roofMat = MaterialFactory.Textured(tex, Color.white, 0.12f);
            return roofMat;
        }

        /// <summary>
        /// Matière usée sans répétition visible : bruit fractal doux (taches) + grain fin, entre deux couleurs.
        /// scale = nombre de « taches » par tuile. Sert au béton, à la rouille, au bois.
        /// </summary>
        public static Texture2D Weathered(int size, Color a, Color b, int seed, float scale = 4f, float grain = 0.12f, bool woodGrain = false, bool keepReadable = false)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            var px = new Color[size * size];
            var rng = new System.Random(seed);
            float ox = seed * 0.73f, oy = seed * 1.31f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, v = y / (float)size;
                float f = 0f, amp = 0.55f, fr = scale;
                for (int o = 0; o < 4; o++) { f += amp * Mathf.PerlinNoise(ox + u * fr, oy + v * fr); amp *= 0.5f; fr *= 2.1f; }
                if (woodGrain)
                {
                    // fibres le long de x, avec un peu d'ondulation
                    float w = Mathf.Sin((v * 38f + Mathf.PerlinNoise(ox + u * 2f, oy + v * 6f) * 3f) * Mathf.PI);
                    f = Mathf.Lerp(f, 0.5f + 0.5f * w, 0.55f);
                }
                f += ((float)rng.NextDouble() - 0.5f) * grain;
                var c = Color.Lerp(a, b, Mathf.Clamp01(f));
                c.a = 1f;
                px[y * size + x] = c;
            }
            tex.SetPixels(px);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 8;
            tex.Apply(true, !keepReadable);
            return tex;
        }

        /// <summary>Texture douce (nuage, brume) : bruit fractal dans un disque à bord flou.</summary>
        public static Texture2D CloudTexture(int seed)
        {
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true);
            var px = new Color[n * n];
            float ox = seed * 13.7f, oy = seed * 7.3f;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = x / (float)n, v = y / (float)n;
                float dx = u - 0.5f, dy = v - 0.5f;
                float r = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                float f = 0f, amp = 0.5f, fr = 3f;
                for (int o = 0; o < 4; o++) { f += amp * Mathf.PerlinNoise(ox + u * fr, oy + v * fr); amp *= 0.5f; fr *= 2f; }
                float a = Mathf.Clamp01(1f - r) ; a = a * a * (3 - 2 * a);
                a *= Mathf.Clamp01((f - 0.25f) * 2.2f);
                float shade = 0.82f + 0.18f * (1f - v);   // dessous un peu plus gris
                px[y * n + x] = new Color(shade, shade, shade * 1.02f, a);
            }
            tex.SetPixels(px);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply(true, true);
            return tex;
        }

        /// <summary>Rayon de soleil : dégradé le long du faisceau, bords adoucis.</summary>
        public static Texture2D ShaftTexture()
        {
            const int w = 32, h = 128;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = x / (w - 1f), v = y / (h - 1f);
                float edge = Mathf.Sin(u * Mathf.PI); edge *= edge;
                float along = Mathf.Sin(v * Mathf.PI) * (0.6f + 0.4f * (1f - v));
                float a = edge * along;
                tex.SetPixel(x, y, new Color(a, a * 0.97f, a * 0.9f, a));
            }
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply(true, true);
            return tex;
        }

        public static Material Particle(Texture2D tex, bool additive, Color tint)
        {
            Shader s = Shader.Find(additive ? "Legacy Shaders/Particles/Additive" : "Legacy Shaders/Particles/Alpha Blended");
            if (s == null) s = Shader.Find(additive ? "Mobile/Particles/Additive" : "Mobile/Particles/Alpha Blended");
            var m = new Material(s) { mainTexture = tex };
            if (m.HasProperty("_TintColor")) m.SetColor("_TintColor", tint);
            m.renderQueue = 3000;
            return m;
        }
    }
}
