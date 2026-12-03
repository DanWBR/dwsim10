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
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud
{
    /// <summary>
    /// The pages of an E57 file: every 1024 bytes end with a 4 byte checksum, which is not part of
    /// the data. Offsets in the file are physical (they count the checksums) and lengths are
    /// logical (they do not).
    /// </summary>
    internal sealed class E57Pages
    {
        public const int PageSize = 1024, Payload = PageSize - 4;
        readonly Stream _s;
        readonly byte[] _page = new byte[PageSize];
        long _pageAt = -1;
        int _pageLength;
        long _position;

        public E57Pages(Stream s) { _s = s; }

        /// <summary>The physical position of the next byte read.</summary>
        public long Position
        {
            get { return _position; }
            set { _position = value; }
        }

        /// <summary>Reads logical bytes from the position on; returns how many it got.</summary>
        public int Read(byte[] buffer, int offset, int count)
        {
            var got = 0;
            while (got < count)
            {
                var page = _position / PageSize;
                var within = (int)(_position % PageSize);
                if (within >= Payload) { _position = (page + 1) * PageSize; continue; }
                if (page != _pageAt)
                {
                    _s.Position = page * PageSize;
                    _pageLength = PointCloudReader.Fill(_s, _page, PageSize);
                    _pageAt = page;
                }
                var n = Math.Min(count - got, Math.Min(Payload, _pageLength) - within);
                if (n <= 0) break;
                Buffer.BlockCopy(_page, within, buffer, offset + got, n);
                got += n;
                _position += n;
            }
            return got;
        }
    }

    /// <summary>
    /// Reads the scans of an E57 file (ASTM E2807): the XML tree at the end of the file says where
    /// each scan's points are and how each of their fields is packed (floats as they are, integers
    /// in the fewest bits that hold their range), and the scan's pose puts its points in the frame
    /// of the file. Cartesian and spherical points are read; the pictures are left out.
    /// </summary>
    internal static class E57Reader
    {
        enum Kind { Single, Double, Integer, Scaled }

        sealed class Field
        {
            public string Name;
            public Kind Kind;
            public long Min, Max;
            public double Scale = 1, Offset;
            public int Bits;
            /// <summary>An integer whose range is one value takes no bits: every record has it.</summary>
            public bool Constant => (Kind == Kind.Integer || Kind == Kind.Scaled) && Bits == 0;

            // the bytes of the field's stream not decoded yet, and the bit the next record starts at
            public byte[] In = new byte[1 << 16];
            public int InLength;
            public long BitAt;
            public double[] Out = new double[1 << 14];
            public int OutCount;

            public void Append(byte[] data, int at, int length)
            {
                // drop the bytes already decoded
                var used = (int)(BitAt >> 3);
                if (used > 0)
                {
                    Buffer.BlockCopy(In, used, In, 0, InLength - used);
                    InLength -= used;
                    BitAt -= (long)used << 3;
                }
                if (InLength + length + 8 > In.Length) Array.Resize(ref In, Math.Max(In.Length * 2, InLength + length + 8));
                Buffer.BlockCopy(data, at, In, InLength, length);
                InLength += length;
            }

            public void Decode()
            {
                if (Constant) return;
                var bits = Kind == Kind.Single ? 32 : Kind == Kind.Double ? 64 : Bits;
                var available = ((long)InLength << 3) - BitAt;
                var n = (int)Math.Min(available / bits, int.MaxValue / 2);
                if (n <= 0) return;
                if (OutCount + n > Out.Length) Array.Resize(ref Out, Math.Max(Out.Length * 2, OutCount + n));
                for (var i = 0; i < n; i++)
                {
                    var at = (int)(BitAt >> 3);
                    var shift = (int)(BitAt & 7);
                    ulong v = 0;
                    var last = Math.Min(at + 8, InLength);
                    for (var k = at; k < last; k++) v |= (ulong)In[k] << (8 * (k - at));
                    v >>= shift;
                    if (shift + bits > 64 && at + 8 < InLength) v |= (ulong)In[at + 8] << (64 - shift);
                    if (bits < 64) v &= (1UL << bits) - 1;
                    double value;
                    switch (Kind)
                    {
                        case Kind.Single: value = PointCloudReader.FromBits((uint)v); break;
                        case Kind.Double: value = BitConverter.Int64BitsToDouble((long)v); break;
                        case Kind.Integer: value = unchecked((long)v + Min); break;
                        default: value = unchecked((long)v + Min) * Scale + Offset; break;
                    }
                    Out[OutCount++] = value;
                    BitAt += bits;
                }
            }

            public void Drop(int n)
            {
                if (Constant) return;
                Array.Copy(Out, n, Out, 0, OutCount - n);
                OutCount -= n;
            }

            public double Value(int i) => Constant ? (Kind == Kind.Scaled ? Min * Scale + Offset : Min) : Out[i];
        }

        sealed class Scan
        {
            public string Name;
            public long FileOffset, Records;
            public List<Field> Fields = new List<Field>();
            // the pose: a turn (a matrix made from the quaternion) and a move
            public double[] M = { 1, 0, 0, 0, 1, 0, 0, 0, 1 };
            public double[] T = new double[3];
            public double[] ColorMin = { 0, 0, 0 }, ColorMax = { 255, 255, 255 };
        }

        static XElement Child(XElement e, string name) => e?.Elements().FirstOrDefault(x => x.Name.LocalName == name);

        static double Num(XElement e, double fallback = 0)
        {
            double v;
            return e != null && double.TryParse(e.Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        static long Long(XAttribute a, long fallback)
        {
            long v;
            return a != null && long.TryParse(a.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        static double Dbl(XAttribute a, double fallback)
        {
            double v;
            return a != null && double.TryParse(a.Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        static int BitsFor(long min, long max)
        {
            var range = unchecked((ulong)(max - min));
            var bits = 0;
            while (range != 0) { bits++; range >>= 1; }
            return bits;
        }

        static List<Scan> Scans(XDocument xml, CloudInfo info)
        {
            var scans = new List<Scan>();
            var data3D = Child(xml.Root, "data3D");
            if (data3D == null) return scans;
            foreach (var e in data3D.Elements())
            {
                var points = Child(e, "points");
                var prototype = Child(points, "prototype");
                if (points == null || prototype == null) continue;
                var scan = new Scan
                {
                    Name = Child(e, "name")?.Value,
                    FileOffset = Long(points.Attribute("fileOffset"), 0),
                    Records = Long(points.Attribute("recordCount"), 0)
                };
                foreach (var f in prototype.Elements())
                {
                    var field = new Field { Name = f.Name.LocalName };
                    switch ((string)f.Attribute("type"))
                    {
                        case "Float":
                            field.Kind = (string)f.Attribute("precision") == "single" ? Kind.Single : Kind.Double;
                            field.Min = 0; field.Max = 1;
                            break;
                        case "Integer":
                        case "ScaledInteger":
                            field.Kind = (string)f.Attribute("type") == "Integer" ? Kind.Integer : Kind.Scaled;
                            field.Min = Long(f.Attribute("minimum"), long.MinValue);
                            field.Max = Long(f.Attribute("maximum"), long.MaxValue);
                            field.Scale = Dbl(f.Attribute("scale"), 1);
                            field.Offset = Dbl(f.Attribute("offset"), 0);
                            if (field.Max < field.Min) throw new InvalidDataException("The E57 file has a field (" + field.Name + ") whose range is upside down.");
                            field.Bits = BitsFor(field.Min, field.Max);
                            break;
                        default:
                            throw new NotSupportedException("The E57 file has a point field (" + field.Name + ") of a type DWSIM does not read.");
                    }
                    scan.Fields.Add(field);
                }
                var pose = Child(e, "pose");
                if (pose != null)
                {
                    var q = Child(pose, "rotation");
                    if (q != null)
                    {
                        double w = Num(Child(q, "w"), 1), x = Num(Child(q, "x")), y = Num(Child(q, "y")), z = Num(Child(q, "z"));
                        var n = Math.Sqrt(w * w + x * x + y * y + z * z);
                        if (n > 0) { w /= n; x /= n; y /= n; z /= n; }
                        scan.M = new[]
                        {
                            1 - 2 * (y * y + z * z), 2 * (x * y - w * z), 2 * (x * z + w * y),
                            2 * (x * y + w * z), 1 - 2 * (x * x + z * z), 2 * (y * z - w * x),
                            2 * (x * z - w * y), 2 * (y * z + w * x), 1 - 2 * (x * x + y * y)
                        };
                    }
                    var t = Child(pose, "translation");
                    if (t != null) scan.T = new[] { Num(Child(t, "x")), Num(Child(t, "y")), Num(Child(t, "z")) };
                }
                var names = new[] { "Red", "Green", "Blue" };
                var limits = Child(e, "colorLimits");
                for (var k = 0; k < 3; k++)
                {
                    var f = scan.Fields.FirstOrDefault(x => x.Name == "color" + names[k]);
                    if (f == null) continue;
                    scan.ColorMin[k] = f.Kind == Kind.Integer ? f.Min : 0;
                    scan.ColorMax[k] = f.Kind == Kind.Integer ? f.Max : 1;
                    if (limits != null)
                    {
                        scan.ColorMin[k] = Num(Child(limits, "color" + names[k] + "Minimum"), scan.ColorMin[k]);
                        scan.ColorMax[k] = Num(Child(limits, "color" + names[k] + "Maximum"), scan.ColorMax[k]);
                    }
                }
                scans.Add(scan);
            }
            return scans;
        }

        public static CloudInfo Read(string path, CloudSink sink)
        {
            var info = new CloudInfo { Format = "e57" };
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.RandomAccess))
            {
                var pages = new E57Pages(f);
                var h = new byte[48];
                if (pages.Read(h, 0, 48) < 48 || Encoding.ASCII.GetString(h, 0, 8) != "ASTM-E57")
                    throw new InvalidDataException("The file is not an E57 file.");
                var xmlAt = (long)PointCloudReader.U64(h, 24);
                var xmlLength = (long)PointCloudReader.U64(h, 32);
                var pageSize = (long)PointCloudReader.U64(h, 40);
                if (pageSize != E57Pages.PageSize) throw new NotSupportedException("The E57 file has pages of " + pageSize + " bytes, which DWSIM does not read.");
                if (xmlLength <= 0 || xmlLength > int.MaxValue / 2) throw new InvalidDataException("The E57 file does not have its XML tree.");
                var xmlBytes = new byte[xmlLength];
                pages.Position = xmlAt;
                if (pages.Read(xmlBytes, 0, xmlBytes.Length) < xmlBytes.Length) throw new InvalidDataException("The E57 file is cut short in its XML tree.");
                XDocument xml;
                using (var ms = new MemoryStream(xmlBytes)) xml = XDocument.Load(ms);

                var scans = Scans(xml, info);
                if (scans.Count == 0) throw new InvalidDataException("The E57 file does not have any scan.");
                var block = new CloudBlock(sink, info);
                foreach (var scan in scans) ReadScan(pages, scan, info, block);
                block.Flush();
            }
            if (info.Count == 0) throw new InvalidDataException("DWSIM did not find any point in the E57 file.");
            return info;
        }

        static void ReadScan(E57Pages pages, Scan scan, CloudInfo info, CloudBlock block)
        {
            var station = new ScanStation { Name = scan.Name ?? "Scan " + (info.Stations.Count + 1), Position = (double[])scan.T.Clone() };
            info.Stations.Add(station);
            if (scan.Records <= 0) return;

            Func<string, int> at = name => scan.Fields.FindIndex(x => x.Name == name);
            int ix = at("cartesianX"), iy = at("cartesianY"), iz = at("cartesianZ");
            int ir = at("sphericalRange"), ia = at("sphericalAzimuth"), ie = at("sphericalElevation");
            int iInvalid = at("cartesianInvalidState"), iInvalidS = at("sphericalInvalidState");
            int iI = at("intensity"), cr = at("colorRed"), cg = at("colorGreen"), cb = at("colorBlue");
            var cartesian = ix >= 0 && iy >= 0 && iz >= 0;
            var spherical = ir >= 0 && ia >= 0 && ie >= 0;
            if (!cartesian && !spherical) { info.Warnings.Add("The scan \"" + station.Name + "\" does not have point coordinates and was left out."); return; }
            var colour = cr >= 0 && cg >= 0 && cb >= 0;
            if (colour) info.HasColor = true;
            if (iI >= 0) info.HasIntensity = true;
            var cscale = new double[3];
            for (var k = 0; k < 3; k++) cscale[k] = scan.ColorMax[k] > scan.ColorMin[k] ? 255.0 / (scan.ColorMax[k] - scan.ColorMin[k]) : 1;

            // the section header: its length, and where its first data packet is
            var sh = new byte[32];
            pages.Position = scan.FileOffset;
            if (pages.Read(sh, 0, 32) < 32 || sh[0] != 1) throw new InvalidDataException("The E57 file does not have the points of the scan \"" + station.Name + "\" where it says they are.");
            pages.Position = (long)PointCloudReader.U64(sh, 16);

            var fields = scan.Fields;
            var packet = new byte[1 << 16];
            var remaining = scan.Records;
            var m = scan.M;
            var t = scan.T;
            var p = new CloudPoint();
            while (remaining > 0)
            {
                if (pages.Read(packet, 0, 4) < 4) break;
                var length = PointCloudReader.U16(packet, 2) + 1;
                if (pages.Read(packet, 4, length - 4) < length - 4) break;
                var type = packet[0];
                if (type == 0 || type == 2) continue; // an index packet or an empty one
                if (type != 1) throw new InvalidDataException("The E57 file has a packet DWSIM does not read in the scan \"" + station.Name + "\".");
                int streams = PointCloudReader.U16(packet, 4);
                if (streams != fields.Count) throw new InvalidDataException("The E57 file has a packet that does not fit the fields of the scan \"" + station.Name + "\".");
                var dataAt = 6 + 2 * streams;
                for (var k = 0; k < streams; k++)
                {
                    int n = PointCloudReader.U16(packet, 6 + 2 * k);
                    if (dataAt + n > length) throw new InvalidDataException("The E57 file has a damaged packet in the scan \"" + station.Name + "\".");
                    fields[k].Append(packet, dataAt, n);
                    fields[k].Decode();
                    dataAt += n;
                }
                var ready = remaining;
                foreach (var f in fields) if (!f.Constant && f.OutCount < ready) ready = f.OutCount;
                var count = (int)Math.Min(ready, int.MaxValue / 2);
                for (var i = 0; i < count; i++)
                {
                    if (iInvalid >= 0 && cartesian && fields[iInvalid].Value(i) != 0) continue;
                    double x, y, z;
                    if (cartesian) { x = fields[ix].Value(i); y = fields[iy].Value(i); z = fields[iz].Value(i); }
                    else
                    {
                        if (iInvalidS >= 0 && fields[iInvalidS].Value(i) != 0) continue;
                        double r = fields[ir].Value(i), az = fields[ia].Value(i), el = fields[ie].Value(i);
                        var c = Math.Cos(el);
                        x = r * c * Math.Cos(az); y = r * c * Math.Sin(az); z = r * Math.Sin(el);
                    }
                    if (double.IsNaN(x) || double.IsNaN(y) || double.IsNaN(z)) continue;
                    p.X = m[0] * x + m[1] * y + m[2] * z + t[0];
                    p.Y = m[3] * x + m[4] * y + m[5] * z + t[1];
                    p.Z = m[6] * x + m[7] * y + m[8] * z + t[2];
                    p.Intensity = iI >= 0 ? (float)fields[iI].Value(i) : 0;
                    if (colour)
                    {
                        p.R = PointCloudReader.Byte((fields[cr].Value(i) - scan.ColorMin[0]) * cscale[0]);
                        p.G = PointCloudReader.Byte((fields[cg].Value(i) - scan.ColorMin[1]) * cscale[1]);
                        p.B = PointCloudReader.Byte((fields[cb].Value(i) - scan.ColorMin[2]) * cscale[2]);
                    }
                    else p.R = p.G = p.B = 0;
                    block.Add(ref p);
                    station.Points++;
                }
                foreach (var f in fields) f.Drop(count);
                remaining -= count;
            }
            if (remaining > 0) info.Warnings.Add("The scan \"" + station.Name + "\" is cut short: " + remaining.ToString(CultureInfo.InvariantCulture) + " of its points are not in the file.");
        }
    }
}
