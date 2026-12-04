using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Data;
using DWSIM.Interfaces;
using DWSIM.Interfaces.Enums;
using DWSIM.UI.Shared.Avalonia;
using MPCController = DWSIM.UnitOperations.SpecialOps.MPCController;
using MPCVariable = DWSIM.UnitOperations.SpecialOps.MPCVariable;
using PIDController = DWSIM.UnitOperations.SpecialOps.PIDController;
using PythonController = DWSIM.UnitOperations.SpecialOps.PythonController;
using SpecialOpObjectInfo = DWSIM.UnitOperations.SpecialOps.Helpers.SpecialOpObjectInfo;
using StepResponseModel = DWSIM.UnitOperations.SpecialOps.StepResponseModel;
using Thickness = Avalonia.Thickness;
using DWSIM.Localization;

namespace DWSIM.UI.Desktop.Editors
{

    /// <summary>
    /// PID controller editor, as the Windows EditingForm_PIDController lays it out: the two linked
    /// variables above, then the gains and the output limits, with the advanced form, cascade and
    /// feedforward settings on a page of their own.
    /// </summary>
    public static class PIDControllerEditor
    {

        /// <summary>The three PID forms, in the order the Windows combo lists them.</summary>
        private static readonly List<string> Forms = new List<string>
        {
            "Parallel", "ISA (Standard)", "Series"
        };

        public static Control Build(PIDController pid)
        {
            return UnitOpEditor.Build(pid,
                input: null,
                propertyPackage: false,
                connections: false,
                extras: new[]
                {
                    ("Linked Objects", BuildLinkedObjects(pid)),
                    ("Parameters", BuildParameters(pid))
                });
        }

        private static Control BuildLinkedObjects(PIDController pid)
        {
            var panel = new AvaloniaEditorPanel();

            if (pid.ManipulatedObjectData == null)
                pid.ManipulatedObjectData = new SpecialOpObjectInfo();
            if (pid.ControlledObjectData == null)
                pid.ControlledObjectData = new SpecialOpObjectInfo();

            VariablePicker.Add(panel, pid, (SpecialOpObjectInfo)pid.ManipulatedObjectData,
                VariablePicker.Role.AdjustManipulated, "Manipulated", writable: true, withUnits: true);

            VariablePicker.Add(panel, pid, (SpecialOpObjectInfo)pid.ControlledObjectData,
                VariablePicker.Role.AdjustControlled, "Controlled", writable: false, withUnits: true);

            // the measured disturbance of the feedforward (Parameters tab): optional, and only read
            if (pid.DisturbanceObjectData == null)
                pid.DisturbanceObjectData = new SpecialOpObjectInfo();
            panel.CreateAndAddDescriptionRow(L10n.T("Feedforward: the measured disturbance the feedforward gain acts on (Parameters tab). Leave it at (none) to run the controller without feedforward."));
            VariablePicker.Add(panel, pid, pid.DisturbanceObjectData,
                VariablePicker.Role.Disturbance, "Disturbance", writable: false, withUnits: true, optional: true);

            return panel;
        }

        private static Control BuildParameters(PIDController pid)
        {
            var tabs = new TabControl();
            tabs.Items.Add(new TabItem { Header = "General", Content = BuildGeneral(pid) });
            tabs.Items.Add(new TabItem { Header = "Advanced", Content = BuildAdvanced(pid) });
            return tabs;
        }

        private static Control BuildGeneral(PIDController pid)
        {
            var panel = new AvaloniaEditorPanel();
            var nf = pid.GetFlowsheet().FlowsheetOptions.NumberFormat;

            panel.CreateAndAddCheckBoxRow("Controller Active", pid.Active,
                (cb, e) => pid.Active = cb.IsChecked.GetValueOrDefault());

            panel.CreateAndAddCheckBoxRow("Reverse Acting", pid.ReverseActing,
                (cb, e) => pid.ReverseActing = cb.IsChecked.GetValueOrDefault());

            panel.CreateAndAddTextBoxRow(nf, "Set-Point", pid.AdjustValue,
                (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) pid.AdjustValue = v; });

            TextBox kp = null, ki = null, kd = null;

            kp = panel.CreateAndAddTextBoxRow(nf, "Kp", pid.Kp,
                (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) pid.Kp = v; });
            ki = panel.CreateAndAddTextBoxRow(nf, "Ki", pid.Ki,
                (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) pid.Ki = v; });
            kd = panel.CreateAndAddTextBoxRow(nf, "Kd", pid.Kd,
                (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) pid.Kd = v; });

            panel.CreateAndAddButtonRow("Estimate Parameters", null, (btn, e) =>
            {
                pid.EstimateParameters();
                kp.Text = pid.Kp.ToString(nf, CultureInfo.CurrentCulture);
                ki.Text = pid.Ki.ToString(nf, CultureInfo.CurrentCulture);
                kd.Text = pid.Kd.ToString(nf, CultureInfo.CurrentCulture);
            });

            panel.CreateAndAddTextBoxRow(nf, "Offset (Bias)", pid.Offset,
                (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) pid.Offset = v; });

            panel.CreateAndAddTextBoxRow(nf, "Wind-Up Guard", pid.WindupGuard,
                (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) pid.WindupGuard = v; });

            panel.CreateAndAddTextBoxRow(nf, "Min. Ouput (Absolute)", pid.OutputMin,
                (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) pid.OutputMin = v; });

            panel.CreateAndAddTextBoxRow(nf, "Max Output (Absolute)", pid.OutputMax,
                (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) pid.OutputMax = v; });

            // the three terms and the absolute output only mean something while the controller runs
            panel.CreateAndAddLabelRow("Output");

            if (pid.Active)
            {
                panel.CreateAndAddResultRow("P", pid.PTerm.ToString(nf, CultureInfo.CurrentCulture));
                panel.CreateAndAddResultRow("I", (pid.Ki * pid.ITerm).ToString(nf, CultureInfo.CurrentCulture));
                panel.CreateAndAddResultRow("D", (pid.Kd * pid.DTerm).ToString(nf, CultureInfo.CurrentCulture));

                var factor = pid.ReverseActing ? 1.0 + pid.Output : 1.0 - pid.Output;
                panel.CreateAndAddResultRow("Abs. Output",
                    (factor * pid.BaseSP.GetValueOrDefault()).ToString(nf, CultureInfo.CurrentCulture));
            }
            else
            {
                panel.CreateAndAddDescriptionRow("The controller is off, so it doesn't have an output yet.");
            }

            return panel;
        }

        private static Control BuildAdvanced(PIDController pid)
        {
            var panel = new AvaloniaEditorPanel();
            var flowsheet = pid.GetFlowsheet();
            var nf = flowsheet.FlowsheetOptions.NumberFormat;

            panel.CreateAndAddDropDownRow("PID Form", Forms, pid.PIDForm,
                (dd, e) => { if (dd.SelectedIndex >= 0) pid.PIDForm = dd.SelectedIndex; });

            panel.CreateAndAddTextBoxRow(nf, "Derivative Filter Coeff.", pid.DerivativeFilterCoefficient,
                (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) pid.DerivativeFilterCoefficient = v; });

            panel.CreateAndAddCheckBoxRow("Use Derivative on PV", pid.UseDerivativeOnPV,
                (cb, e) => pid.UseDerivativeOnPV = cb.IsChecked.GetValueOrDefault());

            panel.CreateAndAddTextBoxRow(nf, "SP Weight P (beta)", pid.SetpointWeightP,
                (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) pid.SetpointWeightP = v; });

            panel.CreateAndAddTextBoxRow(nf, "SP Weight D (gamma)", pid.SetpointWeightD,
                (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) pid.SetpointWeightD = v; });

            panel.CreateAndAddTextBoxRow(nf, "Execution Order", pid.ExecutionOrder,
                (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) pid.ExecutionOrder = (int)v; });

            // the master of a cascade is another controller, and an empty pick breaks the link
            var masters = flowsheet.SimulationObjects.Values
                .Where(x => x is PIDController && x.Name != pid.Name)
                .OrderBy(x => x.GraphicObject.Tag)
                .ToList();

            var masterTags = new List<string> { "" };
            masterTags.AddRange(masters.Select(x => x.GraphicObject.Tag));

            var selected = masters.FindIndex(x => x.Name == pid.CascadeMasterID);

            panel.CreateAndAddDropDownRow("Cascade Master", masterTags,
                selected < 0 ? 0 : selected + 1, (dd, e) =>
                {
                    if (dd.SelectedIndex <= 0) { pid.CascadeMasterID = ""; return; }
                    pid.CascadeMasterID = masters[dd.SelectedIndex - 1].Name;
                });

            TextBlock ffWarning = null;
            void ShowFeedforwardWarning()
            {
                if (ffWarning == null) return;
                ffWarning.Text = pid.FeedforwardGain != 0 && !pid.FeedforwardActive
                    ? L10n.T("The feedforward gain doesn't act until a measured disturbance is chosen (Linked Objects, Disturbance Object and Property).")
                    : "";
            }

            panel.CreateAndAddTextBoxRow(nf, "Feedforward Gain", pid.FeedforwardGain,
                (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) { pid.FeedforwardGain = v; ShowFeedforwardWarning(); } });

            ffWarning = panel.CreateAndAddDescriptionRow("");
            ffWarning.Foreground = Avalonia.Media.Brushes.DarkOrange;
            ShowFeedforwardWarning();

            panel.CreateAndAddTextBoxRow(nf, "FF Lead Time (s)", pid.FeedforwardLeadTime,
                (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) pid.FeedforwardLeadTime = v; });

            panel.CreateAndAddTextBoxRow(nf, "FF Lag Time (s)", pid.FeedforwardLagTime,
                (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) pid.FeedforwardLagTime = v; });

            // output = offset -/+ controller output x span, in the manipulated variable's units;
            // zero keeps the output scaled by the setpoint
            panel.CreateAndAddTextBoxRow(nf, "Manipulated Variable Span", pid.ManipulatedVariableSpan,
                (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) pid.ManipulatedVariableSpan = v; });

            return panel;
        }

    }

    /// <summary>
    /// Python controller editor: the same two linked variables as the PID, with a script that
    /// computes the output instead of the gains.
    /// </summary>
    public static class PythonControllerEditor
    {

        public static Control Build(PythonController controller)
        {
            return UnitOpEditor.Build(controller,
                input: null,
                propertyPackage: false,
                connections: false,
                extras: new[]
                {
                    ("Linked Objects", BuildLinkedObjects(controller)),
                    ("Parameters", BuildParameters(controller))
                });
        }

        private static Control BuildLinkedObjects(PythonController controller)
        {
            var panel = new AvaloniaEditorPanel();

            if (controller.ManipulatedObjectData == null)
                controller.ManipulatedObjectData = new SpecialOpObjectInfo();
            if (controller.ControlledObjectData == null)
                controller.ControlledObjectData = new SpecialOpObjectInfo();

            VariablePicker.Add(panel, controller, (SpecialOpObjectInfo)controller.ManipulatedObjectData,
                VariablePicker.Role.AdjustManipulated, "Manipulated", writable: true, withUnits: true);

            VariablePicker.Add(panel, controller, (SpecialOpObjectInfo)controller.ControlledObjectData,
                VariablePicker.Role.AdjustControlled, "Controlled", writable: false, withUnits: true);

            return panel;
        }

        private static Control BuildParameters(PythonController controller)
        {
            var panel = new AvaloniaEditorPanel();
            var nf = controller.GetFlowsheet().FlowsheetOptions.NumberFormat;

            panel.CreateAndAddCheckBoxRow("Controller Active", controller.Active,
                (cb, e) => controller.Active = cb.IsChecked.GetValueOrDefault());

            panel.CreateAndAddTextBoxRow(nf, "Set-Point", controller.AdjustValue,
                (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) controller.AdjustValue = v; });

            panel.CreateAndAddLabelRow("Script");
            panel.CreateAndAddDescriptionRow(
                "Reads PV, SP and MV and writes the new value of the manipulated variable to MV.");

            panel.CreateAndAddMultilineMonoSpaceTextBoxRow(controller.PythonScript ?? "", 320, false,
                (tb, e) => controller.PythonScript = tb.Text ?? "");

            return panel;
        }

    }

    /// <summary>
    /// MPC controller editor, as the Windows EditingForm_MPCController lays it out: the horizons
    /// and weights, then the controlled and manipulated variables and the step response models
    /// that relate them, and the measured disturbances with the models that make them act as
    /// feedforward, each in a grid of its own.
    /// </summary>
    public static class MPCControllerEditor
    {

        /// <summary>The three variable lists of the controller.</summary>
        internal enum VariableKind { Controlled, Manipulated, Disturbance }

        private sealed class VariableRow
        {
            public string Name { get; set; } = "";
            public string Object { get; set; } = "";
            public string Property { get; set; } = "";
            public string Units { get; set; } = "";
            public string Minimum { get; set; } = "";
            public string Maximum { get; set; } = "";
            public string Weight { get; set; } = "";
        }

        private sealed class ModelRow
        {
            public string ControlledVariable { get; set; } = "";
            /// <summary>The manipulated variable, or the disturbance in a disturbance model.</summary>
            public string ManipulatedVariable { get; set; } = "";
            public string Gain { get; set; } = "";
            public string TimeConstant { get; set; } = "";
            public string DeadTime { get; set; } = "";
            public string Integrating { get; set; } = "";
            public string Coefficients { get; set; } = "";
        }

        public static Control Build(MPCController mpc)
        {
            return UnitOpEditor.Build(mpc,
                input: panel =>
                {
                    var nf = mpc.GetFlowsheet().FlowsheetOptions.NumberFormat;

                    panel.CreateAndAddCheckBoxRow("Controller Active", mpc.Active,
                        (cb, e) => mpc.Active = cb.IsChecked.GetValueOrDefault());

                    panel.CreateAndAddTextBoxRow(nf, "Prediction Horizon", mpc.PredictionHorizon,
                        (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) mpc.PredictionHorizon = (int)v; });

                    panel.CreateAndAddTextBoxRow(nf, "Control Horizon", mpc.ControlHorizon,
                        (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) mpc.ControlHorizon = (int)v; });

                    panel.CreateAndAddTextBoxRow(nf, "Sample Time", mpc.SampleTime,
                        (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) mpc.SampleTime = v; });

                    panel.CreateAndAddTextBoxRow(nf, "Move Suppression Weight", mpc.MoveSuppressionWeight,
                        (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) mpc.MoveSuppressionWeight = v; });

                    panel.CreateAndAddTextBoxRow(nf, "Execution Order", mpc.ExecutionOrder,
                        (tb, e) => { if (UnitOpEditorRows.TryParse(tb.Text, out var v)) mpc.ExecutionOrder = (int)v; });

                    panel.CreateAndAddCheckBoxRow("Use Measured Disturbances", mpc.UseMeasuredDisturbances,
                        (cb, e) => mpc.UseMeasuredDisturbances = cb.IsChecked.GetValueOrDefault());
                },
                propertyPackage: false,
                connections: false,
                extras: new[]
                {
                    ("Controlled Variables", BuildVariables(mpc, VariableKind.Controlled)),
                    ("Manipulated Variables", BuildVariables(mpc, VariableKind.Manipulated)),
                    ("Step Response Models", BuildModels(mpc, disturbance: false)),
                    ("Disturbance Variables", BuildVariables(mpc, VariableKind.Disturbance)),
                    ("Disturbance Models", BuildModels(mpc, disturbance: true))
                });
        }

        private static Control BuildVariables(MPCController mpc, VariableKind kind)
        {
            var stack = new StackPanel();
            var rows = new ObservableCollection<VariableRow>();

            var variables = kind == VariableKind.Controlled ? mpc.ControlledVariables
                : kind == VariableKind.Manipulated ? mpc.ManipulatedVariables
                : mpc.DisturbanceVariables;

            void Refresh()
            {
                rows.Clear();
                foreach (var variable in variables) rows.Add(RowOf(mpc, variable, kind));
            }

            Refresh();

            var grid = Grid();
            grid.ItemsSource = rows;
            grid.SelectionMode = DataGridSelectionMode.Single;
            grid.Height = 160;

            grid.Columns.Add(Column("Name", "Name", 1.2));
            grid.Columns.Add(Column("Object", "Object", 1.2));
            grid.Columns.Add(Column("Property", "Property", 1.6));
            grid.Columns.Add(Column("Units", "Units", 0.8));
            if (kind != VariableKind.Disturbance)
            {
                grid.Columns.Add(Column("Minimum", "Minimum", 1.0));
                grid.Columns.Add(Column("Maximum", "Maximum", 1.0));
            }
            if (kind == VariableKind.Controlled) grid.Columns.Add(Column("Weight", "Weight", 0.8));

            stack.Children.Add(grid);

            var actions = new AvaloniaEditorPanel();

            actions.CreateAndAddButtonRow("Add Variable", null, (btn, e) =>
                MPCVariableDialog.Show(mpc, kind, variable =>
                {
                    variables.Add(variable);
                    Refresh();
                }));

            actions.CreateAndAddButtonRow("Remove Selected Variable", null, (btn, e) =>
            {
                var index = grid.SelectedIndex;
                if (index < 0 || index >= variables.Count) return;
                variables.RemoveAt(index);
                Refresh();
            });

            stack.Children.Add(actions);

            return stack;
        }

        private static VariableRow RowOf(MPCController mpc, MPCVariable variable, VariableKind kind)
        {
            var flowsheet = mpc.GetFlowsheet();

            var tag = "";
            if (!string.IsNullOrEmpty(variable.ObjectID) &&
                flowsheet.SimulationObjects.ContainsKey(variable.ObjectID))
                tag = flowsheet.SimulationObjects[variable.ObjectID].GraphicObject.Tag;

            return new VariableRow
            {
                Name = variable.Name,
                Object = tag,
                Property = variable.PropertyName,
                Units = variable.Units,
                Minimum = variable.MinValue == double.MinValue ? "" : variable.MinValue.ToString("G6", CultureInfo.CurrentCulture),
                Maximum = variable.MaxValue == double.MaxValue ? "" : variable.MaxValue.ToString("G6", CultureInfo.CurrentCulture),
                Weight = kind == VariableKind.Controlled ? variable.Weight.ToString("G6", CultureInfo.CurrentCulture) : ""
            };
        }

        private static Control BuildModels(MPCController mpc, bool disturbance)
        {
            var stack = new StackPanel();
            var rows = new ObservableCollection<ModelRow>();

            var models = disturbance ? mpc.DisturbanceModels : mpc.StepResponseModels;

            void Refresh()
            {
                rows.Clear();
                foreach (var model in models)
                    rows.Add(new ModelRow
                    {
                        ControlledVariable = NameOf(mpc.ControlledVariables, model.CVIndex),
                        ManipulatedVariable = disturbance
                            ? NameOf(mpc.DisturbanceVariables, model.DVIndex)
                            : NameOf(mpc.ManipulatedVariables, model.MVIndex),
                        Gain = model.Gain.ToString("G6", CultureInfo.CurrentCulture),
                        TimeConstant = model.TimeConstant.ToString("G6", CultureInfo.CurrentCulture),
                        DeadTime = model.DeadTime.ToString("G6", CultureInfo.CurrentCulture),
                        Integrating = model.Integrating ? "Yes" : "No",
                        Coefficients = model.StepCoefficients.Count + " pts"
                    });
            }

            Refresh();

            var grid = Grid();
            grid.ItemsSource = rows;
            grid.SelectionMode = DataGridSelectionMode.Single;
            grid.Height = 160;

            grid.Columns.Add(Column("Controlled Variable", "ControlledVariable", 1.4));
            grid.Columns.Add(Column(disturbance ? L10n.T("Disturbance Variable") : L10n.T("Manipulated Variable"), "ManipulatedVariable", 1.4));
            grid.Columns.Add(Column("Gain", "Gain", 1.0));
            grid.Columns.Add(Column("Time Constant", "TimeConstant", 1.0));
            grid.Columns.Add(Column("Dead Time", "DeadTime", 1.0));
            grid.Columns.Add(Column("Integrating", "Integrating", 0.8));
            grid.Columns.Add(Column("Coefficients", "Coefficients", 1.0));

            stack.Children.Add(grid);

            var actions = new AvaloniaEditorPanel();

            actions.CreateAndAddButtonRow("Add Model", null, (btn, e) =>
                StepResponseModelDialog.Show(mpc, disturbance, model =>
                {
                    models.Add(model);
                    Refresh();
                }));

            actions.CreateAndAddButtonRow("Remove Selected Model", null, (btn, e) =>
            {
                var index = grid.SelectedIndex;
                if (index < 0 || index >= models.Count) return;
                models.RemoveAt(index);
                Refresh();
            });

            actions.CreateAndAddButtonRow("Regenerate Models", null, (btn, e) =>
            {
                mpc.InitializeModels();
                Refresh();
            });

            stack.Children.Add(actions);

            return stack;
        }

        private static string NameOf(List<MPCVariable> variables, int index)
        {
            if (index < 0 || index >= variables.Count) return index.ToString();
            return variables[index].Name;
        }

        private static DataGrid Grid()
        {
            return new DataGrid
            {
                AutoGenerateColumns = false,
                CanUserSortColumns = false,
                IsReadOnly = true,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal
            };
        }

        private static DataGridTextColumn Column(string header, string path, double width)
        {
            return new DataGridTextColumn
            {
                Header = header,
                Binding = new Binding(path) { Mode = BindingMode.OneWay },
                Width = new DataGridLength(width, DataGridLengthUnitType.Star)
            };
        }

    }

    /// <summary>
    /// The dialog that adds a controlled, manipulated or disturbance variable to an MPC controller, as
    /// the Windows AddMPCVariableDialog does.
    /// </summary>
    internal static class MPCVariableDialog
    {

        internal static void Show(MPCController mpc, MPCControllerEditor.VariableKind kind, Action<MPCVariable> accepted)
        {
            var flowsheet = mpc.GetFlowsheet();
            var su = flowsheet.FlowsheetOptions.SelectedUnitSystem;

            var controlled = kind == MPCControllerEditor.VariableKind.Controlled;
            var disturbance = kind == MPCControllerEditor.VariableKind.Disturbance;

            var panel = AvaloniaCommon.GetDefaultContainer();
            var window = AvaloniaCommon.GetDefaultEditorForm(
                controlled ? "Add Controlled Variable"
                : disturbance ? "Add Disturbance Variable"
                : "Add Manipulated Variable", 520, 460, panel);

            var objects = flowsheet.SimulationObjects.Values
                .Where(x => x.GraphicObject != null && x.Name != mpc.Name)
                .OrderBy(x => x.GraphicObject.Tag)
                .ToList();

            if (objects.Count == 0)
            {
                panel.CreateAndAddDescriptionRow("The flowsheet doesn't have other objects yet.");
                window.Show();
                return;
            }

            var variable = new MPCVariable();
            var properties = new List<string>();
            ComboBox propertyPicker = null;

            // controlled and disturbance variables are read, a manipulated one is written
            var propertyKind = kind == MPCControllerEditor.VariableKind.Manipulated ? PropertyType.WR : PropertyType.ALL;

            var objectPicker = panel.CreateAndAddDropDownRow("Object",
                objects.Select(x => x.GraphicObject.Tag).ToList(), 0, null);

            void ReloadProperties()
            {
                properties.Clear();
                var obj = objects.ElementAtOrDefault(objectPicker.SelectedIndex);
                if (obj == null) return;
                properties.AddRange(obj.GetProperties(propertyKind) ?? new string[0]);
            }

            ReloadProperties();

            propertyPicker = panel.CreateAndAddDropDownRow("Property",
                properties.Select(flowsheet.GetTranslatedString).ToList(), 0, null);

            objectPicker.SelectionChanged += (s, e) =>
            {
                ReloadProperties();
                propertyPicker.SetOptions(properties.Select(flowsheet.GetTranslatedString));
                propertyPicker.SelectedIndex = properties.Count > 0 ? 0 : -1;
            };

            var name = panel.CreateAndAddStringEditorRow("Name", "", null);

            TextBox minimum = null, maximum = null, weight = null;

            if (disturbance)
            {
                panel.CreateAndAddDescriptionRow(
                    "The disturbance is read in the units of the flowsheet's unit system; the gain of its models is per unit of those units.");
            }
            else
            {
                minimum = panel.CreateAndAddStringEditorRow("Minimum", "", null);
                maximum = panel.CreateAndAddStringEditorRow("Maximum", "", null);

                if (controlled) weight = panel.CreateAndAddStringEditorRow("Weight", "1", null);

                panel.CreateAndAddDescriptionRow("Leave a limit empty to leave the variable unbounded.");
            }

            panel.CreateAndAddButtonRow("Add", null, (btn, e) =>
            {
                var obj = objects.ElementAtOrDefault(objectPicker.SelectedIndex);
                if (obj == null || propertyPicker.SelectedIndex < 0) return;

                variable.ObjectID = obj.Name;
                variable.PropertyName = properties[propertyPicker.SelectedIndex];
                variable.Units = obj.GetPropertyUnit(variable.PropertyName, su);
                variable.UnitsType = su.GetUnitType(variable.Units);
                variable.Name = string.IsNullOrWhiteSpace(name.Text)
                    ? obj.GraphicObject.Tag + " / " + variable.PropertyName
                    : name.Text;

                variable.MinValue = minimum != null && UnitOpEditorRows.TryParse(minimum.Text, out var min) ? min : double.MinValue;
                variable.MaxValue = maximum != null && UnitOpEditorRows.TryParse(maximum.Text, out var max) ? max : double.MaxValue;

                if (weight != null && UnitOpEditorRows.TryParse(weight.Text, out var w)) variable.Weight = w;

                accepted(variable);
                window.Close();
            });

            window.Show();
        }

    }

    /// <summary>
    /// The dialog that adds a step response model to an MPC controller, relating one controlled
    /// variable to one manipulated variable, or a disturbance model, relating it to one measured
    /// disturbance, through a first-order model with dead time.
    /// </summary>
    internal static class StepResponseModelDialog
    {

        internal static void Show(MPCController mpc, bool disturbance, Action<StepResponseModel> accepted)
        {
            var inputs = disturbance ? mpc.DisturbanceVariables : mpc.ManipulatedVariables;

            var panel = AvaloniaCommon.GetDefaultContainer();
            var window = AvaloniaCommon.GetDefaultEditorForm(
                disturbance ? "Add Disturbance Model" : "Add Step Response Model", 520, 420, panel);

            if (mpc.ControlledVariables.Count == 0 || inputs.Count == 0)
            {
                panel.CreateAndAddDescriptionRow(disturbance
                    ? L10n.T("Add at least one controlled and one disturbance variable first.")
                    : L10n.T("Add at least one controlled and one manipulated variable first."));
                window.Show();
                return;
            }

            var nf = mpc.GetFlowsheet().FlowsheetOptions.NumberFormat;

            var controlled = panel.CreateAndAddDropDownRow("Controlled Variable",
                mpc.ControlledVariables.Select(x => x.Name).ToList(), 0, null);

            var manipulated = panel.CreateAndAddDropDownRow(
                disturbance ? L10n.T("Disturbance Variable") : L10n.T("Manipulated Variable"),
                inputs.Select(x => x.Name).ToList(), 0, null);

            var model = new StepResponseModel();

            var gain = panel.CreateAndAddTextBoxRow(nf, "Gain", model.Gain, null);
            var timeConstant = panel.CreateAndAddTextBoxRow(nf, "Time Constant", model.TimeConstant, null);
            var deadTime = panel.CreateAndAddTextBoxRow(nf, "Dead Time", model.DeadTime, null);

            panel.CreateAndAddCheckBoxRow("Integrating (Gain is the slope per second)", model.Integrating,
                (cb, e) => model.Integrating = cb.IsChecked.GetValueOrDefault());

            panel.CreateAndAddButtonRow("Add", null, (btn, e) =>
            {
                model.CVIndex = Math.Max(0, controlled.SelectedIndex);
                if (disturbance)
                    model.DVIndex = Math.Max(0, manipulated.SelectedIndex);
                else
                    model.MVIndex = Math.Max(0, manipulated.SelectedIndex);

                if (UnitOpEditorRows.TryParse(gain.Text, out var g)) model.Gain = g;
                if (UnitOpEditorRows.TryParse(timeConstant.Text, out var t)) model.TimeConstant = t;
                if (UnitOpEditorRows.TryParse(deadTime.Text, out var d)) model.DeadTime = d;

                accepted(model);
                window.Close();
            });

            window.Show();
        }

    }

}
