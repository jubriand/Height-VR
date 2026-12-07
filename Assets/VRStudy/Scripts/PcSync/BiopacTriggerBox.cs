// Marqueurs vers le BIOPAC MP150 par le boîtier NeuroSpec MMBT-S de la v3 (C:\Breathing data\v3) :
// USB série → 8 lignes TTL, déjà câblé au MP150 ; rien à installer sur le PC Windows 7.
//   - 115200 bauds, un octet brut recopié sur les lignes, logique INVERSÉE (repos 0xFF, ligne active = bit à 0) ;
//   - un bit par type d'événement ; channel_map.json de la v3 : canal AcqKnowledge = bit + 1 ;
//   - aucun écho.
// Schedule(masque, t) met les bits à 0 à l'instant t (StudyClock), puis remet 0xFF après pulseMs.
// IMPORTANT : fermer l'appli v3 avant de lancer Unity (un port COM = un seul programme).
// Build Windows seulement (Api Compatibility Level .NET Framework pour System.IO.Ports, réglé pour Standalone).
#if UNITY_STANDALONE_WIN
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO.Ports;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using UnityEngine;

namespace VRStudy
{
    public class BiopacTriggerBox : MonoBehaviour
    {
        [Tooltip("\"auto\" = même règle que find_box_port de la v3, sinon ex. \"COM5\".")]
        public string portName = "auto";
        [Tooltip("VID USB acceptés (v3 : FTDI 0403, Arduino 2341 et 2A03). Seul le VID est filtré.")]
        public string usbVids = "0403,2341,2A03";
        public int baudRate = 115200;
        [Tooltip("Durée de chaque impulsion (ms). La v3 utilise environ 10 ms.")]
        public float pulseMs = 10f;
        [Tooltip("Bits câblés vers AcqKnowledge (v3 : bits 1 à 6 = 0x7E).")]
        public byte wiredBits = 0x7E;

        public bool IsReady { get; private set; }
        public string OpenedPort { get; private set; }

        public struct SentEvent { public byte Mask; public double Scheduled; public double Sent; }
        public event Action<SentEvent> OnSent;

        /// <summary>Canal AcqKnowledge correspondant à un bit (mapping v3 : canal = bit + 1).</summary>
        public static int AcqChannelOfBit(int bit) => bit + 1;

        SerialPort port;
        Thread worker;
        volatile bool running;
        readonly object lk = new object();
        readonly List<(double t, byte mask)> starts = new List<(double, byte)>();
        readonly List<(double t, byte mask)> ends = new List<(double, byte)>();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly ConcurrentQueue<SentEvent> sent = new ConcurrentQueue<SentEvent>();
        byte activeMask;   // bits actuellement « actifs » (logique positive, inversée à l'envoi)

        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

        public void Open()
        {
            if (IsReady) return;
            string name = portName;
            if (string.Equals(name, "auto", StringComparison.OrdinalIgnoreCase))
            {
                name = FindBoxPort(usbVids, out string why);
                if (name == null)
                {
                    Debug.LogError($"[VRStudy] Trigger {why} Ports présents : {string.Join(", ", SerialPort.GetPortNames())}. Mets le port dans portName (ex. COM5).");
                    return;
                }
            }
            try
            {
                port = new SerialPort(name, baudRate) { WriteTimeout = 50, DtrEnable = true, RtsEnable = true };  // comme pyserial dans la v3
                port.Open();
                OpenedPort = name;
                WriteRaw(0xFF);                       // repos, comme la v3 à l'ouverture
                Thread.Sleep(50);
                timeBeginPeriod(1);
                running = true;
                worker = new Thread(Loop) { IsBackground = true, Priority = System.Threading.ThreadPriority.Highest, Name = "TriggerBox" };
                worker.Start();
                IsReady = true;
                Debug.Log($"[VRStudy] Trigger MMBT-S ouvert sur {name} (repos = 0xFF).");
            }
            catch (UnauthorizedAccessException)
            {
                Debug.LogError($"[VRStudy] Trigger {name} est déjà utilisé : ferme l'appli v3 (ou tout autre programme sur ce port) puis relance Unity.");
            }
            catch (Exception e) { Debug.LogError($"[VRStudy] Trigger Impossible d'ouvrir {name} : {e.Message}"); }
        }

        /// <summary>
        /// Règle de find_box_port (v3) : si un seul port COM a un VID de la liste, c'est lui ;
        /// sinon, s'il n'y a qu'un port COM en tout, c'est lui ; sinon échec.
        /// Les VID sont lus dans le registre (Enum\USB et Enum\FTDIBUS pour le pilote FTDI).
        /// </summary>
        public static string FindBoxPort(string vids, out string why)
        {
            var present = SerialPort.GetPortNames().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var wanted = vids.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                             .Select(v => "VID_" + v.Trim().ToUpperInvariant()).ToList();
            var matches = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var bus in new[] { @"SYSTEM\CurrentControlSet\Enum\USB", @"SYSTEM\CurrentControlSet\Enum\FTDIBUS" })
                    using (var root = Registry.LocalMachine.OpenSubKey(bus))
                    {
                        if (root == null) continue;
                        foreach (var devName in root.GetSubKeyNames())
                        {
                            if (!wanted.Any(w => devName.StartsWith(w, StringComparison.OrdinalIgnoreCase))) continue;
                            using (var dev = root.OpenSubKey(devName))
                                foreach (var inst in dev.GetSubKeyNames())
                                    using (var p = dev.OpenSubKey(inst + @"\Device Parameters"))
                                    {
                                        var com = p?.GetValue("PortName") as string;
                                        if (com != null && present.Contains(com, StringComparer.OrdinalIgnoreCase)) matches.Add(com);
                                    }
                        }
                    }
            }
            catch (Exception e) { Debug.LogWarning($"[VRStudy] Trigger Lecture du registre impossible : {e.Message}"); }

            why = "";
            if (matches.Count == 1) return matches.First();
            if (matches.Count == 0 && present.Count == 1) return present[0];
            why = matches.Count > 1 ? $"Plusieurs boîtiers possibles ({string.Join(", ", matches)})." : "Boîtier MMBT-S introuvable.";
            return null;
        }

        /// <summary>Programme une impulsion sur les bits de 'mask' à l'instant t (StudyClock.Seconds).</summary>
        public void Schedule(byte mask, double t)
        {
            if ((mask & ~wiredBits) != 0)
                Debug.LogWarning($"[VRStudy] Trigger masque 0x{mask:X2} : des bits ne sont pas câblés vers AcqKnowledge (bits câblés 0x{wiredBits:X2}).");
            if (mask == 0) return;
            lock (lk) { starts.Add((t, mask)); starts.Sort((a, b) => a.t.CompareTo(b.t)); }
            wake.Set();
        }

        void WriteRaw(byte b) => port.Write(new[] { b }, 0, 1);

        void Loop()
        {
            while (running)
            {
                double next = double.PositiveInfinity;
                lock (lk)
                {
                    if (starts.Count > 0) next = starts[0].t;
                    foreach (var e in ends) next = Math.Min(next, e.t);
                }
                if (double.IsPositiveInfinity(next)) { wake.WaitOne(100); continue; }

                double wait = next - StudyClock.Seconds;
                if (wait > 0.003) { wake.WaitOne(TimeSpan.FromMilliseconds((wait - 0.002) * 1000)); continue; }
                while (StudyClock.Seconds < next) Thread.SpinWait(50);   // derniers ~2 ms : attente active

                double now = StudyClock.Seconds;
                var started = new List<(double t, byte mask)>();
                lock (lk)
                {
                    while (starts.Count > 0 && starts[0].t <= now)
                    {
                        started.Add(starts[0]);
                        activeMask |= starts[0].mask;
                        ends.Add((now + pulseMs / 1000.0, starts[0].mask));
                        starts.RemoveAt(0);
                    }
                    for (int i = ends.Count - 1; i >= 0; i--)
                        if (ends[i].t <= now) ends.RemoveAt(i);
                    // un bit reste actif tant qu'une impulsion en cours le porte
                    byte still = 0;
                    foreach (var e in ends) still |= e.mask;
                    activeMask = still;
                }
                try { WriteRaw((byte)~activeMask); }       // logique inversée
                catch (Exception) { }
                foreach (var s in started) sent.Enqueue(new SentEvent { Mask = s.mask, Scheduled = s.t, Sent = now });
            }
        }

        void Update()
        {
            while (sent.TryDequeue(out var e))
            {
                double lateMs = (e.Sent - e.Scheduled) * 1000;
                if (lateMs > 1.0) Debug.LogWarning($"[VRStudy] Trigger masque 0x{e.Mask:X2} envoyé avec {lateMs:F1} ms de retard.");
                OnSent?.Invoke(e);
            }
        }

        void OnDestroy()
        {
            running = false;
            wake.Set();
            try { worker?.Join(200); } catch { }
            if (port != null && port.IsOpen) { try { WriteRaw(0xFF); } catch { } port.Close(); }
            if (IsReady) timeEndPeriod(1);
        }
    }
}
#else
using UnityEngine;
namespace VRStudy
{
    public class BiopacTriggerBox : MonoBehaviour
    {
        public string portName = "auto";
        public float pulseMs = 10f;
        public bool IsReady => false;
        public string OpenedPort => "none";
        public void Open() => Debug.LogWarning("[VRStudy] Boîtier MMBT-S : disponible seulement dans un build Windows (Quest Link).");
        public void Schedule(byte mask, double t) { }
    }
}
#endif
