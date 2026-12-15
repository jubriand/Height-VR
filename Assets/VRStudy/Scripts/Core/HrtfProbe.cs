using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace VRStudy
{
    /// <summary>
    /// Outil de vérification (éditeur, menu VR Study > Vérifier le HRTF) : joue le bruit blanc à 1,5 m dans
    /// plusieurs directions, avec puis sans spatialiseur, et enregistre ce que reçoit l'auditeur (sortie du mixeur,
    /// après le HRTF) par OnAudioFilterRead. N'est pas utilisé pendant l'expérience.
    /// </summary>
    public class HrtfProbe : MonoBehaviour
    {
        public static bool Done { get; private set; }
        public static float[] Recording { get; private set; }
        public static int Channels { get; private set; }
        public static int Rate { get; private set; }
        public static string Csv { get; private set; }

        public (float az, bool spat)[] cases =
        {
            (0, true), (180, true), (90, true), (-90, true), (30, true), (150, true), (-30, true), (-150, true),
            (0, false), (180, false), (90, false),
        };
        public float slot = 1.6f, distance = 1.5f;

        AudioSource src;
        AudioClip clip;
        readonly List<float> rec = new List<float>();
        readonly object lk = new object();
        volatile int recordedFrames;
        int idx = -1, ch = 2;
        double slotStart;
        float voices = -1;
        readonly StringBuilder csv = new StringBuilder("index,azimuth_deg,spatialize,start_s,voices_while_playing,spatializer\n");

        void Start()
        {
            Done = false;
            gameObject.AddComponent<AudioListener>();
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var go = new GameObject("HrtfProbeSource");
            src = go.AddComponent<AudioSource>();
            src.playOnAwake = false; src.spatialBlend = 1f; src.dopplerLevel = 0f;
            src.rolloffMode = AudioRolloffMode.Linear; src.minDistance = 1f; src.maxDistance = 30f;
            clip = StimulusAudio.Scaled(0f, out _);
            Rate = AudioSettings.outputSampleRate;
            Debug.Log($"[HrtfProbe] {Rate} Hz, {AudioSettings.speakerMode}, spatialiseur '{AudioSettings.GetSpatializerPluginName()}', clip {(clip != null ? clip.name : "absent")}");
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            ch = channels;
            lock (lk) rec.AddRange(data);
            recordedFrames += data.Length / channels;
        }

        void Update()
        {
            if (Done || clip == null) return;
            double t = recordedFrames / (double)Mathf.Max(Rate, 1);
            if (idx >= 0 && src.isPlaying && voices < 0) voices = src.GetSpatializerFloat(8, out float v) ? v : -2f;
            if (idx < 0 && t < 0.3) return;   // laisser démarrer la sortie audio
            if (idx >= 0 && t - slotStart < slot) return;
            if (idx >= 0) csv.Append($"{F(voices)},{AudioSettings.GetSpatializerPluginName()}\n");
            idx++;
            if (idx >= cases.Length)
            {
                lock (lk) Recording = rec.ToArray();
                Channels = ch;
                Csv = csv.ToString();
                Done = true;
                Debug.Log($"[HrtfProbe] terminé : {Recording.Length / Mathf.Max(ch, 1)} échantillons");
#if UNITY_EDITOR
                // copie de secours écrite directement (au cas où l'éditeur ne reprend pas la main)
                try
                {
                    string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../Logs"));
                    System.IO.Directory.CreateDirectory(dir);
                    System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "hrtf_check_probe.csv"), Csv);
                    using (var w = new System.IO.BinaryWriter(System.IO.File.Create(System.IO.Path.Combine(dir, "hrtf_check_probe.wav"))))
                    {
                        int bytes = Recording.Length * 2;
                        w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                        w.Write(16); w.Write((short)1); w.Write((short)ch); w.Write(Rate); w.Write(Rate * ch * 2); w.Write((short)(ch * 2)); w.Write((short)16);
                        w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
                        foreach (float s in Recording) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(s * 32767f), -32768, 32767));
                    }
                }
                catch (System.Exception e) { Debug.LogWarning("[HrtfProbe] " + e.Message); }
#endif
                return;
            }
            var c = cases[idx];
            float a = c.az * Mathf.Deg2Rad;
            src.transform.position = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * distance;
            src.spatialize = c.spat;
            src.Stop();
            src.clip = clip;
            src.Play();
            slotStart = t;
            voices = -1;
            csv.Append($"{idx},{F(c.az)},{(c.spat ? 1 : 0)},{F((float)t)},");
        }

        static string F(float v) => v.ToString("0.####", CultureInfo.InvariantCulture);
    }
}
