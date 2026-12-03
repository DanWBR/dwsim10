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

namespace DWSIM.Extensions.SolidCraft.Viewer3D.PointCloud
{
    /// <summary>
    /// One point of a scan, in the frame and the unit of its file. The intensity is the value the
    /// file has (each format has its own range); <see cref="CloudInfo"/> says the range found.
    /// </summary>
    public struct CloudPoint
    {
        public double X, Y, Z;
        public byte R, G, B;
        public float Intensity;
    }

    /// <summary>Where a scanner stood, when the file says it (an E57 or a PTX file does).</summary>
    public class ScanStation
    {
        public string Name;
        /// <summary>The scanner's position in the frame of the file.</summary>
        public double[] Position = new double[3];
        public long Points;
    }

    /// <summary>What a pass over a point cloud found.</summary>
    public class CloudInfo
    {
        public string Format;
        /// <summary>The points delivered (the invalid points of a scan grid are left out).</summary>
        public long Count;
        public bool HasColor, HasIntensity;
        public double[] Min = { double.MaxValue, double.MaxValue, double.MaxValue };
        public double[] Max = { double.MinValue, double.MinValue, double.MinValue };
        public float IntensityMin = float.MaxValue, IntensityMax = float.MinValue;
        public List<ScanStation> Stations = new List<ScanStation>();
        public List<string> Warnings = new List<string>();

        internal void Add(CloudPoint[] block, int count)
        {
            for (var i = 0; i < count; i++)
            {
                var p = block[i];
                if (p.X < Min[0]) Min[0] = p.X;
                if (p.Y < Min[1]) Min[1] = p.Y;
                if (p.Z < Min[2]) Min[2] = p.Z;
                if (p.X > Max[0]) Max[0] = p.X;
                if (p.Y > Max[1]) Max[1] = p.Y;
                if (p.Z > Max[2]) Max[2] = p.Z;
                if (p.Intensity < IntensityMin) IntensityMin = p.Intensity;
                if (p.Intensity > IntensityMax) IntensityMax = p.Intensity;
            }
            Count += count;
        }
    }

    /// <summary>Takes the points of a cloud in blocks; the block is used again after the call returns.</summary>
    public delegate void CloudSink(CloudPoint[] block, int count);

    /// <summary>
    /// A point cloud that can be read from its start more than once: a file, or a generator. The
    /// octree is built in several passes so that the cloud never has to fit in memory.
    /// </summary>
    public interface ICloudSource
    {
        /// <summary>Delivers every point to the sink, in the same order on every call, and says what it found.</summary>
        CloudInfo Read(CloudSink sink);
    }

    /// <summary>Gathers points in a block and hands the block over when it is full.</summary>
    internal sealed class CloudBlock
    {
        public const int Size = 1 << 16;
        public readonly CloudPoint[] Points = new CloudPoint[Size];
        public int Count;
        readonly CloudSink _sink;
        readonly CloudInfo _info;

        public CloudBlock(CloudSink sink, CloudInfo info) { _sink = sink; _info = info; }

        public void Add(ref CloudPoint p)
        {
            Points[Count++] = p;
            if (Count == Size) Flush();
        }

        public void Flush()
        {
            if (Count == 0) return;
            _info.Add(Points, Count);
            _sink?.Invoke(Points, Count);
            Count = 0;
        }
    }
}
