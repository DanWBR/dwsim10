//    The anchored property list of a vessel (issue #155).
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

using System.Collections.Generic;
using System.Linq;
using DWSIM.Automation.FluentAPI;
using DWSIM.Drawing.SkiaSharp;
using NUnit.Framework;

namespace DWSIM.FluentAPI.Tests
{
    [TestFixture]
    public class AnchoredListTest
    {
        [Test]
        public void AVesselsListFollowsTheSelectionOutsideDynamicMode()
        {
            var fs = Flowsheet.Create("AnchoredList").WithCompounds("Methane", "Water").WithPropertyPackage(PropertyPackages.PengRobinson);
            var feed = fs.AddMaterialStream("FEED1").At(40.0.Celsius(), 2000000.0.Pascal()).WithMassFlow(3.0.KgPerSecond())
                .WithComposition(c => c.Mole("Methane", 0.9).Mole("Water", 0.1));
            var gas = fs.AddMaterialStream("GAS");
            var liquid = fs.AddMaterialStream("LIQ");
            fs.AddSeparator("V-1").ConnectFeed(feed, 0).ConnectProduct(gas, 0).ConnectProduct(liquid, 1);
            fs.Solve();
            var vessel = fs.Inner.SimulationObjects.Values.Single(o => o.GraphicObject.Tag == "V-1");
            var extra = (IDictionary<string, object>)vessel.ExtraProperties;
            var dynamic = extra.Keys.Where(k => ((IDictionary<string, object>)vessel.ExtraPropertiesDescriptions).ContainsKey(k)).ToList();
            Assume.That(dynamic.Count, Is.GreaterThan(10), "the vessel carries its dynamic parameters as extra properties");

            // the user cleared the selection for the vessel
            fs.Inner.FlowsheetOptions.VisibleProperties[vessel.GetType().Name] = new List<string>();
            Assert.That(GraphicsSurface.AnchoredListProperties(vessel), Is.Empty, "an empty selection shows an empty list");

            // a property of the user's own, without a description, still shows
            extra["MyNote"] = 1.0;
            Assert.That(GraphicsSurface.AnchoredListProperties(vessel), Is.EqualTo(new[] { "MyNote" }));

            // in dynamic mode the dynamic parameters come back, as on the floating table
            fs.Inner.DynamicMode = true;
            Assert.That(GraphicsSurface.AnchoredListProperties(vessel).Count, Is.EqualTo(dynamic.Count + 1));
        }
    }
}
