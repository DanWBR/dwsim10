'    Heater Calculation Routines 
'    Copyright 2008 Daniel Wagner O. de Medeiros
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


Imports DWSIM.Thermodynamics
Imports DWSIM.Thermodynamics.Streams
Imports DWSIM.SharedClasses
Imports DWSIM.UnitOperations.UnitOperations.Auxiliary
Imports DWSIM.Thermodynamics.BaseClasses
Imports DWSIM.Interfaces.Enums
Imports DWSIM.Localization

Namespace UnitOperations

    ''' <summary>
    ''' Represents a heater unit operation that raises the temperature of an inlet material stream
    ''' by adding a specified amount of heat, targeting an outlet temperature, outlet vapor fraction,
    ''' or temperature change. Supports steady-state and dynamic simulation modes.
    ''' </summary>
    <System.Serializable()> Public Partial Class Heater

        Inherits UnitOperations.UnitOpBaseClass
        ''' <summary>Gets or sets the simulation object class category (Exchangers).</summary>
        Public Overrides Property ObjectClass As SimulationObjectClass = SimulationObjectClass.Exchangers

        ''' <summary>Gets a value indicating whether this unit operation supports dynamic simulation mode.</summary>
        Public Overrides ReadOnly Property SupportsDynamicMode As Boolean = True

        ''' <summary>Gets a value indicating whether this unit operation exposes properties for dynamic mode.</summary>
        Public Overrides ReadOnly Property HasPropertiesForDynamicMode As Boolean = True

        ''' <summary>The classic (WinForms) editor window open for this unit operation, if any. Not saved with the flowsheet.</summary>
        <NonSerialized> <Xml.Serialization.XmlIgnore> Public f As Object

        ''' <summary>Gets the list of equipment sub-types available for this heater.</summary>
        Public Overrides ReadOnly Property EquipmentTypes As List(Of String)
            Get
                Return New List(Of String) From {"", "Electrical Heater"}
            End Get
        End Property

        ''' <summary>Creates the dimensions list used for equipment sizing (Power).</summary>
        Public Overrides Sub CreateDimensionsList()

            Dimensions = New List(Of IDimension)
            Dimensions.Add(New Dimension With {.Name = DimensionName.Power, .IsUserDefined = False})

        End Sub

        ''' <summary>Updates the Power dimension value from the current heat duty.</summary>
        Public Overrides Sub UpdateDimensionsList()

            Dimensions(0).Value = Math.Abs(DeltaQ.GetValueOrDefault())

        End Sub

        ''' <summary>Defines the calculation modes available for the heater.</summary>
        Public Enum CalculationMode
            ''' <summary>Outlet conditions calculated from a specified heat duty (kW).</summary>
            HeatAdded = 0
            ''' <summary>Heat duty calculated to achieve the specified outlet temperature.</summary>
            OutletTemperature = 1
            ''' <summary>Heat duty read from the connected energy stream.</summary>
            EnergyStream = 2
            ''' <summary>Heat duty calculated to achieve the specified outlet vapor mole fraction.</summary>
            OutletVaporFraction = 3
            ''' <summary>Heat duty calculated to achieve the specified temperature change.</summary>
            TemperatureChange = 4
            ''' <summary>Heat added or removed (for mobile compatibility).</summary>
            HeatAddedRemoved = 5
        End Enum

        Protected m_dp As Nullable(Of Double)
        Protected m_dt As Nullable(Of Double)
        Protected m_DQ As Nullable(Of Double)
        Protected m_Tout As Nullable(Of Double) = 298.15#
        Protected m_VFout As Nullable(Of Double)
        Protected m_cmode As CalculationMode = CalculationMode.HeatAdded

        Protected m_eta As Nullable(Of Double) = 100

        Protected m_FixOnHeat As Boolean = True

        ''' <summary>Gets or sets whether the solver fixes on heat duty when convergence fails (not used in normal mode).</summary>
        Public Property FixOnHeat() As Boolean
            Get
                Return m_FixOnHeat
            End Get
            Set(ByVal value As Boolean)
                m_FixOnHeat = value
            End Set
        End Property

        ''' <summary>
        ''' Initializes a new instance of the <see cref="Heater"/> class with a name and description.
        ''' </summary>
        ''' <param name="name">The display name of the heater.</param>
        ''' <param name="description">A brief description of the heater.</param>
        Public Sub New(ByVal name As String, ByVal description As String)
            MyBase.CreateNew()
            Me.ComponentName = name
            Me.ComponentDescription = description

        End Sub

        ''' <summary>Gets or sets the heater efficiency as a percentage (0–100). Determines how much of the specified heat duty is actually transferred to the stream.</summary>
        Public Property Eficiencia() As Nullable(Of Double)
            Get
                Return m_eta
            End Get
            Set(ByVal value As Nullable(Of Double))
                m_eta = value
            End Set
        End Property

        ''' <summary>Gets or sets the target outlet vapor mole fraction used when <see cref="CalcMode"/> is <see cref="CalculationMode.OutletVaporFraction"/>.</summary>
        Public Property OutletVaporFraction() As Nullable(Of Double)
            Get
                Return m_VFout
            End Get
            Set(ByVal value As Nullable(Of Double))
                m_VFout = value
            End Set
        End Property

        ''' <summary>When true, <see cref="OutletVaporFraction"/> is the vapor mass fraction of the outlet (the mass of vapor over the
        ''' outlet mass flow) instead of the vapor mole fraction. False keeps the molar basis of files saved before it existed.</summary>
        Public Property OutletVaporFractionMassBasis As Boolean = False

        ''' <summary>
        ''' A pressure-vapor fraction flash that reaches a vapor mass fraction <paramref name="wv"/>: the molar vapor fraction is
        ''' updated from the vapor to liquid molar mass ratio of the last flash, inside a bracket that bisects when the update
        ''' leaves it.
        ''' </summary>
        Protected Function FlashAtVaporMassFraction(P As Double, wv As Double) As IFlashCalculationResult
            If wv <= 0.0 OrElse wv >= 1.0 Then
                Return PropertyPackage.CalculateEquilibrium2(FlashCalculationType.PressureVaporFraction, P, Math.Min(1.0, Math.Max(0.0, wv)), 0.0)
            End If
            Dim lo As Double = 0.0, hi As Double = 1.0, vf As Double = wv
            Dim best As IFlashCalculationResult = Nothing, bestErr As Double = Double.MaxValue
            For iter As Integer = 1 To 100
                Dim res = PropertyPackage.CalculateEquilibrium2(FlashCalculationType.PressureVaporFraction, P, vf, 0.0)
                Dim w = res.GetVaporPhaseMassFraction()
                If Math.Abs(w - wv) < bestErr Then best = res : bestErr = Math.Abs(w - wv)
                If Math.Abs(w - wv) < 0.000001 Then Return res
                ' the flash resolves the vapor fraction only to its own tolerance: once the bracket is that narrow, the best point is the answer
                If hi - lo < 0.0000001 AndAlso bestErr < 0.001 Then Return best
                If w < wv Then lo = vf Else hi = vf
                Dim nxt As Double = (lo + hi) / 2
                If w > 0.0 AndAlso w < 1.0 AndAlso vf > 0.0 AndAlso vf < 1.0 Then
                    Dim r = w * (1.0 - vf) / (vf * (1.0 - w))
                    Dim fp = wv / (wv + (1.0 - wv) * r)
                    If fp > lo AndAlso fp < hi Then nxt = fp
                End If
                vf = nxt
            Next
            If bestErr < 0.001 Then Return best
            Throw New Exception(L10n.T("{0}: the outlet vapor mass fraction of {1} could not be reached at {2} Pa.", GraphicObject.Tag, wv, P))
        End Function

        ''' <summary>Gets or sets the target outlet temperature (K) used when <see cref="CalcMode"/> is <see cref="CalculationMode.OutletTemperature"/>.</summary>
        Public Property OutletTemperature() As Nullable(Of Double)
            Get
                Return m_Tout
            End Get
            Set(ByVal value As Nullable(Of Double))
                m_Tout = value
            End Set
        End Property

        ''' <summary>Gets or sets the active calculation mode that determines which variables are specified and which are calculated.</summary>
        Public Property CalcMode() As CalculationMode
            Get
                Return m_cmode
            End Get
            Set(ByVal value As CalculationMode)
                m_cmode = value
            End Set
        End Property

        ''' <summary>Gets or sets the pressure drop across the heater (Pa). Outlet pressure = inlet pressure - DeltaP.</summary>
        Public Property DeltaP() As Nullable(Of Double)
            Get
                Return m_dp
            End Get
            Set(ByVal value As Nullable(Of Double))
                m_dp = value
            End Set
        End Property

        ''' <summary>Gets or sets the calculated or specified temperature change across the heater (K).</summary>
        Public Property DeltaT() As Nullable(Of Double)
            Get
                Return m_dt
            End Get
            Set(ByVal value As Nullable(Of Double))
                m_dt = value
            End Set
        End Property

        ''' <summary>Gets or sets the heat duty added to the stream (kW). Positive = heating.</summary>
        Public Property DeltaQ() As Nullable(Of Double)
            Get
                Return m_DQ
            End Get
            Set(ByVal value As Nullable(Of Double))
                m_DQ = value
            End Set
        End Property

        ''' <summary>Returns the list of available calculation mode names and IDs.</summary>
        ''' <returns>An array of strings describing each mode.</returns>
        Public Overrides Function GetCalculationModes() As String()

            Dim modes As New List(Of String)

            For Each tstEnum As CalculationMode In System.Enum.GetValues(GetType(CalculationMode))
                modes.Add(String.Format("Name: {0}  ID: {1}", tstEnum.ToString, CInt(tstEnum).ToString()))
            Next

            Return modes.ToArray()

        End Function

        ''' <summary>Sets the calculation mode by numeric ID and returns the mode name.</summary>
        ''' <param name="modeID">The integer ID of the desired calculation mode.</param>
        ''' <returns>The name of the newly set calculation mode.</returns>
        Public Overrides Function SetCalculationMode(modeID As Integer) As Object

            Me.CalcMode = modeID

            Return CalcMode.ToString()

        End Function

        ''' <summary>Gets or sets the heat duty (kW) as a plain Double proxy for <see cref="DeltaQ"/>.</summary>
        Public Property HeatDuty As Double
            Get
                Return DeltaQ.GetValueOrDefault()
            End Get
            Set(value As Double)
                DeltaQ = value
            End Set
        End Property

        ''' <summary>Gets or sets the efficiency (%) as a plain Double proxy for <see cref="Eficiencia"/>.</summary>
        Public Property Efficiency As Double
            Get
                Return Eficiencia.GetValueOrDefault()
            End Get
            Set(value As Double)
                Eficiencia = value
            End Set
        End Property

        ''' <summary>Gets or sets the pressure drop (Pa) as a plain Double proxy for <see cref="DeltaP"/>.</summary>
        Public Property PressureDrop As Double
            Get
                Return DeltaP.GetValueOrDefault()
            End Get
            Set(value As Double)
                DeltaP = value
            End Set
        End Property

        ''' <summary>Gets or sets the temperature change (K) as a plain Double proxy for <see cref="DeltaT"/>.</summary>
        Public Property TemperatureChange As Double
            Get
                Return DeltaT.GetValueOrDefault()
            End Get
            Set(value As Double)
                DeltaT = value
            End Set
        End Property

        ''' <summary>Initializes a new default instance of the <see cref="Heater"/> class.</summary>
        Public Sub New()
            MyBase.New()
        End Sub

        ''' <summary>Creates a deep copy of this heater via XML serialization.</summary>
        ''' <returns>A new <see cref="Heater"/> instance with the same data.</returns>
        Public Overrides Function CloneXML() As Object
            Dim obj As ICustomXMLSerialization = New Heater()
            obj.LoadData(Me.SaveData)
            Return obj
        End Function

        ''' <summary>Registers dynamic properties (Flow Conductance, Volume, Minimum Pressure, initialization flags) used in dynamic simulation mode.</summary>
        Public Overrides Sub CreateDynamicProperties()

            AddDynamicProperty("Flow Conductance", L10n.T("Flow Conductance (inverse of Resistance) of this Unit Operation."), 1, UnitOfMeasure.conductance, 1.0.GetType())
            AddDynamicProperty("Volume", L10n.T("Heater Volume"), 1, UnitOfMeasure.volume, 1.0.GetType())
            AddDynamicProperty("Minimum Pressure", L10n.T("Minimum Dynamic Pressure for this Unit Operation."), 101325, UnitOfMeasure.pressure, 1.0.GetType())
            AddDynamicProperty("Initialize using Inlet Stream", L10n.T("Initializes the volume content with information from the inlet stream, if the content is null."), True, UnitOfMeasure.none, True.GetType())
            AddDynamicProperty("Reset Content", L10n.T("Discards the current holdup at the next run step and builds it again as on a first run (see Initialize using Inlet Stream)."), False, UnitOfMeasure.none, True.GetType())
            AddDynamicProperty("Ambient Temperature", L10n.T("Ambient temperature for heat loss calculation (K)."), 298.15, UnitOfMeasure.temperature, 1.0.GetType())
            AddDynamicProperty("Ambient UA Product", L10n.T("Overall heat transfer coefficient times area for ambient heat loss (W/K). Set to 0 to disable."), 0.0, UnitOfMeasure.none, 1.0.GetType())
            AddDynamicProperty("Wall Thermal Mass", L10n.T("Product of wall mass and specific heat capacity (J/K). Set to 0 to disable wall dynamics."), 0.0, UnitOfMeasure.none, 1.0.GetType())
            AddDynamicProperty("Wall Temperature", L10n.T("Current wall temperature (K). Used when wall thermal mass > 0."), 298.15, UnitOfMeasure.temperature, 1.0.GetType())
            AddDynamicProperty(IncompressibleHoldup.PropertyName, IncompressibleHoldup.PropertyDescription, False, UnitOfMeasure.none, True.GetType())

        End Sub

        Private prevM, currentM As Double

        ''' <summary>Executes the heater dynamic model for one integration time step, updating accumulation, temperature, and pressure.</summary>
        Public Overrides Sub RunDynamicModel()

            Dim integratorID = FlowSheet.DynamicsManager.ScheduleList(FlowSheet.DynamicsManager.CurrentSchedule).CurrentIntegrator
            Dim integrator = FlowSheet.DynamicsManager.IntegratorList(integratorID)

            Dim timestep = integrator.IntegrationStep.TotalSeconds

            If integrator.RealTime Then timestep = Convert.ToDouble(integrator.RealTimeStepMs) / 1000.0

            Dim ims As MaterialStream = Me.GetInletMaterialStream(0)
            Dim oms As MaterialStream = Me.GetOutletMaterialStream(0)

            Dim s1, s2 As Enums.Dynamics.DynamicsSpecType

            s1 = ims.DynamicsSpec
            s2 = oms.DynamicsSpec

            Dim Kr As Double = GetDynamicProperty("Flow Conductance")
            Dim Vol As Double = GetDynamicProperty("Volume")
            Dim InitializeFromInlet As Boolean = GetDynamicProperty("Initialize using Inlet Stream")

            Dim Pmin = GetDynamicProperty("Minimum Pressure")

            Dim Reset As Boolean = GetDynamicProperty("Reset Content")

            If Reset Then
                AccumulationStream = Nothing
                SetDynamicProperty("Reset Content", 0)
            End If

            If AccumulationStream Is Nothing Then

                If InitializeFromInlet Then

                    AccumulationStream = ims.CloneXML

                Else

                    AccumulationStream = ims.Subtract(oms, timestep)
                    AccumulationStream = AccumulationStream.Subtract(oms, timestep)

                End If

                Dim density = AccumulationStream.Phases(0).Properties.density.GetValueOrDefault

                AccumulationStream.SetMassFlow(density * Vol)
                AccumulationStream.SpecType = StreamSpec.Temperature_and_Pressure
                AccumulationStream.PropertyPackage = PropertyPackage
                AccumulationStream.PropertyPackage.CurrentMaterialStream = AccumulationStream
                AccumulationStream.Calculate()

            Else

                AccumulationStream.SetFlowsheet(FlowSheet)
                If ims.GetMassFlow() > 0 Then AccumulationStream = AccumulationStream.Add(ims, timestep)
                AccumulationStream.PropertyPackage.CurrentMaterialStream = AccumulationStream
                AccumulationStream.Calculate()
                If oms.GetMassFlow() > 0 Then AccumulationStream = AccumulationStream.Subtract(oms, timestep)
                If AccumulationStream.GetMassFlow <= 0.0 Then AccumulationStream.SetMassFlow(0.0)

            End If

            AccumulationStream.SetFlowsheet(FlowSheet)

            ' Calculate Temperature

            Dim Qval, Ha, Wa As Double

            Ha = AccumulationStream.GetMassEnthalpy
            Wa = AccumulationStream.GetMassFlow

            Dim Qsource As Double = 0.0

            Select Case CalcMode

                Case CalculationMode.EnergyStream

                    Dim esin = GetInletEnergyStream(1)
                    If esin Is Nothing Then Throw New Exception(FlowSheet.GetTranslatedString("SecondaryEnergyStreamRequired"))
                    Qsource = esin.EnergyFlow.GetValueOrDefault

                Case CalculationMode.HeatAdded, CalculationMode.HeatAddedRemoved

                    Qsource = DeltaQ.GetValueOrDefault

            End Select

            ' The efficiency scales the duty that reaches the fluid, as it does at steady state.

            Qsource *= Eficiencia.GetValueOrDefault / 100.0

            Dim Tambient As Double = GetDynamicProperty("Ambient Temperature")
            Dim UA As Double = GetDynamicProperty("Ambient UA Product")
            Dim WallMCp As Double = GetDynamicProperty("Wall Thermal Mass")
            Dim Twall As Double = GetDynamicProperty("Wall Temperature")

            If WallMCp > 0 Then

                Dim Qamb As Double = 0.0
                If UA > 0 Then Qamb = UA * (Tambient - Twall) / 1000.0

                Dim QtoFluid As Double = 0.0
                If Wa > 0 Then
                    Dim Tfluid = AccumulationStream.GetTemperature()
                    QtoFluid = UA * (Twall - Tfluid) / 1000.0
                End If

                Twall = Twall + (Qsource * 1000.0 + Qamb * 1000.0 - QtoFluid * 1000.0) * timestep / WallMCp
                SetDynamicProperty("Wall Temperature", Twall)

                Qval = QtoFluid

            Else

                Qval = Qsource

                If UA > 0 AndAlso Wa > 0 Then
                    Dim Qamb = UA * (Tambient - AccumulationStream.GetTemperature()) / 1000.0
                    Qval += Qamb
                End If

            End If

            If Qval <> 0.0 Then

                If Wa > 0 Then

                    AccumulationStream.SetMassEnthalpy(Ha + Qval * timestep / Wa)

                    AccumulationStream.SpecType = StreamSpec.Pressure_and_Enthalpy

                    AccumulationStream.PropertyPackage = PropertyPackage
                    AccumulationStream.PropertyPackage.CurrentMaterialStream = AccumulationStream

                    If integrator.ShouldCalculateEquilibrium Then

                        AccumulationStream.Calculate(True, True)

                    End If

                End If

            End If

            'calculate pressure

            Dim M = AccumulationStream.GetMolarFlow()

            Dim Temperature = AccumulationStream.GetTemperature

            Dim Pressure = AccumulationStream.GetPressure

            'm3/mol

            If IncompressibleHoldup.Enabled(Me) AndAlso IncompressibleHoldup.TrySolve(Me, AccumulationStream, ims, oms, Vol, Pmin, timestep, Pressure) Then

                'liquid-full: the mass that fills the volume, at the pressure the downstream valve needs

            ElseIf M > 0 Then

                prevM = currentM

                currentM = Vol / M

                PropertyPackage.CurrentMaterialStream = AccumulationStream

                If AccumulationStream.GetPressure > 0 Then

                    If prevM = 0.0 Or integrator.ShouldCalculateEquilibrium Then

                        Dim result As IFlashCalculationResult

                        result = PropertyPackage.CalculateEquilibrium2(FlashCalculationType.VolumeTemperature, currentM, Temperature, Pressure)

                        Pressure = result.CalculatedPressure

                    Else

                        Pressure = currentM / prevM * Pressure

                    End If

                Else

                    Pressure = Pmin

                End If

            Else

                Pressure = Pmin

            End If

            AccumulationStream.SetPressure(Pressure)

            Dim Wi, DeltaP As Double

            Select Case CalcMode

                Case CalculationMode.OutletVaporFraction, CalculationMode.TemperatureChange, CalculationMode.OutletTemperature

                    Throw New Exception(L10n.T("This calculation mode is not supported while in Dynamic Mode."))

                Case Else

                    Wi = ims.GetMassFlow()

                    DeltaP = (Wi / Kr) ^ 2

                    ims.SetPressure(Pressure)

                    oms.AssignFromPhase(PhaseLabel.Mixture, AccumulationStream, False)
                    oms.SetTemperature(AccumulationStream.GetTemperature)
                    oms.SetMassEnthalpy(AccumulationStream.GetMassEnthalpy)
                    oms.SetPressure(Pressure - DeltaP)

            End Select

        End Sub

        ''' <summary>
        ''' Performs the steady-state heater calculation according to <see cref="CalcMode"/>.
        ''' Computes outlet enthalpy, temperature, vapor fraction, and heat duty from the inlet stream and specified parameters.
        ''' </summary>
        ''' <param name="args">Optional calculation arguments (not used).</param>
        Public Overrides Sub Calculate(Optional ByVal args As Object = Nothing)

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj, "", "Calculate", If(GraphicObject IsNot Nothing, GraphicObject.Tag, "Temporary Object") & " (" & GetDisplayName() & ")", GetDisplayName() & " Calculation Routine", True)

            IObj?.SetCurrent()

            IObj?.Paragraphs.Add("The heater simulates a stream heating process. 
                                The outlet stream temperature is calculated by doing a PH Flash, 
                                were the outlet stream enthalpy is calculated by an energy balance 
                                through the heater.")

            If Not Me.GraphicObject.OutputConnectors(0).IsAttached Then
                Throw New Exception(FlowSheet.GetTranslatedString("Verifiqueasconexesdo"))
            ElseIf Not Me.GraphicObject.InputConnectors(0).IsAttached Then
                Throw New Exception(FlowSheet.GetTranslatedString("Verifiqueasconexesdo"))
            End If

            Dim Ti, Pi, Hi, Wi, ei, ein, T2, P2, H2, V2 As Double

            Dim msin, msout As MaterialStream, esin As Streams.EnergyStream

            msin = FlowSheet.SimulationObjects(Me.GraphicObject.InputConnectors(0).AttachedConnector.AttachedFrom.Name)
            msout = FlowSheet.SimulationObjects(Me.GraphicObject.OutputConnectors(0).AttachedConnector.AttachedTo.Name)
            esin = GetInletEnergyStream(1)

            msin.Validate()

            Me.PropertyPackage.CurrentMaterialStream = msin
            Ti = msin.Phases(0).Properties.temperature.GetValueOrDefault
            Pi = msin.Phases(0).Properties.pressure.GetValueOrDefault
            Hi = msin.Phases(0).Properties.enthalpy.GetValueOrDefault
            Wi = msin.Phases(0).Properties.massflow.GetValueOrDefault
            ei = Hi * Wi
            ein = ei

            P2 = Pi - Me.DeltaP.GetValueOrDefault

            If DebugMode Then AppendDebugLine(String.Format("Property Package: {0}", Me.PropertyPackage.Name))
            If DebugMode Then AppendDebugLine(String.Format("Input variables: T = {0} K, P = {1} Pa, H = {2} kJ/kg, W = {3} kg/s", Ti, Pi, Hi, Wi))

            If DebugMode Then AppendDebugLine("Calculation mode: " & CalcMode.ToString)

            Select Case Me.CalcMode

                Case CalculationMode.HeatAdded, CalculationMode.HeatAddedRemoved

                    IObj?.Paragraphs.Add("Calculation Mode: Heat Added")

                    IObj?.Paragraphs.Add("Outlet Stream will be specified with Pressure and Enthalpy. Temperature will be calculated through a PH Flash call.")

                    IObj?.Paragraphs.Add("<m>H_2 = \frac{Q}{W}\frac{\eta}{100}+H_1</m>")

                    H2 = Me.DeltaQ.GetValueOrDefault * (Me.Eficiencia.GetValueOrDefault / 100) / Wi + Hi

                    IObj?.Paragraphs.Add("<h3>Input Variables</h3>")

                    IObj?.Paragraphs.Add(String.Format("<mi>Q</mi>: {0} kW", DeltaQ.GetValueOrDefault))
                    IObj?.Paragraphs.Add(String.Format("<mi>\eta</mi>: {0} %", Eficiencia.GetValueOrDefault))
                    IObj?.Paragraphs.Add(String.Format("<mi>W</mi>: {0} kg/s", Wi))
                    IObj?.Paragraphs.Add(String.Format("<mi>H_1</mi>: {0} kJ/kg", Hi))

                    IObj?.Paragraphs.Add("<h3>Results</h3>")

                    IObj?.Paragraphs.Add(String.Format("<mi>H_2</mi>: {0} kJ/kg", H2))

                    If DebugMode Then AppendDebugLine(String.Format("Doing a PH flash to calculate outlet temperature... P = {0} Pa, H = {1} kJ/[kg.K]", P2, H2))

                    IObj?.SetCurrent()
                    Dim tmp = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.PressureEnthalpy, P2, H2, 0)
                    T2 = tmp.CalculatedTemperature
                    Me.DeltaT = T2 - Ti

                    IObj?.Paragraphs.Add(String.Format("<mi>T_2</mi>: {0} K", T2))
                    IObj?.Paragraphs.Add(String.Format("<mi>\Delta T</mi>: {0} K", DeltaT))

                    OutletTemperature = T2

                    OutletVaporFraction = If(OutletVaporFractionMassBasis, tmp.GetVaporPhaseMassFraction, tmp.GetVaporPhaseMoleFraction)

                    If DebugMode Then AppendDebugLine(String.Format("Calculated outlet temperature T2 = {0} K", T2))

                    If esin IsNot Nothing Then
                        'energy stream - update energy flow value (kW)
                        With esin
                            .EnergyFlow = Me.DeltaQ.GetValueOrDefault
                            .GraphicObject.Calculated = True
                        End With
                    End If

                Case CalculationMode.OutletTemperature

                    IObj?.Paragraphs.Add("Calculation Mode: Outlet Temperature")

                    IObj?.Paragraphs.Add("Outlet Stream will be specified with Pressure and Temperature. Enthalpy will be calculated through a PT Flash call.")

                    T2 = Me.OutletTemperature.GetValueOrDefault

                    IObj?.Paragraphs.Add("<h3>Input Variables</h3>")

                    IObj?.Paragraphs.Add(String.Format("<mi>T_2</mi>: {0} K", T2))
                    IObj?.Paragraphs.Add(String.Format("<mi>\eta</mi>: {0} %", Eficiencia.GetValueOrDefault))
                    IObj?.Paragraphs.Add(String.Format("<mi>W</mi>: {0} kg/s", Wi))
                    IObj?.Paragraphs.Add(String.Format("<mi>H_1</mi>: {0} kJ/kg", Hi))

                    IObj?.Paragraphs.Add("<h3>Results</h3>")

                    If DebugMode Then AppendDebugLine(String.Format("Doing a PT flash to calculate outlet enthalpy... P = {0} Pa, T = {1} K", P2, T2))

                    IObj?.SetCurrent()
                    Dim tmp = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.PressureTemperature, P2, T2, 0)
                    H2 = tmp.CalculatedEnthalpy
                    CheckSpec(H2, False, "outlet enthalpy")
                    Me.DeltaT = T2 - Ti
                    Me.DeltaQ = (H2 - Hi) / (Me.Eficiencia.GetValueOrDefault / 100) * Wi

                    OutletVaporFraction = If(OutletVaporFractionMassBasis, tmp.GetVaporPhaseMassFraction, tmp.GetVaporPhaseMoleFraction)

                    IObj?.Paragraphs.Add(String.Format("<mi>\Delta T</mi>: {0} K", DeltaT))
                    IObj?.Paragraphs.Add(String.Format("<mi>H_2</mi>: {0} kJ/kg", H2))

                    IObj?.Paragraphs.Add("<m>Q = \frac{H_2-H_1}{\eta /100}W</m>")

                    IObj?.Paragraphs.Add(String.Format("<mi>Q</mi>: {0} kW", DeltaQ.GetValueOrDefault))

                    If esin IsNot Nothing Then
                        'energy stream - update energy flow value (kW)
                        With esin
                            .EnergyFlow = Me.DeltaQ.GetValueOrDefault
                            .GraphicObject.Calculated = True
                        End With
                    End If

                Case CalculationMode.TemperatureChange

                    IObj?.Paragraphs.Add("Calculation Mode: Temperature Change")

                    IObj?.Paragraphs.Add("Outlet Stream will be specified with Pressure and Temperature. Enthalpy will be calculated through a PT Flash call.")

                    T2 = Ti + Me.DeltaT.GetValueOrDefault

                    OutletTemperature = T2

                    IObj?.Paragraphs.Add("<h3>Input Variables</h3>")

                    IObj?.Paragraphs.Add(String.Format("<mi>\Delta T</mi>: {0} K", DeltaT.GetValueOrDefault))
                    IObj?.Paragraphs.Add(String.Format("<mi>\eta</mi>: {0} %", Eficiencia.GetValueOrDefault))
                    IObj?.Paragraphs.Add(String.Format("<mi>W</mi>: {0} kg/s", Wi))
                    IObj?.Paragraphs.Add(String.Format("<mi>H_1</mi>: {0} kJ/kg", Hi))

                    IObj?.Paragraphs.Add("<h3>Results</h3>")

                    If DebugMode Then AppendDebugLine(String.Format("Doing a PT flash to calculate outlet enthalpy... P = {0} Pa, T = {1} K", P2, T2))

                    IObj?.SetCurrent()
                    Dim tmp = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.PressureTemperature, P2, T2, 0)
                    H2 = tmp.CalculatedEnthalpy
                    CheckSpec(H2, False, "outlet enthalpy")
                    Me.DeltaQ = (H2 - Hi) / (Me.Eficiencia.GetValueOrDefault / 100) * Wi

                    OutletVaporFraction = If(OutletVaporFractionMassBasis, tmp.GetVaporPhaseMassFraction, tmp.GetVaporPhaseMoleFraction)

                    IObj?.Paragraphs.Add(String.Format("<mi>T_2</mi>: {0} K", T2))
                    IObj?.Paragraphs.Add(String.Format("<mi>H_2</mi>: {0} kJ/kg", H2))

                    IObj?.Paragraphs.Add("<m>Q = \frac{H_2-H_1}{\eta /100}W</m>")

                    IObj?.Paragraphs.Add(String.Format("<mi>Q</mi>: {0} kW", DeltaQ.GetValueOrDefault))

                    If esin IsNot Nothing Then
                        'energy stream - update energy flow value (kW)
                        With esin
                            .EnergyFlow = Me.DeltaQ.GetValueOrDefault
                            .GraphicObject.Calculated = True
                        End With
                    End If

                Case CalculationMode.EnergyStream

                    IObj?.Paragraphs.Add("Calculation Mode: Energy Stream")

                    IObj?.Paragraphs.Add("Outlet Stream will be specified with Pressure and Enthalpy. Temperature will be calculated through a PH Flash call.")

                    IObj?.Paragraphs.Add("<m>H_2 = \frac{Q}{W}\frac{\eta}{100}+H_1</m>")

                    Me.DeltaQ = esin?.EnergyFlow.GetValueOrDefault
                    H2 = Me.DeltaQ.GetValueOrDefault * (Me.Eficiencia.GetValueOrDefault / 100) / Wi + Hi

                    IObj?.Paragraphs.Add("<h3>Input Variables</h3>")

                    IObj?.Paragraphs.Add(String.Format("<mi>Q</mi>: {0} kW", DeltaQ.GetValueOrDefault))
                    IObj?.Paragraphs.Add(String.Format("<mi>\eta</mi>: {0} %", Eficiencia.GetValueOrDefault))
                    IObj?.Paragraphs.Add(String.Format("<mi>W</mi>: {0} kg/s", Wi))
                    IObj?.Paragraphs.Add(String.Format("<mi>H_1</mi>: {0} kJ/kg", Hi))

                    IObj?.Paragraphs.Add("<h3>Results</h3>")

                    IObj?.Paragraphs.Add(String.Format("<mi>H_2</mi>: {0} kJ/kg", H2))

                    If DebugMode Then AppendDebugLine(String.Format("Doing a PH flash to calculate outlet temperature... P = {0} Pa, H = {1} kJ/[kg.K]", P2, H2))

                    IObj?.SetCurrent()
                    Dim tmp = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.PressureEnthalpy, P2, H2, Ti)
                    T2 = tmp.CalculatedTemperature
                    CheckSpec(T2, True, "outlet temperature")
                    Me.DeltaT = T2 - Ti

                    IObj?.Paragraphs.Add(String.Format("<mi>T_2</mi>: {0} K", T2))
                    IObj?.Paragraphs.Add(String.Format("<mi>\Delta T</mi>: {0} K", DeltaT))

                    OutletTemperature = T2

                    OutletVaporFraction = If(OutletVaporFractionMassBasis, tmp.GetVaporPhaseMassFraction, tmp.GetVaporPhaseMoleFraction)

                    If DebugMode Then AppendDebugLine(String.Format("Calculated outlet temperature T2 = {0} K", T2))

                Case CalculationMode.OutletVaporFraction

                    IObj?.Paragraphs.Add("Calculation Mode: Outlet Vapor Fraction")

                    IObj?.Paragraphs.Add("Outlet Stream will be specified with Pressure and Enthalpy. Temperature will be calculated through a PVF Flash call.")

                    V2 = m_VFout.GetValueOrDefault

                    IObj?.Paragraphs.Add("<h3>Input Variables</h3>")

                    IObj?.Paragraphs.Add(String.Format("<mi>VF_2</mi>: {0}", V2))
                    IObj?.Paragraphs.Add(String.Format("<mi>\eta</mi>: {0} %", Eficiencia.GetValueOrDefault))
                    IObj?.Paragraphs.Add(String.Format("<mi>W</mi>: {0} kg/s", Wi))
                    IObj?.Paragraphs.Add(String.Format("<mi>H_1</mi>: {0} kJ/kg", Hi))

                    If DebugMode Then AppendDebugLine(String.Format("Doing a PVF flash to calculate outlet temperature... P = {0} Pa, VF = {1}", P2, V2))

                    IObj?.SetCurrent()
                    Dim tmp As IFlashCalculationResult
                    If OutletVaporFractionMassBasis Then
                        tmp = FlashAtVaporMassFraction(P2, m_VFout.GetValueOrDefault)
                        V2 = tmp.GetVaporPhaseMoleFraction
                    Else
                        tmp = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.PressureVaporFraction, P2, m_VFout.GetValueOrDefault, 0.0)
                    End If
                    H2 = tmp.CalculatedEnthalpy
                    CheckSpec(H2, False, "outlet enthalpy")
                    T2 = tmp.CalculatedTemperature
                    CheckSpec(T2, True, "outlet temperature")
                    Me.DeltaT = T2 - Ti
                    Me.DeltaQ = (H2 - Hi) / (Me.Eficiencia.GetValueOrDefault / 100) * Wi
                    OutletTemperature = T2

                    IObj?.Paragraphs.Add("<h3>Results</h3>")

                    IObj?.Paragraphs.Add(String.Format("<mi>T_2</mi>: {0} K", T2))
                    IObj?.Paragraphs.Add(String.Format("<mi>H_2</mi>: {0} kJ/kg", H2))

                    IObj?.Paragraphs.Add("<m>Q = \frac{H_2-H_1}{\eta /100}W</m>")

                    IObj?.Paragraphs.Add(String.Format("<mi>Q</mi>: {0} kW", DeltaQ.GetValueOrDefault))

                    If DebugMode Then AppendDebugLine(String.Format("Calculated outlet temperature T2 = {0} K", T2))

                    If esin IsNot Nothing Then
                        'energy stream - update energy flow value (kW)
                        With esin
                            .EnergyFlow = Me.DeltaQ.GetValueOrDefault
                            .GraphicObject.Calculated = True
                        End With
                    End If

            End Select

            If Not DebugMode Then

                'Atribuir valores a corrente de materia conectada a jusante
                Dim omstr As MaterialStream = FlowSheet.SimulationObjects(Me.GraphicObject.OutputConnectors(0).AttachedConnector.AttachedTo.Name)
                With omstr
                    .Clear()
                    .Phases(0).Properties.temperature = T2
                    .Phases(0).Properties.pressure = P2
                    .Phases(0).Properties.enthalpy = H2
                    .Phases(2).Properties.molarfraction = V2
                    Dim comp As BaseClasses.Compound
                    For Each comp In .Phases(0).Compounds.Values
                        comp.MoleFraction = msin.Phases(0).Compounds(comp.Name).MoleFraction
                        comp.MassFraction = msin.Phases(0).Compounds(comp.Name).MassFraction
                    Next
                    .Phases(0).Properties.massflow = msin.Phases(0).Properties.massflow.GetValueOrDefault
                    .DefinedFlow = FlowSpec.Mass
                    Select Case CalcMode
                        Case CalculationMode.EnergyStream, CalculationMode.HeatAdded
                            .SpecType = StreamSpec.Pressure_and_Enthalpy
                        Case CalculationMode.OutletVaporFraction
                            .SpecType = StreamSpec.Pressure_and_Enthalpy
                        Case CalculationMode.TemperatureChange, CalculationMode.OutletTemperature
                            .SpecType = StreamSpec.Temperature_and_Pressure
                    End Select
                End With

            Else

                AppendDebugLine("Calculation finished successfully.")

            End If

            IObj?.Close()

        End Sub

        ''' <summary>Resets the outlet material and energy streams to an uncalculated state.</summary>
        Public Overrides Sub DeCalculate()

            If Me.GraphicObject.OutputConnectors(0).IsAttached Then

                'Zerar valores da corrente de materia conectada a jusante
                With DirectCast(FlowSheet.SimulationObjects(Me.GraphicObject.OutputConnectors(0).AttachedConnector.AttachedTo.Name), MaterialStream)
                    .Phases(0).Properties.temperature = Nothing
                    .Phases(0).Properties.pressure = Nothing
                    .Phases(0).Properties.enthalpy = Nothing
                    .Phases(0).Properties.molarfraction = 1
                    .Phases(0).Properties.massfraction = 1
                    Dim comp As BaseClasses.Compound
                    Dim i As Integer = 0
                    For Each comp In .Phases(0).Compounds.Values
                        comp.MoleFraction = 0
                        comp.MassFraction = 0
                        i += 1
                    Next
                    .Phases(0).Properties.massflow = Nothing
                    .Phases(0).Properties.molarflow = Nothing
                    .GraphicObject.Calculated = False
                End With

            End If

            'energy stream - update energy flow value (kW)
            If Me.GraphicObject.EnergyConnector.IsAttached Then
                With DirectCast(FlowSheet.SimulationObjects(Me.GraphicObject.EnergyConnector.AttachedConnector.AttachedTo.Name), Streams.EnergyStream)
                    .EnergyFlow = Nothing
                    .GraphicObject.Calculated = False
                End With
            End If

        End Sub

        ''' <summary>Returns the value of the specified property converted to the given unit system.</summary>
        ''' <param name="prop">The property identifier string (e.g., "PROP_HT_0").</param>
        ''' <param name="su">The unit system to use; defaults to SI if not provided.</param>
        ''' <returns>The property value as an <see cref="Object"/>.</returns>
        Public Overrides Function GetPropertyValue(ByVal prop As String, Optional ByVal su As Interfaces.IUnitsOfMeasure = Nothing) As Object

            Dim val0 As Object = MyBase.GetPropertyValue(prop, su)

            If Not val0 Is Nothing Then
                Return val0
            Else


                If su Is Nothing Then su = New SystemsOfUnits.SI
                Dim cv As New SystemsOfUnits.Converter
                Dim value As Double = 0
                Dim propidx As Integer = Convert.ToInt32(prop.Split("_")(2))

                Select Case propidx

                    Case 0
                        'PROP_HT_0	Pressure Drop
                        value = SystemsOfUnits.Converter.ConvertFromSI(su.deltaP, Me.DeltaP.GetValueOrDefault)
                    Case 1
                        'PROP_HT_1(Efficiency)
                        value = Me.Eficiencia.GetValueOrDefault
                    Case 2
                        'PROP_HT_2	Outlet Temperature
                        value = SystemsOfUnits.Converter.ConvertFromSI(su.temperature, Me.OutletTemperature.GetValueOrDefault)
                    Case 3
                        'PROP_HT_3	Heat Added
                        value = SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.DeltaQ.GetValueOrDefault)
                    Case 4
                        'PROP_HT_4 Outlet molar vapour fraction
                        value = Me.OutletVaporFraction.GetValueOrDefault
                    Case 5
                        'PROP_HT_5 DeltaT
                        value = SystemsOfUnits.Converter.ConvertFromSI(su.deltaT, Me.DeltaT.GetValueOrDefault)
                End Select

                Return value
            End If

        End Function

        ''' <summary>Returns the list of property identifiers available for this heater.</summary>
        ''' <param name="proptype">The type of properties to retrieve.</param>
        ''' <returns>An array of property identifier strings.</returns>
        Public Overloads Overrides Function GetProperties(ByVal proptype As Interfaces.Enums.PropertyType) As String()
            Dim i As Integer = 0
            Dim proplist As New ArrayList
            Dim basecol = MyBase.GetProperties(proptype)
            If basecol.Length > 0 Then proplist.AddRange(basecol)
            Select Case proptype
                Case PropertyType.RO
                    For i = 5 To 5
                        proplist.Add("PROP_HT_" + CStr(i))
                    Next
                Case PropertyType.RW
                    For i = 0 To 5
                        proplist.Add("PROP_HT_" + CStr(i))
                    Next
                Case PropertyType.WR
                    'only the inputs the active calculation mode reads; Calculate overwrites the others.
                    'the pressure drop and the efficiency are read in every mode.
                    Dim writable As New List(Of Integer) From {0, 1}
                    Select Case CalcMode
                        Case CalculationMode.HeatAdded, CalculationMode.HeatAddedRemoved
                            writable.Add(3)
                        Case CalculationMode.OutletTemperature
                            writable.Add(2)
                        Case CalculationMode.OutletVaporFraction
                            writable.Add(4)
                        Case CalculationMode.TemperatureChange
                            writable.Add(5)
                        Case CalculationMode.EnergyStream
                            'the duty comes from the energy stream
                    End Select
                    For Each i In writable
                        proplist.Add("PROP_HT_" + CStr(i))
                    Next
                Case PropertyType.ALL
                    For i = 0 To 5
                        proplist.Add("PROP_HT_" + CStr(i))
                    Next
            End Select
            Return proplist.ToArray(GetType(System.String))
            proplist = Nothing
        End Function

        ''' <summary>Sets the value of the specified property from the given unit system.</summary>
        ''' <param name="prop">The property identifier string.</param>
        ''' <param name="propval">The new value to assign.</param>
        ''' <param name="su">The unit system of the supplied value; defaults to SI if not provided.</param>
        ''' <returns><c>True</c> if the property was set successfully.</returns>
        Public Overrides Function SetPropertyValue(ByVal prop As String, ByVal propval As Object, Optional ByVal su As Interfaces.IUnitsOfMeasure = Nothing) As Boolean

            If MyBase.SetPropertyValue(prop, propval, su) Then Return True

            If su Is Nothing Then su = New SystemsOfUnits.SI
            Dim cv As New SystemsOfUnits.Converter
            Dim propidx As Integer = Convert.ToInt32(prop.Split("_")(2))

            Select Case propidx

                Case 0
                    'PROP_HT_0	Pressure Drop
                    Me.DeltaP = SystemsOfUnits.Converter.ConvertToSI(su.deltaP, propval)
                Case 1
                    'PROP_HT_1(Efficiency)
                    Me.Eficiencia = propval
                Case 2
                    'PROP_HT_2	Outlet Temperature
                    Me.OutletTemperature = SystemsOfUnits.Converter.ConvertToSI(su.temperature, propval)
                Case 3
                    'PROP_HT_3	Heat Added
                    Me.DeltaQ = SystemsOfUnits.Converter.ConvertToSI(su.heatflow, propval)
                Case 4
                    'PROP_HT_3	Outlet molar vapour fraction
                    Me.OutletVaporFraction = propval
                Case 5
                    Me.DeltaT = SystemsOfUnits.Converter.ConvertToSI(su.deltaT, propval)
            End Select
            Return 1
        End Function

        ''' <summary>Returns the unit string for the specified property.</summary>
        ''' <param name="prop">The property identifier string.</param>
        ''' <param name="su">The unit system to use; defaults to SI if not provided.</param>
        ''' <returns>A unit string, or an empty string if the property has no units.</returns>
        Public Overrides Function GetPropertyUnit(ByVal prop As String, Optional ByVal su As Interfaces.IUnitsOfMeasure = Nothing) As String
            Dim u0 As String = MyBase.GetPropertyUnit(prop, su)

            If u0 <> "NF" Then
                Return u0
            Else
                If su Is Nothing Then su = New SystemsOfUnits.SI
                Dim cv As New SystemsOfUnits.Converter
                Dim value As String = ""
                Dim propidx As Integer = Convert.ToInt32(prop.Split("_")(2))

                Select Case propidx

                    Case 0
                        'PROP_HT_0	Pressure Drop
                        value = su.deltaP
                    Case 1
                        'PROP_HT_1(Efficiency)
                        value = ""
                    Case 2
                        'PROP_HT_2	Outlet Temperature
                        value = su.temperature
                    Case 3
                        'PROP_HT_3	Heat Added
                        value = su.heatflow
                    Case 4
                        'PROP_HT_4	Outlet vapour fraction
                        value = ""
                    Case 5
                        'PROP_HT_5 DeltaT
                        value = su.deltaT

                End Select

                Return value
            End If
        End Function

        ''' <summary>Returns the raw bytes of the heater icon image resource.</summary>
        ''' <returns>A byte array containing the PNG image data for the icon.</returns>
        Public Overrides Function GetIconBitmapBytes() As Byte()

            Return GetBytesFromResource("DWSIM.UnitOperations.heater2.png")

        End Function

        ''' <summary>Returns the localized display description for the heater type.</summary>
        ''' <returns>A localized description string.</returns>
        Public Overrides Function GetDisplayDescription() As String
            Return ResMan.GetLocalString("HEAT_Desc")
        End Function

        ''' <summary>Returns the localized display name for the heater type.</summary>
        ''' <returns>A localized name string.</returns>
        Public Overrides Function GetDisplayName() As String
            Return ResMan.GetLocalString("HEAT_Name")
        End Function

        ''' <summary>Gets a value indicating whether this unit operation is compatible with the DWSIM mobile interface.</summary>
        Public Overrides ReadOnly Property MobileCompatible As Boolean
            Get
                Return True
            End Get
        End Property

        ''' <summary>Generates a text report summarizing the heater's inlet, outlet, and calculation parameters.</summary>
        ''' <param name="su">The unit system for reported values.</param>
        ''' <param name="ci">The culture info used for number formatting.</param>
        ''' <param name="numberformat">The numeric format string.</param>
        ''' <returns>A multi-line string report.</returns>
        Public Overrides Function GetReport(su As IUnitsOfMeasure, ci As Globalization.CultureInfo, numberformat As String) As String

            Dim str As New Text.StringBuilder

            Dim istr, ostr As MaterialStream
            istr = Me.GetInletMaterialStream(0)
            ostr = Me.GetOutletMaterialStream(0)

            istr.PropertyPackage.CurrentMaterialStream = istr

            str.AppendLine("Heater: " & Me.GraphicObject.Tag)
            str.AppendLine(L10n.T("Property Package: {0}", Me.PropertyPackage.ComponentName))
            str.AppendLine()
            str.AppendLine(L10n.T("Inlet conditions"))
            str.AppendLine()
            str.AppendLine("    Temperature: " & SystemsOfUnits.Converter.ConvertFromSI(su.temperature, istr.Phases(0).Properties.temperature.GetValueOrDefault).ToString(numberformat, ci) & " " & su.temperature)
            str.AppendLine("    Pressure: " & SystemsOfUnits.Converter.ConvertFromSI(su.pressure, istr.Phases(0).Properties.pressure.GetValueOrDefault).ToString(numberformat, ci) & " " & su.pressure)
            str.AppendLine(("    " & L10n.T("Mass flow: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.massflow, istr.Phases(0).Properties.massflow.GetValueOrDefault).ToString(numberformat, ci), su.massflow)))
            str.AppendLine(("    " & L10n.T("Volumetric flow: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.volumetricFlow, istr.Phases(0).Properties.volumetric_flow.GetValueOrDefault).ToString(numberformat, ci), su.volumetricFlow)))
            str.AppendLine(("    " & L10n.T("Vapor fraction: {0}", istr.Phases(2).Properties.molarfraction.GetValueOrDefault.ToString(numberformat, ci))))
            str.AppendLine("    Compounds: " & istr.PropertyPackage.RET_VNAMES.ToArrayString)
            str.AppendLine(("    " & L10n.T("Molar composition: {0}", istr.PropertyPackage.RET_VMOL(PropertyPackages.Phase.Mixture).ToArrayString(ci))))
            str.AppendLine()
            str.AppendLine(L10n.T("Calculation parameters"))
            str.AppendLine()
            str.AppendLine(("    " & L10n.T("Calculation mode: {0}", CalcMode.ToString)))
            Select Case Me.CalcMode
                Case CalculationMode.HeatAdded
                    str.AppendLine(("    " & L10n.T("Heat added: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.DeltaQ.GetValueOrDefault).ToString(numberformat, ci), su.heatflow)))
                Case CalculationMode.OutletTemperature
                    str.AppendLine(("    " & L10n.T("Outlet temperature: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.temperature, Me.OutletTemperature.GetValueOrDefault).ToString(numberformat, ci), su.temperature)))
                Case CalculationMode.OutletVaporFraction
                    str.AppendLine("    Outlet vapor " & If(OutletVaporFractionMassBasis, "mass", "mole") & " fraction: " & Me.OutletVaporFraction.GetValueOrDefault.ToString(numberformat, ci))
            End Select
            str.AppendLine("    Efficiency: " & Me.Eficiencia.GetValueOrDefault.ToString(numberformat, ci))
            str.AppendLine(("    " & L10n.T("Pressure drop: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.pressure, Me.DeltaP.GetValueOrDefault).ToString(numberformat, ci), su.deltaP)))
            str.AppendLine()
            str.AppendLine("Results")
            str.AppendLine()
            Select Case Me.CalcMode
                Case CalculationMode.HeatAdded
                    str.AppendLine(("    " & L10n.T("Outlet temperature: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.temperature, Me.OutletTemperature.GetValueOrDefault).ToString(numberformat, ci), su.temperature)))
                    str.AppendLine("    Outlet vapor " & If(OutletVaporFractionMassBasis, "mass", "mole") & " fraction: " & Me.OutletVaporFraction.GetValueOrDefault.ToString(numberformat, ci))
                Case CalculationMode.OutletTemperature
                    str.AppendLine("    Outlet vapor " & If(OutletVaporFractionMassBasis, "mass", "mole") & " fraction: " & Me.OutletVaporFraction.GetValueOrDefault.ToString(numberformat, ci))
                    str.AppendLine(("    " & L10n.T("Heat added: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.DeltaQ.GetValueOrDefault).ToString(numberformat, ci), su.heatflow)))
                Case CalculationMode.OutletVaporFraction
                    str.AppendLine(("    " & L10n.T("Outlet temperature: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.temperature, Me.OutletTemperature).ToString(numberformat, ci), su.temperature)))
                    str.AppendLine(("    " & L10n.T("Heat added: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.DeltaQ.GetValueOrDefault).ToString(numberformat, ci), su.heatflow)))
            End Select

            Return str.ToString

        End Function

        ''' <summary>Generates a structured (tabular) results report for display in the UI.</summary>
        ''' <returns>A list of typed report row tuples.</returns>
        Public Overrides Function GetStructuredReport() As List(Of Tuple(Of ReportItemType, String()))

            Dim su As IUnitsOfMeasure = GetFlowsheet().FlowsheetOptions.SelectedUnitSystem
            Dim nf = GetFlowsheet().FlowsheetOptions.NumberFormat

            Dim list As New List(Of Tuple(Of ReportItemType, String()))

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.Label, New String() {L10n.T("Results Report for Heater '{0}'", Me.GraphicObject.Tag)}))
            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.SingleColumn, New String() {L10n.T("Calculated successfully on {0}", LastUpdated.ToString)}))

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.Label, New String() {L10n.T("Calculation Parameters")}))

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.DoubleColumn,
                    New String() {L10n.T("Calculation Mode"),
                    CalcMode.ToString}))

            Select Case CalcMode
                Case CalculationMode.HeatAdded
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Heat Added"),
                            Me.DeltaQ.GetValueOrDefault.ConvertFromSI(su.heatflow).ToString(nf),
                            su.heatflow}))
                Case CalculationMode.OutletTemperature
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Outlet Temperature"),
                            Me.OutletTemperature.GetValueOrDefault.ConvertFromSI(su.temperature).ToString(nf),
                            su.temperature}))
                Case CalculationMode.OutletVaporFraction
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Outlet Vapor Fraction"),
                            Me.OutletVaporFraction.ToString(nf),
                            ""}))
                Case CalculationMode.TemperatureChange
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Outlet Temperature"),
                            Me.DeltaT.GetValueOrDefault.ConvertFromSI(su.deltaT).ToString(nf),
                            su.deltaT}))
            End Select

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.Label, New String() {"Results"}))

            Select Case CalcMode
                Case CalculationMode.HeatAdded
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Temperature Change"),
                            Me.DeltaT.GetValueOrDefault.ConvertFromSI(su.deltaT).ToString(nf),
                            su.deltaT}))
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Outlet Temperature"),
                            Me.OutletTemperature.GetValueOrDefault.ConvertFromSI(su.temperature).ToString(nf),
                            su.temperature}))
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Outlet Vapor Fraction"),
                            Me.OutletVaporFraction.ToString(nf),
                            ""}))
                Case CalculationMode.OutletTemperature
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Temperature Change"),
                            Me.DeltaT.GetValueOrDefault.ConvertFromSI(su.deltaT).ToString(nf),
                            su.deltaT}))
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Heat Added"),
                            Me.DeltaQ.GetValueOrDefault.ConvertFromSI(su.heatflow).ToString(nf),
                            su.heatflow}))
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Outlet Pressure"),
                            Me.OutletTemperature.GetValueOrDefault.ConvertFromSI(su.temperature).ToString(nf),
                            su.temperature}))
                Case CalculationMode.OutletVaporFraction
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Heat Added"),
                            Me.DeltaQ.GetValueOrDefault.ConvertFromSI(su.heatflow).ToString(nf),
                            su.heatflow}))
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Outlet Temperature"),
                            Me.DeltaT.GetValueOrDefault.ConvertFromSI(su.deltaT).ToString(nf),
                            su.deltaT}))
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Temperature Change"),
                            Me.DeltaT.GetValueOrDefault.ConvertFromSI(su.deltaT).ToString(nf),
                            su.deltaT}))
                Case CalculationMode.TemperatureChange
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Heat Added"),
                            Me.DeltaQ.GetValueOrDefault.ConvertFromSI(su.heatflow).ToString(nf),
                            su.heatflow}))
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Outlet Vapor Fraction"),
                            Me.OutletVaporFraction.ToString(nf),
                            ""}))
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Outlet Temperature"),
                            Me.DeltaT.GetValueOrDefault.ConvertFromSI(su.deltaT).ToString(nf),
                            su.deltaT}))
            End Select

            Return list

        End Function

        ''' <summary>Returns a human-readable description for the specified property name, used in the property grid.</summary>
        ''' <param name="p">The property display name.</param>
        ''' <returns>A description string for the property.</returns>
        Public Overrides Function GetPropertyDescription(p As String) As String
            If p.Equals("Calculation Mode") Then
                Return L10n.T("Select the calculation mode of the Heater/Cooler. This will define which variables you need to specify.")
            ElseIf p.Equals("Pressure Drop") Then
                Return L10n.T("Enter the desired pressure drop of the heater/cooler.")
            ElseIf p.Equals("Outlet Temperature") Then
                Return L10n.T("If you chose 'Outlet Temperature' as the calculation mode, enter the desired value. If you chose a different calculation mode, this parameter will be calculated.")
            ElseIf p.Equals("Heat Added") Then
                Return L10n.T("If you chose 'Heat Added' as the calculation mode, enter the desired value. If you chose a different calculation mode, this parameter will be calculated.")
            ElseIf p.Equals("Efficiency (%)") Then
                Return L10n.T("Enter the desired efficiency of the heating/cooling process. This defines how much energy flow is actually added or removed to/from the inlet stream.")
            ElseIf p.Equals("Outlet Vapor Fraction") Then
                Return L10n.T("If you chose 'Outlet Vapor Fraction' as the calculation mode, enter the desired value. If you chose a different calculation mode, this parameter will be calculated.")
            Else
                Return p
            End If
        End Function

    End Class

End Namespace
