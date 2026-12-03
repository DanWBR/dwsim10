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
using DWSIM.Interfaces;
using Newtonsoft.Json;

namespace DWSIM.Extensions.SolidCraft
{
    /// <summary>
    /// The size of an item in the 3D model, in the item's own frame (before its turn), mm: the
    /// length along X, the width along Y and the height of its top above the ground. These are the
    /// sizes of the envelope the nozzles sit on, so a vessel's diameter is its shell, without the
    /// ladders and platforms.
    /// </summary>
    public class ItemSize
    {
        public double L, W, H;

        /// <summary>
        /// The unit operation was added in the 3D window, so it takes the sizes the user gives the
        /// item there, when it has dimensions that can be set (a vessel, a tank).
        /// </summary>
        public bool From3D;

        [JsonIgnore]
        public bool Valid => L > 0 && W > 0 && H > 0 && !double.IsInfinity(L + W + H) && !double.IsNaN(L + W + H);
    }

    /// <summary>
    /// The sizes of the items, kept with the simulation in the flowsheet's extra properties and
    /// keyed by the object name. The unit operations only give the first, approximate size of an
    /// item: once the item is placed in the 3D window, the window keeps its size here, the user may
    /// change it to match the real equipment, and it follows the flowsheet again only when the user
    /// asks for it. An item without a size here takes it from its unit operation.
    /// </summary>
    public static class PlantSizes
    {
        public const string Key = "SolidCraftSizes";

        public static Dictionary<string, ItemSize> Load(IFlowsheet fs)
        {
            var result = new Dictionary<string, ItemSize>();
            var text = Text(fs);
            if (text == null) return result;
            try
            {
                var saved = JsonConvert.DeserializeObject<Dictionary<string, ItemSize>>(text);
                if (saved != null) foreach (var kv in saved) if (kv.Value != null && kv.Value.Valid) result[kv.Key] = kv.Value;
            }
            catch (Exception)
            {
                // sizes that cannot be read are no sizes: the unit operations size the items again
            }
            return result;
        }

        public static void Save(IFlowsheet fs, Dictionary<string, ItemSize> sizes)
        {
            var props = fs?.ExtraProperties as IDictionary<string, object>;
            if (props == null) return;
            if (sizes == null || sizes.Count == 0) props.Remove(Key);
            else props[Key] = JsonConvert.SerializeObject(sizes);
        }

        /// <summary>The sizes as saved (for the window's undo), or null.</summary>
        public static string Text(IFlowsheet fs)
        {
            var props = fs?.ExtraProperties as IDictionary<string, object>;
            object value;
            return props != null && props.TryGetValue(Key, out value) && value != null ? value.ToString() : null;
        }

        public static void SetText(IFlowsheet fs, string text)
        {
            var props = fs?.ExtraProperties as IDictionary<string, object>;
            if (props == null) return;
            if (text == null) props.Remove(Key);
            else props[Key] = text;
        }
    }
}
