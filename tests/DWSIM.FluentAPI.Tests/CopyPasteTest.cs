//    Copy, paste and clone of objects with their data (issues #154 and #156).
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

using System.Linq;
using DWSIM.Automation.FluentAPI;
using DWSIM.Interfaces;
using NUnit.Framework;

namespace DWSIM.FluentAPI.Tests
{
    [TestFixture]
    public class CopyPasteTest
    {
        private static Flowsheet Feed(string name)
        {
            var fs = Flowsheet.Create(name).WithCompounds("Methane", "Ethane", "Propane").WithPropertyPackage(PropertyPackages.PengRobinson);
            fs.AddMaterialStream("FEED1").At(40.0.Celsius(), 2000000.0.Pascal()).WithMassFlow(3.0.KgPerSecond())
                .WithComposition(c => c.Mole("Methane", 0.7).Mole("Ethane", 0.2).Mole("Propane", 0.1));
            fs.Solve();
            return fs;
        }

        private static IMaterialStream Stream(Flowsheet fs, string tag) =>
            (IMaterialStream)fs.Inner.SimulationObjects.Values.Single(o => o.GraphicObject.Tag == tag);

        [Test]
        public void APastedStreamCarriesTheDataOfTheCopiedOne()
        {
            var fs = Feed("CopyPaste");
            var feed = Stream(fs, "FEED1");
            var packages = fs.Inner.PropertyPackages.Count;

            var pasted = ((DWSIM.FlowsheetBase.FlowsheetBase)fs.Inner).PasteObjectsXml(((DWSIM.FlowsheetBase.FlowsheetBase)fs.Inner).GetObjectsXml(new[] { ((ISimulationObject)feed).Name }), 40);
            Assert.That(pasted.Count, Is.EqualTo(1));
            var copy = (IMaterialStream)pasted[0];
            Assert.That(((ISimulationObject)copy).GraphicObject.Tag, Is.EqualTo("FEED1_copy"));
            Assert.That(((ISimulationObject)copy).GraphicObject.X, Is.EqualTo(((ISimulationObject)feed).GraphicObject.X + 40));
            Assert.That(copy.GetTemperature(), Is.EqualTo(feed.GetTemperature()).Within(1e-9));
            Assert.That(copy.GetPressure(), Is.EqualTo(feed.GetPressure()).Within(1e-9));
            Assert.That(copy.GetMassFlow(), Is.EqualTo(feed.GetMassFlow()).Within(1e-9));
            Assert.That(copy.GetOverallComposition(), Is.EqualTo(feed.GetOverallComposition()).Within(1e-12));
            Assert.That(((ISimulationObject)copy).PropertyPackage, Is.SameAs(((ISimulationObject)feed).PropertyPackage),
                "a paste in the same flowsheet uses its property package");
            Assert.That(fs.Inner.PropertyPackages.Count, Is.EqualTo(packages));
            Assert.That(fs.Inner.SimulationObjects.ContainsKey(((ISimulationObject)copy).Name), Is.True);

            // the copy solves on its own
            fs.Solve();
            Assert.That(copy.GetTemperature(), Is.EqualTo(313.15).Within(1e-6));

            // into another flowsheet the property package comes along as a copy
            var other = Flowsheet.Create("Other").WithCompounds("Methane", "Ethane", "Propane").WithPropertyPackage(PropertyPackages.PengRobinson);
            var before = other.Inner.PropertyPackages.Count;
            var moved = ((DWSIM.FlowsheetBase.FlowsheetBase)other.Inner).PasteObjectsXml(((DWSIM.FlowsheetBase.FlowsheetBase)fs.Inner).GetObjectsXml(new[] { ((ISimulationObject)feed).Name }), 40);
            Assert.That(moved.Single().GraphicObject.Tag, Is.EqualTo("FEED1"));
            Assert.That(other.Inner.PropertyPackages.Count, Is.EqualTo(before + 1));
            Assert.That(((ISimulationObject)moved.Single()).PropertyPackage.Tag, Does.EndWith(" (C)"));
            Assert.That(((IMaterialStream)moved.Single()).GetMassFlow(), Is.EqualTo(3.0).Within(1e-9));
        }
    }
}
