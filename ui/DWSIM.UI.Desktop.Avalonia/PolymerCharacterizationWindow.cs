using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using DWSIM.Interfaces;
using DWSIM.Interfaces.Enums.GraphicObjects;
using DWSIM.Thermodynamics.BaseClasses;
using DWSIM.Thermodynamics.Streams;
using DWSIM.UI.Shared.Avalonia;
using DWSIM.Localization;

namespace DWSIM.UI.Desktop.Avalonia;

/// <summary>
/// Splits a polymer into pseudo-components along a molar-mass distribution (Schulz-Zimm or log-normal), so
/// a polydisperse polymer can be modelled with the equation of state as a mixture of cuts of the same
/// chemistry and different molar mass. The cuts share the base compound's CAS, so PC-SAFT reuses its
/// parameters and only the molar mass (segment number) differs. Mn and Mw are reproduced exactly.
/// </summary>
public class PolymerCharacterizationWindow : Window
{
    private readonly IFlowsheet _flowsheet;
    private string _baseName;
    private double _mn = 50000.0;
    private double _pdi = 2.0;
    private int _ncuts = 4;
    private DWSIM.Thermodynamics.Polymers.PolymerDistribution _dist = DWSIM.Thermodynamics.Polymers.PolymerDistribution.SchulzZimm;

    private readonly DataGrid _grid = new();
    private readonly ObservableCollection<CutRow> _rows = new();
    private readonly TextBlock _status = new() { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private Button _btnAdd;
    private List<ConstantProperties> _cuts = new();

    private List<string> _polymers = new();
    private string _segA, _segB;
    private double _massB = 30.0;
    private double _coMn = 100000.0;
    private bool _coAlt;

    private sealed class CutRow
    {
        public string Name { get; set; } = "";
        public double M { get; set; }
        public double Z { get; set; }
        public double W { get; set; }
    }

    public PolymerCharacterizationWindow(IFlowsheet flowsheet)
    {
        _flowsheet = flowsheet;
        Title = "Polymer Characterization";
        Width = 820;
        Height = 680;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        IconHelper.ApplyWindowIcon(this);
        Content = BuildContent();
    }

    private Control BuildContent()
    {
        _grid.IsReadOnly = true;
        _grid.AutoGenerateColumns = false;
        void AddCol(string header, string path, string fmt, double star)
        {
            _grid.Columns.Add(new DataGridTextColumn
            {
                Header = header,
                Binding = new global::Avalonia.Data.Binding(path) { StringFormat = fmt },
                Width = new DataGridLength(star, DataGridLengthUnitType.Star)
            });
        }
        AddCol("Pseudo-component", "Name", "{0}", 2.2);
        AddCol("Molar mass (g/mol)", "M", "{0:N0}", 1.2);
        AddCol("Mole fraction", "Z", "{0:N4}", 1.0);
        AddCol("Mass fraction", "W", "{0:N4}", 1.0);
        _grid.ItemsSource = _rows;

        // base polymer choices: available compounds whose formula reads as a repeat unit "(...)n"
        var polymers = _flowsheet.AvailableCompounds.Values
            .Where(c => !string.IsNullOrEmpty(c.Formula) && c.Formula.TrimEnd().EndsWith("n"))
            .Select(c => c.Name).OrderBy(c => c).ToList();
        if (polymers.Count == 0)
            polymers = _flowsheet.SelectedCompounds.Values.Select(c => c.Name).OrderBy(c => c).ToList();
        _baseName = polymers.FirstOrDefault() ?? "";
        _polymers = polymers;
        _segA = polymers.FirstOrDefault() ?? "";
        _segB = polymers.Count > 1 ? polymers[1] : _segA;

        var p = new AvaloniaEditorPanel { Width = 340 };
        p.CreateAndAddLabelRow("Polymer Characterization");
        p.CreateAndAddDescriptionRow("Cuts a polymer into pseudo-components along a molar-mass distribution (Schulz-Zimm or log-normal) so a polydisperse polymer can be modelled as a mixture of cuts of the same chemistry. A log-normal target needs enough cuts to reach the polydispersity (two cuts reach at most Mw/Mn = 2).");

        p.CreateAndAddDropDownRow("Base polymer", polymers, 0,
            (dd, e) => { if (dd.SelectedIndex >= 0 && dd.SelectedIndex < polymers.Count) _baseName = polymers[dd.SelectedIndex]; });

        p.CreateAndAddLabelRow("Distribution");
        var distNames = new List<string> { "Schulz-Zimm (Gamma)", "Log-normal" };
        p.CreateAndAddDropDownRow("Type", distNames, 0, (dd, e) =>
        {
            _dist = dd.SelectedIndex == 1
                ? DWSIM.Thermodynamics.Polymers.PolymerDistribution.LogNormal
                : DWSIM.Thermodynamics.Polymers.PolymerDistribution.SchulzZimm;
        });
        p.CreateAndAddTextBoxRow("N0", "Number-average Mn (g/mol)", _mn,
            (tb, e) => { if (double.TryParse(tb.Text, NumberStyles.Any, CultureInfo.CurrentCulture, out var v)) _mn = v; });
        p.CreateAndAddTextBoxRow("N4", "Polydispersity Mw / Mn", _pdi,
            (tb, e) => { if (double.TryParse(tb.Text, NumberStyles.Any, CultureInfo.CurrentCulture, out var v)) _pdi = v; });
        p.CreateAndAddNumericEditorRow("Number of cuts", _ncuts, 1, 12, 0,
            (nud, e) => { _ncuts = (int)(nud.Value ?? 4m); });

        p.CreateAndAddLabelRow("Actions");
        p.CreateAndAddButtonRow("Preview Cuts", null, (_, _) => Preview());
        _btnAdd = p.CreateAndAddButtonRow("Add Cuts to Simulation", null, (_, _) => AddToFlowsheet());
        _btnAdd.IsEnabled = false;

        p.CreateAndAddDescriptionRow("Each cut shares the base polymer CAS, so the equation of state reuses its parameters and only the molar mass (segment number) differs. The cut mole fractions are the polymer's relative distribution; set the feed with them once the cuts are added.");

        p.CreateAndAddLabelRow("Copolymer (PC-SAFT)");
        p.CreateAndAddDescriptionRow("Define a random or alternating copolymer of two repeat units. PC-SAFT models it at the segment level, reusing the two homopolymers' parameters. Add a PC-SAFT property package to the flowsheet first.");
        p.CreateAndAddDropDownRow("Repeat unit A", _polymers, Math.Max(0, _polymers.IndexOf(_segA)),
            (dd, e) => { if (dd.SelectedIndex >= 0 && dd.SelectedIndex < _polymers.Count) _segA = _polymers[dd.SelectedIndex]; });
        p.CreateAndAddDropDownRow("Repeat unit B", _polymers, Math.Max(0, _polymers.IndexOf(_segB)),
            (dd, e) => { if (dd.SelectedIndex >= 0 && dd.SelectedIndex < _polymers.Count) _segB = _polymers[dd.SelectedIndex]; });
        p.CreateAndAddTextBoxRow("N1", "Mass % of B", _massB,
            (tb, e) => { if (double.TryParse(tb.Text, NumberStyles.Any, CultureInfo.CurrentCulture, out var v)) _massB = v; });
        p.CreateAndAddDropDownRow("Sequence", new List<string> { "Random", "Alternating" }, 0,
            (dd, e) => { _coAlt = dd.SelectedIndex == 1; });
        p.CreateAndAddTextBoxRow("N0", "Copolymer Mn (g/mol)", _coMn,
            (tb, e) => { if (double.TryParse(tb.Text, NumberStyles.Any, CultureInfo.CurrentCulture, out var v)) _coMn = v; });
        p.CreateAndAddButtonRow("Add Copolymer to Simulation", null, (_, _) => AddCopolymer());
        // Trailing space so the last button clears the status bar.
        p.CreateAndAddEmptySpace();
        p.CreateAndAddEmptySpace();
        p.CreateAndAddEmptySpace();

        // Controls on the left, the cut preview table on the right (the table expands).
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        var side = new ScrollViewer
        {
            Content = p,
            Padding = new Thickness(8),
            VerticalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
        };
        Grid.SetColumn(side, 0);
        Grid.SetColumn(_grid, 1);
        body.Children.Add(side);
        body.Children.Add(_grid);

        var btnClose = new Button { Content = "Close", MinWidth = 90, IsCancel = true };
        btnClose.Classes.Add("dialog");
        btnClose.Click += (_, _) => Close();

        var bottom = new DockPanel { Margin = new Thickness(8) };
        DockPanel.SetDock(btnClose, global::Avalonia.Controls.Dock.Right);
        bottom.Children.Add(btnClose);
        bottom.Children.Add(_status);

        var root = new DockPanel();
        DockPanel.SetDock(bottom, global::Avalonia.Controls.Dock.Bottom);
        root.Children.Add(bottom);
        root.Children.Add(body);
        return root;
    }

    private void Preview()
    {
        _rows.Clear();
        _cuts.Clear();
        _btnAdd.IsEnabled = false;

        if (string.IsNullOrEmpty(_baseName) || !_flowsheet.AvailableCompounds.ContainsKey(_baseName))
        {
            _status.Text = "Select a base polymer.";
            return;
        }
        if (_mn <= 0 || _pdi <= 1.0)
        {
            _status.Text = "Mn must be positive and the polydispersity greater than one.";
            return;
        }

        var basecp = _flowsheet.AvailableCompounds[_baseName] as ConstantProperties;
        if (basecp == null) { _status.Text = "The base compound is not editable."; return; }

        try
        {
            double[] z = null;
            var cuts = DWSIM.Thermodynamics.Polymers.PolymerCharacterization.BuildCuts(basecp, _mn, _pdi, _ncuts, _dist, ref z);
            double totMass = 0.0, m1 = 0.0, m2 = 0.0;
            for (int i = 0; i < cuts.Count; i++) { totMass += z[i] * cuts[i].Molar_Weight; m1 += z[i] * cuts[i].Molar_Weight; m2 += z[i] * cuts[i].Molar_Weight * cuts[i].Molar_Weight; }
            for (int i = 0; i < cuts.Count; i++)
                _rows.Add(new CutRow { Name = cuts[i].Name, M = cuts[i].Molar_Weight, Z = z[i], W = z[i] * cuts[i].Molar_Weight / totMass });
            _cuts = cuts;
            _btnAdd.IsEnabled = true;
            double mwCut = m2 / m1;
            string note = mwCut < _mn * _pdi * 0.999 ? "  (add cuts to reach the target Mw)" : "";
            _status.Text = L10n.T("{0} cuts  |  Mn = {1:N0}, Mw = {2:N0} g/mol (target Mw = {3:N0}){4}", cuts.Count, m1, mwCut, _mn * _pdi, note);
        }
        catch (Exception ex)
        {
            _status.Text = L10n.T("Could not characterize: {0}", ex.Message);
        }
    }

    private void AddCopolymer()
    {
        try
        {
            if (string.IsNullOrEmpty(_segA) || string.IsNullOrEmpty(_segB)) { _status.Text = "Select both repeat units."; return; }
            if (_segA == _segB) { _status.Text = "Choose two different repeat units."; return; }
            if (_coMn <= 0) { _status.Text = "Mn must be positive."; return; }
            if (_massB <= 0 || _massB >= 100) { _status.Text = "Mass % of B must be between 0 and 100."; return; }
            var cpA = _flowsheet.AvailableCompounds[_segA] as ConstantProperties;
            var cpB = _flowsheet.AvailableCompounds[_segB] as ConstantProperties;
            if (cpA == null || cpB == null) { _status.Text = "Repeat units not found."; return; }

            double wB = _massB / 100.0, wA = 1.0 - wB;
            string copoly = $"{cpA.CAS_Number}:{wA.ToString(CultureInfo.InvariantCulture)};{cpB.CAS_Number}:{wB.ToString(CultureInfo.InvariantCulture)}";
            string name = $"Poly({cpA.Name}-co-{cpB.Name})";
            string cas = "COPO-" + Guid.NewGuid().ToString("N").Substring(0, 8);

            var cp = (ConstantProperties)cpA.Clone();
            // the repeat-unit polymer's heat capacity is per kmol at its own Mn: SetMolarMass keeps it per kg
            DWSIM.Thermodynamics.Polymers.PolymerCharacterization.SetMolarMass(cp, _coMn);
            cp.Name = name; cp.CAS_Number = cas; cp.OriginalDB = "User"; cp.CurrentDB = "User";
            if (string.IsNullOrEmpty(cp.Formula) || !cp.Formula.TrimEnd().EndsWith("n")) cp.Formula = "(copolymer)n";

            int n = 0;
            foreach (var pk in _flowsheet.PropertyPackages.Values)
                if (pk is DWSIM.Thermodynamics.AdvancedEOS.PCSAFT2PropertyPackage pcs)
                {
                    pcs.CompoundParameters[cas] = new DWSIM.Thermodynamics.AdvancedEOS.PCSParam
                    { casno = cas, compound = name, mw = _coMn, copolymer = copoly, coseq = _coAlt ? "alternating" : "random" };
                    n++;
                }
            if (n == 0) { _status.Text = "Add a PC-SAFT property package to the flowsheet first, then build the copolymer."; return; }

            if (!_flowsheet.AvailableCompounds.ContainsKey(name)) _flowsheet.AvailableCompounds.Add(name, cp);
            if (!_flowsheet.SelectedCompounds.ContainsKey(name))
            {
                var sel = _flowsheet.AvailableCompounds[name];
                sel.ID = DWSIM.Thermodynamics.Polymers.PolymerCharacterization.NewCompoundID(_flowsheet.SelectedCompounds.Values);
                _flowsheet.SelectedCompounds.Add(name, sel);
            }
            foreach (MaterialStream obj in _flowsheet.SimulationObjects.Values
                         .Where(x => x.GraphicObject != null && x.GraphicObject.ObjectType == ObjectType.MaterialStream))
                foreach (var phase in obj.Phases.Values)
                {
                    if (phase.Compounds.ContainsKey(name)) continue;
                    phase.Compounds.Add(name, new Compound(name, ""));
                    phase.Compounds[name].ConstantProperties = _flowsheet.SelectedCompounds[name];
                }

            _flowsheet.UpdateInterface();
            _status.Text = L10n.T("Copolymer '{0}' added ({1:F0}% B, Mn={2:N0}).", name, _massB, _coMn);
            _flowsheet.ShowMessage(_status.Text, IFlowsheet.MessageType.Information);
        }
        catch (Exception ex) { _status.Text = L10n.T("Could not add copolymer: {0}", ex.Message); }
    }

    private void AddToFlowsheet()
    {
        if (_cuts.Count == 0) return;
        try
        {
            foreach (var cp in _cuts)
            {
                if (!_flowsheet.AvailableCompounds.ContainsKey(cp.Name))
                    _flowsheet.AvailableCompounds.Add(cp.Name, cp);
                if (!_flowsheet.SelectedCompounds.ContainsKey(cp.Name))
                {
                    var sel = _flowsheet.AvailableCompounds[cp.Name];
                    sel.ID = DWSIM.Thermodynamics.Polymers.PolymerCharacterization.NewCompoundID(_flowsheet.SelectedCompounds.Values);
                    _flowsheet.SelectedCompounds.Add(cp.Name, sel);
                }

                foreach (MaterialStream obj in _flowsheet.SimulationObjects.Values
                             .Where(x => x.GraphicObject != null && x.GraphicObject.ObjectType == ObjectType.MaterialStream))
                    foreach (var phase in obj.Phases.Values)
                    {
                        if (phase.Compounds.ContainsKey(cp.Name)) continue;
                        phase.Compounds.Add(cp.Name, new Compound(cp.Name, ""));
                        phase.Compounds[cp.Name].ConstantProperties = _flowsheet.SelectedCompounds[cp.Name];
                    }
            }

            _flowsheet.UpdateInterface();
            _status.Text = L10n.T("{0} cut(s) added to the simulation.", _cuts.Count);
            _flowsheet.ShowMessage(_status.Text, IFlowsheet.MessageType.Information);
        }
        catch (Exception ex)
        {
            _status.Text = L10n.T("Could not add cuts: {0}", ex.Message);
        }
    }
}
