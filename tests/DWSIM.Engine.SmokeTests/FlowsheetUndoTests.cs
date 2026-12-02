//    Undo and redo of object deletions.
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
using System.Linq;
using DWSIM.Automation.FluentAPI;
using DWSIM.Drawing.SkiaSharp;
using DWSIM.Interfaces;
using NUnit.Framework;
using FluentFlowsheet = DWSIM.Automation.FluentAPI.Flowsheet;

namespace DWSIM.Engine.SmokeTests
{
    /// <summary>
    /// Undo of a stream deletion in the cross-platform interface brought back only the connector lines, which
    /// stayed on the canvas without an owner, and the stream itself didn't reappear (issue #153). The restore
    /// rebuilt the flowsheet's dictionary of graphic objects but not the list the surface draws, and each
    /// disconnection inside the deletion registered an undo step of its own, so one Undo went back only to the
    /// middle of the deletion.
    /// https://github.com/DanWBR/dwsim11/issues/153
    /// </summary>
    [TestFixture]
    public class FlowsheetUndoTests
    {
        [OneTimeSetUp]
        public void Setup()
        {
            DWSIM.GlobalSettings.Settings.AutomationMode = true;
            DWSIM.GlobalSettings.Settings.InspectorEnabled = false;
            DWSIM.GlobalSettings.Settings.CultureInfo = "en";
        }

        // FEED1 + FEED2 -> MIX-1 -> S-1 -> SPL-1 -> P1, P2
        private static DWSIM.FlowsheetBase.FlowsheetBase Build()
        {
            var fs = FluentFlowsheet.Create("undo").WithCompounds("Water", "Ethanol").WithPropertyPackage(PropertyPackages.NRTL);
            var f1 = fs.AddMaterialStream("FEED1").At(25.0.Celsius(), (1e5).Pascal()).SetCompoundMolarFlow("Water", 1.0);
            var f2 = fs.AddMaterialStream("FEED2").At(25.0.Celsius(), (1e5).Pascal()).SetCompoundMolarFlow("Ethanol", 1.0);
            var mix = fs.AddMixer("MIX-1").ConnectFeed(f1, 0).ConnectFeed(f2, 1);
            var s = fs.AddMaterialStream("S-1");
            var spl = fs.AddSplitter("SPL-1");
            fs.Inner.ConnectObjects(mix.Object.GraphicObject, s.Object.GraphicObject, 0, 0);
            fs.Inner.ConnectObjects(s.Object.GraphicObject, spl.Object.GraphicObject, 0, 0);
            fs.Inner.ConnectObjects(spl.Object.GraphicObject, fs.AddMaterialStream("P1").Object.GraphicObject, 0, 0);
            fs.Inner.ConnectObjects(spl.Object.GraphicObject, fs.AddMaterialStream("P2").Object.GraphicObject, 1, 0);
            var fb = (DWSIM.FlowsheetBase.FlowsheetBase)fs.Inner;
            fb.Options.EnabledUndoRedo = true;
            return fb;
        }

        private static IGraphicObject ByTag(DWSIM.FlowsheetBase.FlowsheetBase fb, string tag) =>
            fb.GraphicObjects.Values.SingleOrDefault(g => g.Tag == tag);

        private static IGraphicObject Upstream(IGraphicObject g) =>
            g.InputConnectors[0].IsAttached ? g.InputConnectors[0].AttachedConnector.AttachedFrom : null;

        private static IGraphicObject Downstream(IGraphicObject g) =>
            g.OutputConnectors[0].IsAttached ? g.OutputConnectors[0].AttachedConnector.AttachedTo : null;

        // the surface draws every object of the flowsheet once, and only the connectors of its connections
        private static void AssertCanvasMatchesFlowsheet(DWSIM.FlowsheetBase.FlowsheetBase fb, int connections)
        {
            var drawn = ((GraphicsSurface)fb.GetSurface()).DrawingObjects;
            var objects = drawn.Where(d => !d.IsConnector).ToList();
            var connectors = drawn.Where(d => d.IsConnector).ToList();
            Assert.That(objects.Select(o => o.Name), Is.EquivalentTo(fb.GraphicObjects.Keys), "the canvas shows the objects of the flowsheet");
            Assert.That(connectors.Count, Is.EqualTo(connections), "one connector per connection, none left over");
        }

        [Test]
        public void UndoOfAStreamDeletionRestoresTheStreamAndItsConnections()
        {
            var fb = Build();
            AssertCanvasMatchesFlowsheet(fb, 6);

            int steps = fb.UndoStack.Count;
            fb.DeleteSelectedObject(null, EventArgs.Empty, ByTag(fb, "S-1"), false);
            Assert.That(ByTag(fb, "S-1"), Is.Null);
            Assert.That(fb.UndoStack.Count, Is.EqualTo(steps + 1), "one deletion is one undo step");
            AssertCanvasMatchesFlowsheet(fb, 4);

            fb.ProcessUndo();
            Assert.That(fb.Options.EnabledUndoRedo, Is.True);
            var s1 = ByTag(fb, "S-1");
            Assert.That(s1, Is.Not.Null, "the stream comes back");
            Assert.That(fb.SimulationObjects.ContainsKey(s1.Name), Is.True);
            Assert.That(Upstream(s1)?.Tag, Is.EqualTo("MIX-1"));
            Assert.That(Downstream(s1)?.Tag, Is.EqualTo("SPL-1"));
            AssertCanvasMatchesFlowsheet(fb, 6);

            fb.ProcessRedo();
            Assert.That(ByTag(fb, "S-1"), Is.Null, "redo deletes it again");
            AssertCanvasMatchesFlowsheet(fb, 4);

            fb.ProcessUndo();
            Assert.That(ByTag(fb, "S-1"), Is.Not.Null);
            AssertCanvasMatchesFlowsheet(fb, 6);

            // undo keeps working for the next deletion
            fb.DeleteSelectedObject(null, EventArgs.Empty, ByTag(fb, "P1"), false);
            Assert.That(ByTag(fb, "P1"), Is.Null);
            AssertCanvasMatchesFlowsheet(fb, 5);
            fb.ProcessUndo();
            Assert.That(Upstream(ByTag(fb, "P1"))?.Tag, Is.EqualTo("SPL-1"));
            AssertCanvasMatchesFlowsheet(fb, 6);
        }
    }
}
