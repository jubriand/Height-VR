using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace VRStudy
{
    /// <summary>
    /// Écriture CSV robuste : séparateur virgule, point décimal (InvariantCulture, indispensable sur un
    /// système en français), UTF-8, vidage régulier sur disque pour ne rien perdre si le casque s'éteint.
    /// </summary>
    public class CsvWriter : IDisposable
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        readonly StreamWriter w;
        readonly StringBuilder line = new StringBuilder(512);
        bool first = true;
        public string Path { get; }

        public CsvWriter(string path, params string[] header)
        {
            Path = path;
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            w = new StreamWriter(path, false, new UTF8Encoding(false), 1 << 16);
            w.WriteLine(string.Join(",", header));
        }

        public CsvWriter Add(string s)
        {
            Sep();
            if (s == null) return this;
            if (s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0) line.Append('"').Append(s.Replace("\"", "\"\"")).Append('"');
            else line.Append(s);
            return this;
        }
        public CsvWriter Add(int v) { Sep(); line.Append(v.ToString(Inv)); return this; }
        public CsvWriter Add(long v) { Sep(); line.Append(v.ToString(Inv)); return this; }
        public CsvWriter Add(bool v) { Sep(); line.Append(v ? '1' : '0'); return this; }
        public CsvWriter Add(double v, string fmt = "0.######")
        {
            Sep();
            if (!double.IsNaN(v) && !double.IsInfinity(v)) line.Append(v.ToString(fmt, Inv));
            return this;
        }
        public CsvWriter Add(float v, string fmt = "0.######") => Add((double)v, fmt);
        public CsvWriter Empty() { Sep(); return this; }

        public void EndRow()
        {
            w.WriteLine(line.ToString());
            line.Clear();
            first = true;
        }

        public void Flush() => w.Flush();
        public void Dispose() { try { w.Flush(); w.Dispose(); } catch { } }

        void Sep()
        {
            if (!first) line.Append(',');
            first = false;
        }
    }
}
