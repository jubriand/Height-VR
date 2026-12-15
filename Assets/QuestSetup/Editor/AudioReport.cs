#if UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Rapport sur le son, sans casque :
///  1) analyse de l'enregistrement de HrtfCheck (logs/hrtf_check.wav) : niveau par oreille en tiers d'octave
///     pour chaque direction, différence devant / derrière (HRTF actif ou non) ;
///  2) niveaux RMS de l'ancienne ambiance (CityAmbience) et de la nouvelle (CityAmbienceSoft), comparés au bruit blanc ;
///  3) écrit des WAV à écouter : ambiance_ancienne.wav, ambiance_discrete.wav, stimulus_devant/derriere(_indice).wav.
///   Unity.exe -batchmode -quit -projectPath ... -executeMethod AudioReport.Run
/// </summary>
public static class AudioReport
{
    static string Dir => Path.GetFullPath("Logs");
    static string F(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);

    [MenuItem("VR Study/Rapport son (HRTF, ambiance)")]
    public static void Run()
    {
        var sb = new StringBuilder();
        HrtfPart(sb);
        AmbiencePart(sb);
        File.WriteAllText(Path.Combine(Dir, "audio_report.txt"), sb.ToString(), Encoding.UTF8);
        Debug.Log("[AudioReport]\n" + sb);
    }

    static readonly double[] Centers = { 250, 500, 1000, 2000, 3150, 4000, 5000, 6300, 8000, 10000, 12500 };

    static void HrtfPart(StringBuilder sb)
    {
        string wav = Path.Combine(Dir, "hrtf_check.wav"), csv = Path.Combine(Dir, "hrtf_check.csv");
        if (!File.Exists(wav)) { sb.AppendLine("hrtf_check.wav absent : lancer HrtfCheck.Run d'abord"); return; }
        ReadWav(wav, out float[] d, out int ch, out int fs);
        var lines = File.ReadAllLines(csv).Skip(1).Where(l => l.Split(',').Length >= 6).ToList();
        sb.AppendLine($"== HRTF : {lines.Count} segments, {fs} Hz, {ch} canaux, spatialiseur {lines.FirstOrDefault()?.Split(',')[5]}");
        sb.AppendLine("az  spat  voix | L dB  R dB  ILD | bandes (moyenne L+R, dB) " + string.Join(" ", Centers.Select(c => c >= 1000 ? F(c / 1000) + "k" : F(c))));
        var spectra = new Dictionary<string, double[]>();
        foreach (var l in lines)
        {
            var p = l.Split(',');
            float az = float.Parse(p[1], CultureInfo.InvariantCulture), start = float.Parse(p[3], CultureInfo.InvariantCulture);
            int s0 = (int)((start + 0.1f) * fs), s1 = (int)((start + 0.9f) * fs);
            var L = new List<float>(); var R = new List<float>();
            for (int i = s0; i < s1 && (i * ch + ch - 1) < d.Length; i++) { L.Add(d[i * ch]); R.Add(d[i * ch + (ch - 1)]); }
            double rl = Db(L), rr = Db(R);
            var bl = Bands(L.ToArray(), fs); var br = Bands(R.ToArray(), fs);
            var avg = bl.Zip(br, (a, b) => 10 * System.Math.Log10((System.Math.Pow(10, a / 10) + System.Math.Pow(10, b / 10)) / 2)).ToArray();
            spectra[p[1] + "_" + p[2]] = avg;
            sb.AppendLine($"{p[1],4} {p[2],3} {p[4],5} | {F(rl),5} {F(rr),5} {F(rl - rr),5} | " + string.Join(" ", avg.Select(F)));
        }
        void Diff(string a, string b, string label)
        {
            if (!spectra.ContainsKey(a) || !spectra.ContainsKey(b)) return;
            var x = spectra[a].Zip(spectra[b], (u, v) => u - v).ToArray();
            sb.AppendLine($"{label} : " + string.Join(" ", x.Select(F)) + $"   (écart max {F(x.Select(System.Math.Abs).Max())} dB)");
        }
        Diff("0_1", "180_1", "devant - derrière, HRTF");
        Diff("30_1", "150_1", "30° - 150°, HRTF");
        Diff("0_0", "180_0", "devant - derrière, sans spatialiseur");
        sb.AppendLine();
    }

    static void AmbiencePart(StringBuilder sb)
    {
        int fs = 48000;
        // stimulus de référence
        var clip = VRStudy.StimulusAudio.Scaled(0f, out _);
        float[] stim = null;
        if (clip != null) { stim = new float[clip.samples]; clip.GetData(stim, 0); }
        double stimRms = stim != null ? Db(stim) : double.NaN;
        sb.AppendLine($"== Niveaux (dBFS RMS) : bruit blanc du stimulus à gain 0 = {F(stimRms)}");
        // ancienne ambiance (méthode privée, par réflexion), volume 0.55 de l'AudioSource
        var m = typeof(VRStudy.CityAmbience).GetMethod("Synthesize", BindingFlags.NonPublic | BindingFlags.Static);
        if (m != null)
        {
            var old = (float[])m.Invoke(null, new object[] { 60 * fs, fs, 11 });
            float vol = 0.55f;
            for (int i = 0; i < old.Length; i++) old[i] *= vol;
            sb.AppendLine($"ancienne ambiance (volume {vol}) = {F(Db(old))} dBFS RMS, soit {F(stimRms - Db(old))} dB sous le stimulus ; part > 2 kHz : {F(HighShare(old, fs))} %");
            WriteWav(Path.Combine(Dir, "ambiance_ancienne.wav"), old, 2, fs);
        }
        var soft = VRStudy.CityAmbienceSoft.Synthesize(60 * fs, fs, 23, -46f);
        sb.AppendLine($"ambiance discrète = {F(Db(soft))} dBFS RMS, soit {F(stimRms - Db(soft))} dB sous le stimulus ; part > 2 kHz : {F(HighShare(soft, fs))} %");
        WriteWav(Path.Combine(Dir, "ambiance_discrete.wav"), soft, 2, fs);
        if (stim != null)
            foreach (bool back in new[] { false, true })
            {
                var c = VRStudy.StimulusAudio.Scaled(0f, back, 6f, out float g);
                var x = new float[c.samples]; c.GetData(x, 0);
                var b = Bands(x, fs);
                sb.AppendLine($"stimulus {(back ? "derrière" : "devant")} avec indice 6 dB : RMS {F(Db(x))} dBFS, gain max {F(g)} ; bandes " + string.Join(" ", b.Select(F)));
                WriteWav(Path.Combine(Dir, $"stimulus_{(back ? "derriere" : "devant")}_indice.wav"), x, 1, fs);
            }
    }

    static double HighShare(float[] x, int fs)
    {
        // énergie au-dessus de 2 kHz (filtre passe-haut d'ordre 2, canal gauche)
        double w = 2 * System.Math.PI * 2000 / fs, al = System.Math.Sin(w) / (2 * 0.707), c = System.Math.Cos(w), a0 = 1 + al;
        double b0 = (1 + c) / 2 / a0, b1 = -(1 + c) / a0, b2 = b0, a1 = -2 * c / a0, a2 = (1 - al) / a0;
        double x1 = 0, x2 = 0, y1 = 0, y2 = 0, eh = 0, et = 0;
        for (int i = 0; i < x.Length; i += 2)
        {
            double xi = x[i], yi = b0 * xi + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
            x2 = x1; x1 = xi; y2 = y1; y1 = yi; eh += yi * yi; et += xi * xi;
        }
        return 100 * eh / System.Math.Max(et, 1e-20);
    }

    static double Db(IList<float> x)
    {
        double s = 0; foreach (float v in x) s += v * v;
        return 10 * System.Math.Log10(System.Math.Max(s / System.Math.Max(x.Count, 1), 1e-20));
    }

    /// <summary>Niveau (dB) en tiers d'octave, par filtrage passe-bande (RBJ, Q = 4,3).</summary>
    static double[] Bands(float[] x, int fs)
    {
        var r = new double[Centers.Length];
        for (int k = 0; k < Centers.Length; k++)
        {
            double w = 2 * System.Math.PI * Centers[k] / fs, al = System.Math.Sin(w) / (2 * 4.32), c = System.Math.Cos(w), a0 = 1 + al;
            double b0 = al / a0, b2 = -al / a0, a1 = -2 * c / a0, a2 = (1 - al) / a0;
            double x1 = 0, x2 = 0, y1 = 0, y2 = 0, e = 0;
            for (int i = 0; i < x.Length; i++)
            {
                double xi = x[i], yi = b0 * xi + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = xi; y2 = y1; y1 = yi; e += yi * yi;
            }
            r[k] = 10 * System.Math.Log10(System.Math.Max(e / x.Length, 1e-20));
        }
        return r;
    }

    static void ReadWav(string path, out float[] d, out int ch, out int fs)
    {
        var b = File.ReadAllBytes(path);
        ch = System.BitConverter.ToInt16(b, 22); fs = System.BitConverter.ToInt32(b, 24);
        int n = System.BitConverter.ToInt32(b, 40) / 2;
        d = new float[n];
        for (int i = 0; i < n; i++) d[i] = System.BitConverter.ToInt16(b, 44 + 2 * i) / 32768f;
    }

    static void WriteWav(string path, float[] d, int ch, int rate)
    {
        using (var w = new BinaryWriter(File.Create(path)))
        {
            int bytes = d.Length * 2;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)ch); w.Write(rate); w.Write(rate * ch * 2); w.Write((short)(ch * 2)); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
            foreach (float v in d) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v * 32767f), -32768, 32767));
        }
    }
}
#endif
