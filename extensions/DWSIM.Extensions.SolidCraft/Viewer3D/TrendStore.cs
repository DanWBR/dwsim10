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
using Newtonsoft.Json.Linq;

namespace DWSIM.Extensions.SolidCraft.Viewer3D
{
    /// <summary>
    /// The recent history of the numbers the window has been sent, per object and property, so that the
    /// window can draw a trend of what it shows. Each series keeps its last <see cref="Capacity"/> points.
    /// </summary>
    public sealed class TrendStore
    {
        public int Capacity = 900;

        readonly Dictionary<string, Dictionary<string, List<double[]>>> data = new Dictionary<string, Dictionary<string, List<double[]>>>();
        readonly object gate = new object();

        /// <summary>Records every number of the items and lines of a values message at time <paramref name="t"/> (seconds).</summary>
        public void Record(JObject values, double t)
        {
            lock (gate)
            {
                foreach (var group in new[] { "items", "lines" })
                {
                    if (!(values[group] is JObject objects)) continue;
                    foreach (var o in objects.Properties())
                    {
                        if (!(o.Value is JObject entry) || !(entry["props"] is JObject props)) continue;
                        if (!data.TryGetValue(o.Name, out var series)) data[o.Name] = series = new Dictionary<string, List<double[]>>();
                        foreach (var p in props.Properties())
                        {
                            if (!double.TryParse((string)p.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || double.IsNaN(v) || double.IsInfinity(v)) continue;
                            if (!series.TryGetValue(p.Name, out var list)) series[p.Name] = list = new List<double[]>();
                            if (list.Count > 0 && list[list.Count - 1][0] >= t) continue;
                            list.Add(new[] { Math.Round(t, 3), v });
                            if (list.Count > Capacity) list.RemoveRange(0, list.Count - Capacity);
                        }
                    }
                }
            }
        }

        /// <summary>The series of an object: property name to [[t, value], ...].</summary>
        public JObject Get(string id)
        {
            var result = new JObject();
            lock (gate)
            {
                if (id == null || !data.TryGetValue(id, out var series)) return result;
                foreach (var kv in series)
                {
                    var arr = new JArray();
                    foreach (var pt in kv.Value) arr.Add(new JArray(pt[0], pt[1]));
                    result[kv.Key] = arr;
                }
            }
            return result;
        }

        public void Clear()
        {
            lock (gate) data.Clear();
        }
    }
}
