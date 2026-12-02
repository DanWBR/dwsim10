using System;
using System.Collections.Generic;
using System.Linq;
using DWSIM.Interfaces;
using Newtonsoft.Json;

namespace DWSIM.Reports
{
    /// <summary>
    /// The report definitions of a simulation. They live in the extra properties of the flowsheet
    /// as one JSON text, so they are saved and loaded with the simulation file by every program
    /// that opens it.
    /// </summary>
    public static class ReportStore
    {
        public const string Key = "ReportDefinitions";

        public static List<ReportDefinition> Load(IFlowsheet flowsheet)
        {
            var list = new List<ReportDefinition>();
            var bag = flowsheet?.ExtraProperties as IDictionary<string, object>;
            if (bag == null || !bag.TryGetValue(Key, out var value) || value == null) return list;
            try
            {
                var json = value as string ?? Convert.ToString(value);
                foreach (var text in JsonConvert.DeserializeObject<List<string>>(json) ?? new List<string>())
                    list.Add(ReportDefinition.FromJson(text));
            }
            catch { }
            return list;
        }

        public static void Save(IFlowsheet flowsheet, IEnumerable<ReportDefinition> definitions)
        {
            var bag = flowsheet?.ExtraProperties as IDictionary<string, object>;
            if (bag == null) return;
            var texts = (definitions ?? Enumerable.Empty<ReportDefinition>()).Where(d => d != null).Select(d => d.ToJson()).ToList();
            if (texts.Count == 0) bag.Remove(Key);
            else bag[Key] = JsonConvert.SerializeObject(texts);
        }

        /// <summary>The saved definition of the given name, or null.</summary>
        public static ReportDefinition Find(IFlowsheet flowsheet, string name)
        {
            return Load(flowsheet).FirstOrDefault(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Removes the saved definition of the given name.</summary>
        public static void Remove(IFlowsheet flowsheet, string name)
        {
            var list = Load(flowsheet);
            if (list.RemoveAll(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)) > 0) Save(flowsheet, list);
        }

        /// <summary>A name that the saved definitions do not use yet: the given one, or the given one with a number.</summary>
        public static string FreeName(IEnumerable<ReportDefinition> definitions, string name)
        {
            var used = new HashSet<string>((definitions ?? Enumerable.Empty<ReportDefinition>()).Select(d => d.Name ?? ""), StringComparer.OrdinalIgnoreCase);
            name = string.IsNullOrWhiteSpace(name) ? "Report" : name.Trim();
            if (!used.Contains(name)) return name;
            for (var i = 2; ; i++) if (!used.Contains(name + " " + i)) return name + " " + i;
        }

        /// <summary>Saves a definition in the simulation, in place of the one with the same name.</summary>
        public static void Put(IFlowsheet flowsheet, ReportDefinition definition)
        {
            var list = Load(flowsheet);
            var i = list.FindIndex(d => string.Equals(d.Name, definition.Name, StringComparison.OrdinalIgnoreCase));
            if (i >= 0) list[i] = definition;
            else list.Add(definition);
            Save(flowsheet, list);
        }
    }
}
