using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_STANDALONE_WIN
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
#endif

namespace VRStudy
{
    /// <summary>
    /// La chaise vibrante, vue comme une entité Unity : un objet « VibrationChair » qui possède sa propre
    /// sortie audio sur le PC (2e périphérique, jamais celui par défaut) et joue la vibration à un instant
    /// précis de StudyClock, à l'échantillon près. Le son du casque, lui, part du périphérique par défaut
    /// (le casque Quest via Link).
    ///
    /// Sortie : WASAPI exclusif (NAudio, Assets/Plugins/NAudio), repli en mode partagé.
    /// N'existe que dans les builds Windows (et l'éditeur réglé sur Windows) ; ailleurs IsReady = false.
    /// </summary>
    public class VibrationChair : MonoBehaviour
    {
        public enum ChannelMode { MonoSurToutesLesVoies, GaucheSeulement }

        [Tooltip("Partie du nom Windows du périphérique de la chaise (ex. \"Realtek\", \"USB\"). La console liste les sorties au démarrage.")]
        public string deviceNameContains = "Realtek";
        public bool exclusive = true;
        public int bufferMs = 10;
        public ChannelMode channelMode = ChannelMode.MonoSurToutesLesVoies;
        [Range(0f, 2f)] public float gain = 1f;

        public bool IsReady { get; private set; }
        public string DeviceName { get; private set; } = "none";
        public string DefaultDeviceName { get; private set; } = "";
        public string Mode { get; private set; } = "none";

        /// <summary>(id, instant programmé, instant réel estimé, retard ms), sur le thread principal.</summary>
        public event Action<int, double, double, double> OnStarted;

        readonly Dictionary<AudioClip, float[]> cache = new Dictionary<AudioClip, float[]>();

#if UNITY_STANDALONE_WIN
        ScheduledMixer mixer;
        WasapiOut output;

        public void Open(string nameContains, bool useExclusive, int bufMs)
        {
            deviceNameContains = nameContains; exclusive = useExclusive; bufferMs = bufMs;
            Close();
            try
            {
                var en = new MMDeviceEnumerator();
                try { DefaultDeviceName = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia).FriendlyName; } catch { }
                Debug.Log($"[VRStudy] Sortie Windows par défaut (= son du casque via Link) : {DefaultDeviceName}");
                MMDevice chosen = null;
                foreach (var d in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                {
                    Debug.Log($"[VRStudy]   sortie disponible : {d.FriendlyName}");
                    if (chosen == null && d.FriendlyName.IndexOf(deviceNameContains, StringComparison.OrdinalIgnoreCase) >= 0) chosen = d;
                }
                if (chosen == null) { Debug.LogError($"[VRStudy] Chaise : aucune sortie ne contient « {deviceNameContains} »."); return; }
                if (chosen.FriendlyName == DefaultDeviceName)
                    Debug.LogError("[VRStudy] Chaise : sa sortie est aussi la sortie par défaut. Mets le casque Link (Oculus Virtual Audio Device) par défaut dans Windows.");
                if (DefaultDeviceName.IndexOf("Oculus", StringComparison.OrdinalIgnoreCase) < 0 && DefaultDeviceName.IndexOf("Meta", StringComparison.OrdinalIgnoreCase) < 0)
                    Debug.LogWarning("[VRStudy] La sortie par défaut ne semble pas être le casque Link : Unity enverra le son du casque ailleurs.");

                DeviceName = chosen.FriendlyName;
                var mix = chosen.AudioClient.MixFormat;
                int sr = mix.SampleRate, ch = Math.Max(2, mix.Channels);
                mixer = new ScheduledMixer(sr, ch);
                if (!(exclusive && TryExclusive(chosen, sr, ch)))
                {
                    output = new WasapiOut(chosen, AudioClientShareMode.Shared, true, bufferMs);
                    output.Init(mixer);
                    Mode = $"partagé {sr} Hz {ch} voies {bufferMs} ms";
                }
                output.Play();      // flux continu (silence) : aucun délai de démarrage au stimulus
                IsReady = true;
                Debug.Log($"[VRStudy] Chaise ouverte sur « {DeviceName} » ({Mode}).");
            }
            catch (Exception e) { Debug.LogError("[VRStudy] Chaise : " + e.Message); IsReady = false; }
        }

        bool TryExclusive(MMDevice dev, int sr, int ch)
        {
            foreach (int bits in new[] { 24, 16 })
            {
                var fmt = new WaveFormat(sr, bits, ch);
                if (!dev.AudioClient.IsFormatSupported(AudioClientShareMode.Exclusive, fmt)) continue;
                try
                {
                    output = new WasapiOut(dev, AudioClientShareMode.Exclusive, true, bufferMs);
                    IWaveProvider p = bits == 24 ? (IWaveProvider)new SampleToWaveProvider24(mixer) : new SampleToWaveProvider16(mixer);
                    output.Init(p);
                    Mode = $"exclusif {sr} Hz {bits} bits {ch} voies {bufferMs} ms";
                    return true;
                }
                catch (Exception e) { Debug.LogWarning($"[VRStudy] Chaise : exclusif {bits} bits refusé ({e.Message})."); output?.Dispose(); output = null; }
            }
            Debug.LogWarning("[VRStudy] Chaise : mode exclusif impossible, mode partagé (latence plus élevée : recalibrer).");
            return false;
        }

        /// <summary>Programme le clip pour l'instant startTime (StudyClock.Seconds). Renvoie un identifiant, -1 si indisponible.</summary>
        public int Schedule(AudioClip clip, double startTime) => IsReady && clip != null ? mixer.Schedule(Render(clip), startTime) : -1;

        float[] Render(AudioClip clip)
        {
            if (cache.TryGetValue(clip, out var cached)) return cached;
            if (clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
            int inCh = clip.channels, inFrames = clip.samples;
            var src = new float[inFrames * inCh];
            if (!clip.GetData(src, 0)) Debug.LogError($"[VRStudy] Chaise : impossible de lire {clip.name} (Load Type = Decompress On Load).");
            int outCh = mixer.WaveFormat.Channels, sr = mixer.WaveFormat.SampleRate;
            double ratio = clip.frequency / (double)sr;
            int outFrames = (int)Math.Ceiling(inFrames / ratio);
            var dst = new float[outFrames * outCh];
            for (int f = 0; f < outFrames; f++)
            {
                double x = f * ratio; int i0 = Math.Min((int)x, inFrames - 1), i1 = Math.Min(i0 + 1, inFrames - 1); float a = (float)(x - i0);
                float mono = 0f;
                for (int c = 0; c < inCh; c++) mono += src[i0 * inCh + c] * (1 - a) + src[i1 * inCh + c] * a;
                mono = mono / inCh * gain;
                if (channelMode == ChannelMode.GaucheSeulement) dst[f * outCh] = mono;
                else for (int c = 0; c < outCh; c++) dst[f * outCh + c] = mono;
            }
            cache[clip] = dst;
            return dst;
        }

        void Update()
        {
            if (mixer == null) return;
            while (mixer.Started.TryDequeue(out var e))
            {
                if (e.LateMs > 0.5) Debug.LogWarning($"[VRStudy] Chaise : vibration {e.Id} partie avec {e.LateMs:F1} ms de retard (augmenter Pc Sync Lead Ms).");
                OnStarted?.Invoke(e.Id, e.Scheduled, e.Actual, e.LateMs);
            }
        }

        void Close()
        {
            IsReady = false;
            try { output?.Stop(); output?.Dispose(); } catch { }
            output = null;
        }

        void OnDestroy() => Close();
#else
        public void Open(string nameContains, bool useExclusive, int bufMs)
        {
            Debug.LogWarning("[VRStudy] Chaise vibrante PC : disponible seulement dans un build Windows (Quest Link).");
        }
        public int Schedule(AudioClip clip, double startTime) => -1;
#endif
    }
}
