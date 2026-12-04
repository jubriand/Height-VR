using UnityEngine;

namespace VRStudy
{
    /// <summary>
    /// Crée des matériaux compatibles URP ou Built-in sans aucun asset externe.
    /// Si "templateMaterial" est fourni (un matériau Lit de ton projet), il sert de base :
    /// c'est le plus sûr pour un build Quest, car Shader.Find ne trouve que les shaders inclus dans le build.
    /// </summary>
    public static class MaterialFactory
    {
        public static Material Template;

        static Shader FindLit()
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (s == null) s = Shader.Find("Standard");
            if (s == null) s = Shader.Find("Diffuse");
            return s;
        }

        public static Material Lit(Color color, float smoothness = 0.2f, float metallic = 0f)
        {
            Material m = Template != null ? new Material(Template) : new Material(FindLit());
            SetColor(m, color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            m.enableInstancing = true;
            return m;
        }

        public static Material Textured(Texture2D tex, Color tint, float smoothness = 0.2f)
        {
            Material m = Lit(tint, smoothness);
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            return m;
        }

        public static void SetColor(Material m, Color c)
        {
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        public static void SetEmission(Material m, Texture2D tex, Color c)
        {
            if (!m.HasProperty("_EmissionColor")) return;
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            m.SetColor("_EmissionColor", c);
            if (tex != null && m.HasProperty("_EmissionMap")) m.SetTexture("_EmissionMap", tex);
        }

        /// <summary>Texture de façade : grille de fenêtres (une tuile = un étage x une travée).</summary>
        public static Texture2D FacadeTexture(Color wall, Color glass, Color frame, bool litWindows, int seed)
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            var rng = new System.Random(seed);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // tuile 16x16 px = 1 fenêtre ; 4x4 fenêtres par texture
                int lx = x % 16, ly = y % 16;
                bool isGlass = lx >= 3 && lx <= 12 && ly >= 4 && ly <= 13;
                bool isFrame = !isGlass && lx >= 2 && lx <= 13 && ly >= 3 && ly <= 14;
                Color c = isGlass ? glass : (isFrame ? frame : wall);
                tex.SetPixel(x, y, c);
            }
            if (litWindows)
            {
                // quelques fenêtres éclairées pour la carte d'émission
                for (int wy = 0; wy < 4; wy++)
                for (int wx = 0; wx < 4; wx++)
                {
                    if (rng.NextDouble() > 0.3) continue;
                    for (int y = wy * 16 + 4; y <= wy * 16 + 13; y++)
                    for (int x = wx * 16 + 3; x <= wx * 16 + 12; x++)
                        tex.SetPixel(x, y, new Color(1f, 0.9f, 0.7f));
                }
            }
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 4;
            tex.Apply(true);
            return tex;
        }

        /// <summary>
        /// Texture du sol, une tuile = un îlot (100 m) + la moitié des rues autour (512 px, ~0,2 m/px) :
        /// asphalte patiné (traces de roues, rapiéçages), double ligne jaune au centre, pointillés blancs,
        /// passages piétons et lignes d'arrêt aux carrefours, trottoirs en dalles avec bordure, cour intérieure.
        /// </summary>
        public static Texture2D GroundTexture(int seed)
        {
            const int size = 512;
            const int road = 51, walk = 66;             // demi-chaussée 10 m, trottoir 3 m
            var px = new Color[size * size];
            var rng = new System.Random(seed);
            float ox = seed * 0.37f, oy = seed * 0.71f;
            Color asphalt = new Color(0.15f, 0.15f, 0.16f);
            Color sidewalk = new Color(0.58f, 0.55f, 0.50f);   // dalles calcaires, chaudes
            Color curb = new Color(0.70f, 0.68f, 0.63f);
            Color yard = new Color(0.36f, 0.35f, 0.33f);
            Color white = new Color(0.88f, 0.88f, 0.84f);
            Color yellow = new Color(0.86f, 0.66f, 0.12f);
            // photos (ambientCG, CC0) ramenées à l'échelle du sol (5,12 px/m) et normalisées (moyenne = 1)
            var asphaltPh = PhotoDetail("Asphalt033", 2.5f, size / 100f, out int asphaltN);
            var pavingPh = PhotoDetail("PavingStones128", 3.5f, size / 100f, out int pavingN);
            var concretePh = PhotoDetail("Concrete046", 2.4f, size / 100f, out int concreteN);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int dx = Mathf.Min(x, size - 1 - x);    // distance à l'axe de la rue verticale
                int dy = Mathf.Min(y, size - 1 - y);    // distance à l'axe de la rue horizontale
                bool vRoad = dx < road, hRoad = dy < road;
                bool cross = vRoad && hRoad;
                float u = x / (float)size, v = y / (float)size;
                float fbm = 0.5f * Mathf.PerlinNoise(ox + u * 9f, oy + v * 9f) + 0.3f * Mathf.PerlinNoise(ox + u * 31f, oy + v * 31f)
                          + 0.2f * Mathf.PerlinNoise(ox + u * 97f, oy + v * 97f);
                float grain = ((float)rng.NextDouble() - 0.5f) * 0.05f;
                Color c;
                if (vRoad || hRoad)
                {
                    c = asphalt * (0.82f + 0.36f * fbm);
                    // usure des voies (traces de roues plus sombres)
                    int lane = vRoad && !hRoad ? dx : (hRoad && !vRoad ? dy : -1);
                    if (lane >= 0 && ((lane > 10 && lane < 16) || (lane > 34 && lane < 41))) c *= 0.85f;
                    // rapiéçages rectangulaires
                    if (Mathf.PerlinNoise(ox * 2f + u * 14f, oy * 2f + v * 14f) > 0.72f) c *= 1.12f;
                    if (!cross)
                    {
                        int along = vRoad ? y : x;
                        // double ligne jaune au centre (la tuile voisine fournit la seconde)
                        if (lane >= 1 && lane <= 2) c = Color.Lerp(c, yellow, 0.85f);
                        // séparation des voies en pointillés
                        if (lane >= 25 && lane <= 26 && (along / 18) % 2 == 0) c = Color.Lerp(c, white, 0.8f);
                        // passage piéton à la sortie du carrefour, puis ligne d'arrêt
                        int fromX = vRoad ? dy : dx;       // distance au carrefour le long de la rue
                        if (fromX >= road + 3 && fromX < road + 19 && (lane / 4) % 2 == 0 && lane > 2) c = Color.Lerp(c, white, 0.85f);
                        if (fromX >= road + 22 && fromX < road + 24 && lane > 2) c = Color.Lerp(c, white, 0.8f);
                    }
                }
                else
                {
                    int d = Mathf.Min(dx, dy);
                    if (d < road + 2) c = curb * (0.9f + 0.15f * fbm);                 // bordure
                    else if (d < walk)
                    {
                        c = sidewalk * (0.88f + 0.22f * fbm);                           // dalles 1 x 1 m
                        if (x % 5 == 0 || y % 5 == 0) c *= 0.86f;
                    }
                    else
                    {
                        c = yard * (0.8f + 0.4f * fbm);                                // cour, parkings, toits bas
                        if (Mathf.PerlinNoise(ox + u * 5f, oy + v * 5f) > 0.66f) c = Color.Lerp(c, new Color(0.19f, 0.33f, 0.13f), 0.75f);   // pelouses, cours plantées
                    }
                }
                // grain photographique (asphalte, dalles, béton) pour le réalisme de près
                Color[] ph; int pn;
                if (vRoad || hRoad) { ph = asphaltPh; pn = asphaltN; }
                else if (Mathf.Min(dx, dy) < walk) { ph = pavingPh; pn = pavingN; }
                else { ph = concretePh; pn = concreteN; }
                if (ph != null) { Color q = ph[(y % pn) * pn + (x % pn)]; c = new Color(c.r * q.r, c.g * q.g, c.b * q.b); }
                c += new Color(grain, grain, grain);
                c.a = 1f;
                px[y * size + x] = c;
            }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            tex.SetPixels(px);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 8;
            tex.Apply(true, true);
            return tex;
        }
        /// <summary>Photo lisible (Resources/VRStudy/Photo/&lt;id&gt;.bytes), ou null.</summary>
        public static Texture2D LoadPhoto(string id)
        {
            var ta = Resources.Load<TextAsset>("VRStudy/Photo/" + id);
            if (ta == null) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            return t.LoadImage(ta.bytes, false) ? t : null;
        }

        /// <summary>
        /// Photo rééchantillonnée pour une tuile de « meters » m à « pxPerMeter », normalisée pour que sa couleur
        /// moyenne vaille 1 (elle module la couleur existante sans l'assombrir). n = côté en pixels.
        /// </summary>
        public static Color[] PhotoDetail(string id, float meters, float pxPerMeter, out int n)
        {
            n = Mathf.Max(4, Mathf.RoundToInt(meters * pxPerMeter));
            var t = LoadPhoto(id);
            if (t == null) return null;
            int mip = Mathf.Clamp(Mathf.FloorToInt(Mathf.Log(t.width / (float)n, 2f)), 0, t.mipmapCount - 1);
            var o = new Color[n * n];
            Color sum = Color.black;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                Color c = t.GetPixelBilinear((x + 0.5f) / n, (y + 0.5f) / n, mip);
                o[y * n + x] = c; sum += c;
            }
            sum /= n * n;
            for (int i = 0; i < o.Length; i++)
                o[i] = new Color(o[i].r / Mathf.Max(sum.r, 0.02f), o[i].g / Mathf.Max(sum.g, 0.02f), o[i].b / Mathf.Max(sum.b, 0.02f), 1f);
            if (Application.isPlaying) Object.Destroy(t); else Object.DestroyImmediate(t);
            return o;
        }

        public static Texture2D Noise(int size, Color a, Color b, int seed)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            var rng = new System.Random(seed);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                tex.SetPixel(x, y, Color.Lerp(a, b, (float)rng.NextDouble()));
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.Apply(true);
            return tex;
        }
    }
}
