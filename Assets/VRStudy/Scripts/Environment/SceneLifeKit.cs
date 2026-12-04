using UnityEngine;

namespace VRStudy
{
    /// <summary>Petits outils partagés par la grue et les laveurs de vitres (cubes sans collider, ombres portées).</summary>
    public static class SceneLifeKit
    {
        public static Transform Box(string name, Transform parent, Vector3 localPos, Vector3 size, Material mat,
                                    Quaternion? localRot = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Kill(go.GetComponent<Collider>());
            var t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            t.localRotation = localRot ?? Quaternion.identity;
            t.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            r.receiveShadows = true;
            return t;
        }

        public static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
        }

        public static Transform Node(string name, Transform parent, Vector3 localPos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            return t;
        }

        /// <summary>Treillis simplifié : 4 membrures + diagonales en zigzag sur deux faces, le long de l'axe local +Y.</summary>
        public static void LatticeY(Transform parent, Vector3 basePos, float side, float length, float bar, Material mat)
        {
            float h = side / 2f;
            for (int i = 0; i < 4; i++)
            {
                float x = (i % 2 == 0 ? -h : h), z = (i < 2 ? -h : h);
                Box("Chord", parent, basePos + new Vector3(x, length / 2f, z), new Vector3(bar, length, bar), mat);
            }
            int n = Mathf.Max(1, Mathf.RoundToInt(length / side));
            float step = length / n;
            float diag = Mathf.Sqrt(side * side + step * step);
            float ang = Mathf.Atan2(side, step) * Mathf.Rad2Deg;
            for (int k = 0; k < n; k++)
            {
                float y = basePos.y + step * (k + 0.5f);
                float sgn = (k % 2 == 0) ? 1f : -1f;
                // faces avant et arrière (plan XY), puis gauche et droite (plan ZY)
                Box("Diag", parent, new Vector3(basePos.x, y, basePos.z - h), new Vector3(bar * 0.7f, diag, bar * 0.7f), mat, Quaternion.Euler(0, 0, sgn * ang));
                Box("Diag", parent, new Vector3(basePos.x, y, basePos.z + h), new Vector3(bar * 0.7f, diag, bar * 0.7f), mat, Quaternion.Euler(0, 0, -sgn * ang));
                Box("Diag", parent, new Vector3(basePos.x - h, y, basePos.z), new Vector3(bar * 0.7f, diag, bar * 0.7f), mat, Quaternion.Euler(sgn * ang, 0, 0));
                Box("Diag", parent, new Vector3(basePos.x + h, y, basePos.z), new Vector3(bar * 0.7f, diag, bar * 0.7f), mat, Quaternion.Euler(-sgn * ang, 0, 0));
            }
        }

        /// <summary>Câble tendu entre deux points (mis à jour chaque image par les animateurs).</summary>
        public static void StretchCable(Transform cable, Vector3 worldA, Vector3 worldB, float thickness)
        {
            Vector3 d = worldB - worldA;
            cable.position = (worldA + worldB) / 2f;
            cable.up = d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.up;
            Vector3 parentScale = cable.parent != null ? cable.parent.lossyScale : Vector3.one;
            cable.localScale = new Vector3(thickness / parentScale.x, d.magnitude / parentScale.y, thickness / parentScale.z);
        }

        /// <summary>Courbe douce 0→1 (départ et arrêt sans à-coup, comme un treuil réel).</summary>
        public static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
    }
}
