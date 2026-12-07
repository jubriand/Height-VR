#if UNITY_STANDALONE_WIN
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using NAudio.Wave;

namespace VRStudy
{
    /// <summary>
    /// Mélangeur NAudio qui démarre chaque son à un instant précis de StudyClock, à l'échantillon près
    /// dans le tampon en cours (pas à la frame Unity près). Appelé depuis le thread audio de NAudio.
    /// </summary>
    public sealed class ScheduledMixer : ISampleProvider
    {
        sealed class Voice
        {
            public int Id;
            public float[] Data;      // entrelacé, même nombre de voies que la sortie
            public double Start;      // StudyClock.Seconds du 1er échantillon
            public int Pos;
            public int FirstOffset;   // décalage (trames) dans le 1er tampon
        }

        public struct StartEvent { public int Id; public double Scheduled; public double Actual; public double LateMs; }

        public WaveFormat WaveFormat { get; }
        public readonly ConcurrentQueue<StartEvent> Started = new ConcurrentQueue<StartEvent>();

        readonly object lk = new object();
        readonly List<Voice> pending = new List<Voice>();
        readonly List<Voice> active = new List<Voice>();
        int nextId = 1;

        public ScheduledMixer(int sampleRate, int channels)
        {
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels);
        }

        public int Schedule(float[] interleaved, double startTime)
        {
            lock (lk)
            {
                var v = new Voice { Id = nextId++, Data = interleaved, Start = startTime };
                pending.Add(v);
                return v.Id;
            }
        }

        public void StopAll() { lock (lk) { pending.Clear(); active.Clear(); } }

        public int Read(float[] buffer, int offset, int count)
        {
            double now = StudyClock.Seconds;
            int ch = WaveFormat.Channels, sr = WaveFormat.SampleRate;
            int frames = count / ch;
            Array.Clear(buffer, offset, count);

            lock (lk)
            {
                for (int i = pending.Count - 1; i >= 0; i--)
                {
                    var v = pending[i];
                    int startFrame = (int)Math.Round((v.Start - now) * sr);
                    if (startFrame >= frames) continue;
                    double late = 0;
                    if (startFrame < 0) { late = -startFrame * 1000.0 / sr; startFrame = 0; }
                    v.FirstOffset = startFrame;
                    active.Add(v);
                    pending.RemoveAt(i);
                    Started.Enqueue(new StartEvent { Id = v.Id, Scheduled = v.Start, Actual = now + startFrame / (double)sr, LateMs = late });
                }
                for (int i = active.Count - 1; i >= 0; i--)
                {
                    var v = active[i];
                    int startFrame = v.FirstOffset;
                    v.FirstOffset = 0;
                    int dst = offset + startFrame * ch;
                    int n = Math.Min(count - startFrame * ch, v.Data.Length - v.Pos);
                    for (int k = 0; k < n; k++) buffer[dst + k] += v.Data[v.Pos + k];
                    v.Pos += n;
                    if (v.Pos >= v.Data.Length) active.RemoveAt(i);
                }
            }
            for (int k = offset; k < offset + count; k++)
                buffer[k] = buffer[k] > 1f ? 1f : (buffer[k] < -1f ? -1f : buffer[k]);
            return count;
        }
    }
}
#endif
