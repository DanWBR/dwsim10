using System.Collections.Generic;

namespace DWSIM.Reports
{
    /// <summary>An object or a property that a section entry may name, for the report window to list.</summary>
    public sealed class ReportChoice
    {
        public string Id = "";
        public string Label = "";
        /// <summary>The title that the window puts the choice under (the phase of a stream property).</summary>
        public string Group = "";

        public ReportChoice() { }
        public ReportChoice(string id, string label, string group = "") { Id = id; Label = label; Group = group; }

        public override string ToString() => string.IsNullOrEmpty(Group) ? Label : Group + ": " + Label;
    }

    public enum ReportOptionKind { Flag, Choice, Text, Number }

    /// <summary>An option of a section (<see cref="ReportSectionEntry.Options"/>), for the report window to edit.</summary>
    public sealed class ReportOptionInfo
    {
        public string Name = "";
        public string Label = "";
        public ReportOptionKind Kind = ReportOptionKind.Text;
        /// <summary>The values of a <see cref="ReportOptionKind.Choice"/>.</summary>
        public List<string> Choices = new List<string>();
        /// <summary>The value in force when the entry does not set the option.</summary>
        public string Default = "";

        public ReportOptionInfo() { }
        public ReportOptionInfo(string name, string label, ReportOptionKind kind, string fallback, params string[] choices)
        {
            Name = name; Label = label; Kind = kind; Default = fallback ?? "";
            if (choices != null) Choices.AddRange(choices);
        }
    }

    /// <summary>What the report window may edit in an entry of a section.</summary>
    public sealed class ReportSectionSchema
    {
        /// <summary>The objects that the entry may name. When the list is empty, the section does not choose objects.</summary>
        public List<ReportChoice> Objects = new List<ReportChoice>();
        /// <summary>The properties that the entry may name. When the list is empty, the section does not choose properties.</summary>
        public List<ReportChoice> Properties = new List<ReportChoice>();
        /// <summary>The properties in force when the entry does not name any.</summary>
        public List<string> DefaultProperties = new List<string>();
        public List<ReportOptionInfo> Options = new List<ReportOptionInfo>();
    }
}
