using UnityEngine;

namespace VRStudy
{
    /// <summary>
    /// Affichage sur l'écran virtuel du bureau. Utilise TextMesh (aucune dépendance TextMeshPro / UI)
    /// et ajuste automatiquement la taille du texte à la surface de l'écran.
    /// </summary>
    public class TaskDisplay : MonoBehaviour
    {
        public Vector2 screenSize = new Vector2(0.62f, 0.38f);
        TextMesh main, footer;
        ControllerHints hints;
        MeshRenderer mainR, footerR;

        public void Init(Transform anchor, Vector2 size)
        {
            screenSize = size;
            transform.SetParent(anchor, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            Font f = LoadFont();
            main = MakeText("Main", f, out mainR);
            footer = MakeText("Footer", f, out footerR);
            footer.transform.localPosition = new Vector3(0, -screenSize.y * 0.40f, -0.001f);
            footer.color = new Color(0.6f, 0.6f, 0.65f);
            hints = new GameObject("ControllerHints").AddComponent<ControllerHints>();
            hints.Init(anchor, size);
        }

        /// <summary>Manettes affichées à côté de l'écran, boutons utiles en surbrillance. Sans argument : masque.</summary>
        public void Hints(params ControllerHints.Hint[] h)
        {
            if (hints != null) hints.Show(h);
        }

        void OnDestroy() { if (hints != null) Destroy(hints.gameObject); }

        static Font LoadFont()
        {
            Font f = null;
            try { f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
            if (f == null) { try { f = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { } }
            return f;
        }

        TextMesh MakeText(string name, Font f, out MeshRenderer r)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0, 0, -0.001f);
            var tm = go.AddComponent<TextMesh>();
            tm.font = f;
            tm.fontSize = 96;
            tm.characterSize = 0.01f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.richText = true;
            tm.color = Color.white;
            r = go.GetComponent<MeshRenderer>();
            if (f != null) r.sharedMaterial = f.material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return tm;
        }

        /// <summary>heightFraction : hauteur max du texte en fraction de la hauteur d'écran.</summary>
        public void Show(string text, float heightFraction = 0.35f, string foot = "")
        {
            Fit(main, mainR, text, screenSize.x * 0.9f, screenSize.y * heightFraction);
            Fit(footer, footerR, foot, screenSize.x * 0.9f, screenSize.y * 0.08f);
        }

        public void Clear() => Show("", 0.1f, "");

        void Fit(TextMesh tm, MeshRenderer r, string text, float maxW, float maxH)
        {
            tm.text = text;
            if (string.IsNullOrEmpty(text)) return;
            tm.characterSize = 0.01f;
            // 1) mesure par les glyphes (TextMesh : 1 pixel de police = characterSize / 10 unité)
            Vector2 px = MeasurePixels(tm.font, StripTags(text), tm.fontSize);
            Vector3 size = new Vector3(px.x * 0.001f, px.y * 0.001f, 0);
            // 2) si le mesh est déjà généré, sa boîte est plus exacte
            Vector3 b = r.localBounds.size;
            if (b.x > 1e-5f && b.y > 1e-5f && Mathf.Abs(b.x / Mathf.Max(size.x, 1e-5f) - 1f) < 0.5f) size = b;
            if (size.x < 1e-5f || size.y < 1e-5f) return;
            float k = Mathf.Min(maxW / size.x, maxH / size.y);
            tm.characterSize = 0.01f * k;
        }

        static Vector2 MeasurePixels(Font f, string text, int fontSize)
        {
            if (f == null) return Vector2.zero;
            f.RequestCharactersInTexture(text, fontSize);
            float maxW = 0, w = 0; int lines = 1;
            foreach (char c in text)
            {
                if (c == '\n') { maxW = Mathf.Max(maxW, w); w = 0; lines++; continue; }
                if (f.GetCharacterInfo(c, out CharacterInfo ci, fontSize)) w += ci.advance;
                else w += fontSize * 0.5f;
            }
            maxW = Mathf.Max(maxW, w);
            return new Vector2(maxW, lines * fontSize * 1.15f);
        }

        static string StripTags(string s) => System.Text.RegularExpressions.Regex.Replace(s, "<[^>]+>", "");
    }
}
