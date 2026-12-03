//    Copyright 2026 Daniel Wagner O. de Medeiros
//
//    This file is part of DWSIM.
//
//    DWSIM is free software: you can redistribute it and/or modify
//    it under the terms of the GNU General Public License as published by
//    the Free Software Foundation, either version 3 of the License, or
//    (at your option) any later version.
//
//    DWSIM is distributed in the hope that it will be useful,
//    but WITHOUT ANY WARRANTY; without even the implied warranty of
//    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//    GNU General Public License for more details.
//
//    You should have received a copy of the GNU General Public License
//    along with DWSIM.  If not, see <http://www.gnu.org/licenses/>.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud
{
    /// <summary>
    /// Reads a point cloud file as a stream of points, without holding the file in memory: E57,
    /// LAS, the text formats (PTS, PTX, XYZ and columns in TXT, ASC or CSV) and a PLY file that
    /// has vertices and does not have faces. The points come in the frame and the unit of the file.
    /// </summary>
    public static class PointCloudReader
    {
        public static readonly string[] Extensions = { ".e57", ".las", ".pts", ".ptx", ".xyz", ".txt", ".asc", ".csv", ".ply" };

        /// <summary>True when the file is a point cloud this reader takes (a PLY file with faces is a mesh, and is not).</summary>
        public static bool Handles(string path)
        {
            var ext = Path.GetExtension(path ?? "").ToLowerInvariant();
            if (ext == ".ply") return File.Exists(path) && !PlyCloudReader.HasFaces(path);
            return Array.IndexOf(Extensions, ext) >= 0;
        }

        /// <summary>The file as a source that can be read more than once.</summary>
        public static ICloudSource Open(string path)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("The point cloud file was not found.", path);
            return new FileSource(path);
        }

        /// <summary>Reads the file once, hands every point to the sink (which may be null) and says what the file holds.</summary>
        public static CloudInfo Read(string path, CloudSink sink)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("The point cloud file was not found.", path);
            var ext = Path.GetExtension(path).ToLowerInvariant();
            switch (ext)
            {
                case ".e57": return E57Reader.Read(path, sink);
                case ".las": return LasReader.Read(path, sink);
                case ".ply": return PlyCloudReader.Read(path, sink);
                case ".ptx": return TextCloudReader.ReadPtx(path, sink);
                case ".pts":
                case ".xyz":
                case ".txt":
                case ".asc":
                case ".csv": return TextCloudReader.Read(path, sink);
                case ".laz":
                    throw new NotSupportedException("DWSIM does not read compressed LAS (LAZ) files yet. Save the cloud as LAS or E57 in the program it came from.");
                case ".rcp":
                case ".rcs":
                case ".lfd":
                case ".lgs":
                case ".fls":
                    throw new NotSupportedException("DWSIM does not read " + ext + " files, which only the program that wrote them opens. Export the cloud as E57 from that program.");
                default:
                    throw new NotSupportedException("DWSIM does not read " + ext + " files as a point cloud. Export the cloud as E57, LAS, PTS, PTX, XYZ or PLY.");
            }
        }

        sealed class FileSource : ICloudSource
        {
            readonly string _path;
            public FileSource(string path) { _path = path; }
            public CloudInfo Read(CloudSink sink) => PointCloudReader.Read(_path, sink);
        }

        // ---- shared by the readers ----

        internal static double Number(byte[] b, int at, string type, bool big)
        {
            switch (type)
            {
                case "char": case "int8": return (sbyte)b[at];
                case "uchar": case "uint8": return b[at];
                case "short": case "int16": return (short)U16(b, at, big);
                case "ushort": case "uint16": return U16(b, at, big);
                case "int": case "int32": return (int)U32(b, at, big);
                case "uint": case "uint32": return U32(b, at, big);
                case "float": case "float32": return Single(b, at, big);
                case "double": case "float64": return BitConverter.Int64BitsToDouble((long)U64(b, at, big));
                default: throw new InvalidDataException("The file has a value type DWSIM does not read (" + type + ").");
            }
        }

        internal static int SizeOf(string type)
        {
            switch (type)
            {
                case "char": case "int8": case "uchar": case "uint8": return 1;
                case "short": case "int16": case "ushort": case "uint16": return 2;
                case "int": case "int32": case "uint": case "uint32": case "float": case "float32": return 4;
                case "double": case "float64": return 8;
                default: throw new InvalidDataException("The file has a value type DWSIM does not read (" + type + ").");
            }
        }

        internal static ushort U16(byte[] b, int at, bool big = false)
            => big ? (ushort)(b[at] << 8 | b[at + 1]) : (ushort)(b[at] | b[at + 1] << 8);

        internal static uint U32(byte[] b, int at, bool big = false)
            => big ? (uint)(b[at] << 24 | b[at + 1] << 16 | b[at + 2] << 8 | b[at + 3])
                   : (uint)(b[at] | b[at + 1] << 8 | b[at + 2] << 16 | b[at + 3] << 24);

        internal static ulong U64(byte[] b, int at, bool big = false)
            => big ? (ulong)U32(b, at, true) << 32 | U32(b, at + 4, true)
                   : (ulong)U32(b, at + 4) << 32 | U32(b, at);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        struct FloatBits
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public uint U;
            [System.Runtime.InteropServices.FieldOffset(0)] public float F;
        }

        internal static float Single(byte[] b, int at, bool big = false) => new FloatBits { U = U32(b, at, big) }.F;

        internal static uint Bits(float f) => new FloatBits { F = f }.U;

        internal static float FromBits(uint u) => new FloatBits { U = u }.F;

        internal static double F64(byte[] b, int at) => BitConverter.Int64BitsToDouble((long)U64(b, at));

        /// <summary>Fills the buffer from the stream; the number of bytes read is less than asked only at the end of the stream.</summary>
        internal static int Fill(Stream s, byte[] buffer, int count)
        {
            var got = 0;
            while (got < count)
            {
                var n = s.Read(buffer, got, count - got);
                if (n <= 0) break;
                got += n;
            }
            return got;
        }

        internal static byte Byte(double v) => v <= 0 ? (byte)0 : v >= 255 ? (byte)255 : (byte)(v + 0.5);
    }

    /// <summary>
    /// The text formats: one point per line, as x y z and then, by the number of columns, the
    /// intensity and the colour. PTS has the number of points on its first line; PTX has a header
    /// for each scan (the grid size, the scanner's place and a 4 x 4 matrix).
    /// </summary>
    internal static class TextCloudReader
    {
        static readonly double[] Pow10 = Enumerable.Range(0, 309).Select(i => Math.Pow(10, i)).ToArray();

        /// <summary>
        /// The numbers of a line. Returns their count, or -1 when the line has something that is
        /// not a number (a header). <paramref name="whole"/> says which were written without a
        /// decimal point or an exponent.
        /// </summary>
        internal static int Tokens(string s, double[] values, bool[] whole)
        {
            var n = 0;
            var i = 0;
            var len = s.Length;
            while (true)
            {
                while (i < len && (s[i] == ' ' || s[i] == '\t' || s[i] == ',' || s[i] == ';' || s[i] == '\r')) i++;
                if (i >= len) return n;
                if (n == values.Length)
                {
                    // more columns than DWSIM uses: the rest is left out
                    return n;
                }
                var neg = false;
                if (s[i] == '-') { neg = true; i++; }
                else if (s[i] == '+') i++;
                long mantissa = 0;
                int digits = 0, decimals = 0, dropped = 0;
                var isWhole = true;
                var any = false;
                while (i < len && s[i] >= '0' && s[i] <= '9')
                {
                    if (digits < 18) { mantissa = mantissa * 10 + (s[i] - '0'); if (mantissa != 0) digits++; }
                    else dropped++;
                    any = true;
                    i++;
                }
                if (i < len && s[i] == '.')
                {
                    isWhole = false;
                    i++;
                    while (i < len && s[i] >= '0' && s[i] <= '9')
                    {
                        if (digits < 18) { mantissa = mantissa * 10 + (s[i] - '0'); if (mantissa != 0) digits++; decimals++; }
                        any = true;
                        i++;
                    }
                }
                if (!any) return -1;
                var exp = 0;
                if (i < len && (s[i] == 'e' || s[i] == 'E'))
                {
                    isWhole = false;
                    i++;
                    var eneg = false;
                    if (i < len && s[i] == '-') { eneg = true; i++; }
                    else if (i < len && s[i] == '+') i++;
                    var edigits = 0;
                    while (i < len && s[i] >= '0' && s[i] <= '9') { if (exp < 10000) exp = exp * 10 + (s[i] - '0'); edigits++; i++; }
                    if (edigits == 0) return -1;
                    if (eneg) exp = -exp;
                }
                if (i < len && !(s[i] == ' ' || s[i] == '\t' || s[i] == ',' || s[i] == ';' || s[i] == '\r')) return -1;
                var e10 = exp - decimals + dropped;
                double v = mantissa;
                if (e10 > 0) v = e10 < Pow10.Length ? v * Pow10[e10] : double.PositiveInfinity;
                else if (e10 < 0) v = -e10 < Pow10.Length ? v / Pow10[-e10] : 0;
                values[n] = neg ? -v : v;
                whole[n] = isWhole;
                n++;
            }
        }

        static StreamReader Open(string path)
            => new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan), Encoding.ASCII, false, 1 << 16);

        enum Columns { Unknown, Xyz, XyzI, XyzRgb, XyzIRgb }

        static Columns Layout(int n, double[] v, bool[] whole)
        {
            if (n < 3) return Columns.Unknown;
            if (n == 3) return Columns.Xyz;
            if (n == 4 || n == 5) return Columns.XyzI;
            if (n == 6 || n == 9) return Colour(v, whole, 3) ? Columns.XyzRgb : (n == 9 && Colour(v, whole, 4) ? Columns.XyzIRgb : Columns.Xyz);
            return Colour(v, whole, 4) ? Columns.XyzIRgb : Columns.XyzI;
        }

        // three whole numbers from 0 to 255: a colour, and not a normal (which has decimals)
        static bool Colour(double[] v, bool[] whole, int at)
        {
            for (var k = at; k < at + 3; k++)
                if (!whole[k] || v[k] < 0 || v[k] > 255) return false;
            return true;
        }

        static void Fill(ref CloudPoint p, Columns layout, double[] v)
        {
            p.R = p.G = p.B = 0;
            p.Intensity = 0;
            switch (layout)
            {
                case Columns.XyzI: p.Intensity = (float)v[3]; break;
                case Columns.XyzRgb: p.R = (byte)v[3]; p.G = (byte)v[4]; p.B = (byte)v[5]; break;
                case Columns.XyzIRgb: p.Intensity = (float)v[3]; p.R = (byte)v[4]; p.G = (byte)v[5]; p.B = (byte)v[6]; break;
            }
        }

        public static CloudInfo Read(string path, CloudSink sink)
        {
            var info = new CloudInfo { Format = Path.GetExtension(path).TrimStart('.').ToLowerInvariant() };
            var block = new CloudBlock(sink, info);
            var v = new double[12];
            var whole = new bool[12];
            var layout = Columns.Unknown;
            var p = new CloudPoint();
            using (var reader = Open(path))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var n = Tokens(line, v, whole);
                    if (n < 3) continue; // a header, the count of a PTS file, an empty line
                    if (layout == Columns.Unknown)
                    {
                        layout = Layout(n, v, whole);
                        info.HasIntensity = layout == Columns.XyzI || layout == Columns.XyzIRgb;
                        info.HasColor = layout == Columns.XyzRgb || layout == Columns.XyzIRgb;
                    }
                    p.X = v[0]; p.Y = v[1]; p.Z = v[2];
                    Fill(ref p, n >= Needs(layout) ? layout : Columns.Xyz, v);
                    block.Add(ref p);
                }
            }
            block.Flush();
            if (info.Count == 0) throw new InvalidDataException("DWSIM did not find any point in the file: it expects one point per line, as x y z and then the intensity and the colour.");
            return info;
        }

        static int Needs(Columns layout)
        {
            switch (layout)
            {
                case Columns.XyzI: return 4;
                case Columns.XyzRgb: return 6;
                case Columns.XyzIRgb: return 7;
                default: return 3;
            }
        }

        public static CloudInfo ReadPtx(string path, CloudSink sink)
        {
            var info = new CloudInfo { Format = "ptx" };
            var block = new CloudBlock(sink, info);
            var v = new double[12];
            var whole = new bool[12];
            var p = new CloudPoint();
            using (var reader = Open(path))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (Tokens(line, v, whole) != 1) continue;
                    var cols = (long)v[0];
                    if ((line = reader.ReadLine()) == null || Tokens(line, v, whole) != 1) break;
                    var rows = (long)v[0];
                    // the scanner's place and its three axes, then the 4 x 4 matrix (rows; the last one is the move)
                    var head = new double[8][];
                    for (var k = 0; k < 8; k++)
                    {
                        if ((line = reader.ReadLine()) == null) throw new InvalidDataException("The PTX file is cut short in the header of a scan.");
                        var n = Tokens(line, v, whole);
                        if (n < 3) throw new InvalidDataException("The PTX file has a scan header DWSIM does not read.");
                        head[k] = new[] { v[0], v[1], v[2] };
                    }
                    double[] mx = head[4], my = head[5], mz = head[6], mt = head[7];
                    var station = new ScanStation { Name = "Scan " + (info.Stations.Count + 1), Position = (double[])mt.Clone() };
                    info.Stations.Add(station);
                    var layout = Columns.Unknown;
                    for (long i = 0, total = cols * rows; i < total; i++)
                    {
                        if ((line = reader.ReadLine()) == null) break;
                        var n = Tokens(line, v, whole);
                        if (n < 3) continue;
                        // a point the scanner did not get back is written as zeros
                        if (v[0] == 0 && v[1] == 0 && v[2] == 0) continue;
                        if (layout == Columns.Unknown)
                        {
                            layout = n >= 7 ? Columns.XyzIRgb : n >= 4 ? Columns.XyzI : Columns.Xyz;
                            if (layout != Columns.Xyz) info.HasIntensity = true;
                            if (layout == Columns.XyzIRgb) info.HasColor = true;
                        }
                        double x = v[0], y = v[1], z = v[2];
                        Fill(ref p, n >= Needs(layout) ? layout : Columns.Xyz, v);
                        p.X = x * mx[0] + y * my[0] + z * mz[0] + mt[0];
                        p.Y = x * mx[1] + y * my[1] + z * mz[1] + mt[1];
                        p.Z = x * mx[2] + y * my[2] + z * mz[2] + mt[2];
                        block.Add(ref p);
                        station.Points++;
                    }
                }
            }
            block.Flush();
            if (info.Count == 0) throw new InvalidDataException("DWSIM did not find any point in the PTX file.");
            return info;
        }
    }

    /// <summary>
    /// LAS 1.0 to 1.4, point formats 0 to 10: the positions (with the scale and the offset of the
    /// header), the intensity and the colour when the format has it.
    /// </summary>
    internal static class LasReader
    {
        public static CloudInfo Read(string path, CloudSink sink)
        {
            var info = new CloudInfo { Format = "las", HasIntensity = true };
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan))
            {
                var h = new byte[375];
                var got = PointCloudReader.Fill(f, h, h.Length);
                if (got < 227 || h[0] != 'L' || h[1] != 'A' || h[2] != 'S' || h[3] != 'F')
                    throw new InvalidDataException("The file is not a LAS file.");
                int major = h[24], minor = h[25];
                var dataAt = PointCloudReader.U32(h, 96);
                var format = h[104];
                if ((format & 0x80) != 0)
                    throw new NotSupportedException("The file holds compressed points (LAZ), which DWSIM does not read yet. Save the cloud as LAS or E57 in the program it came from.");
                format &= 0x3F;
                int record = PointCloudReader.U16(h, 105);
                long count = PointCloudReader.U32(h, 107);
                if (major == 1 && minor >= 4 && got >= 255)
                {
                    var c64 = (long)PointCloudReader.U64(h, 247);
                    if (c64 > 0) count = c64;
                }
                double sx = PointCloudReader.F64(h, 131), sy = PointCloudReader.F64(h, 139), sz = PointCloudReader.F64(h, 147);
                double ox = PointCloudReader.F64(h, 155), oy = PointCloudReader.F64(h, 163), oz = PointCloudReader.F64(h, 171);
                int rgbAt;
                switch (format)
                {
                    case 2: rgbAt = 20; break;
                    case 3: case 5: rgbAt = 28; break;
                    case 7: case 8: case 10: rgbAt = 30; break;
                    case 0: case 1: case 4: case 6: case 9: rgbAt = -1; break;
                    default: throw new NotSupportedException("The LAS file has point format " + format + ", which DWSIM does not read.");
                }
                var least = rgbAt >= 0 ? rgbAt + 6 : 14;
                if (record < least) throw new InvalidDataException("The LAS file says its points are " + record + " bytes long, which is too short for point format " + format + ".");
                info.HasColor = rgbAt >= 0;
                var room = (f.Length - dataAt) / record;
                if (count <= 0 || count > room)
                {
                    if (count > room) info.Warnings.Add("The LAS file is shorter than its header says; DWSIM read the points that are there.");
                    count = room;
                }

                // colours are 16 bits, but many programs write 8 bit values in them: look at a sample
                var shift = 8;
                if (rgbAt >= 0)
                {
                    var one = new byte[record];
                    var high = false;
                    var any = false;
                    var step = Math.Max(1, count / 4096);
                    for (long i = 0; i < count && !high; i += step)
                    {
                        f.Position = dataAt + i * record;
                        if (PointCloudReader.Fill(f, one, record) < record) break;
                        for (var k = 0; k < 3; k++)
                        {
                            var c = PointCloudReader.U16(one, rgbAt + 2 * k);
                            if (c > 255) high = true;
                            if (c > 0) any = true;
                        }
                    }
                    if (!high) shift = 0;
                    if (!any) info.HasColor = false;
                }

                f.Position = dataAt;
                var block = new CloudBlock(sink, info);
                var per = Math.Max(1, (1 << 20) / record);
                var buf = new byte[per * record];
                var p = new CloudPoint();
                for (long done = 0; done < count;)
                {
                    var n = (int)Math.Min(per, count - done);
                    if (PointCloudReader.Fill(f, buf, n * record) < n * record) throw new InvalidDataException("The LAS file is cut short.");
                    for (var i = 0; i < n; i++)
                    {
                        var at = i * record;
                        p.X = (int)PointCloudReader.U32(buf, at) * sx + ox;
                        p.Y = (int)PointCloudReader.U32(buf, at + 4) * sy + oy;
                        p.Z = (int)PointCloudReader.U32(buf, at + 8) * sz + oz;
                        p.Intensity = PointCloudReader.U16(buf, at + 12);
                        if (info.HasColor)
                        {
                            p.R = (byte)(PointCloudReader.U16(buf, at + rgbAt) >> shift);
                            p.G = (byte)(PointCloudReader.U16(buf, at + rgbAt + 2) >> shift);
                            p.B = (byte)(PointCloudReader.U16(buf, at + rgbAt + 4) >> shift);
                        }
                        block.Add(ref p);
                    }
                    done += n;
                }
                block.Flush();
            }
            if (info.IntensityMax <= info.IntensityMin) info.HasIntensity = false;
            return info;
        }
    }

    /// <summary>A PLY file as a cloud: the vertices, with their colour and intensity when they have them.</summary>
    internal static class PlyCloudReader
    {
        sealed class Property
        {
            public string Name, Type, CountType;
            public int At;
        }

        sealed class Element
        {
            public string Name;
            public long Count;
            public List<Property> Properties = new List<Property>();
            public bool Lists => Properties.Any(p => p.CountType != null);
            public int Size => Properties.Sum(p => PointCloudReader.SizeOf(p.Type));
        }

        static List<Element> Header(Stream s, out string format)
        {
            format = "ascii";
            var elements = new List<Element>();
            var line = new StringBuilder();
            var first = true;
            while (true)
            {
                line.Clear();
                int c;
                while ((c = s.ReadByte()) >= 0 && c != '\n') if (c != '\r') line.Append((char)c);
                if (c < 0) throw new InvalidDataException("The PLY file does not have a header.");
                var t = line.ToString().Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (first)
                {
                    if (t.Length == 0 || t[0] != "ply") throw new InvalidDataException("The file is not a PLY file.");
                    first = false;
                    continue;
                }
                if (t.Length == 0) continue;
                if (t[0] == "end_header") return elements;
                if (t[0] == "format" && t.Length > 1) format = t[1];
                else if (t[0] == "element" && t.Length > 2) elements.Add(new Element { Name = t[1], Count = long.Parse(t[2], System.Globalization.CultureInfo.InvariantCulture) });
                else if (t[0] == "property" && elements.Count > 0)
                {
                    var e = elements[elements.Count - 1];
                    if (t.Length >= 5 && t[1] == "list") e.Properties.Add(new Property { CountType = t[2], Type = t[3], Name = t[4] });
                    else if (t.Length >= 3) e.Properties.Add(new Property { Type = t[1], Name = t[2] });
                }
            }
        }

        public static bool HasFaces(string path)
        {
            try
            {
                using (var f = File.OpenRead(path))
                {
                    string format;
                    return Header(f, out format).Any(e => e.Name == "face" && e.Count > 0);
                }
            }
            catch { return false; }
        }

        static Property Find(Element e, params string[] names)
        {
            foreach (var n in names)
            {
                var p = e.Properties.FirstOrDefault(x => string.Equals(x.Name, n, StringComparison.OrdinalIgnoreCase));
                if (p != null) return p;
            }
            return null;
        }

        static double ColourScale(Property p)
        {
            if (p == null) return 0;
            switch (p.Type)
            {
                case "ushort": case "uint16": return 1.0 / 257;
                case "float": case "float32": case "double": case "float64": return 255;
                default: return 1;
            }
        }

        public static CloudInfo Read(string path, CloudSink sink)
        {
            var info = new CloudInfo { Format = "ply" };
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan))
            {
                string format;
                var elements = Header(f, out format);
                var vertex = elements.FirstOrDefault(e => e.Name == "vertex");
                if (vertex == null || vertex.Count == 0) throw new InvalidDataException("The PLY file does not have vertices.");
                if (vertex.Lists) throw new InvalidDataException("The PLY file has a list in its vertices, which DWSIM does not read.");
                Property px = Find(vertex, "x"), py = Find(vertex, "y"), pz = Find(vertex, "z");
                if (px == null || py == null || pz == null) throw new InvalidDataException("The PLY file does not have x, y and z in its vertices.");
                Property pr = Find(vertex, "red", "r", "diffuse_red"), pg = Find(vertex, "green", "g", "diffuse_green"), pb = Find(vertex, "blue", "b", "diffuse_blue");
                var pi = Find(vertex, "intensity", "scalar_intensity", "reflectance", "scalar_reflectance");
                info.HasColor = pr != null && pg != null && pb != null;
                info.HasIntensity = pi != null;
                var cs = info.HasColor ? ColourScale(pr) : 0;
                var block = new CloudBlock(sink, info);
                var p = new CloudPoint();

                if (format == "ascii")
                {
                    var index = vertex.Properties.Select((x, i) => new { x, i }).ToDictionary(a => a.x, a => a.i);
                    var v = new double[Math.Max(12, vertex.Properties.Count)];
                    var whole = new bool[v.Length];
                    using (var reader = new StreamReader(f, Encoding.ASCII, false, 1 << 16))
                    {
                        // the elements before the vertices have one line each
                        foreach (var e in elements)
                        {
                            if (e == vertex) break;
                            for (long i = 0; i < e.Count; i++) reader.ReadLine();
                        }
                        for (long i = 0; i < vertex.Count; i++)
                        {
                            var line = reader.ReadLine();
                            if (line == null) throw new InvalidDataException("The PLY file is cut short.");
                            if (TextCloudReader.Tokens(line, v, whole) < vertex.Properties.Count) continue;
                            p.X = v[index[px]]; p.Y = v[index[py]]; p.Z = v[index[pz]];
                            if (info.HasColor)
                            {
                                p.R = PointCloudReader.Byte(v[index[pr]] * cs);
                                p.G = PointCloudReader.Byte(v[index[pg]] * cs);
                                p.B = PointCloudReader.Byte(v[index[pb]] * cs);
                            }
                            if (pi != null) p.Intensity = (float)v[index[pi]];
                            block.Add(ref p);
                        }
                    }
                }
                else
                {
                    var big = format == "binary_big_endian";
                    foreach (var e in elements)
                    {
                        if (e == vertex) break;
                        if (e.Lists) throw new InvalidDataException("The PLY file has a list before its vertices, which DWSIM does not read.");
                        f.Position += e.Count * e.Size;
                    }
                    var at = 0;
                    foreach (var q in vertex.Properties) { q.At = at; at += PointCloudReader.SizeOf(q.Type); }
                    var record = at;
                    var per = Math.Max(1, (1 << 20) / record);
                    var buf = new byte[per * record];
                    for (long done = 0; done < vertex.Count;)
                    {
                        var n = (int)Math.Min(per, vertex.Count - done);
                        if (PointCloudReader.Fill(f, buf, n * record) < n * record) throw new InvalidDataException("The PLY file is cut short.");
                        for (var i = 0; i < n; i++)
                        {
                            var o = i * record;
                            p.X = PointCloudReader.Number(buf, o + px.At, px.Type, big);
                            p.Y = PointCloudReader.Number(buf, o + py.At, py.Type, big);
                            p.Z = PointCloudReader.Number(buf, o + pz.At, pz.Type, big);
                            if (info.HasColor)
                            {
                                p.R = PointCloudReader.Byte(PointCloudReader.Number(buf, o + pr.At, pr.Type, big) * cs);
                                p.G = PointCloudReader.Byte(PointCloudReader.Number(buf, o + pg.At, pg.Type, big) * cs);
                                p.B = PointCloudReader.Byte(PointCloudReader.Number(buf, o + pb.At, pb.Type, big) * cs);
                            }
                            if (pi != null) p.Intensity = (float)PointCloudReader.Number(buf, o + pi.At, pi.Type, big);
                            block.Add(ref p);
                        }
                        done += n;
                    }
                }
                block.Flush();
            }
            return info;
        }
    }
}
