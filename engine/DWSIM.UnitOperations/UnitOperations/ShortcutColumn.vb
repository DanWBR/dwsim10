'    Shortcut Column Calculation Routines 
'    Copyright 2008-2013 Daniel Wagner O. de Medeiros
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
'

Imports System.Collections.Generic

Imports DWSIM.Thermodynamics
Imports DWSIM.Thermodynamics.Streams
Imports DWSIM.SharedClasses
Imports DWSIM.UnitOperations.UnitOperations.Auxiliary
Imports DWSIM.Thermodynamics.BaseClasses
Imports DWSIM.Interfaces.Enums
Imports System.Math
Imports DWSIM.MathOps.MathEx
Imports IronPython.Zlib
Imports DWSIM.Localization

Namespace UnitOperations

    ''' <summary>
    ''' Represents a shortcut distillation column unit operation that uses the Fenske-Underwood-Gilliland
    ''' method to estimate the minimum number of stages, minimum reflux ratio, condenser and reboiler
    ''' duties, and optimum feed stage for a single-feed, two-product column.
    ''' </summary>
    <System.Serializable()> Public Partial Class ShortcutColumn

        Inherits UnitOperations.UnitOpBaseClass

        ''' <summary>Gets or sets the simulation object class category (Columns).</summary>
        Public Overrides Property ObjectClass As SimulationObjectClass = SimulationObjectClass.Columns

        ''' <summary>The classic (WinForms) editor window open for this unit operation, if any. Not saved with the flowsheet.</summary>
        <NonSerialized> <Xml.Serialization.XmlIgnore> Public f As Object

        ''' <summary>Defines the condenser type for the shortcut column.</summary>
        Public Enum CondenserType
            ''' <summary>Total condenser ï¿½ all overhead vapour is condensed and returned as liquid distillate.</summary>
            TotalCond = 0
            ''' <summary>Partial condenser ï¿½ only part of the overhead is condensed; a vapour distillate product is withdrawn.</summary>
            PartialCond = 1
        End Enum

        ''' <summary>Gets or sets the estimated column diameter (m) from the last calculation.</summary>
        Public Property EstimatedDiameter As Double = Double.NaN 'm

        ''' <summary>Gets or sets the estimated column height (m) from the last calculation.</summary>
        Public Property EstimatedHeight As Double = Double.NaN 'm

        ''' <summary>Gets or sets the tray or packing height per theoretical stage (m).</summary>
        Public Property StageHeight As Double = 0.5 'm

        ''' <summary>Name of the light key compound.</summary>
        Public m_lightkey As String = ""
        ''' <summary>Name of the heavy key compound.</summary>
        Public m_heavykey As String = ""
        ''' <summary>Specified mole fraction of the light key in the bottoms product. Default 0.01.</summary>
        Public m_lightkeymolarfrac As Double = 0.01
        ''' <summary>Specified mole fraction of the heavy key in the distillate product. Default 0.01.</summary>
        Public m_heavykeymolarfrac As Double = 0.01
        ''' <summary>Specified (actual) reflux ratio L/D. Must be greater than the calculated minimum reflux ratio. Default 1.5.</summary>
        Public m_refluxratio As Double = 1.5
        ''' <summary>Reboiler pressure, in Pa. Default 101325 Pa.</summary>
        Public m_boilerpressure As Double = 101325.0#
        ''' <summary>Condenser pressure, in Pa. Default 101325 Pa.</summary>
        Public m_condenserpressure As Double = 101325.0#

        ''' <summary>
        ''' Calculated results. <c>m_N</c>: actual number of stages (Gilliland). <c>m_Nmin</c>: minimum number of
        ''' stages (Fenske). <c>m_Rmin</c>: minimum reflux ratio (Underwood). <c>m_Tc</c>, <c>m_Tb</c>: condenser and
        ''' reboiler temperatures in K, set by the dynamic model from the holdup streams. <c>m_Qc</c>, <c>m_Qb</c>:
        ''' condenser and reboiler duties, in kW. <c>L</c>, <c>V</c>: rectifying section liquid and vapor molar flows,
        ''' in mol/s. <c>L_</c>, <c>V_</c>: stripping section liquid and vapor molar flows, in mol/s. <c>ofs</c>:
        ''' optimum feed stage location, estimated as the number of stripping section stages (Fenske between feed and
        ''' bottoms, scaled by m_N/m_Nmin).
        ''' </summary>
        Public m_N, m_Nmin, m_Rmin, m_Tc, m_Tb, m_Qc, m_Qb, L, V, L_, V_, ofs As Double

        ''' <summary>Condenser type: <c>TotalCond</c> (total condenser, liquid distillate) or <c>PartialCond</c> (partial condenser, vapor distillate). Default <c>TotalCond</c>.</summary>
        Public condtype As CondenserType = CondenserType.TotalCond

        ''' <summary>Initializes a new default instance of the <see cref="ShortcutColumn"/> class.</summary>
        Public Sub New()
            MyBase.New()
        End Sub

        ''' <summary>
        ''' Initializes a new instance of the <see cref="ShortcutColumn"/> class with a name and description.
        ''' </summary>
        ''' <param name="name">The display name of the shortcut column.</param>
        ''' <param name="description">A brief description of the shortcut column.</param>
        Public Sub New(ByVal name As String, ByVal description As String)

            MyBase.CreateNew()
            ComponentName = name
            ComponentDescription = description

        End Sub

        ''' <summary>Gets the list of equipment sub-types available for this column (Tray, Packed).</summary>
        Public Overrides ReadOnly Property EquipmentTypes As List(Of String)
            Get
                Return New List(Of String) From {"", "Tray Column", "Packed Column"}
            End Get
        End Property

        ''' <summary>Creates the dimensions list (Diameter, Height, NumberOfTrays) used for column sizing.</summary>
        Public Overrides Sub CreateDimensionsList()

            Dimensions = New List(Of IDimension)
            Dimensions.Add(New Dimension With {.Name = DimensionName.Diameter, .IsUserDefined = False})
            Dimensions.Add(New Dimension With {.Name = DimensionName.Height, .IsUserDefined = False})
            Dimensions.Add(New Dimension With {.Name = DimensionName.NumberOfTrays, .IsUserDefined = False})

        End Sub

        ''' <summary>Updates the dimension values from the current calculated results.</summary>
        Public Overrides Sub UpdateDimensionsList()

            Dimensions(0).Value = EstimatedDiameter
            Dimensions(1).Value = EstimatedHeight
            Dimensions(2).Value = m_N

        End Sub

        ''' <summary>Creates a deep copy of this shortcut column via XML serialization.</summary>
        ''' <returns>A new <see cref="ShortcutColumn"/> instance with the same state.</returns>
        Public Overrides Function CloneXML() As Object
            Dim obj As ICustomXMLSerialization = New ShortcutColumn()
            obj.LoadData(Me.SaveData)
            Return obj
        End Function

        ''' <summary>Gets a value indicating whether this unit operation can run in dynamic mode. Always <c>True</c>.</summary>
        Public Overrides ReadOnly Property SupportsDynamicMode As Boolean = True

        ''' <summary>Gets a value indicating whether this unit operation has properties used in dynamic mode. Always <c>True</c>.</summary>
        Public Overrides ReadOnly Property HasPropertiesForDynamicMode As Boolean = True

        ''' <summary>
        ''' Material stream that holds the condenser (reflux drum) contents in dynamic mode. Its mass flow carries the
        ''' holdup mass, in kg. Created on the first dynamic step and discarded by the "Reset Content" dynamic property.
        ''' </summary>
        Public Property CondenserAccumulationStream As MaterialStream

        ''' <summary>
        ''' Material stream that holds the reboiler sump contents in dynamic mode. Its mass flow carries the holdup
        ''' mass, in kg. Created on the first dynamic step and discarded by the "Reset Content" dynamic property.
        ''' </summary>
        Public Property ReboilerAccumulationStream As MaterialStream

        ''' <summary>
        ''' Registers the dynamic properties for dynamic simulation mode: condenser and reboiler holdup volumes, condenser
        ''' and reboiler UA, initialization from the feed stream and content reset.
        ''' </summary>
        Public Overrides Sub CreateDynamicProperties()

            AddDynamicProperty("Condenser Volume", L10n.T("Liquid holdup volume in the reflux drum (m3)."), 1.0, UnitOfMeasure.volume, 1.0.GetType())
            AddDynamicProperty("Reboiler Volume", L10n.T("Liquid holdup volume in the reboiler sump (m3)."), 1.0, UnitOfMeasure.volume, 1.0.GetType())
            AddDynamicProperty("Condenser UA", L10n.T("Overall heat transfer coefficient times area for the condenser (W/K)."), 10000.0, UnitOfMeasure.none, 1.0.GetType())
            AddDynamicProperty("Reboiler UA", L10n.T("Overall heat transfer coefficient times area for the reboiler (W/K)."), 10000.0, UnitOfMeasure.none, 1.0.GetType())
            AddDynamicProperty("Initialize using Inlet Stream", L10n.T("Initializes both accumulators from the feed stream."), True, UnitOfMeasure.none, True.GetType())
            AddDynamicProperty("Reset Content", L10n.T("Discards both accumulators at the next run step and builds them again as on a first run (see Initialize using Inlet Stream)."), False, UnitOfMeasure.none, True.GetType())

        End Sub

        ''' <summary>
        ''' Runs one dynamic-mode integration step. The feed is added to the reboiler holdup and the products are
        ''' withdrawn; the reboiler holdup is flashed at the reboiler pressure and its vapor moves to the condenser
        ''' holdup; the condenser holdup is flashed at the condenser pressure and the reflux fraction R/(R+1) of its
        ''' liquid returns to the reboiler. The distillate and bottoms take the liquid phase, temperature and enthalpy of
        ''' the condenser and reboiler holdups. When no holdup exists and initialization from the feed is off, the
        ''' steady-state calculation runs instead.
        ''' </summary>
        Public Overrides Sub RunDynamicModel()

            Dim integratorID = FlowSheet.DynamicsManager.ScheduleList(FlowSheet.DynamicsManager.CurrentSchedule).CurrentIntegrator
            Dim integrator = FlowSheet.DynamicsManager.IntegratorList(integratorID)

            Dim timestep = integrator.IntegrationStep.TotalSeconds
            If integrator.RealTime Then timestep = Convert.ToDouble(integrator.RealTimeStepMs) / 1000.0

            Dim VolCond As Double = GetDynamicProperty("Condenser Volume")
            Dim VolReb As Double = GetDynamicProperty("Reboiler Volume")
            Dim InitializeFromInlet As Boolean = GetDynamicProperty("Initialize using Inlet Stream")
            Dim Reset As Boolean = GetDynamicProperty("Reset Content")

            If Reset Then
                CondenserAccumulationStream = Nothing
                ReboilerAccumulationStream = Nothing
                SetDynamicProperty("Reset Content", 0)
            End If

            Dim feed As MaterialStream = Me.GetInletMaterialStream(0)
            Dim distillate As MaterialStream = Me.GetOutletMaterialStream(0)
            Dim bottoms As MaterialStream = Me.GetOutletMaterialStream(1)

            If CondenserAccumulationStream Is Nothing OrElse ReboilerAccumulationStream Is Nothing Then
                If InitializeFromInlet AndAlso feed IsNot Nothing Then
                    CondenserAccumulationStream = feed.CloneXML
                    ReboilerAccumulationStream = feed.CloneXML
                    Dim density = feed.Phases(0).Properties.density.GetValueOrDefault
                    If density > 0 Then
                        CondenserAccumulationStream.SetMassFlow(density * VolCond)
                        ReboilerAccumulationStream.SetMassFlow(density * VolReb)
                    End If
                    CondenserAccumulationStream.SetPressure(m_condenserpressure)
                    ReboilerAccumulationStream.SetPressure(m_boilerpressure)
                    CondenserAccumulationStream.SpecType = StreamSpec.Temperature_and_Pressure
                    ReboilerAccumulationStream.SpecType = StreamSpec.Temperature_and_Pressure
                    CondenserAccumulationStream.PropertyPackage = PropertyPackage
                    ReboilerAccumulationStream.PropertyPackage = PropertyPackage
                    CondenserAccumulationStream.PropertyPackage.CurrentMaterialStream = CondenserAccumulationStream
                    CondenserAccumulationStream.Calculate()
                    ReboilerAccumulationStream.PropertyPackage.CurrentMaterialStream = ReboilerAccumulationStream
                    ReboilerAccumulationStream.Calculate()
                Else
                    Calculate()
                    Return
                End If
            End If

            CondenserAccumulationStream.SetFlowsheet(FlowSheet)
            ReboilerAccumulationStream.SetFlowsheet(FlowSheet)

            If feed IsNot Nothing AndAlso feed.GetMassFlow() > 0 Then
                ReboilerAccumulationStream = ReboilerAccumulationStream.Add(feed, timestep)
            End If

            If distillate IsNot Nothing AndAlso distillate.GetMassFlow() > 0 Then
                CondenserAccumulationStream = CondenserAccumulationStream.Subtract(distillate, timestep)
                If CondenserAccumulationStream.GetMassFlow() < 0 Then CondenserAccumulationStream.SetMassFlow(0)
            End If

            If bottoms IsNot Nothing AndAlso bottoms.GetMassFlow() > 0 Then
                ReboilerAccumulationStream = ReboilerAccumulationStream.Subtract(bottoms, timestep)
                If ReboilerAccumulationStream.GetMassFlow() < 0 Then ReboilerAccumulationStream.SetMassFlow(0)
            End If

            ReboilerAccumulationStream.SetPressure(m_boilerpressure)
            ReboilerAccumulationStream.SpecType = StreamSpec.Pressure_and_Enthalpy
            ReboilerAccumulationStream.PropertyPackage = PropertyPackage
            ReboilerAccumulationStream.PropertyPackage.CurrentMaterialStream = ReboilerAccumulationStream
            ReboilerAccumulationStream.Calculate()

            Dim vapFromReboiler = ReboilerAccumulationStream.CloneXML()
            vapFromReboiler.SetFlowsheet(FlowSheet)
            vapFromReboiler.PropertyPackage = PropertyPackage

            Dim vapMassFlow = ReboilerAccumulationStream.Vapor.Properties.massflow.GetValueOrDefault()
            If vapMassFlow > 0 Then
                CondenserAccumulationStream = CondenserAccumulationStream.Add(vapFromReboiler, 1.0)
                CondenserAccumulationStream.SetMassFlow(CondenserAccumulationStream.GetMassFlow())
                ReboilerAccumulationStream.SubtractFromPhase(vapMassFlow, PropertyPackages.Phase.Vapor, False)
            End If

            CondenserAccumulationStream.SetPressure(m_condenserpressure)
            CondenserAccumulationStream.SpecType = StreamSpec.Pressure_and_Enthalpy
            CondenserAccumulationStream.PropertyPackage = PropertyPackage
            CondenserAccumulationStream.PropertyPackage.CurrentMaterialStream = CondenserAccumulationStream
            CondenserAccumulationStream.Calculate()

            Dim liqFromCondenser = CondenserAccumulationStream.CloneXML()
            liqFromCondenser.SetFlowsheet(FlowSheet)
            liqFromCondenser.PropertyPackage = PropertyPackage

            Dim liqMassFlow = CondenserAccumulationStream.OverallLiquid.Properties.massflow.GetValueOrDefault()
            Dim refluxFlow = liqMassFlow * m_refluxratio / (1.0 + m_refluxratio)
            If refluxFlow > 0 Then
                ReboilerAccumulationStream = ReboilerAccumulationStream.Add(liqFromCondenser, 1.0)
                ReboilerAccumulationStream.SetMassFlow(ReboilerAccumulationStream.GetMassFlow())
                CondenserAccumulationStream.SubtractFromPhase(refluxFlow, PropertyPackages.Phase.Liquid1, False)
            End If

            If distillate IsNot Nothing Then
                distillate.AssignFromPhase(PhaseLabel.Liquid1, CondenserAccumulationStream, False)
                distillate.SetTemperature(CondenserAccumulationStream.GetTemperature)
                distillate.SetMassEnthalpy(CondenserAccumulationStream.GetMassEnthalpy)
                distillate.SetPressure(m_condenserpressure)
            End If

            If bottoms IsNot Nothing Then
                bottoms.AssignFromPhase(PhaseLabel.Liquid1, ReboilerAccumulationStream, False)
                bottoms.SetTemperature(ReboilerAccumulationStream.GetTemperature)
                bottoms.SetMassEnthalpy(ReboilerAccumulationStream.GetMassEnthalpy)
                bottoms.SetPressure(m_boilerpressure)
            End If

            m_Tc = CondenserAccumulationStream.GetTemperature
            m_Tb = ReboilerAccumulationStream.GetTemperature

        End Sub

        ''' <summary>Restores the shortcut column state from a list of XML elements.</summary>
        ''' <param name="data">The list of XML elements containing the serialized data.</param>
        ''' <returns><c>True</c> if the data was loaded successfully.</returns>
        Public Overrides Function LoadData(data As System.Collections.Generic.List(Of System.Xml.Linq.XElement)) As Boolean
            MyBase.LoadData(data)
            XMLSerializer.XMLSerializer.Deserialize(Me, data, True)
            Return True
        End Function

        ''' <summary>Serializes the shortcut column state into a list of XML elements.</summary>
        ''' <returns>A list of <see cref="XElement"/> objects representing the current state.</returns>
        Public Overrides Function SaveData() As System.Collections.Generic.List(Of System.Xml.Linq.XElement)
            Dim elements As System.Collections.Generic.List(Of System.Xml.Linq.XElement) = MyBase.SaveData()
            elements.AddRange(XMLSerializer.XMLSerializer.Serialize(Me, True))
            Return elements
        End Function

        ''' <summary>
        ''' Performs the Fenske-Underwood-Gilliland shortcut calculation: determines minimum stages,
        ''' minimum reflux, actual number of stages, condenser/reboiler duties, and product compositions.
        ''' </summary>
        ''' <param name="args">Optional calculation arguments (not used).</param>
        Public Overrides Sub Calculate(Optional ByVal args As Object = Nothing)

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj, "", "Calculate", If(GraphicObject IsNot Nothing, GraphicObject.Tag, "Temporary Object") & " (" & GetDisplayName() & ")", GetDisplayName() & " Calculation Routine", True)

            IObj?.SetCurrent()

            IObj?.Paragraphs.Add("The shortcut column is used to calculate the minimum reflux and 
                                distribution of products in a distillation column by the method 
                                of Fenske-Underwood-Gilliland. The column should have a 
                                single feed stage, two products (top and bottom), condenser 
                                (partial or total) and reboiler. The results are the minimum 
                                reflux, thermal loads and temperature of the condenser and 
                                reboiler for a fixed reflux ratio, in addition to determining the 
                                optimum feed stage and the minimum number of stages.")

            'Validate unitop status.
            Me.Validate()

            'streams

            Dim feed, distillate, bottoms As MaterialStream
            Dim cduty, rduty As Streams.EnergyStream

            feed = GetInletMaterialStream(0)
            distillate = GetOutletMaterialStream(0)
            bottoms = GetOutletMaterialStream(1)
            cduty = GetEnergyStream()
            rduty = GetInletEnergyStream(1)

            feed.Validate()

            'classify components by relative volatility

            Dim n As Integer = feed.Phases(0).Compounds.Count - 1
            Dim i As Integer = 0

            Dim lnk, dnk, hnk As New ArrayList
            Dim hki, lki As Integer
            Dim K(n), alpha(n), z(n), xb(n), xd(n), F, D, Dant, B, R, q, T, P As Double
            Dim id(n) As String

            F = feed.Phases(0).Properties.molarflow.GetValueOrDefault
            q = feed.Phases(3).Properties.molarfraction.GetValueOrDefault
            T = feed.Phases(0).Properties.temperature.GetValueOrDefault
            P = feed.Phases(0).Properties.pressure.GetValueOrDefault

            If q = 0.0 Or q = 1.0 Then

                Try
                    Dim H = feed.Phases(0).Properties.enthalpy.GetValueOrDefault()
                    feed.PropertyPackage.CurrentMaterialStream = feed
                    Dim bpoint = feed.PropertyPackage.CalculateEquilibrium(FlashCalculationType.PressureVaporFraction, P, 0.0, feed.GetOverallComposition(), Nothing, T)
                    Dim Tbub = bpoint.CalculatedTemperature.GetValueOrDefault()
                    feed.PropertyPackage.CurrentMaterialStream = feed
                    Dim dpoint = feed.PropertyPackage.CalculateEquilibrium(FlashCalculationType.PressureVaporFraction, P, 1.0, feed.GetOverallComposition(), Nothing, T)
                    Dim Tdew = dpoint.CalculatedTemperature.GetValueOrDefault()
                    feed.PropertyPackage.CurrentMaterialStream = feed
                    Dim Hbub = feed.PropertyPackage.DW_CalcEnthalpy(feed.GetOverallComposition(), Tbub, P, PropertyPackages.State.Liquid)
                    Dim Hdew = feed.PropertyPackage.DW_CalcEnthalpy(feed.GetOverallComposition(), Tdew, P, PropertyPackages.State.Vapor)
                    q = 1.0 + (Hbub - H) / (Hdew - Hbub)
                Catch ex As Exception
                End Try

            End If

            i = 0
            For Each comp As BaseClasses.Compound In feed.Phases(0).Compounds.Values
                z(i) = comp.MoleFraction.GetValueOrDefault()
                id(i) = comp.Name
                If Me.m_lightkey = comp.Name Then lki = i
                If Me.m_heavykey = comp.Name Then hki = i
                i = i + 1
            Next

            feed.PropertyPackage.CurrentMaterialStream = feed

            IObj?.SetCurrent()
            K = feed.PropertyPackage.DW_CalcKvalue(z, T, P)

            For i = 0 To n
                If Double.IsInfinity(K(i)) Then K(i) = Double.MaxValue
            Next

            i = 0
            Do
                alpha(i) = K(i) / K(hki)
                If K(i) > K(lki) Then
                    lnk.Add(i)
                ElseIf K(i) < K(lki) And K(i) > K(hki) Then
                    dnk.Add(i)
                ElseIf K(i) < K(hki) Then
                    hnk.Add(i)
                End If
                i = i + 1
            Loop Until i = n + 1

            'first D estimate
            i = 0
            D = F * z(lki)
            If lnk.Count > 0 Then
                Do
                    D += F * (z(lnk(i)))
                    i = i + 1
                Loop Until i >= lnk.Count
            End If

restart:    B = F - D

            xd(hki) = Me.m_heavykeymolarfrac
            xb(lki) = Me.m_lightkeymolarfrac

            xb(hki) = (F * z(hki) - D * xd(hki)) / (F - D)
            xd(lki) = (F * z(lki) - (F - D) * xb(lki)) / D

            'Nmin calculation (Fenske)

            Dim S As Double

            S = (xd(lki) / xd(hki)) * (xb(hki) / xb(lki))
            m_Nmin = Math.Log(S) / Math.Log(alpha(lki) / alpha(hki))

            'calculate nonkeys distribution

            Dim C, cte(n) As Double

            C = (Log10(alpha(lki)) * Log10(xd(hki) / xb(hki)) - Log10(alpha(hki)) * Log10(xd(lki) / xb(lki))) / (Log10(alpha(lki)) - Log10(alpha(hki)))

            i = 0
            Do
                If i <> lki And i <> hki Then
                    cte(i) = 10 ^ (m_Nmin * Math.Log10(alpha(i)) + C)
                    xb(i) = F * z(i) / (B + D * cte(i))
                    xd(i) = xb(i) * cte(i)
                End If
                i = i + 1
            Loop Until i = n + 1

            Dant = D

            i = 0
            D = 0
            Do
                If z(i) <> 0 Then D += Dant * xd(i)
                i = i + 1
            Loop Until i = n + 1

            If Double.IsNaN(D) Or D = 0.0# Then Throw New ArgumentOutOfRangeException("D", L10n.T("Invalid value for Distillate Rate: {0}", D))

            If Not Math.Abs((D - Dant) / D) < 0.0001 Then GoTo restart

            R = m_refluxratio
            L = R * D
            L_ = L + q * F
            V_ = L_ - B
            V = D + L

            If L_ < 0.0 Or V_ < 0 Then
                Throw New Exception(L10n.T("Invalid Reflux Ratio"))
            End If

            'calculate minimum reflux by Underwood's method

            Dim brentsolver As New BrentOpt.BrentMinimize

            Dim mode2 As Boolean = False
            Dim count As Integer = 0
            Dim indexes As New ArrayList
            Dim Dr(n) As Double
            i = 0
            Do
                Dr(i) = (alpha(i) - 1) / (alpha(lki) - 1) * D * xd(lki) / (F * z(lki)) + (alpha(lki) - alpha(i)) / (alpha(lki) - 1) * D * xd(hki) / (F * z(hki))
                If Dr(i) > 0 And Dr(i) < 1 And z(i) <> 0 And i <> lki And i <> hki Then
                    mode2 = True
                    count += 1
                    indexes.Add(i)
                End If
                i = i + 1
            Loop Until i = n + 1

            If mode2 = False Then

                Dim teta, L_Dmin, sum As Double

                teta = brentsolver.brentoptimize2(alpha(hki) * 1.01, alpha(lki), 0.0000001,
                                                Function(x)
                                                    Return rminfunc(x, alpha, z, q, n)
                                                End Function)

                sum = 0
                i = 0
                Do
                    If z(i) <> 0 Then sum += alpha(i) * xd(i) / (alpha(i) - teta)
                    i = i + 1
                Loop Until i = n + 1

                L_Dmin = sum - 1

                m_Rmin = L_Dmin

            Else

                Dim teta(count), xdm(count - 1) As Double

                i = 0
                Do
                    If i = 0 Then
                        If alpha(lki) < alpha(indexes(i)) Then
                            teta(i) = brentsolver.brentoptimize2(alpha(lki) * 1.01, alpha(indexes(i)) * 0.99, 0.0000001,
                                                Function(x)
                                                    Return rminfunc(x, alpha, z, q, n)
                                                End Function)
                        Else
                            teta(i) = brentsolver.brentoptimize2(alpha(indexes(i)) * 1.01, alpha(lki) * 0.99, 0.0000001,
                                                Function(x)
                                                    Return rminfunc(x, alpha, z, q, n)
                                                End Function)
                        End If
                    ElseIf i = count Then
                        If alpha(indexes(i - 1)) < alpha(hki) Then
                            teta(i) = brentsolver.brentoptimize2(alpha(indexes(i - 1)) * 1.01, alpha(hki) * 0.99, 0.0000001,
                                                Function(x)
                                                    Return rminfunc(x, alpha, z, q, n)
                                                End Function)
                        Else
                            teta(i) = brentsolver.brentoptimize2(alpha(hki) * 1.01, alpha(indexes(i - 1)) * 0.99, 0.0000001,
                                                Function(x)
                                                    Return rminfunc(x, alpha, z, q, n)
                                                End Function)
                        End If
                    Else
                        If alpha(indexes(i - 1)) < alpha(indexes(i)) Then
                            teta(i) = brentsolver.brentoptimize2(alpha(indexes(i - 1)) * 1.01, alpha(indexes(i)) * 0.99, 0.0000001,
                                                Function(x)
                                                    Return rminfunc(x, alpha, z, q, n)
                                                End Function)
                        Else
                            teta(i) = brentsolver.brentoptimize2(alpha(indexes(i - 1)) * 1.01, alpha(indexes(i)) * 0.99, 0.0000001,
                                                Function(x)
                                                    Return rminfunc(x, alpha, z, q, n)
                                                End Function)
                        End If
                    End If
                    i = i + 1
                Loop Until i > count

                Dim MA As New Mapack.Matrix(count + 1, count + 1)
                Dim MB As New Mapack.Matrix(count + 1, 1)
                Dim MX As New Mapack.Matrix(1, count + 1)

                Dim j, j2 As Integer
                i = 0
                Do
                    MB(i, 0) = -1.0
                    MA(i, 0) = 1.0 'L/D min
                    j2 = 0
                    For j = 0 To alpha.Count - 1
                        If Not indexes.Contains(j) Then
                            MB(i, 0) += alpha(j) * xd(j) / (alpha(j) - teta(i))
                        Else
                            MA(i, j2 + 1) = -alpha(j) / (alpha(j) - teta(i))
                            j2 += 1
                        End If
                    Next
                    i = i + 1
                Loop Until i > count

                MX = MA.Solve(MB)

                m_Rmin = MX(0, 0)

                'Dim sum As Double = 0.0
                'For j = 0 To teta.Count - 1
                '    For i = 0 To n
                '        If z(i) > 0.0 Then sum += alpha(i) * xd(i) / (alpha(i) - teta(j))
                '    Next
                'Next

                'm_Rmin = sum / teta.Count - 1

            End If

            If m_Rmin > m_refluxratio Then
                Throw New Exception(L10n.T("Defined Reflux Ratio ({0}) lower than calculated minimum ({1})", m_refluxratio, m_Rmin))
            End If

            'actual number of stages by Gilliland's method

            Dim xx, yy As Double
            xx = (R - m_Rmin) / (R + 1)
            yy = 0.75 * (1 - xx ^ 0.5668)
            m_N = (yy + m_Nmin) / (1 - yy)

            'temperatures and heat duties - copy compositions

            Dim Dmw, Bmw As Double

            i = 0
            Dmw = 0
            For Each comp As BaseClasses.Compound In distillate.Phases(0).Compounds.Values
                If Double.IsNaN(xd(i)) = False Then comp.MoleFraction = xd(i) Else comp.MoleFraction = 0
                Dmw += comp.MoleFraction.GetValueOrDefault * comp.ConstantProperties.Molar_Weight
                i = i + 1
            Next
            With distillate.Phases(0)
                .Properties.pressure = Me.m_condenserpressure
                .Properties.molarflow = D
                .Properties.massflow = Dmw * D / 1000
            End With

            i = 0
            Bmw = 0
            For Each comp As BaseClasses.Compound In bottoms.Phases(0).Compounds.Values
                If Double.IsNaN(xb(i)) = False Then comp.MoleFraction = xb(i) Else comp.MoleFraction = 0
                Bmw += comp.MoleFraction.GetValueOrDefault * comp.ConstantProperties.Molar_Weight
                i = i + 1
            Next
            With bottoms.Phases(0)
                .Properties.pressure = Me.m_boilerpressure
                .Properties.molarflow = B
                .Properties.massflow = Bmw * B / 1000
            End With

            Dim result As IFlashCalculationResult
            Dim TD, TB, TF, HF, HD, HD0, HB, HL As Double
            Dim pp As PropertyPackages.PropertyPackage = Me.PropertyPackage

            TF = feed.Phases(0).Properties.temperature
            HF = feed.Phases(0).Properties.enthalpy.GetValueOrDefault * feed.Phases(0).Properties.molecularWeight.GetValueOrDefault

            pp.CurrentMaterialStream = distillate

            For Each comp As BaseClasses.Compound In distillate.Phases(0).Compounds.Values
                comp.MassFraction = pp.AUX_CONVERT_MOL_TO_MASS(comp.Name, 0)
            Next

            IObj?.SetCurrent()
            If Me.condtype = CondenserType.PartialCond Then
                result = pp.CalculateEquilibrium2(FlashCalculationType.PressureVaporFraction, m_condenserpressure, 1, 0)
                TD = result.CalculatedTemperature
            ElseIf Me.condtype = CondenserType.TotalCond Then
                result = pp.CalculateEquilibrium2(FlashCalculationType.PressureVaporFraction, m_condenserpressure, 0, 0)
                TD = result.CalculatedTemperature
            End If
            With distillate.Phases(0)
                .Properties.temperature = TD
            End With
            IObj?.SetCurrent()
            distillate.Calculate(True, True)
            distillate.AtEquilibrium = True

            HD = distillate.Phases(0).Properties.enthalpy.GetValueOrDefault * distillate.Phases(0).Properties.molecularWeight.GetValueOrDefault

            pp.CurrentMaterialStream = bottoms

            For Each comp As BaseClasses.Compound In bottoms.Phases(0).Compounds.Values
                comp.MassFraction = pp.AUX_CONVERT_MOL_TO_MASS(comp.Name, 0)
            Next

            IObj?.SetCurrent()
            result = pp.CalculateEquilibrium2(FlashCalculationType.PressureVaporFraction, m_boilerpressure, 0.0, 0)
            TB = result.CalculatedTemperature
            With bottoms.Phases(0)
                .Properties.temperature = TB
            End With
            IObj?.SetCurrent()
            bottoms.Calculate(True, True)
            bottoms.AtEquilibrium = True

            HB = bottoms.Phases(0).Properties.enthalpy.GetValueOrDefault * bottoms.Phases(0).Properties.molecularWeight.GetValueOrDefault

            pp.CurrentMaterialStream = distillate
            If Me.condtype = CondenserType.PartialCond Then
                IObj?.SetCurrent()
                result = pp.CalculateEquilibrium2(FlashCalculationType.PressureVaporFraction, m_condenserpressure, 0, 0)
                HL = result.CalculatedEnthalpy * distillate.Phases(0).Properties.molecularWeight.GetValueOrDefault
                m_Qc = -(HL - HD) * L / 1000
            ElseIf Me.condtype = CondenserType.TotalCond Then
                IObj?.SetCurrent()
                result = pp.CalculateEquilibrium2(FlashCalculationType.PressureVaporFraction, m_condenserpressure, 1, 0)
                HD0 = result.CalculatedEnthalpy * distillate.Phases(0).Properties.molecularWeight.GetValueOrDefault
                IObj?.SetCurrent()
                result = pp.CalculateEquilibrium2(FlashCalculationType.PressureVaporFraction, m_condenserpressure, 0, 0)
                HL = result.CalculatedEnthalpy * distillate.Phases(0).Properties.molecularWeight.GetValueOrDefault
                m_Qc = -(HL - HD0) * (L + D) / 1000
            End If

            m_Qb = D / 1000 * HD + B / 1000 * HB + m_Qc - F / 1000 * HF

            'optimum feed stage by Fenske's method

            Dim NminS, Ss, Ns As Double

            Ss = z(lki) / z(hki) * xb(hki) / xb(lki)
            NminS = Log(Ss) / Log(alpha(lki))
            Ns = NminS * m_N / m_Nmin
            ofs = Ns

            'update exchanger duties

            If cduty IsNot Nothing Then
                With cduty
                    .EnergyFlow = m_Qc
                    .GraphicObject.Calculated = True
                End With
            End If

            If rduty IsNot Nothing Then
                With rduty
                    .EnergyFlow = m_Qb
                    .GraphicObject.Calculated = True
                End With
            End If

            'estimate diameter and height

            Dim lt = StageHeight
            EstimatedHeight = (m_N + 2) * lt

            Dim maxV = Math.Max(V, V_)
            Dim maxy As Double() = xd
            Dim maxL = Math.Max(L, L_)
            Dim maxx As Double() = xb

            Dim ms = New MaterialStream("", "", FlowSheet, pp)
            FlowSheet().AddCompoundsToMaterialStream(ms)
            pp.CurrentMaterialStream = ms

            Dim maxVW = maxV / 1000.0 * pp.AUX_MMM(maxy)
            Dim maxLW = maxL / 1000.0 * pp.AUX_MMM(maxx)

            Dim Tx = feed.GetTemperature()
            Dim Px = feed.GetPressure()
            Dim rhov = pp.AUX_MMM(maxy) / (8.314 * Tx / Px * 1000)
            Dim rhol = pp.AUX_LIQDENS(Tx, maxx, Px)
            Dim uv = (-0.17 * lt ^ 2 + 0.27 * lt - 0.047) * ((rhol - rhov) / rhov) ^ 0.5
            Dim Dc = (4 * maxVW / (Math.PI * rhov * uv)) ^ 0.5

            EstimatedDiameter = Dc

            IObj?.Close()

        End Sub

        ''' <summary>
        ''' Objective function for the Underwood root search: the squared residual of
        ''' sum(alpha_i z_i / (alpha_i - theta)) - 1 + q over the compounds present in the feed.
        ''' </summary>
        ''' <param name="x">The trial Underwood root theta.</param>
        ''' <param name="alpha">The relative volatilities of the compounds with respect to the heavy key.</param>
        ''' <param name="z">The feed mole fractions.</param>
        ''' <param name="q">The feed thermal condition (liquid fraction of the feed).</param>
        ''' <param name="n">The index of the last compound (number of compounds minus one).</param>
        ''' <returns>The squared Underwood residual, zero at a root.</returns>
        Function rminfunc(ByVal x As Double, alpha As Object, z As Object, q As Double, n As Integer) As Double

            Dim value As Double = 0.0
            Dim j As Integer = 0
            Do
                If z(j) <> 0.0 Then
                    value += alpha(j) * z(j) / (alpha(j) - x)
                End If
                j = j + 1
            Loop Until j = n + 1

            Return (value - 1 + q) ^ 2

        End Function

        ''' <summary>Clears all calculated results.</summary>
        Public Overrides Sub DeCalculate()

            If Me.GraphicObject.OutputConnectors(0).IsAttached Then

                'Zerar valores da corrente de materia conectada a jusante
                GetOutletMaterialStream(0).Clear()

            End If

            If Me.GraphicObject.OutputConnectors(1).IsAttached Then

                'Zerar valores da corrente de materia conectada a jusante
                GetOutletMaterialStream(1).Clear()

            End If

            If Me.GraphicObject.EnergyConnector.IsAttached Then

                With GetEnergyStream()
                    .EnergyFlow = Nothing
                    .GraphicObject.Calculated = False
                End With

            End If

        End Sub

        ''' <summary>Returns the value of the specified property.</summary>
        Public Overrides Function GetPropertyValue(ByVal prop As String, Optional ByVal su As Interfaces.IUnitsOfMeasure = Nothing) As Object
            Dim val0 As Object = MyBase.GetPropertyValue(prop, su)

            If Not val0 Is Nothing Then

                Return val0

            Else

                If su Is Nothing Then su = New SystemsOfUnits.SI
                Dim cv As New SystemsOfUnits.Converter
                Dim value As Double = 0

                If prop.Contains("_") Then


                    Dim propidx As Integer = Convert.ToInt32(prop.Split("_")(2))

                    Select Case propidx

                        Case 0
                            'PROP_SC_0	Reflux Ratio
                            value = Me.m_refluxratio
                        Case 1
                            'PROP_SC_1	Heavy Key Molar Fraction
                            value = Me.m_heavykeymolarfrac
                        Case 2
                            'PROP_SC_2	Light Key Molar Fraction
                            value = Me.m_lightkeymolarfrac
                        Case 3
                            'PROP_SC_3	Condenser Pressure
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.pressure, Me.m_condenserpressure)
                        Case 4
                            'PROP_SC_4	Reboiler Pressure
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.pressure, Me.m_boilerpressure)
                        Case 5
                            'PROP_SC_5	Minimum Reflux Ratio
                            value = Me.m_Rmin
                        Case 6
                            'PROP_SC_6	Minimum Stages
                            value = Me.m_Nmin
                        Case 7
                            'PROP_SC_7	Optimal Feed Stage
                            value = Me.ofs
                        Case 8
                            'PROP_SC_8	Stripping Liquid Molar Flow
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.molarflow, Me.L_)
                        Case 9
                            'PROP_SC_9	Rectify Liquid Molar Flow
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.molarflow, Me.L)
                        Case 10
                            'PROP_SC_10	Stripping Vapor Molar Flow
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.molarflow, Me.V_)
                        Case 11
                            'PROP_SC_11	Rectify Vapor Molar Flow
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.molarflow, Me.V)
                        Case 12
                            'PROP_SC_12	Condenser Duty
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.m_Qc)
                        Case 13
                            'PROP_SC_13	Reboiler Duty
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.m_Qb)
                        Case 14
                            value = m_N
                    End Select

                Else

                    Select Case prop

                        Case "Stage Height"

                            value = StageHeight.ConvertFromSI(su.distance)

                        Case "Estimated Height"

                            value = EstimatedHeight.ConvertFromSI(su.distance)

                        Case "Estimated Diameter"

                            value = EstimatedDiameter.ConvertFromSI(su.distance)

                    End Select

                End If

                Return value

            End If

        End Function

        ''' <summary>Returns an array of property identifiers for the specified property type.</summary>
        Public Overloads Overrides Function GetProperties(ByVal proptype As Interfaces.Enums.PropertyType) As String()
            Dim i As Integer = 0
            Dim proplist As New ArrayList
            Dim basecol = MyBase.GetProperties(proptype)
            If basecol.Length > 0 Then proplist.AddRange(basecol)
            Select Case proptype
                Case PropertyType.RO
                    For i = 5 To 14
                        proplist.Add("PROP_SC_" + CStr(i))
                    Next
                Case PropertyType.RW
                    For i = 0 To 14
                        proplist.Add("PROP_SC_" + CStr(i))
                    Next
                Case PropertyType.WR
                    For i = 0 To 4
                        proplist.Add("PROP_SC_" + CStr(i))
                    Next
                Case PropertyType.ALL
                    For i = 0 To 14
                        proplist.Add("PROP_SC_" + CStr(i))
                    Next
            End Select
            proplist.Add("Stage Height")
            proplist.Add("Estimated Height")
            proplist.Add("Estimated Diameter")
            Return proplist.ToArray(GetType(System.String))
            proplist = Nothing
        End Function

        ''' <summary>Sets the value of the specified property.</summary>
        Public Overrides Function SetPropertyValue(ByVal prop As String, ByVal propval As Object, Optional ByVal su As Interfaces.IUnitsOfMeasure = Nothing) As Boolean

            If MyBase.SetPropertyValue(prop, propval, su) Then Return True

            If su Is Nothing Then su = New SystemsOfUnits.SI
            Dim cv As New SystemsOfUnits.Converter

            If prop.Contains("_") Then

                Dim propidx As Integer = Convert.ToInt32(prop.Split("_")(2))

                Select Case propidx

                    Case 0
                        'PROP_SC_0	Reflux Ratio
                        Me.m_refluxratio = propval
                    Case 1
                        'PROP_SC_1	Heavy Key Molar Fraction
                        Me.m_heavykeymolarfrac = propval
                    Case 2
                        'PROP_SC_2	Light Key Molar Fraction
                        Me.m_lightkeymolarfrac = propval
                    Case 3
                        'PROP_SC_3	Condenser Pressure
                        Me.m_condenserpressure = SystemsOfUnits.Converter.ConvertToSI(su.pressure, propval)
                    Case 4
                        'PROP_SC_4	Reboiler Pressure
                        Me.m_boilerpressure = SystemsOfUnits.Converter.ConvertToSI(su.pressure, propval)

                End Select

            Else

                Select Case prop

                    Case "Stage Height"

                        StageHeight = Convert.ToDouble(propval).ConvertToSI(su.distance)

                End Select

            End If

            Return 1

        End Function

        ''' <summary>Returns the unit string for the specified property.</summary>
        Public Overrides Function GetPropertyUnit(ByVal prop As String, Optional ByVal su As Interfaces.IUnitsOfMeasure = Nothing) As String

            Dim u0 As String = MyBase.GetPropertyUnit(prop, su)

            If u0 <> "NF" Then

                Return u0

            Else

                If su Is Nothing Then su = New SystemsOfUnits.SI
                Dim cv As New SystemsOfUnits.Converter
                Dim value As String = ""

                If prop.Contains("_") Then

                    Dim propidx As Integer = Convert.ToInt32(prop.Split("_")(2))

                    Select Case propidx

                        Case 0
                            'PROP_SC_0	Reflux Ratio
                            value = ""
                        Case 1
                            'PROP_SC_1	Heavy Key Molar Fraction
                            value = ""
                        Case 2
                            'PROP_SC_2	Light Key Molar Fraction
                            value = ""
                        Case 3
                            'PROP_SC_3	Condenser Pressure
                            value = su.pressure
                        Case 4
                            'PROP_SC_4	Reboiler Pressure
                            value = su.pressure
                        Case 5
                            'PROP_SC_5	Minimum Reflux Ratio
                            value = ""
                        Case 6
                            'PROP_SC_6	Minimum Stages
                            value = ""
                        Case 7
                            'PROP_SC_7	Optimal Feed Stage
                            value = ""
                        Case 8
                            'PROP_SC_8	Stripping Liquid Molar Flow
                            value = su.molarflow
                        Case 9
                            'PROP_SC_9	Rectify Liquid Molar Flow
                            value = su.molarflow
                        Case 10
                            'PROP_SC_10	Stripping Vapor Molar Flow
                            value = su.molarflow
                        Case 11
                            'PROP_SC_11	Rectify Vapor Molar Flow
                            value = su.molarflow
                        Case 12
                            'PROP_SC_12	Condenser Duty
                            value = su.heatflow
                        Case 13
                            'PROP_SC_13	Reboiler Duty
                            value = su.heatflow
                        Case 14
                            value = ""
                    End Select

                    Return value

                Else

                    Select Case prop

                        Case "Stage Height", "Estimated Height", "Estimated Diameter"

                            Return su.distance

                    End Select

                    Return ""

                End If

            End If

        End Function

        ''' <summary>Returns the icon bitmap as a byte array.</summary>
        Public Overrides Function GetIconBitmapBytes() As Byte()

            Return GetBytesFromResource("DWSIM.UnitOperations.col_sc_32.png")

        End Function

        ''' <summary>Returns the localised display description.</summary>
        Public Overrides Function GetDisplayDescription() As String
            Return ResMan.GetLocalString("CSC_Desc")
        End Function

        ''' <summary>Returns the localised display name.</summary>
        Public Overrides Function GetDisplayName() As String
            Return ResMan.GetLocalString("CSC_Name")
        End Function

        ''' <summary>Gets a value indicating whether this unit operation is compatible with mobile interfaces.</summary>
        Public Overrides ReadOnly Property MobileCompatible As Boolean
            Get
                Return True
            End Get
        End Property

        ''' <summary>Generates a plain-text results report for this unit operation: inlet conditions, calculation parameters and the shortcut results (minimum reflux, stage counts, feed stage, duties, section flows and estimated size).</summary>
        ''' <param name="su">The unit system used for formatting output values.</param>
        ''' <param name="ci">The culture info used for number formatting.</param>
        ''' <param name="numberformat">A .NET numeric format string (e.g. "G6") applied to output values.</param>
        ''' <returns>A formatted multi-line string report.</returns>
        Public Overrides Function GetReport(su As IUnitsOfMeasure, ci As Globalization.CultureInfo, numberformat As String) As String

            Dim str As New Text.StringBuilder

            Dim istr, ostr As MaterialStream
            istr = Me.GetInletMaterialStream(0)
            ostr = Me.GetOutletMaterialStream(0)

            istr.PropertyPackage.CurrentMaterialStream = istr

            str.AppendLine(L10n.T("Shortcut Column: {0}", Me.GraphicObject.Tag))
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
            str.AppendLine(("    " & L10n.T("Condenser type: {0}", Me.condtype.ToString)))
            str.AppendLine(("    " & L10n.T("Reflux ratio: {0}", Me.m_refluxratio.ToString(numberformat, ci))))
            str.AppendLine(("    " & L10n.T("Light key: {0}", Me.m_lightkey.ToString)))
            str.AppendLine(("    " & L10n.T("Light key mole fraction: {0}", Me.m_lightkeymolarfrac.ToString(numberformat, ci))))
            str.AppendLine(("    " & L10n.T("Heavy key: {0}", Me.m_heavykey.ToString)))
            str.AppendLine(("    " & L10n.T("Heavy key mole fraction: {0}", Me.m_heavykeymolarfrac.ToString(numberformat, ci))))
            str.AppendLine(("    " & L10n.T("Condenser pressure: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.pressure, Me.m_condenserpressure).ToString(numberformat, ci), su.pressure)))
            str.AppendLine(("    " & L10n.T("Reboiler pressure: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.pressure, Me.m_boilerpressure).ToString(numberformat, ci), su.pressure)))
            str.AppendLine(("    " & L10n.T("Stage/Tray height: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.distance, Me.StageHeight).ToString(numberformat, ci), su.distance)))
            str.AppendLine()
            str.AppendLine("Results")
            str.AppendLine()
            str.AppendLine(("    " & L10n.T("Minimum reflux ratio: {0}", Me.m_Rmin.ToString(numberformat, ci))))
            str.AppendLine(("    " & L10n.T("Minimum number of stages: {0}", Me.m_Nmin.ToString(numberformat, ci))))
            str.AppendLine(("    " & L10n.T("Actual number of stages: {0}", Me.m_N.ToString(numberformat, ci))))
            str.AppendLine(("    " & L10n.T("Optimum feed stage: {0}", Me.ofs.ToString(numberformat, ci))))
            str.AppendLine(("    " & L10n.T("Condenser heat duty: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.m_Qc).ToString(numberformat, ci), su.heatflow)))
            str.AppendLine(("    " & L10n.T("Reboiler heat duty: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.m_Qb).ToString(numberformat, ci), su.heatflow)))
            str.AppendLine(("    " & L10n.T("Stripping liquid mole flow: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.molarflow, Me.L_).ToString(numberformat, ci), su.molarflow)))
            str.AppendLine(("    " & L10n.T("Rectifying liquid mole flow: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.molarflow, Me.L).ToString(numberformat, ci), su.molarflow)))
            str.AppendLine(("    " & L10n.T("Stripping vapor mole flow: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.molarflow, Me.V_).ToString(numberformat, ci), su.molarflow)))
            str.AppendLine(("    " & L10n.T("Rectifying vapor mole flow: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.molarflow, Me.V).ToString(numberformat, ci), su.molarflow)))
            str.AppendLine(("    " & L10n.T("Estimated column height: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.distance, Me.EstimatedHeight).ToString(numberformat, ci), su.distance)))
            str.AppendLine(("    " & L10n.T("Estimated column diameter: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.distance, Me.EstimatedDiameter).ToString(numberformat, ci), su.distance)))

            Return str.ToString

        End Function

        ''' <summary>Returns a human-readable description of the specified property.</summary>
        Public Overrides Function GetPropertyDescription(p As String) As String
            If p.Equals("Light Key Compound") Then
                Return L10n.T("Select a compound that will be considered as the lightest one for specification purposes.")
            ElseIf p.Equals("Heavy Key Compound") Then
                Return L10n.T("Select a compound that will be considered as the heaviest one for specification purposes.")
            ElseIf p.Equals("LK Mole Fraction in Bottoms") Then
                Return L10n.T("Enter the mole fraction of the Light Key compound in the bottoms stream.")
            ElseIf p.Equals("HK Mole Fraction in Distillate") Then
                Return L10n.T("Enter the mole fraction of the Heavy Key compound in the distillate stream.")
            ElseIf p.Equals("Reflux Ratio") Then
                Return L10n.T("Specify the reflux ratio of this column.")
            ElseIf p.Equals("Condenser Pressure") Then
                Return L10n.T("Enter the pressure of the condenser on this column.")
            ElseIf p.Equals("Reboiler Pressure") Then
                Return L10n.T("Enter the pressure of the reboiler on this column.")
            ElseIf p.Equals("Condenser Type") Then
                Return L10n.T("Select the type of the condenser on this column.")
            Else
                Return p
            End If
        End Function

    End Class

End Namespace



