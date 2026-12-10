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
        int col = -1;                       // colonne en cours d'écriture
        LslStreams.Outlet mirror;           // copie de chaque ligne vers un flux LSL (optionnel)
        int timeCol = -1;
        double rowTime = double.NaN;
        public string Path { get; }
        public string[] Header { get; }

        public CsvWriter(string path, params string[] header)
        {
            Path = path;
            Header = header;
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            w = new StreamWriter(path, false, new UTF8Encoding(false), 1 << 16);
            w.WriteLine(string.Join(",", header));
        }

        /// <summary>
        /// Recopie chaque ligne vers un flux LSL, horodatée avec la valeur de la colonne timeColumn
        /// (secondes StudyClock ; à défaut, l'instant d'écriture de la ligne).
        /// </summary>
        public CsvWriter MirrorTo(LslStreams.Outlet outlet, string timeColumn)
        {
            mirror = outlet;
            timeCol = Array.IndexOf(Header, timeColumn);
            return this;
        }

        public CsvWriter Add(string s)
        {
            Sep();
            if (col == timeCol && s != null && double.TryParse(s, NumberStyles.Float, Inv, out double ts)) rowTime = ts;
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
            if (col == timeCol) rowTime = v;
            if (!double.IsNaN(v) && !double.IsInfinity(v)) line.Append(v.ToString(fmt, Inv));
            return this;
        }
        public CsvWriter Add(float v, string fmt = "0.######") => Add((double)v, fmt);
        public CsvWriter Empty() { Sep(); return this; }

        public void EndRow()
        {
            string row = line.ToString();
            w.WriteLine(row);
            if (mirror != null) mirror.Push(row, rowTime);
            line.Clear();
            first = true;
            col = -1;
            rowTime = double.NaN;
        }

        public void Flush() => w.Flush();
        public void Dispose() { try { w.Flush(); w.Dispose(); } catch { } }

        void Sep()
        {
            col++;
            if (!first) line.Append(',');
            first = false;
        }
    }
}
