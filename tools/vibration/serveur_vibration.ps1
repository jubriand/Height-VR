# Serveur de vibration (version Quest autonome, Vibration Output = UdpToPc).
# Le Quest envoie "VIB;index;temps" en UDP ; ce PC joue explosion.wav sur la sortie de la chaise et répond "ACK;...".
# Aucune installation : utilise les NAudio du projet.
#   powershell -ExecutionPolicy Bypass -File tools\vibration\serveur_vibration.ps1 [-Sortie Realtek] [-Gain 0.2]
#   -Lister : affiche les sorties audio et quitte.   Ctrl+C pour arrêter.
param([string]$Sortie = "Realtek", [double]$Gain = 0.2, [int]$Port = 9050, [switch]$Lister)
$racine = Split-Path (Split-Path $PSScriptRoot)
$core = Join-Path $racine "Assets\Plugins\NAudio\NAudio.Core.dll"
$wasapi = Join-Path $racine "Assets\Plugins\NAudio\NAudio.Wasapi.dll"
$wav = Join-Path $racine "Assets\VRStudy\Resources\VRStudy\explosion.wav"
Add-Type -Path $core; Add-Type -Path $wasapi
$ns = [AppDomain]::CurrentDomain.GetAssemblies() | Where-Object { $_.GetName().Name -eq "netstandard" } | Select-Object -First 1
if (-not $ns) { $ns = [Reflection.Assembly]::Load("netstandard, Version=2.0.0.0, Culture=neutral, PublicKeyToken=cc7b13ffcd2ddd51") }
Add-Type -ReferencedAssemblies $core, $wasapi, $ns.Location, "System.Core" -TypeDefinition @"
using System; using NAudio.Wave; using NAudio.CoreAudioApi;
public class Vibreur : ISampleProvider, IDisposable {
    public WaveFormat WaveFormat { get; private set; }
    readonly float[] son; volatile int pos; readonly WasapiOut sortie;
    public Vibreur(MMDevice d, string wav, float gain) {
        var mix = d.AudioClient.MixFormat; int sr = mix.SampleRate, ch = mix.Channels;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sr, ch);
        float[] src; int inRate, inCh;
        using (var r = new WaveFileReader(wav)) {
            if (r.WaveFormat.BitsPerSample != 16) throw new Exception("WAV 16 bits attendu");
            inRate = r.WaveFormat.SampleRate; inCh = r.WaveFormat.Channels;
            var b = new byte[r.Length]; int n = 0, k; while (n < b.Length && (k = r.Read(b, n, b.Length - n)) > 0) n += k;
            src = new float[n / 2]; for (int i = 0; i < src.Length; i++) src[i] = BitConverter.ToInt16(b, 2 * i) / 32768f;
        }
        int fin = src.Length / inCh; double ratio = inRate / (double)sr; int fout = (int)(fin / ratio);
        son = new float[fout * ch];
        for (int f = 0; f < fout; f++) {
            double x = f * ratio; int i0 = (int)x, i1 = Math.Min(i0 + 1, fin - 1); float a = (float)(x - i0), m = 0;
            for (int c = 0; c < inCh; c++) m += src[i0 * inCh + c] * (1 - a) + src[i1 * inCh + c] * a;
            for (int c = 0; c < ch; c++) son[f * ch + c] = m / inCh * gain;
        }
        pos = son.Length;
        sortie = new WasapiOut(d, AudioClientShareMode.Shared, true, 10); sortie.Init(this); sortie.Play();
    }
    public int Read(float[] b, int o, int n) {
        int p = pos, k = Math.Min(n, son.Length - p); if (k > 0) Array.Copy(son, p, b, o, k); else k = 0;
        Array.Clear(b, o + k, n - k); System.Threading.Interlocked.CompareExchange(ref pos, p + k, p); return n;
    }
    public void Jouer() { pos = 0; }
    public void Dispose() { sortie.Stop(); sortie.Dispose(); }
}
"@ -IgnoreWarnings
$en = New-Object NAudio.CoreAudioApi.MMDeviceEnumerator
$sorties = @($en.EnumerateAudioEndPoints([NAudio.CoreAudioApi.DataFlow]::Render, [NAudio.CoreAudioApi.DeviceState]::Active))
$sorties | ForEach-Object { "Sortie disponible : " + $_.FriendlyName }
if ($Lister) { return }
$d = $sorties | Where-Object { $_.FriendlyName -like "*$Sortie*" } | Select-Object -First 1
if (-not $d) { Write-Error "Aucune sortie ne contient '$Sortie'."; return }
$udp = New-Object Net.Sockets.UdpClient $Port
$v = New-Object Vibreur $d, $wav, ([float]$Gain)
$dossier = Join-Path $racine "Sessions"; New-Item -ItemType Directory -Force $dossier | Out-Null
$journal = Join-Path $dossier ("vibration_{0:yyyyMMdd-HHmmss}.csv" -f (Get-Date))
"pc_unix_ms,index,quest_unix_ms,sender" | Out-File $journal -Encoding ascii
"Chaise : $($d.FriendlyName), gain $Gain. En écoute UDP sur le port $Port. Journal : $journal"
try {
    while ($true) {
        if ($udp.Available -eq 0) { if (-not $udp.Client.Poll(200000, [Net.Sockets.SelectMode]::SelectRead)) { continue } }
        $de = New-Object Net.IPEndPoint ([Net.IPAddress]::Any), 0
        $m = [Text.Encoding]::ASCII.GetString($udp.Receive([ref]$de)).Split(";")
        if ($m[0] -ne "VIB") { continue }
        $v.Jouer()
        $t = (([DateTime]::UtcNow - [DateTime]"1970-01-01").TotalMilliseconds).ToString("0.000", [Globalization.CultureInfo]::InvariantCulture)
        $r = [Text.Encoding]::ASCII.GetBytes("ACK;$($m[1]);$($m[2]);$t"); [void]$udp.Send($r, $r.Length, $de)
        "$t,$($m[1]),$($m[2]),$($de.Address)" | Out-File $journal -Append -Encoding ascii
        "Vibration #$($m[1]) à $(Get-Date -Format HH:mm:ss.fff)"
    }
} finally { $v.Dispose(); $udp.Close() }
