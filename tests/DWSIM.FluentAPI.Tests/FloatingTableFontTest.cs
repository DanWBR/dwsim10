//    The font size of the floating property tables (issue #157).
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
using System.IO;
using System.Linq;
using DWSIM.Automation.FluentAPI;
using DWSIM.Drawing.SkiaSharp.GraphicObjects.Tables;
using NUnit.Framework;
using SkiaSharp;

namespace DWSIM.FluentAPI.Tests
{
    [TestFixture]
    public class FloatingTableFontTest
    {
        /// <summary>The size of the floating table of an object, drawn at zoom 1 as the flowsheet draws it on hover.</summary>
        private static (double Width, double Height, double Font) Draw(DWSIM.Interfaces.ISimulationObject obj)
        {
            var owner = obj;
            var table = new FloatingTableGraphic(ref owner, 0, 0) { Owner = obj, Tag = obj.Name, HeaderText = obj.GraphicObject.Tag, AdditionalInfo = 1.0f };
            using (var surface = SKSurface.Create(new SKImageInfo(2000, 2000)))
                table.Draw(surface.Canvas);
            return (table.Width, table.Height, table.FontSize);
        }

        [Test]
        public void TheFloatingTableFollowsItsFontSizeSetting()
        {
            var fs = Flowsheet.Create("FloatingFont").WithCompound("Water").WithPropertyPackage(PropertyPackages.SteamTables);
            fs.AddMaterialStream("FEED1").At(25.0.Celsius(), 101325.0.Pascal()).WithMassFlow(1.0.KgPerSecond());
            fs.Solve();
            var options = fs.Inner.FlowsheetOptions;
            var feed = fs.Inner.SimulationObjects.Values.Single(o => o.GraphicObject.Tag == "FEED1");

            // a headless flowsheet doesn't pick the properties the GUI shows; three rows are enough
            options.VisibleProperties[feed.GetType().Name] = new System.Collections.Generic.List<string> { "PROP_MS_0", "PROP_MS_1", "PROP_MS_2" };

            Assert.That(options.FloatingTableFontSize, Is.EqualTo(11.0), "the default keeps the tables as they were");
            var normal = Draw(feed);
            options.FloatingTableFontSize = 16.0;
            var large = Draw(feed);
            TestContext.WriteLine("11 pt: " + normal + "; 16 pt: " + large);
            Assert.That(large.Font / normal.Font, Is.EqualTo(16.0 / 11.0).Within(1e-6));
            Assert.That(large.Height, Is.GreaterThan(normal.Height * 1.3));
            Assert.That(large.Width, Is.GreaterThan(normal.Width * 1.3));

            // the setting is saved with the flowsheet
            var path = Path.Combine(Path.GetTempPath(), "dwsim-floating-font-" + Guid.NewGuid().ToString("N") + ".dwxmz");
            try
            {
                fs.Save(path);
                var back = Flowsheet.Load(path);
                Assert.That(back.Inner.FlowsheetOptions.FloatingTableFontSize, Is.EqualTo(16.0));
            }
            finally { try { File.Delete(path); } catch (Exception) { } }
        }
    }
}
