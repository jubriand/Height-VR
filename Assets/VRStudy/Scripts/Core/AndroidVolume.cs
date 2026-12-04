using UnityEngine;

namespace VRStudy
{
    /// <summary>
    /// Volume « média » du système Android du Quest (STREAM_MUSIC). Le niveau au casque dépend de
    /// ce volume : l'application le met au maximum au démarrage d'une session et l'enregistre à chaque
    /// stimulus, pour que la calibration à 90 dB(A) reste valable d'une passation à l'autre.
    /// Ne rien faire dans l'éditeur ou en Link (le volume est alors celui de Windows).
    /// </summary>
    public static class AndroidVolume
    {
        const int StreamMusic = 3;

        public static bool TryGet(out int current, out int max)
        {
            current = max = -1;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var am = AudioManager())
                {
                    current = am.Call<int>("getStreamVolume", StreamMusic);
                    max = am.Call<int>("getStreamMaxVolume", StreamMusic);
                    return true;
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[VRStudy] Volume Android illisible : " + e.Message); }
#endif
            return false;
        }

        /// <summary>Met le volume média au maximum. Renvoie true si le volume lu ensuite est bien le maximum.</summary>
        public static bool SetMax()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var am = AudioManager())
                {
                    int max = am.Call<int>("getStreamMaxVolume", StreamMusic);
                    am.Call("setStreamVolume", StreamMusic, max, 0);
                    return am.Call<int>("getStreamVolume", StreamMusic) == max;
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[VRStudy] Volume Android non modifiable : " + e.Message); }
#endif
            return false;
        }

        /// <summary>"12/15", ou "n/a" hors Android.</summary>
        public static string Describe() => TryGet(out int c, out int m) ? $"{c}/{m}" : "n/a";

#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject AudioManager()
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                return activity.Call<AndroidJavaObject>("getSystemService", "audio");
        }
#endif
    }
}
