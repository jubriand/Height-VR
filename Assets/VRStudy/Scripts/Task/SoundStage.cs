using UnityEngine;

namespace VRStudy
{
    /// <summary>
    /// Repère de la scène pour le son du stimulus. L'origine est la position nominale de la tête d'une personne
    /// assise bien droite sur la chaise ; l'axe 0° va de la chaise vers l'écran. La source ne dépend donc ni de
    /// l'orientation ni de la position du casque : si le participant tourne la tête, le son reste à sa place
    /// dans le décor (et le HRTF suit).
    ///   devant   : cône centré sur 0°, derrière l'écran ;
    ///   derrière : cône symétrique (miroir avant / arrière), derrière la chaise.
    /// Azimut positif = vers la droite de la chaise, dans les deux cas.
    /// </summary>
    public static class SoundStage
    {
        public static Transform Origin { get; private set; }

        /// <param name="worldRoot">racine du décor, déplacée et orientée par le recentrage</param>
        /// <param name="headLocal">position nominale de la tête dans ce repère</param>
        public static void Attach(Transform worldRoot, Vector3 headLocal)
        {
            if (Origin != null) Object.Destroy(Origin.gameObject);
            Origin = new GameObject("SoundOrigin").transform;
            Origin.SetParent(worldRoot, false);
            Origin.localPosition = headLocal;
        }

        /// <summary>Direction dans le repère de la chaise (x à droite, z vers l'écran).</summary>
        public static Vector3 LocalDirection(bool back, float azimuthDeg)
        {
            float a = azimuthDeg * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(a), 0f, (back ? -1f : 1f) * Mathf.Cos(a));
        }

        /// <summary>Position de la source dans le monde.</summary>
        public static Vector3 Position(bool back, float azimuthDeg, float distance)
        {
            Vector3 d = LocalDirection(back, azimuthDeg) * distance;
            if (Origin != null) return Origin.position + Origin.rotation * d;
            Debug.LogError("[VRStudy] SoundStage : repère de la scène absent, source placée à partir de l'origine du monde.");
            return new Vector3(0f, 1.2f, 0f) + d;
        }

        /// <summary>Azimut de la source par rapport au regard à cet instant (0 = devant, + = droite, ±180 = derrière).</summary>
        public static float HeadAzimuth(Vector3 source)
        {
            var cam = Camera.main;
            if (cam == null) return 0f;
            Vector3 fwd = cam.transform.forward, to = source - cam.transform.position;
            fwd.y = 0f; to.y = 0f;
            return Vector3.SignedAngle(fwd, to, Vector3.up);
        }
    }
}
