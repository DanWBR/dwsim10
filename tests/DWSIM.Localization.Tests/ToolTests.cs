//    Tests for the extraction, the merge and the check of tools/DWSIM.L10n.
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
using DWSIM.Tools.L10n;
using NUnit.Framework;

namespace DWSIM.Localization.Tests
{
    [TestFixture]
    public class ScannerTests
    {
        private static SourceScanner Scanner()
        {
            var config = new Config
            {
                Calls =
                {
                    new CallSpec { Name = "L10n.T" },
                    new CallSpec { Name = "L10n.N", Args = new List<int> { 0, 1 }, Kind = "plural" },
                    new CallSpec { Name = "L10n.Key", Args = new List<int> { 0, 1 }, Kind = "key" },
                    new CallSpec { Name = "CreateAndAddLabelRow", Args = new List<int> { 1 } },
                },
                Properties = { "Text", "Header" },
                XamlAttributes = { "Text", "Header", "ToolTip.Tip" },
                XamlTextElements = { "TextBlock" },
            };
            return new SourceScanner(config);
        }

        private static List<string> Ids(string file, string code)
        {
            return Scanner().Scan(file, code).Select(f => f.Context == null ? f.Id : f.Context + "|" + f.Id).ToList();
        }

        [Test]
        public void CSharpCallsAssignmentsAndLocalize()
        {
            var code = @"
class A {
    void F() {
        var a = L10n.T(""Pressure"");
        var b = L10n.T(""Stream {0}"", name);
        label.Text = ""Temperature"";
        var w = new Window { Title = ""Ignored"", Header = ""Results"", };
        if (box.Text == ""compare"") { }
        bool same = box.Text != ""other"";
        var e = $""Built {x}"";
        label.Text = ""Joined "" + x;
        var l = ""Calculate"".Localize();
        // L10n.T(""In a comment"")
        /* label.Text = ""Block comment""; */
        var s = ""L10n.T(\""In a string\"")"";
        var v = @""Verbatim """"quoted"""""";
        var c = '""';
        var after = L10n.T(""After the char"");
        var n = L10n.N(""One file"", ""{0} files"", k);
        var k2 = L10n.Key(""Strings/Saving"", ""Saving..."");
        page.CreateAndAddLabelRow(container, ""Inlet Streams"");
        var raw = L10n.T(@""Escapes \n stay"");
    }
}";
            var ids = Ids("A.cs", code);
            Assert.That(ids, Is.EquivalentTo(new[]
            {
                "Pressure", "Stream {0}", "Temperature", "Results", "Calculate", "After the char",
                "One file", "Strings/Saving|Saving...", "Inlet Streams", "Escapes \\n stay",
            }));
        }

        [Test]
        public void ListArgumentsAndLiteralFiles()
        {
            var config = new Config
            {
                Calls = { new CallSpec { Name = "CreateAndAddDropDownRow", Args = new List<int> { 0 }, ListArgs = new List<int> { 1 } } },
            };
            var scanner = new SourceScanner(config);
            var code = "p.CreateAndAddDropDownRow(\"Basis\", new List<string> { \"Molar\", \"Mass\" }, 0, null);";
            Assert.That(scanner.Scan("A.cs", code).Select(f => f.Id), Is.EquivalentTo(new[] { "Basis", "Molar", "Mass" }));

            var names = "static class N { static string[] A = { \"Streams\", \"Pressure Changers\", \"-\" }; }";
            Assert.That(scanner.ScanAllLiterals("N.cs", names).Select(f => f.Id), Is.EqualTo(new[] { "Streams", "Pressure Changers" }));
        }

        [Test]
        public void TheScannerSaysWhereItLeftATextOut()
        {
            var scanner = Scanner();
            scanner.Scan("W.cs", "class W {\n  void F() {\n    label.Text = \"Joined \" + x;\n  }\n}");
            Assert.That(scanner.Skipped, Is.EqualTo(1));
            Assert.That(scanner.SkippedAt, Is.EqualTo(new[] { "W.cs:3: label.Text = \"Joined \" + x;" }));
        }

        [Test]
        public void LiteralsJoinedByTheDesignerAreOneText()
        {
            var config = new Config
            {
                Calls = { new CallSpec { Name = "MessageBox.Show", Args = new List<int> { 0, 1 } } },
                Properties = { "Text" },
                Lookups = { "GetString" },
            };
            var scanner = new SourceScanner(config);
            var vb = "Me.Label1.Text = \"Enter one compound per line. Missing data \" &\r\n" +
                     "    \"will be estimated.\"\r\n" +
                     "Me.Label2.Text = \"Long \" & _\r\n    \"text\"\r\n" +
                     "Me.Label3.Text = \"Joined \" & x\r\n" +
                     "MessageBox.Show(\"First \" & \"part\", \"Title\")\r\n" +
                     "Me.ToolTip1.SetToolTip(Me.Label4, resources.GetString(\"Label4.ToolTip\"))\r\n" +
                     "MessageBox.Show(resources.GetString(\"Key\"), \"Caption\")\r\n" +
                     "x &= \"not\"\r\n";
            Assert.That(scanner.Scan("A.vb", vb).Select(f => f.Id), Is.EquivalentTo(new[]
            {
                "Enter one compound per line. Missing data will be estimated.", "Long text", "First part", "Title", "Caption",
            }));
            Assert.That(scanner.SkippedAt, Is.EqualTo(new[] { "A.vb:5: Me.Label3.Text = \"Joined \" & x" }));

            var cs = "label.Text = \"One \" +\n  \"two\";\nMessageBox.Show(\"A \" + name);";
            Assert.That(new SourceScanner(config).Scan("A.cs", cs).Select(f => f.Id), Is.EqualTo(new[] { "One two" }));
        }

        [Test]
        public void TextMembersGiveTheTextTheyReturn()
        {
            var config = new Config { TextMembers = { "DisplayText", "Description" } };
            var cs = "public string DisplayText => \"Digital Twin\";\n" +
                     "public string Description { get { return \"Runs the model\"; } }\n" +
                     "public string DisplayText { get; } = \"Pipe Network\";\n" +
                     "public string Description => \"Item \" + n;\n" +
                     "var x = item.DisplayText == \"Other\";\n";
            var scanner = new SourceScanner(config);
            Assert.That(scanner.Scan("A.cs", cs).Select(f => f.Id), Is.EquivalentTo(new[] { "Digital Twin", "Runs the model", "Pipe Network" }));
            Assert.That(scanner.Skipped, Is.EqualTo(1));

            var vb = "Public ReadOnly Property DisplayText As String Implements IExtender.DisplayText\r\n" +
                     "    Get\r\n        Return \"Solution Inspector\"\r\n    End Get\r\nEnd Property\r\n" +
                     "Public ReadOnly Property Description As String\r\n" +
                     "    Get\r\n        Return _description\r\n    End Get\r\nEnd Property\r\n" +
                     "Function F() As String\r\n    Return \"not a member\"\r\nEnd Function\r\n";
            Assert.That(new SourceScanner(config).Scan("A.vb", vb).Select(f => f.Id), Is.EqualTo(new[] { "Solution Inspector" }));
        }

        [Test]
        public void DomainTextMembersAddToTheOnesOfTheFile()
        {
            var config = new Config { TextMembers = { "DisplayText" } };
            var domain = config.WithTextMembers(new[] { "DisplayName" });
            var cs = "public string DisplayName => \"Stream Table\";\npublic string DisplayText => \"Tools\";\n";
            Assert.That(new SourceScanner(config).Scan("A.cs", cs).Select(f => f.Id), Is.EqualTo(new[] { "Tools" }));
            Assert.That(new SourceScanner(domain).Scan("A.cs", cs).Select(f => f.Id), Is.EquivalentTo(new[] { "Stream Table", "Tools" }));
            Assert.That(config.TextMembers, Is.EqualTo(new[] { "DisplayText" }));
        }

        [Test]
        public void FormResxGivesTheTextsTheFormShowsInEnglish()
        {
            var dir = Path.Combine(Path.GetTempPath(), "dwsim-formresx-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string Resx(params string[] entries) =>
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<root>\n" + string.Concat(entries) + "</root>\n";
            string Data(string name, string value, string type = null) =>
                "  <data name=\"" + name + "\"" + (type == null ? "" : " type=\"" + type + "\"") + " xml:space=\"preserve\"><value>" + value + "</value></data>\n";
            try
            {
                File.WriteAllText(Path.Combine(dir, "Form1.resx"), Resx(
                    Data("$this.Localizable", "True", "System.Boolean, mscorlib"),
                    Data("Label1.Text", "Tipo do Objeto:"),
                    Data("Label2.Text", "Only in the neutral file"),
                    Data("Label3.Text", "Label3"),
                    Data("ToolStrip1.Text", "ToolStrip1"),
                    Data("Label1.Size", "100, 20", "System.Drawing.Size, System.Drawing"),
                    Data("Button1.ToolTip1", "Saves the file"),
                    Data("Column1.HeaderText", "Value"),
                    Data("Label1.Name", "Label1")));
                File.WriteAllText(Path.Combine(dir, "Form1.en.resx"), Resx(Data("Label1.Text", "Object Type:"), Data("$this.Text", "Add Utility")));
                File.WriteAllText(Path.Combine(dir, "Form2.resx"), Resx(Data("Label1.Text", "Not localizable")));

                Assert.That(SourceScanner.ScanFormResx(Path.Combine(dir, "Form1.resx")).Select(f => f.Id), Is.EquivalentTo(new[]
                {
                    "Object Type:", "Only in the neutral file", "Saves the file", "Value", "Add Utility",
                }));
                Assert.That(SourceScanner.ScanFormResx(Path.Combine(dir, "Form2.resx")), Is.Empty);

                // with a Designer file, the entries of controls it doesn't read are left out
                File.WriteAllText(Path.Combine(dir, "Form1.Designer.vb"),
                    "resources.ApplyResources(Me.Label1, \"Label1\")\r\n" +
                    "resources.ApplyResources(Me.Column1, \"Column1\")\r\n" +
                    "Me.ToolTip2.SetToolTip(Me.Button1, resources.GetString(\"Button1.ToolTip2\"))\r\n");
                Assert.That(SourceScanner.ScanFormResx(Path.Combine(dir, "Form1.resx")).Select(f => f.Id), Is.EquivalentTo(new[]
                {
                    "Object Type:", "Value", "Add Utility",
                }));
                Assert.That(SourceScanner.IsCultureResx("Form1.en.resx"), Is.True);
                Assert.That(SourceScanner.IsCultureResx("Form1.pt-BR.resx"), Is.True);
                Assert.That(SourceScanner.IsCultureResx("EditingForm_HeatExchanger.resx"), Is.False);
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void CSharpKeepsTheEscapesOfRegularStrings()
        {
            Assert.That(Ids("A.cs", "x.Text = \"Line\\nTwo \\\"q\\\" \\u00e9\";"), Is.EqualTo(new[] { "Line\nTwo \"q\" é" }));
        }

        [Test]
        public void CSharpTakesThePluralTogether()
        {
            var found = Scanner().Scan("A.cs", "L10n.N(\"One file\", \"{0} files\", n);");
            Assert.That(found.Single().IdPlural, Is.EqualTo("{0} files"));
        }

        [Test]
        public void CSharpReadsTheNoteForTheTranslator()
        {
            var found = Scanner().Scan("A.cs", "// L10n: the verb, not the noun\nvar a = L10n.T(\"Flash\");");
            Assert.That(found.Single().Comment, Is.EqualTo("the verb, not the noun"));
        }

        [Test]
        public void VisualBasicAssignmentsOnlyAtTheStartOfAStatement()
        {
            var code = "Me.Label1.Text = \"Hello\"\r\n" +
                       "        If TextBox1.Text = \"no\" Then\r\n" +
                       "        .Header = \"In a With\"\r\n" +
                       "        ' Label2.Text = \"commented\"\r\n" +
                       "        Dim q = L10n.T(\"Say \"\"hi\"\"\")\r\n" +
                       "        Dim ch = \"x\"c\r\n" +
                       "        Label3.Text = \"Joined \" & x\r\n" +
                       "        Dim i = $\"Built {x}\"\r\n" +
                       "        REM Label4.Text = \"rem\"\r\n";
            Assert.That(Ids("A.vb", code), Is.EquivalentTo(new[] { "Hello", "In a With", "Say \"hi\"" }));
        }

        [Test]
        public void XamlAttributesMarkupAndText()
        {
            var xaml = @"<Window xmlns=""https://github.com/avaloniaui"" xmlns:l=""using:X"" Title=""Settings"">
  <StackPanel>
    <TextBlock Text=""{Binding Name}"" />
    <TextBlock Text=""{l:T 'Don''t save'}"" />
    <Button Content=""Ignored"" ToolTip.Tip=""Saves the file"" />
    <TextBlock>Plain text</TextBlock>
    <TextBlock Text=""42"" />
  </StackPanel>
</Window>";
            Assert.That(Ids("A.axaml", xaml), Is.EquivalentTo(new[] { "Don't save", "Saves the file", "Plain text" }));
        }
    }

    [TestFixture]
    public class MergeAndCheckTests
    {
        private static PoFile Template()
        {
            return PoFile.Parse(
                "msgid \"Pressure\"\nmsgstr \"\"\n\n" +
                "msgid \"New text\"\nmsgstr \"\"\n\n" +
                "msgctxt \"Strings/Saving\"\nmsgid \"Saving the file...\"\nmsgstr \"\"\n\n" +
                "#, csharp-format\nmsgid \"Stream {0} at {1} K\"\nmsgstr \"\"\n\n" +
                "msgid \"One file\"\nmsgid_plural \"{0} files\"\nmsgstr[0] \"\"\nmsgstr[1] \"\"\n");
        }

        private static PoFile Old()
        {
            return PoFile.Parse(
                "msgid \"\"\nmsgstr \"Language: pt-BR\\n\"\n\n" +
                "# checked by Daniel\nmsgid \"Pressure\"\nmsgstr \"Pressão\"\n\n" +
                "msgctxt \"Strings/Saving\"\nmsgid \"Saving...\"\nmsgstr \"Salvando...\"\n\n" +
                "msgid \"Stream {0} at {1} K\"\nmsgstr \"Corrente {0} a {2} K\"\n\n" +
                "msgid \"Removed\"\nmsgstr \"Removido\"\n\n" +
                "msgid \"Removed and empty\"\nmsgstr \"\"\n");
        }

        [Test]
        public void MergeKeepsTranslationsAndMarksChangedKeysFuzzy()
        {
            var merged = Commands.MergeOne(Template(), Old(), "pt-BR", "ui", out var added, out var fuzzied, out var obsoleted);
            Assert.That(added, Is.EqualTo(2));
            Assert.That(fuzzied, Is.EqualTo(1));
            Assert.That(obsoleted, Is.EqualTo(1));
            Assert.That(merged.GetHeader("Plural-Forms"), Is.EqualTo("nplurals=2; plural=(n > 1);"));

            var byId = merged.Entries.Where(e => !e.Obsolete).ToDictionary(e => e.Id);
            Assert.That(byId["Pressure"].Translation, Is.EqualTo("Pressão"));
            Assert.That(byId["Pressure"].TranslatorComments, Is.EqualTo(new[] { "checked by Daniel" }));
            Assert.That(byId["New text"].Translation, Is.EqualTo(""));
            Assert.That(byId["Saving the file..."].IsFuzzy, Is.True);
            Assert.That(byId["Saving the file..."].PreviousId, Is.EqualTo("Saving..."));
            Assert.That(byId["Saving the file..."].Translation, Is.EqualTo("Salvando..."));
            Assert.That(byId["One file"].Strings, Has.Count.EqualTo(2));
            Assert.That(merged.Entries.Single(e => e.Obsolete).Id, Is.EqualTo("Removed"));

            // a second merge doesn't change the file
            var again = Commands.MergeOne(Template(), PoFile.Parse(merged.ToText()), "pt-BR", "ui", out _, out _, out _);
            Assert.That(again.ToText(), Is.EqualTo(merged.ToText()));
        }

        [Test]
        public void AChineseCatalogKeepsOnePluralForm()
        {
            var old = PoFile.Parse("msgid \"\"\nmsgstr \"Language: zh-CN\\n\"\n\n" +
                "msgid \"One file\"\nmsgid_plural \"{0} files\"\nmsgstr[0] \"{0} 个文件\"\n");
            var merged = Commands.MergeOne(Template(), old, "zh-CN", "ui", out _, out _, out _);
            Assert.That(merged.GetHeader("Plural-Forms"), Is.EqualTo("nplurals=1; plural=0;"));
            var text = merged.ToText();
            Assert.That(text, Does.Contain("msgstr[0] \"{0} 个文件\""));
            Assert.That(text, Does.Not.Contain("msgstr[1]"));
            Assert.That(PoFile.Parse(text).Entries.Single(e => e.Id == "One file").IsTranslated, Is.True);
        }

        [Test]
        public void CheckCountsAndFindsBrokenPlaceholders()
        {
            var merged = Commands.MergeOne(Template(), Old(), "pt-BR", "ui", out _, out _, out _);
            var r = new Commands.CheckResult();
            Commands.CheckOne(Template(), merged, null, r);
            Assert.That(r.Total, Is.EqualTo(5));
            Assert.That(r.Translated, Is.EqualTo(2));   // Pressure and the broken one
            Assert.That(r.Fuzzy, Is.EqualTo(1));
            Assert.That(r.Missing, Is.EqualTo(2));
            Assert.That(r.Errors.Single(), Does.Contain("{0} {2}"));
        }

        [Test]
        public void CheckAcceptsAPluralFormWithoutTheCount()
        {
            var po = PoFile.Parse("msgid \"One file\"\nmsgid_plural \"{0} files\"\nmsgstr[0] \"Um arquivo\"\nmsgstr[1] \"{0} arquivos\"\n");
            var r = new Commands.CheckResult();
            Commands.CheckOne(po, po, null, r);
            Assert.That(r.Errors, Is.Empty);
            Assert.That(r.Translated, Is.EqualTo(1));
        }

        [Test]
        public void TheGlossaryWarnsAboutAnotherTranslation()
        {
            var path = Path.Combine(Path.GetTempPath(), "dwsim-glossary-" + Guid.NewGuid().ToString("N") + ".tsv");
            File.WriteAllText(path, "en\tpt-BR\tnote\nreboiler\trefervedor|refervedores\t\n# comment\nheat exchanger\ttrocador de calor\t\n");
            try
            {
                var g = Glossary.Load(path);
                Assert.That(g.Check("Reboiler duty", "Carga do refervedor"), Is.Empty);
                Assert.That(g.Check("Two reboilers", "Dois refervedores"), Is.Empty);
                Assert.That(g.Check("Reboiler duty", "Carga do reboiler").Single(), Does.Contain("refervedor"));
                Assert.That(g.Check("Heat  exchanger", "Permutador").Single(), Does.Contain("trocador de calor"));
                Assert.That(g.Check("Prereboiler", "x"), Is.Empty);
            }
            finally { File.Delete(path); }
        }
    }
}
