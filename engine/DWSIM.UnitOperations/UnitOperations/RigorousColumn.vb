'    Rigorous Columns (Distillation and Absorption) Unit Operations
'    Copyright 2008-2022 Daniel Wagner O. de Medeiros
'
'    This file is part of DWSIM.
'
'    DWSIM is free software: you can redistribute it and/or modify
'    it under the terms of the GNU General Public License as published by
'    the Free Software Foundation, either version 3 of the License, or
'    (at your option) any later version.
'
'    DWSIM is distributed in the hope that it will be useful,
'    but WITHOUT ANY WARRANTY; without even the implied warranty of
'    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
'    GNU General Public License for more details.
'
'    You should have received a copy of the GNU General Public License
'    along with DWSIM.  If not, see <http://www.gnu.org/licenses/>.

Imports DWSIM.MathOps.MathEx
Imports System.Math
Imports Mapack
Imports DWSIM.UnitOperations.UnitOperations.Auxiliary.SepOps.SolvingMethods
Imports DWSIM.Thermodynamics
Imports DWSIM.Thermodynamics.Streams
Imports DWSIM.SharedClasses
Imports DWSIM.UnitOperations.UnitOperations.Auxiliary
Imports DWSIM.Thermodynamics.BaseClasses
Imports DWSIM.Interfaces.Enums
Imports DWSIM.UnitOperations.UnitOperations.Auxiliary.SepOps
Imports DWSIM.MathOps
Imports DWSIM.DrawingTools
Imports OxyPlot
Imports OxyPlot.Axes
Imports DotNumerics.Optimization
Imports DWSIM.MathOps.MathEx.Optimization
Imports DWSIM.MathOps.MathEx.BrentOpt
Imports DWSIM.Thermodynamics.PropertyPackages.Auxiliary.FlashAlgorithms
Imports DWSIM.UnitOperations.UnitOperations.Column
Imports DWSIM.UnitOperations.Streams
Imports DWSIM.Thermodynamics.PropertyPackages
Imports DWSIM.Localization

Namespace UnitOperations

    ''' <summary>
    ''' Rigorous distillation column: a staged column with an optional condenser on the top stage and an optional
    ''' reboiler on the bottom stage, solved by the equilibrium stage solvers of the <see cref="Column"/> base class.
    ''' With <see cref="ReboiledAbsorber"/> or <see cref="RefluxedAbsorber"/> set, the condenser or the reboiler is
    ''' left out of the stage model.
    ''' </summary>
    <Serializable()> Public Class DistillationColumn

        Inherits Column

        ''' <summary>
        ''' Subcooling of the condenser liquid below its bubble point, in K. The solvers evaluate the top stage
        ''' K-values at the stage temperature minus this value. Default 0 (saturated liquid).
        ''' </summary>
        Public Property TotalCondenserSubcoolingDeltaT As Double = 0.0

        ''' <summary>
        ''' Gets or sets whether the column has no condenser. When <c>True</c> the top stage is a plain stage and the
        ''' condenser specification is ignored. Set by <see cref="ConvertToComplex"/> after the condenser is moved to
        ''' separate flowsheet objects. Default <c>False</c>.
        ''' </summary>
        Public Property ReboiledAbsorber As Boolean = False

        ''' <summary>
        ''' Gets or sets whether the column has no reboiler. When <c>True</c> the bottom stage is a plain stage and the
        ''' reboiler specification is ignored. Set by <see cref="ConvertToComplex"/> after the reboiler is moved to
        ''' separate flowsheet objects. Default <c>False</c>.
        ''' </summary>
        Public Property RefluxedAbsorber As Boolean = False

        ''' <summary>Initializes a new default instance of the <see cref="DistillationColumn"/> class.</summary>
        Public Sub New()
            MyBase.New()
        End Sub

        ''' <summary>
        ''' Initializes a new instance of the <see cref="DistillationColumn"/> class with a name and description,
        ''' creates the default stages, sets every stage pressure to 101325 Pa and the column pressure drop to zero.
        ''' </summary>
        ''' <param name="name">The name of this unit operation.</param>
        ''' <param name="description">A brief description of this unit operation.</param>
        ''' <param name="fs">The flowsheet that owns this column.</param>
        Public Sub New(ByVal name As String, ByVal description As String, fs As IFlowsheet)
            MyBase.New(name, description, fs)
            Me.ColumnType = ColType.DistillationColumn
            MyBase.AddStages()
            For k2 = 0 To Me.Stages.Count - 1
                Me.Stages(k2).P = 101325
            Next
            ' a new column runs every stage from the top pressure plus a uniform drop; a loaded file keeps the
            ' value it was saved with (NaN, the property default, means a custom per-stage profile)
            Me.ColumnPressureDrop = 0.0
        End Sub

        ''' <summary>
        ''' Replaces the built-in condenser and reboiler with separate flowsheet objects, for a dynamic simulation that
        ''' models them as vessels with their own holdup and controllers.
        ''' The condenser becomes a vessel fed by the vapor of the top stage; its liquid goes to a splitter that sends
        ''' the distillate out through a valve and the reflux through a valve, a pump and a recycle block back to the
        ''' top stage. The reboiler becomes a kettle: a vessel fed by the liquid of the bottom stage, whose vapor returns
        ''' through a valve and a recycle block to the bottom stage and whose liquid leaves through a valve and a pump
        ''' as the bottoms. The valves are sized from the last solution, the vessels hold five minutes of liquid, and
        ''' two level controllers move the distillate and the bottoms valves.
        ''' The product and duty streams are moved to the new objects, the end stages are removed and
        ''' <see cref="ReboiledAbsorber"/> and <see cref="RefluxedAbsorber"/> are set. Everything is checked before
        ''' the flowsheet is touched, so a column that cannot be converted is left as it was.
        ''' Does nothing when the column is not on a flowsheet.
        ''' </summary>
        Public Sub ConvertToComplex()

            If FlowSheet Is Nothing OrElse GraphicObject Is Nothing Then Exit Sub

            Dim hascondenser = Not ReboiledAbsorber
            Dim hasreboiler = Not RefluxedAbsorber

            If Not hascondenser AndAlso Not hasreboiler Then
                Throw New Exception(L10n.T("The column doesn't have a condenser or reboiler left to convert."))
            End If

            Dim nleft = Stages.Count - If(hascondenser, 1, 0) - If(hasreboiler, 1, 0)
            If nleft < 2 Then Throw New Exception(L10n.T("The column needs at least two stages besides the condenser and the reboiler to be converted."))

            Dim tag = GraphicObject.Tag
            Dim topID = Stages.First().ID
            Dim botID = Stages.Last().ID

            ' only the products and the duties of the condenser and the reboiler can move to the new objects
            For Each si In MaterialStreams.Values.Concat(EnergyStreams.Values)
                Dim onCondenser = hascondenser AndAlso si.AssociatedStage = topID
                Dim onReboiler = hasreboiler AndAlso si.AssociatedStage = botID
                If Not onCondenser AndAlso Not onReboiler Then Continue For
                Dim moves = (onCondenser AndAlso (si.StreamBehavior = StreamInformation.Behavior.Distillate OrElse si.StreamBehavior = StreamInformation.Behavior.OverheadVapor)) OrElse
                            (onReboiler AndAlso si.StreamBehavior = StreamInformation.Behavior.BottomsLiquid)
                If Not moves Then
                    Dim sname = si.StreamID
                    If FlowSheet.SimulationObjects.ContainsKey(si.StreamID) Then sname = FlowSheet.SimulationObjects(si.StreamID).GraphicObject.Tag
                    Throw New Exception(L10n.T("The stream {0} is connected to the {1}. Move it to another stage before converting the column.", sname, If(onCondenser, "condenser", "reboiler")))
                End If
            Next

            ' the reflux and the boilup come back through two free inlets
            Dim freeInlets = GraphicObject.InputConnectors.Where(Function(c) Not c.IsAttached AndAlso c.Type = GraphicObjects.ConType.ConIn).Count()
            Dim neededInlets = If(hascondenser, 1, 0) + If(hasreboiler, 1, 0)
            If freeInlets < neededInlets Then Throw New Exception(L10n.T("The column doesn't have a free inlet for the reflux or the boilup."))

            Dim findStream = Function(behavior As StreamInformation.Behavior, energy As Boolean) As ISimulationObject
                             Dim col = If(energy, EnergyStreams.Values, MaterialStreams.Values)
                             Dim si = col.Where(Function(m) m.StreamBehavior = behavior).FirstOrDefault()
                             If si Is Nothing OrElse Not FlowSheet.SimulationObjects.ContainsKey(si.StreamID) Then Return Nothing
                             Return FlowSheet.SimulationObjects(si.StreamID)
                         End Function

            Dim vapstream = findStream(StreamInformation.Behavior.OverheadVapor, False)
            Dim diststream = findStream(StreamInformation.Behavior.Distillate, False)
            Dim bottomstream = findStream(StreamInformation.Behavior.BottomsLiquid, False)
            Dim cdutystream = findStream(StreamInformation.Behavior.Distillate, True)
            Dim rdutystream = findStream(StreamInformation.Behavior.BottomsLiquid, True)

            ' the last solution: the share of the condensed liquid that leaves as distillate, and the flows, compositions
            ' and temperatures of the condenser and the reboiler, which seed the two recycle loops (a kettle at a fixed
            ' duty fed nothing but the feed liquid boils it all away) and size the vessels and valves for the dynamic run
            Dim seed = GetLastSolution()
            Dim nst = Stages.Count
            If seed IsNot Nothing AndAlso (seed.StageTemps.Count <> nst OrElse seed.LiqMolarFlows.Count <> nst OrElse seed.VapMolarFlows.Count <> nst OrElse
                                          seed.LiqCompositions.Count <> nst OrElse seed.VapCompositions.Count <> nst) Then seed = Nothing
            Dim comp = Function(d As Dictionary(Of String, Parameter)) d.Values.Select(Function(v) v.Value).ToArray()

            Dim distShare As Double = Double.NaN
            Dim Dflow As Double = 0.0, Lflow As Double = 0.0, Vprod As Double = 0.0
            If seed IsNot Nothing Then
                Lflow = seed.LiqMolarFlows(0).Value
                If seed.DistillateFlowRate.HasValue Then Dflow = seed.DistillateFlowRate.Value
                If seed.VaporProductFlowRate.HasValue Then Vprod = seed.VaporProductFlowRate.Value
                If Dflow.IsValidDouble() AndAlso Lflow.IsValidDouble() AndAlso Dflow + Lflow > 0 Then distShare = Dflow / (Dflow + Lflow)
            End If
            If Not distShare.IsValidDouble() AndAlso Specs("C").SType = ColumnSpec.SpecType.Stream_Ratio AndAlso Specs("C").SpecValue > 0 Then
                distShare = 1.0 / (1.0 + Specs("C").SpecValue)
            End If
            If Not distShare.IsValidDouble() OrElse distShare < 0 OrElse distShare > 1 Then distShare = 0.5

            ' composition, mol/s, K, Pa; the new top and bottom stages are the second and the last but one
            Dim condLiquid, vaporProduct, refluxSeed, kettleLiquid, boilupSeed As Tuple(Of Double(), Double, Double, Double)
            If seed IsNot Nothing Then
                Dim Ptop = Stages(1).P, Pbot = Stages(nst - 2).P
                condLiquid = Tuple.Create(comp(seed.LiqCompositions(0)), Dflow + Lflow, seed.StageTemps(0).Value, Ptop)
                vaporProduct = Tuple.Create(comp(seed.VapCompositions(0)), Vprod, seed.StageTemps(0).Value, Ptop)
                refluxSeed = Tuple.Create(comp(seed.LiqCompositions(0)), Lflow, seed.StageTemps(0).Value, Ptop)
                kettleLiquid = Tuple.Create(comp(seed.LiqCompositions(nst - 1)), seed.LiqMolarFlows(nst - 1).Value, seed.StageTemps(nst - 1).Value, Pbot)
                boilupSeed = Tuple.Create(comp(seed.VapCompositions(nst - 1)), seed.VapMolarFlows(nst - 1).Value, seed.StageTemps(nst - 1).Value, Pbot)
            End If

            ' a uniform pressure profile keeps the pressures of the stages that remain
            Dim uniformDrop = Not Double.IsNaN(ColumnPressureDrop)

            If hascondenser Then RemoveEndStage(0)
            If hasreboiler Then RemoveEndStage(Stages.Count - 1)
            NumberOfStages = Stages.Count
            If uniformDrop Then ColumnPressureDrop = Stages.Last().P - Stages.First().P

            Dim xl As Integer = CInt(GraphicObject.X), yt As Integer = CInt(GraphicObject.Y)
            Dim xr As Integer = xl + CInt(GraphicObject.Width), yb As Integer = yt + CInt(GraphicObject.Height)

            ' the new objects by role, laid out around the column at the end
            Dim placed As New Dictionary(Of String, ISimulationObject)

            ' In a dynamic run a valve sets the flow of the streams it touches and a vessel draws what its outlet stream
            ' carries, so every vessel outlet meets a valve before any pump (a pump passes its inlet flow on). The level
            ' controllers move the distillate and the bottoms valves.

            If hascondenser Then

                Dim cond = FlowSheet.AddObject(GraphicObjects.ObjectType.Vessel, xr + 21, yt - 34, tag & "_cond_vessel")
                Dim refluxvalve = FlowSheet.AddObject(GraphicObjects.ObjectType.Valve, xr + 163, yt + 50, tag & "_reflux_valve")
                refluxvalve.GraphicObject.FlippedH = True
                Dim condpump = FlowSheet.AddObject(GraphicObjects.ObjectType.Pump, xr + 36, yt + 44, tag & "_cond_pump")
                condpump.GraphicObject.FlippedH = True
                Dim condrec = FlowSheet.AddObject(GraphicObjects.ObjectType.OT_Recycle, xl - 75, yt + 10, tag & "_cond_rec")
                placed("drum") = cond
                placed("refluxvalve") = refluxvalve
                placed("condpump") = condpump
                placed("condrec") = condrec
                If cdutystream IsNot Nothing Then placed("qc") = cdutystream

                ' the duty leaves the vessel
                If cdutystream IsNot Nothing Then
                    FlowSheet.Disconnect(Me, cdutystream)
                    RemoveStreamInformation(EnergyStreams, cdutystream.Name)
                    FlowSheet.Connect(cond, cdutystream, 4, 0)
                End If

                ' the vapor of the condenser: through a valve to the vapor product, or into a stream of its own for a
                ' total condenser (the vessel needs the outlet)
                If vapstream IsNot Nothing Then
                    FlowSheet.Disconnect(Me, vapstream)
                    RemoveStreamInformation(MaterialStreams, vapstream.Name)
                    Dim vapvalve = FlowSheet.AddObject(GraphicObjects.ObjectType.Valve, xr + 90, yt - 70, tag & "_vapor_valve")
                    FlowSheet.Connect(cond, vapvalve, 0, 0)
                    FlowSheet.Connect(vapvalve, vapstream, 0, 0)
                    SizeValveForDynamics(DirectCast(vapvalve, Valve), vaporProduct, True)
                    placed("vapvalve") = vapvalve
                Else
                    vapstream = FlowSheet.AddObject(GraphicObjects.ObjectType.MaterialStream, xr + 90, yt - 70, tag & "_cond_vapor")
                    FlowSheet.Connect(cond, vapstream, 0, 0)
                End If
                placed("vapor") = vapstream

                ' the liquid: the distillate through its valve, the reflux through its valve and the pump
                Dim levelvalve = refluxvalve
                If diststream IsNot Nothing Then
                    Dim condspl = FlowSheet.AddObject(GraphicObjects.ObjectType.Splitter, xr + 157, yt - 9, tag & "_cond_split")
                    With DirectCast(condspl, Splitter)
                        .OperationMode = Splitter.OpMode.SplitRatios
                        .Ratios(0) = distShare
                        .Ratios(1) = 1.0 - distShare
                        .Ratios(2) = 0.0
                    End With
                    Dim distvalve = FlowSheet.AddObject(GraphicObjects.ObjectType.Valve, xr + 230, yt - 9, tag & "_dist_valve")
                    FlowSheet.Disconnect(Me, diststream)
                    RemoveStreamInformation(MaterialStreams, diststream.Name)
                    FlowSheet.Connect(cond, condspl, 1, 0)
                    FlowSheet.Connect(condspl, distvalve, 0, 0)
                    FlowSheet.Connect(distvalve, diststream, 0, 0)
                    FlowSheet.Connect(condspl, refluxvalve, 1, 0)
                    If condLiquid IsNot Nothing Then
                        SizeValveForDynamics(DirectCast(distvalve, Valve), Tuple.Create(condLiquid.Item1, Dflow, condLiquid.Item3, condLiquid.Item4), False)
                    End If
                    levelvalve = distvalve
                    placed("split") = condspl
                    placed("distvalve") = distvalve
                    placed("dist") = diststream
                Else
                    ' full reflux
                    FlowSheet.Connect(cond, refluxvalve, 1, 0)
                End If
                FlowSheet.Connect(refluxvalve, condpump, 0, 0)
                FlowSheet.Connect(condpump, condrec, 0, 0)
                SizeValveForDynamics(DirectCast(refluxvalve, Valve), refluxSeed, False)

                ' the pump lifts the reflux one bar, into the top stage
                With DirectCast(condpump, Pump)
                    .CalcMode = Pump.CalculationMode.Delta_P
                    .DeltaP = 100000.0
                End With

                ' the reflux enters the new top stage
                FlowSheet.Connect(condrec, Me, 0, -1)
                Dim reflux = condrec.GraphicObject.OutputConnectors(0).AttachedConnector.AttachedTo
                AddStreamInformation(reflux.Name, Stages.First().ID, StreamInformation.Behavior.Feed, StreamInformation.Phase.L)
                SeedStream(reflux.Name, refluxSeed)

                ' the vapor of the new top stage goes to the condenser
                FlowSheet.Connect(Me, cond, 9, 0)
                Dim overhead = cond.GraphicObject.InputConnectors(0).AttachedConnector.AttachedFrom
                AddStreamInformation(overhead.Name, Stages.First().ID, StreamInformation.Behavior.OverheadVapor, StreamInformation.Phase.V)

                Dim level = SizeVesselForDynamics(DirectCast(cond, Vessel), condLiquid)
                If level > 0 Then placed("LC_cond") = AddLevelController(tag & "_LC_cond", cond, levelvalve, level, xr + 240, yt - 80)

                ' the drum pressure is held by the condenser duty (the duty stream carries the heat removed, positive;
                ' the cooling never closes completely)
                If cdutystream IsNot Nothing AndAlso level > 0 Then
                    Dim Qc0 = DirectCast(cdutystream, Streams.EnergyStream).EnergyFlow.GetValueOrDefault()
                    If Qc0 > 0 Then
                        placed("PC_cond") = AddController(tag & "_PC_cond", cond, "Operating Pressure", "Pa", UnitOfMeasure.pressure, cdutystream, "PROP_ES_0", "kW",
                                      Stages.First().P, 2.0, 0.02, 0.2 * Qc0, 3.0 * Qc0, Qc0, Qc0, xr + 240, yt - 130)
                    End If
                End If

                ReboiledAbsorber = True

            End If

            If hasreboiler Then

                Dim reb = FlowSheet.AddObject(GraphicObjects.ObjectType.Vessel, xr + 31, yb - 25, tag & "_reb_vessel")
                Dim boilupvalve = FlowSheet.AddObject(GraphicObjects.ObjectType.Valve, xr + 40, yb - 80, tag & "_boilup_valve")
                boilupvalve.GraphicObject.FlippedH = True
                Dim rebvalve = FlowSheet.AddObject(GraphicObjects.ObjectType.Valve, xr + 129, yb + 14, tag & "_bottoms_valve")
                Dim rebpump = FlowSheet.AddObject(GraphicObjects.ObjectType.Pump, xr + 181, yb + 20, tag & "_reb_pump")
                Dim rebrec = FlowSheet.AddObject(GraphicObjects.ObjectType.OT_Recycle, xl - 75, yb - 10, tag & "_reb_rec")
                placed("kettle") = reb
                placed("boilupvalve") = boilupvalve
                placed("bottomsvalve") = rebvalve
                placed("rebpump") = rebpump
                placed("rebrec") = rebrec
                If rdutystream IsNot Nothing Then placed("qr") = rdutystream

                ' the duty enters the kettle
                If rdutystream IsNot Nothing Then
                    FlowSheet.Disconnect(rdutystream, Me)
                    RemoveStreamInformation(EnergyStreams, rdutystream.Name)
                    FlowSheet.Connect(rdutystream, reb, 0, 6)
                End If

                ' the liquid of the kettle is the bottoms product, through its valve and the pump
                If bottomstream IsNot Nothing Then
                    FlowSheet.Disconnect(Me, bottomstream)
                    RemoveStreamInformation(MaterialStreams, bottomstream.Name)
                Else
                    bottomstream = FlowSheet.AddObject(GraphicObjects.ObjectType.MaterialStream, xr + 240, yb + 14, tag & "_bottoms")
                End If
                FlowSheet.Connect(reb, rebvalve, 1, 0)
                FlowSheet.Connect(rebvalve, rebpump, 0, 0)
                FlowSheet.Connect(rebpump, bottomstream, 0, 0)
                SizeValveForDynamics(DirectCast(rebvalve, Valve), kettleLiquid, False)
                placed("bottoms") = bottomstream

                ' the pump lifts the bottoms one bar
                With DirectCast(rebpump, Pump)
                    .CalcMode = Pump.CalculationMode.Delta_P
                    .DeltaP = 100000.0
                End With

                ' the liquid of the new bottom stage feeds the kettle
                FlowSheet.Connect(Me, reb, 1, 0)
                Dim kettlefeed = reb.GraphicObject.InputConnectors(0).AttachedConnector.AttachedFrom
                AddStreamInformation(kettlefeed.Name, Stages.Last().ID, StreamInformation.Behavior.BottomsLiquid, StreamInformation.Phase.L)

                ' the vapor of the kettle returns to the new bottom stage through its valve
                FlowSheet.Connect(reb, boilupvalve, 0, 0)
                FlowSheet.Connect(boilupvalve, rebrec, 0, 0)
                ' into the lowest free feed port, at the bottom of the column on the drawing
                Dim boilupPort = -1
                For ip = GraphicObject.InputConnectors.Count - 1 To 0 Step -1
                    If Not GraphicObject.InputConnectors(ip).IsAttached AndAlso GraphicObject.InputConnectors(ip).Type = GraphicObjects.ConType.ConIn Then
                        boilupPort = ip
                        Exit For
                    End If
                Next
                FlowSheet.Connect(rebrec, Me, 0, boilupPort)
                ' The boilup valve sees the bottom stage pressure, which rises with the vapor rate through the trays: across
                ' a drop much smaller than the column's, a small swing of that pressure shuts or opens it wide and the
                ' boilup and the bottom pressure chase each other. Twice the column drop keeps that loop gain below one.
                SizeValveForDynamics(DirectCast(boilupvalve, Valve), boilupSeed, True, 2.0 * (Stages.Last().P - Stages.First().P))
                Dim boilup = rebrec.GraphicObject.OutputConnectors(0).AttachedConnector.AttachedTo
                AddStreamInformation(boilup.Name, Stages.Last().ID, StreamInformation.Behavior.Feed, StreamInformation.Phase.V)
                SeedStream(boilup.Name, boilupSeed)

                ' the kettle holds the liquid it passes on: the bottoms and the liquid it boils
                Dim kettleHoldup As Tuple(Of Double(), Double, Double, Double) = Nothing
                If kettleLiquid IsNot Nothing AndAlso boilupSeed IsNot Nothing Then
                    kettleHoldup = Tuple.Create(kettleLiquid.Item1, kettleLiquid.Item2 + boilupSeed.Item2, kettleLiquid.Item3, kettleLiquid.Item4)
                End If
                Dim level = SizeVesselForDynamics(DirectCast(reb, Vessel), kettleHoldup)
                If level > 0 Then placed("LC_reb") = AddLevelController(tag & "_LC_reb", reb, rebvalve, level, xr + 129, yb + 70)

                RefluxedAbsorber = True

            End If

            ' with neither a condenser nor a reboiler the column is an absorber fed at both ends, by the reflux and the
            ' boilup; the bubble-point solvers do not solve absorbers
            ColumnType = ColType.AbsorptionColumn
            If SolvingMethodName.Contains("Bubble") OrElse SolvingMethodName.Contains("Modified") Then SolvingMethodName = "Naphtali-Sandholm"

            ' with no drum to take up the vapor, the pressure-driven vapor holdup of the explicit dynamic model hunts
            ' and drains the trays; the quasi-steady vapor model holds the column at its steady state
            SetDynamicProperty("Quasi-Steady Vapor", True)

            ArrangeConversionLayout(placed)

            RefreshStageNames()

            UpdateEditForm()
            FlowSheet.UpdateInterface()

        End Sub

        ''' <summary>Removes the top or the bottom stage, with its entries in the initial estimates and in the last
        ''' solution, so the remaining stages keep theirs.</summary>
        Private Sub RemoveEndStage(index As Integer)
            Stages.RemoveAt(index)
            For Each est In {InitialEstimates, GetLastSolution()}
                If est Is Nothing Then Continue For
                With est
                    If .LiqCompositions.Count > index Then .LiqCompositions.RemoveAt(index)
                    If .VapCompositions.Count > index Then .VapCompositions.RemoveAt(index)
                    If .LiqMolarFlows.Count > index Then .LiqMolarFlows.RemoveAt(index)
                    If .VapMolarFlows.Count > index Then .VapMolarFlows.RemoveAt(index)
                    If .StageTemps.Count > index Then .StageTemps.RemoveAt(index)
                End With
            Next
        End Sub

        ''' <summary>Puts a composition, molar flow, temperature and pressure on a stream (the outlet of a recycle block,
        ''' as its first estimate). Nothing to do without a seed or with one that is not usable.</summary>
        Private Sub SeedStream(streamID As String, seed As Tuple(Of Double(), Double, Double, Double))
            If seed Is Nothing OrElse Not FlowSheet.SimulationObjects.ContainsKey(streamID) Then Exit Sub
            Dim z = seed.Item1
            If z Is Nothing OrElse z.Sum() <= 0 OrElse Not seed.Item2.IsValidDouble() OrElse seed.Item2 <= 0 OrElse
               Not seed.Item3.IsValidDouble() OrElse seed.Item3 <= 0 OrElse Not seed.Item4.IsValidDouble() OrElse seed.Item4 <= 0 Then Exit Sub
            Dim ms = TryCast(FlowSheet.SimulationObjects(streamID), MaterialStream)
            If ms Is Nothing OrElse ms.Phases(0).Compounds.Count <> z.Length Then Exit Sub
            Try
                ms.PropertyPackage = PropertyPackage
                ms.SetOverallMolarComposition(z.NormalizeY())
                ms.SetMolarFlow(seed.Item2)
                ms.SetTemperature(seed.Item3)
                ms.SetPressure(seed.Item4)
                ms.SetFlashSpec("PT")
                ms.AssignSelfToPP()
                ms.Calculate()
            Catch ex As Exception
                ' an estimate only
            End Try
        End Sub

        Private Sub RemoveStreamInformation(col As Dictionary(Of String, StreamInformation), streamID As String)
            For Each key In col.Where(Function(kv) kv.Value.StreamID = streamID).Select(Function(kv) kv.Key).ToList()
                col.Remove(key)
            Next
        End Sub

        Private Sub AddStreamInformation(streamID As String, stageID As String, behavior As StreamInformation.Behavior, phase As StreamInformation.Phase)
            Dim si As New StreamInformation With {.ID = streamID, .StreamID = streamID, .AssociatedStage = stageID,
                .StreamBehavior = behavior, .StreamPhase = phase, .StreamType = StreamInformation.Type.Material,
                .StreamPosition = If(phase = StreamInformation.Phase.V AndAlso behavior = StreamInformation.Behavior.Feed, StreamInformation.Position.Below, StreamInformation.Position.Above)}
            MaterialStreams(si.ID) = si
        End Sub

        ''' <summary>A saturated stream (liquid at its bubble point, or vapor at its dew point) of a composition and
        ''' molar flow at a pressure, flashed; Nothing when the data are not usable or the flash fails.</summary>
        Private Function SaturatedStream(data As Tuple(Of Double(), Double, Double, Double), vapor As Boolean) As MaterialStream
            If data Is Nothing OrElse data.Item1 Is Nothing OrElse data.Item1.Sum() <= 0 OrElse Not data.Item2.IsValidDouble() OrElse data.Item2 <= 0 OrElse
               Not data.Item4.IsValidDouble() OrElse data.Item4 <= 0 Then Return Nothing
            Try
                Dim ms As New MaterialStream("", "", FlowSheet, PropertyPackage)
                FlowSheet.AddCompoundsToMaterialStream(ms)
                If ms.Phases(0).Compounds.Count <> data.Item1.Length Then Return Nothing
                ms.SetOverallMolarComposition(data.Item1.NormalizeY())
                ms.SetMolarFlow(data.Item2)
                ms.SetPressure(data.Item4)
                ms.SpecType = StreamSpec.Pressure_and_VaporFraction
                ms.Phases(2).Properties.molarfraction = If(vapor, 1.0, 0.0)
                ms.AssignSelfToPP()
                ms.Calculate()
                If ms.GetMassFlow().IsValidDouble() AndAlso ms.Phases(0).Properties.density.GetValueOrDefault() > 0 Then Return ms
            Catch ex As Exception
            End Try
            Return Nothing
        End Function

        ''' <summary>
        ''' Sizes a valve for the dynamic run: Kv mode on a linear characteristic, with the Kv that passes the flow of the
        ''' last solution at half opening across a small pressure drop: half the drop at which the saturated liquid
        ''' chokes, or for a vapor three percent of the pressure or <paramref name="minimumDrop"/> if larger. Left as it
        ''' is without a usable flow.
        ''' </summary>
        Private Sub SizeValveForDynamics(valve As Valve, data As Tuple(Of Double(), Double, Double, Double), vapor As Boolean, Optional minimumDrop As Double = 0.0)
            Dim ms = SaturatedStream(data, vapor)
            If ms Is Nothing Then Exit Sub
            Try
                Dim P = data.Item4, Ti = ms.GetTemperature()
                Dim pp = DirectCast(ms.PropertyPackage, PropertyPackages.PropertyPackage)
                pp.CurrentMaterialStream = ms
                Dim W = ms.GetMassFlow() * 3600.0
                Dim rho = ms.Phases(0).Properties.density.GetValueOrDefault()
                Dim unit As Double
                If vapor Then
                    Dim Cp = pp.AUX_CPm(PropertyPackages.Phase.Vapor, Ti) * ms.Phases(0).Properties.molecularWeight.GetValueOrDefault()
                    Dim k = Cp / (Cp - 8.314)
                    If Not k.IsValidDouble() OrElse k <= 1.0 Then k = 1.3
                    Dim dP = Math.Min(Math.Max(0.03 * P, minimumDrop), 0.5 * P)
                    unit = valve.WGas(1.0, P / 100000.0, (P - dP) / 100000.0, k, rho)
                Else
                    Dim Pv = pp.AUX_PVAPM(PropertyPackages.Phase.Liquid, Ti)
                    Dim Pc = pp.AUX_PCM(PropertyPackages.Phase.Liquid)
                    If Not Pv.IsValidDouble() OrElse Pv <= 0 Then Pv = P
                    If Not Pc.IsValidDouble() OrElse Pc <= P Then Pc = 10.0 * P
                    Dim FF = 0.96 - 0.28 * Math.Sqrt(Math.Min(Pv / Pc, 1.0))
                    Dim dP = 0.5 * 0.9 ^ 2 * Math.Max(P - FF * Pv, 0.01 * P)
                    unit = valve.WLiquid(1.0, P / 100000.0, (P - dP) / 100000.0, rho, Pv / 100000.0, Pc / 100000.0)
                End If
                If Not unit.IsValidDouble() OrElse unit <= 0 Then Exit Sub
                valve.CalcMode = Valve.CalculationMode.Kv_General
                valve.Kv = 2.0 * W / unit
                valve.EnableOpeningKvRelationship = True
                valve.DefinedOpeningKvRelationShipType = Valve.OpeningKvRelationshipType.Linear
                valve.OpeningPct = 50.0
            Catch ex As Exception
                ' the valve keeps its steady-state settings
            End Try
        End Sub

        ''' <summary>
        ''' Sizes a vessel for the dynamic run: a vertical drum three diameters tall that holds five minutes of the liquid
        ''' it passes when half full, starting half full of that liquid, with the internal-energy balance. Returns the
        ''' starting level (m), the set point of
        ''' its level controller, or zero when there is no usable flow.
        ''' </summary>
        Private Function SizeVesselForDynamics(vessel As Vessel, liquid As Tuple(Of Double(), Double, Double, Double)) As Double
            Dim ms = SaturatedStream(liquid, False)
            If ms Is Nothing Then Return 0.0
            Dim Q = ms.GetMassFlow() / ms.Phases(0).Properties.density.GetValueOrDefault()
            If Not Q.IsValidDouble() OrElse Q <= 0 Then Return 0.0
            Dim vol = 2.0 * 300.0 * Q
            Dim D = (4.0 * vol / (3.0 * Math.PI)) ^ (1.0 / 3.0)
            Dim H = 3.0 * D
            vessel.SetDynamicProperty("Volume", vol)
            vessel.SetDynamicProperty("Height", H)
            vessel.SetDynamicProperty("Liquid Level", 0.5 * H)
            vessel.SetDynamicProperty("Initialize using Inlet Stream", True)
            vessel.SetDynamicProperty("Initialize at Liquid Level", True)
            ' the internal-energy balance lets the duty move the pressure: a kettle that boils more than it sends out
            ' pressurizes, which pushes the boilup up (heating at constant pressure only boils, and the volume flash at the
            ' boiling temperature condenses the vapor back, so the pressure stays at the vapor pressure)
            vessel.SetDynamicProperty("Rigorous Energy Balance (UV)", True)
            ' the default floor is the atmosphere, above the pressure of a vacuum column
            vessel.SetDynamicProperty("Minimum Pressure", 0.1 * liquid.Item4)
            Return 0.5 * H
        End Function

        ''' <summary>Adds a PI controller that holds the liquid level of a vessel by the opening of the valve its liquid
        ''' leaves through: more level, more opening.</summary>
        Private Function AddLevelController(controllerTag As String, vessel As ISimulationObject, valve As ISimulationObject, setpoint As Double, x As Integer, y As Integer) As ISimulationObject
            Return AddController(controllerTag, vessel, "Liquid Level", "m", UnitOfMeasure.distance, valve, "PROP_VA_5", "",
                          setpoint, 1.5, 0.01, 0.0, 100.0, 50.0, 100.0, x, y)
        End Function

        ''' <summary>Adds a reverse-acting PI controller (the output rises with the measured value).</summary>
        Private Function AddController(controllerTag As String, measured As ISimulationObject, measuredProperty As String, measuredUnits As String,
                                  measuredUnitsType As UnitOfMeasure, manipulated As ISimulationObject, manipulatedProperty As String,
                                  manipulatedUnits As String, setpoint As Double, kp As Double, ki As Double, outMin As Double, outMax As Double,
                                  offset As Double, span As Double, x As Integer, y As Integer) As ISimulationObject
            Dim pid = TryCast(FlowSheet.AddObject(GraphicObjects.ObjectType.Controller_PID, x, y, controllerTag), SpecialOps.PIDController)
            If pid Is Nothing Then Return Nothing
            pid.ControlledObjectData = New SpecialOps.Helpers.SpecialOpObjectInfo With {.ID = measured.Name, .Name = measured.GraphicObject.Tag,
                .PropertyName = measuredProperty, .ObjectType = measured.GetDisplayName(), .Units = measuredUnits, .UnitsType = measuredUnitsType}
            pid.ManipulatedObjectData = New SpecialOps.Helpers.SpecialOpObjectInfo With {.ID = manipulated.Name, .Name = manipulated.GraphicObject.Tag,
                .PropertyName = manipulatedProperty, .ObjectType = manipulated.GetDisplayName(), .Units = manipulatedUnits, .UnitsType = UnitOfMeasure.none}
            pid.SetPoint = setpoint
            pid.Kp = kp
            pid.Ki = ki
            pid.Kd = 0.0
            pid.OutputMin = outMin
            pid.OutputMax = outMax
            pid.Offset = offset
            pid.ManipulatedVariableSpan = span
            pid.WindupGuard = 100.0
            pid.ReverseActing = True
            Return pid
        End Function

        ''' <summary>
        ''' Lays out the objects the conversion added around the column, now drawn as an absorber (0.3 times as wide as it
        ''' is tall): above the top, the condenser drum with its splitter and valves to the right and the reflux line
        ''' coming back under them; below the bottom, the kettle with the bottoms line to the right and the boilup valve
        ''' under the column; the recycle blocks to the left; the controllers above their valves; and every stream
        ''' between two of them halfway along. The drawing surface pushes a new object that lands on another one down until
        ''' it finds room, which scattered them.
        ''' </summary>
        Private Sub ArrangeConversionLayout(placed As Dictionary(Of String, ISimulationObject))

            Dim go = GraphicObject
            Dim H = go.Height
            go.Width = 0.3 * H
            Dim X0 = go.X, Y0 = go.Y, R = X0 + go.Width, Yb = Y0 + H

            Dim place = Sub(key As String, x As Double, y As Double, flipped As Boolean)
                            Dim o As ISimulationObject = Nothing
                            If placed.TryGetValue(key, o) AndAlso o IsNot Nothing Then
                                o.GraphicObject.X = x
                                o.GraphicObject.Y = y
                                o.GraphicObject.FlippedH = flipped
                            End If
                        End Sub

            ' condenser above the top: drum, the vapor and the liquid to the right, the reflux coming back underneath
            place("drum", R + 110, Y0 - 150, False)
            place("qc", R + 125, Y0 - 220, False)
            place("PC_cond", R + 110, Y0 - 300, False)
            place("vapvalve", R + 250, Y0 - 180, False)
            place("vapor", If(placed.ContainsKey("vapvalve"), R + 370, R + 250), Y0 - 180, False)
            place("split", R + 250, Y0 - 100, False)
            place("distvalve", R + 370, Y0 - 100, False)
            place("dist", R + 490, Y0 - 100, False)
            place("LC_cond", R + 370, Y0 - 300, False)
            place("refluxvalve", R + 250, Y0 - 30, True)
            place("condpump", R + 130, Y0 - 32, True)
            place("condrec", X0 - 90, Y0 - 60, False)

            ' reboiler below the bottom: kettle and the bottoms to the right, the boilup going back left under the column
            place("kettle", R + 110, Yb + 20, False)
            place("boilupvalve", X0 + go.Width / 2 - 10, Yb + 90, True)
            place("qr", R + 125, Yb + 110, False)
            place("bottomsvalve", R + 250, Yb + 50, False)
            place("rebpump", R + 370, Yb + 48, False)
            place("bottoms", R + 490, Yb + 50, False)
            place("LC_reb", R + 250, Yb + 130, False)
            place("rebrec", X0 - 90, Yb + 90, False)

            ' the streams between two of these objects (or one of them and the column), halfway along
            Dim owners = placed.Values.Where(Function(o) o IsNot Nothing).Select(Function(o) o.GraphicObject).ToList()
            owners.Add(go)
            Dim streams As New HashSet(Of IGraphicObject)
            For Each g In owners
                For Each c In g.OutputConnectors
                    If c.IsAttached AndAlso c.AttachedConnector IsNot Nothing Then streams.Add(c.AttachedConnector.AttachedTo)
                Next
                For Each c In g.InputConnectors
                    If c.IsAttached AndAlso c.AttachedConnector IsNot Nothing Then streams.Add(c.AttachedConnector.AttachedFrom)
                Next
            Next
            For Each st In streams
                If st Is Nothing OrElse owners.Contains(st) Then Continue For
                If st.ObjectType <> GraphicObjects.ObjectType.MaterialStream AndAlso st.ObjectType <> GraphicObjects.ObjectType.EnergyStream Then Continue For
                If Not st.InputConnectors(0).IsAttached OrElse Not st.OutputConnectors(0).IsAttached Then Continue For
                Dim a = st.InputConnectors(0).AttachedConnector.AttachedFrom
                Dim b = st.OutputConnectors(0).AttachedConnector.AttachedTo
                If Not owners.Contains(a) OrElse Not owners.Contains(b) Then Continue For
                Dim leftward = b.X + b.Width / 2 < a.X + a.Width / 2
                Dim xa = If(leftward, a.X, a.X + a.Width), xb = If(leftward, b.X + b.Width, b.X)
                st.X = (xa + xb) / 2 - st.Width / 2
                st.Y = (a.Y + a.Height / 2 + b.Y + b.Height / 2) / 2 - st.Height / 2
                st.FlippedH = leftward
            Next

        End Sub

        ''' <summary>Connects a feed to the stage named as the editor shows it, e.g. "Stage10" (Stage1 is the
        ''' condenser when there is one).</summary>
        Public Sub ConnectFeed(feed As ISimulationObject, stageName As String)
            ConnectFeed(feed, StageIndexOf(stageName))
        End Sub

        ''' <summary>Connects a feed to a stage by its zero-based index: 0 is the top stage (the condenser, which
        ''' the editor calls Stage1), so the editor's StageN is index N - 1.</summary>
        Public Sub ConnectFeed(feed As ISimulationObject, stagenumber As Integer)

            Dim i As Integer = 0
            Dim success As Boolean = False
            For Each con In GraphicObject.InputConnectors
                If Not con.IsAttached Then
                    FlowSheet.ConnectObjects(feed.GraphicObject, GraphicObject, 0, i)
                    Dim msi As New StreamInformation With {.ID = feed.Name, .StreamID = feed.Name,
                        .AssociatedStage = Stages(stagenumber).ID,
                        .StreamBehavior = StreamInformation.Behavior.Feed,
                        .StreamType = StreamInformation.Type.Material}
                    MaterialStreams.Add(msi.ID, msi)
                    success = True
                    Exit For
                End If
                i += 1
            Next
            If Not success Then Throw New Exception(L10n.T("A feed port isn't available"))

        End Sub

        ''' <summary>Connects the overhead vapor product stream to the top stage (condenser) of the column.</summary>
        ''' <param name="stream">The material stream that receives the overhead vapor.</param>
        Public Sub ConnectVaporProduct(stream As ISimulationObject)

            FlowSheet.ConnectObjects(GraphicObject, stream.GraphicObject, 9, 0)
            Dim msi As New StreamInformation With {.ID = stream.Name, .StreamID = stream.Name,
                        .AssociatedStage = Stages(0).ID,
                        .StreamBehavior = StreamInformation.Behavior.OverheadVapor,
                        .StreamType = StreamInformation.Type.Material}
            MaterialStreams.Add(msi.ID, msi)

        End Sub

        ''' <summary>Connects the distillate (liquid top product) stream to the top stage (condenser) of the column.</summary>
        ''' <param name="stream">The material stream that receives the distillate.</param>
        Public Sub ConnectDistillate(stream As ISimulationObject)

            FlowSheet.ConnectObjects(GraphicObject, stream.GraphicObject, 0, 0)
            Dim msi As New StreamInformation With {.ID = stream.Name, .StreamID = stream.Name,
                        .AssociatedStage = Stages(0).ID,
                        .StreamBehavior = StreamInformation.Behavior.Distillate,
                        .StreamType = StreamInformation.Type.Material}
            MaterialStreams.Add(msi.ID, msi)

        End Sub

        ''' <summary>Connects the bottoms liquid product stream to the bottom stage (reboiler) of the column.</summary>
        ''' <param name="stream">The material stream that receives the bottoms product.</param>
        Public Sub ConnectBottoms(stream As ISimulationObject)

            FlowSheet.ConnectObjects(GraphicObject, stream.GraphicObject, 1, 0)
            Dim msi As New StreamInformation With {.ID = stream.Name, .StreamID = stream.Name,
                        .AssociatedStage = Stages.Last.ID,
                        .StreamBehavior = StreamInformation.Behavior.BottomsLiquid,
                        .StreamType = StreamInformation.Type.Material}
            MaterialStreams.Add(msi.ID, msi)

        End Sub

        ''' <summary>Connects the energy stream that carries the condenser duty out of the column.</summary>
        ''' <param name="stream">The energy stream for the condenser duty.</param>
        Public Sub ConnectCondenserDuty(stream As ISimulationObject)

            FlowSheet.ConnectObjects(GraphicObject, stream.GraphicObject, 10, 0)
            Dim msi As New StreamInformation With {.ID = stream.Name, .StreamID = stream.Name,
                        .AssociatedStage = Stages(0).ID,
                        .StreamBehavior = StreamInformation.Behavior.Distillate,
                        .StreamType = StreamInformation.Type.Energy}
            EnergyStreams.Add(msi.ID, msi)

        End Sub

        ''' <summary>Connects the energy stream that supplies the reboiler duty to the column.</summary>
        ''' <param name="stream">The energy stream for the reboiler duty.</param>
        Public Sub ConnectReboilerDuty(stream As ISimulationObject)

            FlowSheet.ConnectObjects(stream.GraphicObject, GraphicObject, 0, 10)
            Dim msi As New StreamInformation With {.ID = stream.Name, .StreamID = stream.Name,
                        .AssociatedStage = Stages.Last.ID,
                        .StreamBehavior = StreamInformation.Behavior.BottomsLiquid,
                        .StreamType = StreamInformation.Type.Energy}
            EnergyStreams.Add(msi.ID, msi)

        End Sub

        ''' <summary>
        ''' Sets the condenser specification. The spec type is a <c>ColumnSpec.SpecType</c> name (Heat_Duty,
        ''' Product_Molar_Flow_Rate, Component_Molar_Flow_Rate, Product_Mass_Flow_Rate, Component_Mass_Flow_Rate,
        ''' Component_Fraction, Component_Recovery, Stream_Ratio, Temperature, Feed_Recovery) or a common alias such as
        ''' "Reflux_Ratio", "Duty" or "Temp"; a unit in parentheses after the name is used when
        ''' <paramref name="units"/> is empty.
        ''' </summary>
        ''' <param name="spectype">The specification type name or alias.</param>
        ''' <param name="value">The specification value, expressed in <paramref name="units"/>.</param>
        ''' <param name="units">The unit of the value. For a component fraction spec this is the basis, "Molar" (default when empty) or "Mass".</param>
        ''' <param name="compound">The compound name for component-based specifications.</param>
        Public Sub SetCondenserSpec(spectype As String, value As Double, units As String, Optional compound As String = "")

            ParseSpecUnits(spectype, units)
            spectype = NormalizeSpecType(spectype)
            If spectype = "Reflux_Ratio" Then spectype = "Stream_Ratio"

            Dim sp As New ColumnSpec()
            [Enum].TryParse(Of ColumnSpec.SpecType)(spectype, sp.SType)
            sp.SpecValue = value
            sp.SpecUnit = If(sp.SType = ColumnSpec.SpecType.Component_Fraction, FractionBasis(units), units)
            sp.ComponentID = compound

            Specs("C") = sp

        End Sub

        ''' <summary>
        ''' Sets the reboiler specification. The spec type is a <c>ColumnSpec.SpecType</c> name (Heat_Duty,
        ''' Product_Molar_Flow_Rate, Component_Molar_Flow_Rate, Product_Mass_Flow_Rate, Component_Mass_Flow_Rate,
        ''' Component_Fraction, Component_Recovery, Stream_Ratio, Temperature, Feed_Recovery) or a common alias such as
        ''' "Boilup_Ratio", "Duty" or "Temp"; a unit in parentheses after the name is used when
        ''' <paramref name="units"/> is empty.
        ''' </summary>
        ''' <param name="spectype">The specification type name or alias.</param>
        ''' <param name="value">The specification value, expressed in <paramref name="units"/>.</param>
        ''' <param name="units">The unit of the value. For a component fraction spec this is the basis, "Molar" (default when empty) or "Mass".</param>
        ''' <param name="compound">The compound name for component-based specifications.</param>
        Public Sub SetReboilerSpec(spectype As String, value As Double, units As String, Optional compound As String = "")

            ParseSpecUnits(spectype, units)
            spectype = NormalizeSpecType(spectype)
            If spectype = "Boilup_Ratio" Or spectype = "BoilUp_Ratio" Then spectype = "Stream_Ratio"

            Dim sp As New ColumnSpec()
            [Enum].TryParse(Of ColumnSpec.SpecType)(spectype, sp.SType)
            sp.SpecValue = value
            sp.SpecUnit = If(sp.SType = ColumnSpec.SpecType.Component_Fraction, FractionBasis(units), units)
            sp.ComponentID = compound

            Specs("R") = sp

        End Sub

        ''' <summary>
        ''' The basis of a component fraction spec as the solvers read it: "Molar" or "Mass". An empty
        ''' unit is a mole fraction, the way the editor and the texts quote purities; the solvers read
        ''' anything but "M" or "Molar" as mass, so an empty unit used to become a mass fraction.
        ''' </summary>
        Private Shared Function FractionBasis(units As String) As String
            Select Case If(units, "").Trim().ToLowerInvariant()
                Case "mass", "w", "we", "kg/kg", "mass fraction", "wt"
                    Return "Mass"
                Case "", "m", "mol", "mole", "molar", "mol/mol", "mole fraction", "molar fraction"
                    Return "Molar"
                Case Else
                    Throw New ArgumentException(L10n.T("'{0}' is not a basis for a component fraction spec. Use ""Molar"" or ""Mass"".", units))
            End Select
        End Function

        ''' <summary>
        ''' Takes the unit out of a spec type that carries it in parentheses, as the property grid
        ''' writes it: "Product Flow Rate (mol/s)". An explicit unit argument wins.
        ''' </summary>
        Private Shared Sub ParseSpecUnits(ByRef spectype As String, ByRef units As String)

            Dim parenStart = spectype.IndexOf("("c)
            If parenStart >= 0 Then
                Dim parenEnd = spectype.IndexOf(")"c, parenStart)
                If parenEnd > parenStart Then
                    Dim extracted = spectype.Substring(parenStart + 1, parenEnd - parenStart - 1).Trim()
                    If String.IsNullOrEmpty(units) Then units = extracted
                    spectype = spectype.Substring(0, parenStart).Trim()
                End If
            End If

        End Sub

        ''' <summary>
        ''' Maps the common ways of naming a spec onto the enum member. Only strings that do not
        ''' already parse are touched: every ColumnSpec.SpecType name falls through unchanged. This
        ''' matters because TryParse leaves the enum at its default, Heat_Duty, when it fails, so a
        ''' name it does not recognise used to become a duty spec carrying a flow rate.
        ''' </summary>
        Private Shared Function NormalizeSpecType(spectype As String) As String

            spectype = spectype.Replace(" ", "_")

            Select Case spectype.ToLowerInvariant()
                Case "product_flow_rate", "product_molar_flow", "molar_flow_rate", "molar_flow"
                    Return "Product_Molar_Flow_Rate"
                Case "mass_flow_rate", "mass_flow", "product_mass_flow"
                    Return "Product_Mass_Flow_Rate"
                Case "component_molar_flow", "comp_molar_flow"
                    Return "Component_Molar_Flow_Rate"
                Case "component_mass_flow", "comp_mass_flow"
                    Return "Component_Mass_Flow_Rate"
                Case "component_frac", "comp_fraction", "comp_frac"
                    Return "Component_Fraction"
                Case "component_rec", "comp_recovery", "comp_rec"
                    Return "Component_Recovery"
                Case "heat", "duty", "q"
                    Return "Heat_Duty"
                Case "ratio", "reflux", "reflux_ratio", "boilup", "boilup_ratio"
                    Return "Stream_Ratio"
                Case "temp", "t"
                    Return "Temperature"
                Case "feed_rec", "recovery"
                    Return "Feed_Recovery"
                Case Else
                    Return spectype
            End Select

        End Function

        ''' <summary>Creates a deep copy of this object by round-tripping through XML serialization.</summary>
        ''' <returns>A new <see cref="DistillationColumn"/> instance with the same property values.</returns>
        Public Overrides Function CloneXML() As Object
            Dim obj As ICustomXMLSerialization = New DistillationColumn()
            obj.LoadData(Me.SaveData)
            Return obj
        End Function

        Public Overloads Overrides Function GetProperties(ByVal proptype As Interfaces.Enums.PropertyType) As String()
            Dim i As Integer = 0
            Dim proplist As New ArrayList
            Dim basecol = MyBase.GetProperties(proptype)
            If basecol.Length > 0 Then proplist.AddRange(basecol)
            Select Case proptype
                Case PropertyType.RO
                    For i = 5 To 7
                        proplist.Add("PROP_DC_" + CStr(i))
                    Next
                    For i = 1 To Me.Stages.Count
                        proplist.Add("Stage_Temperature_" + CStr(i))
                    Next
                    For i = 1 To Me.Stages.Count
                        proplist.Add("Stage_VaporFlow_" + CStr(i))
                        proplist.Add("Stage_LiquidFlow_" + CStr(i))
                    Next
                    proplist.Add("Sump_LiquidLevel")
                Case PropertyType.RW, PropertyType.ALL
                    For i = 2 To 2
                        proplist.Add("PROP_DC_" + CStr(i))
                    Next
                    For i = 5 To 8
                        proplist.Add("PROP_DC_" + CStr(i))
                    Next
                    For i = 1 To Me.Stages.Count
                        proplist.Add("Stage_Pressure_" + CStr(i))
                    Next
                    For i = 1 To Me.Stages.Count
                        proplist.Add("Stage_Efficiency_" + CStr(i))
                    Next
                    For i = 1 To Me.Stages.Count
                        proplist.Add("Stage_Temperature_" + CStr(i))
                    Next
                    For i = 1 To Me.Stages.Count
                        proplist.Add("Stage_LiquidLevel_" + CStr(i))
                    Next
                    If proptype = PropertyType.ALL Then
                        For i = 1 To Me.Stages.Count
                            proplist.Add("Stage_VaporFlow_" + CStr(i))
                            proplist.Add("Stage_LiquidFlow_" + CStr(i))
                        Next
                    End If
                    proplist.Add("Sump_LiquidLevel")
                    proplist.Add("Condenser_Specification_Value")
                    proplist.Add("Reboiler_Specification_Value")
                    proplist.Add("Global_Stage_Efficiency")
                    proplist.Add("Condenser_Calculated_Value")
                    proplist.Add("Reboiler_Calculated_Value")
                    For Each si In MaterialStreams.Values
                        Try
                            Dim streamtag = FlowSheet.SimulationObjects(si.StreamID).GraphicObject.Tag
                            proplist.Add(String.Format("Stream '{0}' Stage Index", streamtag))
                        Catch ex As Exception
                        End Try
                    Next
                    For Each si In MaterialStreams.Values
                        If si.StreamBehavior = StreamInformation.Behavior.Sidedraw Then
                            Try
                                Dim streamtag = FlowSheet.SimulationObjects(si.StreamID).GraphicObject.Tag
                                proplist.Add(String.Format("Stream '{0}' Side Draw Molar Flow", streamtag))
                            Catch ex As Exception
                            End Try
                        End If
                    Next
                    proplist.Add("Estimated Height")
                    proplist.Add("Estimated Diameter")
                Case PropertyType.WR
                    For i = 2 To 2
                        proplist.Add("PROP_DC_" + CStr(i))
                    Next
                    proplist.Add("PROP_DC_7")
                    proplist.Add("PROP_DC_8")
                    For i = 1 To Me.Stages.Count
                        proplist.Add("Stage_Pressure_" + CStr(i))
                    Next
                    For i = 1 To Me.Stages.Count
                        proplist.Add("Stage_Efficiency_" + CStr(i))
                    Next
                    proplist.Add("Condenser_Specification_Value")
                    proplist.Add("Reboiler_Specification_Value")
                    proplist.Add("Global_Stage_Efficiency")
                    For Each si In MaterialStreams.Values
                        Try
                            Dim streamtag = FlowSheet.SimulationObjects(si.StreamID).GraphicObject.Tag
                            proplist.Add(String.Format("Stream '{0}' Stage Index", streamtag))
                        Catch ex As Exception
                        End Try
                    Next
                    For Each si In MaterialStreams.Values
                        If si.StreamBehavior = StreamInformation.Behavior.Sidedraw Then
                            Try
                                Dim streamtag = FlowSheet.SimulationObjects(si.StreamID).GraphicObject.Tag
                                proplist.Add(String.Format("Stream '{0}' Side Draw Molar Flow", streamtag))
                            Catch ex As Exception
                            End Try
                        End If
                    Next
            End Select
            Return proplist.ToArray(GetType(System.String))
            proplist = Nothing
        End Function

        Public Overrides Function GetPropertyValue(ByVal prop As String, Optional ByVal su As Interfaces.IUnitsOfMeasure = Nothing) As Object

            Dim val0 As Object = MyBase.GetPropertyValue(prop, su)

            If Not val0 Is Nothing Then

                Return val0

            Else

                If su Is Nothing Then su = New SystemsOfUnits.SI

                Dim cv As New SystemsOfUnits.Converter
                Dim value As Object = Nothing
                Dim propidx As Integer = -1

                If prop.StartsWith("PROP_DC_") Then
                    Integer.TryParse(prop.Split("_")(2), propidx)
                End If

                Select Case propidx

                    Case 0
                        'PROP_DC_0	Condenser Pressure
                        value = SystemsOfUnits.Converter.ConvertFromSI(su.pressure, Me.Stages.First.P)
                    Case 1
                        'PROP_DC_1	Reboiler Pressure
                        value = SystemsOfUnits.Converter.ConvertFromSI(su.pressure, Me.Stages.Last.P)
                    Case 2
                        'PROP_DC_2	Condenser Pressure Drop
                        value = SystemsOfUnits.Converter.ConvertFromSI(su.deltaP, Me.CondenserDeltaP)
                    Case 5
                        'PROP_DC_5	Condenser Duty
                        value = SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.CondenserDuty)
                    Case 6
                        'PROP_DC_6	Reboiler Duty
                        value = SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.ReboilerDuty)
                    Case 7
                        'PROP_DC_7	Number of Stages
                        value = Me.NumberOfStages
                    Case 8
                        value = ColumnPressureDrop.ConvertFromSI(su.deltaP)
                End Select

                Select Case prop
                    Case "Condenser_Specification_Value"
                        value = Me.Specs("C").SpecValue
                    Case "Reboiler_Specification_Value"
                        value = Me.Specs("R").SpecValue
                    Case "Condenser_Calculated_Value"
                        value = Me.Specs("C").CalculatedValue
                    Case "Reboiler_Calculated_Value"
                        value = Me.Specs("R").CalculatedValue
                    Case "Estimated Height"
                        value = EstimatedHeight.ConvertFromSI(su.diameter)
                    Case "Estimated Diameter"
                        value = EstimatedDiameter.ConvertFromSI(su.diameter)
                End Select

                If prop.Contains("Stage_Pressure_") Then
                    Dim stageindex As Integer = prop.Split("_")(2)
                    If Me.Stages.Count >= stageindex Then value = SystemsOfUnits.Converter.ConvertFromSI(su.pressure, Me.Stages(stageindex - 1).P)
                End If

                If prop.Contains("Stage_Temperature_") Then
                    Dim stageindex As Integer = prop.Split("_")(2)
                    If Me.Stages.Count >= stageindex Then value = SystemsOfUnits.Converter.ConvertFromSI(su.temperature, Me.Stages(stageindex - 1).T)
                End If

                If prop = "Sump_LiquidLevel" Then value = SystemsOfUnits.Converter.ConvertFromSI(su.distance, BottomLiquidLevel)

                If prop.Contains("Stage_LiquidLevel_") Then
                    Dim stageindex As Integer = prop.Split("_")(2)
                    If Me.Stages.Count >= stageindex Then value = SystemsOfUnits.Converter.ConvertFromSI(su.distance, Me.Stages(stageindex - 1).LiquidLevel)
                End If

                'the vapor a stage sends up and the liquid it sends down (the last steady-state or dynamic rates)
                If prop.Contains("Stage_VaporFlow_") Then
                    Dim stageindex As Integer = prop.Split("_")(2)
                    If Me.Stages.Count >= stageindex Then value = SystemsOfUnits.Converter.ConvertFromSI(su.molarflow, Me.Stages(stageindex - 1).Vout.Value)
                End If

                If prop.Contains("Stage_LiquidFlow_") Then
                    Dim stageindex As Integer = prop.Split("_")(2)
                    If Me.Stages.Count >= stageindex Then value = SystemsOfUnits.Converter.ConvertFromSI(su.molarflow, Me.Stages(stageindex - 1).Lout.Value)
                End If

                If prop.Contains("Stage_Efficiency_") Then
                    Dim stageindex As Integer = prop.Split("_")(2)
                    If Me.Stages.Count >= stageindex Then value = Me.Stages(stageindex - 1).Efficiency
                End If

                If prop.Contains("Global_Stage_Efficiency") Then value = "N/D"

                If prop.Contains("Stage Index") Then
                    For Each si In MaterialStreams.Values
                        Try
                            Dim streamtag = FlowSheet.SimulationObjects(si.StreamID).GraphicObject.Tag
                            If prop = String.Format("Stream '{0}' Stage Index", streamtag) Then
                                If si.StreamBehavior = StreamInformation.Behavior.BottomsLiquid Then
                                    value = Stages.Count - 1
                                ElseIf si.StreamBehavior = StreamInformation.Behavior.Distillate Then
                                    value = 0
                                ElseIf si.StreamBehavior = StreamInformation.Behavior.OverheadVapor Then
                                    value = 0
                                Else
                                    value = StageIndex(si.AssociatedStage)
                                End If
                                Return value
                            End If
                        Catch ex As Exception
                        End Try
                    Next
                End If

                If prop.Contains("Side Draw Molar Flow") Then
                    For Each si In MaterialStreams.Values
                        Try
                            Dim streamtag = FlowSheet.SimulationObjects(si.StreamID).GraphicObject.Tag
                            If prop = String.Format("Stream '{0}' Side Draw Molar Flow", streamtag) Then
                                value = si.FlowRate.Value.ConvertFromSI(su.molarflow)
                                Return value
                            End If
                        Catch ex As Exception
                        End Try
                    Next
                End If

                Return value
            End If

        End Function

        Public Overrides Function GetPropertyUnit(ByVal prop As String, Optional ByVal su As Interfaces.IUnitsOfMeasure = Nothing) As String

            Dim u0 As String = MyBase.GetPropertyUnit(prop, su)

            If u0 <> "NF" Then

                Return u0

            Else

                If su Is Nothing Then su = New SystemsOfUnits.SI

                Dim cv As New SystemsOfUnits.Converter
                Dim value As String = ""
                Dim propidx As Integer = -1

                If prop.Contains("Stage Index") Then Return ""

                Try
                    Integer.TryParse(prop.Split("_")(2), propidx)
                Catch ex As Exception
                End Try

                Select Case propidx

                    Case 0
                        'PROP_DC_0	Condenser Pressure
                        value = su.pressure
                    Case 1
                        'PROP_DC_1	Reboiler Pressure
                        value = su.pressure
                    Case 2
                        'PROP_DC_2	Condenser Pressure Drop
                        value = su.deltaP
                    Case 4
                        value = su.molarflow
                    Case 5
                        'PROP_DC_5	Condenser Duty
                        value = su.heatflow
                    Case 6
                        'PROP_DC_6	Reboiler Duty
                        value = su.heatflow
                    Case 7
                        'PROP_DC_7	Number of Stages
                        value = ""
                    Case 8
                        value = su.deltaP
                End Select

                Select Case prop
                    Case "Condenser_Specification_Value", "Condenser_Calculated_Value"
                        value = "" 'Me.Specs("C").SpecUnit
                    Case "Reboiler_Specification_Value", "Reboiler_Calculated_Value"
                        value = "" 'Me.Specs("R").SpecUnit
                    Case "Estimated Height"
                        value = su.diameter
                    Case "Estimated Diameter"
                        value = su.diameter
                End Select

                If prop.Contains("Stage_Pressure") Then value = su.pressure
                If prop.Contains("Stage_Temperature") Then value = su.temperature
                If prop.Contains("Stage_LiquidLevel") Then value = su.distance
                If prop.Contains("Stage_VaporFlow") OrElse prop.Contains("Stage_LiquidFlow") Then value = su.molarflow
                If prop = "Sump_LiquidLevel" Then value = su.distance
                If prop.Contains("Stage_Efficiency") Then value = ""
                If prop.Contains("Molar Flow") Then value = su.molarflow

                Return value

            End If

        End Function

        Public Overrides Function SetPropertyValue(ByVal prop As String, ByVal propval As Object, Optional ByVal su As Interfaces.IUnitsOfMeasure = Nothing) As Boolean

            If MyBase.SetPropertyValue(prop, propval, su) Then Return True

            If su Is Nothing Then su = New SystemsOfUnits.SI
            Dim cv As New SystemsOfUnits.Converter

            If prop.Contains("PROP_DC") Then
                Dim propidx As Integer = -1
                Integer.TryParse(prop.Split("_")(2), propidx)
                Select Case propidx
                    Case 0
                        'PROP_DC_0	Condenser Pressure
                        SetTopStagePressure(SystemsOfUnits.Converter.ConvertToSI(su.pressure, propval))
                    Case 1
                        'PROP_DC_1	Reboiler Pressure
                        SetBottomStagePressure(SystemsOfUnits.Converter.ConvertToSI(su.pressure, propval))
                    Case 2
                        'PROP_DC_2	Condenser Pressure Drop
                        CondenserDeltaP = SystemsOfUnits.Converter.ConvertToSI(su.deltaP, propval)
                    Case 7
                        SetNumberOfStages(propval)
                    Case 8
                        ColumnPressureDrop = SystemsOfUnits.Converter.ConvertToSI(su.deltaP, propval)
                End Select
            End If

            Select Case prop
                Case "Condenser_Specification_Value"
                    Me.Specs("C").SpecValue = propval
                Case "Reboiler_Specification_Value"
                    Me.Specs("R").SpecValue = propval
            End Select

            If prop.Contains("Stage_Pressure_") Then
                Dim stageindex As Integer = prop.Split("_")(2)
                If Me.Stages.Count >= stageindex Then Me.Stages(stageindex - 1).P = SystemsOfUnits.Converter.ConvertToSI(su.pressure, propval)
            End If

            If prop.Contains("Stage_Temperature_") Then
                Dim stageindex As Integer = prop.Split("_")(2)
                If Me.Stages.Count >= stageindex Then Me.Stages(stageindex - 1).T = SystemsOfUnits.Converter.ConvertToSI(su.temperature, propval)
            End If

            If prop.Contains("Stage_Efficiency_") Then
                Dim stageindex As Integer = prop.Split("_")(2)
                If Me.Stages.Count >= stageindex Then Me.Stages(stageindex - 1).Efficiency = propval
            End If

            If prop = "Global_Stage_Efficiency" Then
                For Each st As Stage In Me.Stages
                    st.Efficiency = propval
                Next
            End If

            If prop.Contains("Stage Index") Then
                For Each si In MaterialStreams.Values
                    Try
                        Dim streamtag = FlowSheet.SimulationObjects(si.StreamID).GraphicObject.Tag
                        If prop = String.Format("Stream '{0}' Stage Index", streamtag) Then
                            si.AssociatedStage = Stages(Convert.ToInt32(propval)).ID
                            Exit For
                        End If
                    Catch ex As Exception
                    End Try
                Next
            End If

            If prop.Contains("Side Draw Molar Flow") Then
                For Each si In MaterialStreams.Values
                    Try
                        Dim streamtag = FlowSheet.SimulationObjects(si.StreamID).GraphicObject.Tag
                        If prop = String.Format("Stream '{0}' Side Draw Molar Flow", streamtag) Then
                            si.FlowRate.Value = Convert.ToDouble(propval).ConvertToSI(su.molarflow)
                            Exit For
                        End If
                    Catch ex As Exception
                    End Try
                Next
            End If

            Return 1

        End Function

        ''' <summary>Returns the raw bytes of the icon image for this unit operation.</summary>
        ''' <returns>A byte array containing the PNG image data for the icon.</returns>
        Public Overrides Function GetIconBitmapBytes() As Byte()

            Return GetBytesFromResource("DWSIM.UnitOperations.col_dc_32.png")

        End Function

        ''' <summary>Returns the localized description string for this unit operation type.</summary>
        ''' <returns>A translated description string identifying this unit operation type.</returns>
        Public Overrides Function GetDisplayDescription() As String
            Return ResMan.GetLocalString("CDEST_Desc")
        End Function

        ''' <summary>Returns the localized display name for this unit operation type.</summary>
        ''' <returns>A translated name string for this unit operation type.</returns>
        Public Overrides Function GetDisplayName() As String
            Return ResMan.GetLocalString("CDEST_Name")
        End Function

        ''' <summary>Gets a value indicating whether this unit operation is compatible with mobile interfaces. Always <c>True</c>.</summary>
        Public Overrides ReadOnly Property MobileCompatible As Boolean
            Get
                Return True
            End Get
        End Property

        ''' <summary>Generates a plain-text results report for this unit operation: condenser type, number of stages, condenser and reboiler duties, and the stage temperature, pressure, vapor flow and liquid flow profiles.</summary>
        ''' <param name="su">The unit system used for formatting output values.</param>
        ''' <param name="ci">The culture info used for number formatting.</param>
        ''' <param name="numberformat">A .NET numeric format string (e.g. "G6") applied to output values.</param>
        ''' <returns>A formatted multi-line string report.</returns>
        Public Overrides Function GetReport(su As IUnitsOfMeasure, ci As Globalization.CultureInfo, numberformat As String) As String

            Dim str As New Text.StringBuilder

            str.AppendLine(L10n.T("Distillation Column: {0}", Me.GraphicObject.Tag))
            str.AppendLine(L10n.T("Property Package: {0}", Me.PropertyPackage.ComponentName))
            str.AppendLine()
            str.AppendLine(L10n.T("Calculation parameters"))
            str.AppendLine()
            str.AppendLine(("    " & L10n.T("Condenser type: {0}", Me.CondenserType.ToString)))
            str.AppendLine(("    " & L10n.T("Number of Stages: {0}", Me.Stages.Count)))
            str.AppendLine()
            str.AppendLine("Results")
            str.AppendLine()
            str.AppendLine(("    " & L10n.T("Condenser heat duty: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.CondenserDuty).ToString(numberformat, ci), su.heatflow)))
            str.AppendLine(("    " & L10n.T("Reboiler heat duty: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.ReboilerDuty).ToString(numberformat, ci), su.heatflow)))
            str.AppendLine()
            str.AppendLine(L10n.T("Column Profiles"))
            str.AppendLine()
            str.AppendLine(("Stage").PadRight(20) & ("Temperature (" & su.temperature & ")").PadRight(20))
            For i As Integer = 0 To Tf.Count - 1
                str.AppendLine(i.ToString.PadRight(20) & SystemsOfUnits.Converter.ConvertFromSI(su.temperature, Tf(i)).ToString(numberformat, ci).PadRight(20))
            Next
            str.AppendLine()
            str.AppendLine(("Stage").PadRight(20) & ("Pressure (" & su.pressure & ")").PadRight(20))
            For i As Integer = 0 To P0.Count - 1
                str.AppendLine(i.ToString.PadRight(20) & SystemsOfUnits.Converter.ConvertFromSI(su.pressure, P0(i)).ToString(numberformat, ci).PadRight(20))
            Next
            str.AppendLine()
            str.AppendLine(("Stage").PadRight(20) & (L10n.T("Vapor Flow ({0})", su.molarflow)).PadRight(20))
            For i As Integer = 0 To Vf.Count - 1
                str.AppendLine(i.ToString.PadRight(20) & SystemsOfUnits.Converter.ConvertFromSI(su.molarflow, Vf(i)).ToString(numberformat, ci).PadRight(20))
            Next
            str.AppendLine()
            str.AppendLine(("Stage").PadRight(20) & (L10n.T("Liquid Flow ({0})", su.molarflow)).PadRight(20))
            For i As Integer = 0 To Lf.Count - 1
                str.AppendLine(i.ToString.PadRight(20) & SystemsOfUnits.Converter.ConvertFromSI(su.molarflow, Lf(i)).ToString(numberformat, ci).PadRight(20))
            Next
            str.AppendLine()
            str.AppendLine(ColumnPropertiesProfile)
            If CreateSolverConvergengeReport Then
                str.AppendLine()
                str.AppendLine(ColumnSolverConvergenceReport)
            End If

            Return str.ToString

        End Function

    End Class

    ''' <summary>
    ''' Rigorous absorption column: a staged column without condenser or reboiler, solved by the equilibrium stage
    ''' solvers of the <see cref="Column"/> base class. In extractor mode (<see cref="OperationMode"/>) it models a
    ''' liquid-liquid extraction column.
    ''' </summary>
    <Serializable()> Public Class AbsorptionColumn

        Inherits Column


        ''' <summary>Backing field for <see cref="OperationMode"/>. Default <c>OpMode.Absorber</c>.</summary>
        Public _opmode As OpMode = OpMode.Absorber


        ''' <summary>Connects a feed to the stage named as the editor shows it, e.g. "Stage10" (Stage1 is the
        ''' condenser when there is one).</summary>
        Public Sub ConnectFeed(feed As ISimulationObject, stageName As String)
            ConnectFeed(feed, StageIndexOf(stageName))
        End Sub

        ''' <summary>Connects a feed to a stage by its zero-based index: 0 is the top stage (the condenser, which
        ''' the editor calls Stage1), so the editor's StageN is index N - 1.</summary>
        Public Sub ConnectFeed(feed As ISimulationObject, stagenumber As Integer)

            Dim i As Integer = 0
            Dim success As Boolean = False
            For Each con In GraphicObject.InputConnectors
                If Not con.IsAttached Then
                    FlowSheet.ConnectObjects(feed.GraphicObject, GraphicObject, 0, i)
                    Dim msi As New StreamInformation With {.ID = feed.Name, .StreamID = feed.Name,
                        .AssociatedStage = Stages(stagenumber).ID,
                        .StreamBehavior = StreamInformation.Behavior.Feed,
                        .StreamType = StreamInformation.Type.Material}
                    MaterialStreams.Add(msi.ID, msi)
                    success = True
                    Exit For
                End If
                i += 1
            Next
            If Not success Then Throw New Exception(L10n.T("A feed port isn't available"))

        End Sub

        ''' <summary>
        ''' Connects the top product. This column's top product leaves stage 0 as the
        ''' overhead stream V(0), so it is marked OverheadVapor - the same behaviour
        ''' the UI stores. Distillate means a liquid drawn off stage 0 at rate LSS(0),
        ''' which for an absorber is zero, and the product's flow would then be left
        ''' out of the closing mass balance entirely.
        ''' </summary>
        Public Sub ConnectTopProduct(stream As ISimulationObject)

            FlowSheet.ConnectObjects(GraphicObject, stream.GraphicObject, 0, 0)
            Dim msi As New StreamInformation With {.ID = stream.Name, .StreamID = stream.Name,
                        .AssociatedStage = Stages(0).ID,
                        .StreamBehavior = StreamInformation.Behavior.OverheadVapor,
                        .StreamType = StreamInformation.Type.Material}
            MaterialStreams.Add(msi.ID, msi)

        End Sub

        ''' <summary>Connects the bottoms liquid product stream to the bottom stage of the column.</summary>
        ''' <param name="stream">The material stream that receives the bottoms product.</param>
        Public Sub ConnectBottoms(stream As ISimulationObject)

            FlowSheet.ConnectObjects(GraphicObject, stream.GraphicObject, 1, 0)
            Dim msi As New StreamInformation With {.ID = stream.Name, .StreamID = stream.Name,
                        .AssociatedStage = Stages.Last.ID,
                        .StreamBehavior = StreamInformation.Behavior.BottomsLiquid,
                        .StreamType = StreamInformation.Type.Material}
            MaterialStreams.Add(msi.ID, msi)

        End Sub

        ''' <summary>Initializes a new default instance of the <see cref="AbsorptionColumn"/> class.</summary>
        Public Sub New()
            MyBase.New()
        End Sub

        Public Enum OpMode
            Absorber = 0
            Extractor = 1
        End Enum

        ''' <summary>
        ''' Gets or sets the operation mode: <c>Absorber</c> (0) for gas-liquid absorption, <c>Extractor</c> (1) for
        ''' liquid-liquid extraction, where the solvers treat the two phases as two liquids.
        ''' </summary>
        Public Property OperationMode() As OpMode
            Get
                Return _opmode
            End Get
            Set(ByVal value As OpMode)
                _opmode = value
            End Set
        End Property

        ''' <summary>
        ''' Initializes a new instance of the <see cref="AbsorptionColumn"/> class with a name and description,
        ''' creates the default stages, sets every stage pressure to 101325 Pa and the column pressure drop to zero.
        ''' </summary>
        ''' <param name="name">The name of this unit operation.</param>
        ''' <param name="description">A brief description of this unit operation.</param>
        ''' <param name="fs">The flowsheet that owns this column.</param>
        Public Sub New(ByVal name As String, ByVal description As String, fs As IFlowsheet)
            MyBase.New(name, description, fs)
            Me.ColumnType = ColType.AbsorptionColumn
            ' an absorber solves with sum rates or Naphtali-Sandholm; a new one starts on sum rates, the solver its
            ' editors show first (a file keeps the solver it was saved with)
            Me.SolvingMethodName = "Burningham-Otto (Sum Rates)"
            MyBase.AddStages()
            For k2 = 0 To Me.Stages.Count - 1
                Me.Stages(k2).P = 101325
            Next
            ' a new column runs every stage from the top pressure plus a uniform drop; a loaded file keeps the
            ' value it was saved with (NaN, the property default, means a custom per-stage profile)
            Me.ColumnPressureDrop = 0.0
        End Sub

        ''' <summary>Creates a deep copy of this object by round-tripping through XML serialization.</summary>
        ''' <returns>A new <see cref="AbsorptionColumn"/> instance with the same property values.</returns>
        Public Overrides Function CloneXML() As Object
            Dim obj As ICustomXMLSerialization = New AbsorptionColumn()
            obj.LoadData(Me.SaveData)
            Return obj
        End Function

        Public Overloads Overrides Function GetProperties(ByVal proptype As Interfaces.Enums.PropertyType) As String()
            Dim i As Integer = 0
            Dim proplist As New ArrayList
            Dim basecol = MyBase.GetProperties(proptype)
            If basecol.Length > 0 Then proplist.AddRange(basecol)
            Select Case proptype
                Case PropertyType.RO
                    For i = 2 To 2
                        proplist.Add("PROP_AC_" + CStr(i))
                    Next
                    proplist.Add("Estimated Height")
                    proplist.Add("Estimated Diameter")
                Case PropertyType.RW
                    For i = 0 To 2
                        proplist.Add("PROP_AC_" + CStr(i))
                    Next
                Case PropertyType.WR
                    For i = 0 To 1
                        proplist.Add("PROP_AC_" + CStr(i))
                    Next
                    For i = 1 To Me.Stages.Count
                        proplist.Add("Stage_Efficiency_" + CStr(i))
                        proplist.Add("Stage_DowncomerLength_" + CStr(i))
                        proplist.Add("Stage_DowncomerHeight_" + CStr(i))
                        proplist.Add("Stage_TotalHoleArea_" + CStr(i))
                        proplist.Add("Stage_LiquidLevel_" + CStr(i))
                        proplist.Add("Stage_Height_" + CStr(i))
                    Next
                    For Each si In MaterialStreams.Values
                        Try
                            Dim streamtag = FlowSheet.SimulationObjects(si.StreamID).GraphicObject.Tag
                            proplist.Add(String.Format("Stream '{0}' Stage Index", streamtag))
                        Catch ex As Exception
                        End Try
                    Next
                    For Each si In MaterialStreams.Values
                        If si.StreamBehavior = StreamInformation.Behavior.Sidedraw Then
                            Try
                                Dim streamtag = FlowSheet.SimulationObjects(si.StreamID).GraphicObject.Tag
                                proplist.Add(String.Format("Stream '{0}' Side Draw Molar Flow", streamtag))
                            Catch ex As Exception
                            End Try
                        End If
                    Next
                    proplist.Add("Estimated Height")
                    proplist.Add("Estimated Diameter")
                    proplist.Add("Number of Stages")
                    proplist.Add("Sump_LiquidLevel")
                Case PropertyType.ALL
                    For i = 0 To 2
                        proplist.Add("PROP_AC_" + CStr(i))
                    Next
                    For i = 1 To Me.Stages.Count
                        proplist.Add("Stage_Efficiency_" + CStr(i))
                        proplist.Add("Stage_DowncomerLength_" + CStr(i))
                        proplist.Add("Stage_DowncomerHeight_" + CStr(i))
                        proplist.Add("Stage_TotalHoleArea_" + CStr(i))
                        proplist.Add("Stage_LiquidLevel_" + CStr(i))
                        proplist.Add("Stage_Height_" + CStr(i))
                    Next
                    For Each si In MaterialStreams.Values
                        Try
                            Dim streamtag = FlowSheet.SimulationObjects(si.StreamID).GraphicObject.Tag
                            proplist.Add(String.Format("Stream '{0}' Stage Index", streamtag))
                        Catch ex As Exception
                        End Try
                    Next
                    For Each si In MaterialStreams.Values
                        If si.StreamBehavior = StreamInformation.Behavior.Sidedraw Then
                            Try
                                Dim streamtag = FlowSheet.SimulationObjects(si.StreamID).GraphicObject.Tag
                                proplist.Add(String.Format("Stream '{0}' Side Draw Molar Flow", streamtag))
                            Catch ex As Exception
                            End Try
                        End If
                    Next
                    proplist.Add("Estimated Height")
                    proplist.Add("Estimated Diameter")
                    proplist.Add("Number of Stages")
                    proplist.Add("Sump_LiquidLevel")
            End Select
            Return proplist.ToArray(GetType(System.String))
            proplist = Nothing
        End Function

        Public Overrides Function GetPropertyValue(ByVal prop As String, Optional ByVal su As Interfaces.IUnitsOfMeasure = Nothing) As Object

            Dim val0 As Object = MyBase.GetPropertyValue(prop, su)

            If Not val0 Is Nothing Then

                Return val0

            Else

                If su Is Nothing Then su = New SystemsOfUnits.SI
                Dim cv As New SystemsOfUnits.Converter
                Dim value As Double = 0

                Dim propidx As Integer = -1

                Try
                    Integer.TryParse(prop.Split("_")(2), propidx)
                Catch ex As Exception

                End Try

                Select Case propidx

                    Case 0
                        'PROP_DC_0	Condenser Pressure
                        Try
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.pressure, Me.Stages.First.P)
                        Catch ex As Exception
                            value = 0.0
                        End Try
                    Case 1
                        'PROP_DC_1	Reboiler Pressure
                        Try
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.pressure, Me.Stages.Last.P)
                        Catch ex As Exception
                            value = 0.0
                        End Try
                    Case 2
                        'PROP_DC_7	Number of Stages
                        value = Me.NumberOfStages
                End Select

                Select Case prop
                    Case "Estimated Height"
                        value = EstimatedHeight.ConvertFromSI(su.diameter)
                    Case "Estimated Diameter"
                        value = EstimatedDiameter.ConvertFromSI(su.diameter)
                    Case "Number of Stages"
                        value = NumberOfStages
                End Select

                If prop.Contains("Stage_Efficiency_") Then
                    Dim stageindex As Integer = prop.Split("_")(2)
                    If Me.Stages.Count >= stageindex Then value = Me.Stages(stageindex - 1).Efficiency
                End If

                If prop.Contains("Stage_DowncomerLength") Then
                    Dim stageindex As Integer = prop.Split("_")(2)
                    If Me.Stages.Count >= stageindex Then value = Me.Stages(stageindex - 1).DowncomerLength.ConvertFromSI(su.distance)
                End If

                If prop.Contains("Stage_DowncomerHeight") Then
                    Dim stageindex As Integer = prop.Split("_")(2)
                    If Me.Stages.Count >= stageindex Then value = Me.Stages(stageindex - 1).DowncomerHeight.ConvertFromSI(su.distance)
                End If

                If prop.Contains("Stage_TotalHoleArea") Then
                    Dim stageindex As Integer = prop.Split("_")(2)
                    If Me.Stages.Count >= stageindex Then value = Me.Stages(stageindex - 1).TotalHoleArea.ConvertFromSI(su.area)
                End If

                If prop.Contains("Stage_LiquidLevel") Then
                    Dim stageindex As Integer = prop.Split("_")(2)
                    If Me.Stages.Count >= stageindex Then value = Me.Stages(stageindex - 1).LiquidLevel.ConvertFromSI(su.distance)
                End If

                If prop.Contains("Stage_Height") Then
                    Dim stageindex As Integer = prop.Split("_")(2)
                    If Me.Stages.Count >= stageindex Then value = Me.Stages(stageindex - 1).StageHeight.ConvertFromSI(su.distance)
                End If

                If prop.Contains("Global_Stage_Efficiency") Then value = "N/D"

                If prop.Contains("Stage Index") Then
                    For Each si In MaterialStreams.Values
                        Try
                            Dim streamtag = FlowSheet.SimulationObjects(si.StreamID).GraphicObject.Tag
                            If prop = String.Format("Stream '{0}' Stage Index", streamtag) Then
                                If si.StreamBehavior = StreamInformation.Behavior.BottomsLiquid Then
                                    value = Stages.Count - 1
                                ElseIf si.StreamBehavior = StreamInformation.Behavior.Distillate Then
                                    value = 0
                                ElseIf si.StreamBehavior = StreamInformation.Behavior.OverheadVapor Then
                                    value = 0
                                Else
                                    value = StageIndex(si.AssociatedStage)
                                End If
                                Return value
                            End If
                        Catch ex As Exception
                        End Try
                    Next
                End If

                If prop.Contains("Side Draw Molar Flow") Then
                    For Each si In MaterialStreams.Values
                        Try
                            Dim streamtag = FlowSheet.SimulationObjects(si.StreamID).GraphicObject.Tag
                            If prop = String.Format("Stream '{0}' Side Draw Molar Flow", streamtag) Then
                                value = si.FlowRate.Value.ConvertFromSI(su.molarflow)
                                Return value
                            End If
                        Catch ex As Exception
                        End Try
                    Next
                End If

                Return value

            End If

        End Function

        Public Overrides Function GetPropertyUnit(ByVal prop As String, Optional ByVal su As Interfaces.IUnitsOfMeasure = Nothing) As String
            If su Is Nothing Then su = New SystemsOfUnits.SI
            Dim cv As New SystemsOfUnits.Converter
            Dim value As String = ""

            If prop.Contains("Stage Index") Then Return ""

            Dim propidx As Integer = -1

            Try
                Integer.TryParse(prop.Split("_")(2), propidx)
            Catch ex As Exception

            End Try

            Select Case propidx

                Case 0
                    'PROP_DC_0	Condenser Pressure
                    value = su.pressure
                Case 1
                    'PROP_DC_1	Reboiler Pressure
                    value = su.pressure
                Case 2
                    'PROP_DC_7	Number of Stages
                    value = ""
            End Select

            Select Case prop
                Case "Estimated Height"
                    value = su.diameter
                Case "Estimated Diameter"
                    value = su.diameter
            End Select

            If prop.Contains("Stage_Efficiency") Then value = ""
            If prop.Contains("Stage_DowncomerLength") Then value = su.distance
            If prop.Contains("Stage_DowncomerHeight") Then value = su.distance
            If prop.Contains("Stage_TotalHoleArea") Then value = su.area
            If prop.Contains("Stage_LiquidLevel") Then value = su.distance
            If prop = "Sump_LiquidLevel" Then value = su.distance
            If prop.Contains("Stage_Height") Then value = su.distance
            If prop.Contains("Molar Flow") Then value = su.molarflow

            Return value

        End Function

        Public Overrides Function SetPropertyValue(ByVal prop As String, ByVal propval As Object, Optional ByVal su As Interfaces.IUnitsOfMeasure = Nothing) As Boolean

            If MyBase.SetPropertyValue(prop, propval, su) Then Return True

            Dim propidx As Integer = -1

            Try
                Integer.TryParse(prop.Split("_")(2), propidx)
            Catch ex As Exception

            End Try

            If su Is Nothing Then su = New SystemsOfUnits.SI

            Select Case propidx
                Case 0
                    'PROP_AC_0	Top Stage Pressure
                    If prop.StartsWith("PROP_AC_") Then SetTopStagePressure(SystemsOfUnits.Converter.ConvertToSI(su.pressure, propval))
                Case 1
                    'PROP_AC_1	Bottom Stage Pressure
                    If prop.StartsWith("PROP_AC_") Then SetBottomStagePressure(SystemsOfUnits.Converter.ConvertToSI(su.pressure, propval))
                Case 2
                    'PROP_AC_2	Number of Stages
                    If prop.StartsWith("PROP_AC_") Then SetNumberOfStages(propval)
            End Select

            If prop.Contains("Stage_Efficiency_") Then
                Dim stageindex As Integer = prop.Split("_")(2)
                If Me.Stages.Count >= stageindex Then Me.Stages(stageindex - 1).Efficiency = propval
            End If

            If prop.Contains("Stage_DowncomerLength") Then
                Dim stageindex As Integer = prop.Split("_")(2)
                If Me.Stages.Count >= stageindex Then Me.Stages(stageindex - 1).DowncomerLength = Convert.ToDouble(propval).ConvertToSI(su.distance)
            End If

            If prop.Contains("Stage_DowncomerHeight") Then
                Dim stageindex As Integer = prop.Split("_")(2)
                If Me.Stages.Count >= stageindex Then Me.Stages(stageindex - 1).DowncomerHeight = Convert.ToDouble(propval).ConvertToSI(su.distance)
            End If

            If prop.Contains("Stage_TotalHoleArea") Then
                Dim stageindex As Integer = prop.Split("_")(2)
                If Me.Stages.Count >= stageindex Then Me.Stages(stageindex - 1).TotalHoleArea = Convert.ToDouble(propval).ConvertToSI(su.area)
            End If

            If prop.Contains("Stage_LiquidLevel") Then
                Dim stageindex As Integer = prop.Split("_")(2)
                If Me.Stages.Count >= stageindex Then Me.Stages(stageindex - 1).LiquidLevel = Convert.ToDouble(propval).ConvertToSI(su.distance)
            End If

            If prop.Contains("Stage_Height") Then
                Dim stageindex As Integer = prop.Split("_")(2)
                If Me.Stages.Count >= stageindex Then Me.Stages(stageindex - 1).StageHeight = Convert.ToDouble(propval).ConvertToSI(su.distance)
            End If

            If prop = "Global_Stage_Efficiency" Then
                For Each st As Stage In Me.Stages
                    st.Efficiency = propval
                Next
            ElseIf prop = "Number of Stages" Then
                SetNumberOfStages(propval)
            End If

            If prop.Contains("Stage Index") Then
                For Each si In MaterialStreams.Values
                    Try
                        Dim streamtag = FlowSheet.SimulationObjects(si.StreamID).GraphicObject.Tag
                        If prop = String.Format("Stream '{0}' Stage Index", streamtag) Then
                            si.AssociatedStage = Stages(Convert.ToInt32(propval)).ID
                            Exit For
                        End If
                    Catch ex As Exception
                    End Try
                Next
            End If

            If prop.Contains("Side Draw Molar Flow") Then
                For Each si In MaterialStreams.Values
                    Try
                        Dim streamtag = FlowSheet.SimulationObjects(si.StreamID).GraphicObject.Tag
                        If prop = String.Format("Stream '{0}' Side Draw Molar Flow", streamtag) Then
                            si.FlowRate.Value = Convert.ToDouble(propval).ConvertToSI(su.molarflow)
                            Exit For
                        End If
                    Catch ex As Exception
                    End Try
                Next
            End If


            Return 1

        End Function

        ''' <summary>Returns the raw bytes of the icon image for this unit operation.</summary>
        ''' <returns>A byte array containing the PNG image data for the icon.</returns>
        Public Overrides Function GetIconBitmapBytes() As Byte()

            Return GetBytesFromResource("DWSIM.UnitOperations.col_abs_32.png")

        End Function

        ''' <summary>Returns the localized description string for this unit operation type.</summary>
        ''' <returns>A translated description string identifying this unit operation type.</returns>
        Public Overrides Function GetDisplayDescription() As String
            Return ResMan.GetLocalString("CABS_Desc")
        End Function

        ''' <summary>Returns the localized display name for this unit operation type.</summary>
        ''' <returns>A translated name string for this unit operation type.</returns>
        Public Overrides Function GetDisplayName() As String
            Return ResMan.GetLocalString("CABS_Name")
        End Function

        ''' <summary>Gets a value indicating whether this unit operation is compatible with mobile interfaces. Always <c>True</c>.</summary>
        Public Overrides ReadOnly Property MobileCompatible As Boolean
            Get
                Return True
            End Get
        End Property

        ''' <summary>Generates a plain-text results report for this unit operation: number of stages and the stage temperature, pressure, vapor flow and liquid flow profiles.</summary>
        ''' <param name="su">The unit system used for formatting output values.</param>
        ''' <param name="ci">The culture info used for number formatting.</param>
        ''' <param name="numberformat">A .NET numeric format string (e.g. "G6") applied to output values.</param>
        ''' <returns>A formatted multi-line string report.</returns>
        Public Overrides Function GetReport(su As IUnitsOfMeasure, ci As Globalization.CultureInfo, numberformat As String) As String

            Dim str As New Text.StringBuilder

            str.AppendLine(L10n.T("Absorption Column: {0}", Me.GraphicObject.Tag))
            str.AppendLine(L10n.T("Property Package: {0}", Me.PropertyPackage.ComponentName))
            str.AppendLine()
            str.AppendLine(L10n.T("Calculation parameters"))
            str.AppendLine()
            str.AppendLine(("    " & L10n.T("Number of Stages: {0}", Me.Stages.Count)))
            str.AppendLine()
            str.AppendLine(L10n.T("Column Profiles"))
            str.AppendLine()
            str.AppendLine(("Stage").PadRight(20) & ("Temperature (" & su.temperature & ")").PadRight(20))
            For i As Integer = 0 To Tf.Count - 1
                str.AppendLine(i.ToString.PadRight(20) & SystemsOfUnits.Converter.ConvertFromSI(su.temperature, Tf(i)).ToString(numberformat, ci).PadRight(20))
            Next
            str.AppendLine()
            str.AppendLine(("Stage").PadRight(20) & ("Pressure (" & su.pressure & ")").PadRight(20))
            For i As Integer = 0 To P0.Count - 1
                str.AppendLine(i.ToString.PadRight(20) & SystemsOfUnits.Converter.ConvertFromSI(su.pressure, P0(i)).ToString(numberformat, ci).PadRight(20))
            Next
            str.AppendLine()
            str.AppendLine(("Stage").PadRight(20) & (L10n.T("Vapor Flow ({0})", su.molarflow)).PadRight(20))
            For i As Integer = 0 To Vf.Count - 1
                str.AppendLine(i.ToString.PadRight(20) & SystemsOfUnits.Converter.ConvertFromSI(su.molarflow, Vf(i)).ToString(numberformat, ci).PadRight(20))
            Next
            str.AppendLine()
            str.AppendLine(("Stage").PadRight(20) & (L10n.T("Liquid Flow ({0})", su.molarflow)).PadRight(20))
            For i As Integer = 0 To Lf.Count - 1
                str.AppendLine(i.ToString.PadRight(20) & SystemsOfUnits.Converter.ConvertFromSI(su.molarflow, Lf(i)).ToString(numberformat, ci).PadRight(20))
            Next
            str.AppendLine()
            str.AppendLine(ColumnPropertiesProfile)
            If CreateSolverConvergengeReport Then
                str.AppendLine()
                str.AppendLine(ColumnSolverConvergenceReport)
            End If

            Return str.ToString

        End Function


    End Class

    <System.Serializable()> Public MustInherit Partial Class Column

        Inherits UnitOperations.UnitOpBaseClass

        '--- Shared dynamic-simulation implementation (used by all column types) ---

        Public Overrides ReadOnly Property SupportsDynamicMode As Boolean = True

        Public Overrides ReadOnly Property HasPropertiesForDynamicMode As Boolean = True

        Public Property BottomsAccumulationStream As MaterialStream
        Public Overrides Sub CreateDynamicProperties()

            AddDynamicProperty("Max. P change (%)", L10n.T("Maximum Pressure change (in percent) change between iterations"), 10, UnitOfMeasure.none, 1.0.GetType())
            AddDynamicProperty("Max. L change (%)", L10n.T("Maximum Liquid Flow change (in percent) change between iterations"), 10, UnitOfMeasure.none, 1.0.GetType())
            AddDynamicProperty("Max. V change (%)", L10n.T("Maximum Vapor Flow change (in percent) change between iterations"), 10, UnitOfMeasure.none, 1.0.GetType())
            AddDynamicProperty("Time step discretization", L10n.T("Number of sub-steps per integration step for column dynamics."), 1, UnitOfMeasure.none, 1.0.GetType())
            AddDynamicProperty("Souders-Brown Coefficient", L10n.T("Souders-Brown coefficient C_SB (m/s) for the flooding check of tray stages. Typical 0.03-0.05 for sieve trays. Set to 0 to disable. Packed stages (marked by the Column Internals tool) are checked with their own packing correlations."), 0.0, UnitOfMeasure.none, 1.0.GetType())
            AddDynamicProperty("Flooding Alarm", L10n.T("True when any stage exceeds the flooding velocity limit (tray: Souders-Brown; packed stage: the flood point of its packing correlation)."), False, UnitOfMeasure.none, True.GetType())
            AddDynamicProperty("Weeping Alarm", L10n.T("True when any tray stage vapor velocity is below minimum for tray support, or a packed stage is below the minimum wetting rate of its packing."), False, UnitOfMeasure.none, True.GetType())
            AddDynamicProperty("Apply Murphree Efficiency", L10n.T("Apply stage Murphree efficiency to dynamic simulation. Stage efficiency values are used."), False, UnitOfMeasure.none, True.GetType())
            AddDynamicProperty("Quasi-Steady Vapor", L10n.T("Treat the vapor as quasi-steady: a stage keeps the vapor its free volume holds and sends the excess up within the step, the condenser drum is the pressure state and the stage pressures follow from the tray hydraulics top-down. Off, the vapor holdup of every tray is integrated against the pressure-driven flow law, which needs sub-steps of milliseconds on a real column."), False, UnitOfMeasure.none, True.GetType())
            AddDynamicProperty("Calibrate Tray Coefficients", L10n.T("When the dynamic holdup is seeded from the steady state, set the dry tray pressure drop coefficient of every tray so the steady-state vapor rate passes through its holes at the steady-state stage pressure drop. Without it the coefficients are whatever the stages carry."), False, UnitOfMeasure.none, True.GetType())
            AddDynamicProperty("Start Empty", L10n.T("Seed the first dynamic step with an empty column instead of the steady-state holdup: every stage and the sump hold a film of liquid of the feed composition at the initial temperature and pressure (the sump the initial level), without vapor. The run is then a startup driven by the schedule: feed on, reboiler duty ramp, level controllers to automatic. Quasi-steady vapor and tray weeping on."), False, UnitOfMeasure.none, True.GetType())
            AddDynamicProperty("Initial Pressure", L10n.T("Pressure of the empty column at the start (the inert blanket)."), 101325.0, UnitOfMeasure.pressure, 1.0.GetType())
            AddDynamicProperty("Initial Temperature", L10n.T("Temperature of the empty column at the start."), 298.15, UnitOfMeasure.temperature, 1.0.GetType())
            AddDynamicProperty("Initial Sump Level", L10n.T("Liquid of the feed composition in the sump when the column starts empty."), 0.0, UnitOfMeasure.distance, 1.0.GetType())
            AddDynamicProperty("Minimum Pressure", L10n.T("The condenser drum pressure cannot fall below this value (an inert blanket, a vent to atmosphere). Zero disables it. Quasi-steady vapor only."), 0.0, UnitOfMeasure.pressure, 1.0.GetType())
            AddDynamicProperty("Coolant Temperature", L10n.T("The condenser doesn't remove heat from a holdup colder than this; a duty stage that holds only a film of liquid warms or cools by at most 25 K per sub-step."), 298.15, UnitOfMeasure.temperature, 1.0.GetType())
            AddDynamicProperty("Tray Weeping", L10n.T("Liquid weeps through the holes of a sieve tray when the dry pressure drop of the vapor cannot hold the liquid head (Fair criterion): without vapor a tray drains to the stage below, and as the boilup rises the trays begin to hold liquid. Quasi-steady vapor only."), False, UnitOfMeasure.none, True.GetType())

        End Sub
        ''' <summary>Seeds the dynamic holdup of every stage and of the sump from the last steady-state solution: the
        ''' composition and temperature of each stage, a tray liquid level that passes the steady-state liquid rate over
        ''' the weir, the vapor space filled at the stage pressure, and a sump half full. Called by the first dynamic
        ''' step when nothing is seeded yet; call it yourself to inspect or adjust the initial state before a run.</summary>
        Public Sub InitializeDynamicsFromSteadyStateSolution()

            ResetQuasiSteadyState()
            CalculateDowncomerAreas()

            Dim sol = GetLastSolution()

            Dim calibrate As Boolean = False
            Dim qsVapor As Boolean = False
            Try
                calibrate = Convert.ToBoolean(GetDynamicProperty("Calibrate Tray Coefficients"))
                qsVapor = Convert.ToBoolean(GetDynamicProperty("Quasi-Steady Vapor"))
            Catch ex As Exception
            End Try
            Dim colArea = Math.PI * EstimatedDiameter ^ 2 / 4.0

            For i As Integer = 0 To Stages.Count - 1

                Dim s = Stages(i)

                'Fall back to the column tray spacing for any stage whose height was never set, so the
                'dynamic holdup volume (and the volume-temperature flash that sets stage pressure) is
                'physical instead of zero.
                If s.StageHeight <= 0.0 Then s.StageHeight = TraySpacing

                Stages(i).Vout.Value = sol.VapMolarFlows(i).Value
                Stages(i).Lout.Value = sol.LiqMolarFlows(i).Value

                If i < Stages.Count - 1 Then Stages(i).Vin.Value = sol.VapMolarFlows(i + 1).Value
                If i > 0 Then Stages(i).Lin.Value = sol.LiqMolarFlows(i - 1).Value

                s.AccumulationStream = New MaterialStream("", "", FlowSheet, PropertyPackage)
                FlowSheet.AddCompoundsToMaterialStream(s.AccumulationStream)

                Dim Lx = sol.LiqCompositions(i).Values.Select(Function(v) v.Value).ToArray()
                Dim Vx = sol.VapCompositions(i).Values.Select(Function(v) v.Value).ToArray()

                Dim Ln = Lx.MultiplyConstY(sol.LiqMolarFlows(i).Value)
                Dim Vn = Vx.MultiplyConstY(sol.VapMolarFlows(i).Value)
                Dim Zn = Ln.AddY(Vn)

                With s.AccumulationStream
                    .SetOverallMolarComposition(Zn.NormalizeY())
                    .SetMolarFlow(Zn.SumY())
                    .SetTemperature(sol.StageTemps(i).Value)
                    .SetPressure(Stages(i).P)
                    .SetFlashSpec("PT")
                    .AssignSelfToPP()
                    .Calculate()
                End With

                Stages(i).LiquidLevel = s.AccumulationStream.OverallLiquid.Properties.volumetric_flow.GetValueOrDefault() / ((Math.PI * EstimatedDiameter ^ 2 / 4) - Stages(i).DowncomerArea)

                'A tray (the condenser and reboiler stages are trays in this model too) holds the liquid its weir passes at
                'the steady-state liquid rate, and its vapor space is full at the stage pressure. The seed above is one
                'second of flow, which is no holdup at all, so the content is rebuilt: liquid at the level the Francis weir
                'relation gives for that rate, vapor filling the rest of the stage volume.
                If Not s.IsPacked AndAlso EstimatedDiameter > 0 AndAlso s.DowncomerLength > 0 Then
                    Dim st = s.AccumulationStream
                    Dim vliq = st.OverallLiquid.Properties.volumetric_flow.GetValueOrDefault()
                    Dim ql = st.OverallLiquid.Properties.molarflow.GetValueOrDefault()
                    Dim vvap = st.Phases(2).Properties.volumetric_flow.GetValueOrDefault()
                    Dim qv = st.Phases(2).Properties.molarflow.GetValueOrDefault()
                    Dim Lss = Math.Max(0.0, sol.LiqMolarFlows(i).Value)
                    Dim area = colArea - s.DowncomerArea
                    Dim stageVol As Double
                    Dim rebIsSump As Boolean = qsVapor AndAlso i = Stages.Count - 1 AndAlso Not BottomStageIsTray
                    If i = 0 AndAlso Not TopStageIsTray Then
                        stageVol = colArea * BottomSpacing
                    ElseIf rebIsSump Then
                        'the reboiler stage of the quasi-steady model is the sump: the stage height plus the top spacing
                        stageVol = colArea * (Math.Max(s.StageHeight, 0.05) + TopSpacing)
                        area = colArea
                    Else
                        stageVol = colArea * Math.Max(s.StageHeight, 0.05)
                    End If
                    If vliq > 0 AndAlso ql > 0 AndAlso area > 0 Then
                        Dim vl = vliq / ql
                        Dim beta = s.LiquidFlowEquationCoefficient_Beta, alpha = s.LiquidFlowEquationCoefficient_Alpha
                        Dim hL = beta * s.DowncomerHeight
                        If Lss > 0 Then hL += beta * (Lss * vl / (alpha * s.DowncomerLength)) ^ (2.0 / 3.0)
                        Dim liqVol = Math.Min(hL * area, 0.95 * stageVol)
                        'the sump starts half full
                        If rebIsSump Then liqVol = 0.5 * stageVol
                        Dim nL = liqVol / vl
                        Dim nV As Double = 0.0
                        If vvap > 0 AndAlso qv > 0 Then nV = Math.Max(stageVol - liqVol, 0.0) / (vvap / qv)
                        Dim xl = st.Phases(1).Compounds.Values.Select(Function(c) c.MoleFraction.GetValueOrDefault()).ToArray()
                        Dim yv = st.Phases(2).Compounds.Values.Select(Function(c) c.MoleFraction.GetValueOrDefault()).ToArray()
                        Dim seed = xl.MultiplyConstY(nL)
                        If nV > 0 Then seed = seed.AddY(yv.MultiplyConstY(nV))
                        If seed.SumY() > 0 Then
                            st.SetOverallMolarComposition(seed.NormalizeY())
                            st.SetMolarFlow(nL + nV)
                            st.SetTemperature(sol.StageTemps(i).Value)
                            st.SetPressure(Stages(i).P)
                            st.SetFlashSpec("PT")
                            st.Calculate()
                            s.LiquidLevel = st.OverallLiquid.Properties.volumetric_flow.GetValueOrDefault() / area
                        End If
                    End If
                End If

                'A packed stage holds the liquid its bed correlation keeps at the steady-state liquid rate: scale the
                'seeded content so its liquid volume matches that holdup on the slice of bed.
                If s.IsPacked AndAlso i > 0 AndAlso i < Stages.Count - 1 AndAlso EstimatedDiameter > 0 Then
                    Dim A = Math.PI * EstimatedDiameter ^ 2 / 4.0
                    Dim H = Math.Max(s.StageHeight, 0.05)
                    Dim st = s.AccumulationStream
                    Dim vliq = st.OverallLiquid.Properties.volumetric_flow.GetValueOrDefault()
                    Dim ql = st.OverallLiquid.Properties.molarflow.GetValueOrDefault()
                    If vliq > 0 AndAlso ql > 0 Then
                        Dim vl = vliq / ql
                        Dim rhoV, rhoL, muV, muL, sigma As Double
                        PackedBedProperties(st, rhoV, rhoL, muV, muL, sigma)
                        Dim uL = Math.Max(0.0, sol.LiqMolarFlows(i).Value) * vl / A
                        Dim hold = PackedBedHoldup(s, StagePacking(s), uL, rhoV, rhoL, muL, sigma)
                        Dim target = Math.Max(0.005, hold) * A * H
                        Dim factor = target / vliq
                        If factor.IsValidDouble() AndAlso factor > 0 Then
                            st.SetMolarFlow(st.GetMolarFlow() * factor)
                            st.Calculate()
                        End If
                    End If
                End If

            Next

            'Bottom sump: seed once from the bottom (reboiler) stage content.
            BottomsAccumulationStream = DirectCast(Stages.Last.AccumulationStream.CloneXML(), MaterialStream)
            BottomsAccumulationStream.SetFlowsheet(FlowSheet)
            BottomsAccumulationStream.PropertyPackage = PropertyPackage
            BottomsAccumulationStream.AssignSelfToPP()
            BottomsAccumulationStream.Calculate()

            'the sump starts half full of the reboiler stage liquid (explicit model); in the quasi-steady model the
            'reboiler stage is the sump and the separate holdup is carried along as a film
            If EstimatedDiameter > 0 AndAlso (qsVapor OrElse BottomStageIsTray) Then
                BottomsAccumulationStream.SetMolarFlow(Math.Max(1.0E-3 * BottomsAccumulationStream.GetMolarFlow(), 1.0E-6))
                BottomsAccumulationStream.SetFlashSpec("PT")
                BottomsAccumulationStream.Calculate()
            ElseIf EstimatedDiameter > 0 Then
                Dim sump = BottomsAccumulationStream
                Dim vliq = sump.OverallLiquid.Properties.volumetric_flow.GetValueOrDefault()
                Dim ql = sump.OverallLiquid.Properties.molarflow.GetValueOrDefault()
                If vliq > 0 AndAlso ql > 0 Then
                    Dim sumpVol = colArea * (Stages.Last.StageHeight + TopSpacing)
                    Dim xl = sump.Phases(1).Compounds.Values.Select(Function(c) c.MoleFraction.GetValueOrDefault()).ToArray()
                    If xl.Sum() > 0 Then
                        sump.SetOverallMolarComposition(xl.NormalizeY())
                        sump.SetMolarFlow(0.5 * sumpVol / (vliq / ql))
                        sump.SetTemperature(Stages.Last.AccumulationStream.GetTemperature())
                        sump.SetPressure(Stages.Last.P)
                        sump.SetFlashSpec("PT")
                        sump.Calculate()
                    End If
                End If
            End If

            If BottomStageIsTray Then
                'no sump: the bottom tray keeps the level its weir gives
                BottomLiquidLevel = 0.0
            ElseIf qsVapor Then
                BottomLiquidLevel = Stages.Last.AccumulationStream.OverallLiquid.Properties.volumetric_flow.GetValueOrDefault() / colArea
                Stages.Last.LiquidLevel = BottomLiquidLevel
            Else
                BottomLiquidLevel = BottomsAccumulationStream.OverallLiquid.Properties.volumetric_flow.GetValueOrDefault() / (Math.PI * EstimatedDiameter ^ 2 / 4)
            End If

            'the dry tray coefficient of every tray so the steady-state vapor rate leaves stage i upward through the holes
            'of stage i-1 at the steady-state pressure drop between the two
            If calibrate Then
                For i = 1 To Stages.Count - 1
                    Dim st = Stages(i).AccumulationStream
                    Dim rhov = st.Phases(2).Properties.density.GetValueOrDefault()
                    Dim vvap = st.Phases(2).Properties.volumetric_flow.GetValueOrDefault()
                    Dim qv = st.Phases(2).Properties.molarflow.GetValueOrDefault()
                    Dim V = Math.Max(0.0, sol.VapMolarFlows(i).Value)
                    Dim dP = Stages(i).P - Stages(i - 1).P
                    Dim calQS As Boolean = False
                    Try
                        calQS = Convert.ToBoolean(GetDynamicProperty("Quasi-Steady Vapor"))
                    Catch ex As Exception
                    End Try
                    If calQS AndAlso Not Stages(i - 1).IsPacked AndAlso (i - 1 > 0 OrElse TopStageIsTray) Then
                        dP -= Stages(i - 1).AccumulationStream.OverallLiquid.Properties.density.GetValueOrDefault() * 9.80665 * Stages(i - 1).LiquidLevel
                    End If
                    Dim Ah = Stages(i - 1).TotalHoleArea
                    If rhov > 0 AndAlso vvap > 0 AndAlso qv > 0 AndAlso V > 0 AndAlso dP > 0 AndAlso Ah > 0 Then
                        Dim uh = V * (vvap / qv) / Ah
                        Stages(i - 1).DryTrayPressureDropCoefficient = dP / (101325.0 * rhov * uh ^ 2)
                    End If
                Next
            End If

        End Sub
        Public Overrides Sub RunDynamicModel()

            ' Seed the dynamic holdup from the last steady-state solution the first time the integrator
            ' runs (or after a re-solve cleared the accumulation streams). Without this the streams are
            ' Nothing and the run below throws "Column needs to be (re)initialized" - and no UI step ever
            ' triggered the initialisation. Runs once; the holdup then evolves with the dynamics.
            If BottomsAccumulationStream Is Nothing OrElse Stages.Any(Function(st) st.AccumulationStream Is Nothing) Then
                Dim startEmpty As Boolean = False
                Try
                    startEmpty = Convert.ToBoolean(GetDynamicProperty("Start Empty"))
                Catch ex As Exception
                End Try
                If startEmpty Then
                    InitializeDynamicsEmpty()
                Else
                    InitializeDynamicsFromSteadyStateSolution()
                End If
            End If

            Dim integratorID = FlowSheet.DynamicsManager.ScheduleList(FlowSheet.DynamicsManager.CurrentSchedule).CurrentIntegrator

            Dim integrator = FlowSheet.DynamicsManager.IntegratorList(integratorID)

            Dim timestep = integrator.IntegrationStep.TotalSeconds

            Dim timestep_discretization As Double = GetDynamicProperty("Time step discretization")

            Dim maxDP As Double = GetDynamicProperty("Max. P change (%)")
            Dim maxDL As Double = GetDynamicProperty("Max. L change (%)")
            Dim maxDV As Double = GetDynamicProperty("Max. V change (%)")
            Dim C_SB As Double = GetDynamicProperty("Souders-Brown Coefficient")
            Dim applyMurphree As Boolean = GetDynamicProperty("Apply Murphree Efficiency")
            Dim quasiSteadyVapor As Boolean = False
            Try
                quasiSteadyVapor = Convert.ToBoolean(GetDynamicProperty("Quasi-Steady Vapor"))
            Catch ex As Exception
            End Try
            Dim minP As Double = 0.0, coolantT As Double = 298.15
            Dim weeping As Boolean = False
            Try
                minP = Convert.ToDouble(GetDynamicProperty("Minimum Pressure"))
                coolantT = Convert.ToDouble(GetDynamicProperty("Coolant Temperature"))
                weeping = Convert.ToBoolean(GetDynamicProperty("Tray Weeping"))
            Catch ex As Exception
            End Try
            If Not minP.IsValidDouble() OrElse minP < 0 Then minP = 0.0
            If Not coolantT.IsValidDouble() Then coolantT = 0.0

            Dim floodingDetected As Boolean = False
            Dim weepingDetected As Boolean = False

            If integrator.RealTime Then timestep = Convert.ToDouble(integrator.RealTimeStepMs) / 1000.0

            Dim _Streams As New List(Of MaterialStream)
            Dim _Feeds, _SideDraws As New List(Of StreamInformation)
            Dim _HeatStreams As New List(Of StreamInformation)

            Dim _StageIDs As New List(Of String)

            ResolveStageReferences()

            Dim _BottomsProduct As StreamInformation = Nothing

            Dim _TopProduct As StreamInformation = Nothing

            'Liquid distillate (distillation condenser). Detected and handled like the overhead
            'vapor product, but assigned from the liquid phase. Absent for absorbers.
            Dim _Distillate As StreamInformation = Nothing

            For Each s In Stages
                If s.AccumulationStream Is Nothing Then
                    Throw New Exception(L10n.T("Column needs to be (re)initialized"))
                End If
                _Streams.Add(s.AccumulationStream)
                _StageIDs.Add(s.ID)
            Next

            If BottomsAccumulationStream Is Nothing Then
                Throw New Exception(L10n.T("Column needs to be (re)initialized"))
            End If

            _Streams.Add(BottomsAccumulationStream)
            _StageIDs.Add("BottomContents")

            For Each s In MaterialStreams.Values
                If s.StreamType = StreamInformation.Type.Material And
                    s.StreamBehavior = StreamInformation.Behavior.Feed Then
                    _Feeds.Add(s)
                End If
                If s.StreamType = StreamInformation.Type.Material And
                    s.StreamBehavior = StreamInformation.Behavior.Sidedraw Then
                    _SideDraws.Add(s)
                End If
                If s.StreamType = StreamInformation.Type.Energy Then _HeatStreams.Add(s)
                If s.StreamType = StreamInformation.Type.Material And
                    s.StreamBehavior = StreamInformation.Behavior.OverheadVapor Then
                    _TopProduct = s
                End If
                If s.StreamType = StreamInformation.Type.Material And
                    s.StreamBehavior = StreamInformation.Behavior.Distillate Then
                    _Distillate = s
                End If
                If s.StreamType = StreamInformation.Type.Material And
                    s.StreamBehavior = StreamInformation.Behavior.BottomsLiquid Then
                    _BottomsProduct = s
                End If
            Next
            'the condenser and reboiler duties (and side heaters) live in their own dictionary
            For Each s In EnergyStreams.Values
                If s.StreamID <> "" AndAlso FlowSheet.SimulationObjects.ContainsKey(s.StreamID) AndAlso Not _HeatStreams.Contains(s) Then _HeatStreams.Add(s)
            Next

            CalculateDowncomerAreas()

            'the tray pressure-flow coupling is far stiffer than the level dynamics: the whole balance below runs
            'in sub-steps of the integration step ("Time step discretization")
            Dim fullstep = timestep
            Dim nsub As Integer = Math.Max(1, CInt(Math.Round(timestep_discretization)))
            timestep = fullstep / nsub

            'a column whose condenser or reboiler was moved out to flowsheet objects sends its overhead vapor and its
            'bottoms liquid out itself (nothing downstream sets those flows): the mass that left over the step
            Dim topTray = TopStageIsTray, botTray = BottomStageIsTray
            Dim overheadMass As Double = 0.0, bottomsMass As Double = 0.0

            For substep As Integer = 1 To nsub

            If quasiSteadyVapor Then

            QuasiSteadyVaporSubstep(_Streams, _StageIDs, _Feeds, _SideDraws, _HeatStreams, _TopProduct, _Distillate, _BottomsProduct,
                                    timestep, maxDP, maxDV, C_SB, applyMurphree, minP, coolantT, weeping, floodingDetected, weepingDetected,
                                    overheadMass, bottomsMass)
            If C_SB > 0 OrElse weeping OrElse Stages.Any(Function(st) st.IsPacked) Then
                SetDynamicProperty("Flooding Alarm", floodingDetected)
                SetDynamicProperty("Weeping Alarm", weepingDetected)
            End If

            Else

            Dim Fv, Fl, rhov, rhol, vv, vl, Fv0, Fl0 As Double

            'Inter-stage transfer streams built during the material balance and applied (conserving)
            'afterwards: vTrans(i) = vapor leaving stage i upward (to i-1); lTrans(i) = liquid leaving
            'stage i downward (to i+1).
            Dim vTrans(_Streams.Count - 1) As MaterialStream
            Dim lTrans(_Streams.Count - 1) As MaterialStream
            Dim topVent As MaterialStream = Nothing
            Dim lastTray = Stages.Count - 1

            'material balance
            For i = 0 To _Streams.Count - 1
                Dim stageid = _StageIDs(i)
                Dim feed = _Feeds.Where(Function(f) f.AssociatedStage = stageid).FirstOrDefault()
                If feed IsNot Nothing Then
                    Dim feedstream = DirectCast(FlowSheet.SimulationObjects(feed.StreamID), MaterialStream)
                    If Not Double.IsNaN(feedstream.GetMassFlow()) AndAlso feedstream.GetMassFlow() > 0 Then _Streams(i) = _Streams(i).Add(feedstream, timestep)
                End If
                Dim side = _SideDraws.Where(Function(f) f.AssociatedStage = stageid).FirstOrDefault()
                If side IsNot Nothing Then
                    Dim sidestream = DirectCast(FlowSheet.SimulationObjects(side.StreamID), MaterialStream)
                    If Not Double.IsNaN(sidestream.GetMassFlow()) AndAlso sidestream.GetMassFlow() > 0 Then _Streams(i) = _Streams(i).Subtract(sidestream, timestep)
                End If
                If i = 0 Then
                    If _TopProduct IsNot Nothing AndAlso Not topTray Then
                        Dim topstream = DirectCast(FlowSheet.SimulationObjects(_TopProduct.StreamID), MaterialStream)
                        If Not Double.IsNaN(topstream.GetMassFlow()) AndAlso topstream.GetMassFlow() > 0 Then _Streams(i) = _Streams(i).Subtract(topstream, timestep)
                    End If
                    If _Distillate IsNot Nothing Then
                        Dim diststream = DirectCast(FlowSheet.SimulationObjects(_Distillate.StreamID), MaterialStream)
                        If Not Double.IsNaN(diststream.GetMassFlow()) AndAlso diststream.GetMassFlow() > 0 Then _Streams(i) = _Streams(i).Subtract(diststream, timestep)
                    End If
                ElseIf i = _Streams.Count - 1 Then
                    If _BottomsProduct IsNot Nothing AndAlso Not botTray Then
                        Dim bottomstream = DirectCast(FlowSheet.SimulationObjects(_BottomsProduct.StreamID), MaterialStream)
                        If Not Double.IsNaN(bottomstream.GetMassFlow()) AndAlso bottomstream.GetMassFlow() > 0 Then _Streams(i) = _Streams(i).Subtract(bottomstream, timestep)
                    End If
                End If
                Dim duty = _HeatStreams.Where(Function(f) f.AssociatedStage = stageid).FirstOrDefault()
                If duty IsNot Nothing AndAlso duty.IsValidDouble() Then
                    Dim estream = DirectCast(FlowSheet.SimulationObjects(duty.StreamID), EnergyStream)
                    'the condenser duty stream carries the heat removed as a positive number (the steady state writes
                    'V1 H1 - L0 H0 into it), so it leaves the stage; every other duty enters it
                    Dim dutySign As Double = If(duty.StreamBehavior = StreamInformation.Behavior.Distillate, -1.0, 1.0)
                    _Streams(i).SetMassEnthalpy(_Streams(i).GetMassEnthalpy() + dutySign * estream.EnergyFlow.GetValueOrDefault() * timestep / _Streams(i).GetMassFlow())
                End If
                _Streams(i).SetFlowsheet(FlowSheet)
                _Streams(i).PropertyPackage = PropertyPackage
                _Streams(i).AssignSelfToPP()
                _Streams(i).SetFlashSpec("PH")
                CalculateStageHoldup(_Streams(i), i)
                rhov = _Streams(i).Vapor.Properties.density.GetValueOrDefault()
                rhol = _Streams(i).OverallLiquid.Properties.density.GetValueOrDefault()
                vv = _Streams(i).Vapor.Properties.volumetric_flow.GetValueOrDefault() / _Streams(i).Vapor.Properties.molarflow.GetValueOrDefault()
                vl = _Streams(i).OverallLiquid.Properties.volumetric_flow.GetValueOrDefault() / _Streams(i).OverallLiquid.Properties.molarflow.GetValueOrDefault()
                'Fv, Fl = mol/s
                If i = _Streams.Count - 1 AndAlso botTray Then
                    'no sump below a bottom tray: its film stays where it is
                ElseIf i = _Streams.Count - 1 Then
                    'Bottom sump: it has no tray of its own (it is the extra holdup below the last
                    'stage), so its up-flowing vapor is tracked as the last tray's vapor inlet.
                    Fv0 = Stages(i - 1).Vin.Value
                    Dim dPv = _Streams(i).GetPressure() - _Streams(i - 1).GetPressure()
                    If dPv <= 0.0 OrElse rhov <= 0.0 OrElse vv <= 0.0 Then
                        'no pressure drop upward (or no vapor): nothing rises
                        Fv = 0.0
                    ElseIf Stages(i - 1).IsPacked Then
                        Fv = PackedVaporMolarFlow(i - 1, dPv, _Streams(i), vv, vl)
                    Else
                        Fv = Stages(i - 1).TotalHoleArea / vv * (dPv / (101325 * rhov * Stages(i - 1).DryTrayPressureDropCoefficient)) ^ 0.5
                    End If
                    'the rate limiter only makes sense against a flow that is not zero; from zero any flow is accepted
                    If Fv0 > 1.0E-8 AndAlso Math.Abs((Fv - Fv0) / Fv0 * 100) > maxDV Then Fv = Fv0 * (1 + maxDV / 100.0 * Math.Sign(Fv - Fv0))
                    If Fv.IsValidDouble() Then
                        Stages(i - 1).Vin.Value = Fv
                        If rhov > 0 AndAlso vv > 0 AndAlso Fv > 0 Then
                            Dim vt = DirectCast(_Streams(i).CloneXML(), MaterialStream)
                            vt.AssignFromPhase(PhaseLabel.Vapor, _Streams(i), True)
                            vt.SetMassFlow(Fv * vv * rhov)
                            vt.PropertyPackage = PropertyPackage
                            vt.SetFlowsheet(FlowSheet)
                            vTrans(i) = vt
                        End If
                    End If
                ElseIf i = 0 Then
                    If topTray Then
                        'the vapor the free volume of the top tray does not hold at the pressure downstream leaves the column
                        Dim Vvent As Double
                        topVent = OverheadVent(_Streams(i), OverheadDestinationPressure(_TopProduct, _Streams(i).GetPressure()), timestep, Vvent)
                        Stages(i).Vout.Value = Vvent
                    End If
                    Fl0 = Stages(i).Lout.Value
                    Fl = Stages(i).LiquidFlowEquationCoefficient_Alpha * Stages(i).DowncomerLength / vl * ((Stages(i).LiquidLevel - Stages(i).LiquidFlowEquationCoefficient_Beta * Stages(i).DowncomerHeight) / Stages(i).LiquidFlowEquationCoefficient_Beta) ^ 1.5
                    If Fl0 > 1.0E-8 AndAlso Math.Abs((Fl - Fl0) / Fl0 * 100) > maxDL Then Fl = Fl0 * (1 + maxDL / 100.0 * Math.Sign(Fl - Fl0))
                    If Fl.IsValidDouble() Then
                        Stages(i).Lout.Value = Fl
                        Stages(i + 1).Lin.Value = Fl
                        If rhol > 0 AndAlso vl > 0 AndAlso Fl > 0 Then
                            Dim lt = DirectCast(_Streams(i).CloneXML(), MaterialStream)
                            AssignHoldupLiquid(lt, _Streams(i), True)
                            lt.SetMassFlow(Fl * vl * rhol)
                            lt.PropertyPackage = PropertyPackage
                            lt.SetFlowsheet(FlowSheet)
                            lTrans(i) = lt
                        End If
                    End If
                Else
                    Fv0 = Stages(i).Vout.Value
                    'the bottom tray of a column without reboiler has no holdup below it (the boilup comes in as a
                    'feed): its vapor rises through the tray above, as the vapor of the sump does
                    Dim kh = If(botTray AndAlso i = lastTray, i - 1, i)
                    Dim dPv = If(botTray AndAlso i = lastTray, _Streams(i).GetPressure() - _Streams(i - 1).GetPressure(), _Streams(i + 1).GetPressure() - _Streams(i).GetPressure())
                    If dPv <= 0.0 OrElse rhov <= 0.0 OrElse vv <= 0.0 Then
                        Fv = 0.0
                    ElseIf Stages(kh).IsPacked Then
                        Fv = PackedVaporMolarFlow(kh, dPv, _Streams(i), vv, vl)
                    Else
                        Fv = Stages(kh).TotalHoleArea / vv * (dPv / (101325 * rhov * Stages(kh).DryTrayPressureDropCoefficient)) ^ 0.5
                    End If
                    If Fv0 > 1.0E-8 AndAlso Math.Abs((Fv - Fv0) / Fv0 * 100) > maxDV Then Fv = Fv0 * (1 + maxDV / 100.0 * Math.Sign(Fv - Fv0))
                    If Fv.IsValidDouble() Then
                        Stages(i).Vout.Value = Fv
                        If i > 0 Then Stages(i - 1).Vin.Value = Fv
                        If rhov > 0 AndAlso vv > 0 AndAlso Fv > 0 Then
                            Dim vt = DirectCast(_Streams(i).CloneXML(), MaterialStream)
                            vt.AssignFromPhase(PhaseLabel.Vapor, _Streams(i), True)
                            vt.SetMassFlow(Fv * vv * rhov)
                            vt.PropertyPackage = PropertyPackage
                            vt.SetFlowsheet(FlowSheet)
                            vTrans(i) = vt
                        End If
                    End If
                    Fl0 = Stages(i).Lout.Value
                    If Stages(i).IsPacked Then
                        Fl = PackedLiquidMolarFlow(i, _Streams(i), vl)
                    Else
                        Fl = Stages(i).LiquidFlowEquationCoefficient_Alpha * Stages(i).DowncomerLength / vl * ((Stages(i).LiquidLevel - Stages(i).LiquidFlowEquationCoefficient_Beta * Stages(i).DowncomerHeight) / Stages(i).LiquidFlowEquationCoefficient_Beta) ^ 1.5
                    End If
                    If Fl0 > 1.0E-8 AndAlso Math.Abs((Fl - Fl0) / Fl0 * 100) > maxDL Then Fl = Fl0 * (1 + maxDL / 100.0 * Math.Sign(Fl - Fl0))
                    If Fl.IsValidDouble() Then
                        Stages(i).Lout.Value = Fl
                        'The tray below is a real stage only up to the last tray; below the last tray is
                        'the sump (no stage), whose liquid inflow is carried by lTrans, not a Stage.Lin.
                        If i < Stages.Count - 1 Then Stages(i + 1).Lin.Value = Fl
                        If rhol > 0 AndAlso vl > 0 AndAlso Fl > 0 Then
                            Dim lt = DirectCast(_Streams(i).CloneXML(), MaterialStream)
                            AssignHoldupLiquid(lt, _Streams(i), True)
                            lt.SetMassFlow(Fl * vl * rhol)
                            lt.PropertyPackage = PropertyPackage
                            lt.SetFlowsheet(FlowSheet)
                            lTrans(i) = lt
                        End If
                    End If
                End If

                If i > 0 AndAlso i < _Streams.Count - 1 AndAlso Stages(i).IsPacked Then
                    Dim floodFraction, wettingRatio As Double
                    PackedBedCheck(i, _Streams(i), Stages(i).Vout.Value, Stages(i).Lout.Value, vv, vl, floodFraction, wettingRatio)
                    If floodFraction > 1.0 Then floodingDetected = True
                    If wettingRatio < 1.0 Then weepingDetected = True
                ElseIf C_SB > 0 AndAlso i > 0 AndAlso i < _Streams.Count - 1 Then
                    Dim activeArea = (Math.PI * EstimatedDiameter ^ 2 / 4) - Stages(i).DowncomerArea
                    If activeArea > 0 AndAlso rhov > 0 AndAlso rhol > 0 Then
                        Dim vVapor = _Streams(i).Vapor.Properties.volumetric_flow.GetValueOrDefault() / activeArea
                        Dim vFlood = C_SB * Math.Sqrt((rhol - rhov) / rhov)
                        If vVapor > vFlood Then floodingDetected = True
                        Dim vWeep = 0.1 * vFlood
                        If vVapor < vWeep AndAlso vVapor > 0 Then weepingDetected = True
                    End If
                End If

                'Murphree efficiency is applied as a composition blend on the vapor transfer
                'streams in a dedicated pass below (it needs the incoming vapor, vTrans(i+1)).
            Next

            If C_SB > 0 OrElse Stages.Any(Function(st) st.IsPacked) Then
                SetDynamicProperty("Flooding Alarm", floodingDetected)
                SetDynamicProperty("Weeping Alarm", weepingDetected)
            End If

            'Murphree vapor efficiency: the vapor actually leaving stage i is a blend of the
            'equilibrium vapor (vTrans(i), composition y_eq) and the vapor entering from below
            '(vTrans(i+1), composition y_in): y_out = E*y_eq + (1-E)*y_in. Blending E moles of one
            'with (1-E) moles of the other via Add() reproduces that composition; the transfer mass
            'is then restored so inter-stage mass conservation is preserved.
            If applyMurphree Then
                For i = 1 To _Streams.Count - 2
                    If vTrans(i) IsNot Nothing AndAlso vTrans(i + 1) IsNot Nothing Then
                        Dim eff = Stages(i).Efficiency
                        If eff < 1.0 Then
                            Dim transferMass = vTrans(i).GetMassFlow()
                            Dim Meq = vTrans(i).GetMolarFlow()
                            Dim Min = vTrans(i + 1).GetMolarFlow()
                            If transferMass > 0 AndAlso Meq > 0 AndAlso Min > 0 Then
                                Dim blended As MaterialStream
                                If eff <= 0.0 Then
                                    'Fully inefficient: leaving vapor has the incoming-vapor composition.
                                    blended = DirectCast(vTrans(i + 1).CloneXML(), MaterialStream)
                                Else
                                    'Add (1-E)/E * Meq/Min moles of incoming vapor to E-weighted equilibrium
                                    'vapor so the resulting composition is E*y_eq + (1-E)*y_in.
                                    Dim factor = (1.0 - eff) / eff * Meq / Min
                                    Dim yeqStream = DirectCast(vTrans(i).CloneXML(), MaterialStream)
                                    Dim yinStream = DirectCast(vTrans(i + 1).CloneXML(), MaterialStream)
                                    blended = yeqStream.Add(yinStream, factor)
                                End If
                                blended.SetMassFlow(transferMass) 'preserve the inter-stage transfer mass
                                blended.PropertyPackage = PropertyPackage
                                blended.SetFlowsheet(FlowSheet)
                                vTrans(i) = blended
                            End If
                        End If
                    End If
                Next
            End If

            'Apply inter-stage mass transfers (conserving): vapor flows from stage i up to i-1 and
            'liquid flows from stage i down to i+1. The same mass (carrying the donor's phase
            'composition) is subtracted from the donor and added to the receiver, clamped to the
            'donor inventory so a holdup cannot go negative in one explicit step.
            For i = 0 To _Streams.Count - 1
                If vTrans(i) IsNot Nothing AndAlso i >= 1 Then
                    Dim vDonorMass = _Streams(i).GetMassFlow()
                    Dim vMoveMass = vTrans(i).GetMassFlow() * timestep
                    If vMoveMass > vDonorMass AndAlso vMoveMass > 0 Then vTrans(i).SetMassFlow(vTrans(i).GetMassFlow() * vDonorMass / vMoveMass)
                    _Streams(i) = _Streams(i).Subtract(vTrans(i), timestep)
                    _Streams(i - 1) = _Streams(i - 1).Add(vTrans(i), timestep)
                End If
                If lTrans(i) IsNot Nothing AndAlso i <= _Streams.Count - 2 Then
                    Dim lDonorMass = _Streams(i).GetMassFlow()
                    Dim lMoveMass = lTrans(i).GetMassFlow() * timestep
                    If lMoveMass > lDonorMass AndAlso lMoveMass > 0 Then lTrans(i).SetMassFlow(lTrans(i).GetMassFlow() * lDonorMass / lMoveMass)
                    _Streams(i) = _Streams(i).Subtract(lTrans(i), timestep)
                    If botTray AndAlso i = lastTray Then
                        'over the weir of the bottom tray and out of the column
                        bottomsMass += lTrans(i).GetMassFlow() * timestep
                    Else
                        _Streams(i + 1) = _Streams(i + 1).Add(lTrans(i), timestep)
                    End If
                End If
            Next
            If topVent IsNot Nothing Then
                Dim vDonorMass = _Streams(0).GetMassFlow()
                Dim vMoveMass = topVent.GetMassFlow() * timestep
                If vMoveMass > vDonorMass AndAlso vMoveMass > 0 Then topVent.SetMassFlow(topVent.GetMassFlow() * vDonorMass / vMoveMass)
                _Streams(0) = _Streams(0).Subtract(topVent, timestep)
                overheadMass += topVent.GetMassFlow() * timestep
            End If

            'update pressures

            Dim StageVol As Double

            For i = 0 To _Streams.Count - 1

                'no sump below a bottom tray: its film is left alone
                If i = _Streams.Count - 1 AndAlso botTray Then Continue For

                If i = _Streams.Count - 1 Then
                    'Bottom sump: no tray of its own, so size its vapor space from the last tray.
                    StageVol = (Math.PI * EstimatedDiameter ^ 2 / 4) * (Stages(Stages.Count - 1).StageHeight + TopSpacing)
                ElseIf i = 0 AndAlso Not topTray Then
                    StageVol = (Math.PI * EstimatedDiameter ^ 2 / 4) * BottomSpacing
                Else
                    StageVol = (Math.PI * EstimatedDiameter ^ 2 / 4) * Stages(i).StageHeight
                End If

                'calculate new pressures

                Dim M1, P1, H1 As Double

                'current segment pressure

                _Streams(i).AssignSelfToPP()
                CalculateStageHoldup(_Streams(i), i)

                If i = 0 AndAlso topTray Then

                    'no drum: the top tray sits at the pressure of the equipment its vapor flows into, and the vapor its
                    'free volume does not hold there leaves on the next sub-step
                    Dim P0i = _Streams(0).GetPressure()
                    Dim P0 = OverheadDestinationPressure(_TopProduct, P0i)
                    If P0.IsValidDouble() AndAlso P0 > 0 AndAlso P0i > 0 Then
                        If Math.Abs((P0 - P0i) / P0i * 100) > maxDP Then P0 = P0i * (1 + maxDP / 100.0 * Math.Sign(P0 - P0i))
                        _Streams(0).SetPressure(P0)
                        _Streams(0).SpecType = StreamSpec.Pressure_and_Enthalpy
                        _Streams(0).AssignSelfToPP()
                        CalculateStageHoldup(_Streams(0), 0)
                    End If

                ElseIf _Streams(i).GetMolarFlow() > 1.0E-10 Then

                    'Skip the volume-temperature pressure update when the holdup has drained to (near) empty:
                    'the segment volume per mole goes to infinity and the flash is ill-posed. Keep the last
                    'pressure; the holdup refills from the neighbouring stages on the following steps.

                    M1 = StageVol / _Streams(i).GetMolarFlow() 'm3/mol

                    _Streams(i).AssignSelfToPP()

                    Dim P1i = _Streams(i).GetPressure()

                    Dim result As IFlashCalculationResult
                    Try
                        result = PropertyPackage.CalculateEquilibrium2(
                                FlashCalculationType.VolumeTemperature,
                                M1, _Streams(i).GetTemperature(), _Streams(i).GetPressure())
                    Catch ex As Exception
                        Throw New Exception(String.Format(Globalization.CultureInfo.InvariantCulture,
                            "stage {0} of {1}: the volume-temperature flash of the holdup failed ({2}); holdup {3:G4} mol in {4:G4} m3 ({5:G4} m3/mol), T {6:F2} K, P {7:F0} Pa, liquid {8:G4} m3",
                            i + 1, _Streams.Count, ex.Message, _Streams(i).GetMolarFlow(), StageVol, M1, _Streams(i).GetTemperature(), _Streams(i).GetPressure(),
                            _Streams(i).OverallLiquid.Properties.volumetric_flow.GetValueOrDefault()), ex)
                    End Try

                    P1 = result.CalculatedPressure
                    H1 = result.CalculatedEnthalpy

                    If Math.Abs((P1 - P1i) / P1i * 100) > maxDP Then P1 = P1i * (1 + maxDP / 100.0 * Math.Sign(P1 - P1i))

                    _Streams(i).SetPressure(P1)
                    _Streams(i).SetMassEnthalpy(H1)
                    _Streams(i).SpecType = StreamSpec.Pressure_and_Enthalpy

                    _Streams(i).AssignSelfToPP()
                    CalculateStageHoldup(_Streams(i), i)

                End If

                'Liquid level

                If i = _Streams.Count - 1 Then
                    'Bottom sump: its level is the sump liquid level; it has no tray to update.
                    BottomLiquidLevel = _Streams(i).OverallLiquid.Properties.volumetric_flow.GetValueOrDefault() / (Math.PI * EstimatedDiameter ^ 2 / 4)
                Else
                    Stages(i).LiquidLevel = _Streams(i).OverallLiquid.Properties.volumetric_flow.GetValueOrDefault() / ((Math.PI * EstimatedDiameter ^ 2 / 4) - Stages(i).DowncomerArea)
                    Stages(i).P = _Streams(i).GetPressure()
                    Stages(i).T = _Streams(i).GetTemperature()
                End If

            Next

            End If 'quasi-steady or explicit

            'update connected streams (the bottoms come from the reboiler stage in the quasi-steady model, from the
            'sump in the explicit one)

            Dim bottomsIndex As Integer = If(quasiSteadyVapor OrElse botTray, Stages.Count - 1, _Streams.Count - 1)
            'what the column itself sent out so far in this step, as a flow
            Dim elapsed = substep * timestep

            'what a product may take over the next step: nine tenths of what the phase holds, the cap the draw
            'applies. Handed to the product stream, it bounds the flow the valve downstream computes from its
            'pressure difference, so an empty drum or sump gives no flow instead of the valve equation's number.
            Dim liquidDrawLimit = Function(k As Integer) 0.9 * _Streams(k).OverallLiquid.Properties.massflow.GetValueOrDefault() / fullstep
            Dim vaporDrawLimit = Function(k As Integer) 0.9 * _Streams(k).Phases(2).Properties.massflow.GetValueOrDefault() / fullstep

            For i = 0 To _Streams.Count - 1
                Dim stageid = _StageIDs(i)
                Dim feed = _Feeds.Where(Function(f) f.AssociatedStage = stageid).FirstOrDefault()
                If feed IsNot Nothing Then
                    Dim feedstream = DirectCast(FlowSheet.SimulationObjects(feed.StreamID), MaterialStream)
                    feedstream.SetPressure(_Streams(i).GetPressure())
                    feedstream.SpecType = StreamSpec.Pressure_and_Enthalpy
                    feedstream.AtEquilibrium = False
                End If
                Dim side = _SideDraws.Where(Function(f) f.AssociatedStage = stageid).FirstOrDefault()
                If side IsNot Nothing Then
                    Dim sidestream = DirectCast(FlowSheet.SimulationObjects(side.StreamID), MaterialStream)
                    If side.StreamPhase = StreamInformation.Phase.L Then
                        AssignHoldupLiquid(sidestream, _Streams(i), False)
                        sidestream.MaximumAllowableDynamicMassFlowRate = liquidDrawLimit(i)
                    ElseIf side.StreamPhase = StreamInformation.Phase.V Then
                        sidestream.AssignFromPhase(PhaseLabel.Vapor, _Streams(i), False)
                        sidestream.MaximumAllowableDynamicMassFlowRate = vaporDrawLimit(i)
                    End If
                    sidestream.SetPressure(_Streams(i).GetPressure())
                    sidestream.SpecType = StreamSpec.Pressure_and_Enthalpy
                    sidestream.AtEquilibrium = False
                End If
                If i = 0 Then
                    If _TopProduct IsNot Nothing Then
                        Dim topstream = DirectCast(FlowSheet.SimulationObjects(_TopProduct.StreamID), MaterialStream)
                        topstream.AssignFromPhase(PhaseLabel.Vapor, _Streams(i), False)
                        If topTray Then topstream.SetMassFlow(overheadMass / elapsed)
                        topstream.MaximumAllowableDynamicMassFlowRate = vaporDrawLimit(i)
                        topstream.SetPressure(_Streams(i).GetPressure())
                        topstream.SpecType = StreamSpec.Pressure_and_Enthalpy
                        topstream.AtEquilibrium = False
                    End If
                    If _Distillate IsNot Nothing Then
                        'Liquid distillate: assign from the condenser holdup liquid phase.
                        Dim diststream = DirectCast(FlowSheet.SimulationObjects(_Distillate.StreamID), MaterialStream)
                        AssignHoldupLiquid(diststream, _Streams(i), False)
                        diststream.MaximumAllowableDynamicMassFlowRate = liquidDrawLimit(i)
                        diststream.SetPressure(_Streams(i).GetPressure())
                        diststream.SpecType = StreamSpec.Pressure_and_Enthalpy
                        diststream.AtEquilibrium = False
                    End If
                ElseIf i = bottomsIndex Then
                    If _BottomsProduct IsNot Nothing Then
                        Dim bottomstream = DirectCast(FlowSheet.SimulationObjects(_BottomsProduct.StreamID), MaterialStream)
                        AssignHoldupLiquid(bottomstream, _Streams(i), False)
                        bottomstream.MaximumAllowableDynamicMassFlowRate = liquidDrawLimit(i)
                        If botTray Then
                            'the liquid over the weir of the bottom tray, at the tray pressure
                            bottomstream.SetMassFlow(bottomsMass / elapsed)
                            bottomstream.SetPressure(_Streams(i).GetPressure())
                        Else
                            'the liquid head of the sump on the bottoms outlet (the holdup's own liquid density: the
                            'stream's phase properties were just cleared by the assignment)
                            bottomstream.SetPressure(_Streams(i).GetPressure() + _Streams(i).OverallLiquid.Properties.density.GetValueOrDefault() * 9.80665 * BottomLiquidLevel)
                        End If
                        bottomstream.SpecType = StreamSpec.Pressure_and_Enthalpy
                        bottomstream.AtEquilibrium = False
                    End If
                End If
            Next

            'a per-stage trace for diagnosis, written when DWSIM_COLUMN_DYN_TRACE names a file
            Dim tracePath = Environment.GetEnvironmentVariable("DWSIM_COLUMN_DYN_TRACE")
            If Not String.IsNullOrEmpty(tracePath) Then
                Try
                    Dim ci = Globalization.CultureInfo.InvariantCulture
                    Dim sb As New Text.StringBuilder()
                    For i = 0 To _Streams.Count - 1
                        Dim st = _Streams(i)
                        Dim vin = If(i < Stages.Count, Stages(i).Vin.Value, 0.0), vout = If(i < Stages.Count, Stages(i).Vout.Value, 0.0)
                        Dim lin = If(i < Stages.Count, Stages(i).Lin.Value, 0.0), lout = If(i < Stages.Count, Stages(i).Lout.Value, 0.0)
                        Dim lvl = If(i < Stages.Count, Stages(i).LiquidLevel, BottomLiquidLevel)
                        sb.AppendLine(String.Format(ci, "{0},{1},{2:G6},{3:G6},{4:G6},{5:F2},{6:F1},{7:G5},{8:G6},{9:G6},{10:G6},{11:G6},{12:G6}",
                            substep, i + 1, st.GetMolarFlow(), st.OverallLiquid.Properties.molarflow.GetValueOrDefault(), st.Phases(2).Properties.molarflow.GetValueOrDefault(),
                            st.GetTemperature(), st.GetPressure(), lvl, vin, vout, lin, lout, st.GetMassEnthalpy()))
                    Next
                    IO.File.AppendAllText(tracePath, sb.ToString())
                Catch ex As Exception
                End Try
            End If

            Next 'substep

            'Persist the updated holdups back to the stages. Add/Subtract return NEW stream objects,
            'so the per-stage AccumulationStream references must be refreshed or the dynamic state
            '(feeds, products and inter-stage transfers) would be lost on the next step.
            For i = 0 To Stages.Count - 1
                Stages(i).AccumulationStream = _Streams(i)
            Next
            BottomsAccumulationStream = _Streams(_Streams.Count - 1)

        End Sub

        Public Shared ExternalInitialEstimatesProviders As New Dictionary(Of String, IExternalColumnInitialEstimatesProvider) From {
            {Predictors.ColumnPredictorSettings.SecantName, New Predictors.SecantInitialEstimatesProvider()},
            {Predictors.ColumnPredictorSettings.NearestName, New Predictors.NearestNeighborInitialEstimatesProvider()},
            {Predictors.ColumnPredictorSettings.ChainedName, New Predictors.ChainedInitialEstimatesProvider()}}

        'set while a column that failed from a predicted estimate is solved again from the default one
        <NonSerialized> <Xml.Serialization.XmlIgnore> Private _predictorFallback As Boolean = False

        Public Shared ExternalColumnSolvers As New Dictionary(Of String, IExternalColumnSolver)

        ''' <summary>
        ''' Whether the external solver registered under this name takes the column: what it says through
        ''' <see cref="IExternalColumnSolverSupport"/>, or distillation columns only when it says nothing.
        ''' </summary>
        ''' <summary>True when a free water product is connected to the condenser.</summary>
        Public Function HasFreeWaterProduct() As Boolean
            Return MaterialStreams.Values.Any(Function(s) s.StreamBehavior = StreamInformation.Behavior.FreeWater)
        End Function

        ''' <summary>The index of water among the compounds when a free water product is connected, or -1.</summary>
        Public Function FreeWaterCompoundIndex() As Integer
            If Not HasFreeWaterProduct() Then Return -1
            Dim k = 0
            For Each c In FlowSheet.SelectedCompounds.Values
                If c.CAS_Number = "7732-18-5" OrElse String.Equals(c.Name, "Water", StringComparison.OrdinalIgnoreCase) Then Return k
                k += 1
            Next
            Return -1
        End Function

        ''' <summary>Connects a stream to a side connector as the free water decanted from the condenser.</summary>
        Public Sub ConnectFreeWater(stream As Interfaces.ISimulationObject)
            Dim i As Integer = 0
            For Each con In GraphicObject.OutputConnectors
                If Not con.IsAttached AndAlso con.ConnectorName.Contains("Side") Then
                    FlowSheet.ConnectObjects(GraphicObject, stream.GraphicObject, i, 0)
                    MaterialStreams.Add(stream.Name, New StreamInformation With {.ID = stream.Name, .StreamID = stream.Name,
                        .AssociatedStage = Stages(0).ID,
                        .StreamBehavior = StreamInformation.Behavior.FreeWater,
                        .StreamType = StreamInformation.Type.Material,
                        .StreamPhase = StreamInformation.Phase.L})
                    Return
                End If
                i += 1
            Next
            Throw New Exception(L10n.T("A side connector isn't available for the free water product"))
        End Sub

        Public Shared Function ExternalSolverSupports(name As String, column As Column) As Boolean
            If name Is Nothing OrElse Not ExternalColumnSolvers.ContainsKey(name) Then Return False
            Dim support = TryCast(ExternalColumnSolvers(name), IExternalColumnSolverSupport)
            If support IsNot Nothing Then Return support.Supports(column)
            Return TypeOf column Is DistillationColumn
        End Function

        Public Property InitialEstimatesProvider As String = "Internal (Default)"

        Public Overrides ReadOnly Property EquipmentTypes As List(Of String)
            Get
                Return New List(Of String) From {"", "Tray Column", "Packed Column"}
            End Get
        End Property

        Public Overrides Sub CreateDimensionsList()

            Dimensions = New List(Of IDimension)
            Dimensions.Add(New Dimension With {.Name = DimensionName.Diameter, .IsUserDefined = False})
            Dimensions.Add(New Dimension With {.Name = DimensionName.Height, .IsUserDefined = False})
            Dimensions.Add(New Dimension With {.Name = DimensionName.NumberOfTrays, .IsUserDefined = False})

        End Sub

        Public Overrides Sub UpdateDimensionsList()

            Dimensions(0).Value = EstimatedDiameter
            Dimensions(1).Value = EstimatedHeight
            If TypeOf Me Is AbsorptionColumn Then
                Dimensions(2).Value = Stages.Count
            Else
                'the trays are the stages less the condenser and the reboiler the column still has
                Dim dc = DirectCast(Me, DistillationColumn)
                Dim ends = If(dc.ReboiledAbsorber, 0, 1) + If(dc.RefluxedAbsorber, 0, 1)
                Dimensions(2).Value = Stages.Count - ends
            End If

        End Sub

        Public Overrides Property ObjectClass As SimulationObjectClass = SimulationObjectClass.Columns

        <NonSerialized> <Xml.Serialization.XmlIgnore> Public f As Object

        Public Enum ColType
            DistillationColumn = 0
            AbsorptionColumn = 1
            ReboiledAbsorber = 2
            RefluxedAbsorber = 3
        End Enum

        Public Enum SolvingScheme
            Ideal_K_Init = 0
            Ideal_Enthalpy_Init = 1
            Ideal_K_and_Enthalpy_Init = 2
            Direct = 3
        End Enum

        Public Property CreateSolverConvergengeReport As Boolean = False

        Public Property ColumnSolverConvergenceReport As String = ""

        Public Property ColumnPropertiesProfile As String = ""

        ''' <summary>
        ''' Pressure drop across the column, Pa. Every stage then runs at the top pressure plus its share of the drop.
        ''' NaN means a custom per-stage profile: the solvers use the stage pressures as stored. New columns start at
        ''' zero; NaN stays the property default so a file saved without the value loads as it always did.
        ''' </summary>
        Public Property ColumnPressureDrop As Double = Double.NaN

        ''' <summary>
        ''' Fraction of the bubble-point temperature update the Wang-Henke solvers apply on each sweep (0 to 1].
        ''' Each stage temperature moves from its previous value towards the newly computed bubble point by this fraction.
        ''' 0.5 is the historical behaviour and the right step for most columns. When the iteration does not converge
        ''' the Wang-Henke solver halves the step on its own, down to 0.1, before it tries the wide-boiling path, so a
        ''' column that needs a smaller step gets one without this being set; setting it skips those failed attempts.
        ''' </summary>
        Public Property TemperatureStepFraction As Double = 0.5

        Public Property TraySpacing As Double = 0.5 'm

        Public Property EstimatedDiameter As Double = Double.NaN 'm

        Public Property EstimatedHeight As Double = Double.NaN 'm

        ''' <summary>The column internals case (sections, geometry and models of the Column Internals tool) as XML text, saved with the column.</summary>
        Public Property InternalsCase As String = ""

        Public Property BottomSpacing As Double = 0.5 'm

        Public Property BottomLiquidLevel As Double = 0.0 'm

        Public Property TopSpacing As Double = 0.1 'm

        Private _solvingMethodName As String = "Wang-Henke (Bubble Point)"

        ''' <summary>The column solver. Names saved with the old spelling "Napthali" are read as "Naphtali".</summary>
        Public Property SolvingMethodName As String
            Get
                Return _solvingMethodName
            End Get
            Set(value As String)
                _solvingMethodName = If(value Is Nothing, Nothing, value.Replace("Napthali", "Naphtali"))
            End Set
        End Property

        'column type
        Private _type As ColType = Column.ColType.DistillationColumn

        'stage numbering is up to bottom. 
        'condenser (when applicable) is the 0th stage.
        'reboiler (when applicable) is the nth stage. 

        'stream collections (for the *entire* column, including side operations)

        Private _conn_ms As New System.Collections.Generic.Dictionary(Of String, StreamInformation)
        Private _conn_es As New System.Collections.Generic.Dictionary(Of String, StreamInformation)

        'iteration variables

        Private _maxiterations As Integer = 100
        Private _ilooptolerance As Double = 0.00001
        Private _elooptolerance As Double = 0.00001

        Public Property SolverScheme As SolvingScheme = SolvingScheme.Direct

        'general variables

        Private _nst As Integer = 12
        Private _rr As Double = 5.0#
        Private _conddp, _drate, _vrate, _condd, _rebd As Double
        Private _st As New List(Of Auxiliary.SepOps.Stage)
        Public Property CondenserType As condtype = condtype.Total_Condenser
        Private m_specs As New Collections.Generic.Dictionary(Of String, Auxiliary.SepOps.ColumnSpec)
        Private m_jac As Object
        Private _vrateunit As String = "mol/s"

        'initial estimates

        Private _use_ie As Boolean = False
        Private _use_ie1 As Boolean = False
        Private _use_ie2 As Boolean = False
        Private _use_ie3 As Boolean = False
        Private _ie As New InitialEstimates
        Private _autoupdie As Boolean = False

        'solver

        <Xml.Serialization.XmlIgnore> Property Solver As ColumnSolver

        ''' <summary>The downcomer of every stage is the circular segment cut off by its weir: DowncomerLength is the
        ''' weir (chord) length, the same length the Francis weir relation of the dynamic model uses.</summary>
        Public Sub CalculateDowncomerAreas()

            Dim R = EstimatedDiameter / 2.0
            For Each s In Stages
                If R <= 0 OrElse s.DowncomerLength <= 0 Then
                    s.DowncomerArea = 0.0
                    Continue For
                End If
                Dim half = Math.Min(s.DowncomerLength / 2.0, R)
                Dim h = R - Math.Sqrt(Math.Max(R ^ 2 - half ^ 2, 0.0))   'segment height behind the weir
                s.DowncomerArea = R ^ 2 * Math.Acos((R - h) / R) - (R - h) * Math.Sqrt(Math.Max(2 * R * h - h ^ 2, 0.0))
            Next

        End Sub


        ''' <summary>
        ''' Sets the top stage pressure. With a uniform column pressure drop the profile follows from the
        ''' top; with a per-stage profile every stage moves by the same amount, so the stage drops are kept.
        ''' </summary>
        ''' <param name="p">Top stage pressure, Pa.</param>
        Public Sub SetTopStagePressure(p As Double)
            If Stages.Count = 0 Then Return
            Dim ns As Integer = Stages.Count - 1
            If Not Double.IsNaN(ColumnPressureDrop) Then
                Stages(0).P = p
                For i As Integer = 1 To ns
                    Stages(i).P = p + Convert.ToDouble(i) / Convert.ToDouble(ns) * ColumnPressureDrop
                Next
            Else
                Dim delta As Double = p - Stages(0).P
                For Each st As Stage In Stages
                    st.P += delta
                Next
            End If
        End Sub

        ''' <summary>
        ''' Sets the bottom stage pressure, keeping the top one. With a uniform column pressure drop the drop
        ''' becomes bottom minus top; with a per-stage profile the stages between are rescaled linearly
        ''' between the top and the new bottom.
        ''' </summary>
        ''' <param name="p">Bottom stage pressure, Pa.</param>
        Public Sub SetBottomStagePressure(p As Double)
            If Stages.Count = 0 Then Return
            Dim ns As Integer = Stages.Count - 1
            If ns = 0 Then
                Stages(0).P = p
                Return
            End If
            Dim top As Double = Stages(0).P
            If Not Double.IsNaN(ColumnPressureDrop) Then
                ColumnPressureDrop = p - top
                For i As Integer = 1 To ns
                    Stages(i).P = top + Convert.ToDouble(i) / Convert.ToDouble(ns) * ColumnPressureDrop
                Next
            Else
                Dim oldBottom As Double = Stages(ns).P
                For i As Integer = 1 To ns
                    If Math.Abs(oldBottom - top) < 0.000001 Then
                        Stages(i).P = top + Convert.ToDouble(i) / Convert.ToDouble(ns) * (p - top)
                    Else
                        Stages(i).P = top + (Stages(i).P - top) * (p - top) / (oldBottom - top)
                    End If
                Next
            End If
        End Sub

        ''' <summary>
        ''' Set the number of stages (n > 3)
        ''' </summary>
        ''' <param name="n"></param>
        Public Sub SetNumberOfStages(n As Integer)

            If n <= 3 Then Throw New Exception(L10n.T("Invalid number of stages"))

            NumberOfStages = n

            Dim ne As Integer = NumberOfStages

            Dim nep As Integer = Stages.Count

            Dim dif As Integer = ne - nep

            If dif < 0 Then
                'remove interior stages from the bottom up, skipping the ones a feed, a draw or a duty is attached to
                Dim refs = ReferencedStageIDs()
                Dim removed As Integer = 0
                Dim i As Integer = nep - 2
                While removed < -dif AndAlso i > 0
                    If Not refs.Contains(Stages(i).ID) Then
                        Stages.RemoveAt(i)
                        With InitialEstimates
                            If .LiqCompositions.Count > i Then .LiqCompositions.RemoveAt(i)
                            If .VapCompositions.Count > i Then .VapCompositions.RemoveAt(i)
                            If .LiqMolarFlows.Count > i Then .LiqMolarFlows.RemoveAt(i)
                            If .VapMolarFlows.Count > i Then .VapMolarFlows.RemoveAt(i)
                            If .StageTemps.Count > i Then .StageTemps.RemoveAt(i)
                        End With
                        removed += 1
                    End If
                    i -= 1
                End While
                If removed < -dif Then
                    NumberOfStages = Stages.Count
                    FlowSheet?.ShowMessage(L10n.T("{0}: only {1} of {2} stages removed; the others carry feeds, draws or duties. The column keeps {3} stages.", GraphicObject?.Tag, removed, -dif, Stages.Count), IFlowsheet.MessageType.Warning)
                End If
            ElseIf dif > 0 Then
                Dim i As Integer
                For i = 1 To dif
                    Stages.Insert(Stages.Count - 1, New Stage(Guid.NewGuid().ToString))
                    Stages(Stages.Count - 2).Name = "Stage" & Stages.Count - 2
                    ' between its neighbours, so a custom pressure profile has no stage at zero pressure
                    Stages(Stages.Count - 2).P = (Stages(Stages.Count - 3).P + Stages(Stages.Count - 1).P) / 2
                    With InitialEstimates
                        Dim d As New Dictionary(Of String, Parameter)
                        For Each cp In FlowSheet.SelectedCompounds.Values
                            d.Add(cp.Name, New Parameter)
                        Next
                        .LiqCompositions.Insert(.LiqCompositions.Count - 1, d)
                        .VapCompositions.Insert(.VapCompositions.Count - 1, d)
                        .LiqMolarFlows.Insert(.LiqMolarFlows.Count - 1, New Parameter)
                        .VapMolarFlows.Insert(.VapMolarFlows.Count - 1, New Parameter)
                        .StageTemps.Insert(.StageTemps.Count - 1, New Parameter)
                    End With
                Next
            End If

            RefreshStageNames()

        End Sub

        ''' <summary>
        ''' Sets the Stream feed stage.
        ''' </summary>
        ''' <param name="streamName">Material Stream ID ('Name') property.</param>
        ''' <param name="stageIndex">Stage Index (0 = condenser)</param>
        Public Sub SetStreamFeedStage(streamName As String, stageIndex As Integer)

            Dim si = MaterialStreams.Where(Function(s) s.Value.StreamID = streamName).FirstOrDefault()
            si.Value.AssociatedStage = Stages(stageIndex).ID

        End Sub

        ''' <summary>
        ''' Sets the Stream feed stage.
        ''' </summary>
        ''' <param name="streamName">Material Stream ID ('Name') property.</param>
        ''' <param name="stageID">Stage ID (unique ID)</param>
        Public Sub SetStreamFeedStage(streamName As String, stageID As String)

            Dim si = MaterialStreams.Where(Function(s) s.Value.StreamID = streamName).FirstOrDefault()
            si.Value.AssociatedStage = stageID

        End Sub

        ''' <summary>
        ''' Sets the Stream feed stage.
        ''' </summary>
        ''' <param name="stream"></param>
        ''' <param name="stageIndex">Stage Index (0 = condenser)</param>
        Public Sub SetStreamFeedStage(stream As MaterialStream, stageIndex As Integer)

            Dim si = MaterialStreams.Where(Function(s) s.Value.StreamID = stream.Name).FirstOrDefault()
            si.Value.AssociatedStage = Stages(stageIndex).ID

        End Sub

        ''' <summary>
        ''' Sets the Stream feed stage.
        ''' </summary>
        ''' <param name="stream"></param>
        ''' <param name="stageID">Stage ID (unique ID)</param>
        Public Sub SetStreamFeedStage(stream As MaterialStream, stageID As String)

            Dim si = MaterialStreams.Where(Function(s) s.Value.StreamID = stream.Name).FirstOrDefault()
            si.Value.AssociatedStage = stageID

        End Sub

        ''' <summary>
        ''' Gets the Stream feed stage.
        ''' </summary>
        ''' <param name="stream"></param>
        Public Function GetStreamFeedStageIndex(stream As MaterialStream) As Integer

            Dim si = MaterialStreams.Where(Function(s) s.Value.StreamID = stream.Name).FirstOrDefault()

            Dim stage = Stages.Where(Function(s) s.ID = si.Value.AssociatedStage).FirstOrDefault()

            Return Stages.IndexOf(stage)

        End Function

        Public Sub SetTopPressure(p_Pa As Double)

            Stages.First.P = p_Pa

        End Sub

        Public Overrides Function LoadData(data As System.Collections.Generic.List(Of System.Xml.Linq.XElement)) As Boolean

            MyBase.LoadData(data)

            If Not Stages Is Nothing Then Stages.Clear()
            For Each xel As XElement In (From xel2 As XElement In data Select xel2 Where xel2.Name = "Stages").SingleOrDefault.Elements.ToList
                Dim id As String = xel.@ID
                If id = "" Then id = Guid.NewGuid().ToString
                Dim var As New Stage(id)
                var.LoadData(xel.Elements.ToList)
                Stages.Add(var)
            Next

            If _conn_ms.Count = 0 Then
                For Each xel As XElement In (From xel2 As XElement In data Select xel2 Where xel2.Name = "MaterialStreams").SingleOrDefault.Elements.ToList
                    Dim var As New StreamInformation
                    var.LoadData(xel.Elements.ToList)
                    _conn_ms.Add(xel.@ID, var)
                Next
            End If

            If _conn_es.Count = 0 Then
                For Each xel As XElement In (From xel2 As XElement In data Select xel2 Where xel2.Name = "EnergyStreams").SingleOrDefault.Elements.ToList
                    Dim var As New StreamInformation
                    var.LoadData(xel.Elements.ToList)
                    _conn_es.Add(xel.@ID, var)
                Next
            End If

            If Not m_specs Is Nothing Then m_specs.Clear()
            For Each xel As XElement In (From xel2 As XElement In data Select xel2 Where xel2.Name = "Specs").SingleOrDefault.Elements.ToList
                Dim var As New ColumnSpec
                var.LoadData(xel.Elements.ToList)
                m_specs.Add(xel.@ID, var)
            Next

            Dim ci As Globalization.CultureInfo = Globalization.CultureInfo.InvariantCulture

            Dim elm As XElement = (From xel2 As XElement In data Select xel2 Where xel2.Name = "Results").SingleOrDefault

            If Not elm Is Nothing Then

                compids = XMLSerializer.XMLSerializer.StringToArray(elm.Element("compids").Value, ci)

                T0 = elm.Element("T0").Value.ToDoubleArray(ci)
                Tf = elm.Element("Tf").Value.ToDoubleArray(ci)
                V0 = elm.Element("V0").Value.ToDoubleArray(ci)
                Vf = elm.Element("Vf").Value.ToDoubleArray(ci)
                L0 = elm.Element("L0").Value.ToDoubleArray(ci)
                Lf = elm.Element("Lf").Value.ToDoubleArray(ci)
                VSS0 = elm.Element("VSS0").Value.ToDoubleArray(ci)
                VSSf = elm.Element("VSSf").Value.ToDoubleArray(ci)
                LSS0 = elm.Element("LSS0").Value.ToDoubleArray(ci)
                LSSf = elm.Element("LSSf").Value.ToDoubleArray(ci)
                P0 = elm.Element("P0").Value.ToDoubleArray(ci)

                x0 = New ArrayList()
                For Each xel In elm.Element("x0").Elements
                    x0.Add(xel.Value.ToDoubleArray(ci))
                Next
                xf = New ArrayList()
                For Each xel In elm.Element("xf").Elements
                    xf.Add(xel.Value.ToDoubleArray(ci))
                Next
                y0 = New ArrayList()
                For Each xel In elm.Element("y0").Elements
                    y0.Add(xel.Value.ToDoubleArray(ci))
                Next
                yf = New ArrayList()
                For Each xel In elm.Element("yf").Elements
                    yf.Add(xel.Value.ToDoubleArray(ci))
                Next
                K0 = New ArrayList()
                For Each xel In elm.Element("K0").Elements
                    K0.Add(xel.Value.ToDoubleArray(ci))
                Next
                Kf = New ArrayList()
                For Each xel In elm.Element("Kf").Elements
                    Kf.Add(xel.Value.ToDoubleArray(ci))
                Next

            End If

            ResolveStageReferences()
            RefreshStageNames()

            Return True
        End Function

        Public Overrides Function SaveData() As System.Collections.Generic.List(Of System.Xml.Linq.XElement)

            Dim elements As List(Of System.Xml.Linq.XElement) = MyBase.SaveData
            Dim ci As Globalization.CultureInfo = Globalization.CultureInfo.InvariantCulture

            With elements
                .Add(New XElement("Stages"))
                For Each st As Stage In Stages
                    .Item(.Count - 1).Add(New XElement("Stage", st.SaveData.ToArray))
                Next
                .Add(New XElement("MaterialStreams"))
                For Each kvp As KeyValuePair(Of String, StreamInformation) In _conn_ms
                    .Item(.Count - 1).Add(New XElement("MaterialStream", New XAttribute("ID", kvp.Key), kvp.Value.SaveData.ToArray))
                Next
                .Add(New XElement("EnergyStreams"))
                For Each kvp As KeyValuePair(Of String, StreamInformation) In _conn_es
                    .Item(.Count - 1).Add(New XElement("EnergyStream", New XAttribute("ID", kvp.Key), kvp.Value.SaveData.ToArray))
                Next
                .Add(New XElement("Specs"))
                For Each kvp As KeyValuePair(Of String, Auxiliary.SepOps.ColumnSpec) In m_specs
                    .Item(.Count - 1).Add(New XElement("Spec", New XAttribute("ID", kvp.Key), kvp.Value.SaveData.ToArray))
                Next

                .Add(New XElement("Results"))

                .Item(.Count - 1).Add(New XElement("compids", XMLSerializer.XMLSerializer.ArrayToString(compids, ci)))

                .Item(.Count - 1).Add(New XElement("T0", T0.ToArrayString(ci)))
                .Item(.Count - 1).Add(New XElement("Tf", Tf.ToArrayString(ci)))
                .Item(.Count - 1).Add(New XElement("V0", V0.ToArrayString(ci)))
                .Item(.Count - 1).Add(New XElement("Vf", Vf.ToArrayString(ci)))
                .Item(.Count - 1).Add(New XElement("L0", L0.ToArrayString(ci)))
                .Item(.Count - 1).Add(New XElement("Lf", Lf.ToArrayString(ci)))
                .Item(.Count - 1).Add(New XElement("VSS0", VSS0.ToArrayString(ci)))
                .Item(.Count - 1).Add(New XElement("VSSf", VSSf.ToArrayString(ci)))
                .Item(.Count - 1).Add(New XElement("LSS0", LSS0.ToArrayString(ci)))
                .Item(.Count - 1).Add(New XElement("LSSf", LSSf.ToArrayString(ci)))
                .Item(.Count - 1).Add(New XElement("P0", P0.ToArrayString(ci)))

                .Item(.Count - 1).Add(New XElement("x0"))
                For Each d As Double() In x0
                    .Item(.Count - 1).Element("x0").Add(New XElement("data", d.ToArrayString(ci)))
                Next
                .Item(.Count - 1).Add(New XElement("xf"))
                For Each d As Double() In xf
                    .Item(.Count - 1).Element("xf").Add(New XElement("data", d.ToArrayString(ci)))
                Next
                .Item(.Count - 1).Add(New XElement("y0"))
                For Each d As Double() In y0
                    .Item(.Count - 1).Element("y0").Add(New XElement("data", d.ToArrayString(ci)))
                Next
                .Item(.Count - 1).Add(New XElement("yf"))
                For Each d As Double() In yf
                    .Item(.Count - 1).Element("yf").Add(New XElement("data", d.ToArrayString(ci)))
                Next
                .Item(.Count - 1).Add(New XElement("K0"))
                For Each d As Double() In K0
                    .Item(.Count - 1).Element("K0").Add(New XElement("data", d.ToArrayString(ci)))
                Next
                .Item(.Count - 1).Add(New XElement("Kf"))
                For Each d As Double() In Kf
                    .Item(.Count - 1).Element("Kf").Add(New XElement("data", d.ToArrayString(ci)))
                Next

            End With

            Return elements

        End Function

        'constructor

        Public Sub New()
            MyBase.New()
        End Sub

        Public Sub New(ByVal name As String, ByVal description As String, fs As IFlowsheet)

            MyBase.CreateNew()

            SetFlowsheet(fs)

            ComponentName = name
            ComponentDescription = description

            _st = New System.Collections.Generic.List(Of Stage)

            _conn_ms = New System.Collections.Generic.Dictionary(Of String, StreamInformation)
            _conn_es = New System.Collections.Generic.Dictionary(Of String, StreamInformation)

            _ie = New InitialEstimates

        End Sub

        Public Function StreamExists(ByVal st As StreamInformation.Behavior)

            For Each si As StreamInformation In Me.MaterialStreams.Values
                If si.StreamBehavior = st Then
                    Return True
                End If
            Next

            Return False

        End Function

        Sub AddStages()

            Dim i As Integer
            For i = 0 To Me.NumberOfStages - 1
                _st.Add(New Stage(Guid.NewGuid().ToString))
                _st(_st.Count - 1).Name = StageNameFor(i, Me.NumberOfStages)
            Next

            InitialEstimates = RebuildEstimates()

        End Sub

        Public Function GetLastSolution() As InitialEstimates

            ' the last solution lives only in memory; a column loaded from a file rebuilds it from the saved profiles
            If LastSolution Is Nothing Then LastSolution = SolutionFromProfiles()

            Return LastSolution

        End Function

        ''' <summary>The stage temperatures, flows and compositions of the last solve (the profiles saved with the
        ''' file), as estimates. Nothing when there are no profiles or they do not fit the stages and compounds.</summary>
        Private Function SolutionFromProfiles() As InitialEstimates

            Dim n = Stages.Count
            If n = 0 OrElse Tf Is Nothing OrElse Vf Is Nothing OrElse Lf Is Nothing OrElse LSSf Is Nothing Then Return Nothing
            If xf Is Nothing OrElse yf Is Nothing Then Return Nothing
            If Tf.Length <> n OrElse Vf.Length <> n OrElse Lf.Length <> n OrElse LSSf.Length = 0 Then Return Nothing
            If xf.Count <> n OrElse yf.Count <> n Then Return Nothing
            If Not (Vf.IsValid And Lf.IsValid And LSSf.IsValid And Tf.IsValid) Then Return Nothing

            Dim sol = RebuildEstimates()
            If sol.StageTemps.Count <> n Then Return Nothing
            sol.VaporProductFlowRate = Vf(0)
            sol.DistillateFlowRate = LSSf(0)
            sol.BottomsFlowRate = Lf(0)
            For i = 0 To n - 1
                Dim x = TryCast(xf(i), Double()), y = TryCast(yf(i), Double())
                If x Is Nothing OrElse y Is Nothing OrElse x.Length <> sol.LiqCompositions(i).Count OrElse y.Length <> sol.VapCompositions(i).Count Then Return Nothing
                sol.StageTemps(i).Value = Tf(i)
                sol.VapMolarFlows(i).Value = Vf(i)
                sol.LiqMolarFlows(i).Value = Lf(i)
                Dim j = 0
                For Each par As Parameter In sol.LiqCompositions(i).Values
                    par.Value = x(j)
                    j += 1
                Next
                j = 0
                For Each par As Parameter In sol.VapCompositions(i).Values
                    par.Value = y(j)
                    j += 1
                Next
            Next
            Return sol

        End Function

        Public Sub SetInitialEstimates(ie As InitialEstimates)

            InitialEstimates = New InitialEstimates()
            InitialEstimates.LoadData(ie.SaveData())

        End Sub

        Public Sub ResetInitialEstimates()

            InitialEstimates = New InitialEstimates()

        End Sub

        Public Sub SetInitialTemperatureEstimates(values As Double())

            If values.Count <> NumberOfStages Then Throw New Exception(L10n.T("value vector needs to have {0} elements", NumberOfStages))

            UseTemperatureEstimates = True
            InitialEstimates.StageTemps.Clear()
            For Each v In values
                InitialEstimates.StageTemps.Add(New Parameter() With {.Value = v, .ParamType = Parameter.ParameterType.Fixed})
            Next

        End Sub

        Public Sub SetInitialLiquidMolarFlowEstimates(values As Double())

            If values.Count <> NumberOfStages Then Throw New Exception(L10n.T("value vector needs to have {0} elements", NumberOfStages))

            UseLiquidFlowEstimates = True
            InitialEstimates.LiqMolarFlows.Clear()
            For Each v In values
                InitialEstimates.LiqMolarFlows.Add(New Parameter() With {.Value = v, .ParamType = Parameter.ParameterType.Fixed})
            Next

        End Sub

        Public Sub SetInitialVaporMolarFlowEstimates(values As Double())

            If values.Count <> NumberOfStages Then Throw New Exception(L10n.T("value vector needs to have {0} elements", NumberOfStages))

            UseVaporFlowEstimates = True
            InitialEstimates.VapMolarFlows.Clear()
            For Each v In values
                InitialEstimates.VapMolarFlows.Add(New Parameter() With {.Value = v, .ParamType = Parameter.ParameterType.Fixed})
            Next

        End Sub

        Public Sub SetInitialMolarCompositionEstimates(liqmolarfracs As Double()(), vapmolarfracs As Double()())

            If liqmolarfracs.Count <> NumberOfStages Then Throw New Exception(L10n.T("liquid molar fraction value vectors needs to have {0} elements", NumberOfStages))
            If liqmolarfracs(0).Count <> FlowSheet.SelectedCompounds.Count Then Throw New Exception(L10n.T("liquid composition vectors needs to have {0} elements", FlowSheet.SelectedCompounds.Count))
            If vapmolarfracs.Count <> NumberOfStages Then Throw New Exception(L10n.T("vapor molar fraction value vectors needs to have {0} elements", NumberOfStages))
            If vapmolarfracs(0).Count <> FlowSheet.SelectedCompounds.Count Then Throw New Exception(L10n.T("vapor composition vectors needs to have {0} elements", FlowSheet.SelectedCompounds.Count))

            UseCompositionEstimates = True
            For i = 0 To liqmolarfracs.Count - 1
                Dim d As New Dictionary(Of String, Parameter)
                Dim j = 0
                For Each cp As BaseClasses.ConstantProperties In FlowSheet.SelectedCompounds.Values
                    d.Add(cp.Name, New Parameter With {.Value = liqmolarfracs(i)(j)})
                    j += 1
                Next
                InitialEstimates.LiqCompositions.Add(d)
                Dim d2 As New Dictionary(Of String, Parameter)
                j = 0
                For Each cp As BaseClasses.ConstantProperties In FlowSheet.SelectedCompounds.Values
                    d2.Add(cp.Name, New Parameter With {.Value = vapmolarfracs(i)(j)})
                    j += 1
                Next
                InitialEstimates.VapCompositions.Add(d2)
            Next

        End Sub

        Public Function RebuildEstimates() As InitialEstimates

            Dim iest As New InitialEstimates

            Dim i As Integer
            For i = 0 To Me.NumberOfStages - 1
                iest.LiqMolarFlows.Add(New Parameter())
                iest.VapMolarFlows.Add(New Parameter())
                iest.StageTemps.Add(New Parameter())
                Dim d As New Dictionary(Of String, Parameter)
                For Each cp As BaseClasses.ConstantProperties In Me.FlowSheet.SelectedCompounds.Values
                    d.Add(cp.Name, New Parameter)
                Next
                iest.LiqCompositions.Add(d)
                Dim d2 As New Dictionary(Of String, Parameter)
                For Each cp As BaseClasses.ConstantProperties In Me.FlowSheet.SelectedCompounds.Values
                    d2.Add(cp.Name, New Parameter)
                Next
                iest.VapCompositions.Add(d2)
            Next

            Return iest

        End Function

        Public Property ColumnType As ColType
            Get
                Return _type
            End Get
            Set(ByVal value As ColType)
                _type = value
            End Set
        End Property

        Public Enum condtype
            Total_Condenser = 0
            Partial_Condenser = 1
            Full_Reflux = 2
        End Enum

        Public ReadOnly Property MaterialStreams As System.Collections.Generic.Dictionary(Of String, StreamInformation)
            Get
                Return _conn_ms
            End Get
        End Property

        Public ReadOnly Property EnergyStreams As System.Collections.Generic.Dictionary(Of String, StreamInformation)
            Get
                Return _conn_es
            End Get
        End Property

        ''' <summary>
        ''' Brings the stream information dictionaries in line with what is actually attached to
        ''' the graphic object: adds an entry for every newly connected stream, with the behavior
        ''' its connector implies, and drops the entries whose stream is gone.
        ''' </summary>
        Public Sub SyncConnectedStreams()

            Dim istrs = GraphicObject.InputConnectors.Where(Function(x) x.IsAttached AndAlso x.ConnectorName.Contains("Feed")).Select(Function(x2) x2.AttachedConnector.AttachedFrom.Name).ToList
            Dim ostrs = GraphicObject.OutputConnectors.Where(Function(x) x.IsAttached AndAlso x.ConnectorName.Contains("Side")).Select(Function(x2) x2.AttachedConnector.AttachedTo.Name).ToList
            Dim dist = GraphicObject.OutputConnectors.Where(Function(x) x.IsAttached AndAlso (x.ConnectorName.Contains("Distillate") Or x.ConnectorName.Contains("Top"))).Select(Function(x2) x2.AttachedConnector.AttachedTo.Name).ToList
            Dim ov = GraphicObject.OutputConnectors.Where(Function(x) x.IsAttached AndAlso x.ConnectorName.Contains("Overhead")).Select(Function(x2) x2.AttachedConnector.AttachedTo.Name).ToList
            Dim bottoms = GraphicObject.OutputConnectors.Where(Function(x) x.IsAttached AndAlso x.ConnectorName.Contains("Bottoms")).Select(Function(x2) x2.AttachedConnector.AttachedTo.Name).ToList
            Dim rduty = GraphicObject.InputConnectors.Where(Function(x) x.IsAttached AndAlso x.ConnectorName.Contains("Reboiler")).Select(Function(x2) x2.AttachedConnector.AttachedFrom.Name).ToList
            Dim cduty = GraphicObject.OutputConnectors.Where(Function(x) x.IsAttached AndAlso x.ConnectorName.Contains("Condenser")).Select(Function(x2) x2.AttachedConnector.AttachedTo.Name).ToList

            For Each id In istrs
                If MaterialStreams.Values.Where(Function(x) x.StreamID = id).Count = 0 Then
                    MaterialStreams.Add(id, New StreamInformation With
                        {.StreamID = id, .ID = id,
                         .StreamType = StreamInformation.Type.Material,
                         .StreamBehavior = StreamInformation.Behavior.Feed})
                End If
            Next

            For Each id In ostrs
                If MaterialStreams.Values.Where(Function(x) x.StreamID = id).Count = 0 Then
                    MaterialStreams.Add(id, New StreamInformation With
                        {.StreamID = id, .ID = id,
                         .StreamType = StreamInformation.Type.Material,
                         .StreamBehavior = StreamInformation.Behavior.Sidedraw})
                End If
            Next

            For Each id In ov
                If MaterialStreams.Values.Where(Function(x) x.StreamID = id).Count = 0 Then
                    MaterialStreams.Add(id, New StreamInformation With
                        {.StreamID = id, .ID = id,
                         .StreamType = StreamInformation.Type.Material,
                         .StreamBehavior = StreamInformation.Behavior.OverheadVapor})
                End If
            Next

            For Each id In dist
                If MaterialStreams.Values.Where(Function(x) x.StreamID = id).Count = 0 Then
                    If TypeOf Me Is DistillationColumn Then
                        MaterialStreams.Add(id, New StreamInformation With
                            {.StreamID = id, .ID = id,
                             .StreamType = StreamInformation.Type.Material,
                             .StreamBehavior = StreamInformation.Behavior.Distillate})
                    ElseIf TypeOf Me Is AbsorptionColumn Then
                        MaterialStreams.Add(id, New StreamInformation With
                            {.StreamID = id, .ID = id,
                             .StreamType = StreamInformation.Type.Material,
                             .StreamBehavior = StreamInformation.Behavior.OverheadVapor})
                    End If
                End If
            Next

            For Each id In bottoms
                If MaterialStreams.Values.Where(Function(x) x.StreamID = id).Count = 0 Then
                    MaterialStreams.Add(id, New StreamInformation With
                        {.StreamID = id, .ID = id,
                         .StreamType = StreamInformation.Type.Material,
                         .StreamBehavior = StreamInformation.Behavior.BottomsLiquid})
                End If
            Next

            Dim remove As New List(Of String)
            For Each si In MaterialStreams
                If Not istrs.Contains(si.Value.StreamID) AndAlso
                   Not ov.Contains(si.Value.StreamID) AndAlso
                   Not ostrs.Contains(si.Value.StreamID) AndAlso
                   Not dist.Contains(si.Value.StreamID) AndAlso
                   Not bottoms.Contains(si.Value.StreamID) Then
                    If si.Value.ID <> "" Then remove.Add(si.Value.ID) Else remove.Add(si.Key)
                End If
                If Not GetFlowsheet().SimulationObjects.ContainsKey(si.Value.StreamID) Then
                    If si.Value.ID <> "" Then remove.Add(si.Value.ID) Else remove.Add(si.Key)
                End If
            Next
            For Each id In remove
                If MaterialStreams.ContainsKey(id) Then MaterialStreams.Remove(id)
            Next

            For Each id In cduty
                If EnergyStreams.Values.Where(Function(x) x.StreamID = id).Count = 0 Then
                    EnergyStreams.Add(id, New StreamInformation With
                        {.StreamID = id, .ID = id,
                         .StreamType = StreamInformation.Type.Energy,
                         .StreamBehavior = StreamInformation.Behavior.Distillate})
                End If
            Next

            For Each id In rduty
                If EnergyStreams.Values.Where(Function(x) x.StreamID = id).Count = 0 Then
                    EnergyStreams.Add(id, New StreamInformation With
                        {.StreamID = id, .ID = id,
                         .StreamType = StreamInformation.Type.Energy,
                         .StreamBehavior = StreamInformation.Behavior.BottomsLiquid})
                End If
            Next

            Dim remove2 As New List(Of String)
            For Each si In EnergyStreams
                If Not rduty.Contains(si.Value.StreamID) AndAlso Not cduty.Contains(si.Value.StreamID) Then
                    If si.Value.ID <> "" Then remove2.Add(si.Value.ID) Else remove2.Add(si.Key)
                End If
                If Not GetFlowsheet().SimulationObjects.ContainsKey(si.Value.StreamID) Then
                    If si.Value.ID <> "" Then remove2.Add(si.Value.ID) Else remove2.Add(si.Key)
                End If
            Next
            For Each id In remove2
                If EnergyStreams.ContainsKey(id) Then EnergyStreams.Remove(id)
            Next

        End Sub

        Public Property MaxIterations As Integer
            Get
                Return _maxiterations
            End Get
            Set(ByVal value As Integer)
                _maxiterations = value
            End Set
        End Property

        Public Property InternalLoopTolerance As Double
            Get
                Return _ilooptolerance
            End Get
            Set(ByVal value As Double)
                _ilooptolerance = value
            End Set
        End Property

        Public Property ExternalLoopTolerance As Double
            Get
                Return _elooptolerance
            End Get
            Set(ByVal value As Double)
                _elooptolerance = value
            End Set
        End Property

        Public Property VaporFlowRateUnit As String
            Get
                If _vrateunit Is Nothing And Not FlowSheet Is Nothing Then
                    _vrateunit = FlowSheet.FlowsheetOptions.SelectedUnitSystem.molarflow
                End If
                Return _vrateunit
            End Get
            Set(ByVal value As String)
                _vrateunit = value
            End Set
        End Property

        Public ReadOnly Property Specs As Collections.Generic.Dictionary(Of String, Auxiliary.SepOps.ColumnSpec)
            Get
                If m_specs Is Nothing Then
                    m_specs = New Collections.Generic.Dictionary(Of String, Auxiliary.SepOps.ColumnSpec)
                End If
                If Not m_specs.ContainsKey("C") Then
                    m_specs.Add("C", New ColumnSpec)
                    With m_specs("C")
                        .SType = ColumnSpec.SpecType.Stream_Ratio
                        .SpecUnit = ""
                        .SpecValue = Me.RefluxRatio
                    End With
                End If
                If Not m_specs.ContainsKey("R") Then
                    m_specs.Add("R", New ColumnSpec)
                    With m_specs("R")
                        .SType = ColumnSpec.SpecType.Product_Molar_Flow_Rate
                        .SpecUnit = "mol/s"
                        .SpecValue = Me.DistillateFlowRate
                        .StageNumber = -1
                    End With
                End If
                Return m_specs
            End Get
        End Property

        Public Property VaporFlowRate As Double
            Get
                Return _vrate
            End Get
            Set(ByVal value As Double)
                _vrate = value
            End Set
        End Property

        Public Property DistillateFlowRate As Double
            Get
                Return _drate
            End Get
            Set(ByVal value As Double)
                _drate = value
            End Set
        End Property

        Public Property CondenserDeltaP As Double
            Get
                Return _conddp
            End Get
            Set(ByVal value As Double)
                _conddp = value
            End Set
        End Property

        Public Property ReboilerDuty As Double
            Get
                Return _rebd
            End Get
            Set(ByVal value As Double)
                _rebd = value
            End Set
        End Property

        Public Property CondenserDuty As Double
            Get
                Return _condd
            End Get
            Set(ByVal value As Double)
                _condd = value
            End Set
        End Property

        Public Property RefluxRatio As Double
            Get
                Return _rr
            End Get
            Set(ByVal value As Double)
                _rr = value
            End Set
        End Property

        Public Property NumberOfStages As Integer
            Get
                Return _nst
            End Get
            Set(ByVal value As Integer)
                _nst = value
            End Set
        End Property

        Public ReadOnly Property Stages As System.Collections.Generic.List(Of Auxiliary.SepOps.Stage)
            Get
                Return _st
            End Get
        End Property

        Public Function StageIndex(ByVal name As String) As Integer
            Dim i As Integer = 0
            For Each st As Stage In Me.Stages
                If st.ID = name Or st.Name = name Then Return i
                i = i + 1
            Next
            Return i
        End Function

        Private Function TranslatedOr(key As String, fallback As String) As String
            If FlowSheet Is Nothing Then Return fallback
            Dim t = FlowSheet.GetTranslatedString(key)
            If String.IsNullOrWhiteSpace(t) OrElse t = key Then Return fallback
            Return t
        End Function

        ''' <summary>The name a stage at this position gets when nobody typed one: Stage1 to StageN counted from the top,
        ''' the condenser being stage 1 and the reboiler stage N, each with its role in parentheses.</summary>
        ''' <summary>The zero-based index of the stage named as the editor shows it: "Stage10", "Stage1 (Condenser)"
        ''' or a name the user typed.</summary>
        Public Function StageIndexOf(stageName As String) As Integer
            Dim key = If(stageName, "").Trim()
            For i = 0 To Stages.Count - 1
                Dim n = If(Stages(i).Name, "")
                If n.Equals(key, StringComparison.OrdinalIgnoreCase) OrElse n.StartsWith(key & " (", StringComparison.OrdinalIgnoreCase) Then Return i
            Next
            Throw New ArgumentException(L10n.T("The column doesn't have a stage named '{0}'. Its stages are Stage1 to Stage{1}.", stageName, Stages.Count))
        End Function

        Public Function StageNameFor(index As Integer, count As Integer) As String
            Dim n = "Stage" & (index + 1)
            If ColumnType = ColType.DistillationColumn Then
                Dim dc = TryCast(Me, DistillationColumn)
                Dim noCondenser = dc IsNot Nothing AndAlso dc.ReboiledAbsorber
                Dim noReboiler = dc IsNot Nothing AndAlso dc.RefluxedAbsorber
                If index = 0 AndAlso Not noCondenser Then Return n & " (" & TranslatedOr("DCCondenser", "Condenser") & ")"
                If index = count - 1 AndAlso Not noReboiler Then Return n & " (" & TranslatedOr("DCReboiler", "Reboiler") & ")"
            End If
            Return n
        End Function

        ''' <summary>True for a name the column generated itself (StageN with an optional role in parentheses, the legacy
        ''' condenser, reboiler, TopStage and BottomStage names, or nothing); a name typed by the user is left alone.</summary>
        Public Function IsAutomaticStageName(name As String) As Boolean
            If String.IsNullOrWhiteSpace(name) Then Return True
            Dim t = name.Trim()
            If System.Text.RegularExpressions.Regex.IsMatch(t, "^Stage\s*\d+(\s*\(.*\))?$") Then Return True
            'older files: the translated word for stage, an underscore or a space and the number (Estágio_1, Stage_1, Etapa 3)
            If System.Text.RegularExpressions.Regex.IsMatch(t, "^[^\s\d_]+_\d+$") Then Return True
            If System.Text.RegularExpressions.Regex.IsMatch(t, "^(Estágio|Estagio|Etapa|Stufe|Étape|Etape|Stadio|Ступень|Тарелка|段|阶段)\s*\d+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) Then Return True
            If LegacyEndStageNames().Contains(t) Then Return True
            Return False
        End Function

        ''' <summary>The condenser and reboiler names older files carry, in every language DWSIM has spoken, plus the
        ''' absorber's TopStage and BottomStage.</summary>
        Private Function LegacyEndStageNames() As HashSet(Of String)
            Dim names As New HashSet(Of String) From {"TopStage", "BottomStage", "Condenser", "Reboiler", "Condensador", "Refervedor", "Rehervidor",
                                                      "Kondensator", "Verdampfer", "Aufkocher", "Condensateur", "Rebouilleur", "Condensatore", "Ribollitore",
                                                      "冷凝器", "再沸器", "Конденсатор", "Ребойлер", "Кипятильник"}
            names.Add(TranslatedOr("DCCondenser", "Condenser"))
            names.Add(TranslatedOr("DCReboiler", "Reboiler"))
            If FlowSheet IsNot Nothing Then
                For Each locale In {"en", "pt-BR", "es", "de", "fr", "it", "zh-CN", "ru", "ja", "nl"}
                    Try
                        Dim c = FlowSheet.GetTranslatedString("DCCondenser", locale)
                        Dim r = FlowSheet.GetTranslatedString("DCReboiler", locale)
                        If Not String.IsNullOrWhiteSpace(c) Then names.Add(c)
                        If Not String.IsNullOrWhiteSpace(r) Then names.Add(r)
                    Catch ex As Exception
                    End Try
                Next
            End If
            Return names
        End Function

        ''' <summary>Gives every stage carrying an automatic name the name of its current position, so the numbering runs
        ''' 1 to N from the top after stages were added, removed or moved. Call ResolveStageReferences first when a
        ''' stream may still be attached to a stage by name.</summary>
        Public Sub RefreshStageNames()
            For i = 0 To Stages.Count - 1
                If IsAutomaticStageName(Stages(i).Name) Then Stages(i).Name = StageNameFor(i, Stages.Count)
            Next
        End Sub

        ''' <summary>Re-keys every stream attached to a stage by its name (older files, scripts) to the stage ID, so
        ''' renaming or renumbering the stages never moves a feed, a draw or a duty.</summary>
        Public Sub ResolveStageReferences()
            Dim ids As New HashSet(Of String)(Stages.Select(Function(st) st.ID))
            Dim infos As New List(Of StreamInformation)
            infos.AddRange(MaterialStreams.Values)
            infos.AddRange(EnergyStreams.Values)
            For Each si In infos
                'the condenser and reboiler duties belong to the end stages whatever their reference says
                If si.StreamType = StreamInformation.Type.Energy AndAlso Stages.Count > 0 Then
                    If si.StreamBehavior = StreamInformation.Behavior.Distillate Then
                        si.AssociatedStage = Stages(0).ID
                        Continue For
                    ElseIf si.StreamBehavior = StreamInformation.Behavior.BottomsLiquid Then
                        si.AssociatedStage = Stages(Stages.Count - 1).ID
                        Continue For
                    End If
                End If
                'products of older files carry an empty value or a bare "0": the stream behaviour places them
                If String.IsNullOrWhiteSpace(si.AssociatedStage) OrElse ids.Contains(si.AssociatedStage) Then Continue For
                Dim byName = Stages.FirstOrDefault(Function(st) st.Name = si.AssociatedStage)
                If byName IsNot Nothing Then si.AssociatedStage = byName.ID
            Next
        End Sub

        ''' <summary>The IDs of the stages a stream, a draw or a duty is attached to.</summary>
        Public Function ReferencedStageIDs() As HashSet(Of String)
            ResolveStageReferences()
            Dim refs As New HashSet(Of String)
            For Each si In MaterialStreams.Values
                If si.AssociatedStage IsNot Nothing Then refs.Add(si.AssociatedStage)
            Next
            For Each si In EnergyStreams.Values
                If si.AssociatedStage IsNot Nothing Then refs.Add(si.AssociatedStage)
            Next
            Return refs
        End Function

        Public Property AutoUpdateInitialEstimates As Boolean
            Get
                Return _autoupdie
            End Get
            Set(ByVal value As Boolean)
                _autoupdie = value
            End Set
        End Property

        Public Property UseTemperatureEstimates As Boolean
            Get
                Return _use_ie
            End Get
            Set(ByVal value As Boolean)
                _use_ie = value
            End Set
        End Property

        Public Property UseVaporFlowEstimates As Boolean
            Get
                Return _use_ie1
            End Get
            Set(ByVal value As Boolean)
                _use_ie1 = value
            End Set
        End Property

        Public Property UseLiquidFlowEstimates As Boolean
            Get
                Return _use_ie3
            End Get
            Set(ByVal value As Boolean)
                _use_ie3 = value
            End Set
        End Property

        Public Property UseCompositionEstimates As Boolean
            Get
                Return _use_ie2
            End Get
            Set(ByVal value As Boolean)
                _use_ie2 = value
            End Set
        End Property

        Public Property InitialEstimates As InitialEstimates
            Get
                Return _ie
            End Get
            Set(ByVal value As InitialEstimates)
                _ie = value
            End Set
        End Property

        Private Property LastSolution As InitialEstimates

        Public Property UseBroydenAcceleration As Boolean = True

        Public Sub CheckConnPos()

            Dim idx As Integer
            For Each strinfo As StreamInformation In Me.MaterialStreams.Values
                Try
                    Select Case strinfo.StreamBehavior
                        Case StreamInformation.Behavior.Feed
                            idx = FlowSheet.GraphicObjects(strinfo.StreamID).OutputConnectors(0).AttachedConnector.AttachedToConnectorIndex
                            If Me.GraphicObject.FlippedH Then
                                Me.GraphicObject.InputConnectors(idx).Position = New Point.Point(Me.GraphicObject.X + Me.GraphicObject.Width, Me.GraphicObject.Y + Me.StageIndex(strinfo.AssociatedStage) / Me.NumberOfStages * Me.GraphicObject.Height)
                            Else
                                Me.GraphicObject.InputConnectors(idx).Position = New Point.Point(Me.GraphicObject.X, Me.GraphicObject.Y + Me.StageIndex(strinfo.AssociatedStage) / Me.NumberOfStages * Me.GraphicObject.Height)
                            End If
                        Case StreamInformation.Behavior.Distillate
                            idx = FlowSheet.GraphicObjects(strinfo.StreamID).InputConnectors(0).AttachedConnector.AttachedFromConnectorIndex
                            If Not Me.GraphicObject.FlippedH Then
                                Me.GraphicObject.OutputConnectors(idx).Position = New Point.Point(Me.GraphicObject.X + Me.GraphicObject.Width, Me.GraphicObject.Y + 0.3 * Me.GraphicObject.Height)
                            Else
                                Me.GraphicObject.OutputConnectors(idx).Position = New Point.Point(Me.GraphicObject.X, Me.GraphicObject.Y + 0.3 * Me.GraphicObject.Height)
                            End If
                        Case StreamInformation.Behavior.BottomsLiquid
                            idx = FlowSheet.GraphicObjects(strinfo.StreamID).InputConnectors(0).AttachedConnector.AttachedFromConnectorIndex
                            If Not Me.GraphicObject.FlippedH Then
                                Me.GraphicObject.OutputConnectors(idx).Position = New Point.Point(Me.GraphicObject.X + Me.GraphicObject.Width, Me.GraphicObject.Y + 0.98 * Me.GraphicObject.Height)
                            Else
                                Me.GraphicObject.OutputConnectors(idx).Position = New Point.Point(Me.GraphicObject.X, Me.GraphicObject.Y + 0.98 * Me.GraphicObject.Height)
                            End If
                        Case StreamInformation.Behavior.OverheadVapor
                            idx = FlowSheet.GraphicObjects(strinfo.StreamID).InputConnectors(0).AttachedConnector.AttachedFromConnectorIndex
                            If Not Me.GraphicObject.FlippedH Then
                                Me.GraphicObject.OutputConnectors(idx).Position = New Point.Point(Me.GraphicObject.X + Me.GraphicObject.Width, Me.GraphicObject.Y + 0.02 * Me.GraphicObject.Height)
                            Else
                                Me.GraphicObject.OutputConnectors(idx).Position = New Point.Point(Me.GraphicObject.X, Me.GraphicObject.Y + 0.02 * Me.GraphicObject.Height)
                            End If
                        Case StreamInformation.Behavior.FreeWater
                            idx = FlowSheet.GraphicObjects(strinfo.StreamID).InputConnectors(0).AttachedConnector.AttachedFromConnectorIndex
                            If Not Me.GraphicObject.FlippedH Then
                                Me.GraphicObject.OutputConnectors(idx).Position = New Point.Point(Me.GraphicObject.X + Me.GraphicObject.Width, Me.GraphicObject.Y + 0.18 * Me.GraphicObject.Height)
                            Else
                                Me.GraphicObject.OutputConnectors(idx).Position = New Point.Point(Me.GraphicObject.X, Me.GraphicObject.Y + 0.18 * Me.GraphicObject.Height)
                            End If
                        Case StreamInformation.Behavior.Sidedraw
                            idx = FlowSheet.GraphicObjects(strinfo.StreamID).InputConnectors(0).AttachedConnector.AttachedFromConnectorIndex
                            If Me.GraphicObject.FlippedH Then
                                Me.GraphicObject.OutputConnectors(idx).Position = New Point.Point(Me.GraphicObject.X, Me.GraphicObject.Y + Me.StageIndex(strinfo.AssociatedStage) / Me.NumberOfStages * Me.GraphicObject.Height)
                            Else
                                Me.GraphicObject.OutputConnectors(idx).Position = New Point.Point(Me.GraphicObject.X + Me.GraphicObject.Width, Me.GraphicObject.Y + Me.StageIndex(strinfo.AssociatedStage) / Me.NumberOfStages * Me.GraphicObject.Height)
                            End If
                    End Select
                Catch ex As Exception
                    strinfo.StreamID = ""
                End Try
            Next

            For Each strinfo As StreamInformation In Me.EnergyStreams.Values
                Try
                    Select Case strinfo.StreamBehavior
                        Case StreamInformation.Behavior.Distillate
                            idx = FlowSheet.GraphicObjects(strinfo.StreamID).InputConnectors(0).AttachedConnector.AttachedFromConnectorIndex
                            If Me.GraphicObject.FlippedH Then
                                Me.GraphicObject.OutputConnectors(idx).Position = New Point.Point(Me.GraphicObject.X, Me.GraphicObject.Y + 0.08 * Me.GraphicObject.Height)
                            Else
                                Me.GraphicObject.OutputConnectors(idx).Position = New Point.Point(Me.GraphicObject.X + Me.GraphicObject.Width, Me.GraphicObject.Y + 0.08 * Me.GraphicObject.Height)
                            End If
                        Case StreamInformation.Behavior.BottomsLiquid
                            idx = FlowSheet.GraphicObjects(strinfo.StreamID).OutputConnectors(0).AttachedConnector.AttachedToConnectorIndex
                            If Me.GraphicObject.FlippedH Then
                                Me.GraphicObject.OutputConnectors(idx).Position = New Point.Point(Me.GraphicObject.X, Me.GraphicObject.Y + 0.825 * Me.GraphicObject.Height)
                            Else
                                Me.GraphicObject.OutputConnectors(idx).Position = New Point.Point(Me.GraphicObject.X + Me.GraphicObject.Width, Me.GraphicObject.Y + 0.825 * Me.GraphicObject.Height)
                            End If
                        Case StreamInformation.Behavior.InterExchanger
                            idx = FlowSheet.GraphicObjects(strinfo.StreamID).InputConnectors(0).AttachedConnector.AttachedFromConnectorIndex
                            If Me.GraphicObject.FlippedH Then
                                Me.GraphicObject.OutputConnectors(idx).Position = New Point.Point(Me.GraphicObject.X, Me.GraphicObject.Y + Me.StageIndex(strinfo.AssociatedStage) / Me.NumberOfStages * Me.GraphicObject.Height)
                            Else
                                Me.GraphicObject.OutputConnectors(idx).Position = New Point.Point(Me.GraphicObject.X + Me.GraphicObject.Width, Me.GraphicObject.Y + Me.StageIndex(strinfo.AssociatedStage) / Me.NumberOfStages * Me.GraphicObject.Height)
                            End If
                    End Select
                Catch ex As Exception
                    strinfo.StreamID = ""
                End Try
            Next

            Dim i As Integer = 0
            Dim obj1(Me.GraphicObject.InputConnectors.Count), obj2(Me.GraphicObject.InputConnectors.Count) As Double
            Dim obj3(Me.GraphicObject.OutputConnectors.Count), obj4(Me.GraphicObject.OutputConnectors.Count) As Double
            For Each ic As IConnectionPoint In Me.GraphicObject.InputConnectors
                obj1(i) = -Me.GraphicObject.X + ic.Position.X
                obj2(i) = -Me.GraphicObject.Y + ic.Position.Y
                i = i + 1
            Next
            i = 0
            For Each oc As IConnectionPoint In Me.GraphicObject.OutputConnectors
                obj3(i) = -Me.GraphicObject.X + oc.Position.X
                obj4(i) = -Me.GraphicObject.Y + oc.Position.Y
                i = i + 1
            Next
            Me.GraphicObject.AdditionalInfo = New Object() {obj1, obj2, obj3, obj4}

        End Sub

        Public T0 As Double() = New Double() {}
        Public Tf As Double() = New Double() {}
        Public V0 As Double() = New Double() {}
        Public Vf As Double() = New Double() {}
        Public L0 As Double() = New Double() {}
        Public Lf As Double() = New Double() {}
        Public LSS0 As Double() = New Double() {}
        Public LSSf As Double() = New Double() {}

        ''' <summary>Free water decanted from the condenser in the last solution, mol/s.</summary>
        Public FreeWaterFlow As Double = 0.0
        Public VSS0 As Double() = New Double() {}
        Public VSSf As Double() = New Double() {}
        Public P0 As Double() = New Double() {}
        Public x0, xf, y0, yf, K0, Kf As New ArrayList
        Public ic, ec As Integer
        Public compids As New ArrayList

        Public Overridable Sub SetColumnSolver(colsolver As ColumnSolver)

            Solver = colsolver

        End Sub

        ''' <summary>Sets compound <paramref name="ci"/> of an end composition estimate to <paramref name="x"/> and scales the
        ''' others to share the rest (by the feed when the estimate held none of them).</summary>
        Private Shared Sub SetEndFraction(v As Double(), ci As Integer, x As Double, zfeed As Double())
            Dim others = 0.0
            For k = 0 To v.Length - 1
                If k <> ci Then others += v(k)
            Next
            If others <= 0.0 Then
                For k = 0 To v.Length - 1
                    If k <> ci Then v(k) = zfeed(k) : others += zfeed(k)
                Next
            End If
            For k = 0 To v.Length - 1
                If k = ci Then
                    v(k) = x
                ElseIf others > 0.0 Then
                    v(k) = v(k) / others * (1.0 - x)
                End If
            Next
        End Sub

        'Flash liquid labels do not encode column flow directions. For generated
        'compositions, match the pair to the two boundary feeds: phase 1 descends
        'from the top and phase 2 rises from the bottom. This is an initial-guess
        'choice only; the nonlinear column equations remain unchanged.
        Private Shared Sub OrientExtractorTrialToFeeds(topFeed As Double(), bottomFeed As Double(),
                                                        ByRef flow1 As Double, ByRef flow2 As Double,
                                                        ByRef composition1 As Double(), ByRef composition2 As Double())
            If flow1 <= 0.0 OrElse flow2 <= 0.0 Then Return
            Dim directDistance, swappedDistance As Double
            For component As Integer = 0 To topFeed.Length - 1
                directDistance += (composition1(component) - topFeed(component)) ^ 2 +
                                  (composition2(component) - bottomFeed(component)) ^ 2
                swappedDistance += (composition2(component) - topFeed(component)) ^ 2 +
                                   (composition1(component) - bottomFeed(component)) ^ 2
            Next
            If (Double.IsNaN(directDistance) OrElse Double.IsInfinity(directDistance)) OrElse (Double.IsNaN(swappedDistance) OrElse Double.IsInfinity(swappedDistance)) OrElse
                swappedDistance >= directDistance Then Return
            Dim savedFlow = flow1
            flow1 = flow2
            flow2 = savedFlow
            Dim savedComposition = composition1
            composition1 = composition2
            composition2 = savedComposition
        End Sub

        ''' <summary>
        ''' Adds a feed to its stage: the stage's feed flow is the sum of the feeds on it, and its composition, molar
        ''' enthalpy and temperature their flow-weighted means (two feeds on one stage both reach the column).
        ''' </summary>
        Private Shared Sub MixFeedIntoStage(stream As MaterialStream, si As Integer, F As Double(), HF As Double(), FT As Double(),
                                            fc As Double()(), z As Double()(), sumcf As Double())
            Dim f0 As Double = F(si)
            Dim fs As Double = stream.Phases(0).Properties.molarflow.GetValueOrDefault
            Dim hs As Double = stream.Phases(0).Properties.enthalpy.GetValueOrDefault * stream.Phases(0).Properties.molecularWeight.GetValueOrDefault
            Dim ts As Double = stream.Phases(0).Properties.temperature.GetValueOrDefault
            Dim ft0 As Double = f0 + fs
            Dim w0 As Double = If(ft0 > 0.0, f0 / ft0, 0.0), ws As Double = If(ft0 > 0.0, fs / ft0, 1.0)
            F(si) = ft0
            HF(si) = w0 * HF(si) + ws * hs
            FT(si) = w0 * FT(si) + ws * ts
            Dim j As Integer = 0
            For Each comp As Thermodynamics.BaseClasses.Compound In stream.Phases(0).Compounds.Values
                Dim xs As Double = comp.MoleFraction.GetValueOrDefault
                fc(si)(j) = w0 * fc(si)(j) + ws * xs
                z(si)(j) = fc(si)(j)
                sumcf(j) += xs * fs
                j += 1
            Next
        End Sub

        Public Overridable Function GetSolverInputData(Optional ByVal ignoreuserestimates As Boolean = False,
                                                       Optional ByVal splitFeedByVolatility As Boolean = False) As ColumnSolverInputData

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj, "", "Calculate", If(GraphicObject IsNot Nothing, GraphicObject.Tag, "Temporary Object") & " (" & GetDisplayName() & ")", GetDisplayName() & " Calculation Routine", True)

            IObj?.SetCurrent()

            IObj?.Paragraphs.Add("For any stage in a countercurrent cascade, assume (1) phase equilibrium is achieved at each stage, (2) no chemical reactions occur, and (3) entrainment of liquid drops in vapor and occlusion of vapor bubbles in liquid are negligible. Figure 1 represents such a stage for the vapor-liquid case, where the stages are numbered down from the top. The same representation applies to liquid-liquid extraction if the higher-density liquid phases are represented by liquid streams and the lower-density liquid phases are represented by vapor streams.")

            IObj?.Paragraphs.Add(InspectorItem.GetImageHTML("image1.jpg"))

            IObj?.Paragraphs.Add("Entering stage j is a single- or two-phase feed of molar flow rate Fj, with overall composition in mole fractions zi,j of component i, temperature TFj , pressure PFj , and corresponding overall molar enthalpy hFj.")

            IObj?.Paragraphs.Add("Also entering stage j is interstage liquid from stage j-1 above, if any, of molar flow rate Lj-1, with composition in mole fractions xij-1, enthalpy hLj-1, temperature Tj-1, and pressure Pj-1, which is equal to or less than the pressure of stage j. Pressure of liquid from stage j-1 is increased adiabatically by hydrostatic head change across head L.")

            IObj?.Paragraphs.Add("Similarly, from stage j+1 below, interstage vapor of molar flow rate V+1, with composition in mole fractions yij+1, enthalpy hV+1, temperature Tj+1, and pressure Pj+1 enters stage j.")

            IObj?.Paragraphs.Add("Leaving stage j is vapor of intensive properties yij, hVj, Tj, and Pj. This stream can be divided into a vapor sidestream of molar flow rate Wj and an interstage stream of molar flow rate Vj to be sent to stage j-1 or, if j=1, to leave as a product. Also leaving stage j is liquid of intensive properties xij, hLj, Tj, and Pj, in equilibrium with vapor (Vj+Wj). This liquid is divided into a sidestream of molar flow rate Uj and an interstage stream of molar flow rate Lj to be sent to stage j+1 or, if j=N, to leave as a product.")

            IObj?.Paragraphs.Add("Associated with each general stage are the following indexed equations expressed in terms of the variable set in Figure 1. However, variables other than those shown in Figure 1 can be used, e.g. component flow rates can replace mole fractions, and sidestream flow rates can be expressed as fractions of interstage flow rates. The equations are referred to as MESH equations, after Wang and Henke.")

            IObj?.Paragraphs.Add("M equations - Material balance for each component (C equations for each stage).")

            IObj?.Paragraphs.Add("<m>M_{i,j}=L_{j-1}x_{i,j-1}+V_{j+1}y_{i,j+1}+F_jz_{i,j}-(L_j+U_j)x_{i,j}-(V_j+W_j)y_{i,j}</m>")

            IObj?.Paragraphs.Add("E equations - phase-Equilibrium relation for each component (C equations for each stage),")

            IObj?.Paragraphs.Add("<m>E_{i,j}=y_{i,j}-K_{i,j}x_{i,j}=0</m>")

            IObj?.Paragraphs.Add("where <mi>K_{i,j}</mi> is the phase-equilibrium ratio or K-value.")

            IObj?.Paragraphs.Add("S equations - mole-fraction Summations (one for each stage),")

            IObj?.Paragraphs.Add("<m>(S_y)_j=\sum\limits_{i=1}^{C}{y_{i,j}}-1=0</m>")

            IObj?.Paragraphs.Add("<m>(S_x)_j=\sum\limits_{i=1}^{C}{x_{i,j}} -1=0</m>")

            IObj?.Paragraphs.Add("H equation - energy balance (one for each stage).")

            IObj?.Paragraphs.Add("<m>H_j=L_{j-1}h_{L_{j-1}}+V_{j+1}h_{V_{j+1}}+F_jh_{F_j}-(L_j+U_j)h_{L_j}-(V_j+W_j)h_{V_j}-Q_j=0</m>")

            IObj?.Paragraphs.Add("A countercurrent cascade of N such stages is represented by N(2C+3) such equations in [N(3C+10)+1] variables. If N and all Fj, zij, TFj, PFj, Pj, Uj, Wj, and Qj are specified, the model is represented by N(2C+3) simultaneous algebraic equations in N(2C+3) unknown (output) variables comprising all xij, yij, Lj, Vj, and Tj, where the M, E, and H equations are nonlinear. If other variables are specified, corresponding substitutions are made to the list of output variables. Regardless, the result is a set containing nonlinear equations that must be solved by an iterative technique.")

            IObj?.Paragraphs.Add("<h2>Initial Estimates</h2>")

            IObj?.Paragraphs.Add("DWSIM will calculate new or use existing initial estimates and forward the values to the selected solver.")

            'Validate unitop status.

            Me.Validate()

            'Check connectors' positions

            Me.CheckConnPos()

            Dim Vn = FlowSheet.SelectedCompounds.Keys.ToList()

            'prepare variables

            Dim llextractor As Boolean = False
            Dim myabs As AbsorptionColumn = TryCast(Me, AbsorptionColumn)
            If myabs IsNot Nothing Then
                If CType(Me, AbsorptionColumn).OperationMode = AbsorptionColumn.OpMode.Absorber Then
                    llextractor = False
                Else
                    llextractor = True
                End If
            End If

            Dim pp As PropertyPackages.PropertyPackage = Me.PropertyPackage

            Dim nc, ns, maxits, i, j As Integer
            Dim firstF As Integer = -1
            Dim lastF As Integer = -1
            nc = Me.FlowSheet.SelectedCompounds.Count
            ns = Me.Stages.Count - 1
            maxits = Me.MaxIterations

            Dim tol(4) As Double
            tol(0) = Me.InternalLoopTolerance
            tol(1) = Me.ExternalLoopTolerance

            Dim F(ns), Q(ns), V(ns), L(ns), VSS(ns), LSS(ns), HF(ns), T(ns), FT(ns), P(ns), fracv(ns), eff(ns),
                distrate, rr, vaprate As Double

            Dim x(ns)() As Double, y(ns)() As Double, z(ns)() As Double, fc(ns)() As Double
            Dim idealK(ns)(), Kval(ns)(), Pvap(ns)() As Double

            For i = 0 To ns
                Array.Resize(x(i), nc)
                Array.Resize(y(i), nc)
                Array.Resize(fc(i), nc)
                Array.Resize(z(i), nc)
                Array.Resize(idealK(i), nc)
                Array.Resize(Kval(i), nc)
                Array.Resize(Pvap(i), nc)
            Next

            If Not Double.IsNaN(ColumnPressureDrop) Then
                For i = 1 To ns
                    Stages(i).P = Stages(0).P + Convert.ToDouble(i) / Convert.ToDouble(ns) * ColumnPressureDrop
                Next
            Else
                'A NaN column pressure drop is the sentinel for a custom per-stage pressure profile.
                'Files saved before the stage pressures were always initialised can carry zeroed
                'ones; repair any invalid stage pressure to the top-stage pressure so the flashes do
                'not divide by a zero pressure and blow the column up to NaN.
                For i = 1 To ns
                    If Stages(i).P <= 0.0 OrElse Double.IsNaN(Stages(i).P) Then Stages(i).P = Stages(0).P
                Next
            End If

            i = 0
            For Each st As Stage In Me.Stages
                P(i) = st.P
                i += 1
            Next

            Dim sumcf(nc - 1), sumF, zm(nc - 1), alpha(nc - 1), distVx(nc - 1), rebVx(nc - 1), distVy(nc - 1), rebVy(nc - 1) As Double

            IObj?.Paragraphs.Add("Collecting data from connected streams...")

            i = 0

            Dim stream As MaterialStream = Nothing

            For Each ms As StreamInformation In Me.MaterialStreams.Values
                Select Case ms.StreamBehavior
                    Case StreamInformation.Behavior.Feed
                        stream = FlowSheet.SimulationObjects(ms.StreamID)
                        pp.CurrentMaterialStream = stream
                        MixFeedIntoStage(stream, StageIndex(ms.AssociatedStage), F, HF, FT, fc, z, sumcf)
                        sumF += stream.Phases(0).Properties.molarflow.GetValueOrDefault
                    Case StreamInformation.Behavior.Sidedraw
                        If ms.StreamPhase = StreamInformation.Phase.V Then
                            VSS(StageIndex(ms.AssociatedStage)) = ms.FlowRate.Value
                        Else
                            LSS(StageIndex(ms.AssociatedStage)) = ms.FlowRate.Value
                        End If
                    Case StreamInformation.Behavior.InterExchanger
                        Q(StageIndex(ms.AssociatedStage)) = -DirectCast(FlowSheet.SimulationObjects(ms.StreamID), Streams.EnergyStream).EnergyFlow.GetValueOrDefault
                End Select
                i += 1
            Next

            For Each ms As StreamInformation In Me.EnergyStreams.Values
                Select Case ms.StreamBehavior
                    Case StreamInformation.Behavior.InterExchanger
                        Q(StageIndex(ms.AssociatedStage)) = -DirectCast(FlowSheet.SimulationObjects(ms.StreamID), Streams.EnergyStream).EnergyFlow.GetValueOrDefault
                End Select
                i += 1
            Next

            Dim cv As New SystemsOfUnits.Converter

            vaprate = SystemsOfUnits.Converter.ConvertToSI(Me.VaporFlowRateUnit, Me.VaporFlowRate)

            Dim sum1(ns), sum0_ As Double
            sum0_ = 0
            For i = 0 To ns
                sum1(i) = 0
                For j = 0 To i
                    sum1(i) += F(j) - LSS(j) - VSS(j)
                Next
                sum0_ += LSS(i) + VSS(i)
            Next

            'firstF/lastF are the topmost and bottom-most fed stages. Both are found
            'by scanning the stages: taking firstF from the order the feeds happen to
            'sit in MaterialStreams makes the initial liquid traffic depend on the
            'order they were connected in, which for an absorber fed liquid at the top
            'and gas at the bottom can start L off at the gas rate.
            For i = 0 To ns
                If F(i) <> 0 Then
                    firstF = i
                    Exit For
                End If
            Next

            For i = ns To 0 Step -1
                If F(i) <> 0 Then
                    lastF = i
                    Exit For
                End If
            Next

            For i = 0 To nc - 1
                zm(i) = sumcf(i) / sumF
            Next

            Dim mwf = pp.AUX_MMM(zm)

            If TypeOf Me Is DistillationColumn Then
                If DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                    rr = 3.0
                Else
                    If Me.Specs("C").SType = ColumnSpec.SpecType.Stream_Ratio Then
                        rr = Me.Specs("C").SpecValue
                    ElseIf Me.Specs("C").SType = ColumnSpec.SpecType.Component_Fraction Or
                    Me.Specs("C").SType = ColumnSpec.SpecType.Component_Recovery Then
                        rr = 10.0
                    Else
                        rr = 2.5
                    End If
                End If
            End If

            If InitialEstimates.RefluxRatio IsNot Nothing And
                UseVaporFlowEstimates And UseLiquidFlowEstimates Then
                rr = InitialEstimates.RefluxRatio
            End If

            Dim Tref = FT.Where(Function(ti) ti > 0).Average
            Dim Pref = Stages.Select(Function(s) s.P).Average

            Dim fflash As Object() = pp.FlashBase.Flash_PT(zm, Pref, Tref, pp)

            Dim Lflash = fflash(0)
            Dim Vflash = fflash(1)

            Dim Kref = fflash(9)

            Dim Vprops = pp.DW_GetConstantProperties()

            Dim hamount As Double = 0.0

            Select Case Specs("R").SType
                Case ColumnSpec.SpecType.Component_Fraction
                    Dim cname = Specs("R").ComponentID
                    Dim cvalue = Specs("R").SpecValue
                    Dim cunits = Specs("R").SpecUnit
                    Dim cindex = Vn.IndexOf(cname)
                    rebVx(cindex) = cvalue * zm(cindex) * sumF
                    hamount = cvalue * zm(cindex) * sumF
                    For i = 0 To nc - 1
                        If Kref(i) < Kref(cindex) Then
                            hamount += sumF * zm(i)
                            rebVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            rebVx(i) = 0.0
                        End If
                    Next
                    rebVx = rebVx.NormalizeY()
                Case ColumnSpec.SpecType.Component_Mass_Flow_Rate
                    Dim cname = Specs("R").ComponentID
                    Dim cvalue = Specs("R").SpecValue
                    Dim cunits = Specs("R").SpecUnit
                    Dim cindex = Vn.IndexOf(cname)
                    Dim camount = cvalue.ConvertToSI(cunits) / Vprops(cindex).Molar_Weight * 1000
                    hamount = camount
                    rebVx(cindex) = camount
                    For i = 0 To nc - 1
                        If Kref(i) < Kref(cindex) Then
                            hamount += sumF * zm(i)
                            rebVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            rebVx(i) = 0.0
                        End If
                    Next
                    rebVx = rebVx.NormalizeY()
                Case ColumnSpec.SpecType.Component_Molar_Flow_Rate
                    Dim cname = Specs("R").ComponentID
                    Dim cvalue = Specs("R").SpecValue
                    Dim cunits = Specs("R").SpecUnit
                    Dim cindex = Vn.IndexOf(cname)
                    Dim camount = cvalue.ConvertToSI(cunits)
                    hamount = camount
                    rebVx(cindex) = camount
                    For i = 0 To nc - 1
                        If Kref(i) < Kref(cindex) Then
                            hamount += sumF * zm(i)
                            rebVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            rebVx(i) = 0.0
                        End If
                    Next
                    rebVx = rebVx.NormalizeY()
                Case ColumnSpec.SpecType.Component_Recovery
                    Dim cname = Specs("R").ComponentID
                    Dim cvalue = Specs("R").SpecValue
                    Dim cindex = Vn.IndexOf(cname)
                    Dim camount = sumF * zm(cindex) * cvalue / 100
                    hamount = camount
                    rebVx(cindex) = camount
                    For i = 0 To nc - 1
                        If Kref(i) < Kref(cindex) Then
                            hamount += sumF * zm(i)
                            rebVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            rebVx(i) = 0.0
                        End If
                    Next
                    rebVx = rebVx.NormalizeY()
                Case ColumnSpec.SpecType.Product_Mass_Flow_Rate
                    If TypeOf Me Is DistillationColumn AndAlso DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                        vaprate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) / mwf * 1000 - sum0_
                        distrate = 0.0
                    Else
                        If Me.CondenserType = condtype.Full_Reflux Then
                            vaprate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) / mwf * 1000 - sum0_
                            distrate = 0.0
                        ElseIf Me.CondenserType = condtype.Partial_Condenser Then
                            If Me.Specs("C").SType = ColumnSpec.SpecType.Product_Molar_Flow_Rate Then
                                distrate = SystemsOfUnits.Converter.ConvertToSI(Me.Specs("C").SpecUnit, Me.Specs("C").SpecValue)
                            Else
                                distrate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) / mwf * 1000 - sum0_ - vaprate
                            End If
                        Else
                            distrate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) / mwf * 1000 - sum0_
                            vaprate = 0.0
                        End If
                    End If
                Case ColumnSpec.SpecType.Product_Molar_Flow_Rate
                    If TypeOf Me Is DistillationColumn AndAlso DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                        vaprate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) - sum0_
                        distrate = 0.0
                    Else
                        If Me.CondenserType = condtype.Full_Reflux Then
                            vaprate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) - sum0_
                            distrate = 0.0
                        ElseIf Me.CondenserType = condtype.Partial_Condenser Then
                            If Me.Specs("C").SType = ColumnSpec.SpecType.Product_Molar_Flow_Rate Then
                                distrate = SystemsOfUnits.Converter.ConvertToSI(Me.Specs("C").SpecUnit, Me.Specs("C").SpecValue)
                            Else
                                distrate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) - sum0_ - vaprate
                            End If
                        Else
                            distrate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) - sum0_
                            vaprate = 0.0
                        End If
                    End If
                Case ColumnSpec.SpecType.Feed_Recovery
                    Dim cvalue = Specs("R").SpecValue / 100.0
                    Dim pval = sumF * cvalue
                    If TypeOf Me Is DistillationColumn AndAlso DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                        vaprate = sumF - pval - sum0_
                        distrate = 0.0
                    Else
                        If Me.CondenserType = condtype.Full_Reflux Then
                            vaprate = sumF - pval - sum0_
                            distrate = 0.0
                        ElseIf Me.CondenserType = condtype.Partial_Condenser Then
                            If Me.Specs("C").SType = ColumnSpec.SpecType.Product_Molar_Flow_Rate Then
                                distrate = SystemsOfUnits.Converter.ConvertToSI(Me.Specs("C").SpecUnit, Me.Specs("C").SpecValue)
                            Else
                                distrate = sumF - pval - sum0_ - vaprate
                            End If
                        Else
                            distrate = sumF - pval - sum0_
                            vaprate = 0.0
                        End If
                    End If
                Case Else
                    If TypeOf Me Is DistillationColumn AndAlso DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                        vaprate = (sumF - sum0_) / 2
                        distrate = 0.0
                    Else
                        If Me.CondenserType = condtype.Full_Reflux Then
                            vaprate = sumF / 2 - sum0_
                        Else
                            distrate = sumF / 2 - sum0_ - vaprate
                        End If
                    End If
            End Select

            'A reflux ratio with a boil-up ratio: the two ratios don't give a product rate, and half of the feed to
            'each end can be far from where they put the split (an ethanol/water column at reflux ratio 3 and boil-up
            'ratio 1.5 sends 28 % of its feed overhead). With constant molar overflow the vapor that reaches the
            'condenser is the boil-up plus the vapor of the feed, and that gives the split.
            If ColumnType = ColType.DistillationColumn AndAlso CondenserType <> condtype.Full_Reflux AndAlso
               Not DirectCast(Me, DistillationColumn).ReboiledAbsorber AndAlso
               Specs("C").SType = ColumnSpec.SpecType.Stream_Ratio AndAlso Specs("R").SType = ColumnSpec.SpecType.Stream_Ratio AndAlso
               Specs("C").SpecValue > 0.0 AndAlso Specs("R").SpecValue > 0.0 Then
                Dim net As Double = sumF - sum0_
                Dim overhead As Double = (Specs("R").SpecValue * net + Convert.ToDouble(Vflash) * sumF) / (Specs("C").SpecValue + 1.0 + Specs("R").SpecValue)
                Dim overheadvapor As Double = If(CondenserType = condtype.Partial_Condenser, vaprate, 0.0)
                If overhead - overheadvapor > 0.02 * net AndAlso overhead < 0.98 * net Then distrate = overhead - overheadvapor
            End If

            Select Case Specs("R").SType
                Case ColumnSpec.SpecType.Component_Mass_Flow_Rate,
                      ColumnSpec.SpecType.Component_Molar_Flow_Rate,
                      ColumnSpec.SpecType.Component_Recovery,
                      ColumnSpec.SpecType.Component_Fraction
                    If TypeOf Me Is DistillationColumn AndAlso DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                        vaprate = (sumF - sum0_) / 2
                        distrate = 0.0
                    Else
                        If Me.CondenserType = condtype.Full_Reflux Then
                            vaprate = sumF - hamount - sum0_
                            distrate = 0.0
                        ElseIf Me.CondenserType = condtype.Partial_Condenser Then
                            If Me.Specs("C").SType = ColumnSpec.SpecType.Product_Molar_Flow_Rate Then
                                distrate = SystemsOfUnits.Converter.ConvertToSI(Me.Specs("C").SpecUnit, Me.Specs("C").SpecValue)
                            Else
                                distrate = sumF - hamount - sum0_ - vaprate
                            End If
                        Else
                            distrate = sumF - hamount - sum0_
                            vaprate = 0.0
                        End If
                    End If
            End Select

            If InitialEstimates.VaporProductFlowRate IsNot Nothing And UseVaporFlowEstimates And Not ignoreuserestimates Then
                vaprate = InitialEstimates.VaporProductFlowRate
            End If
            If InitialEstimates.DistillateFlowRate IsNot Nothing And UseLiquidFlowEstimates And Not ignoreuserestimates Then
                distrate = InitialEstimates.DistillateFlowRate
            End If

            If TypeOf Me Is DistillationColumn AndAlso DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                distrate = 0.0
            Else
                If Me.CondenserType = condtype.Full_Reflux Then
                    distrate = 0.0
                ElseIf Me.CondenserType = condtype.Partial_Condenser Then
                Else
                    vaprate = 0.0
                End If
            End If

            Dim lamount As Double = 0.0

            Select Case Specs("C").SType
                Case ColumnSpec.SpecType.Component_Fraction
                    Dim cname = Specs("C").ComponentID
                    Dim cvalue = Specs("C").SpecValue
                    Dim cunits = Specs("C").SpecUnit
                    Dim cindex = Vn.IndexOf(cname)
                    lamount = cvalue * zm(cindex) * sumF
                    distVx(cindex) = cvalue * zm(cindex) * sumF
                    For i = 0 To nc - 1
                        If Kref(i) > Kref(cindex) Then
                            lamount += sumF * zm(i)
                            distVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            distVx(i) = 0.0
                        End If
                    Next
                    distVx = distVx.NormalizeY()
                Case ColumnSpec.SpecType.Component_Mass_Flow_Rate
                    Dim cname = Specs("C").ComponentID
                    Dim cvalue = Specs("C").SpecValue
                    Dim cunits = Specs("C").SpecUnit
                    Dim cindex = Vn.IndexOf(cname)
                    Dim camount = cvalue.ConvertToSI(cunits) / Vprops(cindex).Molar_Weight * 1000
                    lamount = camount
                    distVx(cindex) = camount
                    For i = 0 To nc - 1
                        If Kref(i) > Kref(cindex) Then
                            lamount += sumF * zm(i)
                            distVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            distVx(i) = 0.0
                        End If
                    Next
                    distVx = distVx.NormalizeY()
                Case ColumnSpec.SpecType.Component_Molar_Flow_Rate
                    Dim cname = Specs("C").ComponentID
                    Dim cvalue = Specs("C").SpecValue
                    Dim cunits = Specs("C").SpecUnit
                    Dim cindex = Vn.IndexOf(cname)
                    Dim camount = cvalue.ConvertToSI(cunits)
                    lamount = camount
                    distVx(cindex) = camount
                    For i = 0 To nc - 1
                        If Kref(i) > Kref(cindex) Then
                            lamount += sumF * zm(i)
                            distVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            distVx(i) = 0.0
                        End If
                    Next
                    distVx = distVx.NormalizeY()
                Case ColumnSpec.SpecType.Component_Recovery
                    Dim cname = Specs("C").ComponentID
                    Dim cvalue = Specs("C").SpecValue
                    Dim cindex = Vn.IndexOf(cname)
                    Dim camount = sumF * zm(cindex) * cvalue / 100
                    lamount = camount
                    distVx(cindex) = camount
                    For i = 0 To nc - 1
                        If Kref(i) > Kref(cindex) Then
                            lamount += sumF * zm(i)
                            distVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            distVx(i) = 0.0
                        End If
                    Next
                    distVx = distVx.NormalizeY()
            End Select

            'Both products specified by the mole fraction of the same compound (the textbook binary case): the
            'lever rule fixes the product split, and the end compositions start at the specified fractions. The
            'estimates above read a fraction as a recovery, which started a 0.82 distillate as pure ethanol and
            'left the Newton solver too far from the solution to reach it on some feed stages.
            If ColumnType = ColType.DistillationColumn AndAlso CondenserType = condtype.Total_Condenser AndAlso
                Specs("C").SType = ColumnSpec.SpecType.Component_Fraction AndAlso Specs("R").SType = ColumnSpec.SpecType.Component_Fraction AndAlso
                Specs("C").ComponentID = Specs("R").ComponentID AndAlso
                (Specs("C").SpecUnit = "Molar" OrElse Specs("C").SpecUnit = "M") AndAlso (Specs("R").SpecUnit = "Molar" OrElse Specs("R").SpecUnit = "M") AndAlso
                Not (InitialEstimates.DistillateFlowRate IsNot Nothing AndAlso UseLiquidFlowEstimates AndAlso Not ignoreuserestimates) Then
                Dim ci = Vn.IndexOf(Specs("C").ComponentID)
                If ci >= 0 Then
                    Dim xd = Specs("C").SpecValue, xb = Specs("R").SpecValue
                    Dim split = If(Math.Abs(xd - xb) > 0.000001, (zm(ci) - xb) / (xd - xb), -1.0)
                    If split > 0.0 AndAlso split < 1.0 Then
                        distrate = (sumF - sum0_) * split
                        SetEndFraction(distVx, ci, xd, zm)
                        SetEndFraction(rebVx, ci, xb, zm)
                    End If
                End If
            End If

            'Reflux ratio and product rates say nothing about the product compositions, and without them every
            'stage starts at the feed composition, between the feed's bubble and dew points (an ethanol/water
            'column at reflux ratio 8 then starts its condenser 8 K too hot, and neither solver gets back from
            'there). When asked (the retry after a failed solve), split the feed sharply by volatility instead:
            'the most volatile compounds fill the distillate rate, the rest leave in the bottoms, and the stage
            'temperatures and compositions start on the line between the two products.
            If splitFeedByVolatility AndAlso ColumnType = ColType.DistillationColumn AndAlso
                CondenserType = condtype.Total_Condenser AndAlso distVx.Sum = 0.0 AndAlso rebVx.Sum = 0.0 AndAlso
                distrate > 0.0 AndAlso distrate < sumF - sum0_ Then
                Dim left As Double = distrate
                For Each k In Enumerable.Range(0, nc).OrderByDescending(Function(c) Convert.ToDouble(Kref(c)))
                    Dim take As Double = Math.Min(left, sumcf(k))
                    distVx(k) = take
                    rebVx(k) = sumcf(k) - take
                    left -= take
                Next
                distVx = distVx.NormalizeY()
                rebVx = rebVx.NormalizeY()
            End If

            IObj?.Paragraphs.Add(String.Format("Estimated/Specified Distillate Rate: {0} mol/s", distrate))
            IObj?.Paragraphs.Add(String.Format("Estimated/Specified Vapor Overflow Rate: {0} mol/s", vaprate))
            IObj?.Paragraphs.Add(String.Format("Estimated/Specified Reflux Ratio: {0}", rr))

            compids = New ArrayList
            For Each compName As String In Vn
                compids.Add(compName)
            Next

            Dim T1, T2 As Double

            Select Case Me.ColumnType
                Case ColType.DistillationColumn
                    LSS(0) = distrate
                Case ColType.RefluxedAbsorber
                    LSS(0) = distrate
            End Select

            Select Case Me.ColumnType
                Case ColType.AbsorptionColumn
                    T1 = FT.First
                    T2 = FT.Last
                    If (T1 = 0.0) Then Throw New Exception(L10n.T("The absorber needs a feed stream connected to the first stage."))
                    If (T2 = 0.0) Then Throw New Exception(L10n.T("The absorber needs a feed stream connected to the last stage."))

                    'A condensable vapour fed at the bottom does not hold that stage at
                    'its own inlet temperature: it condenses, and the stage settles at
                    'the boiling point of the liquid running down. Steam fed 45 K above
                    'that otherwise starts the ramp far too hot, and the temperature
                    'update walks away from the answer rather than back to it.
                    '
                    'The anchor is the saturation temperature of the liquid feed's own
                    'solvent, not a bubble point of the mixture. A rigorous bubble point
                    'is useless here: dissolved CO2 and H2S at a few hundred ppm pull the
                    'answer down to 304 K - the critical temperature of CO2, which is
                    'what the calculation actually pins on - for a stream that boils at
                    '373 K. The stripped liquid leaving the bottom is essentially pure
                    'solvent, so the solvent's boiling point is the temperature that
                    'stage really approaches.
                    If firstF >= 0 AndAlso T2 > T1 Then
                        Try
                            Dim names = FlowSheet.SelectedCompounds.Keys.ToList()
                            Dim solvent As Integer = 0
                            For k As Integer = 1 To Math.Min(names.Count, fc(firstF).Length) - 1
                                If fc(firstF)(k) > fc(firstF)(solvent) Then solvent = k
                            Next
                            Dim Tsat = pp.AUX_TSATi(P(ns), names(solvent))
                            If Environment.GetEnvironmentVariable("DWSIM_COLUMN_TRACE") = "1" Then
                                Console.WriteLine(String.Format(
                                    "[col] absorber estimate: T1={0:F2} T2={1:F2} solvent='{2}' Tsat={3:F2}",
                                    T1, T2, names(solvent), Tsat))
                            End If
                            If Tsat > 0.0 AndAlso Not Double.IsNaN(Tsat) AndAlso
                               Not Double.IsInfinity(Tsat) AndAlso T2 > Tsat Then
                                T2 = Math.Max(Tsat, T1)
                            End If
                        Catch ex As Exception
                        End Try
                    End If
                Case ColType.ReboiledAbsorber
                    T1 = MathEx.Common.WgtAvg(F, FT)
                    T2 = T1
                Case ColType.RefluxedAbsorber
                    P(0) -= CondenserDeltaP
                    T1 = MathEx.Common.WgtAvg(F, FT)
                    T2 = T1
                Case ColType.DistillationColumn
                    If Not DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                        P(0) -= CondenserDeltaP
                    End If
                    Try
                        IObj?.SetCurrent()
                        If distVx.Sum > 0 Then
                            Dim fcalc = pp.CalculateEquilibrium(FlashCalculationType.PressureVaporFraction, P(0), 0, distVx, Nothing, FT.Max)
                            T1 = fcalc.CalculatedTemperature
                            distVy = distVx.MultiplyY(fcalc.Kvalues.Select(Function(k) Convert.ToDouble(IIf(Double.IsNaN(k), 0.0, k))).ToArray()).NormalizeY()
                        Else
                            If Specs("C").SType = ColumnSpec.SpecType.Temperature Then
                                T1 = Specs("C").SpecValue.ConvertToSI(Specs("C").SpecUnit)
                            Else
                                T1 = pp.DW_CalcBubT(zm, P(0), FT.MinY_NonZero())(4) '* 1.01
                            End If
                        End If
                    Catch ex As Exception
                        T1 = FT.Where(Function(t_) t_ > 0.0).Min
                    End Try
                    Try
                        IObj?.SetCurrent()
                        If rebVx.Sum > 0 Then
                            Dim fcalc = pp.CalculateEquilibrium(FlashCalculationType.PressureVaporFraction, P(ns), 0, rebVx, Nothing, FT.Max)
                            T2 = fcalc.CalculatedTemperature
                            rebVy = rebVx.MultiplyY(fcalc.Kvalues.Select(Function(k) Convert.ToDouble(IIf(Double.IsNaN(k), 0.0, k))).ToArray()).NormalizeY()
                        Else
                            If Specs("R").SType = ColumnSpec.SpecType.Temperature Then
                                T2 = Specs("R").SpecValue.ConvertToSI(Specs("R").SpecUnit)
                            Else
                                T2 = pp.DW_CalcDewT(zm, P(ns), FT.Max)(4) '* 0.99
                            End If
                        End If
                    Catch ex As Exception
                        T2 = FT.Where(Function(t_) t_ > 0.0).Max
                    End Try
            End Select

            For i = 0 To ns
                sum1(i) = 0
                For j = 0 To i
                    sum1(i) += F(j) - LSS(j) - VSS(j)
                Next
            Next

            pp.CurrentMaterialStream = pp.CurrentMaterialStream.Clone()
            pp.CurrentMaterialStream.SetPropertyPackageObject(pp)
            DirectCast(pp.CurrentMaterialStream, MaterialStream).SetFlowsheet(FlowSheet)
            DirectCast(pp.CurrentMaterialStream, MaterialStream).PreferredFlashAlgorithmTag = Me.PreferredFlashAlgorithmTag

            T(0) = T1
            T(ns) = T2

            Dim needsXYestimates As Boolean = False

            i = 0
            For Each st As Stage In Me.Stages
                eff(i) = StageEfficiencyForSolver(i)
                If Me.UseTemperatureEstimates And InitialEstimates.ValidateTemperatures() And Not ignoreuserestimates Then
                    T(i) = Me.InitialEstimates.StageTemps(i).Value
                Else
                    T(i) = (T2 - T1) * (i) / ns + T1
                End If
                If Me.UseVaporFlowEstimates And InitialEstimates.ValidateVaporFlows() And Not ignoreuserestimates Then
                    V(i) = Me.InitialEstimates.VapMolarFlows(i).Value
                Else
                    If i = 0 Then
                        Select Case Me.ColumnType
                            Case ColType.DistillationColumn
                                If DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                                    V(0) = vaprate
                                Else
                                    If Me.CondenserType = condtype.Total_Condenser Then
                                        V(0) = 0.0000000001
                                    Else
                                        V(0) = vaprate
                                    End If
                                End If
                            Case ColType.RefluxedAbsorber
                                If Me.CondenserType = condtype.Total_Condenser Then
                                    V(0) = 0.0000000001
                                Else
                                    V(0) = vaprate
                                End If
                            Case Else
                                V(0) = F(lastF)
                        End Select
                    Else
                        Select Case Me.ColumnType
                            Case ColType.DistillationColumn
                                If DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                                    V(i) = (rr + 1) * V(0) - F(0)
                                Else
                                    If Me.CondenserType = condtype.Partial_Condenser Then
                                        V(i) = (rr + 1) * (distrate + vaprate) - F(0)
                                    ElseIf Me.CondenserType = condtype.Full_Reflux Then
                                        V(i) = (rr + 1) * V(0) - F(0)
                                    Else
                                        V(i) = (rr + 1) * distrate - F(0)
                                    End If
                                End If
                            Case ColType.RefluxedAbsorber
                                V(i) = (rr + 1) * distrate - F(0) + V(0)
                            Case ColType.AbsorptionColumn
                                V(i) = F(lastF)
                            Case ColType.ReboiledAbsorber
                                V(i) = F(lastF)
                        End Select
                    End If
                End If
                If Me.UseLiquidFlowEstimates And InitialEstimates.ValidateLiquidFlows() And Not ignoreuserestimates Then
                    L(i) = Me.InitialEstimates.LiqMolarFlows(i).Value
                Else
                    If i = 0 Then
                        Select Case Me.ColumnType
                            Case ColType.DistillationColumn
                                If DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                                    L(0) = vaprate * rr
                                Else
                                    If Me.CondenserType = condtype.Partial_Condenser Then
                                        L(0) = (distrate + vaprate) * rr
                                    ElseIf Me.CondenserType = condtype.Full_Reflux Then
                                        L(0) = vaprate * rr
                                    Else
                                        L(0) = distrate * rr
                                    End If
                                End If
                            Case ColType.RefluxedAbsorber
                                If Me.CondenserType = condtype.Partial_Condenser Then
                                    L(0) = distrate * rr
                                ElseIf Me.CondenserType = condtype.Full_Reflux Then
                                    L(0) = vaprate * rr
                                Else
                                    L(0) = distrate * rr
                                End If
                            Case Else
                                L(0) = F(firstF)
                                If L(0) = 0 Then L(i) = 0.00001
                        End Select
                    Else
                        Select Case Me.ColumnType
                            Case ColType.DistillationColumn
                                If i < ns Then L(i) = V(i) + sum1(i) - V(0) Else L(i) = sum1(i) - V(0)
                            Case ColType.AbsorptionColumn
                                L(i) = F(firstF)
                        End Select
                        If L(i) = 0 Then L(i) = 0.00001
                    End If
                End If
                If Me.UseCompositionEstimates And InitialEstimates.ValidateCompositions() And Not ignoreuserestimates Then
                    j = 0
                    For Each par As Parameter In Me.InitialEstimates.LiqCompositions(i).Values
                        x(i)(j) = par.Value
                        j = j + 1
                    Next
                    j = 0
                    For Each par As Parameter In Me.InitialEstimates.VapCompositions(i).Values
                        y(i)(j) = par.Value
                        j = j + 1
                    Next
                    z(i) = zm
                    If pp.ShouldUseKvalueMethod3 Then
                        Kval(i) = pp.DW_CalcKvalue3(x(i).MultiplyConstY(L(i)), y(i).MultiplyConstY(V(i)), T(i), P(i))
                    ElseIf pp.ShouldUseKvalueMethod2 Then
                        Kval(i) = pp.DW_CalcKvalue(x(i).MultiplyConstY(L(i)).AddY(y(i).MultiplyConstY(V(i))), T(i), P(i))
                    Else
                        Kval(i) = pp.DW_CalcKvalue(x(i), y(i), T(i), P(i))
                    End If
                Else
                    IObj?.SetCurrent()
                    z(i) = zm
                    If rebVx.Sum > 0 And distVx.Sum > 0 Then
                        For j = 0 To nc - 1
                            x(i)(j) = distVx(j) + Convert.ToDouble(i) / Convert.ToDouble(ns) * (rebVx(j) - distVx(j))
                            y(i)(j) = distVy(j) + Convert.ToDouble(i) / Convert.ToDouble(ns) * (rebVy(j) - distVy(j))
                        Next
                        x(i) = x(i).NormalizeY
                        y(i) = y(i).NormalizeY
                        Kval(i) = pp.DW_CalcKvalue(x(i), y(i), T(i), P(i))
                    Else
                        If pp.ShouldUseKvalueMethod3 Then
                            Kval(i) = pp.DW_CalcKvalue(z(i), T(i), P(i))
                        ElseIf pp.ShouldUseKvalueMethod2 Then
                            Kval(i) = pp.DW_CalcKvalue(z(i), T(i), P(i))
                        Else
                            Kval(i) = pp.DW_CalcKvalue_Ideal_Wilson(T(i), P(i))
                        End If
                        If ColumnType = ColType.AbsorptionColumn Then
                            For j = 0 To nc - 1
                                x(i)(j) = (L(i) + V(i)) * z(i)(j) / (L(i) + V(i) * Kval(i)(j))
                                y(i)(j) = Kval(i)(j) * x(i)(j)
                            Next
                            x(i) = x(i).NormalizeY()
                            y(i) = y(i).NormalizeY()
                        Else
                            needsXYestimates = True
                        End If
                    End If
                    If llextractor And pp.AUX_CheckTrivial(Kval(i)) Then
                        Throw New Exception(L10n.T("Your column is configured as a Liquid-Liquid Extractor, but the Property Package / Flash Algorithm set associated with the column is unable to generate an initial estimate for two liquid phases. Please select a different set or change the Flash Algorithm's Stability Analysis parameters and try again."))
                    End If
                End If
                i = i + 1
            Next
            Select Case Me.ColumnType
                Case ColType.DistillationColumn
                    Q(0) = 0
                    Q(ns) = 0
                Case ColType.ReboiledAbsorber
                    Q(ns) = 0
                Case ColType.RefluxedAbsorber
                    Q(0) = 0
            End Select

            IObj?.Paragraphs.Add(String.Format("Estimated/Specified Temperature Profile: {0}", T.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Estimated/Specified Interstage Liquid Flow Rate: {0} mol/s", L.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Estimated/Specified Interstage Vapor/Liquid2 Flow Rate: {0} mol/s", V.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Estimated/Specified Liquid Side Draw Rate: {0} mol/s", LSS.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Estimated/Specified Vapor/Liquid2 Side Draw Rate: {0} mol/s", VSS.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Estimated/Specified Heat Added/Removed Profile: {0} kW", Q.ToMathArrayString))

            Dim L1trials, L2trials As New List(Of Double())
            Dim x1trials, x2trials As New List(Of Double()())

            If Not llextractor Then

                If needsXYestimates Then

                    LSS(0) = 0
                    VSS(0) = 0
                    LSS(ns) = 0

                    Dim sumLSS = LSS.Sum
                    Dim sumVSS = VSS.Sum

                    VSS(0) = vaprate
                    LSS(0) = distrate
                    LSS(ns) = sumF - LSS(0) - sumLSS - sumVSS - V(0)

                    For i = 0 To ns
                        Dim sflash As Object() = pp.FlashBase.Flash_PT(zm, P(i), T(i), pp)
                        'clone: a single-phase flash returns its input array, which is shared by every stage
                        x(i) = DirectCast(DirectCast(sflash(2), Double()).Clone(), Double())
                        y(i) = DirectCast(DirectCast(sflash(3), Double()).Clone(), Double())
                        Kval(i) = DirectCast(DirectCast(sflash(9), Double()).Clone(), Double())
                    Next

                    'LSS(0) = 0
                    VSS(0) = 0
                    LSS(ns) = 0

                End If

            Else

                If Not UseCompositionEstimates Or Not UseLiquidFlowEstimates Or Not UseVaporFlowEstimates Then

                    'll extractor
                    Dim L1, L2, Vx1(), Vx2() As Double
                    Dim trialcomp As Double() = zm.Clone
                    For counter As Integer = 0 To 100
                        Dim flashresult As Object() = Nothing
                        Try
                            flashresult = pp.FlashBase.Flash_PT(trialcomp, P.Average, T.Average, pp)
                        Catch ex As OperationCanceledException
                            Throw
                        Catch ex As Exception
                            'A numerical failure of one trial must not discard the remaining trials.
                        End Try
                        If flashresult IsNot Nothing Then
                            L1 = flashresult(0)
                            L2 = flashresult(5)
                            Vx1 = flashresult(2)
                            Vx2 = flashresult(6)
                            If L2 > 0.0 Then
                                If Not UseCompositionEstimates AndAlso F(0) > 0.0 AndAlso F(ns) > 0.0 Then
                                    OrientExtractorTrialToFeeds(fc(0), fc(ns), L1, L2, Vx1, Vx2)
                                End If
                                Dim L1t, L2t As New List(Of Double)
                                Dim xt1, xt2 As New List(Of Double())
                                For i = 0 To Stages.Count - 1
                                    If UseLiquidFlowEstimates Then
                                        L1t.Add(L(i))
                                    Else
                                        L1t.Add(F.Sum * L1)
                                    End If
                                    If UseVaporFlowEstimates Then
                                        L2t.Add(V(i))
                                    Else
                                        L2t.Add(F.Sum * L2)
                                    End If
                                    If UseCompositionEstimates Then
                                        xt1.Add(x(i).Clone)
                                        xt2.Add(y(i).Clone)
                                    Else
                                        xt1.Add(Vx1)
                                        xt2.Add(Vx2)
                                    End If
                                Next
                                L1trials.Add(L1t.ToArray())
                                L2trials.Add(L2t.ToArray())
                                x1trials.Add(xt1.ToArray())
                                x2trials.Add(xt2.ToArray())
                            End If
                        End If
                        Dim rnd As New Random(counter)
                        'random trials only over the compounds in the column feed (same draws when all are present)
                        trialcomp = Enumerable.Repeat(0, nc).Select(Function(d, jj) rnd.NextDouble() * If(zm(jj) <> 0.0, 1.0, 0.0)).ToArray
                        trialcomp = trialcomp.NormalizeY
                    Next

                    trialcomp = zm.Clone
                    Dim lle As New PropertyPackages.Auxiliary.FlashAlgorithms.SimpleLLE()
                    For counter As Integer = 0 To 100
                        Dim flashresult As Object() = Nothing
                        Try
                            flashresult = lle.Flash_PT(trialcomp, P.Average, T.Average, pp)
                        Catch ex As OperationCanceledException
                            Throw
                        Catch ex As Exception
                            'A numerical failure of one trial must not discard the remaining trials.
                        End Try
                        If flashresult IsNot Nothing Then
                            L1 = flashresult(0)
                            L2 = flashresult(5)
                            Vx1 = flashresult(2)
                            Vx2 = flashresult(6)
                            If L2 > 0.0 And Vx1.SubtractY(Vx2).AbsSqrSumY > 0.001 Then
                                If Not UseCompositionEstimates AndAlso F(0) > 0.0 AndAlso F(ns) > 0.0 Then
                                    OrientExtractorTrialToFeeds(fc(0), fc(ns), L1, L2, Vx1, Vx2)
                                End If
                                Dim L1t, L2t As New List(Of Double)
                                Dim xt1, xt2 As New List(Of Double())
                                For i = 0 To Stages.Count - 1
                                    If UseLiquidFlowEstimates Then
                                        L1t.Add(L(i))
                                    Else
                                        L1t.Add(F.Sum * L1)
                                    End If
                                    If UseVaporFlowEstimates Then
                                        L2t.Add(V(i))
                                    Else
                                        L2t.Add(F.Sum * L2)
                                    End If
                                    If UseCompositionEstimates Then
                                        xt1.Add(x(i))
                                        xt2.Add(y(i))
                                    Else
                                        xt1.Add(Vx1)
                                        xt2.Add(Vx2)
                                    End If
                                Next
                                L1trials.Add(L1t.ToArray())
                                L2trials.Add(L2t.ToArray())
                                x1trials.Add(xt1.ToArray())
                                x2trials.Add(xt2.ToArray())
                            End If
                        End If
                        Dim rnd As New Random(counter)
                        'random trials only over the compounds in the column feed (same draws when all are present)
                        trialcomp = Enumerable.Repeat(0, nc).Select(Function(d, jj) rnd.NextDouble() * If(zm(jj) <> 0.0, 1.0, 0.0)).ToArray
                        trialcomp = trialcomp.NormalizeY
                    Next

                Else

                    Dim L1t, L2t As New List(Of Double)
                    Dim xt1, xt2 As New List(Of Double())
                    For i = 0 To Stages.Count - 1
                        L1t.Add(L(i))
                        L2t.Add(V(i))
                        xt1.Add(x(i).Clone)
                        xt2.Add(y(i).Clone)
                    Next
                    L1trials.Add(L1t.ToArray())
                    L2trials.Add(L2t.ToArray())
                    x1trials.Add(xt1.ToArray())
                    x2trials.Add(xt2.ToArray())

                End If

            End If

            IObj?.Paragraphs.Add("<h2>Column Specifications</h2>")

            IObj?.Paragraphs.Add("Processing Specs...")

            'process specifications
            For Each sp As Auxiliary.SepOps.ColumnSpec In Me.Specs.Values
                If sp.SType = ColumnSpec.SpecType.Component_Fraction Or
                sp.SType = ColumnSpec.SpecType.Component_Mass_Flow_Rate Or
                sp.SType = ColumnSpec.SpecType.Component_Molar_Flow_Rate Or
                sp.SType = ColumnSpec.SpecType.Component_Recovery Then
                    sp.ComponentIndex = Vn.IndexOf(sp.ComponentID)
                End If
                If sp.StageNumber = -1 And sp.SpecValue = Me.DistillateFlowRate Then
                    sumF = 0
                    Dim sumLSS As Double = 0
                    Dim sumVSS As Double = 0
                    For i = 0 To ns
                        sumF += F(i)
                        sumLSS += LSS(i)
                        sumVSS += VSS(i)
                    Next
                    sp.SpecValue = sumF - sumLSS - sumVSS - V(0)
                    sp.StageNumber = 0
                End If
                IObj?.Paragraphs.Add(String.Format("Spec Type: {0}", [Enum].GetName(sp.SType.GetType, sp.SType)))
                IObj?.Paragraphs.Add(String.Format("Spec Value: {0}", sp.SpecValue))
                IObj?.Paragraphs.Add(String.Format("Spec Stage: {0}", sp.StageNumber))
                IObj?.Paragraphs.Add(String.Format("Spec Units: {0}", sp.SpecUnit))
                IObj?.Paragraphs.Add(String.Format("Compound (if applicable): {0}", sp.ComponentID))
            Next

            IObj?.Close()

            Dim solverinput As New ColumnSolverInputData

            With solverinput
                .ColumnObject = Me
                .StageTemperatures = T.ToList
                .StagePressures = P.ToList
                .StageHeats = Q.ToList
                .StageEfficiencies = eff.ToList
                .ComponentEfficiencies = ComponentEfficienciesForSolver()
                .NumberOfCompounds = nc
                .NumberOfStages = ns
                .ColumnType = ColumnType
                .CondenserSpec = Specs("C")
                .ReboilerSpec = Specs("R")
                .CondenserType = CondenserType
                .FeedCompositions = fc.ToList
                .FeedEnthalpies = HF.ToList
                .FeedFlows = F.ToList
                .VaporCompositions = y.ToList
                .VaporFlows = V.ToList
                .VaporSideDraws = VSS.ToList
                .LiquidCompositions = x.ToList
                .LiquidFlows = L.ToList
                .LiquidSideDraws = LSS.ToList
                .Kvalues = Kval.ToList()
                .MaximumIterations = maxits
                .Tolerances = tol.ToList
                .OverallCompositions = z.ToList
                .L1trials = L1trials
                .L2trials = L2trials
                .x1trials = x1trials
                .x2trials = x2trials
                If TypeOf Me Is DistillationColumn Then
                    .SubcoolingDeltaT = DirectCast(Me, DistillationColumn).TotalCondenserSubcoolingDeltaT
                End If
            End With

            Return solverinput

        End Function

        Public Overridable Function GetSolverInputData_New(Optional ByVal ignoreuserestimates As Boolean = False) As ColumnSolverInputData

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj, "", "Calculate", If(GraphicObject IsNot Nothing, GraphicObject.Tag, "Temporary Object") & " (" & GetDisplayName() & ")", GetDisplayName() & " Calculation Routine", True)

            IObj?.SetCurrent()

            IObj?.Paragraphs.Add("For any stage in a countercurrent cascade, assume (1) phase equilibrium is achieved at each stage, (2) no chemical reactions occur, and (3) entrainment of liquid drops in vapor and occlusion of vapor bubbles in liquid are negligible. Figure 1 represents such a stage for the vapor-liquid case, where the stages are numbered down from the top. The same representation applies to liquid-liquid extraction if the higher-density liquid phases are represented by liquid streams and the lower-density liquid phases are represented by vapor streams.")

            IObj?.Paragraphs.Add(InspectorItem.GetImageHTML("image1.jpg"))

            IObj?.Paragraphs.Add("Entering stage j is a single- or two-phase feed of molar flow rate Fj, with overall composition in mole fractions zi,j of component i, temperature TFj , pressure PFj , and corresponding overall molar enthalpy hFj.")

            IObj?.Paragraphs.Add("Also entering stage j is interstage liquid from stage j-1 above, if any, of molar flow rate Lj-1, with composition in mole fractions xij-1, enthalpy hLj-1, temperature Tj-1, and pressure Pj-1, which is equal to or less than the pressure of stage j. Pressure of liquid from stage j-1 is increased adiabatically by hydrostatic head change across head L.")

            IObj?.Paragraphs.Add("Similarly, from stage j+1 below, interstage vapor of molar flow rate V+1, with composition in mole fractions yij+1, enthalpy hV+1, temperature Tj+1, and pressure Pj+1 enters stage j.")

            IObj?.Paragraphs.Add("Leaving stage j is vapor of intensive properties yij, hVj, Tj, and Pj. This stream can be divided into a vapor sidestream of molar flow rate Wj and an interstage stream of molar flow rate Vj to be sent to stage j-1 or, if j=1, to leave as a product. Also leaving stage j is liquid of intensive properties xij, hLj, Tj, and Pj, in equilibrium with vapor (Vj+Wj). This liquid is divided into a sidestream of molar flow rate Uj and an interstage stream of molar flow rate Lj to be sent to stage j+1 or, if j=N, to leave as a product.")

            IObj?.Paragraphs.Add("Associated with each general stage are the following indexed equations expressed in terms of the variable set in Figure 1. However, variables other than those shown in Figure 1 can be used, e.g. component flow rates can replace mole fractions, and sidestream flow rates can be expressed as fractions of interstage flow rates. The equations are referred to as MESH equations, after Wang and Henke.")

            IObj?.Paragraphs.Add("M equations - Material balance for each component (C equations for each stage).")

            IObj?.Paragraphs.Add("<m>M_{i,j}=L_{j-1}x_{i,j-1}+V_{j+1}y_{i,j+1}+F_jz_{i,j}-(L_j+U_j)x_{i,j}-(V_j+W_j)y_{i,j}</m>")

            IObj?.Paragraphs.Add("E equations - phase-Equilibrium relation for each component (C equations for each stage),")

            IObj?.Paragraphs.Add("<m>E_{i,j}=y_{i,j}-K_{i,j}x_{i,j}=0</m>")

            IObj?.Paragraphs.Add("where <mi>K_{i,j}</mi> is the phase-equilibrium ratio or K-value.")

            IObj?.Paragraphs.Add("S equations - mole-fraction Summations (one for each stage),")

            IObj?.Paragraphs.Add("<m>(S_y)_j=\sum\limits_{i=1}^{C}{y_{i,j}}-1=0</m>")

            IObj?.Paragraphs.Add("<m>(S_x)_j=\sum\limits_{i=1}^{C}{x_{i,j}} -1=0</m>")

            IObj?.Paragraphs.Add("H equation - energy balance (one for each stage).")

            IObj?.Paragraphs.Add("<m>H_j=L_{j-1}h_{L_{j-1}}+V_{j+1}h_{V_{j+1}}+F_jh_{F_j}-(L_j+U_j)h_{L_j}-(V_j+W_j)h_{V_j}-Q_j=0</m>")

            IObj?.Paragraphs.Add("A countercurrent cascade of N such stages is represented by N(2C+3) such equations in [N(3C+10)+1] variables. If N and all Fj, zij, TFj, PFj, Pj, Uj, Wj, and Qj are specified, the model is represented by N(2C+3) simultaneous algebraic equations in N(2C+3) unknown (output) variables comprising all xij, yij, Lj, Vj, and Tj, where the M, E, and H equations are nonlinear. If other variables are specified, corresponding substitutions are made to the list of output variables. Regardless, the result is a set containing nonlinear equations that must be solved by an iterative technique.")

            IObj?.Paragraphs.Add("<h2>Initial Estimates</h2>")

            IObj?.Paragraphs.Add("DWSIM will calculate new or use existing initial estimates and forward the values to the selected solver.")

            'Validate unitop status.

            Me.Validate()

            'Check connectors' positions

            Me.CheckConnPos()

            'handle special cases when no initial estimates are used

            Dim special As Boolean = False

            Dim Vn = FlowSheet.SelectedCompounds.Keys.ToList()

            If Vn.Contains("Ethanol") And Vn.Contains("Water") Then
                'probably an azeotrope situation.
                special = True
            End If

            'prepare variables

            Dim llextractor As Boolean = False
            Dim myabs As AbsorptionColumn = TryCast(Me, AbsorptionColumn)
            If myabs IsNot Nothing Then
                If CType(Me, AbsorptionColumn).OperationMode = AbsorptionColumn.OpMode.Absorber Then
                    llextractor = False
                Else
                    llextractor = True
                End If
            End If

            Dim pp As PropertyPackages.PropertyPackage = Me.PropertyPackage

            Dim nc, ns, maxits, i, j As Integer
            Dim firstF As Integer = -1
            Dim lastF As Integer = -1
            nc = Me.FlowSheet.SelectedCompounds.Count
            ns = Me.Stages.Count - 1
            maxits = Me.MaxIterations

            Dim tol(4) As Double
            tol(0) = Me.InternalLoopTolerance
            tol(1) = Me.ExternalLoopTolerance

            Dim F(ns), Q(ns), V(ns), L(ns), VSS(ns), LSS(ns), HF(ns), T(ns), FT(ns), P(ns), fracv(ns), eff(ns),
              distrate, rr, vaprate As Double

            Dim x(ns)() As Double, y(ns)() As Double, z(ns)() As Double, fc(ns)() As Double
            Dim idealK(ns)(), Kval(ns)(), Pvap(ns)() As Double

            For i = 0 To ns
                Array.Resize(x(i), nc)
                Array.Resize(y(i), nc)
                Array.Resize(fc(i), nc)
                Array.Resize(z(i), nc)
                Array.Resize(idealK(i), nc)
                Array.Resize(Kval(i), nc)
                Array.Resize(Pvap(i), nc)
            Next

            If Not Double.IsNaN(ColumnPressureDrop) Then
                For i = 1 To ns
                    Stages(i).P = Stages(0).P + Convert.ToDouble(i) / Convert.ToDouble(ns) * ColumnPressureDrop
                Next
            Else
                'A NaN column pressure drop is the sentinel for a custom per-stage pressure profile.
                'Files saved before the stage pressures were always initialised can carry zeroed
                'ones; repair any invalid stage pressure to the top-stage pressure so the flashes do
                'not divide by a zero pressure and blow the column up to NaN.
                For i = 1 To ns
                    If Stages(i).P <= 0.0 OrElse Double.IsNaN(Stages(i).P) Then Stages(i).P = Stages(0).P
                Next
            End If

            i = 0
            For Each st As Stage In Me.Stages
                P(i) = st.P
                i += 1
            Next

            Dim sumcf(nc - 1), sumF, zm(nc - 1), xtop(nc - 1), ytop(nc - 1), xbot(nc - 1), ybot(nc - 1), alpha(nc - 1), distVx(nc - 1), rebVx(nc - 1), distVy(nc - 1), rebVy(nc - 1) As Double

            IObj?.Paragraphs.Add("Collecting data from connected streams...")

            i = 0

            Dim stream As MaterialStream = Nothing

            For Each ms As StreamInformation In Me.MaterialStreams.Values
                Select Case ms.StreamBehavior
                    Case StreamInformation.Behavior.Feed
                        stream = FlowSheet.SimulationObjects(ms.StreamID)
                        pp.CurrentMaterialStream = stream
                        MixFeedIntoStage(stream, StageIndex(ms.AssociatedStage), F, HF, FT, fc, z, sumcf)
                        sumF += stream.Phases(0).Properties.molarflow.GetValueOrDefault
                    Case StreamInformation.Behavior.Sidedraw
                        If ms.StreamPhase = StreamInformation.Phase.V Then
                            VSS(StageIndex(ms.AssociatedStage)) = ms.FlowRate.Value
                        Else
                            LSS(StageIndex(ms.AssociatedStage)) = ms.FlowRate.Value
                        End If
                    Case StreamInformation.Behavior.InterExchanger
                        Q(StageIndex(ms.AssociatedStage)) = -DirectCast(FlowSheet.SimulationObjects(ms.StreamID), Streams.EnergyStream).EnergyFlow.GetValueOrDefault
                End Select
                i += 1
            Next

            For Each ms As StreamInformation In Me.EnergyStreams.Values
                Select Case ms.StreamBehavior
                    Case StreamInformation.Behavior.InterExchanger
                        Q(StageIndex(ms.AssociatedStage)) = -DirectCast(FlowSheet.SimulationObjects(ms.StreamID), Streams.EnergyStream).EnergyFlow.GetValueOrDefault
                End Select
                i += 1
            Next

            Dim cv As New SystemsOfUnits.Converter

            vaprate = SystemsOfUnits.Converter.ConvertToSI(Me.VaporFlowRateUnit, Me.VaporFlowRate)

            Dim sum1(ns), sum0_ As Double
            sum0_ = 0
            For i = 0 To ns
                sum1(i) = 0
                For j = 0 To i
                    sum1(i) += F(j) - LSS(j) - VSS(j)
                Next
                sum0_ += LSS(i) + VSS(i)
            Next

            'firstF/lastF are the topmost and bottom-most fed stages. Both are found
            'by scanning the stages: taking firstF from the order the feeds happen to
            'sit in MaterialStreams makes the initial liquid traffic depend on the
            'order they were connected in, which for an absorber fed liquid at the top
            'and gas at the bottom can start L off at the gas rate.
            For i = 0 To ns
                If F(i) <> 0 Then
                    firstF = i
                    Exit For
                End If
            Next

            For i = ns To 0 Step -1
                If F(i) <> 0 Then
                    lastF = i
                    Exit For
                End If
            Next

            For i = 0 To nc - 1
                zm(i) = sumcf(i) / sumF
            Next

            Dim mwf = pp.AUX_MMM(zm)

            If TypeOf Me Is DistillationColumn Then
                If DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                    rr = 3.0
                Else
                    If Me.Specs("C").SType = ColumnSpec.SpecType.Stream_Ratio Then
                        rr = Me.Specs("C").SpecValue
                    ElseIf Me.Specs("C").SType = ColumnSpec.SpecType.Component_Fraction Or
                  Me.Specs("C").SType = ColumnSpec.SpecType.Component_Recovery Then
                        rr = 10.0
                    Else
                        rr = 2.5
                    End If
                End If
            End If

            If InitialEstimates.RefluxRatio IsNot Nothing And
              UseVaporFlowEstimates And UseLiquidFlowEstimates Then
                rr = InitialEstimates.RefluxRatio
            End If

            Dim Tref = FT.Where(Function(ti) ti > 0).Average
            Dim Pref = Stages.Select(Function(s) s.P).Average

            Dim fflash As Object() = pp.FlashBase.Flash_PT(zm, Pref, Tref, pp)

            Dim fflash2 As Object() = pp.FlashBase.Flash_PT(fflash(3), Pref, Tref - rr * 5, pp)

            Dim Lflash = fflash(0)
            Dim Vflash = fflash(1)

            Dim Lflash2 = fflash2(0)
            Dim Vflash2 = fflash2(1)

            Dim result As Object = Nothing

            If Me.CondenserType = condtype.Full_Reflux Then
                result = pp.CalculateEquilibrium(FlashCalculationType.PressureVaporFraction, P(0), 0.9, fflash(3), Nothing, Tref)
            Else
                If Vflash2 > 0.0 Then
                    result = pp.CalculateEquilibrium(FlashCalculationType.PressureVaporFraction, P(0), 0.1, fflash2(3), Nothing, Tref)
                Else
                    result = pp.CalculateEquilibrium(FlashCalculationType.PressureVaporFraction, P(0), 0.1, fflash(3), Nothing, Tref)
                End If
            End If

            T(0) = result.CalculatedTemperature

            xtop = result.GetLiquidPhase1MoleFractions()
            ytop = fflash(3)

            result = pp.CalculateEquilibrium(FlashCalculationType.PressureVaporFraction, P(ns), 0.9, fflash(2), Nothing, Tref)

            T(ns) = result.CalculatedTemperature

            xbot = result.GetLiquidPhase1MoleFractions()
            ybot = result.GetVaporPhaseMoleFractions()

            Dim Kref = fflash(9)

            Dim Vprops = pp.DW_GetConstantProperties()

            Dim hamount As Double = 0.0

            Select Case Specs("R").SType
                Case ColumnSpec.SpecType.Component_Fraction
                    Dim cname = Specs("R").ComponentID
                    Dim cvalue = Specs("R").SpecValue
                    Dim cunits = Specs("R").SpecUnit
                    Dim cindex = Vn.IndexOf(cname)
                    rebVx(cindex) = cvalue * zm(cindex) * sumF
                    hamount = cvalue * zm(cindex) * sumF
                    For i = 0 To nc - 1
                        If Kref(i) < Kref(cindex) Then
                            hamount += sumF * zm(i)
                            rebVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            rebVx(i) = 0.0
                        End If
                    Next
                    rebVx = rebVx.NormalizeY()
                Case ColumnSpec.SpecType.Component_Mass_Flow_Rate
                    Dim cname = Specs("R").ComponentID
                    Dim cvalue = Specs("R").SpecValue
                    Dim cunits = Specs("R").SpecUnit
                    Dim cindex = Vn.IndexOf(cname)
                    Dim camount = cvalue.ConvertToSI(cunits) / Vprops(cindex).Molar_Weight * 1000
                    hamount = camount
                    rebVx(cindex) = camount
                    For i = 0 To nc - 1
                        If Kref(i) < Kref(cindex) Then
                            hamount += sumF * zm(i)
                            rebVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            rebVx(i) = 0.0
                        End If
                    Next
                    rebVx = rebVx.NormalizeY()
                Case ColumnSpec.SpecType.Component_Molar_Flow_Rate
                    Dim cname = Specs("R").ComponentID
                    Dim cvalue = Specs("R").SpecValue
                    Dim cunits = Specs("R").SpecUnit
                    Dim cindex = Vn.IndexOf(cname)
                    Dim camount = cvalue.ConvertToSI(cunits)
                    hamount = camount
                    rebVx(cindex) = camount
                    For i = 0 To nc - 1
                        If Kref(i) < Kref(cindex) Then
                            hamount += sumF * zm(i)
                            rebVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            rebVx(i) = 0.0
                        End If
                    Next
                    rebVx = rebVx.NormalizeY()
                Case ColumnSpec.SpecType.Component_Recovery
                    Dim cname = Specs("R").ComponentID
                    Dim cvalue = Specs("R").SpecValue
                    Dim cindex = Vn.IndexOf(cname)
                    Dim camount = sumF * zm(cindex) * cvalue / 100
                    hamount = camount
                    rebVx(cindex) = camount
                    For i = 0 To nc - 1
                        If Kref(i) < Kref(cindex) Then
                            hamount += sumF * zm(i)
                            rebVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            rebVx(i) = 0.0
                        End If
                    Next
                    rebVx = rebVx.NormalizeY()
                Case ColumnSpec.SpecType.Product_Mass_Flow_Rate
                    If TypeOf Me Is DistillationColumn AndAlso DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                        vaprate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) / mwf * 1000 - sum0_
                        distrate = 0.0
                    Else
                        If Me.CondenserType = condtype.Full_Reflux Then
                            vaprate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) / mwf * 1000 - sum0_
                            distrate = 0.0
                        ElseIf Me.CondenserType = condtype.Partial_Condenser Then
                            If Me.Specs("C").SType = ColumnSpec.SpecType.Product_Molar_Flow_Rate Then
                                distrate = SystemsOfUnits.Converter.ConvertToSI(Me.Specs("C").SpecUnit, Me.Specs("C").SpecValue)
                            Else
                                distrate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) / mwf * 1000 - sum0_ - vaprate
                            End If
                        Else
                            distrate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) / mwf * 1000 - sum0_
                            vaprate = 0.0
                        End If
                    End If
                Case ColumnSpec.SpecType.Product_Molar_Flow_Rate
                    If TypeOf Me Is DistillationColumn AndAlso DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                        vaprate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) - sum0_
                        distrate = 0.0
                    Else
                        If Me.CondenserType = condtype.Full_Reflux Then
                            vaprate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) - sum0_
                            distrate = 0.0
                        ElseIf Me.CondenserType = condtype.Partial_Condenser Then
                            If Me.Specs("C").SType = ColumnSpec.SpecType.Product_Molar_Flow_Rate Then
                                distrate = SystemsOfUnits.Converter.ConvertToSI(Me.Specs("C").SpecUnit, Me.Specs("C").SpecValue)
                            Else
                                distrate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) - sum0_ - vaprate
                            End If
                        Else
                            distrate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) - sum0_
                            vaprate = 0.0
                        End If
                    End If
                Case ColumnSpec.SpecType.Feed_Recovery
                    Dim cvalue = Specs("R").SpecValue / 100.0
                    Dim pval = sumF * cvalue
                    If TypeOf Me Is DistillationColumn AndAlso DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                        vaprate = sumF - pval - sum0_
                        distrate = 0.0
                    Else
                        If Me.CondenserType = condtype.Full_Reflux Then
                            vaprate = sumF - pval - sum0_
                            distrate = 0.0
                        ElseIf Me.CondenserType = condtype.Partial_Condenser Then
                            If Me.Specs("C").SType = ColumnSpec.SpecType.Product_Molar_Flow_Rate Then
                                distrate = SystemsOfUnits.Converter.ConvertToSI(Me.Specs("C").SpecUnit, Me.Specs("C").SpecValue)
                            Else
                                distrate = sumF - pval - sum0_ - vaprate
                            End If
                        Else
                            distrate = sumF - pval - sum0_
                            vaprate = 0.0
                        End If
                    End If
                Case Else
                    If TypeOf Me Is DistillationColumn AndAlso DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                        vaprate = (sumF - sum0_) / 2
                        distrate = 0.0
                    Else
                        If Me.CondenserType = condtype.Full_Reflux Then
                            vaprate = sumF / 2 - sum0_
                        Else
                            distrate = sumF / 2 - sum0_ - vaprate
                        End If
                    End If
            End Select

            Select Case Specs("R").SType
                Case ColumnSpec.SpecType.Component_Mass_Flow_Rate,
                    ColumnSpec.SpecType.Component_Molar_Flow_Rate,
                    ColumnSpec.SpecType.Component_Recovery,
                    ColumnSpec.SpecType.Component_Fraction
                    If TypeOf Me Is DistillationColumn AndAlso DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                        vaprate = (sumF - sum0_) / 2
                        distrate = 0.0
                    Else
                        If Me.CondenserType = condtype.Full_Reflux Then
                            vaprate = sumF - hamount - sum0_
                            distrate = 0.0
                        ElseIf Me.CondenserType = condtype.Partial_Condenser Then
                            If Me.Specs("C").SType = ColumnSpec.SpecType.Product_Molar_Flow_Rate Then
                                distrate = SystemsOfUnits.Converter.ConvertToSI(Me.Specs("C").SpecUnit, Me.Specs("C").SpecValue)
                            Else
                                distrate = sumF - hamount - sum0_ - vaprate
                            End If
                        Else
                            distrate = sumF - hamount - sum0_
                            vaprate = 0.0
                        End If
                    End If
            End Select

            If InitialEstimates.VaporProductFlowRate IsNot Nothing And UseVaporFlowEstimates And Not ignoreuserestimates Then
                vaprate = InitialEstimates.VaporProductFlowRate
            End If
            If InitialEstimates.DistillateFlowRate IsNot Nothing And UseLiquidFlowEstimates And Not ignoreuserestimates Then
                distrate = InitialEstimates.DistillateFlowRate
            End If

            If TypeOf Me Is DistillationColumn AndAlso DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                distrate = 0.0
            Else
                If Me.CondenserType = condtype.Full_Reflux Then
                    distrate = 0.0
                ElseIf Me.CondenserType = condtype.Partial_Condenser Then
                Else
                    vaprate = 0.0
                End If
            End If

            Dim lamount As Double = 0.0

            Select Case Specs("C").SType
                Case ColumnSpec.SpecType.Component_Fraction
                    Dim cname = Specs("C").ComponentID
                    Dim cvalue = Specs("C").SpecValue
                    Dim cunits = Specs("C").SpecUnit
                    Dim cindex = Vn.IndexOf(cname)
                    lamount = cvalue * zm(cindex) * sumF
                    distVx(cindex) = cvalue * zm(cindex) * sumF
                    For i = 0 To nc - 1
                        If Kref(i) > Kref(cindex) Then
                            lamount += sumF * zm(i)
                            distVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            distVx(i) = 0.0
                        End If
                    Next
                    distVx = distVx.NormalizeY()
                Case ColumnSpec.SpecType.Component_Mass_Flow_Rate
                    Dim cname = Specs("C").ComponentID
                    Dim cvalue = Specs("C").SpecValue
                    Dim cunits = Specs("C").SpecUnit
                    Dim cindex = Vn.IndexOf(cname)
                    Dim camount = cvalue.ConvertToSI(cunits) / Vprops(cindex).Molar_Weight * 1000
                    lamount = camount
                    distVx(cindex) = camount
                    For i = 0 To nc - 1
                        If Kref(i) > Kref(cindex) Then
                            lamount += sumF * zm(i)
                            distVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            distVx(i) = 0.0
                        End If
                    Next
                    distVx = distVx.NormalizeY()
                Case ColumnSpec.SpecType.Component_Molar_Flow_Rate
                    Dim cname = Specs("C").ComponentID
                    Dim cvalue = Specs("C").SpecValue
                    Dim cunits = Specs("C").SpecUnit
                    Dim cindex = Vn.IndexOf(cname)
                    Dim camount = cvalue.ConvertToSI(cunits)
                    lamount = camount
                    distVx(cindex) = camount
                    For i = 0 To nc - 1
                        If Kref(i) > Kref(cindex) Then
                            lamount += sumF * zm(i)
                            distVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            distVx(i) = 0.0
                        End If
                    Next
                    distVx = distVx.NormalizeY()
                Case ColumnSpec.SpecType.Component_Recovery
                    Dim cname = Specs("C").ComponentID
                    Dim cvalue = Specs("C").SpecValue
                    Dim cindex = Vn.IndexOf(cname)
                    Dim camount = sumF * zm(cindex) * cvalue / 100
                    lamount = camount
                    distVx(cindex) = camount
                    For i = 0 To nc - 1
                        If Kref(i) > Kref(cindex) Then
                            lamount += sumF * zm(i)
                            distVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            distVx(i) = 0.0
                        End If
                    Next
                    distVx = distVx.NormalizeY()
            End Select

            IObj?.Paragraphs.Add(String.Format("Estimated/Specified Distillate Rate: {0} mol/s", distrate))
            IObj?.Paragraphs.Add(String.Format("Estimated/Specified Vapor Overflow Rate: {0} mol/s", vaprate))
            IObj?.Paragraphs.Add(String.Format("Estimated/Specified Reflux Ratio: {0}", rr))

            compids = New ArrayList
            For Each compName As String In Vn
                compids.Add(compName)
            Next

            Dim T1, T2 As Double

            Select Case Me.ColumnType
                Case ColType.DistillationColumn
                    LSS(0) = distrate
                Case ColType.RefluxedAbsorber
                    LSS(0) = distrate
            End Select

            Select Case Me.ColumnType
                Case ColType.AbsorptionColumn
                    T1 = FT.First
                    T2 = FT.Last
                    If (T1 = 0.0) Then Throw New Exception(L10n.T("The absorber needs a feed stream connected to the first stage."))
                    If (T2 = 0.0) Then Throw New Exception(L10n.T("The absorber needs a feed stream connected to the last stage."))

                    'A condensable vapour fed at the bottom does not hold that stage at
                    'its own inlet temperature: it condenses, and the stage settles at
                    'the boiling point of the liquid running down. Steam fed 45 K above
                    'that otherwise starts the ramp far too hot, and the temperature
                    'update walks away from the answer rather than back to it.
                    '
                    'The anchor is the saturation temperature of the liquid feed's own
                    'solvent, not a bubble point of the mixture. A rigorous bubble point
                    'is useless here: dissolved CO2 and H2S at a few hundred ppm pull the
                    'answer down to 304 K - the critical temperature of CO2, which is
                    'what the calculation actually pins on - for a stream that boils at
                    '373 K. The stripped liquid leaving the bottom is essentially pure
                    'solvent, so the solvent's boiling point is the temperature that
                    'stage really approaches.
                    If firstF >= 0 AndAlso T2 > T1 Then
                        Try
                            Dim names = FlowSheet.SelectedCompounds.Keys.ToList()
                            Dim solvent As Integer = 0
                            For k As Integer = 1 To Math.Min(names.Count, fc(firstF).Length) - 1
                                If fc(firstF)(k) > fc(firstF)(solvent) Then solvent = k
                            Next
                            Dim Tsat = pp.AUX_TSATi(P(ns), names(solvent))
                            If Environment.GetEnvironmentVariable("DWSIM_COLUMN_TRACE") = "1" Then
                                Console.WriteLine(String.Format(
                                    "[col] absorber estimate: T1={0:F2} T2={1:F2} solvent='{2}' Tsat={3:F2}",
                                    T1, T2, names(solvent), Tsat))
                            End If
                            If Tsat > 0.0 AndAlso Not Double.IsNaN(Tsat) AndAlso
                               Not Double.IsInfinity(Tsat) AndAlso T2 > Tsat Then
                                T2 = Math.Max(Tsat, T1)
                            End If
                        Catch ex As Exception
                        End Try
                    End If
                Case ColType.ReboiledAbsorber
                    T1 = MathEx.Common.WgtAvg(F, FT)
                    T2 = T1
                Case ColType.RefluxedAbsorber
                    P(0) -= CondenserDeltaP
                    T1 = MathEx.Common.WgtAvg(F, FT)
                    T2 = T1
                Case ColType.DistillationColumn
                    If Not DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                        P(0) -= CondenserDeltaP
                    End If
                    If special Then
                        T1 = Tref
                    Else
                        Try
                            IObj?.SetCurrent()
                            If distVx.Sum > 0 Then
                                Dim fcalc = pp.CalculateEquilibrium(FlashCalculationType.PressureVaporFraction, P(0), 0, distVx, Nothing, FT.Max)
                                T1 = fcalc.CalculatedTemperature
                                distVy = distVx.MultiplyY(fcalc.Kvalues.Select(Function(k) Convert.ToDouble(IIf(Double.IsNaN(k), 0.0, k))).ToArray()).NormalizeY()
                            Else
                                If Specs("C").SType = ColumnSpec.SpecType.Temperature Then
                                    T1 = Specs("C").SpecValue.ConvertToSI(Specs("C").SpecUnit)
                                Else
                                    T1 = T(0)
                                End If
                            End If
                        Catch ex As Exception
                            T1 = FT.Where(Function(t_) t_ > 0.0).Min
                        End Try
                    End If
                    If special Then
                        T2 = Tref
                    Else
                        Try
                            IObj?.SetCurrent()
                            If rebVx.Sum > 0 Then
                                Dim fcalc = pp.CalculateEquilibrium(FlashCalculationType.PressureVaporFraction, P(ns), 0, rebVx, Nothing, FT.Max)
                                T2 = fcalc.CalculatedTemperature
                                rebVy = rebVx.MultiplyY(fcalc.Kvalues.Select(Function(k) Convert.ToDouble(IIf(Double.IsNaN(k), 0.0, k))).ToArray()).NormalizeY()
                            Else
                                If Specs("R").SType = ColumnSpec.SpecType.Temperature Then
                                    T2 = Specs("R").SpecValue.ConvertToSI(Specs("R").SpecUnit)
                                Else
                                    T2 = T(ns)
                                End If
                            End If
                        Catch ex As Exception
                            T2 = FT.Where(Function(t_) t_ > 0.0).Max
                        End Try
                    End If
            End Select

            For i = 0 To ns
                sum1(i) = 0
                For j = 0 To i
                    sum1(i) += F(j) - LSS(j) - VSS(j)
                Next
            Next

            pp.CurrentMaterialStream = pp.CurrentMaterialStream.Clone()
            pp.CurrentMaterialStream.SetPropertyPackageObject(pp)
            DirectCast(pp.CurrentMaterialStream, MaterialStream).SetFlowsheet(FlowSheet)
            DirectCast(pp.CurrentMaterialStream, MaterialStream).PreferredFlashAlgorithmTag = Me.PreferredFlashAlgorithmTag

            T(0) = T1
            T(ns) = T2

            Dim needsXYestimates As Boolean = False

            i = 0
            For Each st As Stage In Me.Stages
                eff(i) = StageEfficiencyForSolver(i)
                If Me.UseTemperatureEstimates And InitialEstimates.ValidateTemperatures() And Not ignoreuserestimates Then
                    T(i) = Me.InitialEstimates.StageTemps(i).Value
                Else
                    T(i) = (T2 - T1) * (i) / ns + T1
                End If
                If Me.UseVaporFlowEstimates And InitialEstimates.ValidateVaporFlows() And Not ignoreuserestimates Then
                    V(i) = Me.InitialEstimates.VapMolarFlows(i).Value
                Else
                    If i = 0 Then
                        Select Case Me.ColumnType
                            Case ColType.DistillationColumn
                                If DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                                    V(0) = vaprate
                                Else
                                    If Me.CondenserType = condtype.Total_Condenser Then
                                        V(0) = 0.0000000001
                                    Else
                                        V(0) = vaprate
                                    End If
                                End If
                            Case ColType.RefluxedAbsorber
                                If Me.CondenserType = condtype.Total_Condenser Then
                                    V(0) = 0.0000000001
                                Else
                                    V(0) = vaprate
                                End If
                            Case Else
                                V(0) = F(lastF)
                        End Select
                    Else
                        Select Case Me.ColumnType
                            Case ColType.DistillationColumn
                                If DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                                    V(i) = (rr + 1) * V(0) - F(0)
                                Else
                                    If Me.CondenserType = condtype.Partial_Condenser Then
                                        V(i) = (rr + 1) * (distrate + vaprate) - F(0)
                                    ElseIf Me.CondenserType = condtype.Full_Reflux Then
                                        V(i) = (rr + 1) * V(0) - F(0)
                                    Else
                                        V(i) = (rr + 1) * distrate - F(0)
                                    End If
                                End If
                            Case ColType.RefluxedAbsorber
                                V(i) = (rr + 1) * distrate - F(0) + V(0)
                            Case ColType.AbsorptionColumn
                                V(i) = F(lastF)
                            Case ColType.ReboiledAbsorber
                                V(i) = F(lastF)
                        End Select
                    End If
                End If
                If Me.UseLiquidFlowEstimates And InitialEstimates.ValidateLiquidFlows() And Not ignoreuserestimates Then
                    L(i) = Me.InitialEstimates.LiqMolarFlows(i).Value
                Else
                    If i = 0 Then
                        Select Case Me.ColumnType
                            Case ColType.DistillationColumn
                                If DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                                    L(0) = vaprate * rr
                                Else
                                    If Me.CondenserType = condtype.Partial_Condenser Then
                                        L(0) = (distrate + vaprate) * rr
                                    ElseIf Me.CondenserType = condtype.Full_Reflux Then
                                        L(0) = vaprate * rr
                                    Else
                                        L(0) = distrate * rr
                                    End If
                                End If
                            Case ColType.RefluxedAbsorber
                                If Me.CondenserType = condtype.Partial_Condenser Then
                                    L(0) = distrate * rr
                                ElseIf Me.CondenserType = condtype.Full_Reflux Then
                                    L(0) = vaprate * rr
                                Else
                                    L(0) = distrate * rr
                                End If
                            Case Else
                                L(0) = F(firstF)
                                If L(0) = 0 Then L(i) = 0.00001
                        End Select
                    Else
                        Select Case Me.ColumnType
                            Case ColType.DistillationColumn
                                If i < ns Then L(i) = V(i) + sum1(i) - V(0) Else L(i) = sum1(i) - V(0)
                            Case ColType.AbsorptionColumn
                                L(i) = F(firstF)
                        End Select
                        If L(i) = 0 Then L(i) = 0.00001
                    End If
                End If
                If Me.UseCompositionEstimates And InitialEstimates.ValidateCompositions() And Not ignoreuserestimates Then
                    j = 0
                    For Each par As Parameter In Me.InitialEstimates.LiqCompositions(i).Values
                        x(i)(j) = par.Value
                        j = j + 1
                    Next
                    j = 0
                    For Each par As Parameter In Me.InitialEstimates.VapCompositions(i).Values
                        y(i)(j) = par.Value
                        j = j + 1
                    Next
                    z(i) = zm
                    If pp.ShouldUseKvalueMethod3 Then
                        Kval(i) = pp.DW_CalcKvalue3(x(i).MultiplyConstY(L(i)), y(i).MultiplyConstY(V(i)), T(i), P(i))
                    ElseIf pp.ShouldUseKvalueMethod2 Then
                        Kval(i) = pp.DW_CalcKvalue(x(i).MultiplyConstY(L(i)).AddY(y(i).MultiplyConstY(V(i))), T(i), P(i))
                    Else
                        Kval(i) = pp.DW_CalcKvalue(x(i), y(i), T(i), P(i))
                    End If
                Else
                    IObj?.SetCurrent()
                    z(i) = zm
                    If rebVx.Sum > 0 And distVx.Sum > 0 Then
                        For j = 0 To nc - 1
                            x(i)(j) = distVx(j) + Convert.ToDouble(i) / Convert.ToDouble(ns) * (rebVx(j) - distVx(j))
                            y(i)(j) = distVy(j) + Convert.ToDouble(i) / Convert.ToDouble(ns) * (rebVy(j) - distVy(j))
                        Next
                        x(i) = x(i).NormalizeY
                        y(i) = y(i).NormalizeY
                        Kval(i) = pp.DW_CalcKvalue(x(i), y(i), T(i), P(i))
                    Else
                        For j = 0 To nc - 1
                            x(i)(j) = xtop(j) + Convert.ToDouble(i) / Convert.ToDouble(ns) * (xbot(j) - xtop(j))
                            y(i)(j) = ytop(j) + Convert.ToDouble(i) / Convert.ToDouble(ns) * (ybot(j) - ytop(j))
                        Next
                        x(i) = x(i).NormalizeY
                        y(i) = y(i).NormalizeY
                        If pp.ShouldUseKvalueMethod3 Then
                            Kval(i) = pp.DW_CalcKvalue(z(i), T(i), P(i))
                        ElseIf pp.ShouldUseKvalueMethod2 Then
                            Kval(i) = pp.DW_CalcKvalue(z(i), T(i), P(i))
                        Else
                            Kval(i) = pp.DW_CalcKvalue(x(i), y(i), T(i), P(i))
                        End If
                        If ColumnType = ColType.AbsorptionColumn Then
                            For j = 0 To nc - 1
                                x(i)(j) = (L(i) + V(i)) * z(i)(j) / (L(i) + V(i) * Kval(i)(j))
                                y(i)(j) = Kval(i)(j) * x(i)(j)
                            Next
                            x(i) = x(i).NormalizeY()
                            y(i) = y(i).NormalizeY()
                        Else
                            needsXYestimates = True
                        End If
                    End If
                    If llextractor And pp.AUX_CheckTrivial(Kval(i)) Then
                        Throw New Exception(L10n.T("Your column is configured as a Liquid-Liquid Extractor, but the Property Package / Flash Algorithm set associated with the column is unable to generate an initial estimate for two liquid phases. Please select a different set or change the Flash Algorithm's Stability Analysis parameters and try again."))
                    End If
                End If
                i = i + 1
            Next
            Select Case Me.ColumnType
                Case ColType.DistillationColumn
                    Q(0) = 0
                    Q(ns) = 0
                Case ColType.ReboiledAbsorber
                    Q(ns) = 0
                Case ColType.RefluxedAbsorber
                    Q(0) = 0
            End Select

            IObj?.Paragraphs.Add(String.Format("Estimated/Specified Temperature Profile: {0}", T.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Estimated/Specified Interstage Liquid Flow Rate: {0} mol/s", L.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Estimated/Specified Interstage Vapor/Liquid2 Flow Rate: {0} mol/s", V.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Estimated/Specified Liquid Side Draw Rate: {0} mol/s", LSS.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Estimated/Specified Vapor/Liquid2 Side Draw Rate: {0} mol/s", VSS.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Estimated/Specified Heat Added/Removed Profile: {0} kW", Q.ToMathArrayString))

            Dim L1trials, L2trials As New List(Of Double())
            Dim x1trials, x2trials As New List(Of Double()())

            If Not llextractor Then

                If needsXYestimates Then

                    LSS(0) = 0
                    VSS(0) = 0
                    LSS(ns) = 0

                    Dim sumLSS = LSS.Sum
                    Dim sumVSS = VSS.Sum

                    VSS(0) = vaprate
                    LSS(0) = distrate
                    LSS(ns) = sumF - LSS(0) - sumLSS - sumVSS - V(0)

                    'For i = 0 To ns
                    '    Dim sflash As Object() = pp.FlashBase.Flash_PT(zm, P(i), T(i), pp)
                    '    x(i) = sflash(2)
                    '    y(i) = sflash(3)
                    '    Kval(i) = sflash(9)
                    'Next

                    'LSS(0) = 0
                    VSS(0) = 0
                    LSS(ns) = 0

                End If

            Else

                If Not UseCompositionEstimates Or Not UseLiquidFlowEstimates Or Not UseVaporFlowEstimates Then

                    'll extractor
                    Dim L1, L2, Vx1(), Vx2() As Double
                    Dim trialcomp As Double() = zm.Clone
                    For counter As Integer = 0 To 100
                        Dim flashresult = pp.FlashBase.Flash_PT(trialcomp, P.Average, T.Average, pp)
                        L1 = flashresult(0)
                        L2 = flashresult(5)
                        Vx1 = flashresult(2)
                        Vx2 = flashresult(6)
                        If L2 > 0.0 Then
                            Dim L1t, L2t As New List(Of Double)
                            Dim xt1, xt2 As New List(Of Double())
                            For i = 0 To Stages.Count - 1
                                If UseLiquidFlowEstimates Then
                                    L1t.Add(L(i))
                                Else
                                    L1t.Add(F.Sum * L1)
                                End If
                                If UseVaporFlowEstimates Then
                                    L2t.Add(V(i))
                                Else
                                    L2t.Add(F.Sum * L2)
                                End If
                                If UseCompositionEstimates Then
                                    xt1.Add(x(i).Clone)
                                    xt2.Add(y(i).Clone)
                                Else
                                    xt1.Add(Vx1)
                                    xt2.Add(Vx2)
                                End If
                            Next
                            L1trials.Add(L1t.ToArray())
                            L2trials.Add(L2t.ToArray())
                            x1trials.Add(xt1.ToArray())
                            x2trials.Add(xt2.ToArray())
                        End If
                        Dim rnd As New Random(counter)
                        'random trials only over the compounds in the column feed (same draws when all are present)
                        trialcomp = Enumerable.Repeat(0, nc).Select(Function(d, jj) rnd.NextDouble() * If(zm(jj) <> 0.0, 1.0, 0.0)).ToArray
                        trialcomp = trialcomp.NormalizeY
                    Next

                    trialcomp = zm.Clone
                    Dim lle As New PropertyPackages.Auxiliary.FlashAlgorithms.SimpleLLE()
                    For counter As Integer = 0 To 100
                        Dim flashresult = lle.Flash_PT(trialcomp, P.Average, T.Average, pp)
                        L1 = flashresult(0)
                        L2 = flashresult(5)
                        Vx1 = flashresult(2)
                        Vx2 = flashresult(6)
                        If L2 > 0.0 And Vx1.SubtractY(Vx2).AbsSqrSumY > 0.001 Then
                            Dim L1t, L2t As New List(Of Double)
                            Dim xt1, xt2 As New List(Of Double())
                            For i = 0 To Stages.Count - 1
                                If UseLiquidFlowEstimates Then
                                    L1t.Add(L(i))
                                Else
                                    L1t.Add(F.Sum * L1)
                                End If
                                If UseVaporFlowEstimates Then
                                    L2t.Add(V(i))
                                Else
                                    L2t.Add(F.Sum * L2)
                                End If
                                If UseCompositionEstimates Then
                                    xt1.Add(x(i))
                                    xt2.Add(y(i))
                                Else
                                    xt1.Add(Vx1)
                                    xt2.Add(Vx2)
                                End If
                            Next
                            L1trials.Add(L1t.ToArray())
                            L2trials.Add(L2t.ToArray())
                            x1trials.Add(xt1.ToArray())
                            x2trials.Add(xt2.ToArray())
                        End If
                        Dim rnd As New Random(counter)
                        'random trials only over the compounds in the column feed (same draws when all are present)
                        trialcomp = Enumerable.Repeat(0, nc).Select(Function(d, jj) rnd.NextDouble() * If(zm(jj) <> 0.0, 1.0, 0.0)).ToArray
                        trialcomp = trialcomp.NormalizeY
                    Next

                Else

                    Dim L1t, L2t As New List(Of Double)
                    Dim xt1, xt2 As New List(Of Double())
                    For i = 0 To Stages.Count - 1
                        L1t.Add(L(i))
                        L2t.Add(V(i))
                        xt1.Add(x(i).Clone)
                        xt2.Add(y(i).Clone)
                    Next
                    L1trials.Add(L1t.ToArray())
                    L2trials.Add(L2t.ToArray())
                    x1trials.Add(xt1.ToArray())
                    x2trials.Add(xt2.ToArray())

                End If

            End If

            IObj?.Paragraphs.Add("<h2>Column Specifications</h2>")

            IObj?.Paragraphs.Add("Processing Specs...")

            'process specifications
            For Each sp As Auxiliary.SepOps.ColumnSpec In Me.Specs.Values
                If sp.SType = ColumnSpec.SpecType.Component_Fraction Or
              sp.SType = ColumnSpec.SpecType.Component_Mass_Flow_Rate Or
              sp.SType = ColumnSpec.SpecType.Component_Molar_Flow_Rate Or
              sp.SType = ColumnSpec.SpecType.Component_Recovery Then
                    sp.ComponentIndex = Vn.IndexOf(sp.ComponentID)
                End If
                If sp.StageNumber = -1 And sp.SpecValue = Me.DistillateFlowRate Then
                    sumF = 0
                    Dim sumLSS As Double = 0
                    Dim sumVSS As Double = 0
                    For i = 0 To ns
                        sumF += F(i)
                        sumLSS += LSS(i)
                        sumVSS += VSS(i)
                    Next
                    sp.SpecValue = sumF - sumLSS - sumVSS - V(0)
                    sp.StageNumber = 0
                End If
                IObj?.Paragraphs.Add(String.Format("Spec Type: {0}", [Enum].GetName(sp.SType.GetType, sp.SType)))
                IObj?.Paragraphs.Add(String.Format("Spec Value: {0}", sp.SpecValue))
                IObj?.Paragraphs.Add(String.Format("Spec Stage: {0}", sp.StageNumber))
                IObj?.Paragraphs.Add(String.Format("Spec Units: {0}", sp.SpecUnit))
                IObj?.Paragraphs.Add(String.Format("Compound (if applicable): {0}", sp.ComponentID))
            Next

            IObj?.Close()

            If Me.ColumnType = ColType.DistillationColumn Then

                Dim tridiag = WangHenkeMethod2.RunTridiagonal(Me, F, V, Q, L, HF, VSS, LSS, Kval, x, y, z, fc,
                                                              T, P, CondenserType, ns, nc, ColumnType, PropertyPackage, Specs)

                'Return New Object() {Tj, Vj, Lj, VSSj, LSSj, yc, xc, K, Q}

                V = tridiag(1)
                L = tridiag(2)
                y = tridiag(5)
                x = tridiag(6)

            End If


            Dim solverinput As New ColumnSolverInputData

            With solverinput
                .ColumnObject = Me
                .StageTemperatures = T.ToList
                .StagePressures = P.ToList
                .StageHeats = Q.ToList
                .StageEfficiencies = eff.ToList
                .ComponentEfficiencies = ComponentEfficienciesForSolver()
                .NumberOfCompounds = nc
                .NumberOfStages = ns
                .ColumnType = ColumnType
                .CondenserSpec = Specs("C")
                .ReboilerSpec = Specs("R")
                .CondenserType = CondenserType
                .FeedCompositions = fc.ToList
                .FeedEnthalpies = HF.ToList
                .FeedFlows = F.ToList
                .VaporCompositions = y.ToList
                .VaporFlows = V.ToList
                .VaporSideDraws = VSS.ToList
                .LiquidCompositions = x.ToList
                .LiquidFlows = L.ToList
                .LiquidSideDraws = LSS.ToList
                .Kvalues = Kval.ToList()
                .MaximumIterations = maxits
                .Tolerances = tol.ToList
                .OverallCompositions = z.ToList
                .L1trials = L1trials
                .L2trials = L2trials
                .x1trials = x1trials
                .x2trials = x2trials
                If TypeOf Me Is DistillationColumn Then
                    .SubcoolingDeltaT = DirectCast(Me, DistillationColumn).TotalCondenserSubcoolingDeltaT
                End If
            End With

            Return solverinput

        End Function

        ''' <summary>
        ''' Generates initial estimates for column solvers with improved robustness relative to
        ''' GetSolverInputData_New. Key improvements:
        '''  1. Reflux ratio estimated from relative volatility (Underwood-simplified) instead of hard-coded values.
        '''  2. Condenser/reboiler temperatures from bubble/dew-point of overall feed composition, not from
        '''     a secondary flash at an arbitrary (and potentially invalid) temperature.
        '''  3. ytop taken from the same equilibrium result used to compute T1 and xtop (no inconsistency).
        '''  4. Compositions for non-component specs computed via per-stage PT flash using the accumulated
        '''     feed composition at each stage (no empty x/y arrays, consistent K-values).
        '''  5. All internal vapor and liquid flows clamped above a physical minimum (0.1 % of sumF).
        '''  6. L(i>0) properly estimated for ReboiledAbsorber and RefluxedAbsorber column types.
        '''  7. Absorber T1/T2 derived from the first/last non-zero feed temperature rather than FT(0)/FT(ns).
        '''  8. Special-case Ethanol/Water flag removed; thermodynamic equilibrium is used unconditionally.
        ''' </summary>
        Public Overridable Function GetSolverInputData_Robust(Optional ByVal ignoreuserestimates As Boolean = False) As ColumnSolverInputData

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()
            Inspector.Host.CheckAndAdd(IObj, "", "Calculate", If(GraphicObject IsNot Nothing, GraphicObject.Tag, "Temporary Object") & " (" & GetDisplayName() & ")", GetDisplayName() & " Initial Estimates (Robust)", True)
            IObj?.SetCurrent()

            Me.Validate()
            Me.CheckConnPos()

            '---------------------------------------------------------------------
            ' 1. Basic setup
            '---------------------------------------------------------------------

            Dim llextractor As Boolean = False
            Dim myabs As AbsorptionColumn = TryCast(Me, AbsorptionColumn)
            If myabs IsNot Nothing Then
                llextractor = (CType(Me, AbsorptionColumn).OperationMode = AbsorptionColumn.OpMode.Extractor)
            End If

            Dim Vn = FlowSheet.SelectedCompounds.Keys.ToList()
            Dim pp As PropertyPackages.PropertyPackage = Me.PropertyPackage

            Dim nc As Integer = Me.FlowSheet.SelectedCompounds.Count
            Dim ns As Integer = Me.Stages.Count - 1
            Dim maxits As Integer = Me.MaxIterations

            Dim tol(4) As Double
            tol(0) = Me.InternalLoopTolerance
            tol(1) = Me.ExternalLoopTolerance

            Dim F(ns), Q(ns), V(ns), L(ns), VSS(ns), LSS(ns), HF(ns), T(ns), FT(ns), P(ns), eff(ns),
                distrate, rr, vaprate As Double

            Dim x(ns)() As Double, y(ns)() As Double, z(ns)() As Double, fc(ns)() As Double
            Dim Kval(ns)() As Double

            Dim i As Integer, j As Integer
            For i = 0 To ns
                Array.Resize(x(i), nc)
                Array.Resize(y(i), nc)
                Array.Resize(fc(i), nc)
                Array.Resize(z(i), nc)
                Array.Resize(Kval(i), nc)
            Next

            '---------------------------------------------------------------------
            ' 2. Pressure profile
            '---------------------------------------------------------------------

            If Not Double.IsNaN(ColumnPressureDrop) Then
                For i = 1 To ns
                    Stages(i).P = Stages(0).P + Convert.ToDouble(i) / Convert.ToDouble(ns) * ColumnPressureDrop
                Next
            Else
                'A NaN column pressure drop is the sentinel for a custom per-stage pressure profile.
                'Files saved before the stage pressures were always initialised can carry zeroed
                'ones; repair any invalid stage pressure to the top-stage pressure so the flashes do
                'not divide by a zero pressure and blow the column up to NaN.
                For i = 1 To ns
                    If Stages(i).P <= 0.0 OrElse Double.IsNaN(Stages(i).P) Then Stages(i).P = Stages(0).P
                Next
            End If
            i = 0
            For Each st As Stage In Me.Stages
                P(i) = st.P
                i += 1
            Next

            '---------------------------------------------------------------------
            ' 3. Collect feed data from connected streams
            '---------------------------------------------------------------------

            Dim sumcf(nc - 1), sumF, zm(nc - 1) As Double
            Dim firstF As Integer = -1
            Dim lastF As Integer = -1

            For Each ms As StreamInformation In Me.MaterialStreams.Values
                Select Case ms.StreamBehavior
                    Case StreamInformation.Behavior.Feed
                        Dim stream As MaterialStream = FlowSheet.SimulationObjects(ms.StreamID)
                        pp.CurrentMaterialStream = stream
                        Dim si = StageIndex(ms.AssociatedStage)
                        MixFeedIntoStage(stream, si, F, HF, FT, fc, z, sumcf)
                        sumF += stream.Phases(0).Properties.molarflow.GetValueOrDefault
                    Case StreamInformation.Behavior.Sidedraw
                        If ms.StreamPhase = StreamInformation.Phase.V Then
                            VSS(StageIndex(ms.AssociatedStage)) = ms.FlowRate.Value
                        Else
                            LSS(StageIndex(ms.AssociatedStage)) = ms.FlowRate.Value
                        End If
                    Case StreamInformation.Behavior.InterExchanger
                        Q(StageIndex(ms.AssociatedStage)) = -DirectCast(FlowSheet.SimulationObjects(ms.StreamID), Streams.EnergyStream).EnergyFlow.GetValueOrDefault
                End Select
            Next
            For Each ms As StreamInformation In Me.EnergyStreams.Values
                If ms.StreamBehavior = StreamInformation.Behavior.InterExchanger Then
                    Q(StageIndex(ms.AssociatedStage)) = -DirectCast(FlowSheet.SimulationObjects(ms.StreamID), Streams.EnergyStream).EnergyFlow.GetValueOrDefault
                End If
            Next

            vaprate = SystemsOfUnits.Converter.ConvertToSI(Me.VaporFlowRateUnit, Me.VaporFlowRate)

            'firstF/lastF are the topmost and bottom-most fed stages. Both are found
            'by scanning the stages: taking firstF from the order the feeds happen to
            'sit in MaterialStreams makes the initial liquid traffic depend on the
            'order they were connected in, which for an absorber fed liquid at the top
            'and gas at the bottom can start L off at the gas rate.
            For i = 0 To ns
                If F(i) <> 0 Then
                    firstF = i
                    Exit For
                End If
            Next

            For i = ns To 0 Step -1
                If F(i) <> 0 Then
                    lastF = i
                    Exit For
                End If
            Next

            For i = 0 To nc - 1
                zm(i) = sumcf(i) / Math.Max(sumF, 1.0E-20)
            Next

            Dim mwf = pp.AUX_MMM(zm)
            Dim Vprops = pp.DW_GetConstantProperties()

            '---------------------------------------------------------------------
            ' 4. Cumulative feed / sidestream balance
            '---------------------------------------------------------------------

            Dim sum1(ns), sum0_ As Double
            sum0_ = 0
            For i = 0 To ns
                sum1(i) = 0
                For j = 0 To i
                    sum1(i) += F(j) - LSS(j) - VSS(j)
                Next
                sum0_ += LSS(i) + VSS(i)
            Next

            '---------------------------------------------------------------------
            ' 5. Reference flash at feed conditions for K-values and alpha
            '---------------------------------------------------------------------

            Dim Tref As Double = FT.Where(Function(ti) ti > 0).Average
            Dim Pref As Double = Stages.Select(Function(s) s.P).Average

            Dim feedFlash As Object() = pp.FlashBase.Flash_PT(zm, Pref, Tref, pp)
            Dim Kref As Double() = DirectCast(feedFlash(9), Double())

            '---------------------------------------------------------------------
            ' 6. IMPROVED: reflux ratio from relative volatility (Underwood-simplified)
            '---------------------------------------------------------------------

            rr = 2.5
            If TypeOf Me Is DistillationColumn Then
                If DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                    rr = 3.0
                Else
                    If Me.Specs("C").SType = ColumnSpec.SpecType.Stream_Ratio Then
                        rr = Me.Specs("C").SpecValue
                    Else
                        ' Sort components by K-value; alpha = K_lightest / K_2nd-lightest
                        ' rr ~ alpha / (alpha - 1), then scale by Gilliland factor 1.3
                        If nc >= 2 Then
                            'rank only the compounds in the column feed: one at zero in every feed carries whatever
                            'K its model gives at zero fraction and would set alpha (all of them if fewer than two)
                            Dim allK = Kref.Select(Function(k, idx) New With {.K = k, .Idx = idx}).
                                              OrderByDescending(Function(e) e.K).ToArray()
                            Dim sortedK = allK.Where(Function(e) zm(e.Idx) <> 0.0).ToArray()
                            If sortedK.Length < 2 Then sortedK = allK
                            Dim K1 = Math.Max(sortedK(0).K, 0.0000000001)
                            Dim K2 = Math.Max(sortedK(1).K, 0.0000000001)
                            Dim alpha_lk As Double = K1 / K2
                            Dim rr_min As Double
                            If alpha_lk > 1.05 Then
                                rr_min = alpha_lk / (alpha_lk - 1.0)
                            Else
                                rr_min = 10.0  ' near-azeotrope: use high reflux
                            End If
                            rr = Math.Min(1.3 * rr_min, 20.0)
                            rr = Math.Max(rr, 1.2)
                        End If
                    End If
                End If
            End If

            If InitialEstimates.RefluxRatio IsNot Nothing And
               UseVaporFlowEstimates And UseLiquidFlowEstimates Then
                rr = InitialEstimates.RefluxRatio
            End If

            '---------------------------------------------------------------------
            ' 7. Product flow rate estimates from column specifications
            '    (identical logic to GetSolverInputData)
            '---------------------------------------------------------------------

            Dim distVx(nc - 1), rebVx(nc - 1), distVy(nc - 1), rebVy(nc - 1) As Double
            Dim hamount As Double = 0.0

            Select Case Specs("R").SType
                Case ColumnSpec.SpecType.Component_Fraction
                    Dim cname = Specs("R").ComponentID
                    Dim cvalue = Specs("R").SpecValue
                    Dim cindex = Vn.IndexOf(cname)
                    rebVx(cindex) = cvalue * zm(cindex) * sumF
                    hamount = cvalue * zm(cindex) * sumF
                    For i = 0 To nc - 1
                        If Kref(i) < Kref(cindex) Then
                            hamount += sumF * zm(i)
                            rebVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            rebVx(i) = 0.0
                        End If
                    Next
                    rebVx = rebVx.NormalizeY()
                Case ColumnSpec.SpecType.Component_Mass_Flow_Rate
                    Dim cname = Specs("R").ComponentID
                    Dim cvalue = Specs("R").SpecValue
                    Dim cunits = Specs("R").SpecUnit
                    Dim cindex = Vn.IndexOf(cname)
                    Dim camount = cvalue.ConvertToSI(cunits) / Vprops(cindex).Molar_Weight * 1000
                    hamount = camount
                    rebVx(cindex) = camount
                    For i = 0 To nc - 1
                        If Kref(i) < Kref(cindex) Then
                            hamount += sumF * zm(i)
                            rebVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            rebVx(i) = 0.0
                        End If
                    Next
                    rebVx = rebVx.NormalizeY()
                Case ColumnSpec.SpecType.Component_Molar_Flow_Rate
                    Dim cname = Specs("R").ComponentID
                    Dim cvalue = Specs("R").SpecValue
                    Dim cunits = Specs("R").SpecUnit
                    Dim cindex = Vn.IndexOf(cname)
                    Dim camount = cvalue.ConvertToSI(cunits)
                    hamount = camount
                    rebVx(cindex) = camount
                    For i = 0 To nc - 1
                        If Kref(i) < Kref(cindex) Then
                            hamount += sumF * zm(i)
                            rebVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            rebVx(i) = 0.0
                        End If
                    Next
                    rebVx = rebVx.NormalizeY()
                Case ColumnSpec.SpecType.Component_Recovery
                    Dim cname = Specs("R").ComponentID
                    Dim cvalue = Specs("R").SpecValue
                    Dim cindex = Vn.IndexOf(cname)
                    Dim camount = sumF * zm(cindex) * cvalue / 100
                    hamount = camount
                    rebVx(cindex) = camount
                    For i = 0 To nc - 1
                        If Kref(i) < Kref(cindex) Then
                            hamount += sumF * zm(i)
                            rebVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            rebVx(i) = 0.0
                        End If
                    Next
                    rebVx = rebVx.NormalizeY()
                Case ColumnSpec.SpecType.Product_Mass_Flow_Rate
                    If TypeOf Me Is DistillationColumn AndAlso DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                        vaprate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) / mwf * 1000 - sum0_
                        distrate = 0.0
                    Else
                        If Me.CondenserType = condtype.Full_Reflux Then
                            vaprate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) / mwf * 1000 - sum0_
                            distrate = 0.0
                        ElseIf Me.CondenserType = condtype.Partial_Condenser Then
                            If Me.Specs("C").SType = ColumnSpec.SpecType.Product_Molar_Flow_Rate Then
                                distrate = SystemsOfUnits.Converter.ConvertToSI(Me.Specs("C").SpecUnit, Me.Specs("C").SpecValue)
                            Else
                                distrate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) / mwf * 1000 - sum0_ - vaprate
                            End If
                        Else
                            distrate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) / mwf * 1000 - sum0_
                            vaprate = 0.0
                        End If
                    End If
                Case ColumnSpec.SpecType.Product_Molar_Flow_Rate
                    If TypeOf Me Is DistillationColumn AndAlso DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                        vaprate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) - sum0_
                        distrate = 0.0
                    Else
                        If Me.CondenserType = condtype.Full_Reflux Then
                            vaprate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) - sum0_
                            distrate = 0.0
                        ElseIf Me.CondenserType = condtype.Partial_Condenser Then
                            If Me.Specs("C").SType = ColumnSpec.SpecType.Product_Molar_Flow_Rate Then
                                distrate = SystemsOfUnits.Converter.ConvertToSI(Me.Specs("C").SpecUnit, Me.Specs("C").SpecValue)
                            Else
                                distrate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) - sum0_ - vaprate
                            End If
                        Else
                            distrate = sumF - SystemsOfUnits.Converter.ConvertToSI(Me.Specs("R").SpecUnit, Me.Specs("R").SpecValue) - sum0_
                            vaprate = 0.0
                        End If
                    End If
                Case ColumnSpec.SpecType.Feed_Recovery
                    Dim cvalue = Specs("R").SpecValue / 100.0
                    Dim pval = sumF * cvalue
                    If TypeOf Me Is DistillationColumn AndAlso DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                        vaprate = sumF - pval - sum0_
                        distrate = 0.0
                    Else
                        If Me.CondenserType = condtype.Full_Reflux Then
                            vaprate = sumF - pval - sum0_
                            distrate = 0.0
                        ElseIf Me.CondenserType = condtype.Partial_Condenser Then
                            If Me.Specs("C").SType = ColumnSpec.SpecType.Product_Molar_Flow_Rate Then
                                distrate = SystemsOfUnits.Converter.ConvertToSI(Me.Specs("C").SpecUnit, Me.Specs("C").SpecValue)
                            Else
                                distrate = sumF - pval - sum0_ - vaprate
                            End If
                        Else
                            distrate = sumF - pval - sum0_
                            vaprate = 0.0
                        End If
                    End If
                Case Else
                    If TypeOf Me Is DistillationColumn AndAlso DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                        vaprate = (sumF - sum0_) / 2
                        distrate = 0.0
                    Else
                        If Me.CondenserType = condtype.Full_Reflux Then
                            vaprate = sumF / 2 - sum0_
                        Else
                            distrate = sumF / 2 - sum0_ - vaprate
                        End If
                    End If
            End Select

            Select Case Specs("R").SType
                Case ColumnSpec.SpecType.Component_Mass_Flow_Rate,
                     ColumnSpec.SpecType.Component_Molar_Flow_Rate,
                     ColumnSpec.SpecType.Component_Recovery,
                     ColumnSpec.SpecType.Component_Fraction
                    If TypeOf Me Is DistillationColumn AndAlso DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                        vaprate = (sumF - sum0_) / 2
                        distrate = 0.0
                    Else
                        If Me.CondenserType = condtype.Full_Reflux Then
                            vaprate = sumF - hamount - sum0_
                            distrate = 0.0
                        ElseIf Me.CondenserType = condtype.Partial_Condenser Then
                            If Me.Specs("C").SType = ColumnSpec.SpecType.Product_Molar_Flow_Rate Then
                                distrate = SystemsOfUnits.Converter.ConvertToSI(Me.Specs("C").SpecUnit, Me.Specs("C").SpecValue)
                            Else
                                distrate = sumF - hamount - sum0_ - vaprate
                            End If
                        Else
                            distrate = sumF - hamount - sum0_
                            vaprate = 0.0
                        End If
                    End If
            End Select

            If InitialEstimates.VaporProductFlowRate IsNot Nothing And UseVaporFlowEstimates And Not ignoreuserestimates Then
                vaprate = InitialEstimates.VaporProductFlowRate
            End If
            If InitialEstimates.DistillateFlowRate IsNot Nothing And UseLiquidFlowEstimates And Not ignoreuserestimates Then
                distrate = InitialEstimates.DistillateFlowRate
            End If

            If TypeOf Me Is DistillationColumn AndAlso DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                distrate = 0.0
            Else
                If Me.CondenserType = condtype.Full_Reflux Then
                    distrate = 0.0
                ElseIf Me.CondenserType = condtype.Partial_Condenser Then
                Else
                    vaprate = 0.0
                End If
            End If

            ' distVx from condenser spec
            Dim lamount As Double = 0.0
            Select Case Specs("C").SType
                Case ColumnSpec.SpecType.Component_Fraction
                    Dim cname = Specs("C").ComponentID
                    Dim cvalue = Specs("C").SpecValue
                    Dim cindex = Vn.IndexOf(cname)
                    lamount = cvalue * zm(cindex) * sumF
                    distVx(cindex) = cvalue * zm(cindex) * sumF
                    For i = 0 To nc - 1
                        If Kref(i) > Kref(cindex) Then
                            lamount += sumF * zm(i)
                            distVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            distVx(i) = 0.0
                        End If
                    Next
                    distVx = distVx.NormalizeY()
                Case ColumnSpec.SpecType.Component_Mass_Flow_Rate
                    Dim cname = Specs("C").ComponentID
                    Dim cvalue = Specs("C").SpecValue
                    Dim cunits = Specs("C").SpecUnit
                    Dim cindex = Vn.IndexOf(cname)
                    Dim camount = cvalue.ConvertToSI(cunits) / Vprops(cindex).Molar_Weight * 1000
                    lamount = camount
                    distVx(cindex) = camount
                    For i = 0 To nc - 1
                        If Kref(i) > Kref(cindex) Then
                            lamount += sumF * zm(i)
                            distVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            distVx(i) = 0.0
                        End If
                    Next
                    distVx = distVx.NormalizeY()
                Case ColumnSpec.SpecType.Component_Molar_Flow_Rate
                    Dim cname = Specs("C").ComponentID
                    Dim cvalue = Specs("C").SpecValue
                    Dim cunits = Specs("C").SpecUnit
                    Dim cindex = Vn.IndexOf(cname)
                    Dim camount = cvalue.ConvertToSI(cunits)
                    lamount = camount
                    distVx(cindex) = camount
                    For i = 0 To nc - 1
                        If Kref(i) > Kref(cindex) Then
                            lamount += sumF * zm(i)
                            distVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            distVx(i) = 0.0
                        End If
                    Next
                    distVx = distVx.NormalizeY()
                Case ColumnSpec.SpecType.Component_Recovery
                    Dim cname = Specs("C").ComponentID
                    Dim cvalue = Specs("C").SpecValue
                    Dim cindex = Vn.IndexOf(cname)
                    Dim camount = sumF * zm(cindex) * cvalue / 100
                    lamount = camount
                    distVx(cindex) = camount
                    For i = 0 To nc - 1
                        If Kref(i) > Kref(cindex) Then
                            lamount += sumF * zm(i)
                            distVx(i) = sumF * zm(i)
                        ElseIf i <> cindex Then
                            distVx(i) = 0.0
                        End If
                    Next
                    distVx = distVx.NormalizeY()
            End Select

            '---------------------------------------------------------------------
            ' 8. IMPROVED: condenser (T1) and reboiler (T2) temperature estimates
            '---------------------------------------------------------------------

            Dim T1, T2 As Double
            Dim xtop(nc - 1), ytop(nc - 1), xbot(nc - 1), ybot(nc - 1) As Double

            Select Case Me.ColumnType

                Case ColType.AbsorptionColumn
                    ' IMPROVED: use first/last non-zero feed temperature (not FT(0)/FT(ns))
                    T1 = FT.FirstOrDefault(Function(tx) tx > 0)
                    T2 = FT.LastOrDefault(Function(tx) tx > 0)
                    If T1 = 0.0 Then Throw New Exception(L10n.T("The absorber needs at least one feed stream connected."))
                    If T2 = 0.0 Then T2 = T1

                Case ColType.ReboiledAbsorber
                    T1 = MathEx.Common.WgtAvg(F, FT)
                    T2 = T1

                Case ColType.RefluxedAbsorber
                    P(0) -= CondenserDeltaP
                    T1 = MathEx.Common.WgtAvg(F, FT)
                    T2 = T1

                Case ColType.DistillationColumn
                    If Not DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                        P(0) -= CondenserDeltaP
                    End If

                    ' T1: condenser temperature
                    Try
                        IObj?.SetCurrent()
                        If distVx.Sum > 0 Then
                            ' Component spec available: bubble-point of estimated distillate
                            Dim fcalc = pp.CalculateEquilibrium(FlashCalculationType.PressureVaporFraction, P(0), 0, distVx, Nothing, Tref)
                            T1 = fcalc.CalculatedTemperature
                            ' IMPROVED: ytop from same result (not from a separate fflash)
                            Dim safeK = fcalc.Kvalues.Select(Function(k) Convert.ToDouble(IIf(Double.IsNaN(k), 0.0, k))).ToArray()
                            distVy = distVx.MultiplyY(safeK).NormalizeY()
                            xtop = distVx.Clone()
                            ytop = distVy.Clone()
                        Else
                            If Specs("C").SType = ColumnSpec.SpecType.Temperature Then
                                T1 = Specs("C").SpecValue.ConvertToSI(Specs("C").SpecUnit)
                            Else
                                ' Bubble-point of overall feed composition at condenser pressure
                                T1 = pp.DW_CalcBubT(zm, P(0), FT.MinY_NonZero())(4)
                            End If
                            ' xtop/ytop from flash at T1
                            Dim topFlash = pp.CalculateEquilibrium(FlashCalculationType.PressureVaporFraction, P(0), 0.1, zm, Nothing, T1)
                            xtop = topFlash.GetLiquidPhase1MoleFractions()
                            ytop = topFlash.GetVaporPhaseMoleFractions()
                            If ytop Is Nothing OrElse ytop.Sum = 0 Then ytop = xtop.Clone()
                        End If
                    Catch
                        T1 = FT.Where(Function(t_) t_ > 0.0).Min
                        xtop = zm.Clone()
                        ytop = zm.Clone()
                    End Try

                    ' T2: reboiler temperature
                    Try
                        IObj?.SetCurrent()
                        If rebVx.Sum > 0 Then
                            ' Component spec available: bubble-point of estimated bottoms
                            Dim fcalc = pp.CalculateEquilibrium(FlashCalculationType.PressureVaporFraction, P(ns), 0, rebVx, Nothing, Tref)
                            T2 = fcalc.CalculatedTemperature
                            Dim safeK = fcalc.Kvalues.Select(Function(k) Convert.ToDouble(IIf(Double.IsNaN(k), 0.0, k))).ToArray()
                            rebVy = rebVx.MultiplyY(safeK).NormalizeY()
                            xbot = rebVx.Clone()
                            ybot = rebVy.Clone()
                        Else
                            If Specs("R").SType = ColumnSpec.SpecType.Temperature Then
                                T2 = Specs("R").SpecValue.ConvertToSI(Specs("R").SpecUnit)
                            Else
                                ' Dew-point of overall feed composition at reboiler pressure
                                T2 = pp.DW_CalcDewT(zm, P(ns), FT.Max)(4)
                            End If
                            Dim botFlash = pp.CalculateEquilibrium(FlashCalculationType.PressureVaporFraction, P(ns), 0.9, zm, Nothing, T2)
                            xbot = botFlash.GetLiquidPhase1MoleFractions()
                            ybot = botFlash.GetVaporPhaseMoleFractions()
                            If xbot Is Nothing OrElse xbot.Sum = 0 Then xbot = zm.Clone()
                        End If
                    Catch
                        T2 = FT.Where(Function(t_) t_ > 0.0).Max
                        xbot = zm.Clone()
                        ybot = zm.Clone()
                    End Try

            End Select

            ' Assign distillate side-draw
            Select Case Me.ColumnType
                Case ColType.DistillationColumn
                    LSS(0) = distrate
                Case ColType.RefluxedAbsorber
                    LSS(0) = distrate
            End Select

            ' Recompute sum1 after LSS(0) is set
            For i = 0 To ns
                sum1(i) = 0
                For j = 0 To i
                    sum1(i) += F(j) - LSS(j) - VSS(j)
                Next
            Next

            ' Clone pp stream for calculations
            pp.CurrentMaterialStream = pp.CurrentMaterialStream.Clone()
            pp.CurrentMaterialStream.SetPropertyPackageObject(pp)
            DirectCast(pp.CurrentMaterialStream, MaterialStream).SetFlowsheet(FlowSheet)
            DirectCast(pp.CurrentMaterialStream, MaterialStream).PreferredFlashAlgorithmTag = Me.PreferredFlashAlgorithmTag

            T(0) = T1
            T(ns) = T2

            '---------------------------------------------------------------------
            ' 9. Stage profiles: T, V, L, x, y, K
            '---------------------------------------------------------------------

            compids = New ArrayList
            For Each compName As String In Vn
                compids.Add(compName)
            Next

            ' Minimum physical flow to prevent zeros/negatives
            Dim minFlow As Double = Math.Max(sumF * 0.001, 0.00000001)

            Dim needsXYestimates As Boolean = False

            i = 0
            For Each st As Stage In Me.Stages
                eff(i) = StageEfficiencyForSolver(i)

                ' Temperature profile: linear interpolation between T1 and T2
                If Me.UseTemperatureEstimates And InitialEstimates.ValidateTemperatures() And Not ignoreuserestimates Then
                    T(i) = Me.InitialEstimates.StageTemps(i).Value
                Else
                    T(i) = T1 + (T2 - T1) * Convert.ToDouble(i) / Convert.ToDouble(ns)
                End If

                ' Vapor flow profile
                If Me.UseVaporFlowEstimates And InitialEstimates.ValidateVaporFlows() And Not ignoreuserestimates Then
                    V(i) = Me.InitialEstimates.VapMolarFlows(i).Value
                Else
                    If i = 0 Then
                        Select Case Me.ColumnType
                            Case ColType.DistillationColumn
                                If DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                                    V(0) = Math.Max(vaprate, minFlow)
                                Else
                                    If Me.CondenserType = condtype.Total_Condenser Then
                                        V(0) = minFlow
                                    Else
                                        V(0) = Math.Max(vaprate, minFlow)
                                    End If
                                End If
                            Case ColType.RefluxedAbsorber
                                If Me.CondenserType = condtype.Total_Condenser Then
                                    V(0) = minFlow
                                Else
                                    V(0) = Math.Max(vaprate, minFlow)
                                End If
                            Case Else
                                V(0) = Math.Max(If(lastF >= 0, F(lastF), sumF * 0.5), minFlow)
                        End Select
                    Else
                        Select Case Me.ColumnType
                            Case ColType.DistillationColumn
                                Dim Vcalc As Double
                                If DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                                    Vcalc = (rr + 1) * V(0)
                                Else
                                    If Me.CondenserType = condtype.Partial_Condenser Then
                                        Vcalc = (rr + 1) * (distrate + vaprate)
                                    ElseIf Me.CondenserType = condtype.Full_Reflux Then
                                        Vcalc = (rr + 1) * V(0)
                                    Else
                                        Vcalc = (rr + 1) * distrate
                                    End If
                                End If
                                V(i) = Math.Max(Vcalc, minFlow)
                            Case ColType.RefluxedAbsorber
                                V(i) = Math.Max((rr + 1) * distrate + V(0), minFlow)
                            Case ColType.AbsorptionColumn, ColType.ReboiledAbsorber
                                V(i) = Math.Max(If(lastF >= 0, F(lastF), sumF * 0.5), minFlow)
                        End Select
                    End If
                End If

                ' Liquid flow profile
                If Me.UseLiquidFlowEstimates And InitialEstimates.ValidateLiquidFlows() And Not ignoreuserestimates Then
                    L(i) = Me.InitialEstimates.LiqMolarFlows(i).Value
                Else
                    If i = 0 Then
                        Select Case Me.ColumnType
                            Case ColType.DistillationColumn
                                If DirectCast(Me, DistillationColumn).ReboiledAbsorber Then
                                    L(0) = Math.Max(vaprate * rr, minFlow)
                                Else
                                    If Me.CondenserType = condtype.Partial_Condenser Then
                                        L(0) = Math.Max((distrate + vaprate) * rr, minFlow)
                                    ElseIf Me.CondenserType = condtype.Full_Reflux Then
                                        L(0) = Math.Max(vaprate * rr, minFlow)
                                    Else
                                        L(0) = Math.Max(distrate * rr, minFlow)
                                    End If
                                End If
                            Case ColType.RefluxedAbsorber
                                If Me.CondenserType = condtype.Partial_Condenser Then
                                    L(0) = Math.Max(distrate * rr, minFlow)
                                ElseIf Me.CondenserType = condtype.Full_Reflux Then
                                    L(0) = Math.Max(vaprate * rr, minFlow)
                                Else
                                    L(0) = Math.Max(distrate * rr, minFlow)
                                End If
                            Case Else  ' AbsorptionColumn, ReboiledAbsorber
                                L(0) = Math.Max(If(firstF >= 0, F(firstF), sumF * 0.5), minFlow)
                        End Select
                    Else
                        ' IMPROVED: proper cases for all column types + clamping
                        Dim Lcalc As Double
                        Select Case Me.ColumnType
                            Case ColType.DistillationColumn
                                If i < ns Then
                                    Lcalc = V(i) + sum1(i) - V(0)
                                Else
                                    Lcalc = sum1(i) - V(0)
                                End If
                            Case ColType.RefluxedAbsorber
                                ' Same material-balance formula as DistillationColumn
                                If i < ns Then
                                    Lcalc = V(i) + sum1(i) - V(0)
                                Else
                                    Lcalc = sum1(i) - V(0)
                                End If
                            Case ColType.ReboiledAbsorber
                                ' No overhead product; V(0) = top vapor leaving the column
                                If i < ns Then
                                    Lcalc = V(i) + sum1(i) - V(0)
                                Else
                                    Lcalc = sum1(i) - V(0)
                                End If
                            Case ColType.AbsorptionColumn
                                Lcalc = If(firstF >= 0, F(firstF), sumF * 0.5)
                            Case Else
                                Lcalc = minFlow
                        End Select
                        L(i) = Math.Max(Lcalc, minFlow)
                    End If
                End If

                ' Composition and K-value estimates
                If Me.UseCompositionEstimates And InitialEstimates.ValidateCompositions() And Not ignoreuserestimates Then
                    j = 0
                    For Each par As Parameter In Me.InitialEstimates.LiqCompositions(i).Values
                        x(i)(j) = par.Value
                        j += 1
                    Next
                    j = 0
                    For Each par As Parameter In Me.InitialEstimates.VapCompositions(i).Values
                        y(i)(j) = par.Value
                        j += 1
                    Next
                    z(i) = zm
                    If pp.ShouldUseKvalueMethod3 Then
                        Kval(i) = pp.DW_CalcKvalue3(x(i).MultiplyConstY(L(i)), y(i).MultiplyConstY(V(i)), T(i), P(i))
                    ElseIf pp.ShouldUseKvalueMethod2 Then
                        Kval(i) = pp.DW_CalcKvalue(x(i).MultiplyConstY(L(i)).AddY(y(i).MultiplyConstY(V(i))), T(i), P(i))
                    Else
                        Kval(i) = pp.DW_CalcKvalue(x(i), y(i), T(i), P(i))
                    End If
                Else
                    IObj?.SetCurrent()
                    z(i) = zm
                    If rebVx.Sum > 0 And distVx.Sum > 0 Then
                        ' Component specs available: interpolate between product compositions.
                        ' Use section-aware interpolation: above vs. below the main feed stage.
                        Dim frac As Double = Convert.ToDouble(i) / Convert.ToDouble(ns)
                        For j = 0 To nc - 1
                            x(i)(j) = distVx(j) + frac * (rebVx(j) - distVx(j))
                            y(i)(j) = distVy(j) + frac * (rebVy(j) - distVy(j))
                        Next
                        x(i) = x(i).NormalizeY()
                        y(i) = y(i).NormalizeY()
                        Kval(i) = pp.DW_CalcKvalue(x(i), y(i), T(i), P(i))
                    Else
                        ' No component specs: estimate via ideal K-values.
                        If pp.ShouldUseKvalueMethod3 Then
                            Kval(i) = pp.DW_CalcKvalue(zm, T(i), P(i))
                        ElseIf pp.ShouldUseKvalueMethod2 Then
                            Kval(i) = pp.DW_CalcKvalue(zm, T(i), P(i))
                        Else
                            Kval(i) = pp.DW_CalcKvalue_Ideal_Wilson(T(i), P(i))
                        End If
                        If ColumnType = ColType.AbsorptionColumn Then
                            For j = 0 To nc - 1
                                x(i)(j) = (L(i) + V(i)) * z(i)(j) / (L(i) + V(i) * Math.Max(Kval(i)(j), 0.0000000001))
                                y(i)(j) = Kval(i)(j) * x(i)(j)
                            Next
                            x(i) = x(i).NormalizeY()
                            y(i) = y(i).NormalizeY()
                        Else
                            needsXYestimates = True
                        End If
                    End If
                    If llextractor And pp.AUX_CheckTrivial(Kval(i)) Then
                        Throw New Exception(L10n.T("Your column is configured as a Liquid-Liquid Extractor, but the Property Package / Flash Algorithm set associated with the column is unable to generate an initial estimate for two liquid phases. Please select a different set or change the Flash Algorithm's Stability Analysis parameters and try again."))
                    End If
                End If

                i += 1
            Next

            Select Case Me.ColumnType
                Case ColType.DistillationColumn
                    Q(0) = 0
                    Q(ns) = 0
                Case ColType.ReboiledAbsorber
                    Q(ns) = 0
                Case ColType.RefluxedAbsorber
                    Q(0) = 0
            End Select

            '---------------------------------------------------------------------
            ' 10. IMPROVED: needsXYestimates -> per-stage PT flash with accumulated
            '     feed composition (richer in lights near top, heavies near bottom)
            '---------------------------------------------------------------------

            Dim L1trials, L2trials As New List(Of Double())
            Dim x1trials, x2trials As New List(Of Double()())

            If Not llextractor Then

                If needsXYestimates Then

                    Dim sumLSS = LSS.Sum
                    Dim sumVSS = VSS.Sum
                    VSS(0) = 0
                    LSS(ns) = 0

                    ' Stage-by-stage flash using the accumulated feed composition from
                    ' the top down; this naturally enriches lighter components near the
                    ' top and heavier ones near the bottom without hard-coding anything.
                    Dim zAccum(nc - 1) As Double
                    Dim fAccum As Double = 0
                    For i = 0 To ns
                        If F(i) > 0 Then
                            For j = 0 To nc - 1
                                zAccum(j) = (zAccum(j) * fAccum + fc(i)(j) * F(i)) / (fAccum + F(i))
                            Next
                            fAccum += F(i)
                        End If
                        Dim zLocal = If(fAccum > 0, zAccum.Clone(), zm.Clone())
                        Try
                            Dim sflash As Object() = pp.FlashBase.Flash_PT(zLocal, P(i), T(i), pp)
                            'clone: a single-phase flash returns its input array, which is shared by every stage
                            x(i) = DirectCast(DirectCast(sflash(2), Double()).Clone(), Double())
                            y(i) = DirectCast(DirectCast(sflash(3), Double()).Clone(), Double())
                            Kval(i) = DirectCast(DirectCast(sflash(9), Double()).Clone(), Double())
                        Catch
                            x(i) = zLocal.Clone()
                            y(i) = zLocal.Clone()
                        End Try
                    Next

                End If

            Else

                ' LLE extractor (unchanged from original)
                If Not UseCompositionEstimates Or Not UseLiquidFlowEstimates Or Not UseVaporFlowEstimates Then

                    Dim L1, L2 As Double
                    Dim Vx1(), Vx2() As Double
                    Dim trialcomp As Double() = zm.Clone
                    For counter As Integer = 0 To 100
                        Dim flashresult = pp.FlashBase.Flash_PT(trialcomp, P.Average, T.Average, pp)
                        L1 = flashresult(0)
                        L2 = flashresult(5)
                        Vx1 = flashresult(2)
                        Vx2 = flashresult(6)
                        If L2 > 0.0 Then
                            Dim L1t, L2t As New List(Of Double)
                            Dim xt1, xt2 As New List(Of Double())
                            For i = 0 To Stages.Count - 1
                                L1t.Add(If(UseLiquidFlowEstimates, L(i), F.Sum * L1))
                                L2t.Add(If(UseVaporFlowEstimates, V(i), F.Sum * L2))
                                If UseCompositionEstimates Then
                                    xt1.Add(x(i).Clone)
                                    xt2.Add(y(i).Clone)
                                Else
                                    xt1.Add(Vx1)
                                    xt2.Add(Vx2)
                                End If
                            Next
                            L1trials.Add(L1t.ToArray())
                            L2trials.Add(L2t.ToArray())
                            x1trials.Add(xt1.ToArray())
                            x2trials.Add(xt2.ToArray())
                        End If
                        Dim rnd As New Random(counter)
                        'random trials only over the compounds in the column feed (same draws when all are present)
                        trialcomp = Enumerable.Repeat(0, nc).Select(Function(d, jj) rnd.NextDouble() * If(zm(jj) <> 0.0, 1.0, 0.0)).ToArray
                        trialcomp = trialcomp.NormalizeY
                    Next

                    trialcomp = zm.Clone
                    Dim lle As New PropertyPackages.Auxiliary.FlashAlgorithms.SimpleLLE()
                    For counter As Integer = 0 To 100
                        Dim flashresult = lle.Flash_PT(trialcomp, P.Average, T.Average, pp)
                        L1 = flashresult(0)
                        L2 = flashresult(5)
                        Vx1 = flashresult(2)
                        Vx2 = flashresult(6)
                        If L2 > 0.0 And Vx1.SubtractY(Vx2).AbsSqrSumY > 0.001 Then
                            Dim L1t, L2t As New List(Of Double)
                            Dim xt1, xt2 As New List(Of Double())
                            For i = 0 To Stages.Count - 1
                                L1t.Add(If(UseLiquidFlowEstimates, L(i), F.Sum * L1))
                                L2t.Add(If(UseVaporFlowEstimates, V(i), F.Sum * L2))
                                If UseCompositionEstimates Then
                                    xt1.Add(x(i))
                                    xt2.Add(y(i))
                                Else
                                    xt1.Add(Vx1)
                                    xt2.Add(Vx2)
                                End If
                            Next
                            L1trials.Add(L1t.ToArray())
                            L2trials.Add(L2t.ToArray())
                            x1trials.Add(xt1.ToArray())
                            x2trials.Add(xt2.ToArray())
                        End If
                        Dim rnd As New Random(counter)
                        'random trials only over the compounds in the column feed (same draws when all are present)
                        trialcomp = Enumerable.Repeat(0, nc).Select(Function(d, jj) rnd.NextDouble() * If(zm(jj) <> 0.0, 1.0, 0.0)).ToArray
                        trialcomp = trialcomp.NormalizeY
                    Next

                Else

                    Dim L1t, L2t As New List(Of Double)
                    Dim xt1, xt2 As New List(Of Double())
                    For i = 0 To Stages.Count - 1
                        L1t.Add(L(i))
                        L2t.Add(V(i))
                        xt1.Add(x(i).Clone)
                        xt2.Add(y(i).Clone)
                    Next
                    L1trials.Add(L1t.ToArray())
                    L2trials.Add(L2t.ToArray())
                    x1trials.Add(xt1.ToArray())
                    x2trials.Add(xt2.ToArray())

                End If

            End If

            '---------------------------------------------------------------------
            ' 11. Process spec component indices and legacy stage-number fixup
            '---------------------------------------------------------------------

            For Each sp As Auxiliary.SepOps.ColumnSpec In Me.Specs.Values
                If sp.SType = ColumnSpec.SpecType.Component_Fraction Or
                   sp.SType = ColumnSpec.SpecType.Component_Mass_Flow_Rate Or
                   sp.SType = ColumnSpec.SpecType.Component_Molar_Flow_Rate Or
                   sp.SType = ColumnSpec.SpecType.Component_Recovery Then
                    sp.ComponentIndex = Vn.IndexOf(sp.ComponentID)
                End If
                If sp.StageNumber = -1 And sp.SpecValue = Me.DistillateFlowRate Then
                    Dim sumF2 As Double = 0, sumLSS2 As Double = 0, sumVSS2 As Double = 0
                    For i = 0 To ns
                        sumF2 += F(i)
                        sumLSS2 += LSS(i)
                        sumVSS2 += VSS(i)
                    Next
                    sp.SpecValue = sumF2 - sumLSS2 - sumVSS2 - V(0)
                    sp.StageNumber = 0
                End If
            Next

            IObj?.Close()

            '---------------------------------------------------------------------
            ' 12. Tridiagonal refinement for distillation columns (from _New)
            '---------------------------------------------------------------------

            If Me.ColumnType = ColType.DistillationColumn Then
                Try
                    Dim tridiag = WangHenkeMethod2.RunTridiagonal(Me, F, V, Q, L, HF, VSS, LSS, Kval, x, y, z, fc,
                                                                  T, P, CondenserType, ns, nc, ColumnType, PropertyPackage, Specs)
                    V = tridiag(1)
                    L = tridiag(2)
                    y = tridiag(5)
                    x = tridiag(6)

                    ' Re-clamp after tridiagonal in case it produced non-physical values
                    For i = 0 To ns
                        V(i) = Math.Max(V(i), minFlow)
                        L(i) = Math.Max(L(i), minFlow)
                    Next
                Catch
                    ' Tridiagonal failed; proceed with the analytically computed profile
                End Try
            End If

            '---------------------------------------------------------------------
            ' 13. Build and return solver input
            '---------------------------------------------------------------------

            Dim solverinput As New ColumnSolverInputData
            With solverinput
                .ColumnObject = Me
                .StageTemperatures = T.ToList
                .StagePressures = P.ToList
                .StageHeats = Q.ToList
                .StageEfficiencies = eff.ToList
                .ComponentEfficiencies = ComponentEfficienciesForSolver()
                .NumberOfCompounds = nc
                .NumberOfStages = ns
                .ColumnType = ColumnType
                .CondenserSpec = Specs("C")
                .ReboilerSpec = Specs("R")
                .CondenserType = CondenserType
                .FeedCompositions = fc.ToList
                .FeedEnthalpies = HF.ToList
                .FeedFlows = F.ToList
                .VaporCompositions = y.ToList
                .VaporFlows = V.ToList
                .VaporSideDraws = VSS.ToList
                .LiquidCompositions = x.ToList
                .LiquidFlows = L.ToList
                .LiquidSideDraws = LSS.ToList
                .Kvalues = Kval.ToList()
                .MaximumIterations = maxits
                .Tolerances = tol.ToList
                .OverallCompositions = z.ToList
                .L1trials = L1trials
                .L2trials = L2trials
                .x1trials = x1trials
                .x2trials = x2trials
                If TypeOf Me Is DistillationColumn Then
                    .SubcoolingDeltaT = DirectCast(Me, DistillationColumn).TotalCondenserSubcoolingDeltaT
                End If
            End With

            Return solverinput

        End Function

        Public Sub TestConvergence()

            Calculate("TestConvergence")

        End Sub

        ''' <summary>
        ''' The last attempt of the bubble-point solvers, from the auto-generated estimates. When that fails
        ''' too, the column goes to the Naphtali-Sandholm solver, started from the estimates that split the
        ''' feed by volatility: a column the bubble-point method cannot converge (a long section pinched
        ''' against an azeotrope, for one) still converges. A column that converges on either bubble-point
        ''' attempt never gets here. When Naphtali-Sandholm fails as well, the bubble-point error is reported.
        ''' </summary>
        Private Function SolveBubblePointRetry(bpsolver As ColumnSolver) As ColumnSolverOutputData
            SetColumnSolver(bpsolver)
            Try
                ' the retry starts from the products split by volatility (when the specifications leave their
                ' compositions open): the stage temperatures and compositions then start on the line between
                ' two separated products, where a column the feed-composition start cannot settle often converges
                Return Solver.SolveColumn(GetSolverInputData(True, True))
            Catch oex As OperationCanceledException
                Throw
            Catch bpex As Exception
                FlowSheet.ShowMessage(L10n.T("{0}: the bubble-point solver did not converge ({1}). DWSIM will solve the column with the Naphtali-Sandholm solver...", GraphicObject.Tag, bpex.Message), IFlowsheet.MessageType.Warning)
                Dim nsinput = GetSolverInputData(True, True)
                nsinput.CalculationMode = 0
                SetColumnSolver(New SolvingMethods.NaphtaliSandholmMethod())
                Try
                    Return Solver.SolveColumn(nsinput)
                Catch oex As OperationCanceledException
                    Throw
                Catch ex As Exception
                    Throw bpex
                End Try
            End Try
        End Function

        'With the trial flows and compositions fixed, solve the stage energy
        'balances for a temperature starting profile. No column equation or
        'acceptance tolerance is changed. A failed estimate leaves the old ramp.
        Private Shared Function ExtractorTrialTemperatures(input As ColumnSolverInputData,
                                                           pp As PropertyPackages.PropertyPackage) As List(Of Double)
            Dim original = input.StageTemperatures.ToArray()
            Dim temperatures = DirectCast(original.Clone(), Double())
            Dim n = temperatures.Length
            Dim liquid = input.LiquidFlows.ToArray(), secondLiquid = input.VaporFlows.ToArray()
            Dim x = input.LiquidCompositions.ToArray(), y = input.VaporCompositions.ToArray()
            Dim p = input.StagePressures.ToArray()
            Try
                For iteration As Integer = 0 To 7
                    If Settings.TaskCancellationTokenSource.IsCancellationRequested Then Throw New TaskCanceledException()
                    Dim hl(n - 1), hv(n - 1), cl(n - 1), cv(n - 1) As Double
                    For stage As Integer = 0 To n - 1
                        Dim ml = pp.AUX_MMM(x(stage)) / 1000.0
                        Dim mv = pp.AUX_MMM(y(stage)) / 1000.0
                        hl(stage) = liquid(stage) * ml * pp.DW_CalcEnthalpy(x(stage), temperatures(stage), p(stage), PropertyPackages.State.Liquid)
                        hv(stage) = secondLiquid(stage) * mv * pp.DW_CalcEnthalpy(y(stage), temperatures(stage), p(stage), PropertyPackages.State.Liquid)
                        cl(stage) = (liquid(stage) * ml * pp.DW_CalcEnthalpy(x(stage), temperatures(stage) + 0.1, p(stage), PropertyPackages.State.Liquid) - hl(stage)) / 0.1
                        cv(stage) = (secondLiquid(stage) * mv * pp.DW_CalcEnthalpy(y(stage), temperatures(stage) + 0.1, p(stage), PropertyPackages.State.Liquid) - hv(stage)) / 0.1
                        If (Double.IsNaN(cl(stage)) OrElse Double.IsInfinity(cl(stage))) OrElse (Double.IsNaN(cv(stage)) OrElse Double.IsInfinity(cv(stage))) OrElse cl(stage) <= 0 OrElse cv(stage) <= 0 Then Return original.ToList()
                    Next
                    Dim lower(n - 1), diagonal(n - 1), upper(n - 1), rhs(n - 1), stepT(n - 1) As Double
                    For stage As Integer = 0 To n - 1
                        diagonal(stage) = cl(stage) + cv(stage)
                        rhs(stage) = input.FeedFlows(stage) * input.FeedEnthalpies(stage) / 1000.0 + input.StageHeats(stage) - hl(stage) - hv(stage)
                        If stage > 0 Then
                            lower(stage) = -cl(stage - 1)
                            rhs(stage) += hl(stage - 1)
                        End If
                        If stage < n - 1 Then
                            upper(stage) = -cv(stage + 1)
                            rhs(stage) += hv(stage + 1)
                        End If
                    Next
                    For stage As Integer = 1 To n - 1
                        Dim multiplier = lower(stage) / diagonal(stage - 1)
                        diagonal(stage) -= multiplier * upper(stage - 1)
                        rhs(stage) -= multiplier * rhs(stage - 1)
                    Next
                    For stage As Integer = n - 1 To 0 Step -1
                        Dim value = rhs(stage)
                        If stage < n - 1 Then value -= upper(stage) * stepT(stage + 1)
                        stepT(stage) = value / diagonal(stage)
                        If (Double.IsNaN(stepT(stage)) OrElse Double.IsInfinity(stepT(stage))) Then Return original.ToList()
                    Next
                    Dim factor = Math.Min(1.0, 50.0 / Math.Max(1.0, stepT.Select(Function(value) Math.Abs(value)).Max()))
                    For stage As Integer = 0 To n - 1
                        temperatures(stage) += factor * stepT(stage)
                        If (Double.IsNaN(temperatures(stage)) OrElse Double.IsInfinity(temperatures(stage))) OrElse temperatures(stage) <= 0 Then Return original.ToList()
                    Next
                Next
                Return temperatures.ToList()
            Catch ex As OperationCanceledException
                Throw
            Catch ex As Exception
                Return original.ToList()
            End Try
        End Function

        Public Overrides Sub Calculate(Optional ByVal args As Object = Nothing)

            'secondary specifications: an outer loop around this same solve
            If Not _secondarySpecPass AndAlso HasActiveSecondarySpecs() Then
                SolveWithSecondarySpecs(args)
                Exit Sub
            End If

            'a predictor only proposes the starting profiles: a column that fails from them is solved again from the
            'default estimates, whatever its solving method, so that a predictor can cost iterations but never a solution
            If Not _predictorFallback AndAlso Predictors.ColumnPredictors.IsPredictor(InitialEstimatesProvider) Then
                Try
                    _columnSolverEntered = False
                    _predictorFailed = False
                    CalculateFromEstimates(args)
                Catch oex As OperationCanceledException
                    Throw
                Catch ex As Exception When _predictorFailed OrElse (_columnSolverEntered AndAlso PredictionWasUsed())
                    ' the predictor itself failed, or the column solver failed from predicted profiles; an error before
                    ' the solver (a feed missing, a specification the column cannot take) or a start that was the
                    ' default anyway is not solved again
                    FlowSheet?.ShowMessage(L10n.T("{0}: the column did not converge from the predicted estimates ({1}). DWSIM will solve it again from the default estimates.", GraphicObject?.Tag, ex.Message), IFlowsheet.MessageType.Warning)
                    _predictorFallback = True
                    Try
                        CalculateFromEstimates(args)
                    Finally
                        _predictorFallback = False
                    End Try
                End Try
                Exit Sub
            End If

            CalculateFromEstimates(args)

        End Sub

        ' set when CalculateFromEstimates hands the column to its solver
        <NonSerialized> <Xml.Serialization.XmlIgnore> Private _columnSolverEntered As Boolean = False

        ' set when the initial estimates provider throws
        <NonSerialized> <Xml.Serialization.XmlIgnore> Private _predictorFailed As Boolean = False

        ' whether the profiles the solver started from were predicted: the predictors say so; another provider registered
        ' under a predictor's name is taken at its word
        Private Function PredictionWasUsed() As Boolean
            Dim provider = Column.ExternalInitialEstimatesProviders(InitialEstimatesProvider)
            If Not TypeOf provider Is Predictors.SecantInitialEstimatesProvider AndAlso
               Not TypeOf provider Is Predictors.NearestNeighborInitialEstimatesProvider AndAlso
               Not TypeOf provider Is Predictors.ChainedInitialEstimatesProvider Then Return True
            Dim info = Predictors.ColumnPredictors.GetLastPrediction(Me)
            Return info IsNot Nothing AndAlso info.Source <> "default"
        End Function

        ''' <summary>True while a column that failed from a predicted estimate is solved again from the default one.</summary>
        <Xml.Serialization.XmlIgnore> Public ReadOnly Property SolvedByPredictorFallback As Boolean
            Get
                Return _predictorFallbackUsed
            End Get
        End Property
        <NonSerialized> <Xml.Serialization.XmlIgnore> Private _predictorFallbackUsed As Boolean = False

        Private Sub CalculateFromEstimates(Optional ByVal args As Object = Nothing)

            _predictorFallbackUsed = _predictorFallback

            ColumnPropertiesProfile = ""

            'three-phase stages start each solution from the stability test
            ResetThreePhaseCache()

            Dim inputdata As ColumnSolverInputData

            If Not _predictorFallback AndAlso InitialEstimatesProvider <> "" AndAlso Column.ExternalInitialEstimatesProviders.ContainsKey(InitialEstimatesProvider) Then
                Try
                    inputdata = Column.ExternalInitialEstimatesProviders(InitialEstimatesProvider).GetInitialEstimates(Me)
                Catch exp As Exception
                    _predictorFailed = True
                    Throw
                End Try
            ElseIf InitialEstimatesProvider = "Internal 2 (Experimental)" Then
                inputdata = GetSolverInputData_New()
            ElseIf InitialEstimatesProvider = "Internal 3 (Robust)" Then
                inputdata = GetSolverInputData_Robust()
            Else
                inputdata = GetSolverInputData()
            End If

            Dim i, j As Integer
            Dim ns = inputdata.NumberOfStages

            'store initial values

            x0.Clear()
            y0.Clear()
            K0.Clear()
            For i = 0 To ns
                x0.Add(inputdata.LiquidCompositions(i))
                y0.Add(inputdata.VaporCompositions(i))
                K0.Add(inputdata.Kvalues(i))
            Next
            T0 = inputdata.StageTemperatures.ToArray()
            P0 = inputdata.StagePressures.ToArray()
            V0 = inputdata.VaporFlows.ToArray()
            L0 = inputdata.LiquidFlows.ToArray()
            VSS0 = inputdata.VaporSideDraws.ToArray()
            LSS0 = inputdata.LiquidSideDraws.ToArray()

            Dim nc = inputdata.NumberOfCompounds
            Dim maxits = inputdata.MaximumIterations
            Dim tol = inputdata.Tolerances.ToArray()
            Dim F = inputdata.FeedFlows.ToArray()
            Dim V = inputdata.VaporFlows.ToArray()
            Dim L = inputdata.LiquidFlows.ToArray()
            Dim VSS = inputdata.VaporSideDraws.ToArray()
            Dim LSS = inputdata.LiquidSideDraws.ToArray()
            Dim Kval = inputdata.Kvalues.ToArray()
            Dim Q = inputdata.StageHeats.ToArray()
            Dim x = inputdata.LiquidCompositions.ToArray()
            Dim y = inputdata.VaporCompositions.ToArray()
            Dim z = inputdata.OverallCompositions.ToArray()
            Dim fc = inputdata.FeedCompositions.ToArray()
            Dim HF = inputdata.FeedEnthalpies.ToArray()
            Dim T = inputdata.StageTemperatures.ToArray()
            Dim P = inputdata.StagePressures.ToArray()
            Dim eff = inputdata.StageEfficiencies.ToArray()

            Dim pp = DirectCast(PropertyPackage, PropertyPackages.PropertyPackage)

            Dim L1trials = inputdata.L1trials
            Dim L2trials = inputdata.L2trials
            Dim x1trials = inputdata.x1trials
            Dim x2trials = inputdata.x2trials

            Dim llextractor As Boolean = False
            Dim myabs As AbsorptionColumn = TryCast(Me, AbsorptionColumn)
            If myabs IsNot Nothing Then
                If CType(Me, AbsorptionColumn).OperationMode = AbsorptionColumn.OpMode.Absorber Then
                    llextractor = False
                Else
                    llextractor = True
                End If
            End If

            Dim so As ColumnSolverOutputData = Nothing
            _columnSolverEntered = True

            If TypeOf Me Is DistillationColumn Then
                Dim solvererror = True
                'a distillation column converted to an absorber (condenser and reboiler moved out to flowsheet objects)
                'is solved by Naphtali-Sandholm when a bubble-point solver is selected
                Dim bubbleOnAbsorber = ColumnType = ColType.AbsorptionColumn AndAlso (SolvingMethodName.Contains("Modified") OrElse SolvingMethodName.Contains("Bubble"))
                If bubbleOnAbsorber Then
                    inputdata.CalculationMode = 0
                    SetColumnSolver(New SolvingMethods.NaphtaliSandholmMethod())
                    so = Solver.SolveColumn(inputdata)
                ElseIf SolvingMethodName.Contains("Modified") Then
                    Try
                        SetColumnSolver(New SolvingMethods.WangHenkeMethod2())
                        so = Solver.SolveColumn(inputdata)
                        solvererror = False
                    Catch ex As Exception
                    End Try
                    If solvererror Then
                        FlowSheet.ShowMessage(L10n.T("{0}: Column Solver did not converge. Will reset some parameters and try again shortly...", GraphicObject.Tag), IFlowsheet.MessageType.Warning)
                        'try to solve with auto-generated initial estimates, then with Naphtali-Sandholm.
                        so = SolveBubblePointRetry(New SolvingMethods.WangHenkeMethod2())
                    End If
                ElseIf SolvingMethodName.Contains("Bubble") Then
                    Try
                        SetColumnSolver(New SolvingMethods.WangHenkeMethod())
                        so = Solver.SolveColumn(inputdata)
                        solvererror = False
                    Catch ex As Exception
                    End Try
                    If solvererror Then
                        FlowSheet.ShowMessage(L10n.T("{0}: Column Solver did not converge. Will reset some parameters and try again shortly...", GraphicObject.Tag), IFlowsheet.MessageType.Warning)
                        'try to solve with auto-generated initial estimates, then with Naphtali-Sandholm.
                        so = SolveBubblePointRetry(New SolvingMethods.WangHenkeMethod())
                    End If
                ElseIf SolvingMethodName.Contains("Naphtali") Then
                    Try
                        inputdata.CalculationMode = 0
                        SetColumnSolver(New SolvingMethods.NaphtaliSandholmMethod())
                        so = Solver.SolveColumn(inputdata)
                        solvererror = False
                    Catch oex As OperationCanceledException
                        Throw oex
                    Catch ex As Exception
                    End Try
                    If solvererror Then
                        FlowSheet.ShowMessage(L10n.T("{0}: the column did not converge. DWSIM will try again with a different solver configuration...", GraphicObject.Tag), IFlowsheet.MessageType.Warning)
                        'try to solve with auto-generated initial estimates, the products split by volatility.
                        inputdata.CalculationMode = 0
                        SetColumnSolver(New SolvingMethods.NaphtaliSandholmMethod())
                        so = Solver.SolveColumn(GetSolverInputData(True, True))
                    End If
                Else
                    If Column.ExternalColumnSolvers.ContainsKey(SolvingMethodName) Then
                        so = Column.ExternalColumnSolvers(SolvingMethodName).SolveColumn(Me, inputdata)
                    Else
                        Throw New Exception(L10n.T("Unable to find column solver with name '{0}'.", SolvingMethodName))
                    End If
                End If
            ElseIf TypeOf Me Is AbsorptionColumn AndAlso ExternalSolverSupports(SolvingMethodName, Me) Then
                'an external solver that says it takes this absorber
                so = Column.ExternalColumnSolvers(SolvingMethodName).SolveColumn(Me, inputdata)
            ElseIf TypeOf Me Is AbsorptionColumn Then
                If SolvingMethodName.Contains("Rates") Then
                    SetColumnSolver(New SolvingMethods.BurninghamOttoMethod())
                Else
                    SetColumnSolver(New SolvingMethods.NaphtaliSandholmMethod())
                End If
                If llextractor Then
                    If L1trials.Count = 0 Then
                        Throw New Exception(L10n.T("Unable to find a initial LLE estimate to solve the column."))
                    End If
                    'run all trial compositions until it solves
                    Dim ntrials = L1trials.Count
                    Dim ex0 As Exception = Nothing
                    For i = 0 To ntrials - 1
                        Try
                            For j = 0 To Stages.Count - 1
                                For k = 0 To nc - 1
                                    If x1trials(i)(j)(k) = 0.0 Then
                                        Kval(j)(k) = 1.0E+20
                                    Else
                                        Kval(j)(k) = (x2trials(i)(j)(k) / x1trials(i)(j)(k))
                                    End If
                                Next
                            Next
                            inputdata.VaporFlows = L2trials(i).ToList()
                            inputdata.LiquidFlows = L1trials(i).ToList()
                            inputdata.Kvalues = Kval.ToList()
                            inputdata.LiquidCompositions = x1trials(i).ToList()
                            inputdata.VaporCompositions = x2trials(i).ToList()
                            If Not (UseTemperatureEstimates AndAlso InitialEstimates.ValidateTemperatures()) AndAlso
                                inputdata.LiquidSideDraws.All(Function(value) value = 0.0) AndAlso
                                inputdata.VaporSideDraws.All(Function(value) value = 0.0) Then
                                inputdata.StageTemperatures = ExtractorTrialTemperatures(inputdata, pp)
                            End If
                            so = Solver.SolveColumn(inputdata)
                            ex0 = Nothing
                            Exit For
                        Catch ex As Exception
                            'do nothing, try next set
                            ex0 = ex
                        End Try
                    Next
                    If ex0 IsNot Nothing Then Throw ex0
                Else
                    Dim solvererror = True
                    If SolvingMethodName.Contains("Rates") Then
                        Try
                            Auxiliary.SepOps.SolvingMethods.BurninghamOttoMethod.RelaxTemperatureUpdates = False
                            Auxiliary.SepOps.SolvingMethods.BurninghamOttoMethod.RelaxCompositionUpdates = False
                            so = Solver.SolveColumn(inputdata)
                            solvererror = False
                        Catch ex As Exception
                        End Try
                        If solvererror Then
                            FlowSheet.ShowMessage(L10n.T("{0}: Column Solver did not converge. Will reset some parameters and try again shortly...", GraphicObject.Tag), IFlowsheet.MessageType.Warning)
                            Auxiliary.SepOps.SolvingMethods.BurninghamOttoMethod.RelaxTemperatureUpdates = True
                            Auxiliary.SepOps.SolvingMethods.BurninghamOttoMethod.RelaxCompositionUpdates = True
                            so = Solver.SolveColumn(inputdata)
                        End If
                    Else
                        Try
                            inputdata.CalculationMode = 0
                            so = Solver.SolveColumn(inputdata)
                            solvererror = False
                        Catch oex As OperationCanceledException
                            Throw oex
                        Catch ex As Exception
                        End Try
                        If solvererror Then
                            FlowSheet.ShowMessage(L10n.T("{0}: the column did not converge. DWSIM will try again with a different solver configuration...", GraphicObject.Tag), IFlowsheet.MessageType.Warning)
                            'try to solve with auto-generated initial estimates.
                            inputdata.CalculationMode = 0
                            so = Solver.SolveColumn(GetSolverInputData(True))
                        End If
                    End If
                End If
            End If

            ic = so.IterationsTaken

            Me.CondenserDuty = so.StageHeats(0)
            Me.ReboilerDuty = so.StageHeats(ns)

            'store final values
            xf.Clear()
            yf.Clear()
            Kf.Clear()
            For i = 0 To ns
                xf.Add(so.LiquidCompositions(i))
                yf.Add(so.VaporCompositions(i))
                x(i) = so.LiquidCompositions(i)
                y(i) = so.VaporCompositions(i)
                Kf.Add(so.Kvalues(i))
                Kval(i) = so.Kvalues(i)
            Next
            Tf = so.StageTemperatures.ToArray()
            Vf = so.VaporFlows.ToArray()
            Lf = so.LiquidFlows.ToArray()
            VSSf = so.VaporSideDraws.ToArray()
            LSSf = so.LiquidSideDraws.ToArray()
            Q = so.StageHeats.ToArray()
            FreeWaterFlow = so.FreeWaterFlow
            If HasFreeWaterProduct() AndAlso Not so.FreeWaterDecanted Then
                FlowSheet.ShowMessage(L10n.T("{0}: the {1} solver does not decant free water; the free water product is empty and the water stays with the condenser liquid.", GraphicObject.Tag, SolvingMethodName), IFlowsheet.MessageType.Warning)
            End If

            'generate properties profile

            GeneratePropertiesProfileReport()

            'estimate diameter and height

            Dim lt = TraySpacing
            Dim H = (NumberOfStages + 2) * lt

            Dim maxV = Vf.Max()
            Dim maxy As Double() = yf(Vf.ToList().IndexOf(Vf.Max))
            Dim maxL = Lf.Max()
            Dim maxx As Double() = xf(Lf.ToList().IndexOf(Lf.Max))

            Dim ms = New MaterialStream("", "", FlowSheet, pp)
            FlowSheet().AddCompoundsToMaterialStream(ms)
            pp.CurrentMaterialStream = ms

            Dim maxVW = maxV / 1000.0 * pp.AUX_MMM(maxy)
            Dim maxLW = maxL / 1000.0 * pp.AUX_MMM(maxx)

            Dim Tx = Tf.Average()
            Dim Px = P0.Average()
            Dim rhov = pp.AUX_MMM(maxy) / (8.314 * Tx / Px * 1000)
            Dim rhol = pp.AUX_LIQDENS(Tx, maxx, Px)
            Dim uv = (-0.17 * lt ^ 2 + 0.27 * lt - 0.047) * ((rhol - rhov) / rhov) ^ 0.5
            Dim Dc = (4 * maxVW / (Math.PI * rhov * uv)) ^ 0.5

            EstimatedHeight = H
            EstimatedDiameter = Dc

            'if enabled, auto update initial estimates

            If Me.AutoUpdateInitialEstimates Then
                'check if initial estimates are valid
                If Vf.IsValid And Lf.IsValid And LSSf.IsValid And Tf.IsValid Then
                    InitialEstimates = RebuildEstimates()
                    InitialEstimates.VaporProductFlowRate = Vf(0)
                    InitialEstimates.DistillateFlowRate = LSSf(0)
                    InitialEstimates.BottomsFlowRate = Lf(0)
                    For i = 0 To Me.Stages.Count - 1
                        Me.InitialEstimates.StageTemps(i).Value = Tf(i)
                        Me.InitialEstimates.VapMolarFlows(i).Value = Vf(i)
                        Me.InitialEstimates.LiqMolarFlows(i).Value = Lf(i)
                        j = 0
                        For Each par As Parameter In Me.InitialEstimates.LiqCompositions(i).Values
                            par.Value = xf(i)(j)
                            j = j + 1
                        Next
                        j = 0
                        For Each par As Parameter In Me.InitialEstimates.VapCompositions(i).Values
                            par.Value = yf(i)(j)
                            j = j + 1
                        Next
                    Next
                    LastSolution = RebuildEstimates()
                    LastSolution.LoadData(InitialEstimates.SaveData())
                End If
            Else
                If Vf.IsValid And Lf.IsValid And LSSf.IsValid And Tf.IsValid Then
                    LastSolution = RebuildEstimates()
                    LastSolution.VaporProductFlowRate = Vf(0)
                    LastSolution.DistillateFlowRate = LSSf(0)
                    LastSolution.BottomsFlowRate = Lf(0)
                    For i = 0 To Me.Stages.Count - 1
                        Me.LastSolution.StageTemps(i).Value = Tf(i)
                        Me.LastSolution.VapMolarFlows(i).Value = Vf(i)
                        Me.LastSolution.LiqMolarFlows(i).Value = Lf(i)
                        j = 0
                        For Each par As Parameter In Me.LastSolution.LiqCompositions(i).Values
                            par.Value = xf(i)(j)
                            j = j + 1
                        Next
                        j = 0
                        For Each par As Parameter In Me.LastSolution.VapCompositions(i).Values
                            par.Value = yf(i)(j)
                            j = j + 1
                        Next
                    Next
                End If
            End If

            'the predictors' history and bank take every converged solution, whatever provider gave its estimates
            If Vf.IsValid And Lf.IsValid And LSSf.IsValid And Tf.IsValid Then
                Try
                    Predictors.ColumnPredictors.Record(Me, inputdata, Predictors.ColumnPredictors.StateFromColumn(Me), ic, SolvingMethodName)
                Catch ex As Exception
                    'collection never stops a solve
                End Try
            End If

            'update stage temperatures

            For i = 0 To Me.Stages.Count - 1
                Me.Stages(i).T = Tf(i)
            Next

            'update reflux ratio

            RefluxRatio = Lf(0) / (LSSf(0) + Vf(0))

            If args Is Nothing Then

                'copy results to output streams

                Dim compound_balances As New Dictionary(Of String, Double)
                Dim compound_feeds As New Dictionary(Of String, Double)
                Dim comps = FlowSheet.SelectedCompounds.Keys.ToList()
                For Each c In comps
                    compound_balances.Add(c, 0.0)
                    compound_feeds.Add(c, 0.0)
                Next

                'product flows

                Dim msm As MaterialStream = Nothing
                Dim sinf As StreamInformation

                For Each sinf In Me.MaterialStreams.Values
                    Select Case sinf.StreamBehavior
                        Case StreamInformation.Behavior.Feed
                            msm = FlowSheet.SimulationObjects(sinf.StreamID)
                            With msm
                                For Each subst As BaseClasses.Compound In .Phases(0).Compounds.Values
                                    compound_balances(subst.Name) += subst.MolarFlow.GetValueOrDefault()
                                    compound_feeds(subst.Name) += subst.MolarFlow.GetValueOrDefault()
                                Next
                            End With
                        Case StreamInformation.Behavior.Distillate
                            msm = FlowSheet.SimulationObjects(sinf.StreamID)
                            With msm
                                pp.CurrentMaterialStream = msm
                                .Clear()
                                .SpecType = StreamSpec.Pressure_and_Enthalpy
                                .DefinedFlow = FlowSpec.Mass
                                .Phases(0).Properties.massflow = LSSf(0) * pp.AUX_MMM(xf(0)) / 1000
                                .Phases(0).Properties.molarflow = LSSf(0)
                                .Phases(0).Properties.temperature = Tf(0)
                                .Phases(0).Properties.pressure = P(0)
                                .Phases(0).Properties.enthalpy = pp.DW_CalcEnthalpy(xf(0), Tf(0), P(0), PropertyPackages.State.Liquid)
                                i = 0
                                For Each subst As BaseClasses.Compound In .Phases(0).Compounds.Values
                                    subst.MoleFraction = xf(0)(i)
                                    compound_balances(subst.Name) -= xf(0)(i) * LSSf(0)
                                    i += 1
                                Next
                                i = 0
                                For Each subst As BaseClasses.Compound In .Phases(0).Compounds.Values
                                    subst.MassFraction = pp.AUX_CONVERT_MOL_TO_MASS(xf(0))(i)
                                    i += 1
                                Next
                                .Phases(3).Properties.molarfraction = 1.0
                                .CopyCompositions(PhaseLabel.Mixture, PhaseLabel.Liquid1)
                                .AtEquilibrium = True
                            End With
                        Case StreamInformation.Behavior.OverheadVapor
                            msm = FlowSheet.SimulationObjects(sinf.StreamID)
                            With msm
                                pp.CurrentMaterialStream = msm
                                .Clear()
                                .SpecType = StreamSpec.Pressure_and_Enthalpy
                                .DefinedFlow = FlowSpec.Mass
                                .Phases(0).Properties.massflow = Vf(0) * pp.AUX_MMM(yf(0)) / 1000
                                .Phases(0).Properties.temperature = Tf(0)
                                .Phases(0).Properties.pressure = P(0)
                                If llextractor Then
                                    .Phases(0).Properties.enthalpy = pp.DW_CalcEnthalpy(yf(0), Tf(0), P(0), PropertyPackages.State.Liquid)
                                Else
                                    .Phases(0).Properties.enthalpy = pp.DW_CalcEnthalpy(yf(0), Tf(0), P(0), PropertyPackages.State.Vapor)
                                End If
                                i = 0
                                For Each subst As BaseClasses.Compound In .Phases(0).Compounds.Values
                                    subst.MoleFraction = yf(0)(i)
                                    compound_balances(subst.Name) -= yf(0)(i) * Vf(0)
                                    i += 1
                                Next
                                i = 0
                                For Each subst As BaseClasses.Compound In .Phases(0).Compounds.Values
                                    subst.MassFraction = pp.AUX_CONVERT_MOL_TO_MASS(yf(0))(i)
                                    i += 1
                                Next
                                If llextractor Then
                                    .CopyCompositions(PhaseLabel.Mixture, PhaseLabel.Liquid1)
                                    .Phases(3).Properties.molarfraction = 1.0
                                    .Phases(1).Properties.molarfraction = 1.0
                                Else
                                    .CopyCompositions(PhaseLabel.Mixture, PhaseLabel.Vapor)
                                    .Phases(2).Properties.molarfraction = 1.0
                                End If
                                .AtEquilibrium = True
                            End With
                        Case StreamInformation.Behavior.BottomsLiquid
                            msm = FlowSheet.SimulationObjects(sinf.StreamID)
                            With msm
                                pp.CurrentMaterialStream = msm
                                .Clear()
                                .SpecType = StreamSpec.Pressure_and_Enthalpy
                                .DefinedFlow = FlowSpec.Mass
                                .Phases(0).Properties.massflow = Lf(ns) * pp.AUX_MMM(xf(ns)) / 1000
                                .Phases(0).Properties.temperature = Tf(ns)
                                .Phases(0).Properties.pressure = P(ns)
                                .Phases(0).Properties.enthalpy = pp.DW_CalcEnthalpy(xf(ns), Tf(ns), P(ns), PropertyPackages.State.Liquid)
                                i = 0
                                For Each subst As BaseClasses.Compound In .Phases(0).Compounds.Values
                                    subst.MoleFraction = xf(ns)(i)
                                    compound_balances(subst.Name) -= xf(ns)(i) * Lf(ns)
                                    i += 1
                                Next
                                i = 0
                                For Each subst As BaseClasses.Compound In .Phases(0).Compounds.Values
                                    subst.MassFraction = pp.AUX_CONVERT_MOL_TO_MASS(xf(ns))(i)
                                    i += 1
                                Next
                                .Phases(3).Properties.molarfraction = 1.0
                                .CopyCompositions(PhaseLabel.Mixture, PhaseLabel.Liquid1)
                                .AtEquilibrium = True
                            End With
                        Case StreamInformation.Behavior.FreeWater
                            msm = FlowSheet.SimulationObjects(sinf.StreamID)
                            Dim iw = FreeWaterCompoundIndex()
                            'pure water at the condenser temperature and pressure
                            Dim zw(comps.Count - 1) As Double
                            If iw >= 0 Then zw(iw) = 1.0
                            Dim fw = If(iw >= 0, FreeWaterFlow, 0.0)
                            With msm
                                pp.CurrentMaterialStream = msm
                                .Clear()
                                .SpecType = StreamSpec.Pressure_and_Enthalpy
                                .DefinedFlow = FlowSpec.Mass
                                .Phases(0).Properties.massflow = If(iw >= 0, fw * pp.RET_VMM()(iw) / 1000, 0.0)
                                .Phases(0).Properties.molarflow = fw
                                .Phases(0).Properties.temperature = Tf(0)
                                .Phases(0).Properties.pressure = P(0)
                                If iw >= 0 Then .Phases(0).Properties.enthalpy = pp.DW_CalcEnthalpy(zw, Tf(0), P(0), PropertyPackages.State.Liquid)
                                i = 0
                                For Each subst As BaseClasses.Compound In .Phases(0).Compounds.Values
                                    subst.MoleFraction = zw(i)
                                    subst.MassFraction = zw(i)
                                    If i = iw Then compound_balances(subst.Name) -= fw
                                    i += 1
                                Next
                                .Phases(3).Properties.molarfraction = 1.0
                                .CopyCompositions(PhaseLabel.Mixture, PhaseLabel.Liquid1)
                                .AtEquilibrium = True
                            End With
                        Case StreamInformation.Behavior.Sidedraw
                            Dim sidx As Integer = StageIndex(sinf.AssociatedStage)
                            msm = FlowSheet.SimulationObjects(sinf.StreamID)
                            If sinf.StreamPhase = StreamInformation.Phase.L Or sinf.StreamPhase = StreamInformation.Phase.B Then
                                With msm
                                    pp.CurrentMaterialStream = msm
                                    .Clear()
                                    .SpecType = StreamSpec.Pressure_and_Enthalpy
                                    .DefinedFlow = FlowSpec.Mass
                                    .Phases(0).Properties.massflow = LSSf(sidx) * pp.AUX_MMM(xf(sidx)) / 1000
                                    .Phases(0).Properties.temperature = Tf(sidx)
                                    .Phases(0).Properties.pressure = P(sidx)
                                    .Phases(0).Properties.enthalpy = pp.DW_CalcEnthalpy(xf(sidx), Tf(sidx), P(sidx), PropertyPackages.State.Liquid)
                                    i = 0
                                    For Each subst As BaseClasses.Compound In .Phases(0).Compounds.Values
                                        subst.MoleFraction = xf(sidx)(i)
                                        compound_balances(subst.Name) -= xf(sidx)(i) * LSSf(sidx)
                                        i += 1
                                    Next
                                    i = 0
                                    For Each subst As BaseClasses.Compound In .Phases(0).Compounds.Values
                                        subst.MassFraction = pp.AUX_CONVERT_MOL_TO_MASS(xf(sidx))(i)
                                        i += 1
                                    Next
                                    .Phases(3).Properties.molarfraction = 1.0
                                    .CopyCompositions(PhaseLabel.Mixture, PhaseLabel.Liquid1)
                                    .AtEquilibrium = True
                                End With
                            ElseIf sinf.StreamPhase = StreamInformation.Phase.V Then
                                With msm
                                    pp.CurrentMaterialStream = msm
                                    .Clear()
                                    .SpecType = StreamSpec.Pressure_and_Enthalpy
                                    .DefinedFlow = FlowSpec.Mass
                                    .Phases(0).Properties.massflow = VSSf(sidx) * pp.AUX_MMM(yf(sidx)) / 1000
                                    .Phases(0).Properties.temperature = Tf(sidx)
                                    .Phases(0).Properties.pressure = P(sidx)
                                    .Phases(0).Properties.enthalpy = pp.DW_CalcEnthalpy(yf(sidx), Tf(sidx), P(sidx), PropertyPackages.State.Vapor)
                                    i = 0
                                    For Each subst As BaseClasses.Compound In .Phases(0).Compounds.Values
                                        subst.MoleFraction = yf(sidx)(i)
                                        compound_balances(subst.Name) -= yf(sidx)(i) * VSSf(sidx)
                                        i += 1
                                    Next
                                    i = 0
                                    For Each subst As BaseClasses.Compound In .Phases(0).Compounds.Values
                                        subst.MassFraction = pp.AUX_CONVERT_MOL_TO_MASS(yf(sidx))(i)
                                        i += 1
                                    Next
                                    .CopyCompositions(PhaseLabel.Mixture, PhaseLabel.Vapor)
                                    .Phases(2).Properties.molarfraction = 1.0
                                    .AtEquilibrium = True
                                End With
                            End If
                    End Select
                Next

                ' relative errors, against the compound's own feed or 100 ppm of the total feed, whichever is
                ' larger: the solvers converge an absolute residual, and a compound at a few ppm cannot be held
                ' to a fraction of itself that the tolerance never asked of the column as a whole
                Dim totalfeed As Double = compound_feeds.Values.Sum()
                For Each c In comps
                    compound_balances(c) = compound_balances(c) / Math.Max(compound_feeds(c), 0.0001 * totalfeed + 1.0E-20)
                Next

                Dim mintol = tol.MinY_NonZero() * 10

                If compound_balances.Values.Where(Function(b) Math.Abs(b) > mintol).Count > 0 Then
                    Dim mbal = compound_balances.Where(Function(b) Math.Abs(b.Value) > mintol).FirstOrDefault
                    Throw New Exception(L10n.T("Failed to fulfill mass balance for {0}: Relative Error = {1} [Tolerance = {2}]", mbal.Key, mbal.Value, mintol))
                End If

                'condenser/reboiler duties

                Dim esm As Streams.EnergyStream

                For Each sinf In Me.EnergyStreams.Values
                    If sinf.StreamBehavior = StreamInformation.Behavior.Distillate Then
                        'condenser
                        If sinf.StreamID <> "" Then
                            esm = FlowSheet.SimulationObjects(sinf.StreamID)
                            esm.EnergyFlow = Q(0)
                            esm.GraphicObject.Calculated = True
                        End If
                    ElseIf sinf.StreamBehavior = StreamInformation.Behavior.BottomsLiquid Then
                        'reboiler
                        If sinf.StreamID <> "" Then
                            esm = FlowSheet.SimulationObjects(sinf.StreamID)
                            If esm.GraphicObject.InputConnectors(0).IsAttached Then
                                esm.EnergyFlow = Q(Me.NumberOfStages - 1)
                            Else
                                esm.EnergyFlow = -Q(Me.NumberOfStages - 1)
                            End If
                            esm.GraphicObject.Calculated = True
                        End If
                    End If
                Next

            End If

            'rate-based mode: the efficiencies come from the solution just found; solve again while they move
            If RateBased Then RunRateBasedPasses(args)

        End Sub

        Private Sub GeneratePropertiesProfileReport()

            Dim units = FlowSheet.FlowsheetOptions.SelectedUnitSystem

            Dim reporter = New Text.StringBuilder()

            If RateBased AndAlso RateBasedEfficiencies IsNot Nothing Then
                reporter.AppendLine("========================================================")
                reporter.AppendLine("Rate-Based Stage Efficiencies (Murphree, from mass transfer)")
                reporter.AppendLine("========================================================")
                Dim cnames As String() = DirectCast(PropertyPackage, DWSIM.Thermodynamics.PropertyPackages.PropertyPackage).RET_VNAMES()
                Dim header As New Text.StringBuilder()
                For Each n In cnames
                    header.Append(String.Format("{0,12}  ", If(n.Length > 12, n.Substring(0, 12), n)))
                Next
                reporter.AppendLine(String.Format("{0,-8}{1,10}  {2}", "Stage", "Mean", header.ToString()))
                For i = 0 To RateBasedEfficiencies.Length - 1
                    Dim e = RateBasedEfficiencies(i)
                    If e Is Nothing OrElse e.Length = 0 Then Continue For
                    Dim row As New Text.StringBuilder()
                    Dim mean As Double = 0.0
                    For Each v In e
                        row.Append(String.Format("{0,12:F3}  ", v))
                        mean += v / e.Length
                    Next
                    reporter.AppendLine(String.Format("{0,-8}{1,10:F3}  {2}", i + 1, mean, row.ToString()))
                Next
                For Each l In RateBasedStageNotes
                    reporter.AppendLine(l)
                Next
                For Each l In RateBasedLog
                    reporter.AppendLine(l)
                Next
                reporter.AppendLine()
            End If

            reporter.AppendLine("========================================================")
            reporter.AppendLine(String.Format("Column Properties Profile"))
            reporter.AppendLine("========================================================")
            reporter.AppendLine()

            If TypeOf Me Is DistillationColumn Then
                reporter.AppendLine(String.Format("{0,-8}{1,16}{2,16}{3,16}{4,16}{5,16}{6,16}" +
                                              "{7,16}{8,16}{9,16}{10,16}{11,16}{12,16}{13,16}",
                                              "Stage", "P", "T",
                                              "mV", "wV", "rhoV", "etaV", "kV",
                                              "mL", "wL", "rhoL", "etaL", "kL", "sigma"))
                reporter.AppendLine(String.Format("{0,-8}{1,16}{2,16}{3,16}{4,16}{5,16}{6,16}" +
                                              "{7,16}{8,16}{9,16}{10,16}{11,16}{12,16}{13,16}",
                                              "", units.pressure, units.temperature,
                                              units.molarflow, units.massflow, units.density, units.viscosity, units.thermalConductivity,
                                              units.molarflow, units.massflow, units.density, units.viscosity, units.thermalConductivity, units.surfaceTension))
            Else
                If DirectCast(Me, AbsorptionColumn).OperationMode = AbsorptionColumn.OpMode.Extractor Then
                    reporter.AppendLine(String.Format("{0,-8}{1,16}{2,16}{3,16}{4,16}{5,16}{6,16}" +
                                              "{7,16}{8,16}{9,16}{10,16}{11,16}{12,16}",
                                              "Stage", "P", "T",
                                              "mL1", "wL1", "rhoL1", "etaL1", "kL1",
                                              "mL2", "wL2", "rhoL2", "etaL2", "kL2"))
                    reporter.AppendLine(String.Format("{0,-8}{1,16}{2,16}{3,16}{4,16}{5,16}{6,16}" +
                                              "{7,16}{8,16}{9,16}{10,16}{11,16}{12,16}",
                                              "", units.pressure, units.temperature,
                                              units.molarflow, units.massflow, units.density, units.viscosity, units.thermalConductivity,
                                              units.molarflow, units.massflow, units.density, units.viscosity, units.thermalConductivity))
                Else
                    reporter.AppendLine(String.Format("{0,-8}{1,16}{2,16}{3,16}{4,16}{5,16}{6,16}" +
                                              "{7,16}{8,16}{9,16}{10,16}{11,16}{12,16}{13,16}",
                                              "Stage", "P", "T",
                                              "mV", "wV", "rhoV", "etaV", "kV",
                                              "mL", "wL", "rhoL", "etaL", "kL", "sigma"))
                    reporter.AppendLine(String.Format("{0,-8}{1,16}{2,16}{3,16}{4,16}{5,16}{6,16}" +
                                              "{7,16}{8,16}{9,16}{10,16}{11,16}{12,16}{13,16}",
                                              "", units.pressure, units.temperature,
                                              units.molarflow, units.massflow, units.density, units.viscosity, units.thermalConductivity,
                                              units.molarflow, units.massflow, units.density, units.viscosity, units.thermalConductivity, units.surfaceTension))
                End If
            End If

            reporter.AppendLine()

            Dim pp = DirectCast(PropertyPackage, Thermodynamics.PropertyPackages.PropertyPackage)

            For i = 0 To Me.Stages.Count - 1

                Dim ms As New MaterialStream("", "", FlowSheet, pp)
                FlowSheet.AddCompoundsToMaterialStream(ms)
                pp.CurrentMaterialStream = ms

                Dim compx As Double() = xf(i)
                Dim compy As Double() = yf(i)

                Dim mV, wV, rhoV, etaV, kV, mL, wL, rhoL, etaL, kL, sigma, Ti, Pi As Double

                Ti = Tf(i)
                Pi = Stages(i).P

                If TypeOf Me Is DistillationColumn Then

                    ms.SetOverallComposition(compy)
                    ms.SetPhaseComposition(compy, PropertyPackages.Phase.Vapor)

                    mV = Vf(i).ConvertFromSI(units.molarflow)
                    wV = (Vf(i) / 1000.0 * pp.AUX_MMM(compy)).ConvertFromSI(units.massflow)
                    rhoV = pp.AUX_VAPDENS(Ti, Pi).ConvertFromSI(units.density)
                    etaV = pp.AUX_VAPVISCm(Ti, rhoV.ConvertToSI(units.density), pp.AUX_MMM(compy)).ConvertFromSI(units.viscosity)
                    If Double.IsNaN(etaV) Then etaV = 0.0
                    kV = pp.AUX_CONDTG(Ti, Pi).ConvertFromSI(units.thermalConductivity)

                Else

                    If DirectCast(Me, AbsorptionColumn).OperationMode = AbsorptionColumn.OpMode.Extractor Then

                        ms.SetOverallComposition(compy)
                        ms.SetPhaseComposition(compy, PropertyPackages.Phase.Liquid1)
                        ms.SetPhaseComposition(compy, PropertyPackages.Phase.Liquid)

                        mV = Vf(i).ConvertFromSI(units.molarflow)
                        wV = (Vf(i) / 1000.0 * pp.AUX_MMM(compy)).ConvertFromSI(units.massflow)
                        rhoV = pp.AUX_LIQDENS(Ti, Pi).ConvertFromSI(units.density)
                        etaV = pp.AUX_LIQVISCm(Ti, pp.AUX_MMM(compy)).ConvertFromSI(units.viscosity)
                        If Double.IsNaN(etaV) Then etaV = 0.0
                        kV = pp.AUX_CONDTL(Ti).ConvertFromSI(units.thermalConductivity)

                    Else

                        ms.SetOverallComposition(compy)
                        ms.SetPhaseComposition(compy, PropertyPackages.Phase.Vapor)

                        mV = Vf(i).ConvertFromSI(units.molarflow)
                        wV = (Vf(i) / 1000.0 * pp.AUX_MMM(compy)).ConvertFromSI(units.massflow)
                        rhoV = pp.AUX_VAPDENS(Ti, Pi).ConvertFromSI(units.density)
                        etaV = pp.AUX_VAPVISCm(Ti, rhoV.ConvertToSI(units.density), pp.AUX_MMM(compy)).ConvertFromSI(units.viscosity)
                        If Double.IsNaN(etaV) Then etaV = 0.0
                        kV = pp.AUX_CONDTG(Ti, Pi).ConvertFromSI(units.thermalConductivity)

                    End If

                End If

                ms.SetOverallComposition(compx)
                ms.SetPhaseComposition(compx, PropertyPackages.Phase.Liquid1)
                ms.SetPhaseComposition(compx, PropertyPackages.Phase.Liquid)

                mL = Lf(i).ConvertFromSI(units.molarflow)
                wL = (Lf(i) / 1000.0 * pp.AUX_MMM(compx)).ConvertFromSI(units.massflow)
                rhoL = pp.AUX_LIQDENS(Ti, Pi).ConvertFromSI(units.density)
                etaL = pp.AUX_LIQVISCm(Ti, pp.AUX_MMM(compx)).ConvertFromSI(units.viscosity)
                kL = pp.AUX_CONDTL(Ti).ConvertFromSI(units.thermalConductivity)

                sigma = pp.AUX_SURFTM(Ti).ConvertFromSI(units.surfaceTension)

                If TypeOf Me Is DistillationColumn Then

                    reporter.AppendLine(String.Format("{0,-8}{1,16:G6}{2,16:G6}{3,16:G6}{4,16:G6}{5,16:G6}{6,16:G6}" +
                                                   "{7,16:G6}{8,16:G6}{9,16:G6}{10,16:G6}{11,16:G6}{12,16:G6}{13,16:G6}",
                                                   i + 1, Pi.ConvertFromSI(units.pressure), Ti.ConvertFromSI(units.temperature),
                                                   mV, wV, rhoV, etaV, kV, mL, wL, rhoL, etaL, kL, sigma))

                Else

                    If DirectCast(Me, AbsorptionColumn).OperationMode = AbsorptionColumn.OpMode.Extractor Then

                        reporter.AppendLine(String.Format("{0,-8}{1,16:G6}{2,16:G6}{3,16:G6}{4,16:G6}{5,16:G6}{6,16:G6}" +
                                                   "{7,16:G6}{8,16:G6}{9,16:G6}{10,16:G6}{11,16:G6}{12,16:G6}",
                                                   i + 1, Pi.ConvertFromSI(units.pressure), Ti.ConvertFromSI(units.temperature),
                                                   mL, wL, rhoL, etaL, kL, mV, wV, rhoV, etaV, kV))

                    Else

                        reporter.AppendLine(String.Format("{0,-8}{1,16:G6}{2,16:G6}{3,16:G6}{4,16:G6}{5,16:G6}{6,16:G6}" +
                                                   "{7,16:G6}{8,16:G6}{9,16:G6}{10,16:G6}{11,16:G6}{12,16:G6}{13,16:G6}",
                                                   i + 1, Pi.ConvertFromSI(units.pressure), Ti.ConvertFromSI(units.temperature),
                                                   mV, wV, rhoV, etaV, kV, mL, wL, rhoL, etaL, kL, sigma))

                    End If

                End If

                ms = Nothing
                pp.CurrentMaterialStream = Nothing

            Next

            reporter.AppendLine()

            ColumnPropertiesProfile = reporter.ToString()

        End Sub

        Public Overrides Sub DeCalculate()

            Dim i As Integer

            'update output streams

            'product flows

            Dim sinf As StreamInformation
            Dim msm As MaterialStream = Nothing

            For Each sinf In Me.MaterialStreams.Values
                If FlowSheet.SimulationObjects.ContainsKey(sinf.StreamID) Then
                    Select Case sinf.StreamBehavior
                        Case StreamInformation.Behavior.Distillate
                            msm = FlowSheet.SimulationObjects(sinf.StreamID)
                            With msm
                                .Phases(0).Properties.massflow = 0
                                .Phases(0).Properties.temperature = 0
                                .Phases(0).Properties.pressure = 0
                                i = 0
                                For Each subst As BaseClasses.Compound In .Phases(0).Compounds.Values
                                    subst.MoleFraction = 0
                                    i += 1
                                Next
                            End With
                        Case StreamInformation.Behavior.OverheadVapor
                            msm = FlowSheet.SimulationObjects(sinf.StreamID)
                            With msm
                                .Phases(0).Properties.massflow = 0
                                .Phases(0).Properties.temperature = 0
                                .Phases(0).Properties.pressure = 0
                                i = 0
                                For Each subst As BaseClasses.Compound In .Phases(0).Compounds.Values
                                    subst.MoleFraction = 0
                                    i += 1
                                Next
                            End With
                        Case StreamInformation.Behavior.BottomsLiquid
                            msm = FlowSheet.SimulationObjects(sinf.StreamID)
                            With msm
                                .Phases(0).Properties.massflow = 0
                                .Phases(0).Properties.temperature = 0
                                .Phases(0).Properties.pressure = 0
                                i = 0
                                For Each subst As BaseClasses.Compound In .Phases(0).Compounds.Values
                                    subst.MoleFraction = 0
                                    i += 1
                                Next
                            End With
                        Case StreamInformation.Behavior.FreeWater
                            msm = FlowSheet.SimulationObjects(sinf.StreamID)
                            With msm
                                .Phases(0).Properties.massflow = 0
                                .Phases(0).Properties.temperature = 0
                                .Phases(0).Properties.pressure = 0
                                For Each subst As BaseClasses.Compound In .Phases(0).Compounds.Values
                                    subst.MoleFraction = 0
                                Next
                            End With
                        Case StreamInformation.Behavior.Sidedraw
                            Dim sidx As Integer = StageIndex(sinf.AssociatedStage)
                            msm = FlowSheet.SimulationObjects(sinf.StreamID)
                            If sinf.StreamPhase = StreamInformation.Phase.L Then
                                With msm
                                    .Phases(0).Properties.massflow = 0
                                    .Phases(0).Properties.temperature = 0
                                    .Phases(0).Properties.pressure = 0
                                    i = 0
                                    For Each subst As BaseClasses.Compound In .Phases(0).Compounds.Values
                                        subst.MoleFraction = 0
                                        i += 1
                                    Next
                                End With
                            ElseIf sinf.StreamPhase = StreamInformation.Phase.V Then
                                With msm
                                    .Phases(0).Properties.massflow = 0
                                    .Phases(0).Properties.temperature = 0
                                    .Phases(0).Properties.pressure = 0
                                    i = 0
                                    For Each subst As BaseClasses.Compound In .Phases(0).Compounds.Values
                                        subst.MoleFraction = 0
                                        i += 1
                                    Next
                                End With
                            End If
                    End Select
                End If
            Next

            'condenser/reboiler duties

            Dim esm As New Streams.EnergyStream("", "")

            For Each sinf In Me.EnergyStreams.Values
                If FlowSheet.SimulationObjects.ContainsKey(sinf.StreamID) Then
                    If sinf.StreamBehavior = StreamInformation.Behavior.Distillate Then
                        'condenser
                        esm = FlowSheet.SimulationObjects(sinf.StreamID)
                        esm.EnergyFlow = 0
                        esm.GraphicObject.Calculated = False
                    ElseIf sinf.StreamBehavior = StreamInformation.Behavior.BottomsLiquid Then
                        'reboiler
                        esm = FlowSheet.SimulationObjects(sinf.StreamID)
                        esm.EnergyFlow = 0
                        esm.GraphicObject.Calculated = False
                    End If
                End If
            Next

        End Sub

        Public Overrides Sub Validate()

            Dim sinf As StreamInformation
            Dim feedok As Boolean = False
            Dim rmok As Boolean = False
            Dim cmok As Boolean = False
            Dim cmvok As Boolean = False

            'check existence/status of all specified material streams

            For Each sinf In Me.MaterialStreams.Values
                If Not FlowSheet.SimulationObjects.ContainsKey(sinf.StreamID) Then
                    Throw New Exception(FlowSheet.GetTranslatedString("DCStreamMissingException"))
                Else
                    Select Case sinf.StreamBehavior
                        Case StreamInformation.Behavior.Feed
                            If sinf.AssociatedStage = "" Then
                                Dim fs = FlowSheet.SimulationObjects(sinf.StreamID).GraphicObject.Tag
                                Throw New Exception(L10n.T("Please set the Column Stage for Feed Stream '{0}'.", fs))
                            End If
                            feedok = True
                        Case StreamInformation.Behavior.Distillate
                            cmok = True
                        Case StreamInformation.Behavior.OverheadVapor
                            cmvok = True
                        Case StreamInformation.Behavior.BottomsLiquid
                            rmok = True
                    End Select
                End If
            Next

            'check if all connections were done correctly

            Select Case Me.ColumnType
                Case ColType.DistillationColumn
                    Dim dcol = DirectCast(Me, DistillationColumn)
                    If dcol.ReboiledAbsorber Then
                        cmok = True
                    End If
                    Select Case Me.CondenserType
                        Case condtype.Total_Condenser
                            If Not feedok Or Not cmok Or Not rmok Then
                                Throw New Exception(FlowSheet.GetTranslatedString("DCConnectionMissingException"))
                            ElseIf Not cmvok And Me.CondenserType = condtype.Partial_Condenser Then
                                Throw New Exception(FlowSheet.GetTranslatedString("DCConnectionMissingException"))
                            End If
                        Case condtype.Partial_Condenser
                            If Not feedok Or Not cmok Or Not cmvok Or Not rmok Then
                                Throw New Exception(FlowSheet.GetTranslatedString("DCConnectionMissingException"))
                            ElseIf Not cmvok And Me.CondenserType = condtype.Partial_Condenser Then
                                Throw New Exception(FlowSheet.GetTranslatedString("DCConnectionMissingException"))
                            End If
                        Case condtype.Full_Reflux
                            If Not feedok Or Not cmvok Or Not rmok Then
                                Throw New Exception(FlowSheet.GetTranslatedString("DCConnectionMissingException"))
                            End If
                    End Select
                Case ColType.AbsorptionColumn
                    If Not feedok Or Not rmok Or Not (cmvok Or cmok) Then
                        Throw New Exception(FlowSheet.GetTranslatedString("DCConnectionMissingException"))
                    End If
            End Select

            'all ok, proceed to calculations...

        End Sub

        Public Overrides Function GetChartModelNames() As List(Of String)

            Return New List(Of String)({"Temperature Profile", "Pressure Profile", "Vapor Flow Profile", "Liquid Flow Profile"})

        End Function

        Public Overrides Function GetChartModel(name As String) As Object
            Dim su = FlowSheet.FlowsheetOptions.SelectedUnitSystem

            Dim model = New PlotModel() With {.Subtitle = name, .Title = GraphicObject.Tag}

            model.TitleFontSize = 11
            model.SubtitleFontSize = 10

            model.Axes.Add(New LinearAxis() With {
                .MajorGridlineStyle = LineStyle.Dash,
                .MinorGridlineStyle = LineStyle.Dot,
                .Position = AxisPosition.Bottom,
                .FontSize = 10
            })

            model.Axes.Add(New LinearAxis() With {
                .MajorGridlineStyle = LineStyle.Dash,
                .MinorGridlineStyle = LineStyle.Dot,
                .Position = AxisPosition.Left,
                .FontSize = 10,
                .Title = "Stage",
                .StartPosition = 1,
                .EndPosition = 0,
                .MajorStep = 1.0,
                .MinorStep = 0.5
            })

            model.LegendFontSize = 11
            model.LegendPlacement = LegendPlacement.Outside
            model.LegendOrientation = LegendOrientation.Horizontal
            model.LegendPosition = LegendPosition.BottomCenter
            model.TitleHorizontalAlignment = TitleHorizontalAlignment.CenteredWithinView

            Dim py = PopulateColumnData(0)

            Select Case name
                Case "Temperature Profile"
                    model.AddLineSeries(PopulateColumnData(2), py)
                    model.Axes(0).Title = "Temperature (" + su.temperature + ")"
                Case "Pressure Profile"
                    model.AddLineSeries(PopulateColumnData(1), py)
                    model.Axes(0).Title = "Pressure (" + su.pressure + ")"
                Case "Vapor Flow Profile"
                    model.AddLineSeries(PopulateColumnData(3), py)
                    model.Axes(0).Title = "Molar Flow (" + su.molarflow + ")"
                Case "Liquid Flow Profile"
                    model.AddLineSeries(PopulateColumnData(4), py)
                    model.Axes(0).Title = "Molar Flow (" + su.molarflow + ")"
            End Select

            Return model

        End Function

        Private Function PopulateColumnData(position As Integer) As List(Of Double)
            Dim su = FlowSheet.FlowsheetOptions.SelectedUnitSystem
            Dim vec As New List(Of Double)()
            Select Case position
                Case 0
                    'stage
                    Dim comp_ant As Double = 1.0F
                    For Each st In Stages
                        vec.Add(comp_ant)
                        comp_ant += 1.0F
                    Next
                    Exit Select
                Case 1
                    'pressure
                    vec = SystemsOfUnits.Converter.ConvertArrayFromSI(su.pressure, P0).ToList()
                    Exit Select
                Case 2
                    'temperature
                    vec = SystemsOfUnits.Converter.ConvertArrayFromSI(su.temperature, Tf).ToList()
                    Exit Select
                Case 3
                    'vapor flow
                    vec = SystemsOfUnits.Converter.ConvertArrayFromSI(su.molarflow, Vf).ToList()
                    Exit Select
                Case 4
                    'liquid flow
                    vec = SystemsOfUnits.Converter.ConvertArrayFromSI(su.molarflow, Lf).ToList()
                    Exit Select
            End Select
            Return vec
        End Function

    End Class

End Namespace


''' <summary>
''' Contains auxiliary data classes for rigorous separation operations such as distillation and absorption column stage parameters and specifications.
''' </summary>
Namespace UnitOperations.Auxiliary.SepOps

    <System.Serializable()> Public Class Parameter

        Implements Interfaces.ICustomXMLSerialization

        Enum ParameterType
            Fixed
            Variable
        End Enum

        Private m_value As Double
        Private m_type As ParameterType = ParameterType.Fixed
        Private _minval, _maxval As Double

        Public Property MaxVal() As Double
            Get
                Return _maxval
            End Get
            Set(ByVal value As Double)
                _maxval = value
            End Set
        End Property

        Public Property MinVal() As Double
            Get
                Return _minval
            End Get
            Set(ByVal value As Double)
                _minval = value
            End Set
        End Property

        Public Property Value() As Double
            Get
                Return m_value
            End Get
            Set(ByVal value As Double)
                m_value = value
            End Set
        End Property

        Public Property ParamType() As ParameterType
            Get
                Return m_type
            End Get
            Set(ByVal value As ParameterType)
                m_type = value
            End Set
        End Property

        Public Overrides Function ToString() As String
            Return Me.Value.ToString
        End Function

        Public Function LoadData(data As System.Collections.Generic.List(Of System.Xml.Linq.XElement)) As Boolean Implements Interfaces.ICustomXMLSerialization.LoadData

            XMLSerializer.XMLSerializer.Deserialize(Me, data)
            Return True

        End Function

        Public Function SaveData() As System.Collections.Generic.List(Of System.Xml.Linq.XElement) Implements Interfaces.ICustomXMLSerialization.SaveData

            Return XMLSerializer.XMLSerializer.Serialize(Me)

        End Function

    End Class

    <System.Serializable()> Public Class Stage

        Implements Interfaces.ICustomXMLSerialization

        Public Property Name As String = ""

        Public Property ID As String = ""

        Public ReadOnly Property Kvalues As Dictionary(Of String, Parameter)

        Public ReadOnly Property v As Dictionary(Of String, Parameter)

        Public ReadOnly Property l As Dictionary(Of String, Parameter)

        Public Property P As Double

        Public Property T As Double

        Public Property Efficiency As Double = 1.0

        Public Property Q As New Parameter

        Public Property Vss As New Parameter

        Public Property Lss As New Parameter

        Public Property Vout As New Parameter

        Public Property Vin As New Parameter

        Public Property Lout As New Parameter

        Public Property Lin As New Parameter

        Public Property F As New Parameter

        Public Property DryTrayPressureDropCoefficient As Double = 0.085

        Public Property LiquidFlowEquationCoefficient_Alpha As Double = 1.84

        Public Property LiquidFlowEquationCoefficient_Beta As Double = 0.6

        Public Property TotalHoleArea As Double = 0.8

        Public Property DowncomerLength As Double = 0.1

        Public Property DowncomerHeight As Double = 0.3

        Public Property DowncomerArea As Double = 0.0

        Public Property LiquidLevel As Double = 0.0

        Public Property StageHeight As Double = 0.0

        ''' <summary>True when the stage is a slice of a packed bed (set by the Column Internals tool): the dynamic model then takes
        ''' its vapour flow from the bed pressure drop and its liquid flow from the bed holdup instead of the tray equations.</summary>
        Public Property IsPacked As Boolean = False

        ''' <summary>The packing of a packed stage: the catalogue name and, for a user-defined packing, its constants.</summary>
        Public Property PackingName As String = ""

        Public Property PackingStructured As Boolean = False

        Public Property PackingFp As Double = Double.NaN

        Public Property PackingFpd As Double = Double.NaN

        Public Property PackingArea As Double = Double.NaN

        Public Property PackingVoid As Double = Double.NaN

        Public Property PackingCh As Double = Double.NaN

        Public Property PackingCp As Double = Double.NaN

        Public Property PackingCs As Double = Double.NaN

        Public Property PackingCorrugationSide As Double = Double.NaN

        Public Property PackingCorrugationAngle As Double = 45.0

        ''' <summary>The capacity and pressure drop model of the bed (0 Robbins, 1 Billet and Schultes, 2 Rocha, Bravo and Fair).</summary>
        Public Property PackingModel As Integer = 0

        Public Property AccumulationStream As MaterialStream

        Sub New(_id As String)

            ID = _id

            Kvalues = New Dictionary(Of String, Parameter)
            l = New Dictionary(Of String, Parameter)
            v = New Dictionary(Of String, Parameter)

        End Sub

        Public Function LoadData(data As System.Collections.Generic.List(Of System.Xml.Linq.XElement)) As Boolean Implements Interfaces.ICustomXMLSerialization.LoadData

            XMLSerializer.XMLSerializer.Deserialize(Me, data)
            'Legacy fix: stages created before the Efficiency default was set to 1.0 were saved with
            'Efficiency = 0, which degenerates the equilibrium (E) equations in the column solvers.
            'A zero Murphree stage efficiency is physically meaningless (the stage would do nothing),
            'so treat a non-positive stored value as the default of 1.0.
            If Efficiency <= 0.0 Then Efficiency = 1.0
            Dim fields As Reflection.PropertyInfo() = Me.GetType.GetProperties()
            For Each fi As Reflection.PropertyInfo In fields
                Dim propname As String = fi.Name
                If TypeOf Me.GetType.GetProperty(fi.Name).PropertyType Is IDictionary(Of String, Parameter) Then
                    Dim xel As XElement = (From xmlprop In data Select xmlprop Where xmlprop.Name = propname).SingleOrDefault
                    If Not xel Is Nothing Then
                        Dim val As List(Of XElement) = xel.Elements.ToList()
                        For Each xel2 As XElement In val
                            Dim p As New Parameter()
                            p.LoadData(xel2.Elements.ToList)
                            DirectCast(Me.GetType.GetProperty(fi.Name).PropertyType, IDictionary(Of String, Parameter)).Add(xel.@Key, p)
                        Next
                    End If
                End If
            Next
            Return True
        End Function

        Public Function SaveData() As System.Collections.Generic.List(Of System.Xml.Linq.XElement) Implements Interfaces.ICustomXMLSerialization.SaveData

            Dim elements As List(Of System.Xml.Linq.XElement) = XMLSerializer.XMLSerializer.Serialize(Me)
            Dim ci As Globalization.CultureInfo = Globalization.CultureInfo.InvariantCulture
            With elements
                Dim fields As Reflection.PropertyInfo() = Me.GetType.GetProperties()
                For Each fi As Reflection.PropertyInfo In fields
                    If TypeOf Me.GetType.GetProperty(fi.Name).PropertyType Is IDictionary(Of String, Parameter) Then
                        Dim collection As IDictionary(Of String, Parameter) = DirectCast(Me.GetType.GetProperty(fi.Name).GetValue(Me, Nothing), IDictionary(Of String, Parameter))
                        .Add(New XElement(fi.Name))
                        For Each kvp As KeyValuePair(Of String, Parameter) In collection
                            .Item(.Count - 1).Add(New XElement("Item", New XAttribute("Key", kvp.Key), kvp.Value.SaveData.ToArray))
                        Next
                    End If
                Next
            End With

            Return elements

        End Function

    End Class

    <System.Serializable()> Public Class InitialEstimates

        Implements Interfaces.ICustomXMLSerialization

        Public Property VaporProductFlowRate As Double?
        Public Property DistillateFlowRate As Double?
        Public Property BottomsFlowRate As Double?
        Public Property RefluxRatio As Double?

        Private _liqcompositions As New List(Of Dictionary(Of String, Parameter))
        Private _vapcompositions As New List(Of Dictionary(Of String, Parameter))
        Private _stagetemps As New List(Of Parameter)
        Private _liqmolflows As New List(Of Parameter)
        Private _vapmolflows As New List(Of Parameter)

        Public Function ValidateTemperatures() As Boolean

            If _stagetemps.Count = 0 Then Return False

            If _stagetemps.Select(Function(x) x.Value).ToArray().Sum = 0.0 Then Return False

            If Not _stagetemps.Select(Function(x) x.Value).ToArray().IsValid Then Return False

            Return True

        End Function

        Public Function ValidateVaporFlows() As Boolean

            If _vapmolflows.Count = 0 Then Return False

            If _vapmolflows.Select(Function(x) x.Value).ToArray().Sum = 0.0 Then Return False

            If Not _vapmolflows.Select(Function(x) x.Value).ToArray().IsValid Then Return False

            Return True

        End Function

        Public Function ValidateLiquidFlows() As Boolean

            If _liqmolflows.Count = 0 Then Return False

            If _liqmolflows.Select(Function(x) x.Value).ToArray().Sum = 0.0 Then Return False

            If Not _liqmolflows.Select(Function(x) x.Value).ToArray().IsValid Then Return False

            Return True

        End Function

        Public Function ValidateCompositions() As Boolean

            If _liqcompositions.Select(Function(x) x.Values.Select(Function(x2) x2.Value).Sum).Sum = 0.0 Then
                Return False
            End If
            If _vapcompositions.Select(Function(x) x.Values.Select(Function(x2) x2.Value).Sum).Sum = 0.0 Then
                Return False
            End If
            If Not _liqcompositions.Select(Function(x) x.Values.Select(Function(x2) x2.Value).Sum).ToArray().IsValid Then
                Return False
            End If
            If Not _vapcompositions.Select(Function(x) x.Values.Select(Function(x2) x2.Value).Sum).ToArray().IsValid Then
                Return False
            End If

            If _liqcompositions.Count = 0 Then Return False
            If _vapcompositions.Count = 0 Then Return False

            Return True

        End Function

        Public Function LoadData(data As System.Collections.Generic.List(Of System.Xml.Linq.XElement)) As Boolean Implements Interfaces.ICustomXMLSerialization.LoadData

            XMLSerializer.XMLSerializer.Deserialize(Me, data)

            For Each xel As XElement In (From xel2 As XElement In data Select xel2 Where xel2.Name = "LiquidCompositions").SingleOrDefault.Elements.ToList
                Dim var As New Dictionary(Of String, Parameter)
                For Each xel2 As XElement In xel.Elements
                    Dim p As New Parameter
                    p.LoadData(xel2.Elements.ToList)
                    var.Add(xel2.@ID, p)
                Next
                _liqcompositions.Add(var)
            Next

            For Each xel As XElement In (From xel2 As XElement In data Select xel2 Where xel2.Name = "VaporCompositions").SingleOrDefault.Elements.ToList
                Dim var As New Dictionary(Of String, Parameter)
                For Each xel2 As XElement In xel.Elements
                    Dim p As New Parameter
                    p.LoadData(xel2.Elements.ToList)
                    var.Add(xel2.@ID, p)
                Next
                _vapcompositions.Add(var)
            Next

            For Each xel As XElement In (From xel2 As XElement In data Select xel2 Where xel2.Name = "StageTemps").SingleOrDefault.Elements.ToList
                Dim var As New Parameter
                var.LoadData(xel.Elements.ToList)
                _stagetemps.Add(var)
            Next

            For Each xel As XElement In (From xel2 As XElement In data Select xel2 Where xel2.Name = "LiqMoleFlows").SingleOrDefault.Elements.ToList
                Dim var As New Parameter
                var.LoadData(xel.Elements.ToList)
                _liqmolflows.Add(var)
            Next

            For Each xel As XElement In (From xel2 As XElement In data Select xel2 Where xel2.Name = "VapMoleFlows").SingleOrDefault.Elements.ToList
                Dim var As New Parameter
                var.LoadData(xel.Elements.ToList)
                _vapmolflows.Add(var)
            Next
            Return True
        End Function

        Public Function SaveData() As System.Collections.Generic.List(Of System.Xml.Linq.XElement) Implements Interfaces.ICustomXMLSerialization.SaveData

            Dim elements = XMLSerializer.XMLSerializer.Serialize(Me)
            Dim ci As Globalization.CultureInfo = Globalization.CultureInfo.InvariantCulture

            With elements

                .Add(New XElement("LiquidCompositions"))
                For Each dict As Dictionary(Of String, Parameter) In _liqcompositions
                    .Item(.Count - 1).Add(New XElement("LiquidComposition"))
                    For Each kvp As KeyValuePair(Of String, Parameter) In dict
                        .Item(.Count - 1).Elements.Last.Add(New XElement("Compound", New XAttribute("ID", kvp.Key), kvp.Value.SaveData.ToArray))
                    Next
                Next
                .Add(New XElement("VaporCompositions"))
                For Each dict As Dictionary(Of String, Parameter) In _vapcompositions
                    .Item(.Count - 1).Add(New XElement("VaporComposition"))
                    For Each kvp As KeyValuePair(Of String, Parameter) In dict
                        .Item(.Count - 1).Elements.Last.Add(New XElement("Compound", New XAttribute("ID", kvp.Key), kvp.Value.SaveData.ToArray))
                    Next
                Next
                .Add(New XElement("StageTemps"))
                For Each p As Parameter In _stagetemps
                    .Item(.Count - 1).Add(New XElement("StageTemp", p.SaveData.ToArray))
                Next
                .Add(New XElement("LiqMoleFlows"))
                For Each p As Parameter In _liqmolflows
                    .Item(.Count - 1).Add(New XElement("LiqMoleFlow", p.SaveData.ToArray))
                Next
                .Add(New XElement("VapMoleFlows"))
                For Each p As Parameter In _vapmolflows
                    .Item(.Count - 1).Add(New XElement("VapMoleFlow", p.SaveData.ToArray))
                Next

            End With

            Return elements

        End Function

        Public ReadOnly Property LiqCompositions() As List(Of Dictionary(Of String, Parameter))
            Get
                Return _liqcompositions
            End Get
        End Property

        Public ReadOnly Property VapCompositions() As List(Of Dictionary(Of String, Parameter))
            Get
                Return _vapcompositions
            End Get
        End Property

        Public ReadOnly Property StageTemps() As List(Of Parameter)
            Get
                Return _stagetemps
            End Get
        End Property

        Public ReadOnly Property LiqMolarFlows() As List(Of Parameter)
            Get
                Return _liqmolflows
            End Get
        End Property

        Public ReadOnly Property VapMolarFlows() As List(Of Parameter)
            Get
                Return _vapmolflows
            End Get
        End Property

        Sub New()
            _liqcompositions = New List(Of Dictionary(Of String, Parameter))
            _vapcompositions = New List(Of Dictionary(Of String, Parameter))
            _stagetemps = New List(Of Parameter)
            _liqmolflows = New List(Of Parameter)
            _vapmolflows = New List(Of Parameter)
        End Sub

    End Class

    Public Class ColumnSolverInputData

        Public Property ColumnObject As Column

        Public Property CalculationMode As Integer = 0

        Public Property NumberOfCompounds As Integer
        Public Property NumberOfStages As Integer

        Public Property MaximumIterations As Integer
        Public Property EarlyStopIteration As Integer = -1
        Public Property Tolerances() As List(Of Double)

        Public Property StageTemperatures As List(Of Double)
        Public Property StagePressures As List(Of Double)
        Public Property StageHeats As List(Of Double)
        Public Property StageEfficiencies As List(Of Double)

        ''' <summary>Rate-based mode: the Murphree efficiency of every component on every stage (stage x compound); Nothing to use the stage values.</summary>
        Public Property ComponentEfficiencies As List(Of Double()) = Nothing

        Public Property FeedFlows As List(Of Double)
        Public Property FeedCompositions As List(Of Double())
        Public Property FeedEnthalpies As List(Of Double)
        Public Property VaporFlows As List(Of Double)
        Public Property VaporCompositions As List(Of Double())
        Public Property LiquidFlows As List(Of Double)
        Public Property LiquidCompositions As List(Of Double())
        Public Property VaporSideDraws As List(Of Double)
        Public Property LiquidSideDraws As List(Of Double)

        Public Property Kvalues As List(Of Double())
        Public Property OverallCompositions As List(Of Double())

        Public Property CondenserType As condtype
        Public Property ColumnType As ColType

        Public Property CondenserSpec As ColumnSpec
        Public Property ReboilerSpec As ColumnSpec

        Public Property L1trials As List(Of Double())
        Public Property L2trials As List(Of Double())
        Public Property x1trials As List(Of Double()())
        Public Property x2trials As List(Of Double()())

        Public Property SubcoolingDeltaT As Double = 0.0

    End Class

    Public Class ColumnSolverOutputData

        Public Property IterationsTaken As Integer
        Public Property FinalError As Double
        Public Property StageTemperatures As List(Of Double)
        Public Property StageHeats As List(Of Double)
        Public Property VaporFlows As List(Of Double)
        Public Property VaporCompositions As List(Of Double())
        Public Property LiquidFlows As List(Of Double)
        Public Property LiquidCompositions As List(Of Double())
        Public Property VaporSideDraws As List(Of Double)
        Public Property LiquidSideDraws As List(Of Double)
        Public Property Kvalues As List(Of Double())

        ''' <summary>Free water decanted from the condenser, mol/s, pure water; zero when the solver does not decant it.</summary>
        Public Property FreeWaterFlow As Double = 0.0

        ''' <summary>True when the solver handled the free water product (even at zero flow).</summary>
        Public Property FreeWaterDecanted As Boolean = False

    End Class

    <System.Serializable()> Public Class StreamInformation

        Implements Interfaces.ICustomXMLSerialization

        Public Enum Type
            Material = 0
            Energy = 1
        End Enum

        Public Enum Behavior
            Distillate = 0
            BottomsLiquid = 1
            Feed = 2
            Sidedraw = 3
            OverheadVapor = 4
            SideOpLiquidProduct = 5
            SideOpVaporProduct = 6
            Steam = 7
            InterExchanger = 8
            ''' <summary>Water decanted from the condenser as a free water phase (a side connector of the column).</summary>
            FreeWater = 9
        End Enum

        Public Enum Phase
            L = 0
            V = 1
            B = 2
            None = 3
        End Enum

        Public Enum Position
            Above = 0
            Below = 1
        End Enum

        Public Property StreamID As String = ""

        Public Function LoadData(data As System.Collections.Generic.List(Of System.Xml.Linq.XElement)) As Boolean Implements Interfaces.ICustomXMLSerialization.LoadData

            Dim xel = (From xe In data Select xe Where xe.Name = "Name").SingleOrDefault

            XMLSerializer.XMLSerializer.Deserialize(Me, data)

            If Not xel Is Nothing Then Me.StreamID = xel.Value
            If Me.StreamID = "" Then Me.StreamID = Me.ID

            Return True

        End Function

        Public Function SaveData() As System.Collections.Generic.List(Of System.Xml.Linq.XElement) Implements Interfaces.ICustomXMLSerialization.SaveData

            Return XMLSerializer.XMLSerializer.Serialize(Me)

        End Function

        Public Property FlowRate As Parameter

        Public Property ID As String = ""

        Public Property SideOpID As String = ""

        Public Property StreamPhase As Phase = Phase.L

        Public Property StreamBehavior As Behavior = Behavior.Feed

        Public Property StreamType As Type = Type.Material

        Public Property StreamPosition As Position = Position.Above

        Public Property AssociatedStage As String = ""

        Sub New()
            FlowRate = New Parameter
        End Sub

        Sub New(ByVal _id As String, ByVal _streamID As String, ByVal _associatedstage As String, ByVal _t As Type, ByVal _bhv As Behavior, ByVal _ph As Phase)
            Me.New()
            ID = _id
            AssociatedStage = _associatedstage
            StreamType = _t
            StreamBehavior = _bhv
            StreamPhase = _ph
        End Sub

    End Class

    <System.Serializable()> Public Class ColumnSpec

        Implements Interfaces.ICustomXMLSerialization

        Public Enum SpecType
            Heat_Duty = 0
            Product_Molar_Flow_Rate = 1
            Component_Molar_Flow_Rate = 2
            Product_Mass_Flow_Rate = 3
            Component_Mass_Flow_Rate = 4
            Component_Fraction = 5
            Component_Recovery = 6
            Stream_Ratio = 7
            Temperature = 8
            Feed_Recovery = 9
        End Enum

        Public Function LoadData(data As System.Collections.Generic.List(Of System.Xml.Linq.XElement)) As Boolean Implements Interfaces.ICustomXMLSerialization.LoadData

            XMLSerializer.XMLSerializer.Deserialize(Me, data)
            If SpecUnit = "W" Then SpecUnit = "Mass"
            If SpecUnit = "We" Then SpecUnit = "Mass"
            Return True

        End Function

        Public Function SaveData() As System.Collections.Generic.List(Of System.Xml.Linq.XElement) Implements Interfaces.ICustomXMLSerialization.SaveData

            Return XMLSerializer.XMLSerializer.Serialize(Me)

        End Function

        Sub New()

        End Sub

        Public Property SpecUnit As String = ""

        Public Property SpecValue As Double

        Public Property ComponentID As String = ""

        Public Property ComponentIndex As Integer

        Public Property StageNumber As Integer

        Public Property SType As SpecType = SpecType.Component_Molar_Flow_Rate

        Public Property CalculatedValue As Double

        Public Property InitialEstimate As Double?

    End Class

    Public MustInherit Class ColumnSolver

        ''' <summary>The Murphree efficiency of component j on stage i: the rate-based value when there is one, the stage value otherwise.</summary>
        Protected Shared Function Ef(effc()() As Double, eff() As Double, i As Integer, j As Integer) As Double
            If effc IsNot Nothing AndAlso i < effc.Length AndAlso effc(i) IsNot Nothing AndAlso j < effc(i).Length Then Return effc(i)(j)
            Return eff(i)
        End Function

        ''' <summary>The efficiency to apply on stage i to component j given its equilibrium vapour value ystar = K x and the
        ''' vapour ynext arriving from the stage below (both may be scaled by the same flow). An efficiency above 1 is applied
        ''' as given when the component is enriched on the stage; when it is stripped (ystar below ynext) the overshoot below
        ''' the equilibrium value is stopped at half of it, so the outlet fraction stays positive whatever the efficiency.</summary>
        Protected Shared Function Ef(effc()() As Double, eff() As Double, i As Integer, j As Integer, ystar As Double, ynext As Double) As Double
            Dim e = Ef(effc, eff, i, j)
            If e <= 1.0 OrElse ystar >= ynext OrElse ynext <= 0.0 Then Return e
            Return Math.Min(e, (ynext - 0.5 * Math.Max(ystar, 0.0)) / (ynext - Math.Max(ystar, 0.0)))
        End Function

        Public MustOverride ReadOnly Property Name As String

        Public MustOverride ReadOnly Property Description As String

        Public MustOverride Function SolveColumn(input As ColumnSolverInputData) As ColumnSolverOutputData

        Public Overridable Function SolveColumn(col As Column, input As ColumnSolverInputData) As ColumnSolverOutputData

            Throw New NotImplementedException()

        End Function

    End Class

End Namespace
