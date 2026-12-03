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
using System.Text;

namespace DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud
{
    /// <summary>One scan of an E57 file to write: its points in the scanner's own frame, and the pose that puts them in the file's.</summary>
    public class E57ScanOut
    {
        public string Name;
        public ICloudSource Source;
        /// <summary>The turn as a unit quaternion (w, x, y, z) and the move; null for none.</summary>
        public double[] Rotation, Translation;
    }

    /// <summary>
    /// Writes a point cloud (a synthetic scan, or one read from another file) as E57, LAS 1.2, PLY,
    /// PTS or XYZ. The source is read in passes, so the cloud does not have to fit in memory.
    /// </summary>
    public static class PointCloudWriter
    {
        public static CloudInfo Write(string path, ICloudSource source)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".e57": return WriteE57(path, new[] { new E57ScanOut { Name = Path.GetFileNameWithoutExtension(path), Source = source } }, true);
                case ".las": return WriteLas(path, source);
                case ".ply": return WritePly(path, source);
                case ".pts": return WriteText(path, source, true);
                case ".xyz":
                case ".txt":
                case ".asc":
                case ".csv": return WriteText(path, source, false);
                default: throw new NotSupportedException("DWSIM writes a point cloud as E57, LAS, PLY, PTS or XYZ.");
            }
        }

        static string N(double v) => v.ToString("0.#####", CultureInfo.InvariantCulture);

        /// <summary>PTS: the count, then x y z intensity r g b on each line. XYZ: the same lines without the count.</summary>
        public static CloudInfo WriteText(string path, ICloudSource source, bool pts)
        {
            CloudInfo info;
            using (var w = new StreamWriter(path, false, new UTF8Encoding(false), 1 << 20))
            {
                w.NewLine = "\n";
                // the count goes on the first line, with room to write it once it is known
                if (pts) w.WriteLine(new string(' ', 20));
                info = source.Read((block, n) =>
                {
                    for (var i = 0; i < n; i++)
                    {
                        var p = block[i];
                        w.Write(N(p.X)); w.Write(' '); w.Write(N(p.Y)); w.Write(' '); w.Write(N(p.Z)); w.Write(' ');
                        w.Write(p.Intensity.ToString("0.####", CultureInfo.InvariantCulture)); w.Write(' ');
                        w.Write(p.R); w.Write(' '); w.Write(p.G); w.Write(' '); w.Write(p.B); w.Write('\n');
                    }
                });
            }
            if (pts)
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Write))
                {
                    var count = Encoding.ASCII.GetBytes(info.Count.ToString(CultureInfo.InvariantCulture).PadRight(20));
                    f.Write(count, 0, count.Length);
                }
            return info;
        }

        /// <summary>A binary PLY file with the vertices only: double positions, the colour and the intensity.</summary>
        public static CloudInfo WritePly(string path, ICloudSource source)
        {
            CloudInfo info;
            const string countMark = "element vertex ";
            using (var f = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 20))
            {
                var header = "ply\nformat binary_little_endian 1.0\ncomment written by DWSIM\n" + countMark + new string(' ', 20) + "\n" +
                    "property double x\nproperty double y\nproperty double z\nproperty uchar red\nproperty uchar green\nproperty uchar blue\nproperty float intensity\nend_header\n";
                var hb = Encoding.ASCII.GetBytes(header);
                f.Write(hb, 0, hb.Length);
                using (var w = new BinaryWriter(f, Encoding.ASCII, true))
                    info = source.Read((block, n) =>
                    {
                        for (var i = 0; i < n; i++)
                        {
                            var p = block[i];
                            w.Write(p.X); w.Write(p.Y); w.Write(p.Z); w.Write(p.R); w.Write(p.G); w.Write(p.B); w.Write(p.Intensity);
                        }
                    });
                f.Position = header.IndexOf(countMark, StringComparison.Ordinal) + countMark.Length;
                var count = Encoding.ASCII.GetBytes(info.Count.ToString(CultureInfo.InvariantCulture).PadRight(20));
                f.Write(count, 0, count.Length);
            }
            return info;
        }

        /// <summary>LAS 1.2, point format 2 (colour), positions to a tenth of a millimetre. The intensity goes over the 16 bits.</summary>
        public static CloudInfo WriteLas(string path, ICloudSource source)
        {
            // the header needs the box before the points are written
            var first = source.Read(null);
            const double scale = 1e-4;
            var offset = new[] { Math.Floor(first.Min[0]), Math.Floor(first.Min[1]), Math.Floor(first.Min[2]) };
            var ispan = first.IntensityMax > first.IntensityMin ? 65535.0 / (first.IntensityMax - first.IntensityMin) : 0;
            CloudInfo info;
            using (var f = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
            using (var w = new BinaryWriter(f))
            {
                var h = new byte[227];
                Encoding.ASCII.GetBytes("LASF").CopyTo(h, 0);
                h[24] = 1; h[25] = 2;
                Encoding.ASCII.GetBytes("DWSIM").CopyTo(h, 26);
                Encoding.ASCII.GetBytes("DWSIM").CopyTo(h, 58);
                BitConverter.GetBytes((ushort)227).CopyTo(h, 94);
                BitConverter.GetBytes((uint)227).CopyTo(h, 96);
                h[104] = 2;
                BitConverter.GetBytes((ushort)26).CopyTo(h, 105);
                BitConverter.GetBytes((uint)Math.Min(first.Count, uint.MaxValue)).CopyTo(h, 107);
                BitConverter.GetBytes((uint)Math.Min(first.Count, uint.MaxValue)).CopyTo(h, 111);
                for (var k = 0; k < 3; k++)
                {
                    BitConverter.GetBytes(scale).CopyTo(h, 131 + 8 * k);
                    BitConverter.GetBytes(offset[k]).CopyTo(h, 155 + 8 * k);
                    // max and min, in the order X, Y, Z
                    BitConverter.GetBytes(first.Max[k]).CopyTo(h, 179 + 16 * k);
                    BitConverter.GetBytes(first.Min[k]).CopyTo(h, 187 + 16 * k);
                }
                w.Write(h);
                info = source.Read((block, n) =>
                {
                    for (var i = 0; i < n; i++)
                    {
                        var p = block[i];
                        w.Write((int)Math.Round((p.X - offset[0]) / scale));
                        w.Write((int)Math.Round((p.Y - offset[1]) / scale));
                        w.Write((int)Math.Round((p.Z - offset[2]) / scale));
                        w.Write((ushort)Math.Max(0, Math.Min(65535, (p.Intensity - first.IntensityMin) * ispan)));
                        w.Write((byte)0x09); // return 1 of 1
                        w.Write((byte)0); w.Write((sbyte)0); w.Write((byte)0); w.Write((ushort)0);
                        w.Write((ushort)(p.R * 257)); w.Write((ushort)(p.G * 257)); w.Write((ushort)(p.B * 257));
                    }
                });
            }
            return info;
        }

        // ---- E57 ----

        /// <summary>Writes logical bytes into the pages of an E57 file, leaving room for the checksum that ends each page.</summary>
        sealed class PageWriter
        {
            readonly FileStream _f;
            public long Position;

            public PageWriter(FileStream f) { _f = f; }

            public void Write(byte[] data, int offset, int count)
            {
                while (count > 0)
                {
                    var within = (int)(Position % E57Pages.PageSize);
                    if (within >= E57Pages.Payload) { Position += E57Pages.PageSize - within; continue; }
                    var n = Math.Min(count, E57Pages.Payload - within);
                    _f.Position = Position;
                    _f.Write(data, offset, n);
                    Position += n;
                    offset += n;
                    count -= n;
                }
            }

            /// <summary>The position moved to a place data may start at (past a checksum).</summary>
            public long Align()
            {
                var within = (int)(Position % E57Pages.PageSize);
                if (within >= E57Pages.Payload) Position += E57Pages.PageSize - within;
                return Position;
            }

            /// <summary>Fills the last page and writes the checksum of every page (CRC-32C, most significant byte first).</summary>
            public long Close()
            {
                var length = (Position + E57Pages.PageSize - 1) / E57Pages.PageSize * E57Pages.PageSize;
                _f.SetLength(length);
                var page = new byte[E57Pages.PageSize];
                for (long at = 0; at < length; at += E57Pages.PageSize)
                {
                    _f.Position = at;
                    PointCloudReader.Fill(_f, page, E57Pages.Payload);
                    var crc = Crc32C(page, E57Pages.Payload);
                    _f.Position = at + E57Pages.Payload;
                    _f.Write(new[] { (byte)(crc >> 24), (byte)(crc >> 16), (byte)(crc >> 8), (byte)crc }, 0, 4);
                }
                return length;
            }
        }

        static uint[] _crcTable;

        /// <summary>The CRC-32C (Castagnoli) of the first bytes of an array, which ends each page of an E57 file.</summary>
        public static uint Crc32C(byte[] data, int count)
        {
            if (_crcTable == null)
            {
                var table = new uint[256];
                for (uint i = 0; i < 256; i++)
                {
                    var c = i;
                    for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0x82F63B78u ^ (c >> 1) : c >> 1;
                    table[i] = c;
                }
                _crcTable = table;
            }
            var crc = 0xFFFFFFFFu;
            for (var i = 0; i < count; i++) crc = _crcTable[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }

        /// <summary>Packs values of a fixed number of bits one after the other, least significant bit first.</summary>
        sealed class BitStream
        {
            public byte[] Bytes = new byte[1 << 16];
            public int Length;
            ulong _held;
            int _heldBits;

            public void Add(ulong value, int bits)
            {
                while (bits > 0)
                {
                    var take = Math.Min(bits, 64 - _heldBits);
                    var part = take == 64 ? value : value & ((1UL << take) - 1);
                    _held |= part << _heldBits;
                    _heldBits += take;
                    value = take == 64 ? 0 : value >> take;
                    bits -= take;
                    while (_heldBits >= 8) { Put((byte)_held); _held >>= 8; _heldBits -= 8; }
                }
            }

            void Put(byte b)
            {
                if (Length == Bytes.Length) Array.Resize(ref Bytes, Bytes.Length * 2);
                Bytes[Length++] = b;
            }

            /// <summary>The last bits that do not fill a byte, at the end of the scan.</summary>
            public void Finish()
            {
                if (_heldBits > 0) { Put((byte)_held); _held = 0; _heldBits = 0; }
            }
        }

        /// <summary>
        /// Writes an E57 file with one scan for each source. The positions go as scaled integers of a
        /// tenth of a millimetre (packed in the bits their range needs) or as doubles, the intensity
        /// as a float and the colour as three integers from 0 to 255.
        /// </summary>
        public static CloudInfo WriteE57(string path, IList<E57ScanOut> scans, bool scaled)
        {
            var total = new CloudInfo { Format = "e57", HasColor = true, HasIntensity = true };
            var xml = new StringBuilder();
            xml.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
            xml.Append("<e57Root type=\"Structure\" xmlns=\"http://www.astm.org/COMMIT/E57/2010-e57-v1.0\">\n");
            xml.Append("<formatName type=\"String\"><![CDATA[ASTM E57 3D Imaging Data File]]></formatName>\n");
            xml.Append("<guid type=\"String\"><![CDATA[{").Append(Guid.NewGuid().ToString().ToUpperInvariant()).Append("}]]></guid>\n");
            xml.Append("<versionMajor type=\"Integer\">1</versionMajor>\n<versionMinor type=\"Integer\">0</versionMinor>\n");
            xml.Append("<coordinateMetadata type=\"String\"/>\n");
            xml.Append("<data3D type=\"Vector\" allowHeterogeneousChildren=\"1\">\n");
            const double scale = 1e-4;
            Func<double, string> r = v => v.ToString("R", CultureInfo.InvariantCulture);

            using (var f = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 16))
            {
                var pages = new PageWriter(f);
                pages.Write(new byte[48], 0, 48);
                foreach (var scan in scans)
                {
                    long[] lo = new long[3], hi = new long[3];
                    var bits = new int[3];
                    if (scaled)
                    {
                        var first = scan.Source.Read(null);
                        for (var k = 0; k < 3; k++)
                        {
                            lo[k] = (long)Math.Floor(first.Min[k] / scale) - 1;
                            hi[k] = (long)Math.Ceiling(first.Max[k] / scale) + 1;
                            for (var range = (ulong)(hi[k] - lo[k]); range != 0; range >>= 1) bits[k]++;
                        }
                    }
                    // the section: its header (filled in at the end), then the data packets
                    var sectionAt = pages.Align();
                    pages.Write(new byte[32], 0, 32);
                    var dataAt = pages.Align();
                    long logical = 32;
                    var streams = new BitStream[7];
                    for (var k = 0; k < 7; k++) streams[k] = new BitStream();
                    Action<bool> packet = last =>
                    {
                        if (last) foreach (var s in streams) s.Finish();
                        var any = false;
                        foreach (var s in streams) if (s.Length > 0) any = true;
                        if (!any) return;
                        var size = 6 + 2 * streams.Length;
                        foreach (var s in streams) size += s.Length;
                        var padded = (size + 3) / 4 * 4;
                        var p = new byte[padded];
                        p[0] = 1;
                        BitConverter.GetBytes((ushort)(padded - 1)).CopyTo(p, 2);
                        BitConverter.GetBytes((ushort)streams.Length).CopyTo(p, 4);
                        var at = 6 + 2 * streams.Length;
                        for (var k = 0; k < streams.Length; k++)
                        {
                            BitConverter.GetBytes((ushort)streams[k].Length).CopyTo(p, 6 + 2 * k);
                            Buffer.BlockCopy(streams[k].Bytes, 0, p, at, streams[k].Length);
                            at += streams[k].Length;
                            streams[k].Length = 0;
                        }
                        pages.Write(p, 0, padded);
                        logical += padded;
                    };
                    var inPacket = 0;
                    var info = scan.Source.Read((block, n) =>
                    {
                        for (var i = 0; i < n; i++)
                        {
                            var pt = block[i];
                            var xyz = new[] { pt.X, pt.Y, pt.Z };
                            for (var k = 0; k < 3; k++)
                            {
                                if (scaled) streams[k].Add((ulong)((long)Math.Round(xyz[k] / scale) - lo[k]), bits[k]);
                                else streams[k].Add((ulong)BitConverter.DoubleToInt64Bits(xyz[k]), 64);
                            }
                            streams[3].Add(PointCloudReader.Bits(pt.Intensity), 32);
                            streams[4].Add(pt.R, 8); streams[5].Add(pt.G, 8); streams[6].Add(pt.B, 8);
                            // a packet holds at most 64 KB: 1400 points of at most 31 bytes stay well below it
                            if (++inPacket == 1400) { packet(false); inPacket = 0; }
                        }
                    });
                    packet(true);
                    var end = pages.Position;
                    var sh = new byte[32];
                    sh[0] = 1;
                    BitConverter.GetBytes(logical).CopyTo(sh, 8);
                    BitConverter.GetBytes(dataAt).CopyTo(sh, 16);
                    pages.Position = sectionAt;
                    pages.Write(sh, 0, 32);
                    pages.Position = end;

                    total.Count += info.Count;
                    for (var k = 0; k < 3; k++) { total.Min[k] = Math.Min(total.Min[k], info.Min[k]); total.Max[k] = Math.Max(total.Max[k], info.Max[k]); }
                    total.Stations.Add(new ScanStation { Name = scan.Name, Position = scan.Translation ?? new double[3], Points = info.Count });

                    xml.Append("<vectorChild type=\"Structure\">\n");
                    xml.Append("<guid type=\"String\"><![CDATA[{").Append(Guid.NewGuid().ToString().ToUpperInvariant()).Append("}]]></guid>\n");
                    xml.Append("<name type=\"String\"><![CDATA[").Append(scan.Name ?? "scan").Append("]]></name>\n");
                    if (scan.Rotation != null || scan.Translation != null)
                    {
                        var q = scan.Rotation ?? new double[] { 1, 0, 0, 0 };
                        var t = scan.Translation ?? new double[3];
                        xml.Append("<pose type=\"Structure\">\n<rotation type=\"Structure\">\n");
                        xml.Append("<w type=\"Float\">").Append(r(q[0])).Append("</w><x type=\"Float\">").Append(r(q[1])).Append("</x><y type=\"Float\">").Append(r(q[2])).Append("</y><z type=\"Float\">").Append(r(q[3])).Append("</z>\n");
                        xml.Append("</rotation>\n<translation type=\"Structure\">\n");
                        xml.Append("<x type=\"Float\">").Append(r(t[0])).Append("</x><y type=\"Float\">").Append(r(t[1])).Append("</y><z type=\"Float\">").Append(r(t[2])).Append("</z>\n");
                        xml.Append("</translation>\n</pose>\n");
                    }
                    xml.Append("<points type=\"CompressedVector\" fileOffset=\"").Append(sectionAt.ToString(CultureInfo.InvariantCulture)).Append("\" recordCount=\"").Append(info.Count.ToString(CultureInfo.InvariantCulture)).Append("\">\n");
                    xml.Append("<prototype type=\"Structure\">\n");
                    var names = new[] { "cartesianX", "cartesianY", "cartesianZ" };
                    for (var k = 0; k < 3; k++)
                    {
                        if (scaled)
                            xml.Append("<").Append(names[k]).Append(" type=\"ScaledInteger\" minimum=\"").Append(lo[k].ToString(CultureInfo.InvariantCulture)).Append("\" maximum=\"").Append(hi[k].ToString(CultureInfo.InvariantCulture)).Append("\" scale=\"").Append(r(scale)).Append("\" offset=\"0\">")
                                // the value of the prototype's own element has to be inside the range (libE57Format refuses the file otherwise)
                                .Append(lo[k].ToString(CultureInfo.InvariantCulture)).Append("</").Append(names[k]).Append(">\n");
                        else
                            xml.Append("<").Append(names[k]).Append(" type=\"Float\" precision=\"double\"/>\n");
                    }
                    xml.Append("<intensity type=\"Float\" precision=\"single\"/>\n");
                    foreach (var c in new[] { "colorRed", "colorGreen", "colorBlue" })
                        xml.Append("<").Append(c).Append(" type=\"Integer\" minimum=\"0\" maximum=\"255\"/>\n");
                    xml.Append("</prototype>\n<codecs type=\"Vector\" allowHeterogeneousChildren=\"1\"/>\n</points>\n</vectorChild>\n");
                }
                xml.Append("</data3D>\n<images2D type=\"Vector\" allowHeterogeneousChildren=\"1\"/>\n</e57Root>\n");
                var xmlBytes = new UTF8Encoding(false).GetBytes(xml.ToString());
                var xmlAt = pages.Align();
                pages.Write(xmlBytes, 0, xmlBytes.Length);
                var length = pages.Close();

                var h = new byte[48];
                Encoding.ASCII.GetBytes("ASTM-E57").CopyTo(h, 0);
                BitConverter.GetBytes((uint)1).CopyTo(h, 8);
                BitConverter.GetBytes((uint)0).CopyTo(h, 12);
                BitConverter.GetBytes(length).CopyTo(h, 16);
                BitConverter.GetBytes(xmlAt).CopyTo(h, 24);
                BitConverter.GetBytes((long)xmlBytes.Length).CopyTo(h, 32);
                BitConverter.GetBytes((long)E57Pages.PageSize).CopyTo(h, 40);
                f.Position = 0;
                f.Write(h, 0, 48);
                // the first page changed: its checksum again
                var page = new byte[E57Pages.PageSize];
                f.Position = 0;
                PointCloudReader.Fill(f, page, E57Pages.Payload);
                var crc = Crc32C(page, E57Pages.Payload);
                f.Position = E57Pages.Payload;
                f.Write(new[] { (byte)(crc >> 24), (byte)(crc >> 16), (byte)(crc >> 8), (byte)crc }, 0, 4);
            }
            return total;
        }
    }
}
